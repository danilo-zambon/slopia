using Microsoft.Data.Sqlite;
using Slopia.Core.Models;

namespace Slopia.Server.Persistence;

public sealed class PlayerRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public required PrimaryStats Stats { get; set; }
    public int Hp { get; set; }
    public int Mp { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>
/// Persistência local em SQLite (modo WAL) estilo Minecraft Dedicated Server.
/// </summary>
public sealed class WorldDatabase
{
    private readonly string _connectionString;
    private readonly object _dbLock = new();

    public WorldDatabase(string dbPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private void InitializeSchema()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using var pragma = conn.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            pragma.ExecuteNonQuery();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS players (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    level INTEGER NOT NULL,
                    xp INTEGER NOT NULL,
                    str INTEGER NOT NULL,
                    vit INTEGER NOT NULL,
                    mag INTEGER NOT NULL,
                    spr INTEGER NOT NULL,
                    dex INTEGER NOT NULL,
                    lck INTEGER NOT NULL,
                    hp INTEGER NOT NULL,
                    mp INTEGER NOT NULL,
                    x INTEGER NOT NULL,
                    y INTEGER NOT NULL,
                    updated_at TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public PlayerRecord LoadOrCreatePlayer(string name, GridPos spawnPos, Random rng)
    {
        var normalizedName = name.Trim();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var select = conn.CreateCommand())
            {
                select.CommandText = """
                    SELECT id, name, level, xp, str, vit, mag, spr, dex, lck, hp, mp, x, y
                    FROM players
                    WHERE name = $name COLLATE NOCASE
                    LIMIT 1;
                    """;
                select.Parameters.AddWithValue("$name", normalizedName);

                using var reader = select.ExecuteReader();
                if (reader.Read())
                {
                    return new PlayerRecord
                    {
                        Id = reader.GetString(0),
                        Name = reader.GetString(1),
                        Level = reader.GetInt32(2),
                        Xp = reader.GetInt32(3),
                        Stats = new PrimaryStats(
                            reader.GetInt32(4),
                            reader.GetInt32(5),
                            reader.GetInt32(6),
                            reader.GetInt32(7),
                            reader.GetInt32(8),
                            reader.GetInt32(9)),
                        Hp = reader.GetInt32(10),
                        Mp = reader.GetInt32(11),
                        X = reader.GetInt32(12),
                        Y = reader.GetInt32(13)
                    };
                }
            }

            var stats = PrimaryStats.RollRandomStarter(rng);
            var derived = StatsCalculator.CalculateDerived(1, stats);
            var record = new PlayerRecord
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                Name = normalizedName,
                Level = 1,
                Xp = 0,
                Stats = stats,
                Hp = derived.MaxHp,
                Mp = derived.MaxMp,
                X = spawnPos.X,
                Y = spawnPos.Y
            };

            SavePlayerInternal(conn, record);
            return record;
        }
    }

    public void SavePlayer(PlayerRecord record)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            SavePlayerInternal(conn, record);
        }
    }

    private static void SavePlayerInternal(SqliteConnection conn, PlayerRecord record)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO players (id, name, level, xp, str, vit, mag, spr, dex, lck, hp, mp, x, y, updated_at)
            VALUES ($id, $name, $level, $xp, $str, $vit, $mag, $spr, $dex, $lck, $hp, $mp, $x, $y, $updatedAt)
            ON CONFLICT(id) DO UPDATE SET
                level = excluded.level,
                xp = excluded.xp,
                str = excluded.str,
                vit = excluded.vit,
                mag = excluded.mag,
                spr = excluded.spr,
                dex = excluded.dex,
                lck = excluded.lck,
                hp = excluded.hp,
                mp = excluded.mp,
                x = excluded.x,
                y = excluded.y,
                updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$id", record.Id);
        cmd.Parameters.AddWithValue("$name", record.Name);
        cmd.Parameters.AddWithValue("$level", record.Level);
        cmd.Parameters.AddWithValue("$xp", record.Xp);
        cmd.Parameters.AddWithValue("$str", record.Stats.Str);
        cmd.Parameters.AddWithValue("$vit", record.Stats.Vit);
        cmd.Parameters.AddWithValue("$mag", record.Stats.Mag);
        cmd.Parameters.AddWithValue("$spr", record.Stats.Spr);
        cmd.Parameters.AddWithValue("$dex", record.Stats.Dex);
        cmd.Parameters.AddWithValue("$lck", record.Stats.Lck);
        cmd.Parameters.AddWithValue("$hp", record.Hp);
        cmd.Parameters.AddWithValue("$mp", record.Mp);
        cmd.Parameters.AddWithValue("$x", record.X);
        cmd.Parameters.AddWithValue("$y", record.Y);
        cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }
}
