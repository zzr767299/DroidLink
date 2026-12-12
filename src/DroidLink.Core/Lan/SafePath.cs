namespace DroidLink.Core.Lan;

/// <summary>
/// 把客户端传来的相对路径解析成固定根目录下的绝对路径。
/// 任何可能逃逸根目录、指向设备、或使用 Windows 保留名的路径都会被拒绝。
/// </summary>
public static class SafePath
{
    private static readonly string[] ReservedNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>解析相对路径；成功时 fullPath 一定位于 root 之内。</summary>
    public static bool TryResolve(
        string? root,
        string? relativePath,
        out string fullPath,
        out string error)
    {
        fullPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(root))
        {
            error = "根目录未配置";
            return false;
        }

        string rootFull;
        try
        {
            rootFull = Path.GetFullPath(root);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "根目录无效";
            return false;
        }

        var relative = (relativePath ?? string.Empty).Trim().Replace('\\', '/');

        if (relative.Contains('\0', StringComparison.Ordinal))
        {
            error = "路径包含非法字符";
            return false;
        }

        // UNC 网络路径（//server/share）直接拒绝，避免指向非本机资源。
        if (relative.StartsWith("//", StringComparison.Ordinal))
        {
            error = "不支持网络共享路径";
            return false;
        }

        // 允许以 / 开头的“站点内绝对路径”，去掉前导斜杠后仍按相对路径校验。
        relative = relative.TrimStart('/');

        // 盘符（C:）、NTFS 备用数据流（name:stream）、UNC 一律拒绝。
        if (relative.Contains(':', StringComparison.Ordinal))
        {
            error = "路径不能包含盘符或冒号";
            return false;
        }

        if (Path.IsPathRooted(relative))
        {
            error = "只支持相对路径";
            return false;
        }

        foreach (var segment in relative.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or "..")
            {
                continue;
            }

            var name = segment.TrimEnd('.').TrimEnd(' ');
            if (name.Length == 0)
            {
                error = "路径包含无效的目录名";
                return false;
            }

            // Windows 把 NUL.txt 也当作设备 NUL，只看第一个点之前的主干名。
            var stem = name;
            var dot = stem.IndexOf('.');
            if (dot > 0)
            {
                stem = stem[..dot];
            }

            if (ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
            {
                error = "路径包含系统保留名";
                return false;
            }
        }

        string combined;
        try
        {
            combined = Path.GetFullPath(
                Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "路径无效";
            return false;
        }

        var normalizedRoot = rootFull.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);

        if (!string.Equals(combined, normalizedRoot, StringComparison.OrdinalIgnoreCase) &&
            !combined.StartsWith(
                normalizedRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
        {
            error = "路径超出允许的根目录";
            return false;
        }

        fullPath = combined;
        return true;
    }

    /// <summary>把绝对路径转为相对根目录的路径，用于回显。</summary>
    public static string ToRelative(string root, string fullPath)
    {
        var normalizedRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var normalized = Path.GetFullPath(fullPath);
        if (!normalized.StartsWith(
                normalizedRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return normalized[(normalizedRoot.Length + 1)..].Replace('\\', '/');
    }
}
