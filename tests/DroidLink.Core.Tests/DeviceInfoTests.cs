using DroidLink.Core.Models;

namespace DroidLink.Core.Tests;

public sealed class DeviceInfoTests
{
    [Fact]
    public void DisplayName_ReplacesUnderscores()
    {
        var device = new DeviceInfo
        {
            Serial = "emulator-5554",
            Model = "sdk_gphone64_x86_64"
        };

        Assert.Equal("sdk gphone64 x86 64", device.DisplayName);
    }

    [Fact]
    public void DisplayName_FallsBackToSerial_WhenModelMissing()
    {
        var device = new DeviceInfo { Serial = "192.168.1.5:5555" };

        Assert.Equal("192.168.1.5:5555", device.DisplayName);
    }

    [Fact]
    public void IsOnline_ReflectsState()
    {
        var device = new DeviceInfo
        {
            Serial = "serial",
            State = DeviceConnectionState.Online
        };

        Assert.True(device.IsOnline);
    }
}
