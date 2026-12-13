using RouteFit.Networking;
using Xunit;

public class RoutePlanTests
{
    [Fact]
    public void FullTunnel_Routes_Server_Direct_And_Default_Tunnel()
    {
        var plan = RoutePlan.BuildFullTunnel("198.51.100.7", 5, "192.168.1.1", 42, includeIpv6: false);
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "198.51.100.7/32" && !r.IsVpn);
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "0.0.0.0/0" && r.IsVpn);
        Assert.DoesNotContain(plan.ToAdd, r => r.DestinationPrefix == "::/0");
    }

    [Fact]
    public void FullTunnel_WithIpv6_Adds_Default6()
    {
        var plan = RoutePlan.BuildFullTunnel("198.51.100.7", 5, "192.168.1.1", 42, includeIpv6: true);
        Assert.Contains(plan.ToAdd, r => r.DestinationPrefix == "::/0" && r.IsVpn);
    }

    [Fact]
    public void SplitTunnel_Only_Lists_Destinations()
    {
        var plan = RoutePlan.BuildSplitTunnel(new[] { "10.0.0.0/8", "192.168.0.0/16" }, 42);
        Assert.Equal(2, plan.ToAdd.Count);
        Assert.All(plan.ToAdd, r => Assert.True(r.IsVpn));
    }

    [Fact]
    public void Invalid_Prefix_Rejected()
    {
        Assert.Throws<FormatException>(() => RouteEntry.ParsePrefix("10.0.0.0"));
        Assert.Throws<FormatException>(() => RouteEntry.ParsePrefix("10.0.0.0/99"));
    }

    [Fact]
    public void Duplicate_Routes_Fail_Applicability()
    {
        var plan = RoutePlan.BuildSplitTunnel(new[] { "10.0.0.0/8", "10.0.0.0/8" }, 42);
        Assert.False(plan.IsApplicable(out var reason));
        Assert.Contains("duplicate", reason);
    }
}

public class KillSwitchPolicyTests
{
    [Fact]
    public void Policy_Is_FailClosed_With_CatchAll_Block()
    {
        var policy = KillSwitchPolicy.Build("RouteFit", "10.66.0.1", new[] { "192.168.0.0/16" }, allowLan: true);
        Assert.True(policy.IsFailClosed);
        Assert.Contains(policy.Filters, f => f.Action == FilterAction.Block && f.RemotePrefix is null);
    }

    [Fact]
    public void Dns_Exception_Added_For_Valid_Server()
    {
        var policy = KillSwitchPolicy.Build("RouteFit", "1.1.1.1", Array.Empty<string>(), allowLan: false);
        Assert.Contains(policy.Filters, f => f.Name == "allow-dns-out" && f.RemotePrefix == "1.1.1.1/32");
    }

    [Fact]
    public void Lan_Blocked_When_Not_Allowed()
    {
        var policy = KillSwitchPolicy.Build("RouteFit", null, new[] { "192.168.0.0/16" }, allowLan: false);
        Assert.DoesNotContain(policy.Filters, f => f.Name.StartsWith("allow-lan"));
    }

    [Fact]
    public void Missing_Tunnel_Alias_Rejected()
    {
        Assert.Throws<ArgumentException>(() => KillSwitchPolicy.Build(null, null, Array.Empty<string>(), false));
    }
}
