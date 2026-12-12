using System.Collections.Concurrent;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Configuration;
using DroidLink.Core.Lan;
using DroidLink.Core.Models;
using DroidLink.Core.Networking;

namespace DroidLink.App.Services;

/// <summary>一个可点击连接的无线端点。字段全部来自真实发现结果，不做任何推断。</summary>
public sealed record WirelessCandidate(
    string Host,
    int Port,
    string Title,
    string Subtitle,
    string Badge,
    bool IsKnown,
    bool IsPairing)
{
    public WirelessEndpoint Endpoint => new(Host, Port);

    public string Address => Endpoint.ToString();
}

/// <summary>
/// 无线端点发现中枢：mDNS 自动发现 + 局域网端口扫描 + “最近连接”记忆。
/// 只负责找到端点并给出可点击的候选列表，连接动作仍由 ADB 服务完成。
/// </summary>
public sealed partial class WirelessDiscoveryService : ObservableObject
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(450);
    private const int ScanConcurrency = 48;

    private readonly IAdbService _adb;
    private readonly IAppSettingsService _settings;
    private readonly ILanProbe _probe;
    private readonly ILocalNetworkProvider _networks;
    private readonly IOperationLog _log;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IReadOnlyList<DiscoveredWirelessEndpoint> _mdns = Array.Empty<DiscoveredWirelessEndpoint>();
    private IReadOnlyList<WirelessEndpoint> _scanned = Array.Empty<WirelessEndpoint>();
    private bool _lanScanCompleted;

    public WirelessDiscoveryService(
        IAdbService adb,
        IAppSettingsService settings,
        ILanProbe probe,
        ILocalNetworkProvider networks,
        IOperationLog log,
        Dispatcher dispatcher)
    {
        _adb = adb;
        _settings = settings;
        _probe = probe;
        _networks = networks;
        _log = log;
        _dispatcher = dispatcher;
    }

    [ObservableProperty]
    private IReadOnlyList<WirelessCandidate> _candidates = Array.Empty<WirelessCandidate>();

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "尚未扫描，点击“重新发现”开始";

    [ObservableProperty]
    private DateTimeOffset? _lastScanAt;

    [ObservableProperty]
    private string? _lastError;

    public bool HasCandidates => Candidates.Count > 0;

    public bool HasNoCandidates => !HasCandidates;

    public bool CanDiscover => !IsBusy;

    /// <summary>
    /// 无候选时由空状态文案说明原因；但扫描过程中的进度与扫描结束的结果必须显示出来。
    /// </summary>
    public bool ShowStatus => IsBusy || HasCandidates || _lanScanCompleted ||
                              !string.IsNullOrWhiteSpace(LastError);

    public string LastScanText => LastScanAt is { } time
        ? $"上次扫描 {time:HH:mm:ss}"
        : "本机尚未完成扫描";

    /// <summary>读取 mDNS 广播，并合并“最近连接”记录。</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            IsBusy = true;
            LastError = null;
            StatusText = "正在通过 mDNS 发现无线调试服务…";

            try
            {
                _mdns = await _adb.DiscoverMdnsServicesAsync(cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _mdns = Array.Empty<DiscoveredWirelessEndpoint>();
                LastError = $"mDNS 发现失败：{ex.Message}";
                _log.Write(OperationLogLevel.Warning, "无线发现", LastError);
            }

            Apply();
            LastScanAt = DateTimeOffset.Now;
            StatusText = BuildStatusText();
        }
        finally
        {
            IsBusy = false;
            _gate.Release();
        }
    }

    /// <summary>扫描本机所在网段的 5555 端口（兜底：老系统或 adb tcpip 模式）。</summary>
    public async Task ScanLanAsync(CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            IsBusy = true;
            LastError = null;

            var hosts = _networks.GetLocalNetworks()
                .SelectMany(network => LanScanPlanner.BuildHostList(network.Address, network.PrefixLength))
                .Distinct()
                .ToList();

            if (hosts.Count == 0)
            {
                StatusText = "未找到可扫描的局域网接口，请确认电脑已联网";
                _lanScanCompleted = true;
                OnPropertyChanged(nameof(ShowStatus));
                return;
            }

            StatusText = $"正在扫描局域网（0/{hosts.Count}）…";
            _lanScanCompleted = true;

            var found = new ConcurrentBag<WirelessEndpoint>();
            var completed = 0;
            using var scanGate = new SemaphoreSlim(ScanConcurrency, ScanConcurrency);

            var tasks = hosts.Select(async host =>
            {
                await scanGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (await _probe
                            .IsPortOpenAsync(host, WirelessEndpoint.DefaultPort, ProbeTimeout, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        found.Add(new WirelessEndpoint(host.ToString(), WirelessEndpoint.DefaultPort));
                    }
                }
                catch (OperationCanceledException)
                {
                    // 扫描被取消，保留已完成的结果。
                }
                finally
                {
                    scanGate.Release();
                    var done = Interlocked.Increment(ref completed);
                    if (done % 20 == 0 || done == hosts.Count)
                    {
                        ReportScanProgress($"正在扫描局域网（{done}/{hosts.Count}）…");
                    }
                }
            }).ToArray();

            await Task.WhenAll(tasks).ConfigureAwait(true);

            _scanned = found
                .OrderBy(endpoint => endpoint.Host, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Apply();
            LastScanAt = DateTimeOffset.Now;
            StatusText = _scanned.Count == 0
                ? $"已探测 {hosts.Count} 个地址，未发现开放的 5555 端口"
                : $"扫描完成：发现 {_scanned.Count} 个开放 5555 端口的地址";
        }
        finally
        {
            IsBusy = false;
            _gate.Release();
        }
    }

    /// <summary>记录一次成功连接，供下次一键重连。</summary>
    public async Task RememberAsync(
        WirelessEndpoint endpoint,
        string? label,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var settings = _settings.Current;
            settings.KnownWirelessEndpoints = WirelessEndpointBook
                .Upsert(settings.KnownWirelessEndpoints, endpoint, DateTimeOffset.Now, label)
                .ToList();

            await _settings.SaveAsync(settings, cancellationToken).ConfigureAwait(true);
            _log.Write(OperationLogLevel.Information, "无线发现", $"已记住无线端点 {endpoint}");
            Apply();
        }
        catch (Exception ex)
        {
            _log.Write(OperationLogLevel.Warning, "无线发现", $"保存无线端点失败：{ex.Message}");
        }
    }

    /// <summary>忘记一个端点（只影响本机记忆，不影响手机设置）。</summary>
    public async Task ForgetAsync(
        WirelessEndpoint endpoint,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var settings = _settings.Current;
            settings.KnownWirelessEndpoints = WirelessEndpointBook
                .Remove(settings.KnownWirelessEndpoints, endpoint)
                .ToList();

            await _settings.SaveAsync(settings, cancellationToken).ConfigureAwait(true);
            _log.Write(OperationLogLevel.Information, "无线发现", $"已忘记无线端点 {endpoint}");
            Apply();
        }
        catch (Exception ex)
        {
            _log.Write(OperationLogLevel.Warning, "无线发现", $"移除无线端点失败：{ex.Message}");
        }
    }

    private void Apply()
    {
        var known = _settings.Current.KnownWirelessEndpoints ?? new List<KnownWirelessEndpoint>();
        var candidates = new List<WirelessCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(
            WirelessEndpoint endpoint,
            string source,
            string? label,
            bool isKnown,
            bool isPairing,
            DateTimeOffset? lastConnected = null)
        {
            if (!seen.Add($"{endpoint.Host}:{endpoint.Port}"))
            {
                return;
            }

            var title = string.IsNullOrWhiteSpace(label) ? endpoint.Host : label.Trim();
            var subtitle = lastConnected is { } time
                ? $"{source} · {DescribeTime(time)}"
                : source;

            candidates.Add(new WirelessCandidate(
                endpoint.Host,
                endpoint.Port,
                title,
                subtitle,
                isKnown ? "已记住" : isPairing ? "配对" : "可连接",
                isKnown,
                isPairing));
        }

        // 顺序即优先级：最近连接 → mDNS → 扫描结果 → 配对端口。
        var localAddresses = _networks.GetLocalNetworks().Select(n => n.Address.ToString()).ToHashSet();
        foreach (var item in known)
        {
            // 旧版本可能误记了本机的 HTTP 服务地址。
            if (localAddresses.Contains(item.Host) &&
                item.Port >= LanProtocol.HttpPort &&
                item.Port < LanProtocol.HttpPort + LanProtocol.HttpPortAttempts)
                continue;
            var label = string.Equals(item.DisplayLabel, item.Address, StringComparison.Ordinal)
                ? null
                : item.DisplayLabel;
            Add(item.ToEndpoint(), "最近连接", label, true, false, item.LastConnectedAt);
        }

        foreach (var item in _mdns.Where(item => item.Source == WirelessDiscoverySource.MdnsConnect))
        {
            var knownMatch = known.FirstOrDefault(entry => Same(entry, item.Endpoint));
            Add(item.Endpoint, item.SourceLabel, null, knownMatch is not null, false);
        }

        foreach (var endpoint in _scanned)
        {
            var knownMatch = known.FirstOrDefault(entry => Same(entry, endpoint));
            Add(endpoint, "局域网扫描", null, knownMatch is not null, false);
        }

        foreach (var item in _mdns.Where(item => item.Source == WirelessDiscoverySource.MdnsPairing))
        {
            Add(item.Endpoint, item.SourceLabel, null, false, true);
        }

        Candidates = candidates;
    }

    private string BuildStatusText()
    {
        if (Candidates.Count > 0)
        {
            return $"发现 {Candidates.Count} 个无线端点";
        }

        return _mdns.Count == 0
            ? "mDNS 未发现设备：请确认手机已开启“无线调试”，或点击“扫描局域网”"
            : "已发现服务，但没有可连接的端点";
    }

    private void ReportScanProgress(string text)
    {
        if (_dispatcher.CheckAccess())
        {
            StatusText = text;
            return;
        }

        _ = _dispatcher.InvokeAsync(() => StatusText = text);
    }

    private static bool Same(KnownWirelessEndpoint known, WirelessEndpoint endpoint) =>
        string.Equals(known.Host.Trim(), endpoint.Host.Trim(), StringComparison.OrdinalIgnoreCase) &&
        known.Port == endpoint.Port;

    private static string DescribeTime(DateTimeOffset time)
    {
        var local = time.ToLocalTime();
        var today = DateTimeOffset.Now.Date;

        if (local.Date == today)
        {
            return $"今天 {local:HH:mm}";
        }

        if (local.Date == today.AddDays(-1))
        {
            return $"昨天 {local:HH:mm}";
        }

        return local.ToString("MM-dd HH:mm");
    }

    partial void OnCandidatesChanged(IReadOnlyList<WirelessCandidate> value)
    {
        OnPropertyChanged(nameof(HasCandidates));
        OnPropertyChanged(nameof(HasNoCandidates));
        OnPropertyChanged(nameof(ShowStatus));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanDiscover));
        OnPropertyChanged(nameof(ShowStatus));
    }

    partial void OnLastErrorChanged(string? value) => OnPropertyChanged(nameof(ShowStatus));

    partial void OnLastScanAtChanged(DateTimeOffset? value) =>
        OnPropertyChanged(nameof(LastScanText));
}
