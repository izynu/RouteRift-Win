#!/usr/bin/env bash
# Add a WireGuard client peer to wg0. Idempotent; refuses duplicates.
# Usage: ./add-peer.sh --pubkey <BASE64> --ip 10.66.0.X [--ipv6 fd00:66::X] [--name NAME]
set -euo pipefail
PUB=""; IP=""; IP6=""; NAME=""
while [ $# -gt 0 ]; do
  case "$1" in
    --pubkey) PUB="${2:?}"; shift ;;
    --ip) IP="${2:?}"; shift ;;
    --ipv6) IP6="${2:?}"; shift ;;
    --name) NAME="${2:?}"; shift ;;
    *) echo "unknown arg: $1" >&2; exit 2 ;;
  esac; shift
done
[ "$(id -u)" -eq 0 ] || { echo "must run as root" >&2; exit 1; }
[ -n "$PUB" ] && [ -n "$IP" ] || { echo "usage: --pubkey <b64> --ip 10.66.0.X" >&2; exit 2; }

# Validate the key: base64, exactly 32 bytes.
DEC="$(printf '%s' "$PUB" | base64 -d 2>/dev/null | wc -c || true)"
[ "$DEC" = "32" ] || { echo "invalid public key (must be base64 32 bytes)" >&2; exit 1; }

# Validate IP is in the tunnel subnet and not .1 or .0.
case "$IP" in
  10.66.0.*) OCT="${IP##*.}" ;;
  *) echo "ip must be 10.66.0.X" >&2; exit 1 ;;
esac
[ "$OCT" -ge 2 ] && [ "$OCT" -le 254 ] || { echo "octet must be 2..254" >&2; exit 1; }

CONF=/etc/wireguard/wg0.conf
[ -f "$CONF" ] || { echo "wg0.conf not found; run install-gateway.sh first" >&2; exit 1; }

if grep -q "$PUB" "$CONF"; then echo "peer already present"; exit 0; fi
if grep -q "AllowedIPs = ${IP}/32" "$CONF"; then echo "IP $IP already allocated" >&2; exit 1; fi

umask 077
{
  echo ""
  echo "[Peer]"
  echo "# name: ${NAME:-unnamed}"
  echo "PublicKey = ${PUB}"
  echo "AllowedIPs = ${IP}/32${IP6:+, ${IP6}/128}"
  echo "PersistentKeepalive = 25"
} >> "$CONF"

# Apply live without dropping existing peers.
wg addconf wg0 <(printf '[Peer]\nPublicKey = %s\nAllowedIPs = %s/32%s\n' "$PUB" "$IP" "${IP6:+, ${IP6}/128}")

echo "added peer ${NAME:-$IP} ($IP${IP6:+ $IP6})"
