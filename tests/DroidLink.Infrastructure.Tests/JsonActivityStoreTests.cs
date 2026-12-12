using DroidLink.Core.Models;
using DroidLink.Infrastructure.History;

namespace DroidLink.Infrastructure.Tests;

public sealed class JsonActivityStoreTests
{
    [Fact]
    public async Task AddAndReload_PersistsNewestFirst()
    {
        using var temp = new TempDirectory();
        var file = temp.File("activity.json");
        var store = new JsonActivityStore(file, TestLogger.Create());

        await store.AddApkInstallAsync(CreateInstall("first.apk"));
        await store.AddApkInstallAsync(CreateInstall("second.apk"));
        await store.AddTransferAsync(new FileTransferRecord
        {
            Direction = TransferDirection.Upload,
            FileName = "photo.jpg",
            SourcePath = "C:\\data\\photo.jpg",
            DestinationPath = "/sdcard/Download/photo.jpg",
            Success = true,
            SizeBytes = 1024
        });

        var installs = await store.GetApkInstallsAsync();
        var transfers = await store.GetTransfersAsync();

        Assert.Equal(2, installs.Count);
        Assert.Equal("second.apk", installs[0].FileName);
        Assert.Equal("first.apk", installs[1].FileName);
        Assert.Single(transfers);

        var reloaded = new JsonActivityStore(file, TestLogger.Create());
        Assert.Equal(2, (await reloaded.GetApkInstallsAsync()).Count);
        Assert.Single(await reloaded.GetTransfersAsync());
    }

    [Fact]
    public async Task Add_TrimsToConfiguredCapacity()
    {
        using var temp = new TempDirectory();
        var file = temp.File("activity.json");
        var store = new JsonActivityStore(file, TestLogger.Create(), capacity: 2);

        await store.AddApkInstallAsync(CreateInstall("one.apk"));
        await store.AddApkInstallAsync(CreateInstall("two.apk"));
        await store.AddApkInstallAsync(CreateInstall("three.apk"));

        var installs = await store.GetApkInstallsAsync();

        Assert.Equal(2, installs.Count);
        Assert.Equal("three.apk", installs[0].FileName);
        Assert.Equal("two.apk", installs[1].FileName);
    }

    [Fact]
    public async Task Clear_RemovesAllRecords()
    {
        using var temp = new TempDirectory();
        var store = new JsonActivityStore(temp.File("activity.json"), TestLogger.Create());
        await store.AddApkInstallAsync(CreateInstall("one.apk"));

        await store.ClearAsync();

        Assert.Empty(await store.GetApkInstallsAsync());
        Assert.Empty(await store.GetTransfersAsync());
    }

    [Fact]
    public async Task Load_ReturnsEmpty_WhenFileCorrupt()
    {
        using var temp = new TempDirectory();
        var file = temp.File("activity.json");
        await File.WriteAllTextAsync(file, "[not-json]");

        var store = new JsonActivityStore(file, TestLogger.Create());

        Assert.Empty(await store.GetApkInstallsAsync());
        Assert.Single(Directory.GetFiles(temp.DirectoryPath, "activity.json.corrupt-*"));
    }

    private static ApkInstallRecord CreateInstall(string fileName) => new()
    {
        FileName = fileName,
        FilePath = $"C:\\apk\\{fileName}",
        DeviceSerial = "emulator-5554",
        DeviceName = "sdk gphone64 x86 64",
        Success = true,
        Message = "安装成功"
    };
}
