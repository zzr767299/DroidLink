using System.Collections.Concurrent;
using System.Globalization;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using DroidLink.Core.Networking;
using DroidLink.Core.Validation;

namespace DroidLink.Infrastructure.Adb;

/// <summary>
/// Google ADB 的进程级适配器。所有命令都通过 adb.exe 执行，不自行实现 ADB 协议。
/// 支持流式进度、取消、同一设备的写操作串行化，以及设备目录浏览。
/// </summary>
public sealed class AdbService : IAdbService
{
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan DevicesTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PairTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan TransferTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ShellTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MdnsTimeout = TimeSpan.FromSeconds(10);

    private static readonly Dictionary<string, string> InstallFailureMessages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["INSTALL_FAILED_ALREADY_EXISTS"] = "应用已存在，请勾选“覆盖安装”",
        ["INSTALL_FAILED_UPDATE_INCOMPATIBLE"] = "签名不一致或已安装不同版本，请先卸载旧版本",
        ["INSTALL_FAILED_INSUFFICIENT_STORAGE"] = "设备存储空间不足",
        ["INSTALL_FAILED_INVALID_APK"] = "APK 文件无效或已损坏",
        ["INSTALL_FAILED_OLDER_SDK"] = "设备 Android 版本低于该应用要求",
        ["INSTALL_FAILED_NEWER_SDK"] = "设备 Android 版本高于该应用支持范围",
        ["INSTALL_FAILED_USER_RESTRICTED"] = "设备限制了应用安装，请开启“USB 安装应用”",
        ["INSTALL_FAILED_VERIFICATION_FAILURE"] = "安装校验失败，请检查设备安全设置",
        ["INSTALL_FAILED_NO_MATCHING_ABIS"] = "设备 CPU 架构与 APK 不匹配",
        ["INSTALL_PARSE_FAILED_NOT_APK"] = "文件不是有效的 APK",
        ["INSTALL_FAILED_VERSION_DOWNGRADE"] = "已安装更高版本，请勾选“允许降级”"
    };

    private static readonly HashSet<string> PhotoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif", ".gif"
    };

    private readonly IProcessRunner _runner;
    private readonly IAppSettingsService _settings;
    private readonly IOperationLog _log;
    private readonly SemaphoreSlim _environmentGate = new(1, 1);
    private readonly object _environmentLock = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _deviceGates = new(StringComparer.Ordinal);

    private AdbAvailability? _cachedAvailability;
    private DateTimeOffset _lastAvailabilityCheck;

    public AdbService(IProcessRunner runner, IAppSettingsService settings, IOperationLog log)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public void InvalidateEnvironment()
    {
        lock (_environmentLock)
        {
            _cachedAvailability = null;
        }
    }

    public async Task<AdbAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var cached = ReadCachedAvailability();
        if (cached is not null)
        {
            return cached;
        }

        await _environmentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cached = ReadCachedAvailability();
            if (cached is not null)
            {
                return cached;
            }

            var result = await ProbeEnvironmentAsync(cancellationToken).ConfigureAwait(false);
            lock (_environmentLock)
            {
                _cachedAvailability = result;
                _lastAvailabilityCheck = DateTimeOffset.UtcNow;
            }

            return result;
        }
        finally
        {
            _environmentGate.Release();
        }
    }

    public async Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            null,
            new[] { "devices", "-l" },
            DevicesTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled)
        {
            return Array.Empty<DeviceInfo>();
        }

        if (!result.Succeeded)
        {
            _log.Write(OperationLogLevel.Debug, "ADB", $"读取设备列表失败：{Summarize(result)}");
            return Array.Empty<DeviceInfo>();
        }

        return AdbDevicesParser.Parse(result.StandardOutput);
    }

    public async Task<OperationResult> RestartServerAsync(CancellationToken cancellationToken = default)
    {
        _log.Write(OperationLogLevel.Information, "ADB", "正在重启 ADB 服务…");

        var kill = await ExecuteAsync(
            null,
            new[] { "kill-server" },
            DevicesTimeout,
            cancellationToken).ConfigureAwait(false);

        if (kill.Canceled)
        {
            return OperationResult.Fail("操作已取消");
        }

        var start = await ExecuteAsync(
            null,
            new[] { "start-server" },
            ConnectTimeout,
            cancellationToken).ConfigureAwait(false);

        InvalidateEnvironment();

        if (start.Canceled)
        {
            return OperationResult.Fail("操作已取消");
        }

        var success = start.Succeeded;
        var detail = FirstLine(start.CombinedOutput) ?? FirstLine(kill.CombinedOutput);
        var message = success
            ? "ADB 服务已重启"
            : $"重启 ADB 服务失败：{detail ?? "ADB 无响应"}";

        _log.Write(
            success ? OperationLogLevel.Information : OperationLogLevel.Error,
            "ADB",
            message);

        return new OperationResult(success, message, start.CombinedOutput);
    }

    public async Task<OperationResult> ConnectAsync(
        string endpoint,
        CancellationToken cancellationToken = default)
    {
        if (!WirelessEndpoint.TryParse(endpoint, out var target, out var error))
        {
            return OperationResult.Fail(error);
        }

        var result = await ExecuteAsync(
            null,
            new[] { "connect", target.ToString() },
            ConnectTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled)
        {
            return OperationResult.Fail("操作已取消");
        }

        var output = result.CombinedOutput.Trim();
        var success = result.Succeeded &&
                      !ContainsFailure(output) &&
                      output.Contains($"connected to {target}", StringComparison.OrdinalIgnoreCase);

        if (success)
        {
            // adb connect can report "already connected" for an offline transport.
            var state = await ExecuteAsync(target.ToString(), new[] { "get-state" },
                ConnectTimeout, cancellationToken).ConfigureAwait(false);
            success = state.Succeeded && state.CombinedOutput.Trim() == "device";
            if (!success)
                output = $"ADB 未就绪（{FirstLine(state.CombinedOutput) ?? "离线"}）。传文件请用手机 DroidLink 扫码，调试请核对手机连接端口。";
        }

        var message = success
            ? $"已连接到 {target}"
            : $"连接失败：{FirstLine(output) ?? "ADB 无响应"}";

        _log.Write(
            success ? OperationLogLevel.Information : OperationLogLevel.Warning,
            "无线连接",
            message);

        return new OperationResult(success, message, output.Length > 0 ? output : null);
    }

    public async Task<OperationResult> PairAsync(
        string endpoint,
        string pairingCode,
        CancellationToken cancellationToken = default)
    {
        if (!WirelessEndpoint.TryParse(endpoint, out var target, out var error))
        {
            return OperationResult.Fail(error);
        }

        var code = pairingCode?.Trim() ?? string.Empty;
        if (code.Length is < 4 or > 8 || !code.All(char.IsDigit))
        {
            return OperationResult.Fail("配对码应为 4 - 8 位数字");
        }

        var result = await ExecuteAsync(
            null,
            new[] { "pair", target.ToString(), code },
            PairTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled)
        {
            return OperationResult.Fail("操作已取消");
        }

        var output = result.CombinedOutput.Trim();
        var success = result.Succeeded &&
                      output.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase);

        var message = success
            ? $"配对成功：{target}"
            : $"配对失败：{FirstLine(output) ?? "请确认配对码与端口是否正确"}";

        _log.Write(
            success ? OperationLogLevel.Information : OperationLogLevel.Warning,
            "无线连接",
            message);

        return new OperationResult(success, message, output.Length > 0 ? output : null);
    }

    public async Task<OperationResult> DisconnectAsync(
        string serial,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return OperationResult.Fail("缺少设备序列号");
        }

        if (!serial.Contains(':', StringComparison.Ordinal))
        {
            return OperationResult.Fail("USB 设备无法通过 ADB 断开，请直接拔出数据线");
        }

        var result = await ExecuteAsync(
            null,
            new[] { "disconnect", serial },
            DevicesTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled)
        {
            return OperationResult.Fail("操作已取消");
        }

        var output = result.CombinedOutput.Trim();
        var success = result.Succeeded &&
                      output.Contains("disconnected", StringComparison.OrdinalIgnoreCase);

        var message = success
            ? $"已断开 {serial}"
            : $"断开失败：{FirstLine(output) ?? "ADB 无响应"}";

        _log.Write(
            success ? OperationLogLevel.Information : OperationLogLevel.Warning,
            "无线连接",
            message);

        return new OperationResult(success, message, output.Length > 0 ? output : null);
    }

    public async Task<IReadOnlyList<DiscoveredWirelessEndpoint>> DiscoverMdnsServicesAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            null,
            new[] { "mdns", "services" },
            MdnsTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled || !result.Succeeded)
        {
            _log.Write(
                OperationLogLevel.Debug,
                "无线发现",
                $"mDNS 服务读取失败：{FirstLine(result.CombinedOutput) ?? "ADB 无响应"}");
            return Array.Empty<DiscoveredWirelessEndpoint>();
        }

        var endpoints = MdnsServicesParser.Parse(result.CombinedOutput);
        _log.Write(
            OperationLogLevel.Information,
            "无线发现",
            endpoints.Count == 0
                ? "mDNS 未发现无线调试服务"
                : $"mDNS 发现 {endpoints.Count} 个无线端点");

        return endpoints;
    }

    public async Task<ApkInstallResult> InstallApkAsync(
        string serial,
        string apkPath,
        ApkInstallOptions options,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var validation = ApkFileValidator.Validate(apkPath);
        if (!validation.IsValid)
        {
            return new ApkInstallResult(false, validation.Error!, serial);
        }

        if (string.IsNullOrWhiteSpace(serial))
        {
            return new ApkInstallResult(false, "请先选择一台在线设备", serial);
        }

        progress?.Report(AdbOperationProgress.Stage("正在等待设备空闲…"));
        var gate = await TryAcquireDeviceAsync(serial, cancellationToken).ConfigureAwait(false);
        if (gate is null)
        {
            progress?.Report(AdbOperationProgress.Stage("安装已取消"));
            return new ApkInstallResult(false, "安装已取消", serial);
        }

        try
        {
            var arguments = new List<string> { "install" };
            if (options.ReplaceExisting)
            {
                arguments.Add("-r");
            }

            if (options.AllowDowngrade)
            {
                arguments.Add("-d");
            }

            if (options.GrantRuntimePermissions)
            {
                arguments.Add("-g");
            }

            arguments.Add(apkPath);

            progress?.Report(AdbOperationProgress.Stage("正在准备安装…"));

            var result = await ExecuteStreamingAsync(
                serial,
                arguments,
                InstallTimeout,
                line => ReportInstallLine(progress, line),
                cancellationToken).ConfigureAwait(false);

            if (result.Canceled)
            {
                const string canceledMessage = "安装已取消";
                progress?.Report(AdbOperationProgress.Stage(canceledMessage));
                _log.Write(OperationLogLevel.Information, "APK 安装", $"{Path.GetFileName(apkPath)}：已取消");
                return new ApkInstallResult(false, canceledMessage, serial);
            }

            var output = result.CombinedOutput.Trim();
            var success = result.Succeeded &&
                          !output.Contains("Failure", StringComparison.OrdinalIgnoreCase) &&
                          output.Contains("Success", StringComparison.OrdinalIgnoreCase);

            string message;
            if (success)
            {
                message = "安装成功";
                progress?.Report(new AdbOperationProgress(message, 100));
            }
            else if (result.TimedOut)
            {
                message = "安装超时，请检查设备连接状态";
                progress?.Report(AdbOperationProgress.Stage(message));
            }
            else
            {
                message = ExtractInstallFailure(output) ?? $"安装失败：{FirstLine(output) ?? "ADB 无响应"}";
                progress?.Report(AdbOperationProgress.Stage(message));
            }

            _log.Write(
                success ? OperationLogLevel.Information : OperationLogLevel.Error,
                "APK 安装",
                $"{Path.GetFileName(apkPath)} → {serial}：{message}");

            return new ApkInstallResult(success, message, serial, output.Length > 0 ? output : null);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<OperationResult> PushFileAsync(
        string serial,
        string localPath,
        string remoteDirectory,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return OperationResult.Fail("请先选择一台在线设备");
        }

        if (!File.Exists(localPath))
        {
            return OperationResult.Fail("本地文件不存在");
        }

        if (string.IsNullOrWhiteSpace(remoteDirectory))
        {
            return OperationResult.Fail("请填写设备端目标目录");
        }

        var fileName = Path.GetFileName(localPath);
        var remotePath = $"{remoteDirectory.TrimEnd('/')}/{fileName}";

        long? totalBytes = null;
        try
        {
            totalBytes = new FileInfo(localPath).Length;
        }
        catch (IOException)
        {
            // 文件大小只影响进度展示。
        }

        progress?.Report(AdbOperationProgress.Stage($"正在等待设备空闲（{fileName}）…"));
        var gate = await TryAcquireDeviceAsync(serial, cancellationToken).ConfigureAwait(false);
        if (gate is null)
        {
            progress?.Report(AdbOperationProgress.Stage("上传已取消"));
            return OperationResult.Fail("上传已取消");
        }

        try
        {
            progress?.Report(AdbOperationProgress.Stage($"正在上传 {fileName}…"));
            var lastPercent = -1;

            using var pollSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var pollTask = progress is not null && totalBytes is > 0
                ? PollRemoteFileAsync(
                    serial,
                    remotePath,
                    totalBytes.GetValueOrDefault(),
                    fileName,
                    progress,
                    pollSource.Token)
                : Task.CompletedTask;

            void OnSegment(string line)
            {
                if (!AdbProgressParser.TryParsePercent(line, out var percent) || percent == lastPercent)
                {
                    return;
                }

                lastPercent = percent;
                progress?.Report(AdbOperationProgress.FromPercent(
                    $"正在上传 {fileName}…",
                    percent,
                    totalBytes));
            }

            try
            {
                var result = progress is null
                    ? await ExecuteAsync(
                        serial,
                        new[] { "push", localPath, remotePath },
                        TransferTimeout,
                        cancellationToken).ConfigureAwait(false)
                    : await ExecuteStreamingAsync(
                        serial,
                        new[] { "push", localPath, remotePath },
                        TransferTimeout,
                        OnSegment,
                        cancellationToken).ConfigureAwait(false);

                if (result.Canceled)
                {
                    progress?.Report(AdbOperationProgress.Stage("上传已取消"));
                    _log.Write(OperationLogLevel.Information, "文件传输", $"{fileName}：上传已取消");
                    return OperationResult.Fail("上传已取消");
                }

                var output = result.CombinedOutput.Trim();
                var success = result.Succeeded && !ContainsFailure(output);
                var message = success
                    ? $"已上传到 {remotePath}"
                    : $"上传失败：{FirstLine(output) ?? "ADB 无响应"}";

                progress?.Report(success
                    ? new AdbOperationProgress(message, 100, totalBytes, totalBytes)
                    : AdbOperationProgress.Stage(message));

                _log.Write(
                    success ? OperationLogLevel.Information : OperationLogLevel.Warning,
                    "文件传输",
                    $"{fileName} → {remotePath}：{message}");

                return new OperationResult(success, message, output.Length > 0 ? output : null);
            }
            finally
            {
                pollSource.Cancel();
                await IgnoreCancellationAsync(pollTask).ConfigureAwait(false);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<OperationResult> PullFileAsync(
        string serial,
        string remotePath,
        string localDirectory,
        IProgress<AdbOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return OperationResult.Fail("请先选择一台在线设备");
        }

        if (string.IsNullOrWhiteSpace(remotePath))
        {
            return OperationResult.Fail("请填写设备端文件路径");
        }

        if (string.IsNullOrWhiteSpace(localDirectory))
        {
            return OperationResult.Fail("请选择本地保存目录");
        }

        try
        {
            Directory.CreateDirectory(localDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail($"无法创建本地目录：{ex.Message}");
        }

        var fileName = RemoteFileName(remotePath);
        progress?.Report(AdbOperationProgress.Stage($"正在等待设备空闲（{fileName}）…"));
        var gate = await TryAcquireDeviceAsync(serial, cancellationToken).ConfigureAwait(false);
        if (gate is null)
        {
            progress?.Report(AdbOperationProgress.Stage("下载已取消"));
            return OperationResult.Fail("下载已取消");
        }

        try
        {
            progress?.Report(AdbOperationProgress.Stage($"正在下载 {fileName}…"));

            var finalPath = Path.Combine(localDirectory, fileName);
            var tempPath = Path.Combine(localDirectory, $".droidlink-{Guid.NewGuid():N}.part");
            var totalBytes = await TryGetRemoteFileSizeAsync(serial, remotePath, cancellationToken)
                .ConfigureAwait(false);

            var lastPercent = -1;

            void OnSegment(string line)
            {
                if (!AdbProgressParser.TryParsePercent(line, out var percent) || percent == lastPercent)
                {
                    return;
                }

                lastPercent = percent;
                progress?.Report(AdbOperationProgress.FromPercent(
                    $"正在下载 {fileName}…",
                    percent,
                    totalBytes));
            }

            using var pollSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var pollTask = progress is not null && totalBytes is > 0
                ? PollLocalFileAsync(
                    tempPath,
                    totalBytes.GetValueOrDefault(),
                    fileName,
                    progress,
                    pollSource.Token)
                : Task.CompletedTask;

            try
            {
                var result = progress is null
                    ? await ExecuteAsync(
                        serial,
                        new[] { "pull", remotePath, tempPath },
                        TransferTimeout,
                        cancellationToken).ConfigureAwait(false)
                    : await ExecuteStreamingAsync(
                        serial,
                        new[] { "pull", remotePath, tempPath },
                        TransferTimeout,
                        OnSegment,
                        cancellationToken).ConfigureAwait(false);

                if (result.Canceled)
                {
                    TryDeleteFile(tempPath);
                    progress?.Report(AdbOperationProgress.Stage("下载已取消"));
                    _log.Write(OperationLogLevel.Information, "文件传输", $"{fileName}：下载已取消");
                    return OperationResult.Fail("下载已取消");
                }

                var output = result.CombinedOutput.Trim();
                var success = result.Succeeded && !ContainsFailure(output);
                var message = success
                    ? $"已下载到 {localDirectory}"
                    : $"下载失败：{FirstLine(output) ?? "ADB 无响应"}";

                if (success)
                {
                    try
                    {
                        if (File.Exists(tempPath))
                        {
                            File.Move(tempPath, finalPath, overwrite: true);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        success = false;
                        message = $"文件已下载但无法写入目标位置：{ex.Message}";
                        TryDeleteFile(tempPath);
                    }
                }
                else
                {
                    TryDeleteFile(tempPath);
                }

                progress?.Report(success
                    ? new AdbOperationProgress(message, 100, totalBytes, totalBytes)
                    : AdbOperationProgress.Stage(message));

                _log.Write(
                    success ? OperationLogLevel.Information : OperationLogLevel.Warning,
                    "文件传输",
                    $"{remotePath} → {localDirectory}：{message}");

                return new OperationResult(success, message, output.Length > 0 ? output : null);
            }
            finally
            {
                pollSource.Cancel();
                await IgnoreCancellationAsync(pollTask).ConfigureAwait(false);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<RemoteListingResult> ListDirectoryAsync(
        string serial,
        string remotePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return RemoteListingResult.Fail("请先选择一台在线设备");
        }

        var path = NormalizeRemotePath(remotePath);
        // /sdcard 等路径是符号链接，追加斜杠让 toybox ls 展开目录内容而不是列出链接本身。
        var commandPath = path == "/" ? "/" : path + "/";
        var command = $"ls -la {AdbShellQuote.Quote(commandPath)}";

        var result = await ExecuteAsync(
            serial,
            new[] { "shell", command },
            ShellTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Canceled)
        {
            return RemoteListingResult.Fail("读取已取消");
        }

        if (!result.Succeeded)
        {
            return RemoteListingResult.Fail(
                $"无法读取 {path}：{FirstLine(result.CombinedOutput) ?? "ADB 无响应"}");
        }

        var entries = RemoteListingParser.Parse(result.StandardOutput, path);
        if (entries.Count == 0 && ContainsPermissionOrMissingError(result.CombinedOutput))
        {
            return RemoteListingResult.Fail(
                $"无法读取 {path}：{FirstLine(result.CombinedOutput) ?? "没有访问权限"}");
        }

        return RemoteListingResult.Ok(
            entries.Count == 0 ? "目录为空" : $"共 {entries.Count} 项",
            entries);
    }

    public async Task<IReadOnlyList<PhotoItem>> ListPhotosAsync(
        string serial,
        string remoteDirectory,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return Array.Empty<PhotoItem>();
        }

        var directory = string.IsNullOrWhiteSpace(remoteDirectory)
            ? "/sdcard/DCIM"
            : NormalizeRemotePath(remoteDirectory);

        var command = $"find {AdbShellQuote.Quote(directory)} -type f";

        var result = await ExecuteAsync(
            serial,
            new[] { "shell", command },
            ShellTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            _log.Write(
                OperationLogLevel.Warning,
                "照片",
                $"读取照片列表失败：{Summarize(result)}");
            return Array.Empty<PhotoItem>();
        }

        return result.StandardOutput
            .Split('\n')
            .Select(line => line.Trim().TrimEnd('\r'))
            .Where(path => path.StartsWith("/", StringComparison.Ordinal))
            .Where(path => PhotoExtensions.Contains(Path.GetExtension(path)))
            .Distinct(StringComparer.Ordinal)
            .Take(500)
            .Select(path => new PhotoItem
            {
                RemotePath = path,
                FileName = Path.GetFileName(path)
            })
            .OrderByDescending(item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private async Task<AdbAvailability> ProbeEnvironmentAsync(CancellationToken cancellationToken)
    {
        var adbPath = ResolveAdbPath();
        if (adbPath is null)
        {
            return AdbAvailability.Unavailable(
                "未找到 adb.exe。请安装 Android SDK Platform-Tools，或在“软件设置”中手动指定 adb.exe 路径。");
        }

        try
        {
            var result = await _runner
                .RunAsync(adbPath, new[] { "version" }, VersionTimeout, cancellationToken)
                .ConfigureAwait(false);

            if (result.Succeeded && !string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                var version = result.StandardOutput
                    .Split('\n')
                    .Select(line => line.Trim())
                    .FirstOrDefault(line => line.Contains("Android Debug Bridge", StringComparison.OrdinalIgnoreCase))
                    ?? FirstLine(result.StandardOutput)
                    ?? "ADB";

                return AdbAvailability.Available(adbPath, version);
            }

            return AdbAvailability.Unavailable(
                $"ADB 无法执行：{FirstLine(result.CombinedOutput) ?? "未知错误"}");
        }
        catch (OperationCanceledException)
        {
            return AdbAvailability.Unavailable("ADB 环境检测已取消");
        }
        catch (Exception ex)
        {
            return AdbAvailability.Unavailable($"ADB 环境检测失败：{ex.Message}");
        }
    }

    private string? ResolveAdbPath()
    {
        var configured = _settings.Current.AdbPath;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (File.Exists(configured))
            {
                return configured;
            }

            if (Directory.Exists(configured))
            {
                var direct = Path.Combine(configured, "adb.exe");
                if (File.Exists(direct))
                {
                    return direct;
                }

                var platformTools = Path.Combine(configured, "platform-tools", "adb.exe");
                if (File.Exists(platformTools))
                {
                    return platformTools;
                }
            }
        }

        var candidates = new List<string>();

        foreach (var root in new[]
                 {
                     Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                     Environment.GetEnvironmentVariable("ANDROID_HOME")
                 })
        {
            if (!string.IsNullOrWhiteSpace(root))
            {
                candidates.Add(Path.Combine(root, "platform-tools", "adb.exe"));
            }
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        candidates.Add(Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe"));
        candidates.Add(Path.Combine(localAppData, "DroidLink", "platform-tools", "adb.exe"));

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        candidates.Add(Path.Combine(programFiles, "Android", "platform-tools", "adb.exe"));
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        candidates.Add(Path.Combine(programFilesX86, "Android", "platform-tools", "adb.exe"));

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", "adb.exe"));

        var pathDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        foreach (var directory in pathDirectories)
        {
            var trimmed = directory.Trim().Trim('"');
            if (trimmed.Length > 0)
            {
                candidates.Add(Path.Combine(trimmed, "adb.exe"));
            }
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    private async Task<ProcessResult> ExecuteAsync(
        string? serial,
        IReadOnlyList<string> command,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        await ExecuteCoreAsync(serial, command, timeout, null, cancellationToken).ConfigureAwait(false);

    private async Task<ProcessResult> ExecuteStreamingAsync(
        string? serial,
        IReadOnlyList<string> command,
        TimeSpan timeout,
        Action<string> onOutputSegment,
        CancellationToken cancellationToken) =>
        await ExecuteCoreAsync(serial, command, timeout, onOutputSegment, cancellationToken)
            .ConfigureAwait(false);

    private async Task<ProcessResult> ExecuteCoreAsync(
        string? serial,
        IReadOnlyList<string> command,
        TimeSpan timeout,
        Action<string>? onOutputSegment,
        CancellationToken cancellationToken)
    {
        AdbAvailability availability;
        try
        {
            availability = await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new ProcessResult(-1, string.Empty, "命令已取消", false, true);
        }

        if (!availability.IsAvailable || string.IsNullOrWhiteSpace(availability.AdbPath))
        {
            return new ProcessResult(-1, string.Empty, availability.Message);
        }

        var arguments = new List<string>(command.Count + 2);
        if (!string.IsNullOrWhiteSpace(serial))
        {
            arguments.Add("-s");
            arguments.Add(serial);
        }

        arguments.AddRange(command);

        return onOutputSegment is null
            ? await _runner
                .RunAsync(availability.AdbPath, arguments, timeout, cancellationToken)
                .ConfigureAwait(false)
            : await _runner
                .RunStreamingAsync(availability.AdbPath, arguments, timeout, onOutputSegment, cancellationToken)
                .ConfigureAwait(false);
    }

    private async Task<SemaphoreSlim?> TryAcquireDeviceAsync(
        string serial,
        CancellationToken cancellationToken)
    {
        var gate = _deviceGates.GetOrAdd(serial, _ => new SemaphoreSlim(1, 1));
        try
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            return gate;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static void ReportInstallLine(
        IProgress<AdbOperationProgress>? progress,
        string line)
    {
        if (progress is null)
        {
            return;
        }

        var text = line.Trim();
        if (text.Length == 0)
        {
            return;
        }

        if (text.Contains("Performing Streamed Install", StringComparison.OrdinalIgnoreCase))
        {
            progress.Report(AdbOperationProgress.Stage("正在以流式方式安装…"));
        }
        else if (text.Contains("Waiting for device", StringComparison.OrdinalIgnoreCase))
        {
            progress.Report(AdbOperationProgress.Stage("等待设备响应…"));
        }
        else if (text.Contains("Success", StringComparison.OrdinalIgnoreCase))
        {
            progress.Report(new AdbOperationProgress("安装完成", 100));
        }
        else if (text.Contains("Failure", StringComparison.OrdinalIgnoreCase))
        {
            progress.Report(AdbOperationProgress.Stage(
                ExtractInstallFailure(text) ?? "安装失败"));
        }
    }

    private AdbAvailability? ReadCachedAvailability()
    {
        lock (_environmentLock)
        {
            if (_cachedAvailability is null)
            {
                return null;
            }

            var lifetime = _cachedAvailability.IsAvailable
                ? TimeSpan.FromSeconds(30)
                : TimeSpan.FromSeconds(8);

            return DateTimeOffset.UtcNow - _lastAvailabilityCheck < lifetime
                ? _cachedAvailability
                : null;
        }
    }

    private static bool ContainsFailure(string output) =>
        output.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("failure", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("cannot", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("unable", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("no route", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("error:", StringComparison.OrdinalIgnoreCase);

    private static bool ContainsPermissionOrMissingError(string output) =>
        output.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("No such file or directory", StringComparison.OrdinalIgnoreCase) ||
        output.Contains("Not a directory", StringComparison.OrdinalIgnoreCase);

    private static string? ExtractInstallFailure(string output)
    {
        var failureLine = output
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line =>
                line.Contains("Failure", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("INSTALL_FAILED_", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("INSTALL_PARSE_FAILED_", StringComparison.OrdinalIgnoreCase));

        if (failureLine is null)
        {
            return null;
        }

        foreach (var (code, translation) in InstallFailureMessages)
        {
            if (failureLine.Contains(code, StringComparison.OrdinalIgnoreCase))
            {
                return $"{translation}（{code}）";
            }
        }

        return failureLine;
    }

    private async Task<long?> TryGetRemoteFileSizeAsync(
        string serial,
        string remotePath,
        CancellationToken cancellationToken)
    {
        var command = $"stat -c %s {AdbShellQuote.Quote(remotePath)}";
        var result = await ExecuteAsync(
            serial,
            new[] { "shell", command },
            ShellTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return null;
        }

        return long.TryParse(
            result.StandardOutput.Trim(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var size) && size >= 0
            ? size
            : null;
    }

    private async Task PollRemoteFileAsync(
        string serial,
        string remotePath,
        long totalBytes,
        string fileName,
        IProgress<AdbOperationProgress> progress,
        CancellationToken cancellationToken)
    {
        var lastPercent = -1;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(350, cancellationToken).ConfigureAwait(false);

                var size = await TryGetRemoteFileSizeAsync(serial, remotePath, cancellationToken)
                    .ConfigureAwait(false);

                if (size is not { } current || current <= 0 || current > totalBytes)
                {
                    continue;
                }

                var percent = CalculatePercent(current, totalBytes);
                if (percent == lastPercent)
                {
                    continue;
                }

                lastPercent = percent;
                progress.Report(AdbOperationProgress.FromPercent(
                    $"正在上传 {fileName}…",
                    percent,
                    totalBytes));
            }
        }
        catch (OperationCanceledException)
        {
            // 主任务结束时的正常取消。
        }
        catch (Exception)
        {
            // 进度探测失败不影响传输本身。
        }
    }

    private async Task PollLocalFileAsync(
        string path,
        long totalBytes,
        string fileName,
        IProgress<AdbOperationProgress> progress,
        CancellationToken cancellationToken)
    {
        var lastPercent = -1;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                long length = 0;
                try
                {
                    if (File.Exists(path))
                    {
                        length = new FileInfo(path).Length;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 文件正在创建时忽略长度读取失败。
                }

                if (length > 0)
                {
                    var percent = CalculatePercent(length, totalBytes);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress.Report(AdbOperationProgress.FromPercent(
                            $"正在下载 {fileName}…",
                            percent,
                            totalBytes));
                    }
                }

                await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 主任务结束时的正常取消。
        }
    }

    private static int CalculatePercent(long current, long total)
    {
        if (total <= 0)
        {
            return 0;
        }

        return (int)Math.Clamp(current * 100.0 / total, 0, 100);
    }

    private static async Task IgnoreCancellationAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时文件清理失败不影响结果展示。
        }
    }

    private static string NormalizeRemotePath(string? path)
    {
        var text = string.IsNullOrWhiteSpace(path) ? "/sdcard" : path.Trim();
        if (!text.StartsWith('/'))
        {
            text = "/" + text;
        }

        return text.Length > 1 ? text.TrimEnd('/') : text;
    }

    private static string RemoteFileName(string remotePath)
    {
        var normalized = remotePath.Replace('\\', '/').TrimEnd('/');
        var lastSlash = normalized.LastIndexOf('/');
        return lastSlash >= 0 && lastSlash < normalized.Length - 1
            ? normalized[(lastSlash + 1)..]
            : normalized;
    }

    private static string? FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);
    }

    private static string Summarize(ProcessResult result)
    {
        var line = FirstLine(result.CombinedOutput) ?? "未知错误";
        return line.Length > 300 ? line[..300] : line;
    }
}
