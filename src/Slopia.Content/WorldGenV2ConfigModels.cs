using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PrefabCategoryKind : byte
{
    CityBuilding = 0,
    CaveOrMineEntrance = 1,
    WatchtowerOrFort = 2,
    NarrativeRuin = 3,
    MonsterVillageSmall = 4,
    MonsterVillageMedium = 5,
    MonsterVillageLarge = 6,
    DungeonChamber = 7,
    BossArenaWithShortcut = 8,
    HarborDock = 9,
    RegionalLandmark = 10
}

/// <summary>
/// Todos os números e parâmetros de geração, pacing de hunts, respawn, pity de boss, NPCs e eventos
/// ficam em data/world/worldgen_v2_rules.json (zero constantes mágicas escondidas no código).
/// </summary>
public sealed record WorldGenV2RulesDefinition(
    ulong DefaultWorldSeed = 0x510B1A_2027_0001UL,
    int HalfExtentSqm = 256, // 512×512 SQMs (-256..+255)
    sbyte MinFloorZ = -6,
    sbyte MaxFloorZ = 6,
    int CityCount = 5,
    int MinCitySpacingSqm = 135,
    int StarterSafeRadiusSqm = 46,
    int HuntCount = 24,
    int MinHuntCenterSpacingSqm = 44,
    double TargetHuntLapMinSeconds = 240.0, // 4 minutos
    double TargetHuntLapMaxSeconds = 600.0, // 10 minutos
    double RespawnLapFractionMin = 0.60,
    double RespawnLapFractionDefault = 0.74,
    double RespawnLapFractionMax = 0.90,
    int OutOfSightRespawnRadiusSqm = 10, // > meia viewport 15x11 (nunca renasce à vista!)
    int OutOfSightRespawnRetryTicks = 40, // 2.0s a 20 Hz
    double MaxDualFocusHuntFraction = 0.05, // Máx. 5% em 2 focos, 0% nos 3
    int OpenWorldDungeonCount = 6,
    int MaxDungeonMazeExtentSqm = 22,
    double BossRarePityBonusPerDryKill = 0.14, // Proteção contra azar: +14% relativo/aditivo até garantia
    int MaxDryKillsBeforeGuaranteedBossRare = 8,
    double SparseWildernessDensityRatio = 0.18,
    double EmptyWalkableBreathingMinRatio = 0.56,
    int BiomeTransitionBandWidthSqm = 10,
    int MainRoadWidthSqm = 3,
    int SecondaryTrailWidthSqm = 2,
    int SimulatedNpcCount = 18,
    int SimulatedNpcRespawnMinSeconds = 3600, // 1h
    int SimulatedNpcRespawnMaxSeconds = 7200, // 2h
    int RareHuntBossMeanIntervalMinSeconds = 3600, // 1h
    int RareHuntBossMeanIntervalMaxSeconds = 7200, // 2h
    int WorldEventMeanIntervalMinSeconds = 3600, // 1h
    int WorldEventMeanIntervalMaxSeconds = 7200, // 2h
    int EphemeralTreasureDurationSeconds = 600) // 10 minutos
{
    public static WorldGenV2RulesDefinition CreateDefault() => new();
}

public sealed record BiomeSpecDefinition(
    BiomeKind Biome,
    string NameKey,
    double MinTemperature01,
    double MaxTemperature01,
    double MinMoisture01,
    double MaxMoisture01,
    sbyte PreferredMinAltitudeZ,
    sbyte PreferredMaxAltitudeZ,
    double MinDistanceFromOriginRatio,
    TerrainTileKind PrimaryGround,
    TerrainTileKind SecondaryGround,
    TerrainTileKind LiquidTerrain,
    TerrainTileKind CaveGround,
    TilePropKind WallStyleProp,
    IReadOnlyList<TilePropKind> TreeAndFloraProps,
    IReadOnlyList<TilePropKind> RockAndHazardProps,
    IReadOnlyList<BiomeKind> ForbiddenAdjacentBiomes,
    BiomeKind FallbackMediatorBiome,
    RegionEmotionKind DefaultOverlayEmotion,
    IReadOnlyList<string> NativeMonsterIds,
    string LandmarkTitle,
    TilePropKind LandmarkCenterProp);

/// <summary>
/// Peça desenhada em dados (ASCII semântico auditado + adaptação ao bioma):
/// Legenda de caracteres padrão:
///   '.' = externo (preserva terreno natural)
///   '#' = parede estrutural do bioma (StoneWall / WoodWall / SandstoneWall / SnowStoneWall)
///   '+' = porta funcional (OpenDoor / ClosedDoor)
///   '_' = piso interno coberto (InsideStructure | RoofCovered)
///   '~' = pátio/piso interno descoberto (InsideStructure)
///   'P' = piso de Templo Seguro (ProtectionZone | InsideStructure | RoofCovered)
///   'U' = escada de subir (StairsUp, sustentada e dentro da estrutura)
///   'D' = escada de descer (StairsDown, dentro da estrutura/entrada de caverna)
///   'H' = buraco de caverna (CaveHoleDown com moldura rochosa)
///   'R' = ponto de corda no subsolo (RopeSpotUp)
///   'T' = tocha/poste de chama (WallTorch / FlameLamppost com luz)
///   'F' = fogueira acesa (CampfireLit)
///   'f' = fogueira apagada de ruína/acampamento abandonado (CampfireUnlit)
///   'C' = baú protegido (TreasureChest)
///   'L' = alavanca (LeverOff)
///   'B' = osso/totem de perigo (BonePile / SkullTotem)
///   'M' = marco monumental / altar central (LandmarkMonument)
///   'S' = placa / pista narrativa (Signpost)
///   'K' = depósito (DepotLocker)
///   'X' = armadilha com fenda visível (SpikeTrapAnimated)
///   'E' = portal/atalho de saída pós-boss (DungeonShortcutPortal)
/// </summary>
public sealed record WorldPrefabPieceDefinition(
    string Id,
    PrefabCategoryKind Category,
    string Title,
    string EnvironmentalStory,
    IReadOnlyList<BiomeKind> AllowedBiomes,
    IReadOnlyList<string> AsciiRows,
    bool HasUpperRoofFloor = false);

/// <summary>
/// Planta ASCII 15×15 data-driven para salas de masmorra diversificadas estilo The Binding of Isaac
/// com múltiplos tamanhos internos (7×7, 9×9, 15×7, 7×15, 11×11, 13×13, 15×15 e silhuetas irregulares):
///   '.' = piso de masmorra | '#' = parede/pilar sólido | '~' = líquido do bioma (lava/água/pântano)
///   '=' = ponte de pedra   | ',' = cinzas              | ':' = chão de caverna | 'D' = terra morta
///   'F' = fogueira acesa   | 'T' = braseiro/poste      | 'X' = armadilha espinhos | 'V' = fenda de fogo
///   'B' = pilha de ossos   | 'K' = totem de caveira    | 'R' = rocha/pilar arruinado
/// </summary>
public sealed record DungeonRoomLayoutDefinition(
    string Id,
    string Family,
    string SizeCategory,
    int InteriorWidth,
    int InteriorHeight,
    IReadOnlyList<string> AsciiRows);

public sealed record WorldGenV3RulesDefinition(
    bool Enabled = true,
    ulong DefaultWorldSeed = 348078629001UL,
    int MacroRegionSizeSqm = 256,
    int StreamLoadRadiusSqm = 112,
    int RegionIdleUnloadSeconds = 180,
    int HuntsPerRegionMin = 4,
    int HuntsPerRegionMax = 6,
    int HuntMinExtentSqm = 64,
    int HuntMaxExtentSqm = 96,
    double SingleSpeciesHuntChance = 0.60,
    double DualSpeciesHuntChance = 0.28,
    double TripleSpeciesHuntChance = 0.12,
    double DualFocusHuntChance = 0.15,
    double XpFocusBonusMultiplier = 1.55,
    double GoldFocusBonusMultiplier = 1.80,
    double LootFocusBonusMultiplier = 1.70,
    double DualFocusBonusMultiplier = 1.35,
    int HuntBossRespawnSeconds = 3600,
    int DungeonsPerRegionMin = 2,
    int DungeonsPerRegionMax = 2,
    int WaystoneAutoUnlockRadiusSqm = 4,
    int ReturnToCapitalCooldownSeconds = 300,
    int DungeonMinorChestCooldownSeconds = 3600,
    int DungeonBossChestCooldownSeconds = 7200,
    int DungeonBossRespawnSeconds = 1800,
    int OutOfSightRespawnRadiusSqm = 10,
    double DungeonMonsterHpMultiplier = 1.45,
    double DungeonMonsterAttackMultiplier = 1.28,
    double DungeonMonsterDefenseMultiplier = 1.25,
    double DungeonDepthScalingPerFloor = 0.12,
    double DungeonEliteHpMultiplier = 2.30,
    double DungeonEliteAttackMultiplier = 1.45,
    double DungeonEliteDefenseMultiplier = 1.40,
    double DungeonMiniBossHpMultiplier = 3.80,
    double DungeonMiniBossAttackMultiplier = 1.65,
    double DungeonMiniBossDefenseMultiplier = 1.45,
    double DungeonFinalBossHpMultiplier = 7.50,
    double DungeonFinalBossAttackMultiplier = 1.95,
    double DungeonFinalBossDefenseMultiplier = 1.55,
    double DungeonXpBonusMultiplier = 1.45,
    double DungeonGoldBonusMultiplier = 1.60,
    bool DungeonTrapsEnabled = true,
    double DungeonTrapDamageFraction = 0.12,
    double DungeonEnemyDensityMultiplier = 1.0,
    bool DungeonFalseStairsEnabled = true,
    double DungeonExtraLoopChance = 0.24,
    int DungeonCorridorPatrolCountPerEdge = 3)
{
    public static WorldGenV3RulesDefinition CreateDefault() => new();
}

public sealed record WorldGenV2CatalogDefinition(
    WorldGenV2RulesDefinition Rules,
    IReadOnlyList<BiomeSpecDefinition> Biomes,
    IReadOnlyList<WorldPrefabPieceDefinition> Prefabs)
{
    public static WorldGenV2CatalogDefinition CreateDefault() =>
        new(WorldGenV2RulesDefinition.CreateDefault(), CreateDefaultBiomes(), CreateDefaultPrefabs());

    public static IReadOnlyList<BiomeSpecDefinition> CreateDefaultBiomes() =>
    [
        new(
            BiomeKind.Fields,
            "biome.fields.name",
            0.38, 0.72, 0.35, 0.68, 0, 1, 0.0,
            TerrainTileKind.Grass, TerrainTileKind.Dirt, TerrainTileKind.Water, TerrainTileKind.CaveFloor,
            TilePropKind.None,
            [TilePropKind.TemperateTree, TilePropKind.Bush, TilePropKind.SwayingReeds],
            [TilePropKind.TalusRocks, TilePropKind.Milestone],
            [], BiomeKind.Fields, RegionEmotionKind.Fear,
            ["feral_stalker", "meadow_wolf", "field_bandit_scout"],
            "Grande Carvalho da Alvorada", TilePropKind.TemperateTree),
        new(
            BiomeKind.Forest,
            "biome.forest.name",
            0.32, 0.68, 0.55, 0.85, 0, 2, 0.08,
            TerrainTileKind.DarkGrass, TerrainTileKind.Grass, TerrainTileKind.Water, TerrainTileKind.CaveFloor,
            TilePropKind.WoodWall,
            [TilePropKind.TemperateTree, TilePropKind.PineTree, TilePropKind.Bush],
            [TilePropKind.Boulder, TilePropKind.TalusRocks],
            [BiomeKind.Desert], BiomeKind.Fields, RegionEmotionKind.Regret,
            ["meadow_wolf", "ancient_treant", "thorn_spider", "moss_golem"],
            "Santuário das Raízes Antigas", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.Swamp,
            "biome.swamp.name",
            0.40, 0.78, 0.78, 1.00, 0, 0, 0.24,
            TerrainTileKind.SwampMud, TerrainTileKind.DarkGrass, TerrainTileKind.SwampWater, TerrainTileKind.SwampMud,
            TilePropKind.WoodWall,
            [TilePropKind.SwampTree, TilePropKind.SwayingReeds, TilePropKind.Bush],
            [TilePropKind.BonePile, TilePropKind.SkullTotem],
            [BiomeKind.Desert, BiomeKind.Snow, BiomeKind.Mountains], BiomeKind.Forest, RegionEmotionKind.Regret,
            ["bog_slime", "mire_serpent", "rot_mushroom", "fen_hydra"],
            "Árvore Oca do Lodo Eterno", TilePropKind.SwampTree),
        new(
            BiomeKind.CoastAndIslands,
            "biome.coast.name",
            0.42, 0.85, 0.50, 1.00, 0, 1, 0.22,
            TerrainTileKind.Sand, TerrainTileKind.Grass, TerrainTileKind.Water, TerrainTileKind.CaveFloor,
            TilePropKind.WoodWall,
            [TilePropKind.PalmTree, TilePropKind.SwayingReeds, TilePropKind.Bush],
            [TilePropKind.Boulder, TilePropKind.TalusRocks],
            [BiomeKind.Snow], BiomeKind.Fields, RegionEmotionKind.Desire,
            ["reef_crab_stalker", "tide_serpent", "corsair_raider"],
            "Farol Quebrado das Marés", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.Mountains,
            "biome.mountains.name",
            0.18, 0.62, 0.20, 0.65, 1, 6, 0.25,
            TerrainTileKind.MountainRock, TerrainTileKind.Dirt, TerrainTileKind.Water, TerrainTileKind.CaveFloor,
            TilePropKind.None,
            [TilePropKind.PineTree, TilePropKind.Bush],
            [TilePropKind.Boulder, TilePropKind.TalusRocks, TilePropKind.RuinedPillar],
            [BiomeKind.Swamp], BiomeKind.Fields, RegionEmotionKind.Resentment,
            ["cliff_bat", "stone_gargoyle", "iron_golem", "ruin_sentinel"],
            "Torre Vigia do Pico Partido", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.Desert,
            "biome.desert.name",
            0.72, 1.00, 0.00, 0.26, 0, 2, 0.36,
            TerrainTileKind.Sand, TerrainTileKind.Dirt, TerrainTileKind.Water, TerrainTileKind.Sand,
            TilePropKind.SandstoneWall,
            [TilePropKind.Cactus, TilePropKind.PalmTree],
            [TilePropKind.BonePile, TilePropKind.RuinedPillar, TilePropKind.TalusRocks],
            [BiomeKind.Snow, BiomeKind.Swamp, BiomeKind.Forest, BiomeKind.Jungle], BiomeKind.Fields, RegionEmotionKind.Desire,
            ["dune_scorpion", "sand_wraith", "sun_obelisk_warden", "cinder_acolyte"],
            "Obelisco Soterrado das Dunas", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.Jungle,
            "biome.jungle.name",
            0.68, 0.96, 0.72, 1.00, 0, 2, 0.34,
            TerrainTileKind.JungleGrass, TerrainTileKind.DarkGrass, TerrainTileKind.Water, TerrainTileKind.CaveFloor,
            TilePropKind.WoodWall,
            [TilePropKind.JungleTree, TilePropKind.PalmTree, TilePropKind.Bush, TilePropKind.SwayingReeds],
            [TilePropKind.SkullTotem, TilePropKind.RuinedPillar],
            [BiomeKind.Snow, BiomeKind.Desert], BiomeKind.Forest, RegionEmotionKind.Fear,
            ["canopy_panther", "venom_mandragora", "jungle_kitsune", "emerald_hydra"],
            "Ziggurat Engolido pela Copa", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.Snow,
            "biome.snow.name",
            0.00, 0.24, 0.25, 0.85, 1, 6, 0.42,
            TerrainTileKind.Snow, TerrainTileKind.Ice, TerrainTileKind.Ice, TerrainTileKind.CaveFloor,
            TilePropKind.SnowStoneWall,
            [TilePropKind.SnowPineTree],
            [TilePropKind.Boulder, TilePropKind.TalusRocks],
            [BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Swamp, BiomeKind.VolcanicLands, BiomeKind.CoastAndIslands], BiomeKind.Mountains, RegionEmotionKind.Regret,
            ["frost_wolf", "glacier_yeti", "icebound_revenant", "blizzard_wyrm"],
            " Monólito da Geada Eterna", TilePropKind.LandmarkMonument),
        new(
            BiomeKind.DeadLands,
            "biome.deadlands.name",
            0.30, 0.75, 0.05, 0.32, 0, 2, 0.46,
            TerrainTileKind.DeadEarth, TerrainTileKind.AshGround, TerrainTileKind.SwampWater, TerrainTileKind.DungeonFloor,
            TilePropKind.None,
            [TilePropKind.DeadTree],
            [TilePropKind.BonePile, TilePropKind.SkullTotem, TilePropKind.RuinedPillar],
            [BiomeKind.Fields], BiomeKind.Mountains, RegionEmotionKind.Despair,
            ["ashen_skeleton", "grave_necromancer", "umbral_broodmother", "dread_lich"],
            "Ossada Colossal do Vale Morto", TilePropKind.SkullTotem),
        new(
            BiomeKind.VolcanicLands,
            "biome.volcanic.name",
            0.82, 1.00, 0.00, 0.24, 1, 6, 0.52,
            TerrainTileKind.VolcanicRock, TerrainTileKind.AshGround, TerrainTileKind.Lava, TerrainTileKind.VolcanicRock,
            TilePropKind.None,
            [TilePropKind.DeadTree],
            [TilePropKind.Boulder, TilePropKind.TalusRocks, TilePropKind.SkullTotem],
            [BiomeKind.Snow, BiomeKind.Swamp, BiomeKind.Fields], BiomeKind.Mountains, RegionEmotionKind.Resentment,
            ["magma_hound", "obsidian_colossus", "infernal_phoenix", "caldera_drake"],
            "Cratera Fumegante de Obsidiana", TilePropKind.LandmarkMonument)
    ];

    public static IReadOnlyList<WorldPrefabPieceDefinition> CreateDefaultPrefabs() =>
    [
        new(
            "prefab_house_cottage_7x6",
            PrefabCategoryKind.CityBuilding,
            "Casa Rústica com Lareira",
            "Moradia habitada com mesa, cama e baú doméstico protegido por porta real.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.CoastAndIslands, BiomeKind.Snow, BiomeKind.Desert],
            [
                "#######",
                "#T___C#",
                "#_____#",
                "#_____#",
                "#___T_#",
                "###+###"
            ],
            HasUpperRoofFloor: true),
        new(
            "prefab_watchtower_7x7",
            PrefabCategoryKind.WatchtowerOrFort,
            "Torre de Vigia com Escada Sustentada",
            "Guarnição de fronteira com paredes espessas e escada interna que sobe aos patamares superiores.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.Mountains, BiomeKind.Snow, BiomeKind.Desert, BiomeKind.DeadLands],
            [
                ".#####.",
                "##T_T##",
                "#__U__#",
                "#_____#",
                "#_____#",
                "##___##",
                ".##+##."
            ],
            HasUpperRoofFloor: true),
        new(
            "prefab_cave_mouth_7x7",
            PrefabCategoryKind.CaveOrMineEntrance,
            "Boca de Caverna Emoldurada por Rochas",
            "Entrada natural escavada na encosta com sinais claros de rocha, terra batida e tocha de exploradores.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.Mountains, BiomeKind.Swamp, BiomeKind.Jungle, BiomeKind.Snow, BiomeKind.Desert, BiomeKind.DeadLands, BiomeKind.VolcanicLands],
            [
                ".#####.",
                "##T_T##",
                "#__D__#",
                "#_~~~_#",
                ".#~~~#.",
                "..~~~..",
                "..S~..."
            ]),
        new(
            "prefab_ruin_abandoned_camp_9x7",
            PrefabCategoryKind.NarrativeRuin,
            "Acampamento Abandonado às Pressas",
            "Fogueira apagada, muros arruinados, diário numa placa caída e ossos indicando emboscada noturna.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.Swamp, BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Snow, BiomeKind.DeadLands],
            [
                "..##.##..",
                ".#~~.~~#.",
                ".#~f~C~#.",
                "..~~~~B..",
                ".#~~S~~#.",
                "..#...#..",
                "........."
            ]),
        new(
            "prefab_village_small_9x9",
            PrefabCategoryKind.MonsterVillageSmall,
            "Acampamento Tribal Pequeno",
            "Pequeno posto avançado de criaturas com fogueira central e paliçada quebrada.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.Swamp, BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Mountains],
            [
                "..#####..",
                ".#~~~~~#.",
                "#~B~~~B~#",
                "#~~~F~~~#",
                "#~~~~~~~#",
                ".#~T~T~#.",
                "..##~##..",
                "....~....",
                "....S...."
            ]),
        new(
            "prefab_village_medium_13x11",
            PrefabCategoryKind.MonsterVillageMedium,
            "Vila Fortificada Média de Criaturas",
            "Duas cabanas laterais e pátio ritualístico com totens e espólios acumulados.",
            [BiomeKind.Forest, BiomeKind.Swamp, BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Mountains, BiomeKind.Snow, BiomeKind.DeadLands],
            [
                "####.....####",
                "#__#..~..#C_#",
                "#+##.~~~.##+#",
                ".#~~~B~B~~~#.",
                ".#~~~~F~~~~#.",
                ".#~~~~~~~~~#.",
                "####~~~~~####",
                "#__#.~~~.#__#",
                "#+##..~..##+#",
                ".....~~~.....",
                ".....S~B....."
            ]),
        new(
            "prefab_village_large_15x13",
            PrefabCategoryKind.MonsterVillageLarge,
            "Cidadela / Grande Vila de Monstros",
            "Assentamento completo de clã hostil com salão do chefe, fogueiras de guarda e baú de tributos.",
            [BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Mountains, BiomeKind.Snow, BiomeKind.DeadLands, BiomeKind.VolcanicLands],
            [
                "..###########..",
                ".##T___C___T##.",
                ".#_____M_____#.",
                ".####+###+####.",
                "#~~~B~~~~~B~~~#",
                "#~~~~~~F~~~~~~#",
                "#~~~~~~~~~~~~~#",
                "####~~~~~~~####",
                "#__#~~~~~~~#__#",
                "#+##~~T~T~~##+#",
                ".##~~~~~~~~~##.",
                "...###~~~###...",
                ".....B~~~S....."
            ]),
        new(
            "prefab_dungeon_boss_arena_13x13",
            PrefabCategoryKind.BossArenaWithShortcut,
            "Câmara do Boss Final com Atalho de Saída",
            "Arena ampla com pilares para cobertura de telegrafias, baú relíquia e portal/escada de saída rápida pós-boss.",
            [BiomeKind.Fields, BiomeKind.Forest, BiomeKind.Swamp, BiomeKind.Desert, BiomeKind.Jungle, BiomeKind.Mountains, BiomeKind.Snow, BiomeKind.DeadLands, BiomeKind.VolcanicLands, BiomeKind.CoastAndIslands],
            [
                "#############",
                "#T___C_E___T#",
                "#___________#",
                "#__#_____#__#",
                "#___________#",
                "#___________#",
                "#_____M_____#",
                "#___________#",
                "#__#_____#__#",
                "#___________#",
                "#T_________T#",
                "#####___#####",
                "#####_+_#####"
            ])
    ];
}
