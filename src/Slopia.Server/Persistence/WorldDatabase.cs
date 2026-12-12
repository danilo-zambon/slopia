using System.Text.Json;
using Microsoft.Data.Sqlite;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;

namespace Slopia.Server.Persistence;

public sealed class PlayerRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public int UnspentStatPoints { get; set; }
    public int UnspentSkillPoints { get; set; }
    public string BirthClassId { get; set; } = "guerreiro";
    public string SpecializedClassId { get; set; } = "guerreiro";
    public required PrimaryStats Stats { get; set; }
    public int Hp { get; set; }
    public int Mp { get; set; }
    public int X { get; set; }
    public int Y { get; set; }

    public EquipmentLoadout Equipment { get; set; } = new();
    public List<ItemInstance> Inventory { get; set; } = [];
    public List<string> UnlockedNodeIds { get; set; } = [];
}

/// <summary>
/// Persistência local em SQLite (modo WAL) v2 com suporte a Classe Dupla, 9 slots de equipamento,
/// inventário, árvores desbloqueadas e migração automática de bancos da Fase 1.
/// </summary>
public sealed class WorldDatabase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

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

            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
                pragma.ExecuteNonQuery();
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS players (
                        id TEXT PRIMARY KEY,
                        name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        level INTEGER NOT NULL,
                        xp INTEGER NOT NULL,
                        unspent_stat_points INTEGER NOT NULL DEFAULT 0,
                        unspent_skill_points INTEGER NOT NULL DEFAULT 0,
                        birth_class_id TEXT NOT NULL DEFAULT 'guerreiro',
                        specialized_class_id TEXT NOT NULL DEFAULT 'guerreiro',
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
                        equipment_json TEXT NOT NULL DEFAULT '{}',
                        inventory_json TEXT NOT NULL DEFAULT '[]',
                        unlocked_nodes_json TEXT NOT NULL DEFAULT '[]',
                        updated_at TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS bestiary_templates (
                        template_key TEXT PRIMARY KEY,
                        monster_name TEXT NOT NULL,
                        biome TEXT NOT NULL,
                        level_bracket INTEGER NOT NULL,
                        skills_json TEXT NOT NULL,
                        generated_by_llm INTEGER NOT NULL DEFAULT 0,
                        updated_at TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS ai_item_pool (
                        id TEXT PRIMARY KEY,
                        level_bracket INTEGER NOT NULL,
                        rarity INTEGER NOT NULL,
                        item_json TEXT NOT NULL,
                        created_at TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS player_skill_trees (
                        player_id TEXT NOT NULL,
                        node_id TEXT NOT NULL,
                        node_json TEXT NOT NULL,
                        PRIMARY KEY (player_id, node_id)
                    );
                    """;
                cmd.ExecuteNonQuery();
            }

            EnsureMigrationColumns(conn);
        }
    }

    private static void EnsureMigrationColumns(SqliteConnection conn)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var info = conn.CreateCommand())
        {
            info.CommandText = "PRAGMA table_info(players);";
            using var reader = info.ExecuteReader();
            while (reader.Read())
            {
                existing.Add(reader.GetString(1));
            }
        }

        var requiredColumns = new (string Name, string Definition)[]
        {
            ("unspent_stat_points", "INTEGER NOT NULL DEFAULT 0"),
            ("unspent_skill_points", "INTEGER NOT NULL DEFAULT 0"),
            ("birth_class_id", "TEXT NOT NULL DEFAULT 'guerreiro'"),
            ("specialized_class_id", "TEXT NOT NULL DEFAULT 'guerreiro'"),
            ("equipment_json", "TEXT NOT NULL DEFAULT '{}'"),
            ("inventory_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("unlocked_nodes_json", "TEXT NOT NULL DEFAULT '[]'")
        };

        foreach (var (colName, colDef) in requiredColumns)
        {
            if (existing.Contains(colName))
                continue;

            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE players ADD COLUMN {colName} {colDef};";
            alter.ExecuteNonQuery();
        }
    }

    public PlayerRecord LoadOrCreatePlayer(
        string name,
        GridPos spawnPos,
        ClassCatalog classes,
        string? requestedSpecializedClassId,
        Random rng)
    {
        var normalizedName = name.Trim();
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var select = conn.CreateCommand())
            {
                select.CommandText = """
                    SELECT id, name, level, xp, unspent_stat_points, unspent_skill_points,
                           birth_class_id, specialized_class_id,
                           str, vit, mag, spr, dex, lck, hp, mp, x, y,
                           equipment_json, inventory_json, unlocked_nodes_json
                    FROM players
                    WHERE name = $name COLLATE NOCASE
                    LIMIT 1;
                    """;
                select.Parameters.AddWithValue("$name", normalizedName);

                using var reader = select.ExecuteReader();
                if (reader.Read())
                {
                    var equipDict = DeserializeOrDefault(reader.GetString(18), new Dictionary<EquipmentSlot, ItemInstance>());
                    var invList = DeserializeOrDefault(reader.GetString(19), new List<ItemInstance>());
                    var unlocked = DeserializeOrDefault(reader.GetString(20), new List<string>());

                    var loaded = new PlayerRecord
                    {
                        Id = reader.GetString(0),
                        Name = reader.GetString(1),
                        Level = reader.GetInt32(2),
                        Xp = reader.GetInt32(3),
                        UnspentStatPoints = reader.GetInt32(4),
                        UnspentSkillPoints = reader.GetInt32(5),
                        BirthClassId = reader.GetString(6),
                        SpecializedClassId = reader.GetString(7),
                        Stats = new PrimaryStats(
                            reader.GetInt32(8),
                            reader.GetInt32(9),
                            reader.GetInt32(10),
                            reader.GetInt32(11),
                            reader.GetInt32(12),
                            reader.GetInt32(13)),
                        Hp = reader.GetInt32(14),
                        Mp = reader.GetInt32(15),
                        X = reader.GetInt32(16),
                        Y = reader.GetInt32(17),
                        Equipment = new EquipmentLoadout { Equipped = equipDict },
                        Inventory = invList,
                        UnlockedNodeIds = unlocked
                    };

                    EnsureStarterSkillRoots(loaded, classes);
                    return loaded;
                }
            }

            // Novo personagem: 15 pontos aleatórios + Classe de Nascença aleatória + Classe Especializada escolhida
            var birthClass = classes.RollRandomBirthClass(rng);
            var specClass = !string.IsNullOrWhiteSpace(requestedSpecializedClassId) && classes.TryGet(requestedSpecializedClassId, out var found) && found is not null
                ? found
                : classes.All[0];

            var stats = PrimaryStats.RollRandomStarter(rng);
            var equipment = new EquipmentLoadout();
            var starterWeapon = ProceduralItemGenerator.CreateStarterWeapon(specClass.Id, rng);
            equipment.TryEquip(starterWeapon, playerLevel: 1);

            var starterOffHand = ProceduralItemGenerator.CreateStarterOffHand(specClass.Id);
            if (starterOffHand is not null)
            {
                equipment.TryEquip(starterOffHand, playerLevel: 1);
            }

            var derived = StatsCalculator.CalculateDerived(1, stats, equipment);
            var record = new PlayerRecord
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                Name = normalizedName,
                Level = 1,
                Xp = 0,
                UnspentStatPoints = 0,
                UnspentSkillPoints = 0,
                BirthClassId = birthClass.Id,
                SpecializedClassId = specClass.Id,
                Stats = stats,
                Hp = derived.MaxHp,
                Mp = derived.MaxMp,
                X = spawnPos.X,
                Y = spawnPos.Y,
                Equipment = equipment,
                Inventory = [],
                UnlockedNodeIds = []
            };

            EnsureStarterSkillRoots(record, classes);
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

    public List<SkillDefinition>? TryGetBestiarySkills(string templateKey)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT skills_json FROM bestiary_templates WHERE template_key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", templateKey);
            var raw = cmd.ExecuteScalar() as string;
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            return DeserializeOrDefault<List<SkillDefinition>?>(raw, null);
        }
    }

    public void SaveBestiarySkills(string templateKey, string monsterName, BiomeType biome, int levelBracket, List<SkillDefinition> skills, bool generatedByLlm)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO bestiary_templates (template_key, monster_name, biome, level_bracket, skills_json, generated_by_llm, updated_at)
                VALUES ($key, $name, $biome, $bracket, $skills, $llm, $updatedAt)
                ON CONFLICT(template_key) DO UPDATE SET
                    skills_json = excluded.skills_json,
                    generated_by_llm = excluded.generated_by_llm,
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$key", templateKey);
            cmd.Parameters.AddWithValue("$name", monsterName);
            cmd.Parameters.AddWithValue("$biome", biome.ToString());
            cmd.Parameters.AddWithValue("$bracket", levelBracket);
            cmd.Parameters.AddWithValue("$skills", JsonSerializer.Serialize(skills, JsonOptions));
            cmd.Parameters.AddWithValue("$llm", generatedByLlm ? 1 : 0);
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public int GetBestiaryCount()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM bestiary_templates;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public void PushPooledItem(int levelBracket, ItemInstance item)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT OR REPLACE INTO ai_item_pool (id, level_bracket, rarity, item_json, created_at)
                VALUES ($id, $bracket, $rarity, $json, $createdAt);
                """;
            cmd.Parameters.AddWithValue("$id", item.Id);
            cmd.Parameters.AddWithValue("$bracket", levelBracket);
            cmd.Parameters.AddWithValue("$rarity", (int)item.Rarity);
            cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(item, JsonOptions));
            cmd.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public ItemInstance? TryPopPooledItem(int levelBracket, ItemRarity minRarity)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            string? id = null;
            string? json = null;
            using (var select = conn.CreateCommand())
            {
                select.Transaction = tx;
                select.CommandText = """
                    SELECT id, item_json FROM ai_item_pool
                    WHERE level_bracket = $bracket AND rarity >= $minRarity
                    ORDER BY created_at ASC
                    LIMIT 1;
                    """;
                select.Parameters.AddWithValue("$bracket", levelBracket);
                select.Parameters.AddWithValue("$minRarity", (int)minRarity);
                using var reader = select.ExecuteReader();
                if (reader.Read())
                {
                    id = reader.GetString(0);
                    json = reader.GetString(1);
                }
            }

            if (id is null || json is null)
            {
                tx.Rollback();
                return null;
            }

            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM ai_item_pool WHERE id = $id;";
                del.Parameters.AddWithValue("$id", id);
                del.ExecuteNonQuery();
            }

            tx.Commit();
            return DeserializeOrDefault<ItemInstance?>(json, null);
        }
    }

    public int GetPooledItemCount()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM ai_item_pool;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public List<SkillTreeNode> LoadPlayerCustomTreeNodes(string playerId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT node_json FROM player_skill_trees WHERE player_id = $pid;";
            cmd.Parameters.AddWithValue("$pid", playerId);

            var list = new List<SkillTreeNode>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var node = DeserializeOrDefault<SkillTreeNode?>(reader.GetString(0), null);
                if (node is not null)
                    list.Add(node);
            }
            return list;
        }
    }

    public void SavePlayerCustomTreeNodes(string playerId, IEnumerable<SkillTreeNode> nodes)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            foreach (var node in nodes)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT OR REPLACE INTO player_skill_trees (player_id, node_id, node_json)
                    VALUES ($pid, $nid, $json);
                    """;
                cmd.Parameters.AddWithValue("$pid", playerId);
                cmd.Parameters.AddWithValue("$nid", node.NodeId);
                cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(node, JsonOptions));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    private static void EnsureStarterSkillRoots(PlayerRecord record, ClassCatalog classes)
    {
        var birth = classes.GetRequired(record.BirthClassId);
        var spec = classes.GetRequired(record.SpecializedClassId);

        foreach (var root in birth.StarterTree.Where(n => n.ParentNodeId is null))
        {
            if (!record.UnlockedNodeIds.Contains(root.NodeId, StringComparer.OrdinalIgnoreCase))
                record.UnlockedNodeIds.Add(root.NodeId);
        }

        foreach (var root in spec.StarterTree.Where(n => n.ParentNodeId is null))
        {
            if (!record.UnlockedNodeIds.Contains(root.NodeId, StringComparer.OrdinalIgnoreCase))
                record.UnlockedNodeIds.Add(root.NodeId);
        }
    }

    private static void SavePlayerInternal(SqliteConnection conn, PlayerRecord record)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO players (
                id, name, level, xp, unspent_stat_points, unspent_skill_points,
                birth_class_id, specialized_class_id,
                str, vit, mag, spr, dex, lck, hp, mp, x, y,
                equipment_json, inventory_json, unlocked_nodes_json, updated_at
            )
            VALUES (
                $id, $name, $level, $xp, $unspentStat, $unspentSkill,
                $birthClass, $specClass,
                $str, $vit, $mag, $spr, $dex, $lck, $hp, $mp, $x, $y,
                $equipJson, $invJson, $nodesJson, $updatedAt
            )
            ON CONFLICT(id) DO UPDATE SET
                level = excluded.level,
                xp = excluded.xp,
                unspent_stat_points = excluded.unspent_stat_points,
                unspent_skill_points = excluded.unspent_skill_points,
                birth_class_id = excluded.birth_class_id,
                specialized_class_id = excluded.specialized_class_id,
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
                equipment_json = excluded.equipment_json,
                inventory_json = excluded.inventory_json,
                unlocked_nodes_json = excluded.unlocked_nodes_json,
                updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$id", record.Id);
        cmd.Parameters.AddWithValue("$name", record.Name);
        cmd.Parameters.AddWithValue("$level", record.Level);
        cmd.Parameters.AddWithValue("$xp", record.Xp);
        cmd.Parameters.AddWithValue("$unspentStat", record.UnspentStatPoints);
        cmd.Parameters.AddWithValue("$unspentSkill", record.UnspentSkillPoints);
        cmd.Parameters.AddWithValue("$birthClass", record.BirthClassId);
        cmd.Parameters.AddWithValue("$specClass", record.SpecializedClassId);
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
        cmd.Parameters.AddWithValue("$equipJson", JsonSerializer.Serialize(record.Equipment.Equipped, JsonOptions));
        cmd.Parameters.AddWithValue("$invJson", JsonSerializer.Serialize(record.Inventory, JsonOptions));
        cmd.Parameters.AddWithValue("$nodesJson", JsonSerializer.Serialize(record.UnlockedNodeIds, JsonOptions));
        cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private static T DeserializeOrDefault<T>(string json, T fallback)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
