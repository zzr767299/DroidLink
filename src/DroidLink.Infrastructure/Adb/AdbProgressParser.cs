using System.Globalization;
using System.Text.RegularExpressions;

namespace DroidLink.Infrastructure.Adb;

/// <summary>解析 adb push/pull 的百分比输出片段（例如 "[ 42%] /sdcard/..."）。</summary>
public static class AdbProgressParser
{
    private static readonly Regex PercentPattern = new(
        @"(?<percent>\d{1,3})\s*%",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool TryParsePercent(string? text, out int percent)
    {
        percent = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = PercentPattern.Match(text);
        return match.Success &&
               int.TryParse(
                   match.Groups["percent"].Value,
                   NumberStyles.Integer,
                   CultureInfo.InvariantCulture,
                   out percent) &&
               percent is >= 0 and <= 100;
    }
}
