using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record ExtractedArmySoldierTemplate(
    string SoldierId,
    string SourceNameKey,
    ushort OutfitId,
    int MaxHp,
    int AttackPower,
    int BattlesWon);

public sealed record RecentComboCastStamp(
    ulong CasterEntityId,
    string? PartyId,
    string SkillId,
    TileCoord Position,
    ulong ExpiresAtTick);

public sealed partial class LiveActorState
{
    // P08 Ritual, Exército Extraído (sem limite fixo!), Clones, Entidade Ligada, Orbitais e Perseguidores
    public bool IsRitualTrialEntity { get; set; }
    public ulong RitualChallengerEntityId { get; set; }
    public bool RitualInvalidatedByInterference { get; set; }
    public string? SummonArchetypeTag { get; set; }
    public string? InheritanceTotalityTag { get; set; }
    public AutonomousEntityArchetype ActiveAutonomousArchetype { get; set; }
    public int AutonomousUpkeepPerSec { get; set; }
    public int TetherMaxSqm { get; set; }
    public bool ReturnReconAndManaOnDespawn { get; set; }
    public ulong BirthDamageReflectUntilTick { get; set; }
    public HashSet<string> UnlockedTamedSummonTags { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> InheritedTotalityBonusByTag { get; } = new(StringComparer.Ordinal);
    public List<ExtractedArmySoldierTemplate> ExtractedArmyVault { get; } = [];

    // P09 Cópia, Roubo temporário (nunca permanente!), Concessão, Devorar, Encantamento, Amplificação Aliada e Fusão
    public string? LastCastSkillId { get; set; }
    public string? LastSurvivedEnemySkillId { get; set; }
    public Dictionary<string, ulong> DynamicMutatedSkillVaultUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> SuppressedIndividualSkillsUntilTick { get; } = new(StringComparer.Ordinal);
    public ulong SkillStealRepeatImmunityUntilTick { get; set; }
    public double NextCastPotencyAmplifier { get; set; } = 1.0;
    public int NextCastRangeBonusSqm { get; set; }

    // P06-avançado Adaptação, Vida Compartilhada, Selamento, Morte Condicional Dupla e Inversão de Cura
    public bool ProgressiveAdaptationActive { get; set; }
    public double AdaptationStepRatio { get; set; } = 0.25;
    public int AdaptationMaxStacks { get; set; } = 4;
    public Dictionary<string, int> AdaptationStacksBySignature { get; } = new(StringComparer.Ordinal);
    public bool AdaptationUnlockedPenetration { get; set; }
    public ulong SharedVitalityPartnerEntityId { get; set; }
    public double SharedVitalitySplitRatio { get; set; } = 0.50;
    public ulong SealedUntilTick { get; set; }
    public string? SealReleaseConditionTag { get; set; }
    public ulong DualMortalityPartnerEntityId { get; set; }
    public ushort DualMortalitySyncWindowTicks { get; set; } = 60;
    public ulong DualMortalityDownedUntilTick { get; set; }
    public ulong InvertHealToDamageUntilTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<RecentComboCastStamp> _recentComboCasts = [];

    private void ExecuteWave3Piece(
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
            case ComposablePieceKind.P08_AutonomousEntityAndArmy when piece.AutonomousEntity is { } ae:
                ExecuteAutonomousEntityAndArmyPiece(actor, casterBody, skill, primaryTarget, ae, content, outbox);
                break;

            case ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion when piece.SlotMutation is { } sm:
                ExecuteSkillSlotMutationAndComboPiece(actor, casterBody, skill, cast, primaryTarget, sm, affectedTiles, hitTargets, content, outbox);
                break;
        }
    }

    private void ExecuteAutonomousEntityAndArmyPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        AutonomousEntitySpec ae,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Sem limite fixo artificial por jogador! Verifica apenas saúde do disjuntor global e recursos da própria skill.
        var totalityMult = (!string.IsNullOrEmpty(ae.InheritanceTotalityTag) &&
                            actor.InheritedTotalityBonusByTag.TryGetValue(ae.InheritanceTotalityTag, out var inh))
            ? 1.0 + inh
            : 1.0;

        switch (ae.Archetype)
        {
            case AutonomousEntityArchetype.RitualSubjugationTrial:
            {
                if (!actor.UnlockedTamedSummonTags.Contains(ae.EntityTag))
                {
                    // Invoca como adversário de ritual hostil isolado (0 XP/loot externo): vencer solo destrava invocação permanente!
                    var trialId = AllocateEntityId();
                    var trial = new LiveActorState
                    {
                        EntityId = trialId,
                        CharacterId = $"ritual_{trialId}",
                        Name = skill.NameKey,
                        IsMonster = true,
                        IsRitualTrialEntity = true,
                        RitualChallengerEntityId = actor.EntityId,
                        SummonArchetypeTag = ae.EntityTag,
                        OutfitId = ae.SpriteOutfitId,
                        Hp = Math.Max(80, (int)Math.Round(actor.MaxHp * ae.StatScalingRatio)),
                        MaxHp = Math.Max(80, (int)Math.Round(actor.MaxHp * ae.StatScalingRatio)),
                        BaseAttackPower = Math.Max(14, (int)Math.Round(actor.BaseAttackPower * ae.StatScalingRatio)),
                        AggroRadiusSqm = 8
                    };
                    TrySpawnActor(trial, new TileCoord(casterBody.Position.X + 2, casterBody.Position.Y, casterBody.Position.Z), 4, outbox);
                    return;
                }

                // Já domada! Invoca permanentemente com herança de Totalidade se houver
                SpawnManagedAutonomousEntity(
                    actor,
                    casterBody.Position,
                    ae,
                    AutonomousEntityArchetype.StandardSummon,
                    totalityMult,
                    permanent: true,
                    initialManaPool: 0,
                    outbox);
                break;
            }

            case AutonomousEntityArchetype.CorpseExtractedArmy:
            {
                // 1) Extrai todos os corpos elegíveis próximos no andar para o quartel de sombras
                var nearbyCorpses = _worldCorpses.Values
                    .Where(c => c.Position.IsSameFloor(casterBody.Position) && c.Position.ChebyshevDistance2D(casterBody.Position) <= Math.Max(4, skill.RangeSqm))
                    .ToList();

                foreach (var corpse in nearbyCorpses)
                {
                    RemoveWorldCorpse(corpse.CorpseId, corpse.Position, outbox);
                    var soldierTemplate = new ExtractedArmySoldierTemplate(
                        $"shadow_{AllocateObjectSequence()}",
                        corpse.OwnerNameOrKey,
                        ae.SpriteOutfitId,
                        Math.Max(70, (int)Math.Round(actor.MaxHp * ae.StatScalingRatio)),
                        Math.Max(14, (int)Math.Round(actor.BaseAttackPower * ae.StatScalingRatio)),
                        BattlesWon: 0);
                    actor.ExtractedArmyVault.Add(soldierTemplate);
                }

                // 2) Desdobra simultaneamente todos os soldados do quartel que ainda não estejam ativos no grid (SEM limite fixo por jogador!)
                var currentlyDeployedTags = _actors.Values
                    .Where(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0 && a.SummonArchetypeTag is not null)
                    .Select(a => a.SummonArchetypeTag!)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var soldier in actor.ExtractedArmyVault)
                {
                    if (currentlyDeployedTags.Contains(soldier.SoldierId))
                        continue;

                    var sid = AllocateEntityId();
                    var growthMult = 1.0 + Math.Min(0.35, soldier.BattlesWon * 0.05);
                    var shadowActor = new LiveActorState
                    {
                        EntityId = sid,
                        CharacterId = soldier.SoldierId,
                        Name = soldier.SourceNameKey,
                        IsSummon = true,
                        OwnerEntityId = actor.EntityId,
                        SummonExpiresAtTick = ulong.MaxValue,
                        SummonArchetypeTag = soldier.SoldierId,
                        ActiveAutonomousArchetype = AutonomousEntityArchetype.CorpseExtractedArmy,
                        AutonomousUpkeepPerSec = ae.UpkeepResourcePerSec,
                        OutfitId = soldier.OutfitId,
                        Hp = (int)Math.Round(soldier.MaxHp * growthMult),
                        MaxHp = (int)Math.Round(soldier.MaxHp * growthMult),
                        BaseAttackPower = (int)Math.Round(soldier.AttackPower * growthMult),
                        AutoAttackIntervalTicks = 20,
                        CurrentSummonCommand = actor.CurrentSummonCommand,
                        SummonHoldAnchorTile = actor.SummonHoldAnchorTile
                    };
                    SpawnAutonomousBody(shadowActor, casterBody.Position, ae.BodyBlock, outbox);
                }
                break;
            }

            case AutonomousEntityArchetype.ResourceSplitClone:
            {
                var count = Math.Max(1, ae.BaseCount);
                var splitShare = actor.PrimaryResource / (count + 1);
                actor.PrimaryResource -= splitShare * count;

                for (var i = 0; i < count; i++)
                {
                    SpawnManagedAutonomousEntity(
                        actor,
                        new TileCoord(casterBody.Position.X + ((i % 2 == 0) ? 1 : -1), casterBody.Position.Y + (i / 2), casterBody.Position.Z),
                        ae with { SpriteOutfitId = actor.OutfitId },
                        AutonomousEntityArchetype.ResourceSplitClone,
                        totalityMult: 1.0,
                        permanent: false,
                        initialManaPool: splitShare,
                        outbox);
                }
                break;
            }

            default:
            {
                var count = Math.Max(1, ae.BaseCount);
                for (var i = 0; i < count; i++)
                {
                    var spawned = SpawnManagedAutonomousEntity(
                        actor,
                        new TileCoord(casterBody.Position.X + (i % 3) - 1, casterBody.Position.Y + (i / 3), casterBody.Position.Z),
                        ae,
                        ae.Archetype,
                        totalityMult,
                        permanent: false,
                        initialManaPool: 0,
                        outbox);

                    if (spawned is not null && ae.Archetype == AutonomousEntityArchetype.CreatedMatterOrLife)
                    {
                        // Criação de vida reflexiva (Giorno): reflete 100% do dano nos primeiros 2.5s!
                        spawned.BirthDamageReflectUntilTick = CurrentTick + 50;
                    }
                }
                break;
            }
        }
    }

    private LiveActorState? SpawnManagedAutonomousEntity(
        LiveActorState owner,
        TileCoord desiredOrigin,
        AutonomousEntitySpec ae,
        AutonomousEntityArchetype archetype,
        double totalityMult,
        bool permanent,
        int initialManaPool,
        List<OutboundEnvelope> outbox)
    {
        var sid = AllocateEntityId();
        var durTicks = permanent ? ulong.MaxValue : CurrentTick + SimClock.MsToTicks(Math.Max(2000, ae.DurationMs));
        var maxHp = Math.Max(40, (int)Math.Round(owner.MaxHp * ae.StatScalingRatio * totalityMult));
        var atk = Math.Max(10, (int)Math.Round(owner.BaseAttackPower * ae.StatScalingRatio * totalityMult));

        var ent = new LiveActorState
        {
            EntityId = sid,
            CharacterId = $"auto_{sid}",
            Name = ae.EntityTag,
            IsMonster = owner.IsMonster,
            IsSummon = true,
            OwnerEntityId = owner.EntityId,
            SummonExpiresAtTick = durTicks,
            SummonArchetypeTag = ae.EntityTag,
            InheritanceTotalityTag = ae.InheritanceTotalityTag,
            ActiveAutonomousArchetype = archetype,
            AutonomousUpkeepPerSec = ae.UpkeepResourcePerSec,
            TetherMaxSqm = ae.TetherRadiusSqm,
            ReturnReconAndManaOnDespawn = ae.ReturnReconAndManaOnDespawn,
            OutfitId = ae.SpriteOutfitId,
            Hp = maxHp,
            MaxHp = maxHp,
            PrimaryResource = initialManaPool,
            MaxPrimaryResource = Math.Max(50, initialManaPool),
            BaseAttackPower = atk,
            AutoAttackIntervalTicks = 20,
            CurrentSummonCommand = owner.CurrentSummonCommand,
            SummonHoldAnchorTile = owner.SummonHoldAnchorTile
        };

        return SpawnAutonomousBody(ent, desiredOrigin, ae.BodyBlock, outbox) ? ent : null;
    }

    private bool SpawnAutonomousBody(LiveActorState entity, TileCoord desiredPos, bool bodyBlocksMovement, List<OutboundEnvelope> outbox)
    {
        var spawnPos = bodyBlocksMovement
            ? StarterRegionMapBuilder.FindFreeSpawnNear(_grid, desiredPos, entity.FootprintW, entity.FootprintH)
            : desiredPos;

        var body = new SpatialEntityBody
        {
            EntityId = entity.EntityId,
            Position = spawnPos,
            FootprintW = entity.FootprintW,
            FootprintH = entity.FootprintH,
            BaseOrthogonalStepTicks = 4,
            BlocksMovement = bodyBlocksMovement,
            OwnerEntityId = entity.IsSummon ? entity.OwnerEntityId : 0UL
        };

        if (!_grid.TrySpawnEntity(body))
            return false;

        if (entity.IsSummon)
        {
            ApplyOwnerSummonPowerBonus(entity);
            if (entity.NextAutoAttackTick == 0)
                entity.NextAutoAttackTick = CurrentTick + 6;
            if (entity.GlobalCooldownUntilTick == 0)
                entity.GlobalCooldownUntilTick = CurrentTick + 6;
        }

        _actors[entity.EntityId] = entity;
        RegisterActorInFastIndexesLocked(entity, spawnPos.Z);
        _aoi.Upsert(entity.EntityId, spawnPos);
        BroadcastSpawnToNearbyPlayers(entity, spawnPos, outbox);
        return true;
    }

    private void ExecuteSkillSlotMutationAndComboPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        SkillSlotMutationSpec sm,
        List<TileCoord> affectedTiles,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(2000, sm.DurationMs));

        switch (sm.Mode)
        {
            case SkillSlotMutationMode.CopyObservedOrSurvived:
            {
                var candidateId = actor.LastSurvivedEnemySkillId
                    ?? primaryTarget?.LastCastSkillId
                    ?? (primaryTarget?.MonsterTemplateId is not null && content.Monsters.TryGetValue(primaryTarget.MonsterTemplateId, out var mt)
                        ? mt.SkillIds.FirstOrDefault()
                        : null);

                if (!string.IsNullOrEmpty(candidateId) && content.Skills.ContainsKey(candidateId))
                {
                    actor.DynamicMutatedSkillVaultUntilTick[candidateId] = CurrentTick + durTicks;
                    SyncDynamicVaultToClient(actor, outbox);
                }
                break;
            }

            case SkillSlotMutationMode.StealToVaultAndOptionalGrant:
            {
                // Concessão a um aliado da mesma Party se houver skill roubada no cofre!
                if (sm.AllowGrantToAlly && primaryTarget is not null && primaryTarget.EntityId != actor.EntityId &&
                    IsHumanPlayer(primaryTarget) && !string.IsNullOrEmpty(actor.PartyId) && actor.PartyId == primaryTarget.PartyId)
                {
                    var giftSkill = actor.DynamicMutatedSkillVaultUntilTick.FirstOrDefault(kv => CurrentTick < kv.Value).Key;
                    if (!string.IsNullOrEmpty(giftSkill))
                    {
                        actor.DynamicMutatedSkillVaultUntilTick.Remove(giftSkill);
                        primaryTarget.DynamicMutatedSkillVaultUntilTick[giftSkill] = CurrentTick + durTicks;
                        SyncDynamicVaultToClient(actor, outbox);
                        SyncDynamicVaultToClient(primaryTarget, outbox);
                        return;
                    }
                }

                var victim = primaryTarget ?? hitTargets.FirstOrDefault(h => h.EntityId != actor.EntityId);
                if (victim is null || victim.Hp <= 0)
                    break;

                var stolenSkillId = victim.LastCastSkillId
                    ?? victim.BaseUnlockedSkillBar.FirstOrDefault()
                    ?? (victim.MonsterTemplateId is not null && content.Monsters.TryGetValue(victim.MonsterTemplateId, out var vMon)
                        ? vMon.SkillIds.FirstOrDefault()
                        : content.Skills.Keys.FirstOrDefault(k => k != skill.Id));

                if (string.IsNullOrEmpty(stolenSkillId) || !content.Skills.ContainsKey(stolenSkillId))
                    break;

                // Armazena no cofre temporário do ladrão
                if (actor.DynamicMutatedSkillVaultUntilTick.Count >= Math.Max(1, sm.VaultSlots))
                {
                    var oldest = actor.DynamicMutatedSkillVaultUntilTick.OrderBy(kv => kv.Value).First().Key;
                    actor.DynamicMutatedSkillVaultUntilTick.Remove(oldest);
                }
                actor.DynamicMutatedSkillVaultUntilTick[stolenSkillId] = CurrentTick + durTicks;
                SyncDynamicVaultToClient(actor, outbox);

                // Regra Inviolável: Roubo NUNCA remove permanentemente skill de outro jogador e Bosses não perdem mecânica de fase!
                if (!victim.IsBoss && CurrentTick >= victim.SkillStealRepeatImmunityUntilTick)
                {
                    var ctx = DetermineCombatContext(actor, victim);
                    var suppressMs = ctx == CombatContextKind.Pvp
                        ? Math.Min(sm.TargetSuppressionMs, content.ContextPolicies.PvpSkillStealBlockMaxMs) // Máx 10000ms (10s)!
                        : sm.TargetSuppressionMs;

                    var supTicks = SimClock.MsToTicks(Math.Max(1000, suppressMs));
                    victim.SuppressedIndividualSkillsUntilTick[stolenSkillId] = CurrentTick + supTicks;
                    if (ctx == CombatContextKind.Pvp)
                    {
                        victim.SkillStealRepeatImmunityUntilTick = CurrentTick + supTicks +
                            SimClock.MsToTicks(content.ContextPolicies.PvpSkillStealRepeatImmunityMs);
                    }
                }
                break;
            }

            case SkillSlotMutationMode.DevourProjectileOrCorpseTrait:
            {
                // Devora corpos próximos restaurando recurso e adaptando resistência
                var corpse = _worldCorpses.Values.FirstOrDefault(c =>
                    c.Position.IsSameFloor(casterBody.Position) && c.Position.ChebyshevDistance2D(casterBody.Position) <= 4);
                if (corpse is not null)
                    RemoveWorldCorpse(corpse.CorpseId, corpse.Position, outbox);

                actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + 35);
                actor.AdaptationStacksBySignature["devoured_resistance"] =
                    Math.Min(3, actor.AdaptationStacksBySignature.GetValueOrDefault("devoured_resistance", 0) + 1);
                break;
            }

            case SkillSlotMutationMode.ChantVariantAlteration when sm.ChantVariants is { Count: > 0 }:
            {
                var chosenId = actor.SelectedSkillChantVariant.GetValueOrDefault(skill.Id, sm.ChantVariants[0].VariantId);
                var variant = sm.ChantVariants.FirstOrDefault(v => v.VariantId == chosenId) ?? sm.ChantVariants[0];

                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var dmg = Math.Max(4, (int)Math.Round(actor.BaseAttackPower * variant.PotencyMultiplier));
                    ApplyDamage(actor, victim, dmg, DamageElement.Astral, outbox);
                    if (variant.BonusDisplacementSqm != 0)
                        DisplaceEntityAlongVector(victim, casterBody.Facing.ToDelta(), Math.Abs(variant.BonusDisplacementSqm), outbox);
                }
                break;
            }

            case SkillSlotMutationMode.AmplifyAllyNextCast:
            {
                var ally = primaryTarget ?? actor;
                ally.NextCastPotencyAmplifier = Math.Max(1.1, sm.AllyPotencyBoostMultiplier);
                ally.NextCastRangeBonusSqm = Math.Max(0, sm.AllyRangeBonusSqm);
                break;
            }

            case SkillSlotMutationMode.CombinedTechniqueFusion:
            {
                var windowTicks = SimClock.MsToTicks(Math.Max(500, sm.ComboWindowMs));
                _recentComboCasts.RemoveAll(c => CurrentTick >= c.ExpiresAtTick);

                var partnerMatch = _recentComboCasts.FirstOrDefault(c =>
                    c.SkillId == sm.ComboPartnerSkillId &&
                    c.Position.IsSameFloor(casterBody.Position) &&
                    c.Position.ChebyshevDistance2D(casterBody.Position) <= 6 &&
                    (c.CasterEntityId == actor.EntityId ||
                     (sm.CooperativeTwoPlayersAllowed && !string.IsNullOrEmpty(actor.PartyId) && c.PartyId == actor.PartyId)));

                if (partnerMatch is not null && !string.IsNullOrEmpty(sm.ResultCombinedSkillId) &&
                    content.Skills.TryGetValue(sm.ResultCombinedSkillId, out var fusedSkill))
                {
                    _recentComboCasts.Remove(partnerMatch);
                    // Dispara a 3ª técnica fundida!
                    BroadcastToAoiPlayers(casterBody.Position, new TileEffectVfxPacket(fusedSkill.Id, fusedSkill.Visual, 14, affectedTiles), outbox);
                    ExecuteSkillOperations(actor, casterBody, fusedSkill, content, affectedTiles, hitTargets, outbox);
                    ExecuteComposablePiecesForCast(actor, casterBody, fusedSkill, cast with { SkillId = fusedSkill.Id }, primaryTarget, affectedTiles, hitTargets, content, outbox);
                }
                else
                {
                    _recentComboCasts.Add(new RecentComboCastStamp(actor.EntityId, actor.PartyId, skill.Id, casterBody.Position, CurrentTick + windowTicks));
                }
                break;
            }
        }
    }

    partial void ExecuteAdvancedInterceptorPiece(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        LiveActorState? primaryTarget,
        InterceptorNullifierAdaptSpec ic,
        List<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var durTicks = SimClock.MsToTicks(Math.Max(1000, ic.DurationMs));

        switch (ic.Mode)
        {
            case InterceptorModeKind.ProgressiveAdaptation:
                actor.ProgressiveAdaptationActive = true;
                actor.AdaptationStepRatio = Math.Clamp(ic.AdaptationResistPerStack, 0.10, 0.40);
                actor.AdaptationMaxStacks = Math.Clamp(ic.AdaptationMaxStacks, 1, 6);
                break;

            case InterceptorModeKind.SharedVitalityLink:
            {
                var partner = _actors.Values.FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0)
                    ?? primaryTarget;
                if (partner is not null && partner.EntityId != actor.EntityId)
                {
                    actor.SharedVitalityPartnerEntityId = partner.EntityId;
                    actor.SharedVitalitySplitRatio = Math.Clamp(ic.DamageReductionOrRedirectRatio, 0.15, 0.85);
                    partner.SharedVitalityPartnerEntityId = actor.EntityId;
                    partner.SharedVitalitySplitRatio = actor.SharedVitalitySplitRatio;
                }
                break;
            }

            case InterceptorModeKind.SealTargetOrSkill:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ctx == CombatContextKind.Pvp
                        ? Math.Min(ic.DurationMs, content.ContextPolicies.PvpCaptureOrPocketMaxMs)
                        : (victim.IsBoss ? Math.Min(ic.DurationMs, 3000) : ic.DurationMs);
                    var sealTicks = ComputeDebuffTicks(actor, victim, SimClock.MsToTicks(Math.Max(500, effMs)));

                    victim.SealedUntilTick = CurrentTick + sealTicks;
                    victim.SealReleaseConditionTag = ic.SealReleaseConditionTag;
                    victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + sealTicks);
                    if (!victim.IsBoss)
                        victim.PowerNullifiedUntilTick = Math.Max(victim.PowerNullifiedUntilTick, CurrentTick + sealTicks);
                }
                break;
            }

            case InterceptorModeKind.ConditionalDualMortality:
            {
                EnsureWave2HooksWired();
                Wave3DualMortalityChecker = CheckDualMortalitySurvival;

                var twin = _actors.Values.FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == actor.EntityId && a.Hp > 0)
                    ?? primaryTarget;
                if (twin is not null && twin.EntityId != actor.EntityId)
                {
                    var syncTicks = SimClock.MsToTicks(Math.Max(500, ic.DualMortalitySyncWindowMs));
                    actor.DualMortalityPartnerEntityId = twin.EntityId;
                    actor.DualMortalitySyncWindowTicks = syncTicks;
                    twin.DualMortalityPartnerEntityId = actor.EntityId;
                    twin.DualMortalitySyncWindowTicks = syncTicks;
                }
                break;
            }

            case InterceptorModeKind.InvertIncomingHealToDamage:
            {
                foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                {
                    var ctx = DetermineCombatContext(actor, victim);
                    var effMs = ctx == CombatContextKind.Pvp ? Math.Min(ic.DurationMs, 3000) : ic.DurationMs;
                    victim.InvertHealToDamageUntilTick = CurrentTick + SimClock.MsToTicks(effMs);
                }
                break;
            }
        }
    }

    partial void ApplyWave3IncomingInterceptors(
        LiveActorState attacker,
        LiveActorState target,
        ref int rawDamage,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // 1. Criação de Vida Reflexiva (Giorno): golpear construto recém-nascido devolve 100% do dano ao atacante!
        if (CurrentTick < target.BirthDamageReflectUntilTick && attacker.EntityId != target.EntityId &&
            _currentTriggerRecursionDepth < content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            var reflected = rawDamage;
            rawDamage = 0;
            _currentTriggerRecursionDepth++;
            try
            {
                ApplyDamage(target, attacker, reflected, element, outbox, allowParry: false, attackLayer: attackLayer);
            }
            finally
            {
                _currentTriggerRecursionDepth--;
            }
            return;
        }

        // 2. Adaptação Progressiva (Mahoraga): ganha resistência cumulativa a cada golpe do mesmo elemento/assinatura e destrava penetração no teto!
        if (target.ProgressiveAdaptationActive)
        {
            var sig = element.ToString();
            var existingStacks = target.AdaptationStacksBySignature.GetValueOrDefault(sig, 0);
            if (existingStacks > 0)
            {
                var resist = Math.Min(0.85, existingStacks * target.AdaptationStepRatio);
                rawDamage = Math.Max(1, (int)Math.Round(rawDamage * (1.0 - resist)));
            }

            var nextStacks = Math.Min(target.AdaptationMaxStacks, existingStacks + 1);
            target.AdaptationStacksBySignature[sig] = nextStacks;
            if (nextStacks >= target.AdaptationMaxStacks)
                target.AdaptationUnlockedPenetration = true;
        }

        // 3. Vida Compartilhada (Stands / Espírito Ligado)
        if (target.SharedVitalityPartnerEntityId != 0 &&
            _actors.TryGetValue(target.SharedVitalityPartnerEntityId, out var partner) &&
            partner.Hp > 0 &&
            _currentTriggerRecursionDepth < content.SafetyLimits.MaxTriggerRecursionDepth)
        {
            var sharedPart = (int)Math.Round(rawDamage * target.SharedVitalitySplitRatio);
            rawDamage = Math.Max(1, rawDamage - sharedPart);
            if (sharedPart > 0)
            {
                _currentTriggerRecursionDepth++;
                try
                {
                    ApplyDamage(attacker, partner, sharedPart, element, outbox, allowParry: false, attackLayer: attackLayer);
                }
                finally
                {
                    _currentTriggerRecursionDepth--;
                }
            }
        }
    }

    private bool CheckDualMortalitySurvival(
        LiveActorState attacker,
        LiveActorState victim,
        DamageElement element,
        DamageLayerKind attackLayer,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (victim.DualMortalityPartnerEntityId == 0 ||
            !_actors.TryGetValue(victim.DualMortalityPartnerEntityId, out var twin) ||
            twin.Hp <= 0)
        {
            return false;
        }

        // Se atingido pela fraqueza fixa solar/conceitual, morre normalmente
        if (attackLayer == DamageLayerKind.Conceptual || GetFixedWeaknessMultiplier(victim, element) >= 1.95)
            return false;

        // Se o irmão/parceiro JÁ está derrubado em 1 HP dentro da janela de sincronia -> AMBOS morrem definitivamente!
        if (CurrentTick < twin.DualMortalityDownedUntilTick && twin.Hp <= 1)
        {
            twin.DualMortalityPartnerEntityId = 0;
            victim.DualMortalityPartnerEntityId = 0;
            twin.Hp = 0;
            HandleActorDeath(attacker, twin, outbox);
            return false;
        }

        // Caso contrário, este corpo cai a 1 HP na janela de sincronia; se o outro não for derrubado a tempo, regenera!
        victim.Hp = 1;
        victim.DualMortalityDownedUntilTick = CurrentTick + Math.Max((ushort)20, victim.DualMortalitySyncWindowTicks);
        return true;
    }

    private void StepWave3Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        _recentComboCasts.RemoveAll(c => CurrentTick >= c.ExpiresAtTick);

        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            // Recuperação de corpo com Morte Dupla Sincronizada caso a janela expire sem o gêmeo cair
            if (actor.DualMortalityDownedUntilTick != 0 && CurrentTick >= actor.DualMortalityDownedUntilTick && actor.Hp == 1)
            {
                actor.DualMortalityDownedUntilTick = 0;
                actor.Hp = Math.Max(10, actor.MaxHp / 4);
            }

            // Manutenção de entidades autônomas, raio de entidade ligada, ordens táticas e retorno de clones
            if (actor.IsSummon && _actors.TryGetValue(actor.OwnerEntityId, out var owner))
            {
                if (actor.AutonomousUpkeepPerSec > 0 && ((actor.EntityId + CurrentTick) % SimClock.TickRateHz == 0))
                {
                    if (owner.PrimaryResource < actor.AutonomousUpkeepPerSec)
                    {
                        OnAutonomousEntityDespawning(actor, owner, wasKilledInCombat: false, outbox);
                        DespawnActor(actor.EntityId, outbox);
                        continue;
                    }
                    owner.PrimaryResource -= actor.AutonomousUpkeepPerSec;
                }

                // Regeneração de soldados de sombra a partir da mana do monarca
                if (actor.ActiveAutonomousArchetype == AutonomousEntityArchetype.CorpseExtractedArmy &&
                    actor.Hp < actor.MaxHp && ((actor.EntityId + CurrentTick) % SimClock.TickRateHz == 0) && owner.PrimaryResource >= 6)
                {
                    owner.PrimaryResource -= 6;
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + 15);
                }

                // Restrição de raio de Entidade Ligada (TetheredSpirit)
                if (actor.ActiveAutonomousArchetype == AutonomousEntityArchetype.TetheredSpirit && actor.TetherMaxSqm > 0 &&
                    _grid.GetEntity(actor.EntityId) is { } sb && _grid.GetEntity(owner.EntityId) is { } ob &&
                    (!sb.Position.IsSameFloor(ob.Position) || sb.Position.ChebyshevDistance2D(ob.Position) > actor.TetherMaxSqm))
                {
                    var pullPos = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, ob.Position, actor.FootprintW, actor.FootprintH);
                    if (_grid.TryTeleportEntity(actor.EntityId, pullPos))
                        _aoi.Upsert(actor.EntityId, pullPos);
                }

                // Perseguidor Autônomo caça o alvo marcado/hostil em raio estendido (24 sqm)
                if (actor.ActiveAutonomousArchetype == AutonomousEntityArchetype.AutonomousPursuer &&
                    _grid.GetEntity(actor.EntityId) is { } pb && CurrentTick >= pb.NextStepAllowedTick)
                {
                    var hunted = _aoi.QueryViewport(pb.Position, 24, 24)
                        .Where(id => id != owner.EntityId && id != actor.EntityId && _actors.TryGetValue(id, out var c) && c.Hp > 0 && CanActorOffensivelyTarget(owner, c))
                        .Select(id => _actors[id])
                        .OrderByDescending(c => c.ActiveMarksUntilTick.Count)
                        .ThenBy(c => _grid.GetEntity(c.EntityId)?.Position.ChebyshevDistance2D(pb.Position) ?? 99)
                        .FirstOrDefault();

                    if (hunted is not null && _grid.GetEntity(hunted.EntityId) is { } hb)
                    {
                        actor.LockedTargetEntityId = hunted.EntityId;
                        if (pb.Position.ChebyshevDistance2D(hb.Position) > 1)
                            TryStepToward(actor, hb.Position, outbox);
                    }
                }
            }
        }
    }

    private void OnAutonomousEntityDespawning(LiveActorState entity, LiveActorState owner, bool wasKilledInCombat, List<OutboundEnvelope> outbox)
    {
        // Clones devolvem energia residual e análise ao invocador quando se dissipam!
        if (entity.ActiveAutonomousArchetype == AutonomousEntityArchetype.ResourceSplitClone || entity.ReturnReconAndManaOnDespawn)
        {
            if (entity.PrimaryResource > 0)
                owner.PrimaryResource = Math.Min(owner.MaxPrimaryResource, owner.PrimaryResource + entity.PrimaryResource);
        }

        // Herança de Totalidade (Megumi / Yuka): se invocação permanente domada cai em combate real, funde potência na tag de herança!
        if (wasKilledInCombat && !string.IsNullOrEmpty(entity.InheritanceTotalityTag))
        {
            var cur = owner.InheritedTotalityBonusByTag.GetValueOrDefault(entity.InheritanceTotalityTag, 0.0);
            owner.InheritedTotalityBonusByTag[entity.InheritanceTotalityTag] = Math.Min(1.20, cur + 0.45);
        }
    }

    private void SyncDynamicVaultToClient(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(actor))
            return;
        var validSkills = actor.DynamicMutatedSkillVaultUntilTick
            .Where(kv => CurrentTick < kv.Value)
            .Select(kv => kv.Key)
            .ToList();
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new SkillBarOverrideDeltaPacket(actor.EntityId, "dynamic_vault", false, validSkills)));
    }

    // Ponte para Onda 4 (S01..S04)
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
        List<OutboundEnvelope> outbox);

    partial void StepWave4Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox);
    partial void AppendWave4Digest(StringBuilder sb);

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
        List<OutboundEnvelope> outbox)
    {
        if (piece.Kind is ComposablePieceKind.P08_AutonomousEntityAndArmy or ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion)
        {
            ExecuteWave3Piece(actor, casterBody, skill, cast, primaryTarget, piece, affectedTiles, hitTargets, content, outbox);
            return;
        }

        ExecuteWave4Piece(actor, casterBody, skill, cast, primaryTarget, piece, affectedTiles, hitTargets, content, outbox);
    }

    partial void StepWave3And4Systems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        StepWave3Systems(content, outbox);
        StepWave4Systems(content, outbox);
    }

    partial void AppendWave3And4Digest(StringBuilder sb)
    {
        AppendWave4Digest(sb);
    }
}
