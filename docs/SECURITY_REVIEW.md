# Security Review (free-provider mode)

- Private WireGuard keys are generated locally and stored via DPAPI; never sent to a
  provider unless its documented design requires it (none in the free path do).
- VPNBook credentials are shared and public: no per-device security. RouteFit warns
  before use and never treats VPNBook as private.
- Kill switch, DNS and IPv6 protection are provider-agnostic and apply to every
  connection. Fail-closed: if the tunnel drops, traffic is blocked.
- No provider master keys in the exe; no shared passwords committed to the repo.
- Known limitation: free third-party exit nodes are operated by third parties whose
  logging/security cannot be verified by RouteFit. Do not make no-logs claims for them.
