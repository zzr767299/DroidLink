using DroidLink.Core.Configuration;
using DroidLink.Infrastructure.Configuration;

namespace DroidLink.Infrastructure.Tests;

public sealed class JsonAppSettingsServiceTests
{
    [Fact]
    public async Task SaveAndLoad_RoundTripsNormalizedValues()
    {
        using var temp = new TempDirectory();
        var file = temp.File("settings.json");
        var service = new JsonAppSettingsService(file, TestLogger.Create());

        await service.SaveAsync(new AppSettings
        {
            AdbPath = "  \"C:\\Android\\adb.exe\"  ",
            AutoStartHotspot = false,
            AutoRefreshDevices = false,
            DeviceRefreshIntervalSeconds = 5,
            DefaultDownloadDirectory = temp.DirectoryPath,
            LogLevel = "debug",
            Theme = "Light"
        });

        Assert.True(File.Exists(file));

        var reloaded = new JsonAppSettingsService(file, TestLogger.Create());
        var settings = await reloaded.LoadAsync();

        Assert.Equal("C:\\Android\\adb.exe", settings.AdbPath);
        Assert.False(settings.AutoStartHotspot);
        Assert.False(settings.AutoRefreshDevices);
        Assert.Equal(5, settings.DeviceRefreshIntervalSeconds);
        Assert.Equal(temp.DirectoryPath, settings.DefaultDownloadDirectory);
        Assert.Equal("Debug", settings.LogLevel);
        Assert.Equal(AppSettings.DarkTheme, settings.Theme);
        Assert.Null(reloaded.LastError);
    }

    [Fact]
    public async Task Save_WritesCamelCaseJson()
    {
        using var temp = new TempDirectory();
        var file = temp.File("settings.json");
        var service = new JsonAppSettingsService(file, TestLogger.Create());

        await service.SaveAsync(new AppSettings { AdbPath = "adb.exe" });

        var json = await File.ReadAllTextAsync(file);

        Assert.Contains("\"adbPath\"", json);
        Assert.Contains("\"deviceRefreshIntervalSeconds\"", json);
    }

    [Fact]
    public async Task Load_ReturnsDefaults_WhenFileMissing()
    {
        using var temp = new TempDirectory();
        var service = new JsonAppSettingsService(temp.File("settings.json"), TestLogger.Create());

        var settings = await service.LoadAsync();

        Assert.Equal(AppSettings.DefaultLogLevel, settings.LogLevel);
        Assert.Equal(AppSettings.DarkTheme, settings.Theme);
        Assert.Null(service.LastError);
    }

    [Fact]
    public async Task Load_BacksUpCorruptFile_AndFallsBackToDefaults()
    {
        using var temp = new TempDirectory();
        var file = temp.File("settings.json");
        await File.WriteAllTextAsync(file, "{ this is not valid json");

        var service = new JsonAppSettingsService(file, TestLogger.Create());
        var settings = await service.LoadAsync();

        Assert.False(string.IsNullOrWhiteSpace(service.LastError));
        Assert.Equal(AppSettings.DefaultLogLevel, settings.LogLevel);
        Assert.Single(Directory.GetFiles(temp.DirectoryPath, "settings.json.corrupt-*"));
    }

    [Fact]
    public async Task Save_ClampsOutOfRangeInterval()
    {
        using var temp = new TempDirectory();
        var file = temp.File("settings.json");
        var service = new JsonAppSettingsService(file, TestLogger.Create());

        await service.SaveAsync(new AppSettings { DeviceRefreshIntervalSeconds = 999 });

        var reloaded = await new JsonAppSettingsService(file, TestLogger.Create()).LoadAsync();
        Assert.Equal(60, reloaded.DeviceRefreshIntervalSeconds);
    }
}
