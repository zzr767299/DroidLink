using System.Diagnostics;

namespace DroidLink.App.Services;

public interface IShellService
{
    void OpenDirectory(string path);
}

public sealed class ShellService : IShellService
{
    public void OpenDirectory(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }
}
