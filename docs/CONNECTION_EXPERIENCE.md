# Connection Experience

## First run
On first launch RouteFit opens a setup wizard (never auto-connects):

1. Welcome.
2. Choose source: import WireGuard config, use a free VPNBook config, or an existing saved connection.
3. The chosen source's limitations are shown (VPNBook credentials are shared by all users).
4. Pick a `.conf` with the file dialog (or drag a path into the import box on Locations).
5. The config is validated locally, then saved through the service (DPAPI-protected key).
6. The detected host, port and protocol are shown.
7. Finish, then Connect from the dashboard.

## After import (one click)
- The connection is saved and remembered; Quick Connect and the dashboard Connect
  button work without re-importing.
- Multiple configurations can be saved; a deterministic id means re-importing the same
  config is detected as a duplicate and a changed config replaces its record (you are
  told whether it was imported or updated).
- Delete a saved connection (profile + key) from Locations.

## VPNBook
RouteFit links to the official page (https://www.vpnbook.com/freevpn/wireguard-vpn)
and imports a config you download yourself. It does not scrape, automate, or store
shared passwords. VPNBook credentials are shared; there is no per-device security.

## Verification
Connected is shown only after the tunnel is up with a recent handshake, internet
egress works, the exit IP changed, and DNS/IPv4/IPv6 protection is active. Failures
are reported exactly.
