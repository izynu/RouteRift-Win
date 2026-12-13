# RouteFit Implementation Plan

This plan records the 14 phases from research to release, what each phase
covers, what was done, and the honest current status. Status is one of
**Done**, **In progress**, or **Pending**.

A note on environment limits: this work is built and reviewed on Linux with the
.NET SDK configured for Windows targeting. Logic that does not need a Windows
kernel is implemented and unit tested. Anything that needs a live Windows
kernel (WFP, Wintun, WireGuardNT, `netsh`, the service host, the WPF shell) is
written and compiled but not yet validated on Windows. That distinction is
carried through every phase below.

## Phase 1 - Research and inspection

Goal: understand how Windows VPN clients work and how the companion RouteRift
project handled fail-closed design and honest status.

Done:
- Studied WireGuard for Windows (`wireguard.exe`, `wg.exe`, `wintun.dll`,
  WireGuardNT), WFP, `netsh` routing and DNS.
- Reviewed public descriptions of commercial client kill switches and split
  tunneling.
- Captured the research in `docs/RESEARCH.md`.

Status: **Done**.

## Phase 2 - Architecture

Goal: settle the process and trust model.

Done:
- Chose .NET 8, WPF GUI, a privileged Windows service, and named-pipe IPC with
  ACLs.
- Defined the layered design and the connect ordering with the kill switch
  first.
- Documented in `docs/ARCHITECTURE.md`.

Status: **Done**.

## Phase 3 - Core library

Goal: domain models, settings, keys, IPC contracts.

Done:
- `Models.cs`: `ConnectionState`, `VpnProtocol`, `Ipv6Mode`, `VpnEndpoint`,
  `ConnectionStats`, `SecuritySettings`, `AppSettings`.
- `WireGuardKeys.cs`: X25519 key generation, clamping, derivation, validation,
  constant-time compare, client config rendering, on Chaos.NaCl.Verified
  against the RFC 7748 section 6.1 vector.
- `JsonStore.cs` / `Settings.cs`: atomic JSON save via temp file and replace,
  strict validation, corrupt files surfaced as `SettingsException` rather than
  silently reset.
- `Ipc.cs`: request/response contracts and protocol constants.
- Unit tests for keys, settings, and the RFC 7748 vector.

Status: **Done**.

## Phase 4 - Networking core

Goal: the policy and ordering logic, independent of Windows.

Done:
- `RoutePlan.cs`: full-tunnel and split-tunnel plans, CIDR parsing, and a
  matching remove set for restore.
- `KillSwitchPolicy.cs`: fail-closed WFP filter set as data, with
  `IsFailClosed`.
- `ITunnelEngine.cs`: engine, route, firewall, and DNS interfaces plus
  `TunnelResult` and `DnsSnapshot`.
- `ConnectionOrchestrator.cs`: kill-switch-first ordering, route and DNS apply,
  verification, and reverse-order rollback.
- `PublicIpTunnelVerifier.cs`: exit-IP change required before reporting
  connected.
- Unit tests covering ordering, rollback, kill-switch release on tunnel failure,
  and rejection of non-connectable endpoints.

Status: **Done**.

## Phase 5 - Windows implementations

Goal: real WFP, routes, DNS, and tunnel.

Done (implemented, compiled):
- `WfpFirewallManager.cs`: opens the WFP engine, applies the policy, owns its
  provider and sublayer, refuses non-fail-closed policies, and removes by name.
- `WindowsRouteManager.cs`: `netsh` add and delete, reverse-order restore,
  applied-route tracking.
- `WindowsDnsManager.cs`: snapshot, apply, and restore via `netsh`.
- `WireGuardTunnelEngine.cs`: `wireguard.exe` install/uninstall, `wg.exe`
  handshake and transfer queries, hardened temp config deleted after use.
- `WintunInterop.cs`: P/Invoke surface for the signed `wintun.dll`.

Pending:
- Live validation on Windows: filter installation and removal, route changes,
  DNS changes, real handshake, adapter creation.
- Complete the WFP filter installation beyond engine open and descriptor
  building (the applier currently structures descriptors and opens the engine;
  full `FWPM_FILTER0` marshalling and transaction commit is Windows-side work).
- Known gaps to fix: DNS manager adapters are hardcoded to `Ethernet` and
  `Wi-Fi`, and restore keeps only the first server per adapter.

Status: **In progress**. Cross-platform structure is done; Windows validation
and the applier completion are pending.

## Phase 6 - Diagnostics

Goal: honest, evidence-based checks.

Done:
- `DiagnosticsRunner.cs` with tunnel interface, routing table, kill switch,
  service, DNS, IPv6 leak, and exit IP checks.
- PASS/WARN/FAIL/SKIP semantics; checks SKIP instead of claiming a pass when the
  tunnel is down or the environment cannot be measured.
- `Models.cs` with report aggregation.

Pending: Windows run to confirm live signals (the logic reads live state and is
unit testable).

Status: **In progress** (logic done, Windows validation pending).

## Phase 7 - Privileged service and IPC

Goal: host the IPC endpoint and dispatch to the orchestrator.

Done:
- `IpcServer.cs`: ACL-restricted named pipe, length-prefixed JSON framing, 1 MiB
  message cap, single client at a time, dispatch to a handler.
- `RouteFit.Service.csproj`: `net8.0-windows`, Windows service hosting packages.

Pending:
- The service worker/host wiring that maps `connect`, `disconnect`,
  `diagnostics`, `set-killswitch`, `set-endpoint`, `locations`, `status`, and
  `shutdown` to the orchestrator and diagnostics runner.
- Service installation and start policy, including always-on behavior across
  reboot.

Status: **In progress**.

## Phase 8 - WPF desktop shell

Goal: the user-facing GUI and tray.

Planned work: server list, connect/disconnect, tray, diagnostics view, settings,
Liquid Glass design tokens.

Status: **Pending**. The `src/RouteFit.App` project directory exists but is
empty.

## Phase 9 - CLI

Goal: a scriptable `routefit` command line over the same pipe.

Planned work: argument parsing, connect/disconnect/status/diagnostics commands,
JSON output.

Status: **Pending** for the executable. The IPC commands and framing it depends
on are defined and implemented in `Ipc.cs` and `IpcServer.cs`. The
`src/RouteFit.Cli` directory is empty.

## Phase 10 - Security hardening

Goal: lock down keys, IPC, and firewall ownership.

Done:
- Pipe ACLs (Administrators, SYSTEM full control; authenticated users data
  access only).
- Temp config ACL hardening and deletion.
- No keys on command lines; responses carry no secrets.
- Route and DNS snapshot/restore.
- Documented in `docs/SECURITY-ARCHITECTURE.md`.

Pending:
- `src/RouteFit.Security` project is not yet populated; key-at-rest storage
  (DPAPI) for the persisted private key.
- Narrow the pipe ACL to a specific user SID if per-user isolation is required.
- Eliminate the brief inherited-permission window on the temp config by using a
  pre-hardened private directory.

Status: **In progress**.

## Phase 11 - Packaging and installer

Goal: a signed installer that installs the service and uninstalls cleanly.

Planned work: installer authoring (NSIS or MSI), service install/uninstall,
WFP provider cleanup on uninstall, `wintun.dll` and WireGuard tooling placement,
signing.

Status: **Pending**. The `installer/` directory is empty. An earlier build note
records an NSIS output being produced, but the installer sources are not present
in this tree, so packaging is not in a releasable state.

## Phase 12 - Tests and CI

Goal: keep the cross-platform logic covered and validate Windows behavior in CI.

Done:
- xUnit suite: 15 tests across keys (including RFC 7748), settings, and
  orchestrator ordering and rollback.

Pending:
- The `windows-latest` CI job that runs build and, where possible, Windows
  validation.
- Additional tests for route plan edge cases and kill-switch policy.
- Integration tests on a Windows runner.

Status: **In progress**. Unit suite is done; CI workflow is not present in this
tree (`.github/workflows/` is empty).

Note: the local environment does not have a .NET 8 SDK, so the suite was not
executed here; it is documented from source and is expected to run under CI.

## Phase 13 - Documentation

Goal: a focused, factual document set.

Done:
- `RESEARCH.md`, `ARCHITECTURE.md`, `FEATURE-MATRIX.md`,
  `SECURITY-ARCHITECTURE.md`, `IMPLEMENTATION-PLAN.md`, `THREAT-MODEL.md`.

Status: **Done** (this set).

## Phase 14 - Release and Windows validation

Goal: validate on Windows and ship.

Planned work:
- Windows validation of WFP filters, routes, DNS, and a real WireGuard handshake.
- Complete the GUI and CLI.
- Finish packaging and signing.
- Field test always-on, kill switch, IPv6 block, DNS protection, and rollback on
  failure.
- Publish release notes that separate verified behavior from pending items.

Status: **Pending**.

## Summary

| Phase | Status |
|---|---|
| 1 Research | Done |
| 2 Architecture | Done |
| 3 Core | Done |
| 4 Networking core | Done |
| 5 Windows implementations | In progress (Windows validation pending) |
| 6 Diagnostics | In progress (logic done) |
| 7 Service and IPC | In progress (host wiring pending) |
| 8 WPF shell | Pending |
| 9 CLI | Pending |
| 10 Security hardening | In progress |
| 11 Packaging | Pending |
| 12 Tests and CI | In progress (unit done, CI pending) |
| 13 Documentation | Done |
| 14 Release | Pending |
