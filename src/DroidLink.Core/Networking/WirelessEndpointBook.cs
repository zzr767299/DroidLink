using DroidLink.Core.Configuration;

namespace DroidLink.Core.Networking;

/// <summary>
/// “最近连接”端点的增删改查规则：去重、按最近连接时间排序、限制条数。
/// 纯内存计算，供设置归一化与 UI 共用。
/// </summary>
public static class WirelessEndpointBook
{
    public const int Capacity = 12;

    public static IReadOnlyList<KnownWirelessEndpoint> Normalize(
        IEnumerable<KnownWirelessEndpoint?>? source)
    {
        if (source is null)
        {
            return Array.Empty<KnownWirelessEndpoint>();
        }

        var map = new Dictionary<string, KnownWirelessEndpoint>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in source)
        {
            if (item is null)
            {
                continue;
            }

            var host = (item.Host ?? string.Empty).Trim();
            if (!IsValidEndpoint(host, item.Port))
            {
                continue;
            }

            var candidate = item.Clone();
            candidate.Host = host;
            candidate.Label = (candidate.Label ?? string.Empty).Trim();

            var key = Key(host, candidate.Port);
            if (!map.TryGetValue(key, out var existing) ||
                existing.LastConnectedAt < candidate.LastConnectedAt)
            {
                map[key] = candidate;
            }
        }

        return map.Values
            .OrderByDescending(item => item.LastConnectedAt)
            .Take(Capacity)
            .ToArray();
    }

    public static IReadOnlyList<KnownWirelessEndpoint> Upsert(
        IEnumerable<KnownWirelessEndpoint?>? source,
        WirelessEndpoint endpoint,
        DateTimeOffset connectedAt,
        string? label)
    {
        if (!IsValidEndpoint(endpoint.Host, endpoint.Port))
        {
            return Normalize(source);
        }

        var key = Key(endpoint.Host, endpoint.Port);
        var list = Normalize(source)
            .Where(item => !string.Equals(Key(item.Host, item.Port), key, StringComparison.OrdinalIgnoreCase))
            .ToList();

        list.Add(new KnownWirelessEndpoint
        {
            Host = endpoint.Host.Trim(),
            Port = endpoint.Port,
            Label = (label ?? string.Empty).Trim(),
            LastConnectedAt = connectedAt
        });

        return Normalize(list);
    }

    public static IReadOnlyList<KnownWirelessEndpoint> Remove(
        IEnumerable<KnownWirelessEndpoint?>? source,
        WirelessEndpoint endpoint)
    {
        var key = Key(endpoint.Host, endpoint.Port);

        return Normalize(source)
            .Where(item => !string.Equals(Key(item.Host, item.Port), key, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static bool IsValidEndpoint(string? host, int port) =>
        !string.IsNullOrWhiteSpace(host) &&
        !host.Contains(':', StringComparison.Ordinal) &&
        !host.Any(char.IsWhiteSpace) &&
        port is >= 1 and <= 65535;

    private static string Key(string host, int port) => $"{host.Trim()}:{port}";
}
