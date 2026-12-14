using Microsoft.Data.Sqlite;

namespace RouteFit.Api;

/// <summary>Repository methods over SQLite. All parameters are bound; no string interpolation of input.</summary>
public sealed class Store
{
    private readonly Db _db;
    public Store(Db db) => _db = db;

    private static string Ts(DateTimeOffset d) => d.UtcDateTime.ToString("o");
    private static DateTimeOffset ParseTs(string s) => DateTimeOffset.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);

    // ---- users ----
    public User? FindUserByEmail(string email)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,email,password_hash,password_salt,created_utc,plan,plan_expires_utc FROM users WHERE email=@e";
        cmd.Parameters.AddWithValue("@e", email.ToLowerInvariant());
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapUser(r) : null;
    }

    public User? FindUser(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,email,password_hash,password_salt,created_utc,plan,plan_expires_utc FROM users WHERE id=@id";
        cmd.Parameters.AddWithValue("@id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapUser(r) : null;
    }

    public void CreateUser(User u)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO users(id,email,password_hash,password_salt,created_utc,plan,plan_expires_utc) VALUES(@i,@e,@h,@s,@c,@p,@x)";
        cmd.Parameters.AddWithValue("@i", u.Id);
        cmd.Parameters.AddWithValue("@e", u.Email.ToLowerInvariant());
        cmd.Parameters.AddWithValue("@h", u.PasswordHash);
        cmd.Parameters.AddWithValue("@s", u.PasswordSalt);
        cmd.Parameters.AddWithValue("@c", Ts(u.CreatedUtc));
        cmd.Parameters.AddWithValue("@p", u.Plan);
        cmd.Parameters.AddWithValue("@x", u.PlanExpiresUtc is { } e ? Ts(e) : DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static User MapUser(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), ParseTs(r.GetString(4)),
        r.GetString(5), r.IsDBNull(6) ? null : ParseTs(r.GetString(6)));

    // ---- devices ----
    public void CreateDevice(Device d)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO devices(id,user_id,name,wg_public_key,created_utc,last_seen_utc,revoked) VALUES(@i,@u,@n,@k,@c,@s,0)";
        cmd.Parameters.AddWithValue("@i", d.Id);
        cmd.Parameters.AddWithValue("@u", d.UserId);
        cmd.Parameters.AddWithValue("@n", d.Name);
        cmd.Parameters.AddWithValue("@k", d.WgPublicKey);
        cmd.Parameters.AddWithValue("@c", Ts(d.CreatedUtc));
        cmd.Parameters.AddWithValue("@s", Ts(d.LastSeenUtc));
        cmd.ExecuteNonQuery();
    }

    public List<Device> ListDevices(string userId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,wg_public_key,created_utc,last_seen_utc,revoked FROM devices WHERE user_id=@u ORDER BY created_utc";
        cmd.Parameters.AddWithValue("@u", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Device>();
        while (r.Read()) list.Add(new Device(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), ParseTs(r.GetString(4)), ParseTs(r.GetString(5)), r.GetInt32(6) != 0));
        return list;
    }

    public Device? FindDevice(string id, string userId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,wg_public_key,created_utc,last_seen_utc,revoked FROM devices WHERE id=@i AND user_id=@u";
        cmd.Parameters.AddWithValue("@i", id);
        cmd.Parameters.AddWithValue("@u", userId);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new Device(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), ParseTs(r.GetString(4)), ParseTs(r.GetString(5)), r.GetInt32(6) != 0) : null;
    }

    public void RevokeDevice(string id, string userId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE devices SET revoked=1 WHERE id=@i AND user_id=@u";
        cmd.Parameters.AddWithValue("@i", id);
        cmd.Parameters.AddWithValue("@u", userId);
        cmd.ExecuteNonQuery();
    }

    public void TouchDevice(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE devices SET last_seen_utc=@s WHERE id=@i";
        cmd.Parameters.AddWithValue("@i", id);
        cmd.Parameters.AddWithValue("@s", Ts(DateTimeOffset.UtcNow));
        cmd.ExecuteNonQuery();
    }

    public int CountActiveDevices(string userId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM devices WHERE user_id=@u AND revoked=0";
        cmd.Parameters.AddWithValue("@u", userId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ---- servers ----
    public void UpsertServer(Server s)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"INSERT INTO servers(id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6)
            VALUES(@i,@n,@co,@ci,@pe,@p,@k,@h,@ap,@cap,@lc,@v6)
            ON CONFLICT(id) DO UPDATE SET name=@n,country=@co,city=@ci,public_endpoint=@pe,wg_port=@p,server_public_key=@k,healthy=@h,active_peers=@ap,capacity=@cap,last_check_utc=@lc,supports_ipv6=@v6";
        cmd.Parameters.AddWithValue("@i", s.Id);
        cmd.Parameters.AddWithValue("@n", s.Name);
        cmd.Parameters.AddWithValue("@co", s.Country);
        cmd.Parameters.AddWithValue("@ci", s.City);
        cmd.Parameters.AddWithValue("@pe", s.PublicEndpoint);
        cmd.Parameters.AddWithValue("@p", s.WgPort);
        cmd.Parameters.AddWithValue("@k", s.ServerPublicKey);
        cmd.Parameters.AddWithValue("@h", s.Healthy ? 1 : 0);
        cmd.Parameters.AddWithValue("@ap", s.ActivePeers);
        cmd.Parameters.AddWithValue("@cap", s.Capacity);
        cmd.Parameters.AddWithValue("@lc", Ts(s.LastCheckUtc));
        cmd.Parameters.AddWithValue("@v6", s.SupportsIpv6 ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public List<Server> ListServers(bool healthyOnly)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6 FROM servers" + (healthyOnly ? " WHERE healthy=1" : "") + " ORDER BY country,city,name";
        using var r = cmd.ExecuteReader();
        var list = new List<Server>();
        while (r.Read())
            list.Add(new Server(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetString(6), r.GetInt32(7) != 0, r.GetInt32(8), r.GetInt32(9), ParseTs(r.GetString(10)), r.GetInt32(11) != 0));
        return list;
    }

    public Server? FindServer(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6 FROM servers WHERE id=@i";
        cmd.Parameters.AddWithValue("@i", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new Server(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetString(6), r.GetInt32(7) != 0, r.GetInt32(8), r.GetInt32(9), ParseTs(r.GetString(10)), r.GetInt32(11) != 0) : null;
    }

    // ---- peers ----
    public Peer? FindPeer(string deviceId, string serverId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT device_id,server_id,assigned_ip,assigned_ipv6,created_utc FROM peers WHERE device_id=@d AND server_id=@s";
        cmd.Parameters.AddWithValue("@d", deviceId);
        cmd.Parameters.AddWithValue("@s", serverId);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new Peer(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), ParseTs(r.GetString(4))) : null;
    }

    /// <summary>Allocates the next free 10.66.0.x IP for a server and records the peer.</summary>
    public Peer AllocatePeer(string deviceId, string serverId)
    {
        var existing = FindPeer(deviceId, serverId);
        if (existing is not null) return existing;

        using var c = _db.Open();
        using var tx = c.BeginTransaction();
        var used = new HashSet<int>();
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT assigned_ip FROM peers WHERE server_id=@s";
            q.Parameters.AddWithValue("@s", serverId);
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var ip = r.GetString(0);
                var last = ip.Split('.').Last();
                if (int.TryParse(last, out var n)) used.Add(n);
            }
        }
        int next = 2;
        while (used.Contains(next) && next < 254) next++;
        if (next >= 254) throw new InvalidOperationException("server peer pool exhausted");
        var assigned = $"10.66.0.{next}";

        using (var ins = c.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO peers(device_id,server_id,assigned_ip,assigned_ipv6,created_utc) VALUES(@d,@s,@ip,NULL,@c)";
            ins.Parameters.AddWithValue("@d", deviceId);
            ins.Parameters.AddWithValue("@s", serverId);
            ins.Parameters.AddWithValue("@ip", assigned);
            ins.Parameters.AddWithValue("@c", Ts(DateTimeOffset.UtcNow));
            ins.ExecuteNonQuery();
        }
        tx.Commit();
        return new Peer(deviceId, serverId, assigned, null, DateTimeOffset.UtcNow);
    }

    public void RemovePeer(string deviceId, string serverId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM peers WHERE device_id=@d AND server_id=@s";
        cmd.Parameters.AddWithValue("@d", deviceId);
        cmd.Parameters.AddWithValue("@s", serverId);
        cmd.ExecuteNonQuery();
    }

    public int CountPeers(string serverId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM peers WHERE server_id=@s";
        cmd.Parameters.AddWithValue("@s", serverId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ---- refresh tokens ----
    public void SaveRefresh(RefreshToken t)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO refresh_tokens(token_hash,user_id,device_id,expires_utc,revoked_utc) VALUES(@h,@u,@d,@e,NULL)";
        cmd.Parameters.AddWithValue("@h", t.TokenHash);
        cmd.Parameters.AddWithValue("@u", t.UserId);
        cmd.Parameters.AddWithValue("@d", t.DeviceId);
        cmd.Parameters.AddWithValue("@e", Ts(t.ExpiresUtc));
        cmd.ExecuteNonQuery();
    }

    public RefreshToken? FindRefresh(string hash)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT token_hash,user_id,device_id,expires_utc,revoked_utc FROM refresh_tokens WHERE token_hash=@h";
        cmd.Parameters.AddWithValue("@h", hash);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new RefreshToken(r.GetString(0), r.GetString(1), r.GetString(2), ParseTs(r.GetString(3)), r.IsDBNull(4) ? null : ParseTs(r.GetString(4))) : null;
    }

    public void RevokeRefresh(string hash)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE refresh_tokens SET revoked_utc=@r WHERE token_hash=@h";
        cmd.Parameters.AddWithValue("@h", hash);
        cmd.Parameters.AddWithValue("@r", Ts(DateTimeOffset.UtcNow));
        cmd.ExecuteNonQuery();
    }
}
