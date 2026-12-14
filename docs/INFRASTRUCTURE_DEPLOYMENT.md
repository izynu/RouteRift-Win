# Infrastructure Deployment (operator runbook)

RouteFit does NOT provision infrastructure automatically. The operator performs these steps
after authorizing spending.

## 1. Gateway VPS (per region)
1. Create an Ubuntu 22.04+ x64 VPS with a public IPv4 (any provider; Hetzner etc.).
2. Copy `gateway/` to the server. As root: `./install-gateway.sh --port 51820 --wan eth0`.
3. Record the printed server PUBLIC key and `PUBLIC_IP:PORT`.

## 2. Register the gateway with the backend
```
curl -X POST https://<api>/api/v1/gateways/register \
  -H "X-Gateway-Key: $ROUTEFIT_ADMIN_KEY" -H "Content-Type: application/json" \
  -d '{"id":"de-fra-1","name":"fra-1","country":"DE","city":"Frankfurt",
       "publicEndpoint":"<PUBLIC_IP>","wgPort":51820,"serverPublicKey":"<SERVER_PUBKEY>",
       "healthy":true,"activePeers":0,"capacity":250,"supportsIpv6":false}'
```

## 3. Add client peers
When the backend provisions a device, the operator (or a future automated agent) runs on the
gateway: `./add-peer.sh --pubkey <CLIENT_PUBKEY> --ip 10.66.0.X --name <device>`.

## 4. Monitoring
`gateway/healthcheck.sh` exits non-zero on failure; wire it to your monitor and update the
backend `/api/v1/gateways/register` health fields.

## 5. Production database
Replace SQLite with PostgreSQL: set the connection string and run the same schema (all SQL is
standard). Add backups and migrations before scale.

## Security
- Keep `ROUTEFIT_ADMIN_KEY`, JWT key, and gateway keys out of source and logs.
- Prefer per-gateway mTLS over a shared admin key in production.
- TLS termination via a reverse proxy (Caddy/nginx) on the API.
