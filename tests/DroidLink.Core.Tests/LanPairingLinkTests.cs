using DroidLink.Core.Lan;

namespace DroidLink.Core.Tests;

public sealed class LanPairingLinkTests
{
    [Fact]
    public void Build_ProducesCompactUri()
    {
        var link = LanPairingLink.Build("192.168.1.2", 47800, "405699", "DESKTOP-1");

        Assert.Equal(
            "droidlink://pair?v=1&h=192.168.1.2&p=47800&c=405699&n=DESKTOP-1",
            link);
    }

    [Fact]
    public void Build_EscapesNameWithSpacesAndChinese()
    {
        var link = LanPairingLink.Build("192.168.1.2", 47800, "405699", "张三 的电脑");

        Assert.Contains("n=%E5%BC%A0%E4%B8%89%20%E7%9A%84%E7%94%B5%E8%84%91", link);

        Assert.True(LanPairingLink.TryParse(link, out var candidate, out _));
        Assert.Equal("张三 的电脑", candidate.Name);
    }

    [Fact]
    public void Parse_RoundTripsAllFields()
    {
        var link = LanPairingLink.Build("10.0.2.2", 47805, "123456", "PC-01");

        Assert.True(LanPairingLink.TryParse(link, out var candidate, out var error), error);
        Assert.Equal("10.0.2.2", candidate.Host);
        Assert.Equal(47805, candidate.Port);
        Assert.Equal("123456", candidate.Code);
        Assert.Equal("PC-01", candidate.Name);
    }

    [Fact]
    public void Parse_AcceptsMissingName()
    {
        Assert.True(LanPairingLink.TryParse(
            "droidlink://pair?v=1&h=192.168.1.2&p=47800&c=405699",
            out var candidate,
            out _));

        Assert.Null(candidate.Name);
    }

    [Theory]
    [InlineData("https://pair?v=1&h=192.168.1.2&p=47800&c=405699")]
    [InlineData("droidlink://other?v=1&h=192.168.1.2&p=47800&c=405699")]
    [InlineData("droidlink://pair?v=1&h=192.168.1.2&p=0&c=405699")]
    [InlineData("droidlink://pair?v=1&h=192.168.1.2&p=47800&c=12345")]
    [InlineData("droidlink://pair?v=1&h=192.168.1.2&p=47800&c=abcdef")]
    [InlineData("droidlink://pair?v=1&p=47800&c=405699")]
    [InlineData("not a uri")]
    [InlineData("")]
    public void Parse_RejectsInvalidInput(string value)
    {
        Assert.False(LanPairingLink.TryParse(value, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Parse_IsCaseInsensitiveForScheme()
    {
        Assert.True(LanPairingLink.TryParse(
            "DROIDLINK://PAIR?v=1&h=192.168.1.2&p=47800&c=405699",
            out _,
            out _));
    }
}
