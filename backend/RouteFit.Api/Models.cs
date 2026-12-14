namespace RouteFit.Api;

// Domain records. The backend stores users, devices, servers, and peer public keys.
// It never stores client WireGuard private keys.

public sealed record User(
    string Id,
    string Email,
    string PasswordHash,
    string PasswordSalt,
    DateTimeOffset CreatedUtc,
    string Plan,
    DateTimeOffset? PlanExpiresUtc);

public sealed record Device(
    string Id,
    string UserId,
    string Name,
    string WgPublicKey,
    DateTimeOffset CreatedUtc,
    DateTimeOffset LastSeenUtc,
    bool Revoked);

public sealed record Server(
    string Id,
    string Name,
    string Country,
    string City,
    string PublicEndpoint,
    int WgPort,
    string ServerPublicKey,
    bool Healthy,
    int ActivePeers,
    int Capacity,
    DateTimeOffset LastCheckUtc,
    bool SupportsIpv6);

public sealed record Peer(
    string DeviceId,
    string ServerId,
    string AssignedIp,
    string? AssignedIpv6,
    DateTimeOffset CreatedUtc);

public sealed record RefreshToken(
    string TokenHash,
    string UserId,
    string DeviceId,
    DateTimeOffset ExpiresUtc,
    DateTimeOffset? RevokedUtc);

public sealed record ServerUpdate(
    bool Healthy,
    int ActivePeers,
    bool SupportsIpv6,
    DateTimeOffset LastCheckUtc);
