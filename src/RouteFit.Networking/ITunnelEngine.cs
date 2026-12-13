using RouteFit.Core;

namespace RouteFit.Networking;

/// <summary>Result of attempting to bring a tunnel up.</summary>
public sealed record TunnelResult(bool Success, string Message, string? TunnelIp = null, int? InterfaceIndex = null)
{
    public static TunnelResult Ok(string tunnelIp, int index) => new(true, "tunnel established", tunnelIp, index);
    public static TunnelResult Fail(string message) => new(false, message);
}

/// <summary>
/// The tunnel engine contract. Implementations own the WireGuard/OpenVPN
/// process and the virtual adapter; callers never touch the kernel directly.
/// </summary>
public interface ITunnelEngine
{
    Task<TunnelResult> ConnectAsync(VpnEndpoint endpoint, string privateKey, CancellationToken ct);
    Task DisconnectAsync(CancellationToken ct);
    bool IsUp { get; }
    string? TunnelIp { get; }
    int? InterfaceIndex { get; }
    Task<ConnectionStats> ReadStatsAsync(CancellationToken ct);
}

/// <summary>Routing table operations, isolated so they can be faked in tests.</summary>
public interface IRouteManager
{
    Task ApplyAsync(RoutePlan plan, CancellationToken ct);
    Task RestoreAsync(RoutePlan plan, CancellationToken ct);
}

/// <summary>Firewall operations for the kill switch.</summary>
public interface IFirewallManager
{
    Task EnableKillSwitchAsync(KillSwitchPolicy policy, CancellationToken ct);
    Task DisableKillSwitchAsync(CancellationToken ct);
    bool KillSwitchActive { get; }
}

/// <summary>DNS configuration snapshot + apply/restore.</summary>
public interface IDnsManager
{
    Task<DnsSnapshot> CaptureAsync();
    Task ApplyAsync(string dnsServer, CancellationToken ct);
    Task RestoreAsync(DnsSnapshot snapshot, CancellationToken ct);
}

/// <summary>Per-interface DNS servers before RouteFit changed anything.</summary>
public sealed record DnsSnapshot(IReadOnlyDictionary<string, string[]> PerInterfaceServers);
