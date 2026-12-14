#!/usr/bin/env bash
# Remove ONLY RouteFit's WireGuard gateway: wg0, nft table 'routefit', keys, sysctl drop-in.
# Never touches other interfaces, rules, or packages.
set -euo pipefail
[ "$(id -u)" -eq 0 ] || { echo "must run as root" >&2; exit 1; }
systemctl disable --now wg-quick@wg0 2>/dev/null || true
nft delete table inet routefit 2>/dev/null || true
rm -f /etc/wireguard/wg0.conf /etc/sysctl.d/99-routefit.conf /usr/local/sbin/routefit-fw
rm -rf /etc/wireguard/keys
echo "RouteFit gateway removed (wg0, nft table, keys). Packages left installed."
