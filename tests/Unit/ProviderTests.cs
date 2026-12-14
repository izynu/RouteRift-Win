using RouteFit.Core;
using RouteFit.Core.Providers;
using Xunit;

public class ProviderTests
{
    private static string Conf()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        return $"[Interface]\nPrivateKey = {priv}\nAddress = 10.66.0.2/32\nDNS = 1.1.1.1\n\n[Peer]\nPublicKey = {pub}\nEndpoint = demo.vpnbook.test:51820\nAllowedIPs = 0.0.0.0/0\n";
    }

    [Fact]
    public async Task Byo_No_Config_Has_No_Endpoints()
    {
        var p = new ByoWireGuardProvider();
        Assert.False(p.IsConfigured);
        Assert.Empty(await p.GetEndpointsAsync());
    }

    [Fact]
    public async Task Byo_Loaded_Config_Exposes_Real_Endpoint()
    {
        var p = new ByoWireGuardProvider();
        p.LoadFromText(Conf());
        Assert.True(p.IsConfigured);
        var eps = await p.GetEndpointsAsync();
        Assert.Single(eps);
        Assert.Equal("demo.vpnbook.test", eps[0].Host);
        Assert.Equal(51820, eps[0].Port);
        Assert.Equal("WireGuard", eps[0].Protocol);
    }

    [Fact]
    public async Task Byo_Validates_Bad_Config()
    {
        var p = new ByoWireGuardProvider();
        var v = await p.ValidateConfigurationAsync("[Interface]\nPrivateKey = nope\n");
        Assert.False(v.Ok);
        Assert.NotNull(v.Error);
    }

    [Fact]
    public async Task VpnBook_Fabricates_No_Endpoints_Before_Import()
    {
        var p = new VpnBookProvider();
        Assert.Empty(await p.GetEndpointsAsync());
    }

    [Fact]
    public async Task VpnBook_Import_Produces_Endpoint_With_Shared_Warning()
    {
        var p = new VpnBookProvider();
        p.ImportDownloadedConfig(Conf());
        var eps = await p.GetEndpointsAsync();
        Assert.Single(eps);
        Assert.Equal("vpnbook", eps[0].ProviderId);
        var info = await p.GetProviderInfoAsync();
        Assert.Contains("shared", info.LimitationNote, StringComparison.OrdinalIgnoreCase);
        Assert.False(info.RequiresAccount);
    }

    [Fact]
    public async Task Registry_Isolates_A_Failing_Provider()
    {
        var reg = new ProviderRegistry();
        reg.Register(new ExplodingProvider());
        reg.Register(new ByoWireGuardProvider());
        var (ok, _, err) = await reg.TryAsync<int>("boom", p => throw new InvalidOperationException("x"));
        Assert.False(ok);
        Assert.Contains("x", err);
        // The healthy provider still works.
        var (ok2, eps, _) = await reg.TryAsync("byo-wireguard", p => p.GetEndpointsAsync());
        Assert.True(ok2);
        Assert.NotNull(eps);
    }

    private sealed class ExplodingProvider : IVpnProvider
    {
        public string Id => "boom"; public string DisplayName => "boom"; public string Operator => "boom";
        public bool RequiresAccount => false; public bool IsConfigured => false;
        public Task<ProviderInfo> GetProviderInfoAsync(CancellationToken ct = default) => throw new Exception("boom");
        public Task<IReadOnlyList<ProviderLocation>> GetLocationsAsync(CancellationToken ct = default) => throw new Exception("boom");
        public Task<IReadOnlyList<ProviderEndpoint>> GetEndpointsAsync(CancellationToken ct = default) => throw new Exception("boom");
        public Task<EndpointStatus> GetEndpointStatusAsync(ProviderEndpoint e, CancellationToken ct = default) => throw new Exception("boom");
        public Task<ProviderConfigResult> GetConfigurationAsync(ProviderEndpoint e, CancellationToken ct = default) => throw new Exception("boom");
        public Task<ConfigValidation> ValidateConfigurationAsync(string t, CancellationToken ct = default) => throw new Exception("boom");
        public Task<RefreshResult> RefreshConfigurationAsync(CancellationToken ct = default) => throw new Exception("boom");
        public Task RevokeDeviceAsync(CancellationToken ct = default) => throw new Exception("boom");
        public void Dispose() { }
    }
}
