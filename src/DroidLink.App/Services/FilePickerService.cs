using Microsoft.Win32;

namespace DroidLink.App.Services;

public sealed class FilePickerService : IFilePickerService
{
    public string? PickApkFile() => ShowFileDialog(new OpenFileDialog
    {
        Title = "选择 APK 安装包",
        Filter = "APK 安装包 (*.apk)|*.apk|所有文件 (*.*)|*.*",
        CheckFileExists = true,
        Multiselect = false
    });

    public string? PickFile(string title) => ShowFileDialog(new OpenFileDialog
    {
        Title = title,
        Filter = "所有文件 (*.*)|*.*",
        CheckFileExists = true,
        Multiselect = false
    });

    public string? PickExecutable(string title) => ShowFileDialog(new OpenFileDialog
    {
        Title = title,
        Filter = "adb.exe|adb.exe|可执行文件 (*.exe)|*.exe",
        CheckFileExists = true,
        Multiselect = false
    });

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private static string? ShowFileDialog(OpenFileDialog dialog) =>
        dialog.ShowDialog() == true ? dialog.FileName : null;
}
