using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Networking;

namespace DroidLink.Infrastructure.Networking;

/// <summary>枚举已启用的 IPv4 局域网接口，排除回环与 169.254 链路本地地址。</summary>
public sealed class LocalNetworkProvider : ILocalNetworkProvider
{
    private static readonly string[] IgnoredInterfaceHints =
    {
        "loopback", "pseudo", "virtual", "vmware", "vbox", "hyper-v", "bluetooth"
    };

    public IReadOnlyList<LocalNetwork> GetLocalNetworks()
    {
        var result = new List<LocalNetwork>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            // Windows 移动热点使用 Wi-Fi Direct 虚拟网卡，手机连热点时需要该地址。
            var wifiDirect = nic.Description.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase);
            if (!wifiDirect &&
                (IsIgnored(nic.Name) || IsIgnored(nic.Description)))
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork ||
                    IPAddress.IsLoopback(unicast.Address) ||
                    unicast.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                {
                    continue;
                }

                result.Add(new LocalNetwork(nic.Name, unicast.Address, unicast.PrefixLength, wifiDirect));
            }
        }

        return result.OrderByDescending(n => n.IsWifiDirect).ToArray();
    }

    private static bool IsIgnored(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return IgnoredInterfaceHints.Any(hint =>
            text.Contains(hint, StringComparison.OrdinalIgnoreCase));
    }
}
