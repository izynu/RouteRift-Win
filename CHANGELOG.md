# Changelog

## [1.0.2] - 2026-12-14

### Fixed
- CI resolves makensis across chocolatey and standard install paths, with a locator step.

## [1.0.1] - 2026-12-14

### Fixed
- CI installer step resolves NSIS dynamically and passes a forward-slash publish path.

## [1.0.0] - 2026-12-14

### Added
- Windows service (`RouteFitService`) hosting an ACL-restricted named-pipe IPC.
- WireGuard tunnel engine using official WireGuard for Windows tooling and Wintun.
- Fail-closed kill switch via the Windows Filtering Platform.
- Route and DNS managers with snapshot and restore.
- ConnectionOrchestrator enforcing kill-switch-first ordering with rollback.
- WireGuard key handling (X25519) verified against RFC 7748; DPAPI-protected key
  storage.
- Diagnostics with PASS/WARN/FAIL/SKIP semantics.
- `routefit` CLI with JSON output and exit codes 0/1/2/3.
- WPF GUI in a Liquid Glass theme with Update and Uninstall controls.
- Checksum-verified in-app update from GitHub releases.
- NSIS installer producing `RouteFit-Setup-x64.exe`.
- GitHub Actions: build and test on Windows, installer artifact, release on tag,
  Pages deployment.

### Security
- GUI is unprivileged; only the service is elevated.
- Private keys never logged or passed on a command line.
- Update refused when checksums are missing or mismatched.

### Known limitations
- WireGuard only (OpenVPN, multi-hop, Tor-over-VPN planned).
- Split tunneling by destination prefix only.
- Unsigned release binaries.
