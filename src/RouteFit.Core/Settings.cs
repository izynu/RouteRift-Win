namespace RouteFit.Core;

/// <summary>Telemetry for an active or most-recent session. Values are real observations.</summary>
public sealed record ConnectionStats(
    long BytesReceived,
    long BytesSent,
    double DownloadBytesPerSecond,
    double UploadBytesPerSecond,
    int LatencyMs,
    DateTimeOffset Since,
    string? ExitIp,
    string? TunnelIp)
{
    public TimeSpan Duration => DateTimeOffset.UtcNow - Since;
    public static ConnectionStats Empty { get; } =
        new(0, 0, 0, 0, 0, DateTimeOffset.UtcNow, null, null);
}

/// <summary>Security settings that map directly onto firewall/DNS behaviour.</summary>
public sealed record SecuritySettings(
    bool KillSwitchEnabled = true,
    /// <summary>Kill switch stays engaged across reboots until the VPN connects.</summary>
    bool AlwaysOn = true,
    bool DnsProtectionEnabled = true,
    Ipv6Mode Ipv6 = Ipv6Mode.Block,
    bool LanAccessAllowed = true,
    string[]? TrustedNetworks = null)
{
    public SecuritySettings() : this(true, true, true, Ipv6Mode.Block, true, null) { }
}

/// <summary>User-facing application settings persisted to JSON.</summary>
public sealed record AppSettings(
    string? SelectedEndpointId = null,
    VpnProtocol PreferredProtocol = VpnProtocol.WireGuard,
    bool AutoConnectOnStartup = false,
    bool AutoConnectOnUntrustedWifi = false,
    bool StartMinimizedToTray = true,
    bool NotificationsEnabled = true,
    string Theme = "dark",
    SecuritySettings? Security = null,
    string[]? SplitTunnelInclude = null,
    string[]? SplitTunnelExclude = null,
    string? SkippedUpdateVersion = null,
    string BackendUrl = "https://api.routefit.example",
    string? AccountEmail = null,
    bool SetupComplete = false,
    bool AutoCheckUpdates = true,
    string UpdateChannel = "stable")
{
    public SecuritySettings SecurityOrDefault => Security ?? new SecuritySettings();
    public static AppSettings Default => new();
}
