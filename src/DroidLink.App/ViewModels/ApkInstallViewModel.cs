using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;
using DroidLink.Core.Validation;

namespace DroidLink.App.ViewModels;

public sealed partial class ApkInstallViewModel : PageViewModelBase, INavigationAware
{
    private readonly IAdbService _adb;
    private readonly IActivityStore _activityStore;
    private readonly IFilePickerService _filePicker;
    private readonly IOperationLog _log;
    private CancellationTokenSource? _installCts;

    public ApkInstallViewModel(
        DeviceMonitor monitor,
        IAdbService adb,
        IActivityStore activityStore,
        IFilePickerService filePicker,
        IOperationLog log)
    {
        Monitor = monitor;
        _adb = adb;
        _activityStore = activityStore;
        _filePicker = filePicker;
        _log = log;

        Monitor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(DeviceMonitor.CurrentDevice)
                or nameof(DeviceMonitor.OnlineDeviceCount))
            {
                OnPropertyChanged(nameof(TargetDeviceText));
                OnPropertyChanged(nameof(CanInstall));
            }
        };
    }

    public DeviceMonitor Monitor { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedApk))]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private string? _selectedApkPath;

    [ObservableProperty]
    private string _selectedApkName = string.Empty;

    [ObservableProperty]
    private string _selectedApkSize = "—";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isInstalling;

    [ObservableProperty]
    private double _installProgress;

    [ObservableProperty]
    private bool _isProgressIndeterminate = true;

    [ObservableProperty]
    private string _installProgressText = "0%";

    [ObservableProperty]
    private bool _replaceExisting = true;

    [ObservableProperty]
    private bool _allowDowngrade;

    [ObservableProperty]
    private bool _grantRuntimePermissions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHistory))]
    private IReadOnlyList<ApkInstallRecord> _history = Array.Empty<ApkInstallRecord>();

    public bool HasSelectedApk => !string.IsNullOrWhiteSpace(SelectedApkPath);

    public bool HasHistory => History.Count > 0;

    public bool CanInstall =>
        HasSelectedApk &&
        !IsInstalling &&
        Monitor.CurrentDevice is { IsOnline: true };

    public string InstallButtonText => IsInstalling ? "正在安装…" : "安装到设备";

    public bool IsIdle => !IsInstalling;

    public string TargetDeviceText => Monitor.CurrentDevice is { } device
        ? $"{device.DisplayName}（{device.Serial}）"
        : "未选择设备";

    [RelayCommand]
    private void BrowseApk()
    {
        if (IsInstalling)
        {
            return;
        }

        var path = _filePicker.PickApkFile();
        if (path is not null)
        {
            LoadApk(path);
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        if (IsInstalling)
        {
            return;
        }

        SelectedApkPath = null;
        SelectedApkName = string.Empty;
        SelectedApkSize = "—";
        StatusMessage = null;
    }

    [RelayCommand]
    private void CancelInstall()
    {
        if (_installCts is { IsCancellationRequested: false } cts)
        {
            cts.Cancel();
            SetStatus("正在取消安装…");
        }
    }

    [RelayCommand]
    private async Task InstallAsync()
    {
        if (IsInstalling)
        {
            return;
        }

        if (Monitor.CurrentDevice is not { IsOnline: true } device)
        {
            SetStatus("请先连接并授权一台在线设备，再开始安装。", false);
            return;
        }

        var validation = ApkFileValidator.Validate(SelectedApkPath);
        if (!validation.IsValid)
        {
            SetStatus(validation.Error!, false);
            return;
        }

        IsInstalling = true;
        InstallProgress = 0;
        IsProgressIndeterminate = true;
        InstallProgressText = "处理中";
        _installCts = new CancellationTokenSource();
        SetStatus("正在安装，请保持设备连接…");

        try
        {
            var progress = new Progress<AdbOperationProgress>(UpdateInstallProgress);
            var options = new ApkInstallOptions
            {
                ReplaceExisting = ReplaceExisting,
                AllowDowngrade = AllowDowngrade,
                GrantRuntimePermissions = GrantRuntimePermissions
            };

            var result = await _adb.InstallApkAsync(
                device.Serial,
                SelectedApkPath!,
                options,
                progress,
                _installCts.Token);

            if (result.Success)
            {
                InstallProgress = 100;
                IsProgressIndeterminate = false;
                InstallProgressText = "100%";
            }

            SetStatus(result.Message, result.Success);

            await _activityStore.AddApkInstallAsync(new ApkInstallRecord
            {
                FileName = SelectedApkName,
                FilePath = SelectedApkPath!,
                DeviceSerial = device.Serial,
                DeviceName = device.DisplayName,
                Success = result.Success,
                Message = result.Message
            });

            await RefreshHistoryAsync();
        }
        catch (OperationCanceledException)
        {
            SetStatus("安装已取消", false);
        }
        catch (Exception ex)
        {
            SetStatus($"安装过程出现异常：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "APK 安装", ex.Message);
        }
        finally
        {
            IsInstalling = false;
            _installCts?.Dispose();
            _installCts = null;
        }
    }

    private void UpdateInstallProgress(AdbOperationProgress progress)
    {
        StatusMessage = progress.Message;
        LastOperationSucceeded = true;

        if (progress.Percent is { } percent)
        {
            InstallProgress = percent;
            IsProgressIndeterminate = false;
            InstallProgressText = $"{percent:0}%";
        }
        else
        {
            IsProgressIndeterminate = true;
            InstallProgressText = "处理中";
        }
    }

    [RelayCommand]
    private async Task RefreshHistoryAsync()
    {
        History = await _activityStore.GetApkInstallsAsync();
    }

    public void LoadApk(string path)
    {
        if (IsInstalling)
        {
            SetStatus("安装进行中，暂时无法更换安装包。", false);
            return;
        }

        var validation = ApkFileValidator.Validate(path);
        if (!validation.IsValid)
        {
            SetStatus(validation.Error!, false);
            return;
        }

        SelectedApkPath = path;
        SelectedApkName = Path.GetFileName(path);
        SelectedApkSize = DisplayFormat.FileSize(new FileInfo(path).Length);
        SetStatus("安装包已就绪，选择选项后即可安装。");
    }

    public void HandleDroppedFiles(IEnumerable<string> paths)
    {
        if (IsInstalling)
        {
            SetStatus("安装进行中，暂时无法更换安装包。", false);
            return;
        }

        var apkPath = paths.FirstOrDefault(path =>
            string.Equals(Path.GetExtension(path), ApkFileValidator.Extension, StringComparison.OrdinalIgnoreCase));

        if (apkPath is null)
        {
            SetStatus("未识别到 APK 文件，请拖入 .apk 安装包。", false);
            return;
        }

        LoadApk(apkPath);
    }

    public async Task OnNavigatedToAsync()
    {
        OnPropertyChanged(nameof(TargetDeviceText));
        OnPropertyChanged(nameof(CanInstall));
        await RefreshHistoryAsync();
    }
}
