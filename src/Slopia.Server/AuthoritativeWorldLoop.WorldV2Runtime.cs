using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;

namespace Slopia.Server;

public sealed record PlayerDeathTelemetryRecord(
    TileCoord Position,
    int VictimLevel,
    string KillerIdOrName,
    ulong Tick);

public sealed record HuntLapTelemetryRecord(
    string HuntId,
    string CharacterId,
    double DurationSeconds,
    bool CompletedFullLap,
    bool AbandonedDueToDanger,
    ulong RecordedAtTick);

public sealed class WorldHuntTelemetryRecorder
{
    private readonly List<PlayerDeathTelemetryRecord> _deaths = [];
    private readonly List<HuntLapTelemetryRecord> _laps = [];

    public IReadOnlyList<PlayerDeathTelemetryRecord> Deaths => _deaths;
    public IReadOnlyList<HuntLapTelemetryRecord> HuntLaps => _laps;

    public void RecordDeath(TileCoord pos, int level, string killer, ulong tick) =>
        _deaths.Add(new PlayerDeathTelemetryRecord(pos, level, killer, tick));

    public void RecordHuntLap(string huntId, string charId, double durationSec, bool completed, bool abandoned, ulong tick) =>
        _laps.Add(new HuntLapTelemetryRecord(huntId, charId, durationSec, completed, abandoned, tick));

    public IReadOnlyList<(TileCoord Pos, int DeathCount)> BuildDeathHeatmap(sbyte? filterZ = null) =>
        _deaths
            .Where(d => !filterZ.HasValue || d.Position.Z == filterZ.Value)
            .GroupBy(d => d.Position)
            .Select(g => (g.Key, g.Count()))
            .ToList();
}

public sealed class LiveSimulatedNpcState
{
    public required string NpcSpecId { get; init; }
    public required ulong EntityId { get; set; }
    public required string DisplayName { get; init; }
    public required SimulatedNpcArchetype Archetype { get; init; }
    public required SimulatedNpcPersonality Personality { get; init; }
    public required ushort OutfitId { get; init; }
    public required int Level { get; init; }
    public required IReadOnlyList<TileCoord> PatrolRoute { get; init; }
    public required IReadOnlyList<string> ShortBarks { get; init; }
    public int PatrolIndex { get; set; }
    public int HealingPotionsRemaining { get; set; } = 6;
    public ulong NextAiEvalTick { get; set; }
    public ulong NextBarkTick { get; set; }
    public ulong RespawnAtTick { get; set; }
    public bool IsDeadWaitingRespawn { get; set; }
    public string LastUtilityDecision { get; set; } = "Patrol";

    /// <summary>
    /// Itens roubados de corpos de jogadores mortos, mantidos neste NPC hostil até que seja caçado e derrotado!
    /// </summary>
    public List<(string OriginalOwnerCharId, OwnedItemStack Item)> StolenPlayerItems { get; } = [];
    public List<OwnedItemStack> LootedMonsterItems { get; } = [];
}

public sealed record ActiveWorldDynamicEvent(
    string EventInstanceId,
    WorldDynamicEventKind Kind,
    string Title,
    string WorldAnnouncement,
    string CluesText,
    TileCoord FocalTile,
    ulong StartedAtTick,
    ulong ExpiresAtTick,
    ulong? SpawnedEntityId = null,
    bool IsCompleted = false);

public sealed partial class LiveActorState
{
    public string? OwningHuntId { get; set; }
    public ulong CalibratedRespawnTicks { get; set; }
    public bool IsSimulatedAdventurerNpc { get; set; }
    public string? SimulatedNpcSpecId { get; set; }
    public Dictionary<string, int> BossKillsWithoutRareDrop { get; } = new(StringComparer.Ordinal);
    public HashSet<string> ClaimedWorldChestIds { get; } = new(StringComparer.Ordinal);

    // Telemetria em jogo de voltas e abandonos de hunt
    public string? CurrentHuntTelemetryId { get; set; }
    public ulong CurrentHuntEnteredTick { get; set; }
    public HashSet<int> CurrentHuntVisitedQuarterIndices { get; } = [];
    public bool CurrentHuntTookDangerHit { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    public BakedWorldDocument? ActiveBakedWorld { get; private set; }
    public WorldHuntTelemetryRecorder WorldTelemetry { get; } = new();

    private readonly Dictionary<string, LiveSimulatedNpcState> _simulatedNpcs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _nextRareBossTickByHunt = new(StringComparer.Ordinal);
    private readonly List<ActiveWorldDynamicEvent> _worldEventHistory = [];
    private ActiveWorldDynamicEvent? _activeWorldEvent;
    private WorldDynamicEventKind? _lastWorldEventKind;
    private ulong _nextWorldEventTick = 72_000; // ~1h a 20 Hz
    private readonly List<string> _dynamicMerchantRumors = [];

    public IReadOnlyDictionary<string, LiveSimulatedNpcState> SimulatedNpcs => _simulatedNpcs;
    public ActiveWorldDynamicEvent? ActiveWorldEvent => _activeWorldEvent;
    public IReadOnlyList<ActiveWorldDynamicEvent> WorldEventHistory => _worldEventHistory;
    public IReadOnlyList<string> DynamicMerchantRumors => _dynamicMerchantRumors;
    public int DeferredInSightRespawnCount { get; private set; }

    /// <summary>
    /// Carrega um mapa fixo aprovado (BakedWorldDocument) já populado em Grid:
    /// instancia todos os spawns calibrados de hunts, bosses de dungeons, NPCs Utility-AI e agenda eventos mundiais.
    /// </summary>
    public void LoadBakedWorldDocument(BakedWorldDocument doc)
    {
        lock (_worldGate)
        {
            ActiveBakedWorld = doc;
            var content = _contentStore.Current;
            var rules = content.WorldGenV2.Rules;

            foreach (var sp in doc.Spawns)
            {
                if (!content.Monsters.ContainsKey(sp.MonsterTemplateId))
                    continue;
                if (SpawnMonsterFromTemplate(sp.MonsterTemplateId, sp.Position, outbox: null,
                        owningHuntId: sp.OwningHuntId, calibratedRespawnTicks: (ulong)Math.Max(200, sp.RespawnTicks)))
                {
                    // Spawnado com sucesso
                }
            }

            foreach (var npcSpec in doc.SimulatedNpcs)
            {
                SpawnSimulatedAdventurerNpc(npcSpec);
            }

            // Agenda janela inicial de boss raro por hunt (média 1-2h) e próximo evento mundial (1-2h)
            foreach (var hunt in doc.Hunts)
            {
                var minSec = Math.Max(60, rules.RareHuntBossMeanIntervalMinSeconds);
                var maxSec = Math.Max(minSec + 60, rules.RareHuntBossMeanIntervalMaxSeconds);
                var sec = minSec + _rng.NextInt(0, maxSec - minSec + 1);
                _nextRareBossTickByHunt[hunt.HuntId] = CurrentTick + SimClock.MsToTicks(sec * 1000);
            }

            var evMin = Math.Max(60, rules.WorldEventMeanIntervalMinSeconds);
            var evMax = Math.Max(evMin + 60, rules.WorldEventMeanIntervalMaxSeconds);
            var evSec = evMin + _rng.NextInt(0, evMax - evMin + 1);
            _nextWorldEventTick = CurrentTick + SimClock.MsToTicks(evSec * 1000);
        }
    }

    private OwnedItemStack CreateOwnedItemInstance(string templateId, int quantity) =>
        new($"item_{AllocateObjectSequence()}", templateId, Math.Max(1, quantity), null);

    public bool IsInsideCityOrStarterSafeZone(TileCoord coord)
    {
        var rules = _contentStore.Current.WorldGenV2.Rules;
        if (coord.Z == 0)
        {
            var origin = ActiveBakedWorld?.StarterTempleSpawn ?? StarterRegionMapBuilder.TempleSpawn;
            if (coord.ChebyshevDistance2D(origin) <= rules.StarterSafeRadiusSqm)
                return true;
            if (_grid.TryGetRichCell(coord, out var cell) && (cell.SemanticFlags & TileSemanticFlags.StarterSafeRegion) != 0)
                return true;
            if (ActiveBakedWorld is not null)
            {
                foreach (var city in ActiveBakedWorld.Cities)
                {
                    if (city.Bounds.Contains(coord.X, coord.Y))
                        return true;
                }
            }
            if (IsInfiniteWorldV3Enabled)
            {
                foreach (var reg in _loadedMacroRegions.Values)
                {
                    if (reg.City.Bounds.Contains(coord.X, coord.Y))
                        return true;
                }
            }
        }
        return _grid.IsProtectionZone(coord);
    }

    /// <summary>
    /// Proteção contra azar (Pity System) para drop de itens raros de bosses:
    /// a chance sobe a cada kill sem raro e garante drop no teto configurável em worldgen_v2_rules.json!
    /// </summary>
    public double ComputeEffectiveBossRareDropChance(LiveActorState killer, string bossTemplateId, double baseChance)
    {
        var rules = _contentStore.Current.WorldGenV2.Rules;
        var dryKills = killer.BossKillsWithoutRareDrop.GetValueOrDefault(bossTemplateId);
        if (dryKills >= rules.MaxDryKillsBeforeGuaranteedBossRare)
            return 1.0;
        var luck = GetEffectiveLuckBonus(killer);
        var boostedBase = baseChance * (1.0 + (luck * 1.50));
        return Math.Clamp(boostedBase + (dryKills * rules.BossRarePityBonusPerDryKill), 0.0, 1.0);
    }

    public void RecordBossRareDropOutcome(LiveActorState killer, string bossTemplateId, bool droppedRare)
    {
        if (droppedRare)
            killer.BossKillsWithoutRareDrop[bossTemplateId] = 0;
        else
        {
            var extraPity = GetEffectiveLuckBonus(killer) > 0.0 && _rng.NextDouble01() < GetEffectiveLuckBonus(killer) ? 1 : 0;
            killer.BossKillsWithoutRareDrop[bossTemplateId] = killer.BossKillsWithoutRareDrop.GetValueOrDefault(bossTemplateId) + 1 + extraPity;
        }
    }

    private bool IsAnyHumanPlayerNearTile(TileCoord tile, int radiusSqm)
    {
        foreach (var actor in _actors.Values)
        {
            if (!IsHumanPlayer(actor)) continue;
            if (_grid.GetEntity(actor.EntityId) is { } body &&
                body.Position.Z == tile.Z &&
                body.Position.ChebyshevDistance2D(tile) <= radiusSqm)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Respawn calibrado de hunts: NUNCA renasce monstros à vista do jogador (Chebyshev <= OutOfSightRespawnRadiusSqm)!
    /// </summary>
    private bool TryProcessOutOfSightRespawn(ScheduledRespawn r, List<OutboundEnvelope> outbox)
    {
        if (IsInfiniteWorldV3Enabled && r.ScaledTargetLevel > 0)
        {
            var sightRadiusV3 = _contentStore.Current.WorldGenV3.OutOfSightRespawnRadiusSqm;
            if (IsAnyHumanPlayerNearTile(r.SpawnOrigin, sightRadiusV3))
            {
                DeferredInSightRespawnCount++;
                if (r.OwningHuntId is not null && _activeInfiniteHuntsById.TryGetValue(r.OwningHuntId, out var infHunt))
                {
                    foreach (var wp in infHunt.LoopWaypoints)
                    {
                        if (!IsAnyHumanPlayerNearTile(wp, sightRadiusV3) && _grid.IsWalkableTerrain(wp))
                        {
                            return SpawnScaledInfiniteMonsterLocked(
                                new InfiniteMonsterSpawnSpec($"resp_{AllocateObjectSequence()}", r.MonsterTemplateId, r.ScaledTargetLevel, wp, (int)r.CalibratedRespawnTicks, r.OwningHuntId, r.HuntFocus, r.GuardedChestId, r.OwningDungeonId, r.IsDungeonFinalBoss, r.IsElite, r.DungeonFloorDepth, r.IsDungeonMiniBoss),
                                r.OwningRegionKey ?? "0,0", outbox, isHuntOneHourBoss: false);
                        }
                    }
                }
                _pendingRespawns.Add(r with { RespawnAtTick = CurrentTick + 120 });
                return false;
            }

            return SpawnScaledInfiniteMonsterLocked(
                new InfiniteMonsterSpawnSpec($"resp_{AllocateObjectSequence()}", r.MonsterTemplateId, r.ScaledTargetLevel, r.SpawnOrigin, (int)r.CalibratedRespawnTicks, r.OwningHuntId, r.HuntFocus, r.GuardedChestId, r.OwningDungeonId, r.IsDungeonFinalBoss, r.IsElite, r.DungeonFloorDepth, r.IsDungeonMiniBoss),
                r.OwningRegionKey ?? "0,0", outbox, isHuntOneHourBoss: false);
        }

        if (ActiveBakedWorld is null && r.OwningHuntId is null)
            return SpawnMonsterFromTemplate(r.MonsterTemplateId, r.SpawnOrigin, outbox);

        var sightRadius = _contentStore.Current.WorldGenV2.Rules.OutOfSightRespawnRadiusSqm;
        if (IsAnyHumanPlayerNearTile(r.SpawnOrigin, sightRadius))
        {
            // Adia o respawn (ou realoca para outro waypoint da mesma hunt fora da visão de qualquer jogador)
            DeferredInSightRespawnCount++;
            if (r.OwningHuntId is not null && ActiveBakedWorld is not null)
            {
                var hunt = ActiveBakedWorld.Hunts.FirstOrDefault(h => h.HuntId == r.OwningHuntId);
                if (hunt is not null)
                {
                    foreach (var wp in hunt.MainLoopWaypoints)
                    {
                        if (!IsAnyHumanPlayerNearTile(wp, sightRadius) && _grid.IsWalkableTerrain(wp))
                            return SpawnMonsterFromTemplate(r.MonsterTemplateId, wp, outbox, r.OwningHuntId, r.CalibratedRespawnTicks);
                    }
                }
            }
            _pendingRespawns.Add(r with { RespawnAtTick = CurrentTick + 120 }); // Reagenda +6s fora de vista
            return false;
        }

        return SpawnMonsterFromTemplate(r.MonsterTemplateId, r.SpawnOrigin, outbox, r.OwningHuntId, r.CalibratedRespawnTicks);
    }

    // =========================================================================
    // INTERAÇÃO COM ELEMENTOS DO MUNDO (PORTAS, CHAVES, ALAVANCAS, BARCOS, BAÚS, CORDA, PÁ, ATALHO PÓS-BOSS)
    // =========================================================================
    private void HandleInteractWorldTileIntent(LiveActorState actor, InteractWorldTileIntentPacket pkt, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || body.Position.Z != pkt.Tile.Z)
            return;

        var cell = _grid.GetRichCell(pkt.Tile);

        // Mundo Infinito v3: Waystones (alcance <= 4), Baús Protegidos por Guardiões com Cooldown e Portais Pós-Boss!
        if (TryHandleInfiniteWorldInteractTileLocked(actor, pkt.Tile, cell, outbox))
            return;

        if (body.Position.ChebyshevDistance2D(pkt.Tile) > 2)
            return;

        // 1. Portas (abertas/fechadas + verificação de chave real de dungeon!)
        if (cell.Ground is TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor)
        {
            if (cell.Ground == TerrainTileKind.ClosedDoor && ActiveBakedWorld is not null)
            {
                var keyDoor = ActiveBakedWorld.Dungeons
                    .SelectMany(d => d.KeyDoors)
                    .FirstOrDefault(kd => kd.Tile == pkt.Tile);
                if (!string.IsNullOrEmpty(keyDoor.RequiredKeyItemId))
                {
                    var hasKey = actor.CarriedItems.Any(i => i.TemplateId.Equals(keyDoor.RequiredKeyItemId, StringComparison.Ordinal));
                    if (!hasKey)
                    {
                        outbox.Add(new OutboundEnvelope(actor.EntityId,
                            new SystemLogMessagePacket(2, $"Esta porta exige a chave '{keyDoor.RequiredKeyItemId}'.")));
                        return;
                    }
                }
            }

            var nextGround = cell.Ground == TerrainTileKind.ClosedDoor ? TerrainTileKind.OpenDoor : TerrainTileKind.ClosedDoor;
            _grid.SetRichCell(pkt.Tile, cell with { Ground = nextGround });
            RefreshViewportForNearbyPlayers(pkt.Tile, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId,
                new SystemLogMessagePacket(2, nextGround == TerrainTileKind.OpenDoor ? "Porta destrancada e aberta." : "Porta fechada.")));
            return;
        }

        // 2. Atalho de saída pós-boss!
        if (cell.Prop == TilePropKind.DungeonShortcutPortal && ActiveBakedWorld is not null)
        {
            var dng = ActiveBakedWorld.Dungeons.FirstOrDefault(d => d.PostBossExitShortcutTile == pkt.Tile);
            var dest = dng?.PostBossSurfaceReturnTile ?? ActiveBakedWorld.StarterTempleSpawn;
            if (_grid.TryTeleportEntity(actor.EntityId, dest))
            {
                SendViewportIfMovedFar(actor, dest, force: true, outbox);
                SyncObserverAoi(actor, outbox);
                outbox.Add(new OutboundEnvelope(actor.EntityId,
                    new SystemLogMessagePacket(2, "Você atravessou o atalho de saída pós-boss de volta à superfície!")));
            }
            return;
        }

        // 3. Baús protegidos de dungeon / ruína / segredo (dá chave real ou tesouro!)
        if (cell.Prop == TilePropKind.TreasureChest)
        {
            var chestKey = $"{pkt.Tile.X},{pkt.Tile.Y},{pkt.Tile.Z}";
            if (!actor.ClaimedWorldChestIds.Add(chestKey))
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(2, "Este baú já foi saqueado por você.")));
                return;
            }

            var rewardTemplate = "vital_elixir_flask";
            if (ActiveBakedWorld is not null)
            {
                var found = ActiveBakedWorld.Dungeons
                    .SelectMany(d => d.ProtectedChests)
                    .FirstOrDefault(c => c.Tile == pkt.Tile);
                if (!string.IsNullOrEmpty(found.RewardItemTemplateId))
                    rewardTemplate = found.RewardItemTemplateId;
            }

            if (_contentStore.Current.Items.ContainsKey(rewardTemplate))
            {
                var item = CreateOwnedItemInstance(rewardTemplate, 1);
                actor.CarriedItems.Add(item);
                SendInventorySync(actor, outbox);
                outbox.Add(new OutboundEnvelope(actor.EntityId,
                    new SystemLogMessagePacket(1, $"Você abriu o baú e recebeu '{rewardTemplate}'!")));
            }
            return;
        }

        // 4. Alavanca de atalho desbloqueável!
        if (cell.Prop is TilePropKind.LeverOff or TilePropKind.LeverOn)
        {
            var turningOn = cell.Prop == TilePropKind.LeverOff;
            _grid.SetRichCell(pkt.Tile, cell with { Prop = turningOn ? TilePropKind.LeverOn : TilePropKind.LeverOff });
            if (ActiveBakedWorld is not null)
            {
                foreach (var sec in ActiveBakedWorld.Secrets.Where(s => s.TriggerTile == pkt.Tile))
                {
                    var sc = _grid.GetRichCell(sec.DestinationOrUnlockedTile);
                    _grid.SetRichCell(sec.DestinationOrUnlockedTile, sc with { SemanticFlags = sc.SemanticFlags & ~TileSemanticFlags.ShortcutLocked });
                }
            }
            RefreshViewportForNearbyPlayers(pkt.Tile, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(2, "Você puxou a alavanca! Um atalho próximo foi destravado.")));
            return;
        }

        // 5. Viagem de Barco entre portos!
        if (cell.Prop == TilePropKind.BoatHull && ActiveBakedWorld is not null)
        {
            var route = ActiveBakedWorld.BoatRoutes.FirstOrDefault(r =>
                r.FromBoatTile.Z == pkt.Tile.Z && r.FromBoatTile.ChebyshevDistance2D(pkt.Tile) <= 3);
            if (route is not null)
            {
                if (actor.Gold < route.FareGold)
                {
                    outbox.Add(new OutboundEnvelope(actor.EntityId,
                        new SystemLogMessagePacket(2, $"Passagem marítima custa {route.FareGold} ouro.")));
                    return;
                }
                actor.Gold -= route.FareGold;
                if (_grid.TryTeleportEntity(actor.EntityId, route.ToArrivalTile))
                {
                    SendInventorySync(actor, outbox);
                    SendViewportIfMovedFar(actor, route.ToArrivalTile, force: true, outbox);
                    SyncObserverAoi(actor, outbox);
                    outbox.Add(new OutboundEnvelope(actor.EntityId,
                        new SystemLogMessagePacket(2, $"Viagem de barco concluída até {route.ToCityId} (-{route.FareGold} ouro).")));
                }
            }
            return;
        }

        // 6. Monte de Pá (ShovelMound) -> abre entrada para gruta secreta Z-1 usando Pá de Escavação!
        if (cell.Prop == TilePropKind.ShovelMound)
        {
            var hasShovel = actor.CarriedItems.Any(i => i.TemplateId.Equals("sturdy_shovel", StringComparison.Ordinal));
            if (!hasShovel)
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId,
                    new SystemLogMessagePacket(2, "A terra aqui parece fofa... você precisa de uma Pá de Escavação (sturdy_shovel).")));
                return;
            }
            var below = new TileCoord(pkt.Tile.X, pkt.Tile.Y, (sbyte)(pkt.Tile.Z - 1));
            if (_grid.TryTeleportEntity(actor.EntityId, below))
            {
                SendViewportIfMovedFar(actor, below, force: true, outbox);
                SyncObserverAoi(actor, outbox);
                outbox.Add(new OutboundEnvelope(actor.EntityId,
                    new SystemLogMessagePacket(2, "Você cavou o monte de terra e descobriu uma gruta secreta!")));
            }
            return;
        }

        // 7. Ponto de Corda (RopeSpotUp) -> sobe para Z+1 usando Corda de Explorador!
        if (cell.Ground == TerrainTileKind.RopeSpotUp)
        {
            var hasRope = actor.CarriedItems.Any(i => i.TemplateId.Equals("explorers_rope", StringComparison.Ordinal));
            if (!hasRope)
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId,
                    new SystemLogMessagePacket(2, "Você precisa de uma Corda de Explorador (explorers_rope) para subir este ponto.")));
                return;
            }
            var above = new TileCoord(pkt.Tile.X, pkt.Tile.Y, (sbyte)(pkt.Tile.Z + 1));
            if (_grid.TryTeleportEntity(actor.EntityId, above))
            {
                SendViewportIfMovedFar(actor, above, force: true, outbox);
                SyncObserverAoi(actor, outbox);
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(2, "Você escalou de volta com a corda!")));
            }
        }
    }

    // =========================================================================
    // TICK DA RUNTIME WORLD V2: NPCS UTILITY-AI, BOSSES RAROS, EVENTOS MUNDIAIS E TELEMETRIA DE HUNTS
    // =========================================================================
    private void StepWorldV2Runtime(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (ActiveBakedWorld is null)
            return;

        StepSimulatedAdventurerNpcs(content, outbox);
        StepRareHuntBossesAndWorldEvents(content, outbox);
        if (CurrentTick % 20 == 0)
            StepPlayerHuntTelemetryAndSignalizedTraps(outbox);
    }

    private void SpawnSimulatedAdventurerNpc(BakedSimulatedNpcSpec spec)
    {
        var spawn = spec.PatrolWaypoints.Count > 0 ? spec.PatrolWaypoints[0] : new TileCoord(4, 12, 0);
        var entityId = ++_nextEntityId;
        var maxHp = 180 + (spec.Level * 28);
        var actor = new LiveActorState
        {
            EntityId = entityId,
            CharacterId = spec.NpcActorId,
            Name = spec.DisplayName,
            IsMonster = spec.Archetype == SimulatedNpcArchetype.HostileRenegade,
            IsNpc = spec.Archetype != SimulatedNpcArchetype.HostileRenegade,
            IsSimulatedAdventurerNpc = true,
            SimulatedNpcSpecId = spec.NpcActorId,
            HomeSpawn = spawn,
            OutfitId = spec.OutfitId,
            Level = spec.Level,
            MaxHp = maxHp,
            Hp = maxHp,
            BaseAttackPower = 18 + (spec.Level * 4),
            BaseDefense = 8 + (spec.Level * 2),
            AggroRadiusSqm = spec.Archetype == SimulatedNpcArchetype.HostileRenegade ? 6 : 0,
            LeashRadiusSqm = 18
        };

        if (!TrySpawnActor(actor, spawn, baseStepTicks: 6, outbox: null))
            return;

        _simulatedNpcs[spec.NpcActorId] = new LiveSimulatedNpcState
        {
            NpcSpecId = spec.NpcActorId,
            EntityId = entityId,
            DisplayName = spec.DisplayName,
            Archetype = spec.Archetype,
            Personality = spec.Personality,
            OutfitId = spec.OutfitId,
            Level = spec.Level,
            PatrolRoute = spec.PatrolWaypoints,
            ShortBarks = spec.ShortBarkKeys,
            NextAiEvalTick = CurrentTick + 10,
            NextBarkTick = CurrentTick + 120
        };
    }

    private void StepSimulatedAdventurerNpcs(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var rules = content.WorldGenV2.Rules;

        foreach (var npc in _simulatedNpcs.Values)
        {
            if (npc.IsDeadWaitingRespawn)
            {
                if (CurrentTick >= npc.RespawnAtTick)
                {
                    npc.IsDeadWaitingRespawn = false;
                    npc.HealingPotionsRemaining = 6;
                    var spec = ActiveBakedWorld?.SimulatedNpcs.FirstOrDefault(s => s.NpcActorId == npc.NpcSpecId);
                    if (spec is not null)
                        RespawnExistingSimulatedNpc(npc, spec, outbox);
                }
                continue;
            }

            if (CurrentTick < npc.NextAiEvalTick)
                continue;
            npc.NextAiEvalTick = CurrentTick + 10;

            if (!_actors.TryGetValue(npc.EntityId, out var actor) || _grid.GetEntity(npc.EntityId) is not { } body)
                continue;

            var hpRatio = actor.Hp / (double)Math.Max(1, actor.MaxHp);
            var healThreshold = npc.Personality switch
            {
                SimulatedNpcPersonality.Cautious => 0.65,
                SimulatedNpcPersonality.Helpful => 0.55,
                SimulatedNpcPersonality.Greedy => 0.45,
                _ => 0.35
            };

            // 1) Utility: Curar com poção
            if (hpRatio < healThreshold && npc.HealingPotionsRemaining > 0)
            {
                npc.HealingPotionsRemaining--;
                var heal = Math.Max(25, actor.MaxHp / 3);
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                npc.LastUtilityDecision = "Heal";
                BroadcastToAoiPlayers(body.Position,
                    new CombatHitEventPacket(actor.EntityId, actor.EntityId, body.Position, heal, IsHeal: true, IsCritical: false, 0, actor.Hp, actor.MaxHp), outbox);
                continue;
            }

            // 2) Utility: Fugir se HP crítico e sem poções
            var fleeThreshold = npc.Personality == SimulatedNpcPersonality.Cautious ? 0.42 : 0.24;
            if (hpRatio < fleeThreshold && npc.HealingPotionsRemaining <= 0)
            {
                npc.LastUtilityDecision = "Flee";
                actor.LockedTargetEntityId = 0;
                if (npc.PatrolRoute.Count > 0)
                    TryStepToward(actor, npc.PatrolRoute[0], outbox);
                continue;
            }

            // 3) Utility: Saquear corpos / Roubar loot de morte de jogador (NUNCA em cidade ou área de iniciantes!)
            var nearbyCorpse = _worldCorpses.Values.FirstOrDefault(c =>
                c.Position.Z == body.Position.Z &&
                c.Position.ChebyshevDistance2D(body.Position) <= 4 &&
                c.DroppedItems.Count > 0);
            if (nearbyCorpse is not null && (npc.Archetype == SimulatedNpcArchetype.HostileRenegade || npc.Personality == SimulatedNpcPersonality.Greedy))
            {
                var isPlayerDeathCorpse = !string.IsNullOrWhiteSpace(nearbyCorpse.VictimCharacterId) &&
                    !nearbyCorpse.VictimCharacterId.StartsWith("mon_", StringComparison.Ordinal) &&
                    !nearbyCorpse.OwnerNameOrKey.StartsWith("monster.", StringComparison.Ordinal);

                if (isPlayerDeathCorpse && npc.Archetype == SimulatedNpcArchetype.HostileRenegade && !IsInsideCityOrStarterSafeZone(nearbyCorpse.Position))
                {
                    if (nearbyCorpse.Position.ChebyshevDistance2D(body.Position) <= 1)
                    {
                        foreach (var stolen in nearbyCorpse.DroppedItems)
                        {
                            npc.StolenPlayerItems.Add((nearbyCorpse.VictimCharacterId, stolen));
                        }
                        var stolenCount = nearbyCorpse.DroppedItems.Count;
                        _worldCorpses[nearbyCorpse.CorpseId] = nearbyCorpse with { DroppedItems = [] };
                        npc.LastUtilityDecision = "StealPlayerCorpse";
                        var rumor = $"Rumor de Mercador: {npc.DisplayName} saqueou {stolenCount} item(ns) perto de ({body.Position.X}, {body.Position.Y})! Caçe-o para recuperar.";
                        _dynamicMerchantRumors.Add(rumor);
                        if (_dynamicMerchantRumors.Count > 12)
                            _dynamicMerchantRumors.RemoveAt(0);
                        BroadcastToAoiPlayers(body.Position, new SpeechBubblePacket(actor.EntityId, npc.DisplayName, body.Position, 0, "Achado nao e roubado!"), outbox);
                    }
                    else
                    {
                        npc.LastUtilityDecision = "ApproachLoot";
                        TryStepToward(actor, nearbyCorpse.Position, outbox);
                    }
                    continue;
                }
            }

            // 4) Utility: Hostil NUNCA ataca dentro de cidade ou região inicial segura!
            if (npc.Archetype == SimulatedNpcArchetype.HostileRenegade && IsInsideCityOrStarterSafeZone(body.Position))
            {
                actor.LockedTargetEntityId = 0;
                npc.LastUtilityDecision = "LeaveSafeZone";
            }

            // 5) Utility: Patrulha & Falas Curtas / Rumores de Mercadores
            if (npc.PatrolRoute.Count > 1 && CurrentTick >= body.NextStepAllowedTick)
            {
                var wp = npc.PatrolRoute[npc.PatrolIndex % npc.PatrolRoute.Count];
                if (body.Position.ChebyshevDistance2D(wp) <= 1)
                    npc.PatrolIndex = (npc.PatrolIndex + 1) % npc.PatrolRoute.Count;
                else
                    TryStepToward(actor, wp, outbox);
                npc.LastUtilityDecision = "Patrol";
            }

            if (CurrentTick >= npc.NextBarkTick)
            {
                npc.NextBarkTick = CurrentTick + 360;
                string bark;
                if (npc.Archetype == SimulatedNpcArchetype.WanderingMerchant && _dynamicMerchantRumors.Count > 0)
                    bark = _dynamicMerchantRumors[^1];
                else if (npc.ShortBarks.Count > 0)
                    bark = npc.ShortBarks[(int)(CurrentTick % (ulong)npc.ShortBarks.Count)];
                else
                    bark = "Estradas perigosas hoje...";
                BroadcastToAoiPlayers(body.Position, new SpeechBubblePacket(actor.EntityId, npc.DisplayName, body.Position, 0, bark), outbox);
            }
        }
    }

    private void RespawnExistingSimulatedNpc(LiveSimulatedNpcState npc, BakedSimulatedNpcSpec spec, List<OutboundEnvelope> outbox)
    {
        var spawn = spec.PatrolWaypoints.Count > 0 ? spec.PatrolWaypoints[0] : new TileCoord(4, 12, 0);
        var entityId = ++_nextEntityId;
        npc.EntityId = entityId;
        var maxHp = 180 + (spec.Level * 28);
        var actor = new LiveActorState
        {
            EntityId = entityId,
            CharacterId = spec.NpcActorId,
            Name = spec.DisplayName,
            IsMonster = spec.Archetype == SimulatedNpcArchetype.HostileRenegade,
            IsNpc = spec.Archetype != SimulatedNpcArchetype.HostileRenegade,
            IsSimulatedAdventurerNpc = true,
            SimulatedNpcSpecId = spec.NpcActorId,
            HomeSpawn = spawn,
            OutfitId = spec.OutfitId,
            Level = spec.Level,
            MaxHp = maxHp,
            Hp = maxHp,
            BaseAttackPower = 18 + (spec.Level * 4),
            BaseDefense = 8 + (spec.Level * 2),
            AggroRadiusSqm = spec.Archetype == SimulatedNpcArchetype.HostileRenegade ? 6 : 0,
            LeashRadiusSqm = 18
        };
        TrySpawnActor(actor, spawn, baseStepTicks: 6, outbox);
    }

    private void OnSimulatedNpcDied(LiveActorState victim, TileCoord deathPos, List<OutboundEnvelope> outbox)
    {
        if (victim.SimulatedNpcSpecId is null || !_simulatedNpcs.TryGetValue(victim.SimulatedNpcSpecId, out var npc))
            return;

        // Devolve 100% dos itens roubados de jogadores + drop próprio em um corpo saqueável no local da morte!
        var dropItems = new List<OwnedItemStack>();
        foreach (var (_, stolen) in npc.StolenPlayerItems)
            dropItems.Add(stolen);
        npc.StolenPlayerItems.Clear();

        if (_contentStore.Current.Items.ContainsKey("vital_elixir_flask"))
            dropItems.Add(CreateOwnedItemInstance("vital_elixir_flask", 2));

        var corpseId = $"corpse_simnpc_{AllocateObjectSequence()}";
        var corpse = new WorldCorpseContainer(
            corpseId,
            victim.CharacterId,
            null,
            deathPos,
            DroppedGold: 45 + (npc.Level * 8),
            dropItems,
            CurrentTick,
            CurrentTick + EconomyPvpAndWorldRules.CorpseExpirationTicks,
            SpriteItemId: 3058,
            npc.DisplayName,
            null);
        SpawnWorldCorpse(corpse, outbox);

        // Respawn 1-2 horas conforme regra!
        var rules = _contentStore.Current.WorldGenV2.Rules;
        var minS = Math.Max(60, rules.SimulatedNpcRespawnMinSeconds);
        var maxS = Math.Max(minS + 60, rules.SimulatedNpcRespawnMaxSeconds);
        var delaySec = minS + _rng.NextInt(0, maxS - minS + 1);
        npc.IsDeadWaitingRespawn = true;
        npc.RespawnAtTick = CurrentTick + SimClock.MsToTicks(delaySec * 1000);
    }

    /// <summary>
    /// Dispara o próximo Evento Mundial (sem nunca repetir o mesmo tipo em sequência e sem prender iniciantes!).
    /// Exposto publicamente para validação determinística em testes.
    /// </summary>
    public ActiveWorldDynamicEvent TriggerNextWorldDynamicEvent(List<OutboundEnvelope> outbox)
    {
        var allKinds = Enum.GetValues<WorldDynamicEventKind>()
            .Where(k => !_lastWorldEventKind.HasValue || k != _lastWorldEventKind.Value)
            .ToArray();
        var chosen = allKinds[_rng.NextInt(0, allKinds.Length)];
        _lastWorldEventKind = chosen;

        var rules = _contentStore.Current.WorldGenV2.Rules;
        var doc = ActiveBakedWorld;
        // Sempre escolhe ponto fora da zona segura inicial e fora das cidades para jamais prender/matar iniciantes!
        var minSafeOut = rules.StarterSafeRadiusSqm + 8;
        var safeFocal = chosen switch
        {
            WorldDynamicEventKind.CityDefenseRaid => doc?.Cities.LastOrDefault()?.Bounds is { } cb
                ? new TileCoord(Math.Max(cb.MaxX + 4, minSafeOut), (cb.MinY + cb.MaxY) / 2, 0)
                : new TileCoord(minSafeOut, 0, 0),
            WorldDynamicEventKind.WorldCoopTitan => doc?.Hunts.LastOrDefault()?.EntranceTile ?? new TileCoord(minSafeOut + 12, 20, 0),
            WorldDynamicEventKind.EphemeralClueTreasure => doc?.Hunts.Skip(doc.Hunts.Count / 2).FirstOrDefault()?.EntranceTile ?? new TileCoord(-minSafeOut - 6, 18, 0),
            _ => doc?.Cities.FirstOrDefault()?.Bounds is { } fb ? new TileCoord(Math.Max(fb.MaxX + 6, minSafeOut), 0, 0) : new TileCoord(minSafeOut, 0, 0)
        };
        if (IsInsideCityOrStarterSafeZone(safeFocal))
            safeFocal = new TileCoord(minSafeOut + 6, 4, 0);

        var durationSec = chosen == WorldDynamicEventKind.EphemeralClueTreasure
            ? rules.EphemeralTreasureDurationSeconds // 600s = 10 minutos exatos!
            : 900;
        var (title, announcement, clues) = chosen switch
        {
            WorldDynamicEventKind.CityDefenseRaid => (
                "Ataque a Cidade",
                $"[EVENTO] Hordas marcham contra os portoes externos em ({safeFocal.X},{safeFocal.Y})! Defenda os portoes para recompensa (Templo e area inicial permanecem seguros).",
                $"Batedores avistaram tochas inimigas a leste de ({safeFocal.X},{safeFocal.Y})."),
            WorldDynamicEventKind.WorldCoopTitan => (
                "Chefe Mundial Cooperativo",
                $"[EVENTO] Um Tita Ancião despertou em ({safeFocal.X},{safeFocal.Y})! Reuna aliados para derrota-lo.",
                $"Tremores ecoam da regiao ({safeFocal.X},{safeFocal.Y}) — recomendado grupo experiente."),
            WorldDynamicEventKind.EphemeralClueTreasure => (
                "Tesouro Efemero (10 min)",
                $"[EVENTO] Um Bau Reliquia surgiu por 10 minutos no mundo! Siga as pistas dos mercadores.",
                $"Pista: procure brilho dourado proximo as coordenadas ({safeFocal.X},{safeFocal.Y}) antes que desapareca em 10 min!"),
            _ => (
                "Caravana Mercante Escoltada",
                $"[EVENTO] Uma Caravana Mercante partiu de ({safeFocal.X},{safeFocal.Y}) oferecendo descontos e recompensa por escolta!",
                $"A caravana segue pela estrada principal saindo de ({safeFocal.X},{safeFocal.Y}).")
        };

        var ev = new ActiveWorldDynamicEvent(
            $"world_ev_{AllocateObjectSequence()}",
            chosen,
            title,
            announcement,
            clues,
            safeFocal,
            CurrentTick,
            CurrentTick + SimClock.MsToTicks(durationSec * 1000));

        _activeWorldEvent = ev;
        _worldEventHistory.Add(ev);
        _dynamicMerchantRumors.Add(clues);
        if (_dynamicMerchantRumors.Count > 12)
            _dynamicMerchantRumors.RemoveAt(0);

        foreach (var player in _actors.Values.Where(IsHumanPlayer))
            outbox.Add(new OutboundEnvelope(player.EntityId, new SystemLogMessagePacket(2, announcement)));

        var minS = Math.Max(60, rules.WorldEventMeanIntervalMinSeconds);
        var maxS = Math.Max(minS + 60, rules.WorldEventMeanIntervalMaxSeconds);
        _nextWorldEventTick = CurrentTick + SimClock.MsToTicks((minS + _rng.NextInt(0, maxS - minS + 1)) * 1000);
        return ev;
    }

    private void StepRareHuntBossesAndWorldEvents(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (ActiveBakedWorld is null)
            return;

        if (_activeWorldEvent is not null && CurrentTick >= _activeWorldEvent.ExpiresAtTick)
            _activeWorldEvent = null;

        if (CurrentTick >= _nextWorldEventTick)
            TriggerNextWorldDynamicEvent(outbox);

        var rules = content.WorldGenV2.Rules;
        foreach (var hunt in ActiveBakedWorld.Hunts)
        {
            if (!_nextRareBossTickByHunt.TryGetValue(hunt.HuntId, out var dueTick) || CurrentTick < dueTick)
                continue;

            var minS = Math.Max(60, rules.RareHuntBossMeanIntervalMinSeconds);
            var maxS = Math.Max(minS + 60, rules.RareHuntBossMeanIntervalMaxSeconds);
            _nextRareBossTickByHunt[hunt.HuntId] = CurrentTick + SimClock.MsToTicks((minS + _rng.NextInt(0, maxS - minS + 1)) * 1000);

            if (!IsAnyHumanPlayerNearTile(hunt.RareBossAnchorTile, rules.OutOfSightRespawnRadiusSqm) &&
                content.Monsters.ContainsKey(hunt.RareHuntBossTemplateId))
            {
                if (SpawnMonsterFromTemplate(hunt.RareHuntBossTemplateId, hunt.RareBossAnchorTile, outbox))
                {
                    var alert = $"[BOSS RARO] Uma presença temível surgiu em '{hunt.Title}'!";
                    _dynamicMerchantRumors.Add($"Rumor: um chefe raro foi avistado em {hunt.Title}!");
                    foreach (var p in _actors.Values.Where(IsHumanPlayer))
                        outbox.Add(new OutboundEnvelope(p.EntityId, new SystemLogMessagePacket(2, alert)));
                }
            }
        }
    }

    private void StepPlayerHuntTelemetryAndSignalizedTraps(List<OutboundEnvelope> outbox)
    {
        if (ActiveBakedWorld is null)
            return;

        foreach (var player in _actors.Values)
        {
            if (!IsHumanPlayer(player) || _grid.GetEntity(player.EntityId) is not { } body)
                continue;

            // Verifica armadilhas sinalizadas no piso (nunca dão one-shot: no máximo 22% da vida!)
            var cell = _grid.GetRichCell(body.Position);
            if (cell.Prop is TilePropKind.SpikeTrapAnimated or TilePropKind.FireVentTrapAnimated && player.Hp > 1)
            {
                var trapDmg = Math.Clamp((int)(player.MaxHp * 0.16), 8, Math.Max(8, player.Hp - 1));
                player.Hp -= trapDmg;
                BroadcastToAoiPlayers(body.Position,
                    new CombatHitEventPacket(0, player.EntityId, body.Position, trapDmg, IsHeal: false, IsCritical: false, 0, player.Hp, player.MaxHp), outbox);
            }

            // Telemetria em jogo de tempo por volta e abandono de hunts!
            BakedLoopableHuntSpec? insideHunt = null;
            var bestWpIdx = -1;
            foreach (var h in ActiveBakedWorld.Hunts)
            {
                for (var wi = 0; wi < h.MainLoopWaypoints.Count; wi++)
                {
                    if (h.MainLoopWaypoints[wi].IsSameFloor(body.Position) && h.MainLoopWaypoints[wi].ChebyshevDistance2D(body.Position) <= 8)
                    {
                        insideHunt = h;
                        bestWpIdx = wi;
                        break;
                    }
                }
                if (insideHunt is not null) break;
            }

            if (insideHunt is not null)
            {
                if (player.CurrentHuntTelemetryId != insideHunt.HuntId)
                {
                    player.CurrentHuntTelemetryId = insideHunt.HuntId;
                    player.CurrentHuntEnteredTick = CurrentTick;
                    player.CurrentHuntVisitedQuarterIndices.Clear();
                    player.CurrentHuntTookDangerHit = false;
                }
                var quarter = (bestWpIdx * 4) / Math.Max(1, insideHunt.MainLoopWaypoints.Count);
                player.CurrentHuntVisitedQuarterIndices.Add(quarter);
                if (player.Hp < player.MaxHp * 0.7)
                    player.CurrentHuntTookDangerHit = true;

                // Completou todos os 4 quadrantes do loop!
                if (player.CurrentHuntVisitedQuarterIndices.Count >= 4)
                {
                    var lapSec = (CurrentTick - player.CurrentHuntEnteredTick) * 0.05;
                    WorldTelemetry.RecordHuntLap(insideHunt.HuntId, player.CharacterId, lapSec, completed: true, abandoned: false, CurrentTick);
                    player.CurrentHuntEnteredTick = CurrentTick;
                    player.CurrentHuntVisitedQuarterIndices.Clear();
                }
            }
            else if (player.CurrentHuntTelemetryId is not null)
            {
                var elapsedSec = (CurrentTick - player.CurrentHuntEnteredTick) * 0.05;
                if (player.CurrentHuntVisitedQuarterIndices.Count is >= 1 and < 4 && elapsedSec >= 15.0)
                {
                    WorldTelemetry.RecordHuntLap(player.CurrentHuntTelemetryId, player.CharacterId, elapsedSec,
                        completed: false, abandoned: player.CurrentHuntTookDangerHit, CurrentTick);
                }
                player.CurrentHuntTelemetryId = null;
                player.CurrentHuntVisitedQuarterIndices.Clear();
            }
        }
    }
}
