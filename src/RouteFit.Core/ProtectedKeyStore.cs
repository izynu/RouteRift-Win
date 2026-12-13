using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace RouteFit.Core;

/// <summary>
/// Stores WireGuard private keys protected with Windows DPAPI (CurrentUser or
/// LocalMachine scope). Keys are never written in plaintext and never placed on
/// a command line. On non-Windows platforms this type refuses to persist.
/// </summary>
public sealed class ProtectedKeyStore
{
    private readonly string _dir;

    public ProtectedKeyStore(string? dir = null) => _dir = dir ?? Path.Combine(RouteFitPaths.StateDir, "keys");

    private string PathFor(string endpointId) => Path.Combine(_dir, Sanitize(endpointId) + ".key");

    private static string Sanitize(string id)
    {
        var sb = new StringBuilder(id.Length);
        foreach (var ch in id) sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        var s = sb.ToString();
        return s.Length == 0 ? "endpoint" : s;
    }

    /// <summary>Encrypts and persists a private key for an endpoint.</summary>
    public void Save(string endpointId, string privateKeyBase64)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("protected key storage requires Windows DPAPI");
        WireGuardKeys.FromBase64(privateKeyBase64); // validate before encrypting
        Directory.CreateDirectory(_dir);
        var plain = Encoding.UTF8.GetBytes(privateKeyBase64);
        var cipher = ProtectedData.Protect(plain, Entropy, DataProtectionScope.LocalMachine);
        var path = PathFor(endpointId);
        File.WriteAllBytes(path, cipher);
        TryHardenAcl(path);
    }

    /// <summary>Loads and decrypts a private key, or null if none stored.</summary>
    public string? Load(string endpointId)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var path = PathFor(endpointId);
        if (!File.Exists(path)) return null;
        var cipher = File.ReadAllBytes(path);
        var plain = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.LocalMachine);
        return Encoding.UTF8.GetString(plain);
    }

    public bool Exists(string endpointId) => File.Exists(PathFor(endpointId));

    public void Delete(string endpointId)
    {
        var path = PathFor(endpointId);
        if (File.Exists(path)) File.Delete(path);
    }

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RouteFit.WireGuard.Key.v1");

    private static void TryHardenAcl(string path)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("icacls",
                $"\"{path}\" /inheritance:r /grant:r \"SYSTEM:(R,W)\" /grant:r \"Administrators:(R,W)\"")
            { UseShellExecute = false, CreateNoWindow = true };
            System.Diagnostics.Process.Start(psi)?.WaitForExit(5000);
        }
        catch { /* best effort; DPAPI already protects the bytes */ }
    }
}
