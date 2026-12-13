using RouteFit.Core;
using RouteFit.Networking;
using Xunit;

/// <summary>Fakes record the order operations happen in, so we can assert the safety ordering.</summary>
file sealed class FakeFirewall : IFirewallManager
{
    public FakeFirewall(List<string> calls) => Calls = calls;
    public List<string> Calls { get; }
    public bool KillSwitchActive { get; private set; }
    public bool ThrowOnEnable { get; set; }
    public Task EnableKillSwitchAsync(KillSwitchPolicy p, CancellationToken ct)
    { if (ThrowOnEnable) throw new InvalidOperationException("fw fail"); Calls.Add("fw-enable"); KillSwitchActive = true; return Task.CompletedTask; }
    public Task DisableKillSwitchAsync(CancellationToken ct) { Calls.Add("fw-disable"); KillSwitchActive = false; return Task.CompletedTask; }
}

file sealed class FakeEngine : ITunnelEngine
{
    public List<string> Calls { get; }
    public bool IsUp { get; private set; }
    public string? TunnelIp => IsUp ? "10.66.0.2" : null;
    public int? InterfaceIndex => IsUp ? 42 : null;
    public bool FailConnect { get; set; }
    private readonly List<string> _calls;
    public FakeEngine(List<string> calls) { _calls = calls; Calls = calls; }
    public Task<TunnelResult> ConnectAsync(VpnEndpoint e, string k, CancellationToken ct)
    { _calls.Add("tunnel-connect"); if (FailConnect) return Task.FromResult(TunnelResult.Fail("connect failed")); IsUp = true; return Task.FromResult(TunnelResult.Ok("10.66.0.2", 42)); }
    public Task DisconnectAsync(CancellationToken ct) { _calls.Add("tunnel-disconnect"); IsUp = false; return Task.CompletedTask; }
    public Task<ConnectionStats> ReadStatsAsync(CancellationToken ct) => Task.FromResult(ConnectionStats.Empty);
}

file sealed class FakeRoutes : IRouteManager
{
    private readonly List<string> _calls;
    public FakeRoutes(List<string> calls) => _calls = calls;
    public Task ApplyAsync(RoutePlan p, CancellationToken ct) { _calls.Add("routes-apply"); return Task.CompletedTask; }
    public Task RestoreAsync(RoutePlan p, CancellationToken ct) { _calls.Add("routes-restore"); return Task.CompletedTask; }
}

file sealed class FakeDns : IDnsManager
{
    private readonly List<string> _calls;
    public FakeDns(List<string> calls) => _calls = calls;
    public Task<DnsSnapshot> CaptureAsync() { _calls.Add("dns-capture"); return Task.FromResult(new DnsSnapshot(new Dictionary<string,string[]>())); }
    public Task ApplyAsync(string s, CancellationToken ct) { _calls.Add("dns-apply"); return Task.CompletedTask; }
    public Task RestoreAsync(DnsSnapshot s, CancellationToken ct) { _calls.Add("dns-restore"); return Task.CompletedTask; }
}

file sealed class FakeVerifier : ITunnelVerifier
{
    public bool TunnelUp { get; set; } = true;
    public Task<VerificationResult> VerifyAsync(ConnectionStats s, CancellationToken ct)
        => Task.FromResult(new VerificationResult(TunnelUp, true, "203.0.113.9", TunnelUp ? "ok" : "tunnel down"));
}

public class ConnectionOrchestratorTests
{
    private static VpnEndpoint Endpoint() => new("id","Name","C","City","vpn.example.net",51820,
        VpnProtocol.WireGuard, WireGuardKeys.GenerateKeyPair().PublicKeyBase64, Dns:"10.66.0.1");

    private static RoutePlan Plan() => RoutePlan.BuildFullTunnel("198.51.100.7", 5, "192.168.1.1", 42, false);

    [Fact]
    public async Task Successful_Connect_Orders_KillSwitch_First()
    {
        var calls = new List<string>();
        var orch = new ConnectionOrchestrator(new FakeEngine(calls), new FakeRoutes(calls),
            new FakeFirewall(calls), new FakeDns(calls), new FakeVerifier());
        var r = await orch.ConnectAsync(Endpoint(), "priv", new SecuritySettings(), Plan(), default);
        Assert.True(r.Success);
        Assert.Equal(ConnectionState.Connected, orch.State);
        Assert.Equal("fw-enable", calls[0]);
        Assert.Contains("tunnel-connect", calls);
        Assert.Contains("routes-apply", calls);
        Assert.Contains("dns-apply", calls);
        Assert.True(calls.IndexOf("tunnel-connect") < calls.IndexOf("routes-apply"));
    }

    [Fact]
    public async Task Failed_Verification_Rolls_Back_And_Does_Not_Report_Connected()
    {
        var calls = new List<string>();
        var verifier = new FakeVerifier { TunnelUp = false };
        var orch = new ConnectionOrchestrator(new FakeEngine(calls), new FakeRoutes(calls),
            new FakeFirewall(calls), new FakeDns(calls), verifier);
        var r = await orch.ConnectAsync(Endpoint(), "priv", new SecuritySettings(), Plan(), default);
        Assert.False(r.Success);
        Assert.NotEqual(ConnectionState.Connected, orch.State);
        Assert.Contains("tunnel-disconnect", calls);
    }

    [Fact]
    public async Task Tunnel_Failure_Releases_KillSwitch_So_User_Not_Stranded()
    {
        var calls = new List<string>();
        var engine = new FakeEngine(calls) { FailConnect = true };
        var fw = new FakeFirewall(calls);
        var orch = new ConnectionOrchestrator(engine, new FakeRoutes(calls), fw, new FakeDns(calls), new FakeVerifier());
        var r = await orch.ConnectAsync(Endpoint(), "priv", new SecuritySettings(), Plan(), default);
        Assert.False(r.Success);
        Assert.Contains("fw-disable", calls);
        Assert.False(fw.KillSwitchActive);
    }

    [Fact]
    public async Task NonConnectable_Endpoint_Rejected_Without_Touching_Network()
    {
        var calls = new List<string>();
        var orch = new ConnectionOrchestrator(new FakeEngine(calls), new FakeRoutes(calls),
            new FakeFirewall(calls), new FakeDns(calls), new FakeVerifier());
        var bad = Endpoint() with { Host = "" };
        var r = await orch.ConnectAsync(bad, "priv", new SecuritySettings(), Plan(), default);
        Assert.False(r.Success);
        Assert.Empty(calls);
    }
}
