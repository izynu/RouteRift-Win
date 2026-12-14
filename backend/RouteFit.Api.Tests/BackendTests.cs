using RouteFit.Api;
using Xunit;

public class PasswordsTests
{
    [Fact] public void Hash_Verify_RoundTrip() { var (h,s)=Passwords.Hash("CorrectHorse9"); Assert.True(Passwords.Verify("CorrectHorse9",h,s)); }
    [Fact] public void Wrong_Password_Fails() { var (h,s)=Passwords.Hash("CorrectHorse9"); Assert.False(Passwords.Verify("wrong",h,s)); }
    [Fact] public void Short_Password_Rejected() => Assert.Throws<ArgumentException>(() => Passwords.Hash("short"));
    [Fact] public void Salts_Differ() { var a=Passwords.Hash("SamePass123"); var b=Passwords.Hash("SamePass123"); Assert.NotEqual(a.Salt,b.Salt); }
}

public class TokensTests
{
    [Fact] public void Access_Token_Validates()
    {
        var t = new Tokens("0123456789abcdef0123456789abcdef");
        var token = t.CreateAccessToken("user1","dev1");
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        handler.InboundClaimTypeMap.Clear(); // keep "sub" as-is, matching server MapInboundClaims=false
        var p = handler.ValidateToken(token, t.ValidationParameters, out _);
        Assert.Equal("user1", p.FindFirst("sub")?.Value);
        Assert.Equal("dev1", p.FindFirst("device")?.Value);
    }
    [Fact] public void Short_Signing_Key_Rejected() => Assert.Throws<ArgumentException>(() => new Tokens("short"));
    [Fact] public void Refresh_Hash_Stable() { var (raw,hash)=new Tokens("0123456789abcdef0123456789abcdef").CreateRefreshToken(); Assert.Equal(hash, Tokens.HashRefresh(raw)); }
}

public class StoreTests
{
    private static Store NewStore(out Db db)
    {
        var path = Path.Combine(Path.GetTempPath(), $"rf-{Guid.NewGuid():N}.db");
        db = new Db(path); db.Migrate(); return new Store(db);
    }

    [Fact] public void Create_And_Find_User()
    {
        var s = NewStore(out _);
        var (h,salt)=Passwords.Hash("CorrectHorse9");
        var u = new User("u1","x@y.com",h,salt,DateTimeOffset.UtcNow,"free",null);
        s.CreateUser(u);
        Assert.Equal("u1", s.FindUserByEmail("X@Y.COM")?.Id);   // email lowercased
        Assert.NotNull(s.FindUser("u1"));
    }

    [Fact] public void Device_Limit_And_Revoke()
    {
        var s = NewStore(out _);
        var (h,salt)=Passwords.Hash("CorrectHorse9");
        s.CreateUser(new User("u1","a@b.com",h,salt,DateTimeOffset.UtcNow,"free",null));
        for (int i=0;i<3;i++) s.CreateDevice(new Device($"d{i}","u1",$"dev{i}",Convert.ToBase64String(new byte[32]),DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,false));
        Assert.Equal(3, s.CountActiveDevices("u1"));
        s.RevokeDevice("d1","u1");
        Assert.Equal(2, s.CountActiveDevices("u1"));
    }

    [Fact] public void Peer_Allocation_Is_Unique_And_Idempotent()
    {
        var s = NewStore(out _);
        var p1 = s.AllocatePeer("devA","srv1");
        var p2 = s.AllocatePeer("devB","srv1");
        Assert.Equal("10.66.0.2", p1.AssignedIp);
        Assert.Equal("10.66.0.3", p2.AssignedIp);
        Assert.Equal(p1.AssignedIp, s.AllocatePeer("devA","srv1").AssignedIp); // idempotent
        s.RemovePeer("devA","srv1");
        Assert.Null(s.FindPeer("devA","srv1"));
    }

    [Fact] public void Server_Upsert_And_List_Healthy_Only()
    {
        var s = NewStore(out _);
        var pub = Convert.ToBase64String(new byte[32]);
        s.UpsertServer(new Server("s1","n","DE","FRA","203.0.113.9",51820,pub,true,0,100,DateTimeOffset.UtcNow,false));
        s.UpsertServer(new Server("s2","n","US","NYC","203.0.113.10",51820,pub,false,0,100,DateTimeOffset.UtcNow,false));
        Assert.Single(s.ListServers(healthyOnly:true));
        Assert.Equal(2, s.ListServers(healthyOnly:false).Count);
    }

    [Fact] public void Refresh_Revoke()
    {
        var s = NewStore(out _);
        s.SaveRefresh(new RefreshToken("h1","u1","d1",DateTimeOffset.UtcNow.AddDays(1),null));
        Assert.NotNull(s.FindRefresh("h1"));
        s.RevokeRefresh("h1");
        Assert.NotNull(s.FindRefresh("h1")!.RevokedUtc);
    }
}
