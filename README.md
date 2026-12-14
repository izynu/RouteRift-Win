<div align="center">

# RouteFit

**A system-wide VPN client for Windows, built on WireGuard.**

[![build](https://github.com/izynu/RouteRift-Win/actions/workflows/build.yml/badge.svg)](https://github.com/izynu/RouteRift-Win/actions/workflows/build.yml)
[![pages](https://github.com/izynu/RouteRift-Win/actions/workflows/pages.yml/badge.svg)](https://izynu.github.io/RouteRift-Win/)
[![license: AGPL-3.0](https://img.shields.io/badge/license-AGPL--3.0-c4903a.svg)](LICENSE)
[![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-4a7a5e.svg)](#system-requirements)

[Website](https://izynu.github.io/RouteRift-Win/) · [Documentation](docs/) · [Releases](https://github.com/izynu/RouteRift-Win/releases)

</div>

---

RouteFit is a Windows desktop VPN client that routes all device traffic through
a WireGuard tunnel, with a fail-closed kill switch, DNS protection, diagnostics,
a CLI, and in-app update and uninstall. It is a **client**, not a VPN service:
you bring your own WireGuard server or configuration.

It shares design and engineering principles with
[RouteRift](https://github.com/izynu/RouteRift) (an interactive Tor controller
for Kali Linux) but is an independent Windows application, not a port.

## What it does

- **System-wide tunnel** over WireGuard, using the official WireGuard for
  Windows tooling (`wireguard.exe`, `wintun.dll`) rather than a reimplementation
  of the protocol.
- **Fail-closed kill switch** implemented with the Windows Filtering Platform:
  when engaged, everything except the tunnel, loopback, DNS and (optionally) the
  LAN is blocked.
- **DNS protection** that captures the existing resolver configuration and
  restores it on disconnect.
- **Honest verification**: a connection is reported `Connected` only after the
  tunnel is up *and* an independent request shows a changed exit IP.
- **Diagnostics** (tunnel interface, routing, kill switch, DNS, IPv6, exit IP)
  with PASS/WARN/FAIL/SKIP statuses that never fake a pass.
- **CLI** (`routefit`) with JSON output and proper exit codes.
- **In-app update** that checks GitHub releases and installs only after
  verifying the download against the release's `SHA256SUMS.txt`.
- **In-app uninstall** that removes the service, firewall rules, tunnels,
  settings and shortcuts, and nothing else.

## Screenshots

Genuine captures of the running application (rendered from the actual WPF window
on Windows 11, not mockups).

<p align="center">
  <img src="docs/screenshots/dashboard.png" alt="RouteFit dashboard" width="820">
</p>

<p align="center">
  <img src="docs/screenshots/locations.png" alt="RouteFit locations and import" width="404">
  <img src="docs/screenshots/security.png" alt="RouteFit security and kill switch" width="404">
</p>

<p align="center">
  <img src="docs/screenshots/diagnostics.png" alt="RouteFit diagnostics" width="404">
  <img src="docs/screenshots/settings.png" alt="RouteFit settings and updates" width="404">
</p>

## How RouteFit works at ₹0 (no account, no server)

RouteFit is a **free VPN client**, not a hosted VPN. It ships a modular provider
system (`src/RouteFit.Core/Providers`):

- **BYO WireGuard (default, works now):** import any WireGuard `.conf`. Fully local,
  no account, no cost. Private keys stay on your device.
- **VPNBook guide-import (free, no account):** open the official VPNBook page, download
  a free WireGuard config, and import it. VPNBook's credentials are **shared by all
  users**, so there is no per-device security; RouteFit warns you. RouteFit does not
  scrape or automate VPNBook.
- **RouteFit-hosted (future):** anonymous per-device provisioning works once you deploy
  the included backend and a gateway (`docs/INFRASTRUCTURE_DEPLOYMENT.md`).

No free provider offers a documented, authorized, fully automated anonymous
provisioning API at zero cost. RouteFit states this honestly instead of faking one.
See `docs/FREE_VPN_PROVIDER_RESEARCH.md` and `docs/PROVIDER_COMPARISON.md`.

## Current status (important)

RouteFit is **not** an operating VPN provider yet. No RouteFit VPN gateways are
deployed. What works today:

- **BYO WireGuard mode (working):** import any WireGuard configuration and connect
  through the local Windows service. This is the supported path right now.
- **Anonymous per-device provisioning (built, not yet usable end to end):** the
  client generates a WireGuard key locally, registers only the public key without an
  account, and provisions from the RouteFit control plane. Because no gateway is
  deployed, Quick Connect honestly reports "Provider infrastructure not deployed".
- **Backend source** (`backend/`) and **Linux gateway software** (`gateway/`,
  including an authenticated agent) are complete and testable but not deployed.

To make RouteFit-hosted VPN work you must deploy the backend and at least one
gateway you authorize (see `docs/INFRASTRUCTURE_DEPLOYMENT.md`). Only after a device
establishes a tunnel through a real gateway with verified internet egress may the
product be described as a working VPN provider.

See [docs/CONNECTION_EXPERIENCE.md](docs/CONNECTION_EXPERIENCE.md) for the first-run wizard and one-click flow.

## Architecture

```
RouteFit.exe (WPF, unprivileged)
        |  named-pipe IPC (ACL-restricted)
        v
RouteFitService.exe (LocalSystem)
        |
        +- ConnectionOrchestrator  (kill switch -> tunnel -> routes -> DNS -> verify)
        +- WireGuard tunnel        (wireguard.exe + Wintun / WireGuardNT)
        +- WFP kill switch         (own provider + sublayer)
        +- Route manager           (netsh; snapshot and restore)
        +- DNS manager             (netsh; snapshot and restore)
```

The GUI never needs administrator rights; only the service is privileged.
See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## System requirements

- Windows 10 (1809+) or Windows 11, x64.
- WireGuard for Windows installed (provides `wireguard.exe` and `wintun.dll`),
  or the installer's bundled copy.
- A WireGuard server configuration (`.conf`) from your VPN provider or your own
  server.

## Installation

Download `RouteFit-Setup-x64.exe` from
[Releases](https://github.com/izynu/RouteRift-Win/releases) and run it. The
installer:

1. Installs the app, service and CLI to `%ProgramFiles%\RouteFit`.
2. Registers and starts `RouteFitService`.
3. Creates `%ProgramData%\RouteFit` for settings and logs.
4. Adds Start Menu and Desktop shortcuts and an uninstaller.

> **Signing status:** release builds are currently **unsigned**. Windows
> SmartScreen will warn on first run. Verify the SHA-256 in `SHA256SUMS.txt`
> before installing. Signed builds require a code-signing certificate; this is
> documented openly rather than glossed over.

## Usage

Open `RouteFit.exe`, import a WireGuard configuration in Locations, then Connect.
The dashboard shows state, exit IP and kill-switch status.

## CLI

```text
routefit status [--json]
routefit connect [--json]
routefit disconnect [--json]
routefit locations [--json]
routefit diagnostics [--json]
routefit health [--json]
routefit version
```

Exit codes: `0` success, `1` error, `2` usage, `3` service unreachable.

## Security and privacy

- Private keys are stored with Windows DPAPI and are never logged or passed on a
  command line.
- The kill switch is fail-closed and owned solely by RouteFit; uninstalling
  removes RouteFit's WFP provider and sublayer and leaves the rest of the
  firewall untouched.
- No telemetry, no analytics, no accounts. The only network calls RouteFit makes
  are to your configured VPN server and, when you ask it to, the GitHub releases
  API.

See [SECURITY.md](SECURITY.md) and [docs/THREAT-MODEL.md](docs/THREAT-MODEL.md).
RouteFit does not claim anonymity; a VPN server operator can observe your exit
traffic.

## Known limitations

- **WireGuard only.** OpenVPN, multi-hop and Tor-over-VPN are planned, not
  implemented.
- **Per-application split tunneling** is planned; the current split tunnel routes
  by destination prefix only.
- **Unsigned binaries.** See signing status above.
- **Infrastructure-dependent.** No VPN connection is possible without a real
  server you control or subscribe to.

## Development

```bash
# .NET 8 SDK required. On Linux you can build the Windows targets with:
export EnableWindowsTargeting=true
dotnet build RouteFit.sln
dotnet test RouteFit.sln
```

Build the installer (requires NSIS):

```bash
./scripts/build-installer.sh 1.0.0
```

## Testing

- Unit tests: WireGuard key handling (verified against the RFC 7748 X25519
  vector), settings round-trip, route planning, kill-switch policy, connection
  orchestration ordering and rollback.
- Windows CI runs the full build and installs the real installer artifact.

Tests that require a live Windows kernel (a real tunnel, WFP, Wintun) are run on
Windows CI and in field testing, not mocked into a false pass.

## License

AGPL-3.0. See [LICENSE](LICENSE).
