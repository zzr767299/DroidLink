using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

/// <summary>
/// 照片网格中的一行。
/// 以“行”为单位绑定，虚拟化面板只需创建可见的几行，
/// 避免 500 张照片一次性生成数千个可视元素导致界面卡死。
/// </summary>
public sealed record PhotoRow(IReadOnlyList<PhotoItem> Items);

public sealed partial class PhotosViewModel : PageViewModelBase, INavigationAware
{
    public const string DevicePhotoDirectory = "/sdcard/DCIM";

    private const int PhotoColumns = 4;

    private readonly IAdbService _adb;
    private readonly IActivityStore _activityStore;
    private readonly IAppSettingsService _settings;
    private readonly IOperationLog _log;

    public PhotosViewModel(
        DeviceMonitor monitor,
        IAdbService adb,
        IActivityStore activityStore,
        IAppSettingsService settings,
        IOperationLog log)
    {
        Monitor = monitor;
        _adb = adb;
        _activityStore = activityStore;
        _settings = settings;
        _log = log;
    }

    public DeviceMonitor Monitor { get; }

    public string SourceDirectory => DevicePhotoDirectory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhotos))]
    [NotifyPropertyChangedFor(nameof(PhotoCountText))]
    private IReadOnlyList<PhotoItem> _photos = Array.Empty<PhotoItem>();

    /// <summary>供虚拟化列表使用的按行分组结果。</summary>
    [ObservableProperty]
    private IReadOnlyList<PhotoRow> _photoRows = Array.Empty<PhotoRow>();

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isDownloading;

    public bool HasPhotos => Photos.Count > 0;

    public string PhotoCountText => $"{Photos.Count} 张图片";

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (Monitor.CurrentDevice is not { IsOnline: true } device)
        {
            Photos = Array.Empty<PhotoItem>();
            PhotoRows = Array.Empty<PhotoRow>();
            SetStatus("请先连接一台在线设备，再读取设备照片。", false);
            return;
        }

        IsLoading = true;
        SetStatus($"正在读取 {DevicePhotoDirectory}…");

        try
        {
            var photos = await _adb.ListPhotosAsync(device.Serial, DevicePhotoDirectory);
            Photos = photos;
            PhotoRows = BuildRows(photos);

            SetStatus(
                photos.Count == 0
                    ? "设备 DCIM 目录中未找到图片文件。"
                    : $"已读取 {photos.Count} 张图片（仅元数据，缩略图将在后续阶段接入）。",
                photos.Count > 0);
        }
        catch (Exception ex)
        {
            SetStatus($"读取照片失败：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "照片", ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task DownloadPhotoAsync(PhotoItem? photo)
    {
        if (photo is null)
        {
            return;
        }

        if (Monitor.CurrentDevice is not { IsOnline: true } device)
        {
            SetStatus("设备已断开，无法下载照片。", false);
            return;
        }

        var localDirectory = _settings.Current.DefaultDownloadDirectory;
        IsDownloading = true;
        SetStatus($"正在下载 {photo.FileName}…");

        try
        {
            var result = await _adb.PullFileAsync(
                device.Serial,
                photo.RemotePath,
                localDirectory);

            SetStatus(result.Message, result.Success);

            long size = 0;
            try
            {
                var localFile = Path.Combine(localDirectory, photo.FileName);
                if (File.Exists(localFile))
                {
                    size = new FileInfo(localFile).Length;
                }
            }
            catch (IOException)
            {
                // 仅用于展示。
            }

            await _activityStore.AddTransferAsync(new FileTransferRecord
            {
                Direction = TransferDirection.Download,
                FileName = photo.FileName,
                SourcePath = photo.RemotePath,
                DestinationPath = localDirectory,
                DeviceSerial = device.Serial,
                DeviceName = device.DisplayName,
                Success = result.Success,
                Message = result.Message,
                SizeBytes = size
            });
        }
        catch (Exception ex)
        {
            SetStatus($"下载照片失败：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "照片", ex.Message);
        }
        finally
        {
            IsDownloading = false;
        }
    }

    public Task OnNavigatedToAsync() => Task.CompletedTask;

    private static IReadOnlyList<PhotoRow> BuildRows(IReadOnlyList<PhotoItem> photos)
    {
        if (photos.Count == 0)
        {
            return Array.Empty<PhotoRow>();
        }

        var rows = new List<PhotoRow>((photos.Count + PhotoColumns - 1) / PhotoColumns);

        for (var start = 0; start < photos.Count; start += PhotoColumns)
        {
            var count = Math.Min(PhotoColumns, photos.Count - start);
            var items = new PhotoItem[count];

            for (var index = 0; index < count; index++)
            {
                items[index] = photos[start + index];
            }

            rows.Add(new PhotoRow(items));
        }

        return rows;
    }
}
