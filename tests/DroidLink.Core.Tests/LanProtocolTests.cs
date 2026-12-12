using System.Text;
using DroidLink.Core.Lan;

namespace DroidLink.Core.Tests;

public sealed class LanProtocolTests
{
    [Fact]
    public void DiscoveryRequest_RoundTrips()
    {
        var payload = LanProtocol.SerializeRequest();

        Assert.True(LanProtocol.TryParseDiscoveryRequest(payload));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"type\":\"other\",\"version\":1}")]
    [InlineData("{\"type\":\"droidlink.discover\",\"version\":99}")]
    public void TryParseDiscoveryRequest_RejectsInvalidPayloads(string json)
    {
        Assert.False(LanProtocol.TryParseDiscoveryRequest(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Announce_RoundTrips()
    {
        var announce = new LanAnnounce(
            LanProtocol.DiscoveryResponseType,
            LanProtocol.Version,
            "DESKTOP-1",
            47800,
            "DESKTOP-1",
            true);

        var payload = LanProtocol.SerializeAnnounce(announce);

        Assert.True(LanProtocol.TryParseAnnounce(payload, out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal("DESKTOP-1", parsed!.Name);
        Assert.Equal(47800, parsed.Port);
        Assert.True(parsed.Paired);
    }

    [Theory]
    [InlineData("{\"type\":\"droidlink.announce\",\"version\":1,\"name\":\"PC\",\"port\":0,\"id\":\"x\",\"paired\":false}")]
    [InlineData("{\"type\":\"wrong\",\"version\":1,\"name\":\"PC\",\"port\":47800,\"id\":\"x\",\"paired\":false}")]
    [InlineData("{\"type\":\"droidlink.announce\",\"version\":2,\"name\":\"PC\",\"port\":47800,\"id\":\"x\"}")]
    public void TryParseAnnounce_RejectsInvalidPayloads(string json)
    {
        Assert.False(LanProtocol.TryParseAnnounce(Encoding.UTF8.GetBytes(json), out _));
    }

    [Fact]
    public void PairingCodeLifetime_IsTenMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), LanProtocol.PairingCodeLifetime);
    }
}
