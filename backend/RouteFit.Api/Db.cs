using Microsoft.Data.Sqlite;

namespace RouteFit.Api;

/// <summary>
/// SQLite data access for the pilot. Schema is created on startup (idempotent).
/// For production this maps cleanly to PostgreSQL; all SQL here is standard.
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
        CREATE TABLE IF NOT EXISTS users(
            id TEXT PRIMARY KEY, email TEXT UNIQUE NOT NULL, password_hash TEXT NOT NULL,
            password_salt TEXT NOT NULL, created_utc TEXT NOT NULL, plan TEXT NOT NULL,
            plan_expires_utc TEXT NULL);
        CREATE TABLE IF NOT EXISTS devices(
            id TEXT PRIMARY KEY, user_id TEXT NOT NULL, name TEXT NOT NULL,
            wg_public_key TEXT NOT NULL, created_utc TEXT NOT NULL, last_seen_utc TEXT NOT NULL,
            revoked INTEGER NOT NULL DEFAULT 0, FOREIGN KEY(user_id) REFERENCES users(id));
        CREATE TABLE IF NOT EXISTS servers(
            id TEXT PRIMARY KEY, name TEXT, country TEXT, city TEXT, public_endpoint TEXT,
            wg_port INTEGER, server_public_key TEXT, healthy INTEGER, active_peers INTEGER,
            capacity INTEGER, last_check_utc TEXT, supports_ipv6 INTEGER);
        CREATE TABLE IF NOT EXISTS peers(
            device_id TEXT NOT NULL, server_id TEXT NOT NULL, assigned_ip TEXT NOT NULL,
            assigned_ipv6 TEXT NULL, created_utc TEXT NOT NULL, PRIMARY KEY(device_id, server_id));
        CREATE TABLE IF NOT EXISTS refresh_tokens(
            token_hash TEXT PRIMARY KEY, user_id TEXT NOT NULL, device_id TEXT NOT NULL,
            expires_utc TEXT NOT NULL, revoked_utc TEXT NULL);
        CREATE INDEX IF NOT EXISTS ix_devices_user ON devices(user_id);
        CREATE INDEX IF NOT EXISTS ix_peers_server ON peers(server_id);
        """;
        cmd.ExecuteNonQuery();
    }
}
