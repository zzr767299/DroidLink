using System.Windows;
using System.Windows.Controls;
using DroidLink.App.ViewModels;

namespace DroidLink.App.Views;

public partial class ApkInstallView : UserControl
{
    public ApkInstallView()
    {
        InitializeComponent();
    }

    private void OnApkDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnApkDrop(object sender, DragEventArgs e)
    {
        if (DataContext is ApkInstallViewModel viewModel &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            viewModel.HandleDroppedFiles(files);
        }

        e.Handled = true;
    }
}
