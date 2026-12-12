using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Lan;
using DroidLink.Core.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace DroidLink.Infrastructure.Lan;

/// <summary>
/// 电脑端局域网直连通道：Kestrel HTTP 服务 + UDP 自动发现 + 配对码换令牌。
/// 传输不经过 ADB，手机端 App 只需实现 <see cref="LanProtocol"/> 约定的几个接口。
/// </summary>
public sealed class LanChannel : ILanChannel, IAsyncDisposable
{
    private readonly IAppSettingsService _settings;
    private readonly ILocalNetworkProvider _networks;
    private readonly IOperationLog _log;
    private readonly string _trustFile;
    // Immutable snapshots, newest first. Never persist bearer tokens.
    private volatile string[] _keys = [];
    private readonly object _codeGate = new();

    private WebApplication? _app;
    private LanDiscoveryResponder? _discovery;
    private string _pairingCode = string.Empty;
    private DateTimeOffset _codeExpiresAt;
    private int _failedPairAttempts;

    public LanChannel(
        IAppSettingsService settings,
        ILocalNetworkProvider networks,
        IOperationLog log)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _networks = networks ?? throw new ArgumentNullException(nameof(networks));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _trustFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settings.SettingsFilePath))!, "lan-trust.txt");
        try
        {
            if (File.Exists(_trustFile))
                _keys = File.ReadLines(_trustFile).Where(k => k.Length == 64 && k.All(Uri.IsHexDigit))
                    .Distinct().Take(12).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Write(OperationLogLevel.Warning, "局域网", $"无法读取配对记录：{ex.Message}");
        }
    }

    public LanChannelStatus Status { get; private set; } = new(
        LanChannelState.Stopped,
        LanProtocol.HttpPort,
        null,
        string.Empty,
        null,
        0,
        null);

    public event EventHandler<LanChannelStatus>? StatusChanged;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_app is not null)
        {
            return;
        }

        Publish(Status with { State = LanChannelState.Starting, Message = "正在启动局域网通道…" });

        WebApplication? app = null;
        var boundPort = 0;
        Exception? lastError = null;

        for (var attempt = 0; attempt < LanProtocol.HttpPortAttempts; attempt++)
        {
            var candidate = LanProtocol.HttpPort + attempt;
            try
            {
                app = BuildApp(candidate);
                await app.StartAsync(cancellationToken).ConfigureAwait(false);
                boundPort = candidate;
                lastError = null;
                break;
            }
            catch (Exception ex) when (ex is IOException or SocketException)
            {
                lastError = ex;
                if (app is not null)
                {
                    await app.DisposeAsync().ConfigureAwait(false);
                    app = null;
                }
            }
        }

        if (app is null)
        {
            var range = $"{LanProtocol.HttpPort}-{LanProtocol.HttpPort + LanProtocol.HttpPortAttempts - 1}";
            Publish(new LanChannelStatus(
                LanChannelState.Failed,
                LanProtocol.HttpPort,
                ResolveAddress(),
                string.Empty,
                null,
                0,
                $"端口 {range} 全部被占用，无法启动：{lastError?.Message}"));

            _log.Write(OperationLogLevel.Error, "局域网", $"通道启动失败：端口 {range} 全部被占用");
            return;
        }

        _app = app;
        EnsurePairingCode();

        try
        {
            _discovery = new LanDiscoveryResponder(
                () => new LanAnnounce(
                    LanProtocol.DiscoveryResponseType,
                    LanProtocol.Version,
                    Environment.MachineName,
                    boundPort,
                    Environment.MachineName,
                    _keys.Length > 0),
                message => _log.Write(
                    OperationLogLevel.Warning,
                    "局域网",
                    $"自动发现广播异常：{message}"));
            _discovery.Start();
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            _discovery = null;
            _log.Write(
                OperationLogLevel.Warning,
                "局域网",
                $"UDP {LanProtocol.DiscoveryPort} 绑定失败，自动发现不可用：{ex.Message}");
        }

        var address = ResolveAddress();
        Publish(new LanChannelStatus(
            LanChannelState.Running,
            boundPort,
            address,
            _pairingCode,
            _codeExpiresAt,
            _keys.Length,
            _discovery is null ? "自动发现不可用（UDP 端口被占用），仍可手动输入地址连接" : null));

        _log.Write(OperationLogLevel.Information, "局域网", $"直连通道已启动：http://{address}:{boundPort}");
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_discovery is not null)
        {
            await _discovery.DisposeAsync().ConfigureAwait(false);
            _discovery = null;
        }

        if (_app is not null)
        {
            try
            {
                await _app.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                // 关闭阶段的异常不影响退出。
            }

            await _app.DisposeAsync().ConfigureAwait(false);
            _app = null;
        }

        Publish(Status with { State = LanChannelState.Stopped, Message = null });
    }

    public string RefreshPairingCode()
    {
        lock (_codeGate)
        {
            _failedPairAttempts = 0;
            _pairingCode = NewPairingCode();
            _codeExpiresAt = DateTimeOffset.UtcNow + LanProtocol.PairingCodeLifetime;
        }

        Publish(Status with { PairingCode = _pairingCode, PairingCodeExpiresAt = _codeExpiresAt });
        _log.Write(OperationLogLevel.Information, "局域网", "已重新生成配对码");
        return _pairingCode;
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private WebApplication BuildApp(int port)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ListenAnyIP(port);
            options.Limits.MaxRequestBodySize = null;
        });

        var app = builder.Build();
        MapMiddleware(app);
        MapEndpoints(app);
        return app;
    }

    private void MapMiddleware(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;

            if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWithSegments("/api/ping", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWithSegments("/api/pair", StringComparison.OrdinalIgnoreCase) &&
                !TryAuthenticate(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response
                    .WriteAsJsonAsync(new { error = "未授权：配对令牌无效或已失效" })
                    .ConfigureAwait(false);
                return;
            }

            await next().ConfigureAwait(false);
        });
    }

    private void MapEndpoints(WebApplication app)
    {
        var version = typeof(LanChannel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        // 未授权：供手机端确认“这台电脑是 DroidLink”。
        app.MapGet("/api/ping", (HttpContext context) => Results.Json(new
        {
            service = LanProtocol.ServiceName,
            proofs = BuildProofs(context.Request.Query["nonce"].ToString()),
            version = LanProtocol.Version,
            name = Environment.MachineName,
            app = version
        }));

        // 未授权：用屏幕上的 6 位配对码换取长期令牌。
        app.MapPost("/api/pair", async (HttpContext context) =>
        {
            LanPairRequest? request;
            try
            {
                request = await context.Request
                    .ReadFromJsonAsync<LanPairRequest>()
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException)
            {
                return Results.Json(new { error = "请求内容不是有效的 JSON" }, statusCode: 400);
            }

            if (request is null || string.IsNullOrWhiteSpace(request.Code))
            {
                return Results.Json(new { error = "缺少配对码" }, statusCode: 400);
            }

            var token = NewToken();
            var device = string.IsNullOrWhiteSpace(request.Device)
                ? "Android 设备"
                : request.Device.Trim();

            try
            {
                lock (_codeGate)
                {
                    if (!TryConsumePairingCode(request.Code))
                    {
                        _log.Write(OperationLogLevel.Warning, "局域网", "配对失败：配对码不正确或已过期");
                        return Results.Json(new { error = "配对码不正确或已过期" }, statusCode: 401);
                    }

                    SaveKeys(_keys.Prepend(TokenKey(token)).Take(12).ToArray());
                    Publish(Status with
                    {
                        PairedDeviceCount = _keys.Length,
                        PairingCode = _pairingCode,
                        PairingCodeExpiresAt = _codeExpiresAt
                    });
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Write(OperationLogLevel.Error, "局域网", $"配对保存失败：{ex.Message}");
                return Results.Json(new { error = "电脑无法保存配对记录，请检查配置目录权限" }, statusCode: 500);
            }
            _log.Write(OperationLogLevel.Information, "局域网", $"{device} 配对成功");
            return Results.Json(new LanPairResponse(token, Environment.MachineName));
        });

        app.MapGet("/api/info", () => Results.Json(new LanInfo(
            Environment.MachineName,
            version,
            _keys.Length)));

        // 列出目录（path 为相对根目录的路径，空表示根目录）。
        app.MapGet("/api/files", (HttpContext context) =>
        {
            var root = RootDirectory;
            var relative = context.Request.Query["path"].ToString();

            if (!SafePath.TryResolve(root, relative, out var directory, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            try
            {
                if (relative.Length == 0)
                    Directory.CreateDirectory(directory);
                else if (!Directory.Exists(directory))
                    return Results.Json(new { error = "目录不存在" }, statusCode: 404);

                var entries = new List<LanFileEntry>();

                foreach (var sub in Directory.EnumerateDirectories(directory))
                {
                    var info = new DirectoryInfo(sub);
                    if (info.Attributes.HasFlag(FileAttributes.Hidden))
                    {
                        continue;
                    }

                    entries.Add(new LanFileEntry(info.Name, true, 0, info.LastWriteTime));
                }

                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    var info = new FileInfo(file);
                    if (info.Attributes.HasFlag(FileAttributes.Hidden) || IsInternalTemp(info.Name))
                    {
                        continue;
                    }

                    entries.Add(new LanFileEntry(info.Name, false, info.Length, info.LastWriteTime));
                }

                return Results.Json(entries
                    .OrderByDescending(entry => entry.IsDirectory)
                    .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase));
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Json(new { error = "没有权限读取该目录" }, statusCode: 403);
            }
            catch (IOException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: 500);
            }
        });

        // 下载单个文件（支持 Range，便于手机端断点续传）。
        app.MapGet("/api/files/content", (HttpContext context) =>
        {
            var root = RootDirectory;
            var relative = context.Request.Query["path"].ToString();

            if (!SafePath.TryResolve(root, relative, out var fullPath, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            if (!File.Exists(fullPath))
            {
                return Results.Json(new { error = "文件不存在" }, statusCode: 404);
            }

            return Results.File(
                fullPath,
                contentType: "application/octet-stream",
                fileDownloadName: Path.GetFileName(fullPath),
                enableRangeProcessing: true);
        });

        // 上传：请求体直接是文件内容，路径与文件名通过查询参数给出。
        app.MapPost("/api/files", async (HttpContext context) =>
        {
            var root = RootDirectory;
            var relativeDirectory = context.Request.Query["path"].ToString();
            var fileName = Path.GetFileName(context.Request.Query["name"].ToString());

            if (string.IsNullOrWhiteSpace(fileName))
            {
                return Results.Json(new { error = "缺少文件名" }, statusCode: 400);
            }

            var relativeTarget = string.IsNullOrWhiteSpace(relativeDirectory)
                ? fileName
                : $"{relativeDirectory.TrimEnd('/')}/{fileName}";

            if (!SafePath.TryResolve(root, relativeTarget, out var target, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempFile = $"{target}.droidlink-{Guid.NewGuid():N}.part";
            long written = 0;

            try
            {
                await using (var output = new FileStream(
                    tempFile,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true))
                {
                    await context.Request.Body
                        .CopyToAsync(output, context.RequestAborted)
                        .ConfigureAwait(false);
                    written = output.Length;
                }

                File.Move(tempFile, target, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(tempFile);
                _log.Write(OperationLogLevel.Warning, "局域网", $"接收文件失败：{ex.Message}");
                return Results.Json(new { error = ex.Message }, statusCode: 500);
            }

            var relative = SafePath.ToRelative(root, target);
            _log.Write(OperationLogLevel.Information, "局域网", $"已接收文件 {relative}（{written} 字节）");
            return Results.Json(new LanUploadResult(true, relative, written, null));
        });

        // ---- 可续传上传：offset / chunk / complete 三个接口 ----

        // 查询已经收到多少字节，客户端据此决定从哪里续传。
        app.MapGet("/api/files/upload/offset", (HttpContext context) =>
        {
            if (!TryResolveUploadTarget(context, out var target, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            var part = PartPathFor(target);
            long received = File.Exists(part) ? new FileInfo(part).Length : 0;
            return Results.Json(new { received });
        });

        // 追加一段数据；offset 必须与服务器已有长度一致，否则返回 409 让客户端重新对齐。
        app.MapPost("/api/files/upload/chunk", async (HttpContext context) =>
        {
            if (!TryResolveUploadTarget(context, out var target, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            if (!long.TryParse(context.Request.Query["offset"], out var offset) || offset < 0)
            {
                return Results.Json(new { error = "offset 无效" }, statusCode: 400);
            }

            var part = PartPathFor(target);
            var current = File.Exists(part) ? new FileInfo(part).Length : 0;

            if (offset != current)
            {
                return Results.Json(
                    new { error = "偏移量不匹配，请从服务器返回的位置续传", received = current },
                    statusCode: 409);
            }

            try
            {
                var directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                await using var output = new FileStream(
                    part,
                    offset == 0 ? FileMode.Create : FileMode.Append,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true);

                await context.Request.Body
                    .CopyToAsync(output, context.RequestAborted)
                    .ConfigureAwait(false);

                return Results.Json(new { received = output.Length });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Write(OperationLogLevel.Warning, "局域网", $"分片上传失败：{ex.Message}");
                return Results.Json(new { error = ex.Message }, statusCode: 500);
            }
        });

        // 收尾：把临时文件原子替换为目标文件。
        app.MapPost("/api/files/upload/complete", (HttpContext context) =>
        {
            if (!TryResolveUploadTarget(context, out var target, out var error))
            {
                return Results.Json(new { error }, statusCode: 400);
            }

            var part = PartPathFor(target);
            if (!File.Exists(part))
            {
                return Results.Json(new { error = "没有可完成的临时文件" }, statusCode: 400);
            }

            try
            {
                File.Move(part, target, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Results.Json(new { error = ex.Message }, statusCode: 500);
            }

            var relative = SafePath.ToRelative(RootDirectory, target);
            var size = new FileInfo(target).Length;
            _log.Write(OperationLogLevel.Information, "局域网", $"已接收文件 {relative}（{size} 字节，分片）");
            return Results.Json(new LanUploadResult(true, relative, size, null));
        });
    }

    /// <summary>从 ?path=&amp;name= 解析出合法的目标绝对路径。</summary>
    private bool TryResolveUploadTarget(HttpContext context, out string target, out string error)
    {
        target = string.Empty;
        error = string.Empty;

        var root = RootDirectory;
        var relativeDirectory = context.Request.Query["path"].ToString();
        var fileName = Path.GetFileName(context.Request.Query["name"].ToString());

        if (string.IsNullOrWhiteSpace(fileName))
        {
            error = "缺少文件名";
            return false;
        }

        var relativeTarget = string.IsNullOrWhiteSpace(relativeDirectory)
            ? fileName
            : $"{relativeDirectory.TrimEnd('/')}/{fileName}";

        return SafePath.TryResolve(root, relativeTarget, out target, out error);
    }

    private static string PartPathFor(string target) => target + ".droidlink-part";

    /// <summary>上传过程中产生的临时文件不应出现在目录列表里。</summary>
    private static bool IsInternalTemp(string fileName) =>
        fileName.EndsWith(".droidlink-part", StringComparison.OrdinalIgnoreCase) ||
        (fileName.Contains(".droidlink-", StringComparison.OrdinalIgnoreCase) &&
         fileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase));

    private bool TryAuthenticate(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = header["Bearer ".Length..].Trim();
        return token.Length == 43 && _keys.Contains(TokenKey(token));
    }

    private void EnsurePairingCode()
    {
        lock (_codeGate)
        {
            if (_pairingCode.Length == 6 && DateTimeOffset.UtcNow < _codeExpiresAt)
            {
                return;
            }

            _pairingCode = NewPairingCode();
            _codeExpiresAt = DateTimeOffset.UtcNow + LanProtocol.PairingCodeLifetime;
        }
    }

    /// <summary>
    /// 配对码一次性使用：校验通过后立即作废并生成新码。
    /// 连续失败达到阈值时也强制换码，避免 6 位码被穷举。
    /// </summary>
    private bool TryConsumePairingCode(string? code)
    {
        const int maxFailures = 5;
        var candidate = (code ?? string.Empty).Trim();
        var matched = false;
        var rotated = false;

        lock (_codeGate)
        {
            if (_pairingCode.Length != 6 ||
                DateTimeOffset.UtcNow >= _codeExpiresAt ||
                candidate.Length != 6)
            {
                return false;
            }

            matched = CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(candidate),
                Encoding.ASCII.GetBytes(_pairingCode));

            if (matched)
            {
                _failedPairAttempts = 0;
            }
            else
            {
                _failedPairAttempts++;
            }

            if (matched || _failedPairAttempts >= maxFailures)
            {
                _pairingCode = NewPairingCode();
                _codeExpiresAt = DateTimeOffset.UtcNow + LanProtocol.PairingCodeLifetime;
                rotated = true;

                if (!matched)
                {
                    _failedPairAttempts = 0;
                }
            }
        }

        if (rotated)
        {
            if (!matched)
            {
                _log.Write(
                    OperationLogLevel.Warning,
                    "局域网",
                    $"配对码连续输错 {maxFailures} 次，已自动作废旧码");
            }

            Publish(Status with
            {
                PairingCode = _pairingCode,
                PairingCodeExpiresAt = _codeExpiresAt
            });
        }

        return matched;
    }

    private string? ResolveAddress() =>
        _networks.GetLocalNetworks()
            .Select(network => network.Address.ToString())
            .FirstOrDefault();

    private string RootDirectory
    {
        get
        {
            var configured = _settings.Current.DefaultDownloadDirectory;
            if (string.IsNullOrWhiteSpace(configured))
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads",
                    "DroidLink");
            }

            return configured;
        }
    }

    private static string NewPairingCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理失败不影响返回结果。
        }
    }

    private void Publish(LanChannelStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    private static string TokenKey(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    // Prove possession before Android sends its token to a rediscovered address.
    private string[] BuildProofs(string nonce)
    {
        if (nonce.Length != 32 || !nonce.All(Uri.IsHexDigit)) return [];
        var challenge = Encoding.ASCII.GetBytes(nonce);
        return _keys.Select(key => Convert.ToHexString(
            HMACSHA256.HashData(Convert.FromHexString(key), challenge))).ToArray();
    }

    private void SaveKeys(string[] keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_trustFile)!);
        var temporary = _trustFile + ".tmp";
        File.WriteAllLines(temporary, keys);
        File.Move(temporary, _trustFile, true);
        _keys = keys;
    }

    public void ForgetAll()
    {
        lock (_codeGate)
        {
            SaveKeys([]);
            RefreshPairingCode();
            Publish(Status with { PairedDeviceCount = 0 });
        }
    }
}
