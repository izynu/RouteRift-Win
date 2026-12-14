# Zero-Budget Architecture

```
Windows client (WPF, local)
  ├─ ProviderRegistry
  │    ├─ ByoWireGuardProvider   (import any .conf; fully local)     [WORKING]
  │    └─ VpnBookProvider        (guide-import free config; shared)   [WORKING: manual]
  ├─ RouteFit backend + gateway  (anonymous per-device provisioning)  [BUILT, needs VPS]
  └─ local WireGuard engine + Windows service + kill switch           [WORKING]
GitHub: source + Pages website + Actions (build/test only)
```

- No paid infra, no card, no account for the working path (BYO) or the free path (VPNBook).
- The provider registry isolates failures; one provider cannot crash the app.
- GitHub Pages hosts only static site + non-secret metadata; never a backend or gateway.
- When the user deploys RouteFit's own gateway (free-tier VPS of their choosing, later,
  with authorization), anonymous provisioning upgrades the experience automatically.
