namespace RouteFit.Core.Providers;

/// <summary>
/// Bring-your-own WireGuard provider: the user supplies a .conf. RouteFit validates
/// it and profiles the endpoint. Fully local; no network calls, no account.
/// </summary>
public sealed class ByoWireGuardProvider : IVpnProvider
{
    private WireGuardConfig? _config;
    private string? _sourcePath;

    public string Id => "byo-wireguard";
    public string DisplayName => "Your WireGuard configuration";
    public string Operator => "You (or the server you configured)";
    public bool RequiresAccount => false;
    public bool IsConfigured => _config is not null;

    public void LoadFromText(string text, string? source = null)
    {
        _config = WireGuardConfigParser.Parse(text);
        _sourcePath = source;
    }

    public void LoadFromFile(string path)
        => LoadFromText(File.ReadAllText(path), path);

    public Task<ProviderInfo> GetProviderInfoAsync(CancellationToken ct = default) => Task.FromResult(
        new ProviderInfo(Id, DisplayName, Operator, false, "WireGuard",
            "Works with any WireGuard server you control or are entitled to use.",
            "https://www.wireguard.com/"));

    public async Task<IReadOnlyList<ProviderLocation>> GetLocationsAsync(CancellationToken ct = default)
    {
        var eps = await GetEndpointsAsync(ct);
        return eps.GroupBy(e => e.City).Select(g => new ProviderLocation("", "", g.Key, g.Count())).ToList();
    }

    public Task<IReadOnlyList<ProviderEndpoint>> GetEndpointsAsync(CancellationToken ct = default)
    {
        if (_config is null) return Task.FromResult<IReadOnlyList<ProviderEndpoint>>(Array.Empty<ProviderEndpoint>());
        var e = _config.Endpoint;
        var host = e.Host;
        return Task.FromResult<IReadOnlyList<ProviderEndpoint>>(new[]
        {
            new ProviderEndpoint(Id, e.Id, e.Country, string.IsNullOrWhiteSpace(e.City) ? host : e.City,
                e.Host, e.Port, "WireGuard", Verified: false, Source: _sourcePath ?? "imported .conf")
        });
    }

    public Task<EndpointStatus> GetEndpointStatusAsync(ProviderEndpoint endpoint, CancellationToken ct = default)
        => Task.FromResult(new EndpointStatus(false, null, DateTimeOffset.UtcNow, "BYO: reachability is checked at connect time"));

    public Task<ProviderConfigResult> GetConfigurationAsync(ProviderEndpoint endpoint, CancellationToken ct = default)
        => Task.FromResult(_config is null
            ? new ProviderConfigResult(false, null, "no configuration loaded")
            : new ProviderConfigResult(true, WireGuardKeys.RenderClientConfig(_config.PrivateKey, _config.Endpoint, _config.Address), null));

    public Task<ConfigValidation> ValidateConfigurationAsync(string configurationText, CancellationToken ct = default)
    {
        try
        {
            var cfg = WireGuardConfigParser.Parse(configurationText);
            return Task.FromResult(new ConfigValidation(true, null, cfg.Endpoint));
        }
        catch (Exception ex) { return Task.FromResult(new ConfigValidation(false, ex.Message, null)); }
    }

    public Task<RefreshResult> RefreshConfigurationAsync(CancellationToken ct = default)
        => Task.FromResult(new RefreshResult(true, _config is null ? 0 : 1, null));

    public Task RevokeDeviceAsync(CancellationToken ct = default) { _config = null; return Task.CompletedTask; }

    public void Dispose() { }
}
