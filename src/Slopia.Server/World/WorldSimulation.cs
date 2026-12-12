using System.Collections.Concurrent;
using Slopia.Core.Combat;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;

namespace Slopia.Server.World;

public sealed class ConnectedPlayer
{
    public required PlayerRecord Record { get; init; }
    public DerivedStats Derived { get; set; } = StatsCalculator.CalculateDerived(1, PrimaryStats.CreateDefaultLevel1());
    public string? InBattleId { get; set; }
    public ZoneType LastZoneType { get; set; } = ZoneType.SafeTown;
    public long LastMoveTick { get; set; }
    public bool IsDirty { get; set; } = true;

    public PlayerSummaryDto ToSummary() => new(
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
        Record.Hp > 0);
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
    public int Hp { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string? InBattleId { get; set; }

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
        InBattleId);
}

public readonly record struct OutboundMessage(string PlayerId, ServerMessage Message);

/// <summary>
/// Simulação autoritativa do mundo (20 ticks/s).
/// Totalmente desacoplada da camada WebSocket para ser determinística e testável.
/// </summary>
public sealed class WorldSimulation
{
    private const int TargetMonsterCount = 8;
    private const int MonsterRespawnIntervalTicks = 100; // 5 segundos
    private const int MonsterWanderIntervalTicks = 45;   // ~2.25 segundos
    private const int TownRegenIntervalTicks = 40;       // 2 segundos
    private const int SnapshotBroadcastIntervalTicks = 2; // 10 Hz de snapshots suaves

    private readonly WorldDatabase _database;
    private readonly Random _rng;
    private readonly ConcurrentQueue<(string PlayerId, ClientMessage Message)> _incomingCommands = new();
    private readonly Dictionary<string, ConnectedPlayer> _players = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorldMonster> _monsters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BattleState> _battles = new(StringComparer.Ordinal);
    private readonly object _simLock = new();

    private int _monsterSeq;
    private int _battleSeq;

    public ProceduralMapGenerator Map { get; }
    public long CurrentTick { get; private set; }

    public WorldSimulation(WorldDatabase database, int mapSeed = 1337, int? rngSeed = null)
    {
        _database = database;
        Map = new ProceduralMapGenerator(mapSeed);
        _rng = rngSeed.HasValue ? new Random(rngSeed.Value) : new Random();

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

    public (ConnectedPlayer Player, List<OutboundMessage> InitialMessages) ConnectPlayer(string rawName)
    {
        var safeName = SanitizeName(rawName);
        var outbox = new List<OutboundMessage>();

        lock (_simLock)
        {
            // Se já houver sessão com mesmo nome, gera sufixo para testes rápidos com 2 clientes
            if (_players.Values.Any(p => p.Record.Name.Equals(safeName, StringComparison.OrdinalIgnoreCase)))
            {
                safeName = $"{safeName}_{_rng.Next(10, 99)}";
            }

            var record = _database.LoadOrCreatePlayer(safeName, Map.TownSpawn, _rng);
            if (!Map.IsWalkable(record.X, record.Y))
            {
                record.X = Map.TownSpawn.X;
                record.Y = Map.TownSpawn.Y;
            }

            var derived = StatsCalculator.CalculateDerived(record.Level, record.Stats);
            if (record.Hp <= 0 || record.Hp > derived.MaxHp)
                record.Hp = derived.MaxHp;
            if (record.Mp < 0 || record.Mp > derived.MaxMp)
                record.Mp = derived.MaxMp;

            var player = new ConnectedPlayer
            {
                Record = record,
                Derived = derived,
                LastZoneType = Map.GetZoneType(record.X, record.Y)
            };

            _players[record.Id] = player;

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
                new LogMessage("system", $"Bem-vindo a Slopia, {record.Name}! Use WASD/Setas para andar e [E] para batalhar ou ajudar aliados (⚔).")));

            BroadcastLogLocked(outbox, "system", $"{record.Name} conectou-se às {Map.ZoneName}.", excludePlayerId: record.Id);
            outbox.Add(new OutboundMessage(record.Id, BuildWorldSnapshotLocked(player)));

            return (player, outbox);
        }
    }

    public List<OutboundMessage> DisconnectPlayer(string playerId)
    {
        var outbox = new List<OutboundMessage>();
        lock (_simLock)
        {
            if (!_players.Remove(playerId, out var player))
                return outbox;

            // Remove de batalha em andamento se desconectar durante Fase 1 (Combat Lock PvP será na Fase 4)
            if (player.InBattleId is not null && _battles.TryGetValue(player.InBattleId, out var battle))
            {
                var combatant = battle.Combatants.FirstOrDefault(c => c.Id == playerId);
                if (combatant is not null)
                {
                    combatant.Hp = 0;
                    battle.AddLog($"{player.Record.Name} desconectou-se da batalha.");
                }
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

    /// <summary>
    /// Executa exatamente 1 tick autoritativo (50ms a 20 Hz) e retorna todas as mensagens a enviar aos clientes.
    /// </summary>
    public List<OutboundMessage> StepTick()
    {
        var outbox = new List<OutboundMessage>();

        lock (_simLock)
        {
            CurrentTick++;

            // 1. Drenar comandos recebidos dos clientes
            while (_incomingCommands.TryDequeue(out var item))
            {
                ProcessClientCommandLocked(item.PlayerId, item.Message, outbox);
            }

            // 2. Regeneração na Vila Segura
            if (CurrentTick % TownRegenIntervalTicks == 0)
            {
                foreach (var player in _players.Values)
                {
                    if (player.InBattleId is null && Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.SafeTown)
                    {
                        if (player.Record.Hp < player.Derived.MaxHp || player.Record.Mp < player.Derived.MaxMp)
                        {
                            player.Record.Hp = Math.Min(player.Derived.MaxHp, player.Record.Hp + 8);
                            player.Record.Mp = Math.Min(player.Derived.MaxMp, player.Record.Mp + 4);
                            player.IsDirty = true;
                        }
                    }
                }
            }

            // 3. Movimento simples de monstros livres + respawn periódico
            if (CurrentTick % MonsterWanderIntervalTicks == 0)
            {
                WanderMonstersLocked();
            }

            if (CurrentTick % MonsterRespawnIntervalTicks == 0 && _monsters.Count < TargetMonsterCount)
            {
                SpawnMonsterLocked();
            }

            // 4. Avançar todas as batalhas BTA ativas
            AdvanceBattlesLocked(outbox);

            // 5. Broadcast periódico de snapshots (10 Hz) e estados de batalha
            if (CurrentTick % SnapshotBroadcastIntervalTicks == 0)
            {
                foreach (var player in _players.Values)
                {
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
                HandleChatLocked(player, chat.Text, outbox);
                break;
        }
    }

    private void HandleMoveLocked(ConnectedPlayer player, int dx, int dy, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
            return;

        // Rate limit simples: no máximo 1 passo a cada 2 ticks (10 passos/s)
        if (CurrentTick - player.LastMoveTick < 2)
            return;

        var stepX = Math.Clamp(dx, -1, 1);
        var stepY = Math.Clamp(dy, -1, 1);
        if (stepX == 0 && stepY == 0)
            return;

        var targetX = player.Record.X + stepX;
        var targetY = player.Record.Y + stepY;

        if (!Map.IsWalkable(targetX, targetY))
            return;

        player.Record.X = targetX;
        player.Record.Y = targetY;
        player.LastMoveTick = CurrentTick;
        player.IsDirty = true;

        var newZone = Map.GetZoneType(targetX, targetY);
        if (newZone != player.LastZoneType)
        {
            player.LastZoneType = newZone;
            var zoneMsg = newZone switch
            {
                ZoneType.SafeTown => "Você entrou na Vila Segura de Slopia (regeneração ativa).",
                ZoneType.WildPve => "Você entrou nas Terras Selvagens (PvE). Aproxime-se de monstros ou batalhas (⚔) e pressione [E].",
                ZoneType.OpenPvp => "ATENÇÃO: Você entrou na Fronteira PvP Aberta! (Drop parcial ao morrer será ativado na Fase 4).",
                _ => string.Empty
            };
            if (!string.IsNullOrEmpty(zoneMsg))
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage(newZone == ZoneType.OpenPvp ? "pvp" : "system", zoneMsg)));
            }
        }
    }

    private void HandleInteractLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
            return;

        var playerPos = new GridPos(player.Record.X, player.Record.Y);

        // 1. Prioridade: entrar em batalha aliada visível próxima (distância <= 5)
        var nearbyBattle = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing)
            .OrderBy(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)))
            .FirstOrDefault(b => playerPos.ManhattanDistance(new GridPos(b.OriginX, b.OriginY)) <= 5);

        if (nearbyBattle is not null)
        {
            HandleJoinBattleLocked(player, nearbyBattle.BattleId, outbox);
            return;
        }

        // 2. Iniciar batalha contra monstro próximo (distância <= 2)
        var nearbyMonster = _monsters.Values
            .Where(m => m.InBattleId is null && m.Hp > 0)
            .OrderBy(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)))
            .FirstOrDefault(m => playerPos.ManhattanDistance(new GridPos(m.X, m.Y)) <= 2);

        if (nearbyMonster is not null)
        {
            StartMonsterBattleLocked(player, nearbyMonster, outbox);
            return;
        }

        // 3. Descansar na Vila Segura
        if (Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.SafeTown)
        {
            player.Record.Hp = player.Derived.MaxHp;
            player.Record.Mp = player.Derived.MaxMp;
            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "Você descansou na Vila Segura. HP e MP totalmente restaurados!")));
            return;
        }

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "Nenhum monstro ou batalha próxima para interagir.")));
    }

    private void StartMonsterBattleLocked(ConnectedPlayer starter, WorldMonster primaryMonster, List<OutboundMessage> outbox)
    {
        var battleId = $"bat_{++_battleSeq}";
        var battle = new BattleState
        {
            BattleId = battleId,
            OriginX = primaryMonster.X,
            OriginY = primaryMonster.Y,
            IsPvp = false
        };

        var playerCombatant = CreatePlayerCombatant(starter, initialAtb: 350);
        battle.Combatants.Add(playerCombatant);
        starter.InBattleId = battleId;

        // Inclui o monstro principal e opcionalmente 1 monstro adjacente livre para batalhas mais ricas
        var enemies = new List<WorldMonster> { primaryMonster };
        var extra = _monsters.Values.FirstOrDefault(m =>
            m.Id != primaryMonster.Id &&
            m.InBattleId is null &&
            m.Hp > 0 &&
            new GridPos(m.X, m.Y).ManhattanDistance(new GridPos(primaryMonster.X, primaryMonster.Y)) <= 2);

        if (extra is not null)
        {
            enemies.Add(extra);
        }

        foreach (var monster in enemies)
        {
            monster.InBattleId = battleId;
            battle.Combatants.Add(new CombatantState
            {
                Id = monster.Id,
                Name = monster.Name,
                Glyph = monster.Glyph,
                IsPlayer = false,
                Side = CombatantSide.Enemies,
                Level = monster.Level,
                Stats = monster.Stats,
                Derived = monster.Derived,
                Hp = monster.Hp,
                MaxHp = monster.Derived.MaxHp,
                Mp = monster.Derived.MaxMp,
                MaxMp = monster.Derived.MaxMp,
                Atb = _rng.Next(50, 250)
            });
        }

        var enemyNames = string.Join(", ", enemies.Select(e => e.Name));
        battle.AddLog($"Combate BTA iniciado contra {enemyNames}!");
        _battles[battleId] = battle;

        outbox.Add(new OutboundMessage(starter.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
        BroadcastLogLocked(
            outbox,
            "combat",
            $"[⚔] {starter.Record.Name} iniciou batalha contra {enemyNames} em ({battle.OriginX},{battle.OriginY})! Jogadores próximos podem ajudar com [E].");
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

        var distance = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(battle.OriginX, battle.OriginY));
        if (distance > 12)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você está longe demais da batalha para entrar.")));
            return;
        }

        var ally = CreatePlayerCombatant(player, initialAtb: 0);
        if (BtaEngine.JoinAsAlly(battle, ally))
        {
            player.InBattleId = battle.BattleId;
            var snapshot = battle.ToSnapshot();

            // Notifica imediatamente todos os jogadores na batalha
            foreach (var pId in battle.Combatants.Where(c => c.IsPlayer).Select(c => c.Id))
            {
                outbox.Add(new OutboundMessage(pId, new BattleStateMessage(snapshot)));
            }

            BroadcastLogLocked(outbox, "combat", $"[⚔] {player.Record.Name} entrou na batalha {battle.BattleId} para auxiliar os aliados!");
        }
    }

    private void HandleBattleActionLocked(ConnectedPlayer player, BattleActionIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is null || player.InBattleId != intent.BattleId)
            return;

        if (!_battles.TryGetValue(intent.BattleId, out var battle))
            return;

        if (BtaEngine.QueueAction(battle, player.Record.Id, intent.Action, intent.TargetId))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
        }
    }

    private void HandleChatLocked(ConnectedPlayer player, string text, List<OutboundMessage> outbox)
    {
        var cleaned = text.Trim();
        if (string.IsNullOrEmpty(cleaned))
            return;

        if (cleaned.Length > 140)
            cleaned = cleaned[..140];

        BroadcastLogLocked(outbox, "chat", $"{player.Record.Name}: {cleaned}");
    }

    private void AdvanceBattlesLocked(List<OutboundMessage> outbox)
    {
        var finishedIds = new List<string>();

        foreach (var battle in _battles.Values)
        {
            var tickEvents = BtaEngine.AdvanceTick(battle, _rng);

            // Sincroniza HP/MP dos combatentes vivos de volta para jogadores e monstros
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
        var enemyCombatants = battle.Combatants.Where(c => c.Side == CombatantSide.Enemies).ToList();
        var allyPlayers = battle.Combatants
            .Where(c => c.IsPlayer && _players.ContainsKey(c.Id))
            .Select(c => _players[c.Id])
            .ToList();

        var totalXp = enemyCombatants.Sum(e => 25 + (e.Level * 15));

        foreach (var enemy in enemyCombatants)
        {
            if (battle.Outcome == BattleOutcome.AlliesWon || !enemy.IsAlive)
            {
                _monsters.Remove(enemy.Id);
            }
            else if (_monsters.TryGetValue(enemy.Id, out var monster))
            {
                monster.InBattleId = null;
            }
        }

        foreach (var player in allyPlayers)
        {
            player.InBattleId = null;

            string summary;
            if (battle.Outcome == BattleOutcome.AlliesWon)
            {
                var xpGain = Math.Max(10, totalXp / Math.Max(1, allyPlayers.Count));
                var leveledUp = GrantXpLocked(player, xpGain);
                summary = leveledUp
                    ? $"Vitória! +{xpGain} XP — SUBIU PARA O NÍVEL {player.Record.Level}!"
                    : $"Vitória! Você recebeu +{xpGain} XP.";

                if (player.Record.Hp <= 0)
                {
                    player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 4);
                }
            }
            else if (battle.Outcome == BattleOutcome.Fled)
            {
                summary = "Você fugiu da batalha em segurança.";
            }
            else
            {
                player.Record.X = Map.TownSpawn.X;
                player.Record.Y = Map.TownSpawn.Y;
                player.LastZoneType = ZoneType.SafeTown;
                player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 2);
                summary = "Derrota! Você acordou na Vila Segura de Slopia com 50% de HP.";
            }

            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, summary)));
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", summary)));
        }
    }

    private static bool GrantXpLocked(ConnectedPlayer player, int xpGain)
    {
        player.Record.Xp += xpGain;
        var leveledUp = false;

        while (player.Record.Level < 100 && player.Record.Xp >= StatsCalculator.XpRequiredForNextLevel(player.Record.Level))
        {
            player.Record.Xp -= StatsCalculator.XpRequiredForNextLevel(player.Record.Level);
            player.Record.Level++;
            // Fase 1: aplica +1 ponto de forma simples até a UI de alocação da Fase 2
            player.Record.Stats = player.Record.Stats with
            {
                Str = player.Record.Stats.Str + 1,
                Vit = player.Record.Stats.Vit + 1
            };
            player.Derived = StatsCalculator.CalculateDerived(player.Record.Level, player.Record.Stats);
            player.Record.Hp = player.Derived.MaxHp;
            player.Record.Mp = player.Derived.MaxMp;
            leveledUp = true;
        }

        return leveledUp;
    }

    private void SpawnInitialMonsters()
    {
        for (var i = 0; i < TargetMonsterCount; i++)
        {
            SpawnMonsterLocked();
        }
    }

    private void SpawnMonsterLocked()
    {
        var templates = new[]
        {
            ("Goblin Errante", 'g', "#FF6655", 1, new PrimaryStats(6, 5, 3, 3, 7, 4)),
            ("Slime Ácido", 's', "#66FF88", 1, new PrimaryStats(5, 7, 4, 4, 5, 3)),
            ("Lobo Cinzento", 'w', "#CCCCCC", 2, new PrimaryStats(8, 6, 3, 4, 9, 6)),
            ("Esqueleto Vigia", 'e', "#FFEE88", 3, new PrimaryStats(9, 7, 5, 5, 7, 5))
        };

        var pick = templates[_rng.Next(templates.Length)];
        var pos = Map.FindRandomWalkableInWildPve(_rng);
        var derived = StatsCalculator.CalculateDerived(pick.Item4, pick.Item5, weaponAtk: 3, armorDef: 1);

        var monster = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = pick.Item1,
            Glyph = pick.Item2,
            ColorHex = pick.Item3,
            Level = pick.Item4,
            Stats = pick.Item5,
            Derived = derived,
            Hp = derived.MaxHp,
            X = pos.X,
            Y = pos.Y
        };

        _monsters[monster.Id] = monster;
    }

    private void WanderMonstersLocked()
    {
        var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var monster in _monsters.Values)
        {
            if (monster.InBattleId is not null || monster.Hp <= 0)
                continue;

            if (_rng.NextDouble() > 0.35)
                continue;

            var (dx, dy) = dirs[_rng.Next(dirs.Length)];
            var nx = monster.X + dx;
            var ny = monster.Y + dy;

            if (Map.IsWalkable(nx, ny) && Map.GetZoneType(nx, ny) == ZoneType.WildPve)
            {
                monster.X = nx;
                monster.Y = ny;
            }
        }
    }

    private static CombatantState CreatePlayerCombatant(ConnectedPlayer player, double initialAtb) => new()
    {
        Id = player.Record.Id,
        Name = player.Record.Name,
        Glyph = '@',
        IsPlayer = true,
        Side = CombatantSide.Allies,
        Level = player.Record.Level,
        Stats = player.Record.Stats,
        Derived = player.Derived,
        Hp = player.Record.Hp,
        MaxHp = player.Derived.MaxHp,
        Mp = player.Record.Mp,
        MaxMp = player.Derived.MaxMp,
        Atb = initialAtb
    };

    private WorldSnapshotMessage BuildWorldSnapshotLocked(ConnectedPlayer viewer)
    {
        var players = _players.Values.Select(p => p.ToSummary()).ToList();
        var monsters = _monsters.Values.Where(m => m.Hp > 0).Select(m => m.ToSummary()).ToList();
        var battles = _battles.Values
            .Where(b => b.Outcome == BattleOutcome.Ongoing)
            .Select(b => new BattleMarkerDto(
                b.BattleId,
                b.OriginX,
                b.OriginY,
                b.Combatants.Count(c => c.Side == CombatantSide.Allies && c.IsAlive),
                b.Combatants.Count(c => c.Side == CombatantSide.Enemies && c.IsAlive),
                b.IsPvp))
            .ToList();

        return new WorldSnapshotMessage(
            CurrentTick,
            Map.ZoneName,
            Map.GetZoneType(viewer.Record.X, viewer.Record.Y),
            viewer.ToSummary(),
            viewer.Record.Stats,
            viewer.Record.Xp,
            StatsCalculator.XpRequiredForNextLevel(viewer.Record.Level),
            players,
            monsters,
            battles);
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
