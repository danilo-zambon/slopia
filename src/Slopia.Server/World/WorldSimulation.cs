using System.Collections.Concurrent;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.Sprites;
using Slopia.Core.World.ClassWorldMechanics;
using Slopia.Server.AI;
using Slopia.Server.Persistence;

namespace Slopia.Server.World;

public sealed class ConnectedPlayer
{
    public required PlayerRecord Record { get; init; }
    public DerivedStats Derived { get; set; } = StatsCalculator.CalculateDerived(1, PrimaryStats.CreateDefaultLevel1());
    public PrimaryStats TotalStats { get; set; } = PrimaryStats.CreateDefaultLevel1();
    public List<SkillTreeNode> CustomTreeNodes { get; } = [];
    public List<SkillTreeNode>? CachedUnifiedTreeNodes { get; set; }
    public Dictionary<WorldSkillModKind, double>? CachedTreeWorldMods { get; set; }
    public string? InBattleId { get; set; }
    public string? PartyId { get; set; }
    public string? InstanceId { get; set; }
    public GridPos ReturnOverworldPos { get; set; }
    public long CombatLockUntilTick { get; set; }
    public long PostBattleSafeUntilTick { get; set; }
    public bool IsDisconnected { get; set; }
    public ZoneType LastZoneType { get; set; } = ZoneType.SafeTown;
    public BiomeType LastBiome { get; set; } = BiomeType.Town;
    public string LastHuntId { get; set; } = string.Empty;
    public long LastMoveTick { get; set; }
    public long NextMoveAllowedTick { get; set; }
    public bool MovedThisTick { get; set; }
    public bool IsDirty { get; set; } = true;
    public DeathStateDto? PendingDeath { get; set; }

    // v6.0: Estado de Gameplay Fora de Combate (IWorldClassMechanic + Ações [F]/[G])
    public int LastFacingDx { get; set; }
    public int LastFacingDy { get; set; } = 1;
    public long StealthUntilTick { get; set; }
    public long SpeedBuffUntilTick { get; set; }
    public long FieldSlot0CooldownUntilTick { get; set; }
    public long FieldSlot1CooldownUntilTick { get; set; }
    public int PendingPreBattleShield { get; set; }
    public int PendingPreBattleAtbBonus { get; set; }
    public long TemporaryRadarUntilTick { get; set; }
    public WorldRadarFlags TemporaryRadarFlags { get; set; }
    public int TemporaryRadarRadius { get; set; }

    // Cache/Delta de Viewport por jogador (economiza ~90% de banda quando parado no mesmo tile/andar sem mutação de mapa!)
    public int LastSentViewportOriginX { get; set; } = int.MinValue;
    public int LastSentViewportOriginY { get; set; } = int.MinValue;
    public int LastSentViewportZ { get; set; } = int.MinValue;
    public long LastSentViewportRevision { get; set; } = -1;
    public string? LastSentViewportInstanceId { get; set; }

    // Cache O(1) de Fog of War (setores 16x16 explorados por andar Z) e última morte
    public bool ExploredSectorsLoaded { get; set; }
    public Dictionary<(int X, int Y, int Z), ExploredSectorDto> ExploredSectorsCache { get; } = [];
    public int? LastDeathX { get; set; }
    public int? LastDeathY { get; set; }
    public int? LastDeathZ { get; set; }

    public PlayerSummaryDto ToSummary(ClassCatalog classes, int combatLockSeconds = 0) => new(
        Record.Id,
        Record.Name,
        Record.X,
        Record.Y,
        Record.Level,
        Record.Hp,
        Derived.MaxHp,
        Record.Mp,
        Derived.MaxMp,
        InBattleId,
        Record.Hp > 0 && PendingDeath is null,
        classes.GetRequired(Record.BirthClassId).Name,
        classes.GetRequired(Record.SpecializedClassId).Name,
        Record.Gold,
        combatLockSeconds,
        PartyId,
        IsDisconnected,
        Record.Z,
        PaperdollPalettes.BuildSignature(Record.SpecializedClassId, Record.Appearance, Record.Equipment.Equipped),
        Record.GuildTag);
}

public sealed class WorldMonster
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public char Glyph { get; init; }
    public string ColorHex { get; init; } = "#FF5555";
    public int Level { get; init; }
    public required PrimaryStats Stats { get; init; }
    public required DerivedStats Derived { get; init; }
    public List<SkillDefinition> Skills { get; init; } = [];
    public int Hp { get; set; }
    public int Mp { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public int HomeX { get; set; }
    public int HomeY { get; set; }
    public bool IsAggressive { get; init; } = true;
    public int AggroRadius { get; init; } = 5;
    public long AggroCooldownUntilTick { get; set; }
    public GridPos? GuardedChestPos { get; init; }
    public string? InBattleId { get; set; }
    public string? InstanceId { get; set; }
    public bool IsDungeonBoss { get; init; }
    public bool IsRaidBoss { get; init; }
    public string? RaidId { get; init; }
    public string? WorldBossKey { get; init; }
    public string? EnemyVillageId { get; init; }
    public bool IsVillageChieftain { get; init; }
    public List<BossPhaseScript> BossPhaseScripts { get; init; } = [];
    public string? WorldEventId { get; init; }
    public WorldEventType EventType { get; init; } = WorldEventType.None;
    public bool GuaranteedRarePlusDrop { get; init; }
    public int TileFootprint { get; init; } = 1;
    public int TileFootprintW { get; init; }
    public int TileFootprintH { get; init; }
    public int EffectiveFootprintW => Math.Clamp(TileFootprintW > 0 ? TileFootprintW : TileFootprint, 1, 3);
    public int EffectiveFootprintH => Math.Clamp(TileFootprintH > 0 ? TileFootprintH : TileFootprint, 1, 3);
    public GameSpriteBlueprint? Sprite { get; set; }

    public MonsterSummaryDto ToSummary() => new(
        Id,
        Name,
        Glyph,
        ColorHex,
        X,
        Y,
        Level,
        Hp,
        Derived.MaxHp,
        InBattleId,
        IsAggressive,
        GuardedChestPos.HasValue,
        Z,
        Math.Max(EffectiveFootprintW, EffectiveFootprintH),
        Sprite,
        EffectiveFootprintW,
        EffectiveFootprintH);
}

public readonly record struct OutboundMessage(string PlayerId, ServerMessage Message);

/// <summary>
/// Simulação autoritativa do mundo (20 ticks/s) — Fases 1–4:
/// Núcleo RPG FF7 + BTA + IA Local Assíncrona + Mundo Vivo (NPCs, Economia, World Director, Social & PvP Tibia).
/// </summary>
public sealed partial class WorldSimulation
{
    private const int TargetMonsterCount = 140;
    private const int MonsterRespawnIntervalTicks = 60;  // 3s
    private const int DynamicChunkSpawnIntervalTicks = 20; // 1s (spawn dinâmico no mundo infinito!)
    private const int MonsterAiIntervalTicks = 16;       // 0.8s (perseguição/patrulha fluida)
    private const int TownRegenIntervalTicks = 40;
    private const int EconomyRestockIntervalTicks = 600; // 30s
    private const int CorpseCleanupIntervalTicks = 40;   // 2s
    private const int SnapshotBroadcastIntervalTicks = 2; // 10 Hz

    private readonly WorldDatabase _database;
    private readonly ClassCatalog _classes;
    private readonly AiJobDispatcher? _aiDispatcher;
    private readonly PvpBalanceConfig _pvpConfig;
    private readonly int _worldEventIntervalTicks;
    private readonly Random _rng;
    private readonly ConcurrentQueue<(string PlayerId, ClientMessage Message)> _incomingCommands = new();
    private readonly Dictionary<string, ConnectedPlayer> _players = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorldMonster> _monsters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BattleState> _battles = new(StringComparer.Ordinal);
    private readonly object _simLock = new();

    private int _monsterSeq;
    private int _battleSeq;

    public ProceduralMapGenerator Map { get; }
    public ClassCatalog Classes => _classes;
    public long CurrentTick { get; private set; }

    public WorldSimulation(
        WorldDatabase database,
        ClassCatalog classes,
        AiJobDispatcher? aiDispatcher = null,
        int mapSeed = 1337,
        int? rngSeed = null,
        PvpBalanceConfig? pvpConfig = null,
        int worldEventIntervalTicks = 18000, // ~15 minutos (eventos esporádicos!)
        int enemyVillageExpansionIntervalTicks = 4800) // ~4 minutos entre estágios de expansão de aldeias inimigas
    {
        _database = database;
        _classes = classes;
        _aiDispatcher = aiDispatcher;
        _pvpConfig = pvpConfig ?? PvpBalanceConfig.LoadDefault();
        _worldEventIntervalTicks = worldEventIntervalTicks;
        _enemyVillageExpansionIntervalTicks = enemyVillageExpansionIntervalTicks;
        Map = new ProceduralMapGenerator(mapSeed);
        _rng = rngSeed.HasValue ? new Random(rngSeed.Value) : new Random();
        _nextWorldEventTick = ComputeSporadicNextEventDelay(worldEventIntervalTicks);

        InitializeNpcsAndEconomyLocked();
        InitializeWorldAndNpcSpritesLocked();
        foreach (var corpse in _database.LoadActiveCorpses(DateTimeOffset.UtcNow))
        {
            _corpses[corpse.CorpseId] = corpse;
        }
        InitializeOpenWorldStructuresLocked();
        SpawnInitialMonsters();
    }

    public int OnlinePlayerCount
    {
        get { lock (_simLock) return _players.Count; }
    }

    public int ActiveBattleCount
    {
        get { lock (_simLock) return _battles.Count; }
    }

    public int NpcCount
    {
        get { lock (_simLock) return _npcs.Count; }
    }

    public int ActiveCorpseCount
    {
        get { lock (_simLock) return _corpses.Count; }
    }

    public int ActivePartyCount
    {
        get { lock (_simLock) return _parties.Count; }
    }

    public (ConnectedPlayer Player, List<OutboundMessage> InitialMessages) ConnectPlayer(
        string rawName,
        string? specializedClassId = null,
        CharacterAppearanceDto? appearance = null)
    {
        var (player, outbox, error, _) = ConnectPlayerCore(rawName, password: null, specializedClassId, requirePassword: false, appearance);
        if (player is null)
            throw new InvalidOperationException(error ?? "Falha ao conectar jogador.");
        return (player, outbox);
    }

    /// <summary>
    /// Autentica login unico (usuario + senha) e conecta ou transfere a sessao do personagem de qualquer cliente.
    /// </summary>
    public (ConnectedPlayer? Player, List<OutboundMessage> InitialMessages, string? Error, bool ReplacedExistingSession) TryAuthenticateAndConnectPlayer(
        string rawName,
        string? password,
        string? specializedClassId = null,
        CharacterAppearanceDto? appearance = null) =>
        ConnectPlayerCore(rawName, password, specializedClassId, requirePassword: true, appearance);

    private (ConnectedPlayer? Player, List<OutboundMessage> InitialMessages, string? Error, bool ReplacedExistingSession) ConnectPlayerCore(
        string rawName,
        string? password,
        string? specializedClassId,
        bool requirePassword,
        CharacterAppearanceDto? appearance = null)
    {
        var safeName = SanitizeName(rawName);
        var outbox = new List<OutboundMessage>();

        lock (_simLock)
        {
            // Autentica ou cria o personagem unico vinculado ao login (usuario + senha)
            var (authRecord, authError, isNewCharacter) = _database.AuthenticateOrCreatePlayer(
                safeName,
                password,
                Map.TownSpawn,
                _classes,
                specializedClassId,
                _rng,
                requirePassword,
                appearance);

            if (authRecord is null)
            {
                return (null, outbox, authError ?? "Credenciais invalidas.", false);
            }

            // Verifica se este personagem unico ja esta vivo no mundo (em outro cliente ou sob Combat Lock)
            var existingLive = _players.Values.FirstOrDefault(p =>
                p.Record.Id.Equals(authRecord.Id, StringComparison.Ordinal) ||
                p.Record.Name.Equals(authRecord.Name, StringComparison.OrdinalIgnoreCase));

            ConnectedPlayer player;
            PlayerRecord record;
            var replacedExisting = false;

            if (existingLive is not null)
            {
                if (!requirePassword && !existingLive.IsDisconnected)
                {
                    // Modo legado sem senha (testes locais): evita colisao de nome automatico
                    safeName = $"{safeName}_{_rng.Next(10, 99)}";
                    var (fallbackRec, fbErr, _) = _database.AuthenticateOrCreatePlayer(
                        safeName, null, Map.TownSpawn, _classes, specializedClassId, _rng, requirePassword: false);
                    if (fallbackRec is null)
                        return (null, outbox, fbErr ?? "Falha ao criar personagem.", false);

                    record = fallbackRec;
                    player = CreateConnectedPlayerLocked(record);
                }
                else
                {
                    // Conta autenticada: reconecta/transfere a sessao ativa do mesmo personagem de qualquer cliente!
                    replacedExisting = !existingLive.IsDisconnected;
                    existingLive.IsDisconnected = false;
                    player = existingLive;
                    record = existingLive.Record;
                }
            }
            else
            {
                record = authRecord;
                player = CreateConnectedPlayerLocked(record);
            }

            EnsurePlayerSpritesAuditedLocked(player);

            var birthName = _classes.GetRequired(record.BirthClassId).Name;
            var specName = _classes.GetRequired(record.SpecializedClassId).Name;
            var synergyLabel = $"{birthName} (Nascenca) + {specName} (Especializada)";
            var accountHint = isNewCharacter
                ? "Nova conta criada! Seu personagem e unico e acessivel de qualquer cliente com seu usuario e senha."
                : (replacedExisting ? "Sessao transferida com sucesso para este cliente!" : "Bem-vindo de volta!");

            outbox.Add(new OutboundMessage(
                record.Id,
                new WelcomeMessage(
                    record.Id,
                    record.Name,
                    Map.ZoneName,
                    Map.Width,
                    Map.Height,
                    Map.ToTileRows(),
                    StatsCalculator.BaseTickRateHz)));

            outbox.Add(new OutboundMessage(
                record.Id,
                new LogMessage("system", $"{accountHint} {record.Name} | Classes: {synergyLabel}. [E] Interagir, [I] Itens, [C] Ficha, [K] Skills, [P] Social, [M] Waystones, [H] Chat, [F9] Som.")));

            var raidProgress = _database.LoadPlayerRaidProgress(record.Id);
            outbox.Add(new OutboundMessage(record.Id, new InstanceStateMessage(null, Map.Width, Map.Height, null, raidProgress)));
            outbox.Add(new OutboundMessage(record.Id, new WaystonesStateMessage(BuildDiscoveredWaystoneDtosLocked(player), NearWaystone: IsNearAnyWaystoneLocked(player), OpenOverlay: false)));

            if (_activeWorldEvent is not null)
            {
                var evSum = _activeWorldEvent.ToSummary(CurrentTick);
                outbox.Add(new OutboundMessage(record.Id, new WorldEventBannerMessage(evSum, $"[EVENTO ATIVO] {evSum.Title}")));
            }

            BroadcastLogLocked(outbox, "system", $"{record.Name} ({specName}) entrou em {Map.ZoneName}.", excludePlayerId: record.Id);
            outbox.Add(new OutboundMessage(record.Id, BuildCharacterSheetLocked(player)));
            SyncPlayerGuildMembershipLocked(player);
            outbox.Add(new OutboundMessage(record.Id, BuildWorldSnapshotLocked(player)));
            RevealExploredSectorsAroundPlayerLocked(player);
            outbox.Add(new OutboundMessage(record.Id, BuildWorldMapStateLocked(player, player.Record.Z)));

            // v6.0: Para personagem recém-criado, dispara tela "Despertando sua Individualidade..." e enfileira
            // o pipeline assíncrono em 4 etapas (Gerador -> Crítico) sem jamais travar o tick loop de 20 Hz!
            if (isNewCharacter && record.Individuality is not null)
            {
                if (_aiDispatcher is not null)
                {
                    outbox.Add(new OutboundMessage(record.Id, new AwakeningProgressMessage("Despertar", 10, "Despertando sua Individualidade...", Completed: false)));
                    _aiDispatcher.TryEnqueue(
                        new GenerateFullCreationAwakeningJob(
                            record.Id,
                            record.BirthClassId,
                            record.SpecializedClassId,
                            record.Individuality,
                            GetPlayerClassTreeNodes(player)),
                        $"awaken_create:{record.Id}");
                }
                else
                {
                    outbox.Add(new OutboundMessage(record.Id, new AwakeningProgressMessage("Despertar Concluído", 100, $"Individualidade [{record.Individuality.Name}] desperta!", Completed: true)));
                }
            }
            if (player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var ongoing))
            {
                outbox.Add(new OutboundMessage(record.Id, new BattleStateMessage(ongoing.ToSnapshot())));
            }

            return (player, outbox, null, replacedExisting);
        }
    }

    private ConnectedPlayer CreateConnectedPlayerLocked(PlayerRecord record)
    {
        if (!record.DiscoveredWaystoneIds.Contains("ws_vila_slopia", StringComparer.OrdinalIgnoreCase))
            record.DiscoveredWaystoneIds.Insert(0, "ws_vila_slopia");

        if (!Map.IsWalkable(record.X, record.Y, record.Z))
        {
            record.X = Map.TownSpawn.X;
            record.Y = Map.TownSpawn.Y;
            record.Z = 0;
        }

        var player = new ConnectedPlayer
        {
            Record = record,
            LastZoneType = Map.GetZoneType(record.X, record.Y, record.Z),
            LastBiome = Map.GetBiome(record.X, record.Y, record.Z)
        };
        player.CustomTreeNodes.AddRange(_database.LoadPlayerCustomTreeNodes(record.Id));

        RecalculatePlayerStats(player, clampVitals: true);
        if (player.Record.Hp <= 0)
            player.Record.Hp = player.Derived.MaxHp;

        _players[record.Id] = player;
        EnsureUpcomingSkillTreeTiersQueuedLocked(player);
        return player;
    }

    public List<OutboundMessage> DisconnectPlayer(string playerId)
    {
        var outbox = new List<OutboundMessage>();
        lock (_simLock)
        {
            if (!_players.TryGetValue(playerId, out var player))
                return outbox;

            // Sempre cancela trocas abertas em caso de desconexão
            CancelActiveTradeForPlayerLocked(playerId, outbox, $"{player.Record.Name} desconectou-se; troca cancelada.");

            // Anti-Logout Abuse (Combat Lock estilo Tibia): permanece vulnerável no mundo até o timer encerrar!
            var inOpenPvpBattle = player.InBattleId is not null &&
                                  _battles.TryGetValue(player.InBattleId, out var curBattle) &&
                                  curBattle.PvpMode == PvpMode.OpenWorldPvp;
            if (inOpenPvpBattle || player.CombatLockUntilTick > CurrentTick)
            {
                player.IsDisconnected = true;
                var rem = GetRemainingCombatLockSecondsLocked(player);
                BroadcastLogLocked(outbox, "pvp", $"[Combat Lock] {player.Record.Name} desconectou-se em PvP e permanecerá vulnerável no mundo por {Math.Max(1, rem)}s!");
                _database.SavePlayer(player.Record);
                return outbox;
            }

            _players.Remove(playerId);
            RemovePlayerFromPartyLocked(player, outbox, reason: "desconectou-se");

            if (player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var battle))
            {
                var combatant = battle.Combatants.FirstOrDefault(c => c.Id == playerId);
                if (combatant is not null)
                {
                    combatant.Hp = 0;
                    battle.AddLog($"{player.Record.Name} desconectou-se da batalha.");
                }
            }

            if (player.InstanceId is not null)
            {
                var ret = Map.IsWalkable(player.ReturnOverworldPos.X, player.ReturnOverworldPos.Y)
                    ? player.ReturnOverworldPos
                    : Map.TownSpawn;
                player.Record.X = ret.X;
                player.Record.Y = ret.Y;
                player.InstanceId = null;
            }

            _database.SavePlayer(player.Record);
            BroadcastLogLocked(outbox, "system", $"{player.Record.Name} saiu do servidor.");
        }

        return outbox;
    }

    public void EnqueueCommand(string playerId, ClientMessage message)
    {
        _incomingCommands.Enqueue((playerId, message));
    }

    public List<OutboundMessage> StepTick()
    {
        var outbox = new List<OutboundMessage>();

        lock (_simLock)
        {
            CurrentTick++;

            while (_incomingCommands.TryDequeue(out var item))
            {
                ProcessClientCommandLocked(item.PlayerId, item.Message, outbox);
            }

            // Integra resultados prontos da fila assíncrona de IA (zero bloqueio no tick loop!)
            if (_aiDispatcher is not null)
            {
                foreach (var completed in _aiDispatcher.DrainCompleted())
                {
                    ApplyAiCompletedEventLocked(completed, outbox);
                }
            }

            if (CurrentTick % TownRegenIntervalTicks == 0)
            {
                foreach (var player in _players.Values)
                {
                    if (player.InBattleId is null && Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.SafeTown)
                    {
                        if (player.Record.Hp < player.Derived.MaxHp || player.Record.Mp < player.Derived.MaxMp)
                        {
                            player.Record.Hp = Math.Min(player.Derived.MaxHp, player.Record.Hp + 10);
                            player.Record.Mp = Math.Min(player.Derived.MaxMp, player.Record.Mp + 6);
                            player.IsDirty = true;
                        }
                    }
                }
            }

            if (CurrentTick % MonsterAiIntervalTicks == 0)
            {
                StepMonstersAiLocked(outbox);
            }

            if (CurrentTick % 10 == 0)
            {
                StepNpcWanderingLocked();
            }

            if (CurrentTick % DynamicChunkSpawnIntervalTicks == 0)
            {
                EnsureDynamicMonstersNearPlayersLocked();
            }

            if (CurrentTick % MonsterRespawnIntervalTicks == 0 && _monsters.Values.Count(m => m.InstanceId is null) < TargetMonsterCount)
            {
                SpawnMonsterLocked();
            }

            if (CurrentTick % InstanceCleanupIntervalTicks == 0)
            {
                CleanupInactiveInstancesLocked();
            }

            if (CurrentTick % EconomyRestockIntervalTicks == 0)
            {
                RestockEconomyGraduallyLocked();
            }

            if (CurrentTick % CorpseCleanupIntervalTicks == 0)
            {
                CleanupExpiredCorpsesLocked();
            }

            StepWorldDirectorLocked(outbox);
            StepEnemyVillagesAndRespawnsLocked(outbox);
            AdvanceBattlesLocked(outbox);
            ProcessDisconnectedCombatLockedPlayersLocked(outbox);

            var isBroadcastTick = CurrentTick % SnapshotBroadcastIntervalTicks == 0;
            foreach (var player in _players.Values)
            {
                if (player.IsDisconnected) continue;

                var shouldSend = isBroadcastTick || player.MovedThisTick;
                player.MovedThisTick = false;
                if (!shouldSend) continue;

                outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldSnapshotLocked(player)));

                if (isBroadcastTick && player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var battle))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
                }
            }
        }

        return outbox;
    }

    private void ProcessClientCommandLocked(string playerId, ClientMessage message, List<OutboundMessage> outbox)
    {
        if (!_players.TryGetValue(playerId, out var player))
            return;

        switch (message)
        {
            case MoveIntent move:
                HandleMoveLocked(player, move.Dx, move.Dy, outbox);
                break;

            case InteractIntent:
                HandleInteractLocked(player, outbox);
                break;

            case JoinBattleIntent join:
                HandleJoinBattleLocked(player, join.BattleId, outbox);
                break;

            case BattleActionIntent action:
                HandleBattleActionLocked(player, action, outbox);
                break;

            case ChatSendIntent chat:
                HandleChatLocked(player, chat, outbox);
                break;

            case AllocateStatIntent alloc:
                HandleAllocateStatLocked(player, alloc.Stat, outbox);
                break;

            case UnlockSkillNodeIntent unlock:
                HandleUnlockSkillNodeLocked(player, unlock.NodeId, outbox);
                break;

            case ToggleEquipSkillIntent toggleSkill:
                HandleToggleEquipSkillLocked(player, toggleSkill.SkillId, outbox);
                break;

            case EquipItemIntent equip:
                HandleEquipItemLocked(player, equip.ItemId, equip.TargetSlot, outbox);
                break;

            case UnequipSlotIntent unequip:
                HandleUnequipSlotLocked(player, unequip.Slot, outbox);
                break;

            case IdentifyItemIntent identify:
                HandleIdentifyItemLocked(player, identify.ItemId, outbox);
                break;

            case PartyIntent party:
                HandlePartyLocked(player, party, outbox);
                break;

            case TradeIntent trade:
                HandleTradeLocked(player, trade, outbox);
                break;

            case DuelRequestIntent duel:
                HandleDuelRequestLocked(player, duel, outbox);
                break;

            case PvpAttackIntent pvp:
                HandlePvpAttackLocked(player, pvp.TargetPlayerId, outbox);
                break;

            case LootCorpseIntent loot:
                HandleLootCorpseLocked(player, loot.CorpseId, outbox);
                break;

            case NpcChatIntent npcChat:
                HandleNpcChatLocked(player, npcChat, outbox);
                break;

            case ShopTransactionIntent shop:
                HandleShopTransactionLocked(player, shop, outbox);
                break;

            case UseItemIntent useItem:
                HandleUseItemLocked(player, useItem.ItemId, outbox);
                break;

            case EnterDungeonIntent enterDungeon:
                HandleEnterDungeonLocked(player, enterDungeon, outbox);
                break;

            case LeaveInstanceIntent:
                HandleLeaveInstanceLocked(player, outbox);
                break;

            case EnterRaidIntent enterRaid:
                HandleEnterRaidLocked(player, enterRaid, outbox);
                break;

            case DeleteCharacterIntent deleteChar:
                HandleDeleteCharacterLocked(player, deleteChar.ConfirmationText, outbox);
                break;

            case TeleportWaystoneIntent tpWs:
                HandleTeleportWaystoneLocked(player, tpWs.WaystoneId, outbox);
                break;

            case RespawnIntent respawn:
                HandleRespawnLocked(player, respawn.WaystoneId, outbox);
                break;

            case UseClassFieldSkillIntent fieldIntent:
                HandleUseClassFieldSkillLocked(player, fieldIntent, outbox);
                break;

            case ToggleBindingVowIntent vowIntent:
                HandleToggleBindingVowLocked(player, vowIntent, outbox);
                break;

            case RespecSkillTreeIntent respecIntent:
                HandleRespecSkillTreeLocked(player, respecIntent.NpcId, outbox);
                break;

            case InspectGrimoireIntent grimoireIntent:
                HandleInspectGrimoireLocked(player, grimoireIntent.TargetPlayerId, outbox);
                break;

            case RequestWorldMapIntent mapIntent:
                HandleRequestWorldMapLocked(player, mapIntent.FloorZ, outbox);
                break;

            case DepotActionIntent depotIntent:
                HandleDepotActionLocked(player, depotIntent, outbox);
                break;

            case ForgeActionIntent forgeIntent:
                HandleForgeActionLocked(player, forgeIntent, outbox);
                break;

            case RequestJournalAndBountiesIntent journalIntent:
                HandleRequestJournalAndBountiesLocked(player, journalIntent, outbox);
                break;

            case RequestBestiaryIntent:
                HandleRequestBestiaryLocked(player, outbox);
                break;

            case GuildIntent guildIntent:
                HandleGuildIntentLocked(player, guildIntent, outbox);
                break;

            case RequestRankingIntent:
                HandleRequestRankingLocked(player, outbox);
                break;
        }
    }

    private void HandleDeleteCharacterLocked(ConnectedPlayer player, string confirmationText, List<OutboundMessage> outbox)
    {
        if (!string.Equals(confirmationText?.Trim(), "excluir", StringComparison.OrdinalIgnoreCase))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Para confirmar a exclusão permanente, digite exatamente 'excluir'.")));
            return;
        }

        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível excluir o personagem durante uma batalha.")));
            return;
        }

        var lockRem = GetRemainingCombatLockSecondsLocked(player);
        if (lockRem > 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aguarde a trava de combate PvP encerrar ({lockRem}s) antes de excluir o personagem.")));
            return;
        }

        var playerId = player.Record.Id;
        var playerName = player.Record.Name;

        CancelActiveTradeForPlayerLocked(playerId, outbox, $"{playerName} foi excluído; troca cancelada.");
        RemovePlayerFromPartyLocked(player, outbox, reason: "foi excluído");
        _players.Remove(playerId);

        _database.DeletePlayerAtomic(playerId);

        var msg = $"Personagem '{playerName}' excluído permanentemente com sucesso.";
        outbox.Add(new OutboundMessage(playerId, new CharacterDeletedMessage(playerName, msg)));
        BroadcastLogLocked(outbox, "system", $"{playerName} deixou Slopia permanentemente.", excludePlayerId: playerId);
    }

    private void HandleIdentifyItemLocked(ConnectedPlayer player, string itemId, List<OutboundMessage> outbox)
    {
        var item = player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item não encontrado no inventário.")));
            return;
        }

        if (item.IsIdentified)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Este item já está identificado.")));
            return;
        }

        if (_aiDispatcher is null)
        {
            item.IsIdentified = true;
            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
            return;
        }

        var job = new IdentifyItemJob(
            player.Record.Id,
            item.Id,
            item.Slot,
            item.Rarity,
            Math.Max(1, item.RequiredLevel),
            player.Record.BirthClassId,
            player.Record.SpecializedClassId);

        if (_aiDispatcher.TryEnqueue(job, $"id:{player.Record.Id}:{item.Id}"))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Canalizando identificação arcana em [{item.Name}]... Aguarde!")));
        }
    }

    private void ApplyAiCompletedEventLocked(AiJobCompletedEvent evt, List<OutboundMessage> outbox)
    {
        switch (evt)
        {
            case ItemIdentifiedEvent identified:
                if (_players.TryGetValue(identified.PlayerId, out var player))
                {
                    var idx = player.Record.Inventory.FindIndex(i => i.Id.Equals(identified.ItemId, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0)
                    {
                        var old = player.Record.Inventory[idx];
                        var revealed = new ItemInstance
                        {
                            Id = old.Id,
                            Name = identified.NewName,
                            Description = identified.NewDescription,
                            Slot = old.Slot,
                            HandRule = old.HandRule,
                            Rarity = old.Rarity,
                            RequiredLevel = old.RequiredLevel,
                            BonusAtk = old.BonusAtk,
                            BonusDef = old.BonusDef,
                            BonusMatk = old.BonusMatk,
                            BonusMdef = old.BonusMdef,
                            BonusHp = old.BonusHp,
                            BonusMp = old.BonusMp,
                            BonusStats = old.BonusStats,
                            GrantedSkill = identified.GrantedSkill,
                            IsIdentified = true,
                            Sprite = identified.VerifiedSprite
                        };
                        revealed.Sprite ??= GameSpriteGenerator.GenerateAndVerifyItemSprite(revealed);

                        player.Record.Inventory[idx] = revealed;
                        _database.SavePlayer(player.Record);

                        var originTag = identified.GeneratedByLlm ? "IA" : "Arcano";
                        outbox.Add(new OutboundMessage(
                            player.Record.Id,
                            new LogMessage("combat", $"[{originTag}] RELIQUIA IDENTIFICADA: [{revealed.Rarity}] {revealed.Name} (Efeito: {revealed.GrantedSkill.Name})!")));
                        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                    }
                }
                break;

            case SkillTreeTierGeneratedEvent treeEvt:
                if (_players.TryGetValue(treeEvt.PlayerId, out var treePlayer))
                {
                    foreach (var node in treeEvt.Nodes)
                    {
                        if (!treePlayer.CustomTreeNodes.Any(n => n.NodeId.Equals(node.NodeId, StringComparison.OrdinalIgnoreCase)))
                        {
                            treePlayer.CustomTreeNodes.Add(node);
                        }
                    }

                    var clsName = _classes.GetRequired(treeEvt.TargetClassId).Name;
                    var tag = treeEvt.GeneratedByLlm ? "IA" : "Mestre";
                    outbox.Add(new OutboundMessage(
                        treePlayer.Record.Id,
                        new LogMessage("system", $"[{tag}] Novo Patamar (Tier {treeEvt.Tier}) adicionado à árvore de {clsName}! Abra [K].")));
                    outbox.Add(new OutboundMessage(treePlayer.Record.Id, BuildCharacterSheetLocked(treePlayer)));
                }
                break;

            case BestiaryEnrichedEvent bestiaryEvt:
                BroadcastLogLocked(
                    outbox,
                    "system",
                    $"[Bestiário] Nova técnica catalogada para {bestiaryEvt.MonsterName}: [{bestiaryEvt.Skill.Name}].");
                break;

            case NpcDialogueStreamChunkEvent streamEvt:
                if (_players.ContainsKey(streamEvt.PlayerId))
                {
                    outbox.Add(new OutboundMessage(streamEvt.PlayerId, new NpcDialogStreamChunkMessage(
                        streamEvt.NpcId,
                        streamEvt.NpcName,
                        streamEvt.DeltaText,
                        streamEvt.IsComplete)));
                }
                break;

            case NpcDialogueGeneratedEvent npcEvt:
                if (_players.TryGetValue(npcEvt.PlayerId, out var npcPlayer) &&
                    _npcs.TryGetValue(npcEvt.NpcId, out var npcObj))
                {
                    ApplyNpcDialogueOutcomeLocked(
                        npcPlayer,
                        npcObj,
                        npcEvt.Reply,
                        npcEvt.Action,
                        npcEvt.ReputationDelta,
                        npcEvt.MemorySummary,
                        npcEvt.GeneratedByLlm,
                        outbox);
                }
                break;

            case SpriteCoherenceAuditedEvent spriteAudited:
                ApplySpriteCoherenceAuditedLocked(spriteAudited, outbox);
                break;

            case SkillSpriteAuditedEvent skillSpriteAudited:
                ApplySkillSpriteAuditedLocked(skillSpriteAudited, outbox);
                break;

            case AwakeningProgressAiEvent awakenEvt:
                if (_players.TryGetValue(awakenEvt.PlayerId, out var awPlayer))
                {
                    if (awakenEvt.UpdatedInnate is not null)
                    {
                        awPlayer.Record.Individuality = awakenEvt.UpdatedInnate;
                        if (!awPlayer.Record.EquippedActiveSkillIds.Contains(awakenEvt.UpdatedInnate.CoreSkill.Id, StringComparer.OrdinalIgnoreCase))
                        {
                            if (awPlayer.Record.EquippedActiveSkillIds.Count > 0)
                                awPlayer.Record.EquippedActiveSkillIds[0] = awakenEvt.UpdatedInnate.CoreSkill.Id;
                            else
                                awPlayer.Record.EquippedActiveSkillIds.Add(awakenEvt.UpdatedInnate.CoreSkill.Id);
                        }
                        _database.SavePlayer(awPlayer.Record);
                    }
                    if (awakenEvt.RefinedNodes is { Count: > 0 })
                    {
                        foreach (var rn in awakenEvt.RefinedNodes)
                        {
                            var idx = awPlayer.CustomTreeNodes.FindIndex(n => n.NodeId.Equals(rn.NodeId, StringComparison.OrdinalIgnoreCase));
                            if (idx >= 0) awPlayer.CustomTreeNodes[idx] = rn;
                            else awPlayer.CustomTreeNodes.Add(rn);
                        }
                        awPlayer.CachedUnifiedTreeNodes = null;
                        awPlayer.CachedTreeWorldMods = null;
                    }
                    outbox.Add(new OutboundMessage(awPlayer.Record.Id, new AwakeningProgressMessage(awakenEvt.Stage, awakenEvt.Percent, awakenEvt.Message, awakenEvt.Completed)));
                    if (awakenEvt.Completed)
                    {
                        outbox.Add(new OutboundMessage(awPlayer.Record.Id, BuildCharacterSheetLocked(awPlayer)));
                    }
                }
                break;

            case AwakeningMilestonePreGeneratedEvent msEvt:
                if (_players.TryGetValue(msEvt.PlayerId, out var msPlayer) && msPlayer.Record.Individuality is not null)
                {
                    msPlayer.Record.Individuality.PreGeneratedMilestones[msEvt.MilestoneLevel] = msEvt.Milestone;
                    _database.SavePlayer(msPlayer.Record);
                }
                break;
        }
    }

    private void HandleAllocateStatLocked(ConnectedPlayer player, StatKind stat, List<OutboundMessage> outbox)
    {
        if (player.Record.UnspentStatPoints <= 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não possui pontos de atributo disponíveis.")));
            return;
        }

        player.Record.UnspentStatPoints--;
        player.Record.Stats = player.Record.Stats.WithIncrement(stat, 1);
        RecalculatePlayerStats(player, clampVitals: true);
        _database.SavePlayer(player.Record);

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"+1 ponto alocado em {stat.ToString().ToUpperInvariant()}! Restantes: {player.Record.UnspentStatPoints}.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private void HandleUnlockSkillNodeLocked(ConnectedPlayer player, string nodeId, List<OutboundMessage> outbox)
    {
        if (player.Record.UnspentSkillPoints <= 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não possui pontos de habilidade disponíveis.")));
            return;
        }

        var available = GetPlayerClassTreeNodes(player);
        var node = available.FirstOrDefault(n => n.NodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
        if (node is null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nó de habilidade não pertence às suas classes.")));
            return;
        }

        var currentRank = player.Record.SkillNodeRanks.TryGetValue(node.NodeId, out var r)
            ? r
            : (player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase) ? 1 : 0);

        if (currentRank >= node.MaxRank)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"[{node.Skill.Name}] já está no nível máximo ({node.MaxRank}/{node.MaxRank})!")));
            return;
        }

        if (player.Record.Level < node.RequiredLevel)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Requer nível {node.RequiredLevel} para desbloquear {node.Skill.Name}.")));
            return;
        }

        var parents = node.GetEffectiveParentIds().ToList();
        if (parents.Count > 0)
        {
            var anyParentUnlocked = parents.Any(pid =>
            {
                var pr = player.Record.SkillNodeRanks.TryGetValue(pid, out var rankVal)
                    ? rankVal
                    : (player.Record.UnlockedNodeIds.Contains(pid, StringComparer.OrdinalIgnoreCase) ? 1 : 0);
                return pr > 0;
            });

            if (!anyParentUnlocked)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Desbloqueie primeiro uma habilidade conectada no patamar anterior.")));
                return;
            }
        }

        var nextRank = currentRank + 1;
        var pointCost = currentRank == 0 ? Math.Max(0, node.PointCost) : 1;
        if (player.Record.UnspentSkillPoints < pointCost)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"[{node.Skill.Name}] custa {pointCost} ponto(s) de habilidade (você possui {player.Record.UnspentSkillPoints}).")));
            return;
        }

        player.Record.UnspentSkillPoints -= pointCost;
        player.Record.SkillNodeRanks[node.NodeId] = nextRank;
        if (!player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase))
        {
            player.Record.UnlockedNodeIds.Add(node.NodeId);
        }

        var maxDeck = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(player.Record.ActiveBuildVows);
        var equipNote = "";
        if (nextRank == 1 && node.Skill.Kind == SkillKind.Active)
        {
            if (!player.Record.EquippedActiveSkillIds.Contains(node.Skill.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (player.Record.EquippedActiveSkillIds.Count < maxDeck)
                {
                    player.Record.EquippedActiveSkillIds.Add(node.Skill.Id);
                    equipNote = $" [Equipada {player.Record.EquippedActiveSkillIds.Count}/{maxDeck}]";
                }
                else
                {
                    equipNote = $" (Salva na biblioteca! Limite atual: {maxDeck} em [I] -> Habilidades)";
                }
            }
        }

        if (nextRank == 1 && node.IsBridgeNode && node.Ring == 3)
        {
            TriggerAdaptiveApexOnRing3BridgeLocked(player, node, outbox);
        }

        player.CachedTreeWorldMods = null;
        _database.SavePlayer(player.Record);

        var verb = nextRank == 1 ? "desbloqueada" : "evoluída";
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Habilidade {verb} (-{pointCost} pt): [{node.Skill.Name}] (Nível {nextRank}/{node.MaxRank}){equipNote}")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    public const int MaxEquippedActiveSkills = 10;

    private void HandleToggleEquipSkillLocked(ConnectedPlayer player, string skillId, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível trocar habilidades equipadas durante uma batalha.")));
            return;
        }

        if (string.IsNullOrWhiteSpace(skillId))
            return;

        var existingIdx = player.Record.EquippedActiveSkillIds.FindIndex(id => id.Equals(skillId, StringComparison.OrdinalIgnoreCase));
        if (existingIdx >= 0)
        {
            player.Record.EquippedActiveSkillIds.RemoveAt(existingIdx);
            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Habilidade desequipada ({player.Record.EquippedActiveSkillIds.Count}/{MaxEquippedActiveSkills} ativas).")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
            return;
        }

        var maxDeck = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(player.Record.ActiveBuildVows);
        if (player.Record.EquippedActiveSkillIds.Count >= maxDeck)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Limite máximo de {maxDeck} habilidades ativas equipadas! Desequipe uma antes.")));
            return;
        }

        // Verifica se o jogador desbloqueou essa habilidade ativa na árvore ou possui via equipamento
        var nodes = GetPlayerClassTreeNodes(player);
        var matchingNode = nodes.FirstOrDefault(n =>
            n.Skill.Kind == SkillKind.Active &&
            n.Skill.Id.Equals(skillId, StringComparison.OrdinalIgnoreCase) &&
            ((player.Record.SkillNodeRanks.TryGetValue(n.NodeId, out var rk) && rk > 0) ||
             player.Record.UnlockedNodeIds.Contains(n.NodeId, StringComparer.OrdinalIgnoreCase)));

        var equipSkill = player.Record.Equipment.AggregateBonuses().Skills
            .FirstOrDefault(s => s.Kind == SkillKind.Active && s.Id.Equals(skillId, StringComparison.OrdinalIgnoreCase));

        var skillName = matchingNode?.Skill.Name ?? equipSkill?.Name;
        if (skillName is null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Desbloqueie primeiro esta habilidade ativa na árvore antes de equipá-la.")));
            return;
        }

        player.Record.EquippedActiveSkillIds.Add(skillId);
        _database.SavePlayer(player.Record);
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Habilidade equipada: [{skillName}] ({player.Record.EquippedActiveSkillIds.Count}/{MaxEquippedActiveSkills}).")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private void HandleEquipItemLocked(ConnectedPlayer player, string itemId, EquipmentSlot? targetSlot, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível trocar equipamentos durante uma batalha.")));
            return;
        }

        var item = player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item não encontrado no inventário.")));
            return;
        }

        var (success, error, unequipped) = player.Record.Equipment.TryEquip(item, player.Record.Level, targetSlot);
        if (!success)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage(error ?? "Falha ao equipar item.")));
            return;
        }

        player.Record.Inventory.Remove(item);
        player.Record.Inventory.AddRange(unequipped);
        RecalculatePlayerStats(player, clampVitals: true);
        _database.SavePlayer(player.Record);

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Equipado: [{item.Rarity}] {item.Name}.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private void HandleUnequipSlotLocked(ConnectedPlayer player, EquipmentSlot slot, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível trocar equipamentos durante uma batalha.")));
            return;
        }

        if (!player.Record.Equipment.Equipped.Remove(slot, out var removed))
            return;

        player.Record.Inventory.Add(removed);
        RecalculatePlayerStats(player, clampVitals: true);
        _database.SavePlayer(player.Record);

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Desequipado: {removed.Name}.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    public const int NormalMoveCooldownTicks = 2;
    public const int DiagonalMoveCooldownTicks = NormalMoveCooldownTicks * 2;

    private void HandleMoveLocked(ConnectedPlayer player, int dx, int dy, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null || player.PendingDeath is not null)
            return;

        if (CurrentTick < player.NextMoveAllowedTick)
            return;

        var stepX = Math.Clamp(dx, -1, 1);
        var stepY = Math.Clamp(dy, -1, 1);
        if (stepX == 0 && stepY == 0)
            return;

        var isDiagonal = stepX != 0 && stepY != 0;
        var worldMods = GetPlayerWorldModifiersLocked(player);
        var baseCooldown = (isDiagonal && !worldMods.IgnoreDiagonalPenalty) ? DiagonalMoveCooldownTicks : NormalMoveCooldownTicks;
        var speedDelta = worldMods.MoveCooldownDelta + (CurrentTick < player.SpeedBuffUntilTick ? -1 : 0);
        var moveCooldown = Math.Max(1, baseCooldown + speedDelta);
        player.LastFacingDx = stepX;
        player.LastFacingDy = stepY;

        var targetX = player.Record.X + stepX;
        var targetY = player.Record.Y + stepY;

        static bool IsSolidWallCorner(TileType tile) =>
            tile is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade or TileType.Cliff;

        if (player.InstanceId is not null && _instances.TryGetValue(player.InstanceId, out var inst))
        {
            if (!inst.IsWalkable(targetX, targetY))
                return;

            // Impede cortar quina apenas entre duas paredes estruturais fechadas (permite passar entre árvores e obstáculos abertos!)
            if (isDiagonal &&
                IsSolidWallCorner(inst.GetTile(player.Record.X + stepX, player.Record.Y)) &&
                IsSolidWallCorner(inst.GetTile(player.Record.X, player.Record.Y + stepY)))
            {
                return;
            }

            player.Record.X = targetX;
            player.Record.Y = targetY;
            player.LastMoveTick = CurrentTick;
            player.NextMoveAllowedTick = CurrentTick + moveCooldown;
            player.MovedThisTick = true;
        RevealExploredSectorsAroundPlayerLocked(player);
            player.IsDirty = true;
            HandleInstanceTileEffectsAfterMoveLocked(player, inst, outbox);
            return;
        }

        var targetTile = Map.GetTile(targetX, targetY, player.Record.Z);
        var canTraverseHazard = (targetTile is TileType.Water or TileType.DeepWater && worldMods.CanWalkWater)
                                || (targetTile == TileType.Lava && worldMods.CanWalkLava);
        if (!Map.IsWalkable(targetX, targetY, player.Record.Z) && !canTraverseHazard)
            return;

        // Colisão física autoritativa com objetos sólidos do cenário (barris, caixotes, mesas, cadeiras, estantes, bancos, postes, cactos, arbustos, rochas)!
        var pz = player.Record.Z;
        if (WorldDecorCatalog.IsTileBlockedByDecor((tx, ty) => Map.GetTile(tx, ty, pz), targetX, targetY, pz))
            return;

        // Só bloqueia diagonal quando ambos os lados são paredes fechadas (permite passar na diagonal entre duas árvores!)
        if (isDiagonal &&
            IsSolidWallCorner(Map.GetTile(player.Record.X + stepX, player.Record.Y, player.Record.Z)) &&
            IsSolidWallCorner(Map.GetTile(player.Record.X, player.Record.Y + stepY, player.Record.Z)))
        {
            return;
        }

        // Chefes e criaturas grandes (2×2 ou 3×3) ocupam fisicamente seus tiles no mapa!
        var blockingLargeMob = _monsters.Values.FirstOrDefault(m =>
            m.InstanceId is null && m.Z == player.Record.Z && m.InBattleId is null && m.Hp > 0 &&
            (m.EffectiveFootprintW > 1 || m.EffectiveFootprintH > 1) &&
            WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, targetX, targetY));
        if (blockingLargeMob is not null)
        {
            if (Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) != ZoneType.SafeTown &&
                CurrentTick >= player.PostBattleSafeUntilTick)
            {
                StartMonsterBattleLocked(player, blockingLargeMob, outbox);
            }
            return;
        }

        player.Record.X = targetX;
        player.Record.Y = targetY;
        player.LastMoveTick = CurrentTick;
        player.NextMoveAllowedTick = CurrentTick + moveCooldown;
        player.MovedThisTick = true;
        RevealExploredSectorsAroundPlayerLocked(player);
        player.IsDirty = true;

        HandleOpenWorldTileEffectsAfterMoveLocked(player, outbox);

        var newBiome = Map.GetBiome(player.Record.X, player.Record.Y, player.Record.Z);
        var newZone = Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z);
        var newHunt = Map.GetHuntZoneAt(player.Record.X, player.Record.Y, player.Record.Z);
        var newHuntId = newHunt?.HuntId ?? string.Empty;
        if (newBiome != player.LastBiome || newZone != player.LastZoneType || !string.Equals(newHuntId, player.LastHuntId, StringComparison.Ordinal))
        {
            player.LastBiome = newBiome;
            player.LastZoneType = newZone;
            player.LastHuntId = newHuntId;
            var label = Map.GetRegionNameAt(player.Record.X, player.Record.Y, player.Record.Z);
            var category = newZone == ZoneType.OpenPvp ? "pvp" : "system";
            var huntHint = newHunt is { SpeciesNames.Count: > 0 } && newZone != ZoneType.SafeTown
                ? $" [Hunt: {string.Join(", ", newHunt.SpeciesNames)}]"
                : "";
            var extra = newZone == ZoneType.OpenPvp
                ? $" (ATENCAO: PvP Aberto! Trava de Combate {_pvpConfig.CombatLockSeconds}s + risco de perda parcial de itens/ouro!)"
                : "";
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage(category, $"Regiao: {label}{huntHint}{extra}")));
        }
    }

    private void HandleInteractLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null || player.PendingDeath is not null)
            return;

        var playerPos = new GridPos(player.Record.X, player.Record.Y);
        var pz = player.Record.Z;

        // 0. Se estiver dentro de uma Instância legada: trata Portal de Saída [O] e Baú [$]
        if (player.InstanceId is not null && _instances.TryGetValue(player.InstanceId, out var activeInst))
        {
            if (TryHandleInstanceInteractLocked(player, activeInst, outbox))
                return;
        }

        // 1. Saquear Corpse Container (%) próximo no mesmo andar Z (apenas Overworld)
        if (player.InstanceId is null)
        {
            var nearbyCorpse = _corpses.Values
                .Where(c => c.Z == pz)
                .OrderBy(c => playerPos.ManhattanDistance(new GridPos(c.X, c.Y)))
                .FirstOrDefault(c => playerPos.ManhattanDistance(new GridPos(c.X, c.Y)) <= 2);

            if (nearbyCorpse is not null)
            {
                HandleLootCorpseLocked(player, nearbyCorpse.CorpseId, outbox);
                return;
            }
        }

        // 2. Monstro colado (dist <= 1 em qualquer borda do footprint!) no mesmo andar Z tem prioridade sobre NPCs de evento
        if (player.InstanceId is not null || Map.GetZoneType(player.Record.X, player.Record.Y, pz) != ZoneType.SafeTown)
        {
            var immediateMonster = _monsters.Values
                .Where(m => m.InstanceId == player.InstanceId && (player.InstanceId is not null || m.Z == pz) && m.InBattleId is null && m.Hp > 0)
                .OrderBy(m => WorldMonsterFootprint.DistanceToTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, playerPos.X, playerPos.Y))
                .FirstOrDefault(m => WorldMonsterFootprint.DistanceToTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, playerPos.X, playerPos.Y) <= 1);

            if (immediateMonster is not null)
            {
                StartMonsterBattleLocked(player, immediateMonster, outbox);
                return;
            }
        }

        // 3. Conversar/abrir loja de NPC próximo no mesmo andar Z
        if (player.InstanceId is null)
        {
            var nearbyNpc = _npcs.Values
                .Where(n => n.Z == pz)
                .OrderBy(n => playerPos.ManhattanDistance(new GridPos(n.X, n.Y)))
                .FirstOrDefault(n => playerPos.ManhattanDistance(new GridPos(n.X, n.Y)) <= 2);

            if (nearbyNpc is not null)
            {
                OpenNpcDialogLocked(player, nearbyNpc, outbox);
                return;
            }
        }

        // 4. Entrar em batalha PvE/Raid visível próxima no mesmo andar Z para auxiliar!
        var nearbyBattle = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing && !b.IsPvp && b.InstanceId == player.InstanceId && (player.InstanceId is not null || b.OriginZ == pz))
            .OrderBy(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)))
            .FirstOrDefault(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)) <= 12);

        if (nearbyBattle is not null)
        {
            HandleJoinBattleLocked(player, nearbyBattle.BattleId, outbox);
            return;
        }

        // 5. Iniciar combate PvE/Boss contra monstro próximo (considerando footprint multi-tile!) no mesmo andar Z
        var nearbyMonster = _monsters.Values
            .Where(m => m.InstanceId == player.InstanceId && (player.InstanceId is not null || m.Z == pz) && m.InBattleId is null && m.Hp > 0)
            .OrderBy(m => WorldMonsterFootprint.DistanceToTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, playerPos.X, playerPos.Y))
            .FirstOrDefault(m => WorldMonsterFootprint.DistanceToTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, playerPos.X, playerPos.Y) <= 2);

        if (nearbyMonster is not null)
        {
            StartMonsterBattleLocked(player, nearbyMonster, outbox);
            return;
        }

        // 6. Objetos físicos do Mundo Aberto: Waystones (W), Escadas (< / >), Baús ($), Monumentos/Fogueiras/Santuários!
        if (player.InstanceId is null && TryHandleOpenWorldObjectInteractLocked(player, outbox))
        {
            return;
        }

        // 7. Em Zona PvP Aberta (Overworld), interagir ao lado de outro jogador inicia combate PvP!
        if (player.InstanceId is null && Map.GetZoneType(player.Record.X, player.Record.Y, pz) == ZoneType.OpenPvp)
        {
            var nearbyRival = _players.Values
                .Where(p => p.InstanceId is null && p.Record.Z == pz && p.PendingDeath is null && p.Record.Id != player.Record.Id && !AreInSamePartyLocked(player.Record.Id, p.Record.Id))
                .OrderBy(p => playerPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)))
                .FirstOrDefault(p => playerPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)) <= 2);

            if (nearbyRival is not null)
            {
                HandlePvpAttackLocked(player, nearbyRival.Record.Id, outbox);
                return;
            }
        }

        if (player.InstanceId is null && Map.GetZoneType(player.Record.X, player.Record.Y, pz) == ZoneType.SafeTown)
        {
            player.Record.Hp = player.Derived.MaxHp;
            player.Record.Mp = player.Derived.MaxMp;
            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Voce descansou em {Map.GetRegionNameAt(player.Record.X, player.Record.Y, pz)}. Vida e Mana totalmente restauradas!")));
            return;
        }

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "Nenhum NPC, Waystone, escada, bau, monumento, monstro ou batalha proxima para interagir.")));
    }

    private void StartMonsterBattleLocked(ConnectedPlayer starter, WorldMonster primaryMonster, List<OutboundMessage> outbox)
    {
        var battleId = $"bat_{++_battleSeq}";
        var battle = new BattleState
        {
            BattleId = battleId,
            OriginX = primaryMonster.X,
            OriginY = primaryMonster.Y,
            OriginZ = primaryMonster.Z,
            IsPvp = false,
            InstanceId = primaryMonster.InstanceId,
            RaidId = primaryMonster.RaidId
        };

        var starterMods = GetPlayerWorldModifiersLocked(starter);
        var playerCombatant = CreatePlayerCombatant(starter, initialAtb: Math.Min(900, 350 + starterMods.InitialBattleAtbBonus));
        battle.Combatants.Add(playerCombatant);
        starter.InBattleId = battleId;

        // Se Capitã Valeria (NPC) jurou acompanhar o jogador, entra como aliada controlada por IA!
        if (_playerPendingGuardAssists.TryGetValue(starter.Record.Id, out var assists) && assists > 0)
        {
            _playerPendingGuardAssists[starter.Record.Id] = assists - 1;
            var guardAlly = WorldNpcCatalog.CreateGuardAssistCombatant(starter.Record.Level);
            battle.Combatants.Add(guardAlly);
            battle.AddLog($"[Aliado NPC] {guardAlly.Name} entrou na batalha ao lado de {starter.Record.Name}!");
        }

        var enemies = new List<WorldMonster> { primaryMonster };
        if (!primaryMonster.IsRaidBoss && !starterMods.PreventExtraMobPull && !(starter.Record.Level <= 3 && primaryMonster.Level <= 4))
        {
            var extra = _monsters.Values.FirstOrDefault(m =>
                m.Id != primaryMonster.Id &&
                m.InstanceId == primaryMonster.InstanceId &&
                (primaryMonster.InstanceId is not null || m.Z == primaryMonster.Z) &&
                !m.IsRaidBoss &&
                m.InBattleId is null &&
                m.Hp > 0 &&
                new GridPos(m.X, m.Y).ManhattanDistance(new GridPos(primaryMonster.X, primaryMonster.Y)) <= 2);

            if (extra is not null)
            {
                enemies.Add(extra);
            }
        }

        foreach (var monster in enemies)
        {
            monster.InBattleId = battleId;
            var enemyCombatant = new CombatantState
            {
                Id = monster.Id,
                Name = monster.Name,
                Glyph = monster.Glyph,
                IsPlayer = false,
                IsRaidBoss = monster.IsRaidBoss,
                MonsterSprite = monster.Sprite,
                TileFootprint = Math.Max(monster.EffectiveFootprintW, monster.EffectiveFootprintH),
                TotalBossPhases = Math.Max(1, monster.BossPhaseScripts.Count),
                PhaseScripts = [.. monster.BossPhaseScripts],
                Side = CombatantSide.Enemies,
                Level = monster.Level,
                Stats = monster.Stats,
                Derived = monster.Derived,
                Hp = monster.Hp > 0 ? monster.Hp : monster.Derived.MaxHp,
                MaxHp = monster.Derived.MaxHp,
                Mp = monster.Mp > 0 ? monster.Mp : monster.Derived.MaxMp,
                MaxMp = monster.Derived.MaxMp,
                Atb = _rng.Next(50, 250)
            };
            enemyCombatant.Skills.AddRange(monster.Skills);
            battle.Combatants.Add(enemyCombatant);
        }

        ApplyPreBattleWorldMechanicBonusesLocked(starter, battle, playerCombatant, battle.Combatants.Where(c => c.Side == CombatantSide.Enemies).ToList());

        var enemyNames = string.Join(", ", enemies.Select(e => $"{e.Name} (Lv.{e.Level})"));
        battle.AddLog($"Combate BTA iniciado contra {enemyNames}!");
        _battles[battleId] = battle;

        outbox.Add(new OutboundMessage(starter.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
        BroadcastLogLocked(
            outbox,
            "combat",
            $"[⚔] {starter.Record.Name} iniciou batalha contra {enemyNames} em ({battle.OriginX},{battle.OriginY})!");
    }

    private void HandleJoinBattleLocked(ConnectedPlayer player, string battleId, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você já está em uma batalha.")));
            return;
        }

        if (!_battles.TryGetValue(battleId, out var battle) || battle.Outcome != BattleOutcome.Ongoing)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Esta batalha já terminou.")));
            return;
        }

        if (battle.InstanceId != player.InstanceId)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você precisa estar na mesma instância para entrar nessa batalha.")));
            return;
        }

        var maxDist = battle.RaidId is not null ? 24 : 12;
        var distance = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(battle.OriginX, battle.OriginY));
        if (distance > maxDist)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você está longe demais da batalha para entrar.")));
            return;
        }

        var ally = CreatePlayerCombatant(player, initialAtb: 0);
        if (BtaEngine.JoinAsAlly(battle, ally))
        {
            player.InBattleId = battle.BattleId;
            var snapshot = battle.ToSnapshot();

            foreach (var pId in battle.Combatants.Where(c => c.IsPlayer).Select(c => c.Id))
            {
                outbox.Add(new OutboundMessage(pId, new BattleStateMessage(snapshot)));
            }

            BroadcastLogLocked(outbox, "combat", $"[⚔] {player.Record.Name} entrou na batalha {battle.BattleId} para auxiliar!");
        }
    }

    private void HandleBattleActionLocked(ConnectedPlayer player, BattleActionIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is null || player.InBattleId != intent.BattleId)
            return;

        if (!_battles.TryGetValue(intent.BattleId, out var battle))
            return;

        var resolvedSkillOrItemId = intent.Action == BattleActionType.UseItem
            ? (intent.ItemId ?? intent.SkillId)
            : intent.SkillId;

        if (intent.Action == BattleActionType.UseItem)
        {
            if (string.IsNullOrWhiteSpace(resolvedSkillOrItemId) ||
                !player.Record.Inventory.Any(i => i.IsConsumable && i.Id.Equals(resolvedSkillOrItemId, StringComparison.OrdinalIgnoreCase)))
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Consumivel nao encontrado na mochila.")));
                return;
            }
        }

        if (BtaEngine.QueueAction(battle, player.Record.Id, intent.Action, intent.TargetId, resolvedSkillOrItemId, intent.ClearQueue))
        {
            if (battle.PvpMode == PvpMode.OpenWorldPvp)
            {
                RefreshCombatLockLocked(player);
            }
            var snap = battle.ToSnapshot();
            foreach (var pId in battle.Combatants.Where(c => c.IsPlayer && _players.ContainsKey(c.Id)).Select(c => c.Id))
            {
                outbox.Add(new OutboundMessage(pId, new BattleStateMessage(snap)));
            }
        }
        else
        {
            var actor = battle.Combatants.FirstOrDefault(c => c.Id == player.Record.Id);
            if (actor is not null && actor.ActionQueue.Count >= BtaEngine.MaxQueuedActions)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", $"Fila de ações cheia ({BtaEngine.MaxQueuedActions}/{BtaEngine.MaxQueuedActions})! Use [Limpar] para trocar.")));
                outbox.Add(new OutboundMessage(player.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
            }
        }
    }

    private void AdvanceBattlesLocked(List<OutboundMessage> outbox)
    {
        var finishedIds = new List<string>();

        foreach (var battle in _battles.Values)
        {
            var tickEvents = BtaEngine.AdvanceTick(battle, _rng);

            if (battle.PendingConsumedItems.Count > 0)
            {
                foreach (var (consumerId, consumedItemId) in battle.PendingConsumedItems)
                {
                    if (_players.TryGetValue(consumerId, out var consumer))
                    {
                        var invItem = consumer.Record.Inventory.FirstOrDefault(i =>
                            i.IsConsumable && i.Id.Equals(consumedItemId, StringComparison.OrdinalIgnoreCase));
                        if (invItem is not null)
                        {
                            consumer.Record.Inventory.Remove(invItem);
                            _database.SavePlayer(consumer.Record);
                            outbox.Add(new OutboundMessage(consumer.Record.Id, BuildCharacterSheetLocked(consumer)));
                        }
                    }
                }
                battle.PendingConsumedItems.Clear();
            }

            foreach (var c in battle.Combatants)
            {
                if (c.IsPlayer && _players.TryGetValue(c.Id, out var player))
                {
                    player.Record.Hp = c.Hp;
                    player.Record.Mp = c.Mp;
                }
                else if (!c.IsPlayer && _monsters.TryGetValue(c.Id, out var monster))
                {
                    monster.Hp = c.Hp;
                    monster.Mp = c.Mp;
                }
            }

            if (tickEvents.Count > 0)
            {
                var snapshot = battle.ToSnapshot();
                foreach (var pId in battle.Combatants.Where(c => c.IsPlayer).Select(c => c.Id))
                {
                    if (_players.ContainsKey(pId))
                    {
                        outbox.Add(new OutboundMessage(pId, new BattleStateMessage(snapshot)));
                    }
                }
            }

            if (battle.Outcome != BattleOutcome.Ongoing)
            {
                ResolveEndedBattleLocked(battle, outbox);
                finishedIds.Add(battle.BattleId);
            }
        }

        foreach (var id in finishedIds)
        {
            _battles.Remove(id);
        }
    }

    private void ResolveEndedBattleLocked(BattleState battle, List<OutboundMessage> outbox)
    {
        if (battle.IsPvp)
        {
            ResolveEndedPvpBattleLocked(battle, outbox);
            return;
        }

        var enemyCombatants = battle.Combatants.Where(c => c.Side == CombatantSide.Enemies).ToList();
        var allyPlayers = battle.Combatants
            .Where(c => c.IsPlayer && _players.ContainsKey(c.Id))
            .Select(c => _players[c.Id])
            .ToList();

        var totalXp = enemyCombatants.Sum(e => 30 + (e.Level * 20));
        var totalGold = enemyCombatants.Sum(e => 12 + (e.Level * 8));
        var maxEnemyLevel = enemyCombatants.Count > 0 ? enemyCombatants.Max(e => e.Level) : 1;

        var defeatedMonsters = new List<WorldMonster>();
        var guaranteedRarePlus = false;
        foreach (var enemy in enemyCombatants)
        {
            if (battle.Outcome == BattleOutcome.AlliesWon || !enemy.IsAlive)
            {
                if (_monsters.Remove(enemy.Id, out var deadMonster))
                {
                    defeatedMonsters.Add(deadMonster);
                    if (deadMonster.GuaranteedRarePlusDrop)
                        guaranteedRarePlus = true;
                }
            }
            else if (_monsters.TryGetValue(enemy.Id, out var monster))
            {
                // Ao encerrar batalha sem derrota do inimigo (fuga, derrota do jogador ou desconexão),
                // o inimigo recupera totalmente Vida e Mana e recebe breve recarga de aggro!
                monster.InBattleId = null;
                monster.Hp = monster.Derived.MaxHp;
                monster.Mp = monster.Derived.MaxMp;
                monster.AggroCooldownUntilTick = CurrentTick + 100;
            }
        }

        var hasPartyBonus = allyPlayers.Count > 1 && allyPlayers.Any(p => p.PartyId is not null && allyPlayers.Count(o => o.PartyId == p.PartyId) > 1);

        foreach (var player in allyPlayers)
        {
            player.InBattleId = null;
            player.PostBattleSafeUntilTick = CurrentTick + 40; // 2s de respiro pós-combate contra emboscadas em cadeia

            string summary;
            if (battle.Outcome == BattleOutcome.AlliesWon)
            {
                var pWorldMods = GetPlayerWorldModifiersLocked(player);
                var baseXpGain = Math.Max(15, totalXp / Math.Max(1, allyPlayers.Count));
                var xpGain = hasPartyBonus ? (int)Math.Round(baseXpGain * 1.10) : baseXpGain;
                var rawGold = Math.Max(8, totalGold / Math.Max(1, allyPlayers.Count));
                var goldGain = (int)Math.Round(rawGold * (1.0 + pWorldMods.ExtraGoldPercent));
                player.Record.Gold += goldGain;

                if (pWorldMods.PostBattleHealPercent > 0 && player.Record.Hp > 0)
                {
                    player.Record.Hp = Math.Min(player.Derived.MaxHp, player.Record.Hp + Math.Max(10, (int)Math.Round(player.Derived.MaxHp * pWorldMods.PostBattleHealPercent)));
                }

                var levelsGained = GrantXpLocked(player, xpGain);

                // Chance de drop de item procedural / pool IA / Relíquia Não Identificada
                string dropNote = string.Empty;
                var dropChance = guaranteedRarePlus ? 1.0 : Math.Min(0.95, 0.65 + (player.TotalStats.Lck * 0.004));
                if (_rng.NextDouble() <= dropChance && player.Record.Inventory.Count < 40)
                {
                    var loot = AcquireDropItemLocked(maxEnemyLevel, forceMinRare: guaranteedRarePlus);
                    EnsureItemSpriteAndAuditLocked(loot, player.Record.Id);
                    player.Record.Inventory.Add(loot);
                    dropNote = loot.IsIdentified
                        ? $" | Drop: [{loot.Rarity}] {loot.Name}!"
                        : $" | Drop: [{loot.Rarity}] {loot.Name} (use [I] -> [R] Identificar)!";
                }
                if (_rng.NextDouble() <= 0.60 && player.Record.Inventory.Count < 42)
                {
                    var mat = ProceduralItemGenerator.CreateForgeMaterial(Map.GetBiome(player.Record.X, player.Record.Y, player.Record.Z), maxEnemyLevel, _rng);
                    player.Record.Inventory.Add(mat);
                    dropNote += $" | Material: [{mat.Name}]";
                }

                var captureNote = ApplyPostBattleCapturesLocked(player, battle, defeatedMonsters);

                var partyNote = hasPartyBonus ? " (+10% Grupo)" : "";
                summary = levelsGained > 0
                    ? $"Vitória! +{xpGain} XP{partyNote} +{goldGain}g — SUBIU PARA LV.{player.Record.Level} (+{levelsGained} Stat / +{levelsGained} Skill)!{dropNote}{captureNote}"
                    : $"Vitória! +{xpGain} XP{partyNote} +{goldGain}g.{dropNote}{captureNote}";

                if (player.Record.Hp <= 0)
                {
                    player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 4);
                }

                AdvancePlayerNpcQuestsLocked(player, defeatedMonsters, outbox);
                var masteryLootPct = AdvanceBountiesAndBestiaryLocked(player, defeatedMonsters, outbox);
                if (masteryLootPct > 0)
                {
                    var masteryGold = Math.Max(1, (int)Math.Round(goldGain * (masteryLootPct / 100.0)));
                    player.Record.Gold += masteryGold;
                    goldGain += masteryGold;
                }
            }
            else if (battle.Outcome == BattleOutcome.Fled)
            {
                summary = "Você fugiu da batalha em segurança.";
            }
            else
            {
                if (player.InstanceId is not null)
                {
                    player.InstanceId = null;
                    outbox.Add(new OutboundMessage(player.Record.Id, new InstanceStateMessage(null, Map.Width, Map.Height, null, _database.LoadPlayerRaidProgress(player.Record.Id))));
                }

                // Penalidade de morte PvE: perde 20% do XP atual e 15% do Ouro carregado (nunca abaixo de 0)
                var deathX = player.Record.X;
                var deathY = player.Record.Y;
                var deathZ = player.Record.Z;
                var killerName = enemyCombatants.FirstOrDefault()?.Name ?? "Criatura Selvagem";

                var deathMods = GetPlayerWorldModifiersLocked(player);
                var penaltyFactor = Math.Clamp(1.0 - deathMods.DeathPenaltyReduction, 0.35, 1.0);
                var lostXp = player.Record.Xp > 0 ? Math.Max(1, (int)Math.Floor(player.Record.Xp * 0.20 * penaltyFactor)) : 0;
                var lostGold = player.Record.Gold > 0 ? Math.Max(1, (int)Math.Floor(player.Record.Gold * 0.15 * penaltyFactor)) : 0;
                player.Record.Xp = Math.Max(0, player.Record.Xp - lostXp);
                player.Record.Gold = Math.Max(0, player.Record.Gold - lostGold);

                // Salva coordenadas seguras na Vila (caso o cliente feche durante a Tela de Morte)
                player.Record.X = Map.TownSpawn.X;
                player.Record.Y = Map.TownSpawn.Y;
                player.Record.Z = 0;
                player.LastZoneType = ZoneType.SafeTown;
                player.LastBiome = BiomeType.Town;

                var deathState = BuildDeathStateLocked(
                    player,
                    causeOfDeath: $"Derrotado em combate contra {killerName}",
                    killerName: killerName,
                    isPvpDeath: false,
                    deathX: deathX,
                    deathY: deathY,
                    deathZ: deathZ,
                    xpLost: lostXp,
                    goldLost: lostGold,
                    itemsDroppedCount: 0,
                    amuletSavedEquipment: false);

                if (player.IsDisconnected)
                {
                    player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 2);
                }
                else
                {
                    player.PendingDeath = deathState;
                    player.Record.Hp = 0;
                    outbox.Add(new OutboundMessage(player.Record.Id, new PlayerDiedMessage(deathState)));
                }

                summary = $"Derrota! Voce perdeu {lostXp} XP e {lostGold}g de ouro. Escolha onde reviver na Tela de Morte!";
            }

            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, summary)));
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", summary)));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        }

        if (battle.Outcome == BattleOutcome.AlliesWon && defeatedMonsters.Count > 0)
        {
            NotifyWorldEventMonsterDefeatedLocked(defeatedMonsters, allyPlayers, outbox);
            NotifyEnemyVillageMonstersDefeatedLocked(defeatedMonsters, allyPlayers, outbox);
            HandleBossOrRaidVictoryLocked(battle, defeatedMonsters, allyPlayers, outbox);
            HandleOpenWorldBossVictoryLocked(defeatedMonsters, allyPlayers, outbox);
        }
    }

    private string ApplyPostBattleCapturesLocked(ConnectedPlayer player, BattleState battle, List<WorldMonster> defeatedMonsters)
    {
        var notes = new List<string>();

        // 1. Persiste monstros capturados/extraídos durante a batalha (CaptureMonster / Ergam-se!)
        foreach (var cap in battle.CapturedInBattle.Where(c => c.PlayerId == player.Record.Id))
        {
            if (AddOrUpdateCapturedCompanion(player.Record, cap.Companion))
            {
                var verb = cap.Companion.Mode == CaptureMode.Shadow ? "Sombra Extraída" : "Capturado";
                notes.Add($" | {verb}: [{cap.Companion.Name} Nv.{cap.Companion.Level}] ({player.Record.CapturedCompanions.Count}/6)!");
            }
        }

        // 2. Captura / Extração pós-combate automática para Treinador de Bestas e Monarca das Sombras (Necromante)
        var birthScript = ClassScriptRegistry.Default.GetOrNull(player.Record.BirthClassId);
        var specScript = ClassScriptRegistry.Default.GetOrNull(player.Record.SpecializedClassId);
        var autoMode = specScript is { CaptureMode: not CaptureMode.None }
            ? specScript.CaptureMode
            : (birthScript is { CaptureMode: not CaptureMode.None } ? birthScript.CaptureMode : CaptureMode.None);

        if (autoMode != CaptureMode.None && defeatedMonsters.Count > 0 && notes.Count == 0)
        {
            var eligible = defeatedMonsters.FirstOrDefault(m => !m.IsRaidBoss);
            if (eligible is not null)
            {
                // Primeira captura sempre garantida (100%); depois 65% de chance se ainda tiver espaço (<6)
                var chance = player.Record.CapturedCompanions.Count == 0 ? 1.0 : (player.Record.CapturedCompanions.Count < 6 ? 0.65 : 0.25);
                if (_rng.NextDouble() <= chance)
                {
                    var firstSk = eligible.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active);
                    var comp = new CapturedCompanion
                    {
                        Id = $"cap_{eligible.Id}_{CurrentTick}",
                        Name = eligible.Name,
                        Glyph = eligible.Glyph,
                        Level = eligible.Level,
                        Element = firstSk?.Element ?? (autoMode == CaptureMode.Shadow ? ElementType.Shadow : ElementType.Fire),
                        Mode = autoMode,
                        SignatureSkillName = firstSk?.Name ?? (autoMode == CaptureMode.Shadow ? "Corte Sombrio" : "Investida Feral")
                    };
                    if (AddOrUpdateCapturedCompanion(player.Record, comp))
                    {
                        var verb = autoMode == CaptureMode.Shadow ? "Ergam-se! Sombra Extraída" : "Fera Capturada";
                        notes.Add($" | {verb}: [{comp.Name} Nv.{comp.Level}] ({player.Record.CapturedCompanions.Count}/6)!");
                    }
                }
            }
        }

        return string.Concat(notes);
    }

    private static bool AddOrUpdateCapturedCompanion(PlayerRecord record, CapturedCompanion incoming)
    {
        var existing = record.CapturedCompanions.FirstOrDefault(c =>
            c.Name.Equals(incoming.Name, StringComparison.OrdinalIgnoreCase) && c.Mode == incoming.Mode);
        if (existing is not null)
        {
            if (incoming.Level > existing.Level)
            {
                record.CapturedCompanions.Remove(existing);
                record.CapturedCompanions.Add(incoming);
                return true;
            }
            return false;
        }

        record.CapturedCompanions.Add(incoming);
        while (record.CapturedCompanions.Count > 6)
            record.CapturedCompanions.RemoveAt(0);
        return true;
    }

    private int GrantXpLocked(ConnectedPlayer player, int xpGain)
    {
        player.Record.Xp += xpGain;
        var levelsGained = 0;

        while (player.Record.Level < 100 && player.Record.Xp >= StatsCalculator.XpRequiredForNextLevel(player.Record.Level))
        {
            player.Record.Xp -= StatsCalculator.XpRequiredForNextLevel(player.Record.Level);
            player.Record.Level++;
            player.Record.UnspentStatPoints++;
            player.Record.UnspentSkillPoints++;
            levelsGained++;
        }

        if (levelsGained > 0)
        {
            RecalculatePlayerStats(player, clampVitals: false);
            player.Record.Hp = player.Derived.MaxHp;
            player.Record.Mp = player.Derived.MaxMp;
            CheckAndApplyAwakeningMilestonesLocked(player, outbox: null);
            EnsureUpcomingSkillTreeTiersQueuedLocked(player);
        }

        return levelsGained;
    }

    private ItemInstance AcquireDropItemLocked(int enemyLevel, bool forceMinRare = false)
    {
        var bracket = Math.Max(1, ((enemyLevel - 1) / 5) * 5 + 1);
        var rolled = ProceduralItemGenerator.RollLootDrop(enemyLevel, _rng);
        if (forceMinRare && rolled.Rarity < ItemRarity.Raro)
        {
            var pooledForce = _database.TryPopPooledItem(bracket, ItemRarity.Raro);
            _aiDispatcher?.TryEnqueue(new RefillItemPoolJob(bracket, ItemRarity.Raro), $"pool:{bracket}:Raro");
            if (pooledForce is not null)
                return pooledForce;

            rolled = new ItemInstance
            {
                Id = rolled.Id,
                Name = $"Estelar {rolled.Name}",
                Description = "Reliquia forjada em energia de meteoro (Raro+).",
                Slot = rolled.Slot,
                HandRule = rolled.HandRule,
                Rarity = ItemRarity.Raro,
                RequiredLevel = rolled.RequiredLevel,
                BonusAtk = rolled.BonusAtk + 3,
                BonusDef = rolled.BonusDef + 3,
                BonusMatk = rolled.BonusMatk + 3,
                BonusMdef = rolled.BonusMdef + 2,
                BonusHp = rolled.BonusHp + 15,
                BonusMp = rolled.BonusMp + 10,
                BonusStats = rolled.BonusStats,
                GrantedSkill = rolled.GrantedSkill,
                IsIdentified = true
            };
        }

        if (rolled.Rarity >= ItemRarity.Epico)
        {
            // Épico/Lendário nasce como Relíquia Não Identificada para a mecânica [R] Identificar com IA!
            return new ItemInstance
            {
                Id = rolled.Id,
                Name = $"Reliquia Nao Identificada ({rolled.Rarity})",
                Description = "Pressione [R] no inventario para canalizar a identificacao arcana.",
                Slot = rolled.Slot,
                HandRule = rolled.HandRule,
                Rarity = rolled.Rarity,
                RequiredLevel = rolled.RequiredLevel,
                BonusAtk = rolled.BonusAtk,
                BonusDef = rolled.BonusDef,
                BonusMatk = rolled.BonusMatk,
                BonusMdef = rolled.BonusMdef,
                BonusHp = rolled.BonusHp,
                BonusMp = rolled.BonusMp,
                BonusStats = rolled.BonusStats,
                GrantedSkill = null,
                IsIdentified = false
            };
        }

        if (rolled.Rarity == ItemRarity.Raro)
        {
            var pooled = _database.TryPopPooledItem(bracket, ItemRarity.Raro);
            _aiDispatcher?.TryEnqueue(new RefillItemPoolJob(bracket, ItemRarity.Raro), $"pool:{bracket}:Raro");
            if (pooled is not null)
                return pooled;
        }

        return rolled;
    }

    private void EnsureUpcomingSkillTreeTiersQueuedLocked(ConnectedPlayer player)
    {
        if (_aiDispatcher is null)
            return;

        // Pré-gera Tier 2 no Lv 16 (e Tier 3 Lv 36, Tier 4 Lv 56, Tier 5 Lv 76)
        int[] thresholds = [16, 36, 56, 76];
        for (var i = 0; i < thresholds.Length; i++)
        {
            var tier = i + 2;
            if (player.Record.Level < thresholds[i])
                break;

            QueueTierIfMissingLocked(player, player.Record.BirthClassId, tier);
            if (!player.Record.BirthClassId.Equals(player.Record.SpecializedClassId, StringComparison.OrdinalIgnoreCase))
            {
                QueueTierIfMissingLocked(player, player.Record.SpecializedClassId, tier);
            }
        }
    }

    private void QueueTierIfMissingLocked(ConnectedPlayer player, string classId, int tier)
    {
        if (player.CustomTreeNodes.Any(n => n.ClassId.Equals(classId, StringComparison.OrdinalIgnoreCase) && n.Tier == tier))
            return;

        var cls = _classes.GetRequired(classId);
        var prevTierNodes = player.CustomTreeNodes
            .Where(n => n.ClassId.Equals(classId, StringComparison.OrdinalIgnoreCase) && n.Tier == tier - 1)
            .ToList();
        var parentId = prevTierNodes.FirstOrDefault()?.NodeId ?? cls.StarterTree.FirstOrDefault()?.NodeId;

        var job = new GenerateSkillTreeTierJob(
            player.Record.Id,
            classId,
            player.Record.BirthClassId,
            player.Record.SpecializedClassId,
            tier,
            parentId);
        _aiDispatcher?.TryEnqueue(job, $"tree:{player.Record.Id}:{classId}:t{tier}");
    }

    private static void RecalculatePlayerStats(ConnectedPlayer player, bool clampVitals)
    {
        var bonus = player.Record.Equipment.AggregateBonuses();
        player.TotalStats = player.Record.Stats.Add(bonus.Stats);
        player.Derived = StatsCalculator.CalculateDerived(player.Record.Level, player.Record.Stats, player.Record.Equipment);

        if (clampVitals)
        {
            player.Record.Hp = Math.Clamp(player.Record.Hp, 0, player.Derived.MaxHp);
            player.Record.Mp = Math.Clamp(player.Record.Mp, 0, player.Derived.MaxMp);
        }
    }

    private List<SkillTreeNode> GetPlayerClassTreeNodes(ConnectedPlayer player)
    {
        if (player.CachedUnifiedTreeNodes is { Count: > 0 })
            return player.CachedUnifiedTreeNodes;

        var birth = _classes.GetRequired(player.Record.BirthClassId);
        var spec = _classes.GetRequired(player.Record.SpecializedClassId);

        // v6.0: Árvore Radial Unificada de 145 nós (Anel 0 Centro + 6 Rotas × 22 nós + 12 Pontes de Sinergia)
        player.Record.Individuality ??= CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, player.Record.Id);
        var nodes = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, player.Record.Individuality, player.Record.Id);

        // Sobrescreve in-place nós refinados pela IA em 2 passos ou sintonizados pela Árvore Viva (Adaptive Apex)
        foreach (var custom in player.CustomTreeNodes)
        {
            var existingIdx = nodes.FindIndex(n => n.NodeId.Equals(custom.NodeId, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
            {
                nodes[existingIdx] = custom;
            }
        }

        player.CachedUnifiedTreeNodes = nodes;
        return nodes;
    }

    private List<SkillDefinition> ResolveActiveAndPassiveSkills(ConnectedPlayer player)
    {
        var list = new List<SkillDefinition>();
        var nodes = GetPlayerClassTreeNodes(player);
        var equippedActives = new HashSet<string>(player.Record.EquippedActiveSkillIds, StringComparer.OrdinalIgnoreCase);
        var activeAdded = 0;

        // 1. Todas as passivas desbloqueadas ficam sempre ativas; ativas respeitam o deck equipado (máx. 10!)
        foreach (var node in nodes)
        {
            var rank = player.Record.SkillNodeRanks.TryGetValue(node.NodeId, out var r)
                ? r
                : (player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase) ? 1 : 0);

            if (rank <= 0)
                continue;

            var scaled = SkillRankScaler.ScaleForRank(node.Skill, rank);
            if (scaled.Kind == SkillKind.Passive)
            {
                list.Add(scaled);
            }
            else if (equippedActives.Contains(scaled.Id) && activeAdded < MaxEquippedActiveSkills)
            {
                list.Add(scaled);
                activeAdded++;
            }
        }

        // 2. Habilidades concedidas por itens equipados (passivas sempre; ativas até o limite de 10 se houver vaga ou se equipadas)
        var equipBonus = player.Record.Equipment.AggregateBonuses();
        foreach (var eqSkill in equipBonus.Skills)
        {
            if (eqSkill.Kind == SkillKind.Passive)
            {
                list.Add(eqSkill);
            }
            else if ((equippedActives.Contains(eqSkill.Id) || activeAdded < MaxEquippedActiveSkills) && activeAdded < MaxEquippedActiveSkills)
            {
                list.Add(eqSkill);
                activeAdded++;
            }
        }

        return list;
    }

    private CombatantState CreatePlayerCombatant(ConnectedPlayer player, double initialAtb, CombatantSide side = CombatantSide.Allies)
    {
        var specClass = _classes.GetRequired(player.Record.SpecializedClassId);
        var combatant = new CombatantState
        {
            Id = player.Record.Id,
            Name = player.Record.Name,
            Glyph = '@',
            ClassId = player.Record.SpecializedClassId,
            BirthClassId = player.Record.BirthClassId,
            SpecializedClassId = player.Record.SpecializedClassId,
            IsPlayer = true,
            IsInSubterraneanZone = player.Record.Z < 0 || player.InstanceId is not null,
            ResourceName = string.IsNullOrWhiteSpace(specClass.ResourceName) ? "Energia" : specClass.ResourceName,
            Side = side,
            Level = player.Record.Level,
            Stats = player.TotalStats,
            Derived = player.Derived,
            Hp = player.Record.Hp,
            MaxHp = player.Derived.MaxHp,
            Mp = player.Record.Mp,
            MaxMp = player.Derived.MaxMp,
            Atb = initialAtb,
            Innate = player.Record.Individuality,
            VisualSignature = PaperdollPalettes.BuildSignature(player.Record.SpecializedClassId, player.Record.Appearance, player.Record.Equipment.Equipped)
        };
        combatant.BuildVows.AddRange(player.Record.ActiveBuildVows);
        combatant.CapturedCompanions.AddRange(player.Record.CapturedCompanions);
        combatant.Skills.AddRange(ResolveActiveAndPassiveSkills(player));
        foreach (var item in player.Record.Inventory.Where(i => i.IsConsumable))
        {
            combatant.BattleConsumables.Add(new BattleConsumableDto(
                item.Id,
                item.Name,
                item.Description,
                item.RestoreHp,
                item.RestoreMp,
                item.CleanseDebuffs,
                item.BombDamage,
                item.BombElement));
        }
        return combatant;
    }

    private void SpawnInitialMonsters()
    {
        // Distribui criaturas nativas por TODOS os 17 biomas selvagens/PvP do mundo infinito!
        (BiomeType Biome, int Count)[] regionalQuotas =
        [
            (BiomeType.Plains, 15),
            (BiomeType.CherryBlossom, 12),
            (BiomeType.Forest, 12),
            (BiomeType.MushroomGrove, 10),
            (BiomeType.Swamp, 10),
            (BiomeType.Savanna, 10),
            (BiomeType.Jungle, 10),
            (BiomeType.Desert, 10),
            (BiomeType.CursedGraveyard, 9),
            (BiomeType.Tundra, 9),
            (BiomeType.FrozenPeaks, 8),
            (BiomeType.CrystalCavern, 8),
            (BiomeType.Volcano, 8),
            (BiomeType.Ashlands, 8),
            (BiomeType.ArcaneRuins, 7),
            (BiomeType.CorruptedAbyss, 7),
            (BiomeType.PvpFrontier, 6)
        ];

        foreach (var (biome, count) in regionalQuotas)
        {
            for (var i = 0; i < count; i++)
            {
                SpawnMonsterInBiomeLocked(biome);
            }
        }
    }

    private void SpawnMonsterLocked()
    {
        BiomeType[] wildBiomes =
        [
            BiomeType.Plains, BiomeType.CherryBlossom, BiomeType.Forest,
            BiomeType.MushroomGrove, BiomeType.Swamp, BiomeType.Savanna,
            BiomeType.Jungle, BiomeType.Desert, BiomeType.CursedGraveyard,
            BiomeType.Tundra, BiomeType.FrozenPeaks, BiomeType.CrystalCavern,
            BiomeType.Volcano, BiomeType.Ashlands, BiomeType.ArcaneRuins,
            BiomeType.CorruptedAbyss, BiomeType.PvpFrontier
        ];
        var chosenBiome = wildBiomes[_rng.Next(wildBiomes.Length)];
        SpawnMonsterInBiomeLocked(chosenBiome);
    }

    private void SpawnMonsterInBiomeLocked(BiomeType targetBiome)
    {
        var pos = Map.FindRandomWalkableInBiome(targetBiome, _rng);
        SpawnMonsterAtPosLocked(pos);
    }

    public const int LowLevelAggroIgnoreMargin = 8;

    /// <summary>
    /// Inimigos comuns com nível muito abaixo do jogador (diferença >= 8 níveis) ficam intimidados
    /// e não tentam perseguir nem iniciar combate por conta própria (Chefes e Guardiões de Baú ainda defendem seu posto).
    /// </summary>
    public static bool ShouldMonsterIgnorePlayerByLevel(
        int monsterLevel,
        int playerLevel,
        bool isDungeonOrRaidBoss,
        bool isChestGuard)
    {
        if (isDungeonOrRaidBoss || isChestGuard)
            return false;
        return playerLevel >= monsterLevel + LowLevelAggroIgnoreMargin;
    }

    private void StepMonstersAiLocked(List<OutboundMessage> outbox)
    {
        var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };

        foreach (var monster in _monsters.Values.ToList())
        {
            if (monster.InBattleId is not null || monster.Hp <= 0)
                continue;

            WorldInstance? inst = monster.InstanceId is not null && _instances.TryGetValue(monster.InstanceId, out var foundInst)
                ? foundInst
                : null;

            // 1. Monstros AGRESSIVOS caçam jogadores próximos fora de Cidades Seguras e atacam por conta própria!
            if (monster.IsAggressive && monster.AggroRadius > 0 && CurrentTick >= monster.AggroCooldownUntilTick)
            {
                var mPos = new GridPos(monster.X, monster.Y);
                ConnectedPlayer? targetPlayer = null;
                var bestDist = int.MaxValue;

                foreach (var p in _players.Values)
                {
                    if (p.IsDisconnected || p.InBattleId is not null || p.PendingDeath is not null || p.InstanceId != monster.InstanceId || p.Record.Hp <= 0 || CurrentTick < p.PostBattleSafeUntilTick)
                        continue;

                    if (inst is null && p.Record.Z != monster.Z)
                        continue;

                    if (inst is null && Map.GetZoneType(p.Record.X, p.Record.Y, p.Record.Z) == ZoneType.SafeTown)
                        continue;

                    // Inimigos muito abaixo do nível do jogador não tentam atacá-lo por conta própria!
                    if (ShouldMonsterIgnorePlayerByLevel(monster.Level, p.Record.Level, monster.IsDungeonBoss || monster.IsRaidBoss, monster.GuardedChestPos.HasValue))
                        continue;

                    // Furtividade ativa (Manto de Furtividade / Bomba de Fumaça / Isca / Passo Relâmpago) torna o jogador invisível contra monstros!
                    if (CurrentTick < p.StealthUntilTick)
                        continue;

                    var pMods = GetPlayerWorldModifiersLocked(p);
                    var effectiveAggro = Math.Max(1, (int)Math.Round(monster.AggroRadius * pMods.AggroRadiusMultiplier));
                    var dist = WorldMonsterFootprint.DistanceToTile(monster.X, monster.Y, monster.EffectiveFootprintW, monster.EffectiveFootprintH, p.Record.X, p.Record.Y);
                    if (dist <= effectiveAggro && dist < bestDist)
                    {
                        // Guardiões de Baú não abandonam o baú longe demais!
                        if (monster.GuardedChestPos is { } chestPos &&
                            chestPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)) > monster.AggroRadius + 2)
                        {
                            continue;
                        }

                        bestDist = dist;
                        targetPlayer = p;
                    }
                }

                if (targetPlayer is not null)
                {
                    if (bestDist <= 1)
                    {
                        outbox.Add(new OutboundMessage(
                            targetPlayer.Record.Id,
                            new LogMessage("combat", $"[EMBOSCADA!] {monster.Name} (Nv.{monster.Level}) atacou você por conta própria!")));
                        StartMonsterBattleLocked(targetPlayer, monster, outbox);
                        continue;
                    }

                    // Dá 1 passo inteligente em direção ao jogador (sem entrar em Cidade Segura!)
                    var stepDx = Math.Sign(targetPlayer.Record.X - monster.X);
                    var stepDy = Math.Sign(targetPlayer.Record.Y - monster.Y);
                    (int Dx, int Dy)[] candidates = Math.Abs(targetPlayer.Record.X - monster.X) >= Math.Abs(targetPlayer.Record.Y - monster.Y)
                        ? [(stepDx, 0), (0, stepDy)]
                        : [(0, stepDy), (stepDx, 0)];

                    foreach (var (dx, dy) in candidates)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var nx = monster.X + dx;
                        var ny = monster.Y + dy;
                        if (CanMonsterStepTo(monster, inst, nx, ny))
                        {
                            monster.X = nx;
                            monster.Y = ny;
                            break;
                        }
                    }

                    // Se alcançou alcance de ataque após o passo, inicia batalha imediatamente!
                    if (WorldMonsterFootprint.DistanceToTile(monster.X, monster.Y, monster.EffectiveFootprintW, monster.EffectiveFootprintH, targetPlayer.Record.X, targetPlayer.Record.Y) <= 1)
                    {
                        outbox.Add(new OutboundMessage(
                            targetPlayer.Record.Id,
                            new LogMessage("combat", $"[EMBOSCADA!] {monster.Name} (Nv.{monster.Level}) alcançou você e iniciou combate!")));
                        StartMonsterBattleLocked(targetPlayer, monster, outbox);
                    }
                    continue;
                }
            }

            // 2. Patrulha / movimentação ambiente (Guardiões de Baú e Chefes mantêm-se próximos ao posto)
            if (monster.IsRaidBoss || monster.IsDungeonBoss)
                continue;

            var wanderChance = monster.GuardedChestPos.HasValue ? 0.20 : 0.30;
            if (_rng.NextDouble() > wanderChance)
                continue;

            var (wdx, wdy) = dirs[_rng.Next(dirs.Length)];
            var wx = monster.X + wdx;
            var wy = monster.Y + wdy;
            var maxLeash = monster.GuardedChestPos.HasValue ? 2 : 8;
            if (new GridPos(wx, wy).ManhattanDistance(new GridPos(monster.HomeX, monster.HomeY)) <= maxLeash &&
                CanMonsterStepTo(monster, inst, wx, wy))
            {
                // Monstros de Hunt patrulham estritamente dentro da própria área de farm (estilo Tibia)!
                if (inst is null && monster.WorldEventId is null && monster.EnemyVillageId is null && !monster.GuardedChestPos.HasValue)
                {
                    var homeHuntId = Map.GetHuntZoneAt(monster.HomeX, monster.HomeY, monster.Z)?.HuntId;
                    var nextHuntId = Map.GetHuntZoneAt(wx, wy, monster.Z)?.HuntId;
                    if (homeHuntId is not null && !string.Equals(homeHuntId, nextHuntId, StringComparison.Ordinal))
                        continue;
                }

                monster.X = wx;
                monster.Y = wy;
            }
        }
    }

    private bool CanMonsterStepTo(WorldMonster monster, WorldInstance? inst, int x, int y)
    {
        var (minX, minY, maxX, maxY) = WorldMonsterFootprint.GetBounds(x, y, monster.EffectiveFootprintW, monster.EffectiveFootprintH);
        for (var ty = minY; ty <= maxY; ty++)
        {
            for (var tx = minX; tx <= maxX; tx++)
            {
                if (inst is not null)
                {
                    var tile = inst.GetTile(tx, ty);
                    if (!inst.IsWalkable(tx, ty) || tile == TileType.DungeonPortal || tile == TileType.TreasureChest)
                        return false;
                }
                else
                {
                    var worldTile = Map.GetTile(tx, ty, monster.Z);
                    if (!Map.IsWalkable(tx, ty, monster.Z) ||
                        WorldDecorCatalog.IsTileBlockedByDecor((gx, gy) => Map.GetTile(gx, gy, monster.Z), tx, ty, monster.Z) ||
                        Map.GetZoneType(tx, ty, monster.Z) == ZoneType.SafeTown ||
                        worldTile is TileType.DungeonPortal or TileType.StairsUp or TileType.StairsDown or TileType.TreasureChest)
                    {
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private CharacterSheetMessage BuildCharacterSheetLocked(ConnectedPlayer player)
    {
        var birth = _classes.GetRequired(player.Record.BirthClassId);
        var spec = _classes.GetRequired(player.Record.SpecializedClassId);

        return new CharacterSheetMessage(
            player.Record.Id,
            player.Record.Name,
            player.Record.Level,
            player.Record.Xp,
            StatsCalculator.XpRequiredForNextLevel(player.Record.Level),
            player.Record.UnspentStatPoints,
            player.Record.UnspentSkillPoints,
            birth.Id,
            birth.Name,
            spec.Id,
            spec.Name,
            birth.Id.Equals(spec.Id, StringComparison.OrdinalIgnoreCase),
            player.Record.Stats,
            player.TotalStats,
            player.Derived,
            new Dictionary<EquipmentSlot, ItemInstance>(player.Record.Equipment.Equipped),
            new List<ItemInstance>(player.Record.Inventory),
            GetPlayerClassTreeNodes(player),
            new List<string>(player.Record.UnlockedNodeIds),
            player.Record.Gold,
            new Dictionary<string, int>(player.Record.SkillNodeRanks, StringComparer.OrdinalIgnoreCase),
            new List<string>(player.Record.EquippedActiveSkillIds),
            new List<CapturedCompanion>(player.Record.CapturedCompanions),
            player.Record.Individuality,
            new List<BuildBindingVowId>(player.Record.ActiveBuildVows),
            player.Record.RespecCount,
            ComputeRespecGoldCost(player.Record.RespecCount));
    }

    private WorldSnapshotMessage BuildWorldSnapshotLocked(ConnectedPlayer viewer)
    {
        var viewerInstId = viewer.InstanceId;
        WorldInstance? inst = viewerInstId is not null && _instances.TryGetValue(viewerInstId, out var foundInst) ? foundInst : null;

        var viewerZ = viewer.Record.Z;
        // Replicação por Área de Interesse (AOI): isola entidades por instância e por andar de elevação Z (tipo Tibia!)
        var players = _players.Values
            .Where(p => p.InstanceId == viewerInstId && (viewerInstId is not null || p.Record.Z == viewerZ))
            .Select(p => p.ToSummary(_classes, GetRemainingCombatLockSecondsLocked(p)))
            .ToList();
        var monsters = _monsters.Values
            .Where(m => m.InstanceId == viewerInstId && m.Hp > 0 &&
                        (viewerInstId is not null ||
                         (m.Z == viewerZ && Math.Abs(m.X - viewer.Record.X) <= 220 && Math.Abs(m.Y - viewer.Record.Y) <= 220)))
            .Select(m => m.ToSummary())
            .ToList();
        var battles = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing && b.InstanceId == viewerInstId && (viewerInstId is not null || b.OriginZ == viewerZ))
            .Select(b => new BattleMarkerDto(
                b.BattleId,
                b.OriginX,
                b.OriginY,
                b.Combatants.Count(c => c.Side == CombatantSide.Allies && c.IsAlive),
                b.Combatants.Count(c => c.Side == CombatantSide.Enemies && c.IsAlive),
                b.IsPvp,
                b.OriginZ))
            .ToList();

        var npcs = viewerInstId is null
            ? _npcs.Values.Where(n => n.Z == viewerZ).Select(n => n.ToSummary(hasQuestAvailable: n.AllowedActions.Contains("offer_quest"))).ToList()
            : [];

        var nowUtc = DateTimeOffset.UtcNow;
        var corpses = viewerInstId is null
            ? _corpses.Values
                .Where(c => c.ExpiresAtUtc > nowUtc && c.Z == viewerZ)
                .Select(c => new CorpseSummaryDto(
                    c.CorpseId,
                    c.OwnerName,
                    c.X,
                    c.Y,
                    c.Gold,
                    c.Items.Count,
                    c.PriorityKillerId,
                    c.PriorityUntilUtc.HasValue && c.PriorityUntilUtc.Value > nowUtc
                        ? (int)Math.Ceiling((c.PriorityUntilUtc.Value - nowUtc).TotalSeconds)
                        : 0,
                    (int)Math.Ceiling((c.ExpiresAtUtc - nowUtc).TotalSeconds),
                    c.Z))
                .ToList()
            : [];

        var selfCombatLock = GetRemainingCombatLockSecondsLocked(viewer);
        var zoneName = inst?.Name ?? Map.GetRegionNameAt(viewer.Record.X, viewer.Record.Y, viewerZ);
        var zoneType = inst is not null ? ZoneType.WildPve : Map.GetZoneType(viewer.Record.X, viewer.Record.Y, viewerZ);
        var biome = inst?.ThemeBiome ?? Map.GetBiome(viewer.Record.X, viewer.Record.Y, viewerZ);

        int vpOriginX = 0;
        int vpOriginY = 0;
        string[]? vpTileRows = null;
        string[]? vpBiomeRows = null;
        string[]? vpBelowTileRows = null;
        var vpDeltaUnchanged = false;
        if (inst is null)
        {
            const int vpW = 52;
            const int vpH = 40;
            vpOriginX = viewer.Record.X - (vpW / 2);
            vpOriginY = viewer.Record.Y - (vpH / 2);
            var curRevision = Map.TileRevision;
            if (viewer.LastSentViewportOriginX == vpOriginX &&
                viewer.LastSentViewportOriginY == vpOriginY &&
                viewer.LastSentViewportZ == viewerZ &&
                viewer.LastSentViewportRevision == curRevision &&
                viewer.LastSentViewportInstanceId is null)
            {
                vpDeltaUnchanged = true;
            }
            else
            {
                (vpOriginX, vpOriginY, vpTileRows, vpBiomeRows) = Map.GetViewportTilesAndBiomes(viewer.Record.X, viewer.Record.Y, viewWidth: vpW, viewHeight: vpH, z: viewerZ);
                if (viewerZ > 0)
                {
                    (_, _, vpBelowTileRows, _) = Map.GetViewportTilesAndBiomes(viewer.Record.X, viewer.Record.Y, viewWidth: vpW, viewHeight: vpH, z: viewerZ - 1);
                }
                viewer.LastSentViewportOriginX = vpOriginX;
                viewer.LastSentViewportOriginY = vpOriginY;
                viewer.LastSentViewportZ = viewerZ;
                viewer.LastSentViewportRevision = curRevision;
                viewer.LastSentViewportInstanceId = null;
            }
        }
        else
        {
            viewer.LastSentViewportInstanceId = viewerInstId;
        }

        var nearbyStructure = inst is null ? Map.Structures.FindStructureAt(viewer.Record.X, viewer.Record.Y, viewerZ)?.Name : null;
        var viewerMods = GetPlayerWorldModifiersLocked(viewer);
        var radarFlags = viewerMods.RadarFlags | (CurrentTick < viewer.TemporaryRadarUntilTick ? viewer.TemporaryRadarFlags : WorldRadarFlags.None);
        var radarRad = Math.Max(viewerMods.RadarRadius, CurrentTick < viewer.TemporaryRadarUntilTick ? viewer.TemporaryRadarRadius : 0);
        var radarPings = radarFlags != WorldRadarFlags.None ? BuildRadarPingsLocked(viewer, radarRad, radarFlags) : null;
        var slot0Mech = WorldClassMechanicRegistry.GetOrNull(viewer.Record.BirthClassId);
        var slot1Mech = WorldClassMechanicRegistry.GetOrNull(viewer.Record.SpecializedClassId);
        var slot0Cd = CurrentTick < viewer.FieldSlot0CooldownUntilTick ? Math.Max(1, (int)Math.Ceiling((viewer.FieldSlot0CooldownUntilTick - CurrentTick) / 20.0)) : 0;
        var slot1Cd = CurrentTick < viewer.FieldSlot1CooldownUntilTick ? Math.Max(1, (int)Math.Ceiling((viewer.FieldSlot1CooldownUntilTick - CurrentTick) / 20.0)) : 0;

        var atmo = WorldClockAndWeather.Compute(CurrentTick, biome, viewerZ, Map.Seed);

        return new WorldSnapshotMessage(
            CurrentTick,
            zoneName,
            zoneType,
            biome,
            viewer.ToSummary(_classes, selfCombatLock),
            viewer.TotalStats,
            viewer.Record.Xp,
            StatsCalculator.XpRequiredForNextLevel(viewer.Record.Level),
            viewer.Record.UnspentStatPoints,
            viewer.Record.UnspentSkillPoints,
            players,
            monsters,
            battles,
            viewer.Record.Gold,
            selfCombatLock,
            npcs,
            corpses,
            viewerInstId is null ? _activeWorldEvent?.ToSummary(CurrentTick) : null,
            inst is not null ? BuildInstanceSummaryLocked(inst) : null,
            vpOriginX,
            vpOriginY,
            vpTileRows,
            viewerZ,
            BuildDiscoveredWaystoneDtosLocked(viewer),
            IsNearAnyWaystoneLocked(viewer),
            nearbyStructure,
            viewer.PendingDeath,
            vpBiomeRows,
            radarPings,
            CurrentTick < viewer.StealthUntilTick,
            slot0Cd,
            slot1Cd,
            slot0Mech?.FieldAbilityName,
            slot1Mech?.FieldAbilityName,
            viewerMods.ClearSubsoilVignette,
            vpDeltaUnchanged,
            atmo.TimePhase,
            atmo.Hour24,
            atmo.Weather,
            vpBelowTileRows);
    }

    private void BroadcastLogLocked(List<OutboundMessage> outbox, string category, string text, string? excludePlayerId = null)
    {
        var msg = new LogMessage(category, text);
        foreach (var pId in _players.Keys)
        {
            if (pId == excludePlayerId)
                continue;
            outbox.Add(new OutboundMessage(pId, msg));
        }
    }

    private static string SanitizeName(string rawName)
    {
        var filtered = new string(rawName.Trim().Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ').ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(filtered))
            return "Viajante";
        return filtered.Length > 18 ? filtered[..18] : filtered;
    }
}
