using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed partial class LiveActorState
{
    public ActiveAnimeCastChannel? ActiveChannel { get; set; }
    public ulong InfinityBarrierUntilTick { get; set; }
    public ulong GodspeedUntilTick { get; set; }
    public ulong WhirlwindCounterIcdUntilTick { get; set; }
    public ulong AnimeZoneUntilTick { get; set; }
    public ulong AnimeVowFormUntilTick { get; set; }
    public double AnimeOutputDamageMultiplier { get; set; } = 1.0;
    public ulong AnimeOutputDamageMultiplierUntilTick { get; set; }
    public ulong AnimePostFormExhaustPendingAtTick { get; set; }
    public int AnimePostFormExhaustDurationTicks { get; set; }
    public int InfinityEnergyDrainPerSec { get; set; }
    public string? ActivePersistentAuraAssetId { get; set; }
    public ulong ActivePersistentAuraUntilTick { get; set; }
    public string? GodspeedCounterVfxAssetId { get; set; }
    public Dictionary<string, ActiveSustainedToggleState> ActiveSustainedToggles { get; } = new(StringComparer.Ordinal);
    public bool IsAdminAccount { get; set; }
    public int CurseStockpileStacks { get; set; }
    public ulong ReflectiveWordBarrierUntilTick { get; set; }
    public bool IsAdaptiveGuardianSummon { get; set; }
    public int GuardianAdaptationStacks { get; set; }
    public List<CapturedSpiritEntry> CapturedSpirits { get; } = [];
    public string? CapturedSpiritId { get; set; }
    public List<string> CapturedSkillIds { get; } = [];
}

public sealed class ActiveSustainedToggleState
{
    public required string SkillId { get; init; }
    public required string ExhaustGroupId { get; init; }
    public required AnimeSustainedToggleSpec Spec { get; init; }
    public AnimePersistentAuraSpec? AuraSpec { get; init; }
    public required ulong ActivatedAtTick { get; init; }
    public required ulong NextUpkeepTick { get; set; }
    public ulong NextPeriodicAuraTick { get; set; }
    public int ReservedMaxHpApplied { get; set; }
    public int ReservedMaxResourceApplied { get; set; }
    public bool GrantsInfinityBarrier { get; init; }
    public bool GrantsGodspeedWhirlwind { get; init; }
    public bool GrantsAfterimageTrail { get; init; }
    public bool GrantsZoneState { get; init; }
    public double SpeedMultiplier { get; init; } = 1.0;
    public double OutputDamageMultiplier { get; init; } = 1.0;
    public string? AuraAssetId { get; init; }
    public string? CounterVfxAssetId { get; init; }
}

public sealed class ActiveAnimeCastChannel
{
    public required ulong CasterEntityId { get; init; }
    public required SpatialSkillDefinition Skill { get; init; }
    public required UseSkillIntentPacket Intent { get; init; }
    public required ulong StartedTick { get; init; }
    public required ulong CompletesAtTick { get; init; }
    public required bool CanMoveWhileChanneling { get; init; }
    public required bool InterruptibleByHardCc { get; init; }
    public string? ChannelVfxAssetId { get; init; }
}

public sealed class ActiveAnimeMovingOrb
{
    public required ulong CasterEntityId { get; init; }
    public required string SkillId { get; init; }
    public required ChoreographyStepSpec Step { get; init; }
    public required TileCoord CurrentTile { get; set; }
    public required int DirX { get; init; }
    public required int DirY { get; init; }
    public required int RemainingSteps { get; set; }
    public required ulong NextStepTick { get; set; }
    public required ushort StepIntervalTicks { get; init; }
    public required bool IsOffensive { get; init; }
    public required double PotencyAmplifier { get; init; }
    public HashSet<ulong> RecentlyHitAtStep { get; } = [];
}

public sealed class ActiveAnimeGravityVortex
{
    public required ulong CasterEntityId { get; init; }
    public required string SkillId { get; init; }
    public required ChoreographyStepSpec Step { get; init; }
    public required TileCoord CenterTile { get; init; }
    public required ulong NextPulseTick { get; set; }
    public required ulong ExpiresAtTick { get; init; }
    public required ushort PulseIntervalTicks { get; init; }
    public required bool IsOffensive { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed class ActiveAnimeDelayedBodyBlast
{
    public required ulong CasterEntityId { get; init; }
    public required ulong TargetEntityId { get; init; }
    public required string SkillId { get; init; }
    public required ChoreographyStepSpec Step { get; init; }
    public required ulong DetonateAtTick { get; init; }
    public required bool IsOffensive { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed class ActiveAnimeRapidSequence
{
    public required ulong CasterEntityId { get; init; }
    public required ulong TargetEntityId { get; init; }
    public required TileCoord FallbackTile { get; init; }
    public required GridDirection Facing { get; init; }
    public required string SkillId { get; init; }
    public required ChoreographyStepSpec Step { get; init; }
    public required int RemainingHits { get; set; }
    public required ulong NextHitTick { get; set; }
    public required ushort IntervalTicks { get; init; }
    public required bool IsOffensive { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed class ActiveAnimeDomainState
{
    public required ulong OwnerEntityId { get; init; }
    public required string SkillId { get; init; }
    public required AnimeDomainBehaviorSpec Spec { get; init; }
    public required TileCoord Center { get; init; }
    public required int EffectiveRadiusSqm { get; init; }
    public bool IsOpenBarrier { get; init; }
    public required ulong StartedTick { get; init; }
    public required ulong NextBehaviorTick { get; set; }
    public required ulong ExpiresAtTick { get; init; }
    public required ushort TotalDurationTicks { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed class ActiveAnimeTetherState
{
    public required ulong SourceEntityId { get; init; }
    public required ulong TargetEntityId { get; init; }
    public required TileCoord FallbackTile { get; set; }
    public required AnimeTetherBehaviorSpec Spec { get; init; }
    public required ulong ExpiresAtTick { get; init; }
}

public sealed class ActiveAnimeDecoyState
{
    public required ulong OwnerEntityId { get; init; }
    public required TileCoord Position { get; init; }
    public required ChoreographyStepSpec Step { get; init; }
    public required ulong ExpiresAtTick { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveAnimeMovingOrb> _animeMovingOrbs = [];
    private readonly List<ActiveAnimeGravityVortex> _animeVortices = [];
    private readonly List<ActiveAnimeDelayedBodyBlast> _animeDelayedBlasts = [];
    private readonly List<ActiveAnimeRapidSequence> _animeRapidSequences = [];
    private readonly List<ActiveAnimeDomainState> _animeDomains = [];
    private readonly List<ActiveAnimeTetherState> _animeTethers = [];
    private readonly List<ActiveAnimeDecoyState> _animeDecoys = [];

    public IReadOnlyList<ActiveAnimeMovingOrb> ActiveAnimeMovingOrbs => _animeMovingOrbs;
    public IReadOnlyList<ActiveAnimeDomainState> ActiveAnimeDomains => _animeDomains;
    public IReadOnlyList<ActiveAnimeTetherState> ActiveAnimeTethers => _animeTethers;
    public IReadOnlyList<LiveActorState> GetActorsSnapshot() { lock (_worldGate) return [.. _actors.Values]; }

    /// <summary>
    /// Inicia canalização real (castTimeMs > 0) para skills com coreografia de anime antes de disparar o efeito.
    /// Retorna true se a skill entrou em canalização (adiando o disparo final).
    /// </summary>
    private bool TryBeginAnimeCastChannel(
        LiveActorState actor,
        SpatialEntityBody body,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (skill.Choreography is null)
            return false;

        var effectiveCastMs = skill.CastTimeMs;
        // Geto (Desfile Noturno): 0,5s de canalização para LIBERAR invocações da reserva; INSTANTÂNEO (0s) para RECOLHER!
        if (string.Equals(skill.Id, "acervo_exercito_maldicoes", StringComparison.Ordinal))
        {
            var deployedIds = GetDeployedCapturedSpiritIds(actor.EntityId);
            var hasReserveToDeploy = actor.CapturedSpirits.Any(s => !deployedIds.Contains(s.SpiritId));
            effectiveCastMs = hasReserveToDeploy ? 500 : 0;
        }

        if (effectiveCastMs <= 0)
            return false;

        if (actor.ActiveChannel is not null)
            return true;

        var ch = skill.Choreography;
        var castTicks = Math.Max((ushort)1, SimClock.MsToTicks(effectiveCastMs));
        body.Facing = cast.Facing.ToCardinalFacing(body.Facing);

        actor.ActiveChannel = new ActiveAnimeCastChannel
        {
            CasterEntityId = actor.EntityId,
            Skill = skill,
            Intent = cast,
            StartedTick = CurrentTick,
            CompletesAtTick = CurrentTick + castTicks,
            CanMoveWhileChanneling = ch.CanMoveWhileChanneling,
            InterruptibleByHardCc = ch.InterruptibleByHardCc,
            ChannelVfxAssetId = ch.ChannelVfxAssetId ?? skill.Visual.VfxAssetId
        };

        if (!string.IsNullOrWhiteSpace(ch.ChannelSpeechKey))
        {
            var phrase = content.Glossary.Resolve(ch.ChannelSpeechKey);
            if (!phrase.StartsWith("[[missing:", StringComparison.Ordinal))
            {
                BroadcastToAoiPlayers(
                    body.Position,
                    new SpeechBubblePacket(actor.EntityId, actor.Name, body.Position, 0, phrase),
                    outbox);
            }
        }

        if (!string.IsNullOrWhiteSpace(actor.ActiveChannel.ChannelVfxAssetId))
        {
            BroadcastToAoiPlayers(
                body.Position,
                new SkillCinematicVfxPacket(
                    skill.Id,
                    actor.ActiveChannel.ChannelVfxAssetId,
                    null,
                    VfxAnchorMode.AttachedToActor,
                    VfxBlendMode.Additive,
                    body.Position,
                    body.Position,
                    actor.EntityId,
                    2.6f,
                    castTicks),
                outbox);
        }

        BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
        return true;
    }

    private bool IsActorLockedByStationaryChannel(LiveActorState actor) =>
        actor.ActiveChannel is { CanMoveWhileChanneling: false };

    public static bool HasActiveResourceDrainingToggle(LiveActorState actor)
    {
        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            if (st.Spec.ResourceDrainPerSecond > 0 || st.Spec.ResourceDrainRampPerSecond > 0)
                return true;
        }
        return false;
    }

    public static bool HasActiveHpDrainingToggle(LiveActorState actor)
    {
        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            if (st.Spec.HpDrainPerSecond > 0 || st.Spec.HpDrainRampPerSecond > 0)
                return true;
        }
        return false;
    }

    private bool TryDeactivateSustainedToggleIfActive(
        LiveActorState actor,
        SpatialSkillDefinition skill,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!skill.IsSustainedToggle || !actor.ActiveSustainedToggles.ContainsKey(skill.Id))
            return false;

        DeactivateSustainedToggle(actor, skill.Id, reason: "desativada", content, outbox, applyOffCooldown: true);
        return true;
    }

    private bool TryActivateSustainedToggle(
        LiveActorState actor,
        SpatialEntityBody body,
        SpatialSkillDefinition skill,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var toggleSpec = skill.Choreography?.SustainedToggle;
        if (toggleSpec is null)
            return false;

        if (actor.ActiveSustainedToggles.ContainsKey(skill.Id))
        {
            DeactivateSustainedToggle(actor, skill.Id, reason: "desativada", content, outbox, applyOffCooldown: true);
            return true;
        }

        // Verifica se há vida/mana suficiente para a reserva permanente enquanto ativa
        var reqHpReserve = Math.Max(0, toggleSpec.ReservedMaxHpFlat + (int)Math.Round(actor.MaxHp * toggleSpec.ReservedMaxHpPercent));
        var reqMpReserve = Math.Max(0, toggleSpec.ReservedMaxResourceFlat + (int)Math.Round(actor.MaxPrimaryResource * toggleSpec.ReservedMaxResourcePercent));
        var appliedHpReserve = Math.Min(reqHpReserve, Math.Max(0, actor.MaxHp - 50));
        var appliedMpReserve = Math.Min(reqMpReserve, Math.Max(0, actor.MaxPrimaryResource - 10));

        if (reqHpReserve > 0 && appliedHpReserve < reqHpReserve)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Vida maxima insuficiente para reservar esta tecnica.")));
            return true;
        }
        if (reqMpReserve > 0 && appliedMpReserve < reqMpReserve)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Energia maxima insuficiente para reservar esta tecnica.")));
            return true;
        }

        // Deduz custo inicial de ativação e aplica reservas de HP/Mana Máximos
        actor.PrimaryResource = Math.Max(0, actor.PrimaryResource - skill.ResourceCost);
        if (appliedHpReserve > 0)
        {
            actor.MaxHp -= appliedHpReserve;
            actor.Hp = Math.Min(actor.Hp, actor.MaxHp);
        }
        if (appliedMpReserve > 0)
        {
            actor.MaxPrimaryResource -= appliedMpReserve;
            actor.PrimaryResource = Math.Min(actor.PrimaryResource, actor.MaxPrimaryResource);
        }

        var aura = skill.Choreography?.PersistentAura;
        var primaryStep = skill.Choreography?.Steps?.FirstOrDefault();
        var grantsInf = (aura?.GrantsInfinityBarrier ?? false) || primaryStep?.Kind == ChoreographyStepKind.ToggleAsymptoticBarrier;
        var grantsGod = (aura?.GrantsWhirlwindCounter ?? false) || primaryStep?.Kind == ChoreographyStepKind.ToggleGodspeedWhirlwind;
        var grantsAfter = (aura?.GrantsAfterimageTrail ?? false) || grantsGod;
        var grantsZone = aura?.GrantsZoneState ?? false;

        var state = new ActiveSustainedToggleState
        {
            SkillId = skill.Id,
            ExhaustGroupId = skill.ExhaustGroupId,
            Spec = toggleSpec,
            AuraSpec = aura,
            ActivatedAtTick = CurrentTick,
            NextUpkeepTick = CurrentTick + SimClock.TickRateHz, // 1º dreno após 1.0s
            NextPeriodicAuraTick = CurrentTick + 10, // 1º pulso de aura de dreno após 0.5s
            ReservedMaxHpApplied = appliedHpReserve,
            ReservedMaxResourceApplied = appliedMpReserve,
            GrantsInfinityBarrier = grantsInf,
            GrantsGodspeedWhirlwind = grantsGod,
            GrantsAfterimageTrail = grantsAfter,
            GrantsZoneState = grantsZone,
            SpeedMultiplier = aura?.SpeedMultiplier ?? 1.0,
            OutputDamageMultiplier = aura?.OutputDamageMultiplier ?? 1.0,
            AuraAssetId = aura?.AuraAssetId ?? primaryStep?.VfxAssetId ?? skill.Visual.VfxAssetId,
            CounterVfxAssetId = aura?.CounterVfxAssetId ?? primaryStep?.SecondaryVfxAssetId ?? "vfx_whirlwind_counter"
        };

        actor.ActiveSustainedToggles[skill.Id] = state;
        RecomputeSustainedToggleEffects(actor);

        if (toggleSpec.SummonsGuardianWhileActive)
            SpawnRikaGuardianForToggle(actor, body, skill.Id, toggleSpec, outbox);

        // GCD curto apenas para evitar duplo clique no mesmo tick; recarga maior só ocorre ao DESLIGAR!
        var gcdTicks = SimClock.MsToTicks(Math.Max(200, content.CombatRules.GlobalCooldownMs));
        actor.GlobalCooldownUntilTick = CurrentTick + gcdTicks;

        if (primaryStep is not null)
        {
            if (primaryStep.HitstopMs > 0 || primaryStep.FlashMode != ScreenFlashMode.None || primaryStep.CameraShakePx > 0)
            {
                BroadcastToAoiPlayers(
                    body.Position,
                    new CinematicImpactEventPacket(
                        body.Position,
                        primaryStep.HitstopMs,
                        primaryStep.FlashMode,
                        primaryStep.FlashDurationMs,
                        primaryStep.CameraShakePx,
                        primaryStep.CameraShakeDurationMs),
                    outbox);
            }
            EmitCinematicVfx(skill.Id, primaryStep, body.Position, body.Position, actor.EntityId, 14, 0f, outbox);
        }

        if (IsHumanPlayer(actor))
        {
            var skillName = content.Glossary.Resolve(skill.NameKey);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"{skillName}: ATIVADA.")));
            EmitCharacterAttributesSync(actor, outbox);
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(
                    actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource,
                    null, 0, null, 0)));
        }

        BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
        return true;
    }

    private void DeactivateSustainedToggle(
        LiveActorState actor,
        string skillId,
        string reason,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox,
        bool applyOffCooldown)
    {
        if (!actor.ActiveSustainedToggles.Remove(skillId, out var st))
            return;

        // Restaura integralmente HP Máximo e Mana Máxima reservados enquanto a skill estava ligada
        if (st.ReservedMaxHpApplied > 0)
            actor.MaxHp += st.ReservedMaxHpApplied;
        if (st.ReservedMaxResourceApplied > 0)
            actor.MaxPrimaryResource += st.ReservedMaxResourceApplied;

        if (st.Spec.SummonsGuardianWhileActive)
            DespawnRikaGuardianForOwner(actor.EntityId, outbox);

        RecomputeSustainedToggleEffects(actor);

        ushort offCdTicks = 0;
        if (applyOffCooldown && st.Spec.ToggleOffCooldownMs > 0)
        {
            offCdTicks = SimClock.MsToTicks(st.Spec.ToggleOffCooldownMs);
            actor.SkillCooldownUntilTick[skillId] = CurrentTick + offCdTicks;
        }

        if (st.Spec.PostDeactivateExhaustMs > 0)
        {
            actor.ActiveSpeedEffectMultiplier = 0.60;
            actor.ActiveSpeedEffectUntilTick = CurrentTick + ComputeDebuffTicks(null, actor, SimClock.MsToTicks(st.Spec.PostDeactivateExhaustMs));
        }

        if (IsHumanPlayer(actor))
        {
            var skillName = content.Skills.TryGetValue(skillId, out var sk) ? content.Glossary.Resolve(sk.NameKey) : skillId;
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"{skillName}: {reason}.")));
            EmitCharacterAttributesSync(actor, outbox);
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(
                    actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource,
                    null, 0, offCdTicks > 0 ? skillId : null, offCdTicks)));
        }

        if (_grid.GetEntity(actor.EntityId) is { } posBody)
            BroadcastActorAuraAndChannelState(actor, posBody.Position, outbox);
    }

    private void DeactivateAllSustainedToggles(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.ActiveSustainedToggles.Count == 0)
            return;
        foreach (var sid in actor.ActiveSustainedToggles.Keys.ToList())
            DeactivateSustainedToggle(actor, sid, reason: "desativada", content, outbox, applyOffCooldown: false);
    }

    private void RecomputeSustainedToggleEffects(LiveActorState actor)
    {
        const ulong SustainedLeaseTicks = 40; // renovado continuamente a cada segundo enquanto ativa
        var anyInf = false;
        var anyGod = false;
        var anyZone = false;
        var maxSpd = 1.0;
        var maxDmg = 1.0;
        string? counterVfx = null;

        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            if (st.GrantsInfinityBarrier) anyInf = true;
            if (st.GrantsGodspeedWhirlwind)
            {
                anyGod = true;
                counterVfx ??= st.CounterVfxAssetId;
            }
            if (st.GrantsZoneState) anyZone = true;
            if (st.SpeedMultiplier > maxSpd) maxSpd = st.SpeedMultiplier;
            if (st.OutputDamageMultiplier > maxDmg) maxDmg = st.OutputDamageMultiplier;
        }

        if (anyInf)
            actor.InfinityBarrierUntilTick = Math.Max(actor.InfinityBarrierUntilTick, CurrentTick + SustainedLeaseTicks);
        else
            actor.InfinityBarrierUntilTick = 0;

        if (anyGod)
        {
            actor.GodspeedUntilTick = Math.Max(actor.GodspeedUntilTick, CurrentTick + SustainedLeaseTicks);
            actor.GodspeedCounterVfxAssetId = counterVfx ?? "vfx_whirlwind_counter";
        }
        else
        {
            actor.GodspeedUntilTick = 0;
        }

        if (anyZone)
            actor.AnimeZoneUntilTick = Math.Max(actor.AnimeZoneUntilTick, CurrentTick + SustainedLeaseTicks);

        actor.HasActiveAdaptationWheel = actor.ActiveSustainedToggles.Values.Any(t => t.Spec.GrantsAdaptationWheel);

        if (maxSpd > 1.0)
        {
            actor.ActiveSpeedEffectMultiplier = maxSpd;
            actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + SustainedLeaseTicks);
        }
        else if (actor.ActiveSpeedEffectMultiplier > 1.0 && actor.ActiveSpeedEffectUntilTick <= CurrentTick + SustainedLeaseTicks)
        {
            actor.ActiveSpeedEffectMultiplier = 1.0;
            actor.ActiveSpeedEffectUntilTick = 0;
        }

        if (maxDmg > 1.0)
        {
            actor.AnimeOutputDamageMultiplier = maxDmg;
            actor.AnimeOutputDamageMultiplierUntilTick = Math.Max(actor.AnimeOutputDamageMultiplierUntilTick, CurrentTick + SustainedLeaseTicks);
        }
        else if (actor.AnimeOutputDamageMultiplier > 1.0 && actor.AnimeOutputDamageMultiplierUntilTick <= CurrentTick + SustainedLeaseTicks)
        {
            actor.AnimeOutputDamageMultiplier = 1.0;
            actor.AnimeOutputDamageMultiplierUntilTick = 0;
        }
    }

    private void StepSustainedTogglesForActor(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.ActiveSustainedToggles.Count == 0)
            return;

        if (actor.Hp <= 0)
        {
            DeactivateAllSustainedToggles(actor, content, outbox);
            return;
        }

        var vitalsDirty = false;
        List<(string SkillId, string Reason)>? toDeactivate = null;

        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            // Aura periódica de dreno ao redor do conjurador (ex.: Massa Devoradora do Submundo — Zagred)
            if (st.Spec.PeriodicDrainAuraRadiusSqm > 0 && CurrentTick >= st.NextPeriodicAuraTick)
            {
                st.NextPeriodicAuraTick = CurrentTick + 10; // a cada 0.5s (10 ticks)
                if (_grid.GetEntity(actor.EntityId) is { } auraBody && !_grid.IsProtectionZone(auraBody.Position))
                {
                    var auraRadius = ScaleAreaRadius(actor, Math.Clamp(st.Spec.PeriodicDrainAuraRadiusSqm, 1, 6), maxRadius: 10);
                    var auraTiles = ActiveSpatialDomain.GetCircularAreaTiles(auraBody.Position, auraRadius);
                    var auraVictims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, auraTiles, isOffensive: true, auraVictims);
                    var auraDmg = ComputeChoreoDamage(actor, Math.Max(0.25, st.Spec.PeriodicDrainAuraPotency));
                    var totalHeal = 0;
                    var totalManaGain = 0;
                    foreach (var v in auraVictims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, auraDmg, DamageElement.Astral, outbox, allowParry: false);
                        if (v.Hp > 0 && !v.IsTrainingDummy && !v.IsNpc)
                        {
                            v.ActiveSpeedEffectMultiplier = Math.Min(v.ActiveSpeedEffectMultiplier, 0.65);
                            v.ActiveSpeedEffectUntilTick = Math.Max(v.ActiveSpeedEffectUntilTick, CurrentTick + 16);
                        }
                        if (st.Spec.PeriodicDrainAuraManaSteal > 0 && v.PrimaryResource > 0)
                        {
                            var stolen = Math.Min(v.PrimaryResource, st.Spec.PeriodicDrainAuraManaSteal);
                            v.PrimaryResource -= stolen;
                            totalManaGain += Math.Max(1, stolen / 2);
                        }
                        if (st.Spec.PeriodicDrainAuraLifestealRatio > 0)
                            totalHeal += Math.Max(1, (int)Math.Round(auraDmg * st.Spec.PeriodicDrainAuraLifestealRatio));
                    }
                    if (totalHeal > 0 && actor.Hp < actor.MaxHp)
                    {
                        var actualHeal = Math.Min(totalHeal, actor.MaxHp - actor.Hp);
                        actor.Hp += actualHeal;
                        vitalsDirty = true;
                        BroadcastToAoiPlayers(
                            auraBody.Position,
                            new CombatHitEventPacket(actor.EntityId, actor.EntityId, auraBody.Position, actualHeal, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, actor.Hp, actor.MaxHp),
                            outbox);
                    }
                    if (totalManaGain > 0 && actor.PrimaryResource < actor.MaxPrimaryResource)
                    {
                        actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + totalManaGain);
                        vitalsDirty = true;
                    }
                    if (!string.IsNullOrWhiteSpace(st.AuraAssetId))
                    {
                        BroadcastToAoiPlayers(
                            auraBody.Position,
                            new SkillCinematicVfxPacket(
                                st.SkillId,
                                st.AuraAssetId,
                                null,
                                VfxAnchorMode.CenterpieceWorld,
                                st.Spec.RendersGroundBackdrop ? VfxBlendMode.AlphaBlend : VfxBlendMode.Additive,
                                auraBody.Position,
                                auraBody.Position,
                                actor.EntityId,
                                st.Spec.AuraWorldScaleTiles,
                                12),
                            outbox);
                    }
                }
            }

            if (CurrentTick < st.NextUpkeepTick)
                continue;

            st.NextUpkeepTick = CurrentTick + SimClock.TickRateHz;
            var elapsedSeconds = Math.Max(0.0, (CurrentTick - st.ActivatedAtTick - SimClock.TickRateHz) / (double)SimClock.TickRateHz);

            // 1. Dreno de Mana/Energia por segundo (fixo ou crescente até o teto)
            if (st.Spec.ResourceDrainPerSecond > 0 || st.Spec.ResourceDrainRampPerSecond > 0)
            {
                var rawMp = st.Spec.ResourceDrainPerSecond + (st.Spec.ResourceDrainRampPerSecond * elapsedSeconds);
                if (st.Spec.MaxResourceDrainPerSecond > 0)
                    rawMp = Math.Min(rawMp, st.Spec.MaxResourceDrainPerSecond);
                var mpDrain = Math.Max(1, (int)Math.Round(rawMp));
                if (actor.PrimaryResource < mpDrain)
                {
                    toDeactivate ??= [];
                    toDeactivate.Add((st.SkillId, "desativada por falta de energia"));
                    continue;
                }
                actor.PrimaryResource -= mpDrain;
                vitalsDirty = true;
            }

            // 2. Dreno de Vida por segundo (fixo ou crescente até o teto)
            if (st.Spec.HpDrainPerSecond > 0 || st.Spec.HpDrainRampPerSecond > 0)
            {
                var rawHp = st.Spec.HpDrainPerSecond + (st.Spec.HpDrainRampPerSecond * elapsedSeconds);
                if (st.Spec.MaxHpDrainPerSecond > 0)
                    rawHp = Math.Min(rawHp, st.Spec.MaxHpDrainPerSecond);
                var hpDrain = Math.Max(1, (int)Math.Round(rawHp));
                var minFloor = Math.Max(1, st.Spec.MinHpFloor);
                if (actor.Hp - hpDrain < minFloor)
                {
                    toDeactivate ??= [];
                    toDeactivate.Add((st.SkillId, "desativada (vida no limite minimo)"));
                    continue;
                }
                actor.Hp -= hpDrain;
                vitalsDirty = true;
            }
        }

        if (toDeactivate is not null)
        {
            foreach (var (sid, reason) in toDeactivate)
                DeactivateSustainedToggle(actor, sid, reason, content, outbox, applyOffCooldown: true);
        }

        if (actor.ActiveSustainedToggles.Count > 0)
            RecomputeSustainedToggleEffects(actor);

        if (vitalsDirty && IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(
                    actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource,
                    null, 0, null, 0)));
        }
    }

    private double GetActiveSustainedEmpowerBonus(LiveActorState actor, string skillId)
    {
        if (string.IsNullOrWhiteSpace(skillId))
            return 1.0;

        var bonus = 0.0;
        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            if (st.Spec.EmpowerSkillTagBonus > 0 &&
                !string.IsNullOrWhiteSpace(st.Spec.EmpowerSkillIdPrefix) &&
                skillId.StartsWith(st.Spec.EmpowerSkillIdPrefix, StringComparison.OrdinalIgnoreCase))
            {
                bonus += st.Spec.EmpowerSkillTagBonus;
            }
        }
        // Raio Puro de Yuta ganha +45% quando Rika (passiva ou toggle) está manifestada em campo!
        if (skillId.StartsWith("espelho_raio_puro", StringComparison.OrdinalIgnoreCase) &&
            _actors.Values.Any(a => a.IsSummon && a.IsRikaToggleGuardian && a.OwnerEntityId == actor.EntityId && a.Hp > 0))
        {
            bonus += 0.45;
        }
        return 1.0 + bonus;
    }

    /// <summary>
    /// Executa todos os passos coreográficos de anime quando a skill (instantânea ou pós-canalização) dispara.
    /// </summary>
    private void ExecuteAnimeChoreographyOnCast(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        IReadOnlyList<TileCoord> affectedTiles,
        IReadOnlyList<LiveActorState> hitTargets,
        bool isOffensive,
        double potencyAmplifier,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var ch = skill.Choreography;
        if (ch is null)
            return;

        potencyAmplifier *= GetActiveSustainedEmpowerBonus(actor, skill.Id);

        // 1. Ativa aura persistente / forma / estado (Infinito, Godspeed, Zona, Voto Absoluto)
        if (ch.PersistentAura is { } aura)
            ApplyAnimePersistentAura(actor, casterBody, aura, outbox);

        if (ch.Steps is null || ch.Steps.Count == 0)
            return;

        var targetTile = cast.CrosshairTile
            ?? (primaryTarget is not null ? _grid.GetEntity(primaryTarget.EntityId)?.Position : null)
            ?? (affectedTiles.Count > 0 ? affectedTiles[^1] : casterBody.Position);

        var (fdx, fdy) = casterBody.Facing.ToDelta();
        var aimDx = targetTile.X - casterBody.Position.X;
        var aimDy = targetTile.Y - casterBody.Position.Y;
        var rotRad = (aimDx != 0 || aimDy != 0)
            ? MathF.Atan2(aimDy, aimDx)
            : MathF.Atan2(fdy, fdx);

        foreach (var step in ch.Steps)
        {
            if (step.HitstopMs > 0 || step.FlashMode != ScreenFlashMode.None || step.CameraShakePx > 0)
            {
                BroadcastToAoiPlayers(
                    targetTile,
                    new CinematicImpactEventPacket(
                        targetTile,
                        step.HitstopMs,
                        step.FlashMode,
                        step.FlashDurationMs,
                        step.CameraShakePx,
                        step.CameraShakeDurationMs),
                    outbox);
            }

            if (step.HealSelfPotency > 0 && actor.Hp > 0)
            {
                var healAmt = Math.Max(15, (int)Math.Round(actor.MaxHp * 0.14 * step.HealSelfPotency * potencyAmplifier));
                var restored = Math.Min(healAmt, Math.Max(0, actor.MaxHp - actor.Hp));
                if (restored > 0)
                {
                    actor.Hp += restored;
                    BroadcastToAoiPlayers(
                        casterBody.Position,
                        new CombatHitEventPacket(actor.EntityId, actor.EntityId, casterBody.Position, restored, IsHeal: true, IsCritical: false, (byte)step.Element, actor.Hp, actor.MaxHp),
                        outbox);
                }
                if (step.CleanseDebuffs)
                {
                    if (actor.HasAbsoluteSentence(CurrentTick))
                    {
                        if (IsHumanPlayer(actor))
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "INCURAVEL! A Sentenca Absoluta nao pode ser purificada.")));
                    }
                    else
                    {
                        actor.MovementLockedUntilTick = 0;
                        if (actor.ActiveSpeedEffectMultiplier < 1.0)
                        {
                            actor.ActiveSpeedEffectMultiplier = 1.0;
                            actor.ActiveSpeedEffectUntilTick = 0;
                        }
                        actor.ActiveDots.Clear();
                    }
                }
                if (IsHumanPlayer(actor))
                {
                    outbox.Add(new OutboundEnvelope(
                        actor.EntityId,
                        new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
                }
            }

            switch (step.Kind)
            {
                case ChoreographyStepKind.ToggleAsymptoticBarrier:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(2000, step.DurationMs));
                    if (CurrentTick < actor.InfinityBarrierUntilTick && actor.InfinityBarrierUntilTick - CurrentTick > 40)
                    {
                        actor.InfinityBarrierUntilTick = 0;
                        actor.ActivePersistentAuraUntilTick = 0;
                    }
                    else
                    {
                        actor.InfinityBarrierUntilTick = CurrentTick + durTicks;
                        actor.InfinityEnergyDrainPerSec = ch.PersistentAura?.EnergyDrainPerSecond ?? 2;
                        actor.ActivePersistentAuraAssetId = step.VfxAssetId ?? "vfx_infinity_dome";
                        actor.ActivePersistentAuraUntilTick = CurrentTick + durTicks;
                    }
                    BroadcastActorAuraAndChannelState(actor, casterBody.Position, outbox);
                    break;
                }

                case ChoreographyStepKind.ContinuousGravityVortex:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(500, step.DurationMs));
                    var intTicks = Math.Max((ushort)2, SimClock.MsToTicks(Math.Max(150, step.IntervalMs)));
                    _animeVortices.Add(new ActiveAnimeGravityVortex
                    {
                        CasterEntityId = actor.EntityId,
                        SkillId = skill.Id,
                        Step = step,
                        CenterTile = targetTile,
                        NextPulseTick = CurrentTick + 1,
                        ExpiresAtTick = CurrentTick + durTicks,
                        PulseIntervalTicks = intTicks,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    EmitCinematicVfx(skill.Id, step, targetTile, targetTile, 0, durTicks, 0f, outbox);
                    break;
                }

                case ChoreographyStepKind.ConvergeOrbs:
                {
                    var front = new TileCoord(casterBody.Position.X + fdx, casterBody.Position.Y + fdy, casterBody.Position.Z);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, front, actor.EntityId, SimClock.MsToTicks(Math.Max(200, step.DurationMs)), rotRad, outbox);
                    break;
                }

                case ChoreographyStepKind.MovingWaveProjectile:
                {
                    var dirX = Math.Sign(aimDx);
                    var dirY = Math.Sign(aimDy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (fdx, fdy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (0, 1);

                    var stepInt = Math.Max((ushort)1, SimClock.MsToTicks(Math.Max(50, step.IntervalMs)));
                    var startTile = new TileCoord(casterBody.Position.X + dirX, casterBody.Position.Y + dirY, casterBody.Position.Z);
                    _animeMovingOrbs.Add(new ActiveAnimeMovingOrb
                    {
                        CasterEntityId = actor.EntityId,
                        SkillId = skill.Id,
                        Step = step,
                        CurrentTile = startTile,
                        DirX = dirX,
                        DirY = dirY,
                        RemainingSteps = Math.Clamp(step.DistanceSqm, 1, 14),
                        NextStepTick = CurrentTick,
                        StepIntervalTicks = stepInt,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    break;
                }

                case ChoreographyStepKind.WallSlamKnockback:
                {
                    var beamEnd = new TileCoord(
                        casterBody.Position.X + (fdx * Math.Max(1, step.DistanceSqm)),
                        casterBody.Position.Y + (fdy * Math.Max(1, step.DistanceSqm)),
                        casterBody.Position.Z);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, beamEnd, 0, SimClock.MsToTicks(Math.Max(300, step.DurationMs)), rotRad, outbox);

                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        ApplyWallSlamKnockbackToVictim(actor, casterBody, victim, step, potencyAmplifier, outbox);
                    break;
                }

                case ChoreographyStepKind.DirectionalSlashFan:
                {
                    if (step.DestroysTemporaryWalls)
                    {
                        foreach (var tile in affectedTiles)
                            DestroyTemporaryWallAtTile(tile, outbox);
                    }
                    if (step.BypassesShields && step.PotencyMultiplier > 0)
                    {
                        var pierceDmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                        foreach (var v in hitTargets.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                        {
                            ApplyDamage(actor, v, pierceDmg, step.Element, outbox, allowParry: false, bypassShieldsOverride: true);
                            if (step.KnockbackSqm > 0 && v.Hp > 0)
                                PushAwayFromCenter(v, casterBody.Position, step.KnockbackSqm, outbox);
                        }
                    }
                    var endTile = affectedTiles.Count > 0 ? affectedTiles[^1] : new TileCoord(casterBody.Position.X + fdx * 3, casterBody.Position.Y + fdy * 3, casterBody.Position.Z);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, endTile, 0, SimClock.MsToTicks(Math.Max(250, step.DurationMs)), rotRad, outbox);
                    break;
                }

                case ChoreographyStepKind.RapidMultiHitWeb:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is null) break;
                    var tPos = _grid.GetEntity(target.EntityId)?.Position ?? targetTile;
                    var intTicks = Math.Max((ushort)1, SimClock.MsToTicks(Math.Max(50, step.IntervalMs)));
                    _animeRapidSequences.Add(new ActiveAnimeRapidSequence
                    {
                        CasterEntityId = actor.EntityId,
                        TargetEntityId = target.EntityId,
                        FallbackTile = tPos,
                        Facing = casterBody.Facing,
                        SkillId = skill.Id,
                        Step = step,
                        RemainingHits = Math.Clamp(step.HitCount, 1, 8),
                        NextHitTick = CurrentTick,
                        IntervalTicks = intTicks,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    break;
                }

                case ChoreographyStepKind.DomainSynergyDetonation:
                {
                    // Fuga (Fornalha): dispara flecha de fogo até o alvo; se o conjurador tiver Santuário ativo, detona TODO o Domínio!
                    var activeSynergyDom = !string.IsNullOrWhiteSpace(step.SynergyDomainThemeId)
                        ? _animeDomains.FirstOrDefault(d =>
                            d.OwnerEntityId == actor.EntityId &&
                            CurrentTick < d.ExpiresAtTick &&
                            string.Equals(d.Spec.DomainThemeId, step.SynergyDomainThemeId, StringComparison.Ordinal))
                        : null;

                    if (!string.IsNullOrWhiteSpace(step.SecondaryVfxAssetId))
                    {
                        BroadcastToAoiPlayers(
                            casterBody.Position,
                            new SkillCinematicVfxPacket(
                                skill.Id,
                                step.SecondaryVfxAssetId,
                                null,
                                VfxAnchorMode.DirectionalBeam,
                                VfxBlendMode.Additive,
                                casterBody.Position,
                                activeSynergyDom?.Center ?? targetTile,
                                0,
                                2.8f,
                                6,
                                rotRad),
                            outbox);
                    }

                    var blastCenter = activeSynergyDom?.Center ?? targetTile;
                    var blastRadius = activeSynergyDom is not null
                        ? activeSynergyDom.EffectiveRadiusSqm
                        : ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 6), maxRadius: 11);
                    var blastScale = activeSynergyDom is not null
                        ? Math.Max(7.5f, blastRadius * 1.4f)
                        : ScaleAreaVfxTiles(actor, step.WorldScaleTiles);
                    var bonusMult = activeSynergyDom is not null ? 1.85 : 1.0;

                    BroadcastToAoiPlayers(
                        blastCenter,
                        new SkillCinematicVfxPacket(
                            skill.Id,
                            step.VfxAssetId ?? "vfx_fuga_thermobaric_pillar",
                            null,
                            VfxAnchorMode.CenterpieceWorld,
                            VfxBlendMode.Additive,
                            blastCenter,
                            blastCenter,
                            0,
                            blastScale,
                            SimClock.MsToTicks(Math.Max(600, step.DurationMs))),
                        outbox);

                    var blastTiles = ActiveSpatialDomain.GetCircularAreaTiles(blastCenter, blastRadius);
                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, blastTiles, isOffensive, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * bonusMult * potencyAmplifier);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox, allowParry: false, isDomainSureHit: activeSynergyDom is not null);
                        if (step.KnockbackSqm > 0 && v.Hp > 0)
                            PushAwayFromCenter(v, blastCenter, step.KnockbackSqm, outbox);
                    }
                    if (step.DestroysTemporaryWalls)
                    {
                        foreach (var bt in blastTiles)
                            DestroyTemporaryWallAtTile(bt, outbox);
                    }
                    break;
                }

                case ChoreographyStepKind.ExpandAnimeDomain when ch.DomainBehavior is { } domSpec:
                {
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(2000, domSpec.DurationMs)));
                    var intTicks = Math.Max((ushort)3, SimClock.MsToTicks(Math.Max(150, domSpec.TickIntervalMs)));
                    // Santuário Malevolente do Sukuna: Domínio de Barreira Aberta (raio maior +25% escala de Área até 14 SQMs, e NÃO impede ninguém de entrar ou sair!)
                    var isOpenBarrier = string.Equals(domSpec.DomainThemeId, "malevolent_shrine", StringComparison.OrdinalIgnoreCase)
                                     || string.Equals(skill.Id, "santuario_dominio_altar", StringComparison.Ordinal);
                    var effRadius = isOpenBarrier
                        ? ScaleAreaRadius(actor, Math.Clamp(domSpec.RadiusSqm, 2, 10), maxRadius: 14, areaBonusScale: 1.25)
                        : ScaleAreaRadius(actor, Math.Clamp(domSpec.RadiusSqm, 2, 10), maxRadius: 12);
                    _animeDomains.RemoveAll(d => d.OwnerEntityId == actor.EntityId);
                    _animeDomains.Add(new ActiveAnimeDomainState
                    {
                        OwnerEntityId = actor.EntityId,
                        SkillId = skill.Id,
                        Spec = domSpec,
                        Center = casterBody.Position,
                        EffectiveRadiusSqm = effRadius,
                        IsOpenBarrier = isOpenBarrier,
                        StartedTick = CurrentTick,
                        NextBehaviorTick = CurrentTick + 1,
                        ExpiresAtTick = CurrentTick + durTicks,
                        TotalDurationTicks = (ushort)Math.Min(ushort.MaxValue, durTicks),
                        PotencyAmplifier = potencyAmplifier
                    });
                    if (string.Equals(domSpec.DomainThemeId, "ChimeraShadowGarden", StringComparison.Ordinal))
                    {
                        DespawnSummonsBoundToDomain(actor.EntityId, skill.Id, outbox);
                        SummonAllTenShadowsForDomain(actor, casterBody.Position, domSpec.DurationMs, CurrentTick + durTicks, skill.Id, outbox);
                    }
                    BroadcastActiveDomainsSnapshot(casterBody.Position, outbox);
                    break;
                }

                case ChoreographyStepKind.DelayedBodyExplosion:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is null) break;
                    var delayTicks = Math.Max((ushort)2, SimClock.MsToTicks(Math.Max(150, step.DelayMs)));
                    _animeDelayedBlasts.Add(new ActiveAnimeDelayedBodyBlast
                    {
                        CasterEntityId = actor.EntityId,
                        TargetEntityId = target.EntityId,
                        SkillId = skill.Id,
                        Step = step,
                        DetonateAtTick = CurrentTick + delayTicks,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    break;
                }

                case ChoreographyStepKind.BlackFlashImpact:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is not null && _grid.GetEntity(target.EntityId) is { } tBody)
                    {
                        TryDashAdjacentToTarget(actor, casterBody, tBody.Position, outbox);
                        EmitCinematicVfx(skill.Id, step, tBody.Position, tBody.Position, target.EntityId, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), rotRad, outbox);
                        // Black Flash (Kokusen): Crítico garantido usando Dano Crítico do jogador + 50% bônus extra!
                        var bfDmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                        ApplyDamage(actor, target, bfDmg, step.Element, outbox, allowParry: false, forceCritical: true, bonusCritDamage: 0.50);
                        if (target.Hp > 0)
                            ApplyWallSlamKnockbackToVictim(actor, casterBody, target, step, potencyAmplifier, outbox);
                    }
                    else
                    {
                        EmitCinematicVfx(skill.Id, step, targetTile, targetTile, 0, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), rotRad, outbox);
                    }
                    break;
                }

                case ChoreographyStepKind.DebrisLeapSmash:
                {
                    TryLeapNearTile(actor, casterBody, targetTile, outbox);
                    var landPos = _grid.GetEntity(actor.EntityId)?.Position ?? targetTile;
                    EmitCinematicVfx(skill.Id, step, landPos, landPos, 0, SimClock.MsToTicks(Math.Max(350, step.DurationMs)), 0f, outbox, ScaleAreaVfxTiles(actor, step.WorldScaleTiles));
                    var ring = ActiveSpatialDomain.GetCircularAreaTiles(landPos, ScaleAreaRadius(actor, Math.Max(1, step.RadiusSqm), maxRadius: 8));
                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, ring, isOffensive, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox);
                        if (step.KnockbackSqm > 0 && v.Hp > 0)
                            PushAwayFromCenter(v, landPos, step.KnockbackSqm, outbox);
                    }
                    if (step.DestroysTemporaryWalls)
                    {
                        foreach (var rt in ring)
                            DestroyTemporaryWallAtTile(rt, outbox);
                    }
                    break;
                }

                case ChoreographyStepKind.SacrificeVowTransformation:
                {
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, actor.EntityId, SimClock.MsToTicks(1600), 0f, outbox, ScaleAreaVfxTiles(actor, step.WorldScaleTiles));
                    var ring = ActiveSpatialDomain.GetCircularAreaTiles(casterBody.Position, ScaleAreaRadius(actor, Math.Max(1, step.RadiusSqm), maxRadius: 8));
                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, ring, isOffensive: true, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox);
                        PushAwayFromCenter(v, casterBody.Position, Math.Max(2, step.KnockbackSqm), outbox);
                    }
                    break;
                }

                case ChoreographyStepKind.LightningDashPalm:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is not null && _grid.GetEntity(target.EntityId) is { } tBody)
                    {
                        TryDashAdjacentToTarget(actor, casterBody, tBody.Position, outbox);
                        EmitCinematicVfx(skill.Id, step, tBody.Position, tBody.Position, target.EntityId, SimClock.MsToTicks(Math.Max(250, step.DurationMs)), rotRad, outbox);
                        if (step.StunDurationMs > 0)
                            ApplyAnimeStun(target, step.StunDurationMs, actor);
                    }
                    break;
                }

                case ChoreographyStepKind.SkyDropStrike:
                {
                    EmitCinematicVfx(skill.Id, step, targetTile, targetTile, 0, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), 0f, outbox, ScaleAreaVfxTiles(actor, step.WorldScaleTiles));
                    var strikeTiles = ActiveSpatialDomain.GetCircularAreaTiles(targetTile, ScaleAreaRadius(actor, Math.Max(1, step.RadiusSqm), maxRadius: 8));
                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, strikeTiles, isOffensive, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox);
                        if (step.StunDurationMs > 0 && v.Hp > 0)
                            ApplyAnimeStun(v, step.StunDurationMs, actor);
                    }
                    break;
                }

                case ChoreographyStepKind.ToggleGodspeedWhirlwind:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(2000, step.DurationMs));
                    actor.GodspeedUntilTick = CurrentTick + durTicks;
                    actor.GodspeedCounterVfxAssetId = step.SecondaryVfxAssetId ?? "vfx_whirlwind_counter";
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, actor.EntityId, 14, 0f, outbox);
                    BroadcastActorAuraAndChannelState(actor, casterBody.Position, outbox);
                    break;
                }

                case ChoreographyStepKind.ElasticTetherAttachOrYank when ch.TetherBehavior is { } tb:
                {
                    var existing = _animeTethers.FirstOrDefault(t => t.SourceEntityId == actor.EntityId && CurrentTick < t.ExpiresAtTick);
                    if (existing is not null && _actors.TryGetValue(existing.TargetEntityId, out var tethered) && tethered.Hp > 0 &&
                        _grid.GetEntity(tethered.EntityId) is { } tbBody && tbBody.Position.IsSameFloor(casterBody.Position))
                    {
                        // 2º USO: CONTRAI O ELÁSTICO VIOLENTAMENTE PUXANDO O INIMIGO ATÉ O CONJURADOR!
                        _animeTethers.Remove(existing);
                        var pullDx = Math.Sign(casterBody.Position.X - tbBody.Position.X);
                        var pullDy = Math.Sign(casterBody.Position.Y - tbBody.Position.Y);
                        var dist = Math.Max(1, casterBody.Position.ChebyshevDistance2D(tbBody.Position) - 1);
                        var slammed = DisplaceEntityWithWallSlamCheck(tethered, (pullDx, pullDy), dist, outbox);
                        var dmg = ComputeChoreoDamage(actor, tb.YankPotencyMultiplier * potencyAmplifier * (slammed ? 1.35 : 1.0));
                        ApplyDamage(actor, tethered, dmg, step.Element, outbox);
                        if (tb.YankWallSlamStunMs > 0 && tethered.Hp > 0)
                            ApplyAnimeStun(tethered, tb.YankWallSlamStunMs, actor);
                        var newPos = _grid.GetEntity(tethered.EntityId)?.Position ?? tbBody.Position;
                        EmitCinematicVfx(skill.Id, step, newPos, newPos, tethered.EntityId, 10, 0f, outbox);
                        BroadcastActiveTethersSnapshot(casterBody.Position, outbox);
                    }
                    else
                    {
                        // 1º USO: FIXA O FIO ELÁSTICO ROSA NO ALVO (duração escala com Tempo Buff/Debuff × Tenacidade)!
                        var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                        if (target is not null && _grid.GetEntity(target.EntityId) is { } tBody)
                        {
                            var tetherTicks = ComputeDebuffTicks(actor, target, SimClock.MsToTicks(Math.Max(2000, tb.DurationMs)));
                            _animeTethers.RemoveAll(t => t.SourceEntityId == actor.EntityId);
                            _animeTethers.Add(new ActiveAnimeTetherState
                            {
                                SourceEntityId = actor.EntityId,
                                TargetEntityId = target.EntityId,
                                FallbackTile = tBody.Position,
                                Spec = tb,
                                ExpiresAtTick = CurrentTick + tetherTicks
                            });
                            EmitCinematicVfx(skill.Id, step, tBody.Position, tBody.Position, target.EntityId, 10, 0f, outbox);
                            BroadcastActiveTethersSnapshot(casterBody.Position, outbox);
                        }
                    }
                    break;
                }

                case ChoreographyStepKind.RapidCardVolley:
                {
                    var intTicks = Math.Max((ushort)1, SimClock.MsToTicks(Math.Max(50, step.IntervalMs)));
                    var cardCount = Math.Clamp(step.HitCount, 1, 6);
                    var luck = GetEffectiveLuckBonus(actor);
                    if (luck > 0.0 && _rng.NextDouble01() < Math.Min(0.50, luck))
                    {
                        cardCount++;
                        if (IsHumanPlayer(actor))
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "As na manga! Sorte concedeu +1 carta extra na Rajada!")));
                    }
                    _animeRapidSequences.Add(new ActiveAnimeRapidSequence
                    {
                        CasterEntityId = actor.EntityId,
                        TargetEntityId = primaryTarget?.EntityId ?? 0,
                        FallbackTile = targetTile,
                        Facing = casterBody.Facing,
                        SkillId = skill.Id,
                        Step = step,
                        RemainingHits = cardCount,
                        NextHitTick = CurrentTick,
                        IntervalTicks = intTicks,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    break;
                }

                case ChoreographyStepKind.DecoyStealthSwap:
                {
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(1000, step.DurationMs)));
                    actor.TrueStealthUntilTick = Math.Max(actor.TrueStealthUntilTick, CurrentTick + durTicks);
                    _animeDecoys.Add(new ActiveAnimeDecoyState
                    {
                        OwnerEntityId = actor.EntityId,
                        Position = casterBody.Position,
                        Step = step,
                        ExpiresAtTick = CurrentTick + durTicks,
                        PotencyAmplifier = potencyAmplifier
                    });
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, 0, (ushort)Math.Min(ushort.MaxValue, durTicks), 0f, outbox);
                    break;
                }

                case ChoreographyStepKind.AbsorbCurseOrb:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    var fxTile = target is not null ? (_grid.GetEntity(target.EntityId)?.Position ?? targetTile) : targetTile;
                    EmitCinematicVfx(skill.Id, step, fxTile, casterBody.Position, target?.EntityId ?? actor.EntityId, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), rotRad, outbox);
                    if (target is null || target.Hp <= 0)
                        break;

                    var canCaptureTarget = target.IsMonster && !target.IsSummon && !target.IsNpc && !target.IsTrainingDummy && !target.IsRitualTrialEntity;
                    var isTwoGradesBelow = canCaptureTarget && actor.Level >= target.Level + 10;
                    var hpPctBefore = target.MaxHp > 0 ? (target.Hp * 100L) / target.MaxHp : 100L;

                    if (canCaptureTarget && (isTwoGradesBelow || hpPctBefore <= 40L))
                    {
                        CaptureWildMonsterIntoVault(actor, target, content, outbox);
                        break;
                    }

                    // Enfraquece o alvo; se o golpe levar o monstro a <= 40% HP (ou fatal), absorve imediatamente sem matar!
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                    if (canCaptureTarget && target.Hp - dmg <= Math.Max(1, (int)Math.Round(target.MaxHp * 0.40)))
                    {
                        CaptureWildMonsterIntoVault(actor, target, content, outbox);
                        break;
                    }

                    ApplyDamage(actor, target, dmg, step.Element, outbox);
                    if (canCaptureTarget && target.Hp > 0 && IsHumanPlayer(actor))
                    {
                        var pctAfter = target.MaxHp > 0 ? (target.Hp * 100L) / target.MaxHp : 100L;
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"{target.Name} resistiu ({pctAfter}% HP). Enfraqueca ate 40% HP (ou seja 10 niveis acima) para capturar!")));
                    }
                    break;
                }

                case ChoreographyStepKind.SummonCapturedSpirit:
                {
                    var spawnOrigin = targetTile.IsSameFloor(casterBody.Position) && casterBody.Position.ChebyshevDistance2D(targetTile) <= 6
                        ? targetTile
                        : casterBody.Position;
                    var deployedIds = GetDeployedCapturedSpiritIds(actor.EntityId);
                    var nextSpirit = actor.CapturedSpirits
                        .Where(s => !deployedIds.Contains(s.SpiritId))
                        .OrderByDescending(s => s.Level)
                        .ThenByDescending(s => s.MaxHp)
                        .FirstOrDefault();

                    if (nextSpirit is null)
                    {
                        if (IsHumanPlayer(actor))
                        {
                            var msg = actor.CapturedSpirits.Count == 0
                                ? "Acervo vazio: enfraqueca um monstro (<=40% HP) e use Esfera de Absorcao para captura-lo!"
                                : $"Todas as suas {actor.CapturedSpirits.Count} maldicoes capturadas ja estao invocadas em campo!";
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, msg)));
                        }
                        break;
                    }

                    SpawnCapturedSpiritSummon(actor, nextSpirit, spawnOrigin, outbox);
                    EmitCinematicVfx(skill.Id, step, spawnOrigin, spawnOrigin, actor.EntityId, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), 0f, outbox);
                    if (IsHumanPlayer(actor))
                    {
                        var nowDeployed = deployedIds.Count + 1;
                        var remainingReserve = Math.Max(0, actor.CapturedSpirits.Count - nowDeployed);
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Invocada: {nextSpirit.DisplayName} (Nv.{nextSpirit.Level}, {nextSpirit.SkillIds.Count} skill(s)) | Em campo: {nowDeployed} | Reserva: {remainingReserve}.")));
                    }
                    break;
                }

                case ChoreographyStepKind.DeployOrRecallCapturedArmy:
                {
                    var spawnOrigin = targetTile.IsSameFloor(casterBody.Position) && casterBody.Position.ChebyshevDistance2D(targetTile) <= 6
                        ? targetTile
                        : casterBody.Position;
                    var deployedIds = GetDeployedCapturedSpiritIds(actor.EntityId);
                    var reserve = actor.CapturedSpirits
                        .Where(s => !deployedIds.Contains(s.SpiritId))
                        .OrderByDescending(s => s.Level)
                        .ThenByDescending(s => s.MaxHp)
                        .ToList();

                    if (reserve.Count > 0)
                    {
                        // Invoca TODAS as maldições da reserva ao mesmo tempo — SEM LIMITE!
                        for (var i = 0; i < reserve.Count; i++)
                        {
                            var ring = 1 + (i / 8);
                            var angle = (i % 8) * (Math.PI / 4.0);
                            var ox = (int)Math.Round(Math.Cos(angle) * ring);
                            var oy = (int)Math.Round(Math.Sin(angle) * ring);
                            var desired = new TileCoord(spawnOrigin.X + ox, spawnOrigin.Y + oy, spawnOrigin.Z);
                            SpawnCapturedSpiritSummon(actor, reserve[i], desired, outbox);
                        }
                        EmitCinematicVfx(skill.Id, step, spawnOrigin, spawnOrigin, actor.EntityId, SimClock.MsToTicks(Math.Max(600, step.DurationMs)), 0f, outbox);
                        if (IsHumanPlayer(actor))
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Desfile Noturno: {reserve.Count} maldicao(oes) capturada(s) liberada(s)! Total em campo: {deployedIds.Count + reserve.Count}.")));
                    }
                    else if (deployedIds.Count > 0)
                    {
                        // Todas já estão em campo -> recolhe todas as sobreviventes de volta ao Acervo preservando o HP atual!
                        var recalled = RecallAllCapturedSpirits(actor, outbox);
                        EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, actor.EntityId, SimClock.MsToTicks(450), 0f, outbox);
                        if (IsHumanPlayer(actor))
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Acervo Espiritual: {recalled} maldicao(oes) recolhida(s) de volta para a reserva.")));
                    }
                    else if (IsHumanPlayer(actor))
                    {
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Acervo vazio: enfraqueca um monstro (<=40% HP) e use Esfera de Absorcao para captura-lo!")));
                    }
                    break;
                }

                case ChoreographyStepKind.ConsumeStockpileSpiralBeam:
                {
                    // Uzumaki: sacrifica permanentemente TODAS as maldições capturadas atualmente em campo (+ outras invocações/cargas) escalando sem teto artificial
                    // E absorve temporariamente (20s) a soma de TODOS os 18 atributos e status das criaturas sacrificadas!
                    var ownedSummons = _actors.Values.Where(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0).ToList();
                    var consumedSummons = ownedSummons.Count;
                    var sacrificedLevelSum = 0;
                    var summedMaxHp = 0;
                    var summedMaxResource = 0;
                    var summedAtk = 0;
                    var summedDef = 0;
                    var summedMagicDef = 0;
                    var summedMight = 0;
                    var summedAgility = 0;
                    var summedCrit = 0.0;
                    var summedCritDmg = 0.0;
                    var summedDmgMult = 0.0;
                    var summedCdrMs = 0;
                    var summedCdrRatio = 0.0;
                    var summedEnergyRegen = 0;
                    var summedHpRegen = 0;
                    var summedAttackSpeed = 0.0;
                    var summedLifesteal = 0.0;
                    var summedTenacity = 0.0;
                    var summedPen = 0.0;
                    var summedSummonPower = 0.0;
                    var summedEvasion = 0.0;
                    var summedStatusDuration = 0.0;
                    var summedStatusPotency = 0.0;
                    var summedSummonDuration = 0.0;
                    var summedAreaSize = 0.0;
                    var summedSkillReset = 0.0;
                    var summedLuck = 0.0;
                    foreach (var sum in ownedSummons)
                    {
                        var lv = Math.Max(1, sum.Level);
                        sacrificedLevelSum += lv;
                        summedMaxHp += Math.Max(0, sum.MaxHp);
                        summedMaxResource += Math.Max(0, sum.MaxPrimaryResource);
                        summedAtk += Math.Max(0, sum.BaseAttackPower);
                        summedDef += Math.Max(0, sum.BaseDefense);
                        summedMagicDef += sum.BaseMagicDefense > 0 ? sum.BaseMagicDefense : Math.Max(0, (int)Math.Round(sum.BaseDefense * 0.85));
                        summedMight += sum.Might > 0 ? sum.Might : Math.Max(2, sum.BaseAttackPower / 4);
                        summedAgility += sum.Agility > 0 ? sum.Agility : Math.Max(2, (lv / 2) + 2);
                        summedCrit += sum.AttributeCritChanceBonus > 0 ? sum.AttributeCritChanceBonus : Math.Min(0.05, 0.01 + (lv * 0.001));
                        summedCritDmg += sum.AttributeCritDamageBonus > 0 ? sum.AttributeCritDamageBonus : Math.Min(0.20, 0.05 + (lv * 0.003));
                        summedDmgMult += sum.AttributeDamageMultiplierBonus > 0 ? sum.AttributeDamageMultiplierBonus : Math.Min(0.12, 0.02 + (lv * 0.002));
                        summedCdrMs += sum.AttributeCooldownReductionMs > 0 ? sum.AttributeCooldownReductionMs : Math.Min(250, 30 + (lv * 5));
                        summedCdrRatio += sum.AttributeCooldownReductionRatio > 0 ? sum.AttributeCooldownReductionRatio : Math.Min(0.06, 0.015 + (lv * 0.001));
                        summedEnergyRegen += sum.AttributeEnergyRegenBonus > 0 ? sum.AttributeEnergyRegenBonus : Math.Max(2, 1 + (lv / 4));
                        summedHpRegen += sum.AttributeHpRegenBonus > 0 ? sum.AttributeHpRegenBonus : Math.Max(2, 1 + (lv / 3));
                        summedAttackSpeed += sum.AttributeAttackSpeedBonus > 0 ? sum.AttributeAttackSpeedBonus : Math.Min(0.18, 0.04 + (lv * 0.002));
                        summedLifesteal += sum.AttributeLifestealRatio > 0 ? sum.AttributeLifestealRatio : Math.Min(0.04, 0.01 + (lv * 0.0008));
                        summedTenacity += sum.AttributeTenacityRatio > 0 ? sum.AttributeTenacityRatio : Math.Min(0.08, 0.02 + (lv * 0.001));
                        summedPen += sum.AttributeDefensePenetrationRatio > 0 ? sum.AttributeDefensePenetrationRatio : Math.Min(0.08, 0.02 + (lv * 0.001));
                        summedSummonPower += sum.AttributeSummonPowerBonus > 0 ? sum.AttributeSummonPowerBonus : Math.Min(0.10, 0.03 + (lv * 0.002));
                        summedEvasion += sum.AttributeEvasionChance > 0 ? sum.AttributeEvasionChance : Math.Min(0.04, 0.01 + (lv * 0.0008));
                        summedStatusDuration += sum.AttributeStatusDurationBonus > 0 ? sum.AttributeStatusDurationBonus : Math.Min(0.10, 0.02 + (lv * 0.0015));
                        summedStatusPotency += sum.AttributeStatusPotencyBonus > 0 ? sum.AttributeStatusPotencyBonus : Math.Min(0.10, 0.02 + (lv * 0.0015));
                        summedSummonDuration += sum.AttributeSummonDurationBonus > 0 ? sum.AttributeSummonDurationBonus : Math.Min(0.12, 0.03 + (lv * 0.002));
                        summedAreaSize += sum.AttributeAreaSizeBonus > 0 ? sum.AttributeAreaSizeBonus : Math.Min(0.08, 0.02 + (lv * 0.001));
                        summedSkillReset += sum.AttributeSkillResetChance > 0 ? sum.AttributeSkillResetChance : Math.Min(0.03, 0.008 + (lv * 0.0005));
                        summedLuck += sum.AttributeLuckBonus > 0 ? sum.AttributeLuckBonus : Math.Min(0.05, 0.012 + (lv * 0.0008));
                        if (!string.IsNullOrEmpty(sum.CapturedSpiritId))
                            actor.CapturedSpirits.RemoveAll(s => string.Equals(s.SpiritId, sum.CapturedSpiritId, StringComparison.Ordinal));
                        DespawnActor(sum.EntityId, outbox);
                    }

                    if (consumedSummons > 0)
                    {
                        actor.UzumakiAbsorbedMaxHpBonus = summedMaxHp;
                        actor.UzumakiAbsorbedMaxResourceBonus = summedMaxResource;
                        actor.UzumakiAbsorbedAttackBonus = summedAtk;
                        actor.UzumakiAbsorbedDefenseBonus = summedDef;
                        actor.UzumakiAbsorbedMagicDefenseBonus = summedMagicDef;
                        actor.UzumakiAbsorbedMightBonus = summedMight;
                        actor.UzumakiAbsorbedAgilityBonus = summedAgility;
                        actor.UzumakiAbsorbedCritBonus = Math.Min(0.45, summedCrit);
                        actor.UzumakiAbsorbedCritDamageBonus = Math.Min(1.50, summedCritDmg);
                        actor.UzumakiAbsorbedDamageMultBonus = Math.Min(1.50, summedDmgMult);
                        actor.UzumakiAbsorbedCooldownReductionMs = Math.Min(2500, summedCdrMs);
                        actor.UzumakiAbsorbedCooldownReductionRatio = Math.Min(0.40, summedCdrRatio);
                        actor.UzumakiAbsorbedEnergyRegenBonus = Math.Min(60, summedEnergyRegen);
                        actor.UzumakiAbsorbedHpRegenBonus = Math.Min(120, summedHpRegen);
                        actor.UzumakiAbsorbedAttackSpeedBonus = Math.Min(1.50, summedAttackSpeed);
                        actor.UzumakiAbsorbedLifestealRatio = Math.Min(0.25, summedLifesteal);
                        actor.UzumakiAbsorbedTenacityRatio = Math.Min(0.45, summedTenacity);
                        actor.UzumakiAbsorbedDefensePenetrationRatio = Math.Min(0.45, summedPen);
                        actor.UzumakiAbsorbedSummonPowerBonus = Math.Min(1.50, summedSummonPower);
                        actor.UzumakiAbsorbedEvasionChance = Math.Min(0.30, summedEvasion);
                        actor.UzumakiAbsorbedStatusDurationBonus = Math.Min(1.00, summedStatusDuration);
                        actor.UzumakiAbsorbedStatusPotencyBonus = Math.Min(1.00, summedStatusPotency);
                        actor.UzumakiAbsorbedSummonDurationBonus = Math.Min(1.20, summedSummonDuration);
                        actor.UzumakiAbsorbedAreaSizeBonus = Math.Min(0.60, summedAreaSize);
                        actor.UzumakiAbsorbedSkillResetChance = Math.Min(0.18, summedSkillReset);
                        actor.UzumakiAbsorbedLuckBonus = Math.Min(0.30, summedLuck);
                        actor.UzumakiStatsBuffUntilTick = CurrentTick + ComputeBuffTicks(actor, SimClock.MsToTicks(20_000));
                        ApplyAggregatedVocationAndTreeStats(actor, content);
                        actor.Hp = Math.Min(actor.MaxHp, actor.Hp + summedMaxHp);
                        actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + summedMaxResource);
                        if (IsHumanPlayer(actor))
                        {
                            SendInventorySync(actor, outbox);
                            EmitCharacterAttributesSync(actor, outbox);
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
                        }
                    }

                    var consumedStacks = actor.CurseStockpileStacks;
                    actor.CurseStockpileStacks = 0;
                    var totalFuel = consumedSummons + consumedStacks;
                    var scaleBonus = 1.0 + (totalFuel * 0.30) + (sacrificedLevelSum * 0.015);

                    var dist = Math.Clamp(step.DistanceSqm, 4, 10);
                    var dirX = Math.Sign(aimDx);
                    var dirY = Math.Sign(aimDy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (fdx, fdy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (0, 1);

                    var beamTiles = new List<TileCoord>();
                    var spiralBeamRadius = ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 2), maxRadius: 4);
                    for (var s = 1; s <= dist; s++)
                    {
                        var center = new TileCoord(casterBody.Position.X + (dirX * s), casterBody.Position.Y + (dirY * s), casterBody.Position.Z);
                        foreach (var bt in ActiveSpatialDomain.GetCircularAreaTiles(center, spiralBeamRadius))
                        {
                            if (!beamTiles.Contains(bt))
                                beamTiles.Add(bt);
                        }
                    }
                    var beamEnd = new TileCoord(casterBody.Position.X + (dirX * dist), casterBody.Position.Y + (dirY * dist), casterBody.Position.Z);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, beamEnd, 0, SimClock.MsToTicks(Math.Max(600, step.DurationMs)), rotRad, outbox, ScaleAreaVfxTiles(actor, step.WorldScaleTiles));

                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, beamTiles, isOffensive: true, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier * scaleBonus);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox, allowParry: false, bypassShieldsOverride: step.BypassesShields);
                        if (step.KnockbackSqm > 0 && v.Hp > 0)
                            DisplaceEntityWithWallSlamCheck(v, (dirX, dirY), step.KnockbackSqm, outbox);
                    }
                    if (IsHumanPlayer(actor) && totalFuel > 0)
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Espiral Maxima: {totalFuel} maldicao(oes) sacrificada(s) ({scaleBonus:0.00}x dano) | +{summedMaxHp} HP, +{summedMaxResource} MP, +{summedAtk} ATQ, +{summedDef} DEF, +{summedMight} FOR, +{summedAgility} AGI, +{(int)Math.Round(actor.UzumakiAbsorbedCritBonus * 100)}% CRIT por 20s!")));
                    break;
                }

                case ChoreographyStepKind.AdaptiveGuardianSummon:
                {
                    var count = Math.Clamp(step.SummonCount, 1, 5);
                    var durTicks = SimClock.MsToTicks(Math.Max(6000, step.DurationMs));
                    var spawnOrigin = targetTile.IsSameFloor(casterBody.Position) && casterBody.Position.ChebyshevDistance2D(targetTile) <= 5
                        ? targetTile
                        : casterBody.Position;
                    for (var si = 0; si < count; si++)
                    {
                        var summonId = AllocateEntityId();
                        var hpScale = step.AdaptiveGuardian ? 1.45 : (count > 1 ? 0.42 : 0.72);
                        var atkScale = step.AdaptiveGuardian ? 0.95 : (count > 1 ? 0.45 : 0.72);
                        var sum = new LiveActorState
                        {
                            EntityId = summonId,
                            CharacterId = $"sum_{summonId}",
                            Name = !string.IsNullOrWhiteSpace(step.SummonName) ? step.SummonName : content.Glossary.Resolve(skill.NameKey),
                            IsMonster = actor.IsMonster,
                            IsSummon = true,
                            IsAdaptiveGuardianSummon = step.AdaptiveGuardian,
                            OwnerEntityId = actor.EntityId,
                            SummonExpiresAtTick = CurrentTick + durTicks,
                            OutfitId = step.SummonOutfitId > 0 ? step.SummonOutfitId : (ushort)67,
                            Hp = Math.Max(80, (int)Math.Round(actor.MaxHp * hpScale)),
                            MaxHp = Math.Max(80, (int)Math.Round(actor.MaxHp * hpScale)),
                            BaseAttackPower = Math.Max(14, (int)Math.Round(actor.BaseAttackPower * Math.Max(0.4, step.PotencyMultiplier) * atkScale)),
                            BaseDefense = step.AdaptiveGuardian ? Math.Max(18, actor.BaseDefense + 10) : Math.Max(8, actor.BaseDefense / 2),
                            AutoAttackIntervalTicks = step.AdaptiveGuardian ? (ushort)18 : (ushort)22
                        };
                        var offset = new TileCoord(spawnOrigin.X + (si % 2 == 0 ? 1 : -1), spawnOrigin.Y + (si / 2), spawnOrigin.Z);
                        TrySpawnActor(sum, offset, baseStepTicks: 4, outbox);
                    }
                    EmitCinematicVfx(skill.Id, step, spawnOrigin, spawnOrigin, actor.EntityId, SimClock.MsToTicks(Math.Max(500, Math.Min(1400, step.DurationMs))), 0f, outbox);
                    if (step.PotencyMultiplier > 0 && step.RadiusSqm > 0)
                    {
                        var burstTiles = ActiveSpatialDomain.GetCircularAreaTiles(spawnOrigin, ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 4), maxRadius: 8));
                        var victims = new List<LiveActorState>();
                        CollectTargetsInTiles(actor, burstTiles, isOffensive: true, victims);
                        var burstDmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier * 0.70);
                        foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                        {
                            ApplyDamage(actor, v, burstDmg, step.Element, outbox);
                            if (step.StunDurationMs > 0 && v.Hp > 0)
                                ApplyAnimeStun(v, step.StunDurationMs);
                        }
                    }
                    break;
                }

                case ChoreographyStepKind.SonicCommandFreeze:
                {
                    var coneTiles = affectedTiles.Count > 0
                        ? affectedTiles
                        : ActiveSpatialDomain.GetCircularAreaTiles(targetTile, ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 4), maxRadius: 8));
                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, coneTiles, isOffensive: true, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox, allowParry: false);
                        if (v.Hp > 0)
                            ApplyAnimeStun(v, Math.Max(800, step.StunDurationMs), actor);
                    }
                    var endTile = coneTiles.Count > 0 ? coneTiles[^1] : targetTile;
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, endTile, actor.EntityId, SimClock.MsToTicks(Math.Max(450, step.DurationMs)), rotRad, outbox);
                    break;
                }

                case ChoreographyStepKind.ReflectiveWordBarrier:
                {
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(1500, step.DurationMs)));
                    actor.ReflectiveWordBarrierUntilTick = Math.Max(actor.ReflectiveWordBarrierUntilTick, CurrentTick + durTicks);
                    actor.ActivePersistentAuraAssetId = step.VfxAssetId ?? "vfx_zagred_word_reflect";
                    actor.ActivePersistentAuraUntilTick = Math.Max(actor.ActivePersistentAuraUntilTick, CurrentTick + durTicks);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, actor.EntityId, (ushort)Math.Min(durTicks, 20UL), 0f, outbox);
                    if (step.RadiusSqm > 0)
                    {
                        var ring = ActiveSpatialDomain.GetCircularAreaTiles(casterBody.Position, ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 4), maxRadius: 8));
                        var victims = new List<LiveActorState>();
                        CollectTargetsInTiles(actor, ring, isOffensive: true, victims);
                        var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                        foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                        {
                            ApplyDamage(actor, v, dmg, step.Element, outbox);
                            if (step.KnockbackSqm > 0 && v.Hp > 0)
                                PushAwayFromCenter(v, casterBody.Position, step.KnockbackSqm, outbox);
                        }
                    }
                    BroadcastActorAuraAndChannelState(actor, casterBody.Position, outbox);
                    break;
                }

                case ChoreographyStepKind.DrainAllEnergySolarBeam:
                {
                    // Mao Zero (Netero): drena TODA a energia restante para disparar o feixe solar supremo!
                    var drainedEnergy = Math.Max(0, actor.PrimaryResource);
                    actor.PrimaryResource = 0;
                    var energyScale = 1.0 + Math.Min(2.2, drainedEnergy / 90.0);

                    var dist = Math.Clamp(step.DistanceSqm, 5, 11);
                    var dirX = Math.Sign(aimDx);
                    var dirY = Math.Sign(aimDy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (fdx, fdy);
                    if (dirX == 0 && dirY == 0) (dirX, dirY) = (0, 1);

                    var beamTiles = new List<TileCoord>();
                    var solarRadius = ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 1, 2), maxRadius: 4);
                    for (var s = 1; s <= dist; s++)
                    {
                        var center = new TileCoord(casterBody.Position.X + (dirX * s), casterBody.Position.Y + (dirY * s), casterBody.Position.Z);
                        foreach (var bt in ActiveSpatialDomain.GetCircularAreaTiles(center, solarRadius))
                        {
                            if (!beamTiles.Contains(bt))
                                beamTiles.Add(bt);
                        }
                    }
                    var beamEnd = new TileCoord(casterBody.Position.X + (dirX * dist), casterBody.Position.Y + (dirY * dist), casterBody.Position.Z);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, beamEnd, 0, SimClock.MsToTicks(Math.Max(700, step.DurationMs)), rotRad, outbox, ScaleAreaVfxTiles(actor, step.WorldScaleTiles));

                    var victims = new List<LiveActorState>();
                    CollectTargetsInTiles(actor, beamTiles, isOffensive: true, victims);
                    var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier * energyScale);
                    foreach (var v in victims.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
                    {
                        ApplyDamage(actor, v, dmg, step.Element, outbox, allowParry: false, bypassShieldsOverride: true);
                        if (step.KnockbackSqm > 0 && v.Hp > 0)
                            DisplaceEntityWithWallSlamCheck(v, (dirX, dirY), step.KnockbackSqm, outbox);
                    }

                    // Exaustão pós-disparo (fiel ao anime)
                    actor.ActiveSpeedEffectMultiplier = 0.55;
                    actor.ActiveSpeedEffectUntilTick = CurrentTick + SimClock.MsToTicks(2500);
                    if (IsHumanPlayer(actor))
                    {
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Luz Absoluta: {drainedEnergy} energia drenada ({energyScale:0.00}x potencia)!")));
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
                    }
                    break;
                }

                case ChoreographyStepKind.MimicCopyOrCastSkill:
                {
                    ExecuteYutaMimicCopyOrCast(actor, casterBody, skill, step, cast, primaryTarget, affectedTiles, hitTargets, potencyAmplifier, rotRad, content, outbox);
                    break;
                }

                case ChoreographyStepKind.ChainJailZetsuBind:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is not null && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tb)
                    {
                        var durMs = Math.Max(2000, step.DurationMs);
                        var durTicks = SimClock.MsToTicks(durMs);
                        // Prende o alvo (root), impõe Zetsu Forçado (Tempo Buff/Debuff do conjurador × Tenacidade do alvo) e derruba escudos/toggles!
                        ApplyAnimeStun(target, durMs, actor);
                        var effZetsu = ComputeDebuffTicks(actor, target, durTicks);
                        target.ZetsuSilencedUntilTick = Math.Max(target.ZetsuSilencedUntilTick, CurrentTick + effZetsu);
                        target.ShieldHp = 0;
                        target.EnergyArmorHp = 0;
                        DeactivateAllSustainedToggles(target, content, outbox);
                        var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
                        ApplyDamage(actor, target, dmg, step.Element, outbox);

                        if (ch.TetherBehavior is { } tbSpec)
                        {
                            _animeTethers.RemoveAll(t => t.SourceEntityId == actor.EntityId);
                            _animeTethers.Add(new ActiveAnimeTetherState
                            {
                                SourceEntityId = actor.EntityId,
                                TargetEntityId = target.EntityId,
                                FallbackTile = tb.Position,
                                Spec = tbSpec,
                                ExpiresAtTick = CurrentTick + effZetsu
                            });
                            BroadcastActiveTethersSnapshot(casterBody.Position, outbox);
                        }
                        EmitCinematicVfx(skill.Id, step, tb.Position, tb.Position, target.EntityId, 14, 0f, outbox);
                        if (IsHumanPlayer(actor))
                            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Corrente Prisao: {target.Name} acorrentado sob Zetsu Forcado ({effZetsu * 0.05:0.0}s)!")));
                    }
                    break;
                }

                case ChoreographyStepKind.JudgmentChainSentence:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is not null && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tb)
                    {
                        var durMs = Math.Max(3000, step.DurationMs);
                        var durTicks = ComputeDebuffTicks(actor, target, SimClock.MsToTicks(durMs));
                        var initialDmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier * 0.45);
                        ApplyDamage(actor, target, initialDmg, step.Element, outbox);
                        if (target.Hp > 0)
                        {
                            target.ActiveJudgmentSentence = new ActiveJudgmentSentence
                            {
                                CasterEntityId = actor.EntityId,
                                AnchorTile = tb.Position,
                                ExpiresAtTick = CurrentTick + durTicks,
                                PotencyMultiplier = step.PotencyMultiplier,
                                PotencyAmplifier = potencyAmplifier
                            };
                            EmitCinematicVfx(skill.Id, step, tb.Position, tb.Position, target.EntityId, 14, 0f, outbox);
                            if (IsHumanPlayer(actor))
                                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Sentenca cravada em {target.Name} ({durTicks * 0.05:0.0}s): se usar skill ou andar >2 SQMs, sera executado!")));
                            if (IsHumanPlayer(target))
                                outbox.Add(new OutboundEnvelope(target.EntityId, new SystemLogMessagePacket(1, $"SENTENCA DO JULGAMENTO ({durTicks * 0.05:0.0}s): NAO use skills e NAO saia do lugar (>2 SQMs) ou seu coracao sera esmagado!")));
                        }
                    }
                    break;
                }

                case ChoreographyStepKind.TenShadowsSummonSingle:
                {
                    // Se o jogador selecionou uma sombra específica na aba 10 Sombras (0..9), invoca exatamente ela;
                    // caso esteja em modo Aleatório (-1), sorteia entre as 10 Sombras canônicas.
                    int shadowIdx;
                    if (actor.SelectedTenShadowIndex >= 0 && actor.SelectedTenShadowIndex < CanonicalTenShadows.Length)
                    {
                        shadowIdx = actor.SelectedTenShadowIndex;
                    }
                    else
                    {
                        shadowIdx = _rng.NextInt(0, CanonicalTenShadows.Length);
                        if (CanonicalTenShadows.Length > 1 && shadowIdx == actor.NextTenShadowRotationIndex)
                            shadowIdx = (shadowIdx + 1) % CanonicalTenShadows.Length;
                        actor.NextTenShadowRotationIndex = shadowIdx;
                    }
                    var chosen = (TenShadowKind)shadowIdx;
                    var spawnOrigin = targetTile.IsSameFloor(casterBody.Position) && casterBody.Position.ChebyshevDistance2D(targetTile) <= 6
                        ? targetTile : casterBody.Position;
                    SpawnCanonicalTenShadow(actor, chosen, spawnOrigin, Math.Max(30_000, step.DurationMs), isSingleSlot: true, outbox);
                    EmitCinematicVfx(skill.Id, step, spawnOrigin, spawnOrigin, actor.EntityId, 14, 0f, outbox);
                    if (IsHumanPlayer(actor))
                    {
                        var t = CanonicalTenShadows[shadowIdx];
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Dez Sombras: {t.DisplayName} ({t.EntityCount}x) invocado(s) por 30s!")));
                    }
                    break;
                }

                case ChoreographyStepKind.TenShadowsSummonChimera:
                {
                    var spawnOrigin = targetTile.IsSameFloor(casterBody.Position) && casterBody.Position.ChebyshevDistance2D(targetTile) <= 6
                        ? targetTile : casterBody.Position;
                    SpawnTenShadowsChimera(actor, spawnOrigin, Math.Max(30_000, step.DurationMs), outbox);
                    EmitCinematicVfx(skill.Id, step, spawnOrigin, spawnOrigin, actor.EntityId, 14, 0f, outbox);
                    break;
                }

                case ChoreographyStepKind.PoraoRerollRelicD6:
                {
                    ExecutePoraoD6Reroll(actor, content, outbox);
                    EmitCinematicVfx(skill.Id, step, casterBody.Position, casterBody.Position, actor.EntityId, 12, 0f, outbox);
                    break;
                }

                case ChoreographyStepKind.TenShadowsBorrowAbility:
                {
                    var pickedIdx = PickTenShadowIndexWithLuck(actor);
                    var pickedKind = (TenShadowKind)pickedIdx;
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    ExecuteTenShadowAbility(actor, actor, casterBody, pickedKind, target, targetTile, potencyAmplifier, outbox);
                    if (IsHumanPlayer(actor))
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Poder das Dez Sombras sorteado: {CanonicalTenShadows[pickedIdx].DisplayName}!")));
                    break;
                }

                case ChoreographyStepKind.StationaryBladeStormZone:
                {
                    var stormCenter = primaryTarget is not null && _grid.GetEntity(primaryTarget.EntityId) is { } pb && pb.Position.IsSameFloor(casterBody.Position)
                        ? pb.Position : targetTile;
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(5000, step.DurationMs)));
                    var intTicks = Math.Max((ushort)4, SimClock.MsToTicks(Math.Max(250, step.IntervalMs)));
                    _stationaryBladeStorms.Add(new ActiveStationaryBladeStorm
                    {
                        CasterEntityId = actor.EntityId,
                        SkillId = skill.Id,
                        CenterTile = stormCenter,
                        RadiusSqm = ScaleAreaRadius(actor, Math.Clamp(step.RadiusSqm, 2, 4), maxRadius: 8),
                        PotencyMultiplier = step.PotencyMultiplier,
                        PotencyAmplifier = potencyAmplifier,
                        Element = step.Element,
                        VfxAssetId = step.VfxAssetId ?? "vfx_zagred_storm_blades",
                        NextPulseTick = CurrentTick,
                        ExpiresAtTick = CurrentTick + durTicks,
                        PulseIntervalTicks = intTicks
                    });
                    break;
                }

                case ChoreographyStepKind.RapidPalmBarrageWithKnockback:
                {
                    var target = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
                    if (target is null) break;
                    var tPos = _grid.GetEntity(target.EntityId)?.Position ?? targetTile;
                    // 99ª Mão acelera conforme a Velocidade de Ataque do jogador (até 2× mais rápida)!
                    var asScale = Math.Min(2.0, 1.0 + GetEffectiveAttackSpeedBonus(actor));
                    var scaledIntervalMs = Math.Max(50, (int)Math.Round(Math.Max(50, step.IntervalMs) / asScale));
                    var intTicks = Math.Max((ushort)1, SimClock.MsToTicks(scaledIntervalMs));
                    _animeRapidSequences.Add(new ActiveAnimeRapidSequence
                    {
                        CasterEntityId = actor.EntityId,
                        TargetEntityId = target.EntityId,
                        FallbackTile = tPos,
                        Facing = casterBody.Facing,
                        SkillId = skill.Id,
                        Step = step,
                        RemainingHits = Math.Clamp(step.HitCount, 1, 8),
                        NextHitTick = CurrentTick,
                        IntervalTicks = intTicks,
                        IsOffensive = isOffensive,
                        PotencyAmplifier = potencyAmplifier
                    });
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Avança todas as canalizações, orbes móveis (Roxo), vórtices (Azul), explosões atrasadas (Punho Divergente),
    /// sequências rápidas (Clivar/Cartas), domínios (Vazio/Santuário), elásticos (Goma), auras e clones no tick 20 Hz.
    /// </summary>
    private void StepAnimeChoreographies(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Canalizações de castTimeMs
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.ActiveChannel is { } ch)
            {
                var body = _grid.GetEntity(actor.EntityId);
                if (actor.Hp <= 0 || body is null || (ch.InterruptibleByHardCc && CurrentTick < actor.MovementLockedUntilTick))
                {
                    actor.ActiveChannel = null;
                    if (body is not null)
                        BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
                    if (IsHumanPlayer(actor) && actor.Hp > 0)
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Conjuracao interrompida!")));
                }
                else if (CurrentTick >= ch.CompletesAtTick)
                {
                    actor.ActiveChannel = null;
                    BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
                    HandleUseSkillIntent(actor, ch.Intent, content, outbox, bypassCastChannel: true);
                }
                else if (CurrentTick % 2 == 0)
                {
                    BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
                }
            }

            // Manutenção por segundo das skills "ativas passivas" (Ligar/Desligar — 4 modelos de custo)
            StepSustainedTogglesForActor(actor, content, outbox);

            // Dreno legado (fallback caso uma skill sem SustainedToggle use InfinityBarrier temporária)
            if (actor.ActiveSustainedToggles.Count == 0 && CurrentTick < actor.InfinityBarrierUntilTick && CurrentTick % SimClock.TickRateHz == 0)
            {
                var drain = Math.Max(1, actor.InfinityEnergyDrainPerSec);
                if (actor.PrimaryResource >= drain)
                {
                    actor.PrimaryResource -= drain;
                }
                else
                {
                    actor.InfinityBarrierUntilTick = 0;
                    actor.ActivePersistentAuraUntilTick = 0;
                    if (_grid.GetEntity(actor.EntityId) is { } ib)
                        BroadcastActorAuraAndChannelState(actor, ib.Position, outbox);
                }
            }

            if (actor.AnimePostFormExhaustPendingAtTick > 0 && CurrentTick >= actor.AnimePostFormExhaustPendingAtTick)
            {
                actor.AnimePostFormExhaustPendingAtTick = 0;
                actor.ActiveSpeedEffectMultiplier = 0.55;
                actor.ActiveSpeedEffectUntilTick = CurrentTick + (ulong)Math.Max(20, actor.AnimePostFormExhaustDurationTicks);
                if (_grid.GetEntity(actor.EntityId) is { } eb)
                    BroadcastActorAuraAndChannelState(actor, eb.Position, outbox);
            }

            if (actor.ActivePersistentAuraUntilTick > 0 && CurrentTick >= actor.ActivePersistentAuraUntilTick)
            {
                actor.ActivePersistentAuraUntilTick = 0;
                actor.ActivePersistentAuraAssetId = null;
                if (_grid.GetEntity(actor.EntityId) is { } ab)
                    BroadcastActorAuraAndChannelState(actor, ab.Position, outbox);
            }
        }

        // 2. Orbes / Ondas móveis (Roxo Imaginário, Tríade: Papel)
        for (var i = _animeMovingOrbs.Count - 1; i >= 0; i--)
        {
            var orb = _animeMovingOrbs[i];
            if (CurrentTick < orb.NextStepTick)
                continue;

            if (!_actors.TryGetValue(orb.CasterEntityId, out var caster) || caster.Hp <= 0)
            {
                _animeMovingOrbs.RemoveAt(i);
                continue;
            }

            // Verifica se colidiu com parede fixa permanente (mas pulveriza paredes temporárias MagicWall!)
            var orbRadius = ScaleAreaRadius(caster, orb.Step.RadiusSqm, maxRadius: 5);
            if (orb.Step.DestroysTemporaryWalls)
            {
                foreach (var t in ActiveSpatialDomain.GetCircularAreaTiles(orb.CurrentTile, orbRadius))
                    DestroyTemporaryWallAtTile(t, outbox);
            }

            if (_grid.BlocksProjectiles(orb.CurrentTile))
            {
                _animeMovingOrbs.RemoveAt(i);
                continue;
            }

            // Checa Barreira do Infinito de algum inimigo na frente do orbe!
            var hitTiles = orbRadius > 0
                ? ActiveSpatialDomain.GetCircularAreaTiles(orb.CurrentTile, orbRadius)
                : [orb.CurrentTile];
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(caster, hitTiles, orb.IsOffensive, victims);

            var stoppedByInfinity = false;
            var dmg = ComputeChoreoDamage(caster, orb.Step.PotencyMultiplier * orb.PotencyAmplifier * 0.55);
            foreach (var v in victims.Where(t => t.EntityId != caster.EntityId && t.Hp > 0))
            {
                if (CurrentTick < v.InfinityBarrierUntilTick && !orb.Step.DestroysTemporaryWalls)
                {
                    stoppedByInfinity = true;
                    EmitInfinityRipple(v, outbox);
                    continue;
                }
                if (orb.RecentlyHitAtStep.Add(v.EntityId))
                {
                    ApplyDamage(caster, v, dmg, orb.Step.Element, outbox);
                    if (orb.Step.KnockbackSqm > 0 && v.Hp > 0)
                        DisplaceEntityWithWallSlamCheck(v, (orb.DirX, orb.DirY), orb.Step.KnockbackSqm, outbox);
                }
            }

            var nextTile = new TileCoord(orb.CurrentTile.X + orb.DirX, orb.CurrentTile.Y + orb.DirY, orb.CurrentTile.Z);
            var rot = MathF.Atan2(orb.DirY, orb.DirX);
            BroadcastToAoiPlayers(
                orb.CurrentTile,
                new SkillCinematicVfxPacket(
                    orb.SkillId,
                    orb.Step.VfxAssetId ?? "vfx_hollow_purple_orb",
                    orb.Step.SecondaryVfxAssetId,
                    VfxAnchorMode.MovingEntityOrOrb,
                    orb.Step.BlendMode,
                    orb.CurrentTile,
                    nextTile,
                    0,
                    ScaleAreaVfxTiles(caster, orb.Step.WorldScaleTiles),
                    (ushort)(orb.StepIntervalTicks + 2),
                    rot),
                outbox);

            orb.CurrentTile = nextTile;
            orb.RemainingSteps--;
            orb.NextStepTick = CurrentTick + orb.StepIntervalTicks;
            if (orb.RemainingSteps <= 0 || stoppedByInfinity)
                _animeMovingOrbs.RemoveAt(i);
        }

        // 3. Vórtices gravitacionais contínuos (Lapso: Singularidade Azul)
        for (var i = _animeVortices.Count - 1; i >= 0; i--)
        {
            var vx = _animeVortices[i];
            if (CurrentTick >= vx.ExpiresAtTick)
            {
                _animeVortices.RemoveAt(i);
                continue;
            }
            if (CurrentTick < vx.NextPulseTick)
                continue;

            vx.NextPulseTick = CurrentTick + vx.PulseIntervalTicks;
            if (!_actors.TryGetValue(vx.CasterEntityId, out var caster) || caster.Hp <= 0)
            {
                _animeVortices.RemoveAt(i);
                continue;
            }

            var vxRadius = ScaleAreaRadius(caster, Math.Max(1, vx.Step.RadiusSqm), maxRadius: 8);
            var tiles = ActiveSpatialDomain.GetCircularAreaTiles(vx.CenterTile, vxRadius);
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(caster, tiles, vx.IsOffensive, victims);
            var dmg = ComputeChoreoDamage(caster, vx.Step.PotencyMultiplier * vx.PotencyAmplifier * 0.45);
            foreach (var v in victims.Where(t => t.EntityId != caster.EntityId && t.Hp > 0))
            {
                if (_grid.GetEntity(v.EntityId) is { } vBody && vBody.Position != vx.CenterTile)
                {
                    var px = Math.Sign(vx.CenterTile.X - vBody.Position.X);
                    var py = Math.Sign(vx.CenterTile.Y - vBody.Position.Y);
                    DisplaceEntityAlongVector(v, (px, py), 1, outbox);
                }
                ApplyDamage(caster, v, dmg, vx.Step.Element, outbox);
            }
        }

        // 4. Detonações atrasadas ancoradas ao corpo (Punho Divergente)
        for (var i = _animeDelayedBlasts.Count - 1; i >= 0; i--)
        {
            var db = _animeDelayedBlasts[i];
            if (CurrentTick < db.DetonateAtTick)
                continue;
            _animeDelayedBlasts.RemoveAt(i);

            if (!_actors.TryGetValue(db.CasterEntityId, out var caster) ||
                !_actors.TryGetValue(db.TargetEntityId, out var target) ||
                target.Hp <= 0 ||
                _grid.GetEntity(target.EntityId) is not { } tBody)
                continue;

            var dmg = ComputeChoreoDamage(caster, db.Step.PotencyMultiplier * db.PotencyAmplifier);
            ApplyDamage(caster, target, dmg, db.Step.Element, outbox);
            if (db.Step.StunDurationMs > 0 && target.Hp > 0)
                ApplyAnimeStun(target, db.Step.StunDurationMs, caster);
            if (db.Step.KnockbackSqm > 0 && target.Hp > 0 && _grid.GetEntity(caster.EntityId) is { } cBody)
            {
                var kx = Math.Sign(tBody.Position.X - cBody.Position.X);
                var ky = Math.Sign(tBody.Position.Y - cBody.Position.Y);
                if (kx == 0 && ky == 0) (kx, ky) = cBody.Facing.ToDelta();
                DisplaceEntityAlongVector(target, (kx, ky), db.Step.KnockbackSqm, outbox);
            }

            EmitCinematicVfx(db.SkillId, db.Step, tBody.Position, tBody.Position, target.EntityId, SimClock.MsToTicks(Math.Max(300, db.Step.DurationMs)), 0f, outbox);
            BroadcastToAoiPlayers(
                tBody.Position,
                new CinematicImpactEventPacket(tBody.Position, 45, ScreenFlashMode.None, 0, db.Step.CameraShakePx, db.Step.CameraShakeDurationMs),
                outbox);
        }

        // 5. Sequências rápidas multi-hit (Clivar 4 cortes / Rajada de 3 Cartas)
        for (var i = _animeRapidSequences.Count - 1; i >= 0; i--)
        {
            var seq = _animeRapidSequences[i];
            if (CurrentTick < seq.NextHitTick)
                continue;

            if (!_actors.TryGetValue(seq.CasterEntityId, out var caster) || caster.Hp <= 0 || _grid.GetEntity(caster.EntityId) is not { } cBody)
            {
                _animeRapidSequences.RemoveAt(i);
                continue;
            }

            if (seq.Step.Kind == ChoreographyStepKind.RapidMultiHitWeb)
            {
                if (_actors.TryGetValue(seq.TargetEntityId, out var target) && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tBody && tBody.Position.IsSameFloor(cBody.Position))
                {
                    // Clivar (Hachi) adapta o corte à resistência do alvo: +45% Penetração de Defesa nativa!
                    var adaptiveBonus = Math.Min(120, target.MaxHp / 30 + target.BaseDefense * 2);
                    var dmg = ComputeChoreoDamage(caster, seq.Step.PotencyMultiplier * seq.PotencyAmplifier) + adaptiveBonus;
                    ApplyDamage(caster, target, dmg, seq.Step.Element, outbox, bonusDefensePenetration: 0.45);
                    EmitCinematicVfx(seq.SkillId, seq.Step, tBody.Position, tBody.Position, target.EntityId, 6, 0f, outbox);
                }
            }
            else if (seq.Step.Kind == ChoreographyStepKind.RapidPalmBarrageWithKnockback)
            {
                if (_actors.TryGetValue(seq.TargetEntityId, out var target) && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tBody && tBody.Position.IsSameFloor(cBody.Position))
                {
                    var isFinalBlow = seq.RemainingHits == 1;
                    var dmg = ComputeChoreoDamage(caster, seq.Step.PotencyMultiplier * seq.PotencyAmplifier * (isFinalBlow ? 1.45 : 1.0));
                    ApplyDamage(caster, target, dmg, seq.Step.Element, outbox, bonusDefensePenetration: isFinalBlow ? 0.25 : 0.0);
                    EmitCinematicVfx(seq.SkillId, seq.Step, tBody.Position, tBody.Position, target.EntityId, 6, 0f, outbox);
                    if (isFinalBlow && target.Hp > 0)
                        ApplyWallSlamKnockbackToVictim(caster, cBody, target, seq.Step, seq.PotencyAmplifier, outbox);
                }
            }
            else if (seq.Step.Kind == ChoreographyStepKind.RapidCardVolley)
            {
                var target = seq.TargetEntityId != 0 ? _actors.GetValueOrDefault(seq.TargetEntityId) : null;
                var endTile = target is not null && _grid.GetEntity(target.EntityId) is { } tb && tb.Position.IsSameFloor(cBody.Position)
                    ? tb.Position
                    : seq.FallbackTile;
                var rot = MathF.Atan2(endTile.Y - cBody.Position.Y, endTile.X - cBody.Position.X);
                BroadcastToAoiPlayers(
                    cBody.Position,
                    new SkillCinematicVfxPacket(seq.SkillId, seq.Step.VfxAssetId ?? "vfx_shu_cards_fan", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, cBody.Position, endTile, 0, seq.Step.WorldScaleTiles, 5, rot),
                    outbox);

                if (target is not null && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tb2 && tb2.Position.IsSameFloor(cBody.Position))
                {
                    // +45% bônus se o alvo estiver preso no Fio Elástico!
                    var isTethered = _animeTethers.Any(t => t.SourceEntityId == caster.EntityId && t.TargetEntityId == target.EntityId && CurrentTick < t.ExpiresAtTick);
                    var dmg = ComputeChoreoDamage(caster, seq.Step.PotencyMultiplier * seq.PotencyAmplifier * (isTethered ? 1.45 : 1.0));
                    ApplyDamage(caster, target, dmg, seq.Step.Element, outbox);
                }
            }

            seq.RemainingHits--;
            seq.NextHitTick = CurrentTick + seq.IntervalTicks;
            if (seq.RemainingHits <= 0)
                _animeRapidSequences.RemoveAt(i);
        }

        // 6. Domínios Anime ativos (Vazio Ilimitado + Santuário Malevolente)
        var domainListChanged = false;
        for (var i = _animeDomains.Count - 1; i >= 0; i--)
        {
            var dom = _animeDomains[i];
            if (CurrentTick >= dom.ExpiresAtTick || !_actors.TryGetValue(dom.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _animeDomains.RemoveAt(i);
                DespawnSummonsBoundToDomain(dom.OwnerEntityId, dom.SkillId, outbox);
                domainListChanged = true;
                continue;
            }

            if (string.Equals(dom.Spec.DomainThemeId, "ArchonAbsolutePantheon", StringComparison.Ordinal))
                continue;

            if (CurrentTick < dom.NextBehaviorTick)
                continue;

            dom.NextBehaviorTick = CurrentTick + Math.Max((ushort)3, SimClock.MsToTicks(Math.Max(150, dom.Spec.TickIntervalMs)));
            var tiles = ActiveSpatialDomain.GetCircularAreaTiles(dom.Center, dom.EffectiveRadiusSqm);
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(owner, tiles, isOffensive: true, victims);

            if (string.Equals(dom.Spec.DomainThemeId, "TrueMutualLove", StringComparison.Ordinal))
            {
                StepTrueMutualLoveDomainTick(dom, owner, victims, content, outbox);
                continue;
            }

            var tickDmg = ComputeChoreoDamage(owner, dom.Spec.TickPotencyMultiplier * dom.PotencyAmplifier);

            foreach (var v in victims.Where(t => t.EntityId != owner.EntityId && t.Hp > 0))
            {
                var hasCountermeasure = v.ActiveDomainCountermeasure != DomainCountermeasureKind.None && CurrentTick < v.DomainCountermeasureUntilTick;
                if (hasCountermeasure)
                    continue;

                if (dom.Spec.ParalyzesNonImmuneEnemies)
                {
                    // Vazio Ilimitado: paralisia sensorial absoluta contínua dentro do domínio!
                    v.MovementLockedUntilTick = Math.Max(v.MovementLockedUntilTick, CurrentTick + 14);
                }
                else if (string.Equals(dom.Spec.DomainThemeId, "ChimeraShadowGarden", StringComparison.Ordinal))
                {
                    // Jardim de Sombras (Megumi): desacelera inimigos no pântano de sombras!
                    if (!v.IsTrainingDummy && !v.IsNpc)
                    {
                        v.ActiveSpeedEffectMultiplier = Math.Min(v.ActiveSpeedEffectMultiplier, 0.60);
                        v.ActiveSpeedEffectUntilTick = Math.Max(v.ActiveSpeedEffectUntilTick, CurrentTick + 20);
                    }
                }

                ApplyDamage(owner, v, tickDmg, dom.Spec.TickElement, outbox, allowParry: false, isDomainSureHit: true);

                if (dom.Spec.RainOfSlashesPerTick && _grid.GetEntity(v.EntityId) is { } vb)
                {
                    BroadcastToAoiPlayers(
                        vb.Position,
                        new SkillCinematicVfxPacket(
                            dom.SkillId,
                            dom.Spec.TickSlashVfxAssetId ?? "vfx_dismantle_slashes",
                            null,
                            VfxAnchorMode.AttachedToActor,
                            VfxBlendMode.Additive,
                            vb.Position,
                            vb.Position,
                            v.EntityId,
                            2.2f,
                            5),
                        outbox);
                }
            }
        }
        if (domainListChanged || (_animeDomains.Count > 0 && CurrentTick % 10 == 0))
        {
            var refTile = _animeDomains.Count > 0 ? _animeDomains[0].Center : new TileCoord(0, 0, 0);
            BroadcastActiveDomainsSnapshot(refTile, outbox);
        }

        // 7. Elásticos vivos (Goma Elástica)
        var tetherChanged = false;
        for (var i = _animeTethers.Count - 1; i >= 0; i--)
        {
            var t = _animeTethers[i];
            if (CurrentTick >= t.ExpiresAtTick ||
                !_actors.TryGetValue(t.SourceEntityId, out var src) || src.Hp <= 0 ||
                !_actors.TryGetValue(t.TargetEntityId, out var tgt) || tgt.Hp <= 0 ||
                _grid.GetEntity(src.EntityId) is not { } sBody ||
                _grid.GetEntity(tgt.EntityId) is not { } tBody ||
                !sBody.Position.IsSameFloor(tBody.Position) ||
                sBody.Position.ChebyshevDistance2D(tBody.Position) > t.Spec.MaxRangeSqm)
            {
                _animeTethers.RemoveAt(i);
                tetherChanged = true;
            }
            else
            {
                t.FallbackTile = tBody.Position;
            }
        }
        if (tetherChanged || (_animeTethers.Count > 0 && CurrentTick % 6 == 0))
        {
            var refTile = _animeTethers.Count > 0 ? _animeTethers[0].FallbackTile : new TileCoord(0, 0, 0);
            BroadcastActiveTethersSnapshot(refTile, outbox);
        }

        // 8. Clones holográficos (Textura Enganosa)
        for (var i = _animeDecoys.Count - 1; i >= 0; i--)
        {
            var dec = _animeDecoys[i];
            if (CurrentTick >= dec.ExpiresAtTick || !_actors.TryGetValue(dec.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _animeDecoys.RemoveAt(i);
                continue;
            }

            var triggerTiles = ActiveSpatialDomain.GetCircularAreaTiles(dec.Position, 1);
            var nearby = new List<LiveActorState>();
            CollectTargetsInTiles(owner, triggerTiles, isOffensive: true, nearby);
            if (nearby.Any(v => v.EntityId != owner.EntityId && v.Hp > 0))
            {
                var blastRadius = ScaleAreaRadius(owner, 2, maxRadius: 5);
                var blastTiles = ActiveSpatialDomain.GetCircularAreaTiles(dec.Position, blastRadius);
                var blastVictims = new List<LiveActorState>();
                CollectTargetsInTiles(owner, blastTiles, isOffensive: true, blastVictims);
                var dmg = ComputeChoreoDamage(owner, dec.Step.PotencyMultiplier * dec.PotencyAmplifier);
                foreach (var v in blastVictims.Where(t => t.EntityId != owner.EntityId && t.Hp > 0))
                    ApplyDamage(owner, v, dmg, dec.Step.Element, outbox);
                EmitCinematicVfx("elastico_textura_enganosa", dec.Step, dec.Position, dec.Position, 0, 12, 0f, outbox, ScaleAreaVfxTiles(owner, dec.Step.WorldScaleTiles));
                _animeDecoys.RemoveAt(i);
            }
        }

        // 9. Subsistemas dedicados Wave 2 (Tempestade de Espadas estacionária 5s + Sentença do Julgamento)
        StepWave2AnimeSystems(content, outbox);
    }

    /// <summary>
    /// Interceptação da Barreira do Infinito (Gojo), Decreto Reflexivo (Zagred), Adaptação (Mahoraga)
    /// e Contra-Ataque Automático do Redemoinho (Killua Godspeed) chamado antes do dano em ApplyDamage!
    /// Retorna true se o ataque foi completamente bloqueado ou refletido.
    /// </summary>
    private bool TryHandleAnimeDefenseHooks(
        LiveActorState attacker,
        LiveActorState defender,
        int incomingRawDamage,
        DamageElement element,
        bool isDomainSureHit,
        bool allowReflect,
        List<OutboundEnvelope> outbox)
    {
        // 1. Barreira Assintótica (Infinito): para qualquer ataque não-domínio antes do contato!
        if (!isDomainSureHit && attacker.EntityId != defender.EntityId && CurrentTick < defender.InfinityBarrierUntilTick)
        {
            EmitInfinityRipple(defender, outbox);
            if (_grid.GetEntity(defender.EntityId) is { } dBody)
            {
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new CombatHitEventPacket(attacker.EntityId, defender.EntityId, dBody.Position, 0, IsHeal: false, IsCritical: false, (byte)DamageElement.Astral, defender.Hp, defender.MaxHp),
                    outbox);
            }
            return true;
        }

        // 1A. Manto Sagrado & Psy Fly (Porão / The Binding of Isaac)
        if (TryHandlePoraoDefenseHooks(attacker, defender, isDomainSureHit, outbox))
            return true;

        // 1B. Decreto "Retorne!" (Zagred): reflete o golpe de volta no atacante e o repele!
        if (allowReflect && !isDomainSureHit && attacker.EntityId != defender.EntityId && CurrentTick < defender.ReflectiveWordBarrierUntilTick)
        {
            if (_grid.GetEntity(defender.EntityId) is { } rBody)
            {
                BroadcastToAoiPlayers(
                    rBody.Position,
                    new SkillCinematicVfxPacket(
                        "abissal_decreto_retorne",
                        "vfx_zagred_word_reflect",
                        null,
                        VfxAnchorMode.AttachedToActor,
                        VfxBlendMode.Additive,
                        rBody.Position,
                        rBody.Position,
                        defender.EntityId,
                        3.0f,
                        10),
                    outbox);
            }
            if (attacker.Hp > 0 && incomingRawDamage > 0)
            {
                var reflectedDmg = Math.Max(10, (int)Math.Round(incomingRawDamage * 1.15));
                ApplyDamage(defender, attacker, reflectedDmg, element, outbox, allowParry: false, allowAnimeReflect: false);
                if (attacker.Hp > 0 && _grid.GetEntity(defender.EntityId) is { } defPos)
                    PushAwayFromCenter(attacker, defPos.Position, 2, outbox);
            }
            return true;
        }

        // 2. Velocidade Relâmpago — Redemoinho Automático (Killua): contra-ataca instantaneamente quem tentar atacar!
        if (attacker.EntityId != defender.EntityId &&
            CurrentTick < defender.GodspeedUntilTick &&
            CurrentTick >= defender.WhirlwindCounterIcdUntilTick &&
            _grid.GetEntity(defender.EntityId) is { } defBody &&
            _grid.GetEntity(attacker.EntityId) is { } atkBody &&
            defBody.Position.IsSameFloor(atkBody.Position) &&
            defBody.Position.ChebyshevDistance2D(atkBody.Position) <= 2)
        {
            // Se ativado via Toggle com TriggerExtraResourceCost, cobra o custo extra de energia pelo contra-ataque
            var godToggle = defender.ActiveSustainedToggles.Values.FirstOrDefault(t => t.GrantsGodspeedWhirlwind);
            if (godToggle is not null && godToggle.Spec.TriggerExtraResourceCost > 0)
            {
                if (defender.PrimaryResource < godToggle.Spec.TriggerExtraResourceCost)
                {
                    DeactivateSustainedToggle(defender, godToggle.SkillId, "desativada por falta de energia no contra-ataque", _contentStore.Current, outbox, applyOffCooldown: true);
                    return false;
                }
                defender.PrimaryResource -= godToggle.Spec.TriggerExtraResourceCost;
                if (IsHumanPlayer(defender))
                {
                    outbox.Add(new OutboundEnvelope(
                        defender.EntityId,
                        new VitalsAndCooldownDeltaPacket(
                            defender.EntityId, defender.Hp, defender.MaxHp, defender.PrimaryResource, defender.MaxPrimaryResource,
                            null, 0, null, 0)));
                }
            }

            defender.WhirlwindCounterIcdUntilTick = CurrentTick + 15; // 0.75s ICD
            var counterDmg = ComputeChoreoDamage(defender, 1.85);
            ApplyDamage(defender, attacker, counterDmg, DamageElement.Voltaic, outbox, allowParry: false);
            if (attacker.Hp > 0)
                ApplyAnimeStun(attacker, 550);
            BroadcastToAoiPlayers(
                atkBody.Position,
                new SkillCinematicVfxPacket(
                    "relampago_velocidade_divina",
                    defender.GodspeedCounterVfxAssetId ?? "vfx_whirlwind_counter",
                    null,
                    VfxAnchorMode.AttachedToActor,
                    VfxBlendMode.Additive,
                    atkBody.Position,
                    atkBody.Position,
                    attacker.EntityId,
                    2.6f,
                    8),
                outbox);
        }

        return false;
    }

    private void ApplyAnimePersistentAura(
        LiveActorState actor,
        SpatialEntityBody body,
        AnimePersistentAuraSpec aura,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(1000, aura.DurationMs)));
        actor.ActivePersistentAuraAssetId = aura.AuraAssetId;
        actor.ActivePersistentAuraUntilTick = Math.Max(actor.ActivePersistentAuraUntilTick, CurrentTick + durTicks);
        if (aura.GrantsZoneState)
            actor.AnimeZoneUntilTick = Math.Max(actor.AnimeZoneUntilTick, CurrentTick + durTicks);
        if (aura.GrantsWhirlwindCounter)
        {
            actor.GodspeedUntilTick = Math.Max(actor.GodspeedUntilTick, CurrentTick + durTicks);
            actor.GodspeedCounterVfxAssetId = aura.CounterVfxAssetId ?? "vfx_whirlwind_counter";
        }
        if (aura.SpeedMultiplier > 1.0)
        {
            actor.ActiveSpeedEffectMultiplier = Math.Max(actor.ActiveSpeedEffectMultiplier, ApplyBuffPotencyToHaste(actor, aura.SpeedMultiplier));
            actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + durTicks);
        }
        if (aura.OutputDamageMultiplier > 1.0)
        {
            actor.AnimeOutputDamageMultiplier = Math.Max(actor.AnimeOutputDamageMultiplier, aura.OutputDamageMultiplier);
            actor.AnimeOutputDamageMultiplierUntilTick = Math.Max(actor.AnimeOutputDamageMultiplierUntilTick, CurrentTick + durTicks);
        }
        if (aura.PostExpiryExhaustMs > 0)
        {
            actor.AnimePostFormExhaustPendingAtTick = CurrentTick + durTicks;
            var rawExhaustTicks = SimClock.MsToTicks(aura.PostExpiryExhaustMs);
            actor.AnimePostFormExhaustDurationTicks = (ushort)Math.Min(ushort.MaxValue, ComputeDebuffTicks(null, actor, rawExhaustTicks));
        }
        if (IsHumanPlayer(actor))
            EmitCharacterAttributesSync(actor, outbox);
        BroadcastActorAuraAndChannelState(actor, body.Position, outbox);
    }

    private void ApplyWallSlamKnockbackToVictim(
        LiveActorState caster,
        SpatialEntityBody casterBody,
        LiveActorState victim,
        ChoreographyStepSpec step,
        double potencyAmplifier,
        List<OutboundEnvelope> outbox)
    {
        if (_grid.GetEntity(victim.EntityId) is not { } vBody)
            return;

        var kx = Math.Sign(vBody.Position.X - casterBody.Position.X);
        var ky = Math.Sign(vBody.Position.Y - casterBody.Position.Y);
        if (kx == 0 && ky == 0) (kx, ky) = casterBody.Facing.ToDelta();

        var hitWall = step.KnockbackSqm > 0 && DisplaceEntityWithWallSlamCheck(victim, (kx, ky), step.KnockbackSqm, outbox);
        if (hitWall)
        {
            var bonusDmg = ComputeChoreoDamage(caster, step.PotencyMultiplier * potencyAmplifier * Math.Max(0.4, step.WallSlamBonusMultiplier - 1.0));
            ApplyDamage(caster, victim, bonusDmg, step.Element, outbox, allowParry: false);
            if (step.WallSlamStunMs > 0 && victim.Hp > 0)
                ApplyAnimeStun(victim, step.WallSlamStunMs, caster);
        }
        else if (step.StunDurationMs > 0 && victim.Hp > 0)
        {
            ApplyAnimeStun(victim, step.StunDurationMs, caster);
        }
    }

    private bool DisplaceEntityWithWallSlamCheck(LiveActorState entity, (int Dx, int Dy) dirVec, int maxSteps, List<OutboundEnvelope> outbox)
    {
        if (dirVec.Dx == 0 && dirVec.Dy == 0)
            return false;

        var body = _grid.GetEntity(entity.EntityId);
        if (body is null)
            return false;
        if (entity.IsTrainingDummy)
            entity.LastDamagedAtTick = CurrentTick;

        var start = body.Position;
        var current = start;
        var slammed = false;

        for (var s = 0; s < Math.Clamp(maxSteps, 1, 8); s++)
        {
            var next = new TileCoord(current.X + dirVec.Dx, current.Y + dirVec.Dy, current.Z);
            if (_grid.IsProtectionZone(next) != _grid.IsProtectionZone(start))
                break;

            if (_grid.TryTeleportEntity(entity.EntityId, next))
            {
                current = next;
            }
            else
            {
                slammed = true;
                break;
            }
        }

        if (current != start)
        {
            _aoi.Upsert(entity.EntityId, current);
            var facing = GridDirectionExtensions.FromVector(dirVec.Dx, dirVec.Dy, body.Facing);
            BroadcastToAoiPlayers(current, new EntityStepPacket(entity.EntityId, start, current, facing, 2), outbox);
            if (IsHumanPlayer(entity))
            {
                SendViewportIfMovedFar(entity, current, force: false, outbox);
                SyncObserverAoi(entity, outbox);
            }
        }
        return slammed;
    }

    private void PushAwayFromCenter(LiveActorState victim, TileCoord center, int steps, List<OutboundEnvelope> outbox)
    {
        if (_grid.GetEntity(victim.EntityId) is not { } vb)
            return;
        var dx = Math.Sign(vb.Position.X - center.X);
        var dy = Math.Sign(vb.Position.Y - center.Y);
        if (dx == 0 && dy == 0) (dx, dy) = (0, 1);
        DisplaceEntityWithWallSlamCheck(victim, (dx, dy), steps, outbox);
    }

    private void TryDashAdjacentToTarget(LiveActorState actor, SpatialEntityBody casterBody, TileCoord targetPos, List<OutboundEnvelope> outbox)
    {
        if (!casterBody.Position.IsSameFloor(targetPos) || casterBody.Position.ChebyshevDistance2D(targetPos) <= 1)
            return;

        var dx = Math.Sign(casterBody.Position.X - targetPos.X);
        var dy = Math.Sign(casterBody.Position.Y - targetPos.Y);
        TileCoord[] candidates =
        [
            new(targetPos.X + dx, targetPos.Y + dy, targetPos.Z),
            new(targetPos.X + dx, targetPos.Y, targetPos.Z),
            new(targetPos.X, targetPos.Y + dy, targetPos.Z),
            new(targetPos.X - 1, targetPos.Y, targetPos.Z),
            new(targetPos.X + 1, targetPos.Y, targetPos.Z),
            new(targetPos.X, targetPos.Y - 1, targetPos.Z),
            new(targetPos.X, targetPos.Y + 1, targetPos.Z)
        ];

        var from = casterBody.Position;
        foreach (var cand in candidates)
        {
            if (_grid.IsProtectionZone(cand) != _grid.IsProtectionZone(from))
                continue;
            if (_grid.TryTeleportEntity(actor.EntityId, cand))
            {
                _aoi.Upsert(actor.EntityId, cand);
                var facing = GridDirectionExtensions.FromVector(targetPos.X - cand.X, targetPos.Y - cand.Y, casterBody.Facing);
                BroadcastToAoiPlayers(cand, new EntityStepPacket(actor.EntityId, from, cand, facing, 1), outbox);
                if (IsHumanPlayer(actor))
                {
                    SendViewportIfMovedFar(actor, cand, force: false, outbox);
                    SyncObserverAoi(actor, outbox);
                }
                return;
            }
        }
    }

    private void TryLeapNearTile(LiveActorState actor, SpatialEntityBody casterBody, TileCoord targetPos, List<OutboundEnvelope> outbox)
    {
        if (!casterBody.Position.IsSameFloor(targetPos))
            return;
        var from = casterBody.Position;
        if (_grid.IsProtectionZone(targetPos) == _grid.IsProtectionZone(from) && _grid.TryTeleportEntity(actor.EntityId, targetPos))
        {
            _aoi.Upsert(actor.EntityId, targetPos);
            var facing = GridDirectionExtensions.FromVector(targetPos.X - from.X, targetPos.Y - from.Y, casterBody.Facing);
            BroadcastToAoiPlayers(targetPos, new EntityStepPacket(actor.EntityId, from, targetPos, facing, 2), outbox);
            if (IsHumanPlayer(actor))
            {
                SendViewportIfMovedFar(actor, targetPos, force: false, outbox);
                SyncObserverAoi(actor, outbox);
            }
            return;
        }
        TryDashAdjacentToTarget(actor, casterBody, targetPos, outbox);
    }

    private void DestroyTemporaryWallAtTile(TileCoord tile, List<OutboundEnvelope> outbox)
    {
        var idx = _temporaryWalls.FindIndex(w => w.Coord == tile);
        if (idx < 0)
            return;
        var wall = _temporaryWalls[idx];
        _temporaryWalls.RemoveAt(idx);
        _grid.SetTerrain(wall.Coord, wall.OriginalTerrain);
        RefreshViewportForNearbyPlayers(wall.Coord, outbox);
    }

    private int ComputeChoreoDamage(LiveActorState caster, double potencyMultiplier)
    {
        var formMult = CurrentTick < caster.AnimeOutputDamageMultiplierUntilTick
            ? Math.Max(1.0, caster.AnimeOutputDamageMultiplier)
            : 1.0;
        var treeMult = 1.0 + caster.TreeDamageMultiplierBonus + caster.AttributeDamageMultiplierBonus;
        return Math.Max(8, (int)Math.Round(caster.BaseAttackPower * Math.Max(0.2, potencyMultiplier) * formMult * treeMult));
    }

    private void ApplyAnimeStun(LiveActorState target, int durationMs, LiveActorState? caster = null)
    {
        if (target.IsTrainingDummy || target.IsNpc)
            return;
        var ticks = ComputeDebuffTicks(caster, target, SimClock.MsToTicks(Math.Max(150, durationMs)));
        target.MovementLockedUntilTick = Math.Max(target.MovementLockedUntilTick, CurrentTick + ticks);
    }

    private void EmitInfinityRipple(LiveActorState defender, List<OutboundEnvelope> outbox)
    {
        if (_grid.GetEntity(defender.EntityId) is not { } dBody)
            return;
        BroadcastToAoiPlayers(
            dBody.Position,
            new SkillCinematicVfxPacket(
                "infinito_barreira_assintotica",
                "vfx_infinity_dome",
                null,
                VfxAnchorMode.AttachedToActor,
                VfxBlendMode.Additive,
                dBody.Position,
                dBody.Position,
                defender.EntityId,
                2.8f,
                8),
            outbox);
    }

    private void EmitCinematicVfx(
        string skillId,
        ChoreographyStepSpec step,
        TileCoord origin,
        TileCoord target,
        ulong anchorEntityId,
        ushort durationTicks,
        float rotRad,
        List<OutboundEnvelope> outbox,
        float? worldScaleOverride = null)
    {
        if (string.IsNullOrWhiteSpace(step.VfxAssetId))
            return;
        BroadcastToAoiPlayers(
            origin,
            new SkillCinematicVfxPacket(
                skillId,
                step.VfxAssetId,
                step.SecondaryVfxAssetId,
                step.AnchorMode,
                step.BlendMode,
                origin,
                target,
                anchorEntityId,
                worldScaleOverride ?? step.WorldScaleTiles,
                Math.Max((ushort)4, durationTicks),
                rotRad),
            outbox);
    }

    private void BroadcastActorAuraAndChannelState(LiveActorState actor, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var auras = new List<string>();
        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            if (!string.IsNullOrWhiteSpace(st.AuraAssetId) && !auras.Contains(st.AuraAssetId))
                auras.Add(st.AuraAssetId);
        }
        if (CurrentTick < actor.ActivePersistentAuraUntilTick && !string.IsNullOrWhiteSpace(actor.ActivePersistentAuraAssetId) && !auras.Contains(actor.ActivePersistentAuraAssetId))
            auras.Add(actor.ActivePersistentAuraAssetId);
        if (CurrentTick < actor.GodspeedUntilTick && !auras.Contains("vfx_godspeed_aura"))
            auras.Add("vfx_godspeed_aura");

        var activeTogglesList = actor.ActiveSustainedToggles.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (actor.ArchonInfiniteStatsActive) activeTogglesList.Add("arconte_fonte_inesgotavel");
        if (actor.ArchonSubmissionAuraActive) activeTogglesList.Add("arconte_decreto_submissao");
        if (actor.ArchonSixPathsActive) activeTogglesList.Add("arconte_heranca_seis_caminhos");
        if (actor.ArchonInviolableActive) activeTogglesList.Add("arconte_existencia_inviolavel");
        if (actor.ArchonDragonDiveActive) activeTogglesList.Add("arconte_chuva_dragoes");
        if (actor.ArchonTrueInvisibilityActive) activeTogglesList.Add("arconte_veu_inexistente");
        if (actor.ArchonEternalFlameAuraActive) activeTogglesList.Add("arconte_chama_eterna");
        var activeToggles = activeTogglesList.Count > 0 ? activeTogglesList : null;

        var ch = actor.ActiveChannel;
        var prog = 0f;
        if (ch is not null && ch.CompletesAtTick > ch.StartedTick)
            prog = Math.Clamp((float)(CurrentTick - ch.StartedTick) / (ch.CompletesAtTick - ch.StartedTick), 0f, 1f);

        var auraPkt = new ActorAuraAndChannelSyncPacket(
            actor.EntityId,
            ch?.Skill.Id,
            prog,
            ch?.ChannelVfxAssetId,
            auras,
            HasAfterimageTrail: CurrentTick < actor.GodspeedUntilTick || actor.ArchonInfiniteStatsActive || actor.ArchonSixPathsActive || actor.ActiveSustainedToggles.Values.Any(t => t.GrantsAfterimageTrail),
            HasInfinityBarrier: CurrentTick < actor.InfinityBarrierUntilTick || actor.ArchonInviolableActive || actor.ActiveSustainedToggles.Values.Any(t => t.GrantsInfinityBarrier),
            InZoneState: CurrentTick < actor.AnimeZoneUntilTick || actor.ArchonInfiniteStatsActive || actor.ActiveSustainedToggles.Values.Any(t => t.GrantsZoneState),
            ActiveToggleSkillIds: activeToggles);

        // Skill 12 — Véu do Inexistente: nunca vaza pacote de aura/estado para outros clientes!
        if (actor.ArchonTrueInvisibilityActive)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, auraPkt));
            return;
        }

        BroadcastToAoiPlayers(pos, auraPkt, outbox);
    }

    private void BroadcastActiveDomainsSnapshot(TileCoord refPos, List<OutboundEnvelope> outbox)
    {
        var entries = new List<ActiveDomainWireEntry>(_animeDomains.Count);
        foreach (var d in _animeDomains)
        {
            if (CurrentTick >= d.ExpiresAtTick) continue;
            entries.Add(new ActiveDomainWireEntry(
                d.OwnerEntityId,
                d.SkillId,
                d.Spec.DomainThemeId,
                d.Spec.CenterpieceAssetId,
                d.Spec.BackdropAssetId,
                d.Center,
                (byte)Math.Clamp(d.EffectiveRadiusSqm, 1, 14),
                (ushort)Math.Min(ushort.MaxValue, d.ExpiresAtTick - CurrentTick),
                d.TotalDurationTicks,
                d.Spec.PrimaryColorHex));
        }

        var pkt = new ActiveDomainSyncPacket(entries);
        foreach (var player in _actors.Values.Where(IsHumanPlayer))
            outbox.Add(new OutboundEnvelope(player.EntityId, pkt));
    }

    /// <summary>
    /// Domínios de barreira fechada (Vazio Ilimitado, Jardim das Sombras, Amor Verdadeiro) impedem entrar/sair
    /// cruzando o perímetro a pé; SOMENTE o Santuário Malevolente do Sukuna (IsOpenBarrier=true) permite livre entrada e saída!
    /// </summary>
    private bool BlocksStepByAnimeDomainBarrier(LiveActorState mover, TileCoord from, TileCoord to)
    {
        for (var i = 0; i < _animeDomains.Count; i++)
        {
            var dom = _animeDomains[i];
            if (CurrentTick >= dom.ExpiresAtTick || dom.IsOpenBarrier)
                continue;
            // No Domínio Panteão Absoluto do Arconte, apenas inimigos ficam presos — o próprio Arconte e suas invocações circulam livremente!
            if (string.Equals(dom.SkillId, "arconte_dominio_panteao", StringComparison.Ordinal) &&
                (mover.EntityId == dom.OwnerEntityId || (mover.IsSummon && mover.OwnerEntityId == dom.OwnerEntityId)))
            {
                continue;
            }
            if (!dom.Center.IsSameFloor(from) || !dom.Center.IsSameFloor(to))
                continue;

            var maxR = dom.EffectiveRadiusSqm + 0.24;
            var maxRSq = maxR * maxR;
            var fdx = from.X - dom.Center.X;
            var fdy = from.Y - dom.Center.Y;
            var tdx = to.X - dom.Center.X;
            var tdy = to.Y - dom.Center.Y;
            var fromInside = (fdx * fdx) + (fdy * fdy) <= maxRSq;
            var toInside = (tdx * tdx) + (tdy * tdy) <= maxRSq;
            if (fromInside != toInside)
                return true;
        }
        return false;
    }

    private int PickTenShadowIndexWithLuck(LiveActorState actor)
    {
        var luck = GetEffectiveLuckBonus(actor);
        if (luck <= 0.001)
            return _rng.NextInt(0, CanonicalTenShadows.Length);

        var weights = new int[CanonicalTenShadows.Length];
        var total = 0;
        for (var i = 0; i < CanonicalTenShadows.Length; i++)
        {
            var kind = (TenShadowKind)i;
            var isElite = kind is TenShadowKind.MaxElephant or TenShadowKind.RoundDeer or TenShadowKind.PiercingOx or TenShadowKind.TigerFuneral or TenShadowKind.Mahoraga;
            var w = isElite ? (int)Math.Round(10.0 * (1.0 + (luck * 1.60))) : 10;
            weights[i] = Math.Max(1, w);
            total += weights[i];
        }
        var roll = _rng.NextInt(0, total);
        var acc = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            acc += weights[i];
            if (roll < acc)
                return i;
        }
        return CanonicalTenShadows.Length - 1;
    }

    private void BroadcastActiveTethersSnapshot(TileCoord refPos, List<OutboundEnvelope> outbox)
    {
        var entries = new List<ActiveTetherWireEntry>(_animeTethers.Count);
        foreach (var t in _animeTethers)
        {
            if (CurrentTick >= t.ExpiresAtTick) continue;
            entries.Add(new ActiveTetherWireEntry(
                t.SourceEntityId,
                t.TargetEntityId,
                t.FallbackTile,
                t.Spec.ColorHex,
                t.Spec.StyleKind,
                (ushort)Math.Min(ushort.MaxValue, t.ExpiresAtTick - CurrentTick)));
        }

        var pkt = new ActiveTetherSyncPacket(entries);
        foreach (var player in _actors.Values.Where(IsHumanPlayer))
            outbox.Add(new OutboundEnvelope(player.EntityId, pkt));
    }

    private HashSet<string> GetDeployedCapturedSpiritIds(ulong ownerEntityId)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in _actors.Values)
        {
            if (a.IsSummon && a.OwnerEntityId == ownerEntityId && a.Hp > 0 && !string.IsNullOrEmpty(a.CapturedSpiritId))
                set.Add(a.CapturedSpiritId);
        }
        return set;
    }

    private void CaptureWildMonsterIntoVault(
        LiveActorState capturer,
        LiveActorState wildMonster,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        MonsterTemplateDefinition? tmpl = null;
        if (!string.IsNullOrEmpty(wildMonster.MonsterTemplateId))
            content.Monsters.TryGetValue(wildMonster.MonsterTemplateId, out tmpl);

        var skillIds = tmpl?.SkillIds?.Where(id => content.Skills.ContainsKey(id)).Distinct(StringComparer.Ordinal).ToList() ?? [];
        if (!string.IsNullOrWhiteSpace(wildMonster.TelegraphSkillId) &&
            content.Skills.ContainsKey(wildMonster.TelegraphSkillId) &&
            !skillIds.Contains(wildMonster.TelegraphSkillId, StringComparer.Ordinal))
        {
            skillIds.Add(wildMonster.TelegraphSkillId);
        }

        var spiritId = $"sp_{AllocateObjectSequence()}";
        var entry = new CapturedSpiritEntry(
            SpiritId: spiritId,
            MonsterTemplateId: wildMonster.MonsterTemplateId ?? wildMonster.CharacterId,
            DisplayName: wildMonster.Name,
            Level: Math.Max(1, wildMonster.Level),
            CurrentHp: Math.Max(1, wildMonster.MaxHp),
            MaxHp: Math.Max(1, wildMonster.MaxHp),
            AttackPower: Math.Max(8, wildMonster.BaseAttackPower),
            Defense: Math.Max(0, wildMonster.BaseDefense),
            OutfitId: wildMonster.OutfitId > 0 ? wildMonster.OutfitId : (tmpl?.SpriteOutfitId ?? (ushort)67),
            PreferredAiRangeSqm: Math.Max(1, wildMonster.PreferredAiRangeSqm),
            SkillIds: skillIds,
            IsBoss: wildMonster.IsBoss);

        capturer.CapturedSpirits.Add(entry);
        capturer.PrimaryResource = Math.Min(capturer.MaxPrimaryResource, capturer.PrimaryResource + 18);

        // Agenda respawn normal do monstro selvagem no mundo (sem duplicar loot) e remove a instância selvagem do mapa
        if (!string.IsNullOrEmpty(wildMonster.MonsterTemplateId) && tmpl is not null)
        {
            var respTicks = wildMonster.CalibratedRespawnTicks > 0 ? wildMonster.CalibratedRespawnTicks : 200UL;
            _pendingRespawns.Add(new ScheduledRespawn(CurrentTick + respTicks, wildMonster.MonsterTemplateId, wildMonster.HomeSpawn, wildMonster.OwningHuntId, respTicks));
        }

        // Auto-Mirar Próximo Inimigo também dispara ao capturar/executar o alvo com a Esfera de Absorção!
        TryAutoTargetNextEnemyOnKill(wildMonster, outbox);

        if (capturer.LockedTargetEntityId == wildMonster.EntityId)
            capturer.LockedTargetEntityId = 0;

        DespawnActor(wildMonster.EntityId, outbox);

        if (IsHumanPlayer(capturer))
        {
            outbox.Add(new OutboundEnvelope(
                capturer.EntityId,
                new SystemLogMessagePacket(0, $"CAPTURADA! {entry.DisplayName} (Nv.{entry.Level}, {entry.SkillIds.Count} skill(s)) adicionada ao Acervo ({capturer.CapturedSpirits.Count} no total).")));
            outbox.Add(new OutboundEnvelope(
                capturer.EntityId,
                new VitalsAndCooldownDeltaPacket(capturer.EntityId, capturer.Hp, capturer.MaxHp, capturer.PrimaryResource, capturer.MaxPrimaryResource, null, 0, null, 0)));
        }
    }

    private LiveActorState SpawnCapturedSpiritSummon(
        LiveActorState owner,
        CapturedSpiritEntry spirit,
        TileCoord desiredPos,
        List<OutboundEnvelope> outbox)
    {
        var summonId = AllocateEntityId();
        var sum = new LiveActorState
        {
            EntityId = summonId,
            CharacterId = $"sum_{spirit.SpiritId}",
            Name = spirit.DisplayName,
            MonsterTemplateId = spirit.MonsterTemplateId,
            Level = Math.Max(1, spirit.Level),
            IsMonster = false,
            IsSummon = true,
            IsBoss = false,
            OwnerEntityId = owner.EntityId,
            CapturedSpiritId = spirit.SpiritId,
            SummonExpiresAtTick = ulong.MaxValue, // Fica viva com o conjurador ATE MORRER (sem limite de tempo!)
            OutfitId = spirit.OutfitId > 0 ? spirit.OutfitId : (ushort)67,
            Hp = Math.Clamp(spirit.CurrentHp, 1, Math.Max(1, spirit.MaxHp)),
            MaxHp = Math.Max(1, spirit.MaxHp),
            PrimaryResource = 250,
            MaxPrimaryResource = 250,
            BaseAttackPower = Math.Max(8, spirit.AttackPower),
            BaseDefense = Math.Max(0, spirit.Defense),
            PreferredAiRangeSqm = Math.Max(1, spirit.PreferredAiRangeSqm),
            AutoAttackIntervalTicks = 22
        };
        if (spirit.SkillIds is { Count: > 0 })
            sum.CapturedSkillIds.AddRange(spirit.SkillIds);

        TrySpawnActor(sum, desiredPos, baseStepTicks: 4, outbox);
        return sum;
    }

    private int RecallAllCapturedSpirits(LiveActorState owner, List<OutboundEnvelope> outbox)
    {
        var active = _actors.Values
            .Where(a => a.IsSummon && a.OwnerEntityId == owner.EntityId && !string.IsNullOrEmpty(a.CapturedSpiritId))
            .ToList();
        var count = 0;
        foreach (var sum in active)
        {
            SyncDeployedCapturedSpiritHp(owner, sum);
            DespawnActor(sum.EntityId, outbox);
            count++;
        }
        return count;
    }

    private static void SyncDeployedCapturedSpiritHp(LiveActorState owner, LiveActorState sum)
    {
        if (string.IsNullOrEmpty(sum.CapturedSpiritId))
            return;
        var idx = owner.CapturedSpirits.FindIndex(s => string.Equals(s.SpiritId, sum.CapturedSpiritId, StringComparison.Ordinal));
        if (idx >= 0 && sum.Hp > 0)
            owner.CapturedSpirits[idx] = owner.CapturedSpirits[idx] with { CurrentHp = Math.Clamp(sum.Hp, 1, owner.CapturedSpirits[idx].MaxHp) };
    }

    private void OnCapturedSpiritSummonDied(LiveActorState victim, LiveActorState owner, List<OutboundEnvelope> outbox)
    {
        if (string.IsNullOrEmpty(victim.CapturedSpiritId))
            return;
        owner.CapturedSpirits.RemoveAll(s => string.Equals(s.SpiritId, victim.CapturedSpiritId, StringComparison.Ordinal));
        if (IsHumanPlayer(owner))
        {
            outbox.Add(new OutboundEnvelope(
                owner.EntityId,
                new SystemLogMessagePacket(1, $"Maldicao capturada '{victim.Name}' morreu em combate e foi perdida! Restantes no Acervo: {owner.CapturedSpirits.Count}.")));
        }
    }

    private void HandleAcervoChatCommand(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        if (actor.CapturedSpirits.Count == 0)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Acervo Espiritual vazio (0). Enfraqueca monstros ate 40% HP e use Esfera de Absorcao!")));
            return;
        }
        var deployedIds = GetDeployedCapturedSpiritIds(actor.EntityId);
        var summary = string.Join(" | ", actor.CapturedSpirits.Take(12).Select(s =>
            $"{s.DisplayName} Nv.{s.Level} ({s.SkillIds.Count} sk) [{(deployedIds.Contains(s.SpiritId) ? "CAMPO" : "RESERVA")}]"));
        var extra = actor.CapturedSpirits.Count > 12 ? $" ... (+{actor.CapturedSpirits.Count - 12})" : string.Empty;
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(0, $"Acervo ({actor.CapturedSpirits.Count} total | {deployedIds.Count} em campo): {summary}{extra}")));
    }
}
