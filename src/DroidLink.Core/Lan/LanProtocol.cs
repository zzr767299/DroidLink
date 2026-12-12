using System.Text.Json;

namespace DroidLink.Core.Lan;

/// <summary>
/// 局域网直连通道的协议常量。手机端 App 按同一份约定实现即可互通。
/// </summary>
public static class LanProtocol
{
    public const string ServiceName = "DroidLink";
    public const int Version = 1;

    /// <summary>HTTP 服务端口（被占用时自动顺延）。</summary>
    public const int HttpPort = 47800;

    public const int HttpPortAttempts = 6;

    /// <summary>UDP 自动发现端口。</summary>
    public const int DiscoveryPort = 47801;

    public const string DiscoveryRequestType = "droidlink.discover";
    public const string DiscoveryResponseType = "droidlink.announce";

    /// <summary>配对码有效期。</summary>
    public static readonly TimeSpan PairingCodeLifetime = TimeSpan.FromMinutes(10);

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static byte[] SerializeRequest() =>
        JsonSerializer.SerializeToUtf8Bytes(
            new LanDiscoveryRequest(DiscoveryRequestType, Version),
            JsonOptions);

    public static bool TryParseDiscoveryRequest(ReadOnlySpan<byte> payload)
    {
        try
        {
            var request = JsonSerializer.Deserialize<LanDiscoveryRequest>(payload, JsonOptions);
            return request is not null &&
                   request.Type == DiscoveryRequestType &&
                   request.Version == Version;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static byte[] SerializeAnnounce(LanAnnounce announce) =>
        JsonSerializer.SerializeToUtf8Bytes(announce, JsonOptions);

    public static bool TryParseAnnounce(ReadOnlySpan<byte> payload, out LanAnnounce? announce)
    {
        announce = null;

        try
        {
            var parsed = JsonSerializer.Deserialize<LanAnnounce>(payload, JsonOptions);
            if (parsed is null ||
                parsed.Type != DiscoveryResponseType ||
                parsed.Version != Version ||
                parsed.Port is < 1 or > 65535)
            {
                return false;
            }

            announce = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed record LanDiscoveryRequest(string Type, int Version);

public sealed record LanAnnounce(
    string Type,
    int Version,
    string Name,
    int Port,
    string Id,
    bool Paired);

/// <summary>PC 端目录里的一条记录。</summary>
public sealed record LanFileEntry(
    string Name,
    bool IsDirectory,
    long Size,
    DateTimeOffset ModifiedAt);

public sealed record LanInfo(
    string Name,
    string Version,
    int PairedDevices);

public sealed record LanPairRequest(string Code, string? Device);

public sealed record LanPairResponse(string Token, string Name);

public sealed record LanUploadResult(bool Success, string? Path, long Bytes, string? Error);
