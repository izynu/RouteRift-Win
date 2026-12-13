using System.Diagnostics;
using System.Runtime.Versioning;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Applies and restores per-interface DNS servers via <c>netsh interface ip
/// set dnsservers</c>. A snapshot of the original servers is captured first so
/// disconnect restores the exact prior configuration (DHCP or static).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDnsManager : IDnsManager
{
    public async Task<DnsSnapshot> CaptureAsync()
    {
        var map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var (code, output) = await RunAsync("powershell",
            "-NoProfile -Command \"Get-DnsClientServerAddress -AddressFamily IPv4 | Select-Object -ExpandProperty InterfaceAlias\"", default);
        if (code != 0) return new DnsSnapshot(map);

        foreach (var alias in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (c2, o2) = await RunAsync("powershell",
                $"-NoProfile -Command \"(Get-DnsClientServerAddress -InterfaceAlias '{alias}' -AddressFamily IPv4).ServerAddresses -join ','\"", default);
            if (c2 == 0)
            {
                var servers = o2.Trim().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (servers.Length > 0) map[alias] = servers;
            }
        }
        return new DnsSnapshot(map);
    }

    public async Task ApplyAsync(string dnsServer, CancellationToken ct)
    {
        // Point every connected interface with a default gateway at the
        // VPN-provided resolver, rather than assuming adapter names.
        foreach (var iface in await EnumerateActiveInterfacesAsync())
        {
            await RunAsync("netsh",
                $"interface ipv4 set dnsservers name=\"{iface}\" source=static address={dnsServer} validate=no register=primary", ct);
        }
    }

    private static async Task<List<string>> EnumerateActiveInterfacesAsync()
    {
        var (code, output) = await RunAsync("powershell",
            "-NoProfile -Command \"Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -ne $null } | Select-Object -ExpandProperty InterfaceAlias\"", default);
        if (code != 0) return new List<string>();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    public async Task RestoreAsync(DnsSnapshot snapshot, CancellationToken ct)
    {
        foreach (var (alias, servers) in snapshot.PerInterfaceServers)
        {
            if (servers.Length == 0)
            {
                await RunAsync("netsh", $"interface ipv4 set dnsservers name=\"{alias}\" source=dhcp", ct);
                continue;
            }
            // Restore the full list: first server as primary, the rest added back.
            await RunAsync("netsh", $"interface ipv4 set dnsservers name=\"{alias}\" source=static address={servers[0]} validate=no", ct);
            for (var i = 1; i < servers.Length; i++)
                await RunAsync("netsh", $"interface ipv4 add dnsservers name=\"{alias}\" address={servers[i]} index={i + 1} validate=no", ct);
        }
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
