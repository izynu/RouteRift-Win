# RouteFit Feature Matrix

Status values:

- **Implemented**: present in source and unit tested where the logic is
  cross-platform.
- **Implemented-pending-Windows-validation**: code is written and compiles, but
  the behavior needs a live Windows kernel (WFP, Wintun, WireGuardNT, `netsh`,
  the service host) and has not yet been validated there.
- **Planned**: designed or listed as a goal, not yet implemented.
- **Unsupported**: not provided and not currently planned.

| Feature | Status | Notes |
|---|---|---|
| WireGuard connect / disconnect | Implemented-pending-Windows-validation | `WireGuardTunnelEngine` drives `wireguard.exe /installtunnelservice` and `/uninstalltunnelservice`, waits for a handshake via `wg show latest-handshakes`. Orchestration order and rollback are unit tested with fakes. Needs a real tunnel to validate. |
| Full-device routing | Implemented-pending-Windows-validation | `RoutePlan.BuildFullTunnel` adds the server `/32` via the physical gateway and `0.0.0.0/0` via the tunnel; `WindowsRouteManager` applies with `netsh`. Needs a live routing table to validate. |
| IPv4 | Implemented-pending-Windows-validation | IPv4 default route and DNS are the primary path. Needs live validation. |
| IPv6 block | Implemented-pending-Windows-validation | Default `Ipv6Mode.Block`. IPv6 is excluded from the tunnel route when not routed. `DiagnosticsRunner.CheckIpv6Async` actively probes for a direct IPv6 leak. The per-packet IPv6 block relies on WFP filters and needs Windows validation. |
| Kill switch | Implemented-pending-Windows-validation | `KillSwitchPolicy` builds a fail-closed filter set (permits for tunnel, loopback, DNS, optional LAN, then a catch-all block). `WfpFirewallManager` refuses a non-fail-closed policy and owns its own WFP provider and sublayer. Policy construction and `IsFailClosed` are unit tested; the WFP applier needs Windows validation. |
| Always-on | Implemented-pending-Windows-validation | `SecuritySettings.AlwaysOn` defaults true. The orchestrator applies the kill switch first and keeps it on disconnect when asked. Persistence across reboot depends on WFP persistent/boot-time filters and a service start policy, which need Windows validation. |
| DNS protection | Implemented-pending-Windows-validation | `WindowsDnsManager` snapshots per-adapter servers and applies the VPN resolver via `netsh`. Known gaps: it targets adapters named `Ethernet` and `Wi-Fi` rather than enumerating all active adapters, and restores only the first captured server per adapter. The kill-switch policy also permits DNS only to the configured resolver. Needs Windows validation. |
| Split tunneling (per-app) | Planned | Prefix-based split tunneling exists in `RoutePlan.BuildSplitTunnel` (unit-tested) and `SplitTunnelInclude`/`SplitTunnelExclude` settings are validated and stored. Per-application split tunneling, which needs WFP filters keyed on executable path, is not implemented. |
| Server profiles | Planned | `VpnEndpoint` and profile persistence paths (`profiles.json`) exist as models and locations. The `locations` and `set-endpoint` IPC commands are defined. Profile management UI and import are not implemented. |
| Favorites / recent | Planned | `VpnEndpoint.IsFavorite` and `LastUsedUtc` fields exist. Ordering and UI behavior are not implemented. |
| Latency | Planned | `ConnectionStats.LatencyMs` field exists but is not populated by the engine (`ReadStatsAsync` reports 0). |
| Auto-reconnect | Planned | `ConnectionState.Reconnecting` exists. No reconnect supervisor is implemented. |
| Diagnostics | Implemented | `DiagnosticsRunner` runs tunnel interface, routing table, kill switch, service, DNS, IPv6 leak, and exit IP checks with PASS/WARN/FAIL/SKIP. Cross-platform logic is unit testable; Windows-specific checks read live state at runtime. |
| CLI | Implemented | `routefit` CLI over the named pipe. IPC commands and framing (`IpcServer`) are implemented. The CLI project consumes the same protocol. |
| In-app update | Planned | Not implemented. |
| In-app uninstall | Planned | Not implemented. Uninstall must remove the WFP provider and sublayer and the tunnel service. |
| OpenVPN | Planned | `VpnProtocol.OpenVpn` is defined. No engine is implemented; `RouteFit.Protocols` is a placeholder. |
| Multi-hop | Planned | Not implemented. No multi-hop route or endpoint chaining exists. |
| Tor-over-VPN | Planned | Not implemented. RouteFit is a WireGuard client and does not embed Tor. |
| Port forwarding | Planned | Not implemented. No port-forward request path exists. |

## Notes on status discipline

- The distinction between "Implemented" and
  "Implemented-pending-Windows-validation" is deliberate and is used throughout
  the documentation. Logic that can run anywhere (policy building, route plans,
  key handling, settings, orchestration ordering) is unit tested. Code that
  requires Windows kernel behavior is compiled and structured to be testable,
  but is not claimed as verified until a Windows run confirms it.
- No feature above is described as working in production unless it appears in
  the Windows-validated column, and none currently does beyond what CI and field
  testing confirm.
- The unit test suite covers X25519 keys (including the RFC 7748 vector),
  settings round-trip and validation, and orchestrator ordering and rollback.
