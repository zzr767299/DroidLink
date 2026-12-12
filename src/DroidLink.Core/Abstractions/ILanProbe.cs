using System.Net;

namespace DroidLink.Core.Abstractions;

/// <summary>探测单个 TCP 端口是否开放，用于局域网兜底扫描。</summary>
public interface ILanProbe
{
    Task<bool> IsPortOpenAsync(
        IPAddress address,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
