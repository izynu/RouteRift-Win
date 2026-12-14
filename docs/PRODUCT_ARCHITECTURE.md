# RouteFit Product Architecture

```
Windows client (WPF, unprivileged)
  └─ BackendClient (HTTPS) ──► RouteFit API (ASP.NET Core)
  └─ named-pipe IPC ─────────► RouteFitService (LocalSystem)
                                  └─ ConnectionOrchestrator
                                       ├─ WireGuard tunnel (wireguard.exe + Wintun)
                                       ├─ Windows Firewall kill switch
                                       ├─ Route manager (netsh / Find-NetRoute)
                                       └─ DNS manager (netsh, per-family)
RouteFit API (backend)
  ├─ SQLite (pilot) / PostgreSQL (target)
  ├─ auth (PBKDF2 + JWT + refresh rotation)
  ├─ device mgmt, server registry, provisioning, IP allocation
  └─ gateway admin (X-Gateway-Key; mTLS target)

RouteFit gateway (Linux VPS, WireGuard)
  ├─ wg0 interface, server keypair, nft NAT (own table 'routefit')
  ├─ peers added/removed by operator scripts
  └─ healthcheck feeds server registry (healthy/activePeers)
```

Data path when a real gateway exists:
Windows client -> encrypted WireGuard -> RouteFit gateway -> NAT -> Internet, return verified.

Trust boundaries: client private key never leaves the device; backend holds only public
keys; gateway holds server private key and operator-issued peer public keys.
