#!/usr/bin/env bash
# RouteFit gateway installer. Turns an Ubuntu/Debian VPS into a WireGuard exit
# gateway. Idempotent. Must be run as root. Does NOT touch other interfaces or
# flush the global firewall; it owns only wg0 and the nft table 'routefit'.
#
# Usage: ./install-gateway.sh [--port N] [--wan IFACE] [--enable-ipv6] [--dry-run]
set -euo pipefail

PORT=51820
WAN=""
ENABLE_IPV6=0
DRY=0
TUNNEL_V4="10.66.0.1/24"
TUNNEL_V6="fd00:66::1/64"

while [ $# -gt 0 ]; do
  case "$1" in
    --port) PORT="${2:?}"; shift ;;
    --wan) WAN="${2:?}"; shift ;;
    --enable-ipv6) ENABLE_IPV6=1 ;;
    --dry-run) DRY=1 ;;
    -h|--help) sed -n '2,9p' "$0"; exit 0 ;;
    *) echo "unknown arg: $1" >&2; exit 2 ;;
  esac
  shift
done

[ "$(id -u)" -eq 0 ] || { echo "must run as root" >&2; exit 1; }
command -v apt-get >/dev/null || { echo "apt-get required" >&2; exit 1; }

run() { if [ "$DRY" = 1 ]; then echo "[dry-run] $*"; else "$@"; fi; }
log() { printf '  -> %s\n' "$*"; }

if [ -z "$WAN" ]; then
  WAN="$(ip -4 route show default | awk '/default/ {print $5; exit}')"
fi
[ -n "$WAN" ] || { echo "could not detect WAN interface; pass --wan" >&2; exit 1; }
log "WAN interface: $WAN, port: $PORT, ipv6: $ENABLE_IPV6"

log "installing packages"
if [ "$DRY" = 0 ]; then
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq
  apt-get install -y -qq --no-install-recommends wireguard-tools nftables iproute2 curl
fi

umask 077
install -d -m 0700 /etc/wireguard/keys

if [ ! -f /etc/wireguard/keys/server.key ]; then
  log "generating server keypair"
  if [ "$DRY" = 0 ]; then
    wg genkey | tee /etc/wireguard/keys/server.key | wg pubkey > /etc/wireguard/keys/server.pub
    chmod 600 /etc/wireguard/keys/server.key
  fi
fi

SERVER_PRIV="$(cat /etc/wireguard/keys/server.key 2>/dev/null || echo '<dry-run-key>')"
SERVER_PUB="$(cat /etc/wireguard/keys/server.pub 2>/dev/null || echo '<dry-run-pub>')"

log "writing /etc/wireguard/wg0.conf"
if [ "$DRY" = 0 ]; then
  cat >/etc/wireguard/wg0.conf <<EOF
[Interface]
Address = ${TUNNEL_V4}
$([ "$ENABLE_IPV6" = 1 ] && echo "Address = ${TUNNEL_V6}")
ListenPort = ${PORT}
PrivateKey = ${SERVER_PRIV}
SaveConfig = false
PostUp = /usr/local/sbin/routefit-fw up %i
PostDown = /usr/local/sbin/routefit-fw down %i
EOF
  chmod 600 /etc/wireguard/wg0.conf
fi

log "writing firewall helper /usr/local/sbin/routefit-fw"
if [ "$DRY" = 0 ]; then
  cat >/usr/local/sbin/routefit-fw <<FW
#!/usr/bin/env bash
# RouteFit gateway firewall. Owns ONLY the nft table 'routefit'.
set -euo pipefail
IFACE="\${2:-wg0}"
case "\${1:-}" in
  up)
    nft delete table inet routefit 2>/dev/null || true
    nft -f - <<NFT
table inet routefit {
  chain input { type filter hook input priority 0; policy accept;
    iifname "lo" accept
    iifname "\${IFACE}" accept
    ct state established,related accept
    udp dport ${PORT} accept
    tcp dport 22 accept
  }
  chain forward { type filter hook forward priority 0; policy drop;
    ct state established,related accept
    iifname "\${IFACE}" oifname "${WAN}" accept
  }
  chain postrouting { type nat hook postrouting priority 100; policy accept;
    ip saddr 10.66.0.0/24 oifname "${WAN}" masquerade
  }
}
NFT
    ;;
  down)
    nft delete table inet routefit 2>/dev/null || true
    ;;
esac
FW
  chmod 755 /usr/local/sbin/routefit-fw
fi

log "enabling forwarding"
if [ "$DRY" = 0 ]; then
  sysctl -w net.ipv4.ip_forward=1 >/dev/null
  if [ "$ENABLE_IPV6" = 1 ]; then sysctl -w net.ipv6.conf.all.forwarding=1 >/dev/null; fi
  cat >/etc/sysctl.d/99-routefit.conf <<EOF
net.ipv4.ip_forward=1
$([ "$ENABLE_IPV6" = 1 ] && echo "net.ipv6.conf.all.forwarding=1")
EOF
fi

log "enabling wg-quick@wg0"
run systemctl enable --now wg-quick@wg0

# Open UDP port in ufw/firewalld if present, without flushing anything.
if command -v ufw >/dev/null && ufw status 2>/dev/null | grep -q "Status: active"; then
  run ufw allow "${PORT}/udp" || true
fi
if command -v firewall-cmd >/dev/null && firewall-cmd --state >/dev/null 2>&1; then
  run firewall-cmd --add-port="${PORT}/udp" --permanent || true
  run firewall-cmd --reload || true
fi

echo
echo "================ RouteFit gateway ready ================"
echo "Server public key : ${SERVER_PUB}"
echo "Endpoint          : <this-host-public-ip>:${PORT}"
echo "Register it with the backend using X-Gateway-Key (see docs/INFRASTRUCTURE_DEPLOYMENT.md)."
echo "Add client peers with: ./add-peer.sh --pubkey <CLIENT_PUBKEY> --ip 10.66.0.X"
echo "========================================================"
