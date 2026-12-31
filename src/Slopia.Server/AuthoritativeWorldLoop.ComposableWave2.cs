using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record LoadoutOverrideFrame(
    string FrameId,
    OverrideTargetScope Scope,
    ulong PartnerEntityId,
    ushort PreviousOutfitId,
    byte PreviousFootprintW,
    byte PreviousFootprintH,
    int AttackDelta,
    int DefenseDelta,
    double SpeedMult,
    int UpkeepPerSec,
    IReadOnlyList<string> PreviousOverrideSkills,
    bool PreviousRestrictFlag,
    ulong ExpiresAtTick,
    string? PreviousOverrideSourceSkillId = null);

public sealed record ActiveAreaLawZoneInstance(
    ulong ZoneId,
    ulong OwnerEntityId,
    TileCoord Center,
    int RadiusSqm,
    bool AppliesToCaster,
    string LawTag,
    DamageElement? DeclaredElement,
    ulong ExpiresAtTick);

public sealed record FormChainProgressState(
    string ChainId,
    byte StepIndex,
    ulong WindowExpiresAtTick,
    double AccumulatedPotencyBonus,
    double AccumulatedSpeedBonus);

public sealed partial class LiveActorState
{
    // P07 Pilha reversível de formas, roleta, tamanho, disfarce, transformação de alvo e troca de corpo
    public List<LoadoutOverrideFrame> LoadoutOverrideStack { get; } = [];
    public List<string> BaseUnlockedSkillBar { get; } = [];
    public bool LimiterReleasedActive { get; set; }
    public ulong ControlDiminishingImmunityUntilTick { get; set; }

    // P10 Sorteios, modificadores, checklist de condições sobre alvo e Jackpot
    public string? LastRolledOutcomeId { get; set; }
    public string? PreviewedNextOutcomeId { get; set; }
    public ulong JackpotImmortalUntilTick { get; set; }
    public bool FateRewriteProtectionArmed { get; set; }
    public int FateRewriteManaCost { get; set; } = 30;
    public Dictionary<ulong, HashSet<string>> FulfilledTargetConditionsByCaster { get; } = [];

    // P11 Override de controle, inversão direcional, Berserk, Modo Automático e Cadeia de Formas
    public ulong InvertControlsUntilTick { get; set; }
    public ulong PuppeteerControllerEntityId { get; set; }
    public ulong PuppeteerUntilTick { get; set; }
    public ulong BerserkLossOfControlUntilTick { get; set; }
    public ulong AutonomousTacticalAiUntilTick { get; set; }
    public bool AutonomousAutoDodgeTelegraphs { get; set; }
    public FormChainProgressState? ActiveFormChain { get; set; }

    // P12 Progressão com teto rígido, evolução condicional/nomeação e ignição dupla
    public Dictionary<string, int> ProgressionCounters { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> CappedProgressionBonuses { get; } = new(StringComparer.Ordinal);
    public HashSet<string> UnlockedEvolvedIds { get; } = new(StringComparer.Ordinal);
    public int ActiveLivingWeaponIgnitions { get; set; }
    public int ReservedMaxResourceFromNaming { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveAreaLawZoneInstance> _areaLawZones = [];
    public IReadOnlyList<ActiveAreaLawZoneInstance> AreaLawZones => _areaLawZones;

    public static GridDirection InvertDirection(GridDirection dir) => dir switch
    {
        GridDirection.North => GridDirection.South,
        GridDirection.South => GridDirection.North,
        GridDirection.East => GridDirection.West,
        GridDirection.West => GridDirection.East,
        GridDirection.NorthEast => GridDirection.SouthWest,
        GridDirection.SouthWest => GridDirection.NorthEast,
        GridDirection.NorthWest => GridDirection.SouthEast,
        GridDirection.SouthEast => GridDirection.NorthWest,
        _ => dir
    };

    public GridDirection ResolveEffectiveInputDirection(LiveActorState actor, GridDirection rawDir) =>
        CurrentTick < actor.InvertControlsUntilTick ? InvertDirection(rawDir) : rawDir;

    public void RecordTargetConditionStep(ulong casterEntityId, LiveActorState target, string stepTag)
    {
        if (!target.FulfilledTargetConditionsByCaster.TryGetValue(casterEntityId, out var set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            target.FulfilledTargetConditionsByCaster[casterEntityId] = set;
        }
        set.Add(stepTag);
    }

    private void ExecuteWave2Piece(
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
        switch (piece.Kind)
        {
            case ComposablePieceKind.P07_LoadoutFormAndBodyOverride when piece.LoadoutOverride is { } lo:
                ExecuteLoadoutFormAndBodyOverride(actor, casterBody, skill.Id, primaryTarget, lo, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.P10_ServerRollContractAndRuleDomain when piece.RollContractRule is { } rc:
                ExecuteServerRollContractAndRuleDomain(actor, casterBody, skill, primaryTarget, rc, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.P11_ControllerOverrideAndFormChain when piece.ControllerChain is { } cc:
                ExecuteControllerAndFormChain(actor, casterBody, skill, primaryTarget, cc, hitTargets, content, outbox);
                break;

            case ComposablePieceKind.P12_ProgressionEvolutionAndCap when piece.Progression is { } pr:
                ExecuteProgressionAndConditionalEvolution(actor, primaryTarget, pr, content, outbox);
                break;
        }
    }

    private void ExecuteLoadoutFormAndBodyOverride(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        string sourceSkillId,
        LiveActorState? primaryTarget,
        LoadoutFormOverrideSpec lo,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (lo.TargetScope == OverrideTargetScope.MutualBodyAndBarSwap)
        {
            var partner = primaryTarget ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId);
            if (partner is null || partner.Hp <= 0 || partner.IsBoss)
                return;
            if (CurrentTick < partner.ControlDiminishingImmunityUntilTick)
                return;

            var ctx = DetermineCombatContext(actor, partner);
            var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
                lo.DurationMs,
                ctx,
                ComposablePieceKind.P07_LoadoutFormAndBodyOverride,
                content.ContextPolicies);
            var durTicks = SimClock.MsToTicks(Math.Max(500, effMs));

            // Troca posição no grid + aparência + barras temporárias!
            var pBody = _grid.GetEntity(partner.EntityId);
            if (pBody is not null && pBody.Position.IsSameFloor(casterBody.Position) &&
                !_grid.IsProtectionZone(casterBody.Position) && !_grid.IsProtectionZone(pBody.Position))
            {
                var posA = casterBody.Position;
                var posB = pBody.Position;
                if (_grid.TryAtomicSwapEntities(actor.EntityId, partner.EntityId))
                {
                    _aoi.Upsert(actor.EntityId, posB);
                    _aoi.Upsert(partner.EntityId, posA);
                    BroadcastToAoiPlayers(posB, new EntityStepPacket(actor.EntityId, posA, posB, casterBody.Facing, 1), outbox);
                    BroadcastToAoiPlayers(posA, new EntityStepPacket(partner.EntityId, posB, posA, pBody.Facing, 1), outbox);
                }
            }

            var barA = actor.ActiveOverrideSkillIds.Count > 0 ? actor.ActiveOverrideSkillIds.ToList() : actor.BaseUnlockedSkillBar.ToList();
            var barB = partner.ActiveOverrideSkillIds.Count > 0 ? partner.ActiveOverrideSkillIds.ToList() : partner.BaseUnlockedSkillBar.ToList();
            var outfitA = actor.OutfitId;
            var outfitB = partner.OutfitId;

            PushLoadoutOverrideFrame(actor, lo.FormOrLoadoutId, OverrideTargetScope.MutualBodyAndBarSwap, partner.EntityId, outfitB, 0, 1.0, 1.0, 1.0, 0, barB, 0, durTicks, outbox, sourceSkillId: sourceSkillId);
            PushLoadoutOverrideFrame(partner, lo.FormOrLoadoutId, OverrideTargetScope.MutualBodyAndBarSwap, actor.EntityId, outfitA, 0, 1.0, 1.0, 1.0, 0, barA, 0, durTicks, outbox, sourceSkillId: sourceSkillId);
            partner.ControlDiminishingImmunityUntilTick = CurrentTick + durTicks + SimClock.MsToTicks(content.ContextPolicies.PvpControlDiminishingImmunityMs);
            return;
        }

        if (lo.TargetScope == OverrideTargetScope.Target)
        {
            foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
            {
                if (victim.IsBoss)
                {
                    // Bosses nunca viram brinquedo/objeto: converte automaticamente em redução temporária de defesa!
                    victim.BaseDefense = Math.Max(1, (int)Math.Round(victim.BaseDefense * 0.80));
                    continue;
                }
                if (CurrentTick < victim.ControlDiminishingImmunityUntilTick)
                    continue;

                var ctx = DetermineCombatContext(actor, victim);
                var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
                    lo.DurationMs,
                    ctx,
                    ComposablePieceKind.P07_LoadoutFormAndBodyOverride,
                    content.ContextPolicies);
                var durTicks = SimClock.MsToTicks(Math.Max(500, effMs));

                PushLoadoutOverrideFrame(
                    victim,
                    lo.FormOrLoadoutId,
                    OverrideTargetScope.Target,
                    actor.EntityId,
                    lo.OutfitOverrideId ?? 21,
                    lo.SizeFootprintOverride,
                    lo.AttackMultiplier,
                    lo.DefenseMultiplier,
                    lo.SpeedMultiplier,
                    0,
                    lo.ReplacementSkillIds ?? [],
                    MinCastsLock: 0,
                    durTicks,
                    outbox,
                    forceLockBar: lo.ReplacementSkillIds is { Count: > 0 },
                    sourceSkillId: sourceSkillId);

                victim.ControlDiminishingImmunityUntilTick = CurrentTick + durTicks + SimClock.MsToTicks(content.ContextPolicies.PvpControlDiminishingImmunityMs);
            }
            return;
        }

        // Self Transformation / Release Limiter / Temporary Weapon Bar
        if (lo.SuspendBindingLimiter)
        {
            actor.LimiterReleasedActive = true;
            actor.ForbidSelfHealFromVow = false;
        }

        var selfDurTicks = SimClock.MsToTicks(Math.Max(1000, lo.DurationMs));
        PushLoadoutOverrideFrame(
            actor,
            lo.FormOrLoadoutId,
            OverrideTargetScope.Self,
            0,
            lo.OutfitOverrideId ?? actor.OutfitId,
            lo.SizeFootprintOverride,
            lo.AttackMultiplier,
            lo.DefenseMultiplier,
            lo.SpeedMultiplier,
            lo.UpkeepResourcePerSec,
            lo.ReplacementSkillIds ?? [],
            lo.MinCastsBeforeUnlock,
            selfDurTicks,
            outbox,
            sourceSkillId: sourceSkillId);
    }

    private void PushLoadoutOverrideFrame(
        LiveActorState target,
        string frameId,
        OverrideTargetScope scope,
        ulong partnerId,
        ushort nextOutfit,
        byte sizeOverride,
        double atkMult,
        double defMult,
        double spdMult,
        int upkeepPerSec,
        IReadOnlyList<string> replacementSkills,
        int MinCastsLock,
        ushort durationTicks,
        List<OutboundEnvelope> outbox,
        bool forceLockBar = false,
        string? sourceSkillId = null)
    {
        var prevOutfit = target.OutfitId;
        var prevW = target.FootprintW;
        var prevH = target.FootprintH;
        var prevBar = target.ActiveOverrideSkillIds.ToList();
        var prevSourceSkillId = target.ActiveOverrideSourceSkillId;
        var prevRestrict = target.RestrictCastToOverrideBar;

        var atkDelta = (int)Math.Round(target.BaseAttackPower * (atkMult - 1.0));
        var defDelta = (int)Math.Round(target.BaseDefense * (defMult - 1.0));

        target.BaseAttackPower = Math.Max(1, target.BaseAttackPower + atkDelta);
        target.BaseDefense = Math.Max(0, target.BaseDefense + defDelta);
        target.OutfitId = nextOutfit;

        if (sizeOverride is >= 1 and <= 3 && _grid.TryResizeEntityFootprint(target.EntityId, sizeOverride, sizeOverride))
        {
            target.FootprintW = sizeOverride;
            target.FootprintH = sizeOverride;
        }

        if (Math.Abs(spdMult - 1.0) > 0.01)
        {
            target.ActiveSpeedEffectMultiplier = Math.Clamp(spdMult, 0.35, 3.0);
            target.ActiveSpeedEffectUntilTick = Math.Max(target.ActiveSpeedEffectUntilTick, CurrentTick + durationTicks);
        }

        if (replacementSkills.Count > 0)
        {
            target.ActiveOverrideSkillIds.Clear();
            target.ActiveOverrideSkillIds.AddRange(replacementSkills);
            target.ActiveOverrideSourceSkillId = sourceSkillId;
            target.RestrictCastToOverrideBar = MinCastsLock > 0 || forceLockBar;
            target.OverrideRemainingRequiredCasts = Math.Max(0, MinCastsLock);

            if (IsHumanPlayer(target))
            {
                outbox.Add(new OutboundEnvelope(
                    target.EntityId,
                    new SkillBarOverrideDeltaPacket(target.EntityId, frameId, target.RestrictCastToOverrideBar, target.ActiveOverrideSkillIds.ToList())));
            }
        }

        target.LoadoutOverrideStack.Add(new LoadoutOverrideFrame(
            frameId,
            scope,
            partnerId,
            prevOutfit,
            prevW,
            prevH,
            atkDelta,
            defDelta,
            spdMult,
            upkeepPerSec,
            prevBar,
            prevRestrict,
            CurrentTick + durationTicks,
            prevSourceSkillId));
    }

    private void PopLoadoutOverrideFrame(LiveActorState actor, int index, List<OutboundEnvelope> outbox)
    {
        var frame = actor.LoadoutOverrideStack[index];
        actor.LoadoutOverrideStack.RemoveAt(index);

        actor.BaseAttackPower = Math.Max(1, actor.BaseAttackPower - frame.AttackDelta);
        actor.BaseDefense = Math.Max(0, actor.BaseDefense - frame.DefenseDelta);
        actor.OutfitId = frame.PreviousOutfitId;

        if ((actor.FootprintW != frame.PreviousFootprintW || actor.FootprintH != frame.PreviousFootprintH) &&
            _grid.TryResizeEntityFootprint(actor.EntityId, frame.PreviousFootprintW, frame.PreviousFootprintH))
        {
            actor.FootprintW = frame.PreviousFootprintW;
            actor.FootprintH = frame.PreviousFootprintH;
        }

        actor.ActiveOverrideSkillIds.Clear();
        actor.ActiveOverrideSkillIds.AddRange(frame.PreviousOverrideSkills);
        actor.ActiveOverrideSourceSkillId = frame.PreviousOverrideSourceSkillId;
        actor.RestrictCastToOverrideBar = frame.PreviousRestrictFlag;
        if (!actor.RestrictCastToOverrideBar)
            actor.OverrideRemainingRequiredCasts = 0;

        if (actor.LoadoutOverrideStack.Count == 0)
            actor.LimiterReleasedActive = false;

        if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SkillBarOverrideDeltaPacket(actor.EntityId, string.Empty, actor.RestrictCastToOverrideBar, actor.ActiveOverrideSkillIds.ToList())));
        }
    }

    private void ExecuteServerRollContractAndRuleDomain(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        RollContractRuleDomainSpec rc,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // 0. Valida Checklist de Condições sobre o Alvo (Chrollo / Nobara)
        if (rc.TargetConditionChecklist is { Count: > 0 } && primaryTarget is not null)
        {
            // Se o conjurador está a 1 sqm, registra automaticamente "melee_touch"
            if (_grid.GetEntity(primaryTarget.EntityId) is { } tb &&
                tb.Position.IsSameFloor(casterBody.Position) &&
                casterBody.Position.ChebyshevDistance2D(tb.Position) <= 1)
            {
                RecordTargetConditionStep(actor.EntityId, primaryTarget, "melee_touch");
            }
            if (primaryTarget.ActiveMarksUntilTick.Values.Any(u => CurrentTick < u))
                RecordTargetConditionStep(actor.EntityId, primaryTarget, "mark_applied");

            var fulfilled = primaryTarget.FulfilledTargetConditionsByCaster.GetValueOrDefault(actor.EntityId);
            if (fulfilled is null || !rc.TargetConditionChecklist.All(req => fulfilled.Contains(req)))
                return;
        }

        // 1. Modificador de Sorte: Reescrita de Desfecho Fatal Aliado (Vanessa)
        if (rc.RollModifier == RollModifierMode.RerollAllyFatalOutcome)
        {
            EnsureWave2HooksWired();
            actor.FateRewriteProtectionArmed = true;
            actor.FateRewriteManaCost = Math.Max(15, (int)Math.Round(actor.MaxPrimaryResource * 0.25));
        }

        // 2. Sorteio Ponderado Autoritativo no Servidor (Kaito Crazy Slots / Hakari Jackpot)
        if (rc.WeightedOutcomes is { Count: > 0 })
        {
            WeightedRollOutcomeSpec chosen;
            if (!string.IsNullOrEmpty(actor.PreviewedNextOutcomeId) &&
                rc.WeightedOutcomes.FirstOrDefault(o => o.OutcomeId == actor.PreviewedNextOutcomeId) is { } previewed)
            {
                chosen = previewed;
                actor.PreviewedNextOutcomeId = null;
            }
            else
            {
                chosen = RollWeightedOutcome(actor, rc.WeightedOutcomes, rc.RollModifier);
            }

            actor.LastRolledOutcomeId = chosen.OutcomeId;

            if (rc.RollModifier == RollModifierMode.PreviewNextOutcome)
                actor.PreviewedNextOutcomeId = RollWeightedOutcome(actor, rc.WeightedOutcomes, RollModifierMode.ExcludePreviousOutcome).OutcomeId;

            if (chosen.ReplacementSkillIds is { Count: > 0 })
            {
                // Aplica Conjunto Temporário de Skills da arma sorteada, travando a barra até usar ao menos 1 vez!
                var durTicks = SimClock.MsToTicks(Math.Max(4000, rc.DurationMs));
                PushLoadoutOverrideFrame(
                    actor,
                    chosen.GrantedLoadoutFormId ?? chosen.OutcomeId,
                    OverrideTargetScope.Self,
                    0,
                    actor.OutfitId,
                    0,
                    chosen.PotencyMultiplier,
                    1.0,
                    1.0,
                    0,
                    chosen.ReplacementSkillIds,
                    MinCastsLock: 1,
                    durTicks,
                    outbox,
                    sourceSkillId: skill.Id);
            }

            if (chosen.IsJackpotOrEmergency)
            {
                // Jackpot Imortal / Slot de Emergência: energia no máximo, regeneração automática e proteção fatal!
                EnsureWave2HooksWired();
                var durTicks = SimClock.MsToTicks(Math.Max(4000, rc.DurationMs));
                actor.JackpotImmortalUntilTick = CurrentTick + durTicks;
                actor.PrimaryResource = actor.MaxPrimaryResource;
                actor.PreventDeathArmed = true;
            }
        }

        // 3. Disputa Formal de Atributo / Reserva (Aura — Balança da Submissão)
        if (rc.AttributeContestStat.HasValue || rc.ContestUsesMaxResource)
        {
            var rival = primaryTarget ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId);
            if (rival is not null && rival.Hp > 0)
            {
                var actorScore = rc.ContestUsesMaxResource
                    ? actor.MaxPrimaryResource * (actor.LimiterReleasedActive ? 1.5 : 1.0)
                    : ResolveContestStatScore(actor, rc.AttributeContestStat ?? StatAttribute.Might);
                var rivalScore = rc.ContestUsesMaxResource
                    ? rival.MaxPrimaryResource * (rival.LimiterReleasedActive ? 1.5 : 1.0)
                    : ResolveContestStatScore(rival, rc.AttributeContestStat ?? StatAttribute.Might);

                // A balança é estrita: se o próprio conjurador tiver menos reserva real que o alvo, o conjurador perde!
                var winner = actorScore >= rivalScore ? actor : rival;
                var loser = winner.EntityId == actor.EntityId ? rival : actor;
                ApplyPuppeteerControlWithContextPolicy(winner, loser, rc.DurationMs, content);
            }
        }

        // 4. Regra Imposta na Área (Shunsui — vale para todos dentro da zona, inclusive o usuário!)
        if (!string.IsNullOrWhiteSpace(rc.AreaRuleLawTag))
        {
            var durTicks = SimClock.MsToTicks(Math.Max(2000, rc.DurationMs));
            _areaLawZones.Add(new ActiveAreaLawZoneInstance(
                AllocateEntityId(),
                actor.EntityId,
                casterBody.Position,
                Math.Clamp(skill.RangeSqm > 0 ? skill.RangeSqm : 5, 3, 8),
                rc.AreaRuleAppliesToCaster,
                rc.AreaRuleLawTag,
                rc.DeclaredBonusAndVulnerableElement,
                CurrentTick + durTicks));
        }
    }

    private WeightedRollOutcomeSpec RollWeightedOutcome(
        LiveActorState actor,
        IReadOnlyList<WeightedRollOutcomeSpec> outcomes,
        RollModifierMode modifier)
    {
        var candidates = outcomes.ToList();
        if (modifier == RollModifierMode.ExcludePreviousOutcome && !string.IsNullOrEmpty(actor.LastRolledOutcomeId) && candidates.Count > 1)
            candidates.RemoveAll(c => c.OutcomeId == actor.LastRolledOutcomeId);

        var isLowHpEmergency = actor.Hp <= actor.MaxHp * 0.25;
        var totalWeight = 0;
        var effectiveWeights = new int[candidates.Count];

        var luck = GetEffectiveLuckBonus(actor);
        for (var i = 0; i < candidates.Count; i++)
        {
            var w = Math.Max(1, candidates[i].Weight);
            if (modifier == RollModifierMode.BiasEmergencyWeight && isLowHpEmergency && candidates[i].IsJackpotOrEmergency)
                w *= 15;
            if (luck > 0.0 && (candidates[i].IsJackpotOrEmergency || candidates[i].PotencyMultiplier >= 1.25))
                w = Math.Max(1, (int)Math.Round(w * (1.0 + (luck * 1.50))));
            effectiveWeights[i] = w;
            totalWeight += w;
        }

        var roll = _rng.NextInt(0, totalWeight);
        var acc = 0;
        for (var i = 0; i < candidates.Count; i++)
        {
            acc += effectiveWeights[i];
            if (roll < acc)
                return candidates[i];
        }

        return candidates[^1];
    }

    private void ExecuteControllerAndFormChain(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        ControllerAndFormChainSpec cc,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        switch (cc.Mode)
        {
            case ActorControlOverrideMode.InvertDirectionalControls:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    if (victim.IsBoss)
                    {
                        victim.ActiveSpeedEffectMultiplier = Math.Min(victim.ActiveSpeedEffectMultiplier, 0.75);
                        victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + 60);
                        continue;
                    }
                    if (CurrentTick < victim.ControlDiminishingImmunityUntilTick)
                        continue;

                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
                        cc.DurationMs,
                        ctx,
                        ComposablePieceKind.P11_ControllerOverrideAndFormChain,
                        content.ContextPolicies);
                    var durTicks = SimClock.MsToTicks(Math.Max(500, effMs));
                    victim.InvertControlsUntilTick = CurrentTick + durTicks;
                    victim.ControlDiminishingImmunityUntilTick = CurrentTick + durTicks + SimClock.MsToTicks(content.ContextPolicies.PvpControlDiminishingImmunityMs);
                }
                break;
            }

            case ActorControlOverrideMode.PuppeteerTarget:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    ApplyPuppeteerControlWithContextPolicy(actor, victim, cc.DurationMs, content);
                break;
            }

            case ActorControlOverrideMode.LossOfControlBerserkAi:
            {
                var durTicks = SimClock.MsToTicks(Math.Max(1500, cc.DurationMs));
                actor.BerserkLossOfControlUntilTick = CurrentTick + durTicks;
                actor.MovementLockedUntilTick = 0;
                break;
            }

            case ActorControlOverrideMode.AutonomousTacticalAi:
            {
                var durTicks = SimClock.MsToTicks(Math.Max(1500, cc.DurationMs));
                actor.AutonomousTacticalAiUntilTick = CurrentTick + durTicks;
                actor.AutonomousAutoDodgeTelegraphs = cc.AutoDodgeTelegraphs;
                break;
            }

            case ActorControlOverrideMode.SequentialFormChain:
            {
                var chainId = cc.ChainId ?? $"{skill.PowerSourceId}_form_chain";
                var winTicks = SimClock.MsToTicks(Math.Max(800, cc.ChainWindowMs));
                byte nextStep = 1;
                var potBonus = cc.PotencyBonusPerChainStep;
                var spdBonus = cc.SpeedBonusPerChainStep;

                if (actor.ActiveFormChain is { } cur && cur.ChainId == chainId && CurrentTick <= cur.WindowExpiresAtTick)
                {
                    nextStep = (byte)Math.Min(cc.MaxChainSteps, cur.StepIndex + 1);
                    potBonus = nextStep * cc.PotencyBonusPerChainStep;
                    spdBonus = nextStep * cc.SpeedBonusPerChainStep;
                }

                actor.ActiveFormChain = new FormChainProgressState(chainId, nextStep, CurrentTick + winTicks, potBonus, spdBonus);
                actor.ActiveSpeedEffectMultiplier = Math.Max(actor.ActiveSpeedEffectMultiplier, Math.Min(2.4, 1.0 + spdBonus));
                actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + winTicks);

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var chainDmg = Math.Max(8, (int)Math.Round(actor.BaseAttackPower * (1.0 + potBonus)));
                    ApplyDamage(actor, victim, chainDmg, DamageElement.Thermal, outbox);
                }
                break;
            }
        }
    }

    private void ApplyPuppeteerControlWithContextPolicy(
        LiveActorState controller,
        LiveActorState victim,
        int baseDurationMs,
        ImmutableWorldContent content)
    {
        if (victim.IsBoss)
        {
            // Bosses convertem tomada de controle em penalidade de velocidade e vulnerabilidade
            victim.ActiveSpeedEffectMultiplier = Math.Min(victim.ActiveSpeedEffectMultiplier, 0.65);
            victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + 60);
            return;
        }

        if (CurrentTick < victim.ControlDiminishingImmunityUntilTick)
            return;

        var ctx = DetermineCombatContext(controller, victim);
        var effMs = ResolutionPriorityEngine.ComputeEffectiveDurationForContext(
            baseDurationMs,
            ctx,
            ComposablePieceKind.P11_ControllerOverrideAndFormChain,
            content.ContextPolicies);
        var durTicks = SimClock.MsToTicks(Math.Max(500, effMs));

        victim.PuppeteerControllerEntityId = controller.EntityId;
        victim.PuppeteerUntilTick = CurrentTick + durTicks;
        victim.ControlDiminishingImmunityUntilTick = CurrentTick + durTicks + SimClock.MsToTicks(content.ContextPolicies.PvpControlDiminishingImmunityMs);
    }

    private void ExecuteProgressionAndConditionalEvolution(
        LiveActorState actor,
        LiveActorState? primaryTarget,
        ProgressionEvolutionSpec pr,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var count = actor.ProgressionCounters.GetValueOrDefault(pr.TrackerId, 0) + 1;
        actor.ProgressionCounters[pr.TrackerId] = count;

        var tiers = count / Math.Max(1, pr.RequiredUsesOrFeats);
        var clampedBonus = Math.Min(pr.HardBonusCap, tiers * pr.BonusPerTier);
        var prevBonus = actor.CappedProgressionBonuses.GetValueOrDefault(pr.TrackerId, 0.0);

        if (clampedBonus > prevBonus)
        {
            var deltaMult = clampedBonus - prevBonus;
            actor.CappedProgressionBonuses[pr.TrackerId] = clampedBonus;
            actor.BaseAttackPower += Math.Max(1, (int)Math.Round(actor.BaseAttackPower * deltaMult));
        }

        // Evolução por Nomeação / Condição com Reserva Permanente de Energia (Rimuru -> Servos)
        if (count >= pr.RequiredUsesOrFeats && !string.IsNullOrWhiteSpace(pr.EvolvedSkillOrEntityId) &&
            actor.UnlockedEvolvedIds.Add(pr.EvolvedSkillOrEntityId))
        {
            if (pr.PermanentMaxResourceReservation > 0 && actor.MaxPrimaryResource > pr.PermanentMaxResourceReservation + 20)
            {
                actor.ReservedMaxResourceFromNaming += pr.PermanentMaxResourceReservation;
                actor.MaxPrimaryResource -= pr.PermanentMaxResourceReservation;
                actor.PrimaryResource = Math.Min(actor.PrimaryResource, actor.MaxPrimaryResource);
            }

            // Se o alvo for uma invocação própria, evolui atributos e visual permanentemente enquanto existir!
            var targetSummon = primaryTarget is { IsSummon: true } && primaryTarget.OwnerEntityId == actor.EntityId
                ? primaryTarget
                : _actors.Values.FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0);

            if (targetSummon is not null)
            {
                targetSummon.MaxHp = (int)Math.Round(targetSummon.MaxHp * 1.65);
                targetSummon.Hp = targetSummon.MaxHp;
                targetSummon.BaseAttackPower = (int)Math.Round(targetSummon.BaseAttackPower * 1.55);
                targetSummon.OutfitId = 75;
            }
        }

        // Risco de sobrecarga ao ignicionar 2 Armas Vivas simultaneamente (Tower of God — Série de 13 Meses)
        if (pr.DualIgnitionOverloadRisk)
        {
            actor.ActiveLivingWeaponIgnitions++;
            if (actor.ActiveLivingWeaponIgnitions >= 2 && _rng.NextDouble01() < 0.65)
            {
                actor.BerserkLossOfControlUntilTick = CurrentTick + 80; // 4s de frenesi de sobrecarga
            }
        }
    }

    private void StepWave2Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        _areaLawZones.RemoveAll(z => CurrentTick >= z.ExpiresAtTick);

        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            // 1. Expiração e Upkeep por segundo de Formas / Loadouts (P07)
            for (var f = actor.LoadoutOverrideStack.Count - 1; f >= 0; f--)
            {
                var frame = actor.LoadoutOverrideStack[f];
                if (CurrentTick >= frame.ExpiresAtTick)
                {
                    PopLoadoutOverrideFrame(actor, f, outbox);
                    continue;
                }

                if (frame.UpkeepPerSec > 0 && ((actor.EntityId + CurrentTick) % SimClock.TickRateHz == 0))
                {
                    if (actor.PrimaryResource < frame.UpkeepPerSec)
                        PopLoadoutOverrideFrame(actor, f, outbox);
                    else
                        actor.PrimaryResource -= frame.UpkeepPerSec;
                }
            }

            // 2. Jackpot Imortal: energia no teto e regeneração automática acelerada a cada 5 ticks (250ms)
            if (CurrentTick < actor.JackpotImmortalUntilTick && (CurrentTick % 5 == 0))
            {
                actor.PrimaryResource = actor.MaxPrimaryResource;
                if (actor.Hp < actor.MaxHp)
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + Math.Max(8, actor.MaxHp / 8));
            }

            // 3. Perda de Controle / Berserk AI (Guts / Frenesi): persegue e golpeia o inimigo mais próximo ignorando CC
            if (CurrentTick < actor.BerserkLossOfControlUntilTick)
            {
                actor.MovementLockedUntilTick = 0;
                StepBerserkLossOfControlActor(actor, outbox);
            }
            // 4. Controle do Corpo / Marionete (Makima / Doflamingo)
            else if (CurrentTick < actor.PuppeteerUntilTick && _actors.TryGetValue(actor.PuppeteerControllerEntityId, out var master) && master.Hp > 0)
            {
                StepPuppeteeredActor(actor, master, outbox);
            }
            // 5. Modo Automático Tático (Zenitsu / Grande Sábio): micro-esquiva de tiles telegrafados e foco no alvo!
            else if (CurrentTick < actor.AutonomousTacticalAiUntilTick)
            {
                StepAutonomousTacticalActor(actor, outbox);
            }
        }
    }

    private void StepBerserkLossOfControlActor(LiveActorState berserker, List<OutboundEnvelope> outbox)
    {
        var bBody = _grid.GetEntity(berserker.EntityId);
        if (bBody is null)
            return;

        var nearest = _aoi.QueryViewport(bBody.Position, 8, 8)
            .Where(id => id != berserker.EntityId && _actors.TryGetValue(id, out var cand) && cand.Hp > 0 && CanActorOffensivelyTarget(berserker, cand))
            .Select(id => _actors[id])
            .OrderBy(a => _grid.GetEntity(a.EntityId)?.Position.ChebyshevDistance2D(bBody.Position) ?? 99)
            .FirstOrDefault();

        if (nearest is null || _grid.GetEntity(nearest.EntityId) is not { } nBody)
            return;

        berserker.LockedTargetEntityId = nearest.EntityId;
        if (bBody.Position.ChebyshevDistance2D(nBody.Position) > 1 && CurrentTick >= bBody.NextStepAllowedTick)
        {
            TryStepToward(berserker, nBody.Position, outbox);
        }
        else if (bBody.Position.ChebyshevDistance2D(nBody.Position) <= 1 && CurrentTick >= berserker.NextAutoAttackTick)
        {
            berserker.NextAutoAttackTick = CurrentTick + 10;
            // Drena 3% de HP real a cada golpe furioso sem cair abaixo de 1 HP!
            berserker.Hp = Math.Max(1, berserker.Hp - Math.Max(2, (int)Math.Round(berserker.MaxHp * 0.03)));
            ApplyDamage(berserker, nearest, (int)Math.Round(berserker.BaseAttackPower * 1.45), DamageElement.Physical, outbox);
        }
    }

    private void StepPuppeteeredActor(LiveActorState puppet, LiveActorState master, List<OutboundEnvelope> outbox)
    {
        var pBody = _grid.GetEntity(puppet.EntityId);
        if (pBody is null || CurrentTick < pBody.NextStepAllowedTick)
            return;

        if (master.LockedTargetEntityId != 0 && master.LockedTargetEntityId != puppet.EntityId &&
            _actors.TryGetValue(master.LockedTargetEntityId, out var mTarget) && mTarget.Hp > 0 &&
            _grid.GetEntity(mTarget.EntityId) is { } mtBody && !_grid.IsProtectionZone(mtBody.Position))
        {
            puppet.LockedTargetEntityId = mTarget.EntityId;
            if (pBody.Position.ChebyshevDistance2D(mtBody.Position) > 1)
                TryStepToward(puppet, mtBody.Position, outbox);
        }
        else if (_grid.GetEntity(master.EntityId) is { } mBody && !_grid.IsProtectionZone(mBody.Position))
        {
            TryStepToward(puppet, mBody.Position, outbox);
        }
    }

    private void StepAutonomousTacticalActor(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || CurrentTick < body.NextStepAllowedTick)
            return;

        if (actor.AutonomousAutoDodgeTelegraphs)
        {
            var inDangerTile = _bossTelegraphs.Any(bt => bt.LockedWarningTiles.Contains(body.Position)) ||
                               _delayedSkillImpacts.Any(di => di.CasterEntityId != actor.EntityId && di.IsOffensive && di.LockedTiles.Contains(body.Position));

            if (inDangerTile)
            {
                foreach (var dir in new[] { GridDirection.North, GridDirection.East, GridDirection.South, GridDirection.West })
                {
                    var (dx, dy) = dir.ToDelta();
                    var safeCand = new TileCoord(body.Position.X + dx, body.Position.Y + dy, body.Position.Z);
                    var candDanger = _bossTelegraphs.Any(bt => bt.LockedWarningTiles.Contains(safeCand)) ||
                                     _delayedSkillImpacts.Any(di => di.CasterEntityId != actor.EntityId && di.IsOffensive && di.LockedTiles.Contains(safeCand));
                    if (!candDanger && HandleMoveIntent(actor, dir, outbox))
                        return;
                }
            }
        }
    }

    private void ApplyWave2AreaLawDamageModifiers(
        LiveActorState attacker,
        LiveActorState target,
        ref int rawDamage,
        DamageElement element)
    {
        if (_areaLawZones.Count == 0)
            return;

        var aPos = _grid.GetEntity(attacker.EntityId)?.Position;
        var tPos = _grid.GetEntity(target.EntityId)?.Position;
        if (aPos is null || tPos is null)
            return;

        foreach (var zone in _areaLawZones)
        {
            if (CurrentTick >= zone.ExpiresAtTick || zone.Center.Z != aPos.Value.Z)
                continue;
            var attackerInside = zone.Center.ChebyshevDistance2D(aPos.Value) <= zone.RadiusSqm;
            var targetInside = zone.Center.ChebyshevDistance2D(tPos.Value) <= zone.RadiusSqm;
            if (!attackerInside && !targetInside)
                continue;

            if (zone.LawTag == "pacifism_no_violence" && (zone.AppliesToCaster || attacker.EntityId != zone.OwnerEntityId))
            {
                rawDamage = 0;
                return;
            }

            if (zone.DeclaredElement.HasValue && zone.DeclaredElement.Value == element)
            {
                // Jogo das Cores / Regra Simétrica: multiplica dano causado E dano recebido do elemento declarado!
                rawDamage = (int)Math.Round(rawDamage * 1.75);
            }
        }
    }

    private bool TryRewriteAllyFatalOutcomeWave2(
        LiveActorState attacker,
        LiveActorState victim,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var vBody = _grid.GetEntity(victim.EntityId);
        if (vBody is null)
            return false;

        // Verifica se a própria vítima ou um aliado da mesma Party em até 6 sqm tem Fio do Destino (FateRewriteProtectionArmed) com mana suficiente!
        var protector = _actors.Values.FirstOrDefault(p =>
            p.Hp > 0 &&
            p.FateRewriteProtectionArmed &&
            p.PrimaryResource >= p.FateRewriteManaCost &&
            (p.EntityId == victim.EntityId || (!string.IsNullOrEmpty(p.PartyId) && p.PartyId == victim.PartyId)) &&
            _grid.GetEntity(p.EntityId) is { } pb &&
            pb.Position.IsSameFloor(vBody.Position) &&
            pb.Position.ChebyshevDistance2D(vBody.Position) <= 6);

        if (protector is null)
            return false;

        protector.PrimaryResource -= protector.FateRewriteManaCost;
        if (protector.PrimaryResource < protector.FateRewriteManaCost)
            protector.FateRewriteProtectionArmed = false;

        victim.Hp = Math.Max(1, (int)Math.Round(victim.MaxHp * 0.25));
        // Reposiciona 1 sqm para tile seguro livre
        var safeShift = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, new TileCoord(vBody.Position.X + 1, vBody.Position.Y, vBody.Position.Z), victim.FootprintW, victim.FootprintH);
        if (safeShift != vBody.Position && !_grid.IsProtectionZone(safeShift) && _grid.TryTeleportEntity(victim.EntityId, safeShift))
        {
            _aoi.Upsert(victim.EntityId, safeShift);
            BroadcastToAoiPlayers(safeShift, new EntityStepPacket(victim.EntityId, vBody.Position, safeShift, vBody.Facing, 1), outbox);
        }

        return true;
    }

    private void EnsureWave2HooksWired()
    {
        AdvancedDeathHook ??= (atk, vic, elem, layer, cnt, ob) =>
            TryRewriteAllyFatalOutcomeWave2(atk, vic, cnt, ob) ||
            TryCheckWave3DualMortality(atk, vic, elem, layer, cnt, ob);
    }

    // Ponte limpa para Ondas 3 e 4
    partial void DispatchWave3And4Pieces(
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

    partial void StepWave3And4Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox);
    partial void AppendWave3And4Digest(StringBuilder sb);
    partial void ApplyWave3IncomingInterceptors(
        LiveActorState attacker,
        LiveActorState target,
        ref int rawDamage,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox);

    private Func<LiveActorState, LiveActorState, DamageElement, DamageLayerKind, ImmutableWorldContent, List<OutboundEnvelope>, bool>? Wave3DualMortalityChecker { get; set; }
    private bool TryCheckWave3DualMortality(LiveActorState atk, LiveActorState vic, DamageElement elem, DamageLayerKind layer, ImmutableWorldContent cnt, List<OutboundEnvelope> ob) =>
        Wave3DualMortalityChecker?.Invoke(atk, vic, elem, layer, cnt, ob) ?? false;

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
        List<OutboundEnvelope> outbox)
    {
        if (piece.Kind is ComposablePieceKind.P07_LoadoutFormAndBodyOverride
            or ComposablePieceKind.P10_ServerRollContractAndRuleDomain
            or ComposablePieceKind.P11_ControllerOverrideAndFormChain
            or ComposablePieceKind.P12_ProgressionEvolutionAndCap)
        {
            ExecuteWave2Piece(actor, casterBody, skill, cast, primaryTarget, piece, affectedTiles, hitTargets, content, outbox);
            return;
        }

        DispatchWave3And4Pieces(actor, casterBody, skill, cast, primaryTarget, piece, affectedTiles, hitTargets, content, outbox);
    }

    partial void ApplyAdvancedIncomingInterceptors(
        LiveActorState attacker,
        LiveActorState target,
        ref int rawDamage,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        ApplyWave2AreaLawDamageModifiers(attacker, target, ref rawDamage, element);
        if (rawDamage <= 0)
            return;

        // Jackpot Imortal impede morte por golpe não-atômico < MaxHp!
        if (CurrentTick < target.JackpotImmortalUntilTick && rawDamage < target.MaxHp)
            rawDamage = Math.Min(rawDamage, Math.Max(0, target.Hp - 1));

        ApplyWave3IncomingInterceptors(attacker, target, ref rawDamage, element, attackLayer, content, outbox);
    }

    partial void StepAdvancedWaveSystems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        StepWave2Systems(content, outbox);
        StepWave3And4Systems(content, outbox);
    }

    private static double ResolveContestStatScore(LiveActorState actor, StatAttribute stat) => stat switch
    {
        StatAttribute.Might => actor.BaseAttackPower + (actor.Level * 5.0),
        StatAttribute.Fortitude => actor.MaxHp * 0.25,
        StatAttribute.Focus => (1.0 + actor.AttributeDamageMultiplierBonus) * 100.0 + actor.EnergyOutput,
        StatAttribute.Willpower => (Math.Max(5, actor.TreeEnergyRegenPerSecond) + actor.AttributeEnergyRegenBonus) * 5.0 + actor.EnergyControl,
        StatAttribute.Agility => (actor.Agility * 4.0) + (actor.Level * 3.0),
        StatAttribute.Precision => (0.10 + actor.AttributeCritChanceBonus) * 200.0,
        StatAttribute.Defense => actor.BaseDefense + (actor.Level * 3.0),
        StatAttribute.MaxEnergy => actor.MaxPrimaryResource,
        StatAttribute.CooldownHaste => actor.AttributeCooldownReductionRatio * 200.0,
        StatAttribute.AttackSpeed => (1.0 + actor.AttributeAttackSpeedBonus) * 100.0,
        StatAttribute.VitalRegen => (2 + actor.AttributeHpRegenBonus) * 5.0,
        StatAttribute.CritDamage => (1.50 + actor.AttributeCritDamageBonus) * 100.0,
        StatAttribute.MagicResist => (actor.BaseMagicDefense > 0 ? actor.BaseMagicDefense : actor.BaseDefense) + (actor.Level * 3.0),
        StatAttribute.Lifesteal => actor.AttributeLifestealRatio * 300.0,
        StatAttribute.Tenacity => actor.AttributeTenacityRatio * 200.0,
        StatAttribute.DefensePenetration => actor.AttributeDefensePenetrationRatio * 200.0,
        StatAttribute.SummonPower => (1.0 + actor.AttributeSummonPowerBonus) * 100.0,
        StatAttribute.Evasion => actor.AttributeEvasionChance * 250.0,
        StatAttribute.StatusDuration => (1.0 + actor.AttributeStatusDurationBonus) * 100.0,
        StatAttribute.StatusPotency => (1.0 + actor.AttributeStatusPotencyBonus) * 100.0,
        StatAttribute.SummonDuration => (1.0 + actor.AttributeSummonDurationBonus) * 100.0,
        StatAttribute.AreaSize => (1.0 + actor.AttributeAreaSizeBonus) * 100.0,
        StatAttribute.SkillResetChance => actor.AttributeSkillResetChance * 300.0,
        StatAttribute.Luck => (1.0 + actor.AttributeLuckBonus) * 100.0,
        _ => actor.BaseAttackPower + (actor.Level * 5.0)
    };

    partial void AppendAdvancedWaveDigest(StringBuilder sb)
    {
        foreach (var lz in _areaLawZones.OrderBy(z => z.ZoneId))
            sb.Append($"LZ:{lz.ZoneId}:{lz.LawTag}:{lz.ExpiresAtTick}|");
        AppendWave3And4Digest(sb);
    }
}
