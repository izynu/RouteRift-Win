# Privacy Policy

RouteFit is a client application. It is not a VPN service and does not run
servers. This policy describes what the RouteFit software does with data on your
machine and on the network.

## What RouteFit stores locally

All of the following live under `%ProgramData%\RouteFit`:

- `settings.json` (application settings) and `profiles.json` (server endpoint
  metadata: names, countries, hosts, public keys). No private key is stored here.
- `state/keys/*.key` private keys, encrypted at rest with Windows DPAPI.
- `logs/` local application logs. These never contain private keys.

You can delete all of it at any time from the in-app Uninstall button, or by
choosing the data-removal option in the installer's uninstaller.

## What RouteFit sends over the network

- Traffic through your configured VPN server, encrypted by WireGuard.
- When you press "Check for updates", a request to the GitHub releases API for
  this repository.

RouteFit contains **no telemetry, no analytics, no crash reporting, no accounts
and no tracking**.

## What your VPN provider can observe

The operator of the WireGuard server you connect to can see your originating IP
address and the destination and timing of your traffic as it leaves that server,
subject to their own logging policy. RouteFit cannot change what a third-party
server operator records. RouteFit does not claim anonymity.

## Changes

Material changes to this policy will be recorded in the repository history and
in the CHANGELOG.
