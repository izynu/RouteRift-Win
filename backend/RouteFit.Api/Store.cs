using Microsoft.Data.Sqlite;

namespace RouteFit.Api;

/// <summary>Repository over SQLite. All parameters bound; no input interpolation.</summary>
public sealed class Store
{
    private readonly Db _db;
    public Store(Db db) => _db = db;

    private static string Ts(DateTimeOffset d) => d.UtcDateTime.ToString("o");
    private static DateTimeOffset ParseTs(string s) => DateTimeOffset.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);

    // ---- devices (anonymous) ----
    public Device? FindDeviceById(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,wg_public_key,secret_hash,created_utc,last_seen_utc,revoked FROM devices WHERE id=@i";
        cmd.Parameters.AddWithValue("@i", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? Map(r) : null;
    }

    public Device? FindDeviceByPubKey(string pub)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,wg_public_key,secret_hash,created_utc,last_seen_utc,revoked FROM devices WHERE wg_public_key=@k";
        cmd.Parameters.AddWithValue("@k", pub);
        using var r = cmd.ExecuteReader();
        return r.Read() ? Map(r) : null;
    }

    public void CreateDevice(Device d)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO devices(id,wg_public_key,secret_hash,created_utc,last_seen_utc,revoked) VALUES(@i,@k,@s,@c,@s2,0)";
        cmd.Parameters.AddWithValue("@i", d.Id);
        cmd.Parameters.AddWithValue("@k", d.WgPublicKey);
        cmd.Parameters.AddWithValue("@s", d.SecretHash);
        cmd.Parameters.AddWithValue("@c", Ts(d.CreatedUtc));
        cmd.Parameters.AddWithValue("@s2", Ts(d.LastSeenUtc));
        cmd.ExecuteNonQuery();
    }

    public void RevokeDevice(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE devices SET revoked=1 WHERE id=@i";
        cmd.Parameters.AddWithValue("@i", id);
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

    private static Device Map(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), ParseTs(r.GetString(3)), ParseTs(r.GetString(4)), r.GetInt32(5) != 0);

    // ---- servers ----
    public void UpsertServer(Server s)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"INSERT INTO servers(id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6,agent_url,agent_key,last_heartbeat_utc,maintenance)
            VALUES(@i,@n,@co,@ci,@pe,@p,@k,@h,@ap,@cap,@lc,@v6,@au,@ak,@hb,@mt)
            ON CONFLICT(id) DO UPDATE SET name=@n,country=@co,city=@ci,public_endpoint=@pe,wg_port=@p,server_public_key=@k,healthy=@h,active_peers=@ap,capacity=@cap,last_check_utc=@lc,supports_ipv6=@v6,agent_url=@au,agent_key=@ak,last_heartbeat_utc=@hb,maintenance=@mt";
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
        cmd.Parameters.AddWithValue("@au", (object?)s.AgentUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ak", (object?)s.AgentKey ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@hb", s.LastHeartbeatUtc is { } hb ? Ts(hb) : DBNull.Value);
        cmd.Parameters.AddWithValue("@mt", s.Maintenance ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public List<Server> ListServers(bool healthyOnly)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6,agent_url,agent_key,last_heartbeat_utc,maintenance FROM servers" + (healthyOnly ? " WHERE healthy=1" : "") + " ORDER BY country,city,name";
        using var r = cmd.ExecuteReader();
        var list = new List<Server>();
        while (r.Read())
            list.Add(MapServer(r));
        return list;
    }

    public Server? FindServer(string id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,name,country,city,public_endpoint,wg_port,server_public_key,healthy,active_peers,capacity,last_check_utc,supports_ipv6,agent_url,agent_key,last_heartbeat_utc,maintenance FROM servers WHERE id=@i";
        cmd.Parameters.AddWithValue("@i", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapServer(r) : null;
    }

    private static Server MapServer(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5),
        r.GetString(6), r.GetInt32(7) != 0, r.GetInt32(8), r.GetInt32(9), ParseTs(r.GetString(10)), r.GetInt32(11) != 0,
        r.IsDBNull(12) ? null : r.GetString(12), r.IsDBNull(13) ? null : r.GetString(13),
        r.IsDBNull(14) ? null : ParseTs(r.GetString(14)), r.GetInt32(15) != 0);

    // ---- peers ----
    public Peer? FindPeer(string deviceId, string serverId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT device_id,server_id,assigned_ip,assigned_ipv6,created_utc,installed,revocation_pending FROM peers WHERE device_id=@d AND server_id=@s";
        cmd.Parameters.AddWithValue("@d", deviceId);
        cmd.Parameters.AddWithValue("@s", serverId);
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapPeer(r) : null;
    }

    /// <summary>Allocates the next free 10.66.0.x IP for a server; idempotent per device.</summary>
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
                if (int.TryParse(ip.Split('.').Last(), out var n)) used.Add(n);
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

    private static Peer MapPeer(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
        ParseTs(r.GetString(4)), r.GetInt32(5) != 0, r.GetInt32(6) != 0);

    public void SetPeerInstalled(string deviceId, string serverId, bool installed)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE peers SET installed=@i, revocation_pending=0 WHERE device_id=@d AND server_id=@s";
        cmd.Parameters.AddWithValue("@i", installed ? 1 : 0);
        cmd.Parameters.AddWithValue("@d", deviceId);
        cmd.Parameters.AddWithValue("@s", serverId);
        cmd.ExecuteNonQuery();
    }

    public void MarkRevocationPending(string deviceId, string serverId, bool pending)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE peers SET revocation_pending=@p WHERE device_id=@d AND server_id=@s";
        cmd.Parameters.AddWithValue("@p", pending ? 1 : 0);
        cmd.Parameters.AddWithValue("@d", deviceId);
        cmd.Parameters.AddWithValue("@s", serverId);
        cmd.ExecuteNonQuery();
    }

    public List<Peer> ListPeersForDevice(string deviceId)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT device_id,server_id,assigned_ip,assigned_ipv6,created_utc,installed,revocation_pending FROM peers WHERE device_id=@d";
        cmd.Parameters.AddWithValue("@d", deviceId);
        using var r = cmd.ExecuteReader();
        var list = new List<Peer>();
        while (r.Read()) list.Add(MapPeer(r));
        return list;
    }

    public List<Peer> ListPendingRevocations()
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT device_id,server_id,assigned_ip,assigned_ipv6,created_utc,installed,revocation_pending FROM peers WHERE revocation_pending=1";
        using var r = cmd.ExecuteReader();
        var list = new List<Peer>();
        while (r.Read()) list.Add(MapPeer(r));
        return list;
    }

    // ---- gateway health ----
    public void RecordHeartbeat(string serverId, bool healthy)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE servers SET last_heartbeat_utc=@t, healthy=@h, last_check_utc=@t WHERE id=@s";
        cmd.Parameters.AddWithValue("@t", Ts(DateTimeOffset.UtcNow));
        cmd.Parameters.AddWithValue("@h", healthy ? 1 : 0);
        cmd.Parameters.AddWithValue("@s", serverId);
        cmd.ExecuteNonQuery();
        using var h = c.CreateCommand();
        h.CommandText = "INSERT INTO server_health_history(server_id,healthy,at_utc) VALUES(@s,@h,@t)";
        h.Parameters.AddWithValue("@s", serverId);
        h.Parameters.AddWithValue("@h", healthy ? 1 : 0);
        h.Parameters.AddWithValue("@t", Ts(DateTimeOffset.UtcNow));
        h.ExecuteNonQuery();
    }

    /// <summary>Returns only servers whose heartbeat is recent AND healthy AND not in maintenance.</summary>
    public List<Server> ListAvailableServers(TimeSpan maxAge)
    {
        var cutoff = DateTimeOffset.UtcNow - maxAge;
        return ListServers(healthyOnly: false)
            .Where(s => s.Healthy && !s.Maintenance && s.LastHeartbeatUtc is { } hb && hb >= cutoff)
            .ToList();
    }
}
