using System.Text.Json;
using System.Text.Json.Serialization;

namespace RouteFit.Core;

/// <summary>Commands the GUI/CLI send to the privileged service over its pipe.</summary>
public static class IpcCommands
{
    public const string Status = "status";
    public const string Connect = "connect";
    public const string Disconnect = "disconnect";
    public const string Locations = "locations";
    public const string Diagnostics = "diagnostics";
    public const string SetKillSwitch = "set-killswitch";
    public const string SetEndpoint = "set-endpoint";
    public const string ImportConfig = "import-config";
    public const string DeleteEndpoint = "delete-endpoint";
    public const string Shutdown = "shutdown";
}

/// <summary>A single IPC request. Extra fields are carried in <see cref="Args"/>.</summary>
public sealed record IpcRequest(
    [property: JsonPropertyName("command")] string Command,
    [property: JsonPropertyName("args")] Dictionary<string, string>? Args = null);

/// <summary>A single IPC response. Never contains private keys or secrets.</summary>
public sealed record IpcResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("state")] string? State = null,
    [property: JsonPropertyName("exitIp")] string? ExitIp = null,
    [property: JsonPropertyName("data")] JsonElement? Data = null)
{
    public static IpcResponse Success(string message, string? state = null, string? exitIp = null, object? data = null)
        => new(true, message, state, exitIp, data is null ? null : JsonSerializer.SerializeToElement(data, JsonStore.Options));

    public static IpcResponse Error(string message) => new(false, message);

    public static readonly JsonSerializerOptions Wire = new(JsonStore.Options)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}

public static class IpcProtocol
{
    public const string PipeName = "RouteFitService";
    public const int MaxMessageBytes = 1 << 20; // 1 MiB cap guards against a runaway peer
}
