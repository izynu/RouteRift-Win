# Provider Integration Guide (for adding an adapter)

Implement `RouteFit.Core.Providers.IVpnProvider`:

1. `Id`, `DisplayName`, `Operator`, `RequiresAccount`, `IsConfigured` — be honest about
   who runs the servers and whether an account is needed.
2. `GetProviderInfoAsync` — include a `LimitationNote` and the `SourceUrl`.
3. `GetEndpointsAsync`/`GetLocationsAsync` — return only real endpoints from an
   authorized source; never fabricate locations.
4. `GetConfigurationAsync` — return a valid WireGuard/OpenVPN config string.
5. `ValidateConfigurationAsync` — parse and validate before use.
6. Never store provider credentials in the exe; prefer locally generated keys.

Register it in `ProviderRegistry.CreateDefault()`. Wrap calls with
`ProviderRegistry.TryAsync` so failures are isolated. Do not scrape sites, bypass
logins, or automate flows a provider does not authorize.
