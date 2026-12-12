using System.Collections.Concurrent;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.AI;
using Slopia.Server.Persistence;

namespace Slopia.Server.World;

public sealed class ConnectedPlayer
{
    public required PlayerRecord Record { get; init; }
    public DerivedStats Derived { get; set; } = StatsCalculator.CalculateDerived(1, PrimaryStats.CreateDefaultLevel1());
    public PrimaryStats TotalStats { get; set; } = PrimaryStats.CreateDefaultLevel1();
    public List<SkillTreeNode> CustomTreeNodes { get; } = [];
    public string? InBattleId { get; set; }
    public string? PartyId { get; set; }
    public string? InstanceId { get; set; }
    public GridPos ReturnOverworldPos { get; set; }
    public long CombatLockUntilTick { get; set; }
    public long PostBattleSafeUntilTick { get; set; }
    public bool IsDisconnected { get; set; }
    public ZoneType LastZoneType { get; set; } = ZoneType.SafeTown;
    public BiomeType LastBiome { get; set; } = BiomeType.Town;
    public long LastMoveTick { get; set; }
    public bool IsDirty { get; set; } = true;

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
        Record.Hp > 0,
        classes.GetRequired(Record.BirthClassId).Name,
        classes.GetRequired(Record.SpecializedClassId).Name,
        Record.Gold,
        combatLockSeconds,
        PartyId,
        IsDisconnected);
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
    public List<BossPhaseScript> BossPhaseScripts { get; init; } = [];
    public string? WorldEventId { get; init; }
    public WorldEventType EventType { get; init; } = WorldEventType.None;
    public bool GuaranteedRarePlusDrop { get; init; }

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
        GuardedChestPos.HasValue);
}

public readonly record struct OutboundMessage(string PlayerId, ServerMessage Message);

/// <summary>
/// Simulação autoritativa do mundo (20 ticks/s) — Fases 1–4:
/// Núcleo RPG FF7 + BTA + IA Local Assíncrona + Mundo Vivo (NPCs, Economia, World Director, Social & PvP Tibia).
/// </summary>
public sealed partial class WorldSimulation
{
    private const int TargetMonsterCount = 90;
    private const int MonsterRespawnIntervalTicks = 80;  // 4s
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
        int worldEventIntervalTicks = 18000) // ~15 minutos (eventos esporádicos!)
    {
        _database = database;
        _classes = classes;
        _aiDispatcher = aiDispatcher;
        _pvpConfig = pvpConfig ?? PvpBalanceConfig.LoadDefault();
        _worldEventIntervalTicks = worldEventIntervalTicks;
        Map = new ProceduralMapGenerator(mapSeed);
        _rng = rngSeed.HasValue ? new Random(rngSeed.Value) : new Random();
        _nextWorldEventTick = ComputeSporadicNextEventDelay(worldEventIntervalTicks);

        InitializeNpcsAndEconomyLocked();
        foreach (var corpse in _database.LoadActiveCorpses(DateTimeOffset.UtcNow))
        {
            _corpses[corpse.CorpseId] = corpse;
        }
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
        string? specializedClassId = null)
    {
        var (player, outbox, error, _) = ConnectPlayerCore(rawName, password: null, specializedClassId, requirePassword: false);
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
        string? specializedClassId = null) =>
        ConnectPlayerCore(rawName, password, specializedClassId, requirePassword: true);

    private (ConnectedPlayer? Player, List<OutboundMessage> InitialMessages, string? Error, bool ReplacedExistingSession) ConnectPlayerCore(
        string rawName,
        string? password,
        string? specializedClassId,
        bool requirePassword)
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
                requirePassword);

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
                new LogMessage("system", $"{accountHint} {record.Name} | Classes: {synergyLabel}. [E] Interagir, [I] Itens, [C] Ficha, [K] Skills, [P] Social, [M] Masmorras, [H] Chat, [F9] Som.")));

            var raidProgress = _database.LoadPlayerRaidProgress(record.Id);
            outbox.Add(new OutboundMessage(record.Id, new InstanceStateMessage(null, Map.Width, Map.Height, null, raidProgress)));

            if (_activeWorldEvent is not null)
            {
                var evSum = _activeWorldEvent.ToSummary(CurrentTick);
                outbox.Add(new OutboundMessage(record.Id, new WorldEventBannerMessage(evSum, $"[EVENTO ATIVO] {evSum.Title}")));
            }

            BroadcastLogLocked(outbox, "system", $"{record.Name} ({specName}) entrou em {Map.ZoneName}.", excludePlayerId: record.Id);
            outbox.Add(new OutboundMessage(record.Id, BuildCharacterSheetLocked(player)));
            outbox.Add(new OutboundMessage(record.Id, BuildWorldSnapshotLocked(player)));
            if (player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var ongoing))
            {
                outbox.Add(new OutboundMessage(record.Id, new BattleStateMessage(ongoing.ToSnapshot())));
            }

            return (player, outbox, null, replacedExisting);
        }
    }

    private ConnectedPlayer CreateConnectedPlayerLocked(PlayerRecord record)
    {
        if (!Map.IsWalkable(record.X, record.Y))
        {
            record.X = Map.TownSpawn.X;
            record.Y = Map.TownSpawn.Y;
        }

        var player = new ConnectedPlayer
        {
            Record = record,
            LastZoneType = Map.GetZoneType(record.X, record.Y),
            LastBiome = Map.GetBiome(record.X, record.Y)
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
            AdvanceBattlesLocked(outbox);
            ProcessDisconnectedCombatLockedPlayersLocked(outbox);

            if (CurrentTick % SnapshotBroadcastIntervalTicks == 0)
            {
                foreach (var player in _players.Values)
                {
                    if (player.IsDisconnected) continue;

                    outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldSnapshotLocked(player)));

                    if (player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var battle))
                    {
                        outbox.Add(new OutboundMessage(player.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
                    }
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
                            IsIdentified = true
                        };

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
        player.Record.UnspentSkillPoints--;
        player.Record.SkillNodeRanks[node.NodeId] = nextRank;
        if (!player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase))
        {
            player.Record.UnlockedNodeIds.Add(node.NodeId);
        }

        var equipNote = "";
        if (nextRank == 1 && node.Skill.Kind == SkillKind.Active)
        {
            if (!player.Record.EquippedActiveSkillIds.Contains(node.Skill.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (player.Record.EquippedActiveSkillIds.Count < MaxEquippedActiveSkills)
                {
                    player.Record.EquippedActiveSkillIds.Add(node.Skill.Id);
                    equipNote = $" [Equipada {player.Record.EquippedActiveSkillIds.Count}/{MaxEquippedActiveSkills}]";
                }
                else
                {
                    equipNote = $" (Limite {MaxEquippedActiveSkills}/{MaxEquippedActiveSkills} ativas — troque no menu [K]!)";
                }
            }
        }

        _database.SavePlayer(player.Record);

        var verb = nextRank == 1 ? "desbloqueada" : "evoluída";
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Habilidade {verb}: [{node.Skill.Name}] (Nível {nextRank}/{node.MaxRank}){equipNote}")));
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

        if (player.Record.EquippedActiveSkillIds.Count >= MaxEquippedActiveSkills)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Limite máximo de {MaxEquippedActiveSkills} habilidades ativas equipadas! Desequipe uma antes.")));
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

    private void HandleMoveLocked(ConnectedPlayer player, int dx, int dy, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
            return;

        if (CurrentTick - player.LastMoveTick < 2)
            return;

        var stepX = Math.Clamp(dx, -1, 1);
        var stepY = Math.Clamp(dy, -1, 1);
        if (stepX == 0 && stepY == 0)
            return;

        var targetX = player.Record.X + stepX;
        var targetY = player.Record.Y + stepY;

        if (player.InstanceId is not null && _instances.TryGetValue(player.InstanceId, out var inst))
        {
            if (!inst.IsWalkable(targetX, targetY))
                return;

            player.Record.X = targetX;
            player.Record.Y = targetY;
            player.LastMoveTick = CurrentTick;
            player.IsDirty = true;
            HandleInstanceTileEffectsAfterMoveLocked(player, inst, outbox);
            return;
        }

        if (!Map.IsWalkable(targetX, targetY))
            return;

        player.Record.X = targetX;
        player.Record.Y = targetY;
        player.LastMoveTick = CurrentTick;
        player.IsDirty = true;

        var newBiome = Map.GetBiome(targetX, targetY);
        var newZone = Map.GetZoneType(targetX, targetY);
        if (newBiome != player.LastBiome || newZone != player.LastZoneType)
        {
            player.LastBiome = newBiome;
            player.LastZoneType = newZone;
            var label = Map.GetRegionNameAt(targetX, targetY);
            var category = newZone == ZoneType.OpenPvp ? "pvp" : "system";
            var extra = newZone == ZoneType.OpenPvp
                ? $" (ATENCAO: PvP Aberto! Trava de Combate {_pvpConfig.CombatLockSeconds}s + risco de perda parcial de itens/ouro!)"
                : "";
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage(category, $"Região: {label}{extra}")));
        }
    }

    private void HandleInteractLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
            return;

        var playerPos = new GridPos(player.Record.X, player.Record.Y);

        // 0. Se estiver dentro de uma Masmorra ou Raid: trata Portal de Saída [O] e Baú [$]
        if (player.InstanceId is not null && _instances.TryGetValue(player.InstanceId, out var activeInst))
        {
            if (TryHandleInstanceInteractLocked(player, activeInst, outbox))
                return;
        }

        // 1. Saquear Corpse Container (%) próximo (apenas Overworld)
        if (player.InstanceId is null)
        {
            var nearbyCorpse = _corpses.Values
                .OrderBy(c => playerPos.ManhattanDistance(new GridPos(c.X, c.Y)))
                .FirstOrDefault(c => playerPos.ManhattanDistance(new GridPos(c.X, c.Y)) <= 2);

            if (nearbyCorpse is not null)
            {
                HandleLootCorpseLocked(player, nearbyCorpse.CorpseId, outbox);
                return;
            }
        }

        // 2. Monstro colado (dist <= 1) na mesma instância/overworld tem prioridade sobre NPCs de evento
        if (player.InstanceId is not null || Map.GetZoneType(player.Record.X, player.Record.Y) != ZoneType.SafeTown)
        {
            var immediateMonster = _monsters.Values
                .Where(m => m.InstanceId == player.InstanceId && m.InBattleId is null && m.Hp > 0)
                .OrderBy(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)))
                .FirstOrDefault(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)) <= 1);

            if (immediateMonster is not null)
            {
                StartMonsterBattleLocked(player, immediateMonster, outbox);
                return;
            }
        }

        // 3. Conversar/abrir loja de NPC próximo (apenas Overworld)
        if (player.InstanceId is null)
        {
            var nearbyNpc = _npcs.Values
                .OrderBy(n => playerPos.ManhattanDistance(new GridPos(n.X, n.Y)))
                .FirstOrDefault(n => playerPos.ManhattanDistance(new GridPos(n.X, n.Y)) <= 2);

            if (nearbyNpc is not null)
            {
                OpenNpcDialogLocked(player, nearbyNpc, outbox);
                return;
            }
        }

        // 4. Entrar em batalha PvE/Raid visível próxima na MESMA instância para auxiliar!
        var nearbyBattle = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing && !b.IsPvp && b.InstanceId == player.InstanceId)
            .OrderBy(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)))
            .FirstOrDefault(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)) <= 12);

        if (nearbyBattle is not null)
        {
            HandleJoinBattleLocked(player, nearbyBattle.BattleId, outbox);
            return;
        }

        // 5. Iniciar combate PvE/Boss contra monstro próximo na mesma instância
        var nearbyMonster = _monsters.Values
            .Where(m => m.InstanceId == player.InstanceId && m.InBattleId is null && m.Hp > 0)
            .OrderBy(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)))
            .FirstOrDefault(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)) <= 2);

        if (nearbyMonster is not null)
        {
            StartMonsterBattleLocked(player, nearbyMonster, outbox);
            return;
        }

        // 6. Portal de Masmorra [O] no Overworld
        if (player.InstanceId is null && TryEnterOverworldPortalLocked(player, outbox))
        {
            return;
        }

        // 7. Em Zona PvP Aberta (Overworld), interagir ao lado de outro jogador inicia combate PvP!
        if (player.InstanceId is null && Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.OpenPvp)
        {
            var nearbyRival = _players.Values
                .Where(p => p.InstanceId is null && p.Record.Id != player.Record.Id && !AreInSamePartyLocked(player.Record.Id, p.Record.Id))
                .OrderBy(p => playerPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)))
                .FirstOrDefault(p => playerPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)) <= 2);

            if (nearbyRival is not null)
            {
                HandlePvpAttackLocked(player, nearbyRival.Record.Id, outbox);
                return;
            }
        }

        if (player.InstanceId is null && Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.SafeTown)
        {
            player.Record.Hp = player.Derived.MaxHp;
            player.Record.Mp = player.Derived.MaxMp;
            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Você descansou em {Map.GetRegionNameAt(player.Record.X, player.Record.Y)}. Vida e Mana totalmente restauradas!")));
            return;
        }

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "Nenhum NPC, baú, portal, monstro ou batalha próxima para interagir.")));
    }

    private void StartMonsterBattleLocked(ConnectedPlayer starter, WorldMonster primaryMonster, List<OutboundMessage> outbox)
    {
        var battleId = $"bat_{++_battleSeq}";
        var battle = new BattleState
        {
            BattleId = battleId,
            OriginX = primaryMonster.X,
            OriginY = primaryMonster.Y,
            IsPvp = false,
            InstanceId = primaryMonster.InstanceId,
            RaidId = primaryMonster.RaidId
        };

        battle.Combatants.Add(CreatePlayerCombatant(starter, initialAtb: 350));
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
        if (!primaryMonster.IsRaidBoss)
        {
            var extra = _monsters.Values.FirstOrDefault(m =>
                m.Id != primaryMonster.Id &&
                m.InstanceId == primaryMonster.InstanceId &&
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

        if (BtaEngine.QueueAction(battle, player.Record.Id, intent.Action, intent.TargetId, intent.SkillId, intent.ClearQueue))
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
                var baseXpGain = Math.Max(15, totalXp / Math.Max(1, allyPlayers.Count));
                var xpGain = hasPartyBonus ? (int)Math.Round(baseXpGain * 1.10) : baseXpGain;
                var goldGain = Math.Max(8, totalGold / Math.Max(1, allyPlayers.Count));
                player.Record.Gold += goldGain;

                var levelsGained = GrantXpLocked(player, xpGain);

                // Chance de drop de item procedural / pool IA / Relíquia Não Identificada
                string dropNote = string.Empty;
                var dropChance = guaranteedRarePlus ? 1.0 : Math.Min(0.95, 0.65 + (player.TotalStats.Lck * 0.004));
                if (_rng.NextDouble() <= dropChance && player.Record.Inventory.Count < 40)
                {
                    var loot = AcquireDropItemLocked(maxEnemyLevel, forceMinRare: guaranteedRarePlus);
                    player.Record.Inventory.Add(loot);
                    dropNote = loot.IsIdentified
                        ? $" | Drop: [{loot.Rarity}] {loot.Name}!"
                        : $" | Drop: [{loot.Rarity}] {loot.Name} (use [I] -> [R] Identificar)!";
                }

                var partyNote = hasPartyBonus ? " (+10% Grupo)" : "";
                summary = levelsGained > 0
                    ? $"Vitória! +{xpGain} XP{partyNote} +{goldGain}g — SUBIU PARA LV.{player.Record.Level} (+{levelsGained} Stat / +{levelsGained} Skill)!{dropNote}"
                    : $"Vitória! +{xpGain} XP{partyNote} +{goldGain}g.{dropNote}";

                if (player.Record.Hp <= 0)
                {
                    player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 4);
                }

                AdvancePlayerNpcQuestsLocked(player, defeatedMonsters, outbox);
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
                var lostXp = player.Record.Xp > 0 ? Math.Max(1, (int)Math.Floor(player.Record.Xp * 0.20)) : 0;
                var lostGold = player.Record.Gold > 0 ? Math.Max(1, (int)Math.Floor(player.Record.Gold * 0.15)) : 0;
                player.Record.Xp = Math.Max(0, player.Record.Xp - lostXp);
                player.Record.Gold = Math.Max(0, player.Record.Gold - lostGold);

                player.Record.X = Map.TownSpawn.X;
                player.Record.Y = Map.TownSpawn.Y;
                player.LastZoneType = ZoneType.SafeTown;
                player.LastBiome = BiomeType.Town;
                player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 2);
                summary = $"Derrota! Você perdeu {lostXp} XP e {lostGold}g de ouro, acordando na Vila Segura de Slopia com 50% de HP.";
            }

            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, summary)));
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", summary)));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        }

        if (battle.Outcome == BattleOutcome.AlliesWon && defeatedMonsters.Count > 0)
        {
            NotifyWorldEventMonsterDefeatedLocked(defeatedMonsters, allyPlayers, outbox);
            HandleBossOrRaidVictoryLocked(battle, defeatedMonsters, allyPlayers, outbox);
        }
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
        var birth = _classes.GetRequired(player.Record.BirthClassId);
        var spec = _classes.GetRequired(player.Record.SpecializedClassId);

        // Árvore Ramificada de 200 nós (100 Nascença + 100 Especializada/Maestria — 5 caminhos × 20 linhas + anomalias raras por personagem)
        var treeSeed = MassiveSkillTreeBuilder.ComputeDeterministicSeed(player.Record.Id);
        var nodes = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(birth, spec, treeSeed);

        // Sobrescreve/anexa nós personalizados gerados por IA local (Ollama) se presentes
        foreach (var custom in player.CustomTreeNodes)
        {
            if (!nodes.Any(n => n.NodeId.Equals(custom.NodeId, StringComparison.OrdinalIgnoreCase)))
            {
                nodes.Add(custom);
            }
        }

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
            IsPlayer = true,
            ResourceName = string.IsNullOrWhiteSpace(specClass.ResourceName) ? "Energia" : specClass.ResourceName,
            Side = side,
            Level = player.Record.Level,
            Stats = player.TotalStats,
            Derived = player.Derived,
            Hp = player.Record.Hp,
            MaxHp = player.Derived.MaxHp,
            Mp = player.Record.Mp,
            MaxMp = player.Derived.MaxMp,
            Atb = initialAtb
        };
        combatant.Skills.AddRange(ResolveActiveAndPassiveSkills(player));
        return combatant;
    }

    private void SpawnInitialMonsters()
    {
        // Distribui criaturas vivas por todas as regiões do continente (das fracas às mais perigosas!)
        (BiomeType Biome, int Count)[] regionalQuotas =
        [
            (BiomeType.Plains, 14),
            (BiomeType.Forest, 13),
            (BiomeType.Swamp, 11),
            (BiomeType.Desert, 11),
            (BiomeType.Tundra, 11),
            (BiomeType.Volcano, 10),
            (BiomeType.ArcaneRuins, 8),
            (BiomeType.CorruptedAbyss, 8),
            (BiomeType.PvpFrontier, 4)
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
            BiomeType.Plains, BiomeType.Plains,
            BiomeType.Forest, BiomeType.Forest,
            BiomeType.Swamp,
            BiomeType.Desert,
            BiomeType.Tundra,
            BiomeType.Volcano,
            BiomeType.ArcaneRuins,
            BiomeType.CorruptedAbyss
        ];
        var chosenBiome = wildBiomes[_rng.Next(wildBiomes.Length)];
        SpawnMonsterInBiomeLocked(chosenBiome);
    }

    private void SpawnMonsterInBiomeLocked(BiomeType targetBiome)
    {
        var pos = Map.FindRandomWalkableInBiome(targetBiome, _rng);
        var biome = Map.GetBiome(pos.X, pos.Y);

        var (name, glyph, color, level, stats, skills, isAggressive, aggroRadius) = RollMonsterForBiome(biome);
        var levelBracket = Math.Max(1, ((level - 1) / 5) * 5 + 1);
        var templateKey = $"{biome}:{name}:lv{levelBracket}".ToLowerInvariant();
        var cachedSkills = _database.TryGetBestiarySkills(templateKey);
        if (cachedSkills is { Count: > 0 })
        {
            skills = [.. skills, .. cachedSkills];
        }
        else
        {
            _aiDispatcher?.TryEnqueue(
                new EnrichBestiaryJob(templateKey, name, biome, levelBracket),
                $"bestiary:{templateKey}");
        }

        var derived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: 3 + (int)(level * 0.95), armorDef: 1 + (int)(level * 0.55));

        var monster = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = name,
            Glyph = glyph,
            ColorHex = color,
            Level = level,
            Stats = stats,
            Derived = derived,
            Skills = skills,
            Hp = derived.MaxHp,
            Mp = derived.MaxMp,
            X = pos.X,
            Y = pos.Y,
            HomeX = pos.X,
            HomeY = pos.Y,
            IsAggressive = isAggressive,
            AggroRadius = aggroRadius
        };

        _monsters[monster.Id] = monster;
    }

    private (string Name, char Glyph, string Color, int Level, PrimaryStats Stats, List<SkillDefinition> Skills, bool IsAggressive, int AggroRadius)
        RollMonsterForBiome(BiomeType biome)
    {
        static PrimaryStats ScaleStats(int lvl, double strM, double vitM, double magM, double sprM, double dexM, double lckM)
        {
            var b = 4 + (lvl * 0.72);
            return new PrimaryStats(
                Math.Max(4, (int)Math.Round(b * strM)),
                Math.Max(4, (int)Math.Round(b * vitM)),
                Math.Max(3, (int)Math.Round(b * magM)),
                Math.Max(3, (int)Math.Round(b * sprM)),
                Math.Max(4, (int)Math.Round(b * dexM)),
                Math.Max(3, (int)Math.Round(b * lckM)));
        }

        switch (biome)
        {
            case BiomeType.Plains: // Nv. 1–6 (6 espécies: inclui criaturas pacíficas!)
            {
                var roll = _rng.Next(6);
                var lvl = _rng.Next(1, 7);
                return roll switch
                {
                    0 => ("Goblin Errante", 'g', "#FF6655", Math.Min(4, lvl), ScaleStats(Math.Min(4, lvl), 1.0, 0.9, 0.5, 0.5, 1.1, 0.8),
                        [new SkillDefinition { Id = "mon_golpe_sujo", Name = "Golpe Sujo", Description = "Corte oportunista que atrasa BTA.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 6, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.20 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -100 }] }],
                        true, 4),
                    1 => ("Slime Acido", 's', "#66FF88", Math.Min(4, lvl), ScaleStats(Math.Min(4, lvl), 0.8, 1.1, 0.9, 0.8, 0.8, 0.6),
                        [new SkillDefinition { Id = "mon_gosma_toxica", Name = "Gosma Toxica", Description = "Dispara gosma acida.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 6, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.12, DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.50, DurationTurns = 2, Potency = 0.09 }] }],
                        true, 4),
                    2 => ("Cervo Luminoso", 'c', "#88EEFF", Math.Min(5, lvl), ScaleStats(Math.Min(5, lvl), 0.85, 0.95, 0.8, 1.0, 1.2, 1.2),
                        [new SkillDefinition { Id = "mon_investida_luz", Name = "Chifre Luminoso", Description = "Investida defensiva de luz.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Holy, MpCost = 6, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = 1.15, Element = ElementType.Holy }] }],
                        false, 0), // PACÍFICO!
                    3 => ("Slime Cristalino", 's', "#66DDFF", lvl, ScaleStats(lvl, 0.7, 1.15, 1.0, 1.0, 0.8, 1.1),
                        [new SkillDefinition { Id = "mon_pulso_cristal", Name = "Pulso de Cristal", Description = "Escudo defensivo.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Arcane, MpCost = 7, Effects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = 1.4, DurationTurns = 2 }] }],
                        false, 0), // PACÍFICO!
                    4 => ("Javali das Planicies", 'j', "#CC8855", lvl, ScaleStats(lvl, 1.15, 1.15, 0.4, 0.5, 0.95, 0.7),
                        [new SkillDefinition { Id = "mon_investida_javali", Name = "Investida Brutal", Description = "Arremetida que racha a armadura.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 7, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.15, Percent = 0.22, DurationTurns = 2 }] }],
                        true, 4),
                    _ => ("Morcego das Colinas", 'b', "#AA77CC", lvl, ScaleStats(lvl, 0.85, 0.80, 0.8, 0.7, 1.30, 0.9),
                        [new SkillDefinition { Id = "mon_mordida_morcego", Name = "Presas Vampiras", Description = "Mordida veloz que drena Vida.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 6, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = 1.14, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }] }],
                        true, 4)
                };
            }

            case BiomeType.Forest: // Nv. 6–15 (6 espécies)
            {
                var lvl = _rng.Next(6, 16);
                return _rng.Next(6) switch
                {
                    0 => ("Lobo da Floresta", 'w', "#CCCCCC", lvl, ScaleStats(lvl, 1.1, 0.9, 0.5, 0.6, 1.3, 0.9),
                        [new SkillDefinition { Id = "mon_mordida_veloz", Name = "Mordida Veloz", Description = "Ataque rapido que atrasa BTA.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 8, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = 1.25 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -140 }] }],
                        true, 5),
                    1 => ("Ent Jovem", 'E', "#55CC55", lvl, ScaleStats(lvl, 1.05, 1.35, 0.7, 0.9, 0.6, 0.6),
                        [new SkillDefinition { Id = "mon_casca_dura", Name = "Casca Reforcada", Description = "Cria escudo natural e Barreira.", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 10, Effects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = 1.7, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 2, Potency = 0.35 }] }],
                        false, 0), // PACÍFICO!
                    2 => ("Aranha das Copas", 'a', "#BB77FF", lvl, ScaleStats(lvl, 0.95, 0.85, 1.0, 0.8, 1.25, 0.8),
                        [new SkillDefinition { Id = "mon_teia_veneno", Name = "Teia Peconhenta", Description = "Envenena e retarda o alvo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 9, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = 1.18, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.65, DurationTurns = 2 }] }],
                        true, 5),
                    3 => ("Coruja Espectral", 'o', "#99EEFF", lvl, ScaleStats(lvl, 0.65, 0.85, 1.25, 1.15, 1.2, 1.1),
                        [new SkillDefinition { Id = "mon_pio_arcano", Name = "Pio Drenante", Description = "Onda mistica que queima Mana.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 9, Effects = [new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = 1.12, Amount = 16, Element = ElementType.Arcane }] }],
                        false, 0), // PACÍFICO!
                    4 => ("Serpente Esmeralda", 'n', "#44DD66", lvl, ScaleStats(lvl, 1.0, 0.85, 1.05, 0.8, 1.35, 0.9),
                        [new SkillDefinition { Id = "mon_bote_esmeralda", Name = "Bote Esmeralda", Description = "Injeta veneno e detona toxinas.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 10, Effects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.70, DurationTurns = 3, Potency = 0.10 }, new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = StatKind.Dex, Multiplier = 1.10, Element = ElementType.Poison }] }],
                        true, 5),
                    _ => ("Urso Pardo Alfa", 'U', "#B57A48", lvl, ScaleStats(lvl, 1.35, 1.35, 0.4, 0.7, 0.85, 0.7),
                        [new SkillDefinition { Id = "mon_patada_urso", Name = "Postura do Urso", Description = "Golpe pesado e Contra-Postura feroz.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 10, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.28 }, new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = StatKind.Str, Multiplier = 0.95, DurationTurns = 2 }] }],
                        true, 5)
                };
            }

            case BiomeType.Swamp: // Nv. 14–25 (6 espécies)
            {
                var lvl = _rng.Next(14, 26);
                return _rng.Next(6) switch
                {
                    0 => ("Espectro do Pantano", 'S', "#AA77FF", lvl, ScaleStats(lvl, 0.75, 0.9, 1.35, 1.1, 1.05, 0.8),
                        [new SkillDefinition { Id = "mon_toque_pantano", Name = "Nevoa Toxica", Description = "Envenena e corroe o alvo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 11, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.22, DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.70, DurationTurns = 3, Potency = 0.11 }] }],
                        true, 5),
                    1 => ("Hidra do Lodo", 'H', "#66DD77", lvl, ScaleStats(lvl, 1.2, 1.3, 0.9, 0.9, 0.8, 0.7),
                        [new SkillDefinition { Id = "mon_cuspe_acido", Name = "Cuspe Acido", Description = "Acido corrosivo em area.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Poison, MpCost = 13, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.00, DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.55, DurationTurns = 2, Potency = 0.10 }] }],
                        true, 5),
                    2 => ("Tartaruga de Musgo", 't', "#66CC88", lvl, ScaleStats(lvl, 0.85, 1.45, 0.6, 1.1, 0.5, 0.9),
                        [new SkillDefinition { Id = "mon_carapaca", Name = "Carapaca Antiga", Description = "Ergue escudo refletor natural.", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 10, Effects = [new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Vit, Percent = 0.25, DurationTurns = 2 }] }],
                        false, 0), // PACÍFICO!
                    3 => ("Sapo Gigante Venenoso", 'f', "#55EE66", lvl, ScaleStats(lvl, 1.05, 1.20, 1.10, 0.9, 0.95, 0.8),
                        [new SkillDefinition { Id = "mon_lingua_toxica", Name = "Detonacao Pantanosa", Description = "Estoura toxinas acumuladas.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 12, Effects = [new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = StatKind.Mag, Multiplier = 1.24, Element = ElementType.Poison }] }],
                        true, 5),
                    4 => ("Esqueleto Afogado", 'k', "#C8D8D8", lvl, ScaleStats(lvl, 1.25, 0.95, 0.7, 0.7, 1.15, 0.8),
                        [new SkillDefinition { Id = "mon_lamina_ferrugem", Name = "Corte Enferrujado", Description = "Estilhaca a defesa inimiga.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 11, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.22, Percent = 0.28, DurationTurns = 3, Element = ElementType.Shadow }] }],
                        true, 5),
                    _ => ("Sanguessuga Abissal", 'n', "#993377", lvl, ScaleStats(lvl, 0.9, 1.15, 1.15, 1.0, 0.95, 0.7),
                        [new SkillDefinition { Id = "mon_sifao_lodo", Name = "Sifao Pantanoso", Description = "Drena Vida e queima Mana.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 12, Effects = [new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = 1.12, Amount = 18, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.40 }] }],
                        true, 5)
                };
            }

            case BiomeType.Desert: // Nv. 24–38 (6 espécies)
            {
                var lvl = _rng.Next(24, 39);
                return _rng.Next(6) switch
                {
                    0 => ("Golem de Areia", 'G', "#EEBB66", lvl, ScaleStats(lvl, 1.25, 1.35, 0.65, 0.9, 0.7, 0.6),
                        [new SkillDefinition { Id = "mon_tempestade_areia", Name = "Tempestade de Areia", Description = "Cega os inimigos com areia escaldante.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Fire, MpCost = 14, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.15, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.55, DurationTurns = 2 }] }],
                        true, 5),
                    1 => ("Escorpiao Escarlate", 'e', "#FF7744", lvl, ScaleStats(lvl, 1.2, 0.95, 0.8, 0.8, 1.25, 1.0),
                        [new SkillDefinition { Id = "mon_ferrao_solar", Name = "Ferrao Solar", Description = "Golpe rapido com veneno.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 13, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = 1.28, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.75, DurationTurns = 3, Potency = 0.11 }] }],
                        true, 5),
                    2 => ("Espirito da Miragem", 'm', "#FFEE88", lvl, ScaleStats(lvl, 0.7, 0.9, 1.3, 1.2, 1.1, 1.1),
                        [new SkillDefinition { Id = "mon_miragem_calor", Name = "Vento das Dunas", Description = "Vento arcano defensivo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 12, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.18, DamageType = DamageType.Magical, Element = ElementType.Fire }] }],
                        false, 0), // PACÍFICO!
                    3 => ("Basilisco das Dunas", 'n', "#DDAA33", lvl, ScaleStats(lvl, 1.20, 1.15, 1.0, 0.9, 1.15, 0.9),
                        [new SkillDefinition { Id = "mon_olhar_basilisco", Name = "Olhar Petrificante", Description = "Atordoa com veneno escaldante.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 14, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.22, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.35, DurationTurns = 1 }] }],
                        true, 5),
                    4 => ("Mumia do Farao", 'k', "#EEDDAA", lvl, ScaleStats(lvl, 1.0, 1.25, 1.3, 1.15, 0.85, 0.85),
                        [new SkillDefinition { Id = "mon_maldicao_farao", Name = "Maldicao das Dunas", Description = "Queima Mana e ergue Escudo Refletor.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 15, Effects = [new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = 1.20, Amount = 22, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Spr, Percent = 0.28, DurationTurns = 2 }] }],
                        true, 5),
                    _ => ("Serpe da Tempestade", 'Q', "#FFCC44", lvl, ScaleStats(lvl, 1.1, 1.0, 1.25, 1.0, 1.3, 1.0),
                        [new SkillDefinition { Id = "mon_raio_duna", Name = "Relampago das Dunas", Description = "Descarga eletrica que salta entre alvos.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Lightning, MpCost = 15, Effects = [new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = 0.62, Count = 3, DamageType = DamageType.Magical, Element = ElementType.Lightning }] }],
                        true, 5)
                };
            }

            case BiomeType.Tundra: // Nv. 35–50 (6 espécies)
            {
                var lvl = _rng.Next(35, 51);
                return _rng.Next(6) switch
                {
                    0 => ("Yeti Glacial", 'Y', "#AADDFF", lvl, ScaleStats(lvl, 1.35, 1.3, 0.7, 0.9, 0.8, 0.7),
                        [new SkillDefinition { Id = "mon_avalanche", Name = "Avalanche Branca", Description = "Esmaga inimigos com gelo e Lentidao.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Ice, MpCost = 16, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.18, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.65, DurationTurns = 2 }] }],
                        true, 5),
                    1 => ("Valquiria da Nevasca", 'V', "#88CCFF", lvl, ScaleStats(lvl, 1.15, 1.0, 1.2, 1.1, 1.2, 0.95),
                        [new SkillDefinition { Id = "mon_lanca_gelo", Name = "Lanca Glacial", Description = "Golpe gelido perfurante em cadeia.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Ice, MpCost = 16, Effects = [new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = 0.65, Count = 3, DamageType = DamageType.Magical, Element = ElementType.Ice }] }],
                        true, 5),
                    2 => ("Raposa das Neves", 'r', "#E8F6FF", lvl, ScaleStats(lvl, 0.85, 0.9, 1.1, 1.1, 1.35, 1.2),
                        [new SkillDefinition { Id = "mon_sopro_gelo", Name = "Sopro Invernal", Description = "Rajada fria defensiva.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Ice, MpCost = 14, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.20, DamageType = DamageType.Magical, Element = ElementType.Ice }] }],
                        false, 0), // PACÍFICO!
                    3 => ("Lobo Invernal Alfa", 'w', "#CCE8FF", lvl, ScaleStats(lvl, 1.25, 1.0, 0.7, 0.8, 1.4, 1.0),
                        [new SkillDefinition { Id = "mon_furia_matilha", Name = "Bote da Matilha", Description = "Tres golpes velozes congelantes.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Ice, MpCost = 16, Effects = [new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = StatKind.Dex, Multiplier = 0.56, Count = 3, Element = ElementType.Ice }] }],
                        true, 5),
                    4 => ("Elemental de Geada", 'L', "#66EEFF", lvl, ScaleStats(lvl, 0.8, 1.15, 1.4, 1.2, 1.0, 0.9),
                        [new SkillDefinition { Id = "mon_espelho_gelo", Name = "Espelho de Geada", Description = "Reflete dano e retarda atacantes.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Ice, MpCost = 15, Effects = [new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Mag, Percent = 0.34, DurationTurns = 3, Element = ElementType.Ice }] }],
                        true, 5),
                    _ => ("Mamute Congelado", 'G', "#BBDDEE", lvl, ScaleStats(lvl, 1.4, 1.55, 0.5, 0.9, 0.65, 0.7),
                        [new SkillDefinition { Id = "mon_pisao_mamute", Name = "Pisao Glacial", Description = "Racha a armadura e ergue escudo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Ice, MpCost = 16, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.25, Percent = 0.30, DurationTurns = 3, Element = ElementType.Ice }] }],
                        false, 0) // PACÍFICO!
                };
            }

            case BiomeType.Volcano: // Nv. 48–65 (5 espécies)
            {
                var lvl = _rng.Next(48, 66);
                return _rng.Next(5) switch
                {
                    0 => ("Salamandra de Magma", 'F', "#FF5533", lvl, ScaleStats(lvl, 1.25, 1.15, 1.25, 1.0, 1.05, 0.85),
                        [new SkillDefinition { Id = "mon_jato_lava", Name = "Jato de Magma", Description = "Incendeia toda a equipe com lava.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Fire, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.22, DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 3, Potency = 0.10 }] }],
                        true, 6),
                    1 => ("Colosso de Obsidiana", 'O', "#CC4422", lvl, ScaleStats(lvl, 1.4, 1.45, 0.8, 1.0, 0.75, 0.75),
                        [new SkillDefinition { Id = "mon_martelo_vulcao", Name = "Impacto Vulcanico", Description = "Esmaga o alvo com chance de atordoamento.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.38, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.40, DurationTurns = 1 }] }],
                        true, 5),
                    2 => ("Dragao Jovem Igneo", 'Q', "#FF4411", lvl, ScaleStats(lvl, 1.35, 1.3, 1.35, 1.05, 1.15, 1.0),
                        [new SkillDefinition { Id = "mon_sopro_draconico", Name = "Sopro Incandescente", Description = "Queima e detona chamas no alvo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 20, Effects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.80, DurationTurns = 3, Potency = 0.10 }, new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = StatKind.Mag, Multiplier = 1.28, Element = ElementType.Fire }] }],
                        true, 6),
                    3 => ("Demonio das Cinzas", 'M', "#EE3344", lvl, ScaleStats(lvl, 1.35, 1.1, 1.2, 0.95, 1.25, 0.9),
                        [new SkillDefinition { Id = "mon_pacto_cinzas", Name = "Furia das Cinzas", Description = "Pacto sangrento flamejante em sobrecarga.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.BloodPact, ScalingStat = StatKind.Str, Multiplier = 1.42, Percent = 0.10, Element = ElementType.Fire }] }],
                        true, 6),
                    _ => ("Gargula Vulcanica", 'y', "#AA5544", lvl, ScaleStats(lvl, 1.2, 1.35, 1.0, 1.1, 1.05, 0.85),
                        [new SkillDefinition { Id = "mon_asa_pedra", Name = "Estilhacar Magma", Description = "Quebra armadura e ergue escudo refletor.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.24, Percent = 0.30, DurationTurns = 3, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Vit, Percent = 0.25, DurationTurns = 2 }] }],
                        true, 5)
                };
            }

            case BiomeType.ArcaneRuins: // Nv. 62–78 (5 espécies)
            {
                var lvl = _rng.Next(62, 79);
                return _rng.Next(5) switch
                {
                    0 => ("Sentinela Runica", 'R', "#CC88FF", lvl, ScaleStats(lvl, 1.1, 1.2, 1.4, 1.25, 1.15, 0.95),
                        [new SkillDefinition { Id = "mon_feixe_runico", Name = "Feixe Runico", Description = "Descarga arcana que silencia e atrasa BTA.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 20, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.35, DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.50, DurationTurns = 2 }] }],
                        true, 6),
                    1 => ("Arquimago Esquecido", 'W', "#AA66FF", lvl, ScaleStats(lvl, 0.85, 1.0, 1.5, 1.3, 1.2, 1.0),
                        [new SkillDefinition { Id = "mon_espiral_astral", Name = "Espiral Astral", Description = "Relampagos arcanos em cadeia.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Lightning, MpCost = 22, Effects = [new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = 0.72, Count = 3, DamageType = DamageType.Magical, Element = ElementType.Lightning }] }],
                        true, 6),
                    2 => ("Gargula Arcana", 'y', "#BB88EE", lvl, ScaleStats(lvl, 1.15, 1.35, 1.25, 1.25, 1.1, 0.9),
                        [new SkillDefinition { Id = "mon_prisma_gargula", Name = "Prisma Refletor", Description = "Reflete 38% do dano recebido.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Arcane, MpCost = 20, Effects = [new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Mag, Percent = 0.38, DurationTurns = 3, Element = ElementType.Arcane }] }],
                        true, 5),
                    3 => ("Lich das Reliquias", 'k', "#9955FF", lvl, ScaleStats(lvl, 0.8, 1.1, 1.55, 1.35, 1.15, 1.05),
                        [new SkillDefinition { Id = "mon_colapso_lich", Name = "Colapso de Mana", Description = "Queima Mana e esmaga por Gravidade.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 22, Effects = [new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = 1.18, Amount = 28, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.14 }] }],
                        true, 6),
                    _ => ("Automato Estelar", 'L', "#77CCFF", lvl, ScaleStats(lvl, 1.3, 1.35, 1.3, 1.15, 1.2, 0.95),
                        [new SkillDefinition { Id = "mon_sobrecarga_estelar", Name = "Sobrecarga Estelar", Description = "Entra em Sobrecarga e dispara raios.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Lightning, MpCost = 22, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.28, DamageType = DamageType.Magical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.Overdrive, ScalingStat = StatKind.Mag, Percent = 0.24, DurationTurns = 2 }] }],
                        true, 6)
                };
            }

            case BiomeType.CorruptedAbyss: // Nv. 76–95 (5 espécies)
            {
                var lvl = _rng.Next(76, 96);
                return _rng.Next(5) switch
                {
                    0 => ("Cavaleiro do Abismo", 'D', "#FF2266", lvl, ScaleStats(lvl, 1.45, 1.3, 1.2, 1.15, 1.25, 1.0),
                        [new SkillDefinition { Id = "mon_corte_abissal", Name = "Corte Abissal", Description = "Lamina sombria que executa alvos feridos e drena vida.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 24, Effects = [new EffectOperation { Op = EffectOp.Execute, ScalingStat = StatKind.Str, Multiplier = 1.35, Percent = 0.35, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.30 }] }],
                        true, 6),
                    1 => ("Devorador do Vazio", 'Z', "#DD33FF", lvl, ScaleStats(lvl, 1.2, 1.25, 1.5, 1.35, 1.25, 1.05),
                        [new SkillDefinition { Id = "mon_fenda_vazio", Name = "Fenda do Vazio", Description = "Expansao sombria em area.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Shadow, MpCost = 26, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.32, DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -200 }] }],
                        true, 6),
                    2 => ("Dragao do Eclipse", 'Q', "#CC1155", lvl, ScaleStats(lvl, 1.45, 1.4, 1.45, 1.2, 1.2, 1.05),
                        [new SkillDefinition { Id = "mon_gravidade_eclipse", Name = "Sopro do Eclipse", Description = "Colapso Gravitacional em area.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Shadow, MpCost = 26, Effects = [new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.16 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.65, DurationTurns = 3, Potency = 0.10 }] }],
                        true, 6),
                    3 => ("Lorde Demonio Menor", 'M', "#FF1144", lvl, ScaleStats(lvl, 1.5, 1.25, 1.35, 1.15, 1.3, 1.0),
                        [new SkillDefinition { Id = "mon_sentenca_demonio", Name = "Sentenca Demoniaca", Description = "Pacto Sangrento que estilhaca defesas.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 24, Effects = [new EffectOperation { Op = EffectOp.BloodPact, ScalingStat = StatKind.Str, Multiplier = 1.48, Percent = 0.10, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ArmorBreak, Percent = 0.35, DurationTurns = 3 }] }],
                        true, 6),
                    _ => ("Aranha do Vazio", 'a', "#BB22EE", lvl, ScaleStats(lvl, 1.25, 1.1, 1.35, 1.15, 1.45, 1.1),
                        [new SkillDefinition { Id = "mon_marca_vazio", Name = "Teia do Vazio", Description = "Marca a presa e detona maldicoes.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Poison, MpCost = 24, Effects = [new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.35, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = StatKind.Dex, Multiplier = 1.32, Element = ElementType.Poison }] }],
                        true, 6)
                };
            }

            default: // PvpFrontier (Nv. 50–85, 4 espécies)
            {
                var lvl = _rng.Next(50, 86);
                return _rng.Next(4) switch
                {
                    0 => ("Corsario da Fronteira", 'B', "#FF4444", lvl, ScaleStats(lvl, 1.3, 1.2, 1.0, 1.0, 1.25, 1.0),
                        [new SkillDefinition { Id = "mon_emboscada_pvp", Name = "Corte da Fronteira", Description = "Golpe feroz de corsario veterano.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Physical, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.35 }] }],
                        true, 6),
                    1 => ("Mercenario das Cinzas", 'B', "#EE6633", lvl, ScaleStats(lvl, 1.35, 1.15, 0.85, 0.9, 1.3, 1.0),
                        [new SkillDefinition { Id = "mon_quebra_merc", Name = "Golpe Mercenario", Description = "Quebra armadura e prepara execucao.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Physical, MpCost = 18, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.30, Percent = 0.30, DurationTurns = 3 }] }],
                        true, 6),
                    2 => ("Cacador Renegado", 'B', "#DD5566", lvl, ScaleStats(lvl, 1.2, 1.05, 0.9, 0.95, 1.45, 1.1),
                        [new SkillDefinition { Id = "mon_marca_renegado", Name = "Tiro Marcado", Description = "Marca o alvo e dispara rajada dupla.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Physical, MpCost = 19, Effects = [new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.30, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = StatKind.Dex, Multiplier = 0.68, Count = 2 }] }],
                        true, 6),
                    _ => ("Cavaleiro Renegado", 'D', "#CC3344", lvl, ScaleStats(lvl, 1.35, 1.35, 0.95, 1.05, 1.1, 0.95),
                        [new SkillDefinition { Id = "mon_postura_renegado", Name = "Contra-Guarda Negra", Description = "Ativa Contra-Postura e Escudo Refletor.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Shadow, MpCost = 19, Effects = [new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = StatKind.Str, Multiplier = 1.10, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Vit, Percent = 0.28, DurationTurns = 2 }] }],
                        true, 6)
                };
            }
        }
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
                    if (p.IsDisconnected || p.InBattleId is not null || p.InstanceId != monster.InstanceId || p.Record.Hp <= 0 || CurrentTick < p.PostBattleSafeUntilTick)
                        continue;

                    if (inst is null && Map.GetZoneType(p.Record.X, p.Record.Y) == ZoneType.SafeTown)
                        continue;

                    var dist = mPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y));
                    if (dist <= monster.AggroRadius && dist < bestDist)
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
                    if (new GridPos(monster.X, monster.Y).ManhattanDistance(new GridPos(targetPlayer.Record.X, targetPlayer.Record.Y)) <= 1)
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
                monster.X = wx;
                monster.Y = wy;
            }
        }
    }

    private bool CanMonsterStepTo(WorldMonster monster, WorldInstance? inst, int x, int y)
    {
        if (inst is not null)
        {
            var tile = inst.GetTile(x, y);
            return inst.IsWalkable(x, y) && tile != TileType.DungeonPortal && tile != TileType.TreasureChest;
        }

        return Map.IsWalkable(x, y) &&
               Map.GetZoneType(x, y) != ZoneType.SafeTown &&
               Map.GetTile(x, y) != TileType.DungeonPortal;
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
            new List<string>(player.Record.EquippedActiveSkillIds));
    }

    private WorldSnapshotMessage BuildWorldSnapshotLocked(ConnectedPlayer viewer)
    {
        var viewerInstId = viewer.InstanceId;
        WorldInstance? inst = viewerInstId is not null && _instances.TryGetValue(viewerInstId, out var foundInst) ? foundInst : null;

        // Replicação por Área de Interesse (AOI): isola entidades por instância (Overworld vs Masmorra vs Raid)
        var players = _players.Values
            .Where(p => p.InstanceId == viewerInstId)
            .Select(p => p.ToSummary(_classes, GetRemainingCombatLockSecondsLocked(p)))
            .ToList();
        var monsters = _monsters.Values
            .Where(m => m.InstanceId == viewerInstId && m.Hp > 0)
            .Select(m => m.ToSummary())
            .ToList();
        var battles = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing && b.InstanceId == viewerInstId)
            .Select(b => new BattleMarkerDto(
                b.BattleId,
                b.OriginX,
                b.OriginY,
                b.Combatants.Count(c => c.Side == CombatantSide.Allies && c.IsAlive),
                b.Combatants.Count(c => c.Side == CombatantSide.Enemies && c.IsAlive),
                b.IsPvp))
            .ToList();

        var npcs = viewerInstId is null
            ? _npcs.Values.Select(n => n.ToSummary(hasQuestAvailable: n.AllowedActions.Contains("offer_quest"))).ToList()
            : [];

        var nowUtc = DateTimeOffset.UtcNow;
        var corpses = viewerInstId is null
            ? _corpses.Values
                .Where(c => c.ExpiresAtUtc > nowUtc)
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
                    (int)Math.Ceiling((c.ExpiresAtUtc - nowUtc).TotalSeconds)))
                .ToList()
            : [];

        var selfCombatLock = GetRemainingCombatLockSecondsLocked(viewer);
        var zoneName = inst?.Name ?? Map.ZoneName;
        var zoneType = inst is not null ? ZoneType.WildPve : Map.GetZoneType(viewer.Record.X, viewer.Record.Y);
        var biome = inst?.ThemeBiome ?? Map.GetBiome(viewer.Record.X, viewer.Record.Y);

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
            inst is not null ? BuildInstanceSummaryLocked(inst) : null);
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
