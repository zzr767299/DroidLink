using System.Net;

namespace DroidLink.Core.Networking;

/// <summary>
/// 解析 <c>adb mdns services</c> 的输出，得到手机无线调试广播的端点。
/// 只做文本解析，不启动进程，便于单元测试。
/// </summary>
public static class MdnsServicesParser
{
    private const string ConnectService = "_adb-tls-connect._tcp";
    private const string PairingService = "_adb-tls-pairing._tcp";
    private const string LegacyService = "_adb._tcp";
    private const string HeaderPrefix = "List of discovered";

    /// <summary>解析 ADB 的 mDNS 服务列表；无法识别的行会被忽略。</summary>
    public static IReadOnlyList<DiscoveredWirelessEndpoint> Parse(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return Array.Empty<DiscoveredWirelessEndpoint>();
        }

        var results = new List<DiscoveredWirelessEndpoint>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 ||
                line.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // 格式：<服务名>\t<服务类型>\t<地址:端口>
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                continue;
            }

            var source = ClassifyService(parts[1]);
            if (source is null)
            {
                continue;
            }

            if (!WirelessEndpoint.TryParse(parts[^1], out var endpoint, out _) ||
                !IPAddress.TryParse(endpoint.Host, out _))
            {
                continue;
            }

            var key = $"{source}|{endpoint.Host}:{endpoint.Port}";
            if (!seen.Add(key))
            {
                continue;
            }

            results.Add(new DiscoveredWirelessEndpoint(endpoint, source.Value, parts[0].Trim()));
        }

        return results;
    }

    private static WirelessDiscoverySource? ClassifyService(string serviceType)
    {
        if (serviceType.Contains(PairingService, StringComparison.OrdinalIgnoreCase))
        {
            return WirelessDiscoverySource.MdnsPairing;
        }

        if (serviceType.Contains(ConnectService, StringComparison.OrdinalIgnoreCase) ||
            serviceType.Contains(LegacyService, StringComparison.OrdinalIgnoreCase))
        {
            return WirelessDiscoverySource.MdnsConnect;
        }

        return null;
    }
}
