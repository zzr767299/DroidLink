using System.Windows;

namespace DroidLink.App.Services;

public interface IDialogService
{
    void ShowInfo(string title, string message);

    void ShowError(string title, string message);

    bool Confirm(string title, string message);
}

public sealed class DialogService : IDialogService
{
    public void ShowInfo(string title, string message) =>
        Show(title, message, MessageBoxImage.Information);

    public void ShowError(string title, string message) =>
        Show(title, message, MessageBoxImage.Error);

    public bool Confirm(string title, string message) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    private static void Show(string title, string message, MessageBoxImage image) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            message,
            title,
            MessageBoxButton.OK,
            image);
}
