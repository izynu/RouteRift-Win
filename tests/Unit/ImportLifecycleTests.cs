using RouteFit.Core;
using Xunit;

public class ImportLifecycleTests
{
    private static string Conf(string host = "nl.vpnbook.test")
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        return $"[Interface]\nPrivateKey = {priv}\nAddress = 10.66.0.2/32\nDNS = 1.1.1.1\n\n[Peer]\nPublicKey = {pub}\nEndpoint = {host}:51820\nAllowedIPs = 0.0.0.0/0\n";
    }

    [Fact]
    public void SameConfig_Yields_Same_Id_For_Duplicate_Detection()
    {
        var text = Conf();
        var a = WireGuardConfigParser.Parse(text);
        var b = WireGuardConfigParser.Parse(text);
        Assert.Equal(a.Endpoint.Id, b.Endpoint.Id); // deterministic -> duplicate detected
    }

    [Fact]
    public void DifferentEndpoint_Yields_Different_Id()
    {
        var a = WireGuardConfigParser.Parse(Conf("nl.vpnbook.test"));
        var b = WireGuardConfigParser.Parse(Conf("de.vpnbook.test"));
        Assert.NotEqual(a.Endpoint.Id, b.Endpoint.Id);
    }

    [Fact]
    public void Invalid_Config_Rejected()
    {
        Assert.ThrowsAny<Exception>(() => WireGuardConfigParser.Parse("[Interface]\nPrivateKey = bad\n"));
        Assert.ThrowsAny<Exception>(() => WireGuardConfigParser.Parse(""));
    }

    [Fact]
    public void ProfileStore_Supports_Multiple_Saved()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.json");
        var store = new ProfileStore(path);
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        store.AddOrUpdate(new VpnEndpoint("a", "A", "", "", "a.test", 1, VpnProtocol.WireGuard, pub));
        store.AddOrUpdate(new VpnEndpoint("b", "B", "", "", "b.test", 1, VpnProtocol.WireGuard, pub));
        Assert.Equal(2, store.List().Count);
        store.Remove("a");
        Assert.Single(store.List());
        File.Delete(path);
    }

    [Fact]
    public void Config_Text_Never_Contains_A_Second_Copy_Of_Key_After_Render()
    {
        var (priv, pub) = WireGuardKeys.GenerateKeyPair();
        var ep = new VpnEndpoint("x", "X", "", "", "h.test", 51820, VpnProtocol.WireGuard, pub, Dns: "1.1.1.1", Address: "10.0.0.2/32");
        var rendered = WireGuardKeys.RenderClientConfig(priv, ep, "10.0.0.2/32");
        // The private key appears exactly once (Interface section), never in [Peer].
        var count = rendered.Split('\n').Count(l => l.StartsWith("PrivateKey ="));
        Assert.Equal(1, count);
    }
}
