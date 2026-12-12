namespace DroidLink.Core.Models;

/// <summary>ADB 报告的设备状态。</summary>
public enum DeviceConnectionState
{
    Unknown,
    Offline,
    Unauthorized,
    Connecting,
    Online
}

public enum DeviceConnectionType
{
    Unknown,
    Usb,
    Wireless,
    Emulator
}

/// <summary>一台通过 ADB 暴露的 Android 设备。</summary>
public sealed record DeviceInfo
{
    public required string Serial { get; init; }

    public string? Model { get; init; }

    public string? Product { get; init; }

    public string? Device { get; init; }

    public string? TransportId { get; init; }

    public DeviceConnectionState State { get; init; } = DeviceConnectionState.Unknown;

    public DeviceConnectionType ConnectionType { get; init; } = DeviceConnectionType.Unknown;

    public bool IsOnline => State == DeviceConnectionState.Online;

    public bool IsWireless => ConnectionType == DeviceConnectionType.Wireless;

    public string DisplayName
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Model))
            {
                return Serial;
            }

            return Model.Replace('_', ' ').Trim();
        }
    }
}
