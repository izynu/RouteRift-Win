using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using System.Text.Json;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Discovers the real physical path to a given remote host and the tunnel
/// interface, using the Windows IP Helper via PowerShell (Find-NetRoute,
/// Get-NetAdapter). Replaces the previous placeholder interface index 0.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsNetworkDiscovery
{
    public sealed record PhysicalPath(int InterfaceIndex, string NextHop, string SourceAddress);

    /// <summary>
    /// Returns the interface index, next hop and source address Windows would use
    /// to reach <paramref name="remoteHost"/>. Throws if it cannot be determined,
    /// so a plan is never built on placeholders.
    /// </summary>
    public async Task<PhysicalPath> ResolvePathAsync(string remoteHost, CancellationToken ct)
    {
        if (!IPAddress.TryParse(remoteHost, out var ip))
        {
            var addrs = await Dns.GetHostAddressesAsync(remoteHost, ct);
            ip = addrs.FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                 ?? throw new InvalidOperationException($"no IPv4 address for {remoteHost}");
        }

        var script =
            "$r = Find-NetRoute -RemoteIPAddress '" + ip + "' -ErrorAction Stop | " +
            "Where-Object { $_.InterfaceIndex -and $_.IPAddress } | Select-Object -First 1; " +
            "if (-not $r) { throw 'no route' }; " +
            "$r | ConvertTo-Json -Compress";

        var (code, output) = await RunAsync("powershell", "-NoProfile -Command \"" + script.Replace("\"", "`\"") + "\"", ct);
        if (code != 0)
            throw new InvalidOperationException($"Find-NetRoute failed: {output.Trim()}");

        using var doc = JsonDocument.Parse(ExtractJson(output));
        var root = doc.RootElement;
        var idx = root.GetProperty("InterfaceIndex").GetInt32();
        var nextHop = root.TryGetProperty("NextHop", out var nh) ? nh.GetString() ?? "" : "";
        var src = root.TryGetProperty("IPAddress", out var sa) ? sa.GetString() ?? "" : "";
        return new PhysicalPath(idx, nextHop, src);
    }

    /// <summary>Resolves an interface alias (e.g. "RouteFit") to its index, or null.</summary>
    public async Task<int?> GetInterfaceIndexAsync(string alias, CancellationToken ct)
    {
        var (code, output) = await RunAsync("powershell",
            $"-NoProfile -Command \"(Get-NetAdapter -Name '{alias}' -ErrorAction SilentlyContinue).ifIndex\"", ct);
        return code == 0 && int.TryParse(output.Trim(), out var i) ? i : null;
    }

    private static string ExtractJson(string output)
    {
        var start = output.IndexOf('{');
        var end = output.LastIndexOf('}');
        if (start < 0 || end <= start) throw new InvalidOperationException($"unexpected Find-NetRoute output: {output.Trim()}");
        return output[start..(end + 1)];
    }

    private static async Task<(int, string)> RunAsync(string exe, string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe, args)
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("failed to start " + exe);
        var o = await p.StandardOutput.ReadToEndAsync(ct);
        var e = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, o + e);
    }
}
