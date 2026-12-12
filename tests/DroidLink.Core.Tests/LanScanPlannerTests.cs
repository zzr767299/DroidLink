using System.Net;
using DroidLink.Core.Networking;

namespace DroidLink.Core.Tests;

public sealed class LanScanPlannerTests
{
    [Fact]
    public void BuildHostList_SkipsNetworkBroadcastAndSelf()
    {
        var hosts = LanScanPlanner.BuildHostList(IPAddress.Parse("192.168.1.100"), 24);

        Assert.Equal(253, hosts.Count);
        Assert.DoesNotContain(IPAddress.Parse("192.168.1.100"), hosts);
        Assert.DoesNotContain(IPAddress.Parse("192.168.1.0"), hosts);
        Assert.DoesNotContain(IPAddress.Parse("192.168.1.255"), hosts);
        Assert.Contains(IPAddress.Parse("192.168.1.1"), hosts);
        Assert.Contains(IPAddress.Parse("192.168.1.254"), hosts);
    }

    [Fact]
    public void BuildHostList_LimitsWideSubnetToLocalClassC()
    {
        var hosts = LanScanPlanner.BuildHostList(IPAddress.Parse("10.5.7.20"), 16);

        Assert.Equal(253, hosts.Count);
        Assert.All(hosts, host => Assert.StartsWith("10.5.7.", host.ToString()));
        Assert.DoesNotContain(IPAddress.Parse("10.5.7.20"), hosts);
    }

    [Fact]
    public void BuildHostList_HandlesSmallSubnet()
    {
        var hosts = LanScanPlanner.BuildHostList(IPAddress.Parse("192.168.1.5"), 30);

        var host = Assert.Single(hosts);
        Assert.Equal(IPAddress.Parse("192.168.1.6"), host);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(0)]
    public void BuildHostList_ReturnsEmptyForUnscannablePrefix(int prefix)
    {
        Assert.Empty(LanScanPlanner.BuildHostList(IPAddress.Parse("192.168.1.5"), prefix));
    }

    [Fact]
    public void BuildHostList_ReturnsEmptyForIpv6()
    {
        Assert.Empty(LanScanPlanner.BuildHostList(IPAddress.Parse("fe80::1"), 64));
    }
}
