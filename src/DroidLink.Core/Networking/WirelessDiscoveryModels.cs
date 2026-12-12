namespace DroidLink.Core.Networking;

/// <summary>无线端点的发现来源。</summary>
public enum WirelessDiscoverySource
{
    /// <summary>手机“无线调试”广播的连接端口（_adb-tls-connect）。</summary>
    MdnsConnect,

    /// <summary>手机“无线调试”广播的配对端口（_adb-tls-pairing）。</summary>
    MdnsPairing,

    /// <summary>曾经成功连接过、被客户端记住的端点。</summary>
    KnownEndpoint,

    /// <summary>局域网端口扫描发现的可疑端点。</summary>
    LanScan
}

/// <summary>一次发现得到的无线端点，不包含任何推断出的设备信息。</summary>
public sealed record DiscoveredWirelessEndpoint(
    WirelessEndpoint Endpoint,
    WirelessDiscoverySource Source,
    string? ServiceName = null)
{
    public bool IsPairingPort => Source == WirelessDiscoverySource.MdnsPairing;

    public string SourceLabel => Source switch
    {
        WirelessDiscoverySource.MdnsConnect => "mDNS 广播",
        WirelessDiscoverySource.MdnsPairing => "配对端口",
        WirelessDiscoverySource.KnownEndpoint => "最近连接",
        WirelessDiscoverySource.LanScan => "局域网扫描",
        _ => "未知来源"
    };
}

/// <summary>本机的一块局域网接口（IPv4）。</summary>
public readonly record struct LocalNetwork(string Name, System.Net.IPAddress Address, int PrefixLength, bool IsWifiDirect = false);
