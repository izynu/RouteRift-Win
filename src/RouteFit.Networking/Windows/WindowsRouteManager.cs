using System.Diagnostics;
using System.Runtime.Versioning;
using RouteFit.Core;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Applies and restores routes with the Windows routing APIs via
/// <c>route.exe</c>/<c>netsh</c>. Restoration is symmetrical: the plan's remove
/// set is applied on disconnect so the machine returns to its prior table.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRouteManager : IRouteManager
{
    private readonly List<RouteEntry> _applied = new();

    public async Task ApplyAsync(RoutePlan plan, CancellationToken ct)
    {
        foreach (var route in plan.ToAdd)
        {
            var (net, prefix) = RouteEntry.ParsePrefix(route.DestinationPrefix);
            var family = net.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "ipv4" : "ipv6";
            var mask = PrefixToMask(prefix, family);
            var args = route.NextHop is { Length: > 0 }
                ? $"interface {family} add route {net} mask {mask} {route.NextHop} if {route.InterfaceIndex} metric {route.Metric}"
                : $"interface {family} add route {net} mask {mask} 0.0.0.0 if {route.InterfaceIndex} metric {route.Metric}";

            var (code, output) = await RunAsync("netsh", args, ct);
            var alreadyExists = output.Contains("already exists", StringComparison.OrdinalIgnoreCase)
                             || output.Contains("object already exists", StringComparison.OrdinalIgnoreCase);
            if (code != 0 && !alreadyExists)
                throw new InvalidOperationException($"failed to add route {route.DestinationPrefix}: {output.Trim()}");
            // Ownership: only record routes this call actually created. A route that
            // already existed is NOT ours, so restore must never delete it.
            if (!alreadyExists)
                _applied.Add(route);
        }
    }

    public async Task RestoreAsync(RoutePlan plan, CancellationToken ct)
    {
        foreach (var route in Enumerable.Reverse(_applied))
        {
            var (net, prefix) = RouteEntry.ParsePrefix(route.DestinationPrefix);
            var family = net.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? "ipv4" : "ipv6";
            var mask = PrefixToMask(prefix, family);
            // Delete only routes we created, and tolerate "not found" (idempotent).
            await RunAsync("netsh", $"interface {family} delete route {net} mask {mask} if {route.InterfaceIndex}", ct);
        }
        _applied.Clear();
    }

    /// <summary>Converts a CIDR length to a dotted IPv4 netmask (IPv6 uses prefix notation natively).</summary>
    public static string PrefixToMask(int prefix, string family)
    {
        if (family == "ipv6") return prefix.ToString();
        uint mask = prefix == 0 ? 0u : 0xFFFFFFFFu << (32 - prefix);
        return $"{(mask >> 24) & 0xFF}.{(mask >> 16) & 0xFF}.{(mask >> 8) & 0xFF}.{mask & 0xFF}";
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
