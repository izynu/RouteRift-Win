namespace RouteFit.Core;

/// <summary>Loads/saves VPN endpoint profiles (no private keys stored here).</summary>
public sealed class ProfileStore
{
    private readonly string _path;
    public ProfileStore(string? path = null) => _path = path ?? RouteFitPaths.ProfilesFile;

    public IReadOnlyList<VpnEndpoint> List() => JsonStore.Load<List<VpnEndpoint>>(_path) ?? new List<VpnEndpoint>();
    public void SaveAll(IEnumerable<VpnEndpoint> endpoints) => JsonStore.Save(_path, endpoints.ToList());
    public void AddOrUpdate(VpnEndpoint endpoint)
    {
        var all = List().Where(e => e.Id != endpoint.Id).Append(endpoint).ToList();
        SaveAll(all);
    }
    public void Remove(string id) => SaveAll(List().Where(e => e.Id != id));
}
