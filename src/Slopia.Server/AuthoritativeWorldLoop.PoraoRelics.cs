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
    string ActiveTransformationsText,
    double ShotSpeedMultiplier = 1.0,
    bool Spectral = false,
    bool Boomerang = false,
    bool TechZeroLinks = false,
    bool HasBrimstone = false,
    bool HasMomsKnife = false,
    bool HasTechX = false,
    bool HasSpiritSword = false,
    bool HasTechnology = false,
    bool HasLudovico = false,
    bool HasDrFetus = false,
    bool HasEpicFetus = false,
    bool HasIpecac = false,
    bool HasHaemolacria = false,
    bool HasLachryphagy = false,
    bool HasPopEyeball = false,
    bool HasFlatStone = false,
    bool HasMawOfTheVoid = false,
    bool HasMonstrosLung = false,
    bool HasAlmondMilk = false,
    bool HasProptosis = false,
    bool HasLumpOfCoal = false,
    bool HasCrownOfLight = false,
    bool HasDeadEye = false,
    bool HasLibra = false,
    bool HasHiveMind = false,
    bool HasGnawedLeaf = false,
    bool HasPyromaniac = false,
    bool HasHostHat = false,
    bool HasMidasTouch = false,
    bool HasPolyphemusCarryOver = false,
    bool HasGuppysCollar = false,
    bool HasPolaroid = false,
    bool HasNegative = false,
    bool HasDryBaby = false,
    bool HasCelticCross = false,
    bool HasAries = false,
    PoraoCreepKind CreepKind = PoraoCreepKind.None,
    PoraoBombSynergy BombSynergy = PoraoBombSynergy.None,
    int OrbitalContactDamage = 0,
    IReadOnlyList<PoraoPeriodicActiveKind>? PeriodicActives = null)
{
    public IReadOnlyList<PoraoPeriodicActiveKind> PeriodicActivesSafe => PeriodicActives ?? [];
}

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
    public int PoraoDeadEyeStreak { get; set; }
    public ulong PoraoLastActionTick { get; set; }
    public ulong PoraoInvulnerableUntilTick { get; set; }
    public int PoraoExtraLivesRemaining { get; set; }
    public int PoraoLastTrackedExtraLifeItems { get; set; }
    public ulong NextPoraoPeriodicActiveTick { get; set; }
    public ulong PoraoDamageBoostUntilTick { get; set; }
    public double PoraoDamageBoostMult { get; set; } = 1.0;
    public ulong NextPoraoCreepStepTick { get; set; }
    public bool HadPhysicsEntitiesSyncedLastTick { get; set; }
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

        int dmgFlat = 0, extraShots = 0, rangeBonus = 0, splitCount = 0, expRadius = 0, maxHpBonus = 0, glitchCount = 0, orbContactDmg = 0;
        double dmgMult = 1.0, fireRateMult = 1.0, sizeMult = 1.0, shotSpeedMult = 1.0, holyLight = 0.0, lifesteal = 0.0, speed = 0.0, luck = 0.0, crit = 0.0, dmgRed = 0.0;
        bool homing = false, piercing = false, bouncing = false, chain = false, godhead = false, orbital = false;
        bool freeze = false, poison = false, burn = false, fear = false;
        bool holyMantle = hasMantlePassive, blueFlies = false, spiders = false, blocksProj = hasFamiliars;
        bool tmTrainer = false, cSection = false, rockBottom = false, sacredOrb = false, glitchedCrown = false;
        bool spectral = false, boomerang = false, techZero = false;
        bool hasBrimstone = false, hasKnife = false, hasTechX = false, hasSpiritSword = false, hasTechnology = false;
        bool hasLudovico = false, hasDrFetus = false, hasEpicFetus = false, hasIpecac = false, hasHaemo = false;
        bool hasLach = false, hasPop = false, hasFlatStone = false, hasMaw = false, hasMonstroLung = false, hasAlmondMilk = false;
        bool hasProptosis = false, hasLumpOfCoal = false, hasCrownOfLight = false, hasDeadEye = false, hasLibra = false;
        bool hasHiveMind = false, hasGnawedLeaf = false, hasPyromaniac = false, hasHostHat = false, hasMidas = false;
        bool hasPolyphemus = false, hasGuppyCollar = false, hasPolaroid = false, hasNegative = false, hasDryBaby = false, hasCelticCross = false, hasAries = false;
        var creepKind = PoraoCreepKind.None;
        var bombSynergy = PoraoBombSynergy.None;
        var periodicActives = new List<PoraoPeriodicActiveKind>();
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
            shotSpeedMult *= r.ShotSpeedMultiplier > 0 ? r.ShotSpeedMultiplier : 1.0;
            extraShots += r.ExtraProjectiles;
            rangeBonus += r.RangeBonusSqm;
            sizeMult = Math.Max(sizeMult, r.TearSizeMultiplier);
            if (r.TearModeOverride != PoraoTearModeOverride.None)
            {
                switch (r.TearModeOverride)
                {
                    case PoraoTearModeOverride.Brimstone: hasBrimstone = true; break;
                    case PoraoTearModeOverride.MomsKnife: hasKnife = true; break;
                    case PoraoTearModeOverride.TechX: hasTechX = true; break;
                    case PoraoTearModeOverride.SpiritSword: hasSpiritSword = true; break;
                    case PoraoTearModeOverride.Technology: hasTechnology = true; break;
                    case PoraoTearModeOverride.Ludovico: hasLudovico = true; break;
                    case PoraoTearModeOverride.DrFetus: hasDrFetus = true; break;
                    case PoraoTearModeOverride.EpicFetus: hasEpicFetus = true; break;
                    case PoraoTearModeOverride.Ipecac: hasIpecac = true; break;
                    case PoraoTearModeOverride.HaemoBurst: hasHaemo = true; break;
                    case PoraoTearModeOverride.Lachryphagy: hasLach = true; break;
                    case PoraoTearModeOverride.PopEyeball: hasPop = true; break;
                    case PoraoTearModeOverride.FlatStone: hasFlatStone = true; break;
                    case PoraoTearModeOverride.MawOfTheVoid: hasMaw = true; break;
                    case PoraoTearModeOverride.MonstrosLung: hasMonstroLung = true; break;
                    case PoraoTearModeOverride.AlmondMilk: hasAlmondMilk = true; break;
                    case PoraoTearModeOverride.CSection: cSection = true; break;
                }

                // Prioridade fiel: C Section > Ludovico > Epic Fetus > Tech X > Brimstone > Revelation > Mom's Knife > Dr. Fetus > Ipecac > Haemolacria > outros
                if (mode == PoraoTearModeOverride.None ||
                    r.TearModeOverride == PoraoTearModeOverride.CSection ||
                    (r.TearModeOverride == PoraoTearModeOverride.Ludovico && mode != PoraoTearModeOverride.CSection) ||
                    (r.TearModeOverride == PoraoTearModeOverride.EpicFetus && mode is not (PoraoTearModeOverride.CSection or PoraoTearModeOverride.Ludovico)) ||
                    (r.TearModeOverride == PoraoTearModeOverride.TechX && mode is not (PoraoTearModeOverride.CSection or PoraoTearModeOverride.Ludovico or PoraoTearModeOverride.EpicFetus)) ||
                    (r.TearModeOverride == PoraoTearModeOverride.Brimstone && mode is not (PoraoTearModeOverride.CSection or PoraoTearModeOverride.Ludovico or PoraoTearModeOverride.EpicFetus or PoraoTearModeOverride.TechX)))
                {
                    mode = r.TearModeOverride;
                }
            }
            if (!string.IsNullOrWhiteSpace(r.TearColorHex) && r.Quality >= 3)
                colorHex = r.TearColorHex;

            homing |= r.Homing;
            piercing |= r.Piercing;
            bouncing |= r.Bouncing;
            spectral |= r.Spectral;
            boomerang |= r.Boomerang;
            techZero |= r.TechZeroLinks;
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
            orbContactDmg += r.OrbitalContactDamage;
            if (r.CreepKind != PoraoCreepKind.None) creepKind = r.CreepKind;
            if (r.BombSynergy != PoraoBombSynergy.None) bombSynergy = r.BombSynergy;
            if (r.PeriodicActive != PoraoPeriodicActiveKind.None && !periodicActives.Contains(r.PeriodicActive))
                periodicActives.Add(r.PeriodicActive);

            switch (r.SpecialRule)
            {
                case PoraoSpecialRule.Proptosis: hasProptosis = true; break;
                case PoraoSpecialRule.LumpOfCoal: hasLumpOfCoal = true; break;
                case PoraoSpecialRule.CrownOfLight: hasCrownOfLight = true; break;
                case PoraoSpecialRule.DeadEye: hasDeadEye = true; break;
                case PoraoSpecialRule.Libra: hasLibra = true; break;
                case PoraoSpecialRule.HiveMind: hasHiveMind = true; break;
                case PoraoSpecialRule.GnawedLeaf: hasGnawedLeaf = true; break;
                case PoraoSpecialRule.Pyromaniac: hasPyromaniac = true; break;
                case PoraoSpecialRule.HostHat: hasHostHat = true; break;
                case PoraoSpecialRule.MidasTouch: hasMidas = true; break;
                case PoraoSpecialRule.PolyphemusCarryOver: hasPolyphemus = true; break;
                case PoraoSpecialRule.ExtraLifeGuppyCollar: hasGuppyCollar = true; break;
                case PoraoSpecialRule.PolaroidShield: hasPolaroid = true; break;
                case PoraoSpecialRule.NegativeBlast: hasNegative = true; break;
                case PoraoSpecialRule.DryBabyBlast: hasDryBaby = true; break;
                case PoraoSpecialRule.CelticCross: hasCelticCross = true; break;
                case PoraoSpecialRule.MawRing: hasMaw = true; break;
                case PoraoSpecialRule.AriesRam: hasAries = true; break;
            }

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

        // Libra: equilibra harmonicamente dano, cadência e velocidade elevando os status menores!
        if (hasLibra)
        {
            var avg = (dmgMult + fireRateMult + (1.0 + speed)) / 3.0;
            dmgMult = Math.Max(dmgMult * 0.7 + avg * 0.45, avg);
            fireRateMult = Math.Max(fireRateMult * 0.7 + avg * 0.45, avg);
            speed = Math.Max(speed, (avg - 1.0) * 0.45);
        }

        // Curva suave de segurança para não estourar números infinitos mantendo build absurdamente divertida
        dmgMult = Math.Clamp(dmgMult, 0.40, 4.20);
        fireRateMult = Math.Clamp(fireRateMult, 0.45, 3.20);
        shotSpeedMult = Math.Clamp(shotSpeedMult, 0.45, 2.20);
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
            Math.Clamp(extraShots, 0, 8),
            Math.Clamp(rangeBonus, 0, 6),
            Math.Clamp(sizeMult, 0.85, 2.3),
            mode,
            homing,
            piercing,
            bouncing,
            Math.Clamp(splitCount, 0, 8),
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
            string.Join(" | ", transList),
            shotSpeedMult,
            spectral,
            boomerang,
            techZero,
            hasBrimstone,
            hasKnife,
            hasTechX,
            hasSpiritSword,
            hasTechnology,
            hasLudovico,
            hasDrFetus,
            hasEpicFetus,
            hasIpecac,
            hasHaemo,
            hasLach,
            hasPop,
            hasFlatStone,
            hasMaw,
            hasMonstroLung,
            hasAlmondMilk,
            hasProptosis,
            hasLumpOfCoal,
            hasCrownOfLight,
            hasDeadEye,
            hasLibra,
            hasHiveMind,
            hasGnawedLeaf,
            hasPyromaniac,
            hasHostHat,
            hasMidas,
            hasPolyphemus,
            hasGuppyCollar,
            hasPolaroid,
            hasNegative,
            hasDryBaby,
            hasCelticCross,
            hasAries,
            creepKind,
            bombSynergy,
            orbContactDmg,
            periodicActives);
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
        for (var pi = 0; pi < _humanPlayerActors.Count; pi++)
        {
            var actor = _humanPlayerActors[pi];
            if (actor.Hp <= 0)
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

        // 2. Motor Físico 20 Hz completo do Porão (Projéteis sub-tile, C Section lento perseguidor + sinergias,
        //    Tech X, Mom's Knife bumerangue, Ludovico, Dr. Fetus, Epic Fetus, Creep, Moscas/Aranhas até 30, Orbitais e Ativos!)
        StepPoraoPhysicsAndEntities(content, outbox);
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

        // 0. Invulnerabilidade temporária (Book of Shadows / Polaroid / Celtic Cross / Vida Extra) OU Gnawed Leaf (estátua parado >= 1.5s)!
        var gnawedLeafStone = prof.HasGnawedLeaf && CurrentTick >= defender.PoraoLastActionTick + 30UL;
        if (CurrentTick < defender.PoraoInvulnerableUntilTick || gnawedLeafStone)
        {
            if (_grid.GetEntity(defender.EntityId) is { } invBody)
            {
                BroadcastToAoiPlayers(
                    invBody.Position,
                    new SkillCinematicVfxPacket("porao_manto_transformacoes", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, invBody.Position, invBody.Position, defender.EntityId, 1.9f, 6, 0f, gnawedLeafStone ? "#CBD5E1" : "#E0F2FE"),
                    outbox);
                BroadcastToAoiPlayers(
                    invBody.Position,
                    new CombatHitEventPacket(attacker.EntityId, defender.EntityId, invBody.Position, 0, IsHeal: false, IsCritical: false, (byte)DamageElement.Astral, defender.Hp, defender.MaxHp),
                    outbox);
            }
            return true;
        }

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

        // 2. Psy Fly / The Soul / Host Hat / Dry Baby / Orbitais Protetores: intercepta ataques à distância com flash visível!
        if ((prof.BlocksProjectiles || prof.HasHostHat || prof.HasDryBaby) && CurrentTick >= defender.NextPsyFlyBlockTick)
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
                if (prof.HasDryBaby)
                {
                    BroadcastToAoiPlayers(dBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, dBody.Position, dBody.Position, 0, 4.8f, 10, 0f, "#581C87"), outbox);
                    ApplyRadialSplashDamage(defender, dBody.Position, 4, Math.Max(20, defender.BaseAttackPower), DamageElement.Astral, outbox);
                }
                return true;
            }
        }

        // 3. Procs reativos ao sofrer dano (Polaroid, Negative, Celtic Cross)
        if (_grid.GetEntity(defender.EntityId) is { } hitBody)
        {
            var lowHp = defender.MaxHp > 0 && defender.Hp <= (int)(defender.MaxHp * 0.45);
            if ((prof.HasPolaroid && lowHp) || (prof.HasCelticCross && _rng.NextDouble01() < 0.28))
            {
                defender.PoraoInvulnerableUntilTick = Math.Max(defender.PoraoInvulnerableUntilTick, CurrentTick + 80UL);
                BroadcastToAoiPlayers(hitBody.Position, new SkillCinematicVfxPacket("porao_manto_transformacoes", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, hitBody.Position, hitBody.Position, defender.EntityId, 2.2f, 10), outbox);
            }
            if (prof.HasNegative && lowHp)
            {
                BroadcastToAoiPlayers(hitBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, hitBody.Position, hitBody.Position, 0, 5.0f, 10, 0f, "#3B0764"), outbox);
                ApplyRadialSplashDamage(defender, hitBody.Position, 4, Math.Max(24, (int)(defender.BaseAttackPower * 1.4)), DamageElement.Astral, outbox);
            }
        }

        return false;
    }

    /// <summary>
    /// Executa o ataque básico transformado em Lágrimas do Porão usando o Motor Físico 20 Hz Sub-Tile real:
    /// - C Section lança fetos espectrais lentos perseguidores que carregam sinergias (Brimstone, Faca, Espada, Tech, Explosão);
    /// - Tech X lança anéis físicos lentos atravessando inimigos (ou Anel Carmesim com Brimstone);
    /// - Mom's Knife / My Reflection fazem bumerangue real ida e volta;
    /// - Ludovico mantém orbe gigante controlável; Dr. Fetus lança bombas com pavio; Epic Fetus marca mira + míssil;
    /// - Rubber Cement quica em paredes; Tiny Planet/Saturnus orbitam; Haemolacria/Cricket/Parasite dividem em projéteis reais;
    /// - Familiares ofensivos disparam projéteis físicos em sincronia EXCLUSIVAMENTE quando o jogador ataca!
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

        attacker.PoraoLastActionTick = CurrentTick;

        var content = _contentStore.Current;
        var prof = ComputePoraoSynergyProfile(attacker, content);
        var baseDmg = (attacker.BaseAttackPower + attacker.EnergyArmorCoAttackBonus + prof.DamageFlat)
            * prof.DamageMultiplier
            * (0.88 + (_rng.NextDouble01() * 0.24));
        var tearDmg = Math.Max(8, (int)Math.Round(baseDmg));

        var tearColor = prof.HasTmTrainer || prof.GlitchRelicCount > 0
            ? (new[] { "#00FFAA", "#FF00AA", "#FACC15", "#38BDF8", "#FB7185" })[_rng.NextInt(0, 5)]
            : prof.TearColorHex;

        var elem = prof.TearMode switch
        {
            PoraoTearModeOverride.Ipecac => DamageElement.Corrosive,
            PoraoTearModeOverride.Brimstone or PoraoTearModeOverride.Revelation => DamageElement.Thermal,
            _ when prof.FreezeOnHit => DamageElement.Cryo,
            _ when prof.BurnOnHit => DamageElement.Thermal,
            _ when prof.PoisonOnHit => DamageElement.Corrosive,
            _ => DamageElement.Astral
        };

        var aimDx = (float)(tBody.Position.X - aBody.Position.X);
        var aimDy = (float)(tBody.Position.Y - aBody.Position.Y);
        var aimLen = MathF.Sqrt((aimDx * aimDx) + (aimDy * aimDy));
        if (aimLen < 0.001f) { aimDx = 0f; aimDy = 1f; }
        else { aimDx /= aimLen; aimDy /= aimLen; }
        var baseAng = MathF.Atan2(aimDy, aimDx);

        // Bônus Maw of the Void / Athame: emite anel negro expansivo ao redor do jogador enquanto ataca!
        if (prof.HasMawOfTheVoid && (CurrentTick % 40UL < 10UL))
        {
            BroadcastToAoiPlayers(
                aBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, aBody.Position, 0, 4.2f, 10, 0f, "#581C87"),
                outbox);
            ApplyRadialSplashDamage(attacker, aBody.Position, 2, Math.Max(8, (int)(tearDmg * 0.75)), DamageElement.Astral, outbox);
        }

        // 1. LUDOVICO TECHNIQUE: mantém 1 orbe gigante persistente guiado ao alvo (nunca cria duplicata, só atualiza!)
        if (prof.HasLudovico && !prof.HasCSection)
        {
            var existingLudo = _poraoProjectiles.FirstOrDefault(p => p.OwnerEntityId == attacker.EntityId && p.IsLudovico);
            if (existingLudo is null)
            {
                var ludo = CreatePoraoProjectileFromProfile(attacker, prof, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, aimDx, aimDy, tearDmg, elem, tearColor, isPrimaryTear: true);
                ludo.IsLudovico = true;
                ludo.VisualKind = prof.HasBrimstone ? PoraoPhysicsVisualKind.BrimstoneRing : PoraoPhysicsVisualKind.LudovicoOrb;
                ludo.Piercing = true;
                ludo.Spectral = true;
                ludo.Scale = Math.Clamp(ludo.Scale * 1.55f, 1.4f, 2.6f);
                ludo.HitRadiusTiles = Math.Clamp(0.85f * ludo.Scale, 0.9f, 2.0f);
                ludo.ExpiresAtTick = CurrentTick + 200UL;
                AddPoraoProjectileWithCap(ludo);
            }
            else
            {
                existingLudo.ExpiresAtTick = CurrentTick + 120UL;
            }
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, prof, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 2. EPIC FETUS: coloca mira vermelha física no chão perseguindo o alvo por 0.8s e derruba míssil do céu!
        if (prof.HasEpicFetus && !prof.HasCSection)
        {
            var ret = CreatePoraoProjectileFromProfile(attacker, prof, tBody.Position.X, tBody.Position.Y, tBody.Position.Z, 0f, 0f, tearDmg, DamageElement.Thermal, "#EF4444", isPrimaryTear: true);
            ret.IsEpicFetusReticle = true;
            ret.VisualKind = PoraoPhysicsVisualKind.EpicFetusReticle;
            ret.Vx = 0f;
            ret.Vy = 0f;
            ret.Scale = 1.6f;
            ret.ExpiresAtTick = CurrentTick + 16UL; // 0.8s marcando alvo -> míssil cai!
            AddPoraoProjectileWithCap(ret);
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, prof, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 3. BRIMSTONE / REVELATION / TECHNOLOGY (quando não sobrescrito por C Section, Tech X ou Haemolacria!):
        var totalShots = 1 + prof.ExtraProjectiles;
        if (!prof.HasCSection && !prof.HasTechX && !prof.HasHaemolacria &&
            prof.TearMode is PoraoTearModeOverride.Brimstone or PoraoTearModeOverride.Revelation or PoraoTearModeOverride.Technology)
        {
            // Sinergia icônica: Brimstone + Mom's Knife dispara rajada de 4 facas perfurantes!
            if (prof.HasMomsKnife)
            {
                for (var ki = 0; ki < 4; ki++)
                {
                    var spread = (ki - 1.5f) * 0.14f;
                    var ang = baseAng + spread;
                    var knife = CreatePoraoProjectileFromProfile(attacker, prof, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, MathF.Cos(ang), MathF.Sin(ang), (int)(tearDmg * 0.72), DamageElement.Physical, "#E11D48", isPrimaryTear: ki == 1);
                    knife.VisualKind = PoraoPhysicsVisualKind.MomsKnife;
                    knife.IsBoomerang = true;
                    knife.Piercing = true;
                    AddPoraoProjectileWithCap(knife);
                }
                ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, prof, tearDmg, elem, tearColor, outbox);
                return true;
            }

            var dx = Math.Sign(tBody.Position.X - aBody.Position.X);
            var dy = Math.Sign(tBody.Position.Y - aBody.Position.Y);
            if (dx == 0 && dy == 0) (dx, dy) = (0, 1);
            var len = Math.Clamp(7 + prof.RangeBonusSqm, 7, 12);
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
            // Homing Brimstone (Spoon Bender / Sacred Heart): feixe curva acertando inimigos próximos da linha!
            if (prof.Homing)
            {
                foreach (var nearId in _aoi.QueryViewport(tBody.Position, 3, 3))
                {
                    if (_actors.TryGetValue(nearId, out var na) && na.Hp > 0 && na.EntityId != attacker.EntityId && CanActorOffensivelyTarget(attacker, na) && !victims.Any(v => v.EntityId == na.EntityId))
                        victims.Add(na);
                }
            }

            var beamMult = 1.0 + ((totalShots - 1) * 0.35);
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
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, aBody.Position, endTile, 0, Math.Clamp(1.45f + ((totalShots - 1) * 0.25f), 1.45f, 2.6f), 10, beamRot, beamTint),
                outbox);

            foreach (var v in victims.Where(v => v.EntityId != attacker.EntityId && v.Hp > 0))
            {
                ApplyDamage(attacker, v, beamDmg, elem, outbox);
                if (_grid.GetEntity(v.EntityId) is { } vb)
                {
                    BroadcastToAoiPlayers(vb.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, vb.Position, vb.Position, 0, 1.35f, 6, 0f, beamTint), outbox);
                    if (prof.HasBlueFlies && _rng.NextDouble01() < 0.45)
                        SpawnPoraoSwarmMinion(attacker, vb.Position, isSpider: false, beamDmg, prof.HasHiveMind);
                    if (prof.HasSpiders && _rng.NextDouble01() < 0.38)
                        SpawnPoraoSwarmMinion(attacker, vb.Position, isSpider: true, beamDmg, prof.HasHiveMind);
                    ApplyPoraoOnHitSynergies(attacker, v, vb, beamDmg, prof.ExplosiveRadiusSqm, prof.ChainLightning, prof.HolyLightChance, prof.PoisonOnHit, prof.BurnOnHit, prof.FreezeOnHit, prof.FearOnHit, false, false, prof.HasTmTrainer || prof.GlitchRelicCount > 0, outbox);
                }
            }
            ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, prof, tearDmg, elem, tearColor, outbox);
            return true;
        }

        // 4. TODOS OS PROJÉTEIS FÍSICOS 20 Hz REAIS (Lágrimas, C Section, Tech X, Mom's Knife, Dr. Fetus, Ipecac, Haemolacria, Monstro's Lung, Pop!, Lachryphagy, Flat Stone, Death's Touch, Compound Fracture)!
        var shotCount = prof.HasMonstrosLung
            ? Math.Clamp(6 + prof.ExtraProjectiles, 6, 10)
            : Math.Clamp(totalShots, 1, 6);

        // Spirit Sword: adiciona também o corte giratório luminoso imediato em curta distância!
        if (prof.HasSpiritSword && !prof.HasCSection && aBody.Position.ChebyshevDistance2D(tBody.Position) <= 3)
        {
            BroadcastToAoiPlayers(
                tBody.Position,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_moms_knife", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, tBody.Position, 0, 2.0f, 7, baseAng, "#67E8F9"),
                outbox);
        }

        var sideX = -aimDy;
        var sideY = aimDx;
        for (var si = 0; si < shotCount; si++)
        {
            var frac = shotCount == 1 ? 0f : ((si / (float)(shotCount - 1)) - 0.5f) * 2f; // -1 .. +1
            var spreadAng = prof.HasMonstrosLung
                ? baseAng + (frac * 0.42f) + (float)((_rng.NextDouble01() - 0.5) * 0.14)
                : baseAng + (frac * (shotCount >= 4 ? 0.24f : 0.14f));
            var spawnOff = shotCount >= 2 ? frac * 0.28f : 0f;
            var sx = aBody.Position.X + (sideX * spawnOff);
            var sy = aBody.Position.Y + (sideY * spawnOff);

            var proj = CreatePoraoProjectileFromProfile(
                attacker, prof, sx, sy, aBody.Position.Z,
                MathF.Cos(spreadAng), MathF.Sin(spreadAng),
                tearDmg, elem, tearColor,
                isPrimaryTear: si == 0);

            if (prof.HasMonstrosLung)
            {
                var spdScale = 0.72f + (float)(_rng.NextDouble01() * 0.52);
                proj.Vx *= spdScale;
                proj.Vy *= spdScale;
            }
            AddPoraoProjectileWithCap(proj);
        }

        // Familiares ofensivos disparam projéteis físicos em sincronia EXCLUSIVAMENTE quando o jogador ataca!
        ExecuteSynchronizedPoraoFamiliarAttacks(attacker, aBody, target, tBody, content, prof, tearDmg, elem, tearColor, outbox);
        return true;
    }

    /// <summary>
    /// Familiares do Porão (Incubus, Twisted Pair, Lil Brimstone, Brother Bobby, Seraphim, Rotten Baby, etc.) atacam SOMENTE
    /// em sincronia com o ataque do jogador — nunca de forma autônoma!
    /// Incubus e Twisted Pair disparam cópias FÍSICAS REAIS das suas lágrimas/sinergias (inclusive fetos C Section e anéis Tech X!).
    /// </summary>
    private void ExecuteSynchronizedPoraoFamiliarAttacks(
        LiveActorState attacker,
        SpatialEntityBody aBody,
        LiveActorState primaryTarget,
        SpatialEntityBody primaryTargetBody,
        ImmutableWorldContent content,
        PoraoTearSynergyProfile prof,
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
            GridDirection.North => (0f, -1f),
            GridDirection.South => (0f, 1f),
            GridDirection.East => (1f, 0f),
            GridDirection.West => (-1f, 0f),
            _ => (0f, 1f)
        };
        var sideX = -fy;
        var sideY = fx;

        for (var i = 0; i < offensiveFamiliars.Count; i++)
        {
            if (primaryTarget.Hp <= 0)
                break;

            var f = offensiveFamiliars[i];
            var kind = (PoraoFamiliarKind)f.FamiliarKind;
            var offsetSign = (i % 2 == 0) ? -1f : 1f;
            var ox = kind == PoraoFamiliarKind.TwistedPair
                ? aBody.Position.X + (sideX * 0.65f * offsetSign)
                : aBody.Position.X - (fx * 0.68f) + (sideX * 0.50f * (i == 0 ? 0f : offsetSign));
            var oy = kind == PoraoFamiliarKind.TwistedPair
                ? aBody.Position.Y + (sideY * 0.65f * offsetSign)
                : aBody.Position.Y - (fy * 0.68f) + (sideY * 0.50f * (i == 0 ? 0f : offsetSign));
            var originTile = new TileCoord((int)MathF.Round(ox), (int)MathF.Round(oy), aBody.Position.Z);

            var dx = primaryTargetBody.Position.X - ox;
            var dy = primaryTargetBody.Position.Y - oy;
            var rot = MathF.Atan2(dy, dx);

            if (kind == PoraoFamiliarKind.BrimstoneBuddy)
            {
                var famDmg = Math.Max(6, (int)Math.Round(playerTearDmg * 0.45));
                BroadcastToAoiPlayers(
                    originTile,
                    new SkillCinematicVfxPacket("porao_familiares", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, originTile, primaryTargetBody.Position, 0, 1.15f, 8, rot, "#E11D48"),
                    outbox);
                ApplyDamage(attacker, primaryTarget, famDmg, DamageElement.Thermal, outbox);
            }
            else if (kind is PoraoFamiliarKind.Incubus or PoraoFamiliarKind.TwistedPair)
            {
                // Incubus e Twisted Pair copiam integralmente as suas lágrimas/sinergias físicas (C Section, Tech X, Knife, Dr. Fetus, etc.)!
                var copyDmg = Math.Max(6, (int)Math.Round(playerTearDmg * (kind == PoraoFamiliarKind.Incubus ? 0.68 : 0.42)));
                var famProj = CreatePoraoProjectileFromProfile(attacker, prof, ox, oy, aBody.Position.Z, dx, dy, copyDmg, elem, tearColor, isPrimaryTear: false, splitGen: 0);
                famProj.Scale = Math.Clamp(famProj.Scale * 0.85f, 0.65f, 1.9f);
                AddPoraoProjectileWithCap(famProj);
            }
            else
            {
                // Rotten Baby / Sissy Longlegs geram moscas/aranhas vivas ao atacar; outros familiares atiram lágrimas físicas!
                if (content.PoraoRelics.TryGetValue(f.RelicId, out var rDef) && (rDef.GrantsBlueFliesOnHit || rDef.GrantsSpidersOnHit))
                {
                    SpawnPoraoSwarmMinion(attacker, originTile, isSpider: !rDef.GrantsBlueFliesOnHit, playerTearDmg, prof.HasHiveMind);
                }
                else
                {
                    var famDmg = Math.Max(5, (int)Math.Round(playerTearDmg * 0.32));
                    var famProj = CreatePoraoProjectileFromProfile(attacker, prof, ox, oy, aBody.Position.Z, dx, dy, famDmg, elem, "#93C5FD", isPrimaryTear: false, splitGen: 1);
                    famProj.VisualKind = PoraoPhysicsVisualKind.Tear;
                    famProj.IsCSectionFetus = false;
                    famProj.IsDrFetusBomb = false;
                    famProj.IsTechXRing = false;
                    famProj.Scale = 0.82f;
                    AddPoraoProjectileWithCap(famProj);
                }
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

        // TMTRAINER: surtos caóticos procedurais reais de Isaac (Brimstone em cruz, 2 moscas azuis, bomba física, feto C Section, cura ou atordoamento!)
        if (tmTrainerGlitch && _rng.NextDouble01() < 0.30)
        {
            var roll = _rng.NextInt(0, 6);
            var glitchAnchor = roll == 1 ? attackerPos : targetBody.Position;
            BroadcastToAoiPlayers(
                glitchAnchor,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tmtrainer_glitch", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, glitchAnchor, glitchAnchor, 0, 2.0f, 9),
                outbox);
            switch (roll)
            {
                case 0:
                    FireCardinalBrimstoneCross(attacker, targetBody.Position, Math.Max(10, (int)Math.Round(baseHitDmg * 0.72)), outbox);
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
                case 3:
                    for (var fi = 0; fi < 2; fi++)
                        SpawnPoraoSwarmMinion(attacker, targetBody.Position, isSpider: fi == 1, baseHitDmg, hiveMind: false);
                    break;
                case 4:
                    DetonatePoraoBomb(attacker, targetBody.Position, Math.Max(10, (int)Math.Round(baseHitDmg * 0.75)), 2, PoraoBombSynergy.SadBombs, outbox);
                    break;
                default:
                    if (target.Hp > 0)
                        ApplyDamage(attacker, target, Math.Max(8, (int)Math.Round(baseHitDmg * 0.65)), DamageElement.Voltaic, outbox);
                    break;
            }
        }
    }
}
