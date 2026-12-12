using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Configuration;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed partial class SettingsViewModel : PageViewModelBase, INavigationAware
{
    private readonly IAppSettingsService _settings;
    private readonly IFilePickerService _filePicker;
    private readonly IDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IAdbService _adb;
    private readonly ILogLevelController _logLevelController;
    private readonly IOperationLog _log;
    private bool _loading;

    public SettingsViewModel(
        DeviceMonitor monitor,
        IAppSettingsService settings,
        IFilePickerService filePicker,
        IDialogService dialogs,
        IShellService shell,
        IAdbService adb,
        ILogLevelController logLevelController,
        IOperationLog log)
    {
        Monitor = monitor;
        _settings = settings;
        _filePicker = filePicker;
        _dialogs = dialogs;
        _shell = shell;
        _adb = adb;
        _logLevelController = logLevelController;
        _log = log;

        LoadFromCurrent();
    }

    public DeviceMonitor Monitor { get; }

    [ObservableProperty]
    private string _adbPath = string.Empty;

    [ObservableProperty]
    private bool _autoStartHotspot = true;

    [ObservableProperty]
    private bool _autoRefreshDevices = true;

    [ObservableProperty]
    private int _deviceRefreshIntervalSeconds = 3;

    [ObservableProperty]
    private string _downloadDirectory = string.Empty;

    [ObservableProperty]
    private string _logLevel = AppSettings.DefaultLogLevel;

    [ObservableProperty]
    private bool _isDirty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isSaving;

    public string SettingsFilePath => _settings.SettingsFilePath;

    public string DataDirectory =>
        Path.GetDirectoryName(_settings.SettingsFilePath) ?? string.Empty;

    public string LogDirectory => Path.Combine(DataDirectory, "logs");

    public string AppVersion => AppInfo.Version;

    public bool IntervalIs3
    {
        get => DeviceRefreshIntervalSeconds == 3;
        set
        {
            if (value)
            {
                DeviceRefreshIntervalSeconds = 3;
            }
        }
    }

    public bool IntervalIs5
    {
        get => DeviceRefreshIntervalSeconds == 5;
        set
        {
            if (value)
            {
                DeviceRefreshIntervalSeconds = 5;
            }
        }
    }

    public bool IntervalIs10
    {
        get => DeviceRefreshIntervalSeconds == 10;
        set
        {
            if (value)
            {
                DeviceRefreshIntervalSeconds = 10;
            }
        }
    }

    public bool LogLevelIsDebug
    {
        get => string.Equals(LogLevel, "Debug", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                LogLevel = "Debug";
            }
        }
    }

    public bool LogLevelIsInformation
    {
        get => string.Equals(LogLevel, "Information", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                LogLevel = "Information";
            }
        }
    }

    public bool LogLevelIsWarning
    {
        get => string.Equals(LogLevel, "Warning", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                LogLevel = "Warning";
            }
        }
    }

    public bool LogLevelIsError
    {
        get => string.Equals(LogLevel, "Error", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value)
            {
                LogLevel = "Error";
            }
        }
    }

    [RelayCommand]
    private void BrowseAdbPath()
    {
        var path = _filePicker.PickExecutable("选择 adb.exe");
        if (path is not null)
        {
            AdbPath = path;
            SetStatus("已选择 adb.exe，保存后生效。");
        }
    }

    [RelayCommand]
    private async Task DetectAdbAsync()
    {
        IsBusy = true;
        SetStatus("正在检测 ADB 环境…");

        try
        {
            _adb.InvalidateEnvironment();
            var availability = await _adb.GetAvailabilityAsync();

            if (availability.IsAvailable)
            {
                if (!string.IsNullOrWhiteSpace(availability.AdbPath))
                {
                    AdbPath = availability.AdbPath;
                }

                SetStatus($"已检测到 ADB：{availability.Version}");
            }
            else
            {
                SetStatus(availability.Message, false);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BrowseDownloadDirectory()
    {
        var path = _filePicker.PickFolder("选择默认下载目录");
        if (path is not null)
        {
            DownloadDirectory = path;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        IsSaving = true;

        try
        {
            var settings = _settings.Current;
            settings.AdbPath = AdbPath;
            settings.AutoStartHotspot = AutoStartHotspot;
            settings.AutoRefreshDevices = AutoRefreshDevices;
            settings.DeviceRefreshIntervalSeconds = DeviceRefreshIntervalSeconds;
            settings.DefaultDownloadDirectory = DownloadDirectory;
            settings.LogLevel = LogLevel;

            await _settings.SaveAsync(settings);

            _adb.InvalidateEnvironment();
            _logLevelController.Apply(_settings.Current.LogLevel);
            Monitor.RestartAutoRefresh();
            await Monitor.RefreshAsync();

            LoadFromCurrent();
            SetStatus($"设置已保存 · {DateTime.Now:HH:mm:ss}");
            _log.Write(OperationLogLevel.Information, "配置", "软件设置已保存");
        }
        catch (Exception ex)
        {
            SetStatus($"保存设置失败：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "配置", $"保存设置失败：{ex.Message}");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        if (!_dialogs.Confirm("恢复默认设置", "确定要恢复默认设置吗？当前修改将被丢弃。"))
        {
            return;
        }

        ApplySettings(new AppSettings().Normalize());
        IsDirty = true;
        SetStatus("已恢复默认值，点击“保存设置”后生效。");
    }

    [RelayCommand]
    private void OpenConfigDirectory()
    {
        TryOpenDirectory(DataDirectory, "配置目录");
    }

    [RelayCommand]
    private void OpenLogDirectory()
    {
        TryOpenDirectory(LogDirectory, "日志目录");
    }

    public Task OnNavigatedToAsync()
    {
        LoadFromCurrent();
        return Task.CompletedTask;
    }

    partial void OnAdbPathChanged(string value) => MarkDirty();

    partial void OnAutoStartHotspotChanged(bool value) => MarkDirty();

    partial void OnAutoRefreshDevicesChanged(bool value) => MarkDirty();

    partial void OnDeviceRefreshIntervalSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(IntervalIs3));
        OnPropertyChanged(nameof(IntervalIs5));
        OnPropertyChanged(nameof(IntervalIs10));
        MarkDirty();
    }

    partial void OnDownloadDirectoryChanged(string value) => MarkDirty();

    partial void OnLogLevelChanged(string value)
    {
        OnPropertyChanged(nameof(LogLevelIsDebug));
        OnPropertyChanged(nameof(LogLevelIsInformation));
        OnPropertyChanged(nameof(LogLevelIsWarning));
        OnPropertyChanged(nameof(LogLevelIsError));
        MarkDirty();
    }

    private void LoadFromCurrent() => ApplySettings(_settings.Current);

    private void ApplySettings(AppSettings settings)
    {
        _loading = true;

        AdbPath = settings.AdbPath;
        AutoStartHotspot = settings.AutoStartHotspot;
        AutoRefreshDevices = settings.AutoRefreshDevices;
        DeviceRefreshIntervalSeconds = settings.DeviceRefreshIntervalSeconds;
        DownloadDirectory = settings.DefaultDownloadDirectory;
        LogLevel = settings.LogLevel;

        _loading = false;
        IsDirty = false;
    }

    private void MarkDirty()
    {
        if (!_loading)
        {
            IsDirty = true;
        }
    }

    private void TryOpenDirectory(string directory, string label)
    {
        try
        {
            _shell.OpenDirectory(directory);
        }
        catch (Exception ex)
        {
            SetStatus($"无法打开{label}：{ex.Message}", false);
        }
    }
}
