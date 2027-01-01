using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record CapturedSpiritEntry(
    string SpiritId,
    string MonsterTemplateId,
    string DisplayName,
    int Level,
    int CurrentHp,
    int MaxHp,
    int AttackPower,
    int Defense,
    ushort OutfitId,
    int PreferredAiRangeSqm,
    IReadOnlyList<string> SkillIds,
    bool IsBoss = false);

public sealed record CharacterRecord(
    string CharacterId,
    string AccountId,
    string Name,
    int Level,
    long Xp,
    string PrimarySourceId,
    string SecondarySourceId,
    TileCoord Position,
    int Hp,
    int MaxHp,
    int Gold = 100,
    int DepotGold = 0,
    string VocationId = "guerreiro",
    ulong TreeSeed = 0,
    IReadOnlyList<string>? IndividualityIds = null,
    IReadOnlyList<string>? AllocatedNodeIds = null,
    int RespecCount = 0,
    FightStance Stance = FightStance.Balanced,
    ChaseMode Chase = ChaseMode.Stand,
    int PrimaryResource = 100,
    int MaxPrimaryResource = 100,
    ushort OutfitId = 128,
    byte DisplayMode = 0,
    CharacterAttributeAllocation? AllocatedAttributes = null,
    IReadOnlyList<HotbarSlotWireEntry>? HotbarSlots = null,
    AutoCombatConfigWireData? AutoCombatConfig = null,
    int HighestLevelReached = 1,
    byte FontSize = 1,
    IReadOnlyList<CapturedSpiritEntry>? CapturedSpirits = null,
    IReadOnlyList<string>? CopiedSkillIds = null,
    IReadOnlyList<PoraoRelicSlotEntry>? PoraoRelics = null,
    IReadOnlyList<WaystoneWireEntry>? UnlockedWaystones = null,
    IReadOnlyDictionary<string, long>? ClaimedChestCooldowns = null);

public sealed record StoredCharacterItem(
    string InstanceId,
    string CharacterId,
    string TemplateId,
    string StorageLocation, // "inventory" | "equipped" | "depot"
    EquipmentSlotKind? EquippedSlot,
    int Quantity,
    IReadOnlyList<string>? RolledSkillIds = null);

public sealed record CharacterPersistenceSnapshot(
    string CharacterId,
    TileCoord Position,
    int Level,
    long Xp,
    int Hp,
    int MaxHp,
    int Gold,
    string VocationId,
    ulong TreeSeed,
    IReadOnlyList<string> IndividualityIds,
    IReadOnlyList<string> AllocatedNodeIds,
    int RespecCount,
    IReadOnlyList<OwnedItemStack> CarriedItems,
    FightStance Stance = FightStance.Balanced,
    ChaseMode Chase = ChaseMode.Stand,
    int PrimaryResource = 100,
    int MaxPrimaryResource = 100,
    ushort OutfitId = 128,
    byte DisplayMode = 0,
    CharacterAttributeAllocation? AllocatedAttributes = null,
    IReadOnlyList<HotbarSlotWireEntry>? HotbarSlots = null,
    AutoCombatConfigWireData? AutoCombatConfig = null,
    int HighestLevelReached = 1,
    byte FontSize = 1,
    IReadOnlyList<CapturedSpiritEntry>? CapturedSpirits = null,
    IReadOnlyList<string>? CopiedSkillIds = null,
    IReadOnlyList<PoraoRelicSlotEntry>? PoraoRelics = null,
    IReadOnlyList<WaystoneWireEntry>? UnlockedWaystones = null,
    IReadOnlyDictionary<string, long>? ClaimedChestCooldowns = null);

/// <summary>
/// Persistência relacional limpa (Accounts 1:N Characters, Itens Normalizados, Depot, Troca ACID, Guildas e Corpses)
/// com migração incremental v1 -> v12 NÃO-DESTRUTIVA (ZERO DROP TABLE) e canal Write-Behind assíncrono.
/// </summary>
public sealed class RelationalAccountStore : IAsyncDisposable
{
    private const int Pbkdf2Iterations = 210_000;
    private const int CurrentSchemaVersion = 12;

    private readonly string _connectionString;
    private readonly Channel<Func<CancellationToken, ValueTask>> _writeBehindQueue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _writerTask;

    public RelationalAccountStore(string sqlitePath)
    {
        var full = Path.GetFullPath(sqlitePath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = full,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeOrMigrateSchema();

        _writeBehindQueue = Channel.CreateUnbounded<Func<CancellationToken, ValueTask>>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        _writerTask = Task.Run(() => DrainWriteBehindAsync(_cts.Token));
    }

    private void InitializeOrMigrateSchema()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;";
            pragma.ExecuteNonQuery();
        }

        int version;
        using (var uv = conn.CreateCommand())
        {
            uv.CommandText = "PRAGMA user_version;";
            version = Convert.ToInt32(uv.ExecuteScalar());
        }

        if (version < 1)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS accounts (
                    account_id TEXT PRIMARY KEY,
                    login TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    password_hash TEXT NOT NULL,
                    password_salt TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS characters (
                    character_id TEXT PRIMARY KEY,
                    account_id TEXT NOT NULL REFERENCES accounts(account_id) ON DELETE CASCADE,
                    name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    level INTEGER NOT NULL DEFAULT 1,
                    xp INTEGER NOT NULL DEFAULT 0,
                    primary_source_id TEXT NOT NULL,
                    secondary_source_id TEXT NOT NULL,
                    x INTEGER NOT NULL DEFAULT 0,
                    y INTEGER NOT NULL DEFAULT 0,
                    z INTEGER NOT NULL DEFAULT 0,
                    hp INTEGER NOT NULL DEFAULT 100,
                    max_hp INTEGER NOT NULL DEFAULT 100,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_characters_account ON characters(account_id);
                PRAGMA user_version = 1;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 1;
        }

        if (version < 2)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "gold", "INTEGER NOT NULL DEFAULT 100");
            EnsureColumnExists(conn, tx, "characters", "depot_gold", "INTEGER NOT NULL DEFAULT 0");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS character_items (
                    instance_id TEXT PRIMARY KEY,
                    character_id TEXT NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
                    template_id TEXT NOT NULL,
                    storage_location TEXT NOT NULL,
                    equipped_slot INTEGER,
                    quantity INTEGER NOT NULL DEFAULT 1
                );

                CREATE INDEX IF NOT EXISTS ix_character_items_owner ON character_items(character_id, storage_location);

                CREATE TABLE IF NOT EXISTS guilds (
                    guild_id TEXT PRIMARY KEY,
                    name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    tag TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    leader_character_id TEXT NOT NULL,
                    vault_gold INTEGER NOT NULL DEFAULT 0,
                    created_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS guild_members (
                    guild_id TEXT NOT NULL REFERENCES guilds(guild_id) ON DELETE CASCADE,
                    character_id TEXT NOT NULL UNIQUE REFERENCES characters(character_id) ON DELETE CASCADE,
                    role TEXT NOT NULL,
                    PRIMARY KEY (guild_id, character_id)
                );

                CREATE TABLE IF NOT EXISTS world_corpses (
                    corpse_id TEXT PRIMARY KEY,
                    victim_character_id TEXT NOT NULL,
                    killer_character_id TEXT,
                    x INTEGER NOT NULL,
                    y INTEGER NOT NULL,
                    z INTEGER NOT NULL,
                    dropped_gold INTEGER NOT NULL DEFAULT 0,
                    items_json TEXT NOT NULL DEFAULT '[]',
                    created_at_utc TEXT NOT NULL
                );

                PRAGMA user_version = 2;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 2;
        }

        if (version < 3)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "vocation_id", "TEXT NOT NULL DEFAULT 'guerreiro'");
            EnsureColumnExists(conn, tx, "characters", "tree_seed", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, tx, "characters", "individualities_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "allocated_nodes_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "respec_count", "INTEGER NOT NULL DEFAULT 0");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version = 3;";
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 3;
        }

        if (version < 4)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "character_items", "rolled_skills_json", "TEXT NOT NULL DEFAULT '[]'");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS skill_scope_registry (
                    skill_id TEXT PRIMARY KEY,
                    scope TEXT NOT NULL CHECK (scope IN ('Tree', 'Item', 'Monster')),
                    item_rarity TEXT NULL
                );

                CREATE TABLE IF NOT EXISTS character_item_skills (
                    instance_id TEXT NOT NULL REFERENCES character_items(instance_id) ON DELETE CASCADE,
                    skill_id TEXT NOT NULL REFERENCES skill_scope_registry(skill_id),
                    PRIMARY KEY (instance_id, skill_id)
                );

                CREATE TRIGGER IF NOT EXISTS trg_character_item_skills_only_item
                BEFORE INSERT ON character_item_skills
                BEGIN
                    SELECT CASE
                        WHEN (SELECT scope FROM skill_scope_registry WHERE skill_id = NEW.skill_id) != 'Item'
                        THEN RAISE(ABORT, 'Apenas skills com scope=Item podem ser vinculadas a itens.')
                    END;
                END;

                CREATE TRIGGER IF NOT EXISTS trg_skill_scope_no_flip_when_on_item
                BEFORE UPDATE ON skill_scope_registry
                WHEN OLD.scope = 'Item' AND NEW.scope != 'Item'
                BEGIN
                    SELECT CASE
                        WHEN EXISTS (SELECT 1 FROM character_item_skills WHERE skill_id = NEW.skill_id)
                        THEN RAISE(ABORT, 'Skill vinculada a item não pode mudar para scope=Tree.')
                    END;
                END;

                PRAGMA user_version = 4;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 4;
        }

        if (version < 5)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "origin_kind", "TEXT NOT NULL DEFAULT 'Common'");
            EnsureColumnExists(conn, tx, "characters", "clan_id", "TEXT NULL");
            EnsureColumnExists(conn, tx, "characters", "character_grade", "TEXT NOT NULL DEFAULT 'Grade4'");
            EnsureColumnExists(conn, tx, "characters", "active_vows_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "completed_missions_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "boss_fragments", "INTEGER NOT NULL DEFAULT 0");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS character_absorbed_curses (
                    curse_instance_id TEXT PRIMARY KEY,
                    character_id TEXT NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
                    monster_template_id TEXT NOT NULL,
                    curse_grade TEXT NOT NULL,
                    absorbed_at_utc TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_absorbed_curses_owner ON character_absorbed_curses(character_id);

                CREATE TABLE IF NOT EXISTS character_bestiary_entries (
                    character_id TEXT NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
                    monster_template_id TEXT NOT NULL,
                    kill_count INTEGER NOT NULL DEFAULT 0,
                    exorcised_count INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (character_id, monster_template_id)
                );

                CREATE TABLE IF NOT EXISTS character_public_revealed_techniques (
                    character_id TEXT NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
                    skill_id TEXT NOT NULL,
                    revealed_at_utc TEXT NOT NULL,
                    PRIMARY KEY (character_id, skill_id)
                );

                PRAGMA user_version = 5;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 5;
        }

        if (version < 6)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "fight_stance", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, tx, "characters", "chase_mode", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumnExists(conn, tx, "characters", "primary_resource", "INTEGER NOT NULL DEFAULT 100");
            EnsureColumnExists(conn, tx, "characters", "max_primary_resource", "INTEGER NOT NULL DEFAULT 100");
            EnsureColumnExists(conn, tx, "characters", "outfit_id", "INTEGER NOT NULL DEFAULT 128");
            EnsureColumnExists(conn, tx, "characters", "settings_json", "TEXT NOT NULL DEFAULT '{}'");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version = 6;";
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 6;
        }

        if (version < 7)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "allocated_attributes_json", "TEXT NOT NULL DEFAULT '{}'");
            EnsureColumnExists(conn, tx, "characters", "hotbar_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "auto_combat_json", "TEXT NOT NULL DEFAULT '{}'");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version = 7;";
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 7;
        }

        if (version < 8)
        {
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "highest_level_reached", "INTEGER NOT NULL DEFAULT 1");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE characters SET highest_level_reached = level WHERE highest_level_reached < level;
                PRAGMA user_version = 8;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 8;
        }

        if (version < 9)
        {
            // Migração v8 -> v9: amplia CHECK de skill_scope_registry para aceitar 'Monster' em bancos já existentes.
            using (var fkOff = conn.CreateCommand())
            {
                fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
                fkOff.ExecuteNonQuery();
            }

            try
            {
                using var tx = conn.BeginTransaction();
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = $"""
                    DROP TRIGGER IF EXISTS trg_character_item_skills_only_item;
                    DROP TRIGGER IF EXISTS trg_skill_scope_no_flip_when_on_item;
                    CREATE TABLE skill_scope_registry_v9 (
                        skill_id TEXT PRIMARY KEY,
                        scope TEXT NOT NULL CHECK (scope IN ('Tree', 'Item', 'Monster')),
                        item_rarity TEXT NULL
                    );
                    INSERT OR IGNORE INTO skill_scope_registry_v9 (skill_id, scope, item_rarity)
                    SELECT skill_id, scope, item_rarity FROM skill_scope_registry;
                    DROP TABLE skill_scope_registry;
                    ALTER TABLE skill_scope_registry_v9 RENAME TO skill_scope_registry;

                    CREATE TRIGGER IF NOT EXISTS trg_character_item_skills_only_item
                    BEFORE INSERT ON character_item_skills
                    BEGIN
                        SELECT CASE
                            WHEN (SELECT scope FROM skill_scope_registry WHERE skill_id = NEW.skill_id) != 'Item'
                            THEN RAISE(ABORT, 'Apenas skills com scope=Item podem ser vinculadas a itens.')
                        END;
                    END;

                    CREATE TRIGGER IF NOT EXISTS trg_skill_scope_no_flip_when_on_item
                    BEFORE UPDATE ON skill_scope_registry
                    WHEN OLD.scope = 'Item' AND NEW.scope != 'Item'
                    BEGIN
                        SELECT CASE
                            WHEN EXISTS (SELECT 1 FROM character_item_skills WHERE skill_id = NEW.skill_id)
                            THEN RAISE(ABORT, 'Skill vinculada a item não pode mudar para scope=Tree.')
                        END;
                    END;

                    PRAGMA user_version = 9;
                    """;
                cmd.ExecuteNonQuery();
                tx.Commit();
                version = 9;
            }
            finally
            {
                using var fkOn = conn.CreateCommand();
                fkOn.CommandText = "PRAGMA foreign_keys = ON;";
                fkOn.ExecuteNonQuery();
            }
        }

        if (version < 10)
        {
            // Migração v9 -> v10: persistência do Acervo de Maldições Capturadas (Geto) e Grimório de Cópias Permanente (Yuta).
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "captured_spirits_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "copied_skills_json", "TEXT NOT NULL DEFAULT '[]'");
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version = 10;";
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 10;
        }

        if (version < 11)
        {
            // Migração v10 -> v11: persistência das Relíquias Imaginárias do Porão.
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "porao_relics_json", "TEXT NOT NULL DEFAULT '[]'");
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version = 11;";
            cmd.ExecuteNonQuery();
            tx.Commit();
            version = 11;
        }

        if (version < 12)
        {
            // Migração v11 -> v12: Waystones desbloqueadas e cooldowns de baús protegidos de dungeons (WorldGen v3).
            using var tx = conn.BeginTransaction();
            EnsureColumnExists(conn, tx, "characters", "unlocked_waystones_json", "TEXT NOT NULL DEFAULT '[]'");
            EnsureColumnExists(conn, tx, "characters", "claimed_chests_json", "TEXT NOT NULL DEFAULT '{}'");
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"PRAGMA user_version = {CurrentSchemaVersion};";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
    }

    private static void EnsureColumnExists(SqliteConnection conn, SqliteTransaction tx, string table, string col, string def)
    {
        using var check = conn.CreateCommand();
        check.Transaction = tx;
        check.CommandText = $"PRAGMA table_info({table});";
        using var r = check.ExecuteReader();
        while (r.Read())
        {
            if (string.Equals(r.GetString(1), col, StringComparison.OrdinalIgnoreCase))
                return;
        }
        r.Close();

        using var alter = conn.CreateCommand();
        alter.Transaction = tx;
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {col} {def};";
        alter.ExecuteNonQuery();
    }

    public async Task<string> RegisterAccountAsync(string login, string password, CancellationToken ct = default)
    {
        var normalizedLogin = login.Trim();
        if (normalizedLogin.Length < 3 || password.Length < 3)
            throw new ArgumentException("Login (mín. 3) ou senha (mín. 3) inválidos.");

        var accountId = $"acc_{Guid.NewGuid():N}"[..20];
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA512, 32);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO accounts (account_id, login, password_hash, password_salt, created_at_utc)
            VALUES ($id, $login, $hash, $salt, $now);
            """;
        cmd.Parameters.AddWithValue("$id", accountId);
        cmd.Parameters.AddWithValue("$login", normalizedLogin);
        cmd.Parameters.AddWithValue("$hash", Convert.ToBase64String(hash));
        cmd.Parameters.AddWithValue("$salt", Convert.ToBase64String(salt));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);

        return accountId;
    }

    public async Task<string?> TryAuthenticateAsync(string login, string password, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT account_id, password_hash, password_salt FROM accounts WHERE login = $login;";
        cmd.Parameters.AddWithValue("$login", login.Trim());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        var accountId = reader.GetString(0);
        var expectedHash = Convert.FromBase64String(reader.GetString(1));
        var salt = Convert.FromBase64String(reader.GetString(2));
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA512, 32);

        return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash) ? accountId : null;
    }

    public async Task<CharacterRecord> CreateCharacterAsync(
        string accountId,
        string name,
        string primarySourceId,
        string secondarySourceId,
        TileCoord spawn,
        int initialGold = 100,
        CancellationToken ct = default,
        string vocationId = "guerreiro",
        ulong treeSeed = 0,
        IReadOnlyList<string>? individualityIds = null)
    {
        if (string.Equals(primarySourceId, secondarySourceId, StringComparison.Ordinal))
            throw new ArgumentException("As duas Fontes de Poder do personagem devem ser distintas.");

        var charId = $"chr_{Guid.NewGuid():N}"[..20];
        var inds = individualityIds ?? [];
        var effectiveSeed = treeSeed != 0
            ? treeSeed
            : SixPathTreeEngine.DeriveDeterministicTreeSeed(charId, vocationId, inds);
        var record = new CharacterRecord(
            charId, accountId, name.Trim(), 1, 0, primarySourceId, secondarySourceId, spawn, 150, 150, initialGold, 0,
            vocationId, effectiveSeed, inds, [], 0);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO characters (
                character_id, account_id, name, level, xp,
                primary_source_id, secondary_source_id, x, y, z, hp, max_hp, gold, depot_gold,
                vocation_id, tree_seed, individualities_json, allocated_nodes_json, respec_count, updated_at_utc
            ) VALUES (
                $id, $acc, $name, $lvl, $xp,
                $src1, $src2, $x, $y, $z, $hp, $maxHp, $gold, 0,
                $voc, $seed, $inds, '[]', 0, $now
            );
            """;
        cmd.Parameters.AddWithValue("$id", record.CharacterId);
        cmd.Parameters.AddWithValue("$acc", record.AccountId);
        cmd.Parameters.AddWithValue("$name", record.Name);
        cmd.Parameters.AddWithValue("$lvl", record.Level);
        cmd.Parameters.AddWithValue("$xp", record.Xp);
        cmd.Parameters.AddWithValue("$src1", record.PrimarySourceId);
        cmd.Parameters.AddWithValue("$src2", record.SecondarySourceId);
        cmd.Parameters.AddWithValue("$x", record.Position.X);
        cmd.Parameters.AddWithValue("$y", record.Position.Y);
        cmd.Parameters.AddWithValue("$z", (int)record.Position.Z);
        cmd.Parameters.AddWithValue("$hp", record.Hp);
        cmd.Parameters.AddWithValue("$maxHp", record.MaxHp);
        cmd.Parameters.AddWithValue("$gold", record.Gold);
        cmd.Parameters.AddWithValue("$voc", record.VocationId);
        cmd.Parameters.AddWithValue("$seed", unchecked((long)record.TreeSeed));
        cmd.Parameters.AddWithValue("$inds", JsonSerializer.Serialize(inds));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);

        return record;
    }

    public async Task<bool> DeleteCharacterAsync(string accountId, string characterId, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys=ON;";
        await pragma.ExecuteNonQueryAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM characters WHERE character_id = $id AND account_id = $acc;";
        cmd.Parameters.AddWithValue("$id", characterId);
        cmd.Parameters.AddWithValue("$acc", accountId);
        var affected = await cmd.ExecuteNonQueryAsync(ct);
        return affected > 0;
    }

    public async Task SaveCharacterTreeStateAsync(
        string characterId,
        string vocationId,
        ulong treeSeed,
        IReadOnlyList<string> individualityIds,
        IReadOnlyCollection<string> allocatedNodeIds,
        int respecCount,
        int gold,
        CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE characters
            SET vocation_id = $voc,
                tree_seed = $seed,
                individualities_json = $inds,
                allocated_nodes_json = $alloc,
                respec_count = $respec,
                gold = $gold,
                updated_at_utc = $now
            WHERE character_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", characterId);
        cmd.Parameters.AddWithValue("$voc", vocationId);
        cmd.Parameters.AddWithValue("$seed", unchecked((long)treeSeed));
        cmd.Parameters.AddWithValue("$inds", JsonSerializer.Serialize(individualityIds));
        cmd.Parameters.AddWithValue("$alloc", JsonSerializer.Serialize(allocatedNodeIds));
        cmd.Parameters.AddWithValue("$respec", respecCount);
        cmd.Parameters.AddWithValue("$gold", gold);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<CharacterRecord>> ListAccountCharactersAsync(string accountId, CancellationToken ct = default)
    {
        var list = new List<CharacterRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT character_id, account_id, name, level, xp, primary_source_id, secondary_source_id, x, y, z, hp, max_hp, gold, depot_gold,
                   vocation_id, tree_seed, individualities_json, allocated_nodes_json, respec_count,
                   fight_stance, chase_mode, primary_resource, max_primary_resource, outfit_id, settings_json,
                   allocated_attributes_json, hotbar_json, auto_combat_json, highest_level_reached, captured_spirits_json, copied_skills_json, porao_relics_json,
                   unlocked_waystones_json, claimed_chests_json
            FROM characters WHERE account_id = $acc ORDER BY name;
            """;
        cmd.Parameters.AddWithValue("$acc", accountId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var inds = JsonSerializer.Deserialize<List<string>>(r.GetString(16)) ?? [];
            var allocs = JsonSerializer.Deserialize<List<string>>(r.GetString(17)) ?? [];
            var settingsRaw = r.IsDBNull(24) ? "{}" : r.GetString(24);
            var displayMode = ParseDisplayModeFromSettingsJson(settingsRaw);
            var fontSize = ParseFontSizeFromSettingsJson(settingsRaw);
            var attrs = ParseAllocatedAttributesJson(r.IsDBNull(25) ? "{}" : r.GetString(25));
            var hotbar = ParseHotbarJson(r.IsDBNull(26) ? "[]" : r.GetString(26));
            var autoCombat = ParseAutoCombatJson(r.IsDBNull(27) ? "{}" : r.GetString(27));
            var lvl = r.GetInt32(3);
            var highestLvl = r.IsDBNull(28) ? lvl : Math.Max(lvl, r.GetInt32(28));
            var capturedRaw = r.IsDBNull(29) ? "[]" : r.GetString(29);
            List<CapturedSpiritEntry> captured;
            try { captured = JsonSerializer.Deserialize<List<CapturedSpiritEntry>>(capturedRaw) ?? []; }
            catch { captured = []; }
            var copiedRaw = r.IsDBNull(30) ? "[]" : r.GetString(30);
            List<string> copiedSkills;
            try { copiedSkills = JsonSerializer.Deserialize<List<string>>(copiedRaw) ?? []; }
            catch { copiedSkills = []; }
            var poraoRaw = r.IsDBNull(31) ? "[]" : r.GetString(31);
            List<PoraoRelicSlotEntry> poraoRelics;
            try { poraoRelics = JsonSerializer.Deserialize<List<PoraoRelicSlotEntry>>(poraoRaw) ?? []; }
            catch { poraoRelics = []; }
            var wsRaw = r.IsDBNull(32) ? "[]" : r.GetString(32);
            List<WaystoneWireEntry> unlockedWaystones;
            try { unlockedWaystones = JsonSerializer.Deserialize<List<WaystoneWireEntry>>(wsRaw) ?? []; }
            catch { unlockedWaystones = []; }
            var chestsRaw = r.IsDBNull(33) ? "{}" : r.GetString(33);
            Dictionary<string, long> claimedChests;
            try { claimedChests = JsonSerializer.Deserialize<Dictionary<string, long>>(chestsRaw) ?? new(StringComparer.Ordinal); }
            catch { claimedChests = new(StringComparer.Ordinal); }
            list.Add(new CharacterRecord(
                r.GetString(0),
                r.GetString(1),
                r.GetString(2),
                lvl,
                r.GetInt64(4),
                r.GetString(5),
                r.GetString(6),
                new TileCoord(r.GetInt32(7), r.GetInt32(8), (sbyte)r.GetInt32(9)),
                r.GetInt32(10),
                r.GetInt32(11),
                r.GetInt32(12),
                r.GetInt32(13),
                r.GetString(14),
                unchecked((ulong)r.GetInt64(15)),
                inds,
                allocs,
                r.GetInt32(18),
                (FightStance)r.GetInt32(19),
                (ChaseMode)r.GetInt32(20),
                r.GetInt32(21),
                r.GetInt32(22),
                (ushort)Math.Clamp(r.GetInt32(23), 1, ushort.MaxValue),
                displayMode,
                attrs,
                hotbar,
                autoCombat,
                highestLvl,
                fontSize,
                captured,
                copiedSkills,
                poraoRelics,
                unlockedWaystones,
                claimedChests));
        }

        return list;
    }

    /// <summary>
    /// Sincroniza o registro relacional de escopo (Tree vs Item) garantindo a exclusividade em nível de banco de dados.
    /// </summary>
    public async Task SyncSkillScopeRegistryAsync(
        IReadOnlyCollection<SpatialSkillDefinition> skills,
        CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        foreach (var sk in skills)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO skill_scope_registry (skill_id, scope, item_rarity)
                VALUES ($id, $scope, $rarity)
                ON CONFLICT(skill_id) DO UPDATE SET
                    scope = excluded.scope,
                    item_rarity = excluded.item_rarity;
                """;
            cmd.Parameters.AddWithValue("$id", sk.Id);
            cmd.Parameters.AddWithValue("$scope", sk.Scope.ToString());
            cmd.Parameters.AddWithValue("$rarity", sk.TargetItemRarity.HasValue ? sk.TargetItemRarity.Value.ToString() : DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<StoredCharacterItem> GrantItemAsync(
        string characterId,
        string templateId,
        int quantity = 1,
        string location = "inventory",
        EquipmentSlotKind? equippedSlot = null,
        CancellationToken ct = default,
        IReadOnlyList<string>? rolledSkillIds = null)
    {
        var instId = $"itm_{Guid.NewGuid():N}"[..20];
        var rolled = rolledSkillIds ?? [];
        var item = new StoredCharacterItem(instId, characterId, templateId, location, equippedSlot, Math.Max(1, quantity), rolled);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO character_items (instance_id, character_id, template_id, storage_location, equipped_slot, quantity, rolled_skills_json)
                VALUES ($id, $chr, $tmpl, $loc, $slot, $qty, $rolled);
                """;
            cmd.Parameters.AddWithValue("$id", item.InstanceId);
            cmd.Parameters.AddWithValue("$chr", item.CharacterId);
            cmd.Parameters.AddWithValue("$tmpl", item.TemplateId);
            cmd.Parameters.AddWithValue("$loc", item.StorageLocation);
            cmd.Parameters.AddWithValue("$slot", equippedSlot.HasValue ? (object)(int)equippedSlot.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$qty", item.Quantity);
            cmd.Parameters.AddWithValue("$rolled", JsonSerializer.Serialize(rolled));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (rolled.Count > 0)
        {
            foreach (var skillId in rolled)
            {
                await using var linkCmd = conn.CreateCommand();
                linkCmd.Transaction = tx;
                linkCmd.CommandText = """
                    INSERT INTO character_item_skills (instance_id, skill_id)
                    VALUES ($inst, $sid);
                    """;
                linkCmd.Parameters.AddWithValue("$inst", item.InstanceId);
                linkCmd.Parameters.AddWithValue("$sid", skillId);
                await linkCmd.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
        return item;
    }

    public async Task<IReadOnlyList<StoredCharacterItem>> ListCharacterItemsAsync(string characterId, CancellationToken ct = default)
    {
        var list = new List<StoredCharacterItem>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT instance_id, character_id, template_id, storage_location, equipped_slot, quantity, rolled_skills_json
            FROM character_items WHERE character_id = $chr ORDER BY instance_id;
            """;
        cmd.Parameters.AddWithValue("$chr", characterId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            EquipmentSlotKind? slot = r.IsDBNull(4) ? null : (EquipmentSlotKind)r.GetInt32(4);
            var rolledJson = r.IsDBNull(6) ? "[]" : r.GetString(6);
            var rolled = JsonSerializer.Deserialize<List<string>>(rolledJson) ?? [];
            list.Add(new StoredCharacterItem(
                r.GetString(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                slot,
                r.GetInt32(5),
                rolled));
        }
        return list;
    }

    /// <summary>
    /// Troca Segura em 2 Etapas (ACID): transfere itens e ouro entre Jogador A e Jogador B em uma única transação atômica.
    /// </summary>
    public async Task<bool> ExecuteAtomicTwoPhaseTradeAsync(
        string charA,
        IReadOnlyList<string> itemsFromA,
        int goldFromA,
        string charB,
        IReadOnlyList<string> itemsFromB,
        int goldFromB,
        CancellationToken ct = default)
    {
        if (charA == charB || goldFromA < 0 || goldFromB < 0)
            return false;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            var goldA = await ReadCharacterGoldInTxAsync(conn, tx, charA, ct);
            var goldB = await ReadCharacterGoldInTxAsync(conn, tx, charB, ct);
            if (goldA < goldFromA || goldB < goldFromB)
            {
                await tx.RollbackAsync(ct);
                return false;
            }

            foreach (var itemId in itemsFromA)
            {
                if (!await ReassignInventoryItemInTxAsync(conn, tx, itemId, fromChar: charA, toChar: charB, ct))
                {
                    await tx.RollbackAsync(ct);
                    return false;
                }
            }

            foreach (var itemId in itemsFromB)
            {
                if (!await ReassignInventoryItemInTxAsync(conn, tx, itemId, fromChar: charB, toChar: charA, ct))
                {
                    await tx.RollbackAsync(ct);
                    return false;
                }
            }

            var netDeltaA = goldFromB - goldFromA;
            if (netDeltaA != 0)
            {
                await AdjustCharacterGoldInTxAsync(conn, tx, charA, netDeltaA, ct);
                await AdjustCharacterGoldInTxAsync(conn, tx, charB, -netDeltaA, ct);
            }

            await tx.CommitAsync(ct);
            return true;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            return false;
        }
    }

    /// <summary>
    /// Transfere item e/ou ouro atomicamente entre Inventário e Depot Seguro da cidade.
    /// </summary>
    public async Task<bool> ExecuteAtomicDepotTransferAsync(
        string characterId,
        string? itemInstanceId,
        bool moveToDepot,
        int goldDeltaToDepot,
        CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            if (goldDeltaToDepot != 0)
            {
                await using var gCmd = conn.CreateCommand();
                gCmd.Transaction = tx;
                gCmd.CommandText = "SELECT gold, depot_gold FROM characters WHERE character_id = $chr;";
                gCmd.Parameters.AddWithValue("$chr", characterId);
                await using var r = await gCmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                {
                    await tx.RollbackAsync(ct);
                    return false;
                }
                var gold = r.GetInt32(0);
                var depotGold = r.GetInt32(1);
                await r.CloseAsync();

                if (gold - goldDeltaToDepot < 0 || depotGold + goldDeltaToDepot < 0)
                {
                    await tx.RollbackAsync(ct);
                    return false;
                }

                await using var uCmd = conn.CreateCommand();
                uCmd.Transaction = tx;
                uCmd.CommandText = "UPDATE characters SET gold = gold - $d, depot_gold = depot_gold + $d WHERE character_id = $chr;";
                uCmd.Parameters.AddWithValue("$d", goldDeltaToDepot);
                uCmd.Parameters.AddWithValue("$chr", characterId);
                await uCmd.ExecuteNonQueryAsync(ct);
            }

            if (!string.IsNullOrWhiteSpace(itemInstanceId))
            {
                var expectedSrc = moveToDepot ? "inventory" : "depot";
                var nextDst = moveToDepot ? "depot" : "inventory";
                await using var iCmd = conn.CreateCommand();
                iCmd.Transaction = tx;
                iCmd.CommandText = """
                    UPDATE character_items
                    SET storage_location = $dst, equipped_slot = NULL
                    WHERE instance_id = $id AND character_id = $chr AND storage_location = $src;
                    """;
                iCmd.Parameters.AddWithValue("$dst", nextDst);
                iCmd.Parameters.AddWithValue("$id", itemInstanceId);
                iCmd.Parameters.AddWithValue("$chr", characterId);
                iCmd.Parameters.AddWithValue("$src", expectedSrc);
                if (await iCmd.ExecuteNonQueryAsync(ct) != 1)
                {
                    await tx.RollbackAsync(ct);
                    return false;
                }
            }

            await tx.CommitAsync(ct);
            return true;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            return false;
        }
    }

    public async Task<string> CreateGuildAsync(string name, string tag, string leaderCharacterId, CancellationToken ct = default)
    {
        var guildId = $"gld_{Guid.NewGuid():N}"[..16];
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO guilds (guild_id, name, tag, leader_character_id, vault_gold, created_at_utc)
                VALUES ($id, $name, $tag, $leader, 0, $now);

                INSERT INTO guild_members (guild_id, character_id, role)
                VALUES ($id, $leader, 'Leader');
                """;
            cmd.Parameters.AddWithValue("$id", guildId);
            cmd.Parameters.AddWithValue("$name", name.Trim());
            cmd.Parameters.AddWithValue("$tag", tag.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$leader", leaderCharacterId);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return guildId;
    }

    public async Task PersistWorldCorpseAtomicAsync(WorldCorpseContainer corpse, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        // Remove itens dropados (e eventual ouro dropado) da vítima e persiste no Corpse Container na mesma transação!
        if (corpse.DroppedGold > 0)
            await AdjustCharacterGoldInTxAsync(conn, tx, corpse.VictimCharacterId, -corpse.DroppedGold, ct);

        foreach (var dropped in corpse.DroppedItems)
        {
            await using var del = conn.CreateCommand();
            del.Transaction = tx;
            del.CommandText = "DELETE FROM character_items WHERE instance_id = $id AND character_id = $chr;";
            del.Parameters.AddWithValue("$id", dropped.InstanceId);
            del.Parameters.AddWithValue("$chr", corpse.VictimCharacterId);
            await del.ExecuteNonQueryAsync(ct);
        }

        await using (var ins = conn.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO world_corpses (corpse_id, victim_character_id, killer_character_id, x, y, z, dropped_gold, items_json, created_at_utc)
                VALUES ($id, $vic, $kil, $x, $y, $z, $gold, $items, $now);
                """;
            ins.Parameters.AddWithValue("$id", corpse.CorpseId);
            ins.Parameters.AddWithValue("$vic", corpse.VictimCharacterId);
            ins.Parameters.AddWithValue("$kil", (object?)corpse.KillerCharacterId ?? DBNull.Value);
            ins.Parameters.AddWithValue("$x", corpse.Position.X);
            ins.Parameters.AddWithValue("$y", corpse.Position.Y);
            ins.Parameters.AddWithValue("$z", (int)corpse.Position.Z);
            ins.Parameters.AddWithValue("$gold", corpse.DroppedGold);
            ins.Parameters.AddWithValue("$items", JsonSerializer.Serialize(corpse.DroppedItems));
            ins.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await ins.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    private static async Task<int> ReadCharacterGoldInTxAsync(SqliteConnection conn, SqliteTransaction tx, string charId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT gold FROM characters WHERE character_id = $id;";
        cmd.Parameters.AddWithValue("$id", charId);
        var val = await cmd.ExecuteScalarAsync(ct);
        return val is null ? -1 : Convert.ToInt32(val);
    }

    private static async Task<bool> ReassignInventoryItemInTxAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string itemId,
        string fromChar,
        string toChar,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE character_items
            SET character_id = $to, equipped_slot = NULL
            WHERE instance_id = $id AND character_id = $from AND storage_location = 'inventory';
            """;
        cmd.Parameters.AddWithValue("$to", toChar);
        cmd.Parameters.AddWithValue("$id", itemId);
        cmd.Parameters.AddWithValue("$from", fromChar);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private static async Task AdjustCharacterGoldInTxAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string charId,
        int delta,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE characters SET gold = MAX(0, gold + $d) WHERE character_id = $id;";
        cmd.Parameters.AddWithValue("$d", delta);
        cmd.Parameters.AddWithValue("$id", charId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public void EnqueueCheckpoint(string characterId, TileCoord pos, int hp, long xp)
    {
        _writeBehindQueue.Writer.TryWrite(async ct =>
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE characters
                SET x = $x, y = $y, z = $z, hp = $hp, xp = $xp, updated_at_utc = $now
                WHERE character_id = $id;
                """;
            cmd.Parameters.AddWithValue("$x", pos.X);
            cmd.Parameters.AddWithValue("$y", pos.Y);
            cmd.Parameters.AddWithValue("$z", (int)pos.Z);
            cmd.Parameters.AddWithValue("$hp", hp);
            cmd.Parameters.AddWithValue("$xp", xp);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id", characterId);
            await cmd.ExecuteNonQueryAsync(ct);
        });
    }

    /// <summary>
    /// Enfileira checkpoint completo e atômico do personagem fora do tick de 20 Hz:
    /// persiste posição, nível, XP, HP/MaxHP, ouro, árvore de 6 caminhos e inventário/equipamentos
    /// sem afetar itens armazenados no Depot.
    /// </summary>
    public async Task SaveCharacterDisplayModeAsync(string characterId, byte displayMode, CancellationToken ct = default) =>
        await SaveCharacterSettingsAsync(characterId, displayMode, fontSize: 1, ct);

    public async Task SaveCharacterSettingsAsync(string characterId, byte displayMode, byte fontSize, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE characters SET settings_json = $settings, updated_at_utc = $now WHERE character_id = $id;";
        cmd.Parameters.AddWithValue("$settings", SerializeSettingsJson(displayMode, fontSize));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", characterId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static string SerializeSettingsJson(byte displayMode, byte fontSize = 1) =>
        JsonSerializer.Serialize(new Dictionary<string, int>
        {
            ["displayMode"] = Math.Clamp((int)displayMode, 0, 2),
            ["fontSize"] = Math.Clamp((int)fontSize, 0, 2)
        });

    public static byte ParseDisplayModeFromSettingsJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            if (doc.RootElement.TryGetProperty("displayMode", out var prop) && prop.TryGetInt32(out var val))
                return (byte)Math.Clamp(val, 0, 2);
        }
        catch
        {
        }
        return 0;
    }

    public static byte ParseFontSizeFromSettingsJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            if (doc.RootElement.TryGetProperty("fontSize", out var prop) && prop.TryGetInt32(out var val))
                return (byte)Math.Clamp(val, 0, 2);
        }
        catch
        {
        }
        return 1;
    }

    public async Task SaveCharacterHotbarAsync(string characterId, IReadOnlyList<HotbarSlotWireEntry> slots, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE characters SET hotbar_json = $hotbar, updated_at_utc = $now WHERE character_id = $id;";
        cmd.Parameters.AddWithValue("$hotbar", JsonSerializer.Serialize(slots));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", characterId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SaveCharacterAutoCombatAsync(string characterId, AutoCombatConfigWireData config, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE characters SET auto_combat_json = $cfg, updated_at_utc = $now WHERE character_id = $id;";
        cmd.Parameters.AddWithValue("$cfg", JsonSerializer.Serialize(config));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", characterId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static CharacterAttributeAllocation ParseAllocatedAttributesJson(string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json == "{}")
                return new CharacterAttributeAllocation();
            return JsonSerializer.Deserialize<CharacterAttributeAllocation>(json) ?? new CharacterAttributeAllocation();
        }
        catch
        {
            return new CharacterAttributeAllocation();
        }
    }

    public static List<HotbarSlotWireEntry> ParseHotbarJson(string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json == "[]")
                return [];
            return JsonSerializer.Deserialize<List<HotbarSlotWireEntry>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static AutoCombatConfigWireData ParseAutoCombatJson(string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json == "{}")
                return new AutoCombatConfigWireData(false, [], false, 65, false, 50);
            var parsed = JsonSerializer.Deserialize<AutoCombatConfigWireData>(json);
            if (parsed is null)
                return new AutoCombatConfigWireData(false, [], false, 65, false, 50);
            return parsed with
            {
                SkillPriorityOrder = parsed.SkillPriorityOrder ?? [],
                HpPotionThresholdPercent = (byte)Math.Clamp((int)parsed.HpPotionThresholdPercent, 10, 99),
                MpPotionThresholdPercent = (byte)Math.Clamp((int)parsed.MpPotionThresholdPercent, 10, 99)
            };
        }
        catch
        {
            return new AutoCombatConfigWireData(false, [], false, 65, false, 50);
        }
    }

    public void EnqueueFullCharacterCheckpoint(CharacterPersistenceSnapshot snapshot)
    {
        _writeBehindQueue.Writer.TryWrite(ct => PersistFullCharacterCheckpointAsync(snapshot, ct));
    }

    public async ValueTask PersistFullCharacterCheckpointAsync(CharacterPersistenceSnapshot snapshot, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE characters
                SET x = $x, y = $y, z = $z,
                    level = $lvl, xp = $xp,
                    hp = $hp, max_hp = $maxHp,
                    gold = $gold,
                    vocation_id = $voc,
                    tree_seed = $seed,
                    individualities_json = $inds,
                    allocated_nodes_json = $alloc,
                    respec_count = $respec,
                    fight_stance = $stance,
                    chase_mode = $chase,
                    primary_resource = $res,
                    max_primary_resource = $maxRes,
                    outfit_id = $outfit,
                    settings_json = $settings,
                    allocated_attributes_json = $attrs,
                    hotbar_json = $hotbar,
                    auto_combat_json = $autoCombat,
                    highest_level_reached = $highestLvl,
                    captured_spirits_json = $capturedSpirits,
                    copied_skills_json = $copiedSkills,
                    porao_relics_json = $poraoRelics,
                    unlocked_waystones_json = $unlockedWaystones,
                    claimed_chests_json = $claimedChests,
                    updated_at_utc = $now
                WHERE character_id = $id;
                """;
            cmd.Parameters.AddWithValue("$x", snapshot.Position.X);
            cmd.Parameters.AddWithValue("$y", snapshot.Position.Y);
            cmd.Parameters.AddWithValue("$z", (int)snapshot.Position.Z);
            cmd.Parameters.AddWithValue("$lvl", snapshot.Level);
            cmd.Parameters.AddWithValue("$xp", snapshot.Xp);
            cmd.Parameters.AddWithValue("$hp", snapshot.Hp);
            cmd.Parameters.AddWithValue("$maxHp", snapshot.MaxHp);
            cmd.Parameters.AddWithValue("$gold", snapshot.Gold);
            cmd.Parameters.AddWithValue("$voc", snapshot.VocationId);
            cmd.Parameters.AddWithValue("$seed", unchecked((long)snapshot.TreeSeed));
            cmd.Parameters.AddWithValue("$inds", JsonSerializer.Serialize(snapshot.IndividualityIds));
            cmd.Parameters.AddWithValue("$alloc", JsonSerializer.Serialize(snapshot.AllocatedNodeIds));
            cmd.Parameters.AddWithValue("$respec", snapshot.RespecCount);
            cmd.Parameters.AddWithValue("$stance", (int)snapshot.Stance);
            cmd.Parameters.AddWithValue("$chase", (int)snapshot.Chase);
            cmd.Parameters.AddWithValue("$res", snapshot.PrimaryResource);
            cmd.Parameters.AddWithValue("$maxRes", snapshot.MaxPrimaryResource);
            cmd.Parameters.AddWithValue("$outfit", (int)snapshot.OutfitId);
            cmd.Parameters.AddWithValue("$settings", SerializeSettingsJson(snapshot.DisplayMode, snapshot.FontSize));
            cmd.Parameters.AddWithValue("$attrs", JsonSerializer.Serialize(snapshot.AllocatedAttributes ?? new CharacterAttributeAllocation()));
            cmd.Parameters.AddWithValue("$hotbar", JsonSerializer.Serialize(snapshot.HotbarSlots ?? []));
            cmd.Parameters.AddWithValue("$autoCombat", JsonSerializer.Serialize(snapshot.AutoCombatConfig ?? new AutoCombatConfigWireData(false, [], false, 65, false, 50)));
            cmd.Parameters.AddWithValue("$highestLvl", Math.Max(snapshot.Level, snapshot.HighestLevelReached));
            cmd.Parameters.AddWithValue("$capturedSpirits", JsonSerializer.Serialize(snapshot.CapturedSpirits ?? []));
            cmd.Parameters.AddWithValue("$copiedSkills", JsonSerializer.Serialize(snapshot.CopiedSkillIds ?? []));
            cmd.Parameters.AddWithValue("$poraoRelics", JsonSerializer.Serialize(snapshot.PoraoRelics ?? []));
            cmd.Parameters.AddWithValue("$unlockedWaystones", JsonSerializer.Serialize(snapshot.UnlockedWaystones ?? []));
            cmd.Parameters.AddWithValue("$claimedChests", JsonSerializer.Serialize(snapshot.ClaimedChestCooldowns ?? new Dictionary<string, long>()));
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id", snapshot.CharacterId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

            // Substitui apenas itens carregados ('inventory' e 'equipped'), preservando integralmente o 'depot'
            await using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = """
                    DELETE FROM character_items
                    WHERE character_id = $chr AND storage_location IN ('inventory', 'equipped');
                    """;
                del.Parameters.AddWithValue("$chr", snapshot.CharacterId);
                await del.ExecuteNonQueryAsync(ct);
            }

            foreach (var item in snapshot.CarriedItems)
            {
                var loc = item.EquippedSlot.HasValue ? "equipped" : "inventory";
                var rolled = item.RolledSkillIds ?? [];

                await using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = """
                        INSERT OR REPLACE INTO character_items (
                            instance_id, character_id, template_id, storage_location, equipped_slot, quantity, rolled_skills_json
                        ) VALUES ($id, $chr, $tmpl, $loc, $slot, $qty, $rolled);
                        """;
                    ins.Parameters.AddWithValue("$id", item.InstanceId);
                    ins.Parameters.AddWithValue("$chr", snapshot.CharacterId);
                    ins.Parameters.AddWithValue("$tmpl", item.TemplateId);
                    ins.Parameters.AddWithValue("$loc", loc);
                    ins.Parameters.AddWithValue("$slot", item.EquippedSlot.HasValue ? (object)(int)item.EquippedSlot.Value : DBNull.Value);
                    ins.Parameters.AddWithValue("$qty", Math.Max(1, item.Quantity));
                    ins.Parameters.AddWithValue("$rolled", JsonSerializer.Serialize(rolled));
                    await ins.ExecuteNonQueryAsync(ct);
                }

                foreach (var skillId in rolled)
                {
                    await using var link = conn.CreateCommand();
                    link.Transaction = tx;
                    link.CommandText = """
                        INSERT OR IGNORE INTO character_item_skills (instance_id, skill_id)
                        SELECT $inst, $sid WHERE EXISTS (SELECT 1 FROM skill_scope_registry WHERE skill_id = $sid AND scope = 'Item');
                        """;
                    link.Parameters.AddWithValue("$inst", item.InstanceId);
                    link.Parameters.AddWithValue("$sid", skillId);
                    await link.ExecuteNonQueryAsync(ct);
                }
            }

            await tx.CommitAsync(ct);
    }

    public async Task FlushPendingWritesAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_writeBehindQueue.Writer.TryWrite(_ =>
        {
            tcs.TrySetResult();
            return ValueTask.CompletedTask;
        }))
        {
            await tcs.Task.WaitAsync(ct);
        }
    }

    private async Task DrainWriteBehindAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var work in _writeBehindQueue.Reader.ReadAllAsync(ct))
            {
                try { await work(ct); } catch { }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _writeBehindQueue.Writer.TryComplete();
        try { await _writerTask.WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
        _cts.Cancel();
        _cts.Dispose();
    }
}
