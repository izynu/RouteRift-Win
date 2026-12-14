using System.Text.Json;
using RouteFit.Core;
using RouteFit.Diagnostics;
using RouteFit.Networking;
using RouteFit.Networking.Windows;

namespace RouteFit.Service;

/// <summary>
/// Owns the runtime: one orchestrator per service lifetime, the current endpoint,
/// settings, and diagnostics. Translates IPC requests into actions and returns
/// honest responses. Never returns private keys in any response.
/// </summary>
public sealed class RouteFitServiceHost : IDisposable
{
    private readonly SettingsStore _settings = new();
    private readonly ProfileStore _profiles = new();
    private readonly ConnectionOrchestrator _orchestrator;
    private readonly ITunnelEngine _engine;
    private readonly IFirewallManager _firewall;
    private readonly ProtectedKeyStore _keys = new();
    private readonly ITunnelVerifier _verifier;

    public RouteFitServiceHost()
    {
        _engine = CreateEngine();
        var routes = CreateRouteManager();
        _firewall = CreateFirewall();
        var dns = CreateDns();
        _verifier = new PublicIpTunnelVerifier(originalIp: "unknown");
        _orchestrator = new ConnectionOrchestrator(_engine, routes, _firewall, dns, _verifier);
    }

    // The Windows implementations are created only on Windows; other platforms
    // get no-op stubs so the service still builds and the CLI can report state.
    private static ITunnelEngine CreateEngine() => OperatingSystem.IsWindows()
        ? new WireGuardTunnelEngine()
        : new NullEngine();
    private static IRouteManager CreateRouteManager() => OperatingSystem.IsWindows()
        ? new WindowsRouteManager() : new NullRoutes();
    private static IFirewallManager CreateFirewall() => OperatingSystem.IsWindows()
        ? new WfpFirewallManager() : new NullFirewall();
    private static IDnsManager CreateDns() => OperatingSystem.IsWindows()
        ? new WindowsDnsManager() : new NullDns();

    public async Task<IpcResponse> HandleAsync(IpcRequest req, CancellationToken ct)
    {
        try
        {
            return req.Command switch
            {
                IpcCommands.Status => Status(),
                IpcCommands.Connect => await ConnectAsync(req, ct),
                IpcCommands.Disconnect => await DisconnectAsync(ct),
                IpcCommands.Locations => Locations(),
                IpcCommands.Diagnostics => await DiagnosticsAsync(ct),
                IpcCommands.SetKillSwitch => SetKillSwitch(req),
                IpcCommands.SetEndpoint => SetEndpoint(req),
                IpcCommands.ImportConfig => ImportConfig(req),
                IpcCommands.DeleteEndpoint => DeleteEndpoint(req),
                IpcCommands.Shutdown => IpcResponse.Success("shutting down"),
                _ => IpcResponse.Error($"unknown command: {req.Command}"),
            };
        }
        catch (Exception ex)
        {
            return IpcResponse.Error(ex.Message);
        }
    }

    private IpcResponse Status()
        => IpcResponse.Success("ok", state: _orchestrator.State.ToString(),
            exitIp: _engine.TunnelIp,
            data: new { killSwitch = _firewall.KillSwitchActive, tunnelUp = _engine.IsUp });

    private async Task<IpcResponse> ConnectAsync(IpcRequest req, CancellationToken ct)
    {
        var endpointId = req.Args?.GetValueOrDefault("id")
            ?? _settings.Load().SelectedEndpointId;
        var endpoint = _profiles.List().FirstOrDefault(e => e.Id == endpointId);
        if (endpoint is null) return IpcResponse.Error("no endpoint selected");
        var privateKey = _keys.Load(endpoint.Id);
        if (privateKey is null) return IpcResponse.Error("no key stored for this endpoint (import a WireGuard config first)");

        var settings = _settings.Load();

        // Capture the real pre-connection public IP so verification compares
        // against reality, not a placeholder. If unreachable, we still connect
        // but the verifier will report a qualified (unverified-IP) state.
        var originalIp = await PublicIpTunnelVerifier.FetchPublicIpAsync(ct) ?? "unknown";
        if (_verifier is PublicIpTunnelVerifier pv) pv.OriginalIp = originalIp;

        // Discover the real physical path to the VPN endpoint. Never use 0.
        RoutePlan plan;
        if (OperatingSystem.IsWindows())
        {
            var discovery = new WindowsNetworkDiscovery();
            WindowsNetworkDiscovery.PhysicalPath path;
            try
            {
                path = await discovery.ResolvePathAsync(endpoint.Host, ct);
            }
            catch (Exception ex)
            {
                return IpcResponse.Error($"cannot reach VPN endpoint {endpoint.Host}: {ex.Message}");
            }
            // Tunnel interface index is resolved by the engine during connect; pass
            // a provisional value that the route manager re-resolves after the tunnel is up.
            var tunnelIndex = await discovery.GetInterfaceIndexAsync("RouteFit", ct) ?? -1;
            plan = RoutePlan.BuildFullTunnel(
                endpoint.Host, path.InterfaceIndex, path.NextHop, tunnelIndex,
                settings.SecurityOrDefault.Ipv6 != Ipv6Mode.Route);
        }
        else
        {
            plan = RoutePlan.BuildFullTunnel(endpoint.Host, 1, "0.0.0.0", 2, settings.SecurityOrDefault.Ipv6 != Ipv6Mode.Route);
        }

        var result = await _orchestrator.ConnectAsync(endpoint, privateKey, settings.SecurityOrDefault, plan, ct);
        return result.Success
            ? IpcResponse.Success(result.Message, state: _orchestrator.State.ToString(), exitIp: result.TunnelIp)
            : IpcResponse.Error(result.Message);
    }

    private async Task<IpcResponse> DisconnectAsync(CancellationToken ct)
    {
        var settings = _settings.Load();
        await _orchestrator.DisconnectAsync(keepKillSwitch: settings.SecurityOrDefault.AlwaysOn, ct);
        return IpcResponse.Success("disconnected", state: _orchestrator.State.ToString());
    }

    private IpcResponse Locations()
        => IpcResponse.Success("ok", data: _profiles.List()
            .Select(e => new { e.Id, e.DisplayName, e.Country, e.City, e.Protocol, e.IsFavorite })
            .ToList());

    private async Task<IpcResponse> DiagnosticsAsync(CancellationToken ct)
    {
        var runner = new DiagnosticsRunner(() => _engine.IsUp, () => _engine.TunnelIp, () => _firewall.KillSwitchActive);
        var report = await runner.RunAsync(ct);
        return IpcResponse.Success(DiagnosticsRunner.Format(report), data: report);
    }

    private IpcResponse ImportConfig(IpcRequest req)
    {
        var text = req.Args?.GetValueOrDefault("config");
        if (string.IsNullOrWhiteSpace(text))
            return IpcResponse.Error("no configuration text supplied");
        try
        {
            var cfg = WireGuardConfigParser.Parse(text);
            var existed = _profiles.List().Any(e => e.Id == cfg.Endpoint.Id);
            _profiles.AddOrUpdate(cfg.Endpoint);
            _keys.Save(cfg.Endpoint.Id, cfg.PrivateKey);
            _settings.Save(_settings.Load() with { SelectedEndpointId = cfg.Endpoint.Id });
            // Never silently replace: tell the caller it was updated, not new.
            var verb = existed ? "updated" : "imported";
            return IpcResponse.Success($"{verb} {cfg.Endpoint.DisplayName}",
                data: new { id = cfg.Endpoint.Id, name = cfg.Endpoint.DisplayName, host = cfg.Endpoint.Host, isNew = !existed });
        }
        catch (Exception ex)
        {
            return IpcResponse.Error($"invalid configuration: {ex.Message}");
        }
    }

    private IpcResponse DeleteEndpoint(IpcRequest req)
    {
        var id = req.Args?.GetValueOrDefault("id");
        if (string.IsNullOrWhiteSpace(id)) return IpcResponse.Error("missing endpoint id");
        var exists = _profiles.List().Any(e => e.Id == id);
        if (!exists) return IpcResponse.Error("unknown endpoint");
        _profiles.Remove(id);
        _keys.Delete(id);
        var s = _settings.Load();
        if (s.SelectedEndpointId == id) _settings.Save(s with { SelectedEndpointId = null });
        return IpcResponse.Success("deleted");
    }

    private IpcResponse SetKillSwitch(IpcRequest req)
    {
        var want = req.Args?.GetValueOrDefault("enabled") is "true" or "1";
        var s = _settings.Load();
        _settings.Save(s with { Security = s.SecurityOrDefault with { KillSwitchEnabled = want } });
        return IpcResponse.Success($"kill switch {(want ? "enabled" : "disabled")}");
    }

    private IpcResponse SetEndpoint(IpcRequest req)
    {
        var id = req.Args?.GetValueOrDefault("id");
        if (string.IsNullOrWhiteSpace(id)) return IpcResponse.Error("missing endpoint id");
        var endpoint = _profiles.List().FirstOrDefault(e => e.Id == id);
        if (endpoint is null) return IpcResponse.Error("unknown endpoint");
        var s = _settings.Load();
        _settings.Save(s with { SelectedEndpointId = id });
        return IpcResponse.Success($"selected {endpoint.DisplayName}");
    }

    public void Dispose() { }

    private sealed class NullEngine : ITunnelEngine
    {
        public bool IsUp => false;
        public string? TunnelIp => null;
        public int? InterfaceIndex => null;
        public Task<TunnelResult> ConnectAsync(VpnEndpoint e, string k, CancellationToken ct)
            => Task.FromResult(TunnelResult.Fail("VPN tunnel is only supported on Windows"));
        public Task DisconnectAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<ConnectionStats> ReadStatsAsync(CancellationToken ct) => Task.FromResult(ConnectionStats.Empty);
    }
    private sealed class NullRoutes : IRouteManager
    {
        public Task ApplyAsync(RoutePlan p, CancellationToken ct) => Task.CompletedTask;
        public Task RestoreAsync(RoutePlan p, CancellationToken ct) => Task.CompletedTask;
    }
    private sealed class NullFirewall : IFirewallManager
    {
        public bool KillSwitchActive => false;
        public Task EnableKillSwitchAsync(KillSwitchPolicy p, CancellationToken ct) => Task.CompletedTask;
        public Task DisableKillSwitchAsync(CancellationToken ct) => Task.CompletedTask;
    }
    private sealed class NullDns : IDnsManager
    {
        public Task<DnsSnapshot> CaptureAsync() => Task.FromResult(DnsSnapshot.Empty);
        public Task ApplyAsync(string s, CancellationToken ct) => Task.CompletedTask;
        public Task RestoreAsync(DnsSnapshot s, CancellationToken ct) => Task.CompletedTask;
    }
}
