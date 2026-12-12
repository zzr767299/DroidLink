using DroidLink.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DroidLink.App.Services;

public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _provider;

    public NavigationService(IServiceProvider provider)
    {
        _provider = provider;
    }

    public string CurrentKey { get; private set; } = PageKeys.Home;

    public object? CurrentPage { get; private set; }

    public event EventHandler<NavigationChangedEventArgs>? Navigated;

    public void Navigate(string key)
    {
        object page = key switch
        {
            PageKeys.Home => _provider.GetRequiredService<HomeViewModel>(),
            PageKeys.Devices => _provider.GetRequiredService<DevicesViewModel>(),
            PageKeys.Wireless => _provider.GetRequiredService<WirelessViewModel>(),
            PageKeys.Install => _provider.GetRequiredService<ApkInstallViewModel>(),
            PageKeys.Transfer => _provider.GetRequiredService<FileTransferViewModel>(),
            PageKeys.Photos => _provider.GetRequiredService<PhotosViewModel>(),
            PageKeys.Logs => _provider.GetRequiredService<LogsViewModel>(),
            PageKeys.Settings => _provider.GetRequiredService<SettingsViewModel>(),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "未知页面")
        };

        CurrentKey = key;
        CurrentPage = page;
        Navigated?.Invoke(this, new NavigationChangedEventArgs(key, page));
    }
}
