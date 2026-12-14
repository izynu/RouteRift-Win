#!/usr/bin/env bash
# Remove a WireGuard peer from wg0 by public key. Idempotent.
# Usage: ./remove-peer.sh --pubkey <BASE64>
set -euo pipefail
PUB=""
while [ $# -gt 0 ]; do case "$1" in --pubkey) PUB="${2:?}"; shift ;; *) echo "unknown: $1" >&2; exit 2 ;; esac; shift; done
[ "$(id -u)" -eq 0 ] || { echo "must run as root" >&2; exit 1; }
[ -n "$PUB" ] || { echo "usage: --pubkey <b64>" >&2; exit 2; }
CONF=/etc/wireguard/wg0.conf
[ -f "$CONF" ] || { echo "wg0.conf not found" >&2; exit 1; }

wg set wg0 peer "$PUB" remove 2>/dev/null || true
# Remove the [Peer] block containing this key.
awk -v key="$PUB" '
  BEGIN{RS=""; ORS="\n\n"}
  { if (index($0, key)==0) printf "%s%s", (NR>1?RS:""), $0 }
' "$CONF" > "$CONF.tmp" && mv "$CONF.tmp" "$CONF"
chmod 600 "$CONF"
echo "removed peer $PUB (if present)"
