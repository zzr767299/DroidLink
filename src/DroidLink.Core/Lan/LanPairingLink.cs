using System.Net;

namespace DroidLink.Core.Lan;

/// <summary>二维码里承载的配对信息。</summary>
public sealed record LanPairingCandidate(string Host, int Port, string Code, string? Name);

/// <summary>
/// 二维码内容的编解码：<c>droidlink://pair?v=1&amp;h=ip&amp;p=port&amp;c=code&amp;n=name</c>。
/// 手机可在 DroidLink 内扫码，也可通过支持自定义链接的相机唤起 App。
/// </summary>
public static class LanPairingLink
{
    public const string Scheme = "droidlink";
    public const string HostName = "pair";
    public const int Version = 1;

    public static string Build(string address, int port, string code, string? name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var builder = new System.Text.StringBuilder();
        builder.Append(Scheme).Append("://").Append(HostName);
        builder.Append("?v=").Append(Version);
        builder.Append("&h=").Append(Uri.EscapeDataString(address.Trim()));
        builder.Append("&p=").Append(port);

        if (!string.IsNullOrWhiteSpace(code))
        {
            builder.Append("&c=").Append(Uri.EscapeDataString(code.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            builder.Append("&n=").Append(Uri.EscapeDataString(name.Trim()));
        }

        return builder.ToString();
    }

    public static bool TryParse(string? value, out LanPairingCandidate candidate, out string error)
    {
        candidate = new LanPairingCandidate(string.Empty, 0, string.Empty, null);
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "二维码内容为空";
            return false;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            error = "二维码内容不是有效链接";
            return false;
        }

        if (!string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase))
        {
            error = "二维码不是 DroidLink 配对码";
            return false;
        }

        if (!string.Equals(uri.Host, HostName, StringComparison.OrdinalIgnoreCase))
        {
            error = "二维码类型不正确";
            return false;
        }

        var parameters = ParseQuery(uri.Query);

        var address = parameters.GetValueOrDefault("h", string.Empty).Trim();
        if (address.Length == 0)
        {
            error = "二维码缺少电脑地址";
            return false;
        }

        if (!int.TryParse(parameters.GetValueOrDefault("p"), out var port) || port is < 1 or > 65535)
        {
            error = "二维码中的端口无效";
            return false;
        }

        var code = parameters.GetValueOrDefault("c", string.Empty).Trim();
        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            error = "二维码中的配对码无效";
            return false;
        }

        var name = parameters.GetValueOrDefault("n");
        candidate = new LanPairingCandidate(
            address,
            port,
            code,
            string.IsNullOrWhiteSpace(name) ? null : name.Trim());

        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var text = query.TrimStart('?');

        foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = WebUtility.UrlDecode(pair[..separator]);
            var value = WebUtility.UrlDecode(pair[(separator + 1)..]);
            result[key] = value;
        }

        return result;
    }
}
