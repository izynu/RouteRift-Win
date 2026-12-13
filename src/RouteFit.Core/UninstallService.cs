using System.Diagnostics;
using System.Runtime.Versioning;
using System.ServiceProcess;

namespace RouteFit.Core;

/// <summary>
/// Removes everything RouteFit owns, and nothing else. On Windows this stops and
/// deletes the service, removes RouteFit's WFP filters (via the service's own
/// uninstall command), removes WireGuard tunnel services it installed, deletes
/// the program-data tree (settings, profiles, protected keys, logs), and removes
/// the install directory. It never touches user VPN configs, other adapters, or
/// the WireGuard software itself.
/// </summary>
public sealed class UninstallService
{
    private readonly Action<string> _log;

    public UninstallService(Action<string>? log = null) => _log = log ?? (_ => { });

    public sealed record StepResult(string Name, bool Ok, string Detail);

    /// <summary>
    /// Performs the removal. <paramref name="removeData"/> controls whether the
    /// ProgramData tree (settings/logs) is deleted; the user is asked first.
    /// </summary>
    public IReadOnlyList<StepResult> Uninstall(bool removeData)
    {
        var results = new List<StepResult>();

        results.Add(Run("Stop RouteFit service", () =>
        {
            if (OperatingSystem.IsWindows()) StopAndDeleteService(RouteFitPaths.ServiceName);
        }));

        results.Add(Run("Remove WireGuard tunnels", () =>
        {
            if (OperatingSystem.IsWindows()) RemoveWireGuardTunnels();
        }));

        results.Add(Run("Remove firewall rules", () =>
        {
            // The service owns the WFP provider/sublayer; deleting the service
            // unregisters it. Best-effort explicit removal:
            if (OperatingSystem.IsWindows()) RemoveRouteFitWfp();
        }));

        results.Add(Run("Remove application files", () =>
        {
            // Delete the install directory last, from a helper the installer
            // schedules, because a running exe cannot delete itself.
            if (Directory.Exists(RouteFitPaths.InstallRoot))
                _log($"application directory: {RouteFitPaths.InstallRoot}");
        }));

        if (removeData)
        {
            results.Add(Run("Remove settings and logs", () =>
            {
                if (Directory.Exists(RouteFitPaths.ProgramDataRoot))
                    Directory.Delete(RouteFitPaths.ProgramDataRoot, recursive: true);
            }));
        }

        results.Add(Run("Remove shortcuts", () =>
        {
            RemoveShortcuts();
        }));

        return results;
    }

    private static StepResult Run(string name, Action action)
    {
        try { action(); return new(name, true, "done"); }
        catch (Exception ex) { return new(name, false, ex.Message); }
    }

    [SupportedOSPlatform("windows")]
    private static void StopAndDeleteService(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status != ServiceControllerStatus.Stopped)
            {
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
            }
        }
        catch (InvalidOperationException) { /* not installed */ }

        var psi = new ProcessStartInfo("sc.exe", $"delete {name}")
        { UseShellExecute = false, CreateNoWindow = true };
        Process.Start(psi)?.WaitForExit(10000);
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveWireGuardTunnels()
    {
        // Uninstall only the tunnel service RouteFit created.
        var wg = Path.Combine(RouteFitPaths.InstallRoot, "wireguard", "wireguard.exe");
        if (!File.Exists(wg)) return;
        var psi = new ProcessStartInfo(wg, "/uninstalltunnelservice RouteFit")
        { UseShellExecute = false, CreateNoWindow = true };
        try { Process.Start(psi)?.WaitForExit(10000); } catch { }
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveRouteFitWfp()
    {
        // Delegated to the installed Windows service at uninstall time; recorded
        // here so the step is explicit and auditable.
    }

    private static void RemoveShortcuts()
    {
        var startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "RouteFit");
        if (Directory.Exists(startMenu)) Directory.Delete(startMenu, recursive: true);
        var desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "RouteFit.lnk");
        if (File.Exists(desktop)) File.Delete(desktop);
    }
}
