# RouteFit Security Architecture

This document describes the security controls in RouteFit and the threats they
address. It is grounded in the source under `src/` and states honestly which
controls are implemented and which need Windows validation.

## Security objectives

- Keep WireGuard private keys out of logs, process command lines, and world
  readable files.
- Never let plaintext traffic leave the machine mid-session because the tunnel
  dropped or failed.
- Ensure only authorized local principals can drive the privileged service.
- Leave the machine's routing, DNS, and firewall state as it was after
  disconnect or uninstall.
- Do not overstate protection. RouteFit is a VPN client; it does not provide
  anonymity.

## Trust boundary

The service is the security boundary. It runs as LocalSystem and performs every
privileged operation. The GUI and CLI run as the interactive user and can only
request actions over the named pipe. A compromise of the GUI does not by itself
grant administrator rights; an attacker would still be limited to the IPC
surface, which the service validates.

## Controls

### IPC access control

The named pipe (`RouteFitService`) is created with an explicit security
descriptor (`IpcServer.CreateServerPipe`):

- `BUILTIN\Administrators`: full control.
- `NT AUTHORITY\SYSTEM`: full control.
- `Authenticated Users`: read/write data and open instance, but no right to
  change pipe security.

`Everyone` is not granted access. This means an unprivileged local user can
issue requests, which is intended (they own the VPN session), but cannot
reconfigure the pipe or escalate to full control through it. The service also
caps message size at 1 MiB and rejects malformed framing, limiting resource
abuse from a malicious local client.

Residual consideration: "Authenticated Users" is broad. Any logged-in user can
send connect/disconnect requests. If the deployment needs per-user isolation,
the ACL should be narrowed to the specific interactive user SID, which is the
model named in the design goals.

### No private keys in logs or command lines

- The WireGuard private key is passed to `WireGuardTunnelEngine.ConnectAsync` as
  a string parameter, written into a temporary config file, and never placed on a
  process command line. `wireguard.exe` receives only the config file path;
  `wg.exe` receives only the tunnel name and a subcommand.
- `IpcResponse` is documented and constructed to never carry private keys or
  secrets. Responses carry state, message, exit IP, and non-secret data.
- `WireGuardKeys.RenderClientConfig` carries a caller warning that the returned
  string contains the private key and must be persisted owner-only and never
  logged.

Residual consideration: the private key is a managed `string` in memory and is
not zeroed. A memory-scraping attacker with the ability to read the service's
process memory is outside the threat model for a signed managed application, but
the limitation should be understood.

### Temporary config hardening and deletion

`WireGuardTunnelEngine` writes the tunnel config to
`%TEMP%\routefit-<guid>.conf`, then calls `HardenFileAcl`, which runs `icacls`
with `/inheritance:r` and grants read/write only to `SYSTEM` and
`Administrators`. The temp file is deleted in a `finally` block immediately after
`wireguard.exe` installs the tunnel service, whether or not installation
succeeded.

Residual consideration: between file creation and the `icacls` call there is a
brief window where the file has inherited permissions. Writing to a
service-private directory with a pre-hardened ACL, rather than `%TEMP%`, would
close this window. ACL hardening is best effort; a failure is swallowed.

### WFP provider and sublayer ownership

`WfpFirewallManager` adds exactly one provider (`RouteFit`) and one sublayer
(`RouteFit-KillSwitch`), and its filters live beneath them. It never modifies or
deletes another product's WFP state. On disable, it removes its provider and
sublayer by name, so uninstall removes only RouteFit's state. This is the
property that makes a kill switch safe to remove without disturbing other
firewall software.

### Fail-closed kill switch

`KillSwitchPolicy.Build` produces a filter set that permits loopback, the
tunnel, DNS to the configured resolver, and optional LAN prefixes, then adds a
catch-all outbound block. `IsFailClosed` verifies the catch-all block is present.
`WfpFirewallManager.EnableKillSwitchAsync` throws if the policy is not
fail-closed, so a malformed policy cannot silently become a no-op. The unit test
suite covers policy construction.

Because the orchestrator applies the kill switch before the tunnel and releases
it last, there is no window in which the machine has neither a tunnel nor a
block. The one deliberate exception is a tunnel that fails to come up: the kill
switch is released so the user is not stranded, and this is documented behavior
with a dedicated unit test.

### Route and DNS snapshot and restore

- Routes: `RoutePlan` carries the exact add set and a matching remove set.
  `WindowsRouteManager` tracks applied routes and deletes them in reverse on
  restore. `ConnectionOrchestrator.RollbackAsync` restores routes before
  disconnecting the tunnel.
- DNS: `WindowsDnsManager.CaptureAsync` snapshots per-adapter servers before
  applying the VPN resolver. `RestoreAsync` returns each adapter to its prior
  static server or to DHCP.
- Disconnect restores DNS, then routes, then the tunnel, in reverse of the
  connect order.

Residual considerations: the DNS manager targets adapters named `Ethernet` and
`Wi-Fi` rather than enumerating all active adapters, and restores only the first
captured server per adapter. A machine with differently named adapters or
multiple resolvers may not be fully restored. These are implementation gaps to
fix before release.

### What the VPN server operator can observe

This is a property of the protocol, not a RouteFit-specific control, and it must
be stated plainly:

- The server operator sees the source IP of the client (the user's real address),
  the destination addresses and ports of the user's tunneled traffic, timing and
  volume, and the WireGuard public key used by the client.
- With full-tunnel routing, the operator also sees the destination of essentially
  all the user's traffic, and is the party that forwards it to the internet.
- The operator does not see payload contents of TLS or other end-to-end
  encrypted traffic, and cannot decrypt WireGuard traffic without the session
  keys.

RouteFit does not hide the client's source IP from the server operator. It does
not log tunnel contents, but it cannot change what the server sees.

### Post-connect verification

`PublicIpTunnelVerifier` requires a changed exit IP before the session is
reported connected. This prevents a false "connected" state when the tunnel
reports up but is not carrying traffic, which is a safety property as much as a
correctness one.

## Threat table

| Threat | Mitigation |
|---|---|
| Local unprivileged process escalates via the service pipe | Pipe ACL grants data access only to authenticated users, full control only to Administrators and SYSTEM. Service validates requests and caps message size. Narrow to a specific user SID for stricter isolation. |
| Private key exposed in logs or process list | Key written only to a temp config; `wireguard.exe` and `wg.exe` receive no key on argv; responses never include secrets. |
| Private key readable by other local users | Temp config ACL-restricted to SYSTEM and Administrators, then deleted in `finally`. |
| Plaintext leak when the tunnel drops | Kill switch applied before tunnel work and released last; catch-all outbound block enforced by `WfpFirewallManager`. |
| Malformed kill-switch policy silently permits traffic | `WfpFirewallManager` refuses a policy without a catch-all block; `IsFailClosed` is unit tested. |
| Kill switch left behind after uninstall or other firewall state disturbed | RouteFit owns one provider and one sublayer and removes only those by name. |
| Machine left with broken routes or DNS after a crash or disconnect | Route and DNS snapshots restored in reverse order on disconnect and on rollback. |
| IPv6 traffic escaping around an IPv4 tunnel | IPv6 defaults to Block; diagnostics actively probe for a direct IPv6 leak and report FAIL if one succeeds. |
| DNS queries going to the ISP resolver | Adapter DNS set to the VPN resolver and kill-switch policy permits DNS only to that resolver; diagnostics check resolution while connected. |
| False "connected" state when no traffic flows | Exit IP must change before the session is reported connected. |
| Server operator associates traffic with the user | Out of scope for a VPN client. RouteFit does not claim to prevent this; the operator sees the client IP and tunneled destinations. |

## Non-goals

- Anonymity. RouteFit is not a Tor client and does not claim to defeat traffic
  correlation or hide the user from the VPN server operator.
- Protection against a compromised endpoint with administrator or kernel-level
  access. Such an attacker can read process memory, alter WFP state, or
  instrument the service.
- Censorship circumvention. There is no obfuscation transport.
