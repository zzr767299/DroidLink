using DroidLink.Core.Networking;

namespace DroidLink.Core.Configuration;

/// <summary>
/// 一次成功连接过的无线端点，持久化在设置文件中，用于“一键重连”。
/// </summary>
public sealed class KnownWirelessEndpoint
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = WirelessEndpoint.DefaultPort;

    /// <summary>连接成功时读取到的设备名称，可能为空。</summary>
    public string Label { get; set; } = string.Empty;

    public DateTimeOffset LastConnectedAt { get; set; }

    public WirelessEndpoint ToEndpoint() => new(Host, Port);

    public string Address => new WirelessEndpoint(Host, Port).ToString();

    public string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? Address : Label.Trim();

    public KnownWirelessEndpoint Clone() => new()
    {
        Host = Host,
        Port = Port,
        Label = Label,
        LastConnectedAt = LastConnectedAt
    };
}
