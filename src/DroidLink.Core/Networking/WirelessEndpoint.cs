namespace DroidLink.Core.Networking;

/// <summary>
/// 无线 ADB 端点（IP:Port）。支持 IPv4、主机名与 [IPv6]:Port 形式，
/// 省略端口时使用 ADB 默认的 5555。
/// </summary>
public readonly record struct WirelessEndpoint(string Host, int Port)
{
    public const int DefaultPort = 5555;

    public override string ToString() =>
        Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

    public static bool TryParse(string? value, out WirelessEndpoint endpoint, out string error) =>
        TryParse(value, DefaultPort, out endpoint, out error);

    public static bool TryParse(
        string? value,
        int defaultPort,
        out WirelessEndpoint endpoint,
        out string error)
    {
        endpoint = default;
        error = string.Empty;

        var text = value?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "请输入设备的 IP 地址与端口";
            return false;
        }

        if (text.StartsWith("adb://", StringComparison.OrdinalIgnoreCase))
        {
            text = text[6..];
        }

        text = text.TrimEnd('/');
        string host;
        string? portText = null;

        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']');
            if (close < 0)
            {
                error = "IPv6 地址格式不正确";
                return false;
            }

            host = text[1..close];
            var rest = text[(close + 1)..];
            if (rest.StartsWith(':'))
            {
                portText = rest[1..];
            }
            else if (rest.Length > 0)
            {
                error = "IP 地址格式不正确";
                return false;
            }
        }
        else
        {
            var colon = text.LastIndexOf(':');
            if (colon > 0 && text.IndexOf(':') == colon)
            {
                host = text[..colon];
                portText = text[(colon + 1)..];
            }
            else
            {
                host = text;
            }
        }

        host = host.Trim();
        if (host.Length == 0 || host.Any(char.IsWhiteSpace))
        {
            error = "IP 地址格式不正确";
            return false;
        }

        var port = defaultPort;
        if (portText is not null && !int.TryParse(portText, out port))
        {
            error = "端口必须是数字";
            return false;
        }

        if (port is < 1 or > 65535)
        {
            error = "端口范围应为 1 - 65535";
            return false;
        }

        endpoint = new WirelessEndpoint(host, port);
        return true;
    }
}
