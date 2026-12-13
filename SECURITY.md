# Security Policy

## Reporting a vulnerability

Open a private security advisory at
https://github.com/izynu/RouteRift-Win/security/advisories/new, or email the
maintainer through the GitHub profile. Do not open a public issue for a security
report. Please include reproduction steps and affected versions.

## Design controls

- **Privilege separation.** Only `RouteFitService` runs elevated (LocalSystem).
  The GUI and CLI are unprivileged and talk to the service over a named pipe
  whose ACL grants access to Administrators and authenticated users only, never
  Everyone.
- **Key handling.** WireGuard private keys are encrypted with Windows DPAPI
  (LocalMachine scope) and stored under `%ProgramData%\RouteFit\state\keys`. Keys
  are never written to logs and never placed on a command line: the tunnel
  engine writes a temporary config with a hardened ACL, hands it to
  `wireguard.exe`, then deletes it.
- **Fail-closed kill switch.** When engaged, WFP blocks all outbound traffic
  except the tunnel, loopback, the configured DNS server and permitted LAN
  prefixes. RouteFit owns one WFP provider and sublayer and removes only those.
- **Honest state.** A session is reported Connected only after the tunnel is up
  and an independent exit-IP check confirms a change.
- **Reversible network changes.** Route and DNS configuration is snapshotted
  before modification and restored on disconnect and on uninstall.
- **Verified updates.** The in-app updater refuses to install a release that does
  not publish a `SHA256SUMS.txt` covering the installer, and refuses on a
  checksum mismatch.

## Signing

Release binaries are currently unsigned. Verify the published SHA-256 before
running the installer. Code signing is planned once a certificate is available.
