using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed partial class HomeViewModel : PageViewModelBase, INavigationAware
{
    private readonly IActivityStore _activityStore;
    private readonly IOperationLog _operationLog;
    private readonly INavigationService _navigation;

    public HomeViewModel(
        DeviceMonitor monitor,
        IActivityStore activityStore,
        IOperationLog operationLog,
        INavigationService navigation)
    {
        Monitor = monitor;
        _activityStore = activityStore;
        _operationLog = operationLog;
        _navigation = navigation;
    }

    public DeviceMonitor Monitor { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecentInstall))]
    [NotifyPropertyChangedFor(nameof(RecentInstallText))]
    [NotifyPropertyChangedFor(nameof(RecentInstallHint))]
    private ApkInstallRecord? _recentInstall;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecentTransfer))]
    [NotifyPropertyChangedFor(nameof(RecentTransferText))]
    [NotifyPropertyChangedFor(nameof(RecentTransferHint))]
    private FileTransferRecord? _recentTransfer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecentOperations))]
    private IReadOnlyList<OperationLogEntry> _recentOperations = Array.Empty<OperationLogEntry>();

    public bool HasRecentInstall => RecentInstall is not null;

    public string RecentInstallText => RecentInstall?.FileName ?? "暂无安装记录";

    public string RecentInstallHint => RecentInstall is { } record
        ? $"{DisplayFormat.RelativeTime(record.Timestamp)} · {(record.Success ? "安装成功" : "安装失败")}"
        : "安装结果会记录在这里";

    public bool HasRecentTransfer => RecentTransfer is not null;

    public string RecentTransferText => RecentTransfer?.FileName ?? "暂无传输记录";

    public string RecentTransferHint => RecentTransfer is { } record
        ? $"{DisplayFormat.RelativeTime(record.Timestamp)} · {(record.Success ? "传输成功" : "传输失败")}"
        : "上传或下载文件后会显示真实记录";

    public bool HasRecentOperations => RecentOperations.Count > 0;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var installs = await _activityStore.GetApkInstallsAsync();
        var transfers = await _activityStore.GetTransfersAsync();

        RecentInstall = installs.FirstOrDefault();
        RecentTransfer = transfers.FirstOrDefault();
        RecentOperations = _operationLog.GetEntries().Take(5).ToArray();
    }

    [RelayCommand]
    private void GoTo(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            _navigation.Navigate(key);
        }
    }

    public async Task OnNavigatedToAsync() => await RefreshAsync();
}
