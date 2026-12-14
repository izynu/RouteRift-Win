# Privacy Data Inventory

What the pilot RouteFit backend stores (SQLite `users`, `devices`, `servers`, `peers`, `refresh_tokens`):

| Data | Purpose | Retention | Notes |
|---|---|---|---|
| Email | Account identity | Life of account | Unique, lowercased |
| Password hash + salt | Authentication | Life of account | PBKDF2-HMAC-SHA256, 210k iterations. No plaintext. |
| Device name | User-visible device list | Until device revoked | |
| Device WireGuard public key | Provision that device | Until device revoked | PUBLIC key only. Private key never leaves the device. |
| Assigned tunnel IP | Per-device tunnel address | Until peer removed | Internal 10.66.0.x |
| Refresh token hash | Session rotation | 30 days / until revoke | SHA-256 of opaque token; raw never stored |
| Server metadata | Catalogue | Life of server | Country/city/endpoint/pubkey/health |
| Audit/security events | Abuse prevention | See ops policy | Not yet implemented beyond rate-limit counters (in-memory) |

NOT collected: browsing activity, traffic content, client private keys, payment data (billing disabled in pilot).

Third parties: none beyond the hosting provider. No analytics, no telemetry.

This inventory must be reconciled with the deployed production architecture before any no-logs claim is made. Do not publish a no-logs statement until operations are audited.
