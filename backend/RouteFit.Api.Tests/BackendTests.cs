using System.Security.Cryptography;
using System.Text;
using RouteFit.Api;
using Xunit;

public class StoreTests
{
    private static Store NewStore()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.db");
        var db = new Db(path); db.Migrate(); return new Store(db);
    }
    private static string Key() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private static Device Dev(string pub) => new(Guid.NewGuid().ToString("N"), pub, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false);

    [Fact] public void Device_Unique_PubKey()
    {
        var s = NewStore(); var pub = Key();
        var d = Dev(pub); s.CreateDevice(d);
        Assert.NotNull(s.FindDeviceByPubKey(pub));
        Assert.Equal(d.Id, s.FindDeviceById(d.Id)!.Id);
    }

    [Fact] public void Revoke_Device()
    {
        var s = NewStore(); var d = Dev(Key()); s.CreateDevice(d);
        s.RevokeDevice(d.Id);
        Assert.True(s.FindDeviceById(d.Id)!.Revoked);
    }

    [Fact] public void Peer_Allocation_Unique_And_Idempotent()
    {
        var s = NewStore();
        var p1 = s.AllocatePeer("devA", "srv1");
        var p2 = s.AllocatePeer("devB", "srv1");
        Assert.Equal("10.66.0.2", p1.AssignedIp);
        Assert.Equal("10.66.0.3", p2.AssignedIp);
        Assert.Equal(p1.AssignedIp, s.AllocatePeer("devA", "srv1").AssignedIp);
        s.RemovePeer("devA", "srv1");
        Assert.Null(s.FindPeer("devA", "srv1"));
    }

    [Fact] public void Server_Upsert_Healthy_Filter()
    {
        var s = NewStore(); var pub = Key();
        s.UpsertServer(new Server("s1","n","DE","FRA","203.0.113.9",51820,pub,true,0,100,DateTimeOffset.UtcNow,false));
        s.UpsertServer(new Server("s2","n","US","NYC","203.0.113.10",51820,pub,false,0,100,DateTimeOffset.UtcNow,false));
        Assert.Single(s.ListServers(true));
        Assert.Equal(2, s.ListServers(false).Count);
    }

    [Fact] public void No_Personal_Data_Columns()
    {
        // Schema must not contain email/password columns.
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.db");
        var db = new Db(path); db.Migrate();
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT sql FROM sqlite_master WHERE type='table'";
        using var r = cmd.ExecuteReader();
        var schema = new StringBuilder();
        while (r.Read()) schema.Append(r.GetString(0));
        var ddl = schema.ToString().ToLowerInvariant();
        Assert.DoesNotContain("email", ddl);
        Assert.DoesNotContain("password", ddl);
    }
}
