namespace DroidLink.Infrastructure.Adb;

/// <summary>为 adb shell 命令构造 POSIX 单引号参数，避免路径中的空格/引号被 shell 解释。</summary>
public static class AdbShellQuote
{
    public static string Quote(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length == 0)
        {
            return "''";
        }

        return "'" + text.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }
}
