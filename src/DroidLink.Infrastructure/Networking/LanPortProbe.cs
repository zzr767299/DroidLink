using System.Net;
using System.Net.Sockets;
using DroidLink.Core.Abstractions;

namespace DroidLink.Infrastructure.Networking;

/// <summary>基于 TCP 连接的可达性探测，用于局域网兜底扫描。</summary>
public sealed class LanPortProbe : ILanProbe
{
    public async Task<bool> IsPortOpenAsync(
        IPAddress address,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        using var client = new TcpClient();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (timeout > TimeSpan.Zero)
        {
            linked.CancelAfter(timeout);
        }

        try
        {
            await client.ConnectAsync(address, port, linked.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 探测超时：视为端口未开放。
            return false;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
