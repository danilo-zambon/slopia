using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record AbsorbedCurseInstance(
    string CurseInstanceId,
    string MonsterTemplateId,
    PowerGrade Grade,
    ulong AbsorbedAtTick);

public sealed record PublicCharacterProfile(
    string CharacterId,
    string Name,
    PowerGrade Grade,
    CharacterOriginKind Origin,
    string? ClanId,
    string? ClanName,
    IReadOnlyList<string> RevealedTechniqueIds);

public sealed partial class LiveActorState
{
    public CharacterOriginKind OriginKind { get; set; } = CharacterOriginKind.Common;
    public string? ClanId { get; set; }
    public PowerGrade CharacterGrade { get; set; } = PowerGrade.Grade4;
    public HashSet<string> CompletedMissionIds { get; } = new(StringComparer.Ordinal);
    public int PromotionPoints { get; set; }
    public int BossFragments { get; set; }
    public List<AbsorbedCurseInstance> AbsorbedCurses { get; } = [];
    public Dictionary<string, int> BestiaryKills { get; } = new(StringComparer.Ordinal);
    public HashSet<string> PubliclyRevealedTechniqueIds { get; } = new(StringComparer.Ordinal);

    // Boss adaptativo: chave (skillId ou elemento) -> (contagem de repetições, última tick)
    public Dictionary<string, (int RepeatCount, ulong LastHitTick)> AdaptiveBossRepeatTracker { get; } = new(StringComparer.Ordinal);
}

public sealed partial class AuthoritativeWorldLoop
{
    /// <summary>
    /// Aplica Origem (Comum 80%, Clã 14%, Receptáculo 4%, Restrição Celeste 2%) e Clã ao personagem no servidor.
    /// Restrição Celeste zera/minimiza energia em troca de atributos físicos elevados.
    /// </summary>
    public void ApplyCharacterOriginAndClan(
        LiveActorState actor,
        CharacterOriginKind origin,
        string? clanId,
        ImmutableWorldContent content)
    {
        actor.OriginKind = origin;
        var origDef = content.OriginsAndClans.Origins.FirstOrDefault(o => o.Origin == origin);
        if (origDef is not null)
        {
            if (origDef.EnergyReserveMultiplier <= 0.0)
            {
                actor.MaxPrimaryResource = 0;
                actor.PrimaryResource = 0;
                actor.BodyReinforcementActive = false;
            }
            else
            {
                actor.MaxPrimaryResource = Math.Max(1, (int)Math.Round(actor.MaxPrimaryResource * origDef.EnergyReserveMultiplier));
                actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource);
            }

            if (origDef.PhysicalStatBonusMultiplier > 1.0)
            {
                actor.BaseAttackPower = Math.Max(1, (int)Math.Round(actor.BaseAttackPower * origDef.PhysicalStatBonusMultiplier));
                actor.BaseDefense = Math.Max(1, (int)Math.Round(actor.BaseDefense * origDef.PhysicalStatBonusMultiplier));
                actor.MaxHp = Math.Max(50, (int)Math.Round(actor.MaxHp * origDef.PhysicalStatBonusMultiplier));
                actor.Hp = actor.MaxHp;
            }
        }

        if (origin == CharacterOriginKind.Clan && !string.IsNullOrWhiteSpace(clanId))
        {
            var clan = content.OriginsAndClans.Clans.FirstOrDefault(c => c.Id.Equals(clanId, StringComparison.Ordinal));
            if (clan is not null)
            {
                actor.ClanId = clan.Id;
                switch (clan.BonusStat)
                {
                    case StatAttribute.Might: actor.Might += clan.BonusAmount; actor.BaseAttackPower += clan.BonusAmount; break;
                    case StatAttribute.Fortitude: actor.MaxHp += clan.BonusAmount * 12; actor.Hp = Math.Min(actor.MaxHp, actor.Hp + (clan.BonusAmount * 12)); break;
                    case StatAttribute.Agility: actor.Agility += clan.BonusAmount; break;
                    case StatAttribute.Focus: actor.EnergyOutput += clan.BonusAmount; break;
                    case StatAttribute.Willpower: actor.EnergyControl += clan.BonusAmount; break;
                    case StatAttribute.Precision: actor.EnergyControl += clan.BonusAmount / 2; actor.AttributeCritChanceBonus = Math.Min(0.85, actor.AttributeCritChanceBonus + (clan.BonusAmount * 0.005)); break;
                    case StatAttribute.Defense: actor.BaseDefense += clan.BonusAmount; break;
                    case StatAttribute.MagicResist: actor.BaseMagicDefense += clan.BonusAmount; break;
                    case StatAttribute.MaxEnergy: actor.MaxPrimaryResource += clan.BonusAmount * 10; actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + (clan.BonusAmount * 10)); break;
                    case StatAttribute.CooldownHaste: actor.AttributeCooldownReductionRatio = Math.Min(0.75, actor.AttributeCooldownReductionRatio + (clan.BonusAmount * 0.005)); break;
                    case StatAttribute.AttackSpeed: actor.AttributeAttackSpeedBonus = Math.Min(3.0, actor.AttributeAttackSpeedBonus + (clan.BonusAmount * 0.01)); break;
                    case StatAttribute.VitalRegen: actor.AttributeHpRegenBonus += clan.BonusAmount; break;
                    case StatAttribute.CritDamage: actor.AttributeCritDamageBonus += clan.BonusAmount * 0.01; break;
                    case StatAttribute.Lifesteal: actor.AttributeLifestealRatio = Math.Min(0.45, actor.AttributeLifestealRatio + (clan.BonusAmount * 0.003)); break;
                    case StatAttribute.Tenacity: actor.AttributeTenacityRatio = Math.Min(0.70, actor.AttributeTenacityRatio + (clan.BonusAmount * 0.005)); break;
                    case StatAttribute.DefensePenetration: actor.AttributeDefensePenetrationRatio = Math.Min(0.70, actor.AttributeDefensePenetrationRatio + (clan.BonusAmount * 0.005)); break;
                    case StatAttribute.SummonPower: actor.AttributeSummonPowerBonus += clan.BonusAmount * 0.01; break;
                    case StatAttribute.Evasion: actor.AttributeEvasionChance = Math.Min(0.55, actor.AttributeEvasionChance + (clan.BonusAmount * 0.003)); break;
                    case StatAttribute.StatusDuration: actor.AttributeStatusDurationBonus = Math.Min(1.50, actor.AttributeStatusDurationBonus + (clan.BonusAmount * 0.01)); break;
                    case StatAttribute.StatusPotency: actor.AttributeStatusPotencyBonus = Math.Min(1.50, actor.AttributeStatusPotencyBonus + (clan.BonusAmount * 0.01)); break;
                    case StatAttribute.SummonDuration: actor.AttributeSummonDurationBonus = Math.Min(2.00, actor.AttributeSummonDurationBonus + (clan.BonusAmount * 0.01)); break;
                    case StatAttribute.AreaSize: actor.AttributeAreaSizeBonus = Math.Min(1.25, actor.AttributeAreaSizeBonus + (clan.BonusAmount * 0.01)); break;
                    case StatAttribute.SkillResetChance: actor.AttributeSkillResetChance = Math.Min(0.38, actor.AttributeSkillResetChance + (clan.BonusAmount * 0.003)); break;
                    case StatAttribute.Luck: actor.AttributeLuckBonus = Math.Min(0.65, actor.AttributeLuckBonus + (clan.BonusAmount * 0.005)); break;
                }
            }
        }
        else
        {
            actor.ClanId = null;
        }
    }

    public bool TryCompleteZoneMission(
        LiveActorState actor,
        string missionId,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        var mission = content.GradesAndMissions.ZoneMissions.FirstOrDefault(m => m.Id.Equals(missionId, StringComparison.Ordinal));
        if (mission is null)
            return false;

        if (actor.CharacterGrade < mission.MinimumGrade)
            return false;
        if (!string.IsNullOrWhiteSpace(mission.ClanId) && !string.Equals(actor.ClanId, mission.ClanId, StringComparison.Ordinal))
            return false;

        var kills = actor.BestiaryKills.GetValueOrDefault(mission.TargetMonsterTemplateId);
        if (kills < mission.RequiredKills)
            return false;

        actor.CompletedMissionIds.Add(mission.Id);
        actor.Gold += mission.RewardGold;
        actor.PromotionPoints += mission.PromotionPoints;
        if (outbox is not null)
        {
            GrantPlayerXp(actor, mission.RewardXp, outbox);
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(2, $"Missão concluída: {content.Glossary.Resolve(mission.TitleKey)} (+{mission.PromotionPoints} pts de promoção).")));
        }
        return true;
    }

    public bool TryPromoteCharacterGrade(
        LiveActorState actor,
        PowerGrade targetGrade,
        bool passedExamVeil,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        if (!passedExamVeil || targetGrade <= actor.CharacterGrade || targetGrade > PowerGrade.SpecialGrade)
            return false;

        var req = content.GradesAndMissions.Promotions.FirstOrDefault(p => p.TargetGrade == targetGrade);
        if (req is null)
            return false;

        if (actor.Level < req.RequiredLevel || actor.CompletedMissionIds.Count < req.RequiredMissionsCompleted)
            return false;

        actor.CharacterGrade = targetGrade;
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"Promoção autorizada! Novo Grau: {targetGrade}.")));
        return true;
    }

    // --- Fase 4: Maldições (Exorcismo/Absorção + Fragmentos de Boss), Boss Adaptativo & Bestiário/Perfil Público ---

    public int GetMaxAbsorbedCursesForActor(LiveActorState actor, ImmutableWorldContent content)
    {
        var cr = content.CursesAndBestiary.CurseRules;
        return cr.MaxAbsorbedCursesBase + ((int)actor.CharacterGrade * cr.MaxAbsorbedCursesPerGradeStep);
    }

    public bool TryDisposeDefeatedCurse(
        LiveActorState actor,
        string monsterTemplateId,
        CurseDispositionKind disposition,
        ImmutableWorldContent content,
        List<OutboundEnvelope>? outbox = null)
    {
        var entry = content.CursesAndBestiary.Bestiary.FirstOrDefault(b => b.MonsterTemplateId.Equals(monsterTemplateId, StringComparison.Ordinal));
        if (entry is null || !entry.IsCurseEntity)
            return false;

        var cr = content.CursesAndBestiary.CurseRules;
        RecordBestiaryKill(actor, monsterTemplateId);

        if (entry.BossFragmentDropCount > 0)
            actor.BossFragments += entry.BossFragmentDropCount;

        if (disposition == CurseDispositionKind.Exorcise)
        {
            actor.Gold += cr.ExorcismBonusGold;
            if (outbox is not null)
            {
                GrantPlayerXp(actor, cr.ExorcismBonusXp, outbox);
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new SystemLogMessagePacket(2, $"Maldição '{monsterTemplateId}' ({entry.CurseGrade}) exorcizada com sucesso.")));
            }
            return true;
        }

        // Absorção sujeita a limite de capacidade por grau
        var cap = GetMaxAbsorbedCursesForActor(actor, content);
        if (actor.AbsorbedCurses.Count >= cap)
            return false;

        var instId = $"curse_{AllocateObjectSequence()}";
        actor.AbsorbedCurses.Add(new AbsorbedCurseInstance(instId, monsterTemplateId, entry.CurseGrade, CurrentTick));
        outbox?.Add(new OutboundEnvelope(
            actor.EntityId,
            new SystemLogMessagePacket(2, $"Maldição '{monsterTemplateId}' absorvida ({actor.AbsorbedCurses.Count}/{cap}).")));
        return true;
    }

    /// <summary>
    /// Remove definitivamente uma maldição absorvida quando é consumida ou destruída em combate.
    /// </summary>
    public bool LoseAbsorbedCursePermanently(LiveActorState actor, string curseInstanceId)
    {
        var idx = actor.AbsorbedCurses.FindIndex(c => c.CurseInstanceId.Equals(curseInstanceId, StringComparison.Ordinal));
        if (idx < 0)
            return false;

        actor.AbsorbedCurses.RemoveAt(idx);
        return true;
    }

    public void RecordBestiaryKill(LiveActorState actor, string monsterTemplateId)
    {
        actor.BestiaryKills[monsterTemplateId] = actor.BestiaryKills.GetValueOrDefault(monsterTemplateId) + 1;
    }

    public double GetBestiaryBonusDamageMultiplier(LiveActorState attacker, LiveActorState target, ImmutableWorldContent content)
    {
        if (attacker.IsMonster || !target.IsMonster || string.IsNullOrWhiteSpace(target.MonsterTemplateId))
            return 1.0;

        var entry = content.CursesAndBestiary.Bestiary.FirstOrDefault(b =>
            b.MonsterTemplateId.Equals(target.MonsterTemplateId, StringComparison.Ordinal));
        if (entry is null)
            return 1.0;

        var kills = attacker.BestiaryKills.GetValueOrDefault(target.MonsterTemplateId);
        if (kills >= entry.KillsForStudyTier2)
            return 1.0 + entry.Tier2BonusDamageRatio;
        if (kills >= entry.KillsForStudyTier1)
            return 1.0 + entry.Tier1BonusDamageRatio;
        return 1.0;
    }

    /// <summary>
    /// Boss Adaptativo: acumula resistência crescente à repetição da mesma skill/elemento até o teto configurável em dados.
    /// </summary>
    public double ComputeAndAdvanceAdaptiveBossMultiplier(
        LiveActorState boss,
        string attackSignatureKey,
        ImmutableWorldContent content)
    {
        if (!boss.IsBoss)
            return 1.0;

        var rules = content.CursesAndBestiary.AdaptiveBossRules;
        var decayTicks = SimClock.MsToTicks((int)Math.Round(rules.AdaptationDecayWindowSeconds * 1000.0));

        var prev = boss.AdaptiveBossRepeatTracker.TryGetValue(attackSignatureKey, out var tracked)
            && (CurrentTick - tracked.LastHitTick) <= decayTicks
            ? tracked.RepeatCount
            : 0;

        var resistance = Math.Clamp(prev * rules.ResistanceStepPerRepeat, 0.0, rules.MaxAdaptiveResistanceCap);
        boss.AdaptiveBossRepeatTracker[attackSignatureKey] = (prev + 1, CurrentTick);
        return Math.Max(0.15, 1.0 - resistance);
    }

    public void RevealTechniqueInPublicProfile(LiveActorState actor, string skillId)
    {
        if (!actor.IsMonster && !string.IsNullOrWhiteSpace(skillId))
            actor.PubliclyRevealedTechniqueIds.Add(skillId);
    }

    public PublicCharacterProfile GetPublicCharacterProfile(LiveActorState actor, ImmutableWorldContent content)
    {
        string? clanName = null;
        if (!string.IsNullOrWhiteSpace(actor.ClanId))
        {
            var clan = content.OriginsAndClans.Clans.FirstOrDefault(c => c.Id.Equals(actor.ClanId, StringComparison.Ordinal));
            if (clan is not null)
                clanName = content.Glossary.Resolve(clan.NameKey);
        }

        return new PublicCharacterProfile(
            actor.CharacterId,
            actor.Name,
            actor.CharacterGrade,
            actor.OriginKind,
            actor.ClanId,
            clanName,
            actor.PubliclyRevealedTechniqueIds.OrderBy(s => s, StringComparer.Ordinal).ToList());
    }
}
