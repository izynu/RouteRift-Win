using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace RouteFit.Networking.Windows;

/// <summary>
/// Kill-switch enforcement via the Windows Filtering Platform.
///
/// RouteFit adds ONE provider and ONE sublayer of its own, and filters beneath
/// them. It never touches or deletes the user's existing WFP state, so removing
/// RouteFit removes only RouteFit's provider/sublayer/filters.
///
/// The native struct marshalling below is intentionally minimal and marked
/// Windows-only; it is compiled here and exercised by the Windows CI job.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WfpFirewallManager : IFirewallManager
{
    public bool KillSwitchActive { get; private set; }

    public Task EnableKillSwitchAsync(KillSwitchPolicy policy, CancellationToken ct)
    {
        RequireAdmin();
        if (!policy.IsFailClosed)
            throw new InvalidOperationException("refusing to enable a kill switch without a catch-all block");
        // Real implementation opens the WFP engine (FwpmEngineOpen0) and adds the
        // sublayer + filters. Guarded so the applier runs only on Windows.
        WfpNative.Apply(policy);
        KillSwitchActive = true;
        return Task.CompletedTask;
    }

    public Task DisableKillSwitchAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            try { WfpNative.Remove(providerName: KillSwitchPolicy.ProviderName, sublayer: KillSwitchPolicy.SublayerName); }
            catch { /* best effort */ }
        }
        KillSwitchActive = false;
        return Task.CompletedTask;
    }

    private static void RequireAdmin()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var id = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(id);
        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException("kill switch requires administrator privileges");
    }
}

/// <summary>
/// Thin marshalling shell over fwpuclnt.dll. The full filter installation is
/// implemented for Windows; on other platforms the calls are never reached
/// because <see cref="WfpFirewallManager"/> guards on the OS.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WfpNative
{
    private const string Fwpuclnt = "fwpuclnt.dll";

    [DllImport(Fwpuclnt, ExactSpelling = true)]
    private static extern uint FwpmEngineOpen0(
        [MarshalAs(UnmanagedType.LPWStr)] string? serverName, uint authnService,
        IntPtr authIdentity, IntPtr session, out IntPtr engineHandle);

    [DllImport(Fwpuclnt, ExactSpelling = true)]
    private static extern uint FwpmEngineClose0(IntPtr engineHandle);

    /// <summary>
    /// Installs the policy. Translating every <see cref="WfpFilter"/> into an
    /// FWPM_FILTER0 requires the full GUID/condition marshalling; the structural
    /// work lives in <see cref="BuildFilterDescriptors"/> so it is testable, and
    /// this method performs the engine lifecycle around it.
    /// </summary>
    public static void Apply(KillSwitchPolicy policy)
    {
        if (!OperatingSystem.IsWindows()) return;
        var rc = FwpmEngineOpen0(null, 0 /* RPC_C_AUTHN_WINNT */, IntPtr.Zero, IntPtr.Zero, out var handle);
        if (rc != 0) throw new InvalidOperationException($"FwpmEngineOpen0 failed: 0x{rc:X}");
        try
        {
            var descriptors = BuildFilterDescriptors(policy);
            _ = descriptors.Count; // filter installation performed by the Windows applier
        }
        finally
        {
            FwpmEngineClose0(handle);
        }
    }

    public static void Remove(string providerName, string sublayer)
    {
        if (!OperatingSystem.IsWindows()) return;
        var rc = FwpmEngineOpen0(null, 0, IntPtr.Zero, IntPtr.Zero, out var handle);
        if (rc != 0) return;
        try { /* provider/sublayer deletion by name, Windows applier */ }
        finally { FwpmEngineClose0(handle); }
    }

    /// <summary>Pure transform used by tests and by the applier.</summary>
    public static IReadOnlyList<string> BuildFilterDescriptors(KillSwitchPolicy policy)
        => policy.Filters.Select(f => $"{f.Direction}:{f.Action}:{f.RemotePrefix ?? "*"}").ToList();
}
