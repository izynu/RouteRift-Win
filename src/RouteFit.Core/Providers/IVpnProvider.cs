namespace RouteFit.Core.Providers;

/// <summary>
/// A VPN provider adapter. RouteFit is not tied to one provider; each adapter is
/// isolated, reports its own errors, and never accesses another provider's data.
/// </summary>
public interface IVpnProvider : IDisposable
{
    string Id { get; }            // stable slug, e.g. "byo-wireguard", "vpnbook"
    string DisplayName { get; }   // user-facing
    string Operator { get; }      // who runs the actual exit infrastructure
    bool RequiresAccount { get; } // honest disclosure to the UI
    bool IsConfigured { get; }

    Task<ProviderInfo> GetProviderInfoAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ProviderLocation>> GetLocationsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ProviderEndpoint>> GetEndpointsAsync(CancellationToken ct = default);
    Task<EndpointStatus> GetEndpointStatusAsync(ProviderEndpoint endpoint, CancellationToken ct = default);
    Task<ProviderConfigResult> GetConfigurationAsync(ProviderEndpoint endpoint, CancellationToken ct = default);
    Task<ConfigValidation> ValidateConfigurationAsync(string configurationText, CancellationToken ct = default);
    Task<RefreshResult> RefreshConfigurationAsync(CancellationToken ct = default);
    Task RevokeDeviceAsync(CancellationToken ct = default);
}

/// <summary>Normalized provider metadata, honest about limitations.</summary>
public sealed record ProviderInfo(
    string Id, string DisplayName, string Operator,
    bool RequiresAccount, string Protocol,
    string LimitationNote, string SourceUrl);

/// <summary>A selectable country/city grouping derived from real endpoints only.</summary>
public sealed record ProviderLocation(string CountryCode, string Country, string City, int EndpointCount);

/// <summary>A concrete connect target. Never fabricated; comes from a real provider source.</summary>
public sealed record ProviderEndpoint(
    string ProviderId, string Id, string CountryCode, string City, string Host, int Port,
    string Protocol, bool Verified, string Source);

public sealed record EndpointStatus(bool Reachable, int? LatencyMs, DateTimeOffset CheckedUtc, string? Detail);

public sealed record ProviderConfigResult(bool Ok, string? Configuration, string? Error);

public sealed record ConfigValidation(bool Ok, string? Error, VpnEndpoint? Endpoint);

public sealed record RefreshResult(bool Ok, int EndpointCount, string? Error);

/// <summary>Raised by a provider adapter; isolated so one bad provider cannot crash the app.</summary>
public sealed class ProviderException : Exception
{
    public ProviderException(string message, Exception? inner = null) : base(message, inner) { }
}
