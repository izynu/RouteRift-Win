# Testing Strategy

## Automated (run in CI / locally)
- Unit: desktop (X25519 RFC 7748, config parser, route plan, kill-switch policy,
  orchestrator verification states, backend client) — 40 tests.
- Backend: password hashing, JWT, store (users/devices/peers/servers/refresh) — 12 tests.
- Shell: gateway scripts shellcheck-clean + `bash -n`.
- Website: link checker, banned-pattern scan.

## Windows runtime (real Windows 11 via xyno-lapi)
Already verified: build, service start, IPC, kill-switch rule install/remove, config import
+ DPAPI, honest connect failure, installer /S + service Running, uninstaller /S clean.

## Requires a real gateway (BLOCKED without authorized VPS)
Handshake through a live RouteFit gateway, internet egress, exit-IP change, DNS through
tunnel, kill switch on gateway failure, return-path.

## Backend with a live DB
SQLite pilot verified; PostgreSQL migration + load testing pending production DB.

## Method notes
No mock counted as integration. Windows-only tests run on Windows. Any test not run is
recorded as NOT TESTED or BLOCKED, never PASS.
