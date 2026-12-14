namespace RouteFit.Core;

/// <summary>Lifecycle of a VPN connection as reported by the service.</summary>
public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Disconnecting,
    Reconnecting,
    Failed,
    /// <summary>Kill switch engaged, no tunnel: traffic is blocked.</summary>
    Blocked,
    /// <summary>Tunnel is up but exit-IP verification did not confirm routing.</summary>
    ProtectionDegraded,
}

/// <summary>VPN transport protocol. Only implemented protocols are listed as Supported.</summary>
public enum VpnProtocol
{
    WireGuard,
    OpenVpn,
}

/// <summary>IPv6 policy while a tunnel is active.</summary>
public enum Ipv6Mode
{
    /// <summary>Block all IPv6 egress (Tor-style fail-closed). Default.</summary>
    Block,
    /// <summary>Route IPv6 through the tunnel when the server provides it.</summary>
    Route,
    /// <summary>Disable IPv6 on the machine while connected.</summary>
    Disable,
}

public enum ProtocolSupport
{
    Supported,
    Planned,
    Unsupported,
}

/// <summary>A single VPN server endpoint and its WireGuard/OpenVPN parameters.</summary>
public sealed record VpnEndpoint(
    string Id,
    string DisplayName,
    string Country,
    string City,
    string Host,
    int Port,
    VpnProtocol Protocol,
    string PublicKey,
    string? PresharedKey = null,
    string? AllowedIps = "0.0.0.0/0, ::/0",
    string? Dns = null,
    int? Mtu = null,
    bool IsFavorite = false,
    DateTimeOffset? LastUsedUtc = null,
    string? Address = null)
{
    /// <summary>True when the endpoint has the minimum fields needed to attempt a tunnel.</summary>
    public bool IsConnectable =>
        !string.IsNullOrWhiteSpace(Host)
        && Port is > 0 and <= 65535
        && !string.IsNullOrWhiteSpace(PublicKey);
}
