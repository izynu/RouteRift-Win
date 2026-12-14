using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using RouteFit.Core;

namespace RouteFit.Networking.Windows;

/// <summary>
/// WireGuard tunnel engine backed by the official WireGuard for Windows
/// tooling (<c>wireguard.exe</c> to install/uninstall a tunnel service and
/// <c>wg.exe</c> to query handshakes and transfer counters). This is the
/// supported, signed path; it avoids reimplementing the Noise handshake.
///
/// The private key is written to a temporary config with owner-only ACLs, handed
/// to wireguard.exe, and the temp file is deleted immediately after the tunnel
/// service is created. The key is never placed on a command line.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WireGuardTunnelEngine : ITunnelEngine
{
    private readonly string _wireGuardExe;
    private readonly string _wgExe;
    private string _tunnelName = "RouteFit";

    public bool IsUp { get; private set; }
    public string? TunnelIp { get; private set; }
    public int? InterfaceIndex { get; private set; }

    public WireGuardTunnelEngine(string? wireGuardExe = null, string? wgExe = null)
    {
        _wireGuardExe = wireGuardExe ?? LocateTool("wireguard.exe");
        _wgExe = wgExe ?? LocateTool("wg.exe");
    }

    /// <summary>
    /// Finds a WireGuard tool by checking the bundled copy first, then the
    /// standard WireGuard for Windows install locations. Returns the bundled
    /// path if nothing exists so the caller's existence check reports it clearly.
    /// </summary>
    private static string LocateTool(string fileName)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "wireguard", fileName);
        var candidates = new[]
        {
            bundled,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WireGuard", fileName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "WireGuard", fileName),
        };
        foreach (var c in candidates)
            if (File.Exists(c)) return c;
        return bundled;
    }

    public static bool ToolingPresent(string wireGuardExe) => File.Exists(wireGuardExe);

    public async Task<TunnelResult> ConnectAsync(VpnEndpoint endpoint, string privateKey, CancellationToken ct)
    {
        if (!ToolingPresent(_wireGuardExe))
            return TunnelResult.Fail($"WireGuard tooling not found at {_wireGuardExe}");

        if (!WireGuardKeys.IsValidKey(privateKey))
            return TunnelResult.Fail("private key is not a valid WireGuard key");
        if (!WireGuardKeys.IsValidKey(endpoint.PublicKey))
            return TunnelResult.Fail("server public key is not valid");

        // WireGuard for Windows names the tunnel service after the config file
        // (minus the .conf extension), so the service name MUST be derived from
        // the exact config path and reused for every subsequent operation.
        var tunnelId = "RouteFit";
        var configPath = Path.Combine(Path.GetTempPath(), $"{tunnelId}.conf");
        if (File.Exists(configPath)) TryDelete(configPath);
        try
        {
            var address = endpoint.Address;
            if (string.IsNullOrWhiteSpace(address))
                return TunnelResult.Fail("endpoint has no tunnel Address (required in the WireGuard config)");
            await File.WriteAllTextAsync(configPath, WireGuardKeys.RenderClientConfig(privateKey, endpoint, address), ct);
            HardenFileAcl(configPath);

            // Install the tunnel service. Its name is the config basename.
            _tunnelName = tunnelId;
            var (code, output) = await RunAsync(_wireGuardExe, $"/installtunnelservice \"{configPath}\"", ct);
            if (code != 0)
                return TunnelResult.Fail($"wireguard.exe install failed ({code}): {Trim(output)}");

            IsUp = true;
            var handshake = await WaitForHandshakeAsync(ct);
            if (!handshake)
            {
                await DisconnectAsync(ct);
                return TunnelResult.Fail("tunnel service started but no handshake completed (check keys/endpoint)");
            }

            var ip = await QueryTunnelIpAsync(ct);
            TunnelIp = ip;
            InterfaceIndex = await QueryInterfaceIndexAsync(_tunnelName, ct);
            return TunnelResult.Ok(ip ?? "unknown", InterfaceIndex ?? -1);
        }
        catch (Exception ex)
        {
            return TunnelResult.Fail($"connect error: {ex.Message}");
        }
        finally
        {
            TryDelete(configPath);
        }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        // Only uninstall the tunnel RouteFit owns, by its known service name.
        if (IsUp || await ServiceExistsAsync(ct))
            await RunAsync(_wireGuardExe, $"/uninstalltunnelservice {_tunnelName}", ct);
        IsUp = false;
        TunnelIp = null;
        InterfaceIndex = null;
    }

    private async Task<bool> ServiceExistsAsync(CancellationToken ct)
    {
        var (code, output) = await RunAsync("sc.exe", $"query \"{_tunnelName}\"", ct);
        return code == 0 && output.Contains("STATE", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<ConnectionStats> ReadStatsAsync(CancellationToken ct)
    {
        if (!IsUp) return ConnectionStats.Empty;
        var (code, output) = await RunAsync(_wgExe, $"show {_tunnelName} transfer", ct);
        long rx = 0, tx = 0;
        if (code == 0)
        {
            var m = Regex.Match(output, @"(\d+)\s+(\d+)");
            if (m.Success) { long.TryParse(m.Groups[1].Value, out rx); long.TryParse(m.Groups[2].Value, out tx); }
        }
        return new ConnectionStats(rx, tx, 0, 0, 0, DateTimeOffset.UtcNow, null, TunnelIp);
    }

    private async Task<bool> WaitForHandshakeAsync(CancellationToken ct)
    {
        for (var i = 0; i < 15 && !ct.IsCancellationRequested; i++)
        {
            var (code, output) = await RunAsync(_wgExe, $"show {_tunnelName} latest-handshakes", ct);
            if (code == 0)
            {
                var m = Regex.Match(output, @"\d+\s+(\d+)");
                if (m.Success && long.TryParse(m.Groups[1].Value, out var epoch) && epoch > 0)
                    return true;
            }
            await Task.Delay(1000, ct);
        }
        return false;
    }

    private async Task<string?> QueryTunnelIpAsync(CancellationToken ct)
    {
        var (code, output) = await RunAsync("powershell", $"-NoProfile -Command \"(Get-NetIPAddress -InterfaceAlias '{_tunnelName}' -AddressFamily IPv4 -ErrorAction SilentlyContinue).IPAddress\"", ct);
        return code == 0 ? output.Trim().Split('\n').FirstOrDefault()?.Trim() : null;
    }

    private async Task<int?> QueryInterfaceIndexAsync(string alias, CancellationToken ct)
    {
        var (code, output) = await RunAsync("powershell", $"-NoProfile -Command \"(Get-NetAdapter -Name '{alias}' -ErrorAction SilentlyContinue).ifIndex\"", ct);
        return code == 0 && int.TryParse(output.Trim(), out var idx) ? idx : null;
    }

    private static async Task<(int Code, string Output)> RunAsync(string exe, string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"could not start {exe}");
        var stdout = await p.StandardOutput.ReadToEndAsync(ct);
        var stderr = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, stdout + stderr);
    }

    private static void HardenFileAcl(string path)
    {
        // Restrict to SYSTEM + Administrators only so the key is not world-readable.
        var psi = new ProcessStartInfo("icacls",
            $"\"{path}\" /inheritance:r /grant:r \"SYSTEM:(R,W)\" /grant:r \"Administrators:(R,W)\"")
        { UseShellExecute = false, CreateNoWindow = true };
        try { Process.Start(psi)?.WaitForExit(5000); } catch { /* best effort */ }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static string Trim(string s) => s.Length > 200 ? s[..200] : s.Trim();
}
