# RouteFit Architecture

RouteFit is a .NET 8 Windows VPN client for WireGuard. It is split into an
unprivileged desktop UI and a privileged background service, joined by a
named-pipe IPC channel. This document describes the layers, the data flow, and
the connect and rollback semantics.

## Design goals

- The GUI never requires administrator rights. Only the service is privileged.
- The kill switch is engaged before any tunnel work and released last, so the
  machine never falls back to plaintext mid-session.
- Route and DNS changes are snapshotted and restored, so disconnect returns the
  machine to its prior state.
- "Connected" is reported only after an independent exit-IP check passes.

## Project layout

| Project | Target | Role |
|---|---|---|
| `src/RouteFit.Core` | net8.0 | Domain models, WireGuard key handling, settings store, IPC contracts |
| `src/RouteFit.Networking` | net8.0 | Route plans, kill-switch policy, orchestrator, engine/route/firewall/DNS interfaces, Windows implementations |
| `src/RouteFit.Diagnostics` | net8.0 | Post-connect and on-demand diagnostics with PASS/WARN/FAIL/SKIP |
| `src/RouteFit.Service` | net8.0-windows | Windows service host, named-pipe server, request dispatch |
| `src/RouteFit.App` | (WPF) | Desktop GUI, tray, Liquid Glass UI |
| `src/RouteFit.Cli` | net8.0 | `routefit` command line over the same pipe |
| `src/RouteFit.Protocols` | net8.0 | Protocol adapters (OpenVPN planned) |
| `src/RouteFit.Security` | net8.0 | Security helpers (key storage, ACLs) |
| `tests/Unit` | net8.0 | xUnit tests over core and networking |

The Windows-only types (`WireGuardTunnelEngine`, `WindowsRouteManager`,
`WindowsDnsManager`, `WfpFirewallManager`, `WintunInterop`) are marked
`[SupportedOSPlatform("windows")]` and guard on the OS. The policy and plan
types (`RoutePlan`, `KillSwitchPolicy`) are pure and unit testable on any OS.

## Layered architecture

```
+--------------------------------------------------------------+
|  WPF GUI (RouteFit.App)            routefit CLI (RouteFit.Cli)|
|  - tray, server list, diagnostics  - scriptable commands       |
|  - NO administrator privileges     - NO administrator rights   |
+===========================+==================================+
                            |  named pipe "RouteFitService"
                            |  length-prefixed JSON
                            |  ACL: Administrators, SYSTEM,
                            |       Authenticated Users (RW only)
+===========================v==================================+
|  Windows service (RouteFit.Service)    runs as LocalSystem    |
|  - IpcServer: accept, parse, dispatch                         |
|  - request handler -> orchestrator                            |
+===========================+==================================+
                            |
+===========================v==================================+
|  ConnectionOrchestrator (RouteFit.Networking)                 |
|                                                               |
|   1. kill switch   -> IFirewallManager  (WFP fail-closed)     |
|   2. tunnel        -> ITunnelEngine     (WireGuard)           |
|   3. routes        -> IRouteManager     (netsh)               |
|   4. DNS           -> IDnsManager       (netsh)               |
|   5. verify        -> ITunnelVerifier   (exit IP)             |
+------+---------------+-----------------+----------------------+
       |               |                 |
+------v------+  +-----v------+   +------v-------+   +---------v-----+
| WireGuard   |  | WFP        |   | RouteManager |   | DnsManager    |
| tunnel      |  | kill switch|   | netsh add/   |   | netsh set     |
| wireguard.  |  | FwpmEngine |   | delete route |   | dnsservers    |
| exe / wg.exe|  | Open0      |   |              |   | + snapshot    |
| WireGuardNT |  | provider + |   |              |   |               |
| + Wintun    |  | sublayer   |   |              |   |               |
+-------------+  +------------+   +--------------+   +---------------+
       |
+------v------------------------------------------------------+
|  Windows kernel: WireGuardNT, Wintun virtual adapter,        |
|  IP routing table, WFP filtering layers                      |
+--------------------------------------------------------------+
```

## Privilege boundary

The GUI and CLI run in the interactive user's session with normal user rights.
They cannot change firewall rules, routes, DNS, or tunnel services themselves.
Every privileged action is a request to the service, which runs as a Windows
service under LocalSystem.

The service never trusts the caller for authorization decisions it can make
itself. `WfpFirewallManager` calls `RequireAdmin` and refuses to enable a kill
switch without a catch-all block. The service validates request shape and
limits message size before acting.

## IPC protocol

- Pipe name: `RouteFitService` (`IpcProtocol.PipeName`).
- Framing: 4-byte little-endian length prefix, then a UTF-8 JSON body.
- Requests: `IpcRequest { command, args }`.
- Responses: `IpcResponse { ok, message, state, exitIp, data }`. Responses never
  carry private keys or secrets.
- Size cap: `IpcProtocol.MaxMessageBytes` (1 MiB) rejects runaway peers.
- Commands: `status`, `connect`, `disconnect`, `locations`, `diagnostics`,
  `set-killswitch`, `set-endpoint`, `shutdown`.

Pipe ACLs are set explicitly. Administrators and SYSTEM get full control.
Authenticated users get read/write data access and the ability to open an
instance, but not the right to reconfigure the pipe's security. `Everyone` is
not granted access.

## Connection ordering

`ConnectionOrchestrator.ConnectAsync` runs these steps in order:

1. Reject a non-connectable endpoint before touching the network. An endpoint is
   connectable when host, port, and public key are present.
2. Enable the kill switch when enabled in settings. The policy is built from the
   tunnel adapter alias, the configured DNS resolver, the LAN prefixes, and the
   LAN-access preference. The policy must contain a catch-all outbound block or
   the firewall manager refuses it.
3. Bring the tunnel up via `ITunnelEngine`. The WireGuard engine writes a
   temporary config, hardens its ACL, installs the tunnel service, and waits for
   a handshake.
4. Compute and apply routes. `RoutePlan.IsApplicable` rejects invalid or
   duplicate entries before applying. The plan keeps the server reachable via
   the physical gateway and routes everything else via the tunnel.
5. Capture the DNS snapshot and apply the VPN resolver when DNS protection is on
   and the endpoint supplies a resolver.
6. Read stats and verify the tunnel independently with an exit-IP change.

State transitions:

```
Disconnected -> Connecting -> Connected
                    |  \
                    |   +-> Failed (verification or step failure, rolled back)
                    +------> Blocked (disconnect with kill switch kept)
Connected -> Disconnecting -> Disconnected | Blocked
```

`Connected` is set only after verification succeeds. A tunnel that reports up
but fails verification is rolled back and reported as failed.

## Rollback

The kill switch is the anchor. Because it is applied first, there is no window
where the machine has neither a tunnel nor a block.

- If the tunnel fails to come up, the kill switch is disabled and the state is
  `Failed`. This is deliberate: a user whose tunnel cannot start should not be
  stranded with no network at all. There is an explicit unit test for this:
  `Tunnel_Failure_Releases_KillSwitch_So_User_Not_Stranded`.
- If route application, DNS application, or verification fails after the tunnel
  is up, `RollbackAsync` runs: restore DNS, restore routes, disconnect the
  tunnel, in reverse order. The catch-all block is removed as part of teardown.
- Rollback is best effort. If a restore step throws, the error is swallowed so
  cleanup continues, and the reported state reflects the failure.

The ordering is asserted by the unit test
`Successful_Connect_Orders_Kill_Switch_First`, which checks that the firewall
enable is the first recorded call and that tunnel connect precedes route apply.

## Disconnect

`DisconnectAsync(keepKillSwitch)`:

1. Restore the DNS snapshot if one was captured.
2. Restore routes if a plan was applied.
3. Disconnect the tunnel.
4. In `finally`: disable the kill switch unless the caller asked to keep it, and
   set state to `Blocked` (kept) or `Disconnected`.

Restoration is symmetrical with application, so the machine returns to its
prior routing and DNS state.

## Windows implementations

- `WireGuardTunnelEngine`: uses the signed `wireguard.exe` to install and remove
  the tunnel service, and `wg.exe` to poll `latest-handshakes` and read
  `transfer` counters. It queries the tunnel IP and interface index with
  PowerShell (`Get-NetIPAddress`, `Get-NetAdapter`). The private key never
  appears on a command line.
- `WfpFirewallManager`: opens the WFP engine with `FwpmEngineOpen0`, applies the
  filter set built by `KillSwitchPolicy`, and removes its provider and sublayer
  by name on disable. It refuses a policy that is not fail-closed.
- `WindowsRouteManager`: adds and deletes routes with `netsh`, in reverse order
  on restore, tracking what it applied.
- `WindowsDnsManager`: captures per-adapter servers with
  `Get-DnsClientServerAddress`, applies the VPN resolver with
  `netsh interface ipv4 set dnsservers`, and restores the prior servers or DHCP.
- `WintunInterop`: P/Invoke surface for `wintun.dll` (adapter create, session
  start, packet ring operations, adapter LUID). The signed DLL from WireGuard
  LLC is shipped beside the service; the driver is loaded, not reimplemented.

## Diagnostics layer

`DiagnosticsRunner` runs a set of checks and reports each as PASS, WARN, FAIL,
or SKIP:

- Tunnel interface present.
- Routing table has a default gateway.
- Kill switch engaged.
- Service process running.
- DNS resolution (SKIP when the tunnel is down).
- IPv6 egress blocked (FAIL if a direct IPv6 connection succeeds).
- Exit IP (SKIP when the tunnel is down).

Checks SKIP rather than PASS when the environment cannot be measured, so a
report never claims a pass it did not observe.

## Build and validation reality

This repository builds with `net8.0` and `EnableWindowsTargeting`, so the
Windows-targeted projects compile on non-Windows hosts. A `net8.0-windows`
project and WPF need a Windows toolchain to run. Compilation has been exercised;
a live WPF session, a real WireGuard handshake, and WFP/Wintun behavior require a
Windows host and are validated by CI and field testing.
