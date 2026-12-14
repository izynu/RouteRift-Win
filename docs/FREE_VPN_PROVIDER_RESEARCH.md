# Free VPN Provider Research (₹0 budget)

Access date: 2026-12-14. Method: fetched each provider's official page and terms;
observed the actual configuration/credential mechanism. No account creation, no
scraping of hidden endpoints, no CAPTCHA bypass.

## What "free" actually means per candidate

| Provider | Free exit infra? | Needs account? | Documented API? | Automated config? | Integration permitted? | Verdict |
|---|---|---|---|---|---|---|
| **VPNBook** | Yes (OpenVPN + WireGuard) | **No** (shared public username/password, rotating) | No | No stable UI-free config URL; config is a page download | Configs published for manual use; automating their page is not authorized | **Manual import only** |
| **Proton VPN Free** | Yes (limited servers) | **Yes** (must create a Proton account) | No public provisioning API | No | Official apps only | **Rejected** (account required) |
| **Windscribe Free** | Yes (10 GB) | **Yes** | White-label is a paid B2B program | No | White-label requires a commercial agreement | **Rejected** (paid/account) |
| **WLVPN / KeepSolid OEM** | B2B white-label | N/A | B2B | N/A | Requires a paid partnership | **Rejected** (paid) |
| **PublicVPNList** | Aggregates configs | N/A | N/A | N/A | Mixed provenance; redistribution of others' configs unverified | **Rejected** (untrusted provenance) |
| **Tailscale / Headscale** | Mesh VPN, not an exit network | Yes (identity) / self-host | Yes | Self-host required | Not a consumer VPN exit | **Rejected** (not a VPN provider) |
| **WireGuard / OpenVPN** | Protocols, not servers | N/A | N/A | N/A | Use as the engine | **Engine only** |
| **AmneziaWG** | Obfuscated WireGuard fork | N/A | N/A | N/A | Engine option, no servers | **Engine only** |

## Conclusion (evidence-based)
No free provider offers a **documented, authorized, fully automated** anonymous
provisioning API at ₹0 with no account. The one genuine no-account source is
**VPNBook** (public shared credentials + downloadable configs), but it explicitly
publishes configs for manual use; automating its page is not authorized and its
credentials are shared by all users (no per-device security).

Therefore RouteFit's honest architecture is:

1. **BYO WireGuard** (default, fully working): user imports any WireGuard `.conf`.
2. **VPNBook guide-import** (optional): RouteFit opens the official VPNBook page,
   the user downloads the config, RouteFit validates and imports it. RouteFit does
   not scrape or automate VPNBook, and shows a clear shared-credential warning.
3. **Future RouteFit gateways**: when the user deploys the RouteFit backend/gateway
   (see INFRASTRUCTURE_DEPLOYMENT.md), anonymous per-device provisioning works.

RouteFit does **not** claim a fully automated free VPN. It provides the best
legitimate free path: one-click with BYO, plus a guided free-provider import.

## Sources
- https://www.vpnbook.com/freevpn (shared username/password, "no registration")
- https://www.vpnbook.com/freevpn/wireguard-vpn (manual .conf download)
- https://protonvpn.com/free-vpn (free plan requires an account)
- https://windscribe.net/white-label-vpn (paid B2B white-label)
- https://wlvpn.com/ , https://oem.vpnunlimited.com/ (B2B)
- https://tailscale.com/ , https://github.com/juanfont/headscale (mesh, not exit)
- https://www.wireguard.com/ , https://github.com/amnezia-vpn/amneziawg-go (engines)
