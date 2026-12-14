#!/usr/bin/env python3
"""RouteFit gateway agent.

A minimal, authenticated control channel the RouteFit backend uses to install and
remove WireGuard peers on THIS gateway. It is NOT an unauthenticated shell API:

* Every request must carry `X-Gateway-Key` matching the key file configured here.
* Only three fixed operations exist: install a peer, remove a peer, report health.
* Public keys and IPs are strictly validated; nothing is passed to a shell as a
  string built from raw input beyond validated base64 and 10.66.0.x octets.
* It never returns or logs the gateway's private key.

Run via gateway/routefit-agent.service. Defaults: bind 127.0.0.1:8099 (put a TLS
reverse proxy in front for remote backend access), key from
/etc/routefit/gateway-key.
"""
from __future__ import annotations

import base64
import hmac
import ipaddress
import json
import os
import subprocess
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

KEY_FILE = os.environ.get("ROUTEFIT_GATEWAY_KEY_FILE", "/etc/routefit/gateway-key")
BIND = os.environ.get("ROUTEFIT_AGENT_BIND", "127.0.0.1")
PORT = int(os.environ.get("ROUTEFIT_AGENT_PORT", "8099"))
WG_IFACE = os.environ.get("ROUTEFIT_WG_IFACE", "wg0")
ADD = os.environ.get("ROUTEFIT_ADD_PEER", "/opt/routefit-gateway/add-peer.sh")
REMOVE = os.environ.get("ROUTEFIT_REMOVE_PEER", "/opt/routefit-gateway/remove-peer.sh")


def load_key() -> bytes:
    try:
        with open(KEY_FILE, "rb") as f:
            return f.read().strip()
    except OSError:
        sys.stderr.write(f"cannot read gateway key at {KEY_FILE}\n")
        sys.exit(1)


GATEWAY_KEY = load_key()


def valid_pubkey(s: str) -> bool:
    try:
        return len(base64.b64decode(s, validate=True)) == 32
    except Exception:
        return False


def valid_ip(s: str) -> bool:
    try:
        ip = ipaddress.ip_address(s)
    except ValueError:
        return False
    return ip in ipaddress.ip_network("10.66.0.0/24") and int(str(ip).split(".")[-1]) >= 2


def run(cmd: list[str]) -> tuple[int, str]:
    try:
        p = subprocess.run(cmd, capture_output=True, text=True, timeout=20)
        return p.returncode, (p.stdout + p.stderr).strip()
    except subprocess.TimeoutExpired:
        return 124, "timeout"
    except OSError as exc:
        return 1, str(exc)


class Handler(BaseHTTPRequestHandler):
    server_version = "RouteFitGatewayAgent/1"

    def _auth(self) -> bool:
        got = self.headers.get("X-Gateway-Key", "")
        return hmac.compare_digest(got.encode(), GATEWAY_KEY)

    def _send(self, code: int, obj: dict) -> None:
        body = json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def _json_body(self) -> dict | None:
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if n <= 0 or n > 8192:
                return None
            return json.loads(self.rfile.read(n))
        except Exception:
            return None

    def log_message(self, fmt, *args):  # keep logs free of request bodies
        sys.stderr.write("agent: " + (fmt % args) + "\n")

    def do_GET(self):
        if not self._auth():
            return self._send(403, {"error": "forbidden"})
        if self.path == "/health":
            code, out = run(["wg", "show", WG_IFACE, "dump"])
            return self._send(200 if code == 0 else 503, {"iface": WG_IFACE, "up": code == 0, "detail": "ok" if code == 0 else out[:200]})
        return self._send(404, {"error": "not found"})

    def do_POST(self):
        if not self._auth():
            return self._send(403, {"error": "forbidden"})
        body = self._json_body() or {}
        pub = str(body.get("publicKey", ""))
        ip = str(body.get("ip", ""))
        if not valid_pubkey(pub):
            return self._send(400, {"error": "invalid publicKey"})
        if not valid_ip(ip):
            return self._send(400, {"error": "invalid ip"})

        if self.path == "/peers":
            # Idempotent: add-peer.sh checks for duplicates.
            code, out = run([ADD, "--pubkey", pub, "--ip", ip])
            if code == 0:
                return self._send(200, {"ok": True, "detail": out[:200]})
            return self._send(500, {"ok": False, "error": out[:300]})
        if self.path == "/peers/remove":
            code, out = run([REMOVE, "--pubkey", pub])
            if code == 0:
                return self._send(200, {"ok": True, "detail": out[:200]})
            return self._send(500, {"ok": False, "error": out[:300]})
        return self._send(404, {"error": "not found"})


def main() -> None:
    if not os.path.isfile(KEY_FILE):
        sys.stderr.write("missing gateway key; refusing to start\n")
        sys.exit(1)
    srv = ThreadingHTTPServer((BIND, PORT), Handler)
    sys.stderr.write(f"routefit-agent listening on {BIND}:{PORT} for {WG_IFACE}\n")
    srv.serve_forever()


if __name__ == "__main__":
    main()
