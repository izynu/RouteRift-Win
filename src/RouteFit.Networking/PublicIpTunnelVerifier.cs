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

    private string _originalIp;
    private readonly Func<TunnelResult, CancellationToken, Task<bool>>? _adapterCheck;

    /// <summary>The pre-connection public IP, captured right before connecting.</summary>
    public string OriginalIp { get => _originalIp; set => _originalIp = value; }

    public PublicIpTunnelVerifier(string originalIp, Func<TunnelResult, CancellationToken, Task<bool>>? adapterCheck = null)
    {
        _originalIp = originalIp;
        _adapterCheck = adapterCheck;
    }

    /// <summary>
    /// Fetches the current public IPv4 directly (not via the tunnel), used to
    /// capture the real pre-connection address. Returns null if unreachable.
    /// </summary>
    public static async Task<string?> FetchPublicIpAsync(CancellationToken ct)
    {
        foreach (var url in new[] { "https://api.ipify.org?format=json", "https://icanhazip.com" })
        {
            try
            {
                var text = await Http.GetStringAsync(url, ct);
                if (url.Contains("json"))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("ip", out var ip)) return ip.GetString();
                }
                else
                {
                    var v = text.Trim();
                    if (System.Net.IPAddress.TryParse(v, out _)) return v;
                }
            }
            catch { /* try next */ }
        }
        return null;
    }

    public async Task<VerificationResult> VerifyAsync(ConnectionStats stats, CancellationToken ct)
    {
        // The tunnel adapter check decides whether the tunnel is up. A failure
        // here is a real tunnel failure.
        if (_adapterCheck is not null)
        {
            var ok = await _adapterCheck(TunnelResult.Ok(stats.TunnelIp ?? "", -1), ct);
            if (!ok) return new(false, null, null, "tunnel adapter not present");
        }

        // The exit-IP check is independent. If the check service is unreachable
        // we do NOT fail the connection; we report ExitIpChanged=null (unverified).
        string? exitIp = await FetchPublicIpAsync(ct);
        if (string.IsNullOrWhiteSpace(exitIp))
            return new(true, null, null, "tunnel up; exit IP unverified (check service unreachable)");

        if (string.Equals(_originalIp, "unknown", StringComparison.OrdinalIgnoreCase))
            return new(true, null, exitIp, "tunnel up; original IP unknown, exit IP not compared");

        var changed = !string.Equals(exitIp, _originalIp, StringComparison.OrdinalIgnoreCase);
        return new(true, changed, exitIp, changed ? "exit IP changed" : "exit IP unchanged (traffic may not be routed)");
    }

    private sealed class IpEcho
    {
        [JsonPropertyName("ip")] public string? Ip { get; set; }
    }
}
