using DroidLink.Core.Networking;

namespace DroidLink.Core.Abstractions;

/// <summary>读取本机可用的 IPv4 局域网接口，用于确定扫描范围。</summary>
public interface ILocalNetworkProvider
{
    IReadOnlyList<LocalNetwork> GetLocalNetworks();
}
