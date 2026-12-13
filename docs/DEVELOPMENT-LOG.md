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
