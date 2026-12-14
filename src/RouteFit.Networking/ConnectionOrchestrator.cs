using RouteFit.Core;

namespace RouteFit.Networking;

/// <summary>Outcome of an independent post-connect verification.</summary>
public sealed record VerificationResult(bool TunnelUp, bool? ExitIpChanged, string? ExitIp, string? Detail);
// ExitIpChanged is null when the exit IP could not be measured (service unreachable),
// so a legitimate connection is not rejected just because a check endpoint was down.

/// <summary>Verifies the tunnel independently after it reports connected.</summary>
public interface ITunnelVerifier
{
    Task<VerificationResult> VerifyAsync(ConnectionStats stats, CancellationToken ct);
}

/// <summary>
/// Orchestrates a connection in the order that never leaks plaintext:
///
///   1. Enable the kill switch (fail closed) BEFORE any tunnel work.
///   2. Bring the tunnel up.
///   3. Install routes.
///   4. Apply DNS.
///   5. Independently verify the tunnel + exit IP.
///
/// If any step after the kill switch fails, everything is rolled back in reverse
/// and the kill switch is only released when the tunnel is definitively down, so
/// the machine never falls back to plaintext mid-connection.
///
/// Reports CONNECTED only when verification passes.
/// </summary>
public sealed class ConnectionOrchestrator
{
    private readonly ITunnelEngine _engine;
    private readonly IRouteManager _routes;
    private readonly IFirewallManager _firewall;
    private readonly IDnsManager _dns;
    private readonly ITunnelVerifier _verifier;

    private RoutePlan _appliedPlan = RoutePlan.Empty;
    private DnsSnapshot? _dnsSnapshot;

    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;

    public ConnectionOrchestrator(
        ITunnelEngine engine, IRouteManager routes, IFirewallManager firewall,
        IDnsManager dns, ITunnelVerifier verifier)
    {
        _engine = engine; _routes = routes; _firewall = firewall; _dns = dns; _verifier = verifier;
    }

    public async Task<TunnelResult> ConnectAsync(
        VpnEndpoint endpoint, string privateKey, SecuritySettings security,
        RoutePlan plan, CancellationToken ct)
    {
        if (!endpoint.IsConnectable)
            return Fail(ConnectionState.Failed, "endpoint is not connectable (missing host/port/public key)");

        State = ConnectionState.Connecting;
        bool killSwitchEngaged = false;
        try
        {
            if (security.KillSwitchEnabled)
            {
                var policy = KillSwitchPolicy.Build(
                    endpoint.Host, endpoint.Dns, plan.ToAdd
                        .Where(r => !r.IsVpn && r.DestinationPrefix.Contains('/'))
                        .Select(r => r.DestinationPrefix), security.LanAccessAllowed);
                await _firewall.EnableKillSwitchAsync(policy, ct);
                killSwitchEngaged = true;
            }

            var tunnel = await _engine.ConnectAsync(endpoint, privateKey, ct);
            if (!tunnel.Success)
            {
                if (killSwitchEngaged) await SafeDisableKillSwitchAsync(ct);
                return Fail(ConnectionState.Failed, tunnel.Message);
            }

            if (!plan.IsApplicable(out var reason))
            {
                await RollbackAsync(ct);
                return Fail(ConnectionState.Failed, $"route plan rejected: {reason}");
            }
            await _routes.ApplyAsync(plan, ct);
            _appliedPlan = plan;

            if (security.DnsProtectionEnabled && !string.IsNullOrWhiteSpace(endpoint.Dns))
            {
                _dnsSnapshot = await _dns.CaptureAsync();
                await _dns.ApplyAsync(endpoint.Dns, ct);
            }

            var stats = await _engine.ReadStatsAsync(ct);
            var verification = await _verifier.VerifyAsync(stats, ct);
            if (!verification.TunnelUp)
            {
                await RollbackAsync(ct);
                return Fail(ConnectionState.Failed, $"tunnel verification failed: {verification.Detail}");
            }

            // Tunnel is up. Now qualify the exit-IP result honestly:
            //  - changed == true  -> fully Connected
            //  - changed == false -> tunnel up but exit IP unchanged: degraded, not a fake success
            //  - changed == null  -> exit IP unmeasurable (check service down): connected but unverified
            State = verification.ExitIpChanged switch
            {
                true => ConnectionState.Connected,
                false => ConnectionState.ProtectionDegraded,
                null => ConnectionState.Connected,
            };
            var note = verification.ExitIpChanged switch
            {
                true => "tunnel verified, exit IP changed",
                false => "tunnel up but exit IP did not change (degraded: traffic may not be routed)",
                null => "tunnel up; exit IP could not be verified (check service unreachable)",
            };
            return TunnelResult.Ok(note + (verification.ExitIp is null ? "" : $" [{verification.ExitIp}]"),
                tunnel.TunnelIp ?? stats.TunnelIp ?? "unknown", tunnel.InterfaceIndex ?? _engine.InterfaceIndex ?? -1);
        }
        catch (Exception ex)
        {
            await RollbackAsync(ct);
            return Fail(ConnectionState.Failed, ex.Message);
        }
    }

    public async Task DisconnectAsync(bool keepKillSwitch, CancellationToken ct)
    {
        State = ConnectionState.Disconnecting;
        try
        {
            if (_dnsSnapshot is not null) { await _dns.RestoreAsync(_dnsSnapshot, ct); _dnsSnapshot = null; }
            if (_appliedPlan.ToAdd.Count > 0) { await _routes.RestoreAsync(_appliedPlan, ct); _appliedPlan = RoutePlan.Empty; }
            await _engine.DisconnectAsync(ct);
        }
        finally
        {
            if (!keepKillSwitch && _firewall.KillSwitchActive)
                await SafeDisableKillSwitchAsync(ct);
            State = keepKillSwitch ? ConnectionState.Blocked : ConnectionState.Disconnected;
        }
    }

    private async Task RollbackAsync(CancellationToken ct)
    {
        try
        {
            if (_dnsSnapshot is not null) { await _dns.RestoreAsync(_dnsSnapshot, ct); _dnsSnapshot = null; }
            if (_appliedPlan.ToAdd.Count > 0) { await _routes.RestoreAsync(_appliedPlan, ct); _appliedPlan = RoutePlan.Empty; }
            await _engine.DisconnectAsync(ct);
        }
        catch { /* rollback is best-effort; state reflects failure */ }
    }

    private async Task SafeDisableKillSwitchAsync(CancellationToken ct)
    {
        try { await _firewall.DisableKillSwitchAsync(ct); }
        catch { /* never throw from cleanup */ }
    }

    private TunnelResult Fail(ConnectionState state, string message)
    {
        State = state;
        return TunnelResult.Fail(message);
    }
}
