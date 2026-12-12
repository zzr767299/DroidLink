using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.Services;

/// <summary>
/// 设备状态中枢：周期性调用 IAdbService 读取真实设备列表，
/// 并把 UI 状态集中在这里供各页面绑定。不会生成任何演示设备。
/// </summary>
public sealed partial class DeviceMonitor : ObservableObject, IAsyncDisposable
{
    private readonly IAdbService _adb;
    private readonly IAppSettingsService _settings;
    private readonly IOperationLog _log;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private CancellationTokenSource? _autoRefreshCts;
    private Task? _autoRefreshTask;
    private bool? _lastAdbAvailable;
    private string _lastDeviceSignature = string.Empty;

    public DeviceMonitor(
        IAdbService adb,
        IAppSettingsService settings,
        IOperationLog log,
        Dispatcher dispatcher)
    {
        _adb = adb;
        _settings = settings;
        _log = log;
        _dispatcher = dispatcher;
    }

    public ObservableCollection<DeviceInfo> Devices { get; } = new();

    [ObservableProperty]
    private DeviceInfo? _currentDevice;

    [ObservableProperty]
    private bool _isRefreshing;

    [ObservableProperty]
    private AdbAvailability? _availability;

    [ObservableProperty]
    private string _statusText = "正在检测 ADB 环境…";

    [ObservableProperty]
    private DateTimeOffset? _lastRefreshedAt;

    [ObservableProperty]
    private string? _lastError;

    public bool IsAdbAvailable => Availability?.IsAvailable == true;

    public string AdbStateText => Availability is null
        ? "检测中"
        : Availability.IsAvailable ? "就绪" : "不可用";

    public string AdbPathText => Availability?.AdbPath ?? "未检测到";

    public string AdbVersionText => Availability?.Version ?? "—";

    public string AdbVersionShort
    {
        get
        {
            var version = Availability?.Version;
            if (string.IsNullOrWhiteSpace(version))
            {
                return "—";
            }

            var lastSpace = version.LastIndexOf(' ');
            return lastSpace >= 0 && lastSpace < version.Length - 1
                ? version[(lastSpace + 1)..]
                : version;
        }
    }

    public string AdbMessageText => Availability?.Message ?? "正在检测 ADB 环境…";

    public int DeviceCount => Devices.Count;

    public int OnlineDeviceCount => Devices.Count(device => device.IsOnline);

    public bool HasDevices => Devices.Count > 0;

    public bool HasOnlineDevices => OnlineDeviceCount > 0;

    public bool HasUnauthorizedDevices =>
        Devices.Any(device => device.State == DeviceConnectionState.Unauthorized);

    public bool HasCurrentDevice => CurrentDevice is not null;

    public string ConnectionSummary
    {
        get
        {
            if (OnlineDeviceCount > 0)
            {
                return $"已连接 {OnlineDeviceCount} 台设备";
            }

            if (Devices.Any(device => device.State == DeviceConnectionState.Unauthorized))
            {
                return "设备等待授权";
            }

            if (Devices.Count > 0)
            {
                return "设备离线";
            }

            return "设备未连接";
        }
    }

    public string CurrentDeviceName => CurrentDevice?.DisplayName ?? "未选择设备";

    public async Task InitializeAsync()
    {
        await RefreshAsync().ConfigureAwait(false);
        RestartAutoRefresh();
    }

    /// <summary>读取一次真实设备状态；并发调用时只保留一次刷新。</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!await _refreshGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await _dispatcher.InvokeAsync(() =>
            {
                IsRefreshing = true;
                LastError = null;
            });

            var availability = await _adb.GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
            var devices = availability.IsAvailable
                ? await _adb.GetDevicesAsync(cancellationToken).ConfigureAwait(false)
                : Array.Empty<DeviceInfo>();

            await _dispatcher.InvokeAsync(() => ApplySnapshot(availability, devices));
            LogChanges(availability, devices);
        }
        catch (OperationCanceledException)
        {
            // 应用退出或自动刷新被取消，不记录错误。
        }
        catch (Exception ex)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                LastError = ex.Message;
                StatusText = "设备状态刷新失败";
            });
            _log.Write(OperationLogLevel.Error, "设备", $"刷新设备状态失败：{ex.Message}");
        }
        finally
        {
            try
            {
                await _dispatcher.InvokeAsync(() => IsRefreshing = false);
            }
            catch (OperationCanceledException)
            {
                // Dispatcher 正在关闭。
            }

            _refreshGate.Release();
        }
    }

    /// <summary>按当前设置重启自动刷新循环。</summary>
    public void RestartAutoRefresh()
    {
        var previous = _autoRefreshCts;
        _autoRefreshCts = null;
        previous?.Cancel();

        var settings = _settings.Current;
        if (!settings.AutoRefreshDevices)
        {
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(settings.DeviceRefreshIntervalSeconds, 1, 60));
        var cts = new CancellationTokenSource();
        _autoRefreshCts = cts;

        _autoRefreshTask = Task.Run(async () =>
        {
            try
            {
                using var timer = new PeriodicTimer(interval);
                while (await timer.WaitForNextTickAsync(cts.Token).ConfigureAwait(false))
                {
                    await RefreshAsync(cts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止。
            }
            catch (Exception ex)
            {
                _log.Write(OperationLogLevel.Error, "设备", $"自动刷新异常：{ex.Message}");
            }
            finally
            {
                cts.Dispose();
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        var cts = _autoRefreshCts;
        _autoRefreshCts = null;
        cts?.Cancel();

        if (_autoRefreshTask is { } task)
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // 退出阶段忽略取消 / 超时。
            }
        }
    }

    private void ApplySnapshot(AdbAvailability availability, IReadOnlyList<DeviceInfo> devices)
    {
        var previousSerial = CurrentDevice?.Serial;

        Availability = availability;

        Devices.Clear();
        foreach (var device in devices)
        {
            Devices.Add(device);
        }

        CurrentDevice = previousSerial is null
            ? null
            : Devices.FirstOrDefault(device => device.Serial == previousSerial);

        CurrentDevice ??= Devices.FirstOrDefault(device => device.IsOnline)
                          ?? Devices.FirstOrDefault();

        NotifyDeviceAggregates();
        StatusText = BuildStatusText(availability, devices);
        LastRefreshedAt = DateTimeOffset.Now;
    }

    private void NotifyDeviceAggregates()
    {
        OnPropertyChanged(nameof(DeviceCount));
        OnPropertyChanged(nameof(OnlineDeviceCount));
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(HasOnlineDevices));
        OnPropertyChanged(nameof(HasUnauthorizedDevices));
        OnPropertyChanged(nameof(ConnectionSummary));
    }

    private void LogChanges(AdbAvailability availability, IReadOnlyList<DeviceInfo> devices)
    {
        var availabilityChanged = _lastAdbAvailable != availability.IsAvailable;
        if (availabilityChanged)
        {
            _lastAdbAvailable = availability.IsAvailable;
            if (availability.IsAvailable)
            {
                _log.Write(
                    OperationLogLevel.Information,
                    "ADB",
                    $"ADB 环境就绪：{availability.Version}");
            }
            else
            {
                _log.Write(OperationLogLevel.Warning, "ADB", availability.Message);
            }
        }

        var signature = string.Join(
            ";",
            devices.Select(device => $"{device.Serial}:{device.State}:{device.ConnectionType}"));

        if (string.Equals(signature, _lastDeviceSignature, StringComparison.Ordinal))
        {
            return;
        }

        _lastDeviceSignature = signature;

        if (!availability.IsAvailable)
        {
            return;
        }

        if (devices.Count == 0)
        {
            _log.Write(OperationLogLevel.Information, "设备", "当前未检测到 Android 设备");
            return;
        }

        var names = string.Join(
            "、",
            devices.Select(device => $"{device.DisplayName}（{StateLabel(device.State)}）"));
        _log.Write(OperationLogLevel.Information, "设备", $"设备列表更新：{names}");
    }

    private static string BuildStatusText(
        AdbAvailability availability,
        IReadOnlyList<DeviceInfo> devices)
    {
        if (!availability.IsAvailable)
        {
            return "ADB 环境不可用";
        }

        if (devices.Count == 0)
        {
            return "未检测到设备";
        }

        var online = devices.Count(device => device.IsOnline);
        if (online > 0)
        {
            return $"已连接 {online} 台设备";
        }

        if (devices.Any(device => device.State == DeviceConnectionState.Unauthorized))
        {
            return "设备等待授权";
        }

        return "设备离线";
    }

    private static string StateLabel(DeviceConnectionState state) => state switch
    {
        DeviceConnectionState.Online => "在线",
        DeviceConnectionState.Unauthorized => "待授权",
        DeviceConnectionState.Offline => "离线",
        DeviceConnectionState.Connecting => "连接中",
        _ => "未知"
    };

    partial void OnAvailabilityChanged(AdbAvailability? value)
    {
        OnPropertyChanged(nameof(IsAdbAvailable));
        OnPropertyChanged(nameof(AdbStateText));
        OnPropertyChanged(nameof(AdbPathText));
        OnPropertyChanged(nameof(AdbVersionText));
        OnPropertyChanged(nameof(AdbVersionShort));
        OnPropertyChanged(nameof(AdbMessageText));
    }

    partial void OnCurrentDeviceChanged(DeviceInfo? value)
    {
        OnPropertyChanged(nameof(CurrentDeviceName));
        OnPropertyChanged(nameof(HasCurrentDevice));
    }
}
