using RouteFit.Core;
using RouteFit.Networking;
using Xunit;

public class VerificationSemanticsTests
{
    // A fake verifier drives the orchestrator's decision logic deterministically.
    private sealed class FakeVerifier : ITunnelVerifier
    {
        private readonly VerificationResult _r;
        public FakeVerifier(VerificationResult r) => _r = r;
        public Task<VerificationResult> VerifyAsync(ConnectionStats s, CancellationToken ct) => Task.FromResult(_r);
    }
    private sealed class OkEngine : ITunnelEngine
    {
        public bool IsUp => true; public string? TunnelIp => "10.66.0.2"; public int? InterfaceIndex => 7;
        public Task<TunnelResult> ConnectAsync(VpnEndpoint e, string k, CancellationToken ct) => Task.FromResult(TunnelResult.Ok("10.66.0.2", 7));
        public Task DisconnectAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<ConnectionStats> ReadStatsAsync(CancellationToken ct) => Task.FromResult(ConnectionStats.Empty);
    }
    private sealed class NoopRoutes : IRouteManager
    { public Task ApplyAsync(RoutePlan p, CancellationToken ct) => Task.CompletedTask; public Task RestoreAsync(RoutePlan p, CancellationToken ct) => Task.CompletedTask; }
    private sealed class NoopFw : IFirewallManager
    { public bool KillSwitchActive => false; public Task EnableKillSwitchAsync(KillSwitchPolicy p, CancellationToken ct) => Task.CompletedTask; public Task DisableKillSwitchAsync(CancellationToken ct) => Task.CompletedTask; }
    private sealed class NoopDns : IDnsManager
    { public Task<DnsSnapshot> CaptureAsync() => Task.FromResult(DnsSnapshot.Empty); public Task ApplyAsync(string s, CancellationToken ct) => Task.CompletedTask; public Task RestoreAsync(DnsSnapshot s, CancellationToken ct) => Task.CompletedTask; }

    private static VpnEndpoint Endpoint() => new("id","N","","","h.example.net",51820,VpnProtocol.WireGuard, WireGuardKeys.GenerateKeyPair().PublicKeyBase64, Address:"10.66.0.2/32");
    private static RoutePlan Plan() => RoutePlan.BuildFullTunnel("198.51.100.7", 3, "192.168.1.1", 7, false);

    [Fact]
    public async Task Changed_Ip_Is_Connected()
    {
        var o = new ConnectionOrchestrator(new OkEngine(), new NoopRoutes(), new NoopFw(), new NoopDns(),
            new FakeVerifier(new(true, true, "203.0.113.9", "ok")));
        var r = await o.ConnectAsync(Endpoint(), "k", new SecuritySettings(), Plan(), default);
        Assert.True(r.Success);
        Assert.Equal(ConnectionState.Connected, o.State);
    }

    [Fact]
    public async Task Unchanged_Ip_Is_Degraded_Not_Fake_Success()
    {
        var o = new ConnectionOrchestrator(new OkEngine(), new NoopRoutes(), new NoopFw(), new NoopDns(),
            new FakeVerifier(new(true, false, "198.51.100.7", "unchanged")));
        var r = await o.ConnectAsync(Endpoint(), "k", new SecuritySettings(), Plan(), default);
        Assert.True(r.Success);
        Assert.Equal(ConnectionState.ProtectionDegraded, o.State);
    }

    [Fact]
    public async Task Unmeasurable_Ip_Does_Not_Reject_Legitimate_Connection()
    {
        var o = new ConnectionOrchestrator(new OkEngine(), new NoopRoutes(), new NoopFw(), new NoopDns(),
            new FakeVerifier(new(true, null, null, "check service down")));
        var r = await o.ConnectAsync(Endpoint(), "k", new SecuritySettings(), Plan(), default);
        Assert.True(r.Success);
        Assert.Equal(ConnectionState.Connected, o.State);
        Assert.Contains("could not be verified", r.Message);
    }

    [Fact]
    public async Task Tunnel_Down_Is_Failure()
    {
        var o = new ConnectionOrchestrator(new OkEngine(), new NoopRoutes(), new NoopFw(), new NoopDns(),
            new FakeVerifier(new(false, null, null, "adapter missing")));
        var r = await o.ConnectAsync(Endpoint(), "k", new SecuritySettings(), Plan(), default);
        Assert.False(r.Success);
        Assert.Equal(ConnectionState.Failed, o.State);
    }
}

public class RouteOwnershipTests
{
    [Fact]
    public void FullTunnel_Keeps_Server_Reachable_And_Defaults_Tunnel()
    {
        var plan = RoutePlan.BuildFullTunnel("198.51.100.7", 3, "192.168.1.1", 7, true);
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "198.51.100.7/32" && !r.IsVpn && r.InterfaceIndex == 3 && r.NextHop == "192.168.1.1");
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "0.0.0.0/0" && r.IsVpn && r.InterfaceIndex == 7);
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "::/0" && r.IsVpn);
    }

    [Fact]
    public void PrefixMask_Is_Correct()
    {
        Assert.Equal("255.255.255.0", RouteFit.Networking.Windows.WindowsRouteManager.PrefixToMask(24, "ipv4"));
        Assert.Equal("0.0.0.0", RouteFit.Networking.Windows.WindowsRouteManager.PrefixToMask(0, "ipv4"));
        Assert.Equal("255.255.255.255", RouteFit.Networking.Windows.WindowsRouteManager.PrefixToMask(32, "ipv4"));
    }
}
