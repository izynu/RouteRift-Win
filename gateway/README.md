# RouteFit gateway (Linux WireGuard)

Turns an Ubuntu 22.04+ VPS with a public IPv4 into a WireGuard exit gateway for
RouteFit. These scripts are NOT run automatically by RouteFit and provision no
infrastructure. An operator runs them after authorizing a VPS.

## Files
- `install-gateway.sh` - idempotent setup: packages, server keypair, wg0, nft NAT
  (own table `routefit`), forwarding, ufw/firewalld port open, wg-quick@wg0.
  Flags: `--port N --wan IFACE --enable-ipv6 --dry-run`.
- `add-peer.sh --pubkey B64 --ip 10.66.0.X [--ipv6 ..] [--name X]` - add a client.
- `remove-peer.sh --pubkey B64` - remove a client.
- `status.sh` - show peers and a JSON health object.
- `healthcheck.sh` - exit non-zero if unhealthy (for monitoring).
- `uninstall-gateway.sh` - remove only RouteFit's gateway pieces.

## Data path
Windows client -> encrypted WireGuard tunnel -> this gateway -> nft NAT -> Internet.

## Safety
- Owns only `wg0` and the nft table `routefit`. Never flushes the global ruleset.
- Keys at /etc/wireguard/keys (0600). Peer keys validated as base64 32 bytes.
- IPv6 forwarding is off unless `--enable-ipv6` is passed.

## Manual steps (operator)
See ../docs/INFRASTRUCTURE_DEPLOYMENT.md. The server PUBLIC key printed by the
installer is registered with the backend via `POST /api/v1/gateways/register`.
