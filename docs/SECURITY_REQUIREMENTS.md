# Security Requirements

## Client
- Private WireGuard key generated on device; stored via DPAPI; never logged or in argv.
- GUI unprivileged; only the service is elevated. Named-pipe ACL: Administrators + authenticated users.
- Kill switch fail-closed; removes only its own firewall rule group.
- Update: SHA-256 checksum verification; publisher signature verification required once a
  signing certificate exists (checksum alone is not publisher identity).

## Backend
- PBKDF2-HMAC-SHA256 (210k) passwords; JWT (15 min) + rotating refresh tokens (30 days).
- Rate-limited auth endpoints; no client private keys stored; input validation; parameterized SQL.
- TLS in production; secrets from env/config not source.
- Gateway admin key required for server registration; per-gateway mTLS is the production target.

## Gateway
- Root-only; nft own table; no flush of global ruleset; keys 0600; peer keys validated.
- IPv6 blocked by default; NAT only for the tunnel subnet.

## Open security work
- Per-gateway mTLS; audit logging to durable store; secret rotation runbook; penetration test
  before public launch; independent security review of the WFP kill switch under gateway failure.
