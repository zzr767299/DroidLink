using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed record RemotePathSelection(string Path, bool IsDirectory);

/// <summary>
/// 设备文件浏览器：真实调用 adb shell ls -la，供文件传输页选择下载文件或上传目录。
/// </summary>
public sealed partial class RemoteBrowserViewModel : ObservableObject
{
    private readonly IAdbService _adb;
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    public RemoteBrowserViewModel(DeviceMonitor monitor, IAdbService adb)
    {
        Monitor = monitor;
        _adb = adb;

        Monitor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DeviceMonitor.CurrentDevice))
            {
                OnPropertyChanged(nameof(DeviceText));
                if (Monitor.CurrentDevice is not { IsOnline: true })
                {
                    Entries = Array.Empty<RemoteFileEntry>();
                    StatusIsError = true;
                    StatusMessage = "请先连接一台在线设备";
                }
            }
        };
    }

    public event EventHandler<RemotePathSelection>? PathSelected;

    public DeviceMonitor Monitor { get; }

    public string DeviceText => Monitor.CurrentDevice is { IsOnline: true } device
        ? device.DisplayName
        : "未连接设备";

    [ObservableProperty]
    private string _currentPath = "/sdcard";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEntries))]
    private IReadOnlyList<RemoteFileEntry> _entries = Array.Empty<RemoteFileEntry>();

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _statusIsError;

    public bool HasEntries => Entries.Count > 0;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public bool CanGoUp => CurrentPath.Length > 1;

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync(CurrentPath);

    [RelayCommand]
    private async Task GoUpAsync()
    {
        if (!CanGoUp)
        {
            return;
        }

        await LoadAsync(GetParent(CurrentPath));
    }

    [RelayCommand]
    private async Task OpenAsync(RemoteFileEntry? entry)
    {
        if (entry is { IsDirectory: true })
        {
            await LoadAsync(entry.FullPath);
        }
    }

    [RelayCommand]
    private void SelectAsDownload(RemoteFileEntry? entry)
    {
        if (entry is null || entry.IsDirectory)
        {
            return;
        }

        PathSelected?.Invoke(this, new RemotePathSelection(entry.FullPath, IsDirectory: false));
        StatusIsError = false;
        StatusMessage = $"已选择下载文件：{entry.Name}";
    }

    [RelayCommand]
    private void SelectAsUploadDirectory(RemoteFileEntry? entry)
    {
        if (entry is null || !entry.IsDirectory)
        {
            return;
        }

        PathSelected?.Invoke(this, new RemotePathSelection(entry.FullPath, IsDirectory: true));
        StatusIsError = false;
        StatusMessage = $"已设为上传目录：{entry.FullPath}";
    }

    public async Task LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!await _loadGate.WaitAsync(0, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            var normalized = NormalizePath(path);

            if (Monitor.CurrentDevice is not { IsOnline: true } device)
            {
                Entries = Array.Empty<RemoteFileEntry>();
                StatusIsError = true;
                StatusMessage = "请先连接一台在线设备，再浏览设备文件。";
                return;
            }

            IsLoading = true;
            StatusIsError = false;
            StatusMessage = $"正在读取 {normalized}…";

            var result = await _adb.ListDirectoryAsync(device.Serial, normalized, cancellationToken);

            if (result.Success)
            {
                CurrentPath = normalized;
                Entries = result.Entries;
                StatusIsError = false;
                StatusMessage = result.Message;
            }
            else
            {
                Entries = Array.Empty<RemoteFileEntry>();
                StatusIsError = true;
                StatusMessage = result.Message;
            }
        }
        catch (OperationCanceledException)
        {
            StatusIsError = false;
            StatusMessage = "读取已取消";
        }
        catch (Exception ex)
        {
            Entries = Array.Empty<RemoteFileEntry>();
            StatusIsError = true;
            StatusMessage = $"读取设备目录失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            _loadGate.Release();
        }
    }

    partial void OnCurrentPathChanged(string value)
    {
        OnPropertyChanged(nameof(CanGoUp));
    }

    private static string NormalizePath(string? path)
    {
        var text = string.IsNullOrWhiteSpace(path) ? "/sdcard" : path.Trim();
        if (!text.StartsWith('/'))
        {
            text = "/" + text;
        }

        return text.Length > 1 ? text.TrimEnd('/') : text;
    }

    private static string GetParent(string path)
    {
        var trimmed = path.TrimEnd('/');
        if (trimmed.Length <= 1)
        {
            return "/";
        }

        var slash = trimmed.LastIndexOf('/');
        return slash <= 0 ? "/" : trimmed[..slash];
    }
}
