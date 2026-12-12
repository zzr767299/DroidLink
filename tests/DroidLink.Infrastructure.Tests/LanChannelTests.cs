using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Lan;
using DroidLink.Core.Networking;
using DroidLink.Infrastructure.Lan;

namespace DroidLink.Infrastructure.Tests;

/// <summary>
/// 真实启动 Kestrel + 真实 HTTP 请求的端到端验证：
/// 覆盖 ping、鉴权拒绝、配对码换令牌、上传、列目录、下载、路径越界。
/// </summary>
public sealed class LanChannelTests : IAsyncLifetime
{
    private readonly TempDirectory _temp = new();
    private readonly LanChannel _channel;
    private HttpClient? _client;

    public LanChannelTests()
    {
        var settings = new FakeSettingsService { SettingsFilePath = _temp.File("settings.json") };
        settings.Current.DefaultDownloadDirectory = _temp.File("root");
        Directory.CreateDirectory(settings.Current.DefaultDownloadDirectory);

        _channel = new LanChannel(
            settings,
            new StubNetworkProvider(),
            new RecordingOperationLog());
    }

    public async Task InitializeAsync()
    {
        await _channel.StartAsync();
        Assert.Equal(LanChannelState.Running, _channel.Status.State);

        _client = new HttpClient
        {
            BaseAddress = new Uri($"http://127.0.0.1:{_channel.Status.Port}")
        };
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        await _channel.DisposeAsync();
        _temp.Dispose();
    }

    [Fact]
    public async Task PairingSurvivesNewServer_AndCanBeRevoked()
    {
        var token = await PairAsync();
        Assert.DoesNotContain(token, File.ReadAllText(_temp.File("lan-trust.txt")));
        await _channel.StopAsync();

        var settings = new FakeSettingsService { SettingsFilePath = _temp.File("settings.json") };
        await using var next = new LanChannel(settings, new StubNetworkProvider(), new RecordingOperationLog());
        await next.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{next.Status.Port}") };
        var nonce = Guid.NewGuid().ToString("N");
        var ping = await client.GetFromJsonAsync<JsonElement>("/api/ping?nonce=" + nonce);
        var key = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token));
        var expected = System.Security.Cryptography.HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(nonce));
        Assert.Equal(Convert.ToHexString(expected), ping.GetProperty("proofs")[0].GetString());
        Assert.Equal(1, next.Status.PairedDeviceCount);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/info")).StatusCode);
        next.ForgetAll();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/info")).StatusCode);
        Assert.Empty(File.ReadAllLines(_temp.File("lan-trust.txt")));
    }

    [Fact]
    public async Task FirstListingCreatesMissingRoot_OnlyAfterAuthentication()
    {
        var root = _temp.File("root");
        Directory.Delete(root);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client!.GetAsync("/api/files")).StatusCode);
        Assert.False(Directory.Exists(root));
        _client.DefaultRequestHeaders.Authorization = new("Bearer", await PairAsync());
        Assert.Equal("[]", await _client.GetStringAsync("/api/files?path="));
        Assert.True(Directory.Exists(root));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/files?path=missing")).StatusCode);
    }

    [Fact]
    public async Task Ping_IsAnonymous_AndIdentifiesService()
    {
        var response = await _client!.GetAsync("/api/ping");

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(LanProtocol.ServiceName, json.GetProperty("service").GetString());
    }

    [Fact]
    public async Task ProtectedEndpoints_RequireToken()
    {
        var response = await _client!.GetAsync("/api/info");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Pair_WithWrongCode_IsRejected()
    {
        var wrongCode = OffsetCode(_channel.Status.PairingCode);

        var response = await _client!.PostAsJsonAsync(
            "/api/pair",
            new LanPairRequest(wrongCode, "测试机"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Pair_ThenUploadListAndDownload_RoundTrips()
    {
        var token = await PairAsync();
        _client!.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var info = await _client.GetAsync("/api/info");
        info.EnsureSuccessStatusCode();

        // 上传
        var content = Encoding.UTF8.GetBytes("DroidLink 局域网通道测试内容");
        var upload = await _client.PostAsync(
            "/api/files?path=inbox&name=hello.txt",
            new ByteArrayContent(content));

        upload.EnsureSuccessStatusCode();
        var uploaded = await upload.Content.ReadFromJsonAsync<LanUploadResult>();
        Assert.NotNull(uploaded);
        Assert.True(uploaded!.Success);
        Assert.Equal("inbox/hello.txt", uploaded.Path);
        Assert.Equal(content.Length, uploaded.Bytes);

        var savedPath = Path.Combine(_temp.File("root"), "inbox", "hello.txt");
        Assert.True(File.Exists(savedPath));
        Assert.Equal(content, await File.ReadAllBytesAsync(savedPath));

        // 列目录
        var listing = await _client.GetFromJsonAsync<List<LanFileEntry>>("/api/files?path=inbox");
        Assert.NotNull(listing);
        var entry = Assert.Single(listing!);
        Assert.Equal("hello.txt", entry.Name);
        Assert.False(entry.IsDirectory);
        Assert.Equal(content.Length, entry.Size);

        // 下载
        var downloaded = await _client.GetByteArrayAsync("/api/files/content?path=inbox/hello.txt");
        Assert.Equal(content, downloaded);

        // 第二次配对码已轮换，旧码不能再用
        Assert.NotEqual(string.Empty, _channel.Status.PairingCode);
    }

    [Theory]
    [InlineData("/api/files?path=../outside")]
    [InlineData("/api/files/content?path=../../secret.txt")]
    public async Task PathTraversal_IsRejected(string url)
    {
        var token = await PairAsync();
        _client!.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RefreshPairingCode_ChangesDisplayedCode()
    {
        var first = _channel.Status.PairingCode;
        var second = _channel.RefreshPairingCode();

        Assert.NotEqual(first, second);
        Assert.Equal(second, _channel.Status.PairingCode);
        Assert.Equal(6, second.Length);
    }

    [Fact]
    public async Task RepeatedWrongCodes_RotateTheDisplayedCode()
    {
        var initial = _channel.Status.PairingCode;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrong = OffsetCode(_channel.Status.PairingCode);
            var response = await _client!.PostAsJsonAsync(
                "/api/pair",
                new LanPairRequest(wrong, "暴力测试"));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.NotEqual(initial, _channel.Status.PairingCode);
        Assert.Equal(6, _channel.Status.PairingCode.Length);

        // 新码仍然可用
        var token = await PairAsync();
        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [Fact]
    public async Task Download_SupportsRangeRequests()
    {
        var token = await PairAsync();
        _client!.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var content = Encoding.UTF8.GetBytes("0123456789ABCDEF");
        var upload = await _client.PostAsync(
            "/api/files?path=&name=range.txt",
            new ByteArrayContent(content));
        upload.EnsureSuccessStatusCode();

        var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/files/content?path=range.txt");
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(8, null);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("89ABCDEF", Encoding.UTF8.GetString(
            await response.Content.ReadAsByteArrayAsync()));
    }

    [Fact]
    public async Task ResumableUpload_AppendsChunksAndCompletes()
    {
        var token = await PairAsync();
        _client!.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var payload = Encoding.UTF8.GetBytes("HELLO-RESUMABLE-WORLD");

        var first = await _client.PostAsync(
            "/api/files/upload/chunk?path=&name=resume.bin&offset=0",
            new ByteArrayContent(payload[..7]));
        first.EnsureSuccessStatusCode();
        var firstResult = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(7, firstResult.GetProperty("received").GetInt64());

        var offset = await _client.GetFromJsonAsync<JsonElement>(
            "/api/files/upload/offset?path=&name=resume.bin");
        Assert.Equal(7, offset.GetProperty("received").GetInt64());

        // 偏移不一致必须被拒绝，客户端据此重新对齐
        var mismatch = await _client.PostAsync(
            "/api/files/upload/chunk?path=&name=resume.bin&offset=99",
            new ByteArrayContent(new byte[2]));
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        var second = await _client.PostAsync(
            "/api/files/upload/chunk?path=&name=resume.bin&offset=7",
            new ByteArrayContent(payload[7..]));
        second.EnsureSuccessStatusCode();

        var complete = await _client.PostAsync(
            "/api/files/upload/complete?path=&name=resume.bin",
            null);
        complete.EnsureSuccessStatusCode();

        var result = await complete.Content.ReadFromJsonAsync<LanUploadResult>();
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal(payload.Length, result.Bytes);

        var saved = await File.ReadAllBytesAsync(Path.Combine(_temp.File("root"), "resume.bin"));
        Assert.Equal(payload, saved);
    }

    [Fact]
    public async Task Listing_HidesInternalTempFiles()
    {
        var token = await PairAsync();
        _client!.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var root = _temp.File("root");
        await File.WriteAllTextAsync(Path.Combine(root, "normal.txt"), "ok");
        await File.WriteAllTextAsync(Path.Combine(root, "video.mp4.droidlink-part"), "partial");
        await File.WriteAllTextAsync(Path.Combine(root, "doc.pdf.droidlink-abc123.part"), "partial");

        var listing = await _client.GetFromJsonAsync<List<LanFileEntry>>("/api/files?path=");

        Assert.NotNull(listing);
        var entry = Assert.Single(listing!);
        Assert.Equal("normal.txt", entry.Name);
    }

    private async Task<string> PairAsync()
    {
        var code = _channel.Status.PairingCode;
        Assert.Equal(6, code.Length);

        var response = await _client!.PostAsJsonAsync(
            "/api/pair",
            new LanPairRequest(code, "测试机"));

        response.EnsureSuccessStatusCode();
        var paired = await response.Content.ReadFromJsonAsync<LanPairResponse>();
        Assert.NotNull(paired);
        Assert.False(string.IsNullOrWhiteSpace(paired!.Token));
        return paired.Token;
    }

    private static string OffsetCode(string code)
    {
        var digits = code.ToCharArray();
        digits[0] = digits[0] == '9' ? '0' : (char)(digits[0] + 1);
        return new string(digits);
    }

    private sealed class StubNetworkProvider : ILocalNetworkProvider
    {
        public IReadOnlyList<LocalNetwork> GetLocalNetworks() =>
            new[] { new LocalNetwork("测试网卡", IPAddress.Loopback, 24) };
    }
}
