using DroidLink.Core.Models;
using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class AdbDevicesParserTests
{
    [Fact]
    public void Parse_ReadsUsbAndWirelessDevices()
    {
        const string output = """
                              List of devices attached
                              emulator-5554          device product:sdk_gphone64_x86_64 model:sdk_gphone64_x86_64 device:emu64xa transport_id:4
                              192.168.1.5:5555       offline product:panther model:Pixel_7 device:panther transport_id:2
                              R58M123456             unauthorized usb:1-1 transport_id:3
                              """;

        var devices = AdbDevicesParser.Parse(output);

        Assert.Equal(3, devices.Count);

        var emulator = devices[0];
        Assert.Equal("emulator-5554", emulator.Serial);
        Assert.Equal(DeviceConnectionState.Online, emulator.State);
        Assert.Equal(DeviceConnectionType.Emulator, emulator.ConnectionType);
        Assert.Equal("sdk_gphone64_x86_64", emulator.Model);
        Assert.Equal("emu64xa", emulator.Device);
        Assert.Equal("4", emulator.TransportId);

        var wireless = devices[1];
        Assert.Equal(DeviceConnectionState.Offline, wireless.State);
        Assert.Equal(DeviceConnectionType.Wireless, wireless.ConnectionType);
        Assert.Equal("Pixel 7", wireless.DisplayName);

        var unauthorized = devices[2];
        Assert.Equal(DeviceConnectionState.Unauthorized, unauthorized.State);
        Assert.Equal(DeviceConnectionType.Usb, unauthorized.ConnectionType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("List of devices attached")]
    [InlineData("adb server version (41) doesn't match this client (40); killing...\n* daemon started successfully")]
    public void Parse_ReturnsEmpty_ForNoDevices(string? output)
    {
        var devices = AdbDevicesParser.Parse(output);

        Assert.Empty(devices);
    }

    [Fact]
    public void Parse_IgnoresUnknownStateLines()
    {
        const string output = """
                              List of devices attached
                              ABC device product:demo model:Demo_Device device:demo transport_id:1
                              odd-line without-state
                              """;

        var devices = AdbDevicesParser.Parse(output);

        var device = Assert.Single(devices);
        Assert.Equal("ABC", device.Serial);
        Assert.Equal("Demo Device", device.DisplayName);
    }

    [Fact]
    public void Parse_HandlesCarriageReturnsAndExtraWhitespace()
    {
        const string output = "List of devices attached\r\n  XYZ   device   model:Test_Phone  \r\n";

        var devices = AdbDevicesParser.Parse(output);

        var device = Assert.Single(devices);
        Assert.Equal("XYZ", device.Serial);
        Assert.Equal("Test Phone", device.DisplayName);
    }
}
