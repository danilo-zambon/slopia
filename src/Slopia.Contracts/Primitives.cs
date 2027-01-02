using System.Text.Json.Serialization;

namespace Slopia.Contracts;

/// <summary>
/// Coordenada discreta 3D estilo Tibia (sqm X, Y e andar vertical Z = -3..+2).
/// </summary>
public readonly record struct TileCoord(int X, int Y, sbyte Z)
{
    public int ChebyshevDistance2D(TileCoord other) =>
        (int)Math.Min(int.MaxValue, Math.Max(Math.Abs((long)X - other.X), Math.Abs((long)Y - other.Y)));

    public bool IsSameFloor(TileCoord other) => Z == other.Z;
}

/// <summary>
/// Tipos de terreno base enviados na viewport do mapa (renderizados no cliente a partir de PixelArt/, otsp e world_supplements).
/// Os IDs 0..13 são mantidos inalterados para compatibilidade retroativa integral.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TerrainTileKind : byte
{
    Grass = 0,
    TownStone = 1,
    Road = 2,
    Sand = 3,
    Water = 4,
    StoneWall = 5,
    WoodFloor = 6,
    DungeonFloor = 7,
    StairsDown = 8,
    StairsUp = 9,
    Lava = 10,
    TreeBlocked = 11,
    TeleportPortal = 12,
    ShopCounter = 13,
    Dirt = 14,
    DarkGrass = 15,
    JungleGrass = 16,
    SwampMud = 17,
    SwampWater = 18,
    Snow = 19,
    Ice = 20,
    MountainRock = 21,
    VolcanicRock = 22,
    AshGround = 23,
    DeadEarth = 24,
    CaveFloor = 25,
    CobbleRoad = 26,
    BridgeWood = 27,
    BridgeStone = 28,
    RampNorth = 29,
    RampEast = 30,
    RampSouth = 31,
    RampWest = 32,
    CaveHoleDown = 33,
    RopeSpotUp = 34,
    ClosedDoor = 35,
    OpenDoor = 36,
    Waterfall = 37,
    MagicWall = 38
}

/// <summary>
/// Os 10 biomas geográficos plausíveis do mundo v2.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BiomeKind : byte
{
    Fields = 0,
    Forest = 1,
    Swamp = 2,
    Desert = 3,
    Mountains = 4,
    Snow = 5,
    Jungle = 6,
    CoastAndIslands = 7,
    VolcanicLands = 8,
    DeadLands = 9
}

/// <summary>
/// Eixo de recompensa de uma hunt loopável (maioria em 1 eixo; no máximo 5% em 2 eixos; proibido nos 3).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HuntRewardFocusKind : byte
{
    Xp = 0,
    Gold = 1,
    Loot = 2,
    XpAndGold = 3,
    XpAndLoot = 4,
    GoldAndLoot = 5
}

/// <summary>
/// Objetos causais, estruturas modulares, pistas de segredo e fontes animadas sobre o piso.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TilePropKind : byte
{
    None = 0,
    TemperateTree = 1,
    PineTree = 2,
    SnowPineTree = 3,
    JungleTree = 4,
    PalmTree = 5,
    DeadTree = 6,
    SwampTree = 7,
    Bush = 8,
    SwayingReeds = 9,
    Cactus = 10,
    Boulder = 11,
    TalusRocks = 12,
    BonePile = 13,
    SkullTotem = 14,
    CampfireLit = 15,
    CampfireUnlit = 16,
    WallTorch = 17,
    FlameLamppost = 18,
    Signpost = 19,
    Milestone = 20,
    WoodFence = 21,
    RuinedPillar = 22,
    TreasureChest = 23,
    LeverOff = 24,
    LeverOn = 25,
    ShovelMound = 26,
    CrackedTrapWarning = 27,
    SpikeTrapAnimated = 28,
    FireVentTrapAnimated = 29,
    WoodWall = 30,
    SandstoneWall = 31,
    SnowStoneWall = 32,
    RoofTile = 33,
    BoatHull = 34,
    LandmarkMonument = 35,
    DungeonShortcutPortal = 36,
    SewerGrateDown = 37,
    LadderUp = 38,
    Crate = 39,
    Barrel = 40,
    IndoorTable = 41,
    IndoorBed = 42,
    DepotLocker = 43,
    IndoorChair = 44,
    Waystone = 45
}

[Flags]
public enum TileSemanticFlags : ushort
{
    None = 0,
    HandLocked = 1 << 0,
    InsideStructure = 1 << 1,
    RoadCorridor = 1 << 2,
    BridgeSpan = 1 << 3,
    SafeRestPocket = 1 << 4,
    HuntMainLoop = 1 << 5,
    HuntRiskVariant = 1 << 6,
    SecretClue = 1 << 7,
    MountainMassif = 1 << 8,
    RoofCovered = 1 << 9,
    StarterSafeRegion = 1 << 10,
    ShortcutLocked = 1 << 11,
    WaystoneAnchor = 1 << 12
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SimulatedNpcArchetype : byte
{
    Hunter = 0,
    WanderingMerchant = 1,
    HostileRenegade = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SimulatedNpcPersonality : byte
{
    Cautious = 0,
    Greedy = 1,
    Aggressive = 2,
    Helpful = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldDynamicEventKind : byte
{
    CityDefenseRaid = 0,
    WorldCoopTitan = 1,
    EphemeralClueTreasure = 2,
    EscortedMerchantCaravan = 3
}

/// <summary>
/// 8 direções discretas de movimento e mira no grid 2D.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GridDirection : byte
{
    North = 0,
    East = 1,
    South = 2,
    West = 3,
    NorthEast = 4,
    SouthEast = 5,
    SouthWest = 6,
    NorthWest = 7
}

public static class GridDirectionExtensions
{
    public static (int Dx, int Dy) ToDelta(this GridDirection dir) => dir switch
    {
        GridDirection.North => (0, -1),
        GridDirection.East => (1, 0),
        GridDirection.South => (0, 1),
        GridDirection.West => (-1, 0),
        GridDirection.NorthEast => (1, -1),
        GridDirection.SouthEast => (1, 1),
        GridDirection.SouthWest => (-1, 1),
        GridDirection.NorthWest => (-1, -1),
        _ => (0, 1)
    };

    public static bool IsDiagonal(this GridDirection dir) =>
        dir is GridDirection.NorthEast or GridDirection.SouthEast or GridDirection.SouthWest or GridDirection.NorthWest;

    public static GridDirection ToCardinalFacing(this GridDirection dir, GridDirection fallback = GridDirection.South) => dir switch
    {
        GridDirection.North or GridDirection.East or GridDirection.South or GridDirection.West => dir,
        GridDirection.NorthEast or GridDirection.SouthEast => GridDirection.East,
        GridDirection.NorthWest or GridDirection.SouthWest => GridDirection.West,
        _ => fallback
    };

    public static GridDirection FromVector(int dx, int dy, GridDirection fallback = GridDirection.South)
    {
        if (dx == 0 && dy == 0)
            return fallback;

        if (Math.Abs(dx) >= Math.Abs(dy))
            return dx > 0 ? GridDirection.East : GridDirection.West;

        return dy > 0 ? GridDirection.South : GridDirection.North;
    }
}

/// <summary>
/// Graus de poder e raridade de obtenção (substituindo nivelamento linear por faixas controladas em dados).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PowerGrade : byte
{
    Grade4 = 0,
    Grade3 = 1,
    Grade2 = 2,
    Grade1 = 3,
    SemiSpecial = 4,
    SpecialGrade = 5,
    Anomaly = 6
}

/// <summary>
/// Raridade de itens e equipamentos (define sorteio de quantidade e faixa de poder das skills exclusivas de item).
/// Comum/Incomum: 0 | Raro: 0..1 (moderado) | Épico: 1..2 (alto) | Lendário: 1..3 (muito alto).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemRarity : byte
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4
}

/// <summary>
/// Escopo estrito de uma skill: skills de árvore jamais aparecem em itens e skills de item jamais aparecem em árvores.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillScope : byte
{
    Tree = 0,
    Item = 1,
    Monster = 2
}

/// <summary>
/// Origem nata do personagem sorteada deterministicamente na criação:
/// Comum 80%, Clã 14%, Receptáculo 4%, Restrição Celeste 2%.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CharacterOriginKind : byte
{
    Common = 0,
    Clan = 1,
    Vessel = 2,
    CelestialRestriction = 3
}

/// <summary>
/// Categorias formais de Votos Vinculantes (com orçamento, slots e penalidade por quebra).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BindingVowCategory : byte
{
    Action = 0,
    Condition = 1,
    Time = 2,
    Information = 3,
    Cost = 4
}

/// <summary>
/// Contramedidas defensivas contra acerto garantido de Expansões de Domínio.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DomainCountermeasureKind : byte
{
    None = 0,
    SimpleDomain = 1,
    HollowBasket = 2,
    FallingBlossom = 3
}

/// <summary>
/// Destino escolhido ao derrotar uma Maldição: Exorcismo ou Absorção (com limite e perda definitiva).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CurseDispositionKind : byte
{
    Exorcise = 0,
    Absorb = 1
}

/// <summary>
/// Escopo permitido para áreas isoladas ("Véus"): exclusivamente Raids e Exames de Promoção.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VeilScopeKind : byte
{
    Raid = 0,
    PromotionExam = 1
}

/// <summary>
/// Formas geométricas de seleção de alvo no combate em tempo real estilo Tibia.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpatialTargetingMode : byte
{
    Self = 0,
    TargetLock = 1,
    DirectionalMask = 2,
    CenteredMask = 3,
    CrosshairTileMask = 4,
    LinearProjectile = 5,
    SpatialDomain = 6,
    GroundTrap = 7
}

/// <summary>
/// Arquétipo procedural exclusivo para efeitos visuais (VFX) de habilidades
/// (renderizado 100% pelo sintetizador próprio, sem usar sprites de efeitos de PixelArt/otsp).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProceduralVfxArchetype : byte
{
    SlashArc = 0,
    PiercingLance = 1,
    EnergyBeam = 2,
    ExpandingWave = 3,
    RunicSeal = 4,
    LightningChain = 5,
    GravityVortex = 6,
    FlameBurst = 7,
    CrystalShards = 8,
    ShadowTendrils = 9,
    AuraPulse = 10,
    DomainBarrier = 11
}

/// <summary>
/// Posturas de luta em tempo real estilo Tibia (ofensivo, equilibrado, defensivo).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FightStance : byte
{
    Balanced = 0,
    Offensive = 1,
    Defensive = 2
}

/// <summary>
/// Modos de perseguição em tempo real estilo Tibia (ficar parado ou perseguir alvo travado).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChaseMode : byte
{
    Stand = 0,
    Chase = 1
}

/// <summary>
/// Slots de equipamento estilo Tibia (9 slots de equipamento + consumível).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentSlotKind : byte
{
    MainHand = 0,
    OffHand = 1,
    Helmet = 2,
    Armor = 3,
    Pants = 4,
    Boots = 5,
    Ring1 = 6,
    Ring2 = 7,
    Amulet = 8,
    Consumable = 9
}

/// <summary>
/// Forma de mira ao utilizar itens consumíveis, poções e runas.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemUsageTargetKind : byte
{
    None = 0,
    Self = 1,
    TargetActor = 2,
    TargetTile = 3
}

/// <summary>
/// Operações em tempo real de gerenciamento de Grupo (Party) com XP compartilhada.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PartyActionKind : byte
{
    Invite = 0,
    Accept = 1,
    Leave = 2
}

/// <summary>
/// Marcação autoritativa de agressor em PvP estilo Tibia (atrás de feature flag).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PvpAggressorMark : byte
{
    None = 0,
    Aggressor = 1,
    SerialAggressor = 2
}

/// <summary>
/// Contexto de resolução de efeitos para regras próprias de PvE, PvP, Bosses e Raids.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CombatContextKind : byte
{
    PveNormal = 0,
    Pvp = 1,
    Boss = 2,
    Raid = 3
}

/// <summary>
/// Gatilhos determinísticos de ativação de habilidades componíveis (P01).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillTriggerKind : byte
{
    OnManualCast = 0,
    OnHitDealt = 1,
    OnDamageTaken = 2,
    OnFatalDamage = 3,
    OnKill = 4,
    OnStepMoved = 5,
    OnPeriodicTick = 6,
    OnLowVitals = 7,
    OnComboStep = 8,
    OnGazeAligned = 9,
    OnTargetAction = 10,
    OnEnvironmentState = 11,
    BeforeIncomingHit = 12,
    BeforeEnemyEffectCommit = 13,
    OnSurvivedDirectSkillHit = 14,
    BeforeAllyFatalOrCriticalHit = 15,
    OnParrySuccess = 16
}

/// <summary>
/// Ações observadas em um alvo marcado para disparo reativo (P01).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WatchedTargetActionKind : byte
{
    None = 0,
    Attack = 1,
    MoveStep = 2,
    CastHeal = 3,
    UseSkill = 4,
    ChatReply = 5
}

/// <summary>
/// Camada ontológica do dano para resolução contra barreiras, intangibilidade e alma (P03/P06).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DamageLayerKind : byte
{
    Physical = 0,
    Elemental = 1,
    AstralSoul = 2,
    Conceptual = 3
}

/// <summary>
/// Ordens universais do invocador para entidades autônomas, clones, objetos e sombras (P08).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SummonCommandKind : byte
{
    Follow = 0,
    AttackTarget = 1,
    DefendOwner = 2,
    HoldTile = 3,
    Orbit = 4,
    Intercept = 5
}

/// <summary>
/// Arquétipos de áudio procedural compartilhados entre dados (Slopia.Content) e sintetizador (Slopia.Client).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProceduralSkillSfxKind : byte
{
    MeleeImpact = 0,
    ParryClang = 1,
    AstralBeam = 2,
    FlameWave = 3,
    DomainHum = 4,
    LightningSnap = 5,
    GravityPulse = 6,
    ShadowWhisper = 7,
    CrystalShatter = 8,
    ChronoChime = 9,
    BloodSlash = 10,
    RunicBell = 11,
    GiantBell = 12,
    GravityCrush = 13,
    OrganicSpore = 14,
    DragonRoar = 15,
    RouletteTick = 16,
    PuppetWhisper = 17,
    ChainsSentence = 18,
    BlackHoleRumble = 19,
    CelestialChoir = 20,
    TimeStopTick = 21,
    TimeRewind = 22,
    BigBangBoom = 23
}

/// <summary>
/// Camada adicional de composição pixel art procedural para projétil, impacto ou área.
/// </summary>
public sealed record SkillVisualLayerSpec(
    ProceduralVfxArchetype Archetype,
    string ColorHex,
    ushort DelayMs = 0,
    ushort DurationMs = 300,
    float ScaleMultiplier = 1.0f,
    byte Alpha = 220);

/// <summary>
/// Especificação declarativa de som procedural acoplada à habilidade.
/// </summary>
public sealed record SkillSoundSpec(
    ProceduralSkillSfxKind PrimarySfx,
    ProceduralSkillSfxKind? LayerSfx = null,
    sbyte PitchSemitones = 0,
    int Seed = 1337);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VfxAnchorMode : byte
{
    PerTile = 0,
    CenterpieceWorld = 1,
    DirectionalBeam = 2,
    MovingEntityOrOrb = 3,
    AttachedToActor = 4,
    SkyToGround = 5,
    FullDomainOverlay = 6
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VfxBlendMode : byte
{
    Additive = 0,
    AlphaBlend = 1,
    DualCoreAndGlow = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScreenFlashMode : byte
{
    None = 0,
    BlackFlashInvert = 1,
    CosmicVoidVignette = 2,
    CrimsonDomainTint = 3,
    GoldenImpactFlash = 4,
    ElectricWhiteFlash = 5,
    ArchonWhiteWave = 6,
    ArchonGravityVignette = 7,
    ArchonApocalypseSky = 8,
    ArchonTimeStopMono = 9,
    ArchonRewindSepia = 10,
    ArchonBigBangCollapse = 11
}

/// <summary>
/// Especificação determinística do VFX e SFX de uma habilidade:
/// - Suporta sprite sheets 2D HD estilo anime gerados offline (VfxAssetId / SecondaryVfxAssetId) com Additive Glow,
///   além de fallback procedural (ProceduralSkillVfxSynthesizer) para habilidades internas de monstros.
/// </summary>
public sealed record SkillVisualSpec(
    ProceduralVfxArchetype Archetype,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    int Seed,
    byte FrameCount = 6,
    float Scale = 1.0f,
    ProceduralVfxArchetype? ProjectileArchetype = null,
    ProceduralVfxArchetype? ImpactArchetype = null,
    ProceduralVfxArchetype? AreaArchetype = null,
    string OutlineColorHex = "#14101C",
    ushort FrameDurationMs = 70,
    byte CameraShakePx = 0,
    ushort CameraShakeDurationMs = 0,
    SkillSoundSpec? Sound = null,
    IReadOnlyList<SkillVisualLayerSpec>? Layers = null,
    string? VfxAssetId = null,
    string? SecondaryVfxAssetId = null,
    VfxAnchorMode AnchorMode = VfxAnchorMode.PerTile,
    VfxBlendMode BlendMode = VfxBlendMode.Additive,
    float WorldScaleTiles = 1.5f);
