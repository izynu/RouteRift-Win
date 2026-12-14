using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RouteFit.Core;

/// <summary>
/// Client for the RouteFit control plane. Talks to the backend over HTTPS.
/// The private WireGuard key is generated locally; only the public key is sent.
/// </summary>
public sealed class BackendClient
{
    private readonly HttpClient _http;
    private string? _accessToken;

    public BackendClient(string baseUrl, HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    }

    public sealed record Session(string AccessToken, string RefreshToken, string DeviceId, int ExpiresIn);

    public sealed record ProvisionedConfig(
        string ServerId, string Endpoint, int Port, string ServerPublicKey,
        string AssignedIp, string Dns, string AllowedIps, int Mtu);

    public async Task RegisterAsync(string email, string password, CancellationToken ct = default)
    {
        var resp = await _http.PostAsJsonAsync("api/v1/auth/register", new { email, password }, ct);
        await EnsureOkAsync(resp, "registration", ct);
    }

    public async Task<Session> LoginAsync(string email, string password, string wgPublicKey, string deviceName, CancellationToken ct = default)
    {
        var resp = await _http.PostAsJsonAsync("api/v1/auth/login",
            new { email, password, devicePublicKey = wgPublicKey, deviceName }, ct);
        await EnsureOkAsync(resp, "login", ct);
        var s = await resp.Content.ReadFromJsonAsync<LoginDto>(Wire, ct) ?? throw new BackendException("empty login response");
        _accessToken = s.AccessToken;
        return new Session(s.AccessToken!, s.RefreshToken!, s.DeviceId!, s.ExpiresIn);
    }

    public async Task<ProvisionedConfig> ProvisionAsync(string? serverId = null, CancellationToken ct = default)
    {
        EnsureAuth();
        var req = new HttpRequestMessage(HttpMethod.Post, "api/v1/connections/provision")
        { Content = JsonContent.Create(new { serverId }) };
        req.Headers.Authorization = new("Bearer", _accessToken);
        var resp = await _http.SendAsync(req, ct);
        await EnsureOkAsync(resp, "provision", ct);
        var p = await resp.Content.ReadFromJsonAsync<ProvisionDto>(Wire, ct) ?? throw new BackendException("empty provision response");
        return new ProvisionedConfig(p.ServerId!, p.Endpoint!, p.Port, p.ServerPublicKey!, p.AssignedIp!, p.Dns!, p.AllowedIps!, p.Mtu);
    }

    public async Task<List<Dictionary<string, JsonElement>>> ListServersAsync(CancellationToken ct = default)
        => await _http.GetFromJsonAsync<List<Dictionary<string, JsonElement>>>("api/v1/servers", Wire, ct) ?? new();

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "api/v1/auth/logout");
        req.Headers.Add("X-Refresh-Token", refreshToken);
        try { await _http.SendAsync(req, ct); } catch { /* best effort */ }
        _accessToken = null;
    }

    /// <summary>Builds a WireGuard config from a provisioned config plus a locally-generated private key.</summary>
    public static string BuildWireGuardConfig(ProvisionedConfig p, string privateKeyBase64)
    {
        var ep = new VpnEndpoint(
            Id: p.ServerId, DisplayName: p.ServerId, Country: "", City: "",
            Host: p.Endpoint, Port: p.Port, Protocol: VpnProtocol.WireGuard,
            PublicKey: p.ServerPublicKey, AllowedIps: p.AllowedIps, Dns: p.Dns,
            Mtu: p.Mtu, Address: p.AssignedIp);
        return WireGuardKeys.RenderClientConfig(privateKeyBase64, ep, p.AssignedIp);
    }

    private void EnsureAuth()
    {
        if (string.IsNullOrEmpty(_accessToken)) throw new BackendException("not signed in");
    }

    private static async Task EnsureOkAsync(HttpResponseMessage resp, string op, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync(ct);
        throw new BackendException($"{op} failed ({(int)resp.StatusCode}): {Truncate(body)}");
    }

    private static string Truncate(string s) => s.Length > 200 ? s[..200] : s;

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private sealed class LoginDto
    {
        [JsonPropertyName("accessToken")] public string? AccessToken { get; set; }
        [JsonPropertyName("refreshToken")] public string? RefreshToken { get; set; }
        [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
        [JsonPropertyName("expiresIn")] public int ExpiresIn { get; set; }
    }

    private sealed class ProvisionDto
    {
        [JsonPropertyName("serverId")] public string? ServerId { get; set; }
        [JsonPropertyName("endpoint")] public string? Endpoint { get; set; }
        [JsonPropertyName("port")] public int Port { get; set; }
        [JsonPropertyName("serverPublicKey")] public string? ServerPublicKey { get; set; }
        [JsonPropertyName("assignedIp")] public string? AssignedIp { get; set; }
        [JsonPropertyName("dns")] public string? Dns { get; set; }
        [JsonPropertyName("allowedIps")] public string? AllowedIps { get; set; }
        [JsonPropertyName("mtu")] public int Mtu { get; set; }
    }
}

public sealed class BackendException : Exception
{
    public BackendException(string message) : base(message) { }
}
