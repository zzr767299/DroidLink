using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DroidLink.App.Services;
using DroidLink.Core.Abstractions;
using DroidLink.Core.Models;

namespace DroidLink.App.ViewModels;

public sealed partial class DevicesViewModel : PageViewModelBase, INavigationAware
{
    private readonly IAdbService _adb;
    private readonly IDialogService _dialogs;
    private readonly IOperationLog _log;
    private readonly INavigationService _navigation;

    public DevicesViewModel(
        DeviceMonitor monitor,
        IAdbService adb,
        IDialogService dialogs,
        IOperationLog log,
        INavigationService navigation)
    {
        Monitor = monitor;
        _adb = adb;
        _dialogs = dialogs;
        _log = log;
        _navigation = navigation;
    }

    public DeviceMonitor Monitor { get; }

    [RelayCommand]
    private async Task RefreshAsync() => await Monitor.RefreshAsync();

    [RelayCommand]
    private async Task RestartAdbAsync()
    {
        if (!_dialogs.Confirm("重启 ADB 服务", "重启期间所有设备连接会短暂中断，确定继续吗？"))
        {
            return;
        }

        SetStatus("正在重启 ADB 服务…");
        var result = await _adb.RestartServerAsync();
        SetStatus(result.Message, result.Success);
        await Monitor.RefreshAsync();
    }

    [RelayCommand]
    private async Task DisconnectAsync(DeviceInfo? device)
    {
        if (device is null)
        {
            return;
        }

        if (!_dialogs.Confirm("断开设备", $"确定要断开 {device.DisplayName}（{device.Serial}）吗？"))
        {
            return;
        }

        SetStatus($"正在断开 {device.DisplayName}…");
        var result = await _adb.DisconnectAsync(device.Serial);
        SetStatus(result.Message, result.Success);

        if (!result.Success && device.ConnectionType == DeviceConnectionType.Usb)
        {
            _log.Write(OperationLogLevel.Information, "设备", "USB 设备需直接拔出数据线断开");
        }

        await Monitor.RefreshAsync();
    }

    [RelayCommand]
    private void InstallForDevice(DeviceInfo? device)
    {
        if (device is null)
        {
            return;
        }

        Monitor.CurrentDevice = device;
        _navigation.Navigate(PageKeys.Install);
    }

    [RelayCommand]
    private void InstallForCurrent()
    {
        if (Monitor.CurrentDevice is { } device)
        {
            InstallForDevice(device);
        }
    }

    [RelayCommand]
    private void OpenTransfer() => _navigation.Navigate(PageKeys.Transfer);

    [RelayCommand]
    private void OpenPhotos() => _navigation.Navigate(PageKeys.Photos);

    [RelayCommand]
    private void OpenSettings() => _navigation.Navigate(PageKeys.Settings);

    [RelayCommand]
    private void OpenWireless() => _navigation.Navigate(PageKeys.Wireless);

    public Task OnNavigatedToAsync() => Monitor.RefreshAsync();
}
