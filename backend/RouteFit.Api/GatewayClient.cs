using System.Net.Http.Json;
using System.Text.Json;

namespace RouteFit.Api;

/// <summary>
/// Talks to a gateway's authenticated agent to install/remove WireGuard peers.
/// The backend never holds the gateway private key; it holds the agent key.
/// </summary>
public sealed class GatewayClient
{
    private readonly HttpClient _http;
    public GatewayClient(HttpClient? http = null)
        => _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

    public sealed record AgentResult(bool Ok, string Detail);

    public async Task<AgentResult> InstallPeerAsync(string agentUrl, string agentKey, string publicKey, string ip, CancellationToken ct)
        => await CallAsync(HttpMethod.Post, agentUrl, "/peers", agentKey, new { publicKey, ip }, ct);

    public async Task<AgentResult> RemovePeerAsync(string agentUrl, string agentKey, string publicKey, CancellationToken ct)
        => await CallAsync(HttpMethod.Post, agentUrl, "/peers/remove", agentKey, new { publicKey }, ct);

    public async Task<AgentResult> HealthAsync(string agentUrl, string agentKey, CancellationToken ct)
        => await CallAsync(HttpMethod.Get, agentUrl, "/health", agentKey, null, ct);

    private async Task<AgentResult> CallAsync(HttpMethod method, string agentUrl, string path, string key, object? body, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(method, agentUrl.TrimEnd('/') + path);
            req.Headers.TryAddWithoutValidation("X-Gateway-Key", key);
            if (body is not null) req.Content = JsonContent.Create(body);
            using var resp = await _http.SendAsync(req, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            return new AgentResult(resp.IsSuccessStatusCode, text.Length > 300 ? text[..300] : text);
        }
        catch (Exception ex)
        {
            return new AgentResult(false, $"{method} {path} failed: {ex.GetType().Name}");
        }
    }
}
