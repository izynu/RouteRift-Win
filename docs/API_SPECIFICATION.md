# RouteFit API Specification (v1)

Base URL: configured per environment (`ROUTEFIT_API_URL`). HTTPS only in production.
Auth: `Authorization: Bearer <accessToken>` (JWT, 15 min). Refresh rotation via opaque token.

## Auth
- `POST /api/v1/auth/register` {email, password} -> {id, email, plan}. 400 weak/invalid, 409 exists.
- `POST /api/v1/auth/login` {email, password, devicePublicKey, deviceName} -> {accessToken, refreshToken, deviceId, expiresIn}. The client generates the WireGuard key locally; only the public key is sent. 401 invalid, 400 invalid key.
- `POST /api/v1/auth/refresh` {refreshToken} -> rotated {accessToken, refreshToken}. 401 invalid/expired/revoked.
- `POST /api/v1/auth/logout` header `X-Refresh-Token` -> {ok}. Revokes the refresh token.

## Account
- `GET /api/v1/account` -> {id, email, plan, planExpires, deviceCount, deviceLimit}
- `GET /api/v1/subscription` -> {plan, expires, billingEnabled}
- `GET /api/v1/plans` -> [{id, name, devices, price, currency, billing}]

## Devices
- `GET /api/v1/devices` -> [{id, name, createdUtc, lastSeenUtc}]
- `DELETE /api/v1/devices/{id}` -> {ok}. Revokes the device (peers become unusable).

## Servers / locations
- `GET /api/v1/servers` -> healthy servers only: [{id, country, city, name, publicEndpoint, wgPort, serverPublicKey, healthy, activePeers, capacity, supportsIpv6, lastCheckUtc}]
- `GET /api/v1/locations` -> grouped [{country, city, servers, minCapacityFree}]
- `GET /api/v1/servers/{id}/health` -> {healthy, activePeers, capacity, lastCheckUtc}

## Connections
- `POST /api/v1/connections/provision` {serverId?} -> {serverId, endpoint, port, serverPublicKey, assignedIp, dns, allowedIps, mtu}. 503 no healthy server/at capacity; 403 device revoked.
- `POST /api/v1/connections/disconnect` {serverId?} -> {ok}. Releases the peer slot.

## Gateway admin
- `POST /api/v1/gateways/register` header `X-Gateway-Key: <ROUTEFIT_ADMIN_KEY>` body Server -> {ok}. Upserts a server record. Production should use per-gateway mTLS.

## Health
- `GET /api/v1/health` -> {status, utc}

## Error model
JSON `{ "error": "message" }` for 400/401/403/409; ProblemDetails for 503.
Rate limiting: auth endpoints limited per source IP.
The backend never accepts or stores client WireGuard private keys.
