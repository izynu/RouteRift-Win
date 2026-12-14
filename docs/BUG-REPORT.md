# RouteFit Bug Report

Status legend: FIXED (code changed, build + unit tests pass here), FIXED-UNTESTED
(code changed and compiles; requires Windows CI to verify runtime), OPEN.

## 1. WFP kill switch not enforced
- File: `src/RouteFit.Networking/Windows/WfpFirewallManager.cs`
- Root cause: `WfpNative.Apply` opened the WFP engine and closed it without
  calling any filter-add API. `KillSwitchActive` was set true regardless.
- Impact: the kill switch reported "engaged" while enforcing nothing.
- Fix: replaced with real enforcement using the documented, WFP-backed Windows
  Firewall API. RouteFit creates its own rule group ("RouteFit"): narrow Allow
  rules (tunnel adapter, loopback, DNS resolver, LAN) plus a catch-all outbound
  Block. Remove deletes only that group. The manager verifies the rules exist
  before reporting active.
- Status: FIXED-UNTESTED (needs Windows CI to confirm enforcement).

## 2. WireGuard tunnel name mismatch
- File: `src/RouteFit.Networking/Windows/WireGuardTunnelEngine.cs`
- Root cause: config file `routefit-{guid}.conf` -> service name `routefit-{guid}`,
  but install/query/uninstall used `RouteFit`.
- Impact: disconnect/stats targeted a non-existent service; tunnels could be
  orphaned.
- Fix: a single fixed tunnel id `RouteFit` is used for the config basename and
  every operation; disconnect checks the service exists before removing it.
- Status: FIXED (logic) / FIXED-UNTESTED (runtime).

## 3. Connection verification insufficient
- Files: `ConnectionOrchestrator.cs`, `PublicIpTunnelVerifier.cs`,
  `RouteFitServiceHost.cs`
- Root cause: original IP was a `0.0.0.0` placeholder; a failed exit-IP lookup
  was treated as a tunnel failure; `ExitIpChanged` was not used in the decision.
- Impact: false negatives (reject good connections when the check service is
  down) and weak success reporting.
- Fix: original IP is fetched (direct) before connecting; verification
  distinguishes Connected (IP changed), ProtectionDegraded (tunnel up, IP
  unchanged), and Connected-but-unverified (IP unmeasurable). Unit tests cover
  all three.
- Status: FIXED (logic tested) / FIXED-UNTESTED (runtime).

## 4. Placeholder routing information
- Files: `RouteFitServiceHost.cs`, new `WindowsNetworkDiscovery.cs`
- Root cause: plan built with interface index 0, gateway 0.0.0.0.
- Impact: routes would not work; the endpoint could become unreachable.
- Fix: real discovery via `Find-NetRoute`/`Get-NetAdapter`; the plan is refused
  if the physical path to the endpoint cannot be resolved.
- Status: FIXED-UNTESTED (Windows only).

## 5. WireGuard binaries not packaged
- Files: `installer/routefit.nsi`, `WireGuardTunnelEngine.cs`
- Root cause: engine looked only in `{app}/wireguard/`; installer did not place
  binaries and the engine never checked the standard install path.
- Impact: clean installs could not connect.
- Fix: engine searches bundled, then `Program Files\WireGuard`; installer
  installs the official signed WireGuard for Windows if absent (download via
  PowerShell, silent MSI-style install). Clear message if it cannot.
- Status: FIXED (code + installer compile) / FIXED-UNTESTED (clean-VM).

## 6. Route restore could delete pre-existing routes
- File: `WindowsRouteManager.cs`
- Root cause: a route that already existed ("already exists") was still recorded
  and later deleted on restore.
- Impact: RouteFit could remove routes it did not create.
- Fix: only routes this call actually created are recorded and later removed;
  deletion is idempotent. Test added (`RouteOwnershipTests`).
- Status: FIXED (logic tested).

## 7. DNS snapshot incomplete
- File: `WindowsDnsManager.cs`, `DnsSnapshot` type
- Root cause: only IPv4 captured, DHCP-vs-static not preserved, restore assumed
  static.
- Impact: inaccurate DNS restoration and possible IPv6 DNS leak.
- Fix: `DnsSnapshot` now records per-interface, per-family (v4/v6) servers and
  whether the interface was DHCP; restore reverts DHCP interfaces to DHCP and
  static ones to their exact server list.
- Status: FIXED (logic compiled) / FIXED-UNTESTED (runtime).

## 8. CI installer stage failed
- Files: `.github/workflows/release.yml`, `.github/workflows/build.yml`,
  `installer/routefit.nsi`
- Root cause: NSIS on Windows cannot resolve a forward-slash absolute path
  (`D:/a/...`) and every `/D` define must precede the script path; the build
  workflow still used the old broken path logic.
- Impact: installer/release artifacts failed to build on the main branch.
- Fix: pass native backslash `PUBLISH` + `SEP=\`, order `/D` before the script,
  and the build workflow now mirrors the working release logic. (The release
  workflow was confirmed green at v1.0.27 / v1.1.0.)
- Status: FIXED (release verified green; build workflow fix pending next run).

## 9. Legal pages / footer links
- Files: `website/terms.html`, `website/privacy.html`, shared footer
- Root cause: Terms contained placeholders; footer did not expose Privacy/Terms.
- Impact: website launch gate could not pass.
- Fix: terms explicitly marks placeholders as such; footer links Privacy and
  Terms on every page. Launch gate remains open pending a real custom domain and
  legal entity details the owner must supply.
- Status: PARTIAL (footer links fixed; legal identity is owner-supplied).
