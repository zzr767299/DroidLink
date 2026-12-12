namespace DroidLink.Core.Abstractions;

public enum LanChannelState
{
    Stopped,
    Starting,
    Running,
    Failed
}

/// <summary>局域网直连通道的运行状态快照。</summary>
public sealed record LanChannelStatus(
    LanChannelState State,
    int Port,
    string? Address,
    string PairingCode,
    DateTimeOffset? PairingCodeExpiresAt,
    int PairedDeviceCount,
    string? Message)
{
    public bool IsRunning => State == LanChannelState.Running;
}

/// <summary>
/// 电脑端局域网通道：HTTP 服务 + UDP 自动发现 + 配对码换令牌。
/// 手机端 App 通过它完成发现、配对与文件收发，不依赖 ADB。
/// </summary>
public interface ILanChannel
{
    LanChannelStatus Status { get; }

    event EventHandler<LanChannelStatus>? StatusChanged;

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>重新生成配对码，返回新码。</summary>
    string RefreshPairingCode();

    void ForgetAll();
}
