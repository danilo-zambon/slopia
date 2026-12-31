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
        return true;
    }

    private void ApplyAggregatedVocationAndTreeStats(LiveActorState actor, ImmutableWorldContent content)
    {
        var attrs = actor.AllocatedAttributes;
        var attrHp = attrs.Fortitude * 25;
        var attrDef = (attrs.Fortitude * 2) + attrs.Agility;
        var attrEnergy = attrs.Focus * 15;
        var attrAtk = (attrs.Might * 4) + (attrs.Precision * 2);
        var attrAgi = attrs.Agility;

        var hasUzu = CurrentTick < actor.UzumakiStatsBuffUntilTick;
        var uzuHp = hasUzu ? actor.UzumakiAbsorbedMaxHpBonus : 0;
        var uzuMp = hasUzu ? actor.UzumakiAbsorbedMaxResourceBonus : 0;
        var uzuAtk = hasUzu ? actor.UzumakiAbsorbedAttackBonus : 0;
        var uzuDef = hasUzu ? actor.UzumakiAbsorbedDefenseBonus : 0;
        var uzuMight = hasUzu ? actor.UzumakiAbsorbedMightBonus : 0;
        var uzuAgi = hasUzu ? actor.UzumakiAbsorbedAgilityBonus : 0;
        var uzuCrit = hasUzu ? actor.UzumakiAbsorbedCritBonus : 0.0;
        var uzuDmgMult = hasUzu ? actor.UzumakiAbsorbedDamageMultBonus : 0.0;
        var uzuCdr = hasUzu ? actor.UzumakiAbsorbedCooldownReductionMs : 0;
        var uzuRegen = hasUzu ? actor.UzumakiAbsorbedEnergyRegenBonus : 0;

        actor.Might = attrs.Might + uzuMight;
        actor.Agility = attrAgi + actor.EquippedBonusAgility + uzuAgi;
        actor.AttributeDamageMultiplierBonus = (attrs.Might * 0.01) + (attrs.Focus * 0.02) + uzuDmgMult;
        actor.AttributeCooldownReductionMs = (attrs.Willpower * 15) + uzuCdr;
        actor.AttributeCritChanceBonus = Math.Min(0.65, (attrs.Precision * 0.015) + uzuCrit);
        actor.AttributeEnergyRegenBonus = attrs.Willpower + uzuRegen;

        if (actor.AssembledTree is null || !content.Vocations.ContainsKey(actor.VocationId))
            return;

        var stats = SixPathTreeEngine.AggregateCharacterStats(
            actor.AssembledTree,
            actor.Level,
            actor.AllocatedTreeNodes,
            content);
        var mech = SixPathTreeEngine.AggregateTreeMechanicalEffects(
            actor.AssembledTree,
            actor.AllocatedTreeNodes);

        actor.MaxHp = stats.MaxHp + attrHp + actor.EquippedBonusMaxHp + uzuHp;
        actor.Hp = Math.Clamp(actor.Hp, 1, actor.MaxHp);
        actor.MaxPrimaryResource = stats.MaxEnergy + attrEnergy + uzuMp;
        actor.PrimaryResource = Math.Clamp(actor.PrimaryResource, 0, actor.MaxPrimaryResource);
        actor.BaseAttackPower = stats.AttackPower + attrAtk + actor.EquippedBonusAttack + uzuAtk;
        actor.BaseDefense = stats.Defense + attrDef + actor.EquippedBonusDefense + uzuDef;
        actor.EnergyBehavior = stats.EnergyBehavior;
        actor.EnergyGainOnHit = stats.EnergyGainOnHit;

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
        var attrs = actor.AllocatedAttributes;
        var earnedLevel = Math.Max(actor.Level, actor.HighestLevelReached);
        var maxPts = SixPathTreeEngine.ComputeMaxAttributePointsForLevel(earnedLevel, _contentStore.Current.TreeRules);
        var totalCritPermille = (int)Math.Round(Math.Clamp(0.10 + actor.AttributeCritChanceBonus + actor.TreeEffects.CritChanceBonus, 0.0, 0.90) * 1000.0);
        var totalCdrMs = actor.TreeCooldownReductionMs + actor.AttributeCooldownReductionMs;
        var totalRegen = Math.Max(5, actor.TreeEnergyRegenPerSecond) + actor.AttributeEnergyRegenBonus;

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
            actor.BaseDefense,
            totalCritPermille,
            totalCdrMs,
            totalRegen);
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
        actor.AllocatedAttributes = actor.AllocatedAttributes.WithAdded(attr, toSpend);

        if (actor.AssembledTree is not null && content.Vocations.ContainsKey(actor.VocationId))
        {
            ApplyAggregatedVocationAndTreeStats(actor, content);
        }
        else
        {
            // Fallback para atores sem árvore montada
            var prevHp = actor.MaxHp;
            var prevRes = actor.MaxPrimaryResource;
            if (attr == StatAttribute.Fortitude) { actor.MaxHp += 25 * toSpend; actor.BaseDefense += 2 * toSpend; }
            else if (attr == StatAttribute.Focus) { actor.MaxPrimaryResource += 15 * toSpend; }
            else if (attr == StatAttribute.Might) { actor.BaseAttackPower += 4 * toSpend; }
            else if (attr == StatAttribute.Agility) { actor.Agility += toSpend; actor.BaseDefense += toSpend; }
            else if (attr == StatAttribute.Precision) { actor.BaseAttackPower += 2 * toSpend; }
            actor.Hp = Math.Min(actor.MaxHp, actor.Hp + Math.Max(0, actor.MaxHp - prevHp));
            actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + Math.Max(0, actor.MaxPrimaryResource - prevRes));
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
            cfg.AutoTargetNextEnemyEnabled);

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
                        if (TryLootWorldCorpse(cid, actor, out var autoGold, out var autoItems, outbox, bypassDistanceCheck: false, suppressCapFullNotice: suppressNotice))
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
        ApplyAggregatedVocationAndTreeStats(actor, content);
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Pontos redistribuídos por {goldPaid} ouro.")));
        EmitCharacterTreeSync(actor, content, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        SendInventorySync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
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

        // Restaura qualquer reserva de vida/mana de toggles ativos antes de remontar a árvore
        DeactivateAllSustainedToggles(actor, content, outbox);

        var newSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(actor.CharacterId, actor.VocationId, distinctIds, CurrentTick + 1);
        if (!InitializeCharacterVocationAndTree(actor, actor.VocationId, distinctIds, newSeed, allocatedNodes: [], respecCount: actor.RespecCount))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, "Nao foi possivel montar a nova arvore de caminhos.")));
            return;
        }

        // Limpa da hotbar skills de árvore que não pertencem mais aos novos caminhos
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

        EmitCharacterTreeSync(actor, content, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        outbox.Add(new OutboundEnvelope(actor.EntityId, new CharacterHotbarSyncPacket(actor.SavedHotbarSlots.ToList())));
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
