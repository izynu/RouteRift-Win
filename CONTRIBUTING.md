# Contributing to RouteFit

Thanks for helping improve RouteFit.

## Development

- .NET 8 SDK. On Linux, build the Windows targets with
  `EnableWindowsTargeting=true` (already set in `Directory.Build.props`).
- `dotnet build RouteFit.sln` and `dotnet test RouteFit.sln` must pass before a
  pull request is merged.
- Keep the design rules: glass only on chrome (header, floating bar, modals);
  content surfaces are opaque. No emojis, no fake metrics, no invented features.

## Pull requests

- One focused change per PR.
- Describe what changed and why. If it changes user-visible behaviour, update the
  relevant file in `docs/` and `CHANGELOG.md`.
- Tests are expected for new logic. Tests that need a live Windows kernel belong
  in `tests/` and are marked so they can run on Windows CI.

## Security

Report vulnerabilities privately per [SECURITY.md](SECURITY.md), not in a public
issue.
