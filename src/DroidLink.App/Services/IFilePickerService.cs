namespace DroidLink.App.Services;

public interface IFilePickerService
{
    string? PickApkFile();

    string? PickFile(string title);

    string? PickExecutable(string title);

    string? PickFolder(string title);
}
