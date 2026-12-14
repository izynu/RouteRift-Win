# RouteFit Final Verification Report

## Architecture
- WPF GUI (unprivileged, .NET 8) -> named-pipe IPC (ACL: Administrators +
  authenticated users) -> RouteFitService (LocalSystem) -> ConnectionOrchestrator
  -> WireGuard tunnel (official wireguard.exe + Wintun/WireGuardNT) + Windows
  Firewall kill switch + route manager (netsh) + DNS manager (netsh/Get-DnsClient).
- CLI (`routefit`) shares the same IPC contract.
- Installer (NSIS) installs app/service/CLI, the WireGuard runtime if absent, the
  service, shortcuts, and an uninstaller.

## Technologies
.NET 8, WPF, C#, Windows service, WireGuard for Windows, Wintun, Windows Firewall
(WFP-backed), Named pipes, NSIS, GitHub Actions on Windows.

## Findings F1-F9: status
See docs/BUG-REPORT.md. Summary:
- F1 kill switch: FIXED (real firewall rule group, verified before active). FIXED-UNTESTED runtime.
- F2 tunnel identity: FIXED.
- F3 verification states: FIXED (unit-tested).
- F4 real routing discovery: FIXED-UNTESTED runtime.
- F5 WireGuard runtime packaging: FIXED (installer section).
- F6 route ownership: FIXED (unit-tested).
- F7 DNS per-family + DHCP/static: FIXED-UNTESTED runtime.
- F8 CI installer stage: FIXED (release green v1.0.27, v1.1.0, v1.2.0).
- F9 footer/legal links: PARTIAL (links fixed; legal identity owner-supplied).

## What was verified ON THIS MACHINE (Linux, no Windows)
- Full solution builds in Release (0 errors): Core, Networking, Diagnostics,
  Service, App (WPF), CLI — with EnableWindowsTargeting.
- 37 unit tests pass: X25519 RFC 7748 vector, config parser, settings, route
  plan, prefix/mask, kill-switch policy, connection-orchestration verification
  semantics (Connected / ProtectionDegraded / unverified / failed), route ownership.
- `routefit version` reports 1.2.0; exit codes 0/1/2/3 verified.
- Installer builds a real PE (RouteFit-Setup-x64.exe); 7z shows RouteFit.exe,
  service and CLI inside; checksum verifies.
- GitHub release v1.2.0 is green: installer, portable zip, SHA256SUMS all 200.
- Website: 16 pages live at izynu.github.io/RouteRift-Win, zero broken links.

## NOT verified here (requires Windows)
- Actual WFP/firewall enforcement of the kill switch.
- A real WireGuard handshake and system-wide routing.
- Route and DNS apply/restore against the live Windows stack.
- Installer install/uninstall on a clean VM.
These are compiled and unit-tested where possible but are NOT claimed as
runtime-verified. They must be exercised on Windows CI / a Windows VM.

## Update and Uninstall
- In-app update: startup check, update dialog with versions/notes/progress,
  checksum-verified download, installer launch, "remind later", "skip version".
  Existing users on an older build will see the dialog only if that build
  contains this code; earlier partial builds predate it. Documented honestly.
- In-app uninstall + Windows Installed Apps uninstaller remove only RouteFit's
  service, firewall group, tunnels, files, shortcuts; data removal is optional.

## Installer / executables
- Installer: RouteFit-Setup-x64.exe (release asset, verified).
- App: RouteFit.exe; Service: RouteFit.Service.exe; CLI: routefit.exe.

## Website / custom domain
- Live at the GitHub Pages URL. Custom domain: NOT configured; the launch gate
  stays open. DNS requirements: CNAME -> izynu.github.io, then enable HTTPS.

## Remaining blockers for a signed, production release
- Windows runtime verification of networking (WFP, tunnel, routes, DNS).
- Code signing certificate (binaries are currently unsigned; documented).
- Legal entity/details for Terms (owner-supplied). Custom domain (owner-supplied).
