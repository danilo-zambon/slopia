using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record CustomMeterState(
    string MeterId,
    int Current,
    int Min,
    int Max,
    bool IsBipolar,
    int LastSignUsed);

public sealed record ArmedTargetActionSeal(
    ulong CasterEntityId,
    string SkillId,
    string MarkTag,
    IReadOnlyList<WatchedTargetActionKind> WatchedActions,
    double DetonationPotencyMultiplier,
    DamageElement Element,
    ulong ExpiresAtTick);

public sealed record CompoundAccrualLedger(
    ulong CreditorEntityId,
    ulong DebtorEntityId,
    string MarkTag,
    double Balance,
    double InterestRate,
    ushort IntervalTicks,
    ulong NextInterestTick,
    ulong ExpiresAtTick,
    bool MutualNonLethalActive);

public sealed record WorldSpatialMarkInstance(
    ulong MarkId,
    ulong OwnerEntityId,
    string MarkTag,
    MarkAnchorKind AnchorKind,
    TileCoord TileOrDroppedPos,
    ulong TargetEntityId,
    MarkDetonationKind DetonationKind,
    double DetonationPotency,
    DamageElement Element,
    ulong DetonateOrExpireAtTick);

public sealed record ActiveGravityZoneInstance(
    ulong ZoneId,
    ulong OwnerEntityId,
    TileCoord Center,
    int RadiusSqm,
    GridDirection? DownDirection,
    bool CrushToFloor,
    double StepCostMultiplier,
    double WallSlamBonusMultiplier,
    ushort WallSlamStunTicks,
    ushort PulseIntervalTicks,
    ulong NextPulseTick,
    ulong ExpiresAtTick);

public sealed record ActiveSymmetricNullifyField(
    ulong FieldId,
    ulong OwnerEntityId,
    TileCoord Center,
    int RadiusSqm,
    bool AffectsCaster,
    ulong ExpiresAtTick);

public sealed partial class LiveActorState
{
    public HashSet<string> EquippedReactiveSkillIds { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, CustomMeterState> CustomMeters { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> SelectedSkillIntensityRatio { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SelectedSkillChantVariant { get; } = new(StringComparer.Ordinal);
    public PartyRoleKind AssignedPartyRole { get; set; } = PartyRoleKind.Any;

    // P02 / P05 Geometria dinâmica & Travessia/Permeação
    public int DynamicReachBonusSqm { get; set; }
    public ulong DynamicGeometryUntilTick { get; set; }
    public TraversalModeFlags ActiveTraversalFlags { get; set; } = TraversalModeFlags.None;
    public ulong ActiveTraversalUntilTick { get; set; }
    public int PendingPermeationEjectImpulseSqm { get; set; } = 2;
    public double NextStrikeEjectionBonusMultiplier { get; set; } = 1.0;

    // P03 Armadura de Energia, Cura Guardada, Sacrifício, Redistribuição & Fraqueza Fixa
    public int EnergyArmorHp { get; set; }
    public int EnergyArmorCoAttackBonus { get; set; }
    public ulong EnergyArmorUntilTick { get; set; }
    public int BankedHealPool { get; set; }
    public int BankedHealCap { get; set; } = 300;
    public bool BankedHealPassiveStoreEnabled { get; set; }
    public bool BankedHealReleaseActive { get; set; }
    public double OffenseAllocationMultiplier { get; set; } = 1.0;
    public double DefenseAllocationMultiplier { get; set; } = 1.0;
    public HashSet<string> FixedWeaknessTags { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string InnateDefenseMaterialTag { get; set; } = "flesh";

    // P04 Ponto fraco, Execução por Flanco, Maldição Persistente & Selos de Ação
    public ulong WeakSpotExposedUntilTick { get; set; }
    public double WeakSpotCritMultiplier { get; set; } = 1.65;
    public Dictionary<GridDirection, (int Count, ulong ExpiresAtTick)> FlankExecutionHits { get; } = [];
    public double PersistentCurseDayAggroMult { get; set; } = 1.0;
    public double PersistentCurseNightAggroMult { get; set; } = 1.0;
    public List<ArmedTargetActionSeal> ArmedActionSeals { get; } = [];

    // P06 Interceptadores, Barreira Espacial, Defesa Automática, Intangibilidade, Reflexo, Redirecionamento, Desarme e Impedir Morte
    public ulong SpatialBarrierUntilTick { get; set; }
    public int SpatialBarrierCostPerHit { get; set; }
    public ulong AutoGuardUntilTick { get; set; }
    public int AutoGuardCostPerTrigger { get; set; }
    public ulong ElementalIntangibilityUntilTick { get; set; }
    public ulong ReflectProjectileUntilTick { get; set; }
    public ulong RedirectDamageTargetEntityId { get; set; }
    public double RedirectDamageRatio { get; set; }
    public ulong RedirectDamageUntilTick { get; set; }
    public ulong PowerNullifiedUntilTick { get; set; }
    public Dictionary<EquipmentSlotKind, ulong> DisarmedSlotsUntilTick { get; } = [];
    public bool PreventDeathArmed { get; set; }
    public string? PreventDeathRequiredMeterId { get; set; }
    public int PreventDeathMeterCost { get; set; }
    public ulong PreventDeathCooldownUntilTick { get; set; }
    public int PreventDeathCooldownTicks { get; set; } = 600;
    public SummonCommandKind CurrentSummonCommand { get; set; } = SummonCommandKind.Follow;
    public TileCoord? SummonHoldAnchorTile { get; set; }

    // Lista opcional de barra substituída (P07 - expandida na Onda 2, já checada pelo validador de conjuração)
    public List<string> ActiveOverrideSkillIds { get; } = [];
    public string? ActiveOverrideSourceSkillId { get; set; }
    public bool RestrictCastToOverrideBar { get; set; }
    public int OverrideRemainingRequiredCasts { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<WorldSpatialMarkInstance> _spatialMarks = [];
    private readonly List<CompoundAccrualLedger> _accrualLedgers = [];
    private readonly List<ActiveGravityZoneInstance> _gravityZones = [];
    private readonly List<ActiveSymmetricNullifyField> _symmetricNullifyFields = [];
    private int _currentTriggerRecursionDepth;

    // Ciclo solar determinístico do mundo: 2400 ticks (2 min) = Dia/Noite alternando a cada 1200 ticks (ou override de clima S04)
    public bool? ForceNighttimeOverride { get; set; }
    public bool IsWorldNighttime => ForceNighttimeOverride ?? ((CurrentTick / 1200UL) % 2UL == 1UL);
    public IReadOnlyList<WorldSpatialMarkInstance> SpatialMarks => _spatialMarks;
    public IReadOnlyList<CompoundAccrualLedger> AccrualLedgers => _accrualLedgers;
    public IReadOnlyList<ActiveGravityZoneInstance> GravityZones => _gravityZones;

    private static bool IsSkillConsideredOffensive(SpatialSkillDefinition skill)
    {
        if (skill.Effects.Any(e => e.Op is
                RealtimeEffectOpKind.DirectDamage or
                RealtimeEffectOpKind.PeriodicDamage or
                RealtimeEffectOpKind.ConsumeMark or
                RealtimeEffectOpKind.MovementControl or
                RealtimeEffectOpKind.ExpandSpatialDomain ||
                (e.Op == RealtimeEffectOpKind.SpeedModifier && e.PotencyMultiplier < 1.0)))
        {
            return true;
        }

        if (skill.ComposablePieces is null)
            return false;

        foreach (var p in skill.ComposablePieces)
        {
            var offensivePiece = p.Kind switch
            {
                ComposablePieceKind.P03_VitalitySacrificeAndMeters =>
                    p.Vitality?.Mode is VitalityPieceOpKind.LayeredDamage or VitalityPieceOpKind.IntensityPercentageOutput or VitalityPieceOpKind.ExtractEssenceToReservoir,
                ComposablePieceKind.P04_MarkAccrualAndDelayedPayload =>
                    p.MarkAccrual?.DetonationKind != MarkDetonationKind.PersistentWorldCurse,
                ComposablePieceKind.P05_ForceGravityAndTraversal =>
                    p.ForceTraversal?.Mode is ForceAndTraversalOpKind.ImpulseVector or ForceAndTraversalOpKind.TelekineticHoldAndThrow or ForceAndTraversalOpKind.DirectionalGravityZone,
                ComposablePieceKind.P06_InterceptorNullifierAndAdaptation =>
                    p.Interceptor?.Mode is InterceptorModeKind.PowerNullification or InterceptorModeKind.DisarmEquipmentSlot or InterceptorModeKind.SealTargetOrSkill,
                ComposablePieceKind.P07_LoadoutFormAndBodyOverride =>
                    p.LoadoutOverride?.TargetScope is OverrideTargetScope.Target or OverrideTargetScope.MutualBodyAndBarSwap,
                ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion =>
                    p.SlotMutation?.Mode == SkillSlotMutationMode.StealToVaultAndOptionalGrant,
                ComposablePieceKind.P10_ServerRollContractAndRuleDomain =>
                    p.RollContractRule?.AttributeContestStat.HasValue == true || !string.IsNullOrEmpty(p.RollContractRule?.AreaRuleLawTag),
                ComposablePieceKind.P11_ControllerOverrideAndFormChain =>
                    p.ControllerChain?.Mode is ActorControlOverrideMode.PuppeteerTarget or ActorControlOverrideMode.InvertDirectionalControls,
                ComposablePieceKind.S01_TemporalClockAndRewind =>
                    p.Temporal?.Mode is TemporalOperationMode.TimeStopBubble or TemporalOperationMode.SkippedTimeSegment,
                ComposablePieceKind.S02_TopologicalLinkAndPocket =>
                    p.Topological?.Mode is TopologicalLinkMode.ElasticTetherOrThread or TopologicalLinkMode.CompressedCaptureCapsule,
                ComposablePieceKind.S03_PerObserverPerceptualFilter =>
                    p.Perceptual?.Mode is PerceptualFilterMode.SensoryIllusionProjection or PerceptualFilterMode.SensoryDeprivation,
                _ => false
            };

            if (offensivePiece)
                return true;
        }

        return false;
    }

    public CombatContextKind DetermineCombatContext(LiveActorState attacker, LiveActorState target)
    {
        if (target.IsBoss)
        {
            var attackersNearby = _actors.Values.Count(a => IsHumanPlayer(a) && a.Hp > 0);
            return attackersNearby >= 4 ? CombatContextKind.Raid : CombatContextKind.Boss;
        }

        var effAttacker = attacker.IsSummon && _actors.TryGetValue(attacker.OwnerEntityId, out var o) ? o : attacker;
        var effTarget = target.IsSummon && _actors.TryGetValue(target.OwnerEntityId, out var to) ? to : target;
        if (IsHumanPlayer(effAttacker) && IsHumanPlayer(effTarget) && effAttacker.EntityId != effTarget.EntityId)
            return CombatContextKind.Pvp;

        return CombatContextKind.PveNormal;
    }

    private void HandleSummonCommandIntent(LiveActorState owner, SummonCommandIntentPacket cmd, List<OutboundEnvelope> outbox)
    {
        foreach (var sum in _actors.Values.Where(a => a.IsSummon && a.OwnerEntityId == owner.EntityId && a.Hp > 0))
        {
            sum.CurrentSummonCommand = cmd.Command;
            sum.SummonHoldAnchorTile = cmd.AnchorTile;
            if (cmd.Command == SummonCommandKind.HoldTile)
                sum.LockedTargetEntityId = 0;
            else if (cmd.TargetEntityId != 0 && _actors.ContainsKey(cmd.TargetEntityId))
                sum.LockedTargetEntityId = cmd.TargetEntityId;
        }
    }

    private void HandleSelectSkillModifierIntent(LiveActorState actor, SelectSkillModifierIntentPacket mod, ImmutableWorldContent content)
    {
        if (!content.Skills.ContainsKey(mod.SkillId))
            return;

        if (mod.IntensityRatio > 0)
            actor.SelectedSkillIntensityRatio[mod.SkillId] = Math.Clamp(mod.IntensityRatio, 0.05, 1.00);

        if (!string.IsNullOrWhiteSpace(mod.VariantId))
            actor.SelectedSkillChantVariant[mod.SkillId] = mod.VariantId;
    }

    private void HandleTriggerRemoteSkillActionIntent(
        LiveActorState actor,
        TriggerRemoteSkillActionIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Detona marcas remotas armadas pelo jogador (P04 RemoteCommand — ex.: bomba agendada / prego remoto)
        for (var i = _spatialMarks.Count - 1; i >= 0; i--)
        {
            var mk = _spatialMarks[i];
            if (mk.OwnerEntityId != actor.EntityId || mk.DetonationKind != MarkDetonationKind.RemoteCommand)
                continue;
            if (!string.IsNullOrWhiteSpace(req.SkillIdOrMarkTag) && !string.Equals(mk.MarkTag, req.SkillIdOrMarkTag, StringComparison.Ordinal))
                continue;

            _spatialMarks.RemoveAt(i);
            DetonateSpatialMark(actor, mk, outbox);
        }
    }

    private bool IsSkillCastBlockedByNullificationOrLoadout(LiveActorState actor, TileCoord actorPos, SpatialSkillDefinition skill)
    {
        if (CurrentTick < actor.PowerNullifiedUntilTick || CurrentTick < actor.SealedUntilTick)
            return true;

        if (actor.SuppressedIndividualSkillsUntilTick.TryGetValue(skill.Id, out var supUntil) && CurrentTick < supUntil)
            return true;

        foreach (var field in _symmetricNullifyFields)
        {
            if (CurrentTick >= field.ExpiresAtTick || field.Center.Z != actorPos.Z)
                continue;
            if (field.Center.ChebyshevDistance2D(actorPos) > field.RadiusSqm)
                continue;
            if (field.OwnerEntityId != actor.EntityId || field.AffectsCaster)
                return true;
        }

        if (actor.RestrictCastToOverrideBar && actor.ActiveOverrideSkillIds.Count > 0 &&
            !actor.ActiveOverrideSkillIds.Contains(skill.Id))
        {
            return true;
        }

        return false;
    }

    private bool EvaluateComposableTriggerGates(
        LiveActorState actor,
        SpatialEntityBody actorBody,
        LiveActorState? primaryTarget,
        SpatialSkillDefinition skill,
        ImmutableWorldContent content)
    {
        if (skill.ComposablePieces is null || skill.ComposablePieces.Count == 0)
            return true;

        foreach (var piece in skill.ComposablePieces)
        {
            if (piece.Kind != ComposablePieceKind.P01_TriggerAndGate || piece.TriggerGate is not { } gate)
                continue;

            if (gate.RequiredPartyRole != PartyRoleKind.Any && actor.AssignedPartyRole != gate.RequiredPartyRole)
                return false;

            if (gate.EnvironmentRequirement != EnvironmentStateRequirement.Any)
            {
                var terrain = _grid.GetTerrain(actorBody.Position);
                var envOk = gate.EnvironmentRequirement switch
                {
                    EnvironmentStateRequirement.Daytime => !IsWorldNighttime,
                    EnvironmentStateRequirement.Nighttime => IsWorldNighttime,
                    EnvironmentStateRequirement.StandingOnWater => terrain == TerrainTileKind.Water,
                    _ => CheckExtendedSurfaceEnvironment(actorBody.Position, gate.EnvironmentRequirement)
                };
                if (!envOk)
                    return false;
            }

            if (gate.GazeMode != GazeConditionMode.None)
            {
                if (primaryTarget is null || _grid.GetEntity(primaryTarget.EntityId) is not { } tBody)
                    return false;
                if (!_grid.HasLineOfSight(actorBody.Position, tBody.Position))
                    return false;

                var expectedFromCaster = GridDirectionExtensions.FromVector(tBody.Position.X - actorBody.Position.X, tBody.Position.Y - actorBody.Position.Y, actorBody.Facing);
                var expectedFromTarget = GridDirectionExtensions.FromVector(actorBody.Position.X - tBody.Position.X, actorBody.Position.Y - tBody.Position.Y, tBody.Facing);

                var casterLooks = actorBody.Facing == expectedFromCaster;
                var targetLooks = tBody.Facing == expectedFromTarget;

                var gazeOk = gate.GazeMode switch
                {
                    GazeConditionMode.CasterLookingAtTarget => casterLooks,
                    GazeConditionMode.TargetLookingAtCaster => targetLooks,
                    GazeConditionMode.MutualEyeContact => casterLooks && targetLooks,
                    _ => true
                };
                if (!gazeOk)
                    return false;
            }

            if (gate.RequiredTargetTags is { Count: > 0 })
            {
                if (primaryTarget is null)
                    return false;
                foreach (var reqTag in gate.RequiredTargetTags)
                {
                    if (!primaryTarget.ActiveMarksUntilTick.TryGetValue(reqTag, out var until) || CurrentTick >= until)
                        return false;
                }
            }
        }

        return true;
    }

    private void ExecuteComposablePiecesForCast(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.RestrictCastToOverrideBar && actor.OverrideRemainingRequiredCasts > 0)
        {
            actor.OverrideRemainingRequiredCasts--;
            if (actor.OverrideRemainingRequiredCasts <= 0)
            {
                actor.RestrictCastToOverrideBar = false;
                actor.ActiveOverrideSkillIds.Clear();
                actor.ActiveOverrideSourceSkillId = null;
                if (IsHumanPlayer(actor))
                    outbox.Add(new OutboundEnvelope(actor.EntityId, new SkillBarOverrideDeltaPacket(actor.EntityId, string.Empty, false, [])));
            }
        }

        if (skill.ComposablePieces is null || skill.ComposablePieces.Count == 0)
            return;

        // Pré-leitura de cinemática (P02) para ricochetes, correntes e alcance
        var kinSpec = skill.ComposablePieces.FirstOrDefault(p => p.Kind == ComposablePieceKind.P02_KinematicsAndBodyGeometry)?.Kinematics;
        if (kinSpec is not null)
            ApplyKinematicsAndBodyGeometry(actor, casterBody, skill, kinSpec, hitTargets, outbox);

        // Pré-leitura de penetração/corte por percepção (P06) acoplado ao golpe
        var hasPenetration = false;
        IReadOnlyList<string>? perceptionCutTags = null;
        foreach (var p in skill.ComposablePieces)
        {
            if (p.Kind == ComposablePieceKind.P06_InterceptorNullifierAndAdaptation && p.Interceptor is { } ic)
            {
                if (ic.Mode == InterceptorModeKind.DefenseAndSoulPenetration)
                    hasPenetration = true;
                if (ic.Mode == InterceptorModeKind.PerceptionRuleSever && ic.PerceptionCuttableDefenseTags is { Count: > 0 })
                    perceptionCutTags = ic.PerceptionCuttableDefenseTags;
            }
        }

        foreach (var piece in skill.ComposablePieces)
        {
            switch (piece.Kind)
            {
                case ComposablePieceKind.P01_TriggerAndGate when piece.TriggerGate is { WatchedTargetActions.Count: > 0 } tg:
                {
                    var mkSpec = skill.ComposablePieces.FirstOrDefault(x => x.Kind == ComposablePieceKind.P04_MarkAccrualAndDelayedPayload)?.MarkAccrual;
                    var durTicks = SimClock.MsToTicks(mkSpec?.DurationMs ?? 6000);
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        victim.ArmedActionSeals.Add(new ArmedTargetActionSeal(
                            actor.EntityId,
                            skill.Id,
                            mkSpec?.MarkTag ?? $"{skill.Id}_action_seal",
                            tg.WatchedTargetActions!,
                            mkSpec?.DetonationPotencyMultiplier ?? 2.2,
                            mkSpec?.DetonationElement ?? DamageElement.Astral,
                            CurrentTick + durTicks));
                    }
                    break;
                }

                case ComposablePieceKind.P03_VitalitySacrificeAndMeters when piece.Vitality is { } vit:
                    ExecuteVitalityAndMeterPiece(actor, casterBody, skill, vit, kinSpec, hasPenetration, perceptionCutTags, hitTargets, outbox);
                    break;

                case ComposablePieceKind.P04_MarkAccrualAndDelayedPayload when piece.MarkAccrual is { } mk:
                    ExecuteMarkAndAccrualPiece(actor, casterBody, skill, cast, mk, affectedTiles, hitTargets, content, outbox);
                    break;

                case ComposablePieceKind.P05_ForceGravityAndTraversal when piece.ForceTraversal is { } ft:
                    ExecuteForceGravityTraversalPiece(actor, casterBody, skill, cast, primaryTarget, ft, affectedTiles, hitTargets, outbox);
                    break;

                case ComposablePieceKind.P06_InterceptorNullifierAndAdaptation when piece.Interceptor is { } ic:
                    ExecuteInterceptorNullifierPiece(actor, casterBody, skill, primaryTarget, ic, hitTargets, content, outbox);
                    break;

                default:
                    // Ondas 2..4 despacham P07..P12 e S01..S04 em seus módulos parciais correspondentes
                    ExecuteAdvancedWavePieces(actor, casterBody, skill, cast, primaryTarget, piece, affectedTiles, hitTargets, content, outbox);
                    break;
            }
        }
    }

    private void ApplyKinematicsAndBodyGeometry(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        KinematicsAndGeometrySpec kin,
        List<LiveActorState> hitTargets,
        List<OutboundEnvelope> outbox)
    {
        if (kin.ReachBonusSqm > 0)
        {
            actor.DynamicReachBonusSqm = kin.ReachBonusSqm;
            actor.DynamicGeometryUntilTick = CurrentTick + 160;
        }

        if (kin.FootprintOverrideW > 0 && kin.FootprintOverrideH > 0)
        {
            if (_grid.TryResizeEntityFootprint(actor.EntityId, kin.FootprintOverrideW, kin.FootprintOverrideH))
            {
                actor.FootprintW = kin.FootprintOverrideW;
                actor.FootprintH = kin.FootprintOverrideH;
            }
        }

        // Ricochetes ou saltos em corrente para adicionar novos alvos válidos próximos
        var extraHops = Math.Max(kin.BounceCount, kin.ChainCount);
        if (extraHops > 0 && hitTargets.Count > 0)
        {
            var lastVictim = hitTargets[^1];
            var lastPos = _grid.GetEntity(lastVictim.EntityId)?.Position ?? casterBody.Position;
            var radius = Math.Max(2, kin.ChainRadiusSqm);

            for (var hop = 0; hop < extraHops; hop++)
            {
                LiveActorState? nextHop = null;
                var bestDist = int.MaxValue;

                foreach (var cid in _aoi.QueryViewport(lastPos, radius, radius))
                {
                    if (cid == actor.EntityId || hitTargets.Any(h => h.EntityId == cid))
                        continue;
                    if (!_actors.TryGetValue(cid, out var cand) || cand.Hp <= 0 || !CanActorOffensivelyTarget(actor, cand))
                        continue;
                    var cb = _grid.GetEntity(cid);
                    if (cb is null || _grid.IsProtectionZone(cb.Position))
                        continue;
                    var d = lastPos.ChebyshevDistance2D(cb.Position);
                    if (d <= radius && d < bestDist)
                    {
                        bestDist = d;
                        nextHop = cand;
                    }
                }

                if (nextHop is null)
                    break;

                var nextPos = _grid.GetEntity(nextHop.EntityId)!.Position;
                BroadcastToAoiPlayers(lastPos, new ProjectileSpawnPacket(lastPos, nextPos, 2, skill.Visual), outbox);
                hitTargets.Add(nextHop);
                lastPos = nextPos;
            }
        }
    }

    private void ExecuteVitalityAndMeterPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        VitalityAndMeterSpec vit,
        KinematicsAndGeometrySpec? kin,
        bool hasPenetration,
        IReadOnlyList<string>? perceptionCutTags,
        List<LiveActorState> hitTargets,
        List<OutboundEnvelope> outbox)
    {
        // 1. Aplica Sacrifício declarativo se presente
        if (vit.SacrificeKind != SacrificeResourceKind.None && vit.SacrificeAmount > 0)
        {
            switch (vit.SacrificeKind)
            {
                case SacrificeResourceKind.CurrentHpPercent:
                    var hpCost = Math.Max(1, (int)Math.Round(actor.Hp * Math.Clamp(vit.SacrificeAmount, 0.01, 0.90)));
                    actor.Hp = Math.Max(1, actor.Hp - hpCost);
                    break;
                case SacrificeResourceKind.TempMaxHpPercent:
                    var maxReduction = Math.Max(5, (int)Math.Round(actor.MaxHp * Math.Clamp(vit.SacrificeAmount, 0.01, 0.50)));
                    actor.MaxHp = Math.Max(50, actor.MaxHp - maxReduction);
                    actor.Hp = Math.Min(actor.Hp, actor.MaxHp);
                    break;
                case SacrificeResourceKind.StatPenalty:
                    actor.BaseDefense = Math.Max(0, actor.BaseDefense - (int)Math.Round(vit.SacrificeAmount));
                    break;
            }
        }

        // 2. Medidores Customizados / Medidor Duplo Bipolar (Todoroki / Sangue / Munição)
        var bipolarSynergyMult = 1.0;
        if (!string.IsNullOrWhiteSpace(vit.CustomMeterId))
        {
            if (!actor.CustomMeters.TryGetValue(vit.CustomMeterId, out var meter))
            {
                meter = new CustomMeterState(
                    vit.CustomMeterId,
                    vit.IsBipolarGauge ? 0 : Math.Max(0, vit.MeterMin),
                    vit.IsBipolarGauge ? -100 : vit.MeterMin,
                    vit.IsBipolarGauge ? 100 : Math.Max(1, vit.MeterMax),
                    vit.IsBipolarGauge,
                    0);
            }

            var sign = Math.Sign(vit.MeterDelta);
            if (meter.IsBipolar && sign != 0 && meter.LastSignUsed != 0 && sign != meter.LastSignUsed)
            {
                // Alternou entre os dois polos (ex.: Gelo <-> Fogo) -> alivia sobrecarga e ganha bônus de equilíbrio térmico!
                bipolarSynergyMult = 1.25;
            }

            var nextVal = Math.Clamp(meter.Current + vit.MeterDelta, meter.Min, meter.Max);
            meter = meter with { Current = nextVal, LastSignUsed = sign != 0 ? sign : meter.LastSignUsed };
            actor.CustomMeters[vit.CustomMeterId] = meter;

            if (meter.IsBipolar && Math.Abs(nextVal) > (int)Math.Round(meter.Max * vit.OverloadThresholdRatio))
            {
                // Sobrecarga de um único lado (congelamento/superaquecimento)
                actor.ActiveSpeedEffectMultiplier = 0.70;
                actor.ActiveSpeedEffectUntilTick = CurrentTick + 60;
                actor.Hp = Math.Max(1, actor.Hp - Math.Max(3, actor.MaxHp / 25));
            }

            SyncActorMeters(actor, outbox);
        }

        if (vit.FixedWeaknessTags is { Count: > 0 })
        {
            foreach (var w in vit.FixedWeaknessTags)
                actor.FixedWeaknessTags.Add(w);
        }

        var ejectMult = actor.NextStrikeEjectionBonusMultiplier;
        actor.NextStrikeEjectionBonusMultiplier = 1.0;

        switch (vit.Mode)
        {
            case VitalityPieceOpKind.LayeredDamage:
            {
                var effLayer = hasPenetration && vit.DamageLayer == DamageLayerKind.Physical
                    ? DamageLayerKind.AstralSoul
                    : vit.DamageLayer;
                var isReflectable = !(kin?.NonReflectableDirectForce ?? false) && skill.Targeting is SpatialTargetingMode.LinearProjectile or SpatialTargetingMode.TargetLock;

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var raw = (int)Math.Round(actor.BaseAttackPower * vit.PotencyMultiplier * bipolarSynergyMult * ejectMult);
                    ApplyDamage(
                        actor,
                        victim,
                        Math.Max(1, raw),
                        vit.Element,
                        outbox,
                        allowParry: effLayer != DamageLayerKind.Conceptual,
                        attackLayer: effLayer,
                        isReflectableProjectile: isReflectable,
                        perceptionCuttableTags: perceptionCutTags);
                }
                break;
            }

            case VitalityPieceOpKind.IntensityPercentageOutput:
            {
                var chosenRatio = actor.SelectedSkillIntensityRatio.GetValueOrDefault(skill.Id, vit.SafeIntensityThresholdRatio);
                chosenRatio = Math.Clamp(chosenRatio, 0.05, 1.00);
                var scaledMult = vit.PotencyMultiplier * (0.45 + (chosenRatio * 2.55));

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var raw = (int)Math.Round(actor.BaseAttackPower * scaledMult * ejectMult);
                    ApplyDamage(actor, victim, Math.Max(1, raw), vit.Element, outbox, attackLayer: vit.DamageLayer);
                }

                // Auto-dano nos próprios membros acima do limite seguro (Midoriya 100%)
                if (chosenRatio > vit.SafeIntensityThresholdRatio && vit.SelfBacklashMultiplier > 0)
                {
                    var excess = chosenRatio - vit.SafeIntensityThresholdRatio;
                    var backlashHp = Math.Max(4, (int)Math.Round(actor.MaxHp * excess * vit.SelfBacklashMultiplier));
                    actor.Hp = Math.Max(1, actor.Hp - backlashHp);
                    var pos = casterBody.Position;
                    BroadcastToAoiPlayers(pos, new CombatHitEventPacket(actor.EntityId, actor.EntityId, pos, backlashHp, false, true, (byte)DamageElement.Physical, actor.Hp, actor.MaxHp), outbox);
                }
                break;
            }

            case VitalityPieceOpKind.EnergyArmorLayer:
            {
                actor.EnergyArmorHp = Math.Max(actor.EnergyArmorHp, (int)Math.Round((40 + actor.Level * 8) * vit.PotencyMultiplier));
                actor.EnergyArmorCoAttackBonus = Math.Max(4, (int)Math.Round(actor.BaseAttackPower * 0.35 * vit.PotencyMultiplier));
                actor.EnergyArmorUntilTick = CurrentTick + 240;
                break;
            }

            case VitalityPieceOpKind.BankedHealReservoir:
            {
                actor.BankedHealPassiveStoreEnabled = true;
                actor.BankedHealCap = Math.Max(150, (int)Math.Round(actor.MaxHp * 1.5 * vit.PotencyMultiplier));
                if (vit.MeterDelta > 0)
                    actor.BankedHealPool = Math.Min(actor.BankedHealCap, actor.BankedHealPool + vit.MeterDelta);
                if (actor.BankedHealPool > 0)
                    actor.BankedHealReleaseActive = !actor.BankedHealReleaseActive;
                break;
            }

            case VitalityPieceOpKind.PeriodicRegenWithCost:
            {
                if (!actor.ForbidSelfHealFromVow)
                {
                    var heal = Math.Max(10, (int)Math.Round((25 + actor.Level * 4) * vit.PotencyMultiplier));
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                    BroadcastToAoiPlayers(casterBody.Position, new CombatHitEventPacket(actor.EntityId, actor.EntityId, casterBody.Position, heal, true, false, (byte)DamageElement.Radiant, actor.Hp, actor.MaxHp), outbox);
                }
                break;
            }

            case VitalityPieceOpKind.RedistributeOffenseDefense:
            {
                // PotencyMultiplier > 1 concentra em ataque; < 1 concentra em guarda defensiva
                actor.OffenseAllocationMultiplier = Math.Clamp(vit.PotencyMultiplier, 0.50, 1.80);
                actor.DefenseAllocationMultiplier = Math.Clamp(2.0 - actor.OffenseAllocationMultiplier, 0.45, 1.75);
                break;
            }

            case VitalityPieceOpKind.ExtractEssenceToReservoir:
            case VitalityPieceOpKind.CollectiveChargeReservoir:
            {
                var meterId = vit.CustomMeterId ?? "essence_reservoir";
                var cur = actor.CustomMeters.GetValueOrDefault(meterId) ?? new CustomMeterState(meterId, 0, 0, Math.Max(100, vit.MeterMax), false, 0);
                var gained = Math.Max(15, vit.MeterDelta > 0 ? vit.MeterDelta : 25);

                if (vit.Mode == VitalityPieceOpKind.CollectiveChargeReservoir)
                {
                    // Aliados da Party próximos doam fração de energia voluntariamente
                    foreach (var ally in _actors.Values.Where(a => a.EntityId != actor.EntityId && a.Hp > 0 &&
                                 ((IsHumanPlayer(a) && !string.IsNullOrEmpty(actor.PartyId) && a.PartyId == actor.PartyId) || (a.IsSummon && a.OwnerEntityId == actor.EntityId))))
                    {
                        if (_grid.GetEntity(ally.EntityId) is { } ab && ab.Position.IsSameFloor(casterBody.Position) && ab.Position.ChebyshevDistance2D(casterBody.Position) <= 6 && ally.PrimaryResource >= 15)
                        {
                            ally.PrimaryResource -= 15;
                            gained += 25;
                        }
                    }
                }

                actor.CustomMeters[meterId] = cur with { Current = Math.Min(cur.Max, cur.Current + gained) };
                SyncActorMeters(actor, outbox);
                break;
            }
        }
    }

    private void ExecuteMarkAndAccrualPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        MarkAndAccrualSpec mk,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(500, mk.DurationMs));

        if (mk.DetonationKind == MarkDetonationKind.PersistentWorldCurse)
        {
            actor.PersistentCurseDayAggroMult = Math.Max(1.0, mk.AggroRadiusMultiplier);
            actor.PersistentCurseNightAggroMult = Math.Max(actor.PersistentCurseDayAggroMult, mk.NightAggroBonusMultiplier);
            return;
        }

        if (mk.AnchorKind is MarkAnchorKind.Tile or MarkAnchorKind.DroppedProjectile)
        {
            var anchorPos = cast.CrosshairTile ?? (affectedTiles.Count > 0 ? affectedTiles[^1] : casterBody.Position);
            var triggerTicks = mk.DetonationKind == MarkDetonationKind.TimedDelay
                ? SimClock.MsToTicks(Math.Max(250, mk.DelayOrIntervalMs))
                : durTicks;

            _spatialMarks.Add(new WorldSpatialMarkInstance(
                AllocateEntityId(),
                actor.EntityId,
                mk.MarkTag,
                mk.AnchorKind,
                anchorPos,
                TargetEntityId: 0,
                mk.DetonationKind,
                mk.DetonationPotencyMultiplier,
                mk.DetonationElement,
                CurrentTick + triggerTicks));
            return;
        }

        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
        {
            var effMarkTicks = ComputeDebuffTicks(actor, victim, durTicks);
            victim.ActiveMarksUntilTick[mk.MarkTag] = CurrentTick + effMarkTicks;

            if (mk.WeakSpotCritMultiplier > 1.0)
            {
                victim.WeakSpotExposedUntilTick = CurrentTick + effMarkTicks;
                victim.WeakSpotCritMultiplier = mk.WeakSpotCritMultiplier;
            }

            switch (mk.DetonationKind)
            {
                case MarkDetonationKind.TimedDelay or MarkDetonationKind.RemoteCommand:
                {
                    var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? casterBody.Position;
                    var tTicks = mk.DetonationKind == MarkDetonationKind.TimedDelay
                        ? SimClock.MsToTicks(Math.Max(250, mk.DelayOrIntervalMs))
                        : durTicks;
                    _spatialMarks.Add(new WorldSpatialMarkInstance(
                        AllocateEntityId(),
                        actor.EntityId,
                        mk.MarkTag,
                        MarkAnchorKind.Actor,
                        vPos,
                        victim.EntityId,
                        mk.DetonationKind,
                        mk.DetonationPotencyMultiplier,
                        mk.DetonationElement,
                        CurrentTick + tTicks));
                    break;
                }

                case MarkDetonationKind.ThresholdCompoundBankruptcy:
                {
                    var intTicks = SimClock.MsToTicks(Math.Max(500, mk.DelayOrIntervalMs));
                    var existingIdx = _accrualLedgers.FindIndex(l => l.CreditorEntityId == actor.EntityId && l.DebtorEntityId == victim.EntityId && l.MarkTag == mk.MarkTag);
                    var initialLoan = Math.Max(15.0, actor.BaseAttackPower * 0.9);
                    var mutualNonLethal = skill.ComposablePieces?.Any(p =>
                        p.Kind == ComposablePieceKind.P06_InterceptorNullifierAndAdaptation &&
                        p.Interceptor?.Mode == InterceptorModeKind.MutualDamageToCounterLedger) ?? false;

                    if (existingIdx >= 0)
                    {
                        var cur = _accrualLedgers[existingIdx];
                        _accrualLedgers[existingIdx] = cur with { Balance = cur.Balance + initialLoan, ExpiresAtTick = CurrentTick + durTicks };
                    }
                    else
                    {
                        _accrualLedgers.Add(new CompoundAccrualLedger(
                            actor.EntityId,
                            victim.EntityId,
                            mk.MarkTag,
                            initialLoan,
                            Math.Max(0.05, mk.CompoundInterestRate),
                            intTicks,
                            CurrentTick + intTicks,
                            CurrentTick + durTicks,
                            mutualNonLethal));
                    }
                    break;
                }

                case MarkDetonationKind.RepeatedFlankExecution:
                {
                    var vBody = _grid.GetEntity(victim.EntityId);
                    var flankDir = vBody is not null
                        ? GridDirectionExtensions.FromVector(casterBody.Position.X - vBody.Position.X, casterBody.Position.Y - vBody.Position.Y, GridDirection.North)
                        : casterBody.Facing;

                    var curCount = victim.FlankExecutionHits.TryGetValue(flankDir, out var entry) && CurrentTick < entry.ExpiresAtTick
                        ? entry.Count + mk.StacksPerApplication
                        : mk.StacksPerApplication;

                    if (curCount >= Math.Max(2, mk.MaxStacksOrThreshold))
                    {
                        victim.FlankExecutionHits.Remove(flankDir);
                        var ctx = DetermineCombatContext(actor, victim);
                        var execDmg = ctx switch
                        {
                            CombatContextKind.Pvp => Math.Max(25, (int)Math.Round(victim.MaxHp * content.ContextPolicies.PvpExecutionMaxHpCapRatio)),
                            CombatContextKind.Boss or CombatContextKind.Raid => Math.Max(40, (int)Math.Round(actor.BaseAttackPower * content.ContextPolicies.BossExecutionCapMultiplier)),
                            _ => Math.Max(victim.Hp + 10, (int)Math.Round(actor.BaseAttackPower * mk.DetonationPotencyMultiplier * 3.0))
                        };
                        ApplyDamage(actor, victim, execDmg, mk.DetonationElement, outbox, allowParry: false, attackLayer: DamageLayerKind.AstralSoul);
                    }
                    else
                    {
                        victim.FlankExecutionHits[flankDir] = (curCount, CurrentTick + durTicks);
                    }
                    break;
                }
            }
        }
    }

    private void ExecuteForceGravityTraversalPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        ForceGravityTraversalSpec ft,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        List<OutboundEnvelope> outbox)
    {
        switch (ft.Mode)
        {
            case ForceAndTraversalOpKind.TeleportToMark:
            {
                TileCoord? dest = null;
                // 1) Procura marca espacial no andar (tile, adaga no chão ou ator marcado)
                var spatialMark = _spatialMarks.LastOrDefault(m =>
                    m.OwnerEntityId == actor.EntityId &&
                    CurrentTick < m.DetonateOrExpireAtTick &&
                    (string.IsNullOrEmpty(ft.TargetMarkTag) || m.MarkTag == ft.TargetMarkTag));

                if (spatialMark is not null)
                {
                    dest = spatialMark.TargetEntityId != 0 && _grid.GetEntity(spatialMark.TargetEntityId) is { } mb
                        ? StarterRegionMapBuilder.FindFreeSpawnNear(_grid, mb.Position, actor.FootprintW, actor.FootprintH)
                        : StarterRegionMapBuilder.FindFreeSpawnNear(_grid, spatialMark.TileOrDroppedPos, actor.FootprintW, actor.FootprintH);
                }
                else if (!string.IsNullOrEmpty(ft.TargetMarkTag))
                {
                    var markedActor = _actors.Values.FirstOrDefault(a =>
                        a.Hp > 0 && a.ActiveMarksUntilTick.TryGetValue(ft.TargetMarkTag, out var u) && CurrentTick < u);
                    if (markedActor is not null && _grid.GetEntity(markedActor.EntityId) is { } mab)
                        dest = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, mab.Position, actor.FootprintW, actor.FootprintH);
                }

                if (dest.HasValue && dest.Value.IsSameFloor(casterBody.Position) && !_grid.IsProtectionZone(dest.Value))
                {
                    var oldPos = casterBody.Position;
                    if (_grid.TryTeleportEntity(actor.EntityId, dest.Value))
                    {
                        _aoi.Upsert(actor.EntityId, dest.Value);
                        BroadcastToAoiPlayers(dest.Value, new EntityStepPacket(actor.EntityId, oldPos, dest.Value, casterBody.Facing, 1), outbox);
                        if (IsHumanPlayer(actor))
                        {
                            SendViewportIfMovedFar(actor, dest.Value, force: true, outbox);
                            SyncObserverAoi(actor, outbox);
                        }
                    }
                }
                break;
            }

            case ForceAndTraversalOpKind.AtomicSwapPositions:
            {
                var swapPartner = primaryTarget ?? hitTargets.FirstOrDefault(t => t.EntityId != actor.EntityId);
                if (swapPartner is null || swapPartner.Hp <= 0)
                    break;
                var partnerBody = _grid.GetEntity(swapPartner.EntityId);
                if (partnerBody is null || !partnerBody.Position.IsSameFloor(casterBody.Position))
                    break;
                if (_grid.IsProtectionZone(casterBody.Position) || _grid.IsProtectionZone(partnerBody.Position))
                    break;

                var oldCasterPos = casterBody.Position;
                var oldPartnerPos = partnerBody.Position;
                if (_grid.TryAtomicSwapEntities(actor.EntityId, swapPartner.EntityId))
                {
                    _aoi.Upsert(actor.EntityId, oldPartnerPos);
                    _aoi.Upsert(swapPartner.EntityId, oldCasterPos);
                    BroadcastToAoiPlayers(oldPartnerPos, new EntityStepPacket(actor.EntityId, oldCasterPos, oldPartnerPos, casterBody.Facing, 1), outbox);
                    BroadcastToAoiPlayers(oldCasterPos, new EntityStepPacket(swapPartner.EntityId, oldPartnerPos, oldCasterPos, partnerBody.Facing, 1), outbox);
                }
                break;
            }

            case ForceAndTraversalOpKind.TelekineticHoldAndThrow:
            {
                var throwDir = ft.GravityDownDirection ?? cast.Facing.ToCardinalFacing(casterBody.Facing);
                var dirVec = throwDir.ToDelta();
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var vBody = _grid.GetEntity(victim.EntityId);
                    if (vBody is null) continue;
                    var slammedWall = DisplaceWithWallCollisionCheck(victim, dirVec, Math.Max(1, Math.Abs(ft.DistanceSqm)), outbox);
                    if (slammedWall)
                    {
                        var slamDmg = Math.Max(8, (int)Math.Round(actor.BaseAttackPower * ft.WallSlamBonusMultiplier));
                        if (ft.WallSlamStunMs > 0)
                            victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + SimClock.MsToTicks(ft.WallSlamStunMs));
                        ApplyDamage(actor, victim, slamDmg, DamageElement.Physical, outbox, allowParry: false);
                    }
                }
                break;
            }

            case ForceAndTraversalOpKind.DirectionalGravityZone:
            {
                var center = cast.CrosshairTile ?? (primaryTarget is not null && _grid.GetEntity(primaryTarget.EntityId) is { } pb ? pb.Position : casterBody.Position);
                var durTicks = SimClock.MsToTicks(Math.Max(1500, ft.DurationMs));
                var zone = new ActiveGravityZoneInstance(
                    AllocateEntityId(),
                    actor.EntityId,
                    center,
                    Math.Clamp(skill.RangeSqm > 0 ? skill.RangeSqm : 3, 2, 6),
                    ft.CrushToFloor ? null : (ft.GravityDownDirection ?? casterBody.Facing),
                    ft.CrushToFloor,
                    Math.Clamp(ft.StepCostMultiplier, 1.0, 4.0),
                    ft.WallSlamBonusMultiplier,
                    SimClock.MsToTicks(Math.Max(0, ft.WallSlamStunMs)),
                    PulseIntervalTicks: 16,
                    NextPulseTick: CurrentTick + 1,
                    ExpiresAtTick: CurrentTick + durTicks);
                _gravityZones.Add(zone);
                break;
            }

            case ForceAndTraversalOpKind.GrantTraversalOrPermeation:
            {
                var durTicks = SimClock.MsToTicks(Math.Max(1000, ft.DurationMs));
                actor.ActiveTraversalFlags = ft.TraversalFlags;
                actor.ActiveTraversalUntilTick = CurrentTick + durTicks;
                actor.PendingPermeationEjectImpulseSqm = Math.Max(1, ft.EjectionImpulseSqm);

                casterBody.AllowWaterWalk = (ft.TraversalFlags & TraversalModeFlags.WaterWalk) != 0;
                casterBody.IgnoreTerrainStepPenalty = (ft.TraversalFlags & TraversalModeFlags.HoverZeroFriction) != 0;
                if ((ft.TraversalFlags & TraversalModeFlags.SolidPermeation) != 0)
                    _grid.SetPermeationMode(actor.EntityId, enabled: true);
                break;
            }

            default:
            {
                var vec = ft.DistanceSqm < 0
                    ? (-casterBody.Facing.ToDelta().Dx, -casterBody.Facing.ToDelta().Dy)
                    : casterBody.Facing.ToDelta();
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    DisplaceEntityAlongVector(victim, vec, Math.Max(1, Math.Abs(ft.DistanceSqm)), outbox);
                break;
            }
        }
    }

    private void ExecuteInterceptorNullifierPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        InterceptorNullifierAdaptSpec ic,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(500, ic.DurationMs));

        switch (ic.Mode)
        {
            case InterceptorModeKind.SpatialApproachBarrier:
                actor.SpatialBarrierUntilTick = CurrentTick + durTicks;
                actor.SpatialBarrierCostPerHit = Math.Max(0, ic.ResourceOrMeterCostPerTrigger);
                break;

            case InterceptorModeKind.ReactiveAutoGuard:
                actor.AutoGuardUntilTick = CurrentTick + durTicks;
                actor.AutoGuardCostPerTrigger = Math.Max(4, ic.ResourceOrMeterCostPerTrigger);
                break;

            case InterceptorModeKind.ElementalIntangibility:
                actor.ElementalIntangibilityUntilTick = CurrentTick + durTicks;
                break;

            case InterceptorModeKind.ReflectProjectile:
                actor.ReflectProjectileUntilTick = CurrentTick + durTicks;
                break;

            case InterceptorModeKind.RedirectDamageToLinked:
            {
                var linked = primaryTarget
                    ?? _actors.Values.FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0)
                    ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId);
                if (linked is not null)
                {
                    actor.RedirectDamageTargetEntityId = linked.EntityId;
                    actor.RedirectDamageRatio = Math.Clamp(ic.DamageReductionOrRedirectRatio, 0.1, 1.0);
                    actor.RedirectDamageUntilTick = CurrentTick + durTicks;
                }
                break;
            }

            case InterceptorModeKind.PowerNullification:
            {
                if (ic.SymmetricAffectsCaster)
                {
                    _symmetricNullifyFields.Add(new ActiveSymmetricNullifyField(
                        AllocateEntityId(),
                        actor.EntityId,
                        casterBody.Position,
                        Math.Clamp(skill.RangeSqm > 0 ? skill.RangeSqm : 4, 2, 7),
                        AffectsCaster: true,
                        CurrentTick + durTicks));
                }

                // Tenta estilhaçar Domínios hostis sobrepostos se o refinamento/prioridade permitir
                var band = content.GradeBands[skill.Grade];
                var nullifyScore = PowerIndexCalculator.Evaluate(skill, band).EffectivePowerIndex * (1.0 + actor.Level * 0.02);
                for (var d = _activeDomains.Count - 1; d >= 0; d--)
                {
                    var dom = _activeDomains[d];
                    if (dom.OwnerEntityId == actor.EntityId || !dom.Contains(casterBody.Position))
                        continue;
                    var hitOwner = hitTargets.Any(h => h.EntityId == dom.OwnerEntityId);
                    if (ResolutionPriorityEngine.ResolveNullifyAgainstDomain(content.ResolutionPriorities, nullifyScore, dom.RefinementScore, hitOwner) ==
                        ConflictResolutionOutcome.DomainShatteredByNullification)
                    {
                        _activeDomains.RemoveAt(d);
                        SpatialDomainRules.RefreshClashFlags(_activeDomains);
                    }
                }

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ctx == CombatContextKind.Pvp ? Math.Min(ic.DurationMs, 4000) : ic.DurationMs;
                    var effNullTicks = ComputeDebuffTicks(actor, victim, SimClock.MsToTicks(effMs));
                    victim.PowerNullifiedUntilTick = Math.Max(victim.PowerNullifiedUntilTick, CurrentTick + effNullTicks);
                    victim.ShieldHp = 0;
                    victim.SpatialBarrierUntilTick = 0;
                }
                break;
            }

            case InterceptorModeKind.DisarmEquipmentSlot when ic.DisarmedSlot.HasValue:
            {
                var slot = ic.DisarmedSlot.Value;
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ctx == CombatContextKind.Pvp ? Math.Min(ic.DurationMs, 3500) : ic.DurationMs;
                    victim.DisarmedSlotsUntilTick[slot] = CurrentTick + SimClock.MsToTicks(effMs);
                    ApplyTemporaryDisarmPenalty(victim, content);
                }
                break;
            }

            case InterceptorModeKind.PreventDeathAndRevive:
            {
                actor.PreventDeathArmed = true;
                actor.PreventDeathRequiredMeterId = ic.RequiredMeterId;
                actor.PreventDeathMeterCost = Math.Max(0, ic.ResourceOrMeterCostPerTrigger);
                actor.PreventDeathCooldownTicks = SimClock.MsToTicks(Math.Max(2000, ic.InternalCooldownMs));
                break;
            }

            default:
                ExecuteAdvancedInterceptorPiece(actor, casterBody, skill, primaryTarget, ic, hitTargets, content, outbox);
                break;
        }
    }

    private bool TryPreProcessIncomingDamageComposable(
        LiveActorState attacker,
        ref LiveActorState target,
        ref int rawDamage,
        DamageElement element,
        DamageLayerKind attackLayer,
        bool isDomainSureHit,
        bool isReflectableProjectile,
        IReadOnlyList<string>? perceptionCuttableTags,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox,
        out bool bypassArmorAndShield)
    {
        bypassArmorAndShield = false;
        if (target.IsIsolatedInPocketOrCapsule)
            return false;

        // S01 Parada de Tempo: golpes e projéteis contra alvos congelados acumulam na borda e detonam juntos no tick exato em que o tempo volta!
        if (IsActorFrozenByTimeStop(target))
        {
            var tCoord = _grid.GetEntity(target.EntityId)?.Position ?? default;
            var activeBubble = _timeStopBubbles.FirstOrDefault(b =>
                CurrentTick < b.ExpiresAtTick && b.FreezeProjectilesAndQueue &&
                b.Center.IsSameFloor(tCoord) && b.Center.ChebyshevDistance2D(tCoord) <= b.RadiusSqm);

            if (activeBubble is not null)
            {
                _queuedTimeStopImpulses.Add(new QueuedTimeStopImpulse(
                    attacker.EntityId,
                    target.EntityId,
                    rawDamage,
                    element,
                    attackLayer,
                    activeBubble.ExpiresAtTick));
                return false;
            }
        }

        // S03 Bússola da Intenção Assassina: defesa e contra-ataque escalam com a agressividade (Offensive stance / Attack) do agressor!
        if (target.CompassScalesWithHostileIntent && CurrentTick < target.DetectionSenseUntilTick && attacker.EntityId != target.EntityId)
        {
            var intentScore = attacker.Stance == FightStance.Offensive ? 0.55 : (attacker.Stance == FightStance.Balanced ? 0.25 : 0.05);
            rawDamage = Math.Max(1, (int)Math.Round(rawDamage * (1.0 - intentScore)));
            if (_currentTriggerRecursionDepth < content.SafetyLimits.MaxTriggerRecursionDepth && attacker.Stance == FightStance.Offensive)
            {
                _currentTriggerRecursionDepth++;
                try
                {
                    var counter = Math.Max(6, (int)Math.Round(target.BaseAttackPower * (1.0 + intentScore)));
                    ApplyDamage(target, attacker, counter, DamageElement.Physical, outbox, allowParry: false);
                }
                finally
                {
                    _currentTriggerRecursionDepth--;
                }
            }
        }

        var attackerId = attacker.EntityId;
        var targetId = target.EntityId;

        // 0. Se existe Ledger Mútuo de Juros/Contador (Knuckle APR), converte o dano mútuo em saldo do contador sem ferir HP real!
        var ledgerIdx = _accrualLedgers.FindIndex(l =>
            l.MutualNonLethalActive &&
            CurrentTick < l.ExpiresAtTick &&
            ((l.CreditorEntityId == attackerId && l.DebtorEntityId == targetId) ||
             (l.CreditorEntityId == targetId && l.DebtorEntityId == attackerId)));

        if (ledgerIdx >= 0)
        {
            var led = _accrualLedgers[ledgerIdx];
            var delta = attacker.EntityId == led.CreditorEntityId ? rawDamage : -rawDamage;
            var nextBal = Math.Max(0, led.Balance + delta);
            _accrualLedgers[ledgerIdx] = led with { Balance = nextBal };
            CheckAccrualBankruptcy(_accrualLedgers[ledgerIdx], content, outbox);
            return false;
        }

        FireReactiveTrigger(target, SkillTriggerKind.BeforeIncomingHit, attacker, content, outbox);

        // 1. Consulta Matriz de Prioridades de Resolução em Dados
        var targetBody = _grid.GetEntity(target.EntityId);
        var hasSpatialBarrier = CurrentTick < target.SpatialBarrierUntilTick && target.PrimaryResource >= target.SpatialBarrierCostPerHit;
        var hasIntangibility = CurrentTick < target.ElementalIntangibilityUntilTick;
        var isPermeating = targetBody?.AllowSolidPermeation ?? false;
        var matchesWeakness = GetFixedWeaknessMultiplier(target, element) > 1.05;
        var targetDefMaterial = GetEffectiveDefenseMaterialTag(target, content);
        var hasCausalZero = CheckHasCausalZeroReady(target);

        var conflict = ResolutionPriorityEngine.ResolveHitConflict(
            content.ResolutionPriorities,
            attackerHasDomainSureHit: isDomainSureHit,
            attackerHasDefenseOrSoulPenetration: attackLayer is DamageLayerKind.AstralSoul or DamageLayerKind.Conceptual,
            attackerPerceptionCuttableTags: perceptionCuttableTags,
            targetDefenseMaterialTag: targetDefMaterial,
            defenderHasCausalZeroReady: hasCausalZero,
            defenderHasSpatialBarrier: hasSpatialBarrier,
            defenderHasElementalIntangibility: hasIntangibility,
            defenderIsPermeatingSolid: isPermeating,
            attackMatchesDefenderFixedWeakness: matchesWeakness,
            attackLayer: attackLayer);

        switch (conflict)
        {
            case ConflictResolutionOutcome.CancelledAndRewoundByCausalZero:
                ConsumeCausalZeroAndRewindAttacker(target, attacker, outbox);
                return false;

            case ConflictResolutionOutcome.BlockedBySpatialBarrier:
                target.PrimaryResource = Math.Max(0, target.PrimaryResource - target.SpatialBarrierCostPerHit);
                return false;

            case ConflictResolutionOutcome.IgnoredByIntangibilityOrPermeation:
                return false;

            case ConflictResolutionOutcome.BarrierOrIntangibilityBypassed:
                bypassArmorAndShield = true;
                break;
        }

        // 2. Reflexo de Projétil (com guarda de recursão determinística!)
        if (isReflectableProjectile && !isDomainSureHit && CurrentTick < target.ReflectProjectileUntilTick &&
            _currentTriggerRecursionDepth < content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            _currentTriggerRecursionDepth++;
            try
            {
                var tPos = targetBody?.Position ?? default;
                var aPos = _grid.GetEntity(attacker.EntityId)?.Position ?? default;
                var reflectVis = new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#E040FB", "#4A148C", "#FFFFFF", 65011, 5, 1.0f);
                BroadcastToAoiPlayers(tPos, new ProjectileSpawnPacket(tPos, aPos, 3, reflectVis), outbox);
                ApplyDamage(target, attacker, rawDamage, element, outbox, allowParry: false, attackLayer: attackLayer, isReflectableProjectile: false);
            }
            finally
            {
                _currentTriggerRecursionDepth--;
            }
            return false;
        }

        // 3. Defesa Automática Reativa com Custo de Recurso
        if (!bypassArmorAndShield && !isDomainSureHit && CurrentTick < target.AutoGuardUntilTick &&
            target.PrimaryResource >= target.AutoGuardCostPerTrigger)
        {
            target.PrimaryResource -= target.AutoGuardCostPerTrigger;
            rawDamage = Math.Max(1, (int)Math.Round(rawDamage * 0.25));
        }

        // 4. Redirecionamento de Dano / Vida Compartilhada (Onda 1 + Onda 3 hook)
        if (CurrentTick < target.RedirectDamageUntilTick &&
            target.RedirectDamageTargetEntityId != 0 &&
            target.RedirectDamageTargetEntityId != target.EntityId &&
            _actors.TryGetValue(target.RedirectDamageTargetEntityId, out var redirVictim) &&
            redirVictim.Hp > 0 &&
            _currentTriggerRecursionDepth < content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            var transferred = (int)Math.Round(rawDamage * target.RedirectDamageRatio);
            rawDamage = Math.Max(0, rawDamage - transferred);
            if (transferred > 0)
            {
                _currentTriggerRecursionDepth++;
                try
                {
                    ApplyDamage(attacker, redirVictim, transferred, element, outbox, allowParry: false, attackLayer: attackLayer);
                }
                finally
                {
                    _currentTriggerRecursionDepth--;
                }
            }
            if (rawDamage <= 0)
                return false;
        }

        ApplyAdvancedIncomingInterceptors(attacker, target, ref rawDamage, element, attackLayer, content, outbox);
        return rawDamage > 0;
    }

    private bool TryPreventDeathOrConditionalMortality(
        LiveActorState attacker,
        LiveActorState victim,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Hook para Condição Dupla de Morte / Reescrita Fatal Aliada (Ondas 2..4)
        if (TryPreventDeathAdvancedHooks(attacker, victim, element, attackLayer, content, outbox))
            return true;

        // Dispara gatilhos reativos OnFatalDamage equipados pelo ator
        FireReactiveTrigger(victim, SkillTriggerKind.OnFatalDamage, attacker, content, outbox);
        if (victim.Hp > 0)
            return true;

        if (!victim.PreventDeathArmed || CurrentTick < victim.PreventDeathCooldownUntilTick)
            return false;

        if (!string.IsNullOrWhiteSpace(victim.PreventDeathRequiredMeterId))
        {
            if (!victim.CustomMeters.TryGetValue(victim.PreventDeathRequiredMeterId, out var m) || m.Current < victim.PreventDeathMeterCost)
                return false;
            victim.CustomMeters[victim.PreventDeathRequiredMeterId] = m with { Current = m.Current - victim.PreventDeathMeterCost };
            SyncActorMeters(victim, outbox);
        }
        else if (victim.PreventDeathMeterCost > 0)
        {
            if (victim.PrimaryResource < victim.PreventDeathMeterCost)
                return false;
            victim.PrimaryResource -= victim.PreventDeathMeterCost;
        }

        victim.PreventDeathCooldownUntilTick = CurrentTick + (ulong)Math.Max(40, victim.PreventDeathCooldownTicks);
        victim.Hp = Math.Max(1, (int)Math.Round(victim.MaxHp * 0.35));
        var pos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
        BroadcastToAoiPlayers(pos, new CombatHitEventPacket(victim.EntityId, victim.EntityId, pos, victim.Hp, true, true, (byte)DamageElement.Radiant, victim.Hp, victim.MaxHp), outbox);
        return true;
    }

    private void FireReactiveTrigger(
        LiveActorState actor,
        SkillTriggerKind trigger,
        LiveActorState? counterpart,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox,
        int triggerDamageAmount = 0,
        TileCoord? originOverride = null)
    {
        if (actor.EquippedReactiveSkillIds.Count == 0 ||
            _currentTriggerRecursionDepth >= content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            return;
        }

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        _currentTriggerRecursionDepth++;
        try
        {
            foreach (var skillId in actor.EquippedReactiveSkillIds.ToList())
            {
                // Manifestação da Guardiã (Rika) é tratada diretamente por TryTriggerReactiveRikaDefense no ApplyDamage (0 mana, -20% dano)
                if (string.Equals(skillId, "espelho_manifestacao_guardia", StringComparison.Ordinal))
                    continue;
                if (!content.Skills.TryGetValue(skillId, out var sk) || sk.ComposablePieces is null)
                    continue;
                if (SkillKillSwitch.IsSkillDisabled(sk.Id))
                    continue;
                if (actor.SkillCooldownUntilTick.TryGetValue(sk.Id, out var cd) && CurrentTick < cd)
                    continue;

                var matchingGate = sk.ComposablePieces.FirstOrDefault(p =>
                    p.Kind == ComposablePieceKind.P01_TriggerAndGate &&
                    p.TriggerGate?.Trigger == trigger);

                if (matchingGate?.TriggerGate is null)
                    continue;

                if (_currentTriggerRecursionDepth > matchingGate.TriggerGate.MaxRecursionDepth)
                    continue;

                if (actor.PrimaryResource < sk.ResourceCost)
                    continue;

                var isOffensive = IsSkillConsideredOffensive(sk);
                if (isOffensive && _grid.IsProtectionZone(body.Position))
                    continue;

                var originTile = originOverride ?? (trigger == SkillTriggerKind.OnKill && counterpart is not null
                    ? (_grid.GetEntity(counterpart.EntityId)?.Position ?? counterpart.HomeSpawn)
                    : body.Position);

                var targets = new List<LiveActorState>();
                var tiles = new List<TileCoord>();

                if (sk.Targeting == SpatialTargetingMode.Self)
                {
                    tiles.Add(body.Position);
                    targets.Add(actor);
                }
                else if (sk.Targeting is SpatialTargetingMode.CenteredMask or SpatialTargetingMode.CrosshairTileMask or SpatialTargetingMode.DirectionalMask)
                {
                    if (sk.TileMaskId is not null && content.TileMasks.TryGetValue(sk.TileMaskId, out var mask))
                    {
                        tiles.AddRange(TileMaskGeometry.ProjectMask(mask, originTile, body.Facing, _grid, sk.RequiresLineOfSight));
                        ExpandAoETilesByAreaBonus(actor, body.Position, tiles, sk.RequiresLineOfSight);
                    }
                    else
                    {
                        var r = ScaleAreaRadius(actor, Math.Clamp(sk.RangeSqm, 1, 4), maxRadius: 8);
                        tiles.AddRange(ActiveSpatialDomain.GetCircularAreaTiles(originTile, r));
                    }

                    CollectTargetsInTiles(actor, tiles, isOffensive, targets);
                    targets.RemoveAll(t => t.Hp <= 0 || (trigger == SkillTriggerKind.OnKill && counterpart is not null && t.EntityId == counterpart.EntityId));

                    // Em gatilhos AoE ofensivos (OnKill / OnStepMoved / OnParrySuccess), não desperdiça recarga se não houver nenhum inimigo na área
                    if (isOffensive && targets.Count == 0)
                        continue;
                }
                else
                {
                    if (counterpart is null || counterpart.Hp <= 0 || counterpart.EntityId == actor.EntityId)
                        continue;
                    var cb = _grid.GetEntity(counterpart.EntityId);
                    if (cb is null || !body.Position.IsSameFloor(cb.Position))
                        continue;
                    targets.Add(counterpart);
                    tiles.Add(cb.Position);
                }

                actor.PrimaryResource -= sk.ResourceCost;
                var boundUpgrades = CountAllocatedUpgradesForSkill(actor, sk.Id);
                var effCdMs = Math.Max(250, sk.CooldownMs - (boundUpgrades * 80));
                actor.SkillCooldownUntilTick[sk.Id] = CurrentTick + SimClock.MsToTicks(effCdMs);

                if (tiles.Count == 0)
                    tiles.Add(originTile);
                BroadcastToAoiPlayers(originTile, new TileEffectVfxPacket(sk.Id, sk.Visual, 8, tiles), outbox);

                // Devolução proporcional de dano sofrido (skills passivas de reflexão/espinhos em OnDamageTaken)
                var hasReflectOp = trigger == SkillTriggerKind.OnDamageTaken &&
                    triggerDamageAmount > 0 &&
                    sk.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectDamage &&
                        string.Equals(e.StatusOrMarkTag, "passive_reflect_damage", StringComparison.OrdinalIgnoreCase));

                if (hasReflectOp)
                {
                    foreach (var op in sk.Effects)
                    {
                        if (op.Op == RealtimeEffectOpKind.DirectDamage &&
                            string.Equals(op.StatusOrMarkTag, "passive_reflect_damage", StringComparison.OrdinalIgnoreCase))
                        {
                            var reflectRatio = Math.Clamp((op.PotencyMultiplier * 0.28) + (boundUpgrades * 0.04), 0.12, 0.70);
                            var minScaled = Math.Max(2, (int)Math.Round(actor.BaseAttackPower * 0.20));
                            var reflectDmg = Math.Max(minScaled, (int)Math.Round(triggerDamageAmount * reflectRatio));
                            foreach (var victim in targets)
                            {
                                if (victim.EntityId == actor.EntityId || victim.Hp <= 0)
                                    continue;
                                ApplyDamage(actor, victim, reflectDmg, op.Element, outbox, allowParry: false);
                            }
                        }
                        else
                        {
                            var singleOpSkill = sk with { Effects = [op] };
                            ExecuteSkillOperations(actor, body, singleOpSkill, content, tiles, targets, outbox);
                        }
                    }
                }
                else
                {
                    ExecuteSkillOperations(actor, body, sk, content, tiles, targets, outbox);
                }

                var syntheticCast = new UseSkillIntentPacket(sk.Id, body.Facing, counterpart?.EntityId ?? 0, tiles[^1]);
                ExecuteComposablePiecesForCast(actor, body, sk, syntheticCast, counterpart, tiles, targets, content, outbox);
            }
        }
        finally
        {
            _currentTriggerRecursionDepth--;
        }
    }

    private void NotifyTargetActionPerformed(
        LiveActorState performer,
        WatchedTargetActionKind action,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (performer.ArmedActionSeals.Count == 0 ||
            _currentTriggerRecursionDepth >= content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            return;
        }

        _currentTriggerRecursionDepth++;
        try
        {
            for (var i = performer.ArmedActionSeals.Count - 1; i >= 0; i--)
            {
                var seal = performer.ArmedActionSeals[i];
                if (CurrentTick >= seal.ExpiresAtTick)
                {
                    performer.ArmedActionSeals.RemoveAt(i);
                    continue;
                }
                if (!seal.WatchedActions.Contains(action))
                    continue;

                performer.ArmedActionSeals.RemoveAt(i);
                var caster = _actors.GetValueOrDefault(seal.CasterEntityId) ?? performer;
                var raw = Math.Max(15, (int)Math.Round(caster.BaseAttackPower * seal.DetonationPotencyMultiplier));
                performer.MovementLockedUntilTick = Math.Max(performer.MovementLockedUntilTick, CurrentTick + 30);
                ApplyDamage(caster, performer, raw, seal.Element, outbox, allowParry: false, attackLayer: DamageLayerKind.AstralSoul);
                if (performer.Hp <= 0)
                    break;
            }
        }
        finally
        {
            _currentTriggerRecursionDepth--;
        }
    }

    private void StepComposableRuntimeSystems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Expiração de Permeação Sólida e Ejeção Elástica Determinística (Mirio)
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            if (actor.DynamicReachBonusSqm > 0 && CurrentTick >= actor.DynamicGeometryUntilTick)
                actor.DynamicReachBonusSqm = 0;

            // Cura guardada: armazena passivamente reserva a cada 1s se habilitado
            if (actor.BankedHealPassiveStoreEnabled && ((actor.EntityId + CurrentTick) % SimClock.TickRateHz == 0) && actor.Hp == actor.MaxHp)
                actor.BankedHealPool = Math.Min(actor.BankedHealCap, actor.BankedHealPool + 6);

            // Reequipa bônus de slots desarmados quando o desarme expira
            if (actor.DisarmedSlotsUntilTick.Count > 0)
            {
                var expiredSlots = actor.DisarmedSlotsUntilTick.Where(kv => CurrentTick >= kv.Value).Select(kv => kv.Key).ToList();
                if (expiredSlots.Count > 0)
                {
                    foreach (var s in expiredSlots)
                        actor.DisarmedSlotsUntilTick.Remove(s);
                    ApplyTemporaryDisarmPenalty(actor, content);
                }
            }

            if (actor.ActiveTraversalFlags != TraversalModeFlags.None && CurrentTick >= actor.ActiveTraversalUntilTick)
            {
                var hadPermeation = (actor.ActiveTraversalFlags & TraversalModeFlags.SolidPermeation) != 0;
                actor.ActiveTraversalFlags = TraversalModeFlags.None;
                if (_grid.GetEntity(actor.EntityId) is { } body)
                {
                    body.AllowWaterWalk = false;
                    body.IgnoreTerrainStepPenalty = false;
                    if (hadPermeation)
                    {
                        var found = _grid.FindNearestFreeEjectionTile(
                            actor.EntityId,
                            body.Facing,
                            actor.PendingPermeationEjectImpulseSqm,
                            out var ejectDest,
                            out var wasEmbedded);

                        var oldPos = body.Position;
                        _grid.SetPermeationMode(actor.EntityId, enabled: false);
                        if (found && ejectDest != oldPos && _grid.TryTeleportEntity(actor.EntityId, ejectDest))
                        {
                            _aoi.Upsert(actor.EntityId, ejectDest);
                            BroadcastToAoiPlayers(ejectDest, new EntityStepPacket(actor.EntityId, oldPos, ejectDest, body.Facing, 1), outbox);
                            if (wasEmbedded)
                                actor.NextStrikeEjectionBonusMultiplier = 1.65;
                        }
                    }
                }
            }
        }

        // 2. Detonação de Marcas Espaciais Agendadas (TimedDelay) e Limpeza
        for (var i = _spatialMarks.Count - 1; i >= 0; i--)
        {
            var mk = _spatialMarks[i];
            if (CurrentTick < mk.DetonateOrExpireAtTick)
                continue;

            _spatialMarks.RemoveAt(i);
            if (mk.DetonationKind == MarkDetonationKind.TimedDelay && _actors.TryGetValue(mk.OwnerEntityId, out var owner) && owner.Hp > 0)
                DetonateSpatialMark(owner, mk, outbox);
        }

        // 3. Juros Compostos e Falência (Knuckle APR)
        for (var i = _accrualLedgers.Count - 1; i >= 0; i--)
        {
            var led = _accrualLedgers[i];
            if (CurrentTick >= led.ExpiresAtTick || !_actors.TryGetValue(led.CreditorEntityId, out var cred) ||
                !_actors.TryGetValue(led.DebtorEntityId, out var debt) || cred.Hp <= 0 || debt.Hp <= 0)
            {
                _accrualLedgers.RemoveAt(i);
                continue;
            }

            if (CurrentTick < led.NextInterestTick)
                continue;

            var cPos = _grid.GetEntity(cred.EntityId)?.Position ?? default;
            var dPos = _grid.GetEntity(debt.EntityId)?.Position ?? default;
            var inRange = cPos.IsSameFloor(dPos) && cPos.ChebyshevDistance2D(dPos) <= 12;
            var nextBalance = inRange ? Math.Round(led.Balance * (1.0 + led.InterestRate), 2) : led.Balance;

            var updated = led with { Balance = nextBalance, NextInterestTick = CurrentTick + Math.Max((ushort)10, led.IntervalTicks) };
            _accrualLedgers[i] = updated;
            if (CheckAccrualBankruptcy(updated, content, outbox))
                _accrualLedgers.RemoveAt(i);
        }

        // 4. Pulsos de Zonas de Gravidade Direcional (Uraraka / Lance / Maru)
        for (var i = _gravityZones.Count - 1; i >= 0; i--)
        {
            var gz = _gravityZones[i];
            if (CurrentTick >= gz.ExpiresAtTick)
            {
                _gravityZones.RemoveAt(i);
                continue;
            }
            if (CurrentTick < gz.NextPulseTick)
                continue;

            _gravityZones[i] = gz with { NextPulseTick = CurrentTick + gz.PulseIntervalTicks };
            var owner = _actors.GetValueOrDefault(gz.OwnerEntityId);

            foreach (var aid in _aoi.QueryViewport(gz.Center, gz.RadiusSqm, gz.RadiusSqm))
            {
                if (aid == gz.OwnerEntityId || !_actors.TryGetValue(aid, out var victim) || victim.Hp <= 0)
                    continue;
                if (owner is not null && !CanActorOffensivelyTarget(owner, victim))
                    continue;
                var vb = _grid.GetEntity(aid);
                if (vb is null || _grid.IsProtectionZone(vb.Position) || vb.Position.ChebyshevDistance2D(gz.Center) > gz.RadiusSqm)
                    continue;

                victim.ActiveSpeedEffectMultiplier = Math.Min(victim.ActiveSpeedEffectMultiplier, 1.0 / gz.StepCostMultiplier);
                victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + gz.PulseIntervalTicks);

                var pullVec = gz.CrushToFloor
                    ? (Math.Sign(gz.Center.X - vb.Position.X), Math.Sign(gz.Center.Y - vb.Position.Y))
                    : (gz.DownDirection ?? GridDirection.South).ToDelta();

                if (pullVec != (0, 0))
                {
                    var slammed = DisplaceWithWallCollisionCheck(victim, pullVec, 2, outbox);
                    if (slammed && owner is not null)
                    {
                        var crushDmg = Math.Max(6, (int)Math.Round(owner.BaseAttackPower * gz.WallSlamBonusMultiplier * 0.65));
                        if (gz.WallSlamStunTicks > 0)
                            victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + gz.WallSlamStunTicks);
                        ApplyDamage(owner, victim, crushDmg, DamageElement.Astral, outbox, allowParry: false);
                    }
                }
            }
        }

        // 5. Campos Simétricos de Anulação expirados
        _symmetricNullifyFields.RemoveAll(f => CurrentTick >= f.ExpiresAtTick);

        StepAdvancedWaveSystems(content, outbox);
    }

    private bool CheckAccrualBankruptcy(CompoundAccrualLedger led, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (!_actors.TryGetValue(led.DebtorEntityId, out var debtor) || !_actors.TryGetValue(led.CreditorEntityId, out var creditor))
            return true;

        if (led.Balance <= Math.Max(20, debtor.MaxPrimaryResource))
            return false;

        // Falência decretada! Zera recurso atual e desliga skills por 30s PvE / cap PvP!
        debtor.PrimaryResource = 0;
        var ctx = DetermineCombatContext(creditor, debtor);
        var bankruptMs = ctx == CombatContextKind.Pvp ? content.ContextPolicies.PvpSkillStealBlockMaxMs : 30000;
        debtor.PowerNullifiedUntilTick = Math.Max(debtor.PowerNullifiedUntilTick, CurrentTick + SimClock.MsToTicks(bankruptMs));
        return true;
    }

    private void DetonateSpatialMark(LiveActorState owner, WorldSpatialMarkInstance mk, List<OutboundEnvelope> outbox)
    {
        var pos = mk.TargetEntityId != 0 && _grid.GetEntity(mk.TargetEntityId) is { } tb ? tb.Position : mk.TileOrDroppedPos;
        var vfx = new SkillVisualSpec(ProceduralVfxArchetype.FlameBurst, "#FF6D00", "#BF360C", "#FFF59D", 44109, 6, 1.1f);
        BroadcastToAoiPlayers(pos, new TileEffectVfxPacket($"detonate:{mk.MarkTag}", vfx, 8, [pos]), outbox);

        var raw = Math.Max(12, (int)Math.Round(owner.BaseAttackPower * mk.DetonationPotency));
        if (mk.TargetEntityId != 0 && _actors.TryGetValue(mk.TargetEntityId, out var directVictim) && directVictim.Hp > 0)
        {
            ApplyDamage(owner, directVictim, raw, mk.Element, outbox, allowParry: false);
            return;
        }

        foreach (var aid in _aoi.QueryViewport(pos, 1, 1))
        {
            if (aid == owner.EntityId || !_actors.TryGetValue(aid, out var v) || v.Hp <= 0 || !CanActorOffensivelyTarget(owner, v))
                continue;
            if (_grid.GetEntity(aid) is { } vb && !_grid.IsProtectionZone(vb.Position) && vb.Position.ChebyshevDistance2D(pos) <= 1)
                ApplyDamage(owner, v, raw, mk.Element, outbox, allowParry: false);
        }
    }

    private bool DisplaceWithWallCollisionCheck(LiveActorState entity, (int Dx, int Dy) dirVec, int steps, List<OutboundEnvelope> outbox)
    {
        if (dirVec == (0, 0) || _grid.GetEntity(entity.EntityId) is not { } body)
            return false;

        var start = body.Position;
        var cur = start;
        var slammedObstacle = false;

        for (var s = 0; s < Math.Clamp(steps, 1, 8); s++)
        {
            var next = new TileCoord(cur.X + dirVec.Dx, cur.Y + dirVec.Dy, cur.Z);
            if (_grid.IsProtectionZone(next) != _grid.IsProtectionZone(start))
                break;
            if (_grid.IsSolidWall(next) || (_grid.GetOccupyingEntityId(next) is { } occ && occ != entity.EntityId))
            {
                slammedObstacle = true;
                break;
            }
            if (!_grid.TryTeleportEntity(entity.EntityId, next))
            {
                slammedObstacle = true;
                break;
            }
            cur = next;
        }

        if (cur != start)
        {
            _aoi.Upsert(entity.EntityId, cur);
            BroadcastToAoiPlayers(cur, new EntityStepPacket(entity.EntityId, start, cur, body.Facing, 2), outbox);
        }

        return slammedObstacle;
    }

    private void ApplyTemporaryDisarmPenalty(LiveActorState actor, ImmutableWorldContent content)
    {
        RecalculateEquipmentBonuses(actor, content);
        foreach (var (slot, untilTick) in actor.DisarmedSlotsUntilTick)
        {
            if (CurrentTick >= untilTick)
                continue;
            var equipped = actor.CarriedItems.FirstOrDefault(i => i.EquippedSlot == slot);
            if (equipped is not null && content.Items.TryGetValue(equipped.TemplateId, out var tmpl))
            {
                actor.BaseAttackPower = Math.Max(1, actor.BaseAttackPower - tmpl.BonusAttack);
                actor.BaseDefense = Math.Max(0, actor.BaseDefense - tmpl.BonusDefense);
            }
        }
    }

    private string GetEffectiveDefenseMaterialTag(LiveActorState target, ImmutableWorldContent content)
    {
        if (CurrentTick < target.SpatialBarrierUntilTick)
            return "pure_barrier";

        var armorItem = target.CarriedItems.FirstOrDefault(i => i.EquippedSlot == EquipmentSlotKind.Armor);
        if (armorItem is not null && content.Items.TryGetValue(armorItem.TemplateId, out var tmpl))
            return tmpl.DefenseMaterialTag;

        if (target.IsMonster && target.MonsterTemplateId is not null && content.Monsters.TryGetValue(target.MonsterTemplateId, out var mTmpl))
            return mTmpl.DefenseMaterialTag;

        return target.InnateDefenseMaterialTag;
    }

    private bool TryConsumeWeakSpotMultiplier(LiveActorState target, out double mult)
    {
        if (CurrentTick < target.WeakSpotExposedUntilTick)
        {
            target.WeakSpotExposedUntilTick = 0;
            mult = target.WeakSpotCritMultiplier;
            return true;
        }
        mult = 1.0;
        return false;
    }

    private double GetFixedWeaknessMultiplier(LiveActorState target, DamageElement incomingElement)
    {
        if (target.FixedWeaknessTags.Count == 0)
            return 1.0;

        if (target.FixedWeaknessTags.Contains(incomingElement.ToString()))
            return 1.65;
        if (incomingElement == DamageElement.Radiant && target.FixedWeaknessTags.Contains("solar_radiant") && !IsWorldNighttime)
            return 2.00;
        if (_grid.GetEntity(target.EntityId) is { } b && _grid.GetTerrain(b.Position) == TerrainTileKind.Water && target.FixedWeaknessTags.Contains("water"))
            return 1.75;

        return 1.0;
    }

    private double GetActorCurseAggroMultiplier(LiveActorState actor) =>
        IsWorldNighttime ? actor.PersistentCurseNightAggroMult : actor.PersistentCurseDayAggroMult;

    private void SyncActorMeters(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(actor) || actor.CustomMeters.Count == 0)
            return;
        var list = actor.CustomMeters.Values
            .OrderBy(m => m.MeterId, StringComparer.Ordinal)
            .Select(m => new SecondaryMeterWireEntry(m.MeterId, m.Current, m.Min, m.Max))
            .ToList();
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SecondaryMetersDeltaPacket(actor.EntityId, list)));
    }

    private void AppendComposableStateToDigest(StringBuilder sb)
    {
        foreach (var mk in _spatialMarks.OrderBy(m => m.MarkId))
            sb.Append($"MK:{mk.MarkId}:{mk.MarkTag}:{mk.TileOrDroppedPos.X},{mk.TileOrDroppedPos.Y}:{mk.DetonateOrExpireAtTick}|");
        foreach (var led in _accrualLedgers.OrderBy(l => l.CreditorEntityId).ThenBy(l => l.DebtorEntityId))
            sb.Append($"LD:{led.CreditorEntityId}>{led.DebtorEntityId}:{led.Balance:F1}|");
        foreach (var gz in _gravityZones.OrderBy(g => g.ZoneId))
            sb.Append($"GZ:{gz.ZoneId}:{gz.Center.X},{gz.Center.Y}:{gz.ExpiresAtTick}|");
        AppendAdvancedWaveDigest(sb);
    }

    // Pontos de extensão limpos preenchidos pelas Ondas 2, 3 e 4 sem acoplamento circular
    partial void ExecuteAdvancedWavePieces(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        ComposableSkillPiece piece,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox);

    partial void ExecuteAdvancedInterceptorPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        InterceptorNullifierAdaptSpec ic,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox);

    partial void ApplyAdvancedIncomingInterceptors(
        LiveActorState attacker,
        LiveActorState target,
        ref int rawDamage,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox);

    partial void StepAdvancedWaveSystems(ImmutableWorldContent content, List<OutboundEnvelope> outbox);
    partial void AppendAdvancedWaveDigest(StringBuilder sb);

    private bool CheckExtendedSurfaceEnvironment(TileCoord pos, EnvironmentStateRequirement req) =>
        EvaluateSurfaceEnvironmentHook(pos, req);

    private bool CheckHasCausalZeroReady(LiveActorState defender) =>
        EvaluateCausalZeroReadyHook(defender);

    private void ConsumeCausalZeroAndRewindAttacker(LiveActorState defender, LiveActorState attacker, List<OutboundEnvelope> outbox) =>
        ExecuteCausalZeroHook(defender, attacker, outbox);

    private bool TryPreventDeathAdvancedHooks(
        LiveActorState attacker,
        LiveActorState victim,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox) =>
        EvaluateAdvancedDeathPreventionHook(attacker, victim, element, attackLayer, content, outbox);

    // Stubs virtuais determinísticos sobrescritos pelas ondas seguintes (Ondas 2..4)
    private bool EvaluateSurfaceEnvironmentHook(TileCoord pos, EnvironmentStateRequirement req) =>
        CheckActiveReactiveSurfaceEnvironment(pos, req);

    private bool EvaluateCausalZeroReadyHook(LiveActorState defender) =>
        HasActiveCausalZeroInterceptor(defender);

    private void ExecuteCausalZeroHook(LiveActorState defender, LiveActorState attacker, List<OutboundEnvelope> outbox) =>
        TriggerCausalZeroRewind(defender, attacker, outbox);

    private bool EvaluateAdvancedDeathPreventionHook(
        LiveActorState attacker,
        LiveActorState victim,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox) =>
        TryResolveDualMortalityOrFateRewrite(attacker, victim, element, attackLayer, content, outbox);

    private Func<TileCoord, EnvironmentStateRequirement, bool>? SurfaceEnvChecker { get; set; }
    private Func<LiveActorState, bool>? CausalZeroChecker { get; set; }
    private Action<LiveActorState, LiveActorState, List<OutboundEnvelope>>? CausalZeroExecutor { get; set; }
    private Func<LiveActorState, LiveActorState, DamageElement, DamageLayerKind, ImmutableWorldContent, List<OutboundEnvelope>, bool>? AdvancedDeathHook { get; set; }

    private bool CheckActiveReactiveSurfaceEnvironment(TileCoord pos, EnvironmentStateRequirement req) =>
        SurfaceEnvChecker?.Invoke(pos, req) ?? false;

    private bool HasActiveCausalZeroInterceptor(LiveActorState defender) =>
        CausalZeroChecker?.Invoke(defender) ?? false;

    private void TriggerCausalZeroRewind(LiveActorState defender, LiveActorState attacker, List<OutboundEnvelope> outbox) =>
        CausalZeroExecutor?.Invoke(defender, attacker, outbox);

    private bool TryResolveDualMortalityOrFateRewrite(
        LiveActorState attacker,
        LiveActorState victim,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox) =>
        AdvancedDeathHook?.Invoke(attacker, victim, element, attackLayer, content, outbox) ?? false;
}
