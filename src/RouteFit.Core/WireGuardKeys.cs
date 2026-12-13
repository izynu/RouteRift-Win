using System.Security.Cryptography;
using System.Text;
using Chaos.NaCl;

namespace RouteFit.Core;

/// <summary>
/// WireGuard key material handling.
///
/// WireGuard uses Curve25519 (X25519) keys: a 32-byte private key clamped per
/// the X25519 spec and a 32-byte public key equal to X25519(private, basepoint).
/// The heavy lifting is delegated to <see cref="MontgomeryCurve25519"/> from
/// Chaos.NaCl.Standard, whose output is verified against RFC 7748 test vectors
/// in the unit tests. No curve maths is hand-rolled.
/// </summary>
public static class WireGuardKeys
{
    public const int KeyLength = 32;

    public static string ToBase64(ReadOnlySpan<byte> key) => Convert.ToBase64String(key);

    /// <summary>Parses a Base64 key and rejects anything that is not exactly 32 bytes.</summary>
    public static byte[] FromBase64(string base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
            throw new ArgumentException("key is empty", nameof(base64));
        byte[] raw;
        try { raw = Convert.FromBase64String(base64.Trim()); }
        catch (FormatException ex) { throw new ArgumentException("key is not valid Base64", nameof(base64), ex); }
        if (raw.Length != KeyLength)
            throw new ArgumentException($"WireGuard keys are {KeyLength} bytes, got {raw.Length}", nameof(base64));
        return raw;
    }

    public static bool IsValidKey(string? value)
    {
        try { FromBase64(value ?? string.Empty); return true; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Generates a fresh clamped X25519 keypair using CSPRNG randomness.</summary>
    public static (string PrivateKeyBase64, string PublicKeyBase64) GenerateKeyPair()
    {
        var priv = RandomNumberGenerator.GetBytes(KeyLength);
        ClampPrivateKey(priv);
        var pub = MontgomeryCurve25519.GetPublicKey(priv);
        return (ToBase64(priv), ToBase64(pub));
    }

    /// <summary>Derives the public key from a private key (clamping it first).</summary>
    public static string DerivePublicKey(string privateKeyBase64)
    {
        var priv = FromBase64(privateKeyBase64);
        ClampPrivateKey(priv);
        return ToBase64(MontgomeryCurve25519.GetPublicKey(priv));
    }

    /// <summary>
    /// Applies X25519 private-key clamping (RFC 7748 section 5): clear the low 3
    /// bits of the first byte, clear the high bit of the last byte, set the
    /// second-highest bit of the last byte. This is the exact bit pattern
    /// WireGuard's wg(8) applies to keys it generates.
    /// </summary>
    public static void ClampPrivateKey(Span<byte> key)
    {
        if (key.Length != KeyLength) throw new ArgumentException("key must be 32 bytes", nameof(key));
        key[0] &= 248;
        key[31] &= 127;
        key[31] |= 64;
    }

    /// <summary>Constant-time comparison of two keys.</summary>
    public static bool KeysMatch(string a, string b)
    {
        byte[] ba, bb;
        try { ba = FromBase64(a); bb = FromBase64(b); }
        catch (ArgumentException) { return false; }
        return CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    /// <summary>
    /// Renders a WireGuard client configuration. The private key is written into
    /// the returned string; callers MUST persist it owner-only and MUST NOT log it.
    /// </summary>
    public static string RenderClientConfig(string privateKeyBase64, VpnEndpoint endpoint, string? address)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Interface]");
        sb.AppendLine($"PrivateKey = {privateKeyBase64}");
        if (!string.IsNullOrWhiteSpace(address))
            sb.AppendLine($"Address = {address}");
        if (!string.IsNullOrWhiteSpace(endpoint.Dns))
            sb.AppendLine($"DNS = {endpoint.Dns}");
        if (endpoint.Mtu is int mtu)
            sb.AppendLine($"MTU = {mtu}");
        sb.AppendLine();
        sb.AppendLine("[Peer]");
        sb.AppendLine($"PublicKey = {endpoint.PublicKey}");
        if (!string.IsNullOrWhiteSpace(endpoint.PresharedKey))
            sb.AppendLine($"PresharedKey = {endpoint.PresharedKey}");
        sb.AppendLine($"Endpoint = {endpoint.Host}:{endpoint.Port}");
        sb.AppendLine($"AllowedIPs = {endpoint.AllowedIps ?? "0.0.0.0/0, ::/0"}");
        sb.AppendLine("PersistentKeepalive = 25");
        return sb.ToString();
    }
}
