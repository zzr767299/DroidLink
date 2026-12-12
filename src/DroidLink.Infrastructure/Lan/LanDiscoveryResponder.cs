using System.Net;
using System.Net.Sockets;
using DroidLink.Core.Lan;

namespace DroidLink.Infrastructure.Lan;

/// <summary>
/// 监听 UDP 广播，回答“这里有一台 DroidLink 电脑”。
/// 手机端拿到应答后，用报文来源地址 + 报文里的端口直连，无需手输 IP。
/// </summary>
internal sealed class LanDiscoveryResponder : IAsyncDisposable
{
    private readonly UdpClient _client;
    private readonly Func<LanAnnounce> _announceFactory;
    private readonly Action<string> _onError;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public LanDiscoveryResponder(Func<LanAnnounce> announceFactory, Action<string> onError)
    {
        _announceFactory = announceFactory;
        _onError = onError;

        _client = new UdpClient(AddressFamily.InterNetwork);
        _client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _client.Client.Bind(new IPEndPoint(IPAddress.Any, LanProtocol.DiscoveryPort));
        _client.EnableBroadcast = true;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loop = Task.Run(() => LoopAsync(token));
    }

    public async ValueTask DisposeAsync()
    {
        var cts = _cts;
        _cts = null;
        cts?.Cancel();

        _client.Dispose();

        if (_loop is { } loop)
        {
            try
            {
                await loop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
            {
                // 退出阶段忽略。
            }
        }

        cts?.Dispose();
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var received = await _client.ReceiveAsync(cancellationToken).ConfigureAwait(false);

                if (!LanProtocol.TryParseDiscoveryRequest(received.Buffer))
                {
                    continue;
                }

                var payload = LanProtocol.SerializeAnnounce(_announceFactory());
                await _client
                    .SendAsync(payload, received.RemoteEndPoint, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                _onError(ex.Message);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
