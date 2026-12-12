using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class AdbShellQuoteTests
{
    [Theory]
    [InlineData("/sdcard/DCIM", "'/sdcard/DCIM'")]
    [InlineData("/sdcard/My Folder", "'/sdcard/My Folder'")]
    [InlineData("/sdcard/a;rm -rf", "'/sdcard/a;rm -rf'")]
    [InlineData(null, "''")]
    [InlineData("", "''")]
    public void Quote_WrapsValueInSingleQuotes(string? input, string expected)
    {
        Assert.Equal(expected, AdbShellQuote.Quote(input));
    }

    [Fact]
    public void Quote_EscapesSingleQuote()
    {
        var quoted = AdbShellQuote.Quote("a'b");

        Assert.Equal("'a'\\''b'", quoted);
    }
}
