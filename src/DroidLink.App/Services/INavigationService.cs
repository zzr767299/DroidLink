namespace DroidLink.App.Services;

public sealed class NavigationChangedEventArgs : EventArgs
{
    public NavigationChangedEventArgs(string key, object page)
    {
        Key = key;
        Page = page;
    }

    public string Key { get; }

    public object Page { get; }
}

public interface INavigationService
{
    string CurrentKey { get; }

    object? CurrentPage { get; }

    event EventHandler<NavigationChangedEventArgs>? Navigated;

    void Navigate(string key);
}

/// <summary>页面首次进入时的刷新钩子，由 MainViewModel 在导航后调用。</summary>
public interface INavigationAware
{
    Task OnNavigatedToAsync();
}
