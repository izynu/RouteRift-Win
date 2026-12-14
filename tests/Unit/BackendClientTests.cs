using RouteFit.Core;
using Xunit;

public class BackendClientTests
{
    [Fact]
    public void BuildWireGuardConfig_FromProvisioned_IsValidConfig()
    {
        var (priv, _) = WireGuardKeys.GenerateKeyPair();
        var (_, serverPub) = WireGuardKeys.GenerateKeyPair();
        var cfg = new BackendClient.ProvisionedConfig("srv1", "203.0.113.5", 51820, serverPub,
            "10.66.0.7/32", "10.66.0.1", "0.0.0.0/0, ::/0", 1420);
        var text = BackendClient.BuildWireGuardConfig(cfg, priv);
        Assert.Contains("[Interface]", text);
        Assert.Contains("[Peer]", text);
        Assert.Contains("Endpoint = 203.0.113.5:51820", text);
        Assert.Contains($"PublicKey = {serverPub}", text);
        Assert.Contains("Address = 10.66.0.7/32", text);
        Assert.Contains("DNS = 10.66.0.1", text);
        Assert.Contains("MTU = 1420", text);
        // Round-trips through our own parser.
        var parsed = WireGuardConfigParser.Parse(text);
        Assert.Equal("203.0.113.5", parsed.Endpoint.Host);
        Assert.Equal(51820, parsed.Endpoint.Port);
    }

    [Fact]
    public void ProvisionedConfig_Never_Contains_PrivateKey_In_Transport_Type()
    {
        // The ProvisionedConfig record has no private-key field by design.
        var props = typeof(BackendClient.ProvisionedConfig).GetProperties().Select(p => p.Name).ToList();
        Assert.DoesNotContain(props, n => n.Contains("Private", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BackendClient_Requires_Auth_To_Provision()
    {
        var client = new BackendClient("https://example.invalid", new HttpClient());
        await Assert.ThrowsAsync<BackendException>(() => client.ProvisionAsync(null, default));
    }
}
