using System.Net;
using System.Net.Sockets;
using DroidLink.Infrastructure.Networking;

namespace DroidLink.Infrastructure.Tests;

public sealed class LanPortProbeTests
{
    [Fact]
    public async Task IsPortOpen_DetectsListeningPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var probe = new LanPortProbe();
        var open = await probe.IsPortOpenAsync(IPAddress.Loopback, port, TimeSpan.FromSeconds(3));

        Assert.True(open);
    }

    [Fact]
    public async Task IsPortOpen_ReturnsFalseForClosedPort()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        var probe = new LanPortProbe();
        var open = await probe.IsPortOpenAsync(
            IPAddress.Loopback,
            port,
            TimeSpan.FromMilliseconds(300));

        Assert.False(open);
    }
}
