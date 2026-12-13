using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using RouteFit.Core;

namespace RouteFit.App.Services;

/// <summary>Client side of the service IPC. Used by the GUI.</summary>
public sealed class ServiceClient
{
    private readonly string _pipeName;
    private readonly TimeSpan _connectTimeout;

    public ServiceClient(string? pipeName = null, TimeSpan? connectTimeout = null)
    {
        _pipeName = pipeName ?? IpcProtocol.PipeName;
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
    }

    public async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
            return IpcResponse.Error("RouteFit service runs only on Windows");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_connectTimeout);
        try
        {
            using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(cts.Token);
            await WriteAsync(pipe, request, ct);
            var response = await ReadAsync(pipe, ct);
            return response ?? IpcResponse.Error("no response from service");
        }
        catch (OperationCanceledException)
        {
            return IpcResponse.Error("service not reachable (is RouteFitService installed and running?)");
        }
        catch (Exception ex)
        {
            return IpcResponse.Error($"IPC error: {ex.Message}");
        }
    }

    public Task<IpcResponse> StatusAsync(CancellationToken ct = default) => SendAsync(new(IpcCommands.Status), ct);
    public Task<IpcResponse> ConnectAsync(CancellationToken ct = default) => SendAsync(new(IpcCommands.Connect), ct);
    public Task<IpcResponse> DisconnectAsync(CancellationToken ct = default) => SendAsync(new(IpcCommands.Disconnect), ct);

    private static async Task WriteAsync(Stream s, IpcRequest req, CancellationToken ct)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(req, IpcResponse.Wire);
        await s.WriteAsync(BitConverter.GetBytes(payload.Length), ct);
        await s.WriteAsync(payload, ct);
        await s.FlushAsync(ct);
    }

    private static async Task<IpcResponse?> ReadAsync(Stream s, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        if (!await ReadExact(s, lenBuf, ct)) return null;
        var len = BitConverter.ToInt32(lenBuf, 0);
        if (len <= 0 || len > IpcProtocol.MaxMessageBytes) return null;
        var payload = new byte[len];
        if (!await ReadExact(s, payload, ct)) return null;
        return JsonSerializer.Deserialize<IpcResponse>(payload, IpcResponse.Wire);
    }

    private static async Task<bool> ReadExact(Stream s, byte[] buf, CancellationToken ct)
    {
        var off = 0;
        while (off < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(off), ct);
            if (n == 0) return false;
            off += n;
        }
        return true;
    }
}
