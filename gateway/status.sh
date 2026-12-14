#!/usr/bin/env bash
# Show gateway status and emit a JSON health object.
set -euo pipefail
wg show wg0 2>/dev/null || { echo '{"error":"wg0 not up"}'; exit 1; }
echo
echo "--- peers ---"
wg show wg0 dump | awk 'NR>1 {printf "peer %s last_handshake=%s rx=%s tx=%s\n", substr($1,1,12), $5, $6, $7}'
echo
echo "--- health json ---"
UP=$(wg show wg0 dump 2>/dev/null | tail -n +2 | wc -l)
printf '{"interface":"wg0","peers":%s,"up":true}\n' "$UP"
