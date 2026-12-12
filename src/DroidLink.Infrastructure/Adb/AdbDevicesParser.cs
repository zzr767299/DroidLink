using DroidLink.Core.Models;

namespace DroidLink.Infrastructure.Adb;

/// <summary>解析 `adb devices -l` 的文本输出。</summary>
public static class AdbDevicesParser
{
    private static readonly HashSet<string> KnownStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "device",
        "offline",
        "unauthorized",
        "connecting",
        "recovery",
        "sideload",
        "bootloader"
    };

    public static IReadOnlyList<DeviceInfo> Parse(string? output)
    {
        var devices = new List<DeviceInfo>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return devices;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 ||
                line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith('*'))
            {
                continue;
            }

            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !KnownStates.Contains(parts[1]))
            {
                continue;
            }

            string? model = null;
            string? product = null;
            string? device = null;
            string? transportId = null;

            for (var index = 2; index < parts.Length; index++)
            {
                var pair = parts[index].Split(':', 2);
                if (pair.Length != 2)
                {
                    continue;
                }

                switch (pair[0])
                {
                    case "model":
                        model = pair[1];
                        break;
                    case "product":
                        product = pair[1];
                        break;
                    case "device":
                        device = pair[1];
                        break;
                    case "transport_id":
                        transportId = pair[1];
                        break;
                }
            }

            var serial = parts[0];
            devices.Add(new DeviceInfo
            {
                Serial = serial,
                Model = model,
                Product = product,
                Device = device,
                TransportId = transportId,
                State = MapState(parts[1]),
                ConnectionType = DetectConnectionType(serial)
            });
        }

        return devices;
    }

    private static DeviceConnectionState MapState(string state) => state.ToLowerInvariant() switch
    {
        "device" => DeviceConnectionState.Online,
        "offline" => DeviceConnectionState.Offline,
        "unauthorized" => DeviceConnectionState.Unauthorized,
        "connecting" => DeviceConnectionState.Connecting,
        _ => DeviceConnectionState.Unknown
    };

    private static DeviceConnectionType DetectConnectionType(string serial)
    {
        if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
        {
            return DeviceConnectionType.Emulator;
        }

        if (serial.Contains(':', StringComparison.Ordinal))
        {
            return DeviceConnectionType.Wireless;
        }

        return DeviceConnectionType.Usb;
    }
}
