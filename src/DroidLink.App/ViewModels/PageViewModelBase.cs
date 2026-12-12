using CommunityToolkit.Mvvm.ComponentModel;

namespace DroidLink.App.ViewModels;

/// <summary>页面 ViewModel 的公共状态：内联状态提示与成功/失败样式。</summary>
public abstract partial class PageViewModelBase : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _statusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIsSuccess))]
    [NotifyPropertyChangedFor(nameof(StatusIsFailure))]
    private bool _lastOperationSucceeded = true;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public bool StatusIsSuccess => LastOperationSucceeded;

    public bool StatusIsFailure => !LastOperationSucceeded;

    protected void SetStatus(string message, bool success = true)
    {
        StatusMessage = message;
        LastOperationSucceeded = success;
    }
}

public sealed record NavigationItem(
    string Key,
    string Title,
    string Glyph,
    string Description,
    object ViewModel);
