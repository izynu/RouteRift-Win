# Provider Roadmap

Status legend: DONE / PARTIAL / PLANNED / BLOCKED.

## Priority 1 (MVP provider)
- WireGuard client + real tunnel: DONE (client) / BLOCKED (needs gateway)
- Backend control plane (auth, devices, provisioning): DONE (pilot, runtime-verified)
- Server registry + health: DONE (API) / PARTIAL (health feed from gateway not automated)
- Kill switch, DNS, IPv6 protection: DONE (client, runtime-verified on Windows)
- Quick Connect, server selection: DONE (API + client provisioning)
- Diagnostics: DONE

## Priority 2
- Managed DNS filtering: PLANNED
- Split tunneling (per-app): PLANNED (prefix split today)
- Multi-device limits: PARTIAL (5 device cap enforced)
- Server load balancing: PLANNED
- Additional real regions: BLOCKED (no authorized VPS)
- Subscription/billing: DISABLED in pilot (no provider)

## Priority 3
- Multi-hop / Double VPN / Secure Core: PLANNED
- Tor over VPN: PLANNED
- OpenVPN: PLANNED
- Advanced routing: PLANNED

Do not advertise PLANNED as available. A gateway must be deployed and verified before any
"provider" claim.
