using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed partial class LiveActorState
{
    public int EnergyOutput { get; set; } = 20;
    public int EnergyControl { get; set; } = 20;
    public bool BodyReinforcementActive { get; set; }
    public ulong EnergyExhaustedUntilTick { get; set; }
    public ulong ZoneStateUntilTick { get; set; }
    public int SpecialCritStreak { get; set; }
    public ulong SpecialCritChainUntilTick { get; set; }
    public ulong ReverseHealCooldownUntilTick { get; set; }
    public byte? ExplicitEvolutionStage { get; set; }
    public ulong IndividualityBurnoutUntilTick { get; set; }
    public DomainCountermeasureKind ActiveDomainCountermeasure { get; set; } = DomainCountermeasureKind.None;
    public ulong DomainCountermeasureUntilTick { get; set; }
    public ulong DomainCountermeasureCooldownUntilTick { get; set; }
    public List<string> ActiveCatalogVowIds { get; } = [];
    public int UsedVowBudget { get; set; }
    public ulong VowBreakPenaltyUntilTick { get; set; }
    public double VowBreakDamagePenaltyRatio { get; set; }

    public bool IsInZoneState(ulong currentTick) => currentTick < ZoneStateUntilTick;
    public bool IsEnergyExhausted(ulong currentTick) => currentTick < EnergyExhaustedUntilTick;
    public bool IsIndividualityBurnedOut(ulong currentTick) => currentTick < IndividualityBurnoutUntilTick;
    public bool IsUnderVowBreakPenalty(ulong currentTick) => currentTick < VowBreakPenaltyUntilTick;
    public byte GetEffectiveEvolutionStage() => ExplicitEvolutionStage ?? (Level >= 20 ? (byte)3 : Level >= 10 ? (byte)2 : (byte)1);
}

public sealed partial class AuthoritativeWorldLoop
{
    /// <summary>
    /// Ativa ou desativa o Aprimoramento Corporal com Energia (dreno contínuo em segundos).
    /// Bloqueado se o personagem estiver sob Restrição Celeste (sem energia) ou Exaustão de Energia.
    /// </summary>
    public bool TryToggleBodyReinforcement(
        LiveActorState actor,
        bool enable,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        if (!enable)
        {
            actor.BodyReinforcementActive = false;
            return true;
        }

        if (actor.MaxPrimaryResource <= 0 || actor.IsEnergyExhausted(CurrentTick))
            return false;

        var rules = content.EnergyCombatSystems.Energy;
        if (actor.PrimaryResource < rules.BodyReinforcementDrainPerSecond)
            return false;

        actor.BodyReinforcementActive = true;
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"{content.Glossary.Resolve(rules.BodyReinforcementNameKey)} ativado.")));
        return true;
    }

    /// <summary>
    /// Executa Cura Reversa autoritativa: custo alto, Controle mínimo, recarga em segundos,
    /// afinidade em Clérigo/Paladino/Xamã e proibição absoluta de reviver alvos mortos.
    /// </summary>
    public bool TryCastReverseHeal(
        LiveActorState actor,
        ulong targetEntityId,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        var rules = content.EnergyCombatSystems.ReverseHeal;
        if (rules.AllowRevive)
            return false;

        if (CurrentTick < actor.ReverseHealCooldownUntilTick || actor.Hp <= 0 || actor.MaxPrimaryResource <= 0)
            return false;

        var target = targetEntityId == 0 || targetEntityId == actor.EntityId
            ? actor
            : _actors.GetValueOrDefault(targetEntityId);

        // Cura Reversa JAMAIS revive alvos mortos (Hp <= 0) e respeita Voto que proíbe autocura
        if (target is null || target.Hp <= 0)
            return false;
        if (target.EntityId == actor.EntityId && actor.ForbidSelfHealFromVow)
            return false;

        var hasAffinity = rules.AffinityVocationIds is not null &&
            rules.AffinityVocationIds.Any(v => v.Equals(actor.VocationId, StringComparison.OrdinalIgnoreCase));

        var effectiveMinControl = Math.Max(1, rules.MinimumControlRequired - (hasAffinity ? rules.AffinityMinControlDiscount : 0));
        var effectiveControl = GetEffectiveEnergyControl(actor, content);
        if (effectiveControl < effectiveMinControl)
            return false;

        var effectiveCost = hasAffinity
            ? Math.Max(1, (int)Math.Round(rules.EnergyCost * (1.0 - Math.Clamp(rules.AffinityCostDiscountRatio, 0.0, 0.50))))
            : rules.EnergyCost;

        if (actor.PrimaryResource < effectiveCost)
            return false;

        actor.PrimaryResource -= effectiveCost;
        var cdTicks = SimClock.MsToTicks((int)Math.Round(rules.CooldownSeconds * 1000.0));
        actor.ReverseHealCooldownUntilTick = CurrentTick + cdTicks;

        var healAmount = Math.Max(10, (int)Math.Round(rules.BaseHealAmount + (effectiveControl * rules.ControlScalingPerPoint)));
        var beforeHp = target.Hp;
        target.Hp = Math.Min(target.MaxHp, target.Hp + healAmount);
        var actualHeal = target.Hp - beforeHp;

        if (outbox is not null)
        {
            var pos = _grid.GetEntity(target.EntityId)?.Position ?? default;
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, "healing", cdTicks, "reverse_heal", cdTicks)));
            if (actualHeal > 0)
            {
                BroadcastToAoiPlayers(
                    pos,
                    new CombatHitEventPacket(actor.EntityId, target.EntityId, pos, actualHeal, IsHeal: true, IsCritical: false, (byte)DamageElement.Radiant, target.Hp, target.MaxHp),
                    outbox);
            }
        }

        CheckAndApplyEnergyExhaustion(actor, content, outbox);
        return true;
    }

    public int GetEffectiveEnergyOutput(LiveActorState actor, ImmutableWorldContent content)
    {
        var rules = content.EnergyCombatSystems.Energy;
        double output = Math.Max(1, actor.EnergyOutput);
        if (actor.IsInZoneState(CurrentTick))
            output *= 1.0 + rules.ZoneOutputBonusRatio;
        if (actor.IsEnergyExhausted(CurrentTick))
            output *= 1.0 - Math.Clamp(rules.ExhaustionOutputPenaltyRatio, 0.0, 0.75);
        return Math.Max(1, (int)Math.Round(output));
    }

    public int GetEffectiveEnergyControl(LiveActorState actor, ImmutableWorldContent content)
    {
        var rules = content.EnergyCombatSystems.Energy;
        double control = Math.Max(1, actor.EnergyControl);
        if (actor.IsInZoneState(CurrentTick))
            control *= 1.0 + rules.ZoneControlBonusRatio;
        return Math.Max(1, (int)Math.Round(control));
    }

    /// <summary>
    /// Calcula chance determinística do Golpe Crítico Especial ("Faísca Negra"):
    /// base 1%..3% escalada pelo Controle, crescendo em sequência até o teto configurável,
    /// concedendo o estado Zona (em segundos) e restauração de energia.
    /// </summary>
    public double ComputeSpecialCritChance(LiveActorState attacker, ImmutableWorldContent content)
    {
        var sc = content.EnergyCombatSystems.SpecialCrit;
        var controlRatio = Math.Clamp(GetEffectiveEnergyControl(attacker, content) / 100.0, 0.0, 1.0);
        var baseChance = sc.BaseChanceMin + ((sc.BaseChanceMax - sc.BaseChanceMin) * controlRatio);
        var activeStreak = CurrentTick <= attacker.SpecialCritChainUntilTick ? attacker.SpecialCritStreak : 0;
        var luck = GetEffectiveLuckBonus(attacker);
        var total = (baseChance + (activeStreak * sc.ConsecutiveChainBonus)) * (1.0 + (luck * 0.80));
        return Math.Clamp(total, sc.BaseChanceMin, sc.MaxChanceCap);
    }

    private bool TryApplySpecialCritAndEnergyOutput(
        LiveActorState attacker,
        ImmutableWorldContent content,
        ref int damage,
        List<OutboundEnvelope>? outbox,
        bool isHumanPvp = false)
    {
        if (attacker.IsMonster || damage <= 0)
            return false;

        var eRules = content.EnergyCombatSystems.Energy;
        var effOutput = GetEffectiveEnergyOutput(attacker, content);
        var outputFactor = 1.0 + Math.Clamp((effOutput - eRules.BaseOutput) * 0.008, -0.35, 0.75);
        if (attacker.BodyReinforcementActive)
            outputFactor += eRules.BodyReinforcementAttackBonus;

        damage = Math.Max(1, (int)Math.Round(damage * outputFactor));

        var sc = content.EnergyCombatSystems.SpecialCrit;
        var chance = ComputeSpecialCritChance(attacker, content);
        if (_rng.NextDouble01() >= chance)
            return false;

        var critMult = isHumanPvp && content.PvpRules.PvpNormalizationEnabled
            ? Math.Min(sc.DamageMultiplier, content.PvpRules.PvpCritDamageCapMultiplier)
            : sc.DamageMultiplier;
        damage = Math.Max(1, (int)Math.Round(damage * critMult));
        attacker.SpecialCritStreak = CurrentTick <= attacker.SpecialCritChainUntilTick ? attacker.SpecialCritStreak + 1 : 1;
        attacker.SpecialCritChainUntilTick = CurrentTick + SimClock.MsToTicks((int)Math.Round(sc.ChainWindowSeconds * 1000.0));
        attacker.ZoneStateUntilTick = Math.Max(
            attacker.ZoneStateUntilTick,
            CurrentTick + SimClock.MsToTicks((int)Math.Round(sc.ZoneDurationSeconds * 1000.0)));

        if (attacker.MaxPrimaryResource > 0)
            attacker.PrimaryResource = Math.Min(attacker.MaxPrimaryResource, attacker.PrimaryResource + sc.EnergyRestoreOnTrigger);

        outbox?.Add(new OutboundEnvelope(
            attacker.EntityId,
            new SystemLogMessagePacket(2, $"{content.Glossary.Resolve(sc.NameKey)}! ({attacker.SpecialCritStreak}x) — {content.Glossary.Resolve(sc.ZoneStateNameKey)} ativa por {sc.ZoneDurationSeconds:0.#}s.")));
        return true;
    }

    private void StepEnergySystemsPerSecond(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (actor.IsMonster || actor.MaxPrimaryResource <= 0)
            return;

        var eRules = content.EnergyCombatSystems.Energy;

        if (actor.BodyReinforcementActive)
        {
            if (actor.PrimaryResource >= eRules.BodyReinforcementDrainPerSecond)
            {
                actor.PrimaryResource -= eRules.BodyReinforcementDrainPerSecond;
            }
            else
            {
                actor.PrimaryResource = 0;
                actor.BodyReinforcementActive = false;
            }
        }

        if (actor.IsInZoneState(CurrentTick))
        {
            var bonusRegen = Math.Max(1, (int)Math.Round(4 * eRules.ZoneEnergyRegenBonusRatio));
            actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + bonusRegen);
        }

        CheckAndApplyEnergyExhaustion(actor, content, outbox);
    }

    private void CheckAndApplyEnergyExhaustion(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope>? outbox)
    {
        if (actor.MaxPrimaryResource <= 0 || actor.IsEnergyExhausted(CurrentTick))
            return;

        var eRules = content.EnergyCombatSystems.Energy;
        var ratio = (double)actor.PrimaryResource / actor.MaxPrimaryResource;
        if (ratio <= eRules.ExhaustionThresholdRatio)
        {
            actor.BodyReinforcementActive = false;
            var exTicks = SimClock.MsToTicks((int)Math.Round(eRules.ExhaustionDurationSeconds * 1000.0));
            actor.EnergyExhaustedUntilTick = CurrentTick + exTicks;
            outbox?.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(2, $"{content.Glossary.Resolve(eRules.ExhaustionNameKey)} ({eRules.ExhaustionDurationSeconds:0.#}s).")));
        }
    }

    // --- Expansão de Domínio (Evolução III, Queima Temporária e Contramedidas) ---

    public bool CanCastSpatialDomain(LiveActorState actor, ImmutableWorldContent content)
    {
        if (actor.IsMonster)
            return true;
        var dom = content.DomainAndVows.Domain;
        var hasUnlockedDomainInTree = actor.UnlockedTreeSkillIds.Any(id =>
            content.Skills.TryGetValue(id, out var sk) && sk.Targeting == SpatialTargetingMode.SpatialDomain);
        return (actor.GetEffectiveEvolutionStage() >= dom.RequiredEvolutionStage || hasUnlockedDomainInTree)
            && !actor.IsIndividualityBurnedOut(CurrentTick)
            && !actor.IsEnergyExhausted(CurrentTick);
    }

    public void TriggerPostDomainBurnout(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope>? outbox)
    {
        if (actor.IsMonster)
            return;
        var dom = content.DomainAndVows.Domain;
        var burnoutTicks = SimClock.MsToTicks((int)Math.Round(dom.IndividualityBurnoutSeconds * 1000.0));
        actor.IndividualityBurnoutUntilTick = Math.Max(actor.IndividualityBurnoutUntilTick, CurrentTick + burnoutTicks);
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"{content.Glossary.Resolve(dom.BurnoutNameKey)} ativa por {dom.IndividualityBurnoutSeconds:0.#}s após o encerramento do Domínio.")));
    }

    public bool TryActivateDomainCountermeasure(
        LiveActorState actor,
        DomainCountermeasureKind kind,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        if (kind == DomainCountermeasureKind.None || CurrentTick < actor.DomainCountermeasureCooldownUntilTick)
            return false;

        var dom = content.DomainAndVows.Domain;
        var (cost, durSec, cdSec) = kind switch
        {
            DomainCountermeasureKind.SimpleDomain => (dom.SimpleDomainEnergyCost, dom.SimpleDomainDurationSeconds, dom.SimpleDomainCooldownSeconds),
            DomainCountermeasureKind.HollowBasket => (dom.HollowBasketEnergyCost, dom.HollowBasketDurationSeconds, dom.HollowBasketCooldownSeconds),
            DomainCountermeasureKind.FallingBlossom => (dom.FallingBlossomEnergyCost, dom.FallingBlossomDurationSeconds, dom.FallingBlossomCooldownSeconds),
            _ => (0, 0.0, 0.0)
        };

        if (cost <= 0 || actor.PrimaryResource < cost)
            return false;

        actor.PrimaryResource -= cost;
        actor.ActiveDomainCountermeasure = kind;
        actor.DomainCountermeasureUntilTick = CurrentTick + SimClock.MsToTicks((int)Math.Round(durSec * 1000.0));
        actor.DomainCountermeasureCooldownUntilTick = CurrentTick + SimClock.MsToTicks((int)Math.Round(cdSec * 1000.0));
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"Contramedida de Domínio ({kind}) ativa por {durSec:0.#}s.")));
        return true;
    }

    private bool ApplyDomainCountermeasureToSureHit(LiveActorState target, ImmutableWorldContent content, ref int rawDamage)
    {
        if (CurrentTick >= target.DomainCountermeasureUntilTick || target.ActiveDomainCountermeasure == DomainCountermeasureKind.None)
            return true;

        switch (target.ActiveDomainCountermeasure)
        {
            case DomainCountermeasureKind.SimpleDomain:
            case DomainCountermeasureKind.HollowBasket:
                return false; // Anula completamente o acerto garantido enquanto mantido!
            case DomainCountermeasureKind.FallingBlossom:
                var mit = Math.Clamp(content.DomainAndVows.Domain.FallingBlossomSureHitMitigation, 0.10, 0.90);
                rawDamage = Math.Max(1, (int)Math.Round(rawDamage * (1.0 - mit)));
                return true;
            default:
                return true;
        }
    }

    // --- Votos Vinculantes (5 Categorias, Orçamento, Slots e Penalidade por Quebra) ---

    public bool TryBindCatalogVow(
        LiveActorState actor,
        string vowId,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        if (actor.IsUnderVowBreakPenalty(CurrentTick))
            return false;

        var catalog = content.DomainAndVows.Vows;
        var vow = catalog.Vows?.FirstOrDefault(v => v.Id.Equals(vowId, StringComparison.Ordinal));
        if (vow is null)
            return false;

        if (actor.ActiveCatalogVowIds.Contains(vow.Id))
            return false;
        if (actor.ActiveCatalogVowIds.Count >= catalog.MaxVowSlots)
            return false;
        if (actor.UsedVowBudget + vow.BudgetCost > catalog.MaxVowBudget)
            return false;

        actor.ActiveCatalogVowIds.Add(vow.Id);
        actor.ActiveBindingVows.Add(vow.Id);
        actor.UsedVowBudget += vow.BudgetCost;
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"Voto Vinculante firmado: {content.Glossary.Resolve(vow.NameKey)} (orçamento {actor.UsedVowBudget}/{catalog.MaxVowBudget}).")));
        return true;
    }

    public bool BreakCatalogVow(
        LiveActorState actor,
        string vowId,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        if (!actor.ActiveCatalogVowIds.Remove(vowId))
            return false;

        actor.ActiveBindingVows.Remove(vowId);
        var catalog = content.DomainAndVows.Vows;
        var vow = catalog.Vows?.FirstOrDefault(v => v.Id.Equals(vowId, StringComparison.Ordinal));
        var budgetCost = vow?.BudgetCost ?? 0;
        actor.UsedVowBudget = Math.Max(0, actor.UsedVowBudget - budgetCost);

        var penaltySec = vow?.BreakPenaltySeconds ?? catalog.DefaultBreakPenaltySeconds;
        actor.VowBreakPenaltyUntilTick = Math.Max(
            actor.VowBreakPenaltyUntilTick,
            CurrentTick + SimClock.MsToTicks((int)Math.Round(penaltySec * 1000.0)));
        actor.VowBreakDamagePenaltyRatio = Math.Clamp(vow?.BreakDamagePenaltyRatio ?? 0.25, 0.05, 0.60);

        if (actor.MaxPrimaryResource > 0)
        {
            var drain = (int)Math.Round(actor.MaxPrimaryResource * Math.Clamp(vow?.BreakEnergyDrainRatio ?? 0.30, 0.0, 1.0));
            actor.PrimaryResource = Math.Max(0, actor.PrimaryResource - drain);
        }

        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"Voto Vinculante quebrado! Penalidade severa ativa por {penaltySec:0.#}s.")));
        return true;
    }

    public double GetActiveCatalogVowDamageMultiplier(LiveActorState actor, ImmutableWorldContent content)
    {
        double mult = 1.0;
        if (actor.IsUnderVowBreakPenalty(CurrentTick))
            return Math.Max(0.35, 1.0 - actor.VowBreakDamagePenaltyRatio);

        var catalog = content.DomainAndVows.Vows.Vows;
        if (catalog is null || actor.ActiveCatalogVowIds.Count == 0)
            return mult;

        foreach (var vid in actor.ActiveCatalogVowIds)
        {
            var vow = catalog.FirstOrDefault(v => v.Id.Equals(vid, StringComparison.Ordinal));
            if (vow is not null)
                mult += vow.DamageBonusRatio;
        }
        return mult;
    }
}
