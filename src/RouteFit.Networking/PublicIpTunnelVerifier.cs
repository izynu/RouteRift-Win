using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using RouteFit.Core;

namespace RouteFit.Networking;

/// <summary>
/// Independently verifies a tunnel after it reports connected. A tunnel is only
/// "up" when the adapter exists AND a request sent through it returns a
/// different exit IP than the pre-connection address. This is the same honesty
/// rule RouteRift applies to Tor rotations: no CONNECTED without proof.
/// </summary>
public sealed class PublicIpTunnelVerifier : ITunnelVerifier
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly string _originalIp;
    private readonly Func<TunnelResult, CancellationToken, Task<bool>>? _adapterCheck;

    public PublicIpTunnelVerifier(string originalIp, Func<TunnelResult, CancellationToken, Task<bool>>? adapterCheck = null)
    {
        _originalIp = originalIp;
        _adapterCheck = adapterCheck;
    }

    public async Task<VerificationResult> VerifyAsync(ConnectionStats stats, CancellationToken ct)
    {
        if (_adapterCheck is not null)
        {
            var ok = await _adapterCheck(TunnelResult.Ok(stats.TunnelIp ?? "", -1), ct);
            if (!ok) return new(false, false, null, "tunnel adapter not present");
        }

        string? exitIp = null;
        try
        {
            var resp = await Http.GetFromJsonAsync<IpEcho>("https://api.ipify.org?format=json", ct);
            exitIp = resp?.Ip;
        }
        catch (Exception ex)
        {
            return new(false, false, null, $"could not determine exit IP: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(exitIp))
            return new(false, false, null, "exit IP lookup returned nothing");

        var changed = !string.Equals(exitIp, _originalIp, StringComparison.OrdinalIgnoreCase);
        return new(true, changed, exitIp, changed ? "exit IP changed" : "exit IP unchanged (tunnel may not be carrying traffic)");
    }

    private sealed class IpEcho
    {
        [JsonPropertyName("ip")] public string? Ip { get; set; }
    }
}
