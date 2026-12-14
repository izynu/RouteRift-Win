using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RouteFit.Core;

/// <summary>
/// Client for the RouteFit control plane (anonymous per-device provisioning).
/// The device generates its own WireGuard key locally and registers only the
/// PUBLIC key; the backend returns a one-time device secret and, on provision,
/// the gateway endpoint + server public key + tunnel IP. No private key is sent.
/// </summary>
public sealed class BackendClient
{
    private readonly HttpClient _http;
    private string? _deviceId;
    private string? _deviceSecret;

    public BackendClient(string baseUrl, HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    }

    public bool HasDevice => _deviceId is not null && _deviceSecret is not null;

    public sealed record DeviceRegistration(string DeviceId, string DeviceSecret);

    public sealed record ProvisionedConfig(
        string ServerId, string Endpoint, int Port, string ServerPublicKey,
        string AssignedIp, string Dns, string AllowedIps, int Mtu);

    /// <summary>Registers this device's public key. Returns null if a server indicates it already exists.</summary>
    public async Task<DeviceRegistration?> RegisterDeviceAsync(string wgPublicKey, CancellationToken ct = default)
    {
        var resp = await _http.PostAsJsonAsync("api/v1/devices", new { wgPublicKey }, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Conflict) return null;
        await EnsureOkAsync(resp, "device registration", ct);
        var d = await resp.Content.ReadFromJsonAsync<RegDto>(Wire, ct) ?? throw new BackendException("empty registration response");
        _deviceId = d.DeviceId; _deviceSecret = d.DeviceSecret;
        return new DeviceRegistration(d.DeviceId!, d.DeviceSecret!);
    }

    public void UseDevice(string deviceId, string deviceSecret)
    {
        _deviceId = deviceId; _deviceSecret = deviceSecret;
    }

    /// <summary>Number of healthy servers currently offered. Zero means provider infra is not deployed.</summary>
    public async Task<int> ServerCountAsync(CancellationToken ct = default)
    {
        var list = await _http.GetFromJsonAsync<List<JsonElement>>("api/v1/servers", Wire, ct);
        return list?.Count ?? 0;
    }

    public async Task<ProvisionedConfig> ProvisionAsync(string? serverId = null, CancellationToken ct = default)
    {
        if (!HasDevice) throw new BackendException("device not registered");
        var req = new HttpRequestMessage(HttpMethod.Post, "api/v1/connections/provision")
        { Content = JsonContent.Create(new { deviceId = _deviceId, serverId }) };
        req.Headers.TryAddWithoutValidation("Authorization", "Device " + _deviceSecret);
        var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            throw new ProviderNotDeployedException(await resp.Content.ReadAsStringAsync(ct));
        await EnsureOkAsync(resp, "provision", ct);
        var p = await resp.Content.ReadFromJsonAsync<ProvisionDto>(Wire, ct) ?? throw new BackendException("empty provision response");
        return new ProvisionedConfig(p.ServerId!, p.Endpoint!, p.Port, p.ServerPublicKey!, p.AssignedIp!, p.Dns!, p.AllowedIps!, p.Mtu);
    }

    /// <summary>Builds a WireGuard config from a provisioned config plus the locally-held private key.</summary>
    public static string BuildWireGuardConfig(ProvisionedConfig p, string privateKeyBase64)
    {
        var ep = new VpnEndpoint(
            Id: p.ServerId, DisplayName: p.ServerId, Country: "", City: "",
            Host: p.Endpoint, Port: p.Port, Protocol: VpnProtocol.WireGuard,
            PublicKey: p.ServerPublicKey, AllowedIps: p.AllowedIps, Dns: p.Dns,
            Mtu: p.Mtu, Address: p.AssignedIp);
        return WireGuardKeys.RenderClientConfig(privateKeyBase64, ep, p.AssignedIp);
    }

    private static async Task EnsureOkAsync(HttpResponseMessage resp, string op, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync(ct);
        throw new BackendException($"{op} failed ({(int)resp.StatusCode}): {(body.Length > 200 ? body[..200] : body)}");
    }

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private sealed class RegDto
    {
        [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
        [JsonPropertyName("deviceSecret")] public string? DeviceSecret { get; set; }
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

/// <summary>Raised when the control plane is reachable but no VPN server is deployed yet.</summary>
public sealed class ProviderNotDeployedException : Exception
{
    public ProviderNotDeployedException(string message) : base(message) { }
}
