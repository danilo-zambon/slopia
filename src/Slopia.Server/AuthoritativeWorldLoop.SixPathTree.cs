using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed partial class AuthoritativeWorldLoop
{
    /// <summary>
    /// Inicializa Vocação (26 classes), monta deterministicamente a Árvore Completa de 6 Caminhos
    /// a partir da semente salva e aplica os atributos base + bônus dos nós/pontes alocados ao ator.
    /// </summary>
    public bool InitializeCharacterVocationAndTree(
        LiveActorState actor,
        string vocationId,
        IReadOnlyList<string> individualityIds,
        ulong treeSeed,
        IEnumerable<string>? allocatedNodes = null,
        int respecCount = 0)
    {
        var content = _contentStore.Current;
        if (!content.Vocations.TryGetValue(vocationId, out var voc))
            return false;

        var tree = SixPathTreeEngine.AssembleCharacterTree(vocationId, individualityIds, treeSeed, content);
        if (!tree.IsValid)
            return false;

        actor.VocationId = voc.Id;
        actor.EnergyBehavior = voc.EnergyBehavior;
        actor.EnergyGainOnHit = voc.EnergyGainOnHit;
        actor.AssembledTree = tree;
        actor.HighestLevelReached = Math.Max(actor.HighestLevelReached, Math.Max(actor.Level, 1));
        actor.RespecCount = Math.Max(0, respecCount);
        actor.AllocatedTreeNodes.Clear();

        if (allocatedNodes is not null)
        {
            foreach (var id in allocatedNodes)
            {
                if (tree.NodesById.ContainsKey(id) || tree.VisibleBridgesById.ContainsKey(id))
                    actor.AllocatedTreeNodes.Add(id);
            }
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
        if (HasArchonIdentity(actor))
            _archonSystemEverActivated = true;
        return true;
    }

    private void ApplyAggregatedVocationAndTreeStats(LiveActorState actor, ImmutableWorldContent content)
    {
        var attrs = actor.AllocatedAttributes;
        var bonuses = AttributeScalingEngine.Compute(attrs, content.AttributeRules);

        var hasUzu = CurrentTick < actor.UzumakiStatsBuffUntilTick;
        var uzuHp = hasUzu ? actor.UzumakiAbsorbedMaxHpBonus : 0;
        var uzuMp = hasUzu ? actor.UzumakiAbsorbedMaxResourceBonus : 0;
        var uzuAtk = hasUzu ? actor.UzumakiAbsorbedAttackBonus : 0;
        var uzuDef = hasUzu ? actor.UzumakiAbsorbedDefenseBonus : 0;
        var uzuMagicDef = hasUzu ? actor.UzumakiAbsorbedMagicDefenseBonus : 0;
        var uzuMight = hasUzu ? actor.UzumakiAbsorbedMightBonus : 0;
        var uzuAgi = hasUzu ? actor.UzumakiAbsorbedAgilityBonus : 0;
        var uzuCrit = hasUzu ? actor.UzumakiAbsorbedCritBonus : 0.0;
        var uzuCritDmg = hasUzu ? actor.UzumakiAbsorbedCritDamageBonus : 0.0;
        var uzuDmgMult = hasUzu ? actor.UzumakiAbsorbedDamageMultBonus : 0.0;
        var uzuCdr = hasUzu ? actor.UzumakiAbsorbedCooldownReductionMs : 0;
        var uzuCdrRatio = hasUzu ? actor.UzumakiAbsorbedCooldownReductionRatio : 0.0;
        var uzuRegen = hasUzu ? actor.UzumakiAbsorbedEnergyRegenBonus : 0;
        var uzuHpRegen = hasUzu ? actor.UzumakiAbsorbedHpRegenBonus : 0;
        var uzuAtkSpeed = hasUzu ? actor.UzumakiAbsorbedAttackSpeedBonus : 0.0;
        var uzuLifesteal = hasUzu ? actor.UzumakiAbsorbedLifestealRatio : 0.0;
        var uzuTenacity = hasUzu ? actor.UzumakiAbsorbedTenacityRatio : 0.0;
        var uzuPen = hasUzu ? actor.UzumakiAbsorbedDefensePenetrationRatio : 0.0;
        var prevTenacity = actor.AttributeTenacityRatio;
        var uzuSummonPow = hasUzu ? actor.UzumakiAbsorbedSummonPowerBonus : 0.0;
        var uzuEvasion = hasUzu ? actor.UzumakiAbsorbedEvasionChance : 0.0;
        var uzuStatusDur = hasUzu ? actor.UzumakiAbsorbedStatusDurationBonus : 0.0;
        var uzuStatusPot = hasUzu ? actor.UzumakiAbsorbedStatusPotencyBonus : 0.0;
        var uzuSummonDur = hasUzu ? actor.UzumakiAbsorbedSummonDurationBonus : 0.0;
        var uzuAreaSize = hasUzu ? actor.UzumakiAbsorbedAreaSizeBonus : 0.0;
        var uzuSkillReset = hasUzu ? actor.UzumakiAbsorbedSkillResetChance : 0.0;
        var uzuLuck = hasUzu ? actor.UzumakiAbsorbedLuckBonus : 0.0;

        // Isolamento estrito 1-para-1: cada atributo altera EXCLUSIVAMENTE o seu único status correspondente!
        actor.Might = attrs.Might + uzuMight;
        actor.Agility = attrs.Agility + actor.EquippedBonusAgility + uzuAgi;
        actor.AttributeDamageMultiplierBonus = bonuses.SkillPowerBonus + uzuDmgMult;
        actor.AttributeCooldownReductionMs = uzuCdr;
        actor.AttributeCooldownReductionRatio = Math.Min(0.75, bonuses.CooldownReductionRatio + uzuCdrRatio);
        actor.AttributeCritChanceBonus = Math.Min(0.85, bonuses.CritChanceBonus + uzuCrit);
        actor.AttributeCritDamageBonus = bonuses.CritDamageBonus + uzuCritDmg;
        actor.AttributeEnergyRegenBonus = bonuses.EnergyRegenPerSecBonus + uzuRegen;
        actor.AttributeHpRegenBonus = bonuses.HpRegenPerSecBonus + uzuHpRegen;
        actor.AttributeAttackSpeedBonus = Math.Min(3.0, bonuses.AttackSpeedBonus + uzuAtkSpeed);
        actor.AttributeMoveSpeedBonus = bonuses.MoveSpeedBonus;
        actor.AttributeLifestealRatio = Math.Min(0.45, bonuses.LifestealRatio + uzuLifesteal);
        actor.AttributeTenacityRatio = Math.Min(0.70, bonuses.TenacityRatio + uzuTenacity);
        actor.AttributeDefensePenetrationRatio = Math.Min(0.70, bonuses.DefensePenetrationRatio + uzuPen);
        actor.AttributeSummonPowerBonus = bonuses.SummonPowerBonus + uzuSummonPow;
        actor.AttributeEvasionChance = Math.Min(0.55, bonuses.EvasionChance + uzuEvasion);
        actor.AttributeStatusDurationBonus = Math.Min(1.50, bonuses.StatusDurationBonus + uzuStatusDur);
        actor.AttributeStatusPotencyBonus = Math.Min(1.50, bonuses.StatusPotencyBonus + uzuStatusPot);
        actor.AttributeSummonDurationBonus = Math.Min(2.00, bonuses.SummonDurationBonus + uzuSummonDur);
        actor.AttributeAreaSizeBonus = Math.Min(1.25, bonuses.AreaSizeBonus + uzuAreaSize);
        actor.AttributeSkillResetChance = Math.Min(0.38, bonuses.SkillResetChance + uzuSkillReset);
        actor.AttributeLuckBonus = Math.Min(0.65, bonuses.LuckBonus + uzuLuck);
        if (actor.AttributeTenacityRatio > prevTenacity)
            TrimActiveDebuffsOnTenacityIncrease(actor, prevTenacity, actor.AttributeTenacityRatio);

        if (actor.AssembledTree is null || !content.Vocations.ContainsKey(actor.VocationId))
        {
            if (actor.ArchonInfiniteStatsActive)
            {
                actor.MaxHp = ArchonCapMaxHp;
                actor.Hp = ArchonCapMaxHp;
                actor.MaxPrimaryResource = ArchonCapMaxResource;
                actor.PrimaryResource = ArchonCapMaxResource;
                actor.BaseAttackPower = ArchonCapAttackPower;
                actor.BaseDefense = ArchonCapDefense;
                actor.BaseMagicDefense = ArchonCapDefense;
            }
            else if (actor.BaseAttackPower >= ArchonCapAttackPower || actor.MaxHp >= ArchonCapMaxHp)
            {
                var lvl = Math.Max(1, actor.Level);
                actor.MaxHp = 150 + (lvl * 25) + bonuses.MaxHpBonus + actor.EquippedBonusMaxHp + uzuHp;
                actor.Hp = Math.Clamp(actor.Hp, 1, actor.MaxHp);
                actor.MaxPrimaryResource = 100 + (lvl * 12) + bonuses.MaxEnergyBonus + uzuMp;
                actor.PrimaryResource = Math.Clamp(actor.PrimaryResource, 0, actor.MaxPrimaryResource);
                actor.BaseAttackPower = 22 + (lvl * 3) + bonuses.AttackBonus + actor.EquippedBonusAttack + uzuAtk;
                actor.BaseDefense = 6 + lvl + bonuses.PhysicalDefenseRawBonus + actor.EquippedBonusDefense + uzuDef;
                actor.BaseMagicDefense = 6 + lvl + bonuses.MagicResistRawBonus + actor.EquippedBonusDefense + uzuMagicDef;
            }
            return;
        }

        var stats = SixPathTreeEngine.AggregateCharacterStats(
            actor.AssembledTree,
            actor.Level,
            actor.AllocatedTreeNodes,
            content);
        var mech = SixPathTreeEngine.AggregateTreeMechanicalEffects(
            actor.AssembledTree,
            actor.AllocatedTreeNodes);

        // Atualiza skills desbloqueadas e passivas reativas ANTES de calcular sinergias do Porão/Isaac
        // (evita que Respec / troca de árvore calcule HP e alcance ranged usando UnlockedTreeSkillIds antigos!)
        actor.TreeDamageMultiplierBonus = stats.TotalDamageMultiplierBonus;
        actor.TreeCooldownReductionMs = stats.TotalCooldownReductionMs;
        actor.TreeEnergyRegenPerSecond = stats.EnergyRegenPerSecond;
        actor.TreeEffects = mech;

        actor.UnlockedTreeSkillIds.Clear();
        actor.BaseUnlockedSkillBar.Clear();
        foreach (var sid in stats.GrantedSkillIds)
        {
            actor.UnlockedTreeSkillIds.Add(sid);
            if (!content.Skills.TryGetValue(sid, out var sk) || !sk.IsPassiveActivation)
                actor.BaseUnlockedSkillBar.Add(sid);
        }
        RefreshEquippedReactiveSkills(actor, content);

        var poraoProf = ComputePoraoSynergyProfile(actor, content);
        actor.MaxHp = stats.MaxHp + bonuses.MaxHpBonus + actor.EquippedBonusMaxHp + uzuHp + poraoProf.MaxHpBonus;
        actor.Hp = Math.Clamp(actor.Hp, 1, actor.MaxHp);
        if (poraoProf.HasTearsPassive)
            actor.AutoAttackRangeSqm = Math.Max(1, (int)MathF.Floor(ComputeEffectivePoraoReachTiles(poraoProf)));
        else if (IsHumanPlayer(actor) && actor.AutoAttackRangeSqm > 1)
            actor.AutoAttackRangeSqm = 1;
        actor.MaxPrimaryResource = stats.MaxEnergy + bonuses.MaxEnergyBonus + uzuMp;
        actor.PrimaryResource = Math.Clamp(actor.PrimaryResource, 0, actor.MaxPrimaryResource);
        actor.BaseAttackPower = stats.AttackPower + bonuses.AttackBonus + actor.EquippedBonusAttack + uzuAtk;
        actor.BaseDefense = stats.Defense + bonuses.PhysicalDefenseRawBonus + actor.EquippedBonusDefense + uzuDef;
        actor.BaseMagicDefense = stats.Defense + bonuses.MagicResistRawBonus + actor.EquippedBonusDefense + uzuMagicDef;
        actor.EnergyBehavior = stats.EnergyBehavior;
        actor.EnergyGainOnHit = stats.EnergyGainOnHit;

        // Skill 1 — Fonte Inesgotável: trava todos os 24 atributos no cap máximo permitido pelo jogo!
        if (actor.ArchonInfiniteStatsActive)
        {
            actor.MaxHp = ArchonCapMaxHp;
            actor.Hp = ArchonCapMaxHp;
            actor.MaxPrimaryResource = ArchonCapMaxResource;
            actor.PrimaryResource = ArchonCapMaxResource;
            actor.BaseAttackPower = ArchonCapAttackPower;
            actor.BaseDefense = ArchonCapDefense;
            actor.BaseMagicDefense = ArchonCapDefense;
            actor.Might = ArchonCapMightAgi;
            actor.Agility = ArchonCapMightAgi;
            actor.AttributeDamageMultiplierBonus = 10.0;
            actor.AttributeCooldownReductionRatio = 0.75;
            actor.AttributeCritChanceBonus = 0.85;
            actor.AttributeCritDamageBonus = 5.0;
            actor.AttributeEnergyRegenBonus = ArchonCapRegenPerSec;
            actor.AttributeHpRegenBonus = ArchonCapRegenPerSec;
            actor.AttributeAttackSpeedBonus = 3.0;
            actor.AttributeMoveSpeedBonus = 1.80;
            actor.AttributeLifestealRatio = 0.45;
            actor.AttributeTenacityRatio = 0.70;
            actor.AttributeDefensePenetrationRatio = 0.70;
            actor.AttributeSummonPowerBonus = 5.0;
            actor.AttributeEvasionChance = 0.55;
            actor.AttributeStatusDurationBonus = 1.50;
            actor.AttributeStatusPotencyBonus = 1.50;
            actor.AttributeSummonDurationBonus = 2.00;
            actor.AttributeAreaSizeBonus = 1.25;
            actor.AttributeSkillResetChance = 0.38;
            actor.AttributeLuckBonus = 0.65;
        }
    }

    private static void RefreshEquippedReactiveSkills(LiveActorState actor, ImmutableWorldContent content)
    {
        actor.EquippedReactiveSkillIds.Clear();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sid in actor.UnlockedTreeSkillIds)
        {
            if (content.Skills.TryGetValue(sid, out var sk) && sk.IsPassiveActivation && seen.Add(sid))
                actor.EquippedReactiveSkillIds.Add(sid);
        }
        foreach (var sid in actor.ActiveEquippedItemSkillIds)
        {
            if (content.Skills.TryGetValue(sid, out var sk) && sk.IsPassiveActivation && seen.Add(sid))
                actor.EquippedReactiveSkillIds.Add(sid);
        }
    }

    public CharacterAttributesSyncPacket BuildAttributesSyncPacket(LiveActorState actor)
    {
        var content = _contentStore.Current;
        var attrs = actor.AllocatedAttributes;
        var attrRules = content.AttributeRules;
        var earnedLevel = Math.Max(actor.Level, actor.HighestLevelReached);
        var maxPts = SixPathTreeEngine.ComputeMaxAttributePointsForLevel(earnedLevel, content.TreeRules);
        var totalCritPermille = (int)Math.Round(GetEffectiveCritChance(actor) * 1000.0);
        var totalCdrMs = actor.TreeCooldownReductionMs + actor.AttributeCooldownReductionMs;
        var totalRegen = Math.Max(5, actor.TreeEnergyRegenPerSecond) + actor.AttributeEnergyRegenBonus;
        if (CurrentTick < actor.AnimeZoneUntilTick)
            totalRegen = (int)Math.Round(totalRegen * 1.20);
        var defMult = GetEffectiveDefenseMultiplier(actor);
        var effArmor = (int)Math.Round(actor.BaseDefense * defMult);
        var physMitPermille = (int)Math.Round(AttributeScalingEngine.ComputeLolMitigationRatio(effArmor, attrRules.ArmorHalfPointK) * 1000.0);
        var baseMr = actor.BaseMagicDefense > 0 ? actor.BaseMagicDefense : actor.BaseDefense;
        var effectiveMr = (int)Math.Round(baseMr * defMult);
        var magicMitPermille = (int)Math.Round(AttributeScalingEngine.ComputeLolMitigationRatio(effectiveMr, attrRules.MagicResistHalfPointK) * 1000.0);
        var critDmgPct = (int)Math.Round((1.50 + GetEffectiveCritDamageBonus(actor)) * 100.0);
        var cdrPermille = (int)Math.Round(Math.Clamp(actor.AttributeCooldownReductionRatio + actor.ItemSynergyCooldownReductionRatio, 0.0, 0.78) * 1000.0);
        var hpRegenPerSec = 2 + Math.Max(0, actor.AttributeHpRegenBonus);
        var effAsBonus = GetEffectiveAttackSpeedBonus(actor);
        var asBonusPermille = (int)Math.Round(effAsBonus * 1000.0);
        var effAutoTicks = ComputeEffectiveAutoAttackIntervalTicks(actor);
        var effAutoMs = effAutoTicks * SimClock.TickDurationMs;
        var rawAgi = Math.Max(0, actor.Agility) * attrRules.MoveSpeedRawPerPoint;
        var moveBonusPermille = (int)Math.Round(AttributeScalingEngine.ComputeHyperbolicRate(rawAgi, attrRules.MoveSpeedMaxBonus, attrRules.MoveSpeedHalfPointK) * 1000.0);
        var skillPowerPermille = (int)Math.Round(actor.AttributeDamageMultiplierBonus * 1000.0);
        var lifestealPermille = (int)Math.Round(Math.Clamp(actor.AttributeLifestealRatio + actor.TreeEffects.LifestealRatio, 0.0, 0.50) * 1000.0);
        var tenacityPermille = (int)Math.Round(GetEffectiveTenacityRatio(actor) * 1000.0);
        var penPermille = (int)Math.Round(GetEffectiveDefensePenetration(actor) * 1000.0);
        var sumPowPermille = (int)Math.Round(actor.AttributeSummonPowerBonus * 1000.0);
        var evasionPermille = (int)Math.Round(GetEffectiveEvasionChance(actor) * 1000.0);
        var statusDurPermille = (int)Math.Round(GetEffectiveStatusDurationBonus(actor) * 1000.0);
        var statusPotPermille = (int)Math.Round(GetEffectiveStatusPotencyBonus(actor) * 1000.0);
        var sumDurPermille = (int)Math.Round(actor.AttributeSummonDurationBonus * 1000.0);
        var areaSizePermille = (int)Math.Round(GetEffectiveAreaSizeBonus(actor) * 1000.0);
        var skillResetPermille = (int)Math.Round(GetEffectiveSkillResetChance(actor) * 1000.0);
        var luckPermille = (int)Math.Round(GetEffectiveLuckBonus(actor) * 1000.0);

        return new CharacterAttributesSyncPacket(
            actor.Level,
            attrs.TotalSpent,
            maxPts,
            attrs.Might,
            attrs.Fortitude,
            attrs.Focus,
            attrs.Willpower,
            attrs.Agility,
            attrs.Precision,
            actor.BaseAttackPower,
            effArmor,
            totalCritPermille,
            totalCdrMs,
            totalRegen,
            DefensePoints: attrs.Defense,
            MaxEnergyPoints: attrs.MaxEnergy,
            CooldownHastePoints: attrs.CooldownHaste,
            AttackSpeedPoints: attrs.AttackSpeed,
            VitalRegenPoints: attrs.VitalRegen,
            CritDamagePoints: attrs.CritDamage,
            MagicResistPoints: attrs.MagicResist,
            LifestealPoints: attrs.Lifesteal,
            TenacityPoints: attrs.Tenacity,
            DefensePenetrationPoints: attrs.DefensePenetration,
            SummonPowerPoints: attrs.SummonPower,
            EvasionPoints: attrs.Evasion,
            PhysicalMitigationPermille: physMitPermille,
            MagicDefense: effectiveMr,
            MagicMitigationPermille: magicMitPermille,
            CritDamagePercent: critDmgPct,
            CooldownReductionPermille: cdrPermille,
            HpRegenPerSec: hpRegenPerSec,
            AttackSpeedBonusPermille: asBonusPermille,
            EffectiveAutoAttackMs: effAutoMs,
            MoveSpeedBonusPermille: moveBonusPermille,
            SkillPowerBonusPermille: skillPowerPermille,
            LifestealPermille: lifestealPermille,
            TenacityPermille: tenacityPermille,
            DefensePenetrationPermille: penPermille,
            SummonPowerBonusPermille: sumPowPermille,
            EvasionPermille: evasionPermille,
            StatusDurationPoints: attrs.StatusDuration,
            StatusDurationBonusPermille: statusDurPermille,
            StatusPotencyPoints: attrs.StatusPotency,
            StatusPotencyBonusPermille: statusPotPermille,
            SummonDurationPoints: attrs.SummonDuration,
            SummonDurationBonusPermille: sumDurPermille,
            AreaSizePoints: attrs.AreaSize,
            AreaSizeBonusPermille: areaSizePermille,
            SkillResetPoints: attrs.SkillResetChance,
            SkillResetChancePermille: skillResetPermille,
            LuckPoints: attrs.Luck,
            LuckBonusPermille: luckPermille);
    }

    private bool HasKanmuruActive(LiveActorState actor) =>
        CurrentTick < actor.GodspeedUntilTick || actor.ActiveSustainedToggles.ContainsKey("relampago_velocidade_divina");

    private bool HasEmperorTimeActive(LiveActorState actor) =>
        actor.ActiveSustainedToggles.ContainsKey("escarlate_tempo_imperador");

    private bool HasGonAdultFormActive(LiveActorState actor) =>
        CurrentTick < actor.AnimeOutputDamageMultiplierUntilTick && actor.AnimeOutputDamageMultiplier >= 1.5;

    private double GetEffectiveAttackSpeedBonus(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 3.50;
        var bonus = Math.Max(0.0, actor.AttributeAttackSpeedBonus);
        if (HasKanmuruActive(actor)) bonus += 0.85;
        if (HasGonAdultFormActive(actor)) bonus += 0.70;
        if (CurrentTick < actor.AnimeZoneUntilTick) bonus += 0.25;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 1.50;
        return Math.Min(3.50, bonus);
    }

    private double GetEffectiveLuckBonus(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 0.65;
        var bonus = Math.Max(0.0, actor.AttributeLuckBonus);
        if (CurrentTick < actor.AnimeZoneUntilTick) bonus += 0.15;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.35;
        return Math.Clamp(bonus, 0.0, 0.65);
    }

    private double GetEffectiveAreaSizeBonus(LiveActorState actor) =>
        actor.ArchonInfiniteStatsActive ? 1.25 : Math.Clamp(actor.AttributeAreaSizeBonus + (CurrentTick < actor.ArchonPantheonBlessingUntilTick ? 0.50 : 0.0), 0.0, 1.25);

    private double GetEffectiveSkillResetChance(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 0.42;
        var baseReset = Math.Max(0.0, actor.AttributeSkillResetChance);
        if (CurrentTick < actor.AnimeZoneUntilTick) baseReset += 0.15;
        var luck = GetEffectiveLuckBonus(actor);
        // Sorte amplifica o Reset de Skill (+60% relativo) e concede até +3% de sorte pura; teto rigoroso em 42%!
        var combined = (baseReset * (1.0 + (luck * 0.60))) + (luck * 0.06);
        return Math.Clamp(combined, 0.0, 0.42);
    }

    private int ScaleAreaRadius(LiveActorState? actor, int baseRadius, int maxRadius = 12, double areaBonusScale = 1.0)
    {
        if (baseRadius <= 0)
            return 0;
        var bonus = actor is not null ? GetEffectiveAreaSizeBonus(actor) * Math.Max(0.1, areaBonusScale) : 0.0;
        if (bonus <= 0.001)
            return baseRadius;
        var scaled = (int)Math.Round(baseRadius * (1.0 + bonus), MidpointRounding.AwayFromZero);
        var maxDelta = areaBonusScale > 1.0 ? 7 : 5;
        return Math.Clamp(scaled, baseRadius, Math.Min(maxRadius, baseRadius + maxDelta));
    }

    private float ScaleAreaVfxTiles(LiveActorState? actor, float baseWorldScale)
    {
        var bonus = actor is not null ? GetEffectiveAreaSizeBonus(actor) : 0.0;
        if (bonus <= 0.001)
            return baseWorldScale;
        return baseWorldScale * (1.0f + MathF.Min(0.85f, (float)bonus));
    }

    private void ExpandAoETilesByAreaBonus(LiveActorState actor, TileCoord casterPos, List<TileCoord> affectedTiles, bool requiresLineOfSight)
    {
        if (affectedTiles.Count < 2)
            return;
        var bonus = GetEffectiveAreaSizeBonus(actor);
        var extraRings = bonus >= 0.72 ? 2 : (bonus >= 0.28 ? 1 : 0);
        if (extraRings <= 0)
            return;

        var existing = new HashSet<TileCoord>(affectedTiles);
        var frontier = new List<TileCoord>(affectedTiles);
        for (var ring = 0; ring < extraRings; ring++)
        {
            var nextRing = new List<TileCoord>();
            for (var i = 0; i < frontier.Count; i++)
            {
                var c = frontier[i];
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var n = new TileCoord(c.X + dx, c.Y + dy, c.Z);
                        if (existing.Contains(n)) continue;
                        if (_grid.BlocksProjectiles(n)) continue;
                        if (requiresLineOfSight && !HasEffectiveLineOfSight(actor.EntityId, casterPos, n)) continue;
                        existing.Add(n);
                        nextRing.Add(n);
                        affectedTiles.Add(n);
                    }
                }
            }
            frontier = nextRing;
            if (frontier.Count == 0) break;
        }
    }

    private double GetEffectiveEvasionChance(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 0.65;
        var bonus = Math.Max(0.0, actor.AttributeEvasionChance);
        if (HasKanmuruActive(actor)) bonus += 0.20;
        if (CurrentTick < actor.TrueStealthUntilTick) bonus += 0.20;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.30;
        var luck = GetEffectiveLuckBonus(actor);
        if (luck > 0.0)
            bonus = (bonus * (1.0 + (luck * 0.20))) + (luck * 0.10);
        return Math.Clamp(bonus, 0.0, 0.65);
    }

    private double GetEffectiveCritChance(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 1.0;
        var bonus = 0.10 + actor.AttributeCritChanceBonus + actor.TreeEffects.CritChanceBonus;
        if (CurrentTick < actor.AnimeZoneUntilTick) bonus += 0.20;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.50;
        var luck = GetEffectiveLuckBonus(actor);
        if (luck > 0.0)
            bonus = (bonus * (1.0 + (luck * 0.25))) + (luck * 0.12);
        return Math.Clamp(bonus, 0.05, 0.90);
    }

    private double GetEffectiveCritDamageBonus(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 5.0;
        var bonus = Math.Max(0.0, actor.AttributeCritDamageBonus);
        if (HasGonAdultFormActive(actor)) bonus += 0.40;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 1.50;
        return bonus;
    }

    private double GetEffectiveDefensePenetration(LiveActorState actor, double skillBonusPen = 0.0)
    {
        if (actor.ArchonInfiniteStatsActive) return 1.0;
        var bonus = Math.Max(0.0, actor.AttributeDefensePenetrationRatio) + Math.Max(0.0, skillBonusPen);
        if (HasGonAdultFormActive(actor)) bonus += 0.35;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.50;
        return Math.Clamp(bonus, 0.0, 0.85);
    }

    private double GetEffectiveStatusDurationBonus(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 1.85;
        var bonus = Math.Max(0.0, actor.AttributeStatusDurationBonus);
        if (HasEmperorTimeActive(actor)) bonus += 0.35;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.80;
        return Math.Min(1.85, bonus);
    }

    private double GetEffectiveStatusPotencyBonus(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive) return 1.85;
        var bonus = Math.Max(0.0, actor.AttributeStatusPotencyBonus);
        if (HasEmperorTimeActive(actor)) bonus += 0.35;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.80;
        return Math.Min(1.85, bonus);
    }

    private double GetEffectiveTenacityRatio(LiveActorState actor)
    {
        if (actor.ArchonInfiniteStatsActive || actor.ArchonInviolableActive) return 1.0;
        var bonus = Math.Max(0.0, actor.AttributeTenacityRatio);
        if (HasEmperorTimeActive(actor)) bonus += 0.25;
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick) bonus += 0.50;
        return Math.Clamp(bonus, 0.0, 0.75);
    }

    private double GetEffectiveDefenseMultiplier(LiveActorState actor) =>
        actor.ArchonInfiniteStatsActive ? 5.0 : (CurrentTick < actor.ArchonPantheonBlessingUntilTick ? 2.5 : (HasEmperorTimeActive(actor) ? 1.25 : 1.0));

    private ushort ComputeEffectiveAutoAttackIntervalTicks(LiveActorState actor)
    {
        var asBonus = GetEffectiveAttackSpeedBonus(actor);
        var mult = 1.0 + Math.Max(0.0, asBonus);
        if (IsHumanPlayer(actor) && HasPoraoTearsPassive(actor))
            mult *= ComputePoraoSynergyProfile(actor, _contentStore.Current).FireRateMultiplier;
        if (mult <= 0.05)
            mult = 0.05;
        var scaled = (int)Math.Round(actor.AutoAttackIntervalTicks / mult);
        return (ushort)Math.Clamp(scaled, 4, ushort.MaxValue);
    }

    private ulong ComputeBuffTicks(LiveActorState? caster, ulong rawTicks)
    {
        if (rawTicks == 0 || rawTicks == ulong.MaxValue)
            return rawTicks;
        var bonus = caster is not null ? GetEffectiveStatusDurationBonus(caster) : 0.0;
        if (bonus <= 0.0)
            return rawTicks;
        return Math.Max(1UL, (ulong)Math.Round(rawTicks * (1.0 + bonus)));
    }

    private ulong ComputeDebuffTicks(LiveActorState? caster, LiveActorState target, ulong rawTicks)
    {
        if (rawTicks == 0)
            return 0;
        var casterMult = caster is not null ? (1.0 + GetEffectiveStatusDurationBonus(caster)) : 1.0;
        var targetTenacityMult = Math.Clamp(1.0 - GetEffectiveTenacityRatio(target), 0.25, 1.0);
        var combined = casterMult * targetTenacityMult;
        if (Math.Abs(combined - 1.0) < 0.0001)
            return rawTicks;
        return Math.Max(2UL, (ulong)Math.Round(rawTicks * combined));
    }

    private ulong ApplyTenacityToCcTicks(LiveActorState target, ulong rawTicks) =>
        ComputeDebuffTicks(null, target, rawTicks);

    private void TrimActiveDebuffsOnTenacityIncrease(LiveActorState actor, double prevTenacity, double nextTenacity)
    {
        if (nextTenacity <= prevTenacity)
            return;
        var prevRemain = Math.Clamp(1.0 - prevTenacity, 0.25, 1.0);
        var nextRemain = Math.Clamp(1.0 - nextTenacity, 0.25, 1.0);
        var shrinkRatio = nextRemain / prevRemain;

        ulong ShrinkUntil(ulong untilTick)
        {
            if (untilTick <= CurrentTick)
                return untilTick;
            var rem = untilTick - CurrentTick;
            return CurrentTick + Math.Max(1UL, (ulong)Math.Round(rem * shrinkRatio));
        }

        actor.MovementLockedUntilTick = ShrinkUntil(actor.MovementLockedUntilTick);
        actor.ZetsuSilencedUntilTick = ShrinkUntil(actor.ZetsuSilencedUntilTick);
        actor.PowerNullifiedUntilTick = ShrinkUntil(actor.PowerNullifiedUntilTick);
        actor.BerserkLossOfControlUntilTick = ShrinkUntil(actor.BerserkLossOfControlUntilTick);
        actor.PuppeteerUntilTick = ShrinkUntil(actor.PuppeteerUntilTick);
        actor.SealedUntilTick = ShrinkUntil(actor.SealedUntilTick);
        if (actor.ActiveSpeedEffectMultiplier < 1.0)
            actor.ActiveSpeedEffectUntilTick = ShrinkUntil(actor.ActiveSpeedEffectUntilTick);

        if (actor.ActiveMarksUntilTick.Count > 0)
        {
            foreach (var key in actor.ActiveMarksUntilTick.Keys.ToList())
                actor.ActiveMarksUntilTick[key] = ShrinkUntil(actor.ActiveMarksUntilTick[key]);
        }

        for (var i = 0; i < actor.ActiveDots.Count; i++)
        {
            var dot = actor.ActiveDots[i];
            if (dot.EndTick > CurrentTick)
                actor.ActiveDots[i] = dot with { EndTick = ShrinkUntil(dot.EndTick) };
        }
    }

    private static ulong ComputeSummonDurationTicks(LiveActorState? owner, ulong rawTicks)
    {
        // Invocações permanentes (ulong.MaxValue) jamais são alteradas!
        if (rawTicks == 0 || rawTicks == ulong.MaxValue)
            return rawTicks;
        var bonus = owner is not null ? Math.Max(0.0, owner.AttributeSummonDurationBonus) : 0.0;
        if (bonus <= 0.0)
            return rawTicks;
        return Math.Max(1UL, (ulong)Math.Round(rawTicks * (1.0 + bonus)));
    }

    private double ApplyBuffPotencyToHaste(LiveActorState? caster, double baseSpeedMult)
    {
        var clamped = Math.Clamp(baseSpeedMult, 1.0, 2.5);
        var bonus = caster is not null ? GetEffectiveStatusPotencyBonus(caster) : 0.0;
        if (bonus <= 0.0)
            return clamped;
        return Math.Clamp(1.0 + ((clamped - 1.0) * (1.0 + bonus)), 1.0, 2.8);
    }

    private double ApplyDebuffPotencyToSlow(LiveActorState? caster, double baseSlowMult)
    {
        var clamped = Math.Clamp(baseSlowMult, 0.30, 0.99);
        var bonus = caster is not null ? GetEffectiveStatusPotencyBonus(caster) : 0.0;
        if (bonus <= 0.0)
            return clamped;
        var reduction = (1.0 - clamped) * (1.0 + bonus);
        return Math.Clamp(1.0 - reduction, 0.20, 0.99);
    }

    private void ApplyOwnerSummonPowerBonus(LiveActorState summon)
    {
        if (!summon.IsSummon || summon.OwnerEntityId == 0)
            return;
        if (!_actors.TryGetValue(summon.OwnerEntityId, out var owner))
            return;

        if (owner.AttributeSummonPowerBonus > 0.0)
        {
            var mult = 1.0 + owner.AttributeSummonPowerBonus;
            summon.MaxHp = Math.Max(1, (int)Math.Round(summon.MaxHp * mult));
            summon.Hp = summon.MaxHp;
            summon.BaseAttackPower = Math.Max(1, (int)Math.Round(summon.BaseAttackPower * mult));
        }

        // Tempo de Invocação: estende automaticamente toda invocação TEMPORÁRIA; permanentes e invocações vinculadas a Domínio permanecem inalteradas!
        if (owner.AttributeSummonDurationBonus > 0.0 &&
            summon.SummonExpiresAtTick > CurrentTick &&
            summon.SummonExpiresAtTick != ulong.MaxValue &&
            string.IsNullOrEmpty(summon.BoundDomainSkillId))
        {
            var baseRemaining = summon.SummonExpiresAtTick - CurrentTick;
            summon.SummonExpiresAtTick = CurrentTick + ComputeSummonDurationTicks(owner, baseRemaining);
        }
    }

    private void EmitCharacterAttributesSync(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        outbox.Add(new OutboundEnvelope(actor.EntityId, BuildAttributesSyncPacket(actor)));
    }

    private void HandleAllocateAttributePointIntent(
        LiveActorState actor,
        AllocateAttributePointIntentPacket intent,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!Enum.IsDefined((StatAttribute)intent.AttributeCode))
            return;

        var attr = (StatAttribute)intent.AttributeCode;
        var amount = Math.Max(1, (int)intent.Amount);
        var earnedLevel = Math.Max(actor.Level, actor.HighestLevelReached);
        var maxPts = SixPathTreeEngine.ComputeMaxAttributePointsForLevel(earnedLevel, content.TreeRules);
        var available = maxPts - actor.AllocatedAttributes.TotalSpent;
        if (available <= 0)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Sem pontos de atributo livres ({actor.AllocatedAttributes.TotalSpent}/{maxPts}).")));
            return;
        }

        var toSpend = Math.Min(amount, available);
        var prevBonuses = AttributeScalingEngine.Compute(actor.AllocatedAttributes, content.AttributeRules);
        actor.AllocatedAttributes = actor.AllocatedAttributes.WithAdded(attr, toSpend);
        var nextBonuses = AttributeScalingEngine.Compute(actor.AllocatedAttributes, content.AttributeRules);

        if (actor.AssembledTree is not null && content.Vocations.ContainsKey(actor.VocationId))
        {
            ApplyAggregatedVocationAndTreeStats(actor, content);
        }
        else
        {
            // Fallback estritamente 1-para-1 para atores sem árvore montada
            actor.MaxHp = Math.Max(1, actor.MaxHp + (nextBonuses.MaxHpBonus - prevBonuses.MaxHpBonus));
            actor.Hp = Math.Clamp(actor.Hp + Math.Max(0, nextBonuses.MaxHpBonus - prevBonuses.MaxHpBonus), 1, actor.MaxHp);
            actor.MaxPrimaryResource = Math.Max(1, actor.MaxPrimaryResource + (nextBonuses.MaxEnergyBonus - prevBonuses.MaxEnergyBonus));
            actor.PrimaryResource = Math.Clamp(actor.PrimaryResource + Math.Max(0, nextBonuses.MaxEnergyBonus - prevBonuses.MaxEnergyBonus), 0, actor.MaxPrimaryResource);
            actor.BaseAttackPower = Math.Max(1, actor.BaseAttackPower + (nextBonuses.AttackBonus - prevBonuses.AttackBonus));
            actor.BaseDefense = Math.Max(0, actor.BaseDefense + (nextBonuses.PhysicalDefenseRawBonus - prevBonuses.PhysicalDefenseRawBonus));
            actor.BaseMagicDefense = Math.Max(0, actor.BaseMagicDefense + (nextBonuses.MagicResistRawBonus - prevBonuses.MagicResistRawBonus));
            ApplyAggregatedVocationAndTreeStats(actor, content);
        }

        EmitCharacterAttributesSync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private void HandleRespecAttributesIntent(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.AllocatedAttributes.TotalSpent <= 0)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Nenhum ponto de atributo alocado para redistribuir.")));
            return;
        }

        const int respecAttrCost = 100;
        if (actor.Gold < respecAttrCost)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Ouro insuficiente para redistribuir atributos ({actor.Gold}/{respecAttrCost}g).")));
            return;
        }

        actor.Gold -= respecAttrCost;
        actor.AllocatedAttributes = new CharacterAttributeAllocation();
        ApplyAggregatedVocationAndTreeStats(actor, content);

        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Atributos redistribuídos por {respecAttrCost} ouro.")));
        EmitCharacterAttributesSync(actor, outbox);
        SendInventorySync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private static void HandleUpdateHotbarIntent(
        LiveActorState actor,
        UpdateHotbarIntentPacket intent,
        List<OutboundEnvelope> outbox)
    {
        actor.SavedHotbarSlots.Clear();
        foreach (var s in intent.Slots.Take(12))
        {
            if (s.SlotIndex >= 12)
                continue;
            actor.SavedHotbarSlots.Add(s with { TargetId = s.TargetId ?? string.Empty });
        }
        outbox.Add(new OutboundEnvelope(actor.EntityId, new CharacterHotbarSyncPacket(actor.SavedHotbarSlots.ToList())));
    }

    private void HandleUpdateAutoCombatConfigIntent(
        LiveActorState actor,
        UpdateAutoCombatConfigIntentPacket intent,
        List<OutboundEnvelope> outbox)
    {
        var cfg = intent.Config;
        var cleanOrder = (cfg.SkillPriorityOrder ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .Take(24)
            .ToList();

        var wasAutoEquip = actor.AutoCombatConfig.AutoEquipBestItemsEnabled;
        actor.AutoCombatConfig = new AutoCombatConfigWireData(
            cfg.AutoCombatEnabled,
            cleanOrder,
            cfg.AutoHpPotionEnabled,
            (byte)Math.Clamp((int)cfg.HpPotionThresholdPercent, 10, 99),
            cfg.AutoMpPotionEnabled,
            (byte)Math.Clamp((int)cfg.MpPotionThresholdPercent, 10, 99),
            cfg.AutoLootEnabled,
            cfg.AutoEquipBestItemsEnabled,
            cfg.AutoTargetNextEnemyEnabled,
            cfg.LootRarityFilterEnabled,
            (byte)(cfg.IgnoredLootRarityMask & 0x1F));

        if (actor.AutoCombatConfig.AutoCombatEnabled || actor.AutoCombatConfig.AutoHpPotionEnabled || actor.AutoCombatConfig.AutoMpPotionEnabled ||
            actor.AutoCombatConfig.AutoLootEnabled || actor.AutoCombatConfig.AutoEquipBestItemsEnabled || actor.AutoCombatConfig.AutoTargetNextEnemyEnabled)
            _autoCombatActorIds.Add(actor.EntityId);
        else
            _autoCombatActorIds.Remove(actor.EntityId);

        outbox.Add(new OutboundEnvelope(actor.EntityId, new AutoCombatConfigSyncPacket(actor.AutoCombatConfig)));
        if (!wasAutoEquip && actor.AutoCombatConfig.AutoEquipBestItemsEnabled)
            TryAutoEquipBestItems(actor, _contentStore.Current, outbox);
    }

    private void StepPlayerAutoCombatAndPotions(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (_autoCombatActorIds.Count == 0)
            return;

        var activeIds = new List<ulong>(_autoCombatActorIds);
        activeIds.Sort();

        for (var idx = 0; idx < activeIds.Count; idx++)
        {
            var actorId = activeIds[idx];
            if (!_actors.TryGetValue(actorId, out var actor) || !IsHumanPlayer(actor))
            {
                _autoCombatActorIds.Remove(actorId);
                continue;
            }
            if (actor.Hp <= 0)
                continue;

            var cfg = actor.AutoCombatConfig;
            if (!cfg.AutoCombatEnabled && !cfg.AutoHpPotionEnabled && !cfg.AutoMpPotionEnabled &&
                !cfg.AutoLootEnabled && !cfg.AutoEquipBestItemsEnabled && !cfg.AutoTargetNextEnemyEnabled)
                continue;

            if (actor.IsIsolatedInPocketOrCapsule || IsActorFrozenByTimeStop(actor))
                continue;

            // 1 & 2. Auto-Poção de Vida e Auto-Poção de Mana (independentes, funcionam fora/em combate, mesmo sob stun/root ou Voto Vinculativo!)
            var needHp = cfg.AutoHpPotionEnabled &&
                actor.MaxHp > 0 &&
                actor.Hp < actor.MaxHp &&
                (actor.Hp * 100L) <= (actor.MaxHp * (long)cfg.HpPotionThresholdPercent);
            var needMp = cfg.AutoMpPotionEnabled &&
                actor.MaxPrimaryResource > 0 &&
                actor.PrimaryResource < actor.MaxPrimaryResource &&
                (actor.PrimaryResource * 100L) <= (actor.MaxPrimaryResource * (long)cfg.MpPotionThresholdPercent);

            if ((needHp || needMp) && CurrentTick >= actor.NextItemUseAllowedTick)
            {
                var hpCritical = needHp && (actor.Hp * 100L) <= (actor.MaxHp * 25L);
                // Alterna entre HP e MP quando ambos estão abaixo do limiar (exceto se HP estiver crítico <= 25%)
                var tryHpFirst = needHp && (!needMp || hpCritical || !actor.LastAutoPotionWasHp);

                var drank = false;
                if (tryHpFirst)
                {
                    var hpPotion = FindBestCarriedConsumable(actor, content, requireHp: true, requireResource: false);
                    if (hpPotion is not null)
                    {
                        HandleUseItemIntent(actor, new UseItemIntentPacket(hpPotion.InstanceId, actor.EntityId, null), content, outbox);
                        actor.LastAutoPotionWasHp = true;
                        drank = true;
                    }
                    else if (CurrentTick >= actor.LastAutoPotionEmptyNoticeTick)
                    {
                        actor.LastAutoPotionEmptyNoticeTick = CurrentTick + 200;
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Auto-Pocao: sem pocao de Vida utilizavel na mochila.")));
                    }
                }

                if (!drank && needMp && CurrentTick >= actor.NextItemUseAllowedTick)
                {
                    var mpPotion = FindBestCarriedConsumable(actor, content, requireHp: false, requireResource: true);
                    if (mpPotion is not null)
                    {
                        HandleUseItemIntent(actor, new UseItemIntentPacket(mpPotion.InstanceId, actor.EntityId, null), content, outbox);
                        actor.LastAutoPotionWasHp = false;
                        drank = true;
                    }
                    else if (CurrentTick >= actor.LastAutoPotionEmptyNoticeTick)
                    {
                        actor.LastAutoPotionEmptyNoticeTick = CurrentTick + 200;
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Auto-Pocao: sem pocao de Mana utilizavel na mochila.")));
                    }
                }

                // Se tentou MP primeiro e estava sem MP, mas precisa de HP -> tenta HP imediatamente!
                if (!drank && !tryHpFirst && needHp && CurrentTick >= actor.NextItemUseAllowedTick)
                {
                    var hpPotion = FindBestCarriedConsumable(actor, content, requireHp: true, requireResource: false);
                    if (hpPotion is not null)
                    {
                        HandleUseItemIntent(actor, new UseItemIntentPacket(hpPotion.InstanceId, actor.EntityId, null), content, outbox);
                        actor.LastAutoPotionWasHp = true;
                    }
                }
            }

            // 2B. Auto-Loot por proximidade (saqueia automaticamente corpos adjacentes no mesmo andar com prioridade permitida)
            if (cfg.AutoLootEnabled && _worldCorpses.Count > 0 && _grid.GetEntity(actor.EntityId) is { } lootActorBody)
            {
                List<string>? nearbyCorpseIds = null;
                foreach (var corpse in _worldCorpses.Values)
                {
                    if (!lootActorBody.Position.IsSameFloor(corpse.Position) ||
                        lootActorBody.Position.ChebyshevDistance2D(corpse.Position) > 1)
                        continue;

                    var hasPriority = string.IsNullOrEmpty(corpse.KillerCharacterId)
                        || string.Equals(actor.CharacterId, corpse.KillerCharacterId, StringComparison.Ordinal)
                        || (!string.IsNullOrEmpty(corpse.KillerPartyId) && corpse.KillerPartyId == actor.PartyId);
                    if (CurrentTick < corpse.PriorityLootUntilTick && !hasPriority)
                        continue;

                    nearbyCorpseIds ??= [];
                    nearbyCorpseIds.Add(corpse.CorpseId);
                }

                if (nearbyCorpseIds is not null)
                {
                    nearbyCorpseIds.Sort(StringComparer.Ordinal);
                    foreach (var cid in nearbyCorpseIds)
                    {
                        var suppressNotice = CurrentTick < actor.LastAutoLootFullNoticeTick;
                        if (TryLootWorldCorpse(cid, actor, out var autoGold, out var autoItems, outbox, bypassDistanceCheck: false, suppressCapFullNotice: suppressNotice, suppressFilterNotice: true))
                        {
                            outbox.Add(new OutboundEnvelope(
                                actor.EntityId,
                                new SystemLogMessagePacket(0, $"Auto-Loot: +{autoGold} ouro, {autoItems} item(ns).")));
                        }
                        else if (_worldCorpses.ContainsKey(cid))
                        {
                            actor.LastAutoLootFullNoticeTick = CurrentTick + 100;
                        }
                    }
                }
            }

            // 2C. Auto-Equip contínuo: reconcilia automaticamente qualquer equipamento melhor na mochila enquanto a opção estiver ligada
            if (cfg.AutoEquipBestItemsEnabled && (CurrentTick % 4 == 0))
            {
                TryAutoEquipBestItems(actor, content, outbox);
            }

            // 3. Combate Automático Inteligente com Fila Prioritária de Skills
            // (se a skill #1 está em cooldown/fora de alcance/desnecessária, lança imediatamente #2, #3... sem travar!)
            if (!cfg.AutoCombatEnabled || cfg.SkillPriorityOrder.Count == 0)
                continue;
            if (CurrentTick < actor.GlobalCooldownUntilTick ||
                CurrentTick < actor.BerserkLossOfControlUntilTick ||
                CurrentTick < actor.PuppeteerUntilTick)
                continue;
            if (actor.LockedTargetEntityId == 0 ||
                !_actors.TryGetValue(actor.LockedTargetEntityId, out var target) ||
                target.Hp <= 0 ||
                target.EntityId == actor.EntityId)
                continue;

            var casterBody = _grid.GetEntity(actor.EntityId);
            var targetBody = _grid.GetEntity(target.EntityId);
            if (casterBody is null || targetBody is null || !casterBody.Position.IsSameFloor(targetBody.Position))
            {
                actor.LockedTargetEntityId = 0;
                continue;
            }

            var dist = casterBody.Position.ChebyshevDistance2D(targetBody.Position);
            var facing = GridDirectionExtensions.FromVector(
                targetBody.Position.X - casterBody.Position.X,
                targetBody.Position.Y - casterBody.Position.Y,
                casterBody.Facing);

            // Se uma skill da fila substituiu temporariamente as skills do personagem (P07/P10),
            // expande suas skills temporárias exatamente na posição de prioridade dela!
            IReadOnlyList<string> effectiveOrder = cfg.SkillPriorityOrder;
            if (actor.ActiveOverrideSkillIds.Count > 0 &&
                !string.IsNullOrWhiteSpace(actor.ActiveOverrideSourceSkillId) &&
                cfg.SkillPriorityOrder.Contains(actor.ActiveOverrideSourceSkillId, StringComparer.Ordinal))
            {
                var expanded = new List<string>(cfg.SkillPriorityOrder.Count + actor.ActiveOverrideSkillIds.Count);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sid in cfg.SkillPriorityOrder)
                {
                    if (string.Equals(sid, actor.ActiveOverrideSourceSkillId, StringComparison.Ordinal))
                    {
                        foreach (var ovId in actor.ActiveOverrideSkillIds)
                        {
                            if (!string.IsNullOrWhiteSpace(ovId) && seen.Add(ovId))
                                expanded.Add(ovId);
                        }
                    }
                    else if (seen.Add(sid))
                    {
                        expanded.Add(sid);
                    }
                }
                effectiveOrder = expanded;
            }

            // Se a skill do Yuta que copia skills ("espelho_lamina_copiada") estiver na fila do Combate Automático,
            // também expande e dispara automaticamente as skills copiadas no Grimório!
            if (actor.CopiedSkillVault.Count > 0 &&
                effectiveOrder.Contains("espelho_lamina_copiada", StringComparer.Ordinal))
            {
                var expandedCopied = new List<string>(effectiveOrder.Count + actor.CopiedSkillVault.Count);
                var seenCopied = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sid in effectiveOrder)
                {
                    if (seenCopied.Add(sid))
                        expandedCopied.Add(sid);
                    if (string.Equals(sid, "espelho_lamina_copiada", StringComparison.Ordinal))
                    {
                        foreach (var csid in actor.GetOrderedCopiedSkillIds())
                        {
                            if (!string.IsNullOrWhiteSpace(csid) &&
                                !string.Equals(csid, "espelho_lamina_copiada", StringComparison.Ordinal) &&
                                seenCopied.Add(csid))
                            {
                                expandedCopied.Add(csid);
                            }
                        }
                    }
                }
                effectiveOrder = expandedCopied;
            }

            var isStunnedOrRooted = CurrentTick < actor.MovementLockedUntilTick;
            for (var sIdx = 0; sIdx < effectiveOrder.Count; sIdx++)
            {
                var skillId = effectiveOrder[sIdx];
                if (!content.Skills.TryGetValue(skillId, out var skill))
                    continue;
                if (skill.IsPassiveActivation)
                    continue;
                if (skill.IsSustainedToggle && actor.ActiveSustainedToggles.ContainsKey(skill.Id))
                    continue;
                if (skill.IsUnrestrictedZeroCooldown)
                {
                    if (IsArchonSkillAlreadyActiveForAutoCombat(actor, skill.Id))
                        continue;
                    if (CurrentTick < actor.NextAutoCombatZeroCdTick)
                        continue;
                }
                if (SkillKillSwitch.IsSkillDisabled(skill.Id))
                    continue;
                if (actor.RestrictCastToOverrideBar && actor.ActiveOverrideSkillIds.Count > 0 && !actor.ActiveOverrideSkillIds.Contains(skill.Id))
                    continue;
                if (!IsSkillAllowedForHumanCast(actor, skill))
                    continue;

                // Se está sob stun/root, só permite skills de purificação/cura de emergência (ex.: Corrente Sagrada)!
                var canCastWhileCc = skill.Choreography?.Steps is { Count: > 0 } ccSteps && ccSteps.Any(st => st.CleanseDebuffs);
                if (isStunnedOrRooted && !canCastWhileCc)
                    continue;

                if (IsSkillConsideredOffensive(skill) && _grid.IsProtectionZone(casterBody.Position))
                    continue;
                if (actor.PrimaryResource < skill.ResourceCost)
                    continue;
                if (actor.ExhaustUntilTick.TryGetValue(skill.ExhaustGroupId, out var exUntil) && CurrentTick < exUntil)
                    continue;
                if (actor.SkillCooldownUntilTick.TryGetValue(skill.Id, out var skUntil) && CurrentTick < skUntil)
                    continue;

                var maxRange = skill.Targeting switch
                {
                    SpatialTargetingMode.Self or SpatialTargetingMode.CenteredMask => Math.Max(2, skill.RangeSqm),
                    SpatialTargetingMode.SpatialDomain => Math.Max(4, skill.RangeSqm),
                    _ => Math.Max(1, skill.RangeSqm > 0 ? skill.RangeSqm : 1)
                };
                if (dist > maxRange)
                    continue;

                if (skill.RequiresLineOfSight && skill.Targeting != SpatialTargetingMode.Self &&
                    !_grid.HasLineOfSight(casterBody.Position, targetBody.Position))
                    continue;

                if (!ShouldAutoCombatCastSkillSmart(actor, skill, target, dist, isStunnedOrRooted))
                    continue;

                var prevGcd = actor.GlobalCooldownUntilTick;
                var prevToggleCount = actor.ActiveSustainedToggles.Count;
                HandleUseSkillIntent(actor, new UseSkillIntentPacket(skill.Id, facing, target.EntityId, targetBody.Position), content, outbox);
                if (skill.IsUnrestrictedZeroCooldown)
                {
                    actor.NextAutoCombatZeroCdTick = CurrentTick + 16; // cadência segura no Auto-Combat (cast manual segue 0s CD!)
                    break;
                }
                if (actor.GlobalCooldownUntilTick > prevGcd ||
                    actor.ActiveChannel is not null ||
                    actor.ActiveSustainedToggles.Count > prevToggleCount)
                {
                    break;
                }
            }
        }
    }

    private bool ShouldAutoCombatCastSkillSmart(
        LiveActorState actor,
        SpatialSkillDefinition skill,
        LiveActorState target,
        int dist,
        bool isStunnedOrRooted)
    {
        var choreo = skill.Choreography;
        var steps = choreo?.Steps;
        var hasSteps = steps is { Count: > 0 };

        // 1. Skills de cura / purificação puras: só usa se HP < 75% ou sob CC/debuff!
        var isPureHealOrCleanse = !IsSkillConsideredOffensive(skill) &&
            ((hasSteps && steps!.Any(st => st.HealSelfPotency > 0 || st.CleanseDebuffs)) ||
             skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectHeal) ||
             skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.ShieldBarrier && skill.Effects.Count == 1 && !hasSteps));
        if (isPureHealOrCleanse)
        {
            var hasHealStep = (hasSteps && steps!.Any(st => st.HealSelfPotency > 0 || st.CleanseDebuffs)) ||
                              skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectHeal);
            if (hasHealStep)
            {
                var hpRatio = actor.MaxHp > 0 ? (double)actor.Hp / actor.MaxHp : 1.0;
                return hpRatio < 0.75 || isStunnedOrRooted || actor.ActiveSpeedEffectMultiplier < 0.9;
            }
        }

        // 2. Barreira reflexiva / Parry: só usa quando o inimigo está por perto (<= 5 SQMs) e a barreira não está ativa
        if (hasSteps && steps!.Any(st => st.Kind == ChoreographyStepKind.ReflectiveWordBarrier))
        {
            if (CurrentTick < actor.ReflectiveWordBarrierUntilTick)
                return false;
            return dist <= 5 || actor.Hp < actor.MaxHp * 0.85;
        }

        // 3. Captura de Maldição (Geto): só usa em monstros selvagens capturáveis (<= 40% HP ou 10 níveis abaixo)
        if (hasSteps && steps!.Any(st => st.Kind == ChoreographyStepKind.AbsorbCurseOrb))
        {
            if (!target.IsMonster || target.IsSummon || target.IsTrainingDummy || target.IsNpc)
                return false;
            var hpPct = target.MaxHp > 0 ? (double)target.Hp / target.MaxHp : 1.0;
            return hpPct <= 0.40 || (actor.Level - target.Level) >= 10;
        }

        // 4. Invocar Maldição / Liberar Exército (Geto): só usa se houver maldição na reserva (nunca recolhe o exército no meio da luta!)
        if (hasSteps && steps!.Any(st => st.Kind is ChoreographyStepKind.SummonCapturedSpirit or ChoreographyStepKind.DeployOrRecallCapturedArmy))
        {
            if (actor.CapturedSpirits.Count == 0)
                return false;
            var deployed = GetDeployedCapturedSpiritIds(actor.EntityId);
            return actor.CapturedSpirits.Any(s => !deployed.Contains(s.SpiritId));
        }

        // 5. Ativas Passivas (Toggle): só liga se tiver recurso/vida saudável para sustentar
        if (skill.IsSustainedToggle && choreo?.SustainedToggle is { } tog)
        {
            if (tog.ResourceDrainPerSecond > 0 && actor.PrimaryResource < actor.MaxPrimaryResource * 0.35)
                return false;
            if (tog.HpDrainPerSecond > 0 && actor.Hp < actor.MaxHp * 0.45)
                return false;
        }

        // 6. Zetsu/Correntes de controle puro sem dano alto: evita gastar se alvo já está sob Zetsu/stun
        if (hasSteps && steps!.Any(st => st.Kind == ChoreographyStepKind.ChainJailZetsuBind) &&
            CurrentTick < target.ZetsuSilencedUntilTick)
            return false;

        return true;
    }

    private static OwnedItemStack? FindBestCarriedConsumable(
        LiveActorState actor,
        ImmutableWorldContent content,
        bool requireHp,
        bool requireResource)
    {
        OwnedItemStack? bestSelf = null;
        var bestSelfScore = 0;
        OwnedItemStack? bestFallback = null;
        var bestFallbackScore = 0;

        for (var i = 0; i < actor.CarriedItems.Count; i++)
        {
            var item = actor.CarriedItems[i];
            if (item.Quantity <= 0 || item.EquippedSlot.HasValue)
                continue;
            if (!content.Items.TryGetValue(item.TemplateId, out var tmpl) || tmpl.Slot != EquipmentSlotKind.Consumable)
                continue;
            if (actor.Level < tmpl.RequiredLevel)
                continue;
            if (!string.IsNullOrWhiteSpace(tmpl.GrantedSkillId))
                continue;
            if (requireHp && tmpl.RestoreHpAmount <= 0)
                continue;
            if (requireResource && tmpl.RestoreResourceAmount <= 0)
                continue;

            var score = requireHp ? tmpl.RestoreHpAmount : tmpl.RestoreResourceAmount;
            if (tmpl.UsageTarget == ItemUsageTargetKind.Self)
            {
                if (score > bestSelfScore)
                {
                    bestSelfScore = score;
                    bestSelf = item;
                }
            }
            else if (tmpl.UsageTarget == ItemUsageTargetKind.TargetActor && score > bestFallbackScore)
            {
                bestFallbackScore = score;
                bestFallback = item;
            }
        }
        return bestSelf ?? bestFallback;
    }

    private bool IsSkillAllowedForHumanCast(LiveActorState actor, SpatialSkillDefinition skill)
    {
        if (skill.Scope == SkillScope.Item)
            return actor.ActiveEquippedItemSkillIds.Contains(skill.Id);

        if (!EnforceTreeSkillUnlock || actor.AssembledTree is null)
            return true;

        if (actor.UnlockedTreeSkillIds.Contains(skill.Id))
            return true;
        if (actor.CopiedSkillVault.Contains(skill.Id))
            return true;
        if (actor.ActiveOverrideSkillIds.Contains(skill.Id))
            return true;
        if (actor.DynamicMutatedSkillVaultUntilTick.TryGetValue(skill.Id, out var until) && CurrentTick < until)
            return true;

        return false;
    }

    private void HandleAllocateTreeNodeIntent(
        LiveActorState actor,
        AllocateTreeNodeIntentPacket intent,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.AssembledTree is null)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Árvore de individualidades não inicializada.")));
            return;
        }

        if (!SixPathTreeEngine.TryAllocateNodeOrBridge(
                actor.AssembledTree,
                intent.TargetNodeOrBridgeId,
                actor.Level,
                actor.AllocatedTreeNodes,
                content.TreeRules,
                out _,
                out var failureReason,
                highestLevelReached: actor.HighestLevelReached))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, failureReason ?? "Não foi possível alocar o nó.")));
            return;
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
        EmitCharacterTreeSync(actor, content, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private void HandleRespecTreeIntent(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.AssembledTree is null)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Árvore de individualidades não inicializada.")));
            return;
        }

        var gold = actor.IsAdminAccount ? AdminInfiniteGoldAmount : actor.Gold;
        var respecs = actor.RespecCount;
        if (!SixPathTreeEngine.TryPaidRespec(
                actor.AllocatedTreeNodes,
                ref gold,
                ref respecs,
                content.TreeRules,
                out var goldPaid,
                out var failureReason))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, failureReason ?? "Não foi possível redistribuir pontos.")));
            return;
        }

        actor.Gold = actor.IsAdminAccount ? AdminInfiniteGoldAmount : gold;
        actor.RespecCount = respecs;
        WipeAllCharacterSkillsBuffsAndEffects(actor, content, outbox);
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Pontos redistribuídos por {goldPaid} ouro. Todos os buffs, relíquias, invocações e skills da árvore foram zerados.")));
        EmitCharacterTreeSync(actor, content, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        SendInventorySync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    /// <summary>
    /// Zera integralmente TODOS os buffs, toggles, relíquias do Porão/Isaac, efeitos do Arconte,
    /// invocações, domínios, elos, cofres de skills e atalhos da árvore — deixando o personagem limpo
    /// como se nunca tivesse alocado nenhum ponto na Skill Tree!
    /// </summary>
    private void WipeAllCharacterSkillsBuffsAndEffects(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // 1. Desliga todas as ativas passivas (toggles) sustentadas + efeitos do Arconte
        DeactivateAllSustainedToggles(actor, content, outbox);
        actor.ActiveSustainedToggles.Clear();
        ClearAllArchonEffectsForOwner(actor, outbox);

        // 2. Zera 100% do estado do Porão / Isaac (relíquias, projéteis, moscas/aranhas, poças, alcance, vidas extras, picos e caches)
        actor.PoraoRelics.Clear();
        actor.PoraoFifoCursor = 0;
        actor.SelectedPoraoSlotIndex = -1;
        actor.NextPoraoRelicGenTick = 0;
        actor.HolyMantleReadyAtTick = 0;
        actor.PeakPoraoDamageMult = 1.0;
        actor.PeakPoraoFireRateMult = 1.0;
        actor.PoraoDeadEyeStreak = 0;
        actor.PoraoLastActionTick = 0;
        actor.PoraoInvulnerableUntilTick = 0;
        actor.PoraoExtraLivesRemaining = 0;
        actor.PoraoLastTrackedExtraLifeItems = 0;
        actor.NextPoraoPeriodicActiveTick = 0;
        actor.PoraoDamageBoostUntilTick = 0;
        actor.PoraoDamageBoostMult = 1.0;
        actor.NextPoraoCreepStepTick = 0;
        _poraoProjectiles.RemoveAll(p => p.OwnerEntityId == actor.EntityId);
        _poraoSwarm.RemoveAll(m => m.OwnerEntityId == actor.EntityId);
        _poraoCreeps.RemoveAll(c => c.OwnerEntityId == actor.EntityId);
        _activeCSectionFetuses.RemoveAll(f => f.OwnerEntityId == actor.EntityId);
        _tickPoraoProfileCache.Remove(actor.EntityId);
        actor.AutoAttackRangeSqm = 1;

        // 3. Zera todos os buffs temporários, formas, adaptações, Uzumaki, escudos, auras, canais e substituições
        actor.ActiveChannel = null;
        actor.InfinityBarrierUntilTick = 0;
        actor.GodspeedUntilTick = 0;
        actor.WhirlwindCounterIcdUntilTick = 0;
        actor.AnimeZoneUntilTick = 0;
        actor.AnimeVowFormUntilTick = 0;
        actor.AnimeOutputDamageMultiplier = 1.0;
        actor.AnimeOutputDamageMultiplierUntilTick = 0;
        actor.AnimePostFormExhaustPendingAtTick = 0;
        actor.AnimePostFormExhaustDurationTicks = 0;
        actor.InfinityEnergyDrainPerSec = 0;
        actor.ActivePersistentAuraAssetId = null;
        actor.ActivePersistentAuraUntilTick = 0;
        actor.GodspeedCounterVfxAssetId = null;
        actor.CurseStockpileStacks = 0;
        actor.ReflectiveWordBarrierUntilTick = 0;
        actor.HasActiveAdaptationWheel = false;
        actor.WheelAdaptationBySignature.Clear();
        actor.ActiveMimicCopiedSkillId = null;
        actor.ActiveMimicCopiedSkillUntilTick = 0;
        actor.CopiedSkillVault.Clear();
        actor.CopiedSkillOrder.Clear();
        actor.CapturedSpirits.Clear();

        actor.UzumakiStatsBuffUntilTick = 0;
        actor.UzumakiAbsorbedMaxHpBonus = 0;
        actor.UzumakiAbsorbedMaxResourceBonus = 0;
        actor.UzumakiAbsorbedAttackBonus = 0;
        actor.UzumakiAbsorbedDefenseBonus = 0;
        actor.UzumakiAbsorbedMagicDefenseBonus = 0;
        actor.UzumakiAbsorbedMightBonus = 0;
        actor.UzumakiAbsorbedAgilityBonus = 0;
        actor.UzumakiAbsorbedCritBonus = 0;
        actor.UzumakiAbsorbedCritDamageBonus = 0;
        actor.UzumakiAbsorbedDamageMultBonus = 0;
        actor.UzumakiAbsorbedCooldownReductionMs = 0;
        actor.UzumakiAbsorbedCooldownReductionRatio = 0;
        actor.UzumakiAbsorbedEnergyRegenBonus = 0;
        actor.UzumakiAbsorbedHpRegenBonus = 0;
        actor.UzumakiAbsorbedAttackSpeedBonus = 0;
        actor.UzumakiAbsorbedLifestealRatio = 0;
        actor.UzumakiAbsorbedTenacityRatio = 0;
        actor.UzumakiAbsorbedDefensePenetrationRatio = 0;
        actor.UzumakiAbsorbedSummonPowerBonus = 0;
        actor.UzumakiAbsorbedEvasionChance = 0;
        actor.UzumakiAbsorbedStatusDurationBonus = 0;
        actor.UzumakiAbsorbedStatusPotencyBonus = 0;
        actor.UzumakiAbsorbedSummonDurationBonus = 0;
        actor.UzumakiAbsorbedAreaSizeBonus = 0;
        actor.UzumakiAbsorbedSkillResetChance = 0;
        actor.UzumakiAbsorbedLuckBonus = 0;

        actor.ShieldHp = 0;
        actor.ShieldUntilTick = 0;
        actor.EnergyArmorHp = 0;
        actor.BankedHealPool = 0;
        actor.BankedHealReleaseActive = false;
        actor.ActiveSpeedEffectMultiplier = 1.0;
        actor.ActiveSpeedEffectUntilTick = 0;
        actor.MovementLockedUntilTick = 0;
        actor.ZetsuSilencedUntilTick = 0;
        actor.SensoryDeprivationUntilTick = 0;
        actor.SensoryIllusionUntilTick = 0;
        actor.InvertControlsUntilTick = 0;
        actor.PuppeteerUntilTick = 0;
        actor.BerserkLossOfControlUntilTick = 0;
        actor.ForbidSelfHealFromVow = false;
        actor.ForbidSelfHealFromVowUntilTick = 0;
        actor.ActiveJudgmentSentence = null;
        actor.IncomingDamageVowMultiplier = 1.0;
        actor.ActiveDots.Clear();
        actor.ActiveOverrideSkillIds.Clear();
        actor.LoadoutOverrideStack.Clear();
        actor.ActiveOverrideSourceSkillId = null;
        actor.DynamicMutatedSkillVaultUntilTick.Clear();
        actor.SkillCooldownUntilTick.Clear();
        actor.ExhaustUntilTick.Clear();
        actor.ActiveEffectTotalDurationMs.Clear();
        actor.LastSyncedActiveEffectsSignature = null;
        actor.LastSyncedSpecialKitSignature = null;

        // 4. Despawna TODAS as invocações, domínios, elos, orbes, vórtices e tempestades pertencentes ao jogador
        var ownedSummons = _actors.Values
            .Where(s => s.IsSummon && s.OwnerEntityId == actor.EntityId)
            .Select(s => s.EntityId)
            .ToList();
        foreach (var sid in ownedSummons)
            DespawnActor(sid, outbox);

        var removedAnimeDom = _animeDomains.RemoveAll(d => d.OwnerEntityId == actor.EntityId);
        var removedSpatialDom = _activeDomains.RemoveAll(d => d.OwnerEntityId == actor.EntityId);
        _animeMovingOrbs.RemoveAll(o => o.CasterEntityId == actor.EntityId);
        _animeVortices.RemoveAll(v => v.CasterEntityId == actor.EntityId);
        _animeDelayedBlasts.RemoveAll(b => b.CasterEntityId == actor.EntityId);
        _animeRapidSequences.RemoveAll(r => r.CasterEntityId == actor.EntityId);
        _animeDecoys.RemoveAll(d => d.OwnerEntityId == actor.EntityId);
        _stationaryBladeStorms.RemoveAll(s => s.CasterEntityId == actor.EntityId);
        var removedTethers = _elasticTethers.RemoveAll(t => t.OwnerEntityId == actor.EntityId)
                           + _animeTethers.RemoveAll(t => t.SourceEntityId == actor.EntityId);

        // 5. Recalcula stats base puros (com árvore vazia -> 0 skills desbloqueadas da árvore, 0 passivas da árvore!)
        ApplyAggregatedVocationAndTreeStats(actor, content);
        if (_grid.GetEntity(actor.EntityId) is { } aBody)
            RefreshEntityEffectiveSpeed(actor, aBody, content.CombatRules);

        // 6. Remove da Hotbar e do Combate Automático todas as skills de árvore que não estão mais desbloqueadas
        for (var i = 0; i < actor.SavedHotbarSlots.Count; i++)
        {
            var slot = actor.SavedHotbarSlots[i];
            if (slot.Kind == 0 && !string.IsNullOrWhiteSpace(slot.TargetId) &&
                content.Skills.TryGetValue(slot.TargetId, out var sk) &&
                sk.Scope == SkillScope.Tree &&
                !actor.UnlockedTreeSkillIds.Contains(slot.TargetId))
            {
                actor.SavedHotbarSlots[i] = slot with { Kind = 2, TargetId = string.Empty };
            }
        }
        var filteredAutoOrder = (actor.AutoCombatConfig.SkillPriorityOrder ?? [])
            .Where(sid => !(content.Skills.TryGetValue(sid, out var sk) &&
                            sk.Scope == SkillScope.Tree &&
                            !actor.UnlockedTreeSkillIds.Contains(sid)))
            .ToList();
        actor.AutoCombatConfig = actor.AutoCombatConfig with { SkillPriorityOrder = filteredAutoOrder };

        // 7. Sincroniza imediatamente TODOS os pacotes de UI/HUD no cliente (Hotbar, Auto-Combat, Efeitos Ativos, Kit Especial/Porão, Auras, Domínios, Arconte)
        if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new CharacterHotbarSyncPacket(actor.SavedHotbarSlots.ToList())));
            outbox.Add(new OutboundEnvelope(actor.EntityId, new AutoCombatConfigSyncPacket(actor.AutoCombatConfig)));
            outbox.Add(new OutboundEnvelope(actor.EntityId, BuildActiveEffectsSyncPacket(actor, content)));
            outbox.Add(new OutboundEnvelope(actor.EntityId, BuildSpecialKitSyncPacket(actor, content)));
            if (_grid.GetEntity(actor.EntityId) is { } syncBody)
            {
                BroadcastActorAuraAndChannelState(actor, syncBody.Position, outbox);
                if (removedAnimeDom > 0 || removedSpatialDom > 0)
                    BroadcastActiveDomainsSnapshot(syncBody.Position, outbox);
                if (removedTethers > 0)
                    BroadcastActiveTethersSnapshot(syncBody.Position, outbox);
            }
            if (actor.HadPhysicsEntitiesSyncedLastTick)
            {
                actor.HadPhysicsEntitiesSyncedLastTick = false;
                outbox.Add(new OutboundEnvelope(actor.EntityId, new PhysicsWorldEntitiesSyncPacket([], [])));
            }
            BroadcastArchonWorldStateSync(outbox);
        }
    }

    private static void EmitCharacterTreeSync(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var tree = actor.AssembledTree;
        if (tree is null)
            return;

        var spent = SixPathTreeEngine.ComputeSpentPoints(tree, actor.AllocatedTreeNodes);
        var earnedLevel = Math.Max(actor.Level, actor.HighestLevelReached);
        var maxPts = SixPathTreeEngine.ComputeMaxSkillPointsForLevel(earnedLevel, content.TreeRules);
        var nextCost = SixPathTreeEngine.ComputeRespecGoldCost(actor.AllocatedTreeNodes.Count, actor.RespecCount, content.TreeRules);

        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new CharacterTreeSyncPacket(
                actor.VocationId,
                tree.TreeSeed,
                spent,
                maxPts,
                actor.RespecCount,
                nextCost,
                tree.Paths.Select(p => p.VariantId).ToList(),
                actor.AllocatedTreeNodes.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                tree.VisibleBridgesById.Keys.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                IsAdminAccount: actor.IsAdminAccount)));
    }

    private void HandleAdminSetIndividualitiesIntent(
        LiveActorState actor,
        IReadOnlyList<string> requestedIds,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Regra de ouro: APENAS a conta admin autenticada (Darkaivos) pode trocar seus 6 caminhos!
        if (!actor.IsAdminAccount)
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, "Acesso negado: apenas a conta admin pode alterar caminhos de individualidade.")));
            return;
        }

        var distinctIds = (requestedIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id) && content.Individualities.ContainsKey(id))
            .Distinct(StringComparer.Ordinal)
            .Take(content.TreeRules.MaxIndividualities)
            .ToList();

        if (distinctIds.Count < content.TreeRules.MinIndividualities)
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, $"Selecione entre {content.TreeRules.MinIndividualities} e {content.TreeRules.MaxIndividualities} individualidades validas.")));
            return;
        }

        var newSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(actor.CharacterId, actor.VocationId, distinctIds, CurrentTick + 1);
        if (!InitializeCharacterVocationAndTree(actor, actor.VocationId, distinctIds, newSeed, allocatedNodes: [], respecCount: actor.RespecCount))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, "Nao foi possivel montar a nova arvore de caminhos.")));
            return;
        }

        // Zera 100% dos buffs, relíquias do Porão/Isaac, invocações, toggles e skills antigas ao trocar caminhos!
        WipeAllCharacterSkillsBuffsAndEffects(actor, content, outbox);

        EmitCharacterTreeSync(actor, content, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
        var names = string.Join(", ", distinctIds.Select(id => content.Glossary.Resolve(content.Individualities[id].NameKey)));
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Admin [Darkaivos]: {distinctIds.Count} caminhos atualizados ({names}).")));
    }

    private void HandleAdminPathsChatCommand(
        LiveActorState actor,
        string rawText,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!actor.IsAdminAccount)
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, "Acesso negado: apenas a conta admin pode usar /adminpaths.")));
            return;
        }

        var parts = rawText.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var arg = parts.Length > 1 ? parts[1].Trim() : "list";
        if (string.Equals(arg, "list", StringComparison.OrdinalIgnoreCase))
        {
            var allIds = string.Join(", ", content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal));
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Admin caminhos disponiveis ({content.Individualities.Count}): {allIds}")));
            return;
        }

        List<string> ids;
        if (string.Equals(arg, "onda1", StringComparison.OrdinalIgnoreCase))
        {
            ids = ["ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_triade_punho", "ind_relampago_veloz", "ind_elastico_adesivo"];
        }
        else if (string.Equals(arg, "onda2", StringComparison.OrdinalIgnoreCase))
        {
            ids = ["ind_acervo_espirito", "ind_dez_sombras", "ind_rainha_espelho", "ind_correntes_escarlate", "ind_cem_palmas", "ind_verbo_abissal"];
        }
        else
        {
            ids = arg.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        HandleAdminSetIndividualitiesIntent(actor, ids, content, outbox);
    }

    private static int CountAllocatedUpgradesForSkill(LiveActorState actor, string skillId)
    {
        var tree = actor.AssembledTree;
        if (tree is null || actor.AllocatedTreeNodes.Count == 0 || string.IsNullOrWhiteSpace(skillId))
            return 0;

        var needle = $"skill:{skillId}|";
        var count = 0;
        foreach (var nodeId in actor.AllocatedTreeNodes)
        {
            if (tree.NodesById.TryGetValue(nodeId, out var node) &&
                !string.IsNullOrWhiteSpace(node.TargetModifierTag) &&
                node.TargetModifierTag.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }
        return count;
    }
}
