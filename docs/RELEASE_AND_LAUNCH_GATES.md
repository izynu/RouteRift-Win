# Release and Launch Gates

## PASSED (evidence)
- [x] Windows app builds (Release) and 40 unit tests pass.
- [x] Backend builds; 12 backend tests pass; runtime register/login/provision verified.
- [x] Service/IPC/kill-switch/installer/uninstaller runtime-verified on Windows 11.
- [x] Release pipeline produces checksummed installer (v1.2.x live).
- [x] Repository + website skills present.
- [x] Website link integrity and no banned patterns (see website/LAUNCH_READINESS.md).

## OPEN (blockers for calling RouteFit a provider / launching)
- [ ] Real VPN gateway deployed and registered (needs authorized VPS).
- [ ] End-to-end tunnel + verified internet egress through that gateway.
- [ ] Custom domain supplied + DNS + HTTPS (needs owner).
- [ ] Privacy Policy + Terms approved with real operator identity (needs owner + legal).
- [ ] Favicon package + sitemap + manifest complete (website task).
- [ ] Code signing certificate for releases.
- [ ] Release owner + legal sign-off recorded.

Production launch is prohibited until the OPEN items are satisfied. Previews are labelled
previews. The app and site must not claim to be a working provider until the gateway gate
is green.
