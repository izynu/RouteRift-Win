---
name: routefit-repository
description: Permanent engineering rules for the RouteRift-Win repository (product RouteFit). Read before modifying any file. Enforces correctness, security, honest status, licensing, and the UI/backend/service/OS separation.
---

# RouteFit repository engineering skill

RouteFit is the product inside the RouteRift-Win repo. Primary platform Windows 10/11.
Desktop: WPF/.NET 8 (`src/RouteFit.App`, service `src/RouteFit.Service`, CLI
`src/RouteFit.Cli`, core `src/RouteFit.Core`, networking `src/RouteFit.Networking`,
diagnostics `src/RouteFit.Diagnostics`). Backend: `backend/` (ASP.NET Core, SQLite
pilot, PostgreSQL-ready). Gateways: `gateway/` (Linux WireGuard). Website: `website/`
(static HTML/CSS/vanilla JS). License: AGPL-3.0.

## Hard rules
1. Correctness before speed. Security before cosmetics.
2. Never fabricate tests, runtime results, metrics, servers, reviews, or status.
3. Never mark a placeholder complete. Never describe a planned feature as implemented.
4. Never expose secrets, tokens, passwords, or private keys in code, logs, argv, docs.
5. Client WireGuard private keys are generated on the device and never sent to the backend.
6. The backend receives only public keys. It never stores client private keys.
7. Never modify unrelated firewall rules, adapters, DNS, routes, services, or files.
8. Preserve GUI/service privilege separation and named-pipe ACLs.
9. Inspect `git status` before editing. Preserve user changes. No destructive git ops.
10. Never purchase infrastructure, register domains, or change production DNS without explicit authorization.
11. Never publish a production release without authorization.
12. Preserve AGPL and all third-party license notices.
13. UI copy: no purple gradients, no pill buttons, no emoji icons, no em dashes, no fake claims.
14. Never claim a security feature works without runtime evidence.

## Status vocabulary (never upgrade without evidence)
IMPLEMENTED AND VERIFIED | IMPLEMENTED BUT NOT VERIFIED | PARTIALLY IMPLEMENTED |
PLANNED | BROKEN | BLOCKED | NOT TESTED.

## Workflow
Before editing: inspect repo root, branch, working tree, remotes, last commit, README,
LICENSE, SECURITY, privacy/terms, changelog, architecture, threat model, CI, installer,
tests, relevant projects, website. Find build/test commands.

Trace each feature: UI -> IPC/API -> service/backend -> OS/network -> observable result ->
test -> docs. Classify honestly.

Keep small, reviewable changes. Do not migrate frameworks without a documented reason.
Separate networking, UI, backend, service and OS operations. Validate input, enforce least
privilege, use cancellation, timeouts, and correct failure handling. Structured redacted
logs. DB migrations for schema changes. Pin important dependencies.

## Documents to maintain
docs/IMPLEMENTATION_AUDIT.md, PRODUCT_ARCHITECTURE.md, SECURITY_REQUIREMENTS.md,
PROVIDER_ROADMAP.md, RELEASE_AND_LAUNCH_GATES.md, TESTING_STRATEGY.md,
INFRASTRUCTURE_DEPLOYMENT.md, API_SPECIFICATION.md, PRIVACY_DATA_INVENTORY.md,
INCIDENT_RESPONSE.md.

## Build and test
.NET at /root/Claude-Workspace/.dotnet (export DOTNET_ROOT + PATH). `dotnet build
RouteFit.sln -c Release`, `dotnet test RouteFit.sln`. Windows runtime tests run on the
real Windows box (SSH host `xyno-lapi`, ControlPath /run/xyno-lapi-mux.sock). Installer:
`./scripts/build-installer.sh <ver>`. Backend: `cd backend && dotnet test`.

## Before declaring done
Review the full diff. Search for secrets, TODOs, fake output, unsupported claims,
accidental deletions. Verify licenses. Run tests. Build. Record tests not run and every
remaining blocker. Never claim completion without validation.
