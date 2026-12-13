using RouteFit.Core;
using Xunit;

public class WireGuardKeysTests
{
    [Fact]
    public void GenerateKeyPair_Produces_32Byte_Base64_Keys()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        Assert.Equal(32, WireGuardKeys.FromBase64(priv).Length);
        Assert.Equal(32, WireGuardKeys.FromBase64(pub).Length);
    }

    [Fact]
    public void DerivePublicKey_Matches_Generated_Public()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        Assert.True(WireGuardKeys.KeysMatch(pub, WireGuardKeys.DerivePublicKey(priv)));
    }

    [Fact]
    public void Two_Keypairs_Differ()
    {
        var a = WireGuardKeys.GenerateKeyPair();
        var b = WireGuardKeys.GenerateKeyPair();
        Assert.False(WireGuardKeys.KeysMatch(a.PublicKeyBase64, b.PublicKeyBase64));
    }

    [Fact]
    public void Rejects_Wrong_Length_And_Garbage()
    {
        Assert.False(WireGuardKeys.IsValidKey("not-base64!!"));
        Assert.False(WireGuardKeys.IsValidKey(Convert.ToBase64String(new byte[31])));
        Assert.True(WireGuardKeys.IsValidKey(Convert.ToBase64String(new byte[32])));
    }

    [Fact]
    public void RenderClientConfig_Contains_Peer_And_Endpoint()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        var ep = new VpnEndpoint("id","Name","Country","City","vpn.example.net",51820,VpnProtocol.WireGuard,pub,Dns:"1.1.1.1");
        var cfg = WireGuardKeys.RenderClientConfig(priv, ep, "10.66.0.2/32");
        Assert.Contains("[Interface]", cfg);
        Assert.Contains("[Peer]", cfg);
        Assert.Contains("Endpoint = vpn.example.net:51820", cfg);
        Assert.Contains($"PublicKey = {pub}", cfg);
        Assert.Contains("DNS = 1.1.1.1", cfg);
        Assert.Contains("AllowedIPs = 0.0.0.0/0, ::/0", cfg);
    }
}

public class Rfc7748Tests
{
    [Fact]
    public void X25519_Rfc7748_TestVector()
    {
        // RFC 7748 section 6.1 Alice private key -> Alice public key.
        var priv = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
        var expected = "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a";
        var got = Convert.ToHexString(Chaos.NaCl.MontgomeryCurve25519.GetPublicKey(priv)).ToLowerInvariant();
        Assert.Equal(expected, got);
    }

    [Fact]
    public void Clamp_Sets_Expected_Bits()
    {
        var k = new byte[32];
        for (int i = 0; i < 32; i++) k[i] = 0xFF;
        WireGuardKeys.ClampPrivateKey(k);
        Assert.Equal(0xF8, k[0]);
        Assert.Equal(0x7F, k[31]);
    }
}
