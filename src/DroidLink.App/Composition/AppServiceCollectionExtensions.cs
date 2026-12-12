using System.Windows;
using System.Windows.Threading;
using DroidLink.App.Services;
using DroidLink.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DroidLink.App.Composition;

public static class AppServiceCollectionExtensions
{
    /// <summary>注册 App 层服务、页面 ViewModel 与主窗口。</summary>
    public static IServiceCollection AddDroidLinkApp(this IServiceCollection services)
    {
        services.AddSingleton(_ => Dispatcher.CurrentDispatcher);

        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IFilePickerService, FilePickerService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IShellService, ShellService>();
        services.AddSingleton<DeviceMonitor>();
        services.AddSingleton<WirelessDiscoveryService>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<DevicesViewModel>();
        services.AddSingleton<WirelessViewModel>();
        services.AddSingleton<ApkInstallViewModel>();
        services.AddSingleton<RemoteBrowserViewModel>();
        services.AddSingleton<FileTransferViewModel>();
        services.AddSingleton<PhotosViewModel>();
        services.AddSingleton<LogsViewModel>();
        services.AddSingleton<SettingsViewModel>();

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        return services;
    }
}
