using System.Text.Json.Serialization;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Sprites;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpriteDomain : byte
{
    Skill = 0,
    Item = 1,
    Npc = 2,
    Enemy = 3,
    WorldElement = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemSpriteArchetype : byte
{
    Sword = 0,
    Greatsword = 1,
    Dagger = 2,
    Axe = 3,
    Staff = 4,
    Bow = 5,
    Spear = 6,
    Mace = 7,
    Grimoire = 8,
    Scythe = 9,
    Katana = 10,
    Gauntlets = 11,
    Instrument = 12,
    Shield = 13,
    OffhandFocus = 14,
    Helmet = 15,
    Armor = 16,
    Pants = 17,
    Boots = 18,
    Ring = 19,
    Amulet = 20,
    PotionHp = 21,
    PotionMp = 22,
    Elixir = 23,
    ProtectionAmulet = 24
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NpcSpriteArchetype : byte
{
    Merchant = 0,
    Blacksmith = 1,
    GuardCaptain = 2,
    QuestGuide = 3,
    DistressedTraveler = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EnemySpriteArchetype : byte
{
    Goblin = 0,
    SlimeGreen = 1,
    SlimeSnow = 2,
    SlimeMagma = 3,
    SlimeMushroom = 4,
    SlimeCrystal = 5,
    SlimeSakura = 6,
    Wolf = 7,
    WolfFrost = 8,
    Lion = 9,
    Kitsune = 10,
    Bandit = 11,
    Samurai = 12,
    Knight = 13,
    Skeleton = 14,
    Vampire = 15,
    Spider = 16,
    SpiderLava = 17,
    SpiderIce = 18,
    Bat = 19,
    Dragon = 20,
    Phoenix = 21,
    Demon = 22,
    Gargoyle = 23,
    Hydra = 24,
    Serpent = 25,
    Ent = 26,
    Mushroom = 27,
    Plant = 28,
    Golem = 29,
    Yeti = 30,
    FireBeast = 31,
    Elemental = 32,
    Specter = 33,
    Cosmic = 34,
    Peaceful = 35,
    SummonAlly = 36,
    DungeonBoss = 37,
    RaidBoss = 38
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldElementSpriteArchetype : byte
{
    StoneWall = 0,
    WoodWall = 1,
    CaveWall = 2,
    Cliff = 3,
    Mountain = 4,
    Palisade = 5,
    Door = 6,
    TreeOak = 7,
    TreePine = 8,
    TreeCherry = 9,
    TreePalm = 10,
    TreeDead = 11,
    TreeMushroom = 12,
    Campfire = 13,
    Fountain = 14,
    Waystone = 15,
    TreasureChest = 16,
    Crystal = 17,
    Monument = 18,
    Altar = 19,
    EnemyBanner = 20,
    DungeonPortal = 21,
    CorpseRibcage = 22,
    BattleSwords = 23,
    EventBeacon = 24,
    HeroKnight = 25,
    HeroPaladin = 26,
    HeroMage = 27,
    HeroRanger = 28,
    HeroRogue = 29,
    HeroSamurai = 30,
    HeroNecromancer = 31,
    HeroBard = 32,
    HeroDruid = 33,
    HeroMonk = 34,
    GroundTile = 35
}

/// <summary>
/// Planta unificada de sprite para qualquer elemento do jogo (Itens, NPCs, Inimigos e Elementos do Mundo),
/// auditada automaticamente pela IA de Coerência de Sprites sempre que uma nova sprite é gerada.
/// </summary>
public sealed record GameSpriteBlueprint(
    int VisualSeed,
    SpriteDomain Domain,
    string Archetype,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    string OutlineColorHex,
    string StyleTag,
    double Scale = 1.0,
    int FrameCount = 4,
    bool HasAura = false,
    int GenerationAttempt = 1,
    bool VerifiedByAi = false,
    double CoherenceScore = 1.0,
    string? AuditSummary = null);

/// <summary>
/// Contexto descritivo completo do elemento cuja sprite está sendo analisada pela IA de Coerência.
/// </summary>
public sealed record SpriteAuditSubject(
    string SubjectKey,
    SpriteDomain Domain,
    string Name,
    string Description,
    Dictionary<string, string> Metadata);

/// <summary>
/// Veredito emitido pela IA de Coerência de Sprites ao analisar uma sprite gerada.
/// Quando IsCoherent == false, fornece correções concretas para regeneração automática.
/// </summary>
public sealed record SpriteCoherenceVerdict(
    bool IsCoherent,
    double Score,
    List<string> Issues,
    string? SuggestedArchetype = null,
    string? SuggestedMotion = null,
    string? SuggestedParticleStyle = null,
    string? SuggestedPrimaryColorHex = null,
    string? SuggestedSecondaryColorHex = null,
    string? SuggestedAccentColorHex = null,
    string? SuggestedStyleTag = null,
    string Reasoning = "",
    bool EvaluatedByLlm = false);

/// <summary>
/// Resultado completo do ciclo Gerar -> Analisar IA -> (Regenerar se incoerente -> Reanalisar IA).
/// </summary>
public sealed record SpriteAuditResult<TBlueprint>(
    TBlueprint FinalBlueprint,
    bool WasRegenerated,
    int RegenerationCount,
    int TotalAnalysesPerformed,
    SpriteCoherenceVerdict FinalVerdict,
    List<SpriteCoherenceVerdict> AuditHistory);

public sealed record SpriteAuditLogEntry(
    DateTimeOffset TimestampUtc,
    string SubjectKey,
    SpriteDomain Domain,
    string EntityName,
    bool PassedFirstTry,
    int RegenerationCount,
    int TotalAnalyses,
    double FinalScore,
    bool EvaluatedByLlm,
    string FinalArchetype,
    string Summary);

public static class SpriteArchetypeCatalog
{
    public static IReadOnlyList<string> GetValidArchetypes(SpriteDomain domain) => domain switch
    {
        SpriteDomain.Skill => Enum.GetNames<SkillVisualArchetype>(),
        SpriteDomain.Item => Enum.GetNames<ItemSpriteArchetype>(),
        SpriteDomain.Npc => Enum.GetNames<NpcSpriteArchetype>(),
        SpriteDomain.Enemy => Enum.GetNames<EnemySpriteArchetype>(),
        SpriteDomain.WorldElement => Enum.GetNames<WorldElementSpriteArchetype>(),
        _ => []
    };

    public static bool IsValidArchetype(SpriteDomain domain, string? archetype)
    {
        if (string.IsNullOrWhiteSpace(archetype))
            return false;

        return domain switch
        {
            SpriteDomain.Skill => Enum.TryParse<SkillVisualArchetype>(archetype, ignoreCase: true, out _),
            SpriteDomain.Item => Enum.TryParse<ItemSpriteArchetype>(archetype, ignoreCase: true, out _),
            SpriteDomain.Npc => Enum.TryParse<NpcSpriteArchetype>(archetype, ignoreCase: true, out _),
            SpriteDomain.Enemy => Enum.TryParse<EnemySpriteArchetype>(archetype, ignoreCase: true, out _),
            SpriteDomain.WorldElement => Enum.TryParse<WorldElementSpriteArchetype>(archetype, ignoreCase: true, out _),
            _ => false
        };
    }
}
