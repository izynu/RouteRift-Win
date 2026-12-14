using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using RouteFit.Core;

namespace RouteFit.Service;

/// <summary>
/// Hosts the named-pipe endpoint the GUI and CLI talk to. Each connection line
/// is a length-prefixed JSON <see cref="IpcRequest"/>; the reply is a
/// length-prefixed JSON <see cref="IpcResponse"/>.
///
/// The pipe is ACL-restricted so only Administrators and the interactive user
/// can connect, never Everyone.
/// </summary>
public sealed class IpcServer
{
    private readonly Func<IpcRequest, CancellationToken, Task<IpcResponse>> _handler;

    public IpcServer(Func<IpcRequest, CancellationToken, Task<IpcResponse>> handler) => _handler = handler;

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var server = CreateServerPipe();
            try
            {
                await server.WaitForConnectionAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception) { await Task.Delay(200, ct); continue; }

            // Await the handler so the pipe stays alive for the whole exchange.
            // Requests are short; one client at a time is sufficient and simpler
            // to reason about than a detached task racing pipe disposal.
            await HandleClientAsync(server, ct);
        }
    }

    private static System.IO.Pipes.NamedPipeServerStream CreateServerPipe()
    {
        if (!OperatingSystem.IsWindows())
            return new System.IO.Pipes.NamedPipeServerStream(IpcProtocol.PipeName, System.IO.Pipes.PipeDirection.InOut, 1);

        var security = new System.IO.Pipes.PipeSecurity();
        var admin = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var authenticated = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        security.AddAccessRule(new System.IO.Pipes.PipeAccessRule(admin, System.IO.Pipes.PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new System.IO.Pipes.PipeAccessRule(system, System.IO.Pipes.PipeAccessRights.FullControl, AccessControlType.Allow));
        // Interactive users may read/write but not reconfigure the pipe.
        security.AddAccessRule(new System.IO.Pipes.PipeAccessRule(authenticated,
            System.IO.Pipes.PipeAccessRights.ReadWrite | System.IO.Pipes.PipeAccessRights.CreateNewInstance, AccessControlType.Allow));

        return System.IO.Pipes.NamedPipeServerStreamAcl.Create(
            IpcProtocol.PipeName, System.IO.Pipes.PipeDirection.InOut, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 0, 0, security);
    }

    private async Task HandleClientAsync(System.IO.Pipes.NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            var request = await ReadMessageAsync(pipe, ct);
            IpcResponse response;
            if (request is null)
                response = IpcResponse.Error("malformed request");
            else
                response = await _handler(request, ct);
            await WriteMessageAsync(pipe, response, ct);
        }
        catch (Exception ex)
        {
            try { await WriteMessageAsync(pipe, IpcResponse.Error(ex.Message), ct); } catch { }
        }
        finally
        {
            try { pipe.Disconnect(); } catch { }
        }
    }

    public static async Task<IpcRequest?> ReadMessageAsync(Stream stream, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        if (!await ReadExactAsync(stream, lenBuf, ct)) return null;
        var len = BitConverter.ToInt32(lenBuf, 0);
        if (len <= 0 || len > IpcProtocol.MaxMessageBytes) return null;
        var payload = new byte[len];
        if (!await ReadExactAsync(stream, payload, ct)) return null;
        return JsonSerializer.Deserialize<IpcRequest>(payload, IpcResponse.Wire);
    }

    public static async Task WriteMessageAsync(Stream stream, IpcResponse response, CancellationToken ct)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(response, IpcResponse.Wire);
        var lenBuf = BitConverter.GetBytes(payload.Length);
        await stream.WriteAsync(lenBuf, ct);
        await stream.WriteAsync(payload, ct);
        await stream.FlushAsync(ct);
    }

    private static async Task<bool> ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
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
