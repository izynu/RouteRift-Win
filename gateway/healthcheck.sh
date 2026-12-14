#!/usr/bin/env bash
# Exit non-zero if the gateway is unhealthy. Used by monitoring.
set -euo pipefail
fail=0
ip link show wg0 >/dev/null 2>&1 || { echo "FAIL: wg0 not up"; fail=1; }
nft list table inet routefit >/dev/null 2>&1 || { echo "FAIL: nft table routefit missing"; fail=1; }
[ -f /etc/sysctl.d/99-routefit.conf ] || { echo "WARN: sysctl drop-in missing"; }
# At least one peer with a handshake in the last 3 minutes (180s) if any peers exist.
now=$(date +%s)
recent=0; total=0
while read -r _key _psk _ep _allowed latest _rx _tx _keep; do
  [ -n "${latest:-}" ] || continue
  total=$((total+1))
  if [ "$latest" -gt 0 ] && [ $((now - latest)) -lt 180 ]; then recent=$((recent+1)); fi
done < <(wg show wg0 dump 2>/dev/null | tail -n +2)
if [ "$total" -gt 0 ] && [ "$recent" -eq 0 ]; then echo "WARN: no recent handshake ($total peers)"; fi
[ "$fail" = 0 ] && { echo "OK: gateway healthy ($recent/$total recent)"; exit 0; } || exit 1
