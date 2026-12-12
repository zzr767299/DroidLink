using System.Windows;
using DroidLink.App.ViewModels;

namespace DroidLink.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        FitToWorkArea();
        StateChanged += (_, _) => UpdateWindowState();
    }

    private void FitToWorkArea()
    {
        // 小屏幕上避免初始窗口超出工作区（125% / 150% 缩放的笔记本也能完整显示）。
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 32));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 32));
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void UpdateWindowState()
    {
        var maximized = WindowState == WindowState.Maximized;

        // WindowChrome 无边框窗口最大化时留出系统缩放边框，避免内容被裁切。
        RootLayout.Margin = maximized ? new Thickness(7) : new Thickness(0);

        if (MaximizeButton is not null)
        {
            MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
            MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
        }
    }
}
