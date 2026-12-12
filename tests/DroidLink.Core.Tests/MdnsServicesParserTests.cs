using DroidLink.Core.Networking;

namespace DroidLink.Core.Tests;

public sealed class MdnsServicesParserTests
{
    [Fact]
    public void Parse_ReadsConnectAndPairingPorts()
    {
        const string output =
            "List of discovered mdns services\n" +
            "adb-R58M12345-abcDEF\t_adb-tls-connect._tcp\t192.168.1.5:37123\n" +
            "adb-R58M12345-GhiJKl\t_adb-tls-pairing._tcp\t192.168.1.5:41235\n";

        var endpoints = MdnsServicesParser.Parse(output);

        Assert.Equal(2, endpoints.Count);

        var connect = Assert.Single(endpoints, item => item.Source == WirelessDiscoverySource.MdnsConnect);
        Assert.Equal("192.168.1.5", connect.Endpoint.Host);
        Assert.Equal(37123, connect.Endpoint.Port);
        Assert.Equal("adb-R58M12345-abcDEF", connect.ServiceName);

        var pairing = Assert.Single(endpoints, item => item.Source == WirelessDiscoverySource.MdnsPairing);
        Assert.Equal(41235, pairing.Endpoint.Port);
        Assert.True(pairing.IsPairingPort);
    }

    [Fact]
    public void Parse_TreatsLegacyAdbServiceAsConnectPort()
    {
        const string output = "adb-ABC\t_adb._tcp\t192.168.0.7:5555";

        var endpoints = MdnsServicesParser.Parse(output);

        var endpoint = Assert.Single(endpoints);
        Assert.Equal(WirelessDiscoverySource.MdnsConnect, endpoint.Source);
        Assert.Equal(5555, endpoint.Endpoint.Port);
    }

    [Fact]
    public void Parse_DeduplicatesRepeatedEndpoints()
    {
        const string output =
            "adb-A\t_adb-tls-connect._tcp\t192.168.1.5:37123\n" +
            "adb-B\t_adb-tls-connect._tcp\t192.168.1.5:37123\n";

        var endpoints = MdnsServicesParser.Parse(output);

        Assert.Single(endpoints);
    }

    [Fact]
    public void Parse_IgnoresHeaderNoiseAndUnknownServices()
    {
        const string output =
            "List of discovered mdns services\n" +
            "some-other-service\t_http._tcp\t192.168.1.9:8080\n" +
            "garbage line\n" +
            "adb-C\t_adb-tls-connect._tcp\tnot-an-endpoint\n" +
            "adb-D\t_adb-tls-connect._tcp\t192.168.1.6:41000\n";

        var endpoints = MdnsServicesParser.Parse(output);

        var endpoint = Assert.Single(endpoints);
        Assert.Equal("192.168.1.6", endpoint.Endpoint.Host);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_ReturnsEmptyForBlankInput(string? output)
    {
        Assert.Empty(MdnsServicesParser.Parse(output));
    }
}
