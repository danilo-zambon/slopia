using System.Text.Json.Serialization;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.World.ClassWorldMechanics;

[Flags]
public enum WorldRadarFlags : int
{
    None = 0,
    Chests = 1 << 0,
    Traps = 1 << 1,
    RareMobs = 1 << 2,
    Bosses = 1 << 3,
    ThroughWalls = 1 << 4,
    AdjacentZ = 1 << 5,
    Weaknesses = 1 << 6,
    PartyMembers = 1 << 7
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FieldAbilityEffectKind : byte
{
    Dash = 0,
    Blink = 1,
    Stealth = 2,
    Consecrate = 3,
    VanguardWard = 4,
    PlaceWorldTrap = 5,
    ShadowAnchorSwap = 6,
    ChronoAnchorRewind = 7,
    MountSprint = 8,
    IlluminateSubsoil = 9,
    AuraStep = 10,
    SpatialSwap = 11,
    CampfireRest = 12,
    ScoutCone = 13,
    SmokeBomb = 14,
    GuideTotem = 15,
    IllusionDecoy = 16,
    KunaiTeleport = 17,
    IntimidateRoar = 18,
    ConquerorWave = 19,
    FieldTransmute = 20,
    SpiritualFlash = 21,
    DragonLeap = 22,
    AstralInteract = 23,
    InstantTransmission = 24,
    DispelField = 25,
    ChainsawRush = 26,
    DrawDestinyCard = 27,
    WitcherMeditate = 28,
    ShadowDash = 29,
    AshBonfire = 30,
    GrappleHook = 31,
    DeployTurret = 32,
    SeismicLeap = 33,
    TelekineticPush = 34,
    SpiralDrill = 35
}

public sealed record RadarPingDto(int X, int Y, int Z, string Kind, string Label);

public sealed class WorldPassiveModifiers
{
    public int MoveCooldownDelta { get; set; }
    public bool IgnoreDiagonalPenalty { get; set; }
    public bool CanWalkWater { get; set; }
    public bool CanWalkLava { get; set; }
    public bool TrapImmunity { get; set; }
    public double AggroRadiusMultiplier { get; set; } = 1.0;
    public WorldRadarFlags RadarFlags { get; set; }
    public int RadarRadius { get; set; }
    public double ShopDiscountPercent { get; set; }
    public double ExtraGoldPercent { get; set; }
    public double LootRarityBonus { get; set; }
    public bool BypassChestGuards { get; set; }
    public bool PreventExtraMobPull { get; set; }
    public int InitialBattleAtbBonus { get; set; }
    public double FleeBonusChance { get; set; }
    public bool RemoteWaystoneFree { get; set; }
    public double DeathPenaltyReduction { get; set; }
    public bool OverworldPartyRegenBonus { get; set; }
    public int InteractRangeBonus { get; set; }
    public bool InstantIdentifyRare { get; set; }
    public bool KeepDeathRecoveryGhost { get; set; }
    public int ExtraTrapYieldGold { get; set; }
    public bool ClearSubsoilVignette { get; set; }
    public double PostBattleHealPercent { get; set; }

    /// <summary>
    /// Combina passivas de Classe de Nascença + Especializada + nós OverworldSkillMod da árvore,
    /// aplicando tetos seguros anti-exploit (sem quebrar economia ou movimentação).
    /// </summary>
    public static WorldPassiveModifiers Combine(
        WorldPassiveModifiers a,
        WorldPassiveModifiers b,
        IReadOnlyDictionary<WorldSkillModKind, double>? treeWorldMods = null)
    {
        var combined = new WorldPassiveModifiers
        {
            MoveCooldownDelta = Math.Max(-1, a.MoveCooldownDelta + b.MoveCooldownDelta),
            IgnoreDiagonalPenalty = a.IgnoreDiagonalPenalty || b.IgnoreDiagonalPenalty,
            CanWalkWater = a.CanWalkWater || b.CanWalkWater,
            CanWalkLava = a.CanWalkLava || b.CanWalkLava,
            TrapImmunity = a.TrapImmunity || b.TrapImmunity,
            AggroRadiusMultiplier = Math.Clamp(a.AggroRadiusMultiplier * b.AggroRadiusMultiplier, 0.45, 1.0),
            RadarFlags = a.RadarFlags | b.RadarFlags,
            RadarRadius = Math.Min(28, Math.Max(a.RadarRadius, b.RadarRadius)),
            ShopDiscountPercent = Math.Min(0.25, a.ShopDiscountPercent + b.ShopDiscountPercent),
            ExtraGoldPercent = Math.Min(0.40, a.ExtraGoldPercent + b.ExtraGoldPercent),
            LootRarityBonus = Math.Min(0.25, a.LootRarityBonus + b.LootRarityBonus),
            BypassChestGuards = a.BypassChestGuards || b.BypassChestGuards,
            PreventExtraMobPull = a.PreventExtraMobPull || b.PreventExtraMobPull,
            InitialBattleAtbBonus = Math.Min(450, a.InitialBattleAtbBonus + b.InitialBattleAtbBonus),
            FleeBonusChance = Math.Min(0.40, a.FleeBonusChance + b.FleeBonusChance),
            RemoteWaystoneFree = a.RemoteWaystoneFree || b.RemoteWaystoneFree,
            DeathPenaltyReduction = Math.Min(0.60, a.DeathPenaltyReduction + b.DeathPenaltyReduction),
            OverworldPartyRegenBonus = a.OverworldPartyRegenBonus || b.OverworldPartyRegenBonus,
            InteractRangeBonus = Math.Min(4, Math.Max(a.InteractRangeBonus, b.InteractRangeBonus)),
            InstantIdentifyRare = a.InstantIdentifyRare || b.InstantIdentifyRare,
            KeepDeathRecoveryGhost = a.KeepDeathRecoveryGhost || b.KeepDeathRecoveryGhost,
            ExtraTrapYieldGold = Math.Min(150, a.ExtraTrapYieldGold + b.ExtraTrapYieldGold),
            ClearSubsoilVignette = a.ClearSubsoilVignette || b.ClearSubsoilVignette,
            PostBattleHealPercent = Math.Min(0.35, a.PostBattleHealPercent + b.PostBattleHealPercent)
        };

        if (treeWorldMods is not null)
        {
            if (treeWorldMods.TryGetValue(WorldSkillModKind.StealthAggroReduction, out var stealth))
                combined.AggroRadiusMultiplier = Math.Clamp(combined.AggroRadiusMultiplier * (1.0 - stealth), 0.45, 1.0);
            if (treeWorldMods.TryGetValue(WorldSkillModKind.RadarRangeBonus, out var rad))
                combined.RadarRadius = Math.Min(30, combined.RadarRadius + (int)Math.Round(rad));
            if (treeWorldMods.TryGetValue(WorldSkillModKind.ShopDiscountBonus, out var disc))
                combined.ShopDiscountPercent = Math.Min(0.25, combined.ShopDiscountPercent + disc);
            if (treeWorldMods.TryGetValue(WorldSkillModKind.LootGoldBonus, out var gold))
                combined.ExtraGoldPercent = Math.Min(0.45, combined.ExtraGoldPercent + gold);
            if (treeWorldMods.TryGetValue(WorldSkillModKind.AmbushAtbBonus, out var atb))
                combined.InitialBattleAtbBonus = Math.Min(500, combined.InitialBattleAtbBonus + (int)Math.Round(atb));
            if (treeWorldMods.TryGetValue(WorldSkillModKind.DeathPenaltyReduction, out var death))
                combined.DeathPenaltyReduction = Math.Min(0.65, combined.DeathPenaltyReduction + death);
            if (treeWorldMods.TryGetValue(WorldSkillModKind.InteractRangeBonus, out var range))
                combined.InteractRangeBonus = Math.Min(5, combined.InteractRangeBonus + (int)Math.Round(range));
        }

        return combined;
    }
}

public sealed record WorldMechanicContext(
    int PlayerLevel,
    int X,
    int Y,
    int Z,
    BiomeType CurrentBiome,
    bool IsSafeTown,
    bool IsInParty,
    int CapturedCompanionsCount);

public sealed record WorldFieldActionContext(
    string PlayerId,
    int PlayerLevel,
    int X,
    int Y,
    int Z,
    int DirX,
    int DirY,
    BiomeType CurrentBiome,
    bool IsSafeTown,
    bool HasSavedAnchor,
    int AnchorX,
    int AnchorY,
    int AnchorZ,
    int RandomSeed);

public sealed record FieldAbilityResult(
    bool Success,
    FieldAbilityEffectKind EffectKind,
    string Message,
    int DashDistance = 0,
    bool IgnoreObstaclesDuringDash = false,
    int StealthTicks = 0,
    int SpeedBuffTicks = 0,
    int PreBattleShield = 0,
    int PreBattleAtbBonus = 0,
    int HealHpPercent = 0,
    int RestoreMpPercent = 0,
    bool HealParty = false,
    bool SaveOrToggleAnchor = false,
    bool DropAggroInRadius = false,
    int AggroRadiusEffect = 0,
    int PushMonstersDistance = 0,
    bool StunWeakMonstersInRadius = false,
    bool PlantOverworldTrap = false,
    bool DeploySupportTurret = false,
    bool PlaceAshBonfire = false,
    bool TransmuteCommonItem = false,
    bool TeleportToPartyMate = false,
    bool ClearFieldHazards = false,
    bool InteractRanged = false,
    int RadarRevealRadius = 0,
    WorldRadarFlags RadarRevealFlags = WorldRadarFlags.None);

/// <summary>
/// 3ª Mecânica Única de cada uma das 36 classes: altera diretamente a gameplay fora de combate
/// (exploração, movimento, furtividade, radar, economia, interação, armadilhas, viagem e preparação).
/// </summary>
public interface IWorldClassMechanic
{
    string ClassId { get; }
    string PassiveName { get; }
    string PassiveDescription { get; }
    string FieldAbilityName { get; }
    string FieldAbilityDescription { get; }
    int FieldCooldownTicks { get; } // Ticks a 20 Hz

    WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx);
    FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx);
}
