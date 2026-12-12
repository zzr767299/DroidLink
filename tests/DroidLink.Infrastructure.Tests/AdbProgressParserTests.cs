using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class AdbProgressParserTests
{
    [Theory]
    [InlineData("[ 42%] /sdcard/Download/file.bin", 42)]
    [InlineData("[100%] /sdcard/file", 100)]
    [InlineData("0% complete", 0)]
    [InlineData("progress: 7 %", 7)]
    [InlineData("[ 1%] a 55% b", 1)]
    public void TryParsePercent_ReturnsFirstValidPercent(string text, int expected)
    {
        var parsed = AdbProgressParser.TryParsePercent(text, out var percent);

        Assert.True(parsed);
        Assert.Equal(expected, percent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no progress here")]
    [InlineData("[150%]")]
    [InlineData("[999%]")]
    public void TryParsePercent_RejectsInvalidInput(string? text)
    {
        var parsed = AdbProgressParser.TryParsePercent(text, out _);

        Assert.False(parsed);
    }
}
