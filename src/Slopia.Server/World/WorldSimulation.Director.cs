using System.Text.Json;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

internal sealed class ActiveWorldEventState
{
    public required string EventId { get; init; }
    public required WorldEventType Type { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public int CenterX { get; init; }
    public int CenterY { get; init; }
    public long StartedAtTick { get; init; }
    public long ExpiresAtTick { get; init; }
    public int Progress { get; set; }
    public int Goal { get; init; }
    public string EconomyImpactSummary { get; init; } = string.Empty;
    public HashSet<string> ContributorPlayerIds { get; } = new(StringComparer.Ordinal);
    public string? DistressedNpcId { get; set; }

    public WorldEventSummaryDto ToSummary(long currentTick)
    {
        var remTicks = Math.Max(0, ExpiresAtTick - currentTick);
        var remSecs = (int)Math.Ceiling(remTicks / (double)StatsCalculator.BaseTickRateHz);
        return new WorldEventSummaryDto(EventId, Type, Title, Description, CenterX, CenterY, remSecs, Progress, Goal, EconomyImpactSummary);
    }
}

public sealed partial class WorldSimulation
{
    private const int WorldEventDurationTicks = 2400; // 120s
    private ActiveWorldEventState? _activeWorldEvent;
    private long _nextWorldEventTick;
    private int _worldEventSeq;

    private long ComputeSporadicNextEventDelay(int baseIntervalTicks)
    {
        if (baseIntervalTicks <= 0)
            return long.MaxValue / 4;
        // Intervalo esporádico com variação orgânica de 0.85x a 1.55x
        var factor = 0.85 + (_rng.NextDouble() * 0.70);
        return Math.Max(600, (long)Math.Round(baseIntervalTicks * factor));
    }

    public WorldEventType ActiveEventType => _activeWorldEvent?.Type ?? WorldEventType.None;

    public WorldEventSummaryDto? GetActiveWorldEventSummary()
    {
        lock (_simLock)
        {
            return _activeWorldEvent?.ToSummary(CurrentTick);
        }
    }

    public List<OutboundMessage> TriggerWorldEvent(WorldEventType type)
    {
        var outbox = new List<OutboundMessage>();
        lock (_simLock)
        {
            TriggerWorldEventLocked(type, outbox);
        }
        return outbox;
    }

    private WorldEventType RollNextEventType() => (_worldEventSeq % 3) switch
    {
        0 => WorldEventType.TownInvasion,
        1 => WorldEventType.MeteorFall,
        _ => WorldEventType.NpcInDistress
    };

    private void StepWorldDirectorLocked(List<OutboundMessage> outbox)
    {
        if (_activeWorldEvent is not null)
        {
            if (CurrentTick >= _activeWorldEvent.ExpiresAtTick)
            {
                ExpireActiveWorldEventLocked(outbox);
            }
            return;
        }

        if (_worldEventIntervalTicks > 0 && CurrentTick >= _nextWorldEventTick && _players.Count > 0)
        {
            TriggerWorldEventLocked(RollNextEventType(), outbox);
        }
    }

    private void TriggerWorldEventLocked(WorldEventType type, List<OutboundMessage> outbox)
    {
        if (type == WorldEventType.None)
            return;

        // Encerra evento anterior limpo se houver
        if (_activeWorldEvent is not null)
        {
            CleanupEventEntitiesLocked(_activeWorldEvent);
            _activeWorldEvent = null;
        }

        var eventId = $"evt_{++_worldEventSeq}";
        ActiveWorldEventState ev;

        switch (type)
        {
            case WorldEventType.TownInvasion:
            {
                var cx = Map.Cities[0].MaxX + 2;
                var cy = Map.TownSpawn.Y;
                ev = new ActiveWorldEventState
                {
                    EventId = eventId,
                    Type = WorldEventType.TownInvasion,
                    Title = "INVASAO DA VILA DE SLOPIA!",
                    Description = "Ondas de saqueadores atacam o portao leste! Defenda a vila para ganhar reputacao e -20% nos precos.",
                    CenterX = cx,
                    CenterY = cy,
                    StartedAtTick = CurrentTick,
                    ExpiresAtTick = CurrentTick + WorldEventDurationTicks,
                    Goal = 3,
                    EconomyImpactSummary = "Pocoes e armas +35% na vila | Defensores ganham -20%!"
                };

                for (var i = 0; i < 3; i++)
                {
                    SpawnEventMonsterLocked(
                        eventId, WorldEventType.TownInvasion,
                        name: i == 2 ? "Capitao Saqueador" : "Saqueador Invasor",
                        glyph: i == 2 ? 'K' : 'r',
                        color: "#FF3344",
                        level: i == 2 ? 4 : 2,
                        x: cx + (i % 2),
                        y: Math.Clamp(cy - 1 + i, 2, Map.Height - 2),
                        guaranteedRarePlusDrop: i == 2);
                }
                break;
            }

            case WorldEventType.MeteorFall:
            {
                var pos = Map.FindRandomWalkableInWildPve(_rng);
                ev = new ActiveWorldEventState
                {
                    EventId = eventId,
                    Type = WorldEventType.MeteorFall,
                    Title = "QUEDA DE METEORO ESTELAR!",
                    Description = $"Um meteoro caiu em ({pos.X},{pos.Y})! Monstros estelares guardam reliquias Raras+ garantidas.",
                    CenterX = pos.X,
                    CenterY = pos.Y,
                    StartedAtTick = CurrentTick,
                    ExpiresAtTick = CurrentTick + WorldEventDurationTicks,
                    Goal = 2,
                    EconomyImpactSummary = "Equipamentos +15% por demanda de expedicao | Loot Raro+ garantido!"
                };

                for (var i = 0; i < 2; i++)
                {
                    var mx = Math.Clamp(pos.X + i, 2, Map.Width - 2);
                    var my = Map.IsWalkable(mx, pos.Y) ? pos.Y : pos.Y;
                    SpawnEventMonsterLocked(
                        eventId, WorldEventType.MeteorFall,
                        name: i == 0 ? "Aberracao Meteorica" : "Golem Estelar",
                        glyph: '*',
                        color: "#CC66FF",
                        level: 5 + i,
                        x: mx,
                        y: my,
                        guaranteedRarePlusDrop: true);
                }
                break;
            }

            default: // NpcInDistress
            {
                var cx = Map.Cities[0].MaxX + 7;
                var cy = Map.TownSpawn.Y;
                var npcId = $"npc_caravana_{_worldEventSeq}";
                ev = new ActiveWorldEventState
                {
                    EventId = eventId,
                    Type = WorldEventType.NpcInDistress,
                    Title = "NPC EM PERIGO: CARAVANA EMBOSCADA!",
                    Description = $"Um mercador foi emboscado em ({cx},{cy})! Derrote os bandidos para resgata-lo (+20 Rep e desconto).",
                    CenterX = cx,
                    CenterY = cy,
                    StartedAtTick = CurrentTick,
                    ExpiresAtTick = CurrentTick + WorldEventDurationTicks,
                    Goal = 2,
                    EconomyImpactSummary = "Rotas ameaçadas (+10% precos) | Resgate concede +20 Rep e -20%!"
                };

                var distressed = new WorldNpc
                {
                    Id = npcId,
                    Name = "Viajante da Caravana",
                    Role = NpcRole.DistressedTraveler,
                    RoleLabel = "Mercador em Perigo",
                    Personality = "Mercador assustado cercado por bandidos na estrada leste.",
                    Glyph = '!',
                    ColorHex = "#FFFF55",
                    X = cx,
                    Y = cy,
                    AllowedActions = ["none"]
                };
                EnsureNpcSpriteLocked(distressed);
                _npcs[npcId] = distressed;
                ev.DistressedNpcId = npcId;

                for (var i = 0; i < 2; i++)
                {
                    SpawnEventMonsterLocked(
                        eventId, WorldEventType.NpcInDistress,
                        name: "Bandido da Estrada",
                        glyph: 'b',
                        color: "#FF8844",
                        level: 3,
                        x: cx + 1,
                        y: Math.Clamp(cy + (i == 0 ? -1 : 1), 2, Map.Height - 2),
                        guaranteedRarePlusDrop: false);
                }
                break;
            }
        }

        _activeWorldEvent = ev;
        var summary = ev.ToSummary(CurrentTick);
        _database.SaveWorldState("active_event", JsonSerializer.Serialize(summary, ProtocolSerializer.Options));

        var banner = new WorldEventBannerMessage(summary, $"[EVENTO MUNDIAL] {ev.Title} - {ev.Description}");
        foreach (var pId in _players.Keys)
        {
            outbox.Add(new OutboundMessage(pId, banner));
            outbox.Add(new OutboundMessage(pId, new LogMessage("event", $"[EVENTO] {ev.Title} ({ev.CenterX},{ev.CenterY}) — {ev.EconomyImpactSummary}")));
        }
    }

    private void SpawnEventMonsterLocked(
        string eventId,
        WorldEventType eventType,
        string name,
        char glyph,
        string color,
        int level,
        int x,
        int y,
        bool guaranteedRarePlusDrop)
    {
        var stats = new PrimaryStats(7 + level, 7 + level, 5 + level, 5 + level, 7 + level, 5);
        var derived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: 4 + level, armorDef: 2 + level);

        var skill = new SkillDefinition
        {
            Id = $"evt_sk_{eventId}_{_monsterSeq}",
            Name = eventType == WorldEventType.MeteorFall ? "Pulso Estelar" : "Investida Feroz",
            Description = "Habilidade especial de criatura de evento mundial.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = eventType == WorldEventType.MeteorFall ? ElementType.Arcane : ElementType.Fire,
            MpCost = 8,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = eventType == WorldEventType.MeteorFall ? StatKind.Mag : StatKind.Str,
                    Multiplier = 1.30,
                    DamageType = eventType == WorldEventType.MeteorFall ? DamageType.Magical : DamageType.Physical,
                    Element = eventType == WorldEventType.MeteorFall ? ElementType.Arcane : ElementType.Fire
                }
            ]
        };

        var monster = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = name,
            Glyph = glyph,
            ColorHex = color,
            Level = level,
            Stats = stats,
            Derived = derived,
            Skills = [skill],
            Hp = derived.MaxHp,
            Mp = derived.MaxMp,
            X = x,
            Y = y,
            HomeX = x,
            HomeY = y,
            IsAggressive = true,
            AggroRadius = 5,
            WorldEventId = eventId,
            EventType = eventType,
            GuaranteedRarePlusDrop = guaranteedRarePlusDrop
        };

        EnsureMonsterSpriteLocked(monster, Map.GetBiome(x, y, 0));
        _monsters[monster.Id] = monster;
    }

    private void NotifyWorldEventMonsterDefeatedLocked(
        List<WorldMonster> defeatedMonsters,
        List<ConnectedPlayer> victoriousPlayers,
        List<OutboundMessage> outbox)
    {
        if (_activeWorldEvent is null)
            return;

        var matching = defeatedMonsters.Count(m => m.WorldEventId == _activeWorldEvent.EventId);
        if (matching == 0)
            return;

        _activeWorldEvent.Progress = Math.Min(_activeWorldEvent.Goal, _activeWorldEvent.Progress + matching);
        foreach (var p in victoriousPlayers)
        {
            _activeWorldEvent.ContributorPlayerIds.Add(p.Record.Id);
        }

        if (_activeWorldEvent.Progress >= _activeWorldEvent.Goal)
        {
            CompleteActiveWorldEventLocked(outbox);
        }
        else
        {
            var summary = _activeWorldEvent.ToSummary(CurrentTick);
            var banner = new WorldEventBannerMessage(summary, $"[EVENTO] {_activeWorldEvent.Title} ({summary.Progress}/{summary.Goal})");
            foreach (var pId in _players.Keys)
            {
                outbox.Add(new OutboundMessage(pId, banner));
            }
        }
    }

    private void CompleteActiveWorldEventLocked(List<OutboundMessage> outbox)
    {
        if (_activeWorldEvent is null) return;

        var completed = _activeWorldEvent;
        CleanupEventEntitiesLocked(completed);
        _activeWorldEvent = null;
        _nextWorldEventTick = CurrentTick + ComputeSporadicNextEventDelay(_worldEventIntervalTicks);

        var (goldReward, xpReward, repReward, grantDefenderDiscount) = completed.Type switch
        {
            WorldEventType.TownInvasion => (150, 120, 18, true),
            WorldEventType.MeteorFall => (180, 150, 12, false),
            WorldEventType.NpcInDistress => (130, 110, 20, true),
            _ => (100, 80, 10, false)
        };

        foreach (var contributorId in completed.ContributorPlayerIds)
        {
            if (_players.TryGetValue(contributorId, out var p))
            {
                p.Record.Gold += goldReward;
                GrantXpLocked(p, xpReward);
                AdjustPlayerReputationWithTownLocked(p.Record.Id, repReward, grantDefenderDiscount);
                _database.SavePlayer(p.Record);

                var discountTag = grantDefenderDiscount ? " + Desconto de Defensor (-20% nas lojas)!" : "";
                outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("event", $"[RECOMPENSA EVENTO] +{goldReward}g, +{xpReward} XP, +{repReward} Reputação na vila{discountTag}")));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }
        }

        _database.SaveWorldState("active_event", "null");

        var msg = $"[EVENTO CONCLUÍDO] {completed.Title} foi superado pelos heróis de Slopia! Preços da vila normalizados.";
        foreach (var pId in _players.Keys)
        {
            outbox.Add(new OutboundMessage(pId, new WorldEventBannerMessage(null, msg)));
            outbox.Add(new OutboundMessage(pId, new LogMessage("event", msg)));
        }
    }

    private void ExpireActiveWorldEventLocked(List<OutboundMessage> outbox)
    {
        if (_activeWorldEvent is null) return;

        var expired = _activeWorldEvent;
        CleanupEventEntitiesLocked(expired);
        _activeWorldEvent = null;
        _nextWorldEventTick = CurrentTick + ComputeSporadicNextEventDelay(_worldEventIntervalTicks);
        _database.SaveWorldState("active_event", "null");

        // Se a invasão não foi contida, reduz temporariamente estoque da vila (preços sobem pela oferta/demanda!)
        if (expired.Type == WorldEventType.TownInvasion)
        {
            foreach (var st in _economyLedger.Values)
            {
                st.Stock = Math.Max(1, st.Stock - 3);
                _database.UpsertEconomyStock(st);
            }
        }

        var msg = $"[EVENTO ENCERRADO] {expired.Title} terminou sem defesa total. Estoques locais sofreram impacto!";
        foreach (var pId in _players.Keys)
        {
            outbox.Add(new OutboundMessage(pId, new WorldEventBannerMessage(null, msg)));
            outbox.Add(new OutboundMessage(pId, new LogMessage("event", msg)));
        }
    }

    private void CleanupEventEntitiesLocked(ActiveWorldEventState ev)
    {
        foreach (var mId in _monsters.Values.Where(m => m.WorldEventId == ev.EventId && m.InBattleId is null).Select(m => m.Id).ToList())
        {
            _monsters.Remove(mId);
        }

        if (!string.IsNullOrWhiteSpace(ev.DistressedNpcId))
        {
            _npcs.Remove(ev.DistressedNpcId);
        }
    }
}
