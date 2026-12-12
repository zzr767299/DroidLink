using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using DroidLink.Core.Networking;
using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class AdbServiceTests
{
    private const string DevicesOutput = """
                                         List of devices attached
                                         emulator-5554 device product:sdk_gphone64_x86_64 model:sdk_gphone64_x86_64 device:emu64xa transport_id:4
                                         """;

    private const string ListingOutput = """
                                         total 16
                                         drwxrwx--x 4 root sdcard_rw 4096 2025-11-02 22:31 Download
                                         -rw-rw---- 1 u0_a123 sdcard_rw 1234 2025-11-02 22:31 my file.txt
                                         """;

    [Fact]
    public async Task GetAvailability_ReportsResolvedAdbAndVersion()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out _);

        var availability = await service.GetAvailabilityAsync();

        Assert.True(availability.IsAvailable);
        Assert.Equal(temp.File("adb.exe"), availability.AdbPath);
        Assert.Contains("1.0.41", availability.Version);
    }

    [Fact]
    public async Task GetDevices_ParsesRealAdbOutput()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var devices = await service.GetDevicesAsync();

        var device = Assert.Single(devices);
        Assert.Equal("emulator-5554", device.Serial);
        Assert.Equal(DeviceConnectionState.Online, device.State);
        Assert.Equal(DeviceConnectionType.Emulator, device.ConnectionType);
        Assert.Contains(runner.Invocations, call =>
            call.Arguments.Contains("devices") && call.Arguments.Contains("-l"));
    }

    [Fact]
    public async Task InstallApk_BuildsAdbArgumentsAndSucceeds()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);
        var apk = temp.File("app.apk");
        await File.WriteAllBytesAsync(apk, new byte[8]);

        var result = await service.InstallApkAsync(
            "emulator-5554",
            apk,
            new ApkInstallOptions());

        Assert.True(result.Success);
        Assert.Equal("安装成功", result.Message);

        var call = Assert.Single(runner.Invocations, invocation =>
            invocation.Arguments.Contains("install"));
        Assert.Equal(
            new[] { "-s", "emulator-5554", "install", "-r", apk },
            call.Arguments);
    }

    [Fact]
    public async Task InstallApk_TranslatesKnownFailureCode()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("install")
                ? new ProcessResult(1, string.Empty, "Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]")
                : DefaultHandler(args),
            out _);

        var apk = temp.File("app.apk");
        await File.WriteAllBytesAsync(apk, new byte[8]);

        var result = await service.InstallApkAsync(
            "emulator-5554",
            apk,
            new ApkInstallOptions());

        Assert.False(result.Success);
        Assert.Contains("存储空间不足", result.Message);
        Assert.Contains("INSTALL_FAILED_INSUFFICIENT_STORAGE", result.Message);
    }

    [Fact]
    public async Task InstallApk_RejectsInvalidLocalFileWithoutRunningAdb()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.InstallApkAsync(
            "emulator-5554",
            temp.File("missing.apk"),
            new ApkInstallOptions());

        Assert.False(result.Success);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task AlreadyConnectedButOffline_IsNotSuccess()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, args => args.Contains("get-state")
            ? new ProcessResult(1, "", "error: device offline")
            : args.Contains("connect") ? new ProcessResult(0, "already connected to 192.168.137.1:47800", "")
            : DefaultHandler(args), out _);
        var result = await service.ConnectAsync("192.168.137.1:47800");
        Assert.False(result.Success);
        Assert.Contains("ADB 未就绪", result.Message);
    }

    [Fact]
    public async Task Connect_Success_ReturnsAdbEndpoint()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.ConnectAsync("192.168.1.5:5555");

        Assert.True(result.Success);
        var call = Assert.Single(runner.Invocations, invocation =>
            invocation.Arguments.Contains("connect"));
        Assert.Equal(new[] { "connect", "192.168.1.5:5555" }, call.Arguments);
    }

    [Fact]
    public async Task Pair_RejectsInvalidCodeBeforeRunningAdb()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.PairAsync("192.168.1.5:5555", "12");

        Assert.False(result.Success);
        Assert.Contains("配对码", result.Message);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Pair_ReportsSuccessFromAdbOutput()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.PairAsync("192.168.1.5:5555", "123456");

        Assert.True(result.Success);
        var call = Assert.Single(runner.Invocations, invocation =>
            invocation.Arguments.Contains("pair"));
        Assert.Equal(new[] { "pair", "192.168.1.5:5555", "123456" }, call.Arguments);
    }

    [Fact]
    public async Task Disconnect_RejectsUsbDevice()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.DisconnectAsync("R58M123456");

        Assert.False(result.Success);
        Assert.Contains("USB", result.Message);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task PushFile_RejectsMissingLocalFile()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.PushFileAsync(
            "emulator-5554",
            temp.File("missing.txt"),
            "/sdcard/Download");

        Assert.False(result.Success);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task RestartServer_InvokesKillAndStart()
    {
        using var temp = new TempDirectory();
        var service = CreateService(temp, DefaultHandler, out var runner);

        var result = await service.RestartServerAsync();

        Assert.True(result.Success);
        Assert.Contains("已重启", result.Message);
        Assert.Contains(runner.Invocations, call => call.Arguments.Contains("kill-server"));
        Assert.Contains(runner.Invocations, call => call.Arguments.Contains("start-server"));
    }

    [Fact]
    public async Task InstallApk_ReportsStreamingProgress()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("install")
                ? new ProcessResult(0, "Success", string.Empty)
                : DefaultHandler(args),
            out _,
            args => args.Contains("install")
                ? new[] { "Performing Streamed Install", "Success" }
                : Array.Empty<string>());

        var apk = temp.File("app.apk");
        await File.WriteAllBytesAsync(apk, new byte[8]);
        var progress = new RecordingProgress<AdbOperationProgress>();

        var result = await service.InstallApkAsync(
            "emulator-5554",
            apk,
            new ApkInstallOptions(),
            progress);

        Assert.True(result.Success);
        Assert.Contains(progress.Values, item =>
            item.Message.Contains("流式", StringComparison.Ordinal));
        Assert.Contains(progress.Values, item => item.Percent == 100);
    }

    [Fact]
    public async Task PushFile_ReportsPercentAndBytes()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            DefaultHandler,
            out _,
            args => args.Contains("push")
                ? new[]
                {
                    "[ 10%] /sdcard/Download/app.bin",
                    "[ 55%] /sdcard/Download/app.bin",
                    "[100%] /sdcard/Download/app.bin"
                }
                : Array.Empty<string>());

        var localFile = temp.File("app.bin");
        await File.WriteAllBytesAsync(localFile, new byte[100]);
        var progress = new RecordingProgress<AdbOperationProgress>();

        var result = await service.PushFileAsync(
            "emulator-5554",
            localFile,
            "/sdcard/Download",
            progress);

        Assert.True(result.Success);
        Assert.Contains(progress.Values, item =>
            item.Percent == 55 &&
            item.BytesTransferred == 55 &&
            item.TotalBytes == 100);
        Assert.Contains(progress.Values, item => item.Percent == 100);
    }

    [Fact]
    public async Task PullFile_ReportsPercentProgress()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            DefaultHandler,
            out _,
            args => args.Contains("pull")
                ? new[] { "[ 42%] /sdcard/Download/app.bin", "[100%] /sdcard/Download/app.bin" }
                : Array.Empty<string>());

        var progress = new RecordingProgress<AdbOperationProgress>();
        var localDirectory = temp.File("downloads");

        var result = await service.PullFileAsync(
            "emulator-5554",
            "/sdcard/Download/app.bin",
            localDirectory,
            progress);

        Assert.True(result.Success);
        Assert.Contains(progress.Values, item => item.Percent == 42);
        Assert.Contains(progress.Values, item => item.Percent == 100);
    }

    [Fact]
    public async Task InstallApk_Canceled_ReturnsCanceledMessage()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("install")
                ? new ProcessResult(-1, string.Empty, "命令已取消", Canceled: true)
                : DefaultHandler(args),
            out _);

        var apk = temp.File("app.apk");
        await File.WriteAllBytesAsync(apk, new byte[8]);

        var result = await service.InstallApkAsync(
            "emulator-5554",
            apk,
            new ApkInstallOptions());

        Assert.False(result.Success);
        Assert.Contains("取消", result.Message);
    }

    [Fact]
    public async Task ListDirectory_QuotesPathAndParsesEntries()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("shell")
                ? new ProcessResult(0, ListingOutput, string.Empty)
                : DefaultHandler(args),
            out var runner);

        var result = await service.ListDirectoryAsync("emulator-5554", "/sdcard/My Folder");

        Assert.True(result.Success);
        Assert.Equal(2, result.Entries.Count);
        Assert.Contains(result.Entries, entry =>
            entry.Name == "my file.txt" &&
            entry.FullPath == "/sdcard/My Folder/my file.txt");

        var call = Assert.Single(runner.Invocations, invocation =>
            invocation.Arguments.Contains("shell"));
        Assert.Equal("ls -la '/sdcard/My Folder/'", call.Arguments[^1]);
    }

    [Fact]
    public async Task ListPhotos_QuotesPathAndFiltersImages()
    {
        const string findOutput = """
                                  /sdcard/DCIM/Camera Roll/a.jpg
                                  /sdcard/DCIM/Camera Roll/b.png
                                  /sdcard/DCIM/notes.txt
                                  """;

        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("shell")
                ? new ProcessResult(0, findOutput, string.Empty)
                : DefaultHandler(args),
            out var runner);

        var photos = await service.ListPhotosAsync("emulator-5554", "/sdcard/DCIM/Camera Roll");

        Assert.Equal(2, photos.Count);
        var call = Assert.Single(runner.Invocations, invocation =>
            invocation.Arguments.Contains("shell"));
        Assert.Equal("find '/sdcard/DCIM/Camera Roll' -type f", call.Arguments[^1]);
    }

    [Fact]
    public async Task DiscoverMdnsServices_ParsesAdvertisedPorts()
    {
        using var temp = new TempDirectory();
        const string output =
            "List of discovered mdns services\n" +
            "adb-R58M12345-abc\t_adb-tls-connect._tcp\t192.168.1.5:37123\n" +
            "adb-R58M12345-def\t_adb-tls-pairing._tcp\t192.168.1.5:41235";

        var service = CreateService(
            temp,
            args => args.Contains("mdns")
                ? new ProcessResult(0, output, string.Empty)
                : DefaultHandler(args),
            out var runner);

        var endpoints = await service.DiscoverMdnsServicesAsync();

        Assert.Equal(2, endpoints.Count);
        Assert.Contains(endpoints, item =>
            item.Source == WirelessDiscoverySource.MdnsConnect && item.Endpoint.Port == 37123);
        Assert.Contains(endpoints, item =>
            item.Source == WirelessDiscoverySource.MdnsPairing && item.Endpoint.Port == 41235);
        Assert.Contains(runner.Invocations, call =>
            call.Arguments.Contains("mdns") && call.Arguments.Contains("services"));
    }

    [Fact]
    public async Task DiscoverMdnsServices_ReturnsEmptyWhenAdbFails()
    {
        using var temp = new TempDirectory();
        var service = CreateService(
            temp,
            args => args.Contains("mdns")
                ? new ProcessResult(1, string.Empty, "error: unknown command")
                : DefaultHandler(args),
            out _);

        var endpoints = await service.DiscoverMdnsServicesAsync();

        Assert.Empty(endpoints);
    }

    private static AdbService CreateService(
        TempDirectory temp,
        Func<IReadOnlyList<string>, ProcessResult> handler,
        out ScriptedProcessRunner runner,
        Func<IReadOnlyList<string>, IReadOnlyList<string>>? segmentsFactory = null)
    {
        var adbPath = temp.File("adb.exe");
        File.WriteAllText(adbPath, "stub");

        var settings = new FakeSettingsService();
        settings.Current.AdbPath = adbPath;

        runner = new ScriptedProcessRunner((_, arguments) => handler(arguments), segmentsFactory);
        return new AdbService(runner, settings, new RecordingOperationLog());
    }

    private static ProcessResult DefaultHandler(IReadOnlyList<string> args)
    {
        if (args.Contains("version"))
        {
            return new ProcessResult(0, "Android Debug Bridge version 1.0.41", string.Empty);
        }

        if (args.Contains("devices"))
        {
            return new ProcessResult(0, DevicesOutput, string.Empty);
        }

        if (args.Contains("install"))
        {
            return new ProcessResult(0, "Performing Streamed Install\nSuccess", string.Empty);
        }

        if (args.Contains("get-state"))
            return new ProcessResult(0, "device", string.Empty);

        if (args.Contains("connect"))
        {
            return new ProcessResult(0, "connected to 192.168.1.5:5555", string.Empty);
        }

        if (args.Contains("pair"))
        {
            return new ProcessResult(0, "Successfully paired to 192.168.1.5:5555", string.Empty);
        }

        if (args.Contains("push"))
        {
            return new ProcessResult(0, "1 file pushed", string.Empty);
        }

        if (args.Contains("pull"))
        {
            return new ProcessResult(0, "1 file pulled", string.Empty);
        }

        return new ProcessResult(0, string.Empty, string.Empty);
    }
}
