using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using RouteFit.Api;

// RouteFit control plane (anonymous per-device provisioning).
// No email, no password, no account. A device registers its PUBLIC WireGuard key
// and receives an opaque secret; it then provisions using that secret. The client
// private key never reaches this server. No raw IP is stored; rate limiting uses a
// short-lived keyed hash of the IP held only in memory.

var builder = WebApplication.CreateBuilder(args);

var dataDir = builder.Configuration["ROUTEFIT_DATA_DIR"] ?? Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDir);
var rateKey = builder.Configuration["ROUTEFIT_RATE_KEY"] ?? Environment.GetEnvironmentVariable("ROUTEFIT_RATE_KEY")
    ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

var db = new Db(Path.Combine(dataDir, "routefit.db"));
db.Migrate();
var store = new Store(db);

builder.Services.AddSingleton(db);
builder.Services.AddSingleton(store);

var app = builder.Build();

// ---- anonymous, keyed rate limiter (no raw IP retained) ----
var hits = new System.Collections.Concurrent.ConcurrentDictionary<string, (int Count, DateTimeOffset Window)>();
string KeyedIp(HttpContext ctx)
{
    var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rateKey + "|" + ip)))[..24];
}
bool Limited(HttpContext ctx, int max = 30, int seconds = 60)
{
    var key = KeyedIp(ctx);
    var now = DateTimeOffset.UtcNow;
    var e = hits.AddOrUpdate(key, (1, now), (_, old) =>
        (now - old.Window).TotalSeconds > seconds ? (1, now) : (old.Count + 1, old.Window));
    return e.Count > max;
}

static bool ValidKey(string? s)
{
    if (string.IsNullOrWhiteSpace(s)) return false;
    try { return Convert.FromBase64String(s).Length == 32; } catch { return false; }
}

static string NewSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
static string HashSecret(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

// Constant-time compare for secrets.
static bool SecretMatches(string provided, string storedHash)
{
    var a = Encoding.UTF8.GetBytes(HashSecret(provided));
    var b = Encoding.UTF8.GetBytes(storedHash);
    return CryptographicOperations.FixedTimeEquals(a, b);
}

string? DeviceSecret(HttpContext ctx)
{
    var h = ctx.Request.Headers["Authorization"].ToString();
    return h.StartsWith("Device ", StringComparison.OrdinalIgnoreCase) ? h[7..].Trim() : null;
}

// ---------------- device registration (anonymous) ----------------
app.MapPost("/api/v1/devices", ([FromBody] RegisterDeviceReq req, HttpContext ctx) =>
{
    if (Limited(ctx)) return Results.StatusCode(429);
    if (!ValidKey(req.WgPublicKey)) return Results.BadRequest(new { error = "wgPublicKey must be base64 32 bytes" });
    var existing = store.FindDeviceByPubKey(req.WgPublicKey!);
    if (existing is not null && !existing.Revoked)
        return Results.Conflict(new { error = "device already registered", deviceId = existing.Id });
    var secret = NewSecret();
    var device = new Device(Guid.NewGuid().ToString("N"), req.WgPublicKey!, HashSecret(secret),
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false);
    store.CreateDevice(device);
    // The secret is returned once and stored only as a hash.
    return Results.Ok(new { deviceId = device.Id, deviceSecret = secret });
});

app.MapDelete("/api/v1/devices/{id}", (string id, HttpContext ctx) =>
{
    var secret = DeviceSecret(ctx);
    var dev = store.FindDeviceById(id);
    if (dev is null || secret is null || !SecretMatches(secret, dev.SecretHash)) return Results.NotFound();
    store.RevokeDevice(id);
    return Results.Ok(new { ok = true });
});

// ---------------- servers / locations ----------------
app.MapGet("/api/v1/servers", () => Results.Ok(store.ListServers(healthyOnly: true).Select(PublicServer)));

app.MapGet("/api/v1/locations", () =>
{
    var locs = store.ListServers(healthyOnly: true)
        .GroupBy(s => (s.Country, s.City))
        .Select(g => new { country = g.Key.Country, city = g.Key.City, servers = g.Count(), freeCapacity = g.Max(s => s.Capacity - s.ActivePeers) });
    return Results.Ok(locs);
});

app.MapGet("/api/v1/servers/{id}/health", (string id) =>
{
    var s = store.FindServer(id);
    return s is null ? Results.NotFound() : Results.Ok(new { s.Healthy, s.ActivePeers, s.Capacity, s.LastCheckUtc });
});

static object PublicServer(Server s) => new
{
    s.Id, s.Country, s.City, s.Name, s.PublicEndpoint, s.WgPort, s.ServerPublicKey,
    s.Healthy, s.ActivePeers, s.Capacity, s.SupportsIpv6, s.LastCheckUtc,
};

// ---------------- provisioning ----------------
app.MapPost("/api/v1/connections/provision", ([FromBody] ProvisionReq req, HttpContext ctx) =>
{
    if (Limited(ctx, max: 60)) return Results.StatusCode(429);
    var secret = DeviceSecret(ctx);
    if (secret is null) return Results.Unauthorized();
    // Identify the device by secret across ids is not possible; the client also
    // sends its deviceId so we can verify the secret against that record.
    if (string.IsNullOrWhiteSpace(req.DeviceId)) return Results.BadRequest(new { error = "deviceId required" });
    var dev = store.FindDeviceById(req.DeviceId!);
    if (dev is null || dev.Revoked || !SecretMatches(secret, dev.SecretHash))
        return Results.Json(new { error = "unknown or revoked device" }, statusCode: 403);

    var server = req.ServerId is { } sid ? store.FindServer(sid) : store.ListServers(healthyOnly: true).FirstOrDefault();
    if (server is null) return Results.Problem("no VPN server is currently available", statusCode: 503);
    if (!server.Healthy) return Results.Problem("selected server is unhealthy", statusCode: 503);
    if (server.ActivePeers >= server.Capacity) return Results.Problem("server at capacity", statusCode: 503);

    var peer = store.AllocatePeer(dev.Id, server.Id);
    store.TouchDevice(dev.Id);
    return Results.Ok(new
    {
        serverId = server.Id,
        endpoint = server.PublicEndpoint,
        port = server.WgPort,
        serverPublicKey = server.ServerPublicKey,
        assignedIp = peer.AssignedIp + "/32",
        dns = "10.66.0.1",
        allowedIps = "0.0.0.0/0, ::/0",
        mtu = 1420,
    });
});

app.MapPost("/api/v1/connections/disconnect", ([FromBody] ProvisionReq req, HttpContext ctx) =>
{
    var secret = DeviceSecret(ctx);
    if (secret is null || string.IsNullOrWhiteSpace(req.DeviceId)) return Results.Unauthorized();
    var dev = store.FindDeviceById(req.DeviceId!);
    if (dev is null || !SecretMatches(secret, dev.SecretHash)) return Results.Unauthorized();
    if (req.ServerId is { } sid) store.RemovePeer(dev.Id, sid);
    return Results.Ok(new { ok = true });
});

// ---------------- gateway admin ----------------
app.MapPost("/api/v1/gateways/register", ([FromBody] Server req, HttpContext ctx, IConfiguration cfg) =>
{
    var adminKey = cfg["ROUTEFIT_ADMIN_KEY"] ?? Environment.GetEnvironmentVariable("ROUTEFIT_ADMIN_KEY");
    if (string.IsNullOrEmpty(adminKey) || ctx.Request.Headers["X-Gateway-Key"].ToString() != adminKey)
        return Results.Json(new { error = "forbidden" }, statusCode: 403);
    if (!ValidKey(req.ServerPublicKey)) return Results.BadRequest(new { error = "invalid serverPublicKey" });
    store.UpsertServer(req with { LastCheckUtc = DateTimeOffset.UtcNow });
    return Results.Ok(new { ok = true });
});

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok", servers = store.ListServers(true).Count, utc = DateTimeOffset.UtcNow }));

app.Run();

public record RegisterDeviceReq(string? WgPublicKey);
public record ProvisionReq(string? DeviceId, string? ServerId);
