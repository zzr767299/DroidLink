using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Lan;
using DroidLink.Core.Models;
using DroidLink.Core.Networking;

namespace DroidLink.App.ViewModels;

public sealed record WirelessAttempt(
    string Time,
    string Action,
    string Result,
    bool Success);

public sealed partial class WirelessViewModel : PageViewModelBase, INavigationAware
{
    private readonly IAdbService _adb;
    private readonly IOperationLog _log;
    private readonly INavigationService _navigation;
    private readonly WirelessDiscoveryService _discovery;
    private readonly ILanChannel _lan;
    private readonly ILocalNetworkProvider _networks;
    private readonly IAppSettingsService _settings;
    private readonly IShellService _shell;
    private readonly IDialogService _dialogs;
    private string? _selectedAddress;
    private bool _manualAddress;
    private string? _activeHotspot;

    [ObservableProperty]
    private string _hotspotStatus = "启动时未请求开启热点";

    [RelayCommand]
    public async Task StartHotspotAsync()
    {
        _activeHotspot = null;
        HotspotStatus = "正在检查 Windows 移动热点…";
        try
        {
            var result = await Task.Run(MobileHotspot.StartAsync).WaitAsync(TimeSpan.FromSeconds(25));
            _activeHotspot = result.Active ? result.Message : null;
            HotspotStatus = result.Message;
            _log.Write(result.Active ? OperationLogLevel.Information : OperationLogLevel.Warning,
                "移动热点", result.Active ? "移动热点已开启" : result.Message);
            RefreshLan();
        }
        catch (Exception ex)
        {
            HotspotStatus = "移动热点未就绪，可在系统设置中开启。普通局域网仍可使用。";
            _log.Write(OperationLogLevel.Warning, "移动热点", $"{ex.GetType().Name} 0x{ex.HResult:X8}");
        }
    }

    [RelayCommand]
    private void HotspotSettings()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "ms-settings:network-mobilehotspot") { UseShellExecute = true });
        }
        catch (Exception ex) { _dialogs.ShowError("无法打开移动热点设置", ex.Message); }
    }

    public WirelessViewModel(
        DeviceMonitor monitor,
        IAdbService adb,
        IOperationLog log,
        INavigationService navigation,
        WirelessDiscoveryService discovery,
        ILocalNetworkProvider networks,
        IAppSettingsService settings,
        IShellService shell,
        IDialogService dialogs,
        ILanChannel lan)
    {
        Monitor = monitor;
        _adb = adb;
        _log = log;
        _navigation = navigation;
        _discovery = discovery;
        _lan = lan;
        _networks = networks;
        _settings = settings;
        _shell = shell;
        _dialogs = dialogs;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) =>
        {
            if (_navigation.CurrentKey == PageKeys.Wireless) RefreshLan();
        };
        timer.Start();

        _lan.StatusChanged += OnLanStatusChanged;
        ApplyLanStatus(_lan.Status);
    }

    public DeviceMonitor Monitor { get; }

    public WirelessDiscoveryService Discovery => _discovery;

    public ILanChannel Lan => _lan;

    [ObservableProperty]
    private bool _lanRunning;

    [ObservableProperty]
    private string _lanStatusText = "未启动";

    [ObservableProperty]
    private string _lanAddress = "—";

    [ObservableProperty]
    private string _lanPairingCode = "------";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLanQr))]
    private System.Windows.Media.ImageSource? _lanQrImage;

    public bool HasLanQr => LanQrImage is not null;

    [RelayCommand]
    private void RefreshPairingCode() => _lan.RefreshPairingCode();

    [ObservableProperty]
    private bool _hasMultipleAddresses;

    [ObservableProperty]
    private string _lanHint = "";

    private string[] Addresses() => _networks.GetLocalNetworks()
        .Select(n => n.Address.ToString()).Distinct().ToArray();

    private bool IsLocalShare(WirelessEndpoint target) =>
        target.Port == _lan.Status.Port && (Addresses().Contains(target.Host) ||
            target.Host is "localhost" or "127.0.0.1" or "::1");

    private void RefreshLan()
    {
        var status = _lan.Status;
        if (status.IsRunning && status.PairingCodeExpiresAt <= DateTimeOffset.UtcNow)
            _lan.RefreshPairingCode();
        else
            ApplyLanStatus(status);
    }

    [RelayCommand]
    private void SwitchAddress()
    {
        var addresses = Addresses();
        _manualAddress = addresses.Length > 1;
        if (addresses.Length > 0)
            _selectedAddress = addresses[(Array.IndexOf(addresses, _selectedAddress) + 1) % addresses.Length];
        RefreshLan();
    }

    [RelayCommand]
    private void OpenShare()
    {
        try { _shell.OpenDirectory(_settings.Current.DefaultDownloadDirectory); }
        catch (Exception ex) { _dialogs.ShowError("无法打开共享目录", ex.Message); }
    }

    [RelayCommand]
    private void ForgetPhones()
    {
        if (!_dialogs.Confirm("撤销全部配对", "所有手机都需要重新扫码，已传输的文件会保留。继续吗？")) return;
        try { _lan.ForgetAll(); }
        catch (Exception ex) { _dialogs.ShowError("无法撤销配对", ex.Message); }
    }

    private void OnLanStatusChanged(object? sender, LanChannelStatus status)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ApplyLanStatus(status);
            return;
        }

        _ = dispatcher.InvokeAsync(() => ApplyLanStatus(status));
    }

    private void ApplyLanStatus(LanChannelStatus status)
    {
        var networks = _networks.GetLocalNetworks();
        var addresses = networks.Select(n => n.Address.ToString()).Distinct().ToArray();
        HasMultipleAddresses = addresses.Length > 1;
        if (!addresses.Contains(_selectedAddress)) _manualAddress = false;
        if (!_manualAddress) _selectedAddress = addresses.FirstOrDefault();
        if (_activeHotspot != null)
            HotspotStatus = networks.Any(n => n.IsWifiDirect)
                ? _activeHotspot
                : "未检测到热点地址。若系统已关闭热点，请点「开启热点」。";
        status = status with { Address = _selectedAddress };
        LanRunning = status.IsRunning;
        LanHint = status.Message ?? (!LanRunning ? "" : _selectedAddress == null
            ? "未找到局域网地址，请检查网络连接。"
            : $"已保存 {status.PairedDeviceCount} 条配对 · 手机上传到共享目录，电脑放入的文件可在手机上下载。");

        LanStatusText = status.State switch
        {
            LanChannelState.Running => "运行中",
            LanChannelState.Starting => "启动中",
            LanChannelState.Failed => "启动失败",
            _ => "未启动"
        };

        var address = status.IsRunning && !string.IsNullOrWhiteSpace(status.Address)
            ? $"{status.Address}:{status.Port}"
            : "—";

        if (LanAddress == address && LanPairingCode == status.PairingCode && HasLanQr) return;
        LanAddress = address;
        LanPairingCode = status.PairingCode.Length == 6 ? status.PairingCode : "------";
        LanQrImage = BuildPairingQr(status);
    }

    /// <summary>二维码承载 droidlink://pair?... 链接，用手机 DroidLink 扫码配对。</summary>
    private System.Windows.Media.ImageSource? BuildPairingQr(LanChannelStatus status)
    {
        if (!status.IsRunning ||
            string.IsNullOrWhiteSpace(status.Address) ||
            status.PairingCode.Length != 6)
        {
            return null;
        }

        try
        {
            var payload = LanPairingLink.Build(
                status.Address,
                status.Port,
                status.PairingCode,
                name: null);

            var png = DroidLink.Infrastructure.Qr.QrCodeGenerator.CreatePng(payload);
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            _log.Write(OperationLogLevel.Warning, "局域网", $"生成配对二维码失败：{ex.Message}");
            return null;
        }
    }

    public ObservableCollection<WirelessAttempt> Attempts { get; } = new();

    public bool HasAttempts => Attempts.Count > 0;

    [ObservableProperty]
    private string _endpoint = string.Empty;

    [ObservableProperty]
    private string _pairingEndpoint = string.Empty;

    [ObservableProperty]
    private string _pairingCode = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (!WirelessEndpoint.TryParse(Endpoint, out var target, out var error))
        {
            SetStatus(error, false);
            return;
        }

        if (IsLocalShare(target))
        {
            SetStatus("这是本机的文件传输地址。请用手机 DroidLink 扫上方二维码，无需连接 ADB。", false);
            return;
        }

        IsBusy = true;
        SetStatus($"正在连接 {target}…");

        try
        {
            var result = await _adb.ConnectAsync(target.ToString());
            SetStatus(result.Message, result.Success);
            AddAttempt("连接", target.ToString(), result.Message, result.Success);

            if (result.Success)
            {
                Endpoint = target.ToString();
                await Monitor.RefreshAsync();
                await _discovery.RememberAsync(target, ResolveDeviceLabel(target));
            }
        }
        catch (Exception ex)
        {
            SetStatus($"连接过程出现异常：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "无线连接", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PairAsync()
    {
        if (!WirelessEndpoint.TryParse(PairingEndpoint, out var target, out var error))
        {
            SetStatus(error, false);
            return;
        }

        if (IsLocalShare(target))
        {
            SetStatus("这是本机的文件传输地址。请用手机 DroidLink 扫上方二维码，无需连接 ADB。", false);
            return;
        }

        IsBusy = true;
        SetStatus($"正在与 {target} 配对…");

        try
        {
            var result = await _adb.PairAsync(target.ToString(), PairingCode);
            SetStatus(result.Message, result.Success);
            AddAttempt("配对", target.ToString(), result.Message, result.Success);

            if (result.Success)
            {
                SetStatus($"{result.Message}，接下来请在左侧填写连接端口并连接。", true);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"配对过程出现异常：{ex.Message}", false);
            _log.Write(OperationLogLevel.Error, "无线连接", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshDevicesAsync() => await Monitor.RefreshAsync();

    [RelayCommand]
    private void OpenSettings() => _navigation.Navigate(PageKeys.Settings);

    [RelayCommand]
    private void UseDeviceEndpoint(DeviceInfo? device)
    {
        if (device is not null && device.IsWireless)
        {
            Endpoint = device.Serial;
            SetStatus($"已填入已连接设备的地址 {device.Serial}");
        }
    }

    [RelayCommand]
    private async Task DiscoverAsync() => await _discovery.RefreshAsync();

    [RelayCommand]
    private async Task ScanLanAsync() => await _discovery.ScanLanAsync();

    [RelayCommand]
    private async Task ConnectCandidateAsync(WirelessCandidate? candidate)
    {
        if (candidate is null)
        {
            return;
        }

        if (candidate.IsPairing)
        {
            PairingEndpoint = candidate.Address;
            SetStatus($"{candidate.Address} 是配对端口：请填入手机上显示的 6 位配对码后点击“开始配对”。");
            return;
        }

        Endpoint = candidate.Address;
        await ConnectAsync();
    }

    [RelayCommand]
    private async Task ForgetCandidateAsync(WirelessCandidate? candidate)
    {
        if (candidate is null || !candidate.IsKnown)
        {
            return;
        }

        await _discovery.ForgetAsync(candidate.Endpoint);
        SetStatus($"已忘记 {candidate.Address}，下次不再自动列出。");
    }

    private string? ResolveDeviceLabel(WirelessEndpoint target) =>
        Monitor.Devices
            .FirstOrDefault(device =>
                string.Equals(device.Serial, target.ToString(), StringComparison.OrdinalIgnoreCase))
            ?.DisplayName;

    private void AddAttempt(string action, string target, string result, bool success)
    {
        Attempts.Insert(0, new WirelessAttempt(
            DateTime.Now.ToString("HH:mm:ss"),
            $"{action} {target}",
            result,
            success));

        while (Attempts.Count > 20)
        {
            Attempts.RemoveAt(Attempts.Count - 1);
        }

        OnPropertyChanged(nameof(HasAttempts));
    }

    public async Task OnNavigatedToAsync()
    {
        RefreshLan();
        await Monitor.RefreshAsync();
        await _discovery.RefreshAsync();
    }
}
