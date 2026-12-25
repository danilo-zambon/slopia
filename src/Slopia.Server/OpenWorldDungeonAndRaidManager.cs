using Microsoft.Data.Sqlite;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

/// <summary>
/// Controlador de Dungeons no Mundo Aberto (sem instância):
/// - Portas trancadas por chave física no inventário;
/// - Puzzles de placas/alavancas que destravam passagens diretamente no WorldGrid3D compartilhado;
/// - Bosses vivem no mesmo mapa aberto para todos os jogadores.
/// </summary>
public sealed class OpenWorldDungeonController
{
    private readonly WorldGrid3D _grid;
    private readonly Dictionary<string, DungeonKeyDoorSpec> _doors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DungeonPuzzleSpec> _puzzles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unlockedDoors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<TileCoord>> _latchedSwitches = new(StringComparer.Ordinal);
    private readonly HashSet<string> _solvedPuzzles = new(StringComparer.Ordinal);

    public OpenWorldDungeonController(WorldGrid3D grid, IEnumerable<OpenWorldDungeonDefinition> dungeons)
    {
        _grid = grid;
        foreach (var d in dungeons)
        {
            foreach (var door in d.KeyDoors)
            {
                _doors[door.DoorId] = door;
                _grid.SetTerrain(door.Position, TerrainTileKind.StoneWall);
            }
            foreach (var puzzle in d.Puzzles)
            {
                _puzzles[puzzle.PuzzleId] = puzzle;
                _latchedSwitches[puzzle.PuzzleId] = [];
                _grid.SetTerrain(puzzle.GateTile, TerrainTileKind.StoneWall);
            }
        }
    }

    public bool IsDoorUnlocked(string doorId) => _unlockedDoors.Contains(doorId);
    public bool IsPuzzleSolved(string puzzleId) => _solvedPuzzles.Contains(puzzleId);

    public (bool Opened, string Message) TryUnlockDoor(LiveActorState actor, string doorId)
    {
        if (!_doors.TryGetValue(doorId, out var door))
            return (false, $"Porta '{doorId}' não encontrada.");

        if (_unlockedDoors.Contains(doorId))
            return (true, "Porta já está aberta.");

        var hasKey = actor.CarriedItems.Any(i => i.TemplateId.Equals(door.RequiredKeyItemId, StringComparison.Ordinal) && i.Quantity > 0);
        if (!hasKey)
            return (false, $"Chave necessária ausente: '{door.RequiredKeyItemId}'.");

        _unlockedDoors.Add(doorId);
        _grid.SetTerrain(door.Position, TerrainTileKind.DungeonFloor);
        return (true, $"Porta '{doorId}' destrancada no mundo aberto!");
    }

    public IReadOnlyList<string> StepPuzzles()
    {
        var newlySolved = new List<string>();
        foreach (var (puzzleId, puzzle) in _puzzles)
        {
            if (_solvedPuzzles.Contains(puzzleId))
                continue;

            var activeCount = 0;
            foreach (var sw in puzzle.SwitchTiles)
            {
                var occupied = _grid.GetOccupyingEntityId(sw).HasValue;
                if (occupied)
                {
                    activeCount++;
                    if (!puzzle.RequireSimultaneous)
                        _latchedSwitches[puzzleId].Add(sw);
                }
            }

            var solved = puzzle.RequireSimultaneous
                ? activeCount == puzzle.SwitchTiles.Count
                : _latchedSwitches[puzzleId].Count == puzzle.SwitchTiles.Count;

            if (solved)
            {
                _solvedPuzzles.Add(puzzleId);
                _grid.SetTerrain(puzzle.GateTile, TerrainTileKind.DungeonFloor);
                newlySolved.Add(puzzleId);
            }
        }

        return newlySolved;
    }
}

public sealed class ActiveRaidInstance
{
    public required string InstanceId { get; init; }
    public required InstancedRaidDefinition Definition { get; init; }
    public required AuthoritativeWorldLoop Loop { get; init; }
    public required IReadOnlyList<string> ParticipantCharacterIds { get; init; }
    public int CurrentPhaseNumber { get; set; } = 1;
    public bool IsCompleted { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record RaidEntryResult(bool Entered, string Message, ActiveRaidInstance? Instance);
public sealed record RaidCompletionResult(bool Completed, string Message, int GoldPerPlayer, IReadOnlyList<string> RewardItemIds, DateTimeOffset LockoutUntilUtc);

public sealed record ActiveVeilInstance(
    string VeilInstanceId,
    VeilScopeKind Scope,
    string DefinitionId,
    AuthoritativeWorldLoop Loop,
    IReadOnlyList<string> ParticipantCharacterIds,
    double TimeLimitSeconds,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Gerenciador de Áreas Isoladas ("Véus"):
/// Regra inviolável — Véus valem EXCLUSIVAMENTE para Raids e Exames de Promoção de Grau.
/// </summary>
public sealed class VeilInstanceManager
{
    private readonly HotReloadContentStore _contentStore;
    private readonly Dictionary<string, ActiveVeilInstance> _activeVeils = new(StringComparer.Ordinal);

    public VeilInstanceManager(HotReloadContentStore contentStore)
    {
        _contentStore = contentStore;
    }

    public IReadOnlyCollection<ActiveVeilInstance> ActiveVeils => _activeVeils.Values;

    public (bool Created, string Message, ActiveVeilInstance? Veil) TryCreateVeil(
        VeilScopeKind scope,
        string definitionId,
        IReadOnlyList<string> participantCharacterIds,
        ulong rngSeed = 0x5E11UL)
    {
        if (scope is not (VeilScopeKind.Raid or VeilScopeKind.PromotionExam))
            return (false, "Áreas isoladas (Véus) são permitidas exclusivamente para Raids e Exames de Promoção.", null);

        if (participantCharacterIds.Count == 0)
            return (false, "Participantes obrigatórios para erguer um Véu.", null);

        var content = _contentStore.Current;
        double timeLimitSec;
        if (scope == VeilScopeKind.Raid)
        {
            if (!content.InstancedRaids.ContainsKey(definitionId))
                return (false, $"Raid '{definitionId}' não encontrada para criação do Véu.", null);
            timeLimitSec = 1800.0;
        }
        else
        {
            var exam = content.GradesAndMissions.Promotions.FirstOrDefault(p => p.ExamVeilId.Equals(definitionId, StringComparison.Ordinal));
            if (exam is null)
                return (false, $"Exame de Promoção '{definitionId}' não encontrado para criação do Véu.", null);
            timeLimitSec = exam.ExamTimeLimitSeconds;
        }

        var veilId = $"veil_{scope.ToString().ToLowerInvariant()}_{Guid.NewGuid():N}"[..24];
        var loop = new AuthoritativeWorldLoop(_contentStore, rngSeed: rngSeed);
        var instance = new ActiveVeilInstance(veilId, scope, definitionId, loop, participantCharacterIds, timeLimitSec, DateTimeOffset.UtcNow);
        _activeVeils[veilId] = instance;
        return (true, $"Véu '{veilId}' ({scope}) erguido por até {timeLimitSec:0.#}s.", instance);
    }

    public bool CloseVeil(string veilInstanceId) => _activeVeils.Remove(veilInstanceId);
}

/// <summary>
/// Gerenciador de Raids Instanciadas por Portal:
/// - Valida requisitos de nível, grupo (Party), chave opcional e trava de tempo (lockout) persistida em SQLite;
/// - Isola cada Raid em seu próprio AuthoritativeWorldLoop 20 Hz;
/// - Controla progressão de fases e entrega recompensas com lockout persistido.
/// </summary>
public sealed class InstancedRaidManager
{
    private readonly HotReloadContentStore _contentStore;
    private readonly string _connectionString;
    private readonly Dictionary<string, ActiveRaidInstance> _instances = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public InstancedRaidManager(HotReloadContentStore contentStore, string lockoutDbPath)
    {
        _contentStore = contentStore;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(lockoutDbPath))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(lockoutDbPath),
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
        InitializeLockoutTable();
    }

    private void InitializeLockoutTable()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS raid_lockouts (
                character_id TEXT NOT NULL,
                raid_id TEXT NOT NULL,
                lockout_until_utc TEXT NOT NULL,
                PRIMARY KEY (character_id, raid_id)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public DateTimeOffset? GetCharacterLockoutUntil(string characterId, string raidId)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT lockout_until_utc FROM raid_lockouts WHERE character_id = $cid AND raid_id = $rid;";
        cmd.Parameters.AddWithValue("$cid", characterId);
        cmd.Parameters.AddWithValue("$rid", raidId);
        var val = cmd.ExecuteScalar()?.ToString();
        return string.IsNullOrWhiteSpace(val) ? null : DateTimeOffset.Parse(val);
    }

    public RaidEntryResult TryEnterRaidPortal(
        string raidId,
        IReadOnlyList<LiveActorState> partyMembers,
        DateTimeOffset? nowUtc = null)
    {
        var now = nowUtc ?? DateTimeOffset.UtcNow;
        var content = _contentStore.Current;
        if (!content.InstancedRaids.TryGetValue(raidId, out var def))
            return new RaidEntryResult(false, $"Raid '{raidId}' não encontrada.", null);

        if (partyMembers.Count < def.MinPartySize || partyMembers.Count > def.MaxPartySize)
            return new RaidEntryResult(false, $"Grupo inválido: exige de {def.MinPartySize} a {def.MaxPartySize} jogadores.", null);

        foreach (var member in partyMembers)
        {
            if (member.Level < def.RequiredLevel)
                return new RaidEntryResult(false, $"Jogador '{member.Name}' precisa de nível {def.RequiredLevel}+.", null);

            if (!string.IsNullOrWhiteSpace(def.RequiredKeyItemId) &&
                !member.CarriedItems.Any(i => i.TemplateId.Equals(def.RequiredKeyItemId, StringComparison.Ordinal) && i.Quantity > 0))
            {
                return new RaidEntryResult(false, $"Jogador '{member.Name}' não possui o item-chave '{def.RequiredKeyItemId}'.", null);
            }

            var lockUntil = GetCharacterLockoutUntil(member.CharacterId, raidId);
            if (lockUntil.HasValue && lockUntil.Value > now)
                return new RaidEntryResult(false, $"Jogador '{member.Name}' está em trava de tempo (lockout) até {lockUntil.Value:O}.", null);
        }

        var arenaGrid = new WorldGrid3D();
        for (var y = -10; y <= 10; y++)
        {
            for (var x = -10; x <= 10; x++)
            {
                var wall = Math.Abs(x) == 10 || Math.Abs(y) == 10;
                arenaGrid.SetTerrain(new TileCoord(x, y, 0), wall ? TerrainTileKind.StoneWall : TerrainTileKind.DungeonFloor);
            }
        }

        var instanceLoop = new AuthoritativeWorldLoop(_contentStore, arenaGrid, rngSeed: (ulong)HashCode.Combine(raidId, partyMembers.Count, now.ToUnixTimeSeconds()));
        for (var i = 0; i < partyMembers.Count; i++)
        {
            var m = partyMembers[i];
            var clone = new LiveActorState
            {
                EntityId = 100UL + (ulong)i,
                CharacterId = m.CharacterId,
                Name = m.Name,
                Level = m.Level,
                Hp = m.MaxHp,
                MaxHp = m.MaxHp,
                PrimaryResource = m.MaxPrimaryResource,
                MaxPrimaryResource = m.MaxPrimaryResource,
                BaseAttackPower = m.BaseAttackPower,
                BaseDefense = m.BaseDefense
            };
            instanceLoop.TrySpawnActor(clone, new TileCoord(-2 + i, 5, 0));
        }

        // Spawna Fase 1 da Raid
        var phase1 = def.Phases.OrderBy(p => p.PhaseNumber).First();
        instanceLoop.SpawnMonsterFromTemplate(phase1.BossTemplateId, new TileCoord(0, -4, 0));
        for (var a = 0; a < phase1.AddCount && phase1.AddMonsterTemplateIds.Count > 0; a++)
        {
            var addTmpl = phase1.AddMonsterTemplateIds[a % phase1.AddMonsterTemplateIds.Count];
            instanceLoop.SpawnMonsterFromTemplate(addTmpl, new TileCoord(-3 + (a * 3), -2, 0));
        }

        var instance = new ActiveRaidInstance
        {
            InstanceId = $"raid_{raidId}_{Guid.NewGuid():N}",
            Definition = def,
            Loop = instanceLoop,
            ParticipantCharacterIds = partyMembers.Select(m => m.CharacterId).ToList(),
            CurrentPhaseNumber = phase1.PhaseNumber,
            CreatedAtUtc = now
        };

        lock (_gate)
            _instances[instance.InstanceId] = instance;

        return new RaidEntryResult(true, $"Instância '{instance.InstanceId}' iniciada na Fase {phase1.PhaseNumber}.", instance);
    }

    public bool TryAdvancePhase(string instanceId, double bossHpRatio)
    {
        lock (_gate)
        {
            if (!_instances.TryGetValue(instanceId, out var inst) || inst.IsCompleted)
                return false;

            var nextPhase = inst.Definition.Phases
                .Where(p => p.PhaseNumber > inst.CurrentPhaseNumber && bossHpRatio <= p.TriggerHpPercent)
                .OrderBy(p => p.PhaseNumber)
                .FirstOrDefault();

            if (nextPhase is null)
                return false;

            inst.CurrentPhaseNumber = nextPhase.PhaseNumber;
            for (var a = 0; a < nextPhase.AddCount && nextPhase.AddMonsterTemplateIds.Count > 0; a++)
            {
                var addTmpl = nextPhase.AddMonsterTemplateIds[a % nextPhase.AddMonsterTemplateIds.Count];
                inst.Loop.SpawnMonsterFromTemplate(addTmpl, new TileCoord(-4 + (a * 4), -3, 0));
            }
            return true;
        }
    }

    public RaidCompletionResult CompleteRaidAndApplyLockout(string instanceId, DateTimeOffset? nowUtc = null)
    {
        var now = nowUtc ?? DateTimeOffset.UtcNow;
        ActiveRaidInstance inst;
        lock (_gate)
        {
            if (!_instances.TryGetValue(instanceId, out var found))
                return new RaidCompletionResult(false, "Instância de Raid não encontrada.", 0, [], now);
            if (found.IsCompleted)
                return new RaidCompletionResult(false, "Raid já concluída.", 0, [], now);
            found.IsCompleted = true;
            inst = found;
        }

        var lockoutUntil = now.AddMinutes(Math.Max(5, inst.Definition.LockoutMinutes));
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();
        foreach (var cid in inst.ParticipantCharacterIds)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO raid_lockouts (character_id, raid_id, lockout_until_utc)
                VALUES ($cid, $rid, $until)
                ON CONFLICT(character_id, raid_id) DO UPDATE SET lockout_until_utc = excluded.lockout_until_utc;
                """;
            cmd.Parameters.AddWithValue("$cid", cid);
            cmd.Parameters.AddWithValue("$rid", inst.Definition.Id);
            cmd.Parameters.AddWithValue("$until", lockoutUntil.ToString("O"));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();

        return new RaidCompletionResult(
            Completed: true,
            Message: $"Raid '{inst.Definition.Id}' concluída! Lockout aplicado até {lockoutUntil:O}.",
            GoldPerPlayer: inst.Definition.RewardGold,
            RewardItemIds: inst.Definition.RewardItemTemplateIds,
            LockoutUntilUtc: lockoutUntil);
    }
}
