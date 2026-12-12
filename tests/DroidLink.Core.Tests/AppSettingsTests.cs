using DroidLink.Core.Configuration;

namespace DroidLink.Core.Tests;

public sealed class AppSettingsTests
{
    [Fact]
    public void Defaults_AreUsable()
    {
        var settings = new AppSettings().Normalize();

        Assert.Equal(AppSettings.DarkTheme, settings.Theme);
        Assert.Equal(AppSettings.DefaultLogLevel, settings.LogLevel);
        Assert.True(settings.AutoStartHotspot);
        Assert.True(settings.AutoRefreshDevices);
        Assert.InRange(settings.DeviceRefreshIntervalSeconds, 1, 60);
        Assert.False(string.IsNullOrWhiteSpace(settings.DefaultDownloadDirectory));
        Assert.EndsWith("DroidLink", settings.DefaultDownloadDirectory, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-10, 1)]
    [InlineData(5, 5)]
    [InlineData(100, 60)]
    public void Normalize_ClampsRefreshInterval(int input, int expected)
    {
        var settings = new AppSettings { DeviceRefreshIntervalSeconds = input };

        settings.Normalize();

        Assert.Equal(expected, settings.DeviceRefreshIntervalSeconds);
    }

    [Fact]
    public void Normalize_TrimsAdbPathAndQuotes()
    {
        var settings = new AppSettings { AdbPath = "  \"C:\\Android\\platform-tools\\adb.exe\"  " };

        settings.Normalize();

        Assert.Equal("C:\\Android\\platform-tools\\adb.exe", settings.AdbPath);
    }

    [Fact]
    public void Normalize_FallsBackForUnknownLogLevelAndTheme()
    {
        var settings = new AppSettings { LogLevel = "Trace", Theme = "Light" };

        settings.Normalize();

        Assert.Equal(AppSettings.DefaultLogLevel, settings.LogLevel);
        Assert.Equal(AppSettings.DarkTheme, settings.Theme);
    }

    [Fact]
    public void Normalize_AcceptsLogLevelCaseInsensitively()
    {
        var settings = new AppSettings { LogLevel = "warning" };

        settings.Normalize();

        Assert.Equal("Warning", settings.LogLevel);
    }

    [Fact]
    public void Normalize_RestoresDefaultDownloadDirectory_WhenBlank()
    {
        var settings = new AppSettings { DefaultDownloadDirectory = "   " };

        settings.Normalize();

        Assert.Equal(AppSettings.GetDefaultDownloadDirectory(), settings.DefaultDownloadDirectory);
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var original = new AppSettings { AdbPath = "a" };

        var clone = original.Clone();
        clone.AdbPath = "b";

        Assert.Equal("a", original.AdbPath);
        Assert.Equal("b", clone.AdbPath);
    }

    [Fact]
    public void Clone_DoesNotShareKnownEndpointList()
    {
        var original = new AppSettings();
        original.KnownWirelessEndpoints.Add(new KnownWirelessEndpoint
        {
            Host = "192.168.1.10",
            Port = 5555,
            Label = "手机",
            LastConnectedAt = DateTimeOffset.Now
        });

        var clone = original.Clone();
        clone.KnownWirelessEndpoints[0].Label = "改名";
        clone.KnownWirelessEndpoints.Add(new KnownWirelessEndpoint { Host = "192.168.1.11", Port = 5555 });

        Assert.Single(original.KnownWirelessEndpoints);
        Assert.Equal("手机", original.KnownWirelessEndpoints[0].Label);
    }

    [Fact]
    public void Normalize_CleansKnownEndpoints()
    {
        var settings = new AppSettings
        {
            KnownWirelessEndpoints = new List<KnownWirelessEndpoint>
            {
                new() { Host = " 192.168.1.10 ", Port = 5555, Label = "A", LastConnectedAt = DateTimeOffset.Now },
                new() { Host = "192.168.1.10", Port = 5555, Label = "B", LastConnectedAt = DateTimeOffset.Now },
                new() { Host = string.Empty, Port = 5555 },
                new() { Host = "192.168.1.12", Port = 0 }
            }
        };

        settings.Normalize();

        var endpoint = Assert.Single(settings.KnownWirelessEndpoints);
        Assert.Equal("192.168.1.10", endpoint.Host);
        Assert.Equal(5555, endpoint.Port);
    }
}
