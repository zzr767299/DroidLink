using System.Globalization;
using System.Text.RegularExpressions;
using DroidLink.Core.Models;

namespace DroidLink.Infrastructure.Adb;

/// <summary>
/// 解析 Android toybox / toolbox 的 `ls -la` 输出。
/// 现代格式：权限 链接数 属主 属组 大小 日期 时间 名称。
/// </summary>
public static class RemoteListingParser
{
    private static readonly string[] TimestampFormats =
    {
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd HH:mm:ss"
    };

    private static readonly Regex ModernLine = new(
        @"^(?<perms>[dlbcps-][rwxstST-]{9}[+@.]?)\s+(?<links>\d+)\s+(?<owner>\S+)\s+(?<group>\S+)\s+(?<size>\d+)\s+(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}(?::\d{2})?)\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex LegacyLine = new(
        @"^(?<perms>[dlbcps-][rwxstST-]{9}[+@.]?)\s+(?<owner>\S+)\s+(?<group>\S+)\s+(?<size>\d+)\s+(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2}(?::\d{2})?)\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<RemoteFileEntry> Parse(string? output, string parentDirectory)
    {
        var entries = new List<RemoteFileEntry>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return entries;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim().TrimEnd('\r');
            if (line.Length == 0 ||
                line.StartsWith("total ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = ModernLine.Match(line);
            if (!match.Success)
            {
                match = LegacyLine.Match(line);
            }

            if (!match.Success)
            {
                continue;
            }

            var permissions = match.Groups["perms"].Value;
            var isDirectory = permissions.Length > 0 && permissions[0] == 'd';
            var isSymbolicLink = permissions.Length > 0 && permissions[0] == 'l';

            var name = match.Groups["name"].Value.Trim();
            var linkMarker = name.IndexOf(" -> ", StringComparison.Ordinal);
            if (linkMarker >= 0)
            {
                name = name[..linkMarker].Trim();
            }

            if (name.Length == 0 || name is "." or "..")
            {
                continue;
            }

            _ = long.TryParse(
                match.Groups["size"].Value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var size);

            var lastModified = TryParseTimestamp(
                match.Groups["date"].Value,
                match.Groups["time"].Value);

            entries.Add(new RemoteFileEntry
            {
                Name = name,
                FullPath = Combine(parentDirectory, name),
                IsDirectory = isDirectory,
                IsSymbolicLink = isSymbolicLink,
                SizeBytes = size,
                LastModified = lastModified
            });
        }

        return entries
            .OrderByDescending(entry => entry.IsDirectory)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static DateTimeOffset? TryParseTimestamp(string date, string time)
    {
        var text = $"{date} {time}";
        return DateTime.TryParseExact(
            text,
            TimestampFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal,
            out var parsed)
            ? new DateTimeOffset(parsed)
            : null;
    }

    private static string Combine(string parentDirectory, string name)
    {
        var parent = string.IsNullOrWhiteSpace(parentDirectory) ? "/" : parentDirectory.Trim();
        var trimmed = parent.Length > 1 ? parent.TrimEnd('/') : parent;
        return trimmed == "/" ? "/" + name : trimmed + "/" + name;
    }
}
