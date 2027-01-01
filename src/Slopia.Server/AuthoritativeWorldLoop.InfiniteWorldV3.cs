using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;

namespace Slopia.Server;

public sealed partial class LiveActorState
{
    // --- Mundo Infinito v3: Waystones, Baús com Cooldown & Atalho Capital ---
    public Dictionary<string, WaystoneWireEntry> UnlockedWaystones { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, long> ClaimedChestNextEligibleUnixSec { get; } = new(StringComparer.Ordinal);
    public ulong NextReturnToCapitalAllowedTick { get; set; }
    public string? LastSentLandmarkRegionKey { get; set; }
    public int LastSentUnlockedWaystoneCount { get; set; } = -1;

    // --- Metadados de Monstros / Bosses / Guardiões do Mundo Infinito v3 ---
    public string? OwningRegionKey { get; set; }
    public HuntRewardFocusKind? OwningHuntFocus { get; set; }
    public string? GuardedChestId { get; set; }
    public string? OwningDungeonId { get; set; }
    public int DungeonFloorDepth { get; set; }
    public bool IsHuntOneHourBoss { get; set; }
    public bool IsDungeonMiniBoss { get; set; }
    public bool IsDungeonFinalBoss { get; set; }
    public bool IsElite { get; set; }
    public bool HasTriggeredDungeonEnrage { get; set; }
    public bool IsTemporaryReinforcement { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    public bool IsInfiniteWorldV3Enabled { get; private set; }
    public ulong InfiniteWorldSeed { get; private set; }

    /// <summary>
    /// Relógio UTC injetável (padrão DateTimeOffset.UtcNow) para testes determinísticos de cooldown de baús.
    /// </summary>
    public Func<long>? UtcUnixSecondsProvider { get; set; }

    private readonly Dictionary<MacroRegionCoord, GeneratedMacroRegion> _loadedMacroRegions = [];
    private readonly Dictionary<string, WaystoneSpec> _activeWaystonesById = new(StringComparer.Ordinal);
    private readonly Dictionary<TileCoord, WaystoneSpec> _activeWaystonesByTile = [];
    private readonly Dictionary<TileCoord, GuardedDungeonChestSpec> _activeGuardedChestsByTile = [];
    private readonly Dictionary<TileCoord, InfiniteDungeonSpec> _activeDungeonExitPortalsByTile = [];
    private readonly Dictionary<string, InfiniteHuntSpec> _activeInfiniteHuntsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _huntBossNextSpawnTick = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _activeHuntBossEntityByHunt = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<MacroRegionCoord, GeneratedMacroRegion> LoadedMacroRegions => _loadedMacroRegions;
    public IReadOnlyDictionary<string, ulong> HuntBossNextSpawnTicks => _huntBossNextSpawnTick;
    public IReadOnlyDictionary<string, ulong> ActiveHuntBossEntities => _activeHuntBossEntityByHunt;

    public long GetCurrentUnixUtcSeconds() => UtcUnixSecondsProvider?.Invoke() ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>
    /// Ativa o modo de Mundo Infinito por Seed (WorldGen v3):
    /// remove o muro artificial de borda, gera a Macro-Região inicial (0, 0) com Capital,
    /// Arena de Treino, Área de Comércio, Hunts grandes e Dungeon inicial.
    /// </summary>
    public GeneratedMacroRegion EnableInfiniteWorldV3(ulong worldSeed)
    {
        lock (_worldGate)
        {
            IsInfiniteWorldV3Enabled = true;
            InfiniteWorldSeed = worldSeed == 0 ? _contentStore.Current.WorldGenV3.DefaultWorldSeed : worldSeed;
            _grid.WorldBoundaryHalfExtent = null; // Mundo verdadeiramente infinito sem borda de oceano fixa!

            var origin = EnsureMacroRegionLoadedLocked(new MacroRegionCoord(0, 0), outbox: null);
            PopulateTrainingAndTradeWorldEntities(outbox: null);
            return origin;
        }
    }

    public GeneratedMacroRegion EnsureMacroRegionLoaded(MacroRegionCoord coord, List<OutboundEnvelope>? outbox = null)
    {
        lock (_worldGate)
        {
            return EnsureMacroRegionLoadedLocked(coord, outbox);
        }
    }

    private GeneratedMacroRegion EnsureMacroRegionLoadedLocked(MacroRegionCoord coord, List<OutboundEnvelope>? outbox)
    {
        if (_loadedMacroRegions.TryGetValue(coord, out var existing))
        {
            existing.LastVisitedTick = CurrentTick;
            return existing;
        }

        var content = _contentStore.Current;
        var rules = content.WorldGenV3;
        var region = InfiniteTibiaRegionGenerator.GenerateRegion(_grid, content, InfiniteWorldSeed, coord);
        region.LastVisitedTick = CurrentTick;
        _loadedMacroRegions[coord] = region;

        foreach (var ws in region.Waystones)
        {
            _activeWaystonesById[ws.WaystoneId] = ws;
            _activeWaystonesByTile[ws.Position] = ws;
        }

        var exactBossTicks = (ulong)Math.Max(60, rules.HuntBossRespawnSeconds) * SimClock.TickRateHz;
        foreach (var hunt in region.Hunts)
        {
            _activeInfiniteHuntsById[hunt.HuntId] = hunt;
            // Agenda o primeiro Boss de 1 hora exata (preserva timer se a região foi descarregada e recarregada!)
            if (!_huntBossNextSpawnTick.ContainsKey(hunt.HuntId))
                _huntBossNextSpawnTick[hunt.HuntId] = CurrentTick + exactBossTicks;

            foreach (var sp in hunt.Spawns)
                SpawnScaledInfiniteMonsterLocked(sp, coord.Key, outbox, isHuntOneHourBoss: false);
        }

        foreach (var dng in region.Dungeons)
        {
            _activeDungeonExitPortalsByTile[dng.ExitPortalTile] = dng;
            foreach (var chest in dng.GuardedChests)
                _activeGuardedChestsByTile[chest.Tile] = chest;

            foreach (var sp in dng.Spawns)
                SpawnScaledInfiniteMonsterLocked(sp, coord.Key, outbox, isHuntOneHourBoss: false);
        }

        return region;
    }

    private void EnsureRegionsAroundTileLoadedLocked(TileCoord pos, List<OutboundEnvelope>? outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
            return;

        var rules = _contentStore.Current.WorldGenV3;
        var regionSize = Math.Max(256, rules.MacroRegionSizeSqm);
        var loadRad = Math.Clamp(rules.StreamLoadRadiusSqm, 32, regionSize / 2);

        var (rx, ry) = GlobalWorldNoiseField.WorldToRegionCoord(pos.X, pos.Y, regionSize);
        EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx, ry), outbox);

        var bounds = GlobalWorldNoiseField.GetRegionBounds(rx, ry, regionSize);
        var nearWest = (pos.X - bounds.MinX) <= loadRad;
        var nearEast = (bounds.MaxX - pos.X) <= loadRad;
        var nearNorth = (pos.Y - bounds.MinY) <= loadRad;
        var nearSouth = (bounds.MaxY - pos.Y) <= loadRad;

        if (nearWest) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx - 1, ry), outbox);
        if (nearEast) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx + 1, ry), outbox);
        if (nearNorth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx, ry - 1), outbox);
        if (nearSouth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx, ry + 1), outbox);

        if (nearWest && nearNorth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx - 1, ry - 1), outbox);
        if (nearEast && nearNorth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx + 1, ry - 1), outbox);
        if (nearWest && nearSouth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx - 1, ry + 1), outbox);
        if (nearEast && nearSouth) EnsureMacroRegionLoadedLocked(new MacroRegionCoord(rx + 1, ry + 1), outbox);
    }

    private void OnHumanPlayerSpawnedInInfiniteWorldLocked(LiveActorState actor, TileCoord spawnPos, List<OutboundEnvelope>? outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
            return;

        EnsureRegionsAroundTileLoadedLocked(spawnPos, outbox);

        // Garante que a Waystone da Capital (0, 0) esteja sempre desbloqueada para todo jogador!
        if (_loadedMacroRegions.TryGetValue(new MacroRegionCoord(0, 0), out var capReg))
        {
            var capWs = capReg.City.CityWaystone;
            if (!actor.UnlockedWaystones.ContainsKey(capWs.WaystoneId))
            {
                actor.UnlockedWaystones[capWs.WaystoneId] = ToWireEntry(capWs);
            }
        }

        if (outbox is not null)
        {
            EmitWaystoneListSyncLocked(actor, openModalNow: false, outbox);
            EmitWorldLandmarksSyncLocked(actor, spawnPos, outbox);
        }
    }

    /// <summary>
    /// Instancia um monstro dinamicamente escalado para qualquer nível infinito (Nv. 1..100.000+)
    /// a partir dos templates reais do catálogo de monstros, mantendo sprites, IA e skills autênticas.
    /// </summary>
    private bool SpawnScaledInfiniteMonsterLocked(
        InfiniteMonsterSpawnSpec sp,
        string regionKey,
        List<OutboundEnvelope>? outbox,
        bool isHuntOneHourBoss,
        bool isTemporaryReinforcement = false,
        ulong initialLockedTargetEntityId = 0)
    {
        var content = _contentStore.Current;
        var rules = content.WorldGenV3;
        if (!content.Monsters.TryGetValue(sp.MonsterTemplateId, out var tmpl))
            return false;

        var targetLv = Math.Max(1, sp.TargetLevel);
        var isDungeonMob = !string.IsNullOrEmpty(sp.OwningDungeonId);
        var isAnyBoss = isHuntOneHourBoss || sp.IsDungeonFinalBoss || sp.IsDungeonMiniBoss || tmpl.IsBoss;
        var baseLv = Math.Max(1, tmpl.Level);
        var scaleRatio = targetLv / (double)baseLv;

        // Curva suave de HP/Ataque/Defesa + multiplicadores exclusivos de Dungeon (Dungeons v2!)
        var hpScale = Math.Pow(scaleRatio, 1.14);
        var depthIndex = isDungeonMob ? Math.Max(0, sp.DungeonFloorDepth - 1) : 0;
        var depthHpMult = 1.0 + (depthIndex * rules.DungeonDepthScalingPerFloor);
        var depthCombatMult = 1.0 + (depthIndex * (rules.DungeonDepthScalingPerFloor * 0.50));

        double tierHpMult, tierAtkMult, tierDefMult;
        if (sp.IsDungeonFinalBoss)
        {
            tierHpMult = rules.DungeonFinalBossHpMultiplier * depthHpMult;
            tierAtkMult = rules.DungeonFinalBossAttackMultiplier * depthCombatMult;
            tierDefMult = rules.DungeonFinalBossDefenseMultiplier * depthCombatMult;
        }
        else if (sp.IsDungeonMiniBoss)
        {
            tierHpMult = rules.DungeonMiniBossHpMultiplier * depthHpMult;
            tierAtkMult = rules.DungeonMiniBossAttackMultiplier * depthCombatMult;
            tierDefMult = rules.DungeonMiniBossDefenseMultiplier * depthCombatMult;
        }
        else if (isHuntOneHourBoss)
        {
            tierHpMult = 3.80;
            tierAtkMult = 1.55;
            tierDefMult = 1.35;
        }
        else if (isDungeonMob && sp.IsElite)
        {
            tierHpMult = rules.DungeonEliteHpMultiplier * depthHpMult;
            tierAtkMult = rules.DungeonEliteAttackMultiplier * depthCombatMult;
            tierDefMult = rules.DungeonEliteDefenseMultiplier * depthCombatMult;
        }
        else if (isDungeonMob)
        {
            tierHpMult = rules.DungeonMonsterHpMultiplier * depthHpMult;
            tierAtkMult = rules.DungeonMonsterAttackMultiplier * depthCombatMult;
            tierDefMult = rules.DungeonMonsterDefenseMultiplier * depthCombatMult;
        }
        else if (sp.IsElite)
        {
            tierHpMult = 1.45;
            tierAtkMult = 1.20;
            tierDefMult = 1.15;
        }
        else
        {
            tierHpMult = 1.0;
            tierAtkMult = 1.0;
            tierDefMult = 1.0;
        }

        var maxHp = (int)Math.Clamp(Math.Round(tmpl.MaxHp * hpScale * tierHpMult), 45, 500_000_000);
        var atk = (int)Math.Clamp(Math.Round((12.0 + (targetLv * 3.15)) * tierAtkMult), 8, 5_000_000);
        var def = (int)Math.Clamp(Math.Round((2.0 + (targetLv * 1.10)) * tierDefMult), 2, 2_000_000);

        var baseName = content.Glossary.Resolve(tmpl.NameKey);
        var rankPrefix = ResolveMonsterRankPrefix(targetLv, isHuntOneHourBoss, sp.IsDungeonFinalBoss, sp.IsDungeonMiniBoss, sp.IsElite, isDungeonMob);
        var displayName = string.IsNullOrEmpty(rankPrefix)
            ? $"{baseName} [Nv.{targetLv}]"
            : $"{rankPrefix} {baseName} [Nv.{targetLv}]";

        var id = AllocateEntityId();
        var stepTicks = SimClock.MsToTicks(tmpl.StepDurationMs);
        var atkTicks = SimClock.MsToTicks(tmpl.AttackIntervalMs);

        var teleSkillId = tmpl.TelegraphSkillId;
        var teleLeadTicks = tmpl.TelegraphLeadMs > 0 ? SimClock.MsToTicks(tmpl.TelegraphLeadMs) : (ushort)0;
        if ((sp.IsDungeonFinalBoss || sp.IsDungeonMiniBoss) && string.IsNullOrWhiteSpace(teleSkillId) &&
            content.Skills.ContainsKey("lunar_crescent_beam"))
        {
            teleSkillId = "lunar_crescent_beam";
            teleLeadTicks = SimClock.MsToTicks(1300);
        }

        byte footW = sp.IsDungeonFinalBoss
            ? Math.Max((byte)2, tmpl.FootprintW)
            : (sp.IsDungeonMiniBoss ? (byte)2 : (isHuntOneHourBoss ? Math.Max((byte)1, tmpl.FootprintW) : (byte)1));
        byte footH = sp.IsDungeonFinalBoss
            ? Math.Max((byte)2, tmpl.FootprintH)
            : (sp.IsDungeonMiniBoss ? (byte)2 : (isHuntOneHourBoss ? Math.Max((byte)1, tmpl.FootprintH) : (byte)1));

        var spawnTile = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, sp.Position, footW, footH);
        var mon = new LiveActorState
        {
            EntityId = id,
            CharacterId = $"mon_{id}",
            Name = displayName,
            IsMonster = true,
            IsBoss = isAnyBoss,
            OwningHuntId = sp.OwningHuntId,
            OwningHuntFocus = sp.HuntFocus,
            OwningRegionKey = regionKey,
            GuardedChestId = sp.GuardedChestId,
            OwningDungeonId = sp.OwningDungeonId,
            DungeonFloorDepth = sp.DungeonFloorDepth,
            IsHuntOneHourBoss = isHuntOneHourBoss,
            IsDungeonMiniBoss = sp.IsDungeonMiniBoss,
            IsDungeonFinalBoss = sp.IsDungeonFinalBoss,
            IsElite = sp.IsElite,
            IsTemporaryReinforcement = isTemporaryReinforcement,
            LockedTargetEntityId = initialLockedTargetEntityId,
            CalibratedRespawnTicks = (ulong)Math.Max(200, sp.RespawnTicks),
            LeashRadiusSqm = isDungeonMob ? Math.Max(14, tmpl.LeashRadiusSqm) : Math.Max(8, tmpl.LeashRadiusSqm),
            TelegraphLeadTicks = teleLeadTicks,
            TelegraphSkillId = teleSkillId,
            MonsterTemplateId = tmpl.Id,
            HomeSpawn = spawnTile,
            OutfitId = tmpl.SpriteOutfitId,
            FootprintW = footW,
            FootprintH = footH,
            Level = targetLv,
            Hp = maxHp,
            MaxHp = maxHp,
            BaseAttackPower = atk,
            BaseDefense = def,
            AutoAttackRangeSqm = Math.Max(1, tmpl.PreferredRangeSqm),
            AutoAttackIntervalTicks = atkTicks,
            PreferredAiRangeSqm = Math.Max(1, tmpl.PreferredRangeSqm),
            AggroRadiusSqm = isDungeonMob ? Math.Max(8, tmpl.AggroRadiusSqm) : Math.Max(6, tmpl.AggroRadiusSqm)
        };

        if (!TrySpawnActor(mon, spawnTile, stepTicks, outbox))
            return false;

        if (isHuntOneHourBoss && !string.IsNullOrEmpty(sp.OwningHuntId))
            _activeHuntBossEntityByHunt[sp.OwningHuntId] = id;

        return true;
    }

    private static string ResolveMonsterRankPrefix(
        int level,
        bool isHuntBoss,
        bool isDungeonBoss,
        bool isDungeonMiniBoss,
        bool isElite,
        bool isDungeonMob)
    {
        if (isDungeonBoss) return "[BOSS DUNGEON]";
        if (isDungeonMiniBoss) return "[MINI-BOSS]";
        if (isHuntBoss) return "[BOSS]";
        if (isElite) return isDungeonMob ? "[ELITE]" : "Guardiao";
        return level switch
        {
            <= 8 => string.Empty,
            <= 45 => string.Empty,
            <= 110 => "Veterano",
            <= 240 => "Anciao",
            <= 500 => "Soberano",
            <= 1200 => "Abissal",
            _ => "Primordial"
        };
    }

    // =========================================================================
    // TICK 20 Hz DO MUNDO INFINITO V3: STREAMING, WAYSTONES, BOSSES 1H & UNLOAD LRU
    // =========================================================================

    private void StepInfiniteWorldV3Runtime(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
            return;

        // 1. A cada 5 ticks (0.25s): streaming sob demanda + auto-unlock de Waystones + sync de placas
        if (CurrentTick % 5 == 0)
        {
            var rules = content.WorldGenV3;
            var unlockRad = Math.Clamp(rules.WaystoneAutoUnlockRadiusSqm, 2, 10);
            var regionSize = Math.Max(256, rules.MacroRegionSizeSqm);

            // Snapshot dos jogadores humanos antes de carregar regiões (carregar região spawna monstros em _actors!)
            var humanPlayers = _humanPlayerActors.ToList();
            for (var hi = 0; hi < humanPlayers.Count; hi++)
            {
                var actor = humanPlayers[hi];
                if (_grid.GetEntity(actor.EntityId) is not { } body)
                    continue;

                var pos = body.Position;
                EnsureRegionsAroundTileLoadedLocked(pos, outbox);

                // Desbloqueio automático de Waystones por proximidade (<= 4 SQMs)
                var unlockedAnyNow = false;
                foreach (var ws in _activeWaystonesById.Values)
                {
                    if (actor.UnlockedWaystones.ContainsKey(ws.WaystoneId))
                        continue;
                    if (pos.Z == ws.Position.Z && pos.ChebyshevDistance2D(ws.Position) <= unlockRad)
                    {
                        actor.UnlockedWaystones[ws.WaystoneId] = ToWireEntry(ws);
                        unlockedAnyNow = true;

                        var kindLabel = ws.Kind == 0 ? "Cidade" : "Dungeon";
                        outbox.Add(new OutboundEnvelope(
                            actor.EntityId,
                            new SystemLogMessagePacket(1, $"[WAYSTONE] Nova Waystone desbloqueada ({kindLabel}): {ws.DisplayName}!")));

                        BroadcastToAoiPlayers(ws.Position, new TileEffectVfxPacket(
                            "waystone_unlock",
                            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#4DE8FF", "#FFD54F", "#FFFFFF", 777, FrameCount: 6, Scale: 1.4f),
                            DurationTicks: 24,
                            [ws.Position]), outbox);
                    }
                }

                var (rx, ry) = GlobalWorldNoiseField.WorldToRegionCoord(pos.X, pos.Y, regionSize);
                var regKey = $"{rx},{ry}";
                if (unlockedAnyNow)
                {
                    EmitWaystoneListSyncLocked(actor, openModalNow: false, outbox);
                    EmitWorldLandmarksSyncLocked(actor, pos, outbox);
                }
                else if (!string.Equals(actor.LastSentLandmarkRegionKey, regKey, StringComparison.Ordinal) ||
                         actor.LastSentUnlockedWaystoneCount != actor.UnlockedWaystones.Count)
                {
                    EmitWorldLandmarksSyncLocked(actor, pos, outbox);
                }
            }

            // Fase 2 (Enrage < 45% HP) de Bosses Finais de Dungeon (verificado a cada 0.25s!)
            StepInfiniteDungeonBossEnrageLocked(content, outbox);
        }

        // 2. A cada 20 ticks (1.0s): Bosses das Hunts em 1h + Armadilhas Sinalizadas em Dungeons!
        if (CurrentTick % 20 == 0)
        {
            StepInfiniteHuntOneHourBossesLocked(content, outbox);
            StepInfiniteDungeonSignalizedTrapsLocked(content, outbox);
        }

        // 3. A cada 200 ticks (10.0s): Descarrega Macro-Regiões ociosas (> 180s sem jogadores) liberando memória!
        if (CurrentTick > 0 && CurrentTick % 200 == 0)
        {
            UnloadIdleMacroRegionsLocked(content, outbox);
        }
    }

    private void StepInfiniteHuntOneHourBossesLocked(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var rules = content.WorldGenV3;
        var exactBossTicks = (ulong)Math.Max(60, rules.HuntBossRespawnSeconds) * SimClock.TickRateHz;

        foreach (var region in _loadedMacroRegions.Values)
        {
            foreach (var hunt in region.Hunts)
            {
                // Se já existe um Boss vivo nessa hunt, jamais acumula um segundo boss!
                if (_activeHuntBossEntityByHunt.TryGetValue(hunt.HuntId, out var existingBossId))
                {
                    if (_actors.TryGetValue(existingBossId, out var bossActor) && bossActor.Hp > 0)
                        continue;
                    _activeHuntBossEntityByHunt.Remove(hunt.HuntId);
                }

                if (!_huntBossNextSpawnTick.TryGetValue(hunt.HuntId, out var dueTick))
                {
                    _huntBossNextSpawnTick[hunt.HuntId] = CurrentTick + exactBossTicks;
                    continue;
                }

                if (CurrentTick < dueTick)
                    continue;

                var bossSpawnSpec = new InfiniteMonsterSpawnSpec(
                    $"{hunt.HuntId}_boss_1h",
                    hunt.BossTemplateId,
                    hunt.BossLevel,
                    hunt.BossAnchorTile,
                    RespawnTicks: (int)exactBossTicks,
                    OwningHuntId: hunt.HuntId,
                    HuntFocus: hunt.Focus,
                    IsElite: true);

                if (SpawnScaledInfiniteMonsterLocked(bossSpawnSpec, region.Coord.Key, outbox, isHuntOneHourBoss: true))
                {
                    // Cronômetro só reinicia após este Boss ser morto (impede acúmulo!)
                    _huntBossNextSpawnTick[hunt.HuntId] = ulong.MaxValue;
                    var alert = $"[BOSS DE HUNT 1H] Um Boss Poderoso [Nv.{hunt.BossLevel}] despertou em '{hunt.Title}' ({region.City.Name})!";
                    foreach (var p in _actors.Values)
                    {
                        if (!IsHumanPlayer(p) || _grid.GetEntity(p.EntityId) is not { } pb)
                            continue;
                        if (pb.Position.ChebyshevDistance2D(hunt.BossAnchorTile) <= 280)
                            outbox.Add(new OutboundEnvelope(p.EntityId, new SystemLogMessagePacket(2, alert)));
                    }
                }
            }
        }
    }

    private void UnloadIdleMacroRegionsLocked(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var rules = content.WorldGenV3;
        var idleTicks = (ulong)Math.Max(30, rules.RegionIdleUnloadSeconds) * SimClock.TickRateHz;
        var regionSize = Math.Max(256, rules.MacroRegionSizeSqm);
        var keepDist = regionSize + Math.Max(64, rules.StreamLoadRadiusSqm);

        var toUnload = new List<MacroRegionCoord>();
        foreach (var (coord, reg) in _loadedMacroRegions)
        {
            if (coord.RegionX == 0 && coord.RegionY == 0)
                continue; // Capital (0, 0) permanece sempre carregada!

            if (CurrentTick < reg.LastVisitedTick + idleTicks)
                continue;

            var cx = (reg.Bounds.MinX + reg.Bounds.MaxX) / 2;
            var cy = (reg.Bounds.MinY + reg.Bounds.MaxY) / 2;
            var anyPlayerNear = false;
            foreach (var p in _actors.Values)
            {
                if (!IsHumanPlayer(p) || _grid.GetEntity(p.EntityId) is not { } pb)
                    continue;
                if (Math.Abs(pb.Position.X - cx) <= keepDist && Math.Abs(pb.Position.Y - cy) <= keepDist)
                {
                    anyPlayerNear = true;
                    break;
                }
            }

            if (!anyPlayerNear)
                toUnload.Add(coord);
        }

        foreach (var coord in toUnload)
        {
            if (!_loadedMacroRegions.Remove(coord, out var reg))
                continue;

            // Remove monstros e respawns pendentes desta região (preservando _huntBossNextSpawnTick!)
            var regKey = coord.Key;
            var toDespawn = _actors.Values
                .Where(a => a.IsMonster && !a.IsSummon && string.Equals(a.OwningRegionKey, regKey, StringComparison.Ordinal))
                .Select(a => a.EntityId)
                .ToList();
            foreach (var eid in toDespawn)
                DespawnActor(eid, outbox);

            _pendingRespawns.RemoveAll(r => string.Equals(r.OwningRegionKey, regKey, StringComparison.Ordinal));

            foreach (var ws in reg.Waystones)
            {
                _activeWaystonesById.Remove(ws.WaystoneId);
                _activeWaystonesByTile.Remove(ws.Position);
            }
            foreach (var h in reg.Hunts)
            {
                _activeInfiniteHuntsById.Remove(h.HuntId);
                _activeHuntBossEntityByHunt.Remove(h.HuntId);
            }
            foreach (var d in reg.Dungeons)
            {
                _activeDungeonExitPortalsByTile.Remove(d.ExitPortalTile);
                foreach (var ch in d.GuardedChests)
                    _activeGuardedChestsByTile.Remove(ch.Tile);
            }

            _grid.UnloadRegionRect(reg.Bounds.MinX, reg.Bounds.MinY, reg.Bounds.MaxX, reg.Bounds.MaxY);
        }
    }

    // =========================================================================
    // RECOMPENSAS POR FOCO DA HUNT (XP / OURO / LOOT), BOSS 1H & GUARDIÕES DE BAÚS
    // =========================================================================

    private void ApplyInfiniteWorldKillHooksLocked(
        LiveActorState? xpOwner,
        LiveActorState victim,
        TileCoord deathPos,
        ref int xpGain,
        ref int goldDrop,
        List<OwnedItemStack> itemsDrop,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
            return;

        var rules = content.WorldGenV3;

        // 1. Escala justa de Ouro pelo nível escalado do monstro (para Nv. 100+ acompanhar a progressão!)
        var minScaledGold = Math.Max(4, victim.Level * 3);
        if (goldDrop < minScaledGold)
            goldDrop = minScaledGold + _rng.NextInt(0, Math.Max(4, victim.Level * 2));

        // Bônus exclusivo de Masmorra (+45% XP / +60% Ouro compensando a maior dificuldade!)
        if (!string.IsNullOrEmpty(victim.OwningDungeonId))
        {
            xpGain = (int)Math.Round(xpGain * rules.DungeonXpBonusMultiplier);
            goldDrop = (int)Math.Round(goldDrop * rules.DungeonGoldBonusMultiplier);
        }

        // Bônus de Boss 1h / Boss Final de Dungeon / Mini-Boss de Andar
        if (victim.IsHuntOneHourBoss || victim.IsDungeonFinalBoss)
        {
            xpGain = (int)Math.Round(xpGain * 3.5);
            goldDrop = (int)Math.Round(goldDrop * 4.0);
        }
        else if (victim.IsDungeonMiniBoss)
        {
            xpGain = (int)Math.Round(xpGain * 2.2);
            goldDrop = (int)Math.Round(goldDrop * 2.5);
            var luckMb = xpOwner is not null ? GetEffectiveLuckBonus(xpOwner) : 0.0;
            var mbEquip = RollEquipmentForLevelLocked(content, victim.Level, minRarity: ItemRarity.Rare, allowBossExclusive: false, luckMb);
            if (mbEquip is not null)
                itemsDrop.Add(mbEquip);

            BroadcastToAoiPlayers(deathPos, new SystemLogMessagePacket(
                1, $"[MINI-BOSS DERROTADO] {victim.Name} foi vencido! O caminho para o andar inferior e o bau do guarda foram liberados!"), outbox);
        }

        // 2. Multiplicadores de Especialização da Hunt (Opção A: XP / Ouro / Loot, raro foco duplo!)
        if (victim.OwningHuntFocus is { } focus)
        {
            var isDual = focus is HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.XpAndLoot or HuntRewardFocusKind.GoldAndLoot;
            var hasXp = focus is HuntRewardFocusKind.Xp or HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.XpAndLoot;
            var hasGold = focus is HuntRewardFocusKind.Gold or HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.GoldAndLoot;
            var hasLoot = focus is HuntRewardFocusKind.Loot or HuntRewardFocusKind.XpAndLoot or HuntRewardFocusKind.GoldAndLoot;

            if (hasXp)
                xpGain = (int)Math.Round(xpGain * (isDual ? rules.DualFocusBonusMultiplier : rules.XpFocusBonusMultiplier));
            if (hasGold)
                goldDrop = (int)Math.Round(goldDrop * (isDual ? rules.DualFocusBonusMultiplier : rules.GoldFocusBonusMultiplier));
            if (hasLoot)
            {
                var luck = xpOwner is not null ? GetEffectiveLuckBonus(xpOwner) : 0.0;
                var extraChance = (isDual ? 0.16 : 0.28) * (1.0 + luck);
                if (_rng.NextDouble01() < extraChance)
                {
                    var rolledEquip = RollEquipmentForLevelLocked(content, victim.Level, minRarity: ItemRarity.Rare, allowBossExclusive: false, luck);
                    if (rolledEquip is not null)
                        itemsDrop.Add(rolledEquip);
                }
            }
        }

        // 3. Boss de Hunt 1h: drop garantido de equipamento Raro/Épico + reinicia cronômetro exato de 1h (3600s)!
        if (victim.IsHuntOneHourBoss && !string.IsNullOrEmpty(victim.OwningHuntId))
        {
            var luck = xpOwner is not null ? GetEffectiveLuckBonus(xpOwner) : 0.0;
            var bossEquip = RollEquipmentForLevelLocked(content, victim.Level, minRarity: ItemRarity.Epic, allowBossExclusive: true, luck);
            if (bossEquip is not null)
                itemsDrop.Add(bossEquip);

            _activeHuntBossEntityByHunt.Remove(victim.OwningHuntId);
            var exactTicks = (ulong)Math.Max(60, rules.HuntBossRespawnSeconds) * SimClock.TickRateHz;
            _huntBossNextSpawnTick[victim.OwningHuntId] = CurrentTick + exactTicks;

            if (xpOwner is not null && IsHumanPlayer(xpOwner))
            {
                outbox.Add(new OutboundEnvelope(
                    xpOwner.EntityId,
                    new SystemLogMessagePacket(1, $"[BOSS DE HUNT DERROTADO] Voce venceu o Boss! Proximo surgimento nesta hunt em exatamente 1 hora.")));
            }
        }

        // 4. Boss Final de Dungeon: anuncia desbloqueio do Baú Supremo da Dungeon!
        if (victim.IsDungeonFinalBoss)
        {
            var luck = xpOwner is not null ? GetEffectiveLuckBonus(xpOwner) : 0.0;
            var bossEquip = RollEquipmentForLevelLocked(content, victim.Level, minRarity: ItemRarity.Epic, allowBossExclusive: true, luck);
            if (bossEquip is not null)
                itemsDrop.Add(bossEquip);

            BroadcastToAoiPlayers(deathPos, new SystemLogMessagePacket(
                1, "[DUNGEON] O Boss Final foi derrotado! O Bau Supremo e o Portal de Saida estao liberados!"), outbox);
        }

        // 5. Guardião de Baú Protegido: avisa quando o último guardião da sala cair!
        if (!string.IsNullOrEmpty(victim.GuardedChestId) && !victim.IsDungeonFinalBoss)
        {
            var remaining = CountAliveChestGuardiansLocked(victim.GuardedChestId, excludeEntityId: victim.EntityId, chestTile: null);
            if (remaining == 0)
            {
                BroadcastToAoiPlayers(deathPos, new SystemLogMessagePacket(
                    1, "[TESOURO] Todos os guardioes foram derrotados! O bau desta sala agora pode ser aberto!"), outbox);
            }
        }
    }

    private OwnedItemStack? RollEquipmentForLevelLocked(
        ImmutableWorldContent content,
        int level,
        ItemRarity minRarity,
        bool allowBossExclusive,
        double luckBonus)
    {
        var desiredRarity = minRarity;
        var roll = _rng.NextDouble01() + (luckBonus * 0.25);
        if (level >= 80 && roll > 0.82)
            desiredRarity = ItemRarity.Legendary;
        else if (level >= 30 && roll > 0.55 && desiredRarity < ItemRarity.Epic)
            desiredRarity = ItemRarity.Epic;

        var pool = content.Items.Values
            .Where(i => i.Slot != EquipmentSlotKind.Consumable &&
                        i.Rarity >= desiredRarity &&
                        (allowBossExclusive || !i.BossExclusive))
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();

        if (pool.Count == 0)
        {
            pool = content.Items.Values
                .Where(i => i.Slot != EquipmentSlotKind.Consumable && i.Rarity >= minRarity)
                .OrderBy(i => i.Id, StringComparer.Ordinal)
                .ToList();
        }
        if (pool.Count == 0)
        {
            pool = content.Items.Values
                .Where(i => i.Slot != EquipmentSlotKind.Consumable)
                .OrderBy(i => i.Id, StringComparer.Ordinal)
                .ToList();
        }
        if (pool.Count == 0)
            return null;

        var chosen = pool[_rng.NextInt(0, pool.Count)];
        var rolledSkills = EconomyPvpAndWorldRules.RollItemInstanceSkills(chosen, content.ItemSkillRules, _rng, luckBonus);
        return new OwnedItemStack($"item_{AllocateObjectSequence()}", chosen.Id, 1, null, rolledSkills);
    }

    private int CountAliveChestGuardiansLocked(string chestId, ulong excludeEntityId, TileCoord? chestTile)
    {
        var count = 0;
        foreach (var a in _actors.Values)
        {
            if (a.EntityId == excludeEntityId || a.Hp <= 0 || !a.IsMonster || a.IsSummon || a.IsTrainingDummy)
                continue;

            if (string.Equals(a.GuardedChestId, chestId, StringComparison.Ordinal))
            {
                count++;
                continue;
            }

            if (chestTile is { } ct && _grid.GetEntity(a.EntityId) is { } ab &&
                ab.Position.Z == ct.Z && ab.Position.ChebyshevDistance2D(ct) <= 5)
            {
                count++;
            }
        }
        return count;
    }

    // =========================================================================
    // INTERAÇÕES DO MUNDO INFINITO V3: WAYSTONES, BAÚS PROTEGIDOS & PORTAIS DE SAÍDA
    // =========================================================================

    private bool TryHandleInfiniteWorldInteractTileLocked(
        LiveActorState actor,
        TileCoord tile,
        RichTileCell cell,
        List<OutboundEnvelope> outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
            return false;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || body.Position.Z != tile.Z)
            return false;

        // 1. Clique direito em Waystone (<= 4 SQMs): desbloqueia (se faltava) e abre o Modal de Teleporte!
        if (cell.Prop == TilePropKind.Waystone && body.Position.ChebyshevDistance2D(tile) <= 4)
        {
            if (_activeWaystonesByTile.TryGetValue(tile, out var ws) && !actor.UnlockedWaystones.ContainsKey(ws.WaystoneId))
            {
                actor.UnlockedWaystones[ws.WaystoneId] = ToWireEntry(ws);
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new SystemLogMessagePacket(1, $"[WAYSTONE] Waystone '{ws.DisplayName}' desbloqueada!")));
                EmitWorldLandmarksSyncLocked(actor, body.Position, outbox);
            }

            EmitWaystoneListSyncLocked(actor, openModalNow: true, outbox);
            return true;
        }

        // 2. Portal de Retorno Pós-Boss de Dungeon!
        if (cell.Prop == TilePropKind.DungeonShortcutPortal &&
            body.Position.ChebyshevDistance2D(tile) <= 2 &&
            _activeDungeonExitPortalsByTile.TryGetValue(tile, out var dng))
        {
            TeleportPlayerAndSummonsLocked(actor, dng.ExitSurfaceReturnTile,
                $"Voce atravessou o portal de retorno de '{dng.Title}' de volta a superficie!", outbox);
            return true;
        }

        // 3. Baús Protegidos por Inimigos nas Dungeons (com Reset por Cooldown — Opção 3.B!)
        if (cell.Prop == TilePropKind.TreasureChest &&
            body.Position.ChebyshevDistance2D(tile) <= 2 &&
            _activeGuardedChestsByTile.TryGetValue(tile, out var chest))
        {
            var aliveGuardians = CountAliveChestGuardiansLocked(chest.ChestId, excludeEntityId: 0, chestTile: tile);
            if (aliveGuardians > 0)
            {
                // Atrai os guardiões vivos da sala para o jogador!
                foreach (var g in _actors.Values)
                {
                    if (g.Hp > 0 && g.IsMonster && !g.IsSummon && string.Equals(g.GuardedChestId, chest.ChestId, StringComparison.Ordinal))
                        g.LockedTargetEntityId = actor.EntityId;
                }

                var msg = chest.IsBossChest
                    ? $"Bau Supremo trancado! Derrote o Boss Final e sua escolta ({aliveGuardians} restante(s)) para abri-lo."
                    : $"Bau protegido! Derrote os {aliveGuardians} guardiao(oes) restantes ao redor para abri-lo.";
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(2, msg)));
                return true;
            }

            var nowUtc = GetCurrentUnixUtcSeconds();
            if (actor.ClaimedChestNextEligibleUnixSec.TryGetValue(chest.ChestId, out var nextAllowedUtc) && nowUtc < nextAllowedUtc)
            {
                var remSec = nextAllowedUtc - nowUtc;
                var remMin = remSec / 60;
                var remS = remSec % 60;
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new SystemLogMessagePacket(2, $"Este bau ja foi saqueado recentemente. Novo tesouro disponivel em {remMin}m {remS:D2}s.")));
                return true;
            }

            // Concede recompensa generosa (Ouro escalado + Equipamento garantido + Poções) e registra cooldown!
            var content = _contentStore.Current;
            var luck = GetEffectiveLuckBonus(actor);
            var goldReward = chest.IsBossChest
                ? 450 + (chest.RecommendedLevel * 38)
                : 150 + (chest.RecommendedLevel * 16);
            actor.Gold += goldReward;

            var grantedNames = new List<string>();
            var minRarity = chest.IsBossChest ? ItemRarity.Epic : ItemRarity.Rare;
            var mainEquip = RollEquipmentForLevelLocked(content, chest.RecommendedLevel, minRarity, allowBossExclusive: chest.IsBossChest, luck);
            if (mainEquip is not null && actor.CarriedItems.Count < EconomyPvpAndWorldRules.MaxBackpackSlots)
            {
                actor.CarriedItems.Add(mainEquip);
                grantedNames.Add(content.Items.TryGetValue(mainEquip.TemplateId, out var itDef)
                    ? content.Glossary.Resolve(itDef.NameKey)
                    : mainEquip.TemplateId);
            }

            if (chest.IsBossChest)
            {
                // Boss Chest entrega um segundo equipamento bônus se houver espaço!
                var bonusEquip = RollEquipmentForLevelLocked(content, chest.RecommendedLevel + 10, ItemRarity.Rare, allowBossExclusive: true, luck);
                if (bonusEquip is not null && actor.CarriedItems.Count < EconomyPvpAndWorldRules.MaxBackpackSlots)
                {
                    actor.CarriedItems.Add(bonusEquip);
                    grantedNames.Add(content.Items.TryGetValue(bonusEquip.TemplateId, out var itDef2)
                        ? content.Glossary.Resolve(itDef2.NameKey)
                        : bonusEquip.TemplateId);
                }
            }

            var potId = chest.RecommendedLevel >= 60 ? "vital_elixir_extra_large"
                      : chest.RecommendedLevel >= 25 ? "vital_elixir_large"
                      : "vital_elixir_medium";
            if (content.Items.ContainsKey(potId) && actor.CarriedItems.Count < EconomyPvpAndWorldRules.MaxBackpackSlots)
            {
                var qty = chest.IsBossChest ? 6 : 3;
                actor.CarriedItems.Add(CreateOwnedItemInstance(potId, qty));
                grantedNames.Add($"{qty}x {content.Glossary.Resolve(content.Items[potId].NameKey)}");
            }

            actor.ClaimedChestNextEligibleUnixSec[chest.ChestId] = nowUtc + Math.Max(60, chest.CooldownSeconds);

            SendInventorySync(actor, outbox);
            BroadcastToAoiPlayers(tile, new TileEffectVfxPacket(
                "dungeon_chest_open",
                new SkillVisualSpec(ProceduralVfxArchetype.AuraPulse, "#FFD54F", "#FFF59D", "#FFFFFF", 909, FrameCount: 6, Scale: 1.3f),
                DurationTicks: 20,
                [tile]), outbox);

            var chestTitle = chest.IsBossChest ? "BAU SUPREMO DA DUNGEON" : "BAU PROTEGIDO";
            var itemsStr = grantedNames.Count > 0 ? $" + {string.Join(", ", grantedNames)}" : string.Empty;
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, $"[{chestTitle}] Voce saqueou +{goldReward} ouro{itemsStr}! (Recarrega em {chest.CooldownSeconds / 60} min)")));
            return true;
        }

        return false;
    }

    private void HandleTeleportToWaystoneIntentLocked(
        LiveActorState actor,
        TeleportToWaystoneIntentPacket pkt,
        List<OutboundEnvelope> outbox)
    {
        if (!IsInfiniteWorldV3Enabled || !IsHumanPlayer(actor) || actor.Hp <= 0)
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        // Bloqueado em Combat Lock PvP
        if (CurrentTick < actor.CombatLockUntilTick)
        {
            var remSec = (int)Math.Ceiling((actor.CombatLockUntilTick - CurrentTick) / 20.0);
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(2, $"Waystone bloqueada em Combate PvP! Aguarde {remSec}s.")));
            return;
        }

        var rules = _contentStore.Current.WorldGenV3;

        // Opção 2.A: Atalho opcional "Retornar à Capital" (com cooldown)
        if (pkt.IsReturnToCapitalShortcut)
        {
            if (CurrentTick < actor.NextReturnToCapitalAllowedTick)
            {
                var remSec = (int)Math.Ceiling((actor.NextReturnToCapitalAllowedTick - CurrentTick) / 20.0);
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new SystemLogMessagePacket(2, $"Retorno a Capital em recarga ({remSec}s restantes). Ou clique em qualquer Waystone fisica!")));
                return;
            }

            actor.NextReturnToCapitalAllowedTick = CurrentTick + ((ulong)Math.Max(10, rules.ReturnToCapitalCooldownSeconds) * SimClock.TickRateHz);
            var capReg = EnsureMacroRegionLoadedLocked(new MacroRegionCoord(0, 0), outbox);
            TeleportPlayerAndSummonsLocked(actor, capReg.City.CityWaystone.ArrivalTile,
                "[WAYSTONE] Voce retornou a Capital Aurelia!", outbox);
            EmitWaystoneListSyncLocked(actor, openModalNow: false, outbox);
            return;
        }

        // Opção 2.A: Teleporte Waystone -> Waystone exige estar próximo (<= 4 SQMs) de uma Waystone física!
        var nearPhysicalWaystone = _activeWaystonesById.Values.Any(w =>
            w.Position.Z == body.Position.Z && body.Position.ChebyshevDistance2D(w.Position) <= 4);
        if (!nearPhysicalWaystone)
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(2, "Aproxime-se de uma Waystone (cidade ou entrada de dungeon) e clique com botao direito para viajar!")));
            return;
        }

        if (!actor.UnlockedWaystones.TryGetValue(pkt.WaystoneId, out var targetWs))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(2, "Voce ainda nao desbloqueou esta Waystone.")));
            return;
        }

        // Garante que a Macro-Região de destino (mesmo a milhares de SQMs de distância!) seja gerada/carregada antes do TP!
        EnsureRegionsAroundTileLoadedLocked(targetWs.Position, outbox);
        var arrivalTile = _activeWaystonesById.TryGetValue(targetWs.WaystoneId, out var loadedWs)
            ? loadedWs.ArrivalTile
            : new TileCoord(targetWs.Position.X, targetWs.Position.Y + 1, targetWs.Position.Z);

        TeleportPlayerAndSummonsLocked(actor, arrivalTile,
            $"[WAYSTONE] Teletransportado para {targetWs.DisplayName} (Nv.{targetWs.RecommendedLevel})!", outbox);
        EmitWaystoneListSyncLocked(actor, openModalNow: false, outbox);
    }

    private void TeleportPlayerAndSummonsLocked(
        LiveActorState actor,
        TileCoord desiredDest,
        string announcement,
        List<OutboundEnvelope> outbox)
    {
        EnsureRegionsAroundTileLoadedLocked(desiredDest, outbox);
        var freeDest = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, desiredDest, actor.FootprintW, actor.FootprintH);
        if (!_grid.TryTeleportEntity(actor.EntityId, freeDest))
            return;

        _aoi.Upsert(actor.EntityId, freeDest);
        actor.LockedTargetEntityId = 0;

        // Limpa observadores antigos para evitar fantasmas de AOI
        foreach (var other in _actors.Values)
        {
            if (other.EntityId == actor.EntityId) continue;
            if (other.LockedTargetEntityId == actor.EntityId) other.LockedTargetEntityId = 0;
            if (IsHumanPlayer(other) && other.KnownAoiEntities.Remove(actor.EntityId))
                outbox.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(actor.EntityId)));
        }

        var body = _grid.GetEntity(actor.EntityId)!;
        actor.KnownAoiEntities.Add(actor.EntityId);
        outbox.Add(new OutboundEnvelope(actor.EntityId, BuildSpawnPacket(actor, body)));
        BroadcastSpawnToNearbyPlayers(actor, freeDest, outbox);

        // Puxa as invocações ativas do jogador junto na viagem de Waystone!
        foreach (var sum in _actors.Values)
        {
            if (!sum.IsSummon || sum.OwnerEntityId != actor.EntityId || sum.Hp <= 0)
                continue;
            var sDest = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, freeDest, sum.FootprintW, sum.FootprintH);
            if (_grid.TryTeleportEntity(sum.EntityId, sDest))
            {
                _aoi.Upsert(sum.EntityId, sDest);
                sum.LockedTargetEntityId = 0;
                BroadcastSpawnToNearbyPlayers(sum, sDest, outbox);
            }
        }

        SendViewportIfMovedFar(actor, freeDest, force: true, outbox);
        SyncObserverAoi(actor, outbox);
        EmitWorldLandmarksSyncLocked(actor, freeDest, outbox);

        BroadcastToAoiPlayers(freeDest, new TileEffectVfxPacket(
            "waystone_tp",
            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#4DE8FF", "#B388FF", "#FFFFFF", 512, FrameCount: 6, Scale: 1.5f),
            DurationTicks: 18,
            [freeDest]), outbox);

        if (!string.IsNullOrEmpty(announcement))
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, announcement)));
    }

    private void EmitWaystoneListSyncLocked(LiveActorState actor, bool openModalNow, List<OutboundEnvelope> outbox)
    {
        var pos = _grid.GetEntity(actor.EntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
        var (rx, ry) = GlobalWorldNoiseField.WorldToRegionCoord(pos.X, pos.Y, Math.Max(256, _contentStore.Current.WorldGenV3.MacroRegionSizeSqm));
        var activeName = _loadedMacroRegions.TryGetValue(new MacroRegionCoord(rx, ry), out var reg)
            ? reg.City.Name
            : $"Regiao ({rx},{ry})";

        var remCdSec = CurrentTick < actor.NextReturnToCapitalAllowedTick
            ? (uint)Math.Ceiling((actor.NextReturnToCapitalAllowedTick - CurrentTick) / 20.0)
            : 0U;

        var ordered = actor.UnlockedWaystones.Values
            .OrderBy(w => w.Kind)
            .ThenBy(w => w.RecommendedLevel)
            .ThenBy(w => w.DisplayName, StringComparer.Ordinal)
            .ToList();

        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new WaystoneListSyncPacket(InfiniteWorldSeed, activeName, openModalNow, remCdSec, ordered)));
    }

    private void EmitWorldLandmarksSyncLocked(LiveActorState actor, TileCoord playerPos, List<OutboundEnvelope> outbox)
    {
        var regionSize = Math.Max(256, _contentStore.Current.WorldGenV3.MacroRegionSizeSqm);
        var (rx, ry) = GlobalWorldNoiseField.WorldToRegionCoord(playerPos.X, playerPos.Y, regionSize);
        var regCoord = new MacroRegionCoord(rx, ry);
        actor.LastSentLandmarkRegionKey = regCoord.Key;
        actor.LastSentUnlockedWaystoneCount = actor.UnlockedWaystones.Count;

        var activeReg = _loadedMacroRegions.GetValueOrDefault(regCoord);
        var regName = activeReg?.City.Name ?? $"Regiao ({rx},{ry})";
        var lvlMin = activeReg?.LevelMin ?? 1;
        var lvlMax = activeReg?.LevelMax ?? 25;

        var banners = new List<WorldBannerWireEntry>();
        foreach (var (c, reg) in _loadedMacroRegions)
        {
            if (Math.Abs(c.RegionX - rx) > 1 || Math.Abs(c.RegionY - ry) > 1)
                continue;

            // Placa da Cidade no Templo
            banners.Add(new WorldBannerWireEntry(
                Kind: 4,
                reg.City.TempleSpawn,
                $"[CIDADE] {reg.City.Name}",
                $"Regiao Nv. {reg.LevelMin}-{reg.LevelMax}",
                "#FFD54F"));

            // Waystones (Cidades e Dungeons)
            foreach (var ws in reg.Waystones)
            {
                var unlocked = actor.UnlockedWaystones.ContainsKey(ws.WaystoneId);
                banners.Add(new WorldBannerWireEntry(
                    Kind: unlocked ? (byte)0 : (byte)1,
                    ws.Position,
                    unlocked ? $"[WAYSTONE] {ws.DisplayName}" : $"[DESBLOQUEAR] {ws.DisplayName}",
                    unlocked ? "Clique direito para viajar" : "Aproxime-se para desbloquear",
                    unlocked ? "#4DE8FF" : "#FFB74D"));
            }

            // Placas de Entrada das Hunts (mostrando Faixa de Nível + Foco XP/Ouro/Loot!)
            foreach (var h in reg.Hunts)
            {
                var (focusLabel, accent) = FormatHuntFocusBadge(h.Focus);
                banners.Add(new WorldBannerWireEntry(
                    Kind: 2,
                    h.EntranceTile,
                    $"[HUNT Nv.{h.MinLevel}-{h.MaxLevel}] {h.Title}",
                    $"Foco: {focusLabel} | {h.MonsterTemplateIds.Count} especie(s) | Boss 1h",
                    accent));
            }

            // Placas de Entrada das Dungeons
            foreach (var d in reg.Dungeons)
            {
                banners.Add(new WorldBannerWireEntry(
                    Kind: 3,
                    d.EntranceTile,
                    $"[DUNGEON Nv.{d.RecommendedLevel}] {d.Title}",
                    $"{d.FloorCount} andares | Mini-Bosses + Baus + Boss Final",
                    "#D580FF"));
            }
        }

        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new WorldLandmarksSyncPacket(regName, lvlMin, lvlMax, InfiniteWorldSeed, banners)));
    }

    private static (string Label, string AccentHex) FormatHuntFocusBadge(HuntRewardFocusKind focus) => focus switch
    {
        HuntRewardFocusKind.Xp => ("XP / UPAR", "#66E5FF"),
        HuntRewardFocusKind.Gold => ("OURO / PROFIT", "#FFD54F"),
        HuntRewardFocusKind.Loot => ("LOOT / EQUIP", "#D580FF"),
        HuntRewardFocusKind.XpAndGold => ("XP + OURO", "#80FFD4"),
        HuntRewardFocusKind.XpAndLoot => ("XP + LOOT", "#99CCFF"),
        HuntRewardFocusKind.GoldAndLoot => ("OURO + LOOT", "#FFAD66"),
        _ => ("GRIND", "#CCCCCC")
    };

    private static WaystoneWireEntry ToWireEntry(WaystoneSpec ws) =>
        new(ws.WaystoneId, ws.DisplayName, ws.Kind, (byte)ws.Biome, ws.RecommendedLevel, ws.Position);

    private void HandleSeedChatCommandLocked(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        if (!IsInfiniteWorldV3Enabled)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Mundo atual em modo legado fixo.")));
            return;
        }

        var pos = _grid.GetEntity(actor.EntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
        var (rx, ry) = GlobalWorldNoiseField.WorldToRegionCoord(pos.X, pos.Y);
        var reg = _loadedMacroRegions.GetValueOrDefault(new MacroRegionCoord(rx, ry));
        var info = reg is not null
            ? $"[MUNDO] Seed={InfiniteWorldSeed} | Regiao ({rx},{ry}) '{reg.City.Name}' | Bioma={reg.DominantBiome} | Nv.{reg.LevelMin}-{reg.LevelMax} | Waystones={actor.UnlockedWaystones.Count}"
            : $"[MUNDO] Seed={InfiniteWorldSeed} | Pos=({pos.X},{pos.Y},{pos.Z}) | Waystones={actor.UnlockedWaystones.Count}";
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, info)));
    }

    private void StepInfiniteDungeonBossEnrageLocked(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        List<LiveActorState>? enragingBosses = null;
        foreach (var actor in _dungeonFinalBossActors)
        {
            if (actor.IsDungeonFinalBoss &&
                !actor.HasTriggeredDungeonEnrage &&
                actor.Hp > 0 &&
                actor.MaxHp > 0 &&
                (long)actor.Hp * 100L < (long)actor.MaxHp * 45L)
            {
                enragingBosses ??= [];
                enragingBosses.Add(actor);
            }
        }

        if (enragingBosses is null)
            return;

        // Template confiável para os 2 reforços de Elite da Fase 2
        var fallbackReinforcementTemplate = content.Monsters.ContainsKey("ruin_sentinel")
            ? "ruin_sentinel"
            : content.Monsters.Values.First(m => !m.IsBoss).Id;

        foreach (var boss in enragingBosses)
        {
            boss.HasTriggeredDungeonEnrage = true;
            boss.AutoAttackIntervalTicks = (ushort)Math.Max(6, (int)Math.Round(boss.AutoAttackIntervalTicks * 0.78));
            boss.BaseAttackPower = (int)Math.Clamp(Math.Round(boss.BaseAttackPower * 1.18), 10, 5_000_000);

            var bossPos = _grid.GetEntity(boss.EntityId)?.Position ?? boss.HomeSpawn;
            BroadcastToAoiPlayers(bossPos, new SystemLogMessagePacket(
                2, $"[BOSS DUNGEON] {boss.Name} entrou em FURIA (<45% HP)! Ataques acelerados e 2 reforcos de Elite surgiram!"), outbox);

            BroadcastToAoiPlayers(bossPos, new TileEffectVfxPacket(
                "dungeon_boss_enrage",
                new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#FF1744", "#FF9100", "#FFF59D", 99123, FrameCount: 6, Scale: 1.75f),
                DurationTicks: 24,
                [bossPos]), outbox);

            // Invoca 2 reforços temporários de Elite (não vão para _pendingRespawns ao morrer)
            TileCoord[] reinforceOffsets = [new(bossPos.X - 3, bossPos.Y + 1, bossPos.Z), new(bossPos.X + 3, bossPos.Y + 1, bossPos.Z)];
            for (var ri = 0; ri < reinforceOffsets.Length; ri++)
            {
                var rSpec = new InfiniteMonsterSpawnSpec(
                    $"enrage_{boss.EntityId}_{ri + 1}",
                    fallbackReinforcementTemplate,
                    Math.Max(1, boss.Level - 2),
                    reinforceOffsets[ri],
                    RespawnTicks: 999_999,
                    OwningDungeonId: boss.OwningDungeonId,
                    IsElite: true,
                    DungeonFloorDepth: Math.Max(1, boss.DungeonFloorDepth));
                SpawnScaledInfiniteMonsterLocked(
                    rSpec,
                    boss.OwningRegionKey ?? "0,0",
                    outbox,
                    isHuntOneHourBoss: false,
                    isTemporaryReinforcement: true,
                    initialLockedTargetEntityId: boss.LockedTargetEntityId);
            }
        }
    }

    private void StepInfiniteDungeonSignalizedTrapsLocked(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var rules = content.WorldGenV3;
        if (!rules.DungeonTrapsEnabled)
            return;

        // Ciclo previsível: 2s ativa (ticks 0..39), 2s dormente (ticks 40..79), permitindo cruzar no tempo certo ou contornar!
        var isTrapCycleActive = ((CurrentTick / 40UL) % 2UL) == 0UL;
        if (!isTrapCycleActive)
            return;

        var dmgFrac = Math.Clamp(rules.DungeonTrapDamageFraction, 0.05, 0.25);
        for (var pi = 0; pi < _humanPlayerActors.Count; pi++)
        {
            var player = _humanPlayerActors[pi];
            if (player.Hp <= 1)
                continue;
            if (_grid.GetEntity(player.EntityId) is not { } body)
                continue;

            var cell = _grid.GetRichCell(body.Position);
            if (cell.Prop is not (TilePropKind.SpikeTrapAnimated or TilePropKind.FireVentTrapAnimated))
                continue;

            var trapDmg = Math.Clamp((int)Math.Round(player.MaxHp * dmgFrac), 6, Math.Max(6, player.Hp - 1));
            player.Hp -= trapDmg;
            BroadcastToAoiPlayers(body.Position,
                new CombatHitEventPacket(0, player.EntityId, body.Position, trapDmg, IsHeal: false, IsCritical: false, 0, player.Hp, player.MaxHp), outbox);
            outbox.Add(new OutboundEnvelope(
                player.EntityId,
                new SystemLogMessagePacket(2, $"[ARMADILHA] Armadilha de masmorra ativada! (-{trapDmg} HP)")));
        }
    }
}
