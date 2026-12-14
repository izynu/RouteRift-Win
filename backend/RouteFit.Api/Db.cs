using Microsoft.Data.Sqlite;

namespace RouteFit.Api;

/// <summary>
/// SQLite data access for the pilot. Schema created on startup (idempotent).
/// The schema stores no personal data: no email, no password, no raw IP.
/// </summary>
public sealed class Db
{
    private readonly string _connectionString;

    public Db(string path)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
    }

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var pragma = c.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        pragma.ExecuteNonQuery();
        return c;
    }

    public void Migrate()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
        CREATE TABLE IF NOT EXISTS devices(
            id TEXT PRIMARY KEY,
            wg_public_key TEXT NOT NULL,
            secret_hash TEXT NOT NULL,
            created_utc TEXT NOT NULL,
            last_seen_utc TEXT NOT NULL,
            revoked INTEGER NOT NULL DEFAULT 0);
        CREATE UNIQUE INDEX IF NOT EXISTS ix_devices_pubkey ON devices(wg_public_key);
        CREATE TABLE IF NOT EXISTS servers(
            id TEXT PRIMARY KEY, name TEXT, country TEXT, city TEXT, public_endpoint TEXT,
            wg_port INTEGER, server_public_key TEXT, healthy INTEGER, active_peers INTEGER,
            capacity INTEGER, last_check_utc TEXT, supports_ipv6 INTEGER,
            agent_url TEXT, agent_key TEXT, last_heartbeat_utc TEXT, maintenance INTEGER DEFAULT 0);
        CREATE TABLE IF NOT EXISTS peers(
            device_id TEXT NOT NULL, server_id TEXT NOT NULL, assigned_ip TEXT NOT NULL,
            assigned_ipv6 TEXT NULL, created_utc TEXT NOT NULL,
            installed INTEGER NOT NULL DEFAULT 0, revocation_pending INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY(device_id, server_id));
        CREATE INDEX IF NOT EXISTS ix_peers_server ON peers(server_id);
        CREATE TABLE IF NOT EXISTS server_health_history(
            id INTEGER PRIMARY KEY AUTOINCREMENT, server_id TEXT NOT NULL,
            healthy INTEGER NOT NULL, at_utc TEXT NOT NULL);
        """;
        cmd.ExecuteNonQuery();
    }
}
