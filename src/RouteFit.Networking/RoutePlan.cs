using System.Net;
using System.Net.Sockets;

namespace RouteFit.Networking;

/// <summary>A single IPv4/IPv6 route to add to the system routing table.</summary>
public sealed record RouteEntry(
    string DestinationPrefix,
    string? NextHop,
    int InterfaceIndex,
    int Metric,
    bool IsVpn)
{
    /// <summary>Parses "0.0.0.0/0" or "::/0" into (address, prefix length).</summary>
    public static (IPAddress Network, int PrefixLength) ParsePrefix(string prefix)
    {
        var parts = prefix.Split('/');
        if (parts.Length != 2)
            throw new FormatException($"route prefix '{prefix}' is not CIDR");
        var addr = IPAddress.Parse(parts[0]);
        if (!int.TryParse(parts[1], out var len))
            throw new FormatException($"route prefix '{prefix}' has a non-numeric length");
        var max = addr.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        if (len < 0 || len > max)
            throw new FormatException($"route prefix '{prefix}' length {len} exceeds {max}");
        return (addr, len);
    }

    public bool IsValid()
    {
        try { ParsePrefix(DestinationPrefix); return InterfaceIndex >= 0; }
        catch (FormatException) { return false; }
    }
}

/// <summary>
/// The set of route changes needed to bring a tunnel up (and the inverse needed
/// to restore the original table). Computed purely so it can be unit tested
/// without touching a real routing table.
/// </summary>
public sealed class RoutePlan
{
    public IReadOnlyList<RouteEntry> ToAdd { get; }
    public IReadOnlyList<RouteEntry> ToRemove { get; }

    public RoutePlan(IReadOnlyList<RouteEntry> toAdd, IReadOnlyList<RouteEntry> toRemove)
    {
        ToAdd = toAdd;
        ToRemove = toRemove;
    }

    public static RoutePlan Empty { get; } = new(Array.Empty<RouteEntry>(), Array.Empty<RouteEntry>());

    /// <summary>
    /// Builds a full-tunnel plan: route the default prefixes and the server's
    /// /32 via the physical gateway (so the tunnel handshake itself can leave
    /// the machine), then everything else via the tunnel. Mirroring the add set
    /// gives the exact remove set for a clean restore.
    /// </summary>
    public static RoutePlan BuildFullTunnel(
        string serverIp,
        int physicalInterfaceIndex,
        string physicalGateway,
        int tunnelInterfaceIndex,
        bool includeIpv6)
    {
        if (!IPAddress.TryParse(serverIp, out _))
            throw new FormatException($"server IP '{serverIp}' is not valid");

        var add = new List<RouteEntry>
        {
            // Keep the VPN server reachable via the physical NIC.
            new($"{serverIp}/32", physicalGateway, physicalInterfaceIndex, 0, IsVpn: false),
            // Everything else through the tunnel.
            new("0.0.0.0/0", null, tunnelInterfaceIndex, 0, IsVpn: true),
        };
        if (includeIpv6)
            add.Add(new("::/0", null, tunnelInterfaceIndex, 0, IsVpn: true));

        return new RoutePlan(add, add.ToArray());
    }

    /// <summary>
    /// A split-tunnel plan: only the listed destination prefixes go through the
    /// tunnel; everything else uses the physical path.
    /// </summary>
    public static RoutePlan BuildSplitTunnel(
        IEnumerable<string> destinations,
        int tunnelInterfaceIndex)
    {
        var add = destinations
            .Select(d =>
            {
                RouteEntry.ParsePrefix(d); // validate
                return new RouteEntry(d, null, tunnelInterfaceIndex, 0, IsVpn: true);
            })
            .ToList();
        return new RoutePlan(add, add.ToArray());
    }

    /// <summary>Sanity check before applying: every entry must be valid and unique.</summary>
    public bool IsApplicable(out string reason)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in ToAdd)
        {
            if (!r.IsValid()) { reason = $"invalid route {r.DestinationPrefix}"; return false; }
            if (!seen.Add(r.DestinationPrefix)) { reason = $"duplicate route {r.DestinationPrefix}"; return false; }
        }
        reason = "ok";
        return true;
    }
}
