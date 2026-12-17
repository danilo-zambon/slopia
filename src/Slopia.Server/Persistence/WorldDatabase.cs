using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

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
    public int Z { get; set; }
    public int Gold { get; set; } = 100;

    public EquipmentLoadout Equipment { get; set; } = new();
    public List<ItemInstance> Inventory { get; set; } = [];
    public List<string> UnlockedNodeIds { get; set; } = [];
    public Dictionary<string, int> SkillNodeRanks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> EquippedActiveSkillIds { get; set; } = [];
    public List<CapturedCompanion> CapturedCompanions { get; set; } = [];
    public List<string> DiscoveredWaystoneIds { get; set; } = [];
    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;

    // v6.0: Individualidade Única, Votos Vinculativos de Build, Respec e Pontes da Árvore Viva
    public CharacterInnateMechanic? Individuality { get; set; }
    public List<BuildBindingVowId> ActiveBuildVows { get; set; } = [];
    public int RespecCount { get; set; }
    public List<string> UnlockedAdaptiveBridges { get; set; } = [];
}

public sealed class NpcMemoryRecord
{
    public required string NpcId { get; init; }
    public required string PlayerId { get; init; }
    public int Reputation { get; set; }
    public string MemorySummary { get; set; } = string.Empty;
    public DateTimeOffset? HaggleDiscountUntilUtc { get; set; }
    public DateTimeOffset? DefenderBonusUntilUtc { get; set; }
    public NpcQuestDto? ActiveQuest { get; set; }
}

public sealed class EconomyStockRecord
{
    public required string NpcId { get; init; }
    public required string ItemTemplateId { get; init; }
    public int Stock { get; set; }
    public int TargetStock { get; set; }
    public int TotalBought { get; set; }
    public int TotalSold { get; set; }
}

public sealed class CorpseRecord
{
    public required string CorpseId { get; init; }
    public required string OwnerPlayerId { get; init; }
    public required string OwnerName { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    public int Gold { get; init; }
    public List<ItemInstance> Items { get; init; } = [];
    public string? PriorityKillerId { get; init; }
    public DateTimeOffset? PriorityUntilUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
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

    /// <summary>
    /// Relatório da última auditoria pré-criação de habilidades (4 pilares + Pilar 6 Diversidade v6.0).
    /// </summary>
    public SkillTreeVerificationReport? LastCreationVerificationReport { get; private set; }
    public DiversityAuditReport? LastDiversityAuditReport { get; private set; }
    public const int CurrentSchemaVersion = 6;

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

            // Schema v6.0 Limpo: se existir banco legado (< v6) com personagens antigos sem Individualidade v6,
            // executa reset limpo das tabelas de personagem/árvore conforme especificação v6.0.
            var existingVersion = 0;
            using (var uv = conn.CreateCommand())
            {
                uv.CommandText = "PRAGMA user_version;";
                existingVersion = Convert.ToInt32(uv.ExecuteScalar());
            }

            if (existingVersion < CurrentSchemaVersion)
            {
                using var resetCmd = conn.CreateCommand();
                resetCmd.CommandText = """
                    DROP TABLE IF EXISTS players;
                    DROP TABLE IF EXISTS player_skill_trees;
                    """;
                resetCmd.ExecuteNonQuery();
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
                        z INTEGER NOT NULL DEFAULT 0,
                        gold INTEGER NOT NULL DEFAULT 100,
                        equipment_json TEXT NOT NULL DEFAULT '{}',
                        inventory_json TEXT NOT NULL DEFAULT '[]',
                        unlocked_nodes_json TEXT NOT NULL DEFAULT '[]',
                        skill_ranks_json TEXT NOT NULL DEFAULT '{}',
                        equipped_skills_json TEXT NOT NULL DEFAULT '[]',
                        captured_companions_json TEXT NOT NULL DEFAULT '[]',
                        discovered_waystones_json TEXT NOT NULL DEFAULT '[]',
                        password_hash TEXT NOT NULL DEFAULT '',
                        password_salt TEXT NOT NULL DEFAULT '',
                        individuality_json TEXT NOT NULL DEFAULT '',
                        active_vows_json TEXT NOT NULL DEFAULT '[]',
                        respec_count INTEGER NOT NULL DEFAULT 0,
                        adaptive_bridges_json TEXT NOT NULL DEFAULT '[]',
                        updated_at TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS ai_skill_fingerprint_registry (
                        fingerprint TEXT PRIMARY KEY,
                        skill_name TEXT NOT NULL COLLATE NOCASE,
                        class_pair TEXT NOT NULL,
                        created_at TEXT NOT NULL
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

                    CREATE TABLE IF NOT EXISTS npc_memories (
                        npc_id TEXT NOT NULL,
                        player_id TEXT NOT NULL,
                        reputation INTEGER NOT NULL DEFAULT 0,
                        memory_summary TEXT NOT NULL DEFAULT '',
                        haggle_discount_until_utc TEXT,
                        defender_bonus_until_utc TEXT,
                        active_quest_json TEXT,
                        updated_at TEXT NOT NULL,
                        PRIMARY KEY (npc_id, player_id)
                    );

                    CREATE TABLE IF NOT EXISTS economy_ledger (
                        npc_id TEXT NOT NULL,
                        item_template_id TEXT NOT NULL,
                        stock INTEGER NOT NULL,
                        target_stock INTEGER NOT NULL,
                        total_bought INTEGER NOT NULL DEFAULT 0,
                        total_sold INTEGER NOT NULL DEFAULT 0,
                        updated_at TEXT NOT NULL,
                        PRIMARY KEY (npc_id, item_template_id)
                    );

                    CREATE TABLE IF NOT EXISTS corpses (
                        corpse_id TEXT PRIMARY KEY,
                        owner_player_id TEXT NOT NULL,
                        owner_name TEXT NOT NULL,
                        x INTEGER NOT NULL,
                        y INTEGER NOT NULL,
                        gold INTEGER NOT NULL DEFAULT 0,
                        items_json TEXT NOT NULL DEFAULT '[]',
                        priority_killer_id TEXT,
                        priority_until_utc TEXT,
                        expires_at_utc TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS world_state (
                        key TEXT PRIMARY KEY,
                        value_json TEXT NOT NULL,
                        updated_at TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS raid_progress (
                        player_id TEXT NOT NULL,
                        raid_id TEXT NOT NULL,
                        clears_count INTEGER NOT NULL DEFAULT 0,
                        best_clear_seconds INTEGER NOT NULL DEFAULT 0,
                        last_cleared_utc TEXT NOT NULL,
                        PRIMARY KEY (player_id, raid_id)
                    );

                    CREATE TABLE IF NOT EXISTS sprite_audit_registry (
                        subject_key TEXT PRIMARY KEY,
                        domain TEXT NOT NULL,
                        entity_name TEXT NOT NULL,
                        blueprint_json TEXT NOT NULL,
                        verified_by_ai INTEGER NOT NULL DEFAULT 1,
                        evaluated_by_llm INTEGER NOT NULL DEFAULT 0,
                        regeneration_count INTEGER NOT NULL DEFAULT 0,
                        total_analyses INTEGER NOT NULL DEFAULT 1,
                        coherence_score REAL NOT NULL DEFAULT 1.0,
                        audit_summary TEXT NOT NULL DEFAULT '',
                        updated_at TEXT NOT NULL
                    );
                    """;
                cmd.ExecuteNonQuery();
            }

            EnsureMigrationColumns(conn);
            using (var setVer = conn.CreateCommand())
            {
                setVer.CommandText = $"PRAGMA user_version = {CurrentSchemaVersion};";
                setVer.ExecuteNonQuery();
            }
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
            ("unlocked_nodes_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("gold", "INTEGER NOT NULL DEFAULT 100"),
            ("skill_ranks_json", "TEXT NOT NULL DEFAULT '{}'"),
            ("equipped_skills_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("captured_companions_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("password_hash", "TEXT NOT NULL DEFAULT ''"),
            ("password_salt", "TEXT NOT NULL DEFAULT ''"),
            ("z", "INTEGER NOT NULL DEFAULT 0"),
            ("discovered_waystones_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("individuality_json", "TEXT NOT NULL DEFAULT ''"),
            ("active_vows_json", "TEXT NOT NULL DEFAULT '[]'"),
            ("respec_count", "INTEGER NOT NULL DEFAULT 0"),
            ("adaptive_bridges_json", "TEXT NOT NULL DEFAULT '[]'")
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
        var (record, error, _) = AuthenticateOrCreatePlayer(
            name,
            password: null,
            spawnPos,
            classes,
            requestedSpecializedClassId,
            rng,
            requirePassword: false);

        return record ?? throw new InvalidOperationException(error ?? "Falha ao carregar ou criar personagem.");
    }

    /// <summary>
    /// Autentica uma conta única (usuario + senha) ou cria um novo personagem vinculado a ela.
    /// Cada login corresponde a exatamente um personagem persistente, acessível de qualquer cliente.
    /// </summary>
    public (PlayerRecord? Record, string? Error, bool IsNewCharacter) AuthenticateOrCreatePlayer(
        string name,
        string? password,
        GridPos spawnPos,
        ClassCatalog classes,
        string? requestedSpecializedClassId,
        Random rng,
        bool requirePassword = true)
    {
        var normalizedName = name.Trim();
        var trimmedPass = password?.Trim() ?? string.Empty;

        if (requirePassword)
        {
            if (normalizedName.Length < 3)
                return (null, "Usuario deve ter pelo menos 3 caracteres.", false);
            if (trimmedPass.Length < 4)
                return (null, "Senha deve ter pelo menos 4 caracteres.", false);
        }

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
                           equipment_json, inventory_json, unlocked_nodes_json, gold, skill_ranks_json, equipped_skills_json,
                           password_hash, password_salt, captured_companions_json, z, discovered_waystones_json,
                           individuality_json, active_vows_json, respec_count, adaptive_bridges_json
                    FROM players
                    WHERE name = $name COLLATE NOCASE
                    LIMIT 1;
                    """;
                select.Parameters.AddWithValue("$name", normalizedName);

                using var reader = select.ExecuteReader();
                if (reader.Read())
                {
                    var storedHash = reader.IsDBNull(24) ? string.Empty : reader.GetString(24);
                    var storedSalt = reader.IsDBNull(25) ? string.Empty : reader.GetString(25);
                    var mustSave = false;

                    if (!string.IsNullOrEmpty(storedHash) && !string.IsNullOrEmpty(storedSalt))
                    {
                        if (string.IsNullOrEmpty(trimmedPass) || !VerifyPassword(trimmedPass, storedSalt, storedHash))
                        {
                            return (null, $"Senha incorreta para o usuario '{normalizedName}'.", false);
                        }
                    }
                    else if (!string.IsNullOrEmpty(trimmedPass))
                    {
                        // Conta legada sem senha: vincula a senha informada no primeiro acesso autenticado
                        (storedSalt, storedHash) = HashPassword(trimmedPass);
                        mustSave = true;
                    }

                    var equipDict = DeserializeOrDefault(reader.GetString(18), new Dictionary<EquipmentSlot, ItemInstance>());
                    var invList = DeserializeOrDefault(reader.GetString(19), new List<ItemInstance>());
                    var unlocked = DeserializeOrDefault(reader.GetString(20), new List<string>());
                    var rawRanks = reader.IsDBNull(22)
                        ? new Dictionary<string, int>()
                        : DeserializeOrDefault(reader.GetString(22), new Dictionary<string, int>());
                    var equippedSkills = reader.IsDBNull(23)
                        ? new List<string>()
                        : DeserializeOrDefault(reader.GetString(23), new List<string>());
                    var capturedCompanions = reader.IsDBNull(26)
                        ? new List<CapturedCompanion>()
                        : DeserializeOrDefault(reader.GetString(26), new List<CapturedCompanion>());
                    var zVal = reader.IsDBNull(27) ? 0 : reader.GetInt32(27);
                    var discoveredWaystones = reader.IsDBNull(28)
                        ? new List<string>()
                        : DeserializeOrDefault(reader.GetString(28), new List<string>());
                    var individuality = reader.IsDBNull(29) || string.IsNullOrWhiteSpace(reader.GetString(29))
                        ? null
                        : DeserializeOrDefault<CharacterInnateMechanic?>(reader.GetString(29), null);
                    var activeVows = reader.IsDBNull(30)
                        ? new List<BuildBindingVowId>()
                        : DeserializeOrDefault(reader.GetString(30), new List<BuildBindingVowId>());
                    var respecCount = reader.IsDBNull(31) ? 0 : reader.GetInt32(31);
                    var adaptiveBridges = reader.IsDBNull(32)
                        ? new List<string>()
                        : DeserializeOrDefault(reader.GetString(32), new List<string>());
                    if (!discoveredWaystones.Contains("ws_vila_slopia", StringComparer.OrdinalIgnoreCase))
                    {
                        discoveredWaystones.Insert(0, "ws_vila_slopia");
                        mustSave = true;
                    }
                    var ranks = new Dictionary<string, int>(rawRanks, StringComparer.OrdinalIgnoreCase);
                    foreach (var uid in unlocked)
                    {
                        if (!ranks.ContainsKey(uid))
                            ranks[uid] = 1;
                    }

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
                        Z = zVal,
                        Gold = reader.IsDBNull(21) ? 100 : reader.GetInt32(21),
                        Equipment = new EquipmentLoadout { Equipped = equipDict },
                        Inventory = invList,
                        UnlockedNodeIds = unlocked,
                        SkillNodeRanks = ranks,
                        EquippedActiveSkillIds = equippedSkills,
                        CapturedCompanions = capturedCompanions,
                        DiscoveredWaystoneIds = discoveredWaystones,
                        PasswordHash = storedHash,
                        PasswordSalt = storedSalt,
                        Individuality = individuality,
                        ActiveBuildVows = activeVows,
                        RespecCount = respecCount,
                        UnlockedAdaptiveBridges = adaptiveBridges
                    };

                    if (loaded.Individuality is null)
                    {
                        loaded.Individuality = CharacterInnateSynthesizer.SynthesizeDeterministic(
                            classes.GetRequired(loaded.BirthClassId),
                            classes.GetRequired(loaded.SpecializedClassId),
                            loaded.Id);
                        mustSave = true;
                    }

                    // Garante que personagens antigos com classe repetida (ex: feiticeiro/feiticeiro) recebam uma Classe de Nascença distinta
                    if (classes.All.Count > 1 &&
                        loaded.BirthClassId.Equals(loaded.SpecializedClassId, StringComparison.OrdinalIgnoreCase))
                    {
                        loaded.BirthClassId = classes.RollRandomBirthClass(rng, excludeClassId: loaded.SpecializedClassId).Id;
                        mustSave = true;
                    }

                    EnsureStarterSkillRoots(loaded, classes);
                    if (mustSave)
                    {
                        SavePlayerInternal(conn, loaded, tx: null);
                    }
                    return (loaded, null, false);
                }
            }

            // Novo personagem único vinculado ao login (usuario + senha)
            var (newSalt, newHash) = !string.IsNullOrEmpty(trimmedPass)
                ? HashPassword(trimmedPass)
                : (string.Empty, string.Empty);

            var isRandomSpec = string.Equals(requestedSpecializedClassId, "random", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(requestedSpecializedClassId, "aleatoria", StringComparison.OrdinalIgnoreCase);
            var specClass = isRandomSpec
                ? classes.RollRandomBirthClass(rng)
                : (!string.IsNullOrWhiteSpace(requestedSpecializedClassId) && classes.TryGet(requestedSpecializedClassId, out var found) && found is not null
                    ? found
                    : classes.All[0]);
            var birthClass = classes.RollRandomBirthClass(rng, excludeClassId: specClass.Id);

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
                Z = 0,
                Gold = 100,
                Equipment = equipment,
                Inventory = [],
                UnlockedNodeIds = [],
                DiscoveredWaystoneIds = ["ws_vila_slopia"],
                PasswordHash = newHash,
                PasswordSalt = newSalt
            };

            // v6.0: Síntese da Individualidade Única + Árvore Radial Unificada de 145 nós + Auditoria de Diversidade!
            var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(birthClass, specClass, record.Id);
            record.Individuality = innate;
            var radialTree = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birthClass, specClass, innate, record.Id);
            var diversityReport = SkillDiversityAuditor.AuditUnifiedTree(radialTree);
            LastDiversityAuditReport = diversityReport;

            var passiveCount = radialTree.Count(n => n.Skill.Kind == SkillKind.Passive);
            var activeCount = radialTree.Count - passiveCount;
            LastCreationVerificationReport = new SkillTreeVerificationReport(
                TotalNodesTested: radialTree.Count,
                PassedFirstTry: diversityReport.Passed ? radialTree.Count : radialTree.Count - diversityReport.Violations.Count,
                ReplacedCount: 0,
                FinalPassiveCount: passiveCount,
                FinalActiveCount: activeCount,
                PassiveRatio: Math.Round((double)passiveCount / Math.Max(1, radialTree.Count), 3),
                DetectedAndFixedIssues: [],
                ReplacedNodes: []);

            EnsureStarterSkillRoots(record, classes, radialTree);

            using var tx = conn.BeginTransaction();
            SavePlayerInternal(conn, record, tx);
            SavePlayerCustomTreeNodesInternal(conn, record.Id, radialTree, tx);
            RegisterGlobalSkillFingerprintsInternal(conn, tx, radialTree, $"{birthClass.Id}+{specClass.Id}");
            tx.Commit();

            return (record, null, true);
        }
    }

    private static (string SaltBase64, string HashBase64) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    private static bool VerifyPassword(string password, string saltBase64, string expectedHashBase64)
    {
        try
        {
            var salt = Convert.FromBase64String(saltBase64);
            var expected = Convert.FromBase64String(expectedHashBase64);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    public void SavePlayer(PlayerRecord record)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            SavePlayerInternal(conn, record, tx: null);
        }
    }

    /// <summary>
    /// Executa troca bilateral de itens/ouro entre dois jogadores em uma única transação SQLite ACID.
    /// </summary>
    public void ExecuteAtomicTrade(PlayerRecord playerA, PlayerRecord playerB)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            SavePlayerInternal(conn, playerA, tx);
            SavePlayerInternal(conn, playerB, tx);
            tx.Commit();
        }
    }

    /// <summary>
    /// Persiste compra/venda em NPC e atualização de estoque/ledger em transação atômica única.
    /// </summary>
    public void ExecuteAtomicShopTransaction(PlayerRecord player, EconomyStockRecord stock)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            SavePlayerInternal(conn, player, tx);
            UpsertEconomyStockInternal(conn, stock, tx);
            tx.Commit();
        }
    }

    /// <summary>
    /// Morte em Zona PvP Aberta (estilo Tibia): persiste o inventário/equipamento/ouro/respawn da vítima
    /// e cria o Corpse Container saqueável em uma única transação atômica SQLite.
    /// </summary>
    public void ExecuteAtomicPvpDeathCorpse(PlayerRecord victim, CorpseRecord corpse)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            SavePlayerInternal(conn, victim, tx);

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT OR REPLACE INTO corpses (
                        corpse_id, owner_player_id, owner_name, x, y, gold, items_json,
                        priority_killer_id, priority_until_utc, expires_at_utc
                    ) VALUES (
                        $id, $ownerId, $ownerName, $x, $y, $gold, $itemsJson,
                        $killerId, $priorityUntil, $expiresAt
                    );
                    """;
                cmd.Parameters.AddWithValue("$id", corpse.CorpseId);
                cmd.Parameters.AddWithValue("$ownerId", corpse.OwnerPlayerId);
                cmd.Parameters.AddWithValue("$ownerName", corpse.OwnerName);
                cmd.Parameters.AddWithValue("$x", corpse.X);
                cmd.Parameters.AddWithValue("$y", corpse.Y);
                cmd.Parameters.AddWithValue("$gold", corpse.Gold);
                cmd.Parameters.AddWithValue("$itemsJson", JsonSerializer.Serialize(corpse.Items, JsonOptions));
                cmd.Parameters.AddWithValue("$killerId", (object?)corpse.PriorityKillerId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$priorityUntil", corpse.PriorityUntilUtc?.ToString("O") ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("$expiresAt", corpse.ExpiresAtUtc.ToString("O"));
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    /// <summary>
    /// Saqueia um Corpse Container atomicamente (remove o corpo e salva o saqueador na mesma transação).
    /// Retorna false se o corpo já tiver sido saqueado por outro jogador.
    /// </summary>
    public bool ExecuteAtomicLootCorpse(PlayerRecord looter, string corpseId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            int affected;
            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM corpses WHERE corpse_id = $id;";
                del.Parameters.AddWithValue("$id", corpseId);
                affected = del.ExecuteNonQuery();
            }

            if (affected == 0)
            {
                tx.Rollback();
                return false;
            }

            SavePlayerInternal(conn, looter, tx);
            tx.Commit();
            return true;
        }
    }

    public List<CorpseRecord> LoadActiveCorpses(DateTimeOffset nowUtc)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT corpse_id, owner_player_id, owner_name, x, y, gold, items_json,
                       priority_killer_id, priority_until_utc, expires_at_utc
                FROM corpses;
                """;
            var result = new List<CorpseRecord>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var expiresAt = DateTimeOffset.TryParse(reader.GetString(9), out var exp) ? exp : nowUtc;
                if (expiresAt <= nowUtc)
                    continue;

                DateTimeOffset? priorityUntil = null;
                if (!reader.IsDBNull(8) && DateTimeOffset.TryParse(reader.GetString(8), out var prio))
                    priorityUntil = prio;

                result.Add(new CorpseRecord
                {
                    CorpseId = reader.GetString(0),
                    OwnerPlayerId = reader.GetString(1),
                    OwnerName = reader.GetString(2),
                    X = reader.GetInt32(3),
                    Y = reader.GetInt32(4),
                    Gold = reader.GetInt32(5),
                    Items = DeserializeOrDefault(reader.GetString(6), new List<ItemInstance>()),
                    PriorityKillerId = reader.IsDBNull(7) ? null : reader.GetString(7),
                    PriorityUntilUtc = priorityUntil,
                    ExpiresAtUtc = expiresAt
                });
            }
            return result;
        }
    }

    public void DeleteCorpse(string corpseId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM corpses WHERE corpse_id = $id;";
            cmd.Parameters.AddWithValue("$id", corpseId);
            cmd.ExecuteNonQuery();
        }
    }

    public int GetActiveCorpseCount()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM corpses;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public NpcMemoryRecord LoadOrCreateNpcMemory(string npcId, string playerId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT reputation, memory_summary, haggle_discount_until_utc, defender_bonus_until_utc, active_quest_json
                FROM npc_memories
                WHERE npc_id = $npc AND player_id = $pid
                LIMIT 1;
                """;
            cmd.Parameters.AddWithValue("$npc", npcId);
            cmd.Parameters.AddWithValue("$pid", playerId);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                DateTimeOffset? haggle = !reader.IsDBNull(2) && DateTimeOffset.TryParse(reader.GetString(2), out var h) ? h : null;
                DateTimeOffset? defender = !reader.IsDBNull(3) && DateTimeOffset.TryParse(reader.GetString(3), out var d) ? d : null;
                NpcQuestDto? quest = !reader.IsDBNull(4) ? DeserializeOrDefault<NpcQuestDto?>(reader.GetString(4), null) : null;

                return new NpcMemoryRecord
                {
                    NpcId = npcId,
                    PlayerId = playerId,
                    Reputation = reader.GetInt32(0),
                    MemorySummary = reader.GetString(1),
                    HaggleDiscountUntilUtc = haggle,
                    DefenderBonusUntilUtc = defender,
                    ActiveQuest = quest
                };
            }

            return new NpcMemoryRecord
            {
                NpcId = npcId,
                PlayerId = playerId,
                Reputation = 0,
                MemorySummary = string.Empty
            };
        }
    }

    public void SaveNpcMemory(NpcMemoryRecord memory)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO npc_memories (
                    npc_id, player_id, reputation, memory_summary,
                    haggle_discount_until_utc, defender_bonus_until_utc, active_quest_json, updated_at
                ) VALUES (
                    $npc, $pid, $rep, $summary, $haggle, $defender, $questJson, $updatedAt
                )
                ON CONFLICT(npc_id, player_id) DO UPDATE SET
                    reputation = excluded.reputation,
                    memory_summary = excluded.memory_summary,
                    haggle_discount_until_utc = excluded.haggle_discount_until_utc,
                    defender_bonus_until_utc = excluded.defender_bonus_until_utc,
                    active_quest_json = excluded.active_quest_json,
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$npc", memory.NpcId);
            cmd.Parameters.AddWithValue("$pid", memory.PlayerId);
            cmd.Parameters.AddWithValue("$rep", Math.Clamp(memory.Reputation, -100, 100));
            cmd.Parameters.AddWithValue("$summary", memory.MemorySummary);
            cmd.Parameters.AddWithValue("$haggle", memory.HaggleDiscountUntilUtc?.ToString("O") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("$defender", memory.DefenderBonusUntilUtc?.ToString("O") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("$questJson", memory.ActiveQuest is not null ? JsonSerializer.Serialize(memory.ActiveQuest, JsonOptions) : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public List<EconomyStockRecord> LoadEconomyStocks()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT npc_id, item_template_id, stock, target_stock, total_bought, total_sold FROM economy_ledger;";
            var list = new List<EconomyStockRecord>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new EconomyStockRecord
                {
                    NpcId = reader.GetString(0),
                    ItemTemplateId = reader.GetString(1),
                    Stock = reader.GetInt32(2),
                    TargetStock = reader.GetInt32(3),
                    TotalBought = reader.GetInt32(4),
                    TotalSold = reader.GetInt32(5)
                });
            }
            return list;
        }
    }

    public void UpsertEconomyStock(EconomyStockRecord stock)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            UpsertEconomyStockInternal(conn, stock, tx: null);
        }
    }

    public void SaveWorldState(string key, string valueJson)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO world_state (key, value_json, updated_at)
                VALUES ($key, $val, $updatedAt)
                ON CONFLICT(key) DO UPDATE SET
                    value_json = excluded.value_json,
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$val", valueJson);
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public string? LoadWorldState(string key)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value_json FROM world_state WHERE key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", key);
            return cmd.ExecuteScalar() as string;
        }
    }

    /// <summary>
    /// Persiste vitória em Raid (loot Mítico + XP + ouro do jogador + registro raid_progress)
    /// em uma única transação atômica SQLite.
    /// </summary>
    public void RecordRaidClearAtomic(PlayerRecord player, string raidId, int clearSeconds)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            SavePlayerInternal(conn, player, tx);

            int existingClears = 0;
            int existingBest = 0;
            using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT clears_count, best_clear_seconds FROM raid_progress WHERE player_id = $pid AND raid_id = $rid LIMIT 1;";
                sel.Parameters.AddWithValue("$pid", player.Id);
                sel.Parameters.AddWithValue("$rid", raidId);
                using var reader = sel.ExecuteReader();
                if (reader.Read())
                {
                    existingClears = reader.GetInt32(0);
                    existingBest = reader.GetInt32(1);
                }
            }

            var safeClear = Math.Max(1, clearSeconds);
            var nextBest = existingBest <= 0 ? safeClear : Math.Min(existingBest, safeClear);

            using (var up = conn.CreateCommand())
            {
                up.Transaction = tx;
                up.CommandText = """
                    INSERT INTO raid_progress (player_id, raid_id, clears_count, best_clear_seconds, last_cleared_utc)
                    VALUES ($pid, $rid, $clears, $best, $now)
                    ON CONFLICT(player_id, raid_id) DO UPDATE SET
                        clears_count = excluded.clears_count,
                        best_clear_seconds = excluded.best_clear_seconds,
                        last_cleared_utc = excluded.last_cleared_utc;
                    """;
                up.Parameters.AddWithValue("$pid", player.Id);
                up.Parameters.AddWithValue("$rid", raidId);
                up.Parameters.AddWithValue("$clears", existingClears + 1);
                up.Parameters.AddWithValue("$best", nextBest);
                up.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
                up.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public List<RaidProgressDto> LoadPlayerRaidProgress(string playerId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT raid_id, clears_count, best_clear_seconds, last_cleared_utc
                FROM raid_progress
                WHERE player_id = $pid;
                """;
            cmd.Parameters.AddWithValue("$pid", playerId);

            var byId = new Dictionary<string, (int Clears, int Best, string Last)>(StringComparer.OrdinalIgnoreCase);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                byId[reader.GetString(0)] = (reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3));
            }

            return EndgameCatalog.Raids.Select(r =>
            {
                var has = byId.TryGetValue(r.Id, out var row);
                return new RaidProgressDto(
                    r.Id,
                    r.Name,
                    r.RecommendedLevel,
                    has ? row.Clears : 0,
                    has ? row.Best : 0,
                    has ? row.Last : string.Empty);
            }).ToList();
        }
    }

    private static void UpsertEconomyStockInternal(SqliteConnection conn, EconomyStockRecord stock, SqliteTransaction? tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO economy_ledger (npc_id, item_template_id, stock, target_stock, total_bought, total_sold, updated_at)
            VALUES ($npc, $tpl, $stock, $target, $bought, $sold, $updatedAt)
            ON CONFLICT(npc_id, item_template_id) DO UPDATE SET
                stock = excluded.stock,
                target_stock = excluded.target_stock,
                total_bought = excluded.total_bought,
                total_sold = excluded.total_sold,
                updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$npc", stock.NpcId);
        cmd.Parameters.AddWithValue("$tpl", stock.ItemTemplateId);
        cmd.Parameters.AddWithValue("$stock", Math.Max(0, stock.Stock));
        cmd.Parameters.AddWithValue("$target", Math.Max(1, stock.TargetStock));
        cmd.Parameters.AddWithValue("$bought", stock.TotalBought);
        cmd.Parameters.AddWithValue("$sold", stock.TotalSold);
        cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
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
            SavePlayerCustomTreeNodesInternal(conn, playerId, nodes, tx);
            tx.Commit();
        }
    }

    private static void SavePlayerCustomTreeNodesInternal(
        SqliteConnection conn,
        string playerId,
        IEnumerable<SkillTreeNode> nodes,
        SqliteTransaction? tx)
    {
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
    }

    private static void EnsureStarterSkillRoots(
        PlayerRecord record,
        ClassCatalog classes,
        IReadOnlyList<SkillTreeNode>? preVerifiedTree = null)
    {
        // v6.0: Anel 0 ("constellation_core" — Skill Principal da Individualidade) sempre nasce desbloqueado e equipado!
        if (!record.UnlockedNodeIds.Contains("constellation_core", StringComparer.OrdinalIgnoreCase))
            record.UnlockedNodeIds.Add("constellation_core");
        if (!record.SkillNodeRanks.ContainsKey("constellation_core"))
            record.SkillNodeRanks["constellation_core"] = 1;

        var maxEquipped = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(record.ActiveBuildVows);
        if (record.EquippedActiveSkillIds.Count == 0 && record.Individuality is not null)
        {
            record.EquippedActiveSkillIds.Add(record.Individuality.CoreSkill.Id);
        }
        while (record.EquippedActiveSkillIds.Count > maxEquipped)
        {
            record.EquippedActiveSkillIds.RemoveAt(record.EquippedActiveSkillIds.Count - 1);
        }
    }

    public bool ExecuteAtomicRespec(PlayerRecord player, int goldCost, int refundedPoints)
    {
        lock (_dbLock)
        {
            if (player.Gold < goldCost)
                return false;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            player.Gold -= goldCost;
            player.UnspentSkillPoints += refundedPoints;
            player.RespecCount++;
            player.UnlockedNodeIds.Clear();
            player.UnlockedNodeIds.Add("constellation_core");
            player.SkillNodeRanks.Clear();
            player.SkillNodeRanks["constellation_core"] = 1;
            player.ActiveBuildVows.Clear();
            player.UnlockedAdaptiveBridges.Clear();
            player.EquippedActiveSkillIds.Clear();
            if (player.Individuality is not null)
                player.EquippedActiveSkillIds.Add(player.Individuality.CoreSkill.Id);

            SavePlayerInternal(conn, player, tx);
            tx.Commit();
            return true;
        }
    }

    public List<string> LoadRecentGlobalSkillNames(int limit = 200)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT skill_name FROM ai_skill_fingerprint_registry ORDER BY created_at DESC LIMIT $lim;";
            cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 10, 1000));
            var list = new List<string>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(reader.GetString(0));
            return list;
        }
    }

    public HashSet<string> LoadGlobalSkillFingerprints(int limit = 500)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT fingerprint FROM ai_skill_fingerprint_registry ORDER BY created_at DESC LIMIT $lim;";
            cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 10, 2000));
            var set = new HashSet<string>(StringComparer.Ordinal);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                set.Add(reader.GetString(0));
            return set;
        }
    }

    public void RegisterGlobalSkillFingerprints(IEnumerable<SkillTreeNode> nodes, string classPair)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            RegisterGlobalSkillFingerprintsInternal(conn, tx, nodes, classPair);
            tx.Commit();
        }
    }

    private static void RegisterGlobalSkillFingerprintsInternal(
        SqliteConnection conn,
        SqliteTransaction tx,
        IEnumerable<SkillTreeNode> nodes,
        string classPair)
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        foreach (var node in nodes)
        {
            var fp = $"{node.Skill.Name.Trim().ToLowerInvariant()}::{SkillDiversityAuditor.ComputeCompactFingerprint(node.Skill)}";
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT OR IGNORE INTO ai_skill_fingerprint_registry (fingerprint, skill_name, class_pair, created_at)
                VALUES ($fp, $name, $pair, $created);
                """;
            cmd.Parameters.AddWithValue("$fp", fp);
            cmd.Parameters.AddWithValue("$name", node.Skill.Name);
            cmd.Parameters.AddWithValue("$pair", classPair);
            cmd.Parameters.AddWithValue("$created", now);
            cmd.ExecuteNonQuery();
        }
    }

    private static void SavePlayerInternal(SqliteConnection conn, PlayerRecord record, SqliteTransaction? tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO players (
                id, name, level, xp, unspent_stat_points, unspent_skill_points,
                birth_class_id, specialized_class_id,
                str, vit, mag, spr, dex, lck, hp, mp, x, y, z, gold,
                equipment_json, inventory_json, unlocked_nodes_json, skill_ranks_json, equipped_skills_json,
                captured_companions_json, discovered_waystones_json, password_hash, password_salt,
                individuality_json, active_vows_json, respec_count, adaptive_bridges_json, updated_at
            )
            VALUES (
                $id, $name, $level, $xp, $unspentStat, $unspentSkill,
                $birthClass, $specClass,
                $str, $vit, $mag, $spr, $dex, $lck, $hp, $mp, $x, $y, $z, $gold,
                $equipJson, $invJson, $nodesJson, $ranksJson, $eqSkillsJson,
                $capturedJson, $waystonesJson, $passwordHash, $passwordSalt,
                $individualityJson, $vowsJson, $respecCount, $adaptiveBridgesJson, $updatedAt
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
                z = excluded.z,
                gold = excluded.gold,
                equipment_json = excluded.equipment_json,
                inventory_json = excluded.inventory_json,
                unlocked_nodes_json = excluded.unlocked_nodes_json,
                skill_ranks_json = excluded.skill_ranks_json,
                equipped_skills_json = excluded.equipped_skills_json,
                captured_companions_json = excluded.captured_companions_json,
                discovered_waystones_json = excluded.discovered_waystones_json,
                password_hash = CASE WHEN excluded.password_hash <> '' THEN excluded.password_hash ELSE players.password_hash END,
                password_salt = CASE WHEN excluded.password_salt <> '' THEN excluded.password_salt ELSE players.password_salt END,
                individuality_json = excluded.individuality_json,
                active_vows_json = excluded.active_vows_json,
                respec_count = excluded.respec_count,
                adaptive_bridges_json = excluded.adaptive_bridges_json,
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
        cmd.Parameters.AddWithValue("$z", record.Z);
        cmd.Parameters.AddWithValue("$gold", Math.Max(0, record.Gold));
        cmd.Parameters.AddWithValue("$equipJson", JsonSerializer.Serialize(record.Equipment.Equipped, JsonOptions));
        cmd.Parameters.AddWithValue("$invJson", JsonSerializer.Serialize(record.Inventory, JsonOptions));
        cmd.Parameters.AddWithValue("$nodesJson", JsonSerializer.Serialize(record.UnlockedNodeIds, JsonOptions));
        cmd.Parameters.AddWithValue("$ranksJson", JsonSerializer.Serialize(record.SkillNodeRanks, JsonOptions));
        cmd.Parameters.AddWithValue("$eqSkillsJson", JsonSerializer.Serialize(record.EquippedActiveSkillIds, JsonOptions));
        cmd.Parameters.AddWithValue("$capturedJson", JsonSerializer.Serialize(record.CapturedCompanions, JsonOptions));
        cmd.Parameters.AddWithValue("$waystonesJson", JsonSerializer.Serialize(record.DiscoveredWaystoneIds, JsonOptions));
        cmd.Parameters.AddWithValue("$passwordHash", record.PasswordHash ?? string.Empty);
        cmd.Parameters.AddWithValue("$passwordSalt", record.PasswordSalt ?? string.Empty);
        cmd.Parameters.AddWithValue("$individualityJson", record.Individuality is not null ? JsonSerializer.Serialize(record.Individuality, JsonOptions) : string.Empty);
        cmd.Parameters.AddWithValue("$vowsJson", JsonSerializer.Serialize(record.ActiveBuildVows, JsonOptions));
        cmd.Parameters.AddWithValue("$respecCount", record.RespecCount);
        cmd.Parameters.AddWithValue("$adaptiveBridgesJson", JsonSerializer.Serialize(record.UnlockedAdaptiveBridges, JsonOptions));
        cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public bool PlayerExistsByName(string name)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM players WHERE name = $name COLLATE NOCASE LIMIT 1;";
            cmd.Parameters.AddWithValue("$name", name.Trim());
            return cmd.ExecuteScalar() is not null;
        }
    }

    /// <summary>
    /// Exclui permanentemente um personagem e todos os registros associados em uma única transação ACID.
    /// </summary>
    public bool DeletePlayerAtomic(string playerId)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            static void ExecDelete(SqliteConnection c, SqliteTransaction t, string sql, string id)
            {
                using var cmd = c.CreateCommand();
                cmd.Transaction = t;
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }

            ExecDelete(conn, tx, "DELETE FROM player_skill_trees WHERE player_id = $id;", playerId);
            ExecDelete(conn, tx, "DELETE FROM npc_memories WHERE player_id = $id;", playerId);
            ExecDelete(conn, tx, "DELETE FROM raid_progress WHERE player_id = $id;", playerId);
            ExecDelete(conn, tx, "DELETE FROM corpses WHERE owner_player_id = $id;", playerId);

            int rows;
            using (var delPlayer = conn.CreateCommand())
            {
                delPlayer.Transaction = tx;
                delPlayer.CommandText = "DELETE FROM players WHERE id = $id;";
                delPlayer.Parameters.AddWithValue("$id", playerId);
                rows = delPlayer.ExecuteNonQuery();
            }

            tx.Commit();
            return rows > 0;
        }
    }

    public void SaveSpriteAudit(
        string subjectKey,
        SpriteDomain domain,
        string entityName,
        string blueprintJson,
        bool verifiedByAi,
        bool evaluatedByLlm,
        int regenerationCount,
        int totalAnalyses,
        double coherenceScore,
        string auditSummary)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO sprite_audit_registry (
                    subject_key, domain, entity_name, blueprint_json,
                    verified_by_ai, evaluated_by_llm, regeneration_count,
                    total_analyses, coherence_score, audit_summary, updated_at
                ) VALUES (
                    $key, $domain, $name, $json,
                    $verified, $llm, $regens,
                    $analyses, $score, $summary, $updatedAt
                )
                ON CONFLICT(subject_key) DO UPDATE SET
                    entity_name = excluded.entity_name,
                    blueprint_json = excluded.blueprint_json,
                    verified_by_ai = excluded.verified_by_ai,
                    evaluated_by_llm = excluded.evaluated_by_llm,
                    regeneration_count = excluded.regeneration_count,
                    total_analyses = excluded.total_analyses,
                    coherence_score = excluded.coherence_score,
                    audit_summary = excluded.audit_summary,
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$key", subjectKey);
            cmd.Parameters.AddWithValue("$domain", domain.ToString());
            cmd.Parameters.AddWithValue("$name", entityName);
            cmd.Parameters.AddWithValue("$json", blueprintJson);
            cmd.Parameters.AddWithValue("$verified", verifiedByAi ? 1 : 0);
            cmd.Parameters.AddWithValue("$llm", evaluatedByLlm ? 1 : 0);
            cmd.Parameters.AddWithValue("$regens", regenerationCount);
            cmd.Parameters.AddWithValue("$analyses", Math.Max(1, totalAnalyses));
            cmd.Parameters.AddWithValue("$score", coherenceScore);
            cmd.Parameters.AddWithValue("$summary", auditSummary ?? string.Empty);
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public GameSpriteBlueprint? LoadAuditedSpriteBlueprint(string subjectKey)
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT blueprint_json FROM sprite_audit_registry WHERE subject_key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", subjectKey);
            var raw = cmd.ExecuteScalar() as string;
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            return DeserializeOrDefault<GameSpriteBlueprint?>(raw, null);
        }
    }

    public (int PersistedCount, int LlmAuditedCount, int RegeneratedCount) GetSpriteAuditStats()
    {
        lock (_dbLock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*),
                       COALESCE(SUM(CASE WHEN evaluated_by_llm = 1 THEN 1 ELSE 0 END), 0),
                       COALESCE(SUM(regeneration_count), 0)
                FROM sprite_audit_registry;
                """;
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                return (0, 0, 0);
            return (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
        }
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
