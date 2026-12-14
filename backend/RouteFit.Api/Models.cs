namespace RouteFit.Api;

// Anonymous device-centric model. No email, password, or user account is stored.
// A device proves itself with an opaque secret (returned once at registration,
// stored only as a hash here). The WireGuard private key never reaches the backend.

public sealed record Device(
    string Id,
    string WgPublicKey,
    string SecretHash,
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
    bool SupportsIpv6,
    string? AgentUrl = null,
    string? AgentKey = null,
    DateTimeOffset? LastHeartbeatUtc = null,
    bool Maintenance = false);

public sealed record Peer(
    string DeviceId,
    string ServerId,
    string AssignedIp,
    string? AssignedIpv6,
    DateTimeOffset CreatedUtc,
    bool Installed = false,
    bool RevocationPending = false);
