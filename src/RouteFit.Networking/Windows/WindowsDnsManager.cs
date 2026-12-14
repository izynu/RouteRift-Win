using System.Diagnostics;
using System.Runtime.Versioning;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Applies and restores per-interface DNS via <c>netsh interface ip[v6]</c>.
///
/// Capture records, for every active interface and both address families, the
/// current DNS servers and whether they come from DHCP or are static, so restore
/// can reproduce the exact prior configuration (including reverting to DHCP).
/// RouteFit only changes interfaces it is actively routing; unrelated adapters
/// are left untouched.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDnsManager : IDnsManager
{
    public async Task<DnsSnapshot> CaptureAsync()
    {
        var states = new List<DnsInterfaceState>();
        foreach (var alias in await EnumerateInterfacesAsync())
        {
            foreach (var family in new[] { "IPv4", "IPv6" })
            {
                var (code, output) = await RunAsync("powershell",
                    $"-NoProfile -Command \"$s = Get-DnsClientServerAddress -InterfaceAlias '{Esc(alias)}' -AddressFamily {family} -ErrorAction SilentlyContinue; if ($s) {{ $s.ServerAddresses -join ',' }}\"", default);
                if (code != 0) continue;
                var servers = output.Trim().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                // Detect DHCP: Get-DnsClientServerAddress returns empty ServerAddresses when DNS is DHCP-provided.
                var isDhcp = servers.Length == 0;
                states.Add(new DnsInterfaceState(alias, family, isDhcp, servers));
            }
        }
        return new DnsSnapshot(states);
    }

    public async Task ApplyAsync(string dnsServer, CancellationToken ct)
    {
        if (!System.Net.IPAddress.TryParse(dnsServer, out var ip))
            return;
        var isV6 = ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
        var family = isV6 ? "ipv6" : "ipv4";
        // Point the interfaces that actually carry our default route at the resolver.
        foreach (var iface in await EnumerateRoutedInterfacesAsync())
        {
            await RunAsync("netsh",
                $"interface {family} set dnsservers name=\"{iface}\" source=static address={dnsServer} validate=no register=primary", ct);
        }
    }

    public async Task RestoreAsync(DnsSnapshot snapshot, CancellationToken ct)
    {
        foreach (var st in snapshot.Interfaces)
        {
            var family = st.Family == "IPv6" ? "ipv6" : "ipv4";
            if (st.IsDhcp || st.Servers.Length == 0)
            {
                await RunAsync("netsh", $"interface {family} set dnsservers name=\"{st.Alias}\" source=dhcp", ct);
                continue;
            }
            await RunAsync("netsh", $"interface {family} set dnsservers name=\"{st.Alias}\" source=static address={st.Servers[0]} validate=no", ct);
            for (var i = 1; i < st.Servers.Length; i++)
                await RunAsync("netsh", $"interface {family} add dnsservers name=\"{st.Alias}\" address={st.Servers[i]} index={i + 1} validate=no", ct);
        }
    }

    private static async Task<List<string>> EnumerateInterfacesAsync()
    {
        var (code, output) = await RunAsync("powershell",
            "-NoProfile -Command \"Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up' | Select-Object -ExpandProperty Name\"", default);
        if (code != 0) return new List<string>();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static async Task<List<string>> EnumerateRoutedInterfacesAsync()
    {
        var (code, output) = await RunAsync("powershell",
            "-NoProfile -Command \"Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -ne $null } | Select-Object -ExpandProperty InterfaceAlias\"", default);
        if (code != 0) return new List<string>();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static string Esc(string s) => s.Replace("'", "''");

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
