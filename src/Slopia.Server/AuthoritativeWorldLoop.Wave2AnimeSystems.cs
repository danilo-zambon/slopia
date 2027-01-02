using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public enum TenShadowKind : byte
{
    DivineDogs = 0,
    Nue = 1,
    GreatSerpent = 2,
    Toad = 3,
    MaxElephant = 4,
    RabbitEscape = 5,
    RoundDeer = 6,
    PiercingOx = 7,
    TigerFuneral = 8,
    Mahoraga = 9
}

public sealed class ActiveJudgmentSentence
{
    public required ulong CasterEntityId { get; init; }
    public required TileCoord AnchorTile { get; init; }
    public required ulong ExpiresAtTick { get; init; }
    public required double PotencyMultiplier { get; init; }
    public required double PotencyAmplifier { get; init; }
}

public sealed class ActiveStationaryBladeStorm
{
    public required ulong CasterEntityId { get; init; }
    public required string SkillId { get; init; }
    public required TileCoord CenterTile { get; init; }
    public required int RadiusSqm { get; init; }
    public required double PotencyMultiplier { get; init; }
    public required double PotencyAmplifier { get; init; }
    public required DamageElement Element { get; init; }
    public required string VfxAssetId { get; init; }
    public required ulong NextPulseTick { get; set; }
    public required ulong ExpiresAtTick { get; init; }
    public required ushort PulseIntervalTicks { get; init; }
}

public sealed partial class LiveActorState
{
    // Yuta Okkotsu: Grimório permanente de skills copiadas (sobrevive à morte e a logouts via SQLite v10!)
    public HashSet<string> CopiedSkillVault { get; } = new(StringComparer.Ordinal);
    public List<string> CopiedSkillOrder { get; } = [];
    public string? ActiveMimicCopiedSkillId { get; set; }
    public ulong ActiveMimicCopiedSkillUntilTick { get; set; }
    public bool IsRikaToggleGuardian { get; set; }
    public string? RikaToggleSkillId { get; set; }

    public bool AddCopiedSkill(string skillId)
    {
        if (string.IsNullOrWhiteSpace(skillId))
            return false;
        if (!CopiedSkillVault.Add(skillId))
            return false;
        CopiedSkillOrder.Add(skillId);
        return true;
    }

    public List<string> GetOrderedCopiedSkillIds()
    {
        if (CopiedSkillVault.Count == 0)
            return [];
        var list = new List<string>(CopiedSkillVault.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in CopiedSkillOrder)
        {
            if (CopiedSkillVault.Contains(id) && seen.Add(id))
                list.Add(id);
        }
        foreach (var id in CopiedSkillVault.OrderBy(s => s, StringComparer.Ordinal))
        {
            if (seen.Add(id))
                list.Add(id);
        }
        return list;
    }

    // Kurapika: Zetsu Forçado (Chain Jail) e Sentença Condicional (Judgment Chain)
    public ulong ZetsuSilencedUntilTick { get; set; }
    public ActiveJudgmentSentence? ActiveJudgmentSentence { get; set; }

    // Megumi Fushiguro: Dez Sombras canônicas + seletor da Skill 1 (-1 = Aleatório, 0..9 = sombra específica) + Roda Dourada
    public bool IsTenShadowSummon { get; set; }
    public bool IsTenShadowSingleSlot { get; set; }
    public List<TenShadowKind> TenShadowAbilities { get; } = [];
    public ulong NextTenShadowAbilityTick { get; set; }
    public int NextTenShadowRotationIndex { get; set; }
    public sbyte SelectedTenShadowIndex { get; set; } = -1;
    public bool HasActiveAdaptationWheel { get; set; }
    public Dictionary<string, int> WheelAdaptationBySignature { get; } = new(StringComparer.Ordinal);
    public string? LastSyncedSpecialKitSignature { get; set; }

    // Boneco de treino: timestamp do último golpe recebido para retorno em 10s
    public ulong LastDamagedAtTick { get; set; }

    // Geto Uzumaki: absorção temporária (20s) da soma de TODOS os 18 atributos e status das criaturas sacrificadas
    public int UzumakiAbsorbedMaxHpBonus { get; set; }
    public int UzumakiAbsorbedMaxResourceBonus { get; set; }
    public int UzumakiAbsorbedAttackBonus { get; set; }
    public int UzumakiAbsorbedDefenseBonus { get; set; }
    public int UzumakiAbsorbedMagicDefenseBonus { get; set; }
    public int UzumakiAbsorbedMightBonus { get; set; }
    public int UzumakiAbsorbedAgilityBonus { get; set; }
    public double UzumakiAbsorbedCritBonus { get; set; }
    public double UzumakiAbsorbedCritDamageBonus { get; set; }
    public double UzumakiAbsorbedDamageMultBonus { get; set; }
    public int UzumakiAbsorbedCooldownReductionMs { get; set; }
    public double UzumakiAbsorbedCooldownReductionRatio { get; set; }
    public int UzumakiAbsorbedEnergyRegenBonus { get; set; }
    public int UzumakiAbsorbedHpRegenBonus { get; set; }
    public double UzumakiAbsorbedAttackSpeedBonus { get; set; }
    public double UzumakiAbsorbedLifestealRatio { get; set; }
    public double UzumakiAbsorbedTenacityRatio { get; set; }
    public double UzumakiAbsorbedDefensePenetrationRatio { get; set; }
    public double UzumakiAbsorbedSummonPowerBonus { get; set; }
    public double UzumakiAbsorbedEvasionChance { get; set; }
    public double UzumakiAbsorbedStatusDurationBonus { get; set; }
    public double UzumakiAbsorbedStatusPotencyBonus { get; set; }
    public double UzumakiAbsorbedSummonDurationBonus { get; set; }
    public double UzumakiAbsorbedAreaSizeBonus { get; set; }
    public double UzumakiAbsorbedSkillResetChance { get; set; }
    public double UzumakiAbsorbedLuckBonus { get; set; }
    public ulong UzumakiStatsBuffUntilTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveStationaryBladeStorm> _stationaryBladeStorms = [];

    private sealed record TenShadowTemplate(
        TenShadowKind Kind,
        string DisplayName,
        int EntityCount,
        ushort PrimaryOutfitId,
        ushort SecondaryOutfitId,
        double HpScale,
        double AtkScale,
        int PreferredRangeSqm);

    private static readonly TenShadowTemplate[] CanonicalTenShadows =
    [
        new(TenShadowKind.DivineDogs,   "Caes Divinos",       2, 9001, 9002, 0.72, 0.85, 1),
        new(TenShadowKind.Nue,          "Nue",                1, 9003, 9003, 0.75, 0.80, 4),
        new(TenShadowKind.GreatSerpent, "Grande Serpente",    1, 9004, 9004, 0.90, 0.82, 2),
        new(TenShadowKind.Toad,         "Sapo Gama",          2, 9005, 9005, 0.65, 0.62, 4),
        new(TenShadowKind.MaxElephant,  "Elefante Maximo",    1, 9006, 9006, 1.30, 0.95, 4),
        new(TenShadowKind.RabbitEscape, "Fuga dos Coelhos",   5, 9007, 9007, 0.25, 0.22, 1),
        new(TenShadowKind.RoundDeer,    "Cervo Redondo",      1, 9008, 9008, 1.05, 0.50, 3),
        new(TenShadowKind.PiercingOx,   "Touro Perfurante",   1, 9009, 9009, 1.05, 1.05, 1),
        new(TenShadowKind.TigerFuneral, "Tigre Funebre",      1, 9010, 9010, 0.95, 1.12, 1),
        new(TenShadowKind.Mahoraga,     "General Mahoraga",   1, 9011, 9011, 1.65, 1.20, 1)
    ];

    private void StepWave2AnimeSystems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Tempestade de Espadas estacionária (Zagred — 5s chovendo espadas no tile fixo!)
        for (var i = _stationaryBladeStorms.Count - 1; i >= 0; i--)
        {
            var storm = _stationaryBladeStorms[i];
            if (CurrentTick >= storm.ExpiresAtTick || !_actors.TryGetValue(storm.CasterEntityId, out var caster) || caster.Hp <= 0)
            {
                _stationaryBladeStorms.RemoveAt(i);
                continue;
            }
            if (CurrentTick < storm.NextPulseTick)
                continue;

            storm.NextPulseTick = CurrentTick + storm.PulseIntervalTicks;
            if (_grid.IsProtectionZone(storm.CenterTile))
                continue;

            var tiles = ActiveSpatialDomain.GetCircularAreaTiles(storm.CenterTile, storm.RadiusSqm);
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(caster, tiles, isOffensive: true, victims);
            var dmg = ComputeChoreoDamage(caster, storm.PotencyMultiplier * storm.PotencyAmplifier);
            foreach (var v in victims.Where(t => t.EntityId != caster.EntityId && t.Hp > 0))
                ApplyDamage(caster, v, dmg, storm.Element, outbox);

            BroadcastToAoiPlayers(
                storm.CenterTile,
                new SkillCinematicVfxPacket(
                    storm.SkillId,
                    storm.VfxAssetId,
                    null,
                    VfxAnchorMode.CenterpieceWorld,
                    VfxBlendMode.Additive,
                    storm.CenterTile,
                    storm.CenterTile,
                    0,
                    Math.Max(3.6f, storm.RadiusSqm * 1.45f),
                    (ushort)(storm.PulseIntervalTicks + 2)),
                outbox);
        }

        // 2. Sentença da Corrente de Julgamento (Kurapika): verifica se alvo fugiu (> 2 SQMs do ponto da sentença)!
        foreach (var victim in _actors.Values.ToList())
        {
            var js = victim.ActiveJudgmentSentence;
            if (js is null)
                continue;

            if (victim.Hp <= 0 || CurrentTick >= js.ExpiresAtTick)
            {
                victim.ActiveJudgmentSentence = null;
                continue;
            }

            if (_grid.GetEntity(victim.EntityId) is { } vBody &&
                (!vBody.Position.IsSameFloor(js.AnchorTile) || vBody.Position.ChebyshevDistance2D(js.AnchorTile) > 2))
            {
                TriggerJudgmentChainExecution(victim, "quebrou a regra de movimento", outbox);
            }
        }

        // 3. Regeneração passiva de vida das invocações do Geto (upgrade effect_summon_regen: a cada 2s = 40 ticks)
        if (CurrentTick % 40 == 0)
        {
            for (var si = 0; si < _summonActors.Count; si++)
            {
                var sum = _summonActors[si];
                if (sum.Hp <= 0 || sum.Hp >= sum.MaxHp)
                    continue;
                if (!_actors.TryGetValue(sum.OwnerEntityId, out var owner) || owner.TreeEffects.SummonPassiveRegenRatio <= 0)
                    continue;

                var heal = Math.Max(5, (int)Math.Round(sum.MaxHp * owner.TreeEffects.SummonPassiveRegenRatio));
                var actual = Math.Min(heal, sum.MaxHp - sum.Hp);
                if (actual <= 0)
                    continue;

                sum.Hp += actual;
                SyncDeployedCapturedSpiritHp(owner, sum);
                if (_grid.GetEntity(sum.EntityId) is { } sBody)
                {
                    BroadcastToAoiPlayers(
                        sBody.Position,
                        new CombatHitEventPacket(owner.EntityId, sum.EntityId, sBody.Position, actual, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, sum.Hp, sum.MaxHp),
                        outbox);
                }
            }
        }

        // 4. Expiração do buff temporário de status somados do Uzumaki (Geto)
        for (var pi = 0; pi < _humanPlayerActors.Count; pi++)
        {
            var act = _humanPlayerActors[pi];
            if (act.UzumakiStatsBuffUntilTick > 0 && CurrentTick >= act.UzumakiStatsBuffUntilTick)
            {
                act.UzumakiStatsBuffUntilTick = 0;
                act.UzumakiAbsorbedMaxHpBonus = 0;
                act.UzumakiAbsorbedMaxResourceBonus = 0;
                act.UzumakiAbsorbedAttackBonus = 0;
                act.UzumakiAbsorbedDefenseBonus = 0;
                act.UzumakiAbsorbedMagicDefenseBonus = 0;
                act.UzumakiAbsorbedMightBonus = 0;
                act.UzumakiAbsorbedAgilityBonus = 0;
                act.UzumakiAbsorbedCritBonus = 0;
                act.UzumakiAbsorbedCritDamageBonus = 0;
                act.UzumakiAbsorbedDamageMultBonus = 0;
                act.UzumakiAbsorbedCooldownReductionMs = 0;
                act.UzumakiAbsorbedCooldownReductionRatio = 0;
                act.UzumakiAbsorbedEnergyRegenBonus = 0;
                act.UzumakiAbsorbedHpRegenBonus = 0;
                act.UzumakiAbsorbedAttackSpeedBonus = 0;
                act.UzumakiAbsorbedLifestealRatio = 0;
                act.UzumakiAbsorbedTenacityRatio = 0;
                act.UzumakiAbsorbedDefensePenetrationRatio = 0;
                act.UzumakiAbsorbedSummonPowerBonus = 0;
                act.UzumakiAbsorbedEvasionChance = 0;
                act.UzumakiAbsorbedStatusDurationBonus = 0;
                act.UzumakiAbsorbedStatusPotencyBonus = 0;
                act.UzumakiAbsorbedSummonDurationBonus = 0;
                act.UzumakiAbsorbedAreaSizeBonus = 0;
                act.UzumakiAbsorbedSkillResetChance = 0;
                act.UzumakiAbsorbedLuckBonus = 0;
                ApplyAggregatedVocationAndTreeStats(act, content);
                if (IsHumanPlayer(act))
                {
                    SendInventorySync(act, outbox);
                    EmitCharacterAttributesSync(act, outbox);
                    outbox.Add(new OutboundEnvelope(act.EntityId, new VitalsAndCooldownDeltaPacket(act.EntityId, act.Hp, act.MaxHp, act.PrimaryResource, act.MaxPrimaryResource, null, 0, null, 0)));
                    outbox.Add(new OutboundEnvelope(act.EntityId, new SystemLogMessagePacket(0, "Os atributos absorvidos pela Espiral Maxima expiraram.")));
                }
            }
        }

        // 5. Retorno automático de Bonecos de Treino à posição original após 10s (200 ticks) sem sofrer ataque
        if (CurrentTick % 10 == 0)
        {
            for (var di = 0; di < _nonMonsterSupportActors.Count; di++)
            {
                var dummy = _nonMonsterSupportActors[di];
                if (!dummy.IsTrainingDummy || dummy.Hp <= 0)
                    continue;
                if (_grid.GetEntity(dummy.EntityId) is not { } dBody)
                    continue;
                if (dBody.Position == dummy.HomeSpawn)
                    continue;
                if (CurrentTick < dummy.LastDamagedAtTick + 200UL)
                    continue;

                var movedHome = _grid.TryTeleportEntity(dummy.EntityId, dummy.HomeSpawn);
                var dest = dummy.HomeSpawn;
                if (!movedHome)
                {
                    dest = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, dummy.HomeSpawn, dummy.FootprintW, dummy.FootprintH);
                    movedHome = _grid.TryTeleportEntity(dummy.EntityId, dest);
                }
                if (movedHome)
                {
                    dummy.Hp = dummy.MaxHp;
                    _aoi.Upsert(dummy.EntityId, dest);
                    BroadcastSpawnToNearbyPlayers(dummy, dest, outbox);
                }
            }
        }
    }

    public const int AdminInfiniteGoldAmount = 999_999_999;

    public void EnforceAdminPrivileges(LiveActorState actor, ImmutableWorldContent content)
    {
        if (!actor.IsAdminAccount)
            return;

        var changedLevel = false;
        if (actor.Level < 100)
        {
            actor.Level = 100;
            changedLevel = true;
        }
        if (actor.HighestLevelReached < 100)
            actor.HighestLevelReached = 100;

        actor.Gold = AdminInfiniteGoldAmount;
        if (changedLevel)
        {
            ApplyAggregatedVocationAndTreeStats(actor, content);
            actor.Hp = actor.MaxHp;
            actor.PrimaryResource = actor.MaxPrimaryResource;
        }
    }

    /// <summary>
    /// Passiva Reativa da Rika (Yuta — 0 Mana):
    /// Sempre que Yuta com espelho_manifestacao_guardia desbloqueada sofre um ataque,
    /// Rika aparece automaticamente para defende-lo e contra-atacar por 15s, reduzindo em 20% todo dano recebido!
    /// </summary>
    private double TryTriggerReactiveRikaDefense(
        LiveActorState attacker,
        LiveActorState defender,
        List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(defender) || attacker.EntityId == defender.EntityId)
            return 1.0;

        var hasRikaPassive = defender.UnlockedTreeSkillIds.Contains("espelho_manifestacao_guardia")
            || defender.ActiveEquippedItemSkillIds.Contains("espelho_manifestacao_guardia");

        var existingRika = _actors.Values.FirstOrDefault(a =>
            a.IsSummon && a.IsRikaToggleGuardian && a.OwnerEntityId == defender.EntityId && a.Hp > 0);

        if (!hasRikaPassive && existingRika is null)
            return 1.0;

        if (existingRika is not null)
        {
            // Atualiza duração defensiva de 15s (escalada por Tempo de Invocação) e foca o agressor se ociosa
            if (existingRika.SummonExpiresAtTick != ulong.MaxValue)
                existingRika.SummonExpiresAtTick = CurrentTick + ComputeSummonDurationTicks(defender, 300UL);
            if (existingRika.LockedTargetEntityId == 0 && CanActorOffensivelyTarget(existingRika, attacker))
                existingRika.LockedTargetEntityId = attacker.EntityId;
            return 0.80;
        }

        // Manifesta Rika automaticamente (custo 0 de Mana!) para defender Yuta
        if (_grid.GetEntity(defender.EntityId) is { } defBody)
        {
            var rika = SpawnReactiveRikaGuardian(defender, defBody, attacker, outbox);
            if (rika is not null)
            {
                BroadcastToAoiPlayers(
                    defBody.Position,
                    new SkillCinematicVfxPacket(
                        "espelho_manifestacao_guardia",
                        "vfx_yuta_rika_aura",
                        null,
                        VfxAnchorMode.AttachedToActor,
                        VfxBlendMode.Additive,
                        defBody.Position,
                        defBody.Position,
                        defender.EntityId,
                        3.2f,
                        14),
                    outbox);
                outbox.Add(new OutboundEnvelope(
                    defender.EntityId,
                    new SystemLogMessagePacket(0, "Guardia Espectral manifestou-se para defende-lo (-20% dano sofrido)!")));
            }
        }
        return 0.80;
    }

    private LiveActorState CreateRikaGuardianActor(
        LiveActorState owner,
        string skillId,
        ulong expiresAtTick,
        ushort outfitId,
        string name,
        LiveActorState? aggressor)
    {
        var summonId = AllocateEntityId();
        var rikaMaxHp = Math.Max(650, (int)Math.Round(owner.MaxHp * 2.40));
        var rikaAtk = Math.Max(48, (int)Math.Round(owner.BaseAttackPower * 1.75));
        var rikaDef = Math.Max(26, (int)Math.Round(owner.BaseDefense * 1.50));
        return new LiveActorState
        {
            EntityId = summonId,
            CharacterId = $"rika_{summonId}",
            Name = name,
            Level = Math.Max(1, owner.Level),
            IsMonster = false,
            IsSummon = true,
            IsRikaToggleGuardian = true,
            RikaToggleSkillId = skillId,
            OwnerEntityId = owner.EntityId,
            SummonExpiresAtTick = expiresAtTick,
            OutfitId = outfitId > 0 ? outfitId : (ushort)9012,
            Hp = rikaMaxHp,
            MaxHp = rikaMaxHp,
            PrimaryResource = 500,
            MaxPrimaryResource = 500,
            BaseAttackPower = rikaAtk,
            BaseDefense = rikaDef,
            AttributeCritChanceBonus = Math.Max(0.25, owner.AttributeCritChanceBonus),
            AttributeDamageMultiplierBonus = Math.Max(0.25, owner.AttributeDamageMultiplierBonus),
            AutoAttackRangeSqm = 2,
            PreferredAiRangeSqm = 1,
            AutoAttackIntervalTicks = 12,
            LockedTargetEntityId = aggressor is not null && aggressor.Hp > 0 && CanActorOffensivelyTarget(owner, aggressor) ? aggressor.EntityId : 0UL
        };
    }

    private LiveActorState? SpawnReactiveRikaGuardian(
        LiveActorState owner,
        SpatialEntityBody ownerBody,
        LiveActorState? aggressor,
        List<OutboundEnvelope> outbox)
    {
        var rika = CreateRikaGuardianActor(
            owner,
            "espelho_manifestacao_guardia",
            CurrentTick + 300UL, // 15s defensivos (escalados por Tempo de Invocação no TrySpawnActor)
            9012,
            "Guardia Espectral",
            aggressor);
        var desired = new TileCoord(ownerBody.Position.X + 1, ownerBody.Position.Y, ownerBody.Position.Z);
        return TrySpawnActor(rika, desired, baseStepTicks: 2, outbox) ? rika : null;
    }

    /// <summary>
    /// Seleciona até <paramref name="maxTargets"/> inimigos hostis próximos (padrão 5) para ataques multi-alvo da Rika.
    /// Inclui sempre o alvo primário e prioriza inimigos mais próximos de forma 100% determinística.
    /// </summary>
    private List<(LiveActorState Target, SpatialEntityBody Body)> FindRikaMultiTargets(
        LiveActorState rika,
        SpatialEntityBody rikaBody,
        LiveActorState primaryTarget,
        SpatialEntityBody primaryBody,
        int maxTargets = 5,
        int rangeSqm = 3)
    {
        var results = new List<(LiveActorState Target, SpatialEntityBody Body)>(maxTargets)
        {
            (primaryTarget, primaryBody)
        };
        if (maxTargets <= 1)
            return results;

        var scanRadius = Math.Max(rangeSqm, 3) + 2;
        var extras = _aoi.QueryViewport(rikaBody.Position, scanRadius, scanRadius)
            .Where(id => id != primaryTarget.EntityId &&
                         id != rika.EntityId &&
                         id != rika.OwnerEntityId &&
                         _actors.TryGetValue(id, out var cand) &&
                         cand.Hp > 0 &&
                         !cand.IsNpc &&
                         cand.IsTrainingDummy == primaryTarget.IsTrainingDummy &&
                         CanActorOffensivelyTarget(rika, cand) &&
                         _grid.GetEntity(cand.EntityId) is { } cb &&
                         cb.Position.IsSameFloor(rikaBody.Position) &&
                         !_grid.IsProtectionZone(cb.Position) &&
                         (cb.Position.ChebyshevDistance2D(rikaBody.Position) <= rangeSqm ||
                          cb.Position.ChebyshevDistance2D(primaryBody.Position) <= 2))
            .Select(id => (_actors[id], _grid.GetEntity(id)!))
            .OrderBy(pair => pair.Item2.Position.ChebyshevDistance2D(rikaBody.Position))
            .ThenBy(pair => pair.Item1.EntityId)
            .Take(maxTargets - 1);

        foreach (var pair in extras)
            results.Add(pair);

        return results;
    }

    private TenShadowKind SelectSmartTenShadowAbility(LiveActorState summon, LiveActorState owner, LiveActorState target, int dist)
    {
        if (summon.TenShadowAbilities.Count == 1)
            return summon.TenShadowAbilities[0];

        // Prioridade 1: Cura/anti-escudo (Cervo Redondo) quando dono ferido ou alvo com escudo
        if (summon.TenShadowAbilities.Contains(TenShadowKind.RoundDeer) &&
            (owner.Hp < owner.MaxHp * 0.78 || target.ShieldHp > 0 || target.EnergyArmorHp > 0))
            return TenShadowKind.RoundDeer;

        // Prioridade 2: À distância (>= 2 SQMs), prefere habilidades de alcance/investida
        if (dist >= 2)
        {
            TenShadowKind[] rangedPref = [TenShadowKind.PiercingOx, TenShadowKind.MaxElephant, TenShadowKind.Nue, TenShadowKind.Toad, TenShadowKind.GreatSerpent];
            var rangedMatches = summon.TenShadowAbilities.Where(a => rangedPref.Contains(a)).ToList();
            if (rangedMatches.Count > 0)
                return rangedMatches[_rng.NextInt(0, rangedMatches.Count)];
        }
        else
        {
            // Curta distância: prefere golpes brutais de contato
            TenShadowKind[] meleePref = [TenShadowKind.Mahoraga, TenShadowKind.TigerFuneral, TenShadowKind.DivineDogs, TenShadowKind.GreatSerpent];
            var meleeMatches = summon.TenShadowAbilities.Where(a => meleePref.Contains(a)).ToList();
            if (meleeMatches.Count > 0)
                return meleeMatches[_rng.NextInt(0, meleeMatches.Count)];
        }

        return summon.TenShadowAbilities[_rng.NextInt(0, summon.TenShadowAbilities.Count)];
    }

    private static int ComputeAutoEquipItemScore(OwnedItemStack stack, ItemTemplateDefinition tmpl)
    {
        var score = ((int)tmpl.Rarity * 140)
            + ((int)tmpl.Grade * 85)
            + (tmpl.BonusAttack * 14)
            + (tmpl.BonusDefense * 12)
            + (tmpl.BonusMaxHp * 2)
            + (tmpl.BonusAgility * 16)
            + ((stack.RolledSkillIds?.Count ?? 0) * 150)
            + (tmpl.RequiredLevel * 4);
        return score;
    }

    private static readonly EquipmentSlotKind[] AutoEquipSimpleSlots =
    [
        EquipmentSlotKind.Helmet,
        EquipmentSlotKind.Amulet,
        EquipmentSlotKind.Armor,
        EquipmentSlotKind.Pants,
        EquipmentSlotKind.Boots
    ];

    private static readonly EquipmentSlotKind[] AutoEquipRingSlots =
    [
        EquipmentSlotKind.Ring1,
        EquipmentSlotKind.Ring2
    ];

    private void TryAutoEquipBestItems(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(actor) || !actor.AutoCombatConfig.AutoEquipBestItemsEnabled || actor.CarriedItems.Count == 0)
            return;

        var changed = false;
        List<string>? equippedNames = null;

        // 1. Slots unitários padrão
        foreach (var slot in AutoEquipSimpleSlots)
        {
            var curIdx = actor.CarriedItems.FindIndex(i => i.EquippedSlot == slot);
            var curScore = (curIdx >= 0 && content.Items.TryGetValue(actor.CarriedItems[curIdx].TemplateId, out var curTmpl))
                ? ComputeAutoEquipItemScore(actor.CarriedItems[curIdx], curTmpl)
                : -1;

            var bestIdx = -1;
            var bestScore = curScore;
            for (var i = 0; i < actor.CarriedItems.Count; i++)
            {
                var st = actor.CarriedItems[i];
                if (st.EquippedSlot.HasValue || !content.Items.TryGetValue(st.TemplateId, out var tmpl))
                    continue;
                if (tmpl.Slot != slot || actor.Level < tmpl.RequiredLevel)
                    continue;
                var sc = ComputeAutoEquipItemScore(st, tmpl);
                if (sc > bestScore)
                {
                    bestScore = sc;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                if (curIdx >= 0)
                    actor.CarriedItems[curIdx] = actor.CarriedItems[curIdx] with { EquippedSlot = null };
                actor.CarriedItems[bestIdx] = actor.CarriedItems[bestIdx] with { EquippedSlot = slot };
                if (content.Items.TryGetValue(actor.CarriedItems[bestIdx].TemplateId, out var eqTmpl))
                    (equippedNames ??= []).Add(content.Glossary.Resolve(eqTmpl.NameKey));
                changed = true;
            }
        }

        // 2. Anéis (Ring1 & Ring2): equipa os 2 melhores anéis disponíveis
        foreach (var rSlot in AutoEquipRingSlots)
        {
            var curIdx = actor.CarriedItems.FindIndex(i => i.EquippedSlot == rSlot);
            var curScore = (curIdx >= 0 && content.Items.TryGetValue(actor.CarriedItems[curIdx].TemplateId, out var curTmpl))
                ? ComputeAutoEquipItemScore(actor.CarriedItems[curIdx], curTmpl)
                : -1;

            var bestIdx = -1;
            var bestScore = curScore;
            for (var i = 0; i < actor.CarriedItems.Count; i++)
            {
                var st = actor.CarriedItems[i];
                if (st.EquippedSlot.HasValue || !content.Items.TryGetValue(st.TemplateId, out var tmpl))
                    continue;
                if (tmpl.Slot is not (EquipmentSlotKind.Ring1 or EquipmentSlotKind.Ring2) || actor.Level < tmpl.RequiredLevel)
                    continue;
                var sc = ComputeAutoEquipItemScore(st, tmpl);
                if (sc > bestScore)
                {
                    bestScore = sc;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                if (curIdx >= 0)
                    actor.CarriedItems[curIdx] = actor.CarriedItems[curIdx] with { EquippedSlot = null };
                actor.CarriedItems[bestIdx] = actor.CarriedItems[bestIdx] with { EquippedSlot = rSlot };
                if (content.Items.TryGetValue(actor.CarriedItems[bestIdx].TemplateId, out var eqTmpl))
                    (equippedNames ??= []).Add(content.Glossary.Resolve(eqTmpl.NameKey));
                changed = true;
            }
        }

        // 3. Mãos: compara melhor 2H vs melhor (1H + OffHand)
        var curMhIdx = actor.CarriedItems.FindIndex(i => i.EquippedSlot == EquipmentSlotKind.MainHand);
        var curOhIdx = actor.CarriedItems.FindIndex(i => i.EquippedSlot == EquipmentSlotKind.OffHand);
        var curMhIsTwoHanded = false;
        var curHandScore = (curMhIdx >= 0 || curOhIdx >= 0) ? 0 : -1;
        if (curMhIdx >= 0 && content.Items.TryGetValue(actor.CarriedItems[curMhIdx].TemplateId, out var curMhT))
        {
            curHandScore += ComputeAutoEquipItemScore(actor.CarriedItems[curMhIdx], curMhT);
            curMhIsTwoHanded = curMhT.IsTwoHanded;
        }
        if (curOhIdx >= 0 && content.Items.TryGetValue(actor.CarriedItems[curOhIdx].TemplateId, out var curOhT))
            curHandScore += ComputeAutoEquipItemScore(actor.CarriedItems[curOhIdx], curOhT);

        int best1H = -1, best1HScore = -1, best2H = -1, best2HScore = -1, bestOh = -1, bestOhScore = -1;
        for (var i = 0; i < actor.CarriedItems.Count; i++)
        {
            var st = actor.CarriedItems[i];
            if (!content.Items.TryGetValue(st.TemplateId, out var tmpl) || actor.Level < tmpl.RequiredLevel)
                continue;
            if (tmpl.Slot == EquipmentSlotKind.MainHand)
            {
                var sc = ComputeAutoEquipItemScore(st, tmpl);
                if (tmpl.IsTwoHanded)
                {
                    if (sc > best2HScore) { best2HScore = sc; best2H = i; }
                }
                else
                {
                    if (sc > best1HScore) { best1HScore = sc; best1H = i; }
                }
            }
            else if (tmpl.Slot == EquipmentSlotKind.OffHand)
            {
                var sc = ComputeAutoEquipItemScore(st, tmpl);
                if (sc > bestOhScore) { bestOhScore = sc; bestOh = i; }
            }
        }

        var hasAny1HOrOh = best1H >= 0 || bestOh >= 0;
        var combo1HScore = hasAny1HOrOh
            ? (best1H >= 0 ? best1HScore : 0) + (bestOh >= 0 ? bestOhScore : 0)
            : -1;
        if (best2H >= 0 && best2HScore > combo1HScore && best2HScore > curHandScore)
        {
            if (curMhIdx >= 0 && curMhIdx != best2H)
                actor.CarriedItems[curMhIdx] = actor.CarriedItems[curMhIdx] with { EquippedSlot = null };
            if (curOhIdx >= 0)
                actor.CarriedItems[curOhIdx] = actor.CarriedItems[curOhIdx] with { EquippedSlot = null };
            actor.CarriedItems[best2H] = actor.CarriedItems[best2H] with { EquippedSlot = EquipmentSlotKind.MainHand };
            if (content.Items.TryGetValue(actor.CarriedItems[best2H].TemplateId, out var eqTmpl))
                (equippedNames ??= []).Add(content.Glossary.Resolve(eqTmpl.NameKey));
            changed = true;
        }
        else if (hasAny1HOrOh && combo1HScore > curHandScore)
        {
            if (best1H >= 0 && best1H != curMhIdx)
            {
                if (curMhIdx >= 0)
                    actor.CarriedItems[curMhIdx] = actor.CarriedItems[curMhIdx] with { EquippedSlot = null };
                actor.CarriedItems[best1H] = actor.CarriedItems[best1H] with { EquippedSlot = EquipmentSlotKind.MainHand };
                if (content.Items.TryGetValue(actor.CarriedItems[best1H].TemplateId, out var eqTmpl))
                    (equippedNames ??= []).Add(content.Glossary.Resolve(eqTmpl.NameKey));
                changed = true;
            }
            else if (best1H < 0 && curMhIdx >= 0 && curMhIsTwoHanded)
            {
                // Desequipa arma 2H antes de equipar escudo/OffHand melhor para jamais coexistirem 2H + OffHand
                actor.CarriedItems[curMhIdx] = actor.CarriedItems[curMhIdx] with { EquippedSlot = null };
                changed = true;
            }
            if (bestOh >= 0 && bestOh != curOhIdx)
            {
                if (curOhIdx >= 0)
                    actor.CarriedItems[curOhIdx] = actor.CarriedItems[curOhIdx] with { EquippedSlot = null };
                actor.CarriedItems[bestOh] = actor.CarriedItems[bestOh] with { EquippedSlot = EquipmentSlotKind.OffHand };
                if (content.Items.TryGetValue(actor.CarriedItems[bestOh].TemplateId, out var eqTmpl))
                    (equippedNames ??= []).Add(content.Glossary.Resolve(eqTmpl.NameKey));
                changed = true;
            }
        }

        if (changed)
        {
            RecalculateEquipmentBonuses(actor, content);
            SendInventorySync(actor, outbox);
            EmitCharacterAttributesSync(actor, outbox);
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
            if (equippedNames is { Count: > 0 })
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Auto-Equip: equipou {string.Join(", ", equippedNames)}!")));
        }
    }

    private void TryAutoTargetNextEnemyOnKill(LiveActorState deadVictim, List<OutboundEnvelope> outbox)
    {
        foreach (var player in _actors.Values)
        {
            if (!IsHumanPlayer(player) || player.Hp <= 0 || player.LockedTargetEntityId != deadVictim.EntityId)
                continue;
            if (!player.AutoCombatConfig.AutoTargetNextEnemyEnabled)
                continue;
            if (_grid.GetEntity(player.EntityId) is not { } pBody || _grid.IsProtectionZone(pBody.Position))
                continue;

            var nextEnemy = _aoi.QueryViewport(pBody.Position, 8, 8)
                .Where(id => id != player.EntityId && id != deadVictim.EntityId &&
                             _actors.TryGetValue(id, out var cand) &&
                             cand.Hp > 0 &&
                             cand.IsMonster &&
                             !cand.IsSummon &&
                             !cand.IsNpc &&
                             (deadVictim.IsTrainingDummy || !cand.IsTrainingDummy) &&
                             _grid.GetEntity(cand.EntityId) is { } cb &&
                             cb.Position.IsSameFloor(pBody.Position) &&
                             !_grid.IsProtectionZone(cb.Position) &&
                             CanObserverPerceiveActor(player, cand) &&
                             CanActorOffensivelyTarget(player, cand))
                .Select(id => _actors[id])
                .OrderBy(a => _grid.GetEntity(a.EntityId)?.Position.ChebyshevDistance2D(pBody.Position) ?? 99)
                .ThenBy(a => a.EntityId)
                .FirstOrDefault();

            if (nextEnemy is not null)
            {
                player.LockedTargetEntityId = nextEnemy.EntityId;
                outbox.Add(new OutboundEnvelope(player.EntityId, new TargetLockSyncPacket(nextEnemy.EntityId)));
            }
            else
            {
                player.LockedTargetEntityId = 0UL;
                outbox.Add(new OutboundEnvelope(player.EntityId, new TargetLockSyncPacket(0UL)));
            }
        }
    }

    private void TriggerJudgmentChainExecution(LiveActorState victim, string reason, List<OutboundEnvelope> outbox)
    {
        var js = victim.ActiveJudgmentSentence;
        if (js is null)
            return;
        victim.ActiveJudgmentSentence = null;

        if (victim.Hp <= 0 || !_actors.TryGetValue(js.CasterEntityId, out var caster))
            return;

        var execDmg = ComputeChoreoDamage(caster, js.PotencyMultiplier * js.PotencyAmplifier * 2.15);
        ApplyDamage(caster, victim, execDmg, DamageElement.Astral, outbox, allowParry: false, bypassShieldsOverride: true);
        if (victim.Hp > 0)
            ApplyAnimeStun(victim, 1100);

        if (_grid.GetEntity(victim.EntityId) is { } vBody)
        {
            BroadcastToAoiPlayers(
                vBody.Position,
                new SkillCinematicVfxPacket(
                    "escarlate_corrente_julgamento",
                    "vfx_kurapika_judgment_chain",
                    null,
                    VfxAnchorMode.AttachedToActor,
                    VfxBlendMode.Additive,
                    vBody.Position,
                    vBody.Position,
                    victim.EntityId,
                    3.8f,
                    14),
                outbox);
            BroadcastToAoiPlayers(
                vBody.Position,
                new CinematicImpactEventPacket(vBody.Position, 95, ScreenFlashMode.CrimsonDomainTint, 180, 12, 340),
                outbox);
        }

        if (IsHumanPlayer(caster))
            outbox.Add(new OutboundEnvelope(caster.EntityId, new SystemLogMessagePacket(0, $"Corrente de Julgamento EXECUTADA em {victim.Name} ({reason})!")));
        if (IsHumanPlayer(victim))
            outbox.Add(new OutboundEnvelope(victim.EntityId, new SystemLogMessagePacket(1, $"Voce violou a Sentenca ({reason})! A lamina esmagou seu coracao!")));
    }

    /// <summary>
    /// Roda Dourada de Adaptação (Mahoraga Summon + Toggle do Megumi):
    /// Adapta especificamente por elemento/skill recebida:
    /// 0->0%, 1->30%, 2->60%, 3->85%, 4+->100% IMUNE + cura 12% do HP Máximo a cada giro da roda!
    /// Retorna multiplicador de dano restante (0.0 = totalmente imune).
    /// </summary>
    private double ApplyMahoragaWheelAdaptation(
        LiveActorState attacker,
        LiveActorState defender,
        DamageElement element,
        List<OutboundEnvelope> outbox)
    {
        if ((!defender.IsAdaptiveGuardianSummon && !defender.HasActiveAdaptationWheel) || attacker.EntityId == defender.EntityId)
            return 1.0;

        var sig = !string.IsNullOrWhiteSpace(attacker.LastCastSkillId)
            ? $"skill:{attacker.LastCastSkillId}"
            : $"elem:{element}";

        var currentLevel = defender.WheelAdaptationBySignature.GetValueOrDefault(sig, 0);
        var mult = currentLevel switch
        {
            0 => 1.0,
            1 => 0.70,
            2 => 0.40,
            3 => 0.15,
            _ => 0.0
        };

        // Gira a Roda Dourada avançando a adaptação específica deste elemento/skill + cura 12% HP!
        if (currentLevel < 4)
        {
            var nextLevel = currentLevel + 1;
            defender.WheelAdaptationBySignature[sig] = nextLevel;
            defender.GuardianAdaptationStacks = Math.Max(defender.GuardianAdaptationStacks, nextLevel);

            if (defender.Hp > 0 && defender.Hp < defender.MaxHp)
            {
                var heal = Math.Max(15, (int)Math.Round(defender.MaxHp * 0.12));
                var actual = Math.Min(heal, defender.MaxHp - defender.Hp);
                defender.Hp += actual;
                if (_grid.GetEntity(defender.EntityId) is { } hBody)
                {
                    BroadcastToAoiPlayers(
                        hBody.Position,
                        new CombatHitEventPacket(defender.EntityId, defender.EntityId, hBody.Position, actual, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, defender.Hp, defender.MaxHp),
                        outbox);
                }
            }

            if (_grid.GetEntity(defender.EntityId) is { } dBody)
            {
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new SkillCinematicVfxPacket(
                        "sombras_roda_adaptacao",
                        "vfx_megumi_mahoraga_wheel",
                        null,
                        VfxAnchorMode.AttachedToActor,
                        VfxBlendMode.Additive,
                        dBody.Position,
                        dBody.Position,
                        defender.EntityId,
                        3.2f,
                        12),
                    outbox);
            }

            if (IsHumanPlayer(defender))
            {
                var pct = nextLevel switch { 1 => "30%", 2 => "60%", 3 => "85%", _ => "100% IMUNE" };
                outbox.Add(new OutboundEnvelope(defender.EntityId, new SystemLogMessagePacket(0, $"Roda Dourada girou! Adaptacao contra [{sig}]: {pct} (+12% HP).")));
            }
        }
        else if (mult <= 0.0 && _grid.GetEntity(defender.EntityId) is { } immBody)
        {
            BroadcastToAoiPlayers(
                immBody.Position,
                new CombatHitEventPacket(attacker.EntityId, defender.EntityId, immBody.Position, 0, IsHeal: false, IsCritical: false, (byte)element, defender.Hp, defender.MaxHp),
                outbox);
        }

        return mult;
    }

    private void SpawnRikaGuardianForToggle(LiveActorState owner, SpatialEntityBody ownerBody, string skillId, AnimeSustainedToggleSpec spec, List<OutboundEnvelope> outbox)
    {
        DespawnRikaGuardianForOwner(owner.EntityId, outbox);
        var rika = CreateRikaGuardianActor(
            owner,
            skillId,
            ulong.MaxValue,
            spec.GuardianOutfitId > 0 ? spec.GuardianOutfitId : (ushort)9012,
            !string.IsNullOrWhiteSpace(spec.GuardianName) ? spec.GuardianName : "Guardia Espectral",
            aggressor: null);
        var desired = new TileCoord(ownerBody.Position.X + 1, ownerBody.Position.Y, ownerBody.Position.Z);
        TrySpawnActor(rika, desired, baseStepTicks: 2, outbox);
    }

    private void DespawnRikaGuardianForOwner(ulong ownerEntityId, List<OutboundEnvelope> outbox)
    {
        var rikas = _actors.Values
            .Where(a => a.IsSummon && a.OwnerEntityId == ownerEntityId && a.IsRikaToggleGuardian)
            .Select(a => a.EntityId)
            .ToList();
        foreach (var rid in rikas)
            DespawnActor(rid, outbox);
    }

    private void ExecuteYutaMimicCopyOrCast(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        ChoreographyStepSpec step,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        IReadOnlyList<TileCoord> affectedTiles,
        IReadOnlyList<LiveActorState> hitTargets,
        double potencyAmplifier,
        float rotRad,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Se Yuta já tem uma skill copiada carregada, conjura EXATAMENTE a skill copiada e consome a carga!
        if (!string.IsNullOrWhiteSpace(actor.ActiveMimicCopiedSkillId) &&
            CurrentTick < actor.ActiveMimicCopiedSkillUntilTick &&
            content.Skills.TryGetValue(actor.ActiveMimicCopiedSkillId, out var copiedSk))
        {
            var copiedId = actor.ActiveMimicCopiedSkillId;
            actor.ActiveMimicCopiedSkillId = null;
            actor.ActiveMimicCopiedSkillUntilTick = 0;

            var targetTile = cast.CrosshairTile
                ?? (primaryTarget is not null ? _grid.GetEntity(primaryTarget.EntityId)?.Position : null)
                ?? (affectedTiles.Count > 0 ? affectedTiles[^1] : casterBody.Position);

            ExecuteCopiedSkillDirectlyForYuta(actor, casterBody, copiedSk, cast.Facing, primaryTarget, targetTile, content, outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Mimica disparada: {content.Glossary.Resolve(copiedSk.NameKey)}!")));
            return;
        }

        // Caso contrário: corte de katana + cura reversa + COPIA a última skill do inimigo (ou skill principal do monstro) permanentemente no Grimório!
        var endTile = affectedTiles.Count > 0 ? affectedTiles[^1] : new TileCoord(casterBody.Position.X + 2, casterBody.Position.Y, casterBody.Position.Z);
        EmitCinematicVfx(skill.Id, step, casterBody.Position, endTile, 0, SimClock.MsToTicks(Math.Max(300, step.DurationMs)), rotRad, outbox);

        var victim = primaryTarget ?? hitTargets.FirstOrDefault(v => v.EntityId != actor.EntityId && v.Hp > 0);
        var dmg = ComputeChoreoDamage(actor, step.PotencyMultiplier * potencyAmplifier);
        foreach (var v in hitTargets.Where(t => t.EntityId != actor.EntityId && t.Hp > 0))
            ApplyDamage(actor, v, dmg, step.Element, outbox);

        if (victim is not null)
        {
            string? foundSkillId = null;
            if (!string.IsNullOrWhiteSpace(victim.LastCastSkillId) &&
                victim.LastCastSkillId != skill.Id &&
                content.Skills.TryGetValue(victim.LastCastSkillId, out var lastSk) &&
                !lastSk.IsSustainedToggle &&
                lastSk.Targeting != SpatialTargetingMode.SpatialDomain)
            {
                foundSkillId = lastSk.Id;
            }
            else if (!string.IsNullOrWhiteSpace(victim.MonsterTemplateId) &&
                     content.Monsters.TryGetValue(victim.MonsterTemplateId, out var mTmpl))
            {
                foundSkillId = mTmpl.SkillIds.FirstOrDefault(id => content.Skills.ContainsKey(id));
            }
            foundSkillId ??= content.Skills.ContainsKey("espelho_decreto_vocal") ? "espelho_decreto_vocal" : null;

            if (!string.IsNullOrWhiteSpace(foundSkillId) && content.Skills.TryGetValue(foundSkillId, out var cSk))
            {
                actor.AddCopiedSkill(foundSkillId);
                actor.ActiveMimicCopiedSkillId = foundSkillId;
                actor.ActiveMimicCopiedSkillUntilTick = CurrentTick + SimClock.MsToTicks(30_000);
                if (IsHumanPlayer(actor))
                {
                    var cName = content.Glossary.Resolve(cSk.NameKey);
                    outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"COPIADA: {cName}! (Salva permanentemente no Grimorio: {actor.CopiedSkillVault.Count} skill(s). Disponivel na barra de Skills Copiadas Ctrl+1..0!)")));
                }
            }
        }
    }

    private void ExecuteCopiedSkillDirectlyForYuta(
        LiveActorState owner,
        SpatialEntityBody ownerBody,
        SpatialSkillDefinition copiedSkill,
        GridDirection facing,
        LiveActorState? target,
        TileCoord targetTile,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var prevEnforce = EnforceTreeSkillUnlock;
        var prevResource = owner.PrimaryResource;
        var prevGcd = owner.GlobalCooldownUntilTick;
        owner.SkillCooldownUntilTick.TryGetValue(copiedSkill.Id, out var prevSkCd);
        owner.ExhaustUntilTick.TryGetValue(copiedSkill.ExhaustGroupId, out var prevExCd);

        try
        {
            EnforceTreeSkillUnlock = false;
            owner.GlobalCooldownUntilTick = 0;
            owner.SkillCooldownUntilTick.Remove(copiedSkill.Id);
            owner.ExhaustUntilTick.Remove(copiedSkill.ExhaustGroupId);
            owner.PrimaryResource = Math.Max(owner.PrimaryResource, copiedSkill.ResourceCost + 5);

            // Executa a skill copiada instantaneamente (bypass de castTime no domínio/katana!)
            var execIntent = new UseSkillIntentPacket(copiedSkill.Id, facing, target?.EntityId ?? 0, targetTile);
            var savedScope = copiedSkill.Scope;
            if (savedScope == SkillScope.Monster)
            {
                // Skills copiadas de monstros executam suas operações diretamente sobre o alvo sem bloqueio de SkillScope.Monster!
                var dmg = ComputeChoreoDamage(owner, Math.Max(1.4, copiedSkill.Effects.FirstOrDefault()?.PotencyMultiplier ?? 1.5));
                if (target is not null && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tb)
                {
                    var elem = copiedSkill.Effects.FirstOrDefault()?.Element ?? DamageElement.Astral;
                    ApplyDamage(owner, target, dmg, elem, outbox, allowParry: false, isDomainSureHit: true);
                    BroadcastToAoiPlayers(
                        ownerBody.Position,
                        new ProjectileSpawnPacket(ownerBody.Position, tb.Position, 3, copiedSkill.Visual),
                        outbox);
                    BroadcastToAoiPlayers(
                        tb.Position,
                        new TileEffectVfxPacket(copiedSkill.Id, copiedSkill.Visual, 10, [tb.Position]),
                        outbox);
                }
            }
            else
            {
                HandleUseSkillIntent(owner, execIntent, content, outbox, bypassCastChannel: true);
            }
        }
        finally
        {
            EnforceTreeSkillUnlock = prevEnforce;
            owner.PrimaryResource = Math.Min(owner.MaxPrimaryResource, prevResource);
            owner.GlobalCooldownUntilTick = Math.Max(prevGcd, CurrentTick + 4);
            if (prevSkCd > 0) owner.SkillCooldownUntilTick[copiedSkill.Id] = prevSkCd;
            else owner.SkillCooldownUntilTick.Remove(copiedSkill.Id);
            if (prevExCd > 0) owner.ExhaustUntilTick[copiedSkill.ExhaustGroupId] = prevExCd;
            else owner.ExhaustUntilTick.Remove(copiedSkill.ExhaustGroupId);
        }
    }

    private void StepTrueMutualLoveDomainTick(
        ActiveAnimeDomainState dom,
        LiveActorState owner,
        IReadOnlyList<LiveActorState> victims,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var liveVictims = victims.Where(t => t.EntityId != owner.EntityId && t.Hp > 0).ToList();
        if (liveVictims.Count == 0 || _grid.GetEntity(owner.EntityId) is not { } ownerBody)
            return;

        var validVault = owner.CopiedSkillVault
            .Where(id => content.Skills.TryGetValue(id, out var sk) &&
                         !sk.IsSustainedToggle &&
                         sk.Targeting != SpatialTargetingMode.SpatialDomain &&
                         id != "espelho_dominio_amor_verdadeiro" &&
                         id != "espelho_lamina_copiada")
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        var target = liveVictims[_rng.NextInt(0, liveVictims.Count)];
        var tBody = _grid.GetEntity(target.EntityId);
        if (tBody is null)
            return;

        var facing = GridDirectionExtensions.FromVector(tBody.Position.X - ownerBody.Position.X, tBody.Position.Y - ownerBody.Position.Y, ownerBody.Facing);

        if (validVault.Count > 0)
        {
            // Com Sorte, as katanas do Domínio do Yuta favorecem skills copiadas de maior Grau (SpecialGrade/SemiSpecial)!
            var ownerLuck = GetEffectiveLuckBonus(owner);
            string pickedId;
            if (ownerLuck <= 0.001 || validVault.Count == 1)
            {
                pickedId = validVault[_rng.NextInt(0, validVault.Count)];
            }
            else
            {
                var weights = new int[validVault.Count];
                var totalWeight = 0;
                for (var i = 0; i < validVault.Count; i++)
                {
                    var sk = content.Skills[validVault[i]];
                    var mult = sk.Grade switch
                    {
                        PowerGrade.SpecialGrade => 1.0 + (ownerLuck * 2.50),
                        PowerGrade.SemiSpecial => 1.0 + (ownerLuck * 1.60),
                        PowerGrade.Grade1 => 1.0 + (ownerLuck * 1.10),
                        _ => 1.0
                    };
                    weights[i] = Math.Max(1, (int)Math.Round(10.0 * mult));
                    totalWeight += weights[i];
                }
                var roll = _rng.NextInt(0, totalWeight);
                var acc = 0;
                pickedId = validVault[^1];
                for (var i = 0; i < weights.Length; i++)
                {
                    acc += weights[i];
                    if (roll < acc)
                    {
                        pickedId = validVault[i];
                        break;
                    }
                }
            }
            var pickedSkill = content.Skills[pickedId];
            ExecuteCopiedSkillDirectlyForYuta(owner, ownerBody, pickedSkill, facing, target, tBody.Position, content, outbox);
            BroadcastToAoiPlayers(
                tBody.Position,
                new SkillCinematicVfxPacket(dom.SkillId, "vfx_yuta_katana_arc", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, ownerBody.Position, tBody.Position, target.EntityId, 2.8f, 8),
                outbox);
            if (IsHumanPlayer(owner))
                outbox.Add(new OutboundEnvelope(owner.EntityId, new SystemLogMessagePacket(0, $"Katana do Dominio liberou: {content.Glossary.Resolve(pickedSkill.NameKey)}!")));
        }
        else
        {
            // Se ainda nunca copiou nenhuma skill, aplica corte de katana base do domínio
            var dmg = ComputeChoreoDamage(owner, dom.Spec.TickPotencyMultiplier * dom.PotencyAmplifier);
            ApplyDamage(owner, target, dmg, dom.Spec.TickElement, outbox, allowParry: false, isDomainSureHit: true);
            BroadcastToAoiPlayers(
                tBody.Position,
                new SkillCinematicVfxPacket(dom.SkillId, "vfx_yuta_katana_arc", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, ownerBody.Position, tBody.Position, target.EntityId, 2.6f, 8),
                outbox);
        }
    }

    private void SpawnCanonicalTenShadow(
        LiveActorState owner,
        TenShadowKind kind,
        TileCoord origin,
        int durationMs,
        bool isSingleSlot,
        List<OutboundEnvelope> outbox,
        ulong exactExpiresAtTick = 0,
        string? boundDomainSkillId = null)
    {
        var tmpl = CanonicalTenShadows[(int)kind];
        var durTicks = SimClock.MsToTicks(Math.Max(5000, durationMs));

        if (isSingleSlot)
        {
            // Apenas 1 Sombra ativa por vez no slot da Skill 1 (mas multi-entidades como Cães/Coelhos/Sapos nascem todas juntas!)
            var prev = _actors.Values
                .Where(a => a.IsSummon && a.OwnerEntityId == owner.EntityId && a.IsTenShadowSingleSlot)
                .Select(a => a.EntityId)
                .ToList();
            foreach (var pid in prev)
                DespawnActor(pid, outbox);
        }

        for (var i = 0; i < tmpl.EntityCount; i++)
        {
            var summonId = AllocateEntityId();
            var outfit = (i % 2 == 0) ? tmpl.PrimaryOutfitId : tmpl.SecondaryOutfitId;
            var sum = new LiveActorState
            {
                EntityId = summonId,
                CharacterId = $"sh_{kind}_{summonId}",
                Name = tmpl.EntityCount > 1 ? $"{tmpl.DisplayName} #{i + 1}" : tmpl.DisplayName,
                Level = Math.Max(1, owner.Level),
                IsMonster = false,
                IsSummon = true,
                IsTenShadowSummon = true,
                IsTenShadowSingleSlot = isSingleSlot,
                IsAdaptiveGuardianSummon = kind == TenShadowKind.Mahoraga,
                OwnerEntityId = owner.EntityId,
                SummonExpiresAtTick = exactExpiresAtTick > 0 ? exactExpiresAtTick : CurrentTick + durTicks,
                BoundDomainOwnerEntityId = !string.IsNullOrEmpty(boundDomainSkillId) ? owner.EntityId : 0UL,
                BoundDomainSkillId = boundDomainSkillId,
                OutfitId = outfit,
                Hp = Math.Max(60, (int)Math.Round(owner.MaxHp * tmpl.HpScale)),
                MaxHp = Math.Max(60, (int)Math.Round(owner.MaxHp * tmpl.HpScale)),
                PrimaryResource = 200,
                MaxPrimaryResource = 200,
                BaseAttackPower = Math.Max(10, (int)Math.Round(owner.BaseAttackPower * tmpl.AtkScale)),
                BaseDefense = kind == TenShadowKind.Mahoraga ? Math.Max(20, owner.BaseDefense + 12) : Math.Max(6, owner.BaseDefense / 2),
                PreferredAiRangeSqm = tmpl.PreferredRangeSqm,
                AutoAttackIntervalTicks = kind == TenShadowKind.RabbitEscape ? (ushort)28 : (ushort)20,
                NextTenShadowAbilityTick = CurrentTick + 12 + (ulong)(i * 6)
            };
            sum.TenShadowAbilities.Add(kind);

            var ox = (i % 3) - 1;
            var oy = (i / 3) - 1;
            var desired = new TileCoord(origin.X + ox + 1, origin.Y + oy, origin.Z);
            TrySpawnActor(sum, desired, baseStepTicks: kind == TenShadowKind.RabbitEscape ? (ushort)3 : (ushort)4, outbox);
        }
    }

    private void SpawnTenShadowsChimera(
        LiveActorState owner,
        TileCoord origin,
        int durationMs,
        List<OutboundEnvelope> outbox)
    {
        // Sorteia aleatoriamente 1 a 3 das 10 Sombras canônicas para fundir na Quimera! (Sorte favorece mais sombras!)
        var count = 1 + _rng.NextInt(0, 3); // 1, 2 ou 3 sombras
        var ownerLuck = GetEffectiveLuckBonus(owner);
        if (count < 3 && ownerLuck > 0.0 && _rng.NextDouble01() < ownerLuck)
            count = Math.Max(count, 1 + _rng.NextInt(0, 3));
        var pool = Enumerable.Range(0, CanonicalTenShadows.Length).ToList();
        var merged = new List<TenShadowTemplate>(count);
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var idx = _rng.NextInt(0, pool.Count);
            merged.Add(CanonicalTenShadows[pool[idx]]);
            pool.RemoveAt(idx);
        }

        var avgHp = merged.Average(m => m.HpScale) * (1.0 + (count - 1) * 0.22);
        var avgAtk = merged.Average(m => m.AtkScale) * (1.0 + (count - 1) * 0.18);
        var summonId = AllocateEntityId();
        var durTicks = SimClock.MsToTicks(Math.Max(5000, durationMs));
        var chimera = new LiveActorState
        {
            EntityId = summonId,
            CharacterId = $"sh_chimera_{summonId}",
            Name = $"Quimera ({string.Join("+", merged.Select(m => m.DisplayName.Split(' ')[0]))})",
            Level = Math.Max(1, owner.Level),
            IsMonster = false,
            IsSummon = true,
            IsTenShadowSummon = true,
            IsTenShadowSingleSlot = false,
            IsAdaptiveGuardianSummon = merged.Any(m => m.Kind == TenShadowKind.Mahoraga),
            OwnerEntityId = owner.EntityId,
            SummonExpiresAtTick = CurrentTick + durTicks,
            OutfitId = 9013,
            Hp = Math.Max(120, (int)Math.Round(owner.MaxHp * avgHp)),
            MaxHp = Math.Max(120, (int)Math.Round(owner.MaxHp * avgHp)),
            PrimaryResource = 250,
            MaxPrimaryResource = 250,
            BaseAttackPower = Math.Max(16, (int)Math.Round(owner.BaseAttackPower * avgAtk)),
            BaseDefense = Math.Max(10, owner.BaseDefense),
            PreferredAiRangeSqm = Math.Max(1, merged.Min(m => m.PreferredRangeSqm)),
            AutoAttackIntervalTicks = 18,
            NextTenShadowAbilityTick = CurrentTick + 14
        };
        foreach (var m in merged)
            chimera.TenShadowAbilities.Add(m.Kind);

        TrySpawnActor(chimera, new TileCoord(origin.X + 1, origin.Y, origin.Z), baseStepTicks: 4, outbox);
        if (IsHumanPlayer(owner))
        {
            var names = string.Join(" + ", merged.Select(m => m.DisplayName));
            outbox.Add(new OutboundEnvelope(owner.EntityId, new SystemLogMessagePacket(0, $"Quimera das Sombras invocada (30s): fusao de {names}!")));
        }
    }

    private void SummonAllTenShadowsForDomain(
        LiveActorState owner,
        TileCoord center,
        int durationMs,
        ulong domainExpiresAtTick,
        string domainSkillId,
        List<OutboundEnvelope> outbox)
    {
        for (var i = 0; i < CanonicalTenShadows.Length; i++)
        {
            var ang = i * (Math.PI * 2.0 / CanonicalTenShadows.Length);
            var ox = (int)Math.Round(Math.Cos(ang) * 2.6);
            var oy = (int)Math.Round(Math.Sin(ang) * 2.6);
            var pos = new TileCoord(center.X + ox, center.Y + oy, center.Z);
            SpawnCanonicalTenShadow(owner, (TenShadowKind)i, pos, durationMs, isSingleSlot: false, outbox, exactExpiresAtTick: domainExpiresAtTick, boundDomainSkillId: domainSkillId);
        }
        if (IsHumanPlayer(owner))
            outbox.Add(new OutboundEnvelope(owner.EntityId, new SystemLogMessagePacket(0, "Jardim das Sombras Quimericas: TODAS as 10 Sombras invocadas simultaneamente!")));
    }

    private void ExecuteTenShadowAbility(
        LiveActorState executor,
        LiveActorState owner,
        SpatialEntityBody execBody,
        TenShadowKind kind,
        LiveActorState? target,
        TileCoord fallbackTile,
        double potencyAmplifier,
        List<OutboundEnvelope> outbox)
    {
        var tPos = target is not null ? (_grid.GetEntity(target.EntityId)?.Position ?? fallbackTile) : fallbackTile;
        var rot = MathF.Atan2(tPos.Y - execBody.Position.Y, tPos.X - execBody.Position.X);

        switch (kind)
        {
            case TenShadowKind.DivineDogs:
            {
                // Investida das Presas: dash + corte feroz
                if (target is not null && target.Hp > 0)
                {
                    TryDashAdjacentToTarget(executor, execBody, tPos, outbox);
                    var dmg = ComputeChoreoDamage(owner, 1.95 * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Physical, outbox);
                    BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_megumi_divine_dog", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, tPos, tPos, target.EntityId, 2.8f, 10, rot), outbox);
                }
                break;
            }
            case TenShadowKind.Nue:
            {
                // Relâmpago Alado + paralisia 1.0s (escala com Área de Efeito e Tempo de Buff/Debuff do Megumi!)
                var nueRadius = ScaleAreaRadius(owner, 2, maxRadius: 5);
                var tiles = ActiveSpatialDomain.GetCircularAreaTiles(tPos, nueRadius);
                var victims = new List<LiveActorState>();
                CollectTargetsInTiles(executor, tiles, isOffensive: true, victims);
                var dmg = ComputeChoreoDamage(owner, 1.75 * potencyAmplifier);
                foreach (var v in victims.Where(x => x.EntityId != owner.EntityId && x.Hp > 0))
                {
                    ApplyDamage(executor, v, dmg, DamageElement.Voltaic, outbox);
                    if (v.Hp > 0) ApplyAnimeStun(v, 1000, owner);
                }
                BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_megumi_nue_lightning", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tPos, tPos, 0, ScaleAreaVfxTiles(owner, 3.5f), 12), outbox);
                break;
            }
            case TenShadowKind.GreatSerpent:
            {
                // Constrição da Grande Serpente: emerge sob alvo causando dano + bind 1.4s
                if (target is not null && target.Hp > 0)
                {
                    var dmg = ComputeChoreoDamage(owner, 1.85 * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Umbral, outbox);
                    if (target.Hp > 0) ApplyAnimeStun(target, 1400, owner);
                    BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_great_serpent_bite", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, tPos, tPos, target.EntityId, 3.1f, 12), outbox);
                }
                break;
            }
            case TenShadowKind.Toad:
            {
                // Língua Chicote do Sapo: puxa o inimigo até perto do conjurador + stun breve
                if (target is not null && target.Hp > 0 && _grid.GetEntity(target.EntityId) is { } tb && tb.Position.IsSameFloor(execBody.Position))
                {
                    var dx = Math.Sign(execBody.Position.X - tb.Position.X);
                    var dy = Math.Sign(execBody.Position.Y - tb.Position.Y);
                    var pullDist = Math.Max(1, Math.Min(5, execBody.Position.ChebyshevDistance2D(tb.Position) - 1));
                    DisplaceEntityWithWallSlamCheck(target, (dx, dy), pullDist, outbox);
                    var dmg = ComputeChoreoDamage(owner, 1.35 * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Physical, outbox);
                    if (target.Hp > 0) ApplyAnimeStun(target, 650, owner);
                    BroadcastToAoiPlayers(execBody.Position, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_toad_tongue_whip", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, execBody.Position, tb.Position, 0, 2.4f, 9, rot), outbox);
                }
                break;
            }
            case TenShadowKind.MaxElephant:
            {
                // Jato de Água Pressurizado (comprimento e largura escalam com Área de Efeito do Megumi!)
                var dx = Math.Sign(tPos.X - execBody.Position.X);
                var dy = Math.Sign(tPos.Y - execBody.Position.Y);
                if (dx == 0 && dy == 0) (dx, dy) = execBody.Facing.ToDelta();
                var beamLen = Math.Clamp(6 + (int)Math.Round(GetEffectiveAreaSizeBonus(owner) * 4.0), 6, 10);
                var splashWidth = GetEffectiveAreaSizeBonus(owner) >= 0.45 ? 1 : 0;
                var beam = new List<TileCoord>();
                for (var s = 1; s <= beamLen; s++)
                {
                    var c = new TileCoord(execBody.Position.X + dx * s, execBody.Position.Y + dy * s, execBody.Position.Z);
                    if (splashWidth > 0)
                    {
                        foreach (var bt in ActiveSpatialDomain.GetCircularAreaTiles(c, splashWidth))
                            if (!beam.Contains(bt)) beam.Add(bt);
                    }
                    else
                    {
                        beam.Add(c);
                    }
                }
                var victims = new List<LiveActorState>();
                CollectTargetsInTiles(executor, beam, isOffensive: true, victims);
                var dmg = ComputeChoreoDamage(owner, 2.05 * potencyAmplifier);
                foreach (var v in victims.Where(x => x.EntityId != owner.EntityId && x.Hp > 0))
                {
                    ApplyDamage(executor, v, dmg, DamageElement.Cryo, outbox);
                    if (v.Hp > 0) DisplaceEntityWithWallSlamCheck(v, (dx, dy), 4, outbox);
                }
                var beamEnd = new TileCoord(execBody.Position.X + dx * beamLen, execBody.Position.Y + dy * beamLen, execBody.Position.Z);
                BroadcastToAoiPlayers(execBody.Position, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_max_elephant_flood", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, execBody.Position, beamEnd, 0, ScaleAreaVfxTiles(owner, 3.4f), 12, rot), outbox);
                break;
            }
            case TenShadowKind.RabbitEscape:
            {
                // Enxame de Coelhos: desacelera inimigos próximos (escala com Área de Efeito!) e dá velocidade + furtividade breve ao Megumi!
                var rabbitRadius = ScaleAreaRadius(owner, 3, maxRadius: 6);
                var ring = ActiveSpatialDomain.GetCircularAreaTiles(execBody.Position, rabbitRadius);
                var victims = new List<LiveActorState>();
                CollectTargetsInTiles(executor, ring, isOffensive: true, victims);
                foreach (var v in victims.Where(x => x.EntityId != owner.EntityId && x.Hp > 0 && !x.IsTrainingDummy && !x.IsNpc))
                {
                    v.ActiveSpeedEffectMultiplier = Math.Min(v.ActiveSpeedEffectMultiplier, ApplyDebuffPotencyToSlow(owner, 0.55));
                    v.ActiveSpeedEffectUntilTick = Math.Max(v.ActiveSpeedEffectUntilTick, CurrentTick + ComputeDebuffTicks(owner, v, 40));
                }
                owner.ActiveSpeedEffectMultiplier = Math.Max(owner.ActiveSpeedEffectMultiplier, ApplyBuffPotencyToHaste(owner, 1.35));
                owner.ActiveSpeedEffectUntilTick = Math.Max(owner.ActiveSpeedEffectUntilTick, CurrentTick + ComputeBuffTicks(owner, 40));
                owner.TrueStealthUntilTick = Math.Max(owner.TrueStealthUntilTick, CurrentTick + ComputeBuffTicks(owner, 30));
                BroadcastToAoiPlayers(execBody.Position, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_rabbit_swarm_burst", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, execBody.Position, execBody.Position, 0, ScaleAreaVfxTiles(owner, 3.2f), 11), outbox);
                break;
            }
            case TenShadowKind.RoundDeer:
            {
                // Energia Reversa Positiva (RCT): cura Megumi + dissipa escudos inimigos (raio escala com Área de Efeito)!
                if (owner.Hp > 0 && owner.Hp < owner.MaxHp)
                {
                    var heal = Math.Max(30, (int)Math.Round(owner.MaxHp * 0.18 * potencyAmplifier));
                    var actual = Math.Min(heal, owner.MaxHp - owner.Hp);
                    owner.Hp += actual;
                    if (_grid.GetEntity(owner.EntityId) is { } ob)
                        BroadcastToAoiPlayers(ob.Position, new CombatHitEventPacket(executor.EntityId, owner.EntityId, ob.Position, actual, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, owner.Hp, owner.MaxHp), outbox);
                }
                var deerRadius = ScaleAreaRadius(owner, 4, maxRadius: 7);
                var area = ActiveSpatialDomain.GetCircularAreaTiles(execBody.Position, deerRadius);
                var foes = new List<LiveActorState>();
                CollectTargetsInTiles(executor, area, isOffensive: true, foes);
                foreach (var f in foes.Where(x => x.EntityId != owner.EntityId && x.Hp > 0))
                {
                    f.ShieldHp = 0;
                    f.EnergyArmorHp = 0;
                }
                BroadcastToAoiPlayers(execBody.Position, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_round_deer_rct_aura", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, execBody.Position, execBody.Position, owner.EntityId, ScaleAreaVfxTiles(owner, 3.2f), 12), outbox);
                break;
            }
            case TenShadowKind.PiercingOx:
            {
                // Investida Linear Crescente: quanto mais longe percorre em linha reta, maior o multiplicador (até 2.8x)!
                var dist = Math.Clamp(execBody.Position.ChebyshevDistance2D(tPos), 1, 7);
                var linearMult = 1.0 + (dist * 0.26);
                if (target is not null && target.Hp > 0)
                {
                    TryDashAdjacentToTarget(executor, execBody, tPos, outbox);
                    var dmg = ComputeChoreoDamage(owner, 1.55 * linearMult * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Physical, outbox);
                    var dx = Math.Sign(tPos.X - execBody.Position.X);
                    var dy = Math.Sign(tPos.Y - execBody.Position.Y);
                    if (dx == 0 && dy == 0) (dx, dy) = execBody.Facing.ToDelta();
                    if (target.Hp > 0) DisplaceEntityWithWallSlamCheck(target, (dx, dy), 3, outbox);
                    BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_piercing_ox_charge", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, execBody.Position, tPos, target.EntityId, 3.3f, 11, rot), outbox);
                }
                break;
            }
            case TenShadowKind.TigerFuneral:
            {
                // Dilaceração Fúnebre: golpe físico brutal com 45% roubo de vida
                if (target is not null && target.Hp > 0)
                {
                    var dmg = ComputeChoreoDamage(owner, 2.25 * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Umbral, outbox);
                    var heal = Math.Max(15, (int)Math.Round(dmg * 0.45));
                    if (owner.Hp > 0 && owner.Hp < owner.MaxHp)
                        owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
                    BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_tiger_funeral_claws", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, tPos, tPos, target.EntityId, 3.1f, 11), outbox);
                }
                break;
            }
            case TenShadowKind.Mahoraga:
            {
                // Espada da Exterminação: corte de energia positiva perfurando escudos + giro da roda!
                if (target is not null && target.Hp > 0)
                {
                    var dmg = ComputeChoreoDamage(owner, 2.55 * potencyAmplifier);
                    ApplyDamage(executor, target, dmg, DamageElement.Astral, outbox, allowParry: false, bypassShieldsOverride: true);
                    BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket("sombras_habilidade_emprestada", "vfx_shadow_mahoraga_extermination_slash", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, tPos, tPos, target.EntityId, 3.5f, 12, rot), outbox);
                }
                break;
            }
        }
    }
}
