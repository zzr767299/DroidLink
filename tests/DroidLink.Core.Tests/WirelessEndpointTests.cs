using DroidLink.Core.Networking;

namespace DroidLink.Core.Tests;

public sealed class WirelessEndpointTests
{
    [Theory]
    [InlineData("192.168.1.10:5555", "192.168.1.10", 5555)]
    [InlineData(" 192.168.1.10:37123 ", "192.168.1.10", 37123)]
    [InlineData("adb://192.168.1.10:4444/", "192.168.1.10", 4444)]
    [InlineData("phone.local:5555", "phone.local", 5555)]
    public void TryParse_ParsesHostAndPort(string input, string host, int port)
    {
        var parsed = WirelessEndpoint.TryParse(input, out var endpoint, out var error);

        Assert.True(parsed, error);
        Assert.Equal(host, endpoint.Host);
        Assert.Equal(port, endpoint.Port);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryParse_UsesDefaultPort_WhenPortOmitted()
    {
        var parsed = WirelessEndpoint.TryParse("192.168.1.20", out var endpoint, out _);

        Assert.True(parsed);
        Assert.Equal(WirelessEndpoint.DefaultPort, endpoint.Port);
        Assert.Equal("192.168.1.20:5555", endpoint.ToString());
    }

    [Fact]
    public void TryParse_SupportsIpv6WithPort()
    {
        var parsed = WirelessEndpoint.TryParse("[fe80::1]:5555", out var endpoint, out _);

        Assert.True(parsed);
        Assert.Equal("fe80::1", endpoint.Host);
        Assert.Equal(5555, endpoint.Port);
        Assert.Equal("[fe80::1]:5555", endpoint.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("192.168.1.10:notaport")]
    [InlineData("192.168.1.10:0")]
    [InlineData("192.168.1.10:70000")]
    [InlineData("bad host:5555")]
    public void TryParse_RejectsInvalidInput(string? input)
    {
        var parsed = WirelessEndpoint.TryParse(input, out _, out var error);

        Assert.False(parsed);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
