using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public readonly record struct TemporalActorSnapshot(
    ulong Tick,
    TileCoord Position,
    GridDirection Facing,
    int Hp,
    int PrimaryResource,
    GridDirection? LastStepDirection);

public sealed record ActiveTimeStopBubble(
    ulong BubbleId,
    ulong OwnerEntityId,
    TileCoord Center,
    int RadiusSqm,
    bool FreezeProjectilesAndQueue,
    ushort TemporalResistAllowTicks,
    ulong StartedAtTick,
    ulong ExpiresAtTick);

public sealed record QueuedTimeStopImpulse(
    ulong AttackerEntityId,
    ulong TargetEntityId,
    int RawDamage,
    DamageElement Element,
    DamageLayerKind Layer,
    ulong ReleaseAtTick);

public sealed record ActivePortalPairInstance(
    ulong PortalId,
    ulong OwnerEntityId,
    TileCoord TileA,
    TileCoord TileB,
    bool RelayProjectiles,
    ulong ExpiresAtTick);

public sealed record ActiveElasticTetherInstance(
    ulong TetherId,
    ulong OwnerEntityId,
    ulong TargetEntityId,
    TileCoord? AnchorTile,
    int MaxDistanceSqm,
    bool MirrorOwnerSteps,
    ulong ExpiresAtTick);

public sealed record CapturedPocketEntityState(
    ulong EntityId,
    ulong HolderEntityId,
    TileCoord StoredFromPos,
    bool BreakOnHolderDamage,
    int HolderHpAtCapture,
    ulong ReleaseAtTick);

public sealed record ActiveReactiveSurfaceCell(
    TileCoord Coord,
    ulong OwnerEntityId,
    PersistentSurfaceKind Surface,
    ulong ExpiresAtTick);

public sealed record TerrainRegenerationJournalEntry(
    TileCoord Coord,
    TerrainTileKind OriginalTerrain,
    ulong RegenerateAtTick);

public sealed partial class LiveActorState
{
    // S01 Histórico circular de 120 ticks (6s a 20 Hz), resistência temporal, salto temporal e reversão causal
    public Queue<TemporalActorSnapshot> TemporalHistory { get; } = new(128);
    public GridDirection? LastRecordedStepDirection { get; set; }
    public bool HasTemporalResistancePassive { get; set; }
    public ulong TimeRepeatImmunityUntilTick { get; set; }
    public ulong SkippedTimeActiveUntilTick { get; set; }
    public ulong SkippedTimeLockedVictimUntilTick { get; set; }
    public bool CausalZeroUndoArmed { get; set; }
    public ulong CausalZeroCooldownUntilTick { get; set; }

    // S02 Isolamento em bolso dimensional / cápsula compactada
    public bool IsIsolatedInPocketOrCapsule { get; set; }

    // S03 Furtividade real no AOI, supressão de poder, detecção de intenção, previsão, ilusão e privação sensorial
    public ulong TrueStealthUntilTick { get; set; }
    public int StealthManaDrainPerSec { get; set; }
    public double SuppressedPowerDisplayRatio { get; set; } = 1.0;
    public ulong DetectionSenseUntilTick { get; set; }
    public int DetectionRadiusSqm { get; set; }
    public bool CompassScalesWithHostileIntent { get; set; }
    public ulong FutureSightUntilTick { get; set; }
    public ulong SensoryDeprivationUntilTick { get; set; }
    public ulong SensoryIllusionUntilTick { get; set; }
    public ulong MemoryWipedHiddenUntilTick { get; set; }
    public ulong SensoryDiminishingImmunityUntilTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveTimeStopBubble> _timeStopBubbles = [];
    private readonly List<QueuedTimeStopImpulse> _queuedTimeStopImpulses = [];
    private readonly List<ActivePortalPairInstance> _portalPairs = [];
    private readonly List<ActiveElasticTetherInstance> _elasticTethers = [];
    private readonly Dictionary<ulong, CapturedPocketEntityState> _pocketCapturedEntities = [];
    private readonly Dictionary<TileCoord, ActiveReactiveSurfaceCell> _reactiveSurfaces = [];
    private readonly Dictionary<TileCoord, TerrainRegenerationJournalEntry> _terrainRegenJournal = [];
    private string? _activeZoneWeatherOverride;
    private ulong _zoneWeatherExpiresAtTick;

    public IReadOnlyList<ActiveTimeStopBubble> TimeStopBubbles => _timeStopBubbles;
    public IReadOnlyList<ActivePortalPairInstance> PortalPairs => _portalPairs;
    public IReadOnlyDictionary<TileCoord, ActiveReactiveSurfaceCell> ReactiveSurfaces => _reactiveSurfaces;

    /// <summary>
    /// Verifica se uma entidade está congelada por uma Bolha de Parada de Tempo (respeitando o dono e quem possui Resistência Temporal).
    /// </summary>
    public bool IsActorFrozenByTimeStop(LiveActorState actor)
    {
        if (IsActorFrozenByArchonTimeStop(actor))
            return true;

        if (_timeStopBubbles.Count == 0 || actor.IsBoss)
            return false;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return false;

        foreach (var bubble in _timeStopBubbles)
        {
            if (CurrentTick >= bubble.ExpiresAtTick || bubble.OwnerEntityId == actor.EntityId)
                continue;
            if (!bubble.Center.IsSameFloor(body.Position) || bubble.Center.ChebyshevDistance2D(body.Position) > bubble.RadiusSqm)
                continue;

            // Portador de Resistência Temporal pode agir dentro da parada de tempo durante sua janela permitida!
            if (actor.HasTemporalResistancePassive && CurrentTick < bubble.StartedAtTick + bubble.TemporalResistAllowTicks)
                continue;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Filtro Perceptual Autoritativo por Observador no AOI (S03):
    /// Decide no servidor se o observador tem permissão real de enxergar o alvo (impede map-hack de invisibilidade/memória/privação!).
    /// </summary>
    public bool CanObserverPerceiveActor(LiveActorState observer, LiveActorState subject)
    {
        if (observer.EntityId == subject.EntityId)
            return true;

        // Skill 12 — Véu do Inexistente: invisibilidade REAL no servidor, imune a qualquer revelação/visão verdadeira/Party!
        if (subject.ArchonTrueInvisibilityActive)
            return false;

        if (subject.IsIsolatedInPocketOrCapsule)
            return false;

        var oBody = _grid.GetEntity(observer.EntityId);
        var sBody = _grid.GetEntity(subject.EntityId);
        if (oBody is null || sBody is null || !oBody.Position.IsSameFloor(sBody.Position))
            return false;

        // Skill 3 — Percepção Absoluta (Senjutsu + Visão do Rinnegan): enxerga todos os invisíveis/camuflados (salvo Véu do Inexistente!)
        if (observer.ArchonSixPathsActive)
            return true;

        var dist = oBody.Position.ChebyshevDistance2D(sBody.Position);

        // Privação de sentidos no observador (Tosen / Permeação dentro de parede): enxerga apenas até 1 sqm!
        if (CurrentTick < observer.SensoryDeprivationUntilTick && dist > 1)
            return false;

        // Memória apagada (Sugar): oculta o alvo de observadores fora da mesma Party durante a janela controlada
        if (CurrentTick < subject.MemoryWipedHiddenUntilTick &&
            (string.IsNullOrEmpty(observer.PartyId) || observer.PartyId != subject.PartyId))
        {
            return false;
        }

        // Invisibilidade / Furtividade verdadeira: só é vista por aliados da Party ou quem tem Detecção ativa no raio!
        if (CurrentTick < subject.TrueStealthUntilTick)
        {
            if (!string.IsNullOrEmpty(observer.PartyId) && observer.PartyId == subject.PartyId)
                return true;
            if (CurrentTick < observer.DetectionSenseUntilTick && dist <= Math.Max(2, observer.DetectionRadiusSqm))
                return true;
            return false;
        }

        return true;
    }

    public int GetPerceivedMaxResource(LiveActorState observer, LiveActorState subject)
    {
        if (observer.EntityId == subject.EntityId || subject.LimiterReleasedActive)
            return subject.MaxPrimaryResource;
        return Math.Max(10, (int)Math.Round(subject.MaxPrimaryResource * subject.SuppressedPowerDisplayRatio));
    }

    partial void ExecuteWave4Piece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        ComposableSkillPiece piece,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        EnsureWave4HooksWired();

        switch (piece.Kind)
        {
            case ComposablePieceKind.S01_TemporalClockAndRewind when piece.Temporal is { } tm:
                ExecuteTemporalSubsystemPiece(actor, casterBody, primaryTarget, tm, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.S02_TopologicalLinkAndPocket when piece.Topological is { } tp:
                ExecuteTopologicalSubsystemPiece(actor, casterBody, cast, primaryTarget, tp, affectedTiles, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.S03_PerObserverPerceptualFilter when piece.Perceptual is { } pf:
                ExecutePerceptualFilterSubsystemPiece(actor, casterBody, primaryTarget, pf, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.S04_ReactiveAndDestructibleTerrain when piece.ReactiveTerrain is { } rt:
                ExecuteReactiveTerrainSubsystemPiece(actor, casterBody, skill, rt, affectedTiles, content, outbox);
                break;
        }
    }

    private void ExecuteTemporalSubsystemPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        LiveActorState? primaryTarget,
        TemporalManipSpec tm,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        switch (tm.Mode)
        {
            case TemporalOperationMode.TimeStopBubble:
            {
                var hasPvpVictim = hitTargets.Any(v => IsHumanPlayer(v) && v.EntityId != actor.EntityId);
                var effMs = hasPvpVictim
                    ? Math.Min(tm.DurationOrLookbackMs, content.ContextPolicies.PvpTimeBubbleMaxMs)
                    : tm.DurationOrLookbackMs;
                var durTicks = SimClock.MsToTicks(Math.Max(500, effMs));

                _timeStopBubbles.Add(new ActiveTimeStopBubble(
                    AllocateEntityId(),
                    actor.EntityId,
                    casterBody.Position,
                    Math.Clamp(tm.RadiusSqm, 2, 10),
                    tm.FreezeProjectilesAndQueueImpulses,
                    SimClock.MsToTicks(Math.Max(250, tm.TemporalResistanceAllowMs)),
                    CurrentTick,
                    CurrentTick + durTicks));

                actor.HasTemporalResistancePassive = true;

                // Bosses na área sofrem super-lentidão (ClockScale = 0.35) em vez de congelamento total!
                foreach (var boss in hitTargets.Where(v => v.IsBoss && v.Hp > 0))
                {
                    boss.ActiveSpeedEffectMultiplier = content.ContextPolicies.BossTimeDilationMinClockScale;
                    boss.ActiveSpeedEffectUntilTick = Math.Max(boss.ActiveSpeedEffectUntilTick, CurrentTick + SimClock.MsToTicks(content.ContextPolicies.BossTimeDilationMaxMs));
                }
                break;
            }

            case TemporalOperationMode.RewindSnapshot:
            {
                var target = primaryTarget ?? actor;
                var lookbackTicks = SimClock.MsToTicks(Math.Max(500, tm.DurationOrLookbackMs));
                var desiredTick = CurrentTick > lookbackTicks ? CurrentTick - lookbackTicks : 0UL;

                var snap = target.TemporalHistory
                    .OrderBy(s => Math.Abs((long)s.Tick - (long)desiredTick))
                    .FirstOrDefault();

                if (snap.Tick > 0)
                {
                    target.Hp = Math.Clamp(Math.Max(target.Hp, snap.Hp), 1, target.MaxHp);
                    target.ActiveDots.Clear();
                    target.MovementLockedUntilTick = 0;

                    if (_grid.GetEntity(target.EntityId) is { } tBody && tBody.Position != snap.Position && !_grid.IsProtectionZone(snap.Position))
                    {
                        var oldPos = tBody.Position;
                        if (_grid.TryTeleportEntity(target.EntityId, snap.Position))
                        {
                            _aoi.Upsert(target.EntityId, snap.Position);
                            BroadcastToAoiPlayers(snap.Position, new EntityStepPacket(target.EntityId, oldPos, snap.Position, snap.Facing, 1), outbox);
                        }
                    }
                }

                // Reconstrói paredes/construtos quebrados recentemente nas proximidades!
                if (tm.RestoreBrokenConstructs)
                {
                    var center = _grid.GetEntity(target.EntityId)?.Position ?? casterBody.Position;
                    foreach (var kv in _terrainRegenJournal.Where(e => e.Key.IsSameFloor(center) && e.Key.ChebyshevDistance2D(center) <= 3).ToList())
                    {
                        _terrainRegenJournal.Remove(kv.Key);
                        _grid.SetTerrain(kv.Key, kv.Value.OriginalTerrain);
                        RefreshViewportForNearbyPlayers(kv.Key, outbox);
                    }
                }
                break;
            }

            case TemporalOperationMode.SkippedTimeSegment:
            {
                var hasPvp = hitTargets.Any(v => IsHumanPlayer(v) && v.EntityId != actor.EntityId);
                var effMs = hasPvp
                    ? Math.Min(tm.DurationOrLookbackMs, content.ContextPolicies.PvpTimeBubbleMaxMs)
                    : tm.DurationOrLookbackMs;
                var durTicks = SimClock.MsToTicks(Math.Max(400, effMs));

                actor.SkippedTimeActiveUntilTick = CurrentTick + durTicks;
                actor.ElementalIntangibilityUntilTick = Math.Max(actor.ElementalIntangibilityUntilTick, CurrentTick + durTicks);
                actor.TrueStealthUntilTick = Math.Max(actor.TrueStealthUntilTick, CurrentTick + durTicks);

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0 && !v.IsBoss))
                {
                    if (CurrentTick >= victim.TimeRepeatImmunityUntilTick)
                    {
                        victim.SkippedTimeLockedVictimUntilTick = CurrentTick + durTicks;
                        victim.TimeRepeatImmunityUntilTick = CurrentTick + durTicks + SimClock.MsToTicks(content.ContextPolicies.PvpTimeRepeatImmunityMs);
                    }
                }
                break;
            }

            case TemporalOperationMode.UndoEnemyActionToZero:
            {
                actor.CausalZeroUndoArmed = true;
                break;
            }
        }
    }

    private void ExecuteTopologicalSubsystemPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        TopologicalPocketSpec tp,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(1000, tp.DurationMs));

        switch (tp.Mode)
        {
            case TopologicalLinkMode.BidirectionalPortalPair:
            {
                var (dx, dy) = casterBody.Facing.ToDelta();
                var tileA = new TileCoord(casterBody.Position.X + dx, casterBody.Position.Y + dy, casterBody.Position.Z);
                var tileB = cast.CrosshairTile ?? new TileCoord(
                    casterBody.Position.X + (dx * Math.Max(2, tp.MaxDistanceSqm)),
                    casterBody.Position.Y + (dy * Math.Max(2, tp.MaxDistanceSqm)),
                    casterBody.Position.Z);

                if (!_grid.IsProtectionZone(tileA) && !_grid.IsProtectionZone(tileB) &&
                    _grid.IsWalkableTerrain(tileA) && _grid.IsWalkableTerrain(tileB))
                {
                    _portalPairs.Add(new ActivePortalPairInstance(
                        AllocateEntityId(),
                        actor.EntityId,
                        tileA,
                        tileB,
                        tp.RelayProjectilesPreservingVector,
                        CurrentTick + durTicks));
                }
                break;
            }

            case TopologicalLinkMode.ElasticTetherOrThread:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    _elasticTethers.Add(new ActiveElasticTetherInstance(
                        AllocateEntityId(),
                        actor.EntityId,
                        victim.EntityId,
                        cast.CrosshairTile,
                        Math.Max(2, tp.MaxDistanceSqm),
                        tp.MirrorTargetSteps,
                        CurrentTick + durTicks));
                }
                break;
            }

            case TopologicalLinkMode.PocketDimensionSubspace:
            case TopologicalLinkMode.CompressedCaptureCapsule:
            {
                var subject = primaryTarget ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId) ?? actor;
                if (subject.IsBoss || subject.IsIsolatedInPocketOrCapsule)
                    break;

                var ctx = subject.EntityId == actor.EntityId ? CombatContextKind.PveNormal : DetermineCombatContext(actor, subject);
                var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
                    tp.DurationMs,
                    ctx,
                    ComposablePieceKind.S02_TopologicalLinkAndPocket,
                    content.ContextPolicies);
                var capTicks = SimClock.MsToTicks(Math.Max(500, effMs));

                if (_grid.GetEntity(subject.EntityId) is { } sBody)
                {
                    var oldPos = sBody.Position;
                    subject.IsIsolatedInPocketOrCapsule = true;
                    _grid.SetPermeationMode(subject.EntityId, enabled: true); // Libera ocupação física do tile enquanto isolado!
                    _pocketCapturedEntities[subject.EntityId] = new CapturedPocketEntityState(
                        subject.EntityId,
                        actor.EntityId,
                        oldPos,
                        tp.BreakCapsuleOnHolderDamaged,
                        actor.Hp,
                        CurrentTick + capTicks);

                    BroadcastToAoiPlayers(oldPos, new EntityDespawnPacket(subject.EntityId), outbox, excludeEntityId: subject.EntityId);
                    foreach (var obs in _actors.Values.Where(IsHumanPlayer))
                    {
                        if (obs.EntityId != subject.EntityId)
                            obs.KnownAoiEntities.Remove(subject.EntityId);
                    }
                }
                break;
            }
        }
    }

    private void ExecutePerceptualFilterSubsystemPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        LiveActorState? primaryTarget,
        PerceptualFilterSpec pf,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(1000, pf.DurationMs));

        switch (pf.Mode)
        {
            case PerceptualFilterMode.TrueStealth:
            {
                actor.TrueStealthUntilTick = CurrentTick + durTicks;
                actor.StealthManaDrainPerSec = 5;
                // Remove imediatamente da visão de observadores que não possuam Detecção!
                foreach (var obs in _actors.Values.Where(a => IsHumanPlayer(a) && a.EntityId != actor.EntityId))
                {
                    if (!CanObserverPerceiveActor(obs, actor) && obs.KnownAoiEntities.Remove(actor.EntityId))
                        outbox.Add(new OutboundEnvelope(obs.EntityId, new EntityDespawnPacket(actor.EntityId)));
                }
                break;
            }

            case PerceptualFilterMode.SuppressPowerSignature:
                actor.SuppressedPowerDisplayRatio = Math.Clamp(1.0 - pf.SuppressPowerRatio, 0.05, 1.0);
                break;

            case PerceptualFilterMode.DetectIntentEnergyOrSound:
                actor.DetectionSenseUntilTick = CurrentTick + durTicks;
                actor.DetectionRadiusSqm = Math.Max(3, pf.RadiusSqm);
                actor.CompassScalesWithHostileIntent = pf.ScalesWithAttackerHostileIntent;
                SyncObserverAoi(actor, outbox); // Revela furtivos imediatamente!
                break;

            case PerceptualFilterMode.DeepTargetAnalysis:
            case PerceptualFilterMode.FutureSightTelegraph:
            case PerceptualFilterMode.CrossFloorTracking:
            {
                actor.FutureSightUntilTick = CurrentTick + durTicks;
                var tracked = primaryTarget ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId);
                if (tracked is not null && _grid.GetEntity(tracked.EntityId) is { } tb && IsHumanPlayer(actor))
                {
                    var (dx, dy) = tb.Facing.ToDelta();
                    var predictedNext = new TileCoord(tb.Position.X + dx, tb.Position.Y + dy, tb.Position.Z);
                    outbox.Add(new OutboundEnvelope(
                        actor.EntityId,
                        new PerceptualProjectionDeltaPacket(
                            (byte)pf.Mode,
                            tracked.EntityId,
                            durTicks,
                            [tb.Position, predictedNext],
                            $"Z={tb.Position.Z};Res={GetPerceivedMaxResource(actor, tracked)}")));
                }
                break;
            }

            case PerceptualFilterMode.SensoryIllusionProjection:
            case PerceptualFilterMode.SensoryDeprivation:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    if (victim.IsBoss || CurrentTick < victim.SensoryDiminishingImmunityUntilTick)
                        continue;

                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
                        pf.DurationMs,
                        ctx,
                        ComposablePieceKind.S03_PerObserverPerceptualFilter,
                        content.ContextPolicies);
                    var sTicks = SimClock.MsToTicks(Math.Max(500, effMs));

                    if (pf.Mode == PerceptualFilterMode.SensoryDeprivation)
                    {
                        victim.SensoryDeprivationUntilTick = CurrentTick + sTicks;
                        if (IsHumanPlayer(victim))
                            SyncObserverAoi(victim, outbox);
                    }
                    else
                    {
                        victim.SensoryIllusionUntilTick = CurrentTick + sTicks;
                        if (IsHumanPlayer(victim))
                        {
                            var fakeTile = new TileCoord(casterBody.Position.X - 2, casterBody.Position.Y + 2, casterBody.Position.Z);
                            outbox.Add(new OutboundEnvelope(
                                victim.EntityId,
                                new PerceptualProjectionDeltaPacket((byte)pf.Mode, actor.EntityId, sTicks, [fakeTile], "spoof_decoy")));
                        }
                    }

                    victim.SensoryDiminishingImmunityUntilTick = CurrentTick + sTicks + SimClock.MsToTicks(10000);
                }
                break;
            }

            case PerceptualFilterMode.WipeMemoryAndAggro:
            {
                foreach (var victim in hitTargets.Where(v => v.Hp > 0))
                {
                    // Limpa agressão de todos os monstros que estavam travados no alvo!
                    if (pf.WipeMonsterThreatTable)
                    {
                        foreach (var mon in _actors.Values.Where(m => m.IsMonster && m.LockedTargetEntityId == victim.EntityId))
                            mon.LockedTargetEntityId = 0;
                    }
                    var ctx = victim.EntityId == actor.EntityId ? CombatContextKind.PveNormal : DetermineCombatContext(actor, victim);
                    var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(pf.DurationMs, ctx, ComposablePieceKind.S03_PerObserverPerceptualFilter, content.ContextPolicies);
                    victim.MemoryWipedHiddenUntilTick = CurrentTick + SimClock.MsToTicks(Math.Max(500, effMs));
                }
                break;
            }
        }
    }

    private void ExecuteReactiveTerrainSubsystemPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        ReactiveTerrainSpec rt,
        List<TileCoord> affectedTiles,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(1500, rt.DurationMs));

        if (!string.IsNullOrWhiteSpace(rt.ZoneWeatherOverride))
        {
            _activeZoneWeatherOverride = rt.ZoneWeatherOverride;
            _zoneWeatherExpiresAtTick = CurrentTick + durTicks;
            if (string.Equals(rt.ZoneWeatherOverride, "eclipse", StringComparison.OrdinalIgnoreCase))
                ForceNighttimeOverride = true;
        }

        // Destruir e Reconstruir Terreno com Regeneração Automática do Mapa (Overhaul)
        if (rt.CarveOrReconstructWalls)
        {
            var regenTicks = SimClock.MsToTicks(Math.Max(2000, rt.AutoRegenerateMapAfterMs));
            foreach (var tile in affectedTiles)
            {
                if (_grid.IsProtectionZone(tile))
                    continue;

                var curTerrain = _grid.GetTerrain(tile);
                if (curTerrain is TerrainTileKind.StoneWall or TerrainTileKind.MagicWall)
                {
                    // Desmonta parede sólida abrindo caminho, registrando no journal de regeneração!
                    if (!_terrainRegenJournal.ContainsKey(tile))
                        _terrainRegenJournal[tile] = new TerrainRegenerationJournalEntry(tile, curTerrain, CurrentTick + regenTicks);
                    _grid.SetTerrain(tile, TerrainTileKind.DungeonFloor);
                    RefreshViewportForNearbyPlayers(tile, outbox);
                }
                else if (_grid.GetOccupyingEntityId(tile) is null && rt.Surface == PersistentSurfaceKind.ReconstructedStoneSpikes)
                {
                    if (!_terrainRegenJournal.ContainsKey(tile))
                        _terrainRegenJournal[tile] = new TerrainRegenerationJournalEntry(tile, curTerrain, CurrentTick + regenTicks);
                    _grid.SetTerrain(tile, TerrainTileKind.MagicWall);
                    RefreshViewportForNearbyPlayers(tile, outbox);
                }
            }
        }

        if (rt.Surface == PersistentSurfaceKind.None)
            return;

        var incomingElem = skill.Effects.FirstOrDefault()?.Element
            ?? skill.ComposablePieces?.FirstOrDefault(p => p.Vitality is not null)?.Vitality?.Element
            ?? DamageElement.Astral;

        foreach (var tile in affectedTiles)
        {
            if (_grid.IsProtectionZone(tile))
                continue;

            // Verifica Reação Elemental com Terreno Persistente já existente (ex.: Gelo sobre Água, Fogo sobre Gelo, Água não apaga Chama Negra Eterna!)
            if (_reactiveSurfaces.TryGetValue(tile, out var existing) && CurrentTick < existing.ExpiresAtTick)
            {
                var reaction = content.TerrainReactions.FirstOrDefault(r =>
                    r.ExistingSurface == existing.Surface && r.IncomingElement == incomingElem);

                if (reaction is not null)
                {
                    if (reaction.ResultingSurface == PersistentSurfaceKind.None)
                        _reactiveSurfaces.Remove(tile);
                    else
                        _reactiveSurfaces[tile] = new ActiveReactiveSurfaceCell(tile, actor.EntityId, reaction.ResultingSurface, CurrentTick + SimClock.MsToTicks(Math.Max(1000, reaction.ResultingDurationMs)));

                    // Dispara explosão/choque da reação elemental nos alvos sobre o tile!
                    var burstDmg = Math.Max(10, (int)Math.Round(actor.BaseAttackPower * reaction.BonusBurstPotencyMultiplier));
                    foreach (var aid in _aoi.QueryViewport(tile, 1, 1))
                    {
                        if (aid != actor.EntityId && _actors.TryGetValue(aid, out var v) && v.Hp > 0 && CanActorOffensivelyTarget(actor, v) &&
                            _grid.GetEntity(aid) is { } vb && vb.Position == tile)
                        {
                            ApplyDamage(actor, v, burstDmg, reaction.BurstElement, outbox, allowParry: false);
                        }
                    }
                    continue;
                }

                // Chama Negra Eterna (EternalBlackFlame) não é sobrescrita por água/gelo comum!
                if (existing.Surface == PersistentSurfaceKind.EternalBlackFlame && incomingElem == DamageElement.Cryo)
                    continue;
            }

            if (_reactiveSurfaces.Count < content.SafetyLimits.MaxActiveSurfaceCellsPerChunk * 8)
                _reactiveSurfaces[tile] = new ActiveReactiveSurfaceCell(tile, actor.EntityId, rt.Surface, CurrentTick + durTicks);
        }
    }

    public bool TryRelayStepThroughPortal(LiveActorState actor, TileCoord steppedTo, List<OutboundEnvelope> outbox)
    {
        if (_portalPairs.Count == 0)
            return false;

        foreach (var portal in _portalPairs)
        {
            if (CurrentTick >= portal.ExpiresAtTick)
                continue;

            TileCoord? exit = steppedTo == portal.TileA ? portal.TileB : (steppedTo == portal.TileB ? portal.TileA : null);
            if (!exit.HasValue || _grid.GetOccupyingEntityId(exit.Value).HasValue)
                continue;

            if (_grid.TryTeleportEntity(actor.EntityId, exit.Value) && _grid.GetEntity(actor.EntityId) is { } body)
            {
                _aoi.Upsert(actor.EntityId, exit.Value);
                BroadcastToAoiPlayers(exit.Value, new EntityStepPacket(actor.EntityId, steppedTo, exit.Value, body.Facing, 1), outbox);
                return true;
            }
        }

        return false;
    }

    public TileCoord RelayProjectileEndpointThroughPortals(TileCoord origin, GridDirection dir, int maxRangeSqm, out bool traversedPortal)
    {
        traversedPortal = false;
        var (dx, dy) = dir.ToDelta();
        var cur = origin;

        for (var step = 1; step <= Math.Max(1, maxRangeSqm); step++)
        {
            var next = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
            if (_grid.BlocksProjectiles(next))
                break;

            var portal = _portalPairs.FirstOrDefault(p =>
                CurrentTick < p.ExpiresAtTick && p.RelayProjectiles && (p.TileA == next || p.TileB == next));

            if (portal is not null)
            {
                traversedPortal = true;
                cur = portal.TileA == next ? portal.TileB : portal.TileA;
                continue;
            }

            cur = next;
        }

        return cur;
    }

    private bool BlocksStepByElasticTether(LiveActorState mover, TileCoord intendedPos)
    {
        foreach (var t in _elasticTethers)
        {
            if (CurrentTick >= t.ExpiresAtTick || t.TargetEntityId != mover.EntityId)
                continue;

            var anchor = t.AnchorTile ?? (_grid.GetEntity(t.OwnerEntityId)?.Position);
            if (anchor.HasValue && anchor.Value.IsSameFloor(intendedPos) &&
                anchor.Value.ChebyshevDistance2D(intendedPos) > t.MaxDistanceSqm)
            {
                return true;
            }
        }

        return false;
    }

    partial void StepWave4Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Grava snapshot no Ring Buffer Temporal (120 ticks = 6s a 20 Hz)
        var maxHist = Math.Max(40, content.SafetyLimits.TemporalRingBufferHistoryTicks);
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            if (_grid.GetEntity(actor.EntityId) is { } body)
            {
                if (actor.TemporalHistory.Count >= maxHist)
                    actor.TemporalHistory.Dequeue();
                actor.TemporalHistory.Enqueue(new TemporalActorSnapshot(
                    CurrentTick,
                    body.Position,
                    body.Facing,
                    actor.Hp,
                    actor.PrimaryResource,
                    actor.LastRecordedStepDirection));
            }

            // Drenagem de mana da furtividade por segundo
            if (CurrentTick < actor.TrueStealthUntilTick && actor.StealthManaDrainPerSec > 0 &&
                ((actor.EntityId + CurrentTick) % SimClock.TickRateHz == 0))
            {
                if (actor.PrimaryResource < actor.StealthManaDrainPerSec)
                {
                    actor.TrueStealthUntilTick = 0;
                    if (_grid.GetEntity(actor.EntityId) is { } sb)
                        BroadcastSpawnToNearbyPlayers(actor, sb.Position, outbox);
                }
                else
                {
                    actor.PrimaryResource -= actor.StealthManaDrainPerSec;
                }
            }

            // Trecho Apagado (Diavolo): vítimas travadas seguem cegamente sua última direção de intenção!
            if (CurrentTick < actor.SkippedTimeLockedVictimUntilTick && actor.LastRecordedStepDirection.HasValue &&
                !IsActorFrozenByTimeStop(actor))
            {
                HandleMoveIntent(actor, actor.LastRecordedStepDirection.Value, outbox);
            }
        }

        // 2. Liquidação atômica de Bolhas de Parada de Tempo expiradas e impulsos enfileirados!
        for (var i = _timeStopBubbles.Count - 1; i >= 0; i--)
        {
            if (CurrentTick >= _timeStopBubbles[i].ExpiresAtTick)
                _timeStopBubbles.RemoveAt(i);
        }

        for (var i = _queuedTimeStopImpulses.Count - 1; i >= 0; i--)
        {
            var q = _queuedTimeStopImpulses[i];
            if (CurrentTick < q.ReleaseAtTick)
                continue;

            _queuedTimeStopImpulses.RemoveAt(i);
            if (_actors.TryGetValue(q.AttackerEntityId, out var atk) && _actors.TryGetValue(q.TargetEntityId, out var tgt) && tgt.Hp > 0)
                ApplyDamage(atk, tgt, q.RawDamage, q.Element, outbox, allowParry: false, attackLayer: q.Layer);
        }

        // 3. Liberação de entidades capturadas em Bolsos Dimensionais / Cápsulas (por tempo ou dano ao portador!)
        foreach (var kv in _pocketCapturedEntities.ToList())
        {
            var cap = kv.Value;
            var holderDamagedEnough = false;
            if (cap.BreakOnHolderDamage && _actors.TryGetValue(cap.HolderEntityId, out var holder))
            {
                var lostHp = cap.HolderHpAtCapture - holder.Hp;
                holderDamagedEnough = lostHp >= Math.Max(10, (int)Math.Round(holder.MaxHp * content.ContextPolicies.PvpCaptureBreakDamageHpRatio));
            }

            if (CurrentTick >= cap.ReleaseAtTick || holderDamagedEnough)
            {
                _pocketCapturedEntities.Remove(kv.Key);
                if (_actors.TryGetValue(cap.EntityId, out var released) && released.Hp > 0)
                {
                    released.IsIsolatedInPocketOrCapsule = false;
                    var holderPos = _grid.GetEntity(cap.HolderEntityId)?.Position ?? cap.StoredFromPos;
                    var freeExit = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, holderPos, released.FootprintW, released.FootprintH);
                    _grid.SetPermeationMode(released.EntityId, enabled: false);
                    _grid.TryTeleportEntity(released.EntityId, freeExit);
                    _aoi.Upsert(released.EntityId, freeExit);
                    BroadcastSpawnToNearbyPlayers(released, freeExit, outbox);
                }
            }
        }

        // 4. Limpeza de Portais, Elos Elásticos, Clima, Superfícies Persistentes e Regeneração Automática do Mapa!
        _portalPairs.RemoveAll(p => CurrentTick >= p.ExpiresAtTick);
        _elasticTethers.RemoveAll(t => CurrentTick >= t.ExpiresAtTick);

        if (_activeZoneWeatherOverride is not null && CurrentTick >= _zoneWeatherExpiresAtTick)
        {
            if (string.Equals(_activeZoneWeatherOverride, "eclipse", StringComparison.OrdinalIgnoreCase))
                ForceNighttimeOverride = null;
            _activeZoneWeatherOverride = null;
        }

        foreach (var kv in _reactiveSurfaces.Where(s => CurrentTick >= s.Value.ExpiresAtTick).ToList())
            _reactiveSurfaces.Remove(kv.Key);

        foreach (var kv in _terrainRegenJournal.Where(j => CurrentTick >= j.Value.RegenerateAtTick).ToList())
        {
            _terrainRegenJournal.Remove(kv.Key);
            _grid.SetTerrain(kv.Key, kv.Value.OriginalTerrain);
            RefreshViewportForNearbyPlayers(kv.Key, outbox);
        }
    }

    private void EnsureWave4HooksWired()
    {
        SurfaceEnvChecker ??= (pos, req) =>
        {
            if (req == EnvironmentStateRequirement.RainingOrWet)
                return string.Equals(_activeZoneWeatherOverride, "rain", StringComparison.OrdinalIgnoreCase) ||
                       (_reactiveSurfaces.TryGetValue(pos, out var w) && w.Surface == PersistentSurfaceKind.ConductiveWater);

            if (!_reactiveSurfaces.TryGetValue(pos, out var cell) || CurrentTick >= cell.ExpiresAtTick)
                return false;

            return req switch
            {
                EnvironmentStateRequirement.StandingOnShadow => cell.Surface == PersistentSurfaceKind.NavigableShadowPool,
                EnvironmentStateRequirement.StandingOnIce => cell.Surface == PersistentSurfaceKind.GlacialIceSheet,
                _ => false
            };
        };

        CausalZeroChecker ??= defender =>
            defender.CausalZeroUndoArmed && CurrentTick >= defender.CausalZeroCooldownUntilTick;

        CausalZeroExecutor ??= (defender, attacker, ob) =>
        {
            defender.CausalZeroCooldownUntilTick = CurrentTick + SimClock.MsToTicks(15000);
            var lookback = CurrentTick > 20 ? CurrentTick - 20 : 0UL;
            var snap = attacker.TemporalHistory.OrderBy(s => Math.Abs((long)s.Tick - (long)lookback)).FirstOrDefault();
            if (snap.Tick > 0 && _grid.GetEntity(attacker.EntityId) is { } ab && !_grid.IsProtectionZone(snap.Position))
            {
                var old = ab.Position;
                if (_grid.TryTeleportEntity(attacker.EntityId, snap.Position))
                {
                    _aoi.Upsert(attacker.EntityId, snap.Position);
                    BroadcastToAoiPlayers(snap.Position, new EntityStepPacket(attacker.EntityId, old, snap.Position, snap.Facing, 1), ob);
                }
            }
        };
    }

    partial void AppendWave4Digest(StringBuilder sb)
    {
        foreach (var ts in _timeStopBubbles.OrderBy(b => b.BubbleId))
            sb.Append($"TS:{ts.BubbleId}:{ts.ExpiresAtTick}|");
        foreach (var pp in _portalPairs.OrderBy(p => p.PortalId))
            sb.Append($"PP:{pp.PortalId}:{pp.TileA.X},{pp.TileA.Y}<>{pp.TileB.X},{pp.TileB.Y}|");
        foreach (var rs in _reactiveSurfaces.OrderBy(r => r.Key.X).ThenBy(r => r.Key.Y))
            sb.Append($"RS:{rs.Key.X},{rs.Key.Y}:{(byte)rs.Value.Surface}|");
    }
}
