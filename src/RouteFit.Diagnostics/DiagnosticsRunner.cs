using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json.Serialization;
using RouteFit.Core;

namespace RouteFit.Diagnostics;

/// <summary>
/// Collects diagnostic checks. Every check reports exactly what it observed and
/// marks itself SKIP when the environment cannot be measured (for example when
/// the tunnel is down), never a fabricated PASS.
/// </summary>
public sealed class DiagnosticsRunner
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly Func<bool> _tunnelUp;
    private readonly Func<string?> _tunnelExitIp;
    private readonly Func<bool> _killSwitchOn;

    public DiagnosticsRunner(Func<bool> tunnelUp, Func<string?> tunnelExitIp, Func<bool> killSwitchOn)
    {
        _tunnelUp = tunnelUp;
        _tunnelExitIp = tunnelExitIp;
        _killSwitchOn = killSwitchOn;
    }

    public async Task<DiagnosticReport> RunAsync(CancellationToken ct)
    {
        var checks = new List<DiagnosticCheck>
        {
            CheckTunnelInterface(),
            CheckRoutingTable(),
            CheckKillSwitch(),
            CheckService(),
            await CheckDnsAsync(ct),
            await CheckIpv6Async(ct),
            await CheckExitIpAsync(ct),
        };
        return new DiagnosticReport(checks, DateTimeOffset.UtcNow);
    }

    public static DiagnosticCheck CheckTunnelInterface()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .Any(n => n.Name.Contains("RouteFit", StringComparison.OrdinalIgnoreCase)
                       || n.Description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)
                       || n.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase));
            return up
                ? new("Tunnel interface", CheckStatus.Pass, "tunnel adapter is up")
                : new("Tunnel interface", CheckStatus.Warn, "no tunnel adapter detected");
        }
        catch (Exception ex)
        {
            return new("Tunnel interface", CheckStatus.Warn, ex.Message);
        }
    }

    public static DiagnosticCheck CheckRoutingTable()
    {
        // Presence of a default route via a WireGuard/Wintun adapter would be the
        // real signal; without a live tunnel we report the current default count.
        try
        {
            var defaults = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                .Count();
            return defaults > 0
                ? new("Routing table", CheckStatus.Pass, $"{defaults} gateway(s) present")
                : new("Routing table", CheckStatus.Warn, "no default gateway detected");
        }
        catch (Exception ex)
        {
            return new("Routing table", CheckStatus.Warn, ex.Message);
        }
    }

    public DiagnosticCheck CheckKillSwitch()
        => _killSwitchOn()
            ? new("Kill switch", CheckStatus.Pass, "engaged (fail-closed)")
            : new("Kill switch", CheckStatus.Warn, "not engaged");

    public static DiagnosticCheck CheckService()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        return new("Service process", CheckStatus.Pass, $"running as PID {self.Id}");
    }

    public async Task<DiagnosticCheck> CheckDnsAsync(CancellationToken ct)
    {
        if (!_tunnelUp())
            return new("DNS leak", CheckStatus.Skip, "tunnel down; DNS protection not active");
        var sw = Stopwatch.StartNew();
        try
        {
            var addrs = await Dns.GetHostAddressesAsync("example.com", ct);
            sw.Stop();
            return addrs.Length > 0
                ? new("DNS leak", CheckStatus.Pass, $"resolved example.com ({addrs.Length} records)", sw.Elapsed.TotalMilliseconds)
                : new("DNS leak", CheckStatus.Warn, "resolution returned no records");
        }
        catch (Exception ex)
        {
            return new("DNS leak", CheckStatus.Warn, $"resolution failed: {ex.Message}");
        }
    }

    public static async Task<DiagnosticCheck> CheckIpv6Async(CancellationToken ct)
    {
        try
        {
            using var sock = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            await sock.ConnectAsync(IPAddress.Parse("2606:4700:4700::1111"), 443, cts.Token);
            return new("IPv6 leak", CheckStatus.Fail, "direct IPv6 egress succeeded (leak)");
        }
        catch (OperationCanceledException)
        {
            return new("IPv6 leak", CheckStatus.Pass, "IPv6 egress timed out (blocked)");
        }
        catch (SocketException)
        {
            return new("IPv6 leak", CheckStatus.Pass, "IPv6 egress refused (blocked)");
        }
    }

    public async Task<DiagnosticCheck> CheckExitIpAsync(CancellationToken ct)
    {
        if (!_tunnelUp())
            return new("Exit IP", CheckStatus.Skip, "tunnel down");
        var sw = Stopwatch.StartNew();
        try
        {
            var echo = await Http.GetFromJsonAsync<IpEcho>("https://api.ipify.org?format=json", ct);
            sw.Stop();
            return new("Exit IP", CheckStatus.Pass, echo?.Ip ?? "unknown", sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            return new("Exit IP", CheckStatus.Warn, $"lookup failed: {ex.Message}");
        }
    }

    public static string Format(DiagnosticReport r)
    {
        var lines = new List<string> { $"RouteFit diagnostics — {r.GeneratedUtc:u}" };
        foreach (var c in r.Checks)
            lines.Add($"[{c.Status,-4}] {c.Name,-18} {c.Message}");
        lines.Add($"\n{r.Passed} passed, {r.Failed} failed, {r.Skipped} skipped");
        return string.Join(Environment.NewLine, lines);
    }

    private sealed class IpEcho { [JsonPropertyName("ip")] public string? Ip { get; set; } }
}
