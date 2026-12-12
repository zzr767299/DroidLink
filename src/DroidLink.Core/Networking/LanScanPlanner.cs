using System.Net;
using System.Net.Sockets;

namespace DroidLink.Core.Networking;

/// <summary>
/// 根据本机地址推算需要探测的主机列表。
/// 大于 /24 的网络只扫描本机所在的 /24，避免在办公网扫描失控。
/// </summary>
public static class LanScanPlanner
{
    /// <summary>单次扫描最多探测的主机数。</summary>
    public const int MaxHosts = 254;

    /// <summary>返回待探测的主机地址（不含网络地址、广播地址与本机）。</summary>
    public static IReadOnlyList<IPAddress> BuildHostList(IPAddress localAddress, int prefixLength)
    {
        ArgumentNullException.ThrowIfNull(localAddress);

        if (localAddress.AddressFamily != AddressFamily.InterNetwork)
        {
            return Array.Empty<IPAddress>();
        }

        if (prefixLength is < 1 or > 30)
        {
            return Array.Empty<IPAddress>();
        }

        var effectivePrefix = Math.Max(prefixLength, 24);
        var local = ToUInt32(localAddress);
        var mask = ~(uint.MaxValue >> effectivePrefix);
        var network = local & mask;
        var broadcast = network | ~mask;

        var hosts = new List<IPAddress>();
        for (var value = network + 1; value < broadcast && hosts.Count < MaxHosts; value++)
        {
            if (value == local)
            {
                continue;
            }

            hosts.Add(FromUInt32(value));
        }

        return hosts;
    }

    private static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) |
               ((uint)bytes[1] << 16) |
               ((uint)bytes[2] << 8) |
               bytes[3];
    }

    private static IPAddress FromUInt32(uint value) =>
        new(new[]
        {
            (byte)(value >> 24),
            (byte)(value >> 16),
            (byte)(value >> 8),
            (byte)value
        });
}
