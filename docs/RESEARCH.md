# RouteFit Research Notes

This document records the public technical background used to design RouteFit, a
.NET 8 Windows VPN client. It describes how Windows VPN clients are built in
general and which platform mechanisms RouteFit relies on.

## Method and sourcing

All material here comes from public documentation and public product
descriptions:

- WireGuard project documentation and the WireGuard for Windows source tree
  (wireguard-windows), which is GPL-2.0.
- Microsoft Learn documentation for the Windows Filtering Platform (WFP),
  `netsh`, `Get-NetAdapter`, `Get-DnsClientServerAddress`, and the network
  driver interfaces.
- Public support and marketing pages from commercial VPN vendors describing
  their kill switch, split tunneling, and DNS features.

No proprietary code, decompiled binaries, or confidential vendor material was
used. Only public technical concepts and documented platform APIs informed the
design. RouteFit does not copy vendor code.

## WireGuard on Windows

WireGuard is a Layer 3 tunnel built on the Noise protocol framework, using
Curve25519 (X25519) keys. On Windows the reference client is distributed as a
set of signed binaries:

- `wireguard.exe` is the manager. It installs a tunnel as a Windows service
  (`wireguard.exe /installtunnelservice <config>`), removes it
  (`/uninstalltunnelservice <name>`), and reports state. The tunnel service
  performs the actual Noise handshake and packet handling.
- `wg.exe` is the control tool. It queries per-tunnel state such as
  `wg show <tunnel> latest-handshakes`, `wg show <tunnel> transfer`, and
  `wg show <tunnel> endpoints`. This is how a manager checks whether a handshake
  has completed and how many bytes have moved.
- `wintun.dll` is the userspace TUN driver from WireGuard LLC. Wintun is a
  virtual network adapter driver that exposes a TUN interface to userspace and
  moves packets through shared memory rings. It is the supported replacement for
  older TAP drivers on Windows. The official DLL is Authenticode signed by
  WireGuard LLC and is shipped beside the client.
- WireGuardNT is the kernel component: a WireGuard implementation that runs in
  kernel mode and is used by WireGuard for Windows for wire-speed throughput.
  Wintun provides the TUN device; WireGuardNT handles crypto and transport. The
  manager process drives both through the tunnel service.

Key facts that shaped RouteFit:

- A client does not need to reimplement the Noise handshake. Delegating to the
  signed `wireguard.exe` gives the supported, audited path, and keeps private key
  handling simple.
- The WireGuard config format is plain INI text: `[Interface]` with
  `PrivateKey`, `Address`, `DNS`, `MTU`; `[Peer]` with `PublicKey`,
  `PresharedKey`, `Endpoint`, `AllowedIPs`, `PersistentKeepalive`. The config
  file therefore contains a private key and must be protected.
- `AllowedIPs` controls which destinations the tunnel accepts. `0.0.0.0/0, ::/0`
  is a full tunnel. Narrower prefixes are the basis of prefix-based split
  tunneling.
- A tunnel is only provably up after a handshake. `wg show latest-handshakes`
  returning a non-zero epoch is the signal. RouteFit waits for this before
  reporting connected.
- Private keys are 32 bytes. X25519 private keys are clamped per RFC 7748:
  clear the low 3 bits of byte 0, clear the high bit of byte 31, set bit 6 of
  byte 31. The public key is X25519(private, basepoint).

## Windows Filtering Platform (WFP)

WFP is the kernel-level packet filtering framework in Windows. It is the correct
primitive for a kill switch because filters apply below user-space applications
and can block traffic regardless of which process originates it.

Core WFP concepts:

- Provider: a named object that groups filters, identified by a GUID. A product
  owns its own provider.
- Sublayer: a named sub-layer within a filtering layer, with a weight that
  determines evaluation order relative to other sublayers. Filters live in a
  sublayer.
- Filter: a rule inside a layer and sublayer with a set of conditions and an
  action (permit or block). Filters are described by `FWPM_FILTER0` structures.
- Layers: traffic is filtered at defined layers. For an outbound kill switch the
  relevant layer is the ALE connect layer (for example
  `FWPM_LAYER_ALE_AUTH_CONNECT_V4` and its V6 counterpart), which sees a flow
  before it is authorized.
- Boot-time and persistent filters: filters can be marked persistent so they
  survive reboot. Boot-time filters can enforce policy before the service that
  manages them starts. This is how an always-on, fail-closed policy outlives a
  crash.
- Transactions: `FwpmTransactionBegin0` and related calls allow a set of filter
  changes to be applied atomically.

Design consequences:

- A kill switch is a set of permit filters for the tunnel, loopback, the
  configured DNS resolver, and optionally LAN, followed by a catch-all block.
  Because WFP is default-deny only when you add the block, the catch-all block
  is what makes the policy fail-closed.
- Owning a dedicated provider and sublayer lets a product remove exactly its own
  state on uninstall without disturbing other firewall software. RouteFit names
  its provider `RouteFit` and its sublayer `RouteFit-KillSwitch`.
- Filters must be ordered by weight: permits above the block. Getting the
  ordering wrong turns a kill switch into either a no-op or a full network
  blackout.

## Route management

Windows maintains a routing table that can be changed from the command line:

- `netsh interface ipv4 add route <dest> mask <mask> <gateway> if <index> metric <n>`
  and the `ipv6` equivalent add routes.
- `netsh interface ipv4 delete route ...` removes them.
- `route.exe add` and `route.exe delete` are older equivalents.
- `Get-NetAdapter` and `Get-NetIPAddress` report the interface index and address
  a client needs to build routes.

A full tunnel has a subtle ordering requirement. If the client replaces the
default route with the tunnel before the WireGuard handshake can leave the
machine, the handshake itself is routed into the not-yet-working tunnel and the
connection deadlocks. The standard fix is to keep a host route for the VPN
server IP (`<server>/32`) pointed at the physical gateway, then point the default
route at the tunnel interface. RouteFit implements exactly this in
`RoutePlan.BuildFullTunnel`: the server's /32 goes via the physical gateway and
interface index, and `0.0.0.0/0` (plus `::/0` when IPv6 is routed) goes via the
tunnel interface.

Split tunneling at the routing layer is the reverse: add only the listed
destination prefixes via the tunnel and leave the default route alone. This is
prefix-based, not application-based. Per-application split tunneling requires
WFP filters keyed on the application path, which is a separate mechanism.

Restoration matters as much as application. A client should capture what it
changed and remove exactly those routes on disconnect, in reverse order, so the
machine returns to its prior table. RouteFit's `RoutePlan` carries a `ToAdd` set
and a matching remove set, and `WindowsRouteManager` tracks what it applied so
`RestoreAsync` can undo it.

## DNS

Windows DNS configuration is per adapter. The relevant commands and APIs:

- `netsh interface ipv4 set dnsservers name="<alias>" source=static address=<ip> validate=no`
  sets a static resolver on an adapter.
- `netsh interface ipv4 set dnsservers name="<alias>" source=dhcp` returns the
  adapter to DHCP-provided resolvers.
- `Get-DnsClientServerAddress -InterfaceAlias <alias> -AddressFamily IPv4`
  reads the current servers. This is how a client snapshots prior state.
- The Name Resolution Policy Table (NRPT) can direct specific namespaces to
  specific resolvers and is used by some clients for split DNS.
- DNS over HTTPS (DoH) can be configured per resolver on modern Windows.

The leak risk is that a VPN changes the tunnel adapter's DNS but leaves the
physical adapter pointing at the ISP resolver, so queries continue to leave in
plaintext. A robust client either sets the physical adapters to the VPN resolver
or blocks all DNS egress except to the VPN resolver at the firewall. RouteFit
does both in principle: it snapshots and reapplies adapter DNS via `netsh`, and
the kill-switch policy permits UDP and TCP port 53 only to the configured
resolver.

Honest limitations in the current `WindowsDnsManager`: it applies to the
adapters named `Ethernet` and `Wi-Fi` rather than enumerating all active
adapters, and its restore path restores only the first captured server per
adapter. Both are known implementation gaps, not design intent.

## How commercial VPN clients structure kill switches and split tunneling

The following summarizes publicly documented behavior. It is a description of
common patterns, not an audit of any vendor's internals.

- NordVPN: documents a kill switch that blocks traffic if the VPN drops, an
  always-on option, and split tunneling by application and by IP address. It
  offers obfuscated servers for restrictive networks.
- Proton VPN: documents a kill switch (called Kill Switch) with permanent and
  session modes, an always-on mode, LAN bypass, and split tunneling by
  application and IP. It documents an IPv6 leak protection behavior.
- Mullvad: documents Lockdown mode (fail-closed, traffic blocked until the
  tunnel is up), split tunneling, and DNS content blocking. Mullvad publishes
  its client source, so its use of WFP and a privileged helper is publicly
  visible.
- PIA (Private Internet Access): documents a kill switch with multiple levels,
  split tunneling, and DNS leak protection. Its client is also open source.
- ExpressVPN: documents Network Lock (its kill switch), split tunneling, and DNS
  leak protection.

Common architecture across these products:

1. A privileged component (service or helper) performs the network changes. The
   GUI runs unprivileged and talks to it over a local channel.
2. The kill switch is implemented at the firewall or driver level, not in the
   GUI, so it survives GUI crashes.
3. Split tunneling is offered in two forms: by destination prefix (routing) and
   by application (firewall filtering on the executable path).
4. IPv6 is either routed through the tunnel, blocked, or disabled, because
   many leaks are IPv6 traffic escaping around an IPv4-only tunnel.
5. DNS is forced to the VPN resolver, and leaks are tested by resolving a name
   and confirming the query did not go to the ISP.

RouteFit adopts the same broad shape: privileged service, fail-closed firewall
policy applied before the tunnel, route and DNS snapshot/restore, and honest
post-connect verification.

## IPv6 handling

Three policies are common and RouteFit models all three in `Ipv6Mode`:

- Block: drop IPv6 egress so it cannot leak around an IPv4 tunnel. This is the
  default and the fail-closed choice.
- Route: carry IPv6 through the tunnel when the server provides it.
- Disable: turn IPv6 off on the machine while connected.

The default of Block reflects the observation that a partially configured IPv6
path is a common leak source.

## Post-connect verification

A tunnel reporting "connected" is not proof that traffic is flowing through it.
RouteFit verifies independently by comparing the public exit IP before and after
the tunnel comes up. This mirrors the rule used in the companion RouteRift
project: do not report a protected state without evidence. The verification
uses a public IP echo service and requires that the observed exit IP differ from
the pre-connection address.

## Implications carried into RouteFit

- Delegate the handshake to signed WireGuard tooling; do not reimplement Noise.
- Protect the temporary config that holds the private key, and never place the
  key on a command line.
- Implement the kill switch as data (a filter set) that a Windows applier
  translates to WFP, so the policy can be unit tested on any OS.
- Apply the kill switch before any tunnel work, and release it last.
- Keep the VPN server reachable via the physical gateway while routing
  everything else through the tunnel.
- Snapshot DNS and routes so disconnect restores prior state.
- Verify with an exit IP change before claiming connected.
