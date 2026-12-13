using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using RouteFit.Core;

namespace RouteFit.Cli;

/// <summary>How an IPC round-trip ended.</summary>
public enum IpcOutcome
{
    /// <summary>The service answered (the response itself may still carry <see cref="IpcResponse.Ok"/> = false).</summary>
    Completed,
    /// <summary>The service could not be reached at all (not running, or the platform has no service).</summary>
    ServiceUnreachable,
    /// <summary>The pipe connected but the exchange was malformed or failed mid-flight.</summary>
    ProtocolError,
}

/// <summary>The result of one request/response exchange with the service.</summary>
public sealed record IpcResult(IpcOutcome Outcome, IpcResponse? Response, string? Error);

/// <summary>
/// Minimal named-pipe client for the RouteFit service.
///
/// Framing: a 4-byte little-endian length followed by that many bytes of UTF-8
/// JSON, in both directions. Reads are capped at <see cref="IpcProtocol.MaxMessageBytes"/>
/// so a misbehaving peer cannot make the CLI allocate unbounded memory.
/// </summary>
public sealed class IpcClient
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Full pipe path, used in diagnostics messages.</summary>
    public static string PipePath => @"\\.\pipe\" + IpcProtocol.PipeName;

    /// <summary>Sends one request and reads one response. Never throws for an unreachable service.</summary>
    public async Task<IpcResult> SendAsync(IpcRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!OperatingSystem.IsWindows())
        {
            return Unreachable(
                $"the RouteFit service is not available on this platform ({RuntimeInformation.OSDescription}). " +
                $"The service and its named pipe ({PipePath}) run on Windows only.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(IoTimeout);
        var token = timeout.Token;

        using var pipe = new NamedPipeClientStream(
            ".", IpcProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

        try
        {
            await pipe.ConnectAsync((int)ConnectTimeout.TotalMilliseconds, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            return Unreachable(
                $"could not connect to the RouteFit service at {PipePath}: {Describe(ex)}. " +
                "Is the RouteFitService running?");
        }

        try
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(request, IpcResponse.Wire);
            if (payload.Length > IpcProtocol.MaxMessageBytes)
            {
                return Protocol(
                    $"the request is {payload.Length} bytes, over the {IpcProtocol.MaxMessageBytes}-byte limit.");
            }

            var header = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
            await pipe.WriteAsync(header, token).ConfigureAwait(false);
            await pipe.WriteAsync(payload, token).ConfigureAwait(false);
            await pipe.FlushAsync(token).ConfigureAwait(false);

            await pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length is <= 0 or > IpcProtocol.MaxMessageBytes)
            {
                return Protocol(
                    $"the service sent an invalid message length ({length}); the limit is {IpcProtocol.MaxMessageBytes} bytes.");
            }

            var body = new byte[length];
            await pipe.ReadExactlyAsync(body, token).ConfigureAwait(false);

            IpcResponse? response;
            try
            {
                response = JsonSerializer.Deserialize<IpcResponse>(body, IpcResponse.Wire);
            }
            catch (JsonException ex)
            {
                return Protocol($"could not parse the service response: {ex.Message}");
            }

            return response is null
                ? Protocol("the service returned an empty response.")
                : new IpcResult(IpcOutcome.Completed, response, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Protocol($"the service did not respond within {IoTimeout.TotalSeconds:0} seconds.");
        }
        catch (EndOfStreamException)
        {
            return Protocol("the service closed the connection before sending a complete response.");
        }
        catch (IOException ex)
        {
            return Protocol($"IPC with the service failed: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return Protocol($"access to the RouteFit service pipe was denied: {ex.Message}");
        }
    }

    private static IpcResult Unreachable(string message) =>
        new(IpcOutcome.ServiceUnreachable, null, message);

    private static IpcResult Protocol(string message) =>
        new(IpcOutcome.ProtocolError, null, message);

    private static string Describe(Exception ex) =>
        ex is TimeoutException or OperationCanceledException
            ? $"no response within {ConnectTimeout.TotalSeconds:0} seconds"
            : ex.Message;
}
