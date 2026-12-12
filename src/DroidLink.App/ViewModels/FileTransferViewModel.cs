using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed partial class FileTransferViewModel : PageViewModelBase, INavigationAware
{
    private readonly INavigationService _navigation;

    [RelayCommand]
    private void OpenLan() => _navigation.Navigate(PageKeys.Wireless);

    private readonly IAdbService _adb;
    private readonly IActivityStore _activityStore;
    private readonly IFilePickerService _filePicker;
    private readonly IOperationLog _log;
    private CancellationTokenSource? _transferCts;

    public FileTransferViewModel(
        INavigationService navigation,
        DeviceMonitor monitor,
        IAdbService adb,
        IActivityStore activityStore,
        IFilePickerService filePicker,
        IOperationLog log,
        RemoteBrowserViewModel browser,
        IAppSettingsService settings)
    {
        _navigation = navigation;
        Monitor = monitor;
        _adb = adb;
        _activityStore = activityStore;
        _filePicker = filePicker;
        _log = log;
        Browser = browser;

        DownloadLocalDirectory = settings.Current.DefaultDownloadDirectory;
        Browser.PathSelected += OnRemotePathSelected;

        Monitor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(DeviceMonitor.CurrentDevice)
                or nameof(DeviceMonitor.OnlineDeviceCount))
            {
                OnPropertyChanged(nameof(TargetDeviceText));
                OnPropertyChanged(nameof(CanUpload));
                OnPropertyChanged(nameof(CanDownload));
            }
        };
    }

    public DeviceMonitor Monitor { get; }

    public RemoteBrowserViewModel Browser { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUploadSource))]
    [NotifyPropertyChangedFor(nameof(CanUpload))]
    private string? _uploadSourcePath;

    [ObservableProperty]
    private string _uploadFileName = string.Empty;

    [ObservableProperty]
    private string _uploadSizeText = "—";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpload))]
    private string _remoteDirectory = "/sdcard/Download";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    private string _downloadRemotePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    private string _downloadLocalDirectory = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpload))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isTransferring;

    public bool IsIdle => !IsTransferring;

    [ObservableProperty]
    private double _transferProgress;

    [ObservableProperty]
    private bool _isProgressIndeterminate = true;

    [ObservableProperty]
    private string _transferProgressText = "0%";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHistory))]
    private IReadOnlyList<FileTransferRecord> _history = Array.Empty<FileTransferRecord>();

    public bool HasUploadSource => !string.IsNullOrWhiteSpace(UploadSourcePath);

    public bool HasHistory => History.Count > 0;

    public bool CanUpload =>
        !IsTransferring &&
        HasUploadSource &&
        !string.IsNullOrWhiteSpace(RemoteDirectory) &&
        Monitor.CurrentDevice is { IsOnline: true };

    public bool CanDownload =>
        !IsTransferring &&
        !string.IsNullOrWhiteSpace(DownloadRemotePath) &&
        !string.IsNullOrWhiteSpace(DownloadLocalDirectory) &&
        Monitor.CurrentDevice is { IsOnline: true };

    public string TargetDeviceText => Monitor.CurrentDevice is { } device
        ? $"{device.DisplayName}（{device.Serial}）"
        : "未选择设备";

    [RelayCommand]
    private void BrowseUpload()
    {
        if (IsTransferring)
        {
            return;
        }

        var path = _filePicker.PickFile("选择要上传到手机的文件");
        if (path is not null)
        {
            LoadUploadFile(path);
        }
    }

    [RelayCommand]
    private void ClearUpload()
    {
        if (IsTransferring)
        {
            return;
        }

        UploadSourcePath = null;
        UploadFileName = string.Empty;
        UploadSizeText = "—";
        StatusMessage = null;
    }

    [RelayCommand]
    private void BrowseDownloadFolder()
    {
        if (IsTransferring)
        {
            return;
        }

        var path = _filePicker.PickFolder("选择下载保存目录");
        if (path is not null)
        {
            DownloadLocalDirectory = path;
        }
    }

    [RelayCommand]
    private async Task UploadAsync()
    {
        if (IsTransferring)
        {
            return;
        }

        if (Monitor.CurrentDevice is not { IsOnline: true } device)
        {
            SetStatus("请先连接一台在线设备后再上传文件。", false);
            return;
        }

        if (string.IsNullOrWhiteSpace(UploadSourcePath) || !File.Exists(UploadSourcePath))
        {
            SetStatus("请选择要上传的本地文件。", false);
            return;
        }

        if (string.IsNullOrWhiteSpace(RemoteDirectory))
        {
            SetStatus("请填写设备端目标目录。", false);
            return;
        }

        var sourcePath = UploadSourcePath!;
        var fileName = UploadFileName;
        var remoteDirectory = RemoteDirectory;

        var cts = BeginTransfer();
        SetStatus($"正在上传 {fileName}…");

        try
        {
            var progress = new Progress<AdbOperationProgress>(UpdateTransferProgress);
            var result = await _adb.PushFileAsync(
                device.Serial,
                sourcePath,
                remoteDirectory,
                progress,
                cts.Token);

            if (result.Success)
            {
                MarkProgressCompleted();
            }

            SetStatus(result.Message, result.Success);

            var remotePath = $"{remoteDirectory.TrimEnd('/')}/{fileName}";
            var size = new FileInfo(sourcePath).Length;

            await _activityStore.AddTransferAsync(new FileTransferRecord
            {
                Direction = TransferDirection.Upload,
                FileName = fileName,
                SourcePath = sourcePath,
                DestinationPath = remotePath,
                DeviceSerial = device.Serial,
                DeviceName = device.DisplayName,
                Success = result.Success,
                Message = result.Message,
                SizeBytes = size
            });

            await RefreshHistoryAsync();
        }
        catch (OperationCanceledException)
        {
            SetStatus("上传已取消", false);
        }
        catch (Exception ex)
        {
            SetStatus($"上传过程出现异常：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "文件传输", ex.Message);
        }
        finally
        {
            EndTransfer();
        }
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (IsTransferring)
        {
            return;
        }

        if (Monitor.CurrentDevice is not { IsOnline: true } device)
        {
            SetStatus("请先连接一台在线设备后再下载文件。", false);
            return;
        }

        if (string.IsNullOrWhiteSpace(DownloadRemotePath))
        {
            SetStatus("请填写设备端文件路径。", false);
            return;
        }

        if (string.IsNullOrWhiteSpace(DownloadLocalDirectory))
        {
            SetStatus("请选择本地保存目录。", false);
            return;
        }

        var remotePath = DownloadRemotePath;
        var localDirectory = DownloadLocalDirectory;
        var fileName = remotePath
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault() ?? "device-file";

        var cts = BeginTransfer();
        SetStatus($"正在下载 {fileName}…");

        try
        {
            var progress = new Progress<AdbOperationProgress>(UpdateTransferProgress);
            var result = await _adb.PullFileAsync(
                device.Serial,
                remotePath,
                localDirectory,
                progress,
                cts.Token);

            if (result.Success)
            {
                MarkProgressCompleted();
            }

            SetStatus(result.Message, result.Success);

            long size = 0;
            if (result.Success)
            {
                try
                {
                    var localFile = Path.Combine(localDirectory, fileName);
                    if (File.Exists(localFile))
                    {
                        size = new FileInfo(localFile).Length;
                    }
                }
                catch (IOException)
                {
                    // 文件大小仅用于展示，读取失败不影响传输结果。
                }
            }

            await _activityStore.AddTransferAsync(new FileTransferRecord
            {
                Direction = TransferDirection.Download,
                FileName = fileName,
                SourcePath = remotePath,
                DestinationPath = localDirectory,
                DeviceSerial = device.Serial,
                DeviceName = device.DisplayName,
                Success = result.Success,
                Message = result.Message,
                SizeBytes = size
            });

            await RefreshHistoryAsync();
        }
        catch (OperationCanceledException)
        {
            SetStatus("下载已取消", false);
        }
        catch (Exception ex)
        {
            SetStatus($"下载过程出现异常：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "文件传输", ex.Message);
        }
        finally
        {
            EndTransfer();
        }
    }

    [RelayCommand]
    private void CancelTransfer()
    {
        if (_transferCts is { IsCancellationRequested: false } cts)
        {
            cts.Cancel();
            SetStatus("正在取消传输…");
        }
    }

    [RelayCommand]
    private async Task RefreshHistoryAsync()
    {
        History = await _activityStore.GetTransfersAsync();
    }

    public void OnNavigatedTo()
    {
        OnPropertyChanged(nameof(TargetDeviceText));
        OnPropertyChanged(nameof(CanUpload));
        OnPropertyChanged(nameof(CanDownload));
    }

    public async Task OnNavigatedToAsync()
    {
        OnNavigatedTo();
        await RefreshHistoryAsync();
        await Browser.LoadAsync(Browser.CurrentPath);
    }

    private CancellationTokenSource BeginTransfer()
    {
        IsTransferring = true;
        TransferProgress = 0;
        IsProgressIndeterminate = true;
        TransferProgressText = "处理中";

        _transferCts = new CancellationTokenSource();
        return _transferCts;
    }

    private void EndTransfer()
    {
        IsTransferring = false;
        _transferCts?.Dispose();
        _transferCts = null;
    }

    private void UpdateTransferProgress(AdbOperationProgress progress)
    {
        StatusMessage = progress.Message;
        LastOperationSucceeded = true;

        if (progress.Percent is { } percent)
        {
            TransferProgress = percent;
            IsProgressIndeterminate = false;
            TransferProgressText = $"{percent:0}%";
        }
        else
        {
            IsProgressIndeterminate = true;
            TransferProgressText = "处理中";
        }
    }

    private void MarkProgressCompleted()
    {
        TransferProgress = 100;
        IsProgressIndeterminate = false;
        TransferProgressText = "100%";
    }

    private void OnRemotePathSelected(object? sender, RemotePathSelection selection)
    {
        if (IsTransferring)
        {
            SetStatus("传输进行中，完成后再切换路径。", false);
            return;
        }

        if (selection.IsDirectory)
        {
            RemoteDirectory = selection.Path;
            SetStatus($"上传目标已设为 {selection.Path}");
        }
        else
        {
            DownloadRemotePath = selection.Path;
            SetStatus($"已选择下载文件 {selection.Path}");
        }
    }

    private void LoadUploadFile(string path)
    {
        if (IsTransferring)
        {
            return;
        }

        if (!File.Exists(path))
        {
            SetStatus("文件不存在，请重新选择。", false);
            return;
        }

        UploadSourcePath = path;
        UploadFileName = Path.GetFileName(path);
        UploadSizeText = DisplayFormat.FileSize(new FileInfo(path).Length);
        SetStatus($"已选择 {UploadFileName}，确认目标目录后即可上传。");
    }
}
