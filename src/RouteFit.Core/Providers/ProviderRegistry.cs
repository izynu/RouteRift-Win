namespace RouteFit.Core.Providers;

/// <summary>
/// Holds the available providers and isolates failures: a provider that throws is
/// reported as unavailable without affecting the others.
/// </summary>
public sealed class ProviderRegistry : IDisposable
{
    private readonly List<IVpnProvider> _providers = new();

    public IReadOnlyList<IVpnProvider> All => _providers;

    public ProviderRegistry Register(IVpnProvider provider)
    {
        _providers.Add(provider);
        return this;
    }

    public static ProviderRegistry CreateDefault()
    {
        var r = new ProviderRegistry();
        r.Register(new ByoWireGuardProvider());
        r.Register(new VpnBookProvider());
        return r;
    }

    public IVpnProvider? Get(string id) => _providers.FirstOrDefault(p => p.Id == id);

    /// <summary>Runs an operation on one provider, converting any failure into a typed result.</summary>
    public async Task<(bool Ok, T? Value, string? Error)> TryAsync<T>(string id, Func<IVpnProvider, Task<T>> op)
    {
        var p = Get(id);
        if (p is null) return (false, default, $"provider '{id}' not registered");
        try { return (true, await op(p), null); }
        catch (Exception ex) { return (false, default, $"{p.DisplayName}: {ex.Message}"); }
    }

    public void Dispose()
    {
        foreach (var p in _providers) { try { p.Dispose(); } catch { } }
        _providers.Clear();
    }
}
