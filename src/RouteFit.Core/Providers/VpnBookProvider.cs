namespace RouteFit.Core.Providers;

/// <summary>
/// VPNBook guide-import provider.
///
/// VPNBook publishes free WireGuard/OpenVPN configurations under a shared, public
/// username/password with no registration. It does NOT provide a documented API and
/// its config files are served through its website UI, so RouteFit does NOT scrape
/// or automate VPNBook. Instead this adapter:
///   * surfaces the official download page,
///   * accepts a configuration the user downloaded from it,
///   * validates and normalizes it into a connectable endpoint.
///
/// Security: credentials are SHARED by all VPNBook users; the adapter marks this so
/// the UI can warn before connecting. There is no per-device security.
/// </summary>
public sealed class VpnBookProvider : IVpnProvider
{
    public const string OfficialUrl = "https://www.vpnbook.com/freevpn/wireguard-vpn";

    private readonly ByoWireGuardProvider _inner = new();

    public string Id => "vpnbook";
    public string DisplayName => "VPNBook (free, shared)";
    public string Operator => "VPNBook";
    public bool RequiresAccount => false;
    public bool IsConfigured => _inner.IsConfigured;

    /// <summary>Load a config the user downloaded from the official VPNBook page.</summary>
    public void ImportDownloadedConfig(string text) => _inner.LoadFromText(text, "VPNBook (user-downloaded)");

    public Task<ProviderInfo> GetProviderInfoAsync(CancellationToken ct = default) => Task.FromResult(
        new ProviderInfo(Id, DisplayName, Operator, false, "WireGuard",
            "Free and no account, but credentials are shared by all users and no per-device security. " +
            "Configurations are downloaded manually from the official VPNBook page; RouteFit does not scrape it.",
            OfficialUrl));

    public Task<IReadOnlyList<ProviderLocation>> GetLocationsAsync(CancellationToken ct = default)
        => _inner.GetLocationsAsync(ct);

    public Task<IReadOnlyList<ProviderEndpoint>> GetEndpointsAsync(CancellationToken ct = default)
    {
        // No fabricated locations. Endpoints appear only after the user imports a config.
        return _inner.GetEndpointsAsync(ct).ContinueWith(t =>
        {
            var list = t.Result.Select(e => e with { ProviderId = Id, Source = "VPNBook (user-downloaded)" }).ToList();
            return (IReadOnlyList<ProviderEndpoint>)list;
        }, ct, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public Task<EndpointStatus> GetEndpointStatusAsync(ProviderEndpoint endpoint, CancellationToken ct = default)
        => _inner.GetEndpointStatusAsync(endpoint, ct);

    public Task<ProviderConfigResult> GetConfigurationAsync(ProviderEndpoint endpoint, CancellationToken ct = default)
        => _inner.GetConfigurationAsync(endpoint, ct);

    public Task<ConfigValidation> ValidateConfigurationAsync(string configurationText, CancellationToken ct = default)
        => _inner.ValidateConfigurationAsync(configurationText, ct);

    public Task<RefreshResult> RefreshConfigurationAsync(CancellationToken ct = default)
        => _inner.RefreshConfigurationAsync(ct);

    public Task RevokeDeviceAsync(CancellationToken ct = default) => _inner.RevokeDeviceAsync(ct);

    public void Dispose() => _inner.Dispose();
}
