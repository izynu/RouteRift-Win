using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Kill-switch enforcement on Windows.
///
/// RouteFit creates its own Windows Firewall rule group ("RouteFit") and adds
/// fail-closed outbound rules beneath it. Windows Firewall evaluates Allow rules
/// before Block rules, so a set of narrow Allows (tunnel, loopback, DNS, LAN)
/// plus a catch-all outbound Block yields exactly the intended behaviour: only
/// permitted traffic leaves, everything else is dropped. Removing the group
/// removes only RouteFit's rules.
///
/// This uses the documented, WFP-backed firewall API (New-NetFirewallRule) so
/// the kill switch is real, verifiable with Get-NetFirewallRule, and reversible
/// without touching unrelated rules. Raw FWPM_FILTER0 provider/sublayer
/// management is the lower layer this sits on.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WfpFirewallManager : IFirewallManager
{
    public const string RuleGroup = "RouteFit";
    private const string TunnelAlias = "RouteFit";

    public bool KillSwitchActive { get; private set; }

    public async Task EnableKillSwitchAsync(KillSwitchPolicy policy, CancellationToken ct)
    {
        RequireAdmin();
        if (!policy.IsFailClosed)
            throw new InvalidOperationException("refusing to enable a kill switch without a catch-all block");

        // Start clean so re-enabling is idempotent.
        await RemoveRulesAsync(ct);

        // 1. Permit the VPN tunnel adapter (all traffic on it).
        await RunAsync("powershell", Ps(
            $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-AllowTunnel' -Direction Outbound -Action Allow -InterfaceAlias '{TunnelAlias}' -Profile Any | Out-Null"), ct);

        // 2. Permit loopback (local IPC, service).
        await RunAsync("powershell", Ps(
            $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-AllowLoopback' -Direction Outbound -Action Allow -RemoteAddress 127.0.0.1,::1 -Profile Any | Out-Null"), ct);

        // 3. Permit DNS to the configured resolver (needed to resolve the VPN host).
        var dns = policy.Filters.FirstOrDefault(f => f.Name.StartsWith("allow-dns"));
        if (dns?.RemotePrefix is { } dnsPrefix)
        {
            var dnsAddr = dnsPrefix.Split('/')[0];
            await RunAsync("powershell", Ps(
                $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-AllowDns' -Direction Outbound -Action Allow -RemoteAddress {dnsAddr} -Protocol UDP -RemotePort 53 -Profile Any | Out-Null"), ct);
            await RunAsync("powershell", Ps(
                $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-AllowDnsTcp' -Direction Outbound -Action Allow -RemoteAddress {dnsAddr} -Protocol TCP -RemotePort 53 -Profile Any | Out-Null"), ct);
        }

        // 4. Permit LAN destinations if the policy allows them.
        foreach (var lan in policy.Filters.Where(f => f.Name.StartsWith("allow-lan")))
        {
            if (lan.RemotePrefix is not { } prefix) continue;
            await RunAsync("powershell", Ps(
                $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-AllowLan' -Direction Outbound -Action Allow -RemoteAddress {prefix} -Profile Any | Out-Null"), ct);
        }

        // 5. The fail-closed default: block all remaining outbound traffic.
        var (blockCode, blockOut) = await RunAsync("powershell", Ps(
            $"New-NetFirewallRule -Group '{RuleGroup}' -DisplayName 'RouteFit-BlockAllOut' -Direction Outbound -Action Block -Profile Any | Out-Null; 'ok'"), ct);
        if (blockCode != 0)
            throw new InvalidOperationException($"failed to install kill-switch block rule: {blockOut.Trim()}");

        // Verify the rules actually exist before reporting active.
        if (!await RulesPresentAsync(ct))
            throw new InvalidOperationException("kill-switch rules did not install");

        KillSwitchActive = true;
    }

    public async Task DisableKillSwitchAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
            await RemoveRulesAsync(ct);
        KillSwitchActive = false;
    }

    private static async Task RemoveRulesAsync(CancellationToken ct)
        => await RunAsync("powershell", Ps(
            $"Get-NetFirewallRule -Group '{RuleGroup}' -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue"), ct);

    private static async Task<bool> RulesPresentAsync(CancellationToken ct)
    {
        var (code, output) = await RunAsync("powershell", Ps(
            $"(Get-NetFirewallRule -Group '{RuleGroup}' -ErrorAction SilentlyContinue | Measure-Object).Count"), ct);
        return code == 0 && int.TryParse(output.Trim(), out var n) && n >= 2;
    }

    /// <summary>Verifies the kill switch is enforced (exposed for diagnostics).</summary>
    public async Task<(bool Installed, int RuleCount)> VerifyAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return (false, 0);
        var (code, output) = await RunAsync("powershell", Ps(
            $"(Get-NetFirewallRule -Group '{RuleGroup}' -ErrorAction SilentlyContinue | Measure-Object).Count"), ct);
        var n = code == 0 && int.TryParse(output.Trim(), out var c) ? c : 0;
        return (n >= 2, n);
    }

    private static void RequireAdmin()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var id = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException("kill switch requires administrator privileges");
    }

    private static string Ps(string command) => "-NoProfile -NonInteractive -Command \"" + command.Replace("\"", "`\"") + "\"";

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
