using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace DroidLink.App.Services;

/// <summary>Use Windows' existing mobile hotspot configuration. Never change its credentials.</summary>
internal static class MobileHotspot
{
    internal readonly record struct Result(bool Active, string Message);

    internal static async Task<Result> StartAsync()
    {
        var profile = NetworkInformation.GetInternetConnectionProfile();
        if (profile == null)
            return new(false, "没有可共享的网络，请检查电脑的网络连接。");

        var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
        if (manager == null)
            return new(false, "当前网络接口不支持移动热点。");

        for (var i = 0; i < 12 && manager.TetheringOperationalState == TetheringOperationalState.InTransition; i++)
            await Task.Delay(500).ConfigureAwait(false);

        if (manager.TetheringOperationalState == TetheringOperationalState.Off)
        {
            var result = await manager.StartTetheringAsync();
            if (result.Status != TetheringOperationStatus.Success &&
                manager.TetheringOperationalState != TetheringOperationalState.On)
                return new(false, $"未能开启移动热点（{result.Status}），请检查系统设置。");
        }

        if (manager.TetheringOperationalState != TetheringOperationalState.On)
            return new(false, "移动热点还未就绪，请稍后重试。");

        try
        {
            string ssid = manager.GetCurrentAccessPointConfiguration().Ssid;
            return new(true, string.IsNullOrWhiteSpace(ssid) ? "移动热点已开启" : $"移动热点已开启  ·  {ssid}");
        }
        catch (Exception)
        {
            // Access to hotspot settings may be restricted independently of the switch.
            return new(true, "移动热点已开启");
        }
    }
}
