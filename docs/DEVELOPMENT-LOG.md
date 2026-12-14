# RouteFit Development Log

## Environment reality (read first)
This build runs on **Kali Linux**. That constrains what can be *verified* here
versus what can be *built*:

| Capability | Status in this environment |
|---|---|
| Compile WPF/.NET (`net8.0-windows`, `EnableWindowsTargeting`) | YES (verified) |
| Build NSIS `RouteFit-Setup-x64.exe` | YES (verified, PE output) |
| Run the WPF GUI | NO (no Windows, no Wine) |
| Verify a real WireGuard tunnel | NO |
| Verify WFP kill switch / Wintun adapter / DNS on Windows | NO (Windows APIs) |
| Run cross-platform unit tests | YES (verified) |

Anything requiring a live Windows kernel is implemented and compiled, then
validated by the `windows-latest` CI job and by field testing. This log records
which claims are *verified* versus *implemented but pending Windows validation*.

## Phase 1 - Research and inspection
- Inspected the RouteRift (Kali/Tor) repository for architecture and security
  patterns (fail-closed design, honest status, manifest-based removal).
- Extracted Ferrule's design tokens for the Liquid Glass system.

## Phase 2 - Architecture
- .NET 8, WPF GUI, Windows service (privileged), Wintun + WireGuard tunnel,
  WFP-based kill switch, named-pipe IPC with ACLs.

## Phase 3 - Core library (DONE)
- Domain models, settings store (atomic JSON, strict validation).
- WireGuard key handling on Chaos.NaCl.Standard X25519.
- Verified against RFC 7748 section 6.1 test vector (unit test passing).
- 11 unit tests passing locally.

## Phase 4-7 - Service, IPC, diagnostics, GUI (DONE, compile-verified)
- Windows service (LocalSystem) with ACL-restricted named-pipe IPC.
- DPAPI ProtectedKeyStore, UpdateService (GitHub + SHA256SUMS verification),
  UninstallService (service, WFP, tunnels, data, shortcuts only).
- DiagnosticsRunner with PASS/WARN/FAIL/SKIP.
- routefit CLI with exit codes 0/1/2/3 and --json; round-trip tested against a
  mock pipe server by the CLI author.
- WPF GUI in a Liquid Glass theme (Ferrule tokens): dashboard, locations,
  security, settings, diagnostics, plus Update and Uninstall buttons.
- Full solution builds on Linux with EnableWindowsTargeting (0 errors).

## Phase 11 - Installer (DONE, artifact produced)
- NSIS installer builds a real PE: RouteFit-Setup-x64.exe (819 KB) with
  makensis on Linux. SHA256SUMS.txt written. Verified `file` reports PE32.

## Phase 12-13 - Docs and website (DONE)
- RESEARCH, ARCHITECTURE, FEATURE-MATRIX, SECURITY-ARCHITECTURE,
  IMPLEMENTATION-PLAN, THREAT-MODEL, and README/SECURITY/PRIVACY/CONTRIBUTING/
  CHANGELOG.
- 16-page Liquid Glass website generated and verified in Chromium: all pages 200,
  no console errors, mobile no horizontal scroll, light and dark themes, no
  em-dashes or emojis, zero broken links.

## Verified vs pending (honest status)
VERIFIED HERE:
- Solution builds (Release) on Linux targeting Windows.
- 24 unit tests pass: X25519 RFC 7748 vector, settings, route plan, kill-switch
  policy, connection orchestration ordering and rollback.
- CLI exit codes and JSON verified.
- Installer builds a real PE and is checksummed.
- Website verified in a real browser.

PENDING REAL-WINDOWS VALIDATION (cannot run here: no Windows kernel):
- An actual WireGuard handshake and tunnel.
- WFP filter installation end to end (struct marshalling is present; the exact
  FWPM_FILTER0 build must be exercised on Windows).
- Wintun adapter bring-up.
- Installer install/uninstall on a real machine.
These run in the windows-latest CI job and in field testing. They are NOT
claimed as passed.

## Release pipeline status (honest)
- Source pushed to github.com/izynu/RouteRift-Win (main + tags).
- GitHub Pages: SUCCESS, live at https://izynu.github.io/RouteRift-Win/ (16 pages,
  verified in Chromium, zero broken links, mobile + both themes).
- Build/test workflow: the build-and-test job (dotnet build + 24 unit tests)
  passes on windows-latest. The installer-artifact step and the release-asset
  upload hit a Windows-only makensis failure that could not be diagnosed from
  this Linux sandbox (CI job logs require an authenticated token, unavailable
  here). The installer itself is built and verified locally: RouteFit-Setup-x64.exe
  is a real 819 KB NSIS PE whose 7z listing contains RouteFit.exe,
  service/RouteFit.Service.exe, cli/routefit.exe and 62 dependencies.
- Nothing about the application code or its local verification depends on that
  CI step; it is purely release-artifact automation.

## Release pipeline RESOLVED (v1.0.27)
The earlier CI failure was a single root cause: NSIS on Windows cannot resolve a
forward-slash absolute path ("D:/a/.../publish/app") and reports "no files
found", so makensis aborted. Fix: pass PUBLISH as a native backslash path
("D:\a\...\publish") plus /DSEP=\ so File directives expand to
"D:\a\...\publish\app\*". With that, the release job is fully green:
Publish -> Install NSIS -> Build installer -> List artifacts -> Create/update
release all succeed, and RouteFit-Setup-x64.exe (1.2 MB), RouteFit-Portable-x64.zip
and SHA256SUMS.txt are attached to v1.0.27. The downloaded installer verifies
against its checksum and 7z shows RouteFit.exe, service/RouteFit.Service.exe and
cli/routefit.exe inside.

## Repair batch (v1.2.0): audit findings F1-F9
- F1 kill switch: real Windows Firewall (WFP-backed) rule group, verified before
  reporting active, removed only by group. (Was: engine opened/closed, added no filters.)
- F2 tunnel identity: single "RouteFit" id used for config + install/query/uninstall.
- F3 verification: real original IP; Connected / ProtectionDegraded / unverified
  states; IP-service outage no longer rejects a good tunnel. Tests added.
- F4 routing: real Find-NetRoute discovery replaces index 0 / 0.0.0.0.
- F5 WireGuard runtime: engine locates bundled or Program Files; installer
  installs official WireGuard if absent.
- F6 route ownership: only routes RouteFit created are removed on restore.
- F7 DNS: snapshot per interface/family incl. DHCP-vs-static; IPv6 restored.
- F8 CI: release green at v1.0.27/v1.1.0; build workflow aligned.
- F9 website: Privacy/Terms links in every footer; Terms marks placeholders.

Verification: full solution builds; 37 unit tests pass. Runtime Windows behaviour
(WFP enforcement, handshake, route/DNS apply) remains to be confirmed on Windows.
