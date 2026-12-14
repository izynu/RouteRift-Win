using System.Net;

namespace RouteFit.Core;

/// <summary>
/// Parses a WireGuard client configuration (<c>.conf</c>) into a
/// <see cref="VpnEndpoint"/> plus the private key and interface address.
/// This is what lets a user import a real provider config and actually connect.
///
/// Accepted INI keys (case-insensitive):
///   [Interface] PrivateKey, Address, DNS, MTU, ListenPort
///   [Peer]      PublicKey, PresharedKey, Endpoint, AllowedIPs, PersistentKeepalive
/// </summary>
public sealed class WireGuardConfig
{
    public required string PrivateKey { get; init; }
    public string? Address { get; init; }
    public required VpnEndpoint Endpoint { get; init; }
}

public static class WireGuardConfigParser
{
    public static WireGuardConfig Parse(string text, string? id = null, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("configuration is empty");

        string? section = null;
        var iface = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var peer = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (section?.Equals("Interface", StringComparison.OrdinalIgnoreCase) == true)
                iface[key] = value;
            else if (section?.Equals("Peer", StringComparison.OrdinalIgnoreCase) == true)
                peer[key] = value;
        }

        if (!iface.TryGetValue("PrivateKey", out var priv) || string.IsNullOrWhiteSpace(priv))
            throw new FormatException("[Interface] PrivateKey is required");
        if (!WireGuardKeys.IsValidKey(priv))
            throw new FormatException("PrivateKey is not a valid 32-byte WireGuard key");

        if (!peer.TryGetValue("PublicKey", out var pub) || string.IsNullOrWhiteSpace(pub))
            throw new FormatException("[Peer] PublicKey is required");
        if (!WireGuardKeys.IsValidKey(pub))
            throw new FormatException("Peer PublicKey is not a valid 32-byte WireGuard key");

        if (!peer.TryGetValue("Endpoint", out var endpointText) || string.IsNullOrWhiteSpace(endpointText))
            throw new FormatException("[Peer] Endpoint is required (host:port)");

        var (host, port) = SplitEndpoint(endpointText);

        iface.TryGetValue("Address", out var address);
        iface.TryGetValue("DNS", out var dns);
        peer.TryGetValue("PresharedKey", out var psk);
        peer.TryGetValue("AllowedIPs", out var allowed);
        iface.TryGetValue("MTU", out var mtuText);
        int? mtu = int.TryParse(mtuText, out var m) ? m : null;

        var ep = new VpnEndpoint(
            // Deterministic id from host:port + peer public key + interface address so
            // re-importing the SAME config is idempotent (duplicate detection) and a
            // changed config for the same endpoint replaces that record.
            Id: id ?? StableId(host, port, pub, address),
            DisplayName: displayName ?? DeriveName(host),
            Country: "",
            City: "",
            Host: host,
            Port: port,
            Protocol: VpnProtocol.WireGuard,
            PublicKey: pub,
            PresharedKey: string.IsNullOrWhiteSpace(psk) ? null : psk,
            AllowedIps: string.IsNullOrWhiteSpace(allowed) ? "0.0.0.0/0, ::/0" : allowed,
            Dns: string.IsNullOrWhiteSpace(dns) ? null : dns,
            Mtu: mtu,
            Address: FirstAddress(address));

        return new WireGuardConfig { PrivateKey = priv, Address = FirstAddress(address), Endpoint = ep };
    }

    /// <summary>Extracts the first IPv4/IPv6 address (with prefix) from an Address line.</summary>
    public static string? FirstAddress(string? addressLine)
    {
        if (string.IsNullOrWhiteSpace(addressLine)) return null;
        return addressLine.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
    }

    private static (string Host, int Port) SplitEndpoint(string endpoint)
    {
        var at = endpoint.LastIndexOf(':');
        if (at <= 0 || at == endpoint.Length - 1)
            throw new FormatException($"Endpoint '{endpoint}' must be host:port");
        var host = endpoint[..at].Trim().Trim('[', ']');
        if (!int.TryParse(endpoint[(at + 1)..], out var port) || port is < 1 or > 65535)
            throw new FormatException($"Endpoint '{endpoint}' has an invalid port");
        return (host, port);
    }

    /// <summary>Stable short id derived from the endpoint identity and peer key.</summary>
    private static string StableId(string host, int port, string publicKey, string? address)
    {
        var basis = $"{host.ToLowerInvariant()}:{port}|{publicKey}|{address ?? ""}";
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(basis));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private static string DeriveName(string host)
    {
        if (IPAddress.TryParse(host, out _)) return host;
        var firstLabel = host.Split('.').FirstOrDefault() ?? host;
        return string.IsNullOrWhiteSpace(firstLabel) ? host : firstLabel;
    }
}
