using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed class ActiveCSectionFetus
{
    public required ulong OwnerEntityId { get; init; }
    public ulong HostEntityId { get; set; }
    public TileCoord Position { get; set; }
    public required int PerTickDamage { get; init; }
    public required string ColorHex { get; init; }
    public required bool HasBrimstone { get; init; }
    public required bool HasExplosion { get; init; }
    public required int ExplosionRadius { get; init; }
    public required bool HasChainLightning { get; init; }
    public required double HolyLightChance { get; init; }
    public required bool HasPoison { get; init; }
    public required bool HasBurn { get; init; }
    public required bool HasFreeze { get; init; }
    public required bool HasBlueFlies { get; init; }
    public required bool HasTmTrainerGlitch { get; init; }
    public required ulong NextPulseTick { get; set; }
    public required ulong ExpiresAtTick { get; init; }
}

public readonly record struct PoraoTearSynergyProfile(
    bool HasTearsPassive,
    int DamageFlat,
    double DamageMultiplier,
    double FireRateMultiplier,
    int ExtraProjectiles,
    int RangeBonusSqm,
    double TearSizeMultiplier,
    PoraoTearModeOverride TearMode,
    bool Homing,
    bool Piercing,
    bool Bouncing,
    int SplitCount,
    int ExplosiveRadiusSqm,
    bool ChainLightning,
    bool GodheadAura,
    bool OrbitalTears,
    double HolyLightChance,
    bool FreezeOnHit,
    bool PoisonOnHit,
    bool BurnOnHit,
    bool FearOnHit,
    double LifestealBonus,
    int MaxHpBonus,
    double SpeedBonus,
    double LuckBonus,
    double CritChanceBonus,
    double DamageReductionRatio,
    bool HasHolyMantle,
    bool HasBlueFlies,
    bool HasSpiders,
    bool BlocksProjectiles,
    bool HasTmTrainer,
    bool HasCSection,
    bool HasRockBottom,
    bool HasSacredOrb,
    bool HasGlitchedCrown,
    int GlitchRelicCount,
    string TearColorHex,
    string ActiveTransformationsText);

public sealed partial class LiveActorState
{
    public const int MaxPoraoRelics = 20;

    public List<PoraoRelicSlotEntry> PoraoRelics { get; } = [];
    public int PoraoFifoCursor { get; set; }
    public sbyte SelectedPoraoSlotIndex { get; set; } = -1;
    public ulong NextPoraoRelicGenTick { get; set; }
    public ulong HolyMantleReadyAtTick { get; set; }
    public bool HolyMantleShieldUp { get; set; }
    public ulong NextPsyFlyBlockTick { get; set; }
    public double PeakPoraoDamageMult { get; set; } = 1.0;
    public double PeakPoraoFireRateMult { get; set; } = 1.0;
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveCSectionFetus> _activeCSectionFetuses = [];

    public static bool HasPoraoTearsPassive(LiveActorState actor) =>
        actor.UnlockedTreeSkillIds.Contains("porao_lagrimas_base") ||
        actor.ActiveEquippedItemSkillIds.Contains("porao_lagrimas_base");

    public static bool HasPoraoMantlePassive(LiveActorState actor) =>
        actor.UnlockedTreeSkillIds.Contains("porao_manto_transformacoes") ||
        actor.ActiveEquippedItemSkillIds.Contains("porao_manto_transformacoes");

    public static bool HasPoraoFamiliarsPassive(LiveActorState actor) =>
        actor.UnlockedTreeSkillIds.Contains("porao_familiares") ||
        actor.ActiveEquippedItemSkillIds.Contains("porao_familiares");

    /// <summary>
    /// Lista ordenada de familiares visuais ativos do Porão (Passiva Familiares + qualquer item familiar nas 20 relíquias).
    /// Estes familiares acompanham o jogador visualmente no mapa e atacam SOMENTE quando o jogador ataca!
    /// </summary>
    public static List<PoraoFamiliarVisualWireEntry> ComputeActivePoraoFamiliars(LiveActorState actor, ImmutableWorldContent content)
    {
        var list = new List<PoraoFamiliarVisualWireEntry>(8);
        var hasFamPassive = HasPoraoFamiliarsPassive(actor);
        if (hasFamPassive)
        {
            list.Add(new PoraoFamiliarVisualWireEntry("relic_022", (byte)PoraoFamiliarKind.Incubus));
            list.Add(new PoraoFamiliarVisualWireEntry("relic_020", (byte)PoraoFamiliarKind.PsyFly));
        }

        foreach (var slot in actor.PoraoRelics)
        {
            if (list.Count >= 24)
                break;
            if (!content.PoraoRelics.TryGetValue(slot.RelicId, out var r) || r.FamiliarKind == PoraoFamiliarKind.None)
                continue;

            // Twisted Pair sempre gera visualmente o par de 2 mini-demônios nos flancos!
            if (r.FamiliarKind == PoraoFamiliarKind.TwistedPair)
            {
                list.Add(new PoraoFamiliarVisualWireEntry(r.Id, (byte)PoraoFamiliarKind.TwistedPair));
                if (list.Count < 24)
                    list.Add(new PoraoFamiliarVisualWireEntry(r.Id, (byte)PoraoFamiliarKind.TwistedPair));
            }
            else
            {
                list.Add(new PoraoFamiliarVisualWireEntry(r.Id, (byte)r.FamiliarKind));
            }
        }

        return list;
    }

    public PoraoTearSynergyProfile ComputePoraoSynergyProfile(LiveActorState actor, ImmutableWorldContent content)
    {
        var hasTears = HasPoraoTearsPassive(actor);
        var hasMantlePassive = HasPoraoMantlePassive(actor);
        var hasFamiliars = HasPoraoFamiliarsPassive(actor);
        if (!hasTears && actor.PoraoRelics.Count == 0)
        {
            return new PoraoTearSynergyProfile(
                false, 0, 1.0, 1.0, 0, 0, 1.0, PoraoTearModeOverride.None,
                false, false, false, 0, 0, false, false, false, 0.0,
                false, false, false, false, 0.0, 0, 0.0, 0.0, 0.0, 0.0,
                hasMantlePassive, false, false, hasFamiliars, false, false, false, false, false, 0,
                "#60C8FF", string.Empty);
        }

        int dmgFlat = 0, extraShots = 0, rangeBonus = 0, splitCount = 0, expRadius = 0, maxHpBonus = 0, glitchCount = 0;
        double dmgMult = 1.0, fireRateMult = 1.0, sizeMult = 1.0, holyLight = 0.0, lifesteal = 0.0, speed = 0.0, luck = 0.0, crit = 0.0, dmgRed = 0.0;
        bool homing = false, piercing = false, bouncing = false, chain = false, godhead = false, orbital = false;
        bool freeze = false, poison = false, burn = false, fear = false;
        bool holyMantle = hasMantlePassive, blueFlies = false, spiders = false, blocksProj = hasFamiliars;
        bool tmTrainer = false, cSection = false, rockBottom = false, sacredOrb = false, glitchedCrown = false;
        var mode = PoraoTearModeOverride.None;
        var colorHex = "#60C8FF";

        int guppyTags = 0, seraphimTags = 0, leviathanTags = 0, spunTags = 0, conjoinedTags = 0;

        foreach (var slot in actor.PoraoRelics)
        {
            if (!content.PoraoRelics.TryGetValue(slot.RelicId, out var r))
                continue;

            dmgFlat += r.DamageFlat;
            dmgMult *= r.DamageMultiplier > 0 ? r.DamageMultiplier : 1.0;
            fireRateMult *= r.FireRateMultiplier > 0 ? r.FireRateMultiplier : 1.0;
            extraShots += r.ExtraProjectiles;
            rangeBonus += r.RangeBonusSqm;
            sizeMult = Math.Max(sizeMult, r.TearSizeMultiplier);
            if (r.TearModeOverride != PoraoTearModeOverride.None)
            {
                // Prioridade fiel: C Section > Brimstone > Tech X > Revelation > Mom's Knife > Ipecac > outros
                if (mode == PoraoTearModeOverride.None ||
                    r.TearModeOverride == PoraoTearModeOverride.CSection ||
                    (r.TearModeOverride == PoraoTearModeOverride.Brimstone && mode != PoraoTearModeOverride.CSection) ||
                    (r.TearModeOverride == PoraoTearModeOverride.TechX && mode is not (PoraoTearModeOverride.CSection or PoraoTearModeOverride.Brimstone)))
                {
                    mode = r.TearModeOverride;
                }
            }
            if (!string.IsNullOrWhiteSpace(r.TearColorHex) && r.Quality >= 3)
                colorHex = r.TearColorHex;

            homing |= r.Homing;
            piercing |= r.Piercing;
            bouncing |= r.Bouncing;
            splitCount = Math.Max(splitCount, r.SplitCount);
            expRadius = Math.Max(expRadius, r.ExplosiveRadiusSqm);
            chain |= r.ChainLightning;
            godhead |= r.GodheadAura;
            orbital |= r.OrbitalTears;
            holyLight = Math.Min(0.65, holyLight + r.HolyLightChance);
            freeze |= r.FreezeOnHit;
            poison |= r.PoisonOnHit;
            burn |= r.BurnOnHit;
            fear |= r.FearOnHit;
            lifesteal += r.LifestealBonus;
            maxHpBonus += r.MaxHpBonus;
            speed += r.SpeedBonus;
            luck += r.LuckBonus;
            crit += r.CritChanceBonus;
            dmgRed += r.DamageReductionRatio;
            holyMantle |= r.GrantsHolyMantle;
            blueFlies |= r.GrantsBlueFliesOnHit;
            spiders |= r.GrantsSpidersOnHit;
            blocksProj |= r.BlocksEnemyProjectiles;
            tmTrainer |= r.IsTmTrainer;
            cSection |= r.IsCSection;
            rockBottom |= r.IsRockBottom;
            sacredOrb |= r.IsSacredOrb;
            glitchedCrown |= r.IsGlitchedCrown;

            if (slot.GlitchSeed != 0)
            {
                glitchCount++;
                // Itens corrompidos pelo TMTRAINER adicionam mutações caóticas extras!
                dmgFlat += 4 + (Math.Abs(slot.GlitchSeed) % 7);
                if ((slot.GlitchSeed & 1) != 0) chain = true;
                if ((slot.GlitchSeed & 2) != 0) poison = true;
                if ((slot.GlitchSeed & 4) != 0) burn = true;
                if ((slot.GlitchSeed & 8) != 0) blueFlies = true;
                if ((slot.GlitchSeed & 16) != 0) holyLight = Math.Min(0.65, holyLight + 0.12);
            }

            if (r.Tags is not null)
            {
                foreach (var tg in r.Tags)
                {
                    if (string.Equals(tg, "guppy", StringComparison.OrdinalIgnoreCase)) guppyTags++;
                    else if (string.Equals(tg, "seraphim", StringComparison.OrdinalIgnoreCase) || string.Equals(tg, "angel", StringComparison.OrdinalIgnoreCase)) seraphimTags++;
                    else if (string.Equals(tg, "leviathan", StringComparison.OrdinalIgnoreCase) || string.Equals(tg, "devil", StringComparison.OrdinalIgnoreCase)) leviathanTags++;
                    else if (string.Equals(tg, "spun", StringComparison.OrdinalIgnoreCase)) spunTags++;
                    else if (string.Equals(tg, "conjoined", StringComparison.OrdinalIgnoreCase)) conjoinedTags++;
                }
            }
        }

        // Transformações icônicas do Porão (ativadas automaticamente ao acumular 3+ itens da mesma tag quando a passiva está desbloqueada!)
        var transList = new List<string>();
        if (hasMantlePassive || actor.PoraoRelics.Count >= 3)
        {
            if (guppyTags >= 3)
            {
                transList.Add("FELINO");
                blueFlies = true;
                dmgMult *= 1.12;
            }
            if (seraphimTags >= 3)
            {
                transList.Add("SERAFIM");
                speed += 0.15;
                piercing = true;
                maxHpBonus += 120;
            }
            if (leviathanTags >= 3)
            {
                transList.Add("LEVIATA");
                dmgMult *= 1.18;
                lifesteal += 0.06;
            }
            if (spunTags >= 3)
            {
                transList.Add("QUIMICO");
                dmgFlat += 14;
                fireRateMult *= 1.15;
            }
            if (conjoinedTags >= 3)
            {
                transList.Add("SIAMES");
                extraShots += 2;
            }
        }

        // Passiva dos Familiares (Incubus adiciona +1 tiro sincronizado de lágrimas + conversão de Poder de Skill)
        if (hasFamiliars)
        {
            extraShots += 1;
            dmgFlat += (int)Math.Round(actor.AllocatedAttributes.Focus * 0.45);
        }

        // Melhorias da Árvore da Individualidade do Porão
        if (actor.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_upg_1"))
        {
            rangeBonus += 1;
            dmgMult *= 1.08;
        }
        if (actor.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_sub_1"))
        {
            fireRateMult *= 1.12;
            crit += 0.08;
        }

        // Curva suave de segurança para não estourar números infinitos mantendo build absurdamente divertida
        dmgMult = Math.Clamp(dmgMult, 0.40, 4.20);
        fireRateMult = Math.Clamp(fireRateMult, 0.45, 3.20);
        if (rockBottom)
        {
            actor.PeakPoraoDamageMult = Math.Max(actor.PeakPoraoDamageMult, dmgMult);
            actor.PeakPoraoFireRateMult = Math.Max(actor.PeakPoraoFireRateMult, fireRateMult);
            dmgMult = actor.PeakPoraoDamageMult;
            fireRateMult = actor.PeakPoraoFireRateMult;
        }
        else
        {
            actor.PeakPoraoDamageMult = dmgMult;
            actor.PeakPoraoFireRateMult = fireRateMult;
        }

        return new PoraoTearSynergyProfile(
            hasTears,
            dmgFlat,
            dmgMult,
            fireRateMult,
            Math.Clamp(extraShots, 0, 6),
            Math.Clamp(rangeBonus, 0, 5),
            Math.Clamp(sizeMult, 0.85, 2.2),
            mode,
            homing,
            piercing,
            bouncing,
            Math.Clamp(splitCount, 0, 5),
            Math.Clamp(expRadius, 0, 3),
            chain,
            godhead,
            orbital,
            holyLight,
            freeze,
            poison,
            burn,
            fear,
            Math.Clamp(lifesteal, 0.0, 0.25),
            Math.Clamp(maxHpBonus, 0, 1500),
            Math.Clamp(speed, 0.0, 0.55),
            Math.Clamp(luck, 0.0, 0.35),
            Math.Clamp(crit, 0.0, 0.40),
            Math.Clamp(dmgRed, 0.0, 0.45),
            holyMantle,
            blueFlies,
            spiders,
            blocksProj,
            tmTrainer,
            cSection,
            rockBottom,
            sacredOrb,
            glitchedCrown,
            glitchCount,
            colorHex,
            string.Join(" | ", transList));
    }

    private ulong ComputePoraoGeneratorIntervalTicks(LiveActorState actor)
    {
        // Padrão 30s (600 ticks); com upgrade Tier-1 "Pedestal Acelerado" -> 24s (480 ticks)
        return actor.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_upg_2")
            ? SimClock.MsToTicks(24_000)
            : SimClock.MsToTicks(30_000);
    }

    private PoraoRelicSlotEntry RollRandomPoraoRelic(LiveActorState actor, ImmutableWorldContent content, bool doubleRollBestQuality = false)
    {
        var catalog = content.PoraoRelicCatalog;
        if (catalog.Count == 0)
            return new PoraoRelicSlotEntry("relic_001", 0);

        var prof = ComputePoraoSynergyProfile(actor, content);
        var luckBonus = GetEffectiveLuckBonus(actor) + prof.LuckBonus;
        var hasQualityUpgrade = actor.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_sub_2");

        var pool = prof.HasSacredOrb
            ? catalog.Where(r => r.Quality >= 2).ToList()
            : catalog.ToList();
        if (pool.Count == 0)
            pool = catalog.ToList();

        PoraoRelicDefinition PickOne()
        {
            var weights = new int[pool.Count];
            var totalW = 0;
            for (var i = 0; i < pool.Count; i++)
            {
                var q = pool[i].Quality;
                var baseW = q switch
                {
                    4 => 14,
                    3 => 28,
                    2 => 34,
                    1 => 20,
                    _ => 12
                };
                if (q >= 3)
                {
                    var mult = 1.0 + (luckBonus * 2.2) + (hasQualityUpgrade ? 0.35 : 0.0);
                    baseW = (int)Math.Round(baseW * mult);
                }
                weights[i] = Math.Max(1, baseW);
                totalW += weights[i];
            }

            var roll = _rng.NextInt(0, totalW);
            var acc = 0;
            for (var i = 0; i < pool.Count; i++)
            {
                acc += weights[i];
                if (roll < acc)
                    return pool[i];
            }
            return pool[^1];
        }

        var rollCount = prof.HasGlitchedCrown ? 3 : (doubleRollBestQuality ? 2 : 1);
        var chosen = PickOne();
        for (var i = 1; i < rollCount; i++)
        {
            var cand = PickOne();
            if (cand.Quality > chosen.Quality)
                chosen = cand;
        }

        // TMTRAINER: corrompe toda nova relíquia gerada com um seed caótico de glitch!
        var glitchSeed = prof.HasTmTrainer ? _rng.NextInt(1, 999_999) : 0;
        return new PoraoRelicSlotEntry(chosen.Id, glitchSeed);
    }

    public PoraoRelicSlotEntry GrantNextPoraoRelicFifo(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var rolled = RollRandomPoraoRelic(actor, content);
        string? replacedName = null;
        if (actor.PoraoRelics.Count < LiveActorState.MaxPoraoRelics)
        {
            actor.PoraoRelics.Add(rolled);
            actor.PoraoFifoCursor = actor.PoraoRelics.Count % LiveActorState.MaxPoraoRelics;
        }
        else
        {
            var idx = Math.Clamp(actor.PoraoFifoCursor, 0, LiveActorState.MaxPoraoRelics - 1);
            if (content.PoraoRelics.TryGetValue(actor.PoraoRelics[idx].RelicId, out var oldDef))
                replacedName = content.Glossary.Resolve(oldDef.NameKey);
            actor.PoraoRelics[idx] = rolled;
            actor.PoraoFifoCursor = (idx + 1) % LiveActorState.MaxPoraoRelics;
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
        if (IsHumanPlayer(actor) && content.PoraoRelics.TryGetValue(rolled.RelicId, out var newDef))
        {
            var newName = content.Glossary.Resolve(newDef.NameKey);
            var glitchTag = rolled.GlitchSeed != 0 ? " [GLITCH!]" : string.Empty;
            var msg = replacedName is not null
                ? $"Sala do Tesouro ({actor.PoraoRelics.Count}/{LiveActorState.MaxPoraoRelics}): recebeu [{newName}{glitchTag}] (substituiu {replacedName} na fila FIFO)!"
                : $"Sala do Tesouro ({actor.PoraoRelics.Count}/{LiveActorState.MaxPoraoRelics}): recebeu [{newName}{glitchTag}]!";
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, msg)));
            EmitCharacterAttributesSync(actor, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
        }
        return rolled;
    }

    public void RerollAllPoraoRelicsOnDeath(LiveActorState victim, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (victim.PoraoRelics.Count == 0 || content.PoraoRelicCatalog.Count == 0)
            return;

        var count = victim.PoraoRelics.Count;
        victim.PoraoRelics.Clear();
        victim.PoraoFifoCursor = 0;
        victim.PeakPoraoDamageMult = 1.0;
        victim.PeakPoraoFireRateMult = 1.0;

        for (var i = 0; i < count; i++)
            victim.PoraoRelics.Add(RollRandomPoraoRelic(victim, content));

        if (IsHumanPlayer(victim))
        {
            outbox.Add(new OutboundEnvelope(
                victim.EntityId,
                new SystemLogMessagePacket(1, $"Morte no Porao: todas as suas {count} reliquia(s) foram roletadas aleatoriamente!")));
        }
    }

    private void ExecutePoraoD6Reroll(LiveActorState actor, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (actor.PoraoRelics.Count == 0)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Dado do Destino (D6): voce ainda nao possui nenhuma reliquia no Porao para roletar.")));
            return;
        }

        var idx = (actor.SelectedPoraoSlotIndex >= 0 && actor.SelectedPoraoSlotIndex < actor.PoraoRelics.Count)
            ? (int)actor.SelectedPoraoSlotIndex
            : actor.PoraoRelics.Count - 1;

        var oldId = actor.PoraoRelics[idx].RelicId;
        var oldName = content.PoraoRelics.TryGetValue(oldId, out var oldDef)
            ? content.Glossary.Resolve(oldDef.NameKey)
            : oldId;

        var doubleRoll = actor.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_sub_5");
        var fresh = RollRandomPoraoRelic(actor, content, doubleRollBestQuality: doubleRoll);
        if (string.Equals(fresh.RelicId, oldId, StringComparison.Ordinal) && content.PoraoRelicCatalog.Count > 1)
            fresh = RollRandomPoraoRelic(actor, content, doubleRollBestQuality: doubleRoll);

        actor.PoraoRelics[idx] = fresh;
        ApplyAggregatedVocationAndTreeStats(actor, content);

        if (_grid.GetEntity(actor.EntityId) is { } aBody)
        {
            BroadcastToAoiPlayers(
                aBody.Position,
                new SkillCinematicVfxPacket("porao_dado_d6", "vfx_porao_d6_reroll", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, aBody.Position, aBody.Position, actor.EntityId, 1.9f, 12),
                outbox);
        }

        if (IsHumanPlayer(actor))
        {
            var newName = content.PoraoRelics.TryGetValue(fresh.RelicId, out var newDef)
                ? content.Glossary.Resolve(newDef.NameKey)
                : fresh.RelicId;
            var glitchTag = fresh.GlitchSeed != 0 ? " [GLITCH!]" : string.Empty;
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Dado do Destino (D6): Slot #{idx + 1} [{oldName}] roletado para [{newName}{glitchTag}]!")));
            EmitCharacterAttributesSync(actor, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
        }
    }

    private void StepPoraoRelicsAndFetuses(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Gerador 30s da Sala do Tesouro (Toggle 0 Mana) & recarga do Manto Sagrado
        foreach (var actor in _actors.Values)
        {
            if (!IsHumanPlayer(actor) || actor.Hp <= 0)
                continue;

            var genActive = actor.ActiveSustainedToggles.ContainsKey("porao_sala_tesouro");
            if (genActive)
            {
                var intervalTicks = ComputePoraoGeneratorIntervalTicks(actor);
                if (actor.NextPoraoRelicGenTick == 0)
                    actor.NextPoraoRelicGenTick = CurrentTick + intervalTicks;
                else if (CurrentTick >= actor.NextPoraoRelicGenTick)
                {
                    GrantNextPoraoRelicFifo(actor, content, outbox);
                    actor.NextPoraoRelicGenTick = CurrentTick + intervalTicks;
                }
            }
            else
            {
                actor.NextPoraoRelicGenTick = 0;
            }

            // Recarga do Manto Sagrado (bloqueia 1 golpe inteiro)
            var prof = ComputePoraoSynergyProfile(actor, content);
            if (prof.HasHolyMantle && !actor.HolyMantleShieldUp && CurrentTick >= actor.HolyMantleReadyAtTick)
            {
                actor.HolyMantleShieldUp = true;
            }
        }

        // 2. Fetos Espectrais do C Section (grudam/orbitam o inimigo dando dano contínuo + TODAS as sinergias!)
        for (var i = _activeCSectionFetuses.Count - 1; i >= 0; i--)
        {
            var f = _activeCSectionFetuses[i];
            if (CurrentTick >= f.ExpiresAtTick || !_actors.TryGetValue(f.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _activeCSectionFetuses.RemoveAt(i);
                continue;
            }
            if (CurrentTick < f.NextPulseTick)
                continue;

            f.NextPulseTick = CurrentTick + 7UL; // 350ms entre mordidas do feto espectral

            LiveActorState? host = f.HostEntityId != 0 && _actors.TryGetValue(f.HostEntityId, out var hCand) && hCand.Hp > 0
                ? hCand
                : null;
            SpatialEntityBody? hostBody = host is not null ? _grid.GetEntity(host.EntityId) : null;

            // Se o hospedeiro morreu, o feto teleguiado procura o próximo inimigo próximo!
            if (host is null || hostBody is null || !hostBody.Position.IsSameFloor(f.Position))
            {
                var nextHost = _aoi.QueryViewport(f.Position, 5, 5)
                    .Select(id => _actors.GetValueOrDefault(id))
                    .Where(a => a is not null && a.Hp > 0 && a.EntityId != owner.EntityId && CanActorOffensivelyTarget(owner, a))
                    .Select(a => (Actor: a!, Body: _grid.GetEntity(a!.EntityId)))
                    .Where(p => p.Body is not null && p.Body.Position.IsSameFloor(f.Position) && !_grid.IsProtectionZone(p.Body.Position))
                    .OrderBy(p => p.Body!.Position.ChebyshevDistance2D(f.Position))
                    .FirstOrDefault();

                if (nextHost.Actor is null || nextHost.Body is null)
                {
                    _activeCSectionFetuses.RemoveAt(i);
                    continue;
                }
                host = nextHost.Actor;
                hostBody = nextHost.Body;
                f.HostEntityId = host.EntityId;
            }

            if (_grid.IsProtectionZone(hostBody.Position))
                continue;

            f.Position = hostBody.Position;
            ApplyDamage(owner, host, f.PerTickDamage, DamageElement.Astral, outbox, allowParry: false);

            // Animação fiel e visível do Feto Espectral do C Section orbitando/mordendo o inimigo a cada pulso!
            BroadcastToAoiPlayers(
                hostBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_csection_fetus", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, hostBody.Position, hostBody.Position, host.EntityId, 1.45f, 8, TintHex: f.ColorHex),
                outbox);
            if (f.HasBrimstone)
            {
                BroadcastToAoiPlayers(
                    hostBody.Position,
                    new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, hostBody.Position, hostBody.Position, 0, 1.75f, 6, TintHex: "#E11D48"),
                    outbox);
            }

            // Herda TODAS as sinergias on-hit a cada pulso do C Section!
            ApplyPoraoOnHitSynergies(
                owner,
                host,
                hostBody,
                f.PerTickDamage,
                f.HasExplosion ? f.ExplosionRadius : 0,
                f.HasChainLightning,
                f.HolyLightChance,
                f.HasPoison,
                f.HasBurn,
                f.HasFreeze,
                fear: false,
                f.HasBlueFlies,
                spiders: false,
                f.HasTmTrainerGlitch,
                outbox);
        }
    }

    private bool TryHandlePoraoDefenseHooks(
        LiveActorState attacker,
        LiveActorState defender,
        bool isDomainSureHit,
        List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(defender) || attacker.EntityId == defender.EntityId || isDomainSureHit)
            return false;

        var content = _contentStore.Current;
        var prof = ComputePoraoSynergyProfile(defender, content);

        // 1. Manto Sagrado (Holy Mantle): bloqueia completamente 1 golpe inteiro!
        if (prof.HasHolyMantle && defender.HolyMantleShieldUp)
        {
            defender.HolyMantleShieldUp = false;
            var baseCdMs = defender.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_upg_3") ? 14_000 : 18_000;
            var effCdMs = Math.Max(6_000, (int)Math.Round(baseCdMs * (1.0 - Math.Clamp(defender.AttributeCooldownReductionRatio, 0.0, 0.55))));
            defender.HolyMantleReadyAtTick = CurrentTick + SimClock.MsToTicks(effCdMs);

            if (_grid.GetEntity(defender.EntityId) is { } dBody)
            {
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new SkillCinematicVfxPacket("porao_manto_transformacoes", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, dBody.Position, dBody.Position, defender.EntityId, 2.35f, 10),
                    outbox);
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new CombatHitEventPacket(attacker.EntityId, defender.EntityId, dBody.Position, 0, IsHeal: false, IsCritical: false, (byte)DamageElement.Astral, defender.Hp, defender.MaxHp),
                    outbox);
            }
            outbox.Add(new OutboundEnvelope(defender.EntityId, new SystemLogMessagePacket(0, $"Manto Sagrado bloqueou completamente o ataque! (Recarga: {effCdMs / 1000.0:0.0}s)")));
            return true;
        }

        // 2. Psy Fly / The Soul / Orbitais Protetores: intercepta ataques à distância com flash psíquico visível!
        if (prof.BlocksProjectiles && CurrentTick >= defender.NextPsyFlyBlockTick)
        {
            var aBody = _grid.GetEntity(attacker.EntityId);
            var dBody = _grid.GetEntity(defender.EntityId);
            if (aBody is not null && dBody is not null && aBody.Position.ChebyshevDistance2D(dBody.Position) >= 2)
            {
                var cdMs = defender.AllocatedTreeNodes.Contains("var_porao_lagrimas_v1_sub_4") ? 2200 : 3500;
                defender.NextPsyFlyBlockTick = CurrentTick + SimClock.MsToTicks(cdMs);
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new SkillCinematicVfxPacket("porao_familiares", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, dBody.Position, dBody.Position, defender.EntityId, 1.85f, 8, TintHex: "#D946EF"),
                    outbox);
                BroadcastToAoiPlayers(
                    dBody.Position,
                    new CombatHitEventPacket(attacker.EntityId, defender.EntityId, dBody.Position, 0, IsHeal: false, IsCritical: false, (byte)DamageElement.Astral, defender.Hp, defender.MaxHp),
                    outbox);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Executa o ataque básico transformado em Lágrimas do Porão com TODAS as sinergias das até 20 relíquias
    /// e dispara os familiares ofensivos em sincronia (familiares NUNCA atacam sozinhos — somente quando o jogador ataca!).
    /// </summary>
    private bool TryExecutePoraoTearBasicAttack(
        LiveActorState attacker,
        SpatialEntityBody aBody,
        LiveActorState target,
        SpatialEntityBody tBody,
        List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(attacker) || !HasPoraoTearsPassive(attacker))
            return false;

        var content = _contentStore.Current;
        var prof = ComputePoraoSynergyProfile(attacker, content);
        var baseDmg = (attacker.BaseAttackPower + attacker.EnergyArmorCoAttackBonus + prof.DamageFlat)
            * prof.DamageMultiplier
            * (0.88 + (_rng.NextDouble01() * 0.24));
        var tearDmg = Math.Max(8, (int)Math.Round(baseDmg));

        var tearColor = prof.HasTmTrainer || prof.GlitchRelicCount > 0
            ? (new[] { "#00FFAA", "#FF00AA", "#FACC15", "#38BDF8", "#FB7185" })[_rng.NextInt(0, 5)]
            : prof.TearColorHex;

        var totalShots = 1 + prof.ExtraProjectiles;
        var elem = prof.TearMode switch
        {
            PoraoTearModeOverride.Ipecac => DamageElement.Corrosive,
            PoraoTearModeOverride.Brimstone or PoraoTearModeOverride.Revelation => DamageElement.Thermal,
            _ when prof.FreezeOnHit => DamageElement.Cryo,
            _ when prof.BurnOnHit => DamageElement.Thermal,
            _ when prof.PoisonOnHit => DamageElement.Corrosive,
            _ => DamageElement.Astral
        };

        var aimRot = MathF.Atan2(tBody.Position.Y - aBody.Position.Y, tBody.Position.X - aBody.Position.X);

        // 1. MODO C SECTION: dispara fetos espectrais teleguiados/perfurantes que grudam no inimigo e herdam TODAS as sinergias!
        if (prof.HasCSection || prof.TearMode == PoraoTearModeOverride.CSection)
        {
            var fetusCount = Math.Clamp(totalShots, 1, 3);
            var perPulse = Math.Max(6, (int)Math.Round(tearDmg * 0.42));
            BroadcastToAoiPlayers(
                aBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_csection_fetus", null, VfxAnchorMode.MovingEntityOrOrb, VfxBlendMode.Additive, aBody.Position, tBody.Position, 0, Math.Clamp((float)prof.TearSizeMultiplier * 1.35f, 1.25f, 2.2f), 7, aimRot, "#F472B6"),
                outbox);

            for (var fi = 0; fi < fetusCount; fi++)
            {
                if (_activeCSectionFetuses.Count >= 48)
                    _activeCSectionFetuses.RemoveAt(0);
                _activeCSectionFetuses.Add(new ActiveCSectionFetus
                {
                    OwnerEntityId = attacker.EntityId,
                    HostEntityId = target.EntityId,
                    Position = tBody.Position,
                    PerTickDamage = perPulse,
                    ColorHex = tearColor,
                    HasBrimstone = prof.TearMode == PoraoTearModeOverride.Brimstone,
                    HasExplosion = prof.ExplosiveRadiusSqm > 0,
                    ExplosionRadius = prof.ExplosiveRadiusSqm,
                    HasChainLightning = prof.ChainLightning,
                    HolyLightChance = prof.HolyLightChance,
                    HasPoison = prof.PoisonOnHit,
                    HasBurn = prof.BurnOnHit,
                    HasFreeze = prof.FreezeOnHit,
                    HasBlueFlies = prof.HasBlueFlies,
                    HasTmTrainerGlitch = prof.HasTmTrainer || prof.GlitchRelicCount > 0,
                    NextPulseTick = CurrentTick + 1UL + (ulong)(fi * 2),
                    ExpiresAtTick = CurrentTick + 50UL // 2.5s grudado causando múltiplos acertos!
                });
            }
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 2. MODO BRIMSTONE / REVELATION / TECHNOLOGY: feixe laser perfurante atravessando toda a linha (+ multi-feixe!)
        if (prof.TearMode is PoraoTearModeOverride.Brimstone or PoraoTearModeOverride.Revelation or PoraoTearModeOverride.Technology)
        {
            var dx = Math.Sign(tBody.Position.X - aBody.Position.X);
            var dy = Math.Sign(tBody.Position.Y - aBody.Position.Y);
            if (dx == 0 && dy == 0) (dx, dy) = (0, 1);
            var len = Math.Clamp(6 + prof.RangeBonusSqm, 6, 11);
            var lineTiles = new List<TileCoord>(len * 2);
            var endTile = aBody.Position;
            for (var s = 1; s <= len; s++)
            {
                var p = new TileCoord(aBody.Position.X + (dx * s), aBody.Position.Y + (dy * s), aBody.Position.Z);
                endTile = p;
                lineTiles.Add(p);
                if (totalShots >= 2)
                {
                    lineTiles.Add(new TileCoord(p.X - dy, p.Y + dx, p.Z));
                    if (totalShots >= 3)
                        lineTiles.Add(new TileCoord(p.X + dy, p.Y - dx, p.Z));
                }
            }
            if (!lineTiles.Contains(tBody.Position))
                lineTiles.Add(tBody.Position);

            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(attacker, lineTiles, isOffensive: true, victims);
            if (prof.Homing && !victims.Any(v => v.EntityId == target.EntityId))
                victims.Add(target);

            var beamMult = 1.0 + ((totalShots - 1) * 0.38);
            var beamDmg = Math.Max(10, (int)Math.Round(tearDmg * beamMult));
            var beamTint = prof.TearMode switch
            {
                PoraoTearModeOverride.Revelation => "#FEF08A",
                PoraoTearModeOverride.Technology => "#38BDF8",
                _ => "#E11D48"
            };
            var beamRot = MathF.Atan2(endTile.Y - aBody.Position.Y, endTile.X - aBody.Position.X);
            BroadcastToAoiPlayers(
                aBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, aBody.Position, endTile, 0, Math.Clamp(1.35f + ((totalShots - 1) * 0.25f), 1.35f, 2.5f), 10, beamRot, beamTint),
                outbox);

            foreach (var v in victims.Where(v => v.EntityId != attacker.EntityId && v.Hp > 0))
            {
                ApplyDamage(attacker, v, beamDmg, elem, outbox);
                if (_grid.GetEntity(v.EntityId) is { } vb)
                {
                    BroadcastToAoiPlayers(
                        vb.Position,
                        new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, vb.Position, vb.Position, 0, 1.35f, 6, 0f, beamTint),
                        outbox);
                    ApplyPoraoOnHitSynergies(attacker, v, vb, beamDmg, prof.ExplosiveRadiusSqm, prof.ChainLightning, prof.HolyLightChance, prof.PoisonOnHit, prof.BurnOnHit, prof.FreezeOnHit, prof.FearOnHit, prof.HasBlueFlies, prof.HasSpiders, prof.HasTmTrainer || prof.GlitchRelicCount > 0, outbox);
                }
            }
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 3. MODO TECH X: anel de laser expansivo perfurante em área!
        if (prof.TearMode == PoraoTearModeOverride.TechX)
        {
            var ringRadius = ScaleAreaRadius(attacker, Math.Clamp((int)Math.Round(1.5 * prof.TearSizeMultiplier), 1, 3), maxRadius: 5);
            var tiles = ActiveSpatialDomain.GetCircularAreaTiles(tBody.Position, ringRadius);
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(attacker, tiles, isOffensive: true, victims);
            BroadcastToAoiPlayers(
                aBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.MovingEntityOrOrb, VfxBlendMode.Additive, aBody.Position, tBody.Position, 0, Math.Clamp(ringRadius * 1.45f, 1.8f, 3.8f), 7, aimRot, tearColor),
                outbox);
            BroadcastToAoiPlayers(
                tBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tBody.Position, tBody.Position, 0, Math.Clamp((ringRadius * 2.15f) + 0.6f, 2.4f, 6.2f), 11, 0f, tearColor),
                outbox);
            var ringDmg = Math.Max(10, (int)Math.Round(tearDmg * (1.0 + ((totalShots - 1) * 0.35))));
            foreach (var v in victims.Where(v => v.EntityId != attacker.EntityId && v.Hp > 0))
            {
                ApplyDamage(attacker, v, ringDmg, elem, outbox);
                if (_grid.GetEntity(v.EntityId) is { } vb)
                    ApplyPoraoOnHitSynergies(attacker, v, vb, ringDmg, prof.ExplosiveRadiusSqm, prof.ChainLightning, prof.HolyLightChance, prof.PoisonOnHit, prof.BurnOnHit, prof.FreezeOnHit, prof.FearOnHit, prof.HasBlueFlies, prof.HasSpiders, prof.HasTmTrainer || prof.GlitchRelicCount > 0, outbox);
            }
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 4. LÁGRIMAS PADRÃO / MULTI-SHOT / PIERCING / HOMING / BOUNCING / SPLITTING / IPECAC / MOM'S KNIFE / GODHEAD
        var arch = prof.TearMode switch
        {
            PoraoTearModeOverride.MomsKnife or PoraoTearModeOverride.SpiritSword => ProceduralVfxArchetype.SlashArc,
            PoraoTearModeOverride.Ipecac or PoraoTearModeOverride.DrFetus => ProceduralVfxArchetype.FlameBurst,
            _ => ProceduralVfxArchetype.ExpandingWave
        };
        var tearSpec = new SkillVisualSpec(arch, tearColor, "#1E3A8A", "#FFFFFF", 91010 + (int)prof.TearMode, 5, (float)prof.TearSizeMultiplier);
        BroadcastToAoiPlayers(aBody.Position, new ProjectileSpawnPacket(aBody.Position, tBody.Position, 3, tearSpec), outbox);

        // VFX HD 2D fiel ao impacto principal (nunca invisível!)
        var primaryImpactVfx = prof.TearMode is PoraoTearModeOverride.MomsKnife or PoraoTearModeOverride.SpiritSword
            ? "vfx_porao_moms_knife"
            : (prof.GodheadAura ? "vfx_porao_godhead_aura" : "vfx_porao_tear_splash");
        BroadcastToAoiPlayers(
            tBody.Position,
            new SkillCinematicVfxPacket("porao_lagrimas_base", primaryImpactVfx, null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, tBody.Position, 0, Math.Clamp((float)prof.TearSizeMultiplier * 1.45f, 1.35f, 2.8f), 8, aimRot, tearColor),
            outbox);

        // Multi-tiro (20/20, Mutant Spider, Inner Eye, Twisted Pair, Incubus, Monstro's Lung):
        var primaryHitDmg = Math.Max(8, (int)Math.Round(tearDmg * (1.0 + ((totalShots - 1) * 0.45))));
        ApplyDamage(attacker, target, primaryHitDmg, elem, outbox);
        ApplyPoraoOnHitSynergies(attacker, target, tBody, tearDmg, prof.ExplosiveRadiusSqm, prof.ChainLightning, prof.HolyLightChance, prof.PoisonOnHit, prof.BurnOnHit, prof.FreezeOnHit, prof.FearOnHit, prof.HasBlueFlies, prof.HasSpiders, prof.HasTmTrainer || prof.GlitchRelicCount > 0, outbox);

        // Perfuração / Ricochete / Split / Godhead Aura / Tiny Planet / Multi-shot secundários — SEMPRE com animação clara!
        var extraTargetsNeeded = (prof.Piercing ? 2 : 0) + (prof.Bouncing ? 1 : 0) + (prof.SplitCount > 0 ? Math.Min(3, prof.SplitCount) : 0) + (prof.GodheadAura ? 2 : 0) + (prof.OrbitalTears ? 2 : 0) + (totalShots > 1 ? Math.Min(3, totalShots - 1) : 0);
        if (extraTargetsNeeded > 0)
        {
            var scanRadius = prof.Homing ? 4 : (prof.GodheadAura || prof.OrbitalTears ? 3 : 2);
            var extras = _aoi.QueryViewport(tBody.Position, scanRadius, scanRadius)
                .Where(id => id != target.EntityId && id != attacker.EntityId)
                .Select(id => _actors.GetValueOrDefault(id))
                .Where(a => a is not null && a.Hp > 0 && CanActorOffensivelyTarget(attacker, a))
                .Select(a => (Actor: a!, Body: _grid.GetEntity(a!.EntityId)))
                .Where(p => p.Body is not null && p.Body.Position.IsSameFloor(tBody.Position) && !_grid.IsProtectionZone(p.Body.Position))
                .OrderBy(p => p.Body!.Position.ChebyshevDistance2D(tBody.Position))
                .Take(Math.Min(5, extraTargetsNeeded))
                .ToList();

            var secondaryDmg = Math.Max(6, (int)Math.Round(tearDmg * (prof.Piercing ? 0.85 : 0.60)));
            var secVfxId = prof.GodheadAura ? "vfx_porao_godhead_aura" : "vfx_porao_tear_splash";
            foreach (var (ex, exBody) in extras)
            {
                BroadcastToAoiPlayers(tBody.Position, new ProjectileSpawnPacket(tBody.Position, exBody!.Position, 3, tearSpec), outbox);
                BroadcastToAoiPlayers(
                    exBody.Position,
                    new SkillCinematicVfxPacket("porao_lagrimas_base", secVfxId, null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tBody.Position, exBody.Position, 0, prof.GodheadAura ? 1.95f : 1.35f, 7, 0f, tearColor),
                    outbox);
                ApplyDamage(attacker, ex, secondaryDmg, elem, outbox);
                ApplyPoraoOnHitSynergies(attacker, ex, exBody, secondaryDmg, 0, false, prof.HolyLightChance * 0.5, prof.PoisonOnHit, prof.BurnOnHit, prof.FreezeOnHit, prof.FearOnHit, false, false, false, outbox);
            }
        }

        // Familiares ofensivos disparam em sincronia EXCLUSIVAMENTE quando o jogador ataca!
        ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, tearDmg, elem, tearColor, outbox);
        return true;
    }

    /// <summary>
    /// Familiares do Porão (Incubus, Twisted Pair, Lil Brimstone, Brother Bobby, Seraphim, etc.) atacam SOMENTE
    /// em sincronia com o ataque do jogador — nunca de forma autônoma!
    /// Cada familiar visível dispara seu projétil/feixe a partir da sua posição ao redor do jogador.
    /// </summary>
    private void ExecuteSynchronizedPoraoFamiliarAttacks(
        LiveActorState attacker,
        SpatialEntityBody aBody,
        LiveActorState primaryTarget,
        SpatialEntityBody primaryTargetBody,
        ImmutableWorldContent content,
        int playerTearDmg,
        DamageElement elem,
        string tearColor,
        List<OutboundEnvelope> outbox)
    {
        if (primaryTarget.Hp <= 0)
            return;

        var familiars = ComputeActivePoraoFamiliars(attacker, content);
        var offensiveFamiliars = familiars
            .Where(f => (PoraoFamiliarKind)f.FamiliarKind is PoraoFamiliarKind.Incubus or PoraoFamiliarKind.TwistedPair or PoraoFamiliarKind.FollowerShooter or PoraoFamiliarKind.BrimstoneBuddy or PoraoFamiliarKind.CompanionHelper)
            .Take(6)
            .ToList();
        if (offensiveFamiliars.Count == 0)
            return;

        var (fx, fy) = aBody.Facing switch
        {
            GridDirection.North => (0, -1),
            GridDirection.South => (0, 1),
            GridDirection.East => (1, 0),
            GridDirection.West => (-1, 0),
            _ => (0, 1)
        };
        var sideX = -fy;
        var sideY = fx;

        for (var i = 0; i < offensiveFamiliars.Count; i++)
        {
            if (primaryTarget.Hp <= 0)
                break;

            var f = offensiveFamiliars[i];
            var kind = (PoraoFamiliarKind)f.FamiliarKind;
            var offsetSign = (i % 2 == 0) ? 1 : -1;
            var originTile = kind == PoraoFamiliarKind.TwistedPair
                ? new TileCoord(aBody.Position.X + (sideX * offsetSign), aBody.Position.Y + (sideY * offsetSign), aBody.Position.Z)
                : new TileCoord(aBody.Position.X - fx + (sideX * (i == 0 ? 0 : offsetSign)), aBody.Position.Y - fy + (sideY * (i == 0 ? 0 : offsetSign)), aBody.Position.Z);

            var dmgMult = kind switch
            {
                PoraoFamiliarKind.Incubus => 0.42,
                PoraoFamiliarKind.BrimstoneBuddy => 0.40,
                PoraoFamiliarKind.TwistedPair => 0.28,
                PoraoFamiliarKind.FollowerShooter => 0.25,
                _ => 0.18
            };
            var famDmg = Math.Max(4, (int)Math.Round(playerTearDmg * dmgMult));
            var rot = MathF.Atan2(primaryTargetBody.Position.Y - originTile.Y, primaryTargetBody.Position.X - originTile.X);

            if (kind == PoraoFamiliarKind.BrimstoneBuddy)
            {
                BroadcastToAoiPlayers(
                    originTile,
                    new SkillCinematicVfxPacket("porao_familiares", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, originTile, primaryTargetBody.Position, 0, 1.15f, 8, rot, "#E11D48"),
                    outbox);
                ApplyDamage(attacker, primaryTarget, famDmg, DamageElement.Thermal, outbox);
            }
            else
            {
                var famColor = kind switch
                {
                    PoraoFamiliarKind.Incubus or PoraoFamiliarKind.TwistedPair => "#FB7185",
                    PoraoFamiliarKind.FollowerShooter => "#93C5FD",
                    _ => tearColor
                };
                var famSpec = new SkillVisualSpec(ProceduralVfxArchetype.ExpandingWave, famColor, "#1E3A8A", "#FFFFFF", 91200 + i, 4, 0.85f);
                BroadcastToAoiPlayers(originTile, new ProjectileSpawnPacket(originTile, primaryTargetBody.Position, 3, famSpec), outbox);
                BroadcastToAoiPlayers(
                    primaryTargetBody.Position,
                    new SkillCinematicVfxPacket("porao_familiares", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, originTile, primaryTargetBody.Position, 0, 1.15f, 6, rot, famColor),
                    outbox);
                ApplyDamage(attacker, primaryTarget, famDmg, elem, outbox);
            }
        }
    }

    private void ApplyPoraoOnHitSynergies(
        LiveActorState attacker,
        LiveActorState target,
        SpatialEntityBody targetBody,
        int baseHitDmg,
        int explosiveRadiusSqm,
        bool chainLightning,
        double holyLightChance,
        bool poison,
        bool burn,
        bool freeze,
        bool fear,
        bool blueFlies,
        bool spiders,
        bool tmTrainerGlitch,
        List<OutboundEnvelope> outbox)
    {
        var attackerBody = _grid.GetEntity(attacker.EntityId);
        var attackerPos = attackerBody?.Position ?? targetBody.Position;

        // Explosivo (Ipecac / Dr. Fetus / Epic Fetus / Fire Mind / Flat Stone): explosão ácida/bomba HD 2D!
        if (explosiveRadiusSqm > 0 && !_grid.IsProtectionZone(targetBody.Position))
        {
            var r = ScaleAreaRadius(attacker, explosiveRadiusSqm, maxRadius: 4);
            var tiles = ActiveSpatialDomain.GetCircularAreaTiles(targetBody.Position, r);
            BroadcastToAoiPlayers(
                targetBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_ipecac_explosion", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, targetBody.Position, targetBody.Position, 0, Math.Clamp((r * 2.1f) + 0.7f, 2.2f, 6.0f), 10),
                outbox);
            var splashDmg = Math.Max(6, (int)Math.Round(baseHitDmg * 0.55));
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(attacker, tiles, isOffensive: true, victims);
            foreach (var v in victims.Where(v => v.EntityId != attacker.EntityId && v.EntityId != target.EntityId && v.Hp > 0))
                ApplyDamage(attacker, v, splashDmg, DamageElement.Thermal, outbox);
        }

        // Jacob's Ladder / Technology Zero: arcos elétricos em cadeia HD 2D entre inimigos!
        if (chainLightning)
        {
            var chained = _aoi.QueryViewport(targetBody.Position, 3, 3)
                .Where(id => id != target.EntityId && id != attacker.EntityId)
                .Select(id => _actors.GetValueOrDefault(id))
                .Where(a => a is not null && a.Hp > 0 && CanActorOffensivelyTarget(attacker, a))
                .Take(2)
                .ToList();
            var zapDmg = Math.Max(5, (int)Math.Round(baseHitDmg * 0.45));
            foreach (var ch in chained)
            {
                if (_grid.GetEntity(ch!.EntityId) is { } cb && !_grid.IsProtectionZone(cb.Position))
                {
                    var rot = MathF.Atan2(cb.Position.Y - targetBody.Position.Y, cb.Position.X - targetBody.Position.X);
                    BroadcastToAoiPlayers(
                        targetBody.Position,
                        new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_jacobs_lightning", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, targetBody.Position, cb.Position, 0, 1.35f, 8, rot, "#22D3EE"),
                        outbox);
                    ApplyDamage(attacker, ch, zapDmg, DamageElement.Voltaic, outbox);
                }
            }
        }

        // Holy Light: pilar vertical de luz sagrada descendo do céu (SkyToGround, escalado por Sorte!)
        if (holyLightChance > 0 && target.Hp > 0)
        {
            var effChance = Math.Clamp(holyLightChance * (1.0 + GetEffectiveLuckBonus(attacker)), 0.0, 0.70);
            if (_rng.NextDouble01() < effChance)
            {
                var beamDmg = Math.Max(10, (int)Math.Round(baseHitDmg * 0.90));
                BroadcastToAoiPlayers(
                    targetBody.Position,
                    new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_holy_light_beam", null, VfxAnchorMode.SkyToGround, VfxBlendMode.Additive, targetBody.Position, targetBody.Position, 0, 2.35f, 11),
                    outbox);
                ApplyDamage(attacker, target, beamDmg, DamageElement.Astral, outbox);
            }
        }

        // Status On-Hit (Uranus Freeze, Scorpio Poison, Fire Mind Burn, Abaddon Fear) com flash colorido claro!
        if (target.Hp > 0)
        {
            if (freeze)
            {
                var slowTicks = ComputeDebuffTicks(attacker, target, 40UL);
                target.ActiveSpeedEffectMultiplier = Math.Min(target.ActiveSpeedEffectMultiplier, ApplyDebuffPotencyToSlow(attacker, 0.62));
                target.ActiveSpeedEffectUntilTick = Math.Max(target.ActiveSpeedEffectUntilTick, CurrentTick + slowTicks);
                BroadcastToAoiPlayers(
                    targetBody.Position,
                    new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, targetBody.Position, targetBody.Position, 0, 1.3f, 6, 0f, "#67E8F9"),
                    outbox);
            }
            if (poison || burn)
            {
                var dotDmg = Math.Max(4, (int)Math.Round(baseHitDmg * 0.22));
                target.ActiveDots.Add(new PeriodicDotInstance(
                    attacker.EntityId,
                    dotDmg,
                    poison ? DamageElement.Corrosive : DamageElement.Thermal,
                    20,
                    CurrentTick + 20UL,
                    CurrentTick + ComputeDebuffTicks(attacker, target, 60UL)));
                BroadcastToAoiPlayers(
                    targetBody.Position,
                    new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, targetBody.Position, targetBody.Position, 0, 1.3f, 6, 0f, poison ? "#84CC16" : "#F97316"),
                    outbox);
            }
            if (fear && _rng.NextDouble01() < 0.25)
            {
                ApplyAnimeStun(target, 700, attacker);
            }
        }

        // Guppy Blue Flies / Infestation Spiders: enxame visível voando do jogador até o inimigo!
        if ((blueFlies || spiders) && target.Hp > 0 && _rng.NextDouble01() < 0.45)
        {
            var swarmDmg = Math.Max(6, (int)Math.Round(baseHitDmg * (blueFlies && spiders ? 0.55 : 0.38)));
            var swarmAsset = blueFlies ? "vfx_porao_guppy_fly" : "vfx_porao_spider_swarm";
            var rot = MathF.Atan2(targetBody.Position.Y - attackerPos.Y, targetBody.Position.X - attackerPos.X);
            BroadcastToAoiPlayers(
                attackerPos,
                new SkillCinematicVfxPacket("porao_lagrimas_base", swarmAsset, null, VfxAnchorMode.MovingEntityOrOrb, VfxBlendMode.Additive, attackerPos, targetBody.Position, 0, 1.55f, 8, rot),
                outbox);
            ApplyDamage(attacker, target, swarmDmg, DamageElement.Astral, outbox);
        }

        // TMTRAINER: surtos caóticos aleatórios com explosão glitch RGB inconfundível!
        if (tmTrainerGlitch && _rng.NextDouble01() < 0.32)
        {
            var roll = _rng.NextInt(0, 4);
            var glitchAnchor = roll == 1 ? attackerPos : targetBody.Position;
            BroadcastToAoiPlayers(
                glitchAnchor,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tmtrainer_glitch", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, glitchAnchor, glitchAnchor, 0, 2.0f, 9),
                outbox);
            switch (roll)
            {
                case 0 when target.Hp > 0:
                    ApplyDamage(attacker, target, Math.Max(12, (int)Math.Round(baseHitDmg * 0.85)), DamageElement.Voltaic, outbox);
                    break;
                case 1:
                    var heal = Math.Max(10, (int)Math.Round(attacker.MaxHp * 0.04));
                    attacker.Hp = Math.Min(attacker.MaxHp, attacker.Hp + heal);
                    BroadcastToAoiPlayers(
                        attackerPos,
                        new CombatHitEventPacket(attacker.EntityId, attacker.EntityId, attackerPos, heal, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, attacker.Hp, attacker.MaxHp),
                        outbox);
                    break;
                case 2 when target.Hp > 0:
                    ApplyAnimeStun(target, 900, attacker);
                    break;
                default:
                    if (target.Hp > 0)
                        ApplyDamage(attacker, target, Math.Max(8, (int)Math.Round(baseHitDmg * 0.65)), DamageElement.Thermal, outbox);
                    break;
            }
        }
    }
}
