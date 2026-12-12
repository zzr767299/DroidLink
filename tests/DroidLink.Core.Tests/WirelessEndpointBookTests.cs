using DroidLink.Core.Configuration;
using DroidLink.Core.Networking;

namespace DroidLink.Core.Tests;

public sealed class WirelessEndpointBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 21, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Upsert_AddsNewEndpointAtFront()
    {
        var existing = new List<KnownWirelessEndpoint>
        {
            Known("192.168.1.10", 5555, "旧手机", Now.AddDays(-2))
        };

        var result = WirelessEndpointBook.Upsert(
            existing,
            new WirelessEndpoint("192.168.1.20", 37123),
            Now,
            "新手机");

        Assert.Equal(2, result.Count);
        Assert.Equal("192.168.1.20", result[0].Host);
        Assert.Equal("新手机", result[0].Label);
    }

    [Fact]
    public void Upsert_ReplacesExistingEndpointAndKeepsLatestLabel()
    {
        var existing = new List<KnownWirelessEndpoint>
        {
            Known("192.168.1.10", 5555, "旧名称", Now.AddDays(-2))
        };

        var result = WirelessEndpointBook.Upsert(
            existing,
            new WirelessEndpoint("192.168.1.10", 5555),
            Now,
            "Pixel 9");

        var endpoint = Assert.Single(result);
        Assert.Equal("Pixel 9", endpoint.Label);
        Assert.Equal(Now, endpoint.LastConnectedAt);
    }

    [Fact]
    public void Normalize_DropsInvalidEntriesAndDeduplicates()
    {
        var source = new List<KnownWirelessEndpoint?>
        {
            Known("192.168.1.10", 5555, "A", Now.AddDays(-1)),
            Known(" 192.168.1.10 ", 5555, "B", Now),
            Known("", 5555, "空主机", Now),
            Known("bad host", 5555, "含空格", Now),
            Known("192.168.1.11", 0, "端口非法", Now),
            Known("192.168.1.12", 70000, "端口越界", Now),
            null
        };

        var result = WirelessEndpointBook.Normalize(source);

        var endpoint = Assert.Single(result);
        Assert.Equal("192.168.1.10", endpoint.Host);
        Assert.Equal("B", endpoint.Label);
    }

    [Fact]
    public void Normalize_OrdersByLastConnectedAndCapsCapacity()
    {
        var source = Enumerable.Range(1, WirelessEndpointBook.Capacity + 5)
            .Select(index => Known($"192.168.1.{index}", 5555, $"设备{index}", Now.AddMinutes(index)))
            .ToList();

        var result = WirelessEndpointBook.Normalize(source);

        Assert.Equal(WirelessEndpointBook.Capacity, result.Count);
        Assert.Equal("192.168.1.17", result[0].Host);
    }

    [Fact]
    public void Remove_DeletesMatchingEndpointOnly()
    {
        var source = new List<KnownWirelessEndpoint>
        {
            Known("192.168.1.10", 5555, "A", Now),
            Known("192.168.1.20", 5555, "B", Now.AddDays(-1))
        };

        var result = WirelessEndpointBook.Remove(source, new WirelessEndpoint("192.168.1.10", 5555));

        var endpoint = Assert.Single(result);
        Assert.Equal("192.168.1.20", endpoint.Host);
    }

    private static KnownWirelessEndpoint Known(
        string host,
        int port,
        string label,
        DateTimeOffset connectedAt) => new()
    {
        Host = host,
        Port = port,
        Label = label,
        LastConnectedAt = connectedAt
    };
}
