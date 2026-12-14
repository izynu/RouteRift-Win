# Integration Legal Review

- **VPNBook**: publishes configs + shared credentials publicly for personal use. Its
  site is JS-obfuscated and serves configs via its UI; automated scraping is not
  authorized. RouteFit therefore only (a) links to the official page and (b) validates
  a config the user downloaded. No redistribution of VPNBook credentials is performed
  by RouteFit; the user obtains them from VPNBook directly. Shared credentials mean no
  per-device secrecy; RouteFit warns the user.
- **Proton / Windscribe / WLVPN**: automated integration requires an account or a paid
  agreement. RouteFit does not implement them.
- **No scraping, no CAPTCHA bypass, no login bypass, no hidden endpoints** are used anywhere.
- RouteFit ships no provider credentials and commits no shared passwords to the repo.

This is an engineering assessment, not legal advice. The operator must review terms
before any public distribution that names a third-party provider.
