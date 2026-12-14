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

## Gateway integration (this pass)
- Backend provisioning now calls the gateway's authenticated agent and only returns
  success when the agent confirms install; rollback removes the IP on failure.
- Revocation/disconnect remove the peer from the gateway; failures set revocation_pending
  and are retried on the next heartbeat.
- Only servers with a fresh (<5 min) healthy heartbeat and not in maintenance are advertised.
- Tests (backend, real HTTP socket fake agent):
  PASS  install-to-agent on success; failure on agent 5xx; failure on unreachable agent;
        IP allocation no-collision + idempotent; revocation-pending persists;
        available servers require fresh heartbeat; maintenance hides server.
  BLOCKED (needs a live WireGuard gateway + agent): real peer install, real peer removal,
        gateway recovery under failure.
- A fake HTTP agent proves the backend's control flow, NOT that a real peer is installed
  on a kernel WireGuard interface. Real-gateway tests remain BLOCKED until a VPS is deployed.
