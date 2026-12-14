using RouteFit.Core;
using Xunit;

public class WireGuardConfigParserTests
{
    private static string Conf(string priv, string pub, string endpoint, string extra = "") => $"""
[Interface]
PrivateKey = {priv}
Address = 10.66.0.2/32
DNS = 1.1.1.1

[Peer]
PublicKey = {pub}
Endpoint = {endpoint}
AllowedIPs = 0.0.0.0/0, ::/0
{extra}
""";

    [Fact]
    public void Parses_Valid_Config()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        var cfg = WireGuardConfigParser.Parse(Conf(priv, pub, "vpn.example.net:51820"));
        Assert.Equal("vpn.example.net", cfg.Endpoint.Host);
        Assert.Equal(51820, cfg.Endpoint.Port);
        Assert.Equal(pub, cfg.Endpoint.PublicKey);
        Assert.Equal(priv, cfg.PrivateKey);
        Assert.Equal("10.66.0.2/32", cfg.Address);
        Assert.Equal("1.1.1.1", cfg.Endpoint.Dns);
        Assert.Equal(VpnProtocol.WireGuard, cfg.Endpoint.Protocol);
        Assert.True(cfg.Endpoint.IsConnectable);
    }

    [Fact]
    public void Parses_PresharedKey_And_Ipv6_Endpoint()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        var (_, psk) = WireGuardKeys.GenerateKeyPair();
        var baseConf = Conf(priv, pub, "[2001:db8::1]:51820");
        var cfg = WireGuardConfigParser.Parse(baseConf + "PresharedKey = " + psk + "\n");
        Assert.Equal(psk, cfg.Endpoint.PresharedKey);
        Assert.Equal("2001:db8::1", cfg.Endpoint.Host);
    }

    [Fact]
    public void Rejects_Missing_PrivateKey()
    {
        var (_, pub) = WireGuardKeys.GenerateKeyPair();
        var text = $"[Interface]\nAddress = 10.0.0.1/32\n[Peer]\nPublicKey = {pub}\nEndpoint = h:1\n";
        Assert.Throws<FormatException>(() => WireGuardConfigParser.Parse(text));
    }

    [Fact]
    public void Rejects_Invalid_Key()
    {
        Assert.Throws<FormatException>(() => WireGuardConfigParser.Parse(Conf("not-a-key", Convert.ToBase64String(new byte[32]), "h:1")));
    }

    [Fact]
    public void Rejects_Missing_Endpoint()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        var text = $"[Interface]\nPrivateKey = {priv}\n[Peer]\nPublicKey = {pub}\n";
        Assert.Throws<FormatException>(() => WireGuardConfigParser.Parse(text));
    }

    [Fact]
    public void Rejects_Bad_Port()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        Assert.Throws<FormatException>(() => WireGuardConfigParser.Parse(Conf(priv, pub, "host:99999")));
        Assert.Throws<FormatException>(() => WireGuardConfigParser.Parse(Conf(priv, pub, "no-port")));
    }

    [Fact]
    public void FirstAddress_Takes_First_Entry()
    {
        Assert.Equal("10.0.0.2/32", WireGuardConfigParser.FirstAddress("10.0.0.2/32, fd00::2/128"));
        Assert.Null(WireGuardConfigParser.FirstAddress(null));
    }
}
