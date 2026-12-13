using System.Net;

namespace RouteFit.Networking;

/// <summary>Direction a WFP filter applies to.</summary>
public enum FilterDirection { Outbound, Inbound }

/// <summary>What to do with a matching flow.</summary>
public enum FilterAction { Permit, Block }

/// <summary>
/// One WFP sublayer filter expressed as data. The Windows applier translates
/// these into FWPM_FILTER0 structures; keeping them pure lets the kill-switch
/// logic be unit tested on any OS.
/// </summary>
public sealed record WfpFilter(
    string Name,
    FilterDirection Direction,
    FilterAction Action,
    string? RemotePrefix = null,
    int? RemotePort = null,
    string? AppPath = null,
    bool Loopback = false);

/// <summary>
/// The kill-switch filter set. The invariant, mirroring RouteRift's fail-closed
/// routing: once engaged, every outbound flow is blocked except (a) the tunnel
/// adapter, (b) loopback, (c) DNS to the configured resolver, and (d) LAN if the
/// user allowed it. Inbound is permitted only on the tunnel.
/// </summary>
public sealed class KillSwitchPolicy
{
    public IReadOnlyList<WfpFilter> Filters { get; }

    private KillSwitchPolicy(IReadOnlyList<WfpFilter> filters) => Filters = filters;

    public const string SublayerName = "RouteFit-KillSwitch";
    public const string ProviderName = "RouteFit";

    /// <summary>
    /// Builds the fail-closed filter set. <paramref name="lanPrefixes"/> is empty
    /// when LAN access is disabled, which means LAN is also blocked.
    /// </summary>
    public static KillSwitchPolicy Build(
        string? tunnelAdapterAlias,
        string? dnsServer,
        IEnumerable<string> lanPrefixes,
        bool allowLan)
    {
        if (string.IsNullOrWhiteSpace(tunnelAdapterAlias))
            throw new ArgumentException("tunnel adapter alias is required", nameof(tunnelAdapterAlias));

        var filters = new List<WfpFilter>
        {
            // Loopback always permitted (local IPC, service pipes).
            new("allow-loopback-out", FilterDirection.Outbound, FilterAction.Permit, Loopback: true),
            new("allow-loopback-in", FilterDirection.Inbound, FilterAction.Permit, Loopback: true),
            // Tunnel traffic permitted.
            new("allow-tunnel-out", FilterDirection.Outbound, FilterAction.Permit, AppPath: null),
            new("allow-tunnel-in", FilterDirection.Inbound, FilterAction.Permit),
        };

        if (!string.IsNullOrWhiteSpace(dnsServer) && IPAddress.TryParse(dnsServer, out _))
        {
            var port = 53;
            filters.Add(new("allow-dns-out", FilterDirection.Outbound, FilterAction.Permit,
                RemotePrefix: $"{dnsServer}/32", RemotePort: port));
        }

        if (allowLan)
        {
            foreach (var prefix in lanPrefixes)
            {
                RouteEntry.ParsePrefix(prefix); // validate
                filters.Add(new($"allow-lan-{prefix}", FilterDirection.Outbound, FilterAction.Permit,
                    RemotePrefix: prefix));
            }
        }

        // The fail-closed default: block everything else outbound.
        filters.Add(new("block-all-else-out", FilterDirection.Outbound, FilterAction.Block));
        return new KillSwitchPolicy(filters);
    }

    /// <summary>True if the policy contains a catch-all outbound block (fail-closed).</summary>
    public bool IsFailClosed =>
        Filters.Any(f => f.Direction == FilterDirection.Outbound
                      && f.Action == FilterAction.Block
                      && f.RemotePrefix is null
                      && !f.Loopback);
}
