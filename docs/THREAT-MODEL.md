# RouteFit Threat Model

This threat model expands the security architecture into assets, adversaries,
trust boundaries, and residual risk. It is deliberately conservative and states
what RouteFit does not protect against. RouteFit is a WireGuard VPN client. It
does not claim anonymity.

## Scope

In scope: the RouteFit desktop app, service, IPC channel, WireGuard tunnel
setup, kill switch, route and DNS management, and local configuration.

Out of scope: the Windows operating system and its kernel, the WireGuard
implementation itself, the VPN server operator's infrastructure, and network
conditions beyond the client.

## Assets

| Asset | Why it matters | Where it lives |
|---|---|---|
| WireGuard private key | Anyone holding it can impersonate the client to the VPN server and decrypt that client's tunnel traffic (subject to server config) | In memory in the service; transiently in the temp config; at rest in settings/profile storage once persisted |
| Preshared key | Adds a symmetric layer to the handshake; compromise weakens that peer | In the endpoint profile and temp config |
| Tunneled traffic | The content the user wants protected | In transit through the tunnel |
| User identity and source IP | The VPN server operator sees the client's real address | Visible to the VPN server |
| Destination metadata | Which sites and services the user reaches | Visible to the VPN server operator under full tunnel |
| Local config and profile list | Reveals which servers a user uses; may hint at location | Under `%ProgramData%\RouteFit` |
| System network state | Routes, DNS, and firewall serve the whole machine | Windows routing table, adapter DNS, WFP |

## Adversaries

### Network eavesdropper

Passive or active observer on the path between the client and the VPN server,
such as a hostile Wi-Fi access point or an ISP.

- Capabilities: capture, drop, inject, or modify packets on the local path.
- What RouteFit does: WireGuard encrypts and authenticates traffic between client
  and server, so the observer cannot read payloads or forge packets without
  keys. The kill switch prevents plaintext fallback when the tunnel drops. IPv6
  defaults to Block so it does not leak around an IPv4 tunnel. DNS is forced to
  the VPN resolver and blocked from reaching other resolvers by the kill-switch
  policy.
- What it does not do: prevent the observer from seeing that a WireGuard
  connection exists, its timing, or its volume, or from blocking it entirely.

### Malicious local user

Another user account on the same machine, without administrator rights.

- Capabilities: read files their account can access, run processes, open the IPC
  pipe.
- What RouteFit does: the private config is ACL-restricted to SYSTEM and
  Administrators and deleted after use. The pipe grants data access to
  authenticated users but full control only to Administrators and SYSTEM, so a
  local user can request a connect/disconnect but cannot reconfigure the pipe or
  gain administrator rights through it. Responses carry no secrets.
- What it does not do: prevent an authenticated local user from issuing VPN
  requests, since the pipe intentionally allows that. This is a residual risk
  discussed below.

### Compromised or curious VPN server operator

The party running the VPN endpoint.

- Capabilities: see all traffic that reaches the server, including the client's
  real source IP, the destination of tunneled traffic, and timing and volume.
  Can log, retain, and correlate this with other data.
- What RouteFit does: not much by design, because this is inherent to using a
  VPN. RouteFit does not log tunnel contents and does not send telemetry to the
  server beyond what WireGuard requires. It cannot hide the client IP from the
  server or prevent the server from observing destinations.
- What it does not do: provide anonymity, onion routing, or protection against a
  server that logs and correlates. A user who needs that needs Tor or a
  multi-hop design, which RouteFit does not implement.

### Compromised endpoint with administrator or kernel access

- Capabilities: read process memory, alter WFP state, hook the service, read
  keys directly.
- What RouteFit does: nothing meaningful. A local administrator can defeat any
  user-space VPN client.
- Honest statement: this is outside the threat model.

### Network attacker targeting DNS

- Capabilities: spoof or intercept DNS queries.
- What RouteFit does: sets adapter DNS to the VPN resolver and permits DNS
  egress only to that resolver at the firewall. With full tunnel, DNS queries go
  through the tunnel to the VPN resolver.
- Residual: the current DNS manager has implementation gaps (see below).

## Trust boundaries

1. Unprivileged user session to privileged service. Crossed only through the
   named pipe. The service treats pipe input as untrusted and validates it.
2. Service to Windows kernel. WFP, routing, and DNS calls require administrator
   or LocalSystem rights. The service holds those rights; the GUI does not.
3. Client to VPN server. Crossed by the encrypted WireGuard tunnel. The server is
   trusted to route traffic but not to protect the user's privacy from itself.
4. Client to public IP echo service. Crossed by the verification request. The
   echo service learns the client's current exit IP at verification time.
5. File system. The temp config crosses from in-memory secret to disk and back.
   The ACL and deletion controls guard this boundary.

## Attack surface

- Named pipe `RouteFitService`: local, ACL-restricted, size-capped, JSON parsed.
- External processes invoked with arguments: `wireguard.exe`, `wg.exe`,
  `netsh`, `icacls`, PowerShell. Arguments are built from validated settings
  (host, port, key, DNS, prefixes). The private key is never an argument.
- Temp config file and settings files.
- WFP provider and sublayer state.
- Outbound request to the IP echo service for verification and diagnostics.

## Residual risks

These are known limitations, stated so they are not mistaken for guarantees.

- **VPN server sees traffic metadata.** The server operator sees the client IP,
  destination addresses, timing, and volume. RouteFit does not change this and
  does not claim anonymity.
- **Pipe allows any authenticated local user to request a session.** Isolation
  between local users is not enforced beyond the pipe ACL. Narrowing to a
  specific user SID would close this.
- **Private key in managed memory is not zeroed.** A memory-reading attacker with
  process access can recover it.
- **Brief inherited-permission window on the temp config.** Between creation and
  `icacls`, the file has default permissions. Writing to a pre-hardened private
  directory would remove the window.
- **DNS restore is incomplete on some machines.** The DNS manager targets
  adapters named `Ethernet` and `Wi-Fi` and restores only the first server per
  adapter. A machine with other adapter names or multiple resolvers may not be
  fully restored.
- **Kill switch released when the tunnel fails to start.** This is deliberate so
  a user is not stranded with no network, but it means a failure to connect
  leaves the machine on the physical network. Users who require fail-closed even
  on connect failure should be aware of this trade-off.
- **WFP applier completion is pending Windows validation.** The policy and
  ordering are unit tested; the live filter installation needs confirmation on
  Windows.
- **No obfuscation.** A network that blocks WireGuard will block RouteFit, and
  an observer can tell a VPN is in use.
- **Public IP verification depends on a third party.** The echo service is a
  point of dependence and learns the exit IP at verification time.
- **No anonymity or traffic-correlation resistance.** RouteFit is a single-hop
  WireGuard client. It does not provide multi-hop, Tor, or padding.

## What RouteFit does not defend against

- A compromised machine, especially with administrator or kernel access.
- A VPN server operator that logs and correlates traffic; the operator sees the
  client IP and destinations.
- Traffic analysis or correlation by a global observer.
- Coercion of, or legal process against, the VPN operator.
- A malicious WireGuard binary or `wintun.dll` substituted on the machine; the
  design relies on the official signed tooling.
