using System.Text.Json;
using ApprovalStudio.Web.Models;
using Microsoft.Data.Sqlite;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace ApprovalStudio.Web.Storage;

/// <summary>
/// Repositório privado SQLite do ApprovalStudio.Web:
/// - Persiste versões de skills (v1, v2...), status de revisão, histórico de sugestões,
///   revisão de nós da Constelação, vínculos privados de anime/personagem/técnica e histórico de releases .pak.
/// - Jamais expõe referências privadas nos pacotes públicos compilados para o servidor de jogo.
/// </summary>
public sealed class StudioStateStore
{
    private readonly string _connectionString;
    private readonly Lock _writeLock = new();

    public string DatabasePath { get; }

    public StudioStateStore(string dbPath)
    {
        DatabasePath = Path.GetFullPath(dbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private void InitializeSchema()
    {
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS studio_users (
                    user_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    username TEXT NOT NULL UNIQUE,
                    password_hash TEXT NOT NULL,
                    password_salt TEXT NOT NULL,
                    role TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS studio_sessions (
                    token_hash TEXT PRIMARY KEY,
                    user_id INTEGER NOT NULL,
                    csrf_token TEXT NOT NULL,
                    expires_at_utc TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL,
                    FOREIGN KEY(user_id) REFERENCES studio_users(user_id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS skill_versions (
                    version_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    skill_id TEXT NOT NULL,
                    version_number INTEGER NOT NULL,
                    status TEXT NOT NULL,
                    approval_category TEXT NOT NULL,
                    skill_json TEXT NOT NULL,
                    glossary_json TEXT NOT NULL,
                    visual_signature TEXT NOT NULL,
                    power_index REAL NOT NULL,
                    grade TEXT NOT NULL,
                    is_within_band INTEGER NOT NULL,
                    is_published INTEGER NOT NULL DEFAULT 0,
                    suggestion_text TEXT NULL,
                    parent_version_id INTEGER NULL,
                    created_by TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL,
                    reviewed_by TEXT NULL,
                    reviewed_at_utc TEXT NULL,
                    review_notes TEXT NULL,
                    UNIQUE(skill_id, version_number)
                );

                CREATE INDEX IF NOT EXISTS idx_skill_versions_skill ON skill_versions(skill_id, version_number DESC);
                CREATE INDEX IF NOT EXISTS idx_skill_versions_status ON skill_versions(status);

                CREATE TABLE IF NOT EXISTS skill_private_refs (
                    skill_id TEXT PRIMARY KEY,
                    work_code TEXT NOT NULL,
                    anime_title TEXT NOT NULL,
                    character_name TEXT NOT NULL,
                    character_role TEXT NOT NULL,
                    technique_name TEXT NOT NULL,
                    notes TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS node_reviews (
                    node_id TEXT PRIMARY KEY,
                    power_source_id TEXT NULL,
                    ring INTEGER NOT NULL,
                    is_bridge_node INTEGER NOT NULL,
                    granted_skill_id TEXT NULL,
                    approval_category TEXT NOT NULL,
                    status TEXT NOT NULL,
                    reviewed_by TEXT NULL,
                    reviewed_at_utc TEXT NULL
                );

                CREATE TABLE IF NOT EXISTS studio_releases (
                    release_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    release_number INTEGER NOT NULL UNIQUE,
                    content_hash TEXT NOT NULL,
                    pak_file_name TEXT NOT NULL,
                    skill_count INTEGER NOT NULL,
                    node_count INTEGER NOT NULL,
                    published_by TEXT NOT NULL,
                    published_at_utc TEXT NOT NULL,
                    summary TEXT NOT NULL,
                    is_rollback INTEGER NOT NULL DEFAULT 0,
                    rolled_back_from_release INTEGER NULL
                );

                CREATE TABLE IF NOT EXISTS ai_individuality_queue (
                    queue_id INTEGER PRIMARY KEY AUTOINCREMENT,
                    individuality_id TEXT NOT NULL,
                    work_code TEXT NOT NULL,
                    character_name TEXT NOT NULL,
                    status TEXT NOT NULL,
                    attempts_used INTEGER NOT NULL,
                    fun_score INTEGER NOT NULL,
                    fidelity_score INTEGER NOT NULL,
                    unresolved_critical_uncertainties INTEGER NOT NULL DEFAULT 0,
                    dossier_json TEXT NOT NULL,
                    draft_json TEXT NOT NULL,
                    stage_reports_json TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL,
                    reviewed_by TEXT NULL,
                    reviewed_at_utc TEXT NULL,
                    review_notes TEXT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_ai_queue_status ON ai_individuality_queue(status, created_at_utc DESC);

                CREATE TABLE IF NOT EXISTS item_skill_links (
                    item_id TEXT NOT NULL,
                    skill_id TEXT NOT NULL,
                    item_rarity TEXT NOT NULL CHECK (item_rarity IN ('Common', 'Uncommon', 'Rare', 'Epic', 'Legendary')),
                    item_grade TEXT NOT NULL,
                    boss_exclusive INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (item_id, skill_id)
                );

                CREATE TRIGGER IF NOT EXISTS trg_node_reviews_forbid_item_skill
                BEFORE INSERT ON node_reviews
                WHEN NEW.granted_skill_id IS NOT NULL
                BEGIN
                    SELECT CASE
                        WHEN EXISTS (SELECT 1 FROM item_skill_links WHERE skill_id = NEW.granted_skill_id)
                        THEN RAISE(ABORT, 'Skill exclusiva de item não pode ser inserida em nó de árvore.')
                    END;
                END;

                CREATE TRIGGER IF NOT EXISTS trg_item_skill_links_forbid_tree_skill
                BEFORE INSERT ON item_skill_links
                BEGIN
                    SELECT CASE
                        WHEN EXISTS (SELECT 1 FROM node_reviews WHERE granted_skill_id = NEW.skill_id)
                        THEN RAISE(ABORT, 'Skill de árvore não pode ser vinculada a item.')
                    END;
                END;
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public void SyncInitialContent(PackedBundlePayload basePayload, string privateReferencesDir)
    {
        var itemSkillIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var it in basePayload.Items ?? [])
        {
            if (!string.IsNullOrWhiteSpace(it.GrantedSkillId))
                itemSkillIds.Add(it.GrantedSkillId!);
            if (it.ItemSkillPoolIds is not null)
            {
                foreach (var sid in it.ItemSkillPoolIds)
                    itemSkillIds.Add(sid);
            }
        }
        foreach (var sk in basePayload.Skills)
        {
            if (sk.Scope == SkillScope.Item)
                itemSkillIds.Add(sk.Id);
        }
        var nodesBySkill = (basePayload.ConstellationNodes ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
            .GroupBy(n => n.GrantedSkillId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var bandsByGrade = basePayload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = basePayload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var now = DateTimeOffset.UtcNow;

        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            foreach (var skill in basePayload.Skills)
            {
                using var check = conn.CreateCommand();
                check.Transaction = tx;
                check.CommandText = "SELECT COUNT(1) FROM skill_versions WHERE skill_id = $id;";
                check.Parameters.AddWithValue("$id", skill.Id);
                if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                    continue;

                var category = ClassifySkillCategory(skill, itemSkillIds, nodesBySkill);
                var band = bandsByGrade.GetValueOrDefault(skill.Grade);
                var mask = skill.TileMaskId is not null && masksById.TryGetValue(skill.TileMaskId, out var m) ? m : null;
                var eval = band is not null ? PowerIndexCalculator.Evaluate(skill, band, mask) : null;

                var relevantGlossary = ExtractSkillGlossaryEntries(skill, basePayload.Glossary);
                var skillJson = JsonSerializer.Serialize(skill, ContentBundleCompiler.JsonOptions);
                var glossaryJson = JsonSerializer.Serialize(relevantGlossary, ContentBundleCompiler.JsonOptions);

                using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO skill_versions (
                        skill_id, version_number, status, approval_category,
                        skill_json, glossary_json, visual_signature,
                        power_index, grade, is_within_band, is_published,
                        created_by, created_at_utc, reviewed_by, reviewed_at_utc, review_notes
                    ) VALUES (
                        $sid, 1, $status, $cat,
                        $sjson, $gjson, $vsig,
                        $pi, $grade, $inband, 1,
                        'system-import', $now, 'system-import', $now, 'Importado do pacote oficial inicial'
                    );
                    """;
                ins.Parameters.AddWithValue("$sid", skill.Id);
                ins.Parameters.AddWithValue("$status", ReviewStatus.Published.ToString());
                ins.Parameters.AddWithValue("$cat", category.ToString());
                ins.Parameters.AddWithValue("$sjson", skillJson);
                ins.Parameters.AddWithValue("$gjson", glossaryJson);
                ins.Parameters.AddWithValue("$vsig", VisualSignatureFingerprinter.ComputeCanonicalFingerprint(skill.Visual));
                ins.Parameters.AddWithValue("$pi", eval?.EffectivePowerIndex ?? 0.0);
                ins.Parameters.AddWithValue("$grade", skill.Grade.ToString());
                ins.Parameters.AddWithValue("$inband", (eval?.IsApproved ?? false) ? 1 : 0);
                ins.Parameters.AddWithValue("$now", now.ToString("O"));
                ins.ExecuteNonQuery();
            }

            foreach (var node in basePayload.ConstellationNodes ?? [])
            {
                using var check = conn.CreateCommand();
                check.Transaction = tx;
                check.CommandText = "SELECT COUNT(1) FROM node_reviews WHERE node_id = $nid;";
                check.Parameters.AddWithValue("$nid", node.NodeId);
                if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                    continue;

                var cat = ClassifyNodeCategory(node);
                using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO node_reviews (
                        node_id, power_source_id, ring, is_bridge_node, granted_skill_id,
                        approval_category, status, reviewed_by, reviewed_at_utc
                    ) VALUES ($nid, $ps, $ring, $bridge, $gs, $cat, $status, 'system-import', $now);
                    """;
                ins.Parameters.AddWithValue("$nid", node.NodeId);
                ins.Parameters.AddWithValue("$ps", (object?)node.PowerSourceId ?? DBNull.Value);
                ins.Parameters.AddWithValue("$ring", node.Ring);
                ins.Parameters.AddWithValue("$bridge", node.IsBridgeNode ? 1 : 0);
                ins.Parameters.AddWithValue("$gs", (object?)node.GrantedSkillId ?? DBNull.Value);
                ins.Parameters.AddWithValue("$cat", cat.ToString());
                ins.Parameters.AddWithValue("$status", ReviewStatus.Published.ToString());
                ins.Parameters.AddWithValue("$now", now.ToString("O"));
                ins.ExecuteNonQuery();
            }

            foreach (var it in basePayload.Items ?? [])
            {
                var linkedIds = new List<string>();
                if (!string.IsNullOrWhiteSpace(it.GrantedSkillId))
                    linkedIds.Add(it.GrantedSkillId!);
                if (it.ItemSkillPoolIds is not null)
                    linkedIds.AddRange(it.ItemSkillPoolIds);

                foreach (var sid in linkedIds.Distinct(StringComparer.Ordinal))
                {
                    using var linkCmd = conn.CreateCommand();
                    linkCmd.Transaction = tx;
                    linkCmd.CommandText = """
                        INSERT INTO item_skill_links (item_id, skill_id, item_rarity, item_grade, boss_exclusive)
                        VALUES ($iid, $sid, $rar, $grd, $boss)
                        ON CONFLICT(item_id, skill_id) DO UPDATE SET
                            item_rarity = excluded.item_rarity,
                            item_grade = excluded.item_grade,
                            boss_exclusive = excluded.boss_exclusive;
                        """;
                    linkCmd.Parameters.AddWithValue("$iid", it.Id);
                    linkCmd.Parameters.AddWithValue("$sid", sid);
                    linkCmd.Parameters.AddWithValue("$rar", it.Rarity.ToString());
                    linkCmd.Parameters.AddWithValue("$grd", it.Grade.ToString());
                    linkCmd.Parameters.AddWithValue("$boss", it.BossExclusive ? 1 : 0);
                    linkCmd.ExecuteNonQuery();
                }
            }

            tx.Commit();
        }

        ImportPrivateReferences(privateReferencesDir);
        ImportItemSkillPrivateReferences(privateReferencesDir);
    }

    private void ImportItemSkillPrivateReferences(string privateReferencesDir)
    {
        var itemRefsPath = Path.Combine(privateReferencesDir, "item_skills_references.json");
        if (!File.Exists(itemRefsPath))
            return;

        using var doc = JsonDocument.Parse(File.ReadAllText(itemRefsPath));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return;

        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("skillId", out var sidProp))
                    continue;
                var skillId = sidProp.GetString();
                if (string.IsNullOrWhiteSpace(skillId))
                    continue;

                using var upsert = conn.CreateCommand();
                upsert.Transaction = tx;
                upsert.CommandText = """
                    INSERT INTO skill_private_refs (skill_id, work_code, anime_title, character_name, character_role, technique_name, notes)
                    VALUES ($sid, $wc, $anime, $char, $role, $tech, $notes)
                    ON CONFLICT(skill_id) DO UPDATE SET
                        work_code = excluded.work_code,
                        anime_title = excluded.anime_title,
                        character_name = excluded.character_name,
                        character_role = excluded.character_role,
                        technique_name = excluded.technique_name,
                        notes = excluded.notes;
                    """;
                upsert.Parameters.AddWithValue("$sid", skillId);
                upsert.Parameters.AddWithValue("$wc", item.TryGetProperty("workCode", out var wc) ? wc.GetString() ?? "original" : "original");
                upsert.Parameters.AddWithValue("$anime", item.TryGetProperty("animeTitle", out var an) ? an.GetString() ?? "" : "");
                upsert.Parameters.AddWithValue("$char", item.TryGetProperty("characterName", out var ch) ? ch.GetString() ?? "" : "");
                upsert.Parameters.AddWithValue("$role", item.TryGetProperty("characterRole", out var rl) ? rl.GetString() ?? "Secundario" : "Secundario");
                upsert.Parameters.AddWithValue("$tech", item.TryGetProperty("techniqueName", out var tc) ? tc.GetString() ?? "" : "");
                upsert.Parameters.AddWithValue("$notes", item.TryGetProperty("notes", out var nt) ? nt.GetString() ?? "" : "");
                upsert.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    private void ImportPrivateReferences(string privateReferencesDir)
    {
        if (!Directory.Exists(privateReferencesDir))
            return;

        var workTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["jjk"] = "Jujutsu Kaisen",
            ["hxh"] = "Hunter x Hunter",
            ["bleach"] = "Bleach",
            ["black_clover"] = "Black Clover",
            ["jjk_modulo"] = "Jujutsu Kaisen Modulo",
            ["one_piece"] = "One Piece",
            ["frieren"] = "Frieren: Beyond Journey's End",
            ["demon_slayer"] = "Demon Slayer",
            ["naruto"] = "Naruto",
            ["jojo"] = "JoJo's Bizarre Adventure",
            ["chainsaw_man"] = "Chainsaw Man",
            ["mha"] = "My Hero Academia",
            ["mashle"] = "Mashle",
            ["berserk"] = "Berserk",
            ["akashic_records"] = "Akashic Records of Bastard Magic Instructor",
            ["tower_of_god"] = "Tower of God",
            ["tensura"] = "Tensei Shitara Slime Datta Ken",
            ["solo_leveling"] = "Solo Leveling"
        };

        var mandatoryPath = Path.Combine(privateReferencesDir, "mandatory_55_stress_test_dossiers.json");
        if (!File.Exists(mandatoryPath))
            return;

        using var doc = JsonDocument.Parse(File.ReadAllText(mandatoryPath));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return;

        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("publicSkillId", out var sidProp))
                    continue;
                var skillId = sidProp.GetString();
                if (string.IsNullOrWhiteSpace(skillId))
                    continue;

                var workCode = item.TryGetProperty("workCode", out var wc) ? wc.GetString() ?? "original" : "original";
                var animeTitle = workTitles.GetValueOrDefault(workCode, workCode);
                var role = item.TryGetProperty("characterRole", out var cr) ? cr.GetString() ?? "Principal" : "Principal";
                var origRef = item.TryGetProperty("originalReference", out var orp) ? orp.GetString() ?? "" : "";

                var parts = origRef.Split("—", 2, StringSplitOptions.TrimEntries);
                var character = parts.Length > 0 ? parts[0] : origRef;
                var technique = parts.Length > 1 ? parts[1] : origRef;

                using var upsert = conn.CreateCommand();
                upsert.Transaction = tx;
                upsert.CommandText = """
                    INSERT INTO skill_private_refs (skill_id, work_code, anime_title, character_name, character_role, technique_name, notes)
                    VALUES ($sid, $wc, $anime, $char, $role, $tech, $notes)
                    ON CONFLICT(skill_id) DO NOTHING;
                    """;
                upsert.Parameters.AddWithValue("$sid", skillId);
                upsert.Parameters.AddWithValue("$wc", workCode);
                upsert.Parameters.AddWithValue("$anime", animeTitle);
                upsert.Parameters.AddWithValue("$char", character);
                upsert.Parameters.AddWithValue("$role", role);
                upsert.Parameters.AddWithValue("$tech", technique);
                upsert.Parameters.AddWithValue("$notes", origRef);
                upsert.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public IReadOnlyList<SkillVersionRecord> GetLatestSkillVersions()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT v.version_id, v.skill_id, v.version_number, v.status, v.approval_category,
                   v.skill_json, v.glossary_json, v.visual_signature, v.power_index, v.grade,
                   v.is_within_band, v.is_published, v.suggestion_text, v.parent_version_id,
                   v.created_by, v.created_at_utc, v.reviewed_by, v.reviewed_at_utc, v.review_notes
            FROM skill_versions v
            INNER JOIN (
                SELECT skill_id, MAX(version_number) AS max_ver
                FROM skill_versions
                GROUP BY skill_id
            ) latest ON latest.skill_id = v.skill_id AND latest.max_ver = v.version_number
            ORDER BY v.skill_id ASC;
            """;

        var list = new List<SkillVersionRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(ReadSkillVersion(reader));
        return list;
    }

    public IReadOnlyList<SkillVersionRecord> GetSkillVersionHistory(string skillId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT version_id, skill_id, version_number, status, approval_category,
                   skill_json, glossary_json, visual_signature, power_index, grade,
                   is_within_band, is_published, suggestion_text, parent_version_id,
                   created_by, created_at_utc, reviewed_by, reviewed_at_utc, review_notes
            FROM skill_versions
            WHERE skill_id = $sid
            ORDER BY version_number DESC;
            """;
        cmd.Parameters.AddWithValue("$sid", skillId);

        var list = new List<SkillVersionRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(ReadSkillVersion(reader));
        return list;
    }

    public SkillVersionRecord? GetSkillVersionById(long versionId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT version_id, skill_id, version_number, status, approval_category,
                   skill_json, glossary_json, visual_signature, power_index, grade,
                   is_within_band, is_published, suggestion_text, parent_version_id,
                   created_by, created_at_utc, reviewed_by, reviewed_at_utc, review_notes
            FROM skill_versions
            WHERE version_id = $vid;
            """;
        cmd.Parameters.AddWithValue("$vid", versionId);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadSkillVersion(reader) : null;
    }

    public SkillVersionRecord? GetPublishedSkillVersion(string skillId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT version_id, skill_id, version_number, status, approval_category,
                   skill_json, glossary_json, visual_signature, power_index, grade,
                   is_within_band, is_published, suggestion_text, parent_version_id,
                   created_by, created_at_utc, reviewed_by, reviewed_at_utc, review_notes
            FROM skill_versions
            WHERE skill_id = $sid AND is_published = 1
            ORDER BY version_number DESC
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$sid", skillId);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadSkillVersion(reader) : null;
    }

    public IReadOnlyDictionary<string, PrivateSkillReference> GetAllPrivateReferences()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT skill_id, work_code, anime_title, character_name, character_role, technique_name, notes FROM skill_private_refs;";

        var dict = new Dictionary<string, PrivateSkillReference>(StringComparer.Ordinal);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var r = new PrivateSkillReference(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6));
            dict[r.SkillId] = r;
        }
        return dict;
    }

    public void UpsertPrivateReference(PrivateSkillReference reference)
    {
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO skill_private_refs (skill_id, work_code, anime_title, character_name, character_role, technique_name, notes)
                VALUES ($sid, $wc, $anime, $char, $role, $tech, $notes)
                ON CONFLICT(skill_id) DO UPDATE SET
                    work_code = excluded.work_code,
                    anime_title = excluded.anime_title,
                    character_name = excluded.character_name,
                    character_role = excluded.character_role,
                    technique_name = excluded.technique_name,
                    notes = excluded.notes;
                """;
            cmd.Parameters.AddWithValue("$sid", reference.SkillId);
            cmd.Parameters.AddWithValue("$wc", reference.WorkCode);
            cmd.Parameters.AddWithValue("$anime", reference.AnimeTitle);
            cmd.Parameters.AddWithValue("$char", reference.CharacterName);
            cmd.Parameters.AddWithValue("$role", reference.CharacterRole);
            cmd.Parameters.AddWithValue("$tech", reference.TechniqueName);
            cmd.Parameters.AddWithValue("$notes", reference.Notes);
            cmd.ExecuteNonQuery();
        }
    }

    public IReadOnlyList<ConstellationNodeReviewRecord> GetAllNodeReviews()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT node_id, power_source_id, ring, is_bridge_node, granted_skill_id,
                   approval_category, status, reviewed_by, reviewed_at_utc
            FROM node_reviews
            ORDER BY ring ASC, node_id ASC;
            """;

        var list = new List<ConstellationNodeReviewRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ConstellationNodeReviewRecord(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                (byte)reader.GetInt32(2),
                reader.GetInt32(3) != 0,
                reader.IsDBNull(4) ? null : reader.GetString(4),
                Enum.Parse<ApprovalCategory>(reader.GetString(5)),
                Enum.Parse<ReviewStatus>(reader.GetString(6)),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8))));
        }
        return list;
    }

    public SkillVersionRecord InsertNewSkillVersion(
        SpatialSkillDefinition skill,
        Dictionary<string, string> glossaryEntries,
        ApprovalCategory category,
        double powerIndex,
        bool isWithinBand,
        ReviewStatus initialStatus,
        string createdBy,
        long? parentVersionId = null,
        string? suggestionText = null,
        string? reviewNotes = null)
    {
        var now = DateTimeOffset.UtcNow;
        var skillJson = JsonSerializer.Serialize(skill, ContentBundleCompiler.JsonOptions);
        var glossaryJson = JsonSerializer.Serialize(glossaryEntries, ContentBundleCompiler.JsonOptions);
        var visualSig = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(skill.Visual);

        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            using var maxCmd = conn.CreateCommand();
            maxCmd.Transaction = tx;
            maxCmd.CommandText = "SELECT COALESCE(MAX(version_number), 0) FROM skill_versions WHERE skill_id = $sid;";
            maxCmd.Parameters.AddWithValue("$sid", skill.Id);
            var nextVersion = Convert.ToInt32(maxCmd.ExecuteScalar()) + 1;

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO skill_versions (
                    skill_id, version_number, status, approval_category,
                    skill_json, glossary_json, visual_signature,
                    power_index, grade, is_within_band, is_published,
                    suggestion_text, parent_version_id,
                    created_by, created_at_utc, review_notes
                ) VALUES (
                    $sid, $ver, $status, $cat,
                    $sjson, $gjson, $vsig,
                    $pi, $grade, $inband, 0,
                    $sug, $parent,
                    $cby, $now, $notes
                );
                SELECT last_insert_rowid();
                """;
            ins.Parameters.AddWithValue("$sid", skill.Id);
            ins.Parameters.AddWithValue("$ver", nextVersion);
            ins.Parameters.AddWithValue("$status", initialStatus.ToString());
            ins.Parameters.AddWithValue("$cat", category.ToString());
            ins.Parameters.AddWithValue("$sjson", skillJson);
            ins.Parameters.AddWithValue("$gjson", glossaryJson);
            ins.Parameters.AddWithValue("$vsig", visualSig);
            ins.Parameters.AddWithValue("$pi", powerIndex);
            ins.Parameters.AddWithValue("$grade", skill.Grade.ToString());
            ins.Parameters.AddWithValue("$inband", isWithinBand ? 1 : 0);
            ins.Parameters.AddWithValue("$sug", (object?)suggestionText ?? DBNull.Value);
            ins.Parameters.AddWithValue("$parent", (object?)parentVersionId ?? DBNull.Value);
            ins.Parameters.AddWithValue("$cby", createdBy);
            ins.Parameters.AddWithValue("$now", now.ToString("O"));
            ins.Parameters.AddWithValue("$notes", (object?)reviewNotes ?? DBNull.Value);

            var newId = Convert.ToInt64(ins.ExecuteScalar());
            tx.Commit();

            return GetSkillVersionById(newId)!;
        }
    }

    public SkillVersionRecord UpdateSkillVersionReview(
        long versionId,
        ReviewStatus newStatus,
        string reviewedBy,
        string? reviewNotes,
        string? suggestionText = null)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE skill_versions
                SET status = $status,
                    reviewed_by = $rby,
                    reviewed_at_utc = $now,
                    review_notes = COALESCE($notes, review_notes),
                    suggestion_text = COALESCE($sug, suggestion_text)
                WHERE version_id = $vid;
                """;
            cmd.Parameters.AddWithValue("$status", newStatus.ToString());
            cmd.Parameters.AddWithValue("$rby", reviewedBy);
            cmd.Parameters.AddWithValue("$now", now.ToString("O"));
            cmd.Parameters.AddWithValue("$notes", (object?)reviewNotes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$sug", (object?)suggestionText ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$vid", versionId);
            cmd.ExecuteNonQuery();
        }

        return GetSkillVersionById(versionId)
            ?? throw new KeyNotFoundException($"Versão {versionId} não encontrada.");
    }

    public void UpdateNodeReviewStatus(string nodeId, ReviewStatus newStatus, string reviewedBy)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE node_reviews
                SET status = $status,
                    reviewed_by = $rby,
                    reviewed_at_utc = $now
                WHERE node_id = $nid;
                """;
            cmd.Parameters.AddWithValue("$status", newStatus.ToString());
            cmd.Parameters.AddWithValue("$rby", reviewedBy);
            cmd.Parameters.AddWithValue("$now", now.ToString("O"));
            cmd.Parameters.AddWithValue("$nid", nodeId);
            cmd.ExecuteNonQuery();
        }
    }

    public void MarkPublishedVersionsAndRecordRelease(
        IReadOnlyList<long> publishedSkillVersionIds,
        IReadOnlyList<string> publishedNodeIds,
        string contentHash,
        string pakFileName,
        string publishedBy,
        string summary,
        bool isRollback = false,
        int? rolledBackFromRelease = null)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            foreach (var vid in publishedSkillVersionIds)
            {
                using var getSid = conn.CreateCommand();
                getSid.Transaction = tx;
                getSid.CommandText = "SELECT skill_id FROM skill_versions WHERE version_id = $vid;";
                getSid.Parameters.AddWithValue("$vid", vid);
                var sid = getSid.ExecuteScalar()?.ToString();
                if (string.IsNullOrWhiteSpace(sid))
                    continue;

                using var clearOld = conn.CreateCommand();
                clearOld.Transaction = tx;
                clearOld.CommandText = "UPDATE skill_versions SET is_published = 0 WHERE skill_id = $sid;";
                clearOld.Parameters.AddWithValue("$sid", sid);
                clearOld.ExecuteNonQuery();

                using var markNew = conn.CreateCommand();
                markNew.Transaction = tx;
                markNew.CommandText = "UPDATE skill_versions SET is_published = 1, status = $pub WHERE version_id = $vid;";
                markNew.Parameters.AddWithValue("$pub", ReviewStatus.Published.ToString());
                markNew.Parameters.AddWithValue("$vid", vid);
                markNew.ExecuteNonQuery();
            }

            foreach (var nid in publishedNodeIds)
            {
                using var markNode = conn.CreateCommand();
                markNode.Transaction = tx;
                markNode.CommandText = "UPDATE node_reviews SET status = $pub WHERE node_id = $nid;";
                markNode.Parameters.AddWithValue("$pub", ReviewStatus.Published.ToString());
                markNode.Parameters.AddWithValue("$nid", nid);
                markNode.ExecuteNonQuery();
            }

            using var maxRel = conn.CreateCommand();
            maxRel.Transaction = tx;
            maxRel.CommandText = "SELECT COALESCE(MAX(release_number), 0) FROM studio_releases;";
            var nextRel = Convert.ToInt32(maxRel.ExecuteScalar()) + 1;

            using var insRel = conn.CreateCommand();
            insRel.Transaction = tx;
            insRel.CommandText = """
                INSERT INTO studio_releases (
                    release_number, content_hash, pak_file_name, skill_count, node_count,
                    published_by, published_at_utc, summary, is_rollback, rolled_back_from_release
                ) VALUES ($num, $hash, $pak, $sc, $nc, $pby, $now, $sum, $rb, $from);
                """;
            insRel.Parameters.AddWithValue("$num", nextRel);
            insRel.Parameters.AddWithValue("$hash", contentHash);
            insRel.Parameters.AddWithValue("$pak", pakFileName);
            insRel.Parameters.AddWithValue("$sc", publishedSkillVersionIds.Count);
            insRel.Parameters.AddWithValue("$nc", publishedNodeIds.Count);
            insRel.Parameters.AddWithValue("$pby", publishedBy);
            insRel.Parameters.AddWithValue("$now", now.ToString("O"));
            insRel.Parameters.AddWithValue("$sum", summary);
            insRel.Parameters.AddWithValue("$rb", isRollback ? 1 : 0);
            insRel.Parameters.AddWithValue("$from", (object?)rolledBackFromRelease ?? DBNull.Value);
            insRel.ExecuteNonQuery();

            tx.Commit();
        }
    }

    public IReadOnlyList<StudioReleaseRecord> GetReleases()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT release_id, release_number, content_hash, pak_file_name, skill_count, node_count,
                   published_by, published_at_utc, summary, is_rollback, rolled_back_from_release
            FROM studio_releases
            ORDER BY release_number DESC;
            """;

        var list = new List<StudioReleaseRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new StudioReleaseRecord(
                reader.GetInt64(0),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetInt32(5),
                reader.GetString(6),
                DateTimeOffset.Parse(reader.GetString(7)),
                reader.GetString(8),
                reader.GetInt32(9) != 0,
                reader.IsDBNull(10) ? null : reader.GetInt32(10)));
        }
        return list;
    }

    public static ApprovalCategory ClassifySkillCategory(
        SpatialSkillDefinition skill,
        IReadOnlySet<string> itemSkillIds,
        IReadOnlyDictionary<string, ConstellationNodeDefinition> nodesBySkill)
    {
        if (itemSkillIds.Contains(skill.Id))
            return ApprovalCategory.ItemSkill;
        if (nodesBySkill.TryGetValue(skill.Id, out var node))
        {
            if (node.IsBridgeNode)
                return ApprovalCategory.Bridge;
            if (node.Ring >= 4)
                return ApprovalCategory.Keystone;
        }
        if (skill.Grade >= PowerGrade.SemiSpecial || skill.Targeting == SpatialTargetingMode.SpatialDomain)
            return ApprovalCategory.Ultimate;
        return ApprovalCategory.ActiveSkill;
    }

    public static ApprovalCategory ClassifyNodeCategory(ConstellationNodeDefinition node)
    {
        if (node.IsBridgeNode)
            return ApprovalCategory.Bridge;
        if (!string.IsNullOrWhiteSpace(node.GrantedSkillId))
            return node.Ring >= 4 ? ApprovalCategory.Keystone : ApprovalCategory.ActiveSkill;
        return ApprovalCategory.PassiveOrModifier;
    }

    public static Dictionary<string, string> ExtractSkillGlossaryEntries(
        SpatialSkillDefinition skill,
        IReadOnlyDictionary<string, string> fullGlossary)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (fullGlossary.TryGetValue(skill.NameKey, out var n))
            dict[skill.NameKey] = n;
        if (fullGlossary.TryGetValue(skill.DescriptionKey, out var d))
            dict[skill.DescriptionKey] = d;
        if (skill.BindingVow is not null && fullGlossary.TryGetValue(skill.BindingVow.DescriptionKey, out var v))
            dict[skill.BindingVow.DescriptionKey] = v;
        return dict;
    }

    private static SkillVersionRecord ReadSkillVersion(SqliteDataReader r) => new(
        VersionId: r.GetInt64(0),
        SkillId: r.GetString(1),
        VersionNumber: r.GetInt32(2),
        Status: Enum.Parse<ReviewStatus>(r.GetString(3)),
        ApprovalCategory: Enum.Parse<ApprovalCategory>(r.GetString(4)),
        SkillJson: r.GetString(5),
        GlossaryJson: r.GetString(6),
        VisualSignature: r.GetString(7),
        PowerIndex: r.GetDouble(8),
        Grade: Enum.Parse<PowerGrade>(r.GetString(9)),
        IsWithinBand: r.GetInt32(10) != 0,
        IsPublished: r.GetInt32(11) != 0,
        SuggestionText: r.IsDBNull(12) ? null : r.GetString(12),
        ParentVersionId: r.IsDBNull(13) ? null : r.GetInt64(13),
        CreatedBy: r.GetString(14),
        CreatedAtUtc: DateTimeOffset.Parse(r.GetString(15)),
        ReviewedBy: r.IsDBNull(16) ? null : r.GetString(16),
        ReviewedAtUtc: r.IsDBNull(17) ? null : DateTimeOffset.Parse(r.GetString(17)),
        ReviewNotes: r.IsDBNull(18) ? null : r.GetString(18));

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    public AiIndividualityQueueRecord EnqueueIndividualityFromPipeline(SevenStagePipelineOutcome outcome)
    {
        if (!outcome.EnqueuedForHumanApproval || outcome.FinalDraft is null)
            throw new InvalidOperationException("Somente rascunhos aprovados nas Etapas 1..6 podem entrar na fila de aprovação humana.");

        var now = DateTimeOffset.UtcNow;
        var dossierJson = JsonSerializer.Serialize(outcome.Dossier, ContentBundleCompiler.JsonOptions);
        var draftJson = JsonSerializer.Serialize(outcome.FinalDraft, ContentBundleCompiler.JsonOptions);
        var reportsJson = JsonSerializer.Serialize(new
        {
            outcome.Technical,
            outcome.Fun,
            outcome.Fidelity,
            outcome.Simulation,
            outcome.AttemptHistory
        }, ContentBundleCompiler.JsonOptions);

        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO ai_individuality_queue (
                    individuality_id, work_code, character_name, status, attempts_used,
                    fun_score, fidelity_score, unresolved_critical_uncertainties,
                    dossier_json, draft_json, stage_reports_json, created_at_utc
                ) VALUES (
                    $ind, $work, $char, $status, $attempts,
                    $fun, $fid, $unc,
                    $dossier, $draft, $reports, $now
                );
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$ind", outcome.FinalDraft.Individuality.Id);
            cmd.Parameters.AddWithValue("$work", outcome.Dossier.WorkCode);
            cmd.Parameters.AddWithValue("$char", outcome.Dossier.CharacterName);
            cmd.Parameters.AddWithValue("$status", ReviewStatus.PendingReview.ToString());
            cmd.Parameters.AddWithValue("$attempts", outcome.AttemptsUsed);
            cmd.Parameters.AddWithValue("$fun", outcome.Fun?.FunScore ?? 0);
            cmd.Parameters.AddWithValue("$fid", outcome.Fidelity?.FidelityScore ?? 0);
            cmd.Parameters.AddWithValue("$unc", outcome.Fidelity?.UnresolvedCriticalUncertainties ?? 0);
            cmd.Parameters.AddWithValue("$dossier", dossierJson);
            cmd.Parameters.AddWithValue("$draft", draftJson);
            cmd.Parameters.AddWithValue("$reports", reportsJson);
            cmd.Parameters.AddWithValue("$now", now.ToString("O"));

            var id = Convert.ToInt64(cmd.ExecuteScalar());
            return new AiIndividualityQueueRecord(
                id, outcome.FinalDraft.Individuality.Id, outcome.Dossier.WorkCode, outcome.Dossier.CharacterName,
                ReviewStatus.PendingReview, outcome.AttemptsUsed,
                outcome.Fun?.FunScore ?? 0, outcome.Fidelity?.FidelityScore ?? 0,
                outcome.Fidelity?.UnresolvedCriticalUncertainties ?? 0,
                dossierJson, draftJson, reportsJson, now, null, null, null);
        }
    }

    public IReadOnlyList<AiIndividualityQueueRecord> ListIndividualityQueue(ReviewStatus? filterStatus = null)
    {
        var list = new List<AiIndividualityQueueRecord>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = filterStatus.HasValue
            ? "SELECT queue_id, individuality_id, work_code, character_name, status, attempts_used, fun_score, fidelity_score, unresolved_critical_uncertainties, dossier_json, draft_json, stage_reports_json, created_at_utc, reviewed_by, reviewed_at_utc, review_notes FROM ai_individuality_queue WHERE status = $st ORDER BY queue_id DESC;"
            : "SELECT queue_id, individuality_id, work_code, character_name, status, attempts_used, fun_score, fidelity_score, unresolved_critical_uncertainties, dossier_json, draft_json, stage_reports_json, created_at_utc, reviewed_by, reviewed_at_utc, review_notes FROM ai_individuality_queue ORDER BY queue_id DESC;";
        if (filterStatus.HasValue)
            cmd.Parameters.AddWithValue("$st", filterStatus.Value.ToString());

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new AiIndividualityQueueRecord(
                r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3),
                Enum.Parse<ReviewStatus>(r.GetString(4)), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7),
                r.GetInt32(8), r.GetString(9), r.GetString(10), r.GetString(11),
                DateTimeOffset.Parse(r.GetString(12)),
                r.IsDBNull(13) ? null : r.GetString(13),
                r.IsDBNull(14) ? null : DateTimeOffset.Parse(r.GetString(14)),
                r.IsDBNull(15) ? null : r.GetString(15)));
        }
        return list;
    }

    public bool ReviewIndividualityQueueItem(long queueId, ReviewStatus decision, string reviewer, string? notes)
    {
        lock (_writeLock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE ai_individuality_queue
                SET status = $st, reviewed_by = $rev, reviewed_at_utc = $now, review_notes = $notes
                WHERE queue_id = $id;
                """;
            cmd.Parameters.AddWithValue("$st", decision.ToString());
            cmd.Parameters.AddWithValue("$rev", reviewer);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$notes", (object?)notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", queueId);
            return cmd.ExecuteNonQuery() > 0;
        }
    }
}
