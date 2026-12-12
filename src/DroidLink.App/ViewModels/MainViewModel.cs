using CommunityToolkit.Mvvm.ComponentModel;
using DroidLink.App.Services;

namespace DroidLink.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly INavigationService _navigation;
    private bool _syncingSelection;

    public MainViewModel(
        INavigationService navigation,
        DeviceMonitor monitor,
        HomeViewModel home,
        DevicesViewModel devices,
        WirelessViewModel wireless,
        ApkInstallViewModel install,
        FileTransferViewModel transfer,
        PhotosViewModel photos,
        LogsViewModel logs,
        SettingsViewModel settings)
    {
        _navigation = navigation;
        Monitor = monitor;

        NavigationItems = new[]
        {
            new NavigationItem(PageKeys.Home, "首页概览", "\uE80F", "设备状态与快捷入口", home),
            new NavigationItem(PageKeys.Devices, "设备管理", "\uE8EA", "查看与选择 Android 设备", devices),
            new NavigationItem(PageKeys.Wireless, "无线连接", "\uE701", "通过 Wi-Fi 连接手机", wireless),
            new NavigationItem(PageKeys.Install, "APK 安装", "\uE896", "安装本地 APK 安装包", install),
            new NavigationItem(PageKeys.Transfer, "文件传输", "\uE8B7", "上传与下载文件", transfer),
            new NavigationItem(PageKeys.Photos, "照片管理", "\uE91B", "浏览设备照片元数据", photos),
            new NavigationItem(PageKeys.Logs, "操作日志", "\uE9D9", "查看真实操作记录", logs),
            new NavigationItem(PageKeys.Settings, "软件设置", "\uE713", "ADB 环境与偏好设置", settings)
        };

        _navigation.Navigated += OnNavigated;
        SelectedNavigationItem = NavigationItems.First(item => item.Key == PageKeys.Wireless);
    }

    public DeviceMonitor Monitor { get; }

    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public string ProductName => AppInfo.Name;

    public string Tagline => AppInfo.Tagline;

    public string VersionText => AppInfo.Version;

    public string CurrentPageTitle => SelectedNavigationItem?.Title ?? "首页概览";

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    [ObservableProperty]
    private object? _currentPage;

    private void OnNavigated(object? sender, NavigationChangedEventArgs e)
    {
        _syncingSelection = true;
        SelectedNavigationItem = NavigationItems.FirstOrDefault(item => item.Key == e.Key);
        _syncingSelection = false;

        CurrentPage = e.Page;
        OnPropertyChanged(nameof(CurrentPageTitle));

        if (e.Page is INavigationAware aware)
        {
            _ = aware.OnNavigatedToAsync();
        }
    }

    partial void OnSelectedNavigationItemChanged(NavigationItem? value)
    {
        if (_syncingSelection || value is null)
        {
            return;
        }

        _navigation.Navigate(value.Key);
    }
}
