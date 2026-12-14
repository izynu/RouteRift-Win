using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using RouteFit.Api;

var builder = WebApplication.CreateBuilder(args);

var dataDir = builder.Configuration["ROUTEFIT_DATA_DIR"]
    ?? Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDir);
var signingKey = builder.Configuration["ROUTEFIT_JWT_KEY"]
    ?? Environment.GetEnvironmentVariable("ROUTEFIT_JWT_KEY")
    ?? "dev-only-insecure-signing-key-change-me-0123456789";
if (builder.Environment.IsProduction() && signingKey.StartsWith("dev-only"))
    throw new InvalidOperationException("ROUTEFIT_JWT_KEY must be set in production");

var db = new Db(Path.Combine(dataDir, "routefit.db"));
db.Migrate();
var store = new Store(db);
var tokens = new Tokens(signingKey);

builder.Services.AddSingleton(db);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton(tokens);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = tokens.ValidationParameters;
        o.MapInboundClaims = false;
    });
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

// Lightweight in-memory rate limiter for auth endpoints (per IP).
var authHits = new System.Collections.Concurrent.ConcurrentDictionary<string, (int Count, DateTimeOffset Window)>();
bool AuthRateLimited(HttpContext ctx, int max = 20, int seconds = 60)
{
    var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    var now = DateTimeOffset.UtcNow;
    var e = authHits.AddOrUpdate(ip, (1, now), (_, old) =>
        (now - old.Window).TotalSeconds > seconds ? (1, now) : (old.Count + 1, old.Window));
    return e.Count > max;
}

static string? UserId(ClaimsPrincipal p) => p.FindFirst("sub")?.Value ?? p.FindFirst(ClaimTypes.NameIdentifier)?.Value;
static string? DeviceId(ClaimsPrincipal p) => p.FindFirst("device")?.Value;

static bool IsValidBase64Key(string? s)
{
    if (string.IsNullOrWhiteSpace(s)) return false;
    try { return Convert.FromBase64String(s).Length == 32; } catch { return false; }
}

const int MaxDevices = 5;

// ---------------- auth ----------------
app.MapPost("/api/v1/auth/register", ([FromBody] RegisterReq req, HttpContext ctx) =>
{
    if (AuthRateLimited(ctx)) return Results.StatusCode(429);
    if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@')) return Results.BadRequest(new { error = "invalid email" });
    if (store.FindUserByEmail(req.Email) is not null) return Results.Conflict(new { error = "email already registered" });
    try
    {
        var (hash, salt) = Passwords.Hash(req.Password);
        var user = new User(Guid.NewGuid().ToString("N"), req.Email, hash, salt, DateTimeOffset.UtcNow, "free", null);
        store.CreateUser(user);
        return Results.Ok(new { id = user.Id, email = user.Email, plan = user.Plan });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapPost("/api/v1/auth/login", ([FromBody] LoginReq req, HttpContext ctx) =>
{
    if (AuthRateLimited(ctx)) return Results.StatusCode(429);
    var user = store.FindUserByEmail(req.Email ?? "");
    if (user is null || !Passwords.Verify(req.Password ?? "", user.PasswordHash, user.PasswordSalt))
        return Results.Json(new { error = "invalid credentials" }, statusCode: 401);
    if (!IsValidBase64Key(req.DevicePublicKey)) return Results.BadRequest(new { error = "devicePublicKey must be a base64 32-byte WireGuard key" });
    var device = new Device(Guid.NewGuid().ToString("N"), user.Id, req.DeviceName ?? "Windows device", req.DevicePublicKey!, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false);
    var existing = store.ListDevices(user.Id).FirstOrDefault(d => !d.Revoked && d.WgPublicKey == req.DevicePublicKey);
    if (existing is not null) device = existing;
    else
    {
        if (store.CountActiveDevices(user.Id) >= MaxDevices) return Results.Conflict(new { error = $"device limit reached ({MaxDevices})" });
        store.CreateDevice(device);
    }
    var (raw, hash) = tokens.CreateRefreshToken();
    store.SaveRefresh(new RefreshToken(hash, user.Id, device.Id, DateTimeOffset.UtcNow + tokens.RefreshLifetime, null));
    return Results.Ok(new
    {
        accessToken = tokens.CreateAccessToken(user.Id, device.Id),
        refreshToken = raw,
        deviceId = device.Id,
        expiresIn = (int)tokens.AccessLifetime.TotalSeconds,
    });
});

app.MapPost("/api/v1/auth/refresh", ([FromBody] RefreshReq req) =>
{
    if (string.IsNullOrWhiteSpace(req.RefreshToken)) return Results.BadRequest(new { error = "missing refreshToken" });
    var hash = Tokens.HashRefresh(req.RefreshToken);
    var rt = store.FindRefresh(hash);
    if (rt is null || rt.RevokedUtc is not null || rt.ExpiresUtc < DateTimeOffset.UtcNow)
        return Results.Json(new { error = "invalid refresh token" }, statusCode: 401);
    store.RevokeRefresh(hash);
    var (raw, newHash) = tokens.CreateRefreshToken();
    store.SaveRefresh(new RefreshToken(newHash, rt.UserId, rt.DeviceId, DateTimeOffset.UtcNow + tokens.RefreshLifetime, null));
    return Results.Ok(new { accessToken = tokens.CreateAccessToken(rt.UserId, rt.DeviceId), refreshToken = raw, expiresIn = (int)tokens.AccessLifetime.TotalSeconds });
});

app.MapPost("/api/v1/auth/logout", (HttpContext ctx) =>
{
    var raw = ctx.Request.Headers["X-Refresh-Token"].ToString();
    if (!string.IsNullOrWhiteSpace(raw)) store.RevokeRefresh(Tokens.HashRefresh(raw));
    return Results.Ok(new { ok = true });
});

// ---------------- account ----------------
app.MapGet("/api/v1/account", (ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    var u = store.FindUser(uid); if (u is null) return Results.Unauthorized();
    return Results.Ok(new { id = u.Id, email = u.Email, plan = u.Plan, planExpires = u.PlanExpiresUtc, deviceCount = store.CountActiveDevices(uid), deviceLimit = MaxDevices });
}).RequireAuthorization();

app.MapGet("/api/v1/subscription", (ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    var u = store.FindUser(uid); if (u is null) return Results.Unauthorized();
    return Results.Ok(new { plan = u.Plan, expires = u.PlanExpiresUtc, billingEnabled = false });
}).RequireAuthorization();

app.MapGet("/api/v1/plans", () => Results.Ok(new[]
{
    new { id = "free", name = "Free", devices = MaxDevices, price = 0, currency = "USD", billing = "disabled-in-pilot" }
}));

// ---------------- devices ----------------
app.MapGet("/api/v1/devices", (ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    return Results.Ok(store.ListDevices(uid).Where(d => !d.Revoked).Select(d => new { d.Id, d.Name, d.CreatedUtc, d.LastSeenUtc }));
}).RequireAuthorization();

app.MapDelete("/api/v1/devices/{id}", (string id, ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    if (store.FindDevice(id, uid) is null) return Results.NotFound();
    store.RevokeDevice(id, uid);
    return Results.Ok(new { ok = true });
}).RequireAuthorization();

// ---------------- servers / locations ----------------
app.MapGet("/api/v1/servers", () =>
    Results.Ok(store.ListServers(healthyOnly: true).Select(PublicServer)));

app.MapGet("/api/v1/locations", () =>
{
    var locs = store.ListServers(healthyOnly: true)
        .GroupBy(s => (s.Country, s.City))
        .Select(g => new { country = g.Key.Country, city = g.Key.City, servers = g.Count(), minCapacityFree = g.Max(s => s.Capacity - s.ActivePeers) });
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
app.MapPost("/api/v1/connections/provision", ([FromBody] ProvisionReq req, ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    var devId = DeviceId(p); if (devId is null) return Results.Unauthorized();
    var device = store.FindDevice(devId, uid);
    if (device is null || device.Revoked) return Results.Json(new { error = "device revoked or unknown" }, statusCode: 403);
    var server = req.ServerId is { } sid ? store.FindServer(sid) : store.ListServers(healthyOnly: true).FirstOrDefault();
    if (server is null) return Results.Problem("no healthy server available", statusCode: 503);
    if (!server.Healthy) return Results.Problem("selected server is unhealthy", statusCode: 503);
    if (server.ActivePeers >= server.Capacity) return Results.Problem("server at capacity", statusCode: 503);

    var peer = store.AllocatePeer(devId, server.Id);
    store.TouchDevice(devId);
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
}).RequireAuthorization();

app.MapPost("/api/v1/connections/disconnect", ([FromBody] ProvisionReq req, ClaimsPrincipal p) =>
{
    var uid = UserId(p); if (uid is null) return Results.Unauthorized();
    var devId = DeviceId(p); if (devId is null) return Results.Unauthorized();
    if (req.ServerId is { } sid) store.RemovePeer(devId, sid);
    return Results.Ok(new { ok = true });
}).RequireAuthorization();

// ---------------- gateway admin ----------------
app.MapPost("/api/v1/gateways/register", ([FromBody] Server req, HttpContext ctx, IConfiguration cfg) =>
{
    var adminKey = cfg["ROUTEFIT_ADMIN_KEY"] ?? Environment.GetEnvironmentVariable("ROUTEFIT_ADMIN_KEY");
    if (string.IsNullOrEmpty(adminKey) || ctx.Request.Headers["X-Gateway-Key"].ToString() != adminKey)
        return Results.Json(new { error = "forbidden" }, statusCode: 403);
    if (!IsValidBase64Key(req.ServerPublicKey)) return Results.BadRequest(new { error = "invalid serverPublicKey" });
    store.UpsertServer(req with { LastCheckUtc = DateTimeOffset.UtcNow });
    return Results.Ok(new { ok = true });
});

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok", utc = DateTimeOffset.UtcNow }));

app.Run();

// ---------------- request DTOs ----------------
public record RegisterReq(string Email, string Password);
public record LoginReq(string? Email, string? Password, string? DevicePublicKey, string? DeviceName);
public record RefreshReq(string? RefreshToken);
public record ProvisionReq(string? ServerId);
