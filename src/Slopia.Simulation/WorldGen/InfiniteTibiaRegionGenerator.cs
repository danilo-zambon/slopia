using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

public readonly record struct MacroRegionCoord(int RegionX, int RegionY)
{
    public string Key => $"{RegionX},{RegionY}";
    public int Ring => Math.Max(Math.Abs(RegionX), Math.Abs(RegionY));
}

public sealed record WaystoneSpec(
    string WaystoneId,
    string DisplayName,
    byte Kind, // 0 = City, 1 = Dungeon
    BiomeKind Biome,
    int RecommendedLevel,
    TileCoord Position,
    TileCoord ArrivalTile);

public sealed record InfiniteMonsterSpawnSpec(
    string SpawnId,
    string MonsterTemplateId,
    int TargetLevel,
    TileCoord Position,
    int RespawnTicks,
    string? OwningHuntId = null,
    HuntRewardFocusKind? HuntFocus = null,
    string? GuardedChestId = null,
    string? OwningDungeonId = null,
    bool IsDungeonFinalBoss = false,
    bool IsElite = false,
    int DungeonFloorDepth = 0,
    bool IsDungeonMiniBoss = false);

public sealed record InfiniteHuntSpec(
    string HuntId,
    string Title,
    BiomeKind Biome,
    int MinLevel,
    int MaxLevel,
    HuntRewardFocusKind Focus,
    string Archetype, // "CaveLoop" | "FortressTower" | "OpenBasin"
    int ExtentSqm,
    int FloorCount,
    TileCoord EntranceTile,
    TileCoord SafePocketTile,
    IReadOnlyList<TileCoord> LoopWaypoints,
    IReadOnlyList<string> MonsterTemplateIds,
    string BossTemplateId,
    TileCoord BossAnchorTile,
    int BossLevel,
    IReadOnlyList<InfiniteMonsterSpawnSpec> Spawns);

public sealed record GuardedDungeonChestSpec(
    string ChestId,
    string DungeonId,
    TileCoord Tile,
    bool IsBossChest,
    int RecommendedLevel,
    int CooldownSeconds,
    IReadOnlyList<TileCoord> GuardianSpawnTiles,
    string GuardianMonsterTemplateId);

public sealed record InfiniteDungeonSpec(
    string DungeonId,
    string Title,
    BiomeKind Biome,
    int RecommendedLevel,
    TileCoord EntranceTile,
    WaystoneSpec EntranceWaystone,
    int FloorCount,
    IReadOnlyList<GuardedDungeonChestSpec> GuardedChests,
    TileCoord FinalBossTile,
    string FinalBossTemplateId,
    int FinalBossLevel,
    TileCoord ExitPortalTile,
    TileCoord ExitSurfaceReturnTile,
    IReadOnlyList<InfiniteMonsterSpawnSpec> Spawns);

public sealed record InfiniteCitySpec(
    string CityId,
    string Name,
    BiomeKind Biome,
    int RecommendedLevel,
    TileCoord TempleSpawn,
    TileCoord DepotTile,
    WorldRect2D Bounds,
    WaystoneSpec CityWaystone,
    bool IsCapital);

public sealed class GeneratedMacroRegion
{
    public required MacroRegionCoord Coord { get; init; }
    public required ulong WorldSeed { get; init; }
    public required WorldRect2D Bounds { get; init; }
    public required BiomeKind DominantBiome { get; init; }
    public required int LevelMin { get; init; }
    public required int LevelMax { get; init; }
    public required InfiniteCitySpec City { get; init; }
    public required IReadOnlyList<InfiniteHuntSpec> Hunts { get; init; }
    public required IReadOnlyList<InfiniteDungeonSpec> Dungeons { get; init; }
    public required IReadOnlyList<WaystoneSpec> Waystones { get; init; }
    public ulong LastVisitedTick { get; set; }
}

/// <summary>
/// Gerador Infinito por Macro-Regiões (256×256 SQMs) — WorldGen v3:
/// - Geração por seed determinística sem bordas artificiais e sem costuras nas estradas/rios/biomas;
/// - 1 Cidade Murada por Macro-Região com Templo PZ, 4 Portões, Depot e Waystone (preservando Treino & Comércio na Capital (0,0));
/// - 4 a 6 Hunts grandes (64×64..96×96 SQMs, 1 a 3 andares) em circuitos fechados de grind com 1–3 variedades de monstros (1 maioria),
///   especialização clara (XP / Ouro / Loot, raramente foco duplo) e Altar de Boss de 1 hora exata;
/// - 1 a 2 Dungeons multi-andar (Z = -1..-4) por Macro-Região com Waystone na entrada, Baús fisicamente protegidos por guardiões
///   e Câmara do Boss Final com Baú Supremo + Portal de retorno.
/// </summary>
public static class InfiniteTibiaRegionGenerator
{
    private static readonly string[] CityPrefixes =
    [
        "Bastiao de", "Porto de", "Cidadela de", "Vila de", "Refugio de",
        "Forte de", "Oasis de", "Alcazar de", "Ponte de", "Torre de",
        "Vigia de", "Solar de", "Muralha de", "Vale de"
    ];

    private static readonly string[] CityRoots =
    [
        "Valdris", "Kaldor", "Zarah", "Frosgarde", "Verden", "Solara",
        "Mirefall", "Cinderhold", "Oakhaven", "Duskwatch", "Alvor",
        "Bravura", "Thalor", "Eldrin", "Korath", "Lumenia", "Orvath",
        "Sablemoor", "Vespera", "Drakmor", "Halcyon", "Rivenport"
    ];

    private static readonly string[] DungeonPrefixes =
    [
        "Catacumbas de", "Abismo de", "Ruinas de", "Cripta de",
        "Santuario Profanado de", "Forja Sombria de", "Labirinto de", "Mausoleu de"
    ];

    private static readonly string[] HuntCaveNames =
    [
        "Cavernas", "Tumbas", "Covil Subterraneo", "Mina Abandonada", "Grutas Profundas", "Galerias"
    ];

    private static readonly string[] HuntFortressNames =
    [
        "Fortaleza", "Torreao", "Cidadela Ruinosa", "Bastião Tomado", "Quartel Sombrio"
    ];

    private static readonly string[] HuntBasinNames =
    [
        "Territorio", "Planicie", "Bacia de Caca", "Clairao", "Desfiladeiro"
    ];

    /// <summary>
    /// Gera deterministicamente uma Macro-Região completa de 256×256 SQMs diretamente no WorldGrid3D.
    /// </summary>
    public static GeneratedMacroRegion GenerateRegion(
        WorldGrid3D grid,
        ImmutableWorldContent content,
        ulong worldSeed,
        MacroRegionCoord coord)
    {
        var rules = content.WorldGenV3;
        var regionSize = Math.Max(256, rules.MacroRegionSizeSqm);
        var bounds = GlobalWorldNoiseField.GetRegionBounds(coord.RegionX, coord.RegionY, regionSize);
        var cx = bounds.MinX + (regionSize / 2);
        var cy = bounds.MinY + (regionSize / 2);
        var isCapital = coord.RegionX == 0 && coord.RegionY == 0;

        var regionSeed = GlobalWorldNoiseField.HashCoords(worldSeed, coord.RegionX, coord.RegionY, salt: 0x510B1A33UL);
        var rng = new DeterministicRng(regionSeed == 0 ? 1337UL : regionSeed);
        var biomeMap = content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);
        var dominantBiome = isCapital ? BiomeKind.Fields : GlobalWorldNoiseField.ResolveBiomeAt(worldSeed, cx, cy);
        var (lvlMin, lvlMax, lowDungeonLevel, highDungeonLevel) = GlobalWorldNoiseField.ComputeRegionLevelBand(coord.RegionX, coord.RegionY);

        // 1. Terreno base contínuo Z=0 + Rios sem costura em toda a Macro-Região 256×256
        PaintBaseTerrainAndRivers(grid, worldSeed, bounds, biomeMap);

        // 2. Cidade Murada com Templo PZ, 4 Portões, Depot, Waystone (+ Arena de Treino & Comércio na Capital (0,0))
        var city = isCapital
            ? StampCapitalCityAndZones(grid, worldSeed, bounds, biomeMap[BiomeKind.Fields])
            : StampRegionalCity(grid, worldSeed, coord, cx, cy, dominantBiome, lvlMin, biomeMap[dominantBiome], rng);

        // 3. Rodovias 3 SQMs sem costura conectando os 4 Portões da Cidade às 4 Âncoras Compartilhadas de Borda!
        var roadMask = PaintSeamlessHighways(grid, worldSeed, coord, bounds, city, isCapital);

        // 4. Define setores disjuntos (76×76 cada) no perímetro da região (ZERO sobreposição em Z=0..-6!)
        var sectors = BuildDisjointPerimeterSectors(bounds, isCapital);
        // Embaralha deterministicamente os setores para variar onde caem hunts e dungeons por seed
        for (var i = sectors.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (sectors[i], sectors[j]) = (sectors[j], sectors[i]);
        }

        // Reserva 2 setores para Dungeons (faixa baixa + faixa alta em TODA região, inclusive Capital!)
        // e 4..6 setores para Hunts grandes!
        var maxDungeons = Math.Clamp(rules.DungeonsPerRegionMax, 1, 2);
        var minDungeons = Math.Clamp(rules.DungeonsPerRegionMin, 1, maxDungeons);
        var dungeonCount = isCapital ? Math.Min(2, maxDungeons) : rng.NextInt(minDungeons, maxDungeons + 1);
        var availableForHunts = Math.Max(1, sectors.Count - dungeonCount);
        var targetHunts = Math.Clamp(
            rng.NextInt(Math.Max(1, rules.HuntsPerRegionMin), Math.Max(rules.HuntsPerRegionMin, rules.HuntsPerRegionMax) + 1),
            Math.Min(4, availableForHunts),
            availableForHunts);

        var hunts = new List<InfiniteHuntSpec>(targetHunts);
        var dungeons = new List<InfiniteDungeonSpec>(dungeonCount);
        var waystones = new List<WaystoneSpec> { city.CityWaystone };
        var protectedRects = new List<WorldRect2D> { ExpandRect(city.Bounds, 4) };
        if (isCapital)
        {
            protectedRects.Add(new WorldRect2D(52, -9, 69, 9));    // Arena de Treino
            protectedRects.Add(new WorldRect2D(-75, -10, -44, 10)); // Área de Comércio
        }

        // 5. Gera as 4 a 6 Hunts Grandes Estilo Tibia (64..96 SQMs, 1..3 andares, 1..3 variedades [60% 1], Foco XP/Ouro/Loot, Boss 1h)
        var sectorCursor = 0;
        for (var hi = 0; hi < targetHunts && sectorCursor < sectors.Count; hi++)
        {
            var sector = sectors[sectorCursor++];
            var hunt = BuildLargeTibiaHunt(
                grid, content, rules, worldSeed, coord, hi, targetHunts, sector,
                lvlMin, lvlMax, biomeMap, rng, roadMask, protectedRects);
            hunts.Add(hunt);
        }

        // 6. Gera as 2 Dungeons Épicas Multi-Andar (Z=-1..-6) por Macro-Região cobrindo todos os níveis!
        for (var di = 0; di < dungeonCount && sectorCursor < sectors.Count; di++)
        {
            var sector = sectors[sectorCursor++];
            var dngLvl = di == 0 ? lowDungeonLevel : highDungeonLevel;
            var dungeon = BuildMultiFloorDungeon(
                grid, content, rules, worldSeed, coord, di, sector,
                dngLvl, biomeMap, rng, roadMask, protectedRects);
            dungeons.Add(dungeon);
            waystones.Add(dungeon.EntranceWaystone);
        }

        // 7. Decoração Natural Esparsa (árvores, rochas, juncos, postes) respeitando 100% estradas, cidades, hunts e bordas!
        DecorateWilderness(grid, worldSeed, bounds, biomeMap, roadMask, protectedRects, rng);

        return new GeneratedMacroRegion
        {
            Coord = coord,
            WorldSeed = worldSeed,
            Bounds = bounds,
            DominantBiome = dominantBiome,
            LevelMin = lvlMin,
            LevelMax = lvlMax,
            City = city,
            Hunts = hunts,
            Dungeons = dungeons,
            Waystones = waystones
        };
    }

    private static void PaintBaseTerrainAndRivers(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D bounds,
        Dictionary<BiomeKind, BiomeSpecDefinition> biomeMap)
    {
        for (var wy = bounds.MinY; wy <= bounds.MaxY; wy++)
        {
            for (var wx = bounds.MinX; wx <= bounds.MaxX; wx++)
            {
                var biome = GlobalWorldNoiseField.ResolveBiomeAt(worldSeed, wx, wy);
                var spec = biomeMap[biome];
                var isRiver = GlobalWorldNoiseField.IsRiverChannel(worldSeed, wx, wy);

                TerrainTileKind ground;
                byte light = 0;
                if (isRiver)
                {
                    ground = spec.LiquidTerrain;
                    if (ground == TerrainTileKind.Lava)
                        light = 4;
                }
                else
                {
                    var patch = GlobalWorldNoiseField.SampleFbm(worldSeed, wx, wy, 0.052, 2, salt: 707);
                    if (biome == BiomeKind.VolcanicLands && patch > 0.77)
                    {
                        ground = TerrainTileKind.Lava;
                        light = 4;
                    }
                    else if (biome == BiomeKind.Swamp && patch > 0.78)
                    {
                        ground = TerrainTileKind.SwampWater;
                    }
                    else
                    {
                        ground = patch > 0.62 ? spec.SecondaryGround : spec.PrimaryGround;
                    }
                }

                var variant = AutotileBorderResolver.PickNonRepeatingGroundVariant(wx, wy, worldSeed);
                var cell = new RichTileCell(
                    ground,
                    biome,
                    TilePropKind.None,
                    RichTileCell.PackVariantAndLight(variant, light),
                    TileSemanticFlags.None);
                grid.SetRichCell(new TileCoord(wx, wy, 0), cell, respectHandLock: true);
            }
        }
    }

    private static InfiniteCitySpec StampCapitalCityAndZones(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D regionBounds,
        BiomeSpecDefinition biomeSpec)
    {
        var cityBounds = new WorldRect2D(-22, -18, 22, 18);
        StampWalledCityLayout(grid, worldSeed, cityBounds, BiomeKind.Fields, wallProp: TilePropKind.None, isCapital: true);

        // Portais de Teleporte no Templo (preservados em qualquer seed conforme confirmação do usuário!)
        SetCityFloor(grid, worldSeed, WorldZonesAndTradeLayout.TempleToTrainingPortal, TerrainTileKind.TeleportPortal, BiomeKind.Fields, light: 5);
        SetCityFloor(grid, worldSeed, WorldZonesAndTradeLayout.TempleToTradePortal, TerrainTileKind.TeleportPortal, BiomeKind.Fields, light: 5);

        // Waystone da Capital dentro do Templo PZ em (0, -4, 0)
        var wsPos = new TileCoord(0, -4, 0);
        SetCityProp(grid, worldSeed, wsPos, TerrainTileKind.TownStone, TilePropKind.Waystone, BiomeKind.Fields, light: 6,
            TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion | TileSemanticFlags.WaystoneAnchor);

        // Arena de Treino nas coordenadas exatas de WorldZonesAndTradeLayout (54..66, -6..6, 0)
        StampExactTrainingArena(grid, worldSeed);

        // Área de Comércio nas coordenadas exatas de WorldZonesAndTradeLayout (-72..-46, -7..7, 0)
        StampExactTradePlaza(grid, worldSeed);

        var waystone = new WaystoneSpec(
            "ws_city_0_0",
            "Capital Aurelia",
            Kind: 0,
            BiomeKind.Fields,
            RecommendedLevel: 1,
            wsPos,
            ArrivalTile: new TileCoord(0, -3, 0));

        return new InfiniteCitySpec(
            "city_0_0",
            "Capital Aurelia",
            BiomeKind.Fields,
            RecommendedLevel: 1,
            TempleSpawn: new TileCoord(0, 0, 0),
            DepotTile: new TileCoord(12, -10, 0),
            Bounds: cityBounds,
            CityWaystone: waystone,
            IsCapital: true);
    }

    private static InfiniteCitySpec StampRegionalCity(
        WorldGrid3D grid,
        ulong worldSeed,
        MacroRegionCoord coord,
        int cx,
        int cy,
        BiomeKind biome,
        int recommendedLevel,
        BiomeSpecDefinition biomeSpec,
        DeterministicRng rng)
    {
        var cityBounds = new WorldRect2D(cx - 19, cy - 16, cx + 19, cy + 16);
        StampWalledCityLayout(grid, worldSeed, cityBounds, biome, biomeSpec.WallStyleProp, isCapital: false);

        var cityName = $"{CityPrefixes[rng.NextInt(0, CityPrefixes.Length)]} {CityRoots[rng.NextInt(0, CityRoots.Length)]}";
        var wsPos = new TileCoord(cx, cy - 3, 0);
        SetCityProp(grid, worldSeed, wsPos, TerrainTileKind.TownStone, TilePropKind.Waystone, biome, light: 6,
            TileSemanticFlags.InsideStructure | TileSemanticFlags.WaystoneAnchor);

        var waystone = new WaystoneSpec(
            $"ws_city_{coord.RegionX}_{coord.RegionY}",
            cityName,
            Kind: 0,
            biome,
            recommendedLevel,
            wsPos,
            ArrivalTile: new TileCoord(cx, cy - 2, 0));

        return new InfiniteCitySpec(
            $"city_{coord.RegionX}_{coord.RegionY}",
            cityName,
            biome,
            recommendedLevel,
            TempleSpawn: new TileCoord(cx, cy, 0),
            DepotTile: new TileCoord(cx + 10, cy - 8, 0),
            Bounds: cityBounds,
            CityWaystone: waystone,
            IsCapital: false);
    }

    private static void StampWalledCityLayout(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        BiomeKind biome,
        TilePropKind wallProp,
        bool isCapital)
    {
        var cx = (b.MinX + b.MaxX) / 2;
        var cy = (b.MinY + b.MaxY) / 2;
        var baseFlags = isCapital ? TileSemanticFlags.StarterSafeRegion : TileSemanticFlags.None;

        // 1. Piso urbano de paralelepípedos + anel externo limpo
        for (var y = b.MinY - 2; y <= b.MaxY + 2; y++)
        {
            for (var x = b.MinX - 2; x <= b.MaxX + 2; x++)
            {
                var inside = b.Contains(x, y);
                if (!inside)
                {
                    var cur = grid.GetRichCell(new TileCoord(x, y, 0));
                    if (cur.Ground is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava)
                    {
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.Dirt, biome, flags: baseFlags);
                    }
                    continue;
                }

                var isPerimeter = x == b.MinX || x == b.MaxX || y == b.MinY || y == b.MaxY;
                var isGate = (Math.Abs(x - cx) <= 1 && (y == b.MinY || y == b.MaxY)) ||
                             (Math.Abs(y - cy) <= 1 && (x == b.MinX || x == b.MaxX));

                if (isPerimeter && !isGate)
                {
                    if (wallProp == TilePropKind.None)
                    {
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.StoneWall, biome, flags: baseFlags);
                    }
                    else
                    {
                        SetCityProp(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.CobbleRoad, wallProp, biome, light: 0, flags: baseFlags);
                    }
                }
                else
                {
                    var ground = (Math.Abs(x - cx) <= 1 || Math.Abs(y - cy) <= 1)
                        ? TerrainTileKind.CobbleRoad
                        : TerrainTileKind.TownStone;
                    SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), ground, biome, flags: baseFlags);
                }
            }
        }

        // 2. Templo Central PZ (cx-6..cx+6, cy-5..cy+5) com 4 entradas largas (3 SQMs) e postes de luz
        for (var y = cy - 5; y <= cy + 5; y++)
        {
            for (var x = cx - 6; x <= cx + 6; x++)
            {
                var isWall = x == cx - 6 || x == cx + 6 || y == cy - 5 || y == cy + 5;
                var isDoor = (Math.Abs(x - cx) <= 1 && (y == cy - 5 || y == cy + 5)) ||
                             (Math.Abs(y - cy) <= 1 && (x == cx - 6 || x == cx + 6));
                if (isWall && !isDoor)
                {
                    SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.StoneWall, biome,
                        flags: baseFlags | TileSemanticFlags.InsideStructure);
                }
                else
                {
                    var isCornerLamp = (Math.Abs(x - cx) == 5 && Math.Abs(y - cy) == 4);
                    if (isCornerLamp)
                    {
                        SetCityProp(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.TownStone, TilePropKind.FlameLamppost, biome, light: 5,
                            flags: baseFlags | TileSemanticFlags.InsideStructure);
                    }
                    else
                    {
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.TownStone, biome, light: 2,
                            flags: baseFlags | TileSemanticFlags.InsideStructure);
                    }
                }
            }
        }

        // 3. Salão do Depot (NE) com Lockers clássicos estilo Tibia
        var depMinX = cx + 8;
        var depMaxX = Math.Min(b.MaxX - 2, cx + 16);
        var depMinY = Math.Max(b.MinY + 2, cy - 12);
        var depMaxY = cy - 5;
        StampSmallBuilding(grid, worldSeed, depMinX, depMinY, depMaxX, depMaxY, biome, wallProp, baseFlags, isDepot: true, doorFacesSouth: true);

        // 4. Casas/Guarnições nos outros 3 quadrantes urbanos (NW, SW, SE)
        StampSmallBuilding(grid, worldSeed, Math.Max(b.MinX + 2, cx - 16), Math.Max(b.MinY + 2, cy - 12), cx - 8, cy - 6, biome, wallProp, baseFlags, isDepot: false, doorFacesSouth: true);
        StampSmallBuilding(grid, worldSeed, Math.Max(b.MinX + 2, cx - 16), cy + 6, cx - 8, Math.Min(b.MaxY - 2, cy + 12), biome, wallProp, baseFlags, isDepot: false, doorFacesSouth: false);
        StampSmallBuilding(grid, worldSeed, cx + 8, cy + 6, Math.Min(b.MaxX - 2, cx + 16), Math.Min(b.MaxY - 2, cy + 12), biome, wallProp, baseFlags, isDepot: false, doorFacesSouth: false);

        // 5. Postes de chama iluminando os 4 portões da cidade
        TileCoord[] gateLamps =
        [
            new(cx - 2, b.MinY + 1, 0), new(cx + 2, b.MinY + 1, 0),
            new(cx - 2, b.MaxY - 1, 0), new(cx + 2, b.MaxY - 1, 0),
            new(b.MinX + 1, cy - 2, 0), new(b.MinX + 1, cy + 2, 0),
            new(b.MaxX - 1, cy - 2, 0), new(b.MaxX - 1, cy + 2, 0)
        ];
        foreach (var lamp in gateLamps)
            SetCityProp(grid, worldSeed, lamp, TerrainTileKind.TownStone, TilePropKind.FlameLamppost, biome, light: 5, flags: baseFlags);
    }

    private static void StampSmallBuilding(
        WorldGrid3D grid,
        ulong worldSeed,
        int minX,
        int minY,
        int maxX,
        int maxY,
        BiomeKind biome,
        TilePropKind wallProp,
        TileSemanticFlags baseFlags,
        bool isDepot,
        bool doorFacesSouth)
    {
        if (maxX - minX < 4 || maxY - minY < 4)
            return;

        var doorX = (minX + maxX) / 2;
        var doorY = doorFacesSouth ? maxY : minY;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var isWall = x == minX || x == maxX || y == minY || y == maxY;
                var isDoor = (x == doorX || x == doorX + 1) && y == doorY;
                if (isWall && !isDoor)
                {
                    if (wallProp == TilePropKind.None)
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.StoneWall, biome, flags: baseFlags | TileSemanticFlags.InsideStructure);
                    else
                        SetCityProp(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.WoodFloor, wallProp, biome, 0, baseFlags | TileSemanticFlags.InsideStructure);
                }
                else if (isDoor)
                {
                    SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), TerrainTileKind.OpenDoor, biome, flags: baseFlags | TileSemanticFlags.InsideStructure);
                }
                else
                {
                    var floor = isDepot ? TerrainTileKind.TownStone : TerrainTileKind.WoodFloor;
                    if (isDepot && y == minY + 1 && x >= minX + 1 && x <= maxX - 1 && (x % 2 == 0))
                    {
                        SetCityProp(grid, worldSeed, new TileCoord(x, y, 0), floor, TilePropKind.DepotLocker, biome, 2, baseFlags | TileSemanticFlags.InsideStructure);
                    }
                    else
                    {
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, 0), floor, biome, light: 2, flags: baseFlags | TileSemanticFlags.InsideStructure);
                    }
                }
            }
        }
    }

    private static void StampExactTrainingArena(WorldGrid3D grid, ulong worldSeed)
    {
        for (var y = -6; y <= 6; y++)
        {
            for (var x = 54; x <= 66; x++)
            {
                var c = new TileCoord(x, y, 0);
                var isWall = x == 54 || x == 66 || y == -6 || y == 6;
                var ground = c == WorldZonesAndTradeLayout.TrainingReturnPortal
                    ? TerrainTileKind.TeleportPortal
                    : (isWall ? TerrainTileKind.StoneWall : TerrainTileKind.DungeonFloor);
                var light = c == WorldZonesAndTradeLayout.TrainingReturnPortal ? (byte)5 : (isWall ? (byte)0 : (byte)3);
                SetCityFloor(grid, worldSeed, c, ground, BiomeKind.Fields, light: light,
                    flags: TileSemanticFlags.InsideStructure | TileSemanticFlags.HandLocked);
            }
        }
    }

    private static void StampExactTradePlaza(WorldGrid3D grid, ulong worldSeed)
    {
        var counterSet = new HashSet<TileCoord>();
        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
            foreach (var ct in stall.CounterTiles)
                counterSet.Add(ct);

        for (var y = -7; y <= 7; y++)
        {
            for (var x = -72; x <= -46; x++)
            {
                var c = new TileCoord(x, y, 0);
                var isWall = x == -72 || x == -46 || y == -7 || y == 7;
                var ground = c == WorldZonesAndTradeLayout.TradeReturnPortal
                    ? TerrainTileKind.TeleportPortal
                    : (counterSet.Contains(c)
                        ? TerrainTileKind.ShopCounter
                        : (isWall ? TerrainTileKind.StoneWall : TerrainTileKind.TownStone));
                var light = c == WorldZonesAndTradeLayout.TradeReturnPortal ? (byte)5 : (isWall ? (byte)0 : (byte)3);
                SetCityFloor(grid, worldSeed, c, ground, BiomeKind.Fields, light: light,
                    flags: TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion | TileSemanticFlags.HandLocked);
            }
        }
    }

    private static HashSet<(int X, int Y)> PaintSeamlessHighways(
        WorldGrid3D grid,
        ulong worldSeed,
        MacroRegionCoord coord,
        WorldRect2D bounds,
        InfiniteCitySpec city,
        bool isCapital)
    {
        var roadMask = new HashSet<(int X, int Y)>();
        var cx = (city.Bounds.MinX + city.Bounds.MaxX) / 2;
        var cy = (city.Bounds.MinY + city.Bounds.MaxY) / 2;

        // 4 âncoras exatas compartilhadas com as 4 Macro-Regiões vizinhas!
        var northAnchorX = GlobalWorldNoiseField.GetSharedHorizontalRoadAnchorX(worldSeed, coord.RegionX, coord.RegionY - 1);
        var southAnchorX = GlobalWorldNoiseField.GetSharedHorizontalRoadAnchorX(worldSeed, coord.RegionX, coord.RegionY);
        var westAnchorY = GlobalWorldNoiseField.GetSharedVerticalRoadAnchorY(worldSeed, coord.RegionX - 1, coord.RegionY);
        var eastAnchorY = GlobalWorldNoiseField.GetSharedVerticalRoadAnchorY(worldSeed, coord.RegionX, coord.RegionY);

        // Norte: Portão Norte -> Borda Norte (minY)
        PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
            (cx, city.Bounds.MinY - 1),
            (cx, (city.Bounds.MinY + bounds.MinY) / 2),
            (northAnchorX, (city.Bounds.MinY + bounds.MinY) / 2),
            (northAnchorX, bounds.MinY)
        ]);

        // Sul: Portão Sul -> Borda Sul (maxY)
        PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
            (cx, city.Bounds.MaxY + 1),
            (cx, (city.Bounds.MaxY + bounds.MaxY) / 2),
            (southAnchorX, (city.Bounds.MaxY + bounds.MaxY) / 2),
            (southAnchorX, bounds.MaxY)
        ]);

        // Oeste: Portão Oeste -> Borda Oeste (minX), contornando a Área de Comércio na Capital!
        if (isCapital)
        {
            PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
                (city.Bounds.MinX - 1, cy),
                (-38, cy),
                (-38, -14),
                (-82, -14),
                (-82, westAnchorY),
                (bounds.MinX, westAnchorY)
            ]);
            // Leste: Portão Leste -> Borda Leste (maxX), contornando a Arena de Treino na Capital!
            PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
                (city.Bounds.MaxX + 1, cy),
                (44, cy),
                (44, -14),
                (76, -14),
                (76, eastAnchorY),
                (bounds.MaxX, eastAnchorY)
            ]);
        }
        else
        {
            PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
                (city.Bounds.MinX - 1, cy),
                ((city.Bounds.MinX + bounds.MinX) / 2, cy),
                ((city.Bounds.MinX + bounds.MinX) / 2, westAnchorY),
                (bounds.MinX, westAnchorY)
            ]);
            PaintRoadPolyline(grid, worldSeed, bounds, roadMask, TerrainTileKind.CobbleRoad, [
                (city.Bounds.MaxX + 1, cy),
                ((city.Bounds.MaxX + bounds.MaxX) / 2, cy),
                ((city.Bounds.MaxX + bounds.MaxX) / 2, eastAnchorY),
                (bounds.MaxX, eastAnchorY)
            ]);
        }

        return roadMask;
    }

    private static List<WorldRect2D> BuildDisjointPerimeterSectors(WorldRect2D b, bool isCapital)
    {
        // 6 grandes setores 76×76 ao redor do perímetro (zero sobreposição entre si ou com a cidade central!)
        // + 2 setores extras Leste/Oeste nas regiões não-capitais (total 8 setores disjuntos!).
        var list = new List<WorldRect2D>
        {
            new(b.MinX + 8,   b.MinY + 8,   b.MinX + 83,  b.MinY + 83),  // NW (76×76)
            new(b.MaxX - 83,  b.MinY + 8,   b.MaxX - 8,   b.MinY + 83),  // NE (76×76)
            new(b.MinX + 8,   b.MaxY - 83,  b.MinX + 83,  b.MaxY - 8),   // SW (76×76)
            new(b.MaxX - 83,  b.MaxY - 83,  b.MaxX - 8,   b.MaxY - 8),   // SE (76×76)
            new(b.MinX + 90,  b.MinY + 8,   b.MaxX - 90,  b.MinY + 83),  // North-Center (76×76)
            new(b.MinX + 90,  b.MaxY - 83,  b.MaxX - 90,  b.MaxY - 8)    // South-Center (76×76)
        };

        if (!isCapital)
        {
            list.Add(new WorldRect2D(b.MinX + 8,  b.MinY + 90, b.MinX + 83, b.MaxY - 90)); // West-Center (76×76)
            list.Add(new WorldRect2D(b.MaxX - 83, b.MinY + 90, b.MaxX - 8,  b.MaxY - 90)); // East-Center (76×76)
        }

        return list;
    }

    private static InfiniteHuntSpec BuildLargeTibiaHunt(
        WorldGrid3D grid,
        ImmutableWorldContent content,
        WorldGenV3RulesDefinition rules,
        ulong worldSeed,
        MacroRegionCoord coord,
        int huntIndex,
        int totalHuntsInRegion,
        WorldRect2D sector,
        int regionLvlMin,
        int regionLvlMax,
        Dictionary<BiomeKind, BiomeSpecDefinition> biomeMap,
        DeterministicRng rng,
        HashSet<(int X, int Y)> roadMask,
        List<WorldRect2D> protectedRects)
    {
        var scx = (sector.MinX + sector.MaxX) / 2;
        var scy = (sector.MinY + sector.MaxY) / 2;
        var biome = GlobalWorldNoiseField.ResolveBiomeAt(worldSeed, scx, scy);
        var bSpec = biomeMap[biome];

        // Escala o nível da hunt progressivamente dentro da faixa da região
        var t01 = totalHuntsInRegion <= 1 ? 0.5 : huntIndex / (double)(totalHuntsInRegion - 1);
        var huntMinLv = Math.Max(1, (int)Math.Round(regionLvlMin + (t01 * Math.Max(4, (regionLvlMax - regionLvlMin) * 0.72))));
        var huntMaxLv = Math.Max(huntMinLv + 4, huntMinLv + Math.Max(5, (regionLvlMax - regionLvlMin) / 3));

        // Especialização da Hunt (Opção A: XP / Ouro / Loot; ~85% 1 foco, ~15% 2 focos, 0% 3 focos!)
        HuntRewardFocusKind focus;
        if (huntIndex < 3)
        {
            // Garante sempre ao menos 1 hunt de XP, 1 de Ouro e 1 de Loot por Macro-Região!
            focus = huntIndex switch
            {
                0 => HuntRewardFocusKind.Xp,
                1 => HuntRewardFocusKind.Gold,
                _ => HuntRewardFocusKind.Loot
            };
        }
        else if (rng.NextDouble01() < rules.DualFocusHuntChance)
        {
            focus = rng.NextInt(0, 3) switch
            {
                0 => HuntRewardFocusKind.XpAndLoot,
                1 => HuntRewardFocusKind.GoldAndLoot,
                _ => HuntRewardFocusKind.XpAndGold
            };
        }
        else
        {
            focus = rng.NextInt(0, 3) switch
            {
                0 => HuntRewardFocusKind.Xp,
                1 => HuntRewardFocusKind.Gold,
                _ => HuntRewardFocusKind.Loot
            };
        }

        // Regra estrita de variedades de monstros: 1–3 variedades, sendo 1 a maioria (~60% mono, ~28% 2, ~12% 3)
        var speciesRoll = rng.NextDouble01();
        var speciesCount = speciesRoll < rules.SingleSpeciesHuntChance
            ? 1
            : (speciesRoll < rules.SingleSpeciesHuntChance + rules.DualSpeciesHuntChance ? 2 : 3);
        var monsterPool = PickBiomeHuntMonsters(content, bSpec, speciesCount, rng);

        // Escolhe o arquétipo clássico estilo Tibia:
        // Setores N/S/L/O centrais (cortados pela rodovia na superfície) sempre usam Caverna Subterrânea (Z=-1..-2)
        // para não colidir com a rodovia; os 4 cantos variam entre Caverna Multi-Andar, Fortaleza/Torre e Bacia Aberta!
        var regionCenterX = (coord.RegionX * 256);
        var regionCenterY = (coord.RegionY * 256);
        var isCardinalBand = Math.Abs(scx - regionCenterX) < 42 || Math.Abs(scy - regionCenterY) < 42;
        var archRoll = isCardinalBand ? 0 : rng.NextInt(0, 3);
        var archetype = archRoll switch
        {
            0 => "CaveLoop",
            1 => "FortressTower",
            _ => "OpenBasin"
        };

        var huntId = $"hunt_v3_{coord.RegionX}_{coord.RegionY}_{huntIndex + 1}";
        var extentSqm = Math.Clamp(rng.NextInt(rules.HuntMinExtentSqm, rules.HuntMaxExtentSqm + 1), 64, 96);

        var waypoints = new List<TileCoord>();
        TileCoord entranceTile;
        TileCoord safePocketTile;
        TileCoord bossAnchorTile;
        int floorCount;

        if (archetype == "CaveLoop")
        {
            // Entrada emoldurada na superfície (deslocada da rodovia se em faixa cardinal!) + 2 andares subterrâneos (Z=-1 e Z=-2) de 68×68!
            var mouthX = isCardinalBand ? Math.Clamp(sector.MinX + 18, sector.MinX + 12, sector.MaxX - 12) : scx;
            var mouthY = isCardinalBand ? Math.Clamp(sector.MinY + 18, sector.MinY + 12, sector.MaxY - 12) : scy;
            if (Math.Abs(mouthX - regionCenterX) < 22) mouthX = sector.MinX + 14;
            if (Math.Abs(mouthY - regionCenterY) < 22) mouthY = sector.MinY + 14;

            entranceTile = new TileCoord(mouthX, mouthY + 4, 0);
            safePocketTile = new TileCoord(mouthX, mouthY + 2, 0);
            StampCaveMouthSurface(grid, worldSeed, new TileCoord(mouthX, mouthY, 0), biome, bSpec);
            protectedRects.Add(new WorldRect2D(mouthX - 7, mouthY - 6, mouthX + 7, mouthY + 7));

            // Z = -1: Grande salão em Circuito Fechado Figura-8 de 68×68 SQMs!
            var subBounds = new WorldRect2D(sector.MinX + 3, sector.MinY + 3, sector.MaxX - 3, sector.MaxY - 3);
            var stairDownToF2 = new TileCoord(subBounds.MaxX - 10, subBounds.MaxY - 10, -1);
            CarveSubterraneanTibiaLoopFloor(grid, worldSeed, subBounds, floorZ: -1, biome, bSpec.CaveGround,
                stairUpTile: new TileCoord(mouthX, mouthY, -1), stairDownTile: stairDownToF2, waypoints);

            // Z = -2: Segundo andar ainda mais amplo com Câmara do Boss de 1 hora!
            CarveSubterraneanTibiaLoopFloor(grid, worldSeed, subBounds, floorZ: -2, biome, bSpec.CaveGround,
                stairUpTile: new TileCoord(stairDownToF2.X, stairDownToF2.Y, -2), stairDownTile: null, waypoints);

            bossAnchorTile = new TileCoord(subBounds.MinX + 12, subBounds.MaxY - 12, -2);
            StampBossAltarDecor(grid, worldSeed, bossAnchorTile, biome, bSpec.CaveGround);
            floorCount = 2;
        }
        else if (archetype == "FortressTower")
        {
            // Fortaleza / Torre Multi-Andar estilo Tibia (Z=0 pátio 46×46 + Z=+1 e Z=+2 em circuito fechado = 3 andares!)
            var fortBounds = new WorldRect2D(scx - 23, scy - 23, scx + 23, scy + 23);
            protectedRects.Add(ExpandRect(fortBounds, 3));
            entranceTile = new TileCoord(scx, fortBounds.MaxY + 2, 0);
            safePocketTile = new TileCoord(scx, fortBounds.MaxY - 2, 0);

            var stair01 = new TileCoord(fortBounds.MinX + 8, fortBounds.MinY + 8, 0);
            var stair12 = new TileCoord(fortBounds.MaxX - 8, fortBounds.MaxY - 8, 1);

            CarveFortressFloor(grid, worldSeed, fortBounds, floorZ: 0, biome, bSpec.WallStyleProp, isGroundFloor: true,
                stairUpTile: stair01, stairDownTile: null, waypoints);
            CarveFortressFloor(grid, worldSeed, ExpandRect(fortBounds, -4), floorZ: 1, biome, bSpec.WallStyleProp, isGroundFloor: false,
                stairUpTile: stair12, stairDownTile: new TileCoord(stair01.X, stair01.Y, 1), waypoints);
            CarveFortressFloor(grid, worldSeed, ExpandRect(fortBounds, -8), floorZ: 2, biome, bSpec.WallStyleProp, isGroundFloor: false,
                stairUpTile: null, stairDownTile: new TileCoord(stair12.X, stair12.Y, 2), waypoints);

            bossAnchorTile = new TileCoord(scx, scy, 2);
            StampBossAltarDecor(grid, worldSeed, bossAnchorTile, biome, TerrainTileKind.DungeonFloor);
            floorCount = 3;
        }
        else
        {
            // Grande Bacia / Território Aberto de Caça em Superfície (68×68) + Sub-Covil (Z=-1) = 2 andares!
            var basinBounds = new WorldRect2D(sector.MinX + 4, sector.MinY + 4, sector.MaxX - 4, sector.MaxY - 4);
            protectedRects.Add(ExpandRect(basinBounds, 2));
            entranceTile = new TileCoord(scx, basinBounds.MaxY + 1, 0);
            safePocketTile = new TileCoord(scx, basinBounds.MaxY - 3, 0);

            var subEntry = new TileCoord(scx, basinBounds.MinY + 10, 0);
            CarveOpenBasinSurfaceLoop(grid, worldSeed, basinBounds, biome, bSpec, subEntry, waypoints);
            var lairBounds = new WorldRect2D(scx - 24, scy - 24, scx + 24, scy + 24);
            CarveSubterraneanTibiaLoopFloor(grid, worldSeed, lairBounds, floorZ: -1, biome, bSpec.CaveGround,
                stairUpTile: new TileCoord(subEntry.X, subEntry.Y, -1), stairDownTile: null, waypoints);

            bossAnchorTile = new TileCoord(lairBounds.MaxX - 10, lairBounds.MaxY - 10, -1);
            StampBossAltarDecor(grid, worldSeed, bossAnchorTile, biome, bSpec.CaveGround);
            floorCount = 2;
        }

        // Placa identificadora na entrada + ramal de estrada 3 SQMs ligando à rodovia principal!
        var signPos = new TileCoord(entranceTile.X - 2, entranceTile.Y, 0);
        if (grid.IsWalkableTerrain(signPos))
            SetCityProp(grid, worldSeed, signPos, bSpec.PrimaryGround, TilePropKind.Signpost, biome, light: 3);

        ConnectPointToNearestRoadOrCenter(grid, worldSeed, GlobalWorldNoiseField.GetRegionBounds(coord.RegionX, coord.RegionY),
            roadMask, entranceTile, TerrainTileKind.Dirt);

        // Distribui 38 a 66 monstros de grind fluido ao longo de todos os andares da hunt!
        // Hunts de XP possuem maior densidade e respawn mais rápido (exatamente como no Tibia!)
        var isXpFocus = focus is HuntRewardFocusKind.Xp or HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.XpAndLoot;
        var spawnCount = isXpFocus
            ? rng.NextInt(50, 68)
            : rng.NextInt(38, 54);
        var respawnSec = isXpFocus ? 38 : 54;
        var respawnTicks = SimClock.MsToTicks(respawnSec * 1000);

        var spawns = new List<InfiniteMonsterSpawnSpec>(spawnCount);
        var usedTiles = new HashSet<TileCoord>();
        for (var si = 0; si < spawnCount && waypoints.Count > 0; si++)
        {
            var wp = waypoints[(si * 7 + rng.NextInt(0, waypoints.Count)) % waypoints.Count];
            var jitterX = rng.NextInt(-3, 4);
            var jitterY = rng.NextInt(-3, 4);
            var pos = new TileCoord(wp.X + jitterX, wp.Y + jitterY, wp.Z);
            if (!grid.IsWalkableTerrain(pos) || pos.ChebyshevDistance2D(safePocketTile) <= 4 || !usedTiles.Add(pos))
                pos = wp;

            // Distribuição natural: em hunts de 2–3 espécies, a 1ª espécie é predominante (~65%), demais complementam
            string tmplId;
            if (monsterPool.Count == 1)
                tmplId = monsterPool[0];
            else if (monsterPool.Count == 2)
                tmplId = (si % 3 == 0) ? monsterPool[1] : monsterPool[0];
            else
                tmplId = (si % 5 == 0) ? monsterPool[2] : (si % 3 == 0 ? monsterPool[1] : monsterPool[0]);

            var monLv = Math.Clamp(huntMinLv + (si % Math.Max(1, huntMaxLv - huntMinLv + 1)), huntMinLv, huntMaxLv);
            spawns.Add(new InfiniteMonsterSpawnSpec(
                $"{huntId}_m_{si + 1:D2}",
                tmplId,
                monLv,
                pos,
                respawnTicks,
                OwningHuntId: huntId,
                HuntFocus: focus));
        }

        // Boss da Hunt (spawna a cada 1 hora exata = 3600s!)
        var bossTemplateId = PickBossTemplateForBiome(content, bSpec, rng);
        var bossLevel = huntMaxLv + Math.Max(6, huntMaxLv / 8);

        var primaryMonName = content.Monsters.TryGetValue(monsterPool[0], out var pm)
            ? content.Glossary.Resolve(pm.NameKey)
            : monsterPool[0];
        var prefix = archetype switch
        {
            "CaveLoop" => HuntCaveNames[rng.NextInt(0, HuntCaveNames.Length)],
            "FortressTower" => HuntFortressNames[rng.NextInt(0, HuntFortressNames.Length)],
            _ => HuntBasinNames[rng.NextInt(0, HuntBasinNames.Length)]
        };
        var title = $"{prefix} de {primaryMonName}";

        return new InfiniteHuntSpec(
            huntId,
            title,
            biome,
            huntMinLv,
            huntMaxLv,
            focus,
            archetype,
            extentSqm,
            floorCount,
            entranceTile,
            safePocketTile,
            waypoints,
            monsterPool,
            bossTemplateId,
            bossAnchorTile,
            bossLevel,
            spawns);
    }

    private static InfiniteDungeonSpec BuildMultiFloorDungeon(
        WorldGrid3D grid,
        ImmutableWorldContent content,
        WorldGenV3RulesDefinition rules,
        ulong worldSeed,
        MacroRegionCoord coord,
        int dungeonIndex,
        WorldRect2D sector,
        int recommendedLevel,
        Dictionary<BiomeKind, BiomeSpecDefinition> biomeMap,
        DeterministicRng rng,
        HashSet<(int X, int Y)> roadMask,
        List<WorldRect2D> protectedRects)
    {
        var scx = (sector.MinX + sector.MaxX) / 2;
        var scy = (sector.MinY + sector.MaxY) / 2;
        var biome = GlobalWorldNoiseField.ResolveBiomeAt(worldSeed, scx, scy);
        var bSpec = biomeMap[biome];

        var dngId = $"dng_v3_{coord.RegionX}_{coord.RegionY}_{dungeonIndex + 1}";
        var dngTitle = $"{DungeonPrefixes[rng.NextInt(0, DungeonPrefixes.Length)]} {CityRoots[rng.NextInt(0, CityRoots.Length)]}";

        // Desloca a entrada da superfície se o setor estiver no eixo cardinal da rodovia
        var regionCenterX = coord.RegionX * 256;
        var regionCenterY = coord.RegionY * 256;
        var entX = Math.Abs(scx - regionCenterX) < 24 ? sector.MinX + 18 : scx;
        var entY = Math.Abs(scy - regionCenterY) < 24 ? sector.MinY + 18 : scy;

        var stairSurface = new TileCoord(entX, entY, 0);
        var waystonePos = new TileCoord(entX + 4, entY + 2, 0);
        var waystoneArrival = new TileCoord(entX + 4, entY + 3, 0);
        var surfaceReturn = new TileCoord(entX, entY + 3, 0);

        // Pavilhão da Entrada da Dungeon na Superfície + WAYSTONE DA DUNGEON!
        StampDungeonSurfacePavilion(grid, worldSeed, stairSurface, waystonePos, biome, bSpec);
        protectedRects.Add(new WorldRect2D(entX - 8, entY - 7, entX + 9, entY + 8));

        ConnectPointToNearestRoadOrCenter(grid, worldSeed, GlobalWorldNoiseField.GetRegionBounds(coord.RegionX, coord.RegionY),
            roadMask, new TileCoord(entX, entY + 5, 0), TerrainTileKind.CobbleRoad);

        var waystone = new WaystoneSpec(
            $"ws_dng_{coord.RegionX}_{coord.RegionY}_{dungeonIndex + 1}",
            dngTitle,
            Kind: 1,
            biome,
            recommendedLevel,
            waystonePos,
            waystoneArrival);

        // Dungeons v2: profundidade dinâmica aproveitando todo o WorldGrid3D (Z = -1 .. -6)!
        // Iniciante (<=20): 3 andares | Médio (21..65): 4 andares | Alto (66..130): 5 andares | Endgame (>130): 6 andares!
        var floorCount = recommendedLevel <= 20 ? 3
                       : recommendedLevel <= 65 ? 4
                       : recommendedLevel <= 130 ? 5
                       : 6;
        var targetRoomsPerFloor = recommendedLevel <= 20 ? 7
                                : recommendedLevel <= 130 ? 8
                                : 9;

        // 3 a 4 espécies táticas (melee, ranged/caster, flanqueador, tanque) para encontros desafiadores!
        var dungeonMonsterPool = PickDungeonMonsterRoster(content, bSpec, desiredCount: 4, rng);
        var guardianMonster = dungeonMonsterPool[0];
        var eliteMonster = dungeonMonsterPool.Count > 1 ? dungeonMonsterPool[^1] : dungeonMonsterPool[0];
        var miniBossTemplate = PickBossTemplateForBiome(content, bSpec, rng);

        var guardedChests = new List<GuardedDungeonChestSpec>();
        var allSpawns = new List<InfiniteMonsterSpawnSpec>();

        var prevStairX = entX;
        var prevStairY = entY;
        var dngBounds = new WorldRect2D(sector.MinX + 1, sector.MinY + 1, sector.MaxX - 1, sector.MaxY - 1);

        for (var f = 1; f <= floorCount; f++)
        {
            var z = (sbyte)(-f);
            var isFinalBossFloor = f == floorCount;
            var floorLevel = recommendedLevel + ((f - 1) * Math.Max(2, recommendedLevel / 14));

            if (!isFinalBossFloor)
            {
                var hasFloorMiniBoss = (f % 2 == 0); // Mini-Bosses em Z = -2 e Z = -4!
                var vaultCount = targetRoomsPerFloor >= 8 ? 3 : 2;

                CarveEpicDungeonFloor(
                    grid,
                    worldSeed,
                    dngBounds,
                    z,
                    biome,
                    targetRoomsPerFloor,
                    vaultCount,
                    hasFloorMiniBoss,
                    rules.DungeonTrapsEnabled,
                    stairUpTile: new TileCoord(prevStairX, prevStairY, z),
                    rng,
                    out var stairDownTile,
                    out var vaultSpecs,
                    out var combatHallPacks,
                    out var miniBossTile,
                    out var miniBossChestTile,
                    out var miniBossGuardTiles);

                // 1. Câmaras de Tesouro Protegido (2 a 3 por andar, 5 a 7 guardiões incluindo Elites cada!)
                for (var vi = 0; vi < vaultSpecs.Count; vi++)
                {
                    var (chestTile, guardTiles) = vaultSpecs[vi];
                    var chestId = $"{dngId}_chest_f{f}_v{vi + 1}";
                    guardedChests.Add(new GuardedDungeonChestSpec(
                        chestId,
                        dngId,
                        chestTile,
                        IsBossChest: false,
                        floorLevel + 2,
                        rules.DungeonMinorChestCooldownSeconds,
                        guardTiles,
                        guardianMonster));

                    for (var gi = 0; gi < guardTiles.Count; gi++)
                    {
                        var isEliteGuard = gi < 2;
                        var tmpl = isEliteGuard ? eliteMonster : dungeonMonsterPool[gi % dungeonMonsterPool.Count];
                        allSpawns.Add(new InfiniteMonsterSpawnSpec(
                            $"{chestId}_guard_{gi + 1}",
                            tmpl,
                            floorLevel + (isEliteGuard ? 3 : 1),
                            guardTiles[gi],
                            RespawnTicks: SimClock.MsToTicks(180_000),
                            GuardedChestId: chestId,
                            OwningDungeonId: dngId,
                            IsElite: isEliteGuard,
                            DungeonFloorDepth: f));
                    }
                }

                // 2. Mini-Boss de Andar (nos andares pares Z=-2, Z=-4) + Escolta + Baú do Mini-Boss!
                if (hasFloorMiniBoss && miniBossTile is { } mbTile && miniBossChestTile is { } mbChestTile)
                {
                    var mbChestId = $"{dngId}_miniboss_chest_f{f}";
                    var mbGuardsAll = new List<TileCoord> { mbTile };
                    mbGuardsAll.AddRange(miniBossGuardTiles);

                    guardedChests.Add(new GuardedDungeonChestSpec(
                        mbChestId,
                        dngId,
                        mbChestTile,
                        IsBossChest: false,
                        floorLevel + 5,
                        rules.DungeonMinorChestCooldownSeconds,
                        mbGuardsAll,
                        miniBossTemplate));

                    allSpawns.Add(new InfiniteMonsterSpawnSpec(
                        $"{dngId}_miniboss_f{f}",
                        miniBossTemplate,
                        floorLevel + 4,
                        mbTile,
                        RespawnTicks: SimClock.MsToTicks(420_000),
                        GuardedChestId: mbChestId,
                        OwningDungeonId: dngId,
                        IsElite: true,
                        DungeonFloorDepth: f,
                        IsDungeonMiniBoss: true));

                    for (var gi = 0; gi < miniBossGuardTiles.Count; gi++)
                    {
                        allSpawns.Add(new InfiniteMonsterSpawnSpec(
                            $"{dngId}_miniboss_f{f}_escort_{gi + 1}",
                            eliteMonster,
                            floorLevel + 2,
                            miniBossGuardTiles[gi],
                            RespawnTicks: SimClock.MsToTicks(240_000),
                            GuardedChestId: mbChestId,
                            OwningDungeonId: dngId,
                            IsElite: true,
                            DungeonFloorDepth: f));
                    }
                }

                // 3. Packs Densos de Combate & Emboscada nos Salões e Corredores (6 a 9 inimigos por sala + Elites!)
                var mobSeq = 0;
                for (var pi = 0; pi < combatHallPacks.Count; pi++)
                {
                    var pack = combatHallPacks[pi];
                    for (var mi = 0; mi < pack.Count; mi++)
                    {
                        mobSeq++;
                        var isChampion = mi == 0 || (pack.Count >= 7 && mi == 1);
                        var tmpl = isChampion
                            ? eliteMonster
                            : dungeonMonsterPool[(mobSeq + pi) % dungeonMonsterPool.Count];
                        allSpawns.Add(new InfiniteMonsterSpawnSpec(
                            $"{dngId}_f{f}_m_{mobSeq:D2}",
                            tmpl,
                            floorLevel + (isChampion ? 2 : 0),
                            pack[mi],
                            RespawnTicks: SimClock.MsToTicks(150_000),
                            OwningDungeonId: dngId,
                            IsElite: isChampion,
                            DungeonFloorDepth: f));
                    }
                }

                prevStairX = stairDownTile.X;
                prevStairY = stairDownTile.Y;
            }
            else
            {
                // Último Andar: Antessala + Gauntlet + Grande Arena do Boss Final (27×25) + Escolta de Elite +
                // Baú Supremo + 2 Baús Laterais de Tributos + Portal de Retorno à Waystone!
                var arenaCenterX = (dngBounds.MinX + dngBounds.MaxX) / 2;
                var arenaCenterY = (dngBounds.MinY + dngBounds.MaxY) / 2;
                var bossTile = new TileCoord(arenaCenterX, arenaCenterY, z);
                var bossChestTile = new TileCoord(arenaCenterX, arenaCenterY - 10, z);
                var exitPortalTile = new TileCoord(arenaCenterX + 4, arenaCenterY - 10, z);
                var leftTributeTile = new TileCoord(arenaCenterX - 11, arenaCenterY - 9, z);
                var rightTributeTile = new TileCoord(arenaCenterX + 11, arenaCenterY - 9, z);

                CarveDungeonBossSanctumFloor(
                    grid, worldSeed, dngBounds, z, biome,
                    stairUpTile: new TileCoord(prevStairX, prevStairY, z),
                    bossCenter: bossTile,
                    bossChestTile: bossChestTile,
                    exitPortalTile: exitPortalTile,
                    leftTributeChestTile: leftTributeTile,
                    rightTributeChestTile: rightTributeTile,
                    out var gauntletTiles);

                var finalBossTemplate = PickBossTemplateForBiome(content, bSpec, rng);
                var finalBossLevel = recommendedLevel + Math.Max(8, floorCount * 3);
                var bossChestId = $"{dngId}_boss_chest";

                // Escolta de Elite do Boss Final (2 iniciante, 3 intermediário, 4 endgame)
                var escortCount = recommendedLevel <= 20 ? 2 : (recommendedLevel <= 110 ? 3 : 4);
                TileCoord[] escortCandidates =
                [
                    new(bossTile.X - 4, bossTile.Y + 2, z),
                    new(bossTile.X + 4, bossTile.Y + 2, z),
                    new(bossTile.X - 4, bossTile.Y - 2, z),
                    new(bossTile.X + 4, bossTile.Y - 2, z)
                ];
                var bossGuardianTiles = new List<TileCoord> { bossTile };
                for (var ei = 0; ei < escortCount; ei++)
                    bossGuardianTiles.Add(escortCandidates[ei]);

                guardedChests.Add(new GuardedDungeonChestSpec(
                    bossChestId,
                    dngId,
                    bossChestTile,
                    IsBossChest: true,
                    finalBossLevel,
                    rules.DungeonBossChestCooldownSeconds,
                    bossGuardianTiles,
                    finalBossTemplate));

                // Boss Final (vinculado ao Baú Supremo — exige derrotar o Boss Final + Escolta!)
                allSpawns.Add(new InfiniteMonsterSpawnSpec(
                    $"{dngId}_final_boss",
                    finalBossTemplate,
                    finalBossLevel,
                    bossTile,
                    RespawnTicks: Math.Max(300, rules.DungeonBossRespawnSeconds) * SimClock.TickRateHz,
                    GuardedChestId: bossChestId,
                    OwningDungeonId: dngId,
                    IsDungeonFinalBoss: true,
                    IsElite: true,
                    DungeonFloorDepth: f));

                for (var ei = 0; ei < escortCount; ei++)
                {
                    allSpawns.Add(new InfiniteMonsterSpawnSpec(
                        $"{dngId}_boss_escort_{ei + 1}",
                        eliteMonster,
                        floorLevel + 2,
                        escortCandidates[ei],
                        RespawnTicks: Math.Max(300, rules.DungeonBossRespawnSeconds) * SimClock.TickRateHz,
                        GuardedChestId: bossChestId,
                        OwningDungeonId: dngId,
                        IsElite: true,
                        DungeonFloorDepth: f));
                }

                // 2 Baús Laterais de Tributos na Arena (cada um com 2 Guardas de Elite próprios)
                var leftTribId = $"{dngId}_tribute_left";
                TileCoord[] leftGuards = [new(leftTributeTile.X + 1, leftTributeTile.Y + 3, z), new(leftTributeTile.X + 3, leftTributeTile.Y + 2, z)];
                guardedChests.Add(new GuardedDungeonChestSpec(leftTribId, dngId, leftTributeTile, IsBossChest: false, floorLevel + 3, rules.DungeonMinorChestCooldownSeconds, leftGuards, eliteMonster));
                for (var i = 0; i < leftGuards.Length; i++)
                {
                    allSpawns.Add(new InfiniteMonsterSpawnSpec(
                        $"{leftTribId}_g_{i + 1}", eliteMonster, floorLevel + 2, leftGuards[i],
                        SimClock.MsToTicks(300_000), GuardedChestId: leftTribId, OwningDungeonId: dngId, IsElite: true, DungeonFloorDepth: f));
                }

                var rightTribId = $"{dngId}_tribute_right";
                TileCoord[] rightGuards = [new(rightTributeTile.X - 1, rightTributeTile.Y + 3, z), new(rightTributeTile.X - 3, rightTributeTile.Y + 2, z)];
                guardedChests.Add(new GuardedDungeonChestSpec(rightTribId, dngId, rightTributeTile, IsBossChest: false, floorLevel + 3, rules.DungeonMinorChestCooldownSeconds, rightGuards, eliteMonster));
                for (var i = 0; i < rightGuards.Length; i++)
                {
                    allSpawns.Add(new InfiniteMonsterSpawnSpec(
                        $"{rightTribId}_g_{i + 1}", eliteMonster, floorLevel + 2, rightGuards[i],
                        SimClock.MsToTicks(300_000), GuardedChestId: rightTribId, OwningDungeonId: dngId, IsElite: true, DungeonFloorDepth: f));
                }

                // Gauntlet Pré-Boss na Antessala e corredor de acesso
                for (var gi = 0; gi < gauntletTiles.Count; gi++)
                {
                    var isChamp = gi < 2;
                    allSpawns.Add(new InfiniteMonsterSpawnSpec(
                        $"{dngId}_gauntlet_{gi + 1}",
                        isChamp ? eliteMonster : dungeonMonsterPool[gi % dungeonMonsterPool.Count],
                        floorLevel + (isChamp ? 2 : 0),
                        gauntletTiles[gi],
                        RespawnTicks: SimClock.MsToTicks(180_000),
                        OwningDungeonId: dngId,
                        IsElite: isChamp,
                        DungeonFloorDepth: f));
                }

                return new InfiniteDungeonSpec(
                    dngId,
                    dngTitle,
                    biome,
                    recommendedLevel,
                    stairSurface,
                    waystone,
                    floorCount,
                    guardedChests,
                    bossTile,
                    finalBossTemplate,
                    finalBossLevel,
                    exitPortalTile,
                    surfaceReturn,
                    allSpawns);
            }
        }

        // Inalcançável pois floorCount >= 3 sempre executa o ramo isFinalBossFloor
        throw new InvalidOperationException("Falha ao construir andar do Boss Final da dungeon.");
    }

    // =========================================================================
    // CONSTRUTORES DE GEOMETRIA TIBIA (CAVERNAS EM LOOP, FORTALEZAS, BACIAS & DUNGEONS)
    // =========================================================================

    private static void StampCaveMouthSurface(
        WorldGrid3D grid,
        ulong worldSeed,
        TileCoord stairPos,
        BiomeKind biome,
        BiomeSpecDefinition bSpec)
    {
        for (var dy = -4; dy <= 5; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                var c = new TileCoord(stairPos.X + dx, stairPos.Y + dy, 0);
                var isArchWall = (dy == -4 || (dy <= 1 && (dx == -4 || dx == 4)));
                if (isArchWall)
                {
                    SetCityFloor(grid, worldSeed, c, TerrainTileKind.StoneWall, biome, flags: TileSemanticFlags.InsideStructure);
                }
                else
                {
                    SetCityFloor(grid, worldSeed, c, dy <= 2 ? bSpec.CaveGround : TerrainTileKind.Dirt, biome,
                        flags: dy <= 2 ? TileSemanticFlags.SafeRestPocket : TileSemanticFlags.None);
                }
            }
        }

        SetCityFloor(grid, worldSeed, stairPos, TerrainTileKind.StairsDown, biome, light: 3, flags: TileSemanticFlags.SafeRestPocket);
        SetCityProp(grid, worldSeed, new TileCoord(stairPos.X - 3, stairPos.Y + 2, 0), TerrainTileKind.Dirt, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(stairPos.X + 3, stairPos.Y + 2, 0), TerrainTileKind.Dirt, TilePropKind.FlameLamppost, biome, light: 5);
    }

    private static void CarveSubterraneanTibiaLoopFloor(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        sbyte floorZ,
        BiomeKind biome,
        TerrainTileKind caveFloor,
        TileCoord stairUpTile,
        TileCoord? stairDownTile,
        List<TileCoord> outWaypoints)
    {
        // 1. Preenche o bloco subterrâneo sólido com paredes de pedra/rocha
        for (var y = b.MinY; y <= b.MaxY; y++)
        {
            for (var x = b.MinX; x <= b.MaxX; x++)
            {
                SetCityFloor(grid, worldSeed, new TileCoord(x, y, floorZ), TerrainTileKind.StoneWall, biome);
            }
        }

        var cx = (b.MinX + b.MaxX) / 2;
        var cy = (b.MinY + b.MaxY) / 2;
        var ringMinX = b.MinX + 6;
        var ringMaxX = b.MaxX - 6;
        var ringMinY = b.MinY + 6;
        var ringMaxY = b.MaxY - 6;

        // 2. Circuito Fechado em Figura-8 / Anel Perimetral + Cruz Central (corredores largos 6-8 SQMs + 8 salões amplos!)
        CarveCorridorRect(grid, worldSeed, ringMinX, ringMinY, ringMaxX, ringMinY + 6, floorZ, biome, caveFloor); // Norte
        CarveCorridorRect(grid, worldSeed, ringMinX, ringMaxY - 6, ringMaxX, ringMaxY, floorZ, biome, caveFloor); // Sul
        CarveCorridorRect(grid, worldSeed, ringMinX, ringMinY, ringMinX + 6, ringMaxY, floorZ, biome, caveFloor); // Oeste
        CarveCorridorRect(grid, worldSeed, ringMaxX - 6, ringMinY, ringMaxX, ringMaxY, floorZ, biome, caveFloor); // Leste
        CarveCorridorRect(grid, worldSeed, cx - 3, ringMinY, cx + 3, ringMaxY, floorZ, biome, caveFloor);         // Ponte N-S
        CarveCorridorRect(grid, worldSeed, ringMinX, cy - 3, ringMaxX, cy + 3, floorZ, biome, caveFloor);         // Ponte L-O

        // 3. 9 grandes salões de caça (13×13) com pilares centrais táticos para kiting/AoE!
        int[] rxList = [ringMinX + 4, cx, ringMaxX - 4];
        int[] ryList = [ringMinY + 4, cy, ringMaxY - 4];
        foreach (var ryy in ryList)
        {
            foreach (var rxx in rxList)
            {
                CarveCorridorRect(grid, worldSeed, rxx - 6, ryy - 6, rxx + 6, ryy + 6, floorZ, biome, caveFloor);
                // Pilares táticos simétricos para linha de visão e kiting estilo Tibia
                if (Math.Abs(rxx - stairUpTile.X) > 4 || Math.Abs(ryy - stairUpTile.Y) > 4)
                {
                    SetCityFloor(grid, worldSeed, new TileCoord(rxx - 2, ryy - 2, floorZ), TerrainTileKind.StoneWall, biome);
                    SetCityFloor(grid, worldSeed, new TileCoord(rxx + 2, ryy + 2, floorZ), TerrainTileKind.StoneWall, biome);
                }
                // Tochas suaves nos salões para legibilidade e clima de caverna
                SetCityProp(grid, worldSeed, new TileCoord(rxx - 5, ryy - 5, floorZ), caveFloor, TilePropKind.CampfireLit, biome, light: 4);

                outWaypoints.Add(new TileCoord(rxx, ryy, floorZ));
                outWaypoints.Add(new TileCoord(rxx + 3, ryy - 3, floorZ));
                outWaypoints.Add(new TileCoord(rxx - 3, ryy + 3, floorZ));
            }
        }

        // 4. Conecta escada de subida e garante chegada 100% livre em (stairUp.X, stairUp.Y + 1, floorZ)!
        var clampedUp = new TileCoord(
            Math.Clamp(stairUpTile.X, b.MinX + 3, b.MaxX - 3),
            Math.Clamp(stairUpTile.Y, b.MinY + 3, b.MaxY - 4),
            floorZ);
        CarveCorridorRect(grid, worldSeed, clampedUp.X - 2, clampedUp.Y - 2, clampedUp.X + 2, clampedUp.Y + 3, floorZ, biome, caveFloor);
        CarveLCorridor(grid, worldSeed, clampedUp.X, clampedUp.Y, cx, cy, floorZ, biome, caveFloor, halfWidth: 2);
        SetCityFloor(grid, worldSeed, stairUpTile, TerrainTileKind.StairsUp, biome, light: 4, flags: TileSemanticFlags.SafeRestPocket);
        SetCityFloor(grid, worldSeed, new TileCoord(stairUpTile.X, stairUpTile.Y + 1, floorZ), caveFloor, biome, light: 3, flags: TileSemanticFlags.SafeRestPocket);

        // 5. Escada de descida para o andar seguinte (quando houver)
        if (stairDownTile is { } down)
        {
            CarveCorridorRect(grid, worldSeed, down.X - 2, down.Y - 2, down.X + 2, down.Y + 3, floorZ, biome, caveFloor);
            CarveLCorridor(grid, worldSeed, down.X, down.Y, cx, cy, floorZ, biome, caveFloor, halfWidth: 2);
            SetCityFloor(grid, worldSeed, down, TerrainTileKind.StairsDown, biome, light: 4);
            SetCityFloor(grid, worldSeed, new TileCoord(down.X, down.Y + 1, floorZ), caveFloor, biome, light: 3);
        }
    }

    private static void CarveFortressFloor(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        sbyte floorZ,
        BiomeKind biome,
        TilePropKind wallProp,
        bool isGroundFloor,
        TileCoord? stairUpTile,
        TileCoord? stairDownTile,
        List<TileCoord> outWaypoints)
    {
        var cx = (b.MinX + b.MaxX) / 2;
        var cy = (b.MinY + b.MaxY) / 2;
        var floorKind = floorZ == 0 ? TerrainTileKind.TownStone : TerrainTileKind.WoodFloor;
        if (floorZ == 0) floorKind = TerrainTileKind.CobbleRoad; // Fora de PZ para permitir combate!

        for (var y = b.MinY; y <= b.MaxY; y++)
        {
            for (var x = b.MinX; x <= b.MaxX; x++)
            {
                var isWall = x == b.MinX || x == b.MaxX || y == b.MinY || y == b.MaxY;
                var isSouthGate = isGroundFloor && y == b.MaxY && Math.Abs(x - cx) <= 2;
                if (isWall && !isSouthGate)
                {
                    if (wallProp == TilePropKind.None)
                        SetCityFloor(grid, worldSeed, new TileCoord(x, y, floorZ), TerrainTileKind.StoneWall, biome, flags: TileSemanticFlags.InsideStructure);
                    else
                        SetCityProp(grid, worldSeed, new TileCoord(x, y, floorZ), floorKind, wallProp, biome, 0, TileSemanticFlags.InsideStructure);
                }
                else
                {
                    SetCityFloor(grid, worldSeed, new TileCoord(x, y, floorZ), floorKind, biome, light: 2, flags: TileSemanticFlags.InsideStructure | TileSemanticFlags.HuntMainLoop);
                }
            }
        }

        // Divisórias internas em cruz com passagens largas de 5 SQMs criando circuito interno de salas!
        for (var x = b.MinX + 1; x <= b.MaxX - 1; x++)
        {
            if (Math.Abs(x - cx) <= 3 || Math.Abs(x - (b.MinX + 7)) <= 2 || Math.Abs(x - (b.MaxX - 7)) <= 2)
                continue;
            SetCityFloor(grid, worldSeed, new TileCoord(x, cy, floorZ), TerrainTileKind.StoneWall, biome, flags: TileSemanticFlags.InsideStructure);
        }
        for (var y = b.MinY + 1; y <= b.MaxY - 1; y++)
        {
            if (Math.Abs(y - cy) <= 3 || Math.Abs(y - (b.MinY + 7)) <= 2 || Math.Abs(y - (b.MaxY - 7)) <= 2)
                continue;
            SetCityFloor(grid, worldSeed, new TileCoord(cx, y, floorZ), TerrainTileKind.StoneWall, biome, flags: TileSemanticFlags.InsideStructure);
        }

        // Waypoints em loop nos 4 salões do andar
        int[] qx = [(b.MinX + cx) / 2, (b.MaxX + cx) / 2];
        int[] qy = [(b.MinY + cy) / 2, (b.MaxY + cy) / 2];
        foreach (var wy in qy)
        {
            foreach (var wx in qx)
            {
                outWaypoints.Add(new TileCoord(wx, wy, floorZ));
                outWaypoints.Add(new TileCoord(wx + 3, wy + 2, floorZ));
                outWaypoints.Add(new TileCoord(wx - 3, wy - 2, floorZ));
                SetCityProp(grid, worldSeed, new TileCoord(wx - 4, wy - 4, floorZ), floorKind, TilePropKind.FlameLamppost, biome, light: 4, flags: TileSemanticFlags.InsideStructure);
            }
        }

        if (stairUpTile is { } up)
        {
            SetCityFloor(grid, worldSeed, up, TerrainTileKind.StairsUp, biome, light: 4, flags: TileSemanticFlags.InsideStructure);
            SetCityFloor(grid, worldSeed, new TileCoord(up.X, up.Y + 1, floorZ), floorKind, biome, light: 3, flags: TileSemanticFlags.InsideStructure);
        }
        if (stairDownTile is { } down)
        {
            SetCityFloor(grid, worldSeed, down, TerrainTileKind.StairsDown, biome, light: 4, flags: TileSemanticFlags.InsideStructure);
            SetCityFloor(grid, worldSeed, new TileCoord(down.X, down.Y + 1, floorZ), floorKind, biome, light: 3, flags: TileSemanticFlags.InsideStructure);
        }
    }

    private static void CarveOpenBasinSurfaceLoop(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        BiomeKind biome,
        BiomeSpecDefinition bSpec,
        TileCoord subLairEntry,
        List<TileCoord> outWaypoints)
    {
        var cx = (b.MinX + b.MaxX) / 2;
        var cy = (b.MinY + b.MaxY) / 2;

        // Limpa toda a bacia de caça garantindo terreno caminhável orgânico (sem poças mortais travando o loop)
        for (var y = b.MinY; y <= b.MaxY; y++)
        {
            for (var x = b.MinX; x <= b.MaxX; x++)
            {
                var dx = (x - cx) / (double)((b.MaxX - b.MinX) * 0.5);
                var dy = (y - cy) / (double)((b.MaxY - b.MinY) * 0.5);
                var rad = Math.Sqrt((dx * dx) + (dy * dy));
                var c = new TileCoord(x, y, 0);

                if (rad <= 0.96)
                {
                    var ground = rad > 0.72 ? bSpec.SecondaryGround : bSpec.PrimaryGround;
                    SetCityFloor(grid, worldSeed, c, ground, biome, flags: TileSemanticFlags.HuntMainLoop);

                    // Ilha central de pedras/árvores moldando um anel de caça natural estilo Plains of Havoc!
                    if (rad < 0.24 && (Math.Abs(x - cx) + Math.Abs(y - cy)) % 3 == 0 && bSpec.RockAndHazardProps.Count > 0)
                    {
                        SetCityProp(grid, worldSeed, c, ground, bSpec.RockAndHazardProps[0], biome, 0);
                    }
                }
            }
        }

        // Waypoints ao longo do anel de 68×68
        const int ringSamples = 16;
        var rx = (b.MaxX - b.MinX) * 0.34;
        var ry = (b.MaxY - b.MinY) * 0.34;
        for (var i = 0; i < ringSamples; i++)
        {
            var angle = (i * Math.PI * 2.0) / ringSamples;
            var wx = cx + (int)Math.Round(Math.Cos(angle) * rx);
            var wy = cy + (int)Math.Round(Math.Sin(angle) * ry);
            outWaypoints.Add(new TileCoord(wx, wy, 0));
        }

        // Entrada para o sub-covil (Z = -1) no extremo Norte da bacia!
        StampCaveMouthSurface(grid, worldSeed, subLairEntry, biome, bSpec);
    }

    private static void StampDungeonSurfacePavilion(
        WorldGrid3D grid,
        ulong worldSeed,
        TileCoord stairDownPos,
        TileCoord waystonePos,
        BiomeKind biome,
        BiomeSpecDefinition bSpec)
    {
        for (var dy = -5; dy <= 5; dy++)
        {
            for (var dx = -5; dx <= 7; dx++)
            {
                var c = new TileCoord(stairDownPos.X + dx, stairDownPos.Y + dy, 0);
                var isWall = (dx >= -5 && dx <= 2) && (dy == -5 || (dy <= 1 && (dx == -5 || dx == 2)));
                if (isWall)
                {
                    SetCityFloor(grid, worldSeed, c, TerrainTileKind.StoneWall, biome, flags: TileSemanticFlags.InsideStructure);
                }
                else
                {
                    SetCityFloor(grid, worldSeed, c, TerrainTileKind.CobbleRoad, biome, light: 2, flags: TileSemanticFlags.SafeRestPocket);
                }
            }
        }

        SetCityFloor(grid, worldSeed, stairDownPos, TerrainTileKind.StairsDown, biome, light: 4, flags: TileSemanticFlags.InsideStructure);
        SetCityProp(grid, worldSeed, waystonePos, TerrainTileKind.TownStone, TilePropKind.Waystone, biome, light: 6,
            flags: TileSemanticFlags.SafeRestPocket | TileSemanticFlags.WaystoneAnchor);
        SetCityProp(grid, worldSeed, new TileCoord(stairDownPos.X - 3, stairDownPos.Y + 3, 0), TerrainTileKind.CobbleRoad, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(stairDownPos.X + 2, stairDownPos.Y + 3, 0), TerrainTileKind.CobbleRoad, TilePropKind.Signpost, biome, light: 3);
    }

    private static void CarveEpicDungeonFloor(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        sbyte z,
        BiomeKind biome,
        int targetRooms,
        int vaultCount,
        bool hasFloorMiniBoss,
        bool trapsEnabled,
        TileCoord stairUpTile,
        DeterministicRng rng,
        out TileCoord stairDownTile,
        out List<(TileCoord ChestTile, List<TileCoord> GuardTiles)> vaultSpecs,
        out List<List<TileCoord>> combatHallPacks,
        out TileCoord? miniBossTile,
        out TileCoord? miniBossChestTile,
        out List<TileCoord> miniBossGuardTiles)
    {
        vaultSpecs = [];
        combatHallPacks = [];
        miniBossTile = null;
        miniBossChestTile = null;
        miniBossGuardTiles = [];

        // 1. Bloco subterrâneo sólido
        for (var y = b.MinY; y <= b.MaxY; y++)
            for (var x = b.MinX; x <= b.MaxX; x++)
                SetCityFloor(grid, worldSeed, new TileCoord(x, y, z), TerrainTileKind.StoneWall, biome);

        // 2. Grade 3×3 de câmaras dentro do setor 74×74 (espaçamento ~24 SQMs entre centros!)
        int[] cellX = [b.MinX + 12, (b.MinX + b.MaxX) / 2, b.MaxX - 12];
        int[] cellY = [b.MinY + 12, (b.MinY + b.MaxY) / 2, b.MaxY - 12];

        // Célula de chegada (mais próxima de stairUpTile) e célula de descida (canto oposto mais distante!)
        var upCol = 0;
        var upRow = 0;
        var bestUpDist = int.MaxValue;
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                var d = Math.Abs(cellX[c] - stairUpTile.X) + Math.Abs(cellY[r] - stairUpTile.Y);
                if (d < bestUpDist)
                {
                    bestUpDist = d;
                    upCol = c;
                    upRow = r;
                }
            }
        }

        // Descida sempre num dos 4 cantos no extremo oposto à chegada (garante percurso longo e fora da arena central no Boss floor!)
        (int C, int R)[] corners = [(0, 0), (2, 0), (0, 2), (2, 2)];
        var (downCol, downRow) = corners
            .OrderByDescending(cr => Math.Abs(cr.C - upCol) + Math.Abs(cr.R - upRow))
            .ThenBy(cr => rng.NextInt(0, 100))
            .First();

        // Seleciona 7..9 salas ativas sempre incluindo Chegada, Descida e Centro (1, 1)
        var active = new bool[3, 3];
        active[upCol, upRow] = true;
        active[downCol, downRow] = true;
        active[1, 1] = true;

        var candidates = new List<(int C, int R)>();
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
                if (!active[c, r])
                    candidates.Add((c, r));
        for (var i = candidates.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }

        var activeCount = 3;
        var desired = Math.Clamp(targetRooms, 6, 9);
        foreach (var (c, r) in candidates)
        {
            if (activeCount >= desired) break;
            active[c, r] = true;
            activeCount++;
        }

        // Escolhe 2..3 salas não-iniciais/não-finais para Câmaras de Tesouro Protegido
        var interiorActive = new List<(int C, int R)>();
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
                if (active[c, r] && !(c == upCol && r == upRow) && !(c == downCol && r == downRow))
                    interiorActive.Add((c, r));
        for (var i = interiorActive.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (interiorActive[i], interiorActive[j]) = (interiorActive[j], interiorActive[i]);
        }

        var vaultSet = new HashSet<(int C, int R)>();
        for (var i = 0; i < Math.Min(vaultCount, Math.Max(1, interiorActive.Count - 2)); i++)
            vaultSet.Add(interiorActive[i]);

        // 3. Conecta todas as salas ativas formando malha com loops e rotas alternativas (corredores largos 5 SQMs!)
        var trapCorridorSpots = new List<(TileCoord Center, bool Horizontal)>();
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                if (!active[c, r]) continue;

                // Conexão horizontal à direita
                if (c + 1 < 3 && active[c + 1, r])
                {
                    CarveCorridorRect(grid, worldSeed, cellX[c], cellY[r] - 2, cellX[c + 1], cellY[r] + 2, z, biome, TerrainTileKind.DungeonFloor);
                    trapCorridorSpots.Add((new TileCoord((cellX[c] + cellX[c + 1]) / 2, cellY[r], z), true));
                }
                // Conexão vertical abaixo
                if (r + 1 < 3 && active[c, r + 1])
                {
                    CarveCorridorRect(grid, worldSeed, cellX[c] - 2, cellY[r], cellX[c] + 2, cellY[r + 1], z, biome, TerrainTileKind.DungeonFloor);
                    trapCorridorSpots.Add((new TileCoord(cellX[c], (cellY[r] + cellY[r + 1]) / 2, z), false));
                }
            }
        }

        // Garante conectividade absoluta via (1, 1) caso alguma quina tenha ficado sem vizinho ortogonal ativo
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                if (!active[c, r] || (c == 1 && r == 1)) continue;
                var hasOrthNeighbor =
                    (c > 0 && active[c - 1, r]) || (c < 2 && active[c + 1, r]) ||
                    (r > 0 && active[c, r - 1]) || (r < 2 && active[c, r + 1]);
                if (!hasOrthNeighbor)
                    CarveLCorridor(grid, worldSeed, cellX[c], cellY[r], cellX[1], cellY[1], z, biome, TerrainTileKind.DungeonFloor, halfWidth: 2);
            }
        }

        // 4. Esculpe cada câmara ativa conforme seu papel tático
        stairDownTile = new TileCoord(cellX[downCol], cellY[downRow] - 5, z);

        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                if (!active[c, r]) continue;

                var rx = cellX[c];
                var ry = cellY[r];
                var isUpRoom = (c == upCol && r == upRow);
                var isDownRoom = (c == downCol && r == downRow);
                var isVault = vaultSet.Contains((c, r));
                var isNexus = (c == 1 && r == 1);

                var halfW = (isNexus || isDownRoom) ? 9 : 8;
                var halfH = (isNexus || isDownRoom) ? 8 : 7;
                CarveCorridorRect(grid, worldSeed, rx - halfW, ry - halfH, rx + halfW, ry + halfH, z, biome, TerrainTileKind.DungeonFloor);

                // Tochas de canto para leitura cinematográfica no lightmap multiplicativo Tibia
                SetCityProp(grid, worldSeed, new TileCoord(rx - halfW + 1, ry - halfH + 1, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
                SetCityProp(grid, worldSeed, new TileCoord(rx + halfW - 1, ry + halfH - 1, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);

                if (isUpRoom)
                {
                    // Vestíbulo seguro de entrada (sem packs colados na escada)
                    SetCityProp(grid, worldSeed, new TileCoord(rx + halfW - 1, ry - halfH + 1, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
                    continue;
                }

                if (isVault)
                {
                    // Câmara de Tesouro Protegido: Baú ao norte + braseiros + 5 a 7 guardiões em formação defensiva!
                    var chestTile = new TileCoord(rx, ry - halfH + 2, z);
                    SetCityProp(grid, worldSeed, chestTile, TerrainTileKind.DungeonFloor, TilePropKind.TreasureChest, biome, light: 5);
                    SetCityProp(grid, worldSeed, new TileCoord(chestTile.X - 3, chestTile.Y, z), TerrainTileKind.DungeonFloor, TilePropKind.CampfireLit, biome, light: 4);
                    SetCityProp(grid, worldSeed, new TileCoord(chestTile.X + 3, chestTile.Y, z), TerrainTileKind.DungeonFloor, TilePropKind.CampfireLit, biome, light: 4);
                    SetCityProp(grid, worldSeed, new TileCoord(rx - halfW + 2, ry + halfH - 2, z), TerrainTileKind.DungeonFloor, TilePropKind.BonePile, biome, light: 0);

                    var guardTiles = new List<TileCoord>
                    {
                        new(rx - 2, ry - 2, z),
                        new(rx + 2, ry - 2, z),
                        new(rx,     ry,     z),
                        new(rx - 4, ry + 1, z),
                        new(rx + 4, ry + 1, z),
                        new(rx - 2, ry + 3, z)
                    };
                    if (targetRooms >= 8)
                        guardTiles.Add(new TileCoord(rx + 2, ry + 3, z));

                    vaultSpecs.Add((chestTile, guardTiles));
                    continue;
                }

                if (isDownRoom)
                {
                    // Câmara da Escada de Descida: Mini-Boss nos andares pares ou Vanguarda pesada nos ímpares!
                    SetCityProp(grid, worldSeed, new TileCoord(rx - halfW + 1, ry + halfH - 1, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
                    SetCityProp(grid, worldSeed, new TileCoord(rx + halfW - 1, ry - halfH + 1, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
                    SetCityProp(grid, worldSeed, new TileCoord(rx + halfW - 2, ry + halfH - 2, z), TerrainTileKind.DungeonFloor, TilePropKind.SkullTotem, biome, light: 2);

                    if (hasFloorMiniBoss)
                    {
                        // Centro 7×7 totalmente livre para o Mini-Boss (2×2)!
                        miniBossTile = new TileCoord(rx, ry + 1, z);
                        miniBossChestTile = new TileCoord(rx - 5, ry - 5, z);
                        SetCityProp(grid, worldSeed, miniBossChestTile.Value, TerrainTileKind.DungeonFloor, TilePropKind.TreasureChest, biome, light: 5);

                        miniBossGuardTiles.Add(new TileCoord(rx - 4, ry + 2, z));
                        miniBossGuardTiles.Add(new TileCoord(rx + 4, ry + 2, z));

                        combatHallPacks.Add(
                        [
                            new(rx - 5, ry + 5, z),
                            new(rx + 5, ry + 5, z),
                            new(rx - 6, ry - 1, z),
                            new(rx + 6, ry - 1, z)
                        ]);
                    }
                    else
                    {
                        // Pilares táticos nas laterais + Vanguarda pesada (7 inimigos, 2 Elites!)
                        SetCityFloor(grid, worldSeed, new TileCoord(rx - 4, ry, z), TerrainTileKind.StoneWall, biome);
                        SetCityFloor(grid, worldSeed, new TileCoord(rx + 4, ry, z), TerrainTileKind.StoneWall, biome);
                        combatHallPacks.Add(
                        [
                            new(rx,     ry,     z),
                            new(rx - 2, ry + 2, z),
                            new(rx + 2, ry + 2, z),
                            new(rx - 5, ry + 4, z),
                            new(rx + 5, ry + 4, z),
                            new(rx - 3, ry - 2, z),
                            new(rx + 3, ry - 2, z)
                        ]);
                    }
                    continue;
                }

                // Salões de Combate & Emboscada: 4 pilares táticos + pack denso (6 a 8 inimigos incluindo Campeões Elite!)
                SetCityFloor(grid, worldSeed, new TileCoord(rx - 4, ry - 3, z), TerrainTileKind.StoneWall, biome);
                SetCityFloor(grid, worldSeed, new TileCoord(rx + 4, ry - 3, z), TerrainTileKind.StoneWall, biome);
                SetCityFloor(grid, worldSeed, new TileCoord(rx - 4, ry + 3, z), TerrainTileKind.StoneWall, biome);
                SetCityFloor(grid, worldSeed, new TileCoord(rx + 4, ry + 3, z), TerrainTileKind.StoneWall, biome);
                SetCityProp(grid, worldSeed, new TileCoord(rx - halfW + 2, ry + halfH - 2, z), TerrainTileKind.DungeonFloor, TilePropKind.BonePile, biome, light: 0);
                if (isNexus)
                    SetCityProp(grid, worldSeed, new TileCoord(rx, ry, z), TerrainTileKind.DungeonFloor, TilePropKind.CampfireLit, biome, light: 5);

                var hallPack = new List<TileCoord>
                {
                    new(rx - 2, ry,     z),
                    new(rx + 2, ry,     z),
                    new(rx,     ry - 4, z),
                    new(rx,     ry + 4, z),
                    new(rx - 6, ry - 1, z),
                    new(rx + 6, ry + 1, z)
                };
                if (isNexus || targetRooms >= 8)
                {
                    hallPack.Add(new TileCoord(rx - 2, ry - 5, z));
                    hallPack.Add(new TileCoord(rx + 2, ry + 5, z));
                }
                combatHallPacks.Add(hallPack);
            }
        }

        // 5. Armadilhas Sinalizadas nos corredores (Opção 2.A — sempre em faixas visíveis e evitáveis!)
        if (trapsEnabled && trapCorridorSpots.Count > 0)
        {
            for (var i = trapCorridorSpots.Count - 1; i > 0; i--)
            {
                var j = rng.NextInt(0, i + 1);
                (trapCorridorSpots[i], trapCorridorSpots[j]) = (trapCorridorSpots[j], trapCorridorSpots[i]);
            }

            var trapBands = Math.Min(4, trapCorridorSpots.Count);
            for (var ti = 0; ti < trapBands; ti++)
            {
                var (tc, horiz) = trapCorridorSpots[ti];
                if (tc.ChebyshevDistance2D(stairUpTile) <= 6 || tc.ChebyshevDistance2D(stairDownTile) <= 6)
                    continue;
                var trapProp = (ti % 2 == 0) ? TilePropKind.SpikeTrapAnimated : TilePropKind.FireVentTrapAnimated;
                var trapLight = trapProp == TilePropKind.FireVentTrapAnimated ? (byte)3 : (byte)0;
                // Faixa central de 3 tiles no corredor de 5 SQMs (permite desviar pelas laterais ou cronometrar o ciclo!)
                for (var off = -1; off <= 1; off++)
                {
                    var p = horiz ? new TileCoord(tc.X, tc.Y + off, z) : new TileCoord(tc.X + off, tc.Y, z);
                    if (grid.GetRichCell(p).Prop == TilePropKind.None && grid.IsWalkableTerrain(p))
                        SetCityProp(grid, worldSeed, p, TerrainTileKind.DungeonFloor, trapProp, biome, light: trapLight);
                }
            }
        }

        // 6. Conecta escada de chegada (stairUpTile) ao centro da sala de chegada com bolso seguro!
        CarveCorridorRect(grid, worldSeed, stairUpTile.X - 3, stairUpTile.Y - 3, stairUpTile.X + 3, stairUpTile.Y + 3, z, biome, TerrainTileKind.DungeonFloor);
        CarveLCorridor(grid, worldSeed, stairUpTile.X, stairUpTile.Y, cellX[upCol], cellY[upRow], z, biome, TerrainTileKind.DungeonFloor, halfWidth: 2);
        SetCityFloor(grid, worldSeed, stairUpTile, TerrainTileKind.StairsUp, biome, light: 4, flags: TileSemanticFlags.SafeRestPocket);
        SetCityFloor(grid, worldSeed, new TileCoord(stairUpTile.X, stairUpTile.Y + 1, z), TerrainTileKind.DungeonFloor, biome, light: 3, flags: TileSemanticFlags.SafeRestPocket);

        // 7. Estampa escada de descida (stairDownTile) com tile (x, y+1) 100% livre!
        SetCityFloor(grid, worldSeed, stairDownTile, TerrainTileKind.StairsDown, biome, light: 4);
        SetCityFloor(grid, worldSeed, new TileCoord(stairDownTile.X, stairDownTile.Y + 1, z), TerrainTileKind.DungeonFloor, biome, light: 3);
    }

    private static void CarveDungeonBossSanctumFloor(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D b,
        sbyte z,
        BiomeKind biome,
        TileCoord stairUpTile,
        TileCoord bossCenter,
        TileCoord bossChestTile,
        TileCoord exitPortalTile,
        TileCoord leftTributeChestTile,
        TileCoord rightTributeChestTile,
        out List<TileCoord> gauntletTiles)
    {
        gauntletTiles = [];

        for (var y = b.MinY; y <= b.MaxY; y++)
            for (var x = b.MinX; x <= b.MaxX; x++)
                SetCityFloor(grid, worldSeed, new TileCoord(x, y, z), TerrainTileKind.StoneWall, biome);

        // 1. Grande Arena Épica do Boss Final (27×25)
        CarveCorridorRect(grid, worldSeed, bossCenter.X - 13, bossCenter.Y - 12, bossCenter.X + 13, bossCenter.Y + 12, z, biome, TerrainTileKind.DungeonFloor);

        // 4 Pilares Táticos de Cobertura contra Telegrafias do Boss (deixando centro 11×9 totalmente livre para 3×3 + escolta!)
        SetCityFloor(grid, worldSeed, new TileCoord(bossCenter.X - 6, bossCenter.Y - 5, z), TerrainTileKind.StoneWall, biome);
        SetCityFloor(grid, worldSeed, new TileCoord(bossCenter.X + 6, bossCenter.Y - 5, z), TerrainTileKind.StoneWall, biome);
        SetCityFloor(grid, worldSeed, new TileCoord(bossCenter.X - 6, bossCenter.Y + 5, z), TerrainTileKind.StoneWall, biome);
        SetCityFloor(grid, worldSeed, new TileCoord(bossCenter.X + 6, bossCenter.Y + 5, z), TerrainTileKind.StoneWall, biome);

        // 6 Braseiros dramáticos iluminando a arena no lightmap multiplicativo Tibia
        TileCoord[] arenaBraziers =
        [
            new(bossCenter.X - 11, bossCenter.Y - 11, z),
            new(bossCenter.X + 11, bossCenter.Y - 11, z),
            new(bossCenter.X - 11, bossCenter.Y + 11, z),
            new(bossCenter.X + 11, bossCenter.Y + 11, z),
            new(bossCenter.X - 3,  bossCenter.Y - 10, z),
            new(bossCenter.X + 7,  bossCenter.Y - 10, z)
        ];
        foreach (var br in arenaBraziers)
            SetCityProp(grid, worldSeed, br, TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 6);

        // Baú Supremo da Dungeon + Portal de Retorno Pós-Boss + 2 Baús Laterais de Tributos!
        SetCityProp(grid, worldSeed, bossChestTile, TerrainTileKind.DungeonFloor, TilePropKind.TreasureChest, biome, light: 5);
        SetCityProp(grid, worldSeed, exitPortalTile, TerrainTileKind.DungeonFloor, TilePropKind.DungeonShortcutPortal, biome, light: 6);
        SetCityProp(grid, worldSeed, leftTributeChestTile, TerrainTileKind.DungeonFloor, TilePropKind.TreasureChest, biome, light: 4);
        SetCityProp(grid, worldSeed, rightTributeChestTile, TerrainTileKind.DungeonFloor, TilePropKind.TreasureChest, biome, light: 4);

        // 2. Antessala de Preparação ao Sul da Arena (15×9) com aviso e braseiros!
        var anteCenterY = Math.Min(b.MaxY - 6, bossCenter.Y + 19);
        CarveCorridorRect(grid, worldSeed, bossCenter.X - 7, anteCenterY - 4, bossCenter.X + 7, anteCenterY + 4, z, biome, TerrainTileKind.DungeonFloor);
        CarveCorridorRect(grid, worldSeed, bossCenter.X - 2, bossCenter.Y + 11, bossCenter.X + 2, anteCenterY - 3, z, biome, TerrainTileKind.DungeonFloor);
        SetCityProp(grid, worldSeed, new TileCoord(bossCenter.X - 5, anteCenterY - 3, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(bossCenter.X + 5, anteCenterY - 3, z), TerrainTileKind.DungeonFloor, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(bossCenter.X - 3, anteCenterY - 1, z), TerrainTileKind.DungeonFloor, TilePropKind.Signpost, biome, light: 3);

        // Pack de Gauntlet protegendo a Antessala Pré-Boss (6 inimigos!)
        gauntletTiles.Add(new TileCoord(bossCenter.X - 3, anteCenterY + 2, z));
        gauntletTiles.Add(new TileCoord(bossCenter.X + 3, anteCenterY + 2, z));
        gauntletTiles.Add(new TileCoord(bossCenter.X,     anteCenterY + 1, z));
        gauntletTiles.Add(new TileCoord(bossCenter.X - 5, anteCenterY + 1, z));
        gauntletTiles.Add(new TileCoord(bossCenter.X + 5, anteCenterY + 1, z));
        gauntletTiles.Add(new TileCoord(bossCenter.X + 2, anteCenterY - 2, z));

        // 3. Vestíbulo seguro da escada de chegada + corredor largo até a Antessala!
        CarveCorridorRect(grid, worldSeed, stairUpTile.X - 4, stairUpTile.Y - 4, stairUpTile.X + 4, stairUpTile.Y + 4, z, biome, TerrainTileKind.DungeonFloor);
        CarveLCorridor(grid, worldSeed, stairUpTile.X, stairUpTile.Y, bossCenter.X, anteCenterY, z, biome, TerrainTileKind.DungeonFloor, halfWidth: 2);
        SetCityFloor(grid, worldSeed, stairUpTile, TerrainTileKind.StairsUp, biome, light: 4, flags: TileSemanticFlags.SafeRestPocket);
        SetCityFloor(grid, worldSeed, new TileCoord(stairUpTile.X, stairUpTile.Y + 1, z), TerrainTileKind.DungeonFloor, biome, light: 3, flags: TileSemanticFlags.SafeRestPocket);
    }

    private static void StampBossAltarDecor(WorldGrid3D grid, ulong worldSeed, TileCoord center, BiomeKind biome, TerrainTileKind floor)
    {
        CarveCorridorRect(grid, worldSeed, center.X - 5, center.Y - 5, center.X + 5, center.Y + 5, center.Z, biome, floor);
        SetCityProp(grid, worldSeed, new TileCoord(center.X - 4, center.Y - 4, center.Z), floor, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(center.X + 4, center.Y - 4, center.Z), floor, TilePropKind.FlameLamppost, biome, light: 5);
        SetCityProp(grid, worldSeed, new TileCoord(center.X - 4, center.Y + 4, center.Z), floor, TilePropKind.SkullTotem, biome, light: 2);
        SetCityProp(grid, worldSeed, new TileCoord(center.X + 4, center.Y + 4, center.Z), floor, TilePropKind.SkullTotem, biome, light: 2);
    }

    // =========================================================================
    // AUXILIARES DE ESTRADA, DECORAÇÃO E SELEÇÃO ECOLÓGICA DE MONSTROS
    // =========================================================================

    private static void PaintRoadPolyline(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D bounds,
        HashSet<(int X, int Y)> roadMask,
        TerrainTileKind roadTerrain,
        IReadOnlyList<(int X, int Y)> points)
    {
        for (var i = 0; i < points.Count - 1; i++)
        {
            var (x0, y0) = points[i];
            var (x1, y1) = points[i + 1];
            var steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
            if (steps == 0) continue;

            for (var s = 0; s <= steps; s++)
            {
                var px = (int)Math.Round(x0 + ((x1 - x0) * (s / (double)steps)));
                var py = (int)Math.Round(y0 + ((y1 - y0) * (s / (double)steps)));

                // Estrada larga de 3 SQMs (com ponte automática sobre rios/água/lava!)
                for (var oy = -1; oy <= 1; oy++)
                {
                    for (var ox = -1; ox <= 1; ox++)
                    {
                        var wx = px + ox;
                        var wy = py + oy;
                        if (!bounds.Contains(wx, wy)) continue;
                        var coord = new TileCoord(wx, wy, 0);
                        var existing = grid.GetRichCell(coord);
                        if (existing.IsHandLocked || existing.IsInsideStructure)
                            continue;

                        var isLiquid = existing.Ground is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;
                        var targetGround = isLiquid
                            ? (roadTerrain == TerrainTileKind.CobbleRoad ? TerrainTileKind.BridgeStone : TerrainTileKind.BridgeWood)
                            : (existing.Ground == TerrainTileKind.CobbleRoad ? TerrainTileKind.CobbleRoad : roadTerrain);

                        var semFlags = isLiquid
                            ? (TileSemanticFlags.RoadCorridor | TileSemanticFlags.BridgeSpan)
                            : TileSemanticFlags.RoadCorridor;

                        SetCityFloor(grid, worldSeed, coord, targetGround, existing.Biome, flags: semFlags);
                        roadMask.Add((wx, wy));
                    }
                }
            }
        }
    }

    private static void ConnectPointToNearestRoadOrCenter(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D bounds,
        HashSet<(int X, int Y)> roadMask,
        TileCoord start,
        TerrainTileKind roadKind)
    {
        var bestX = (bounds.MinX + bounds.MaxX) / 2;
        var bestY = (bounds.MinY + bounds.MaxY) / 2;
        var bestDist = int.MaxValue;

        foreach (var (rx, ry) in roadMask)
        {
            var d = Math.Abs(rx - start.X) + Math.Abs(ry - start.Y);
            if (d < bestDist)
            {
                bestDist = d;
                bestX = rx;
                bestY = ry;
            }
        }

        PaintRoadPolyline(grid, worldSeed, bounds, roadMask, roadKind, [
            (start.X, start.Y),
            (start.X, bestY),
            (bestX, bestY)
        ]);
    }

    private static void DecorateWilderness(
        WorldGrid3D grid,
        ulong worldSeed,
        WorldRect2D bounds,
        Dictionary<BiomeKind, BiomeSpecDefinition> biomeMap,
        HashSet<(int X, int Y)> roadMask,
        List<WorldRect2D> protectedRects,
        DeterministicRng rng)
    {
        for (var wy = bounds.MinY + 2; wy <= bounds.MaxY - 2; wy++)
        {
            for (var wx = bounds.MinX + 2; wx <= bounds.MaxX - 2; wx++)
            {
                if (roadMask.Contains((wx, wy)))
                    continue;

                var blocked = false;
                for (var pi = 0; pi < protectedRects.Count; pi++)
                {
                    if (protectedRects[pi].Contains(wx, wy))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                var c = new TileCoord(wx, wy, 0);
                var cell = grid.GetRichCell(c);
                if (cell.Prop != TilePropKind.None || cell.IsInsideStructure || cell.IsHandLocked ||
                    cell.Ground is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.CobbleRoad or TerrainTileKind.BridgeStone or TerrainTileKind.BridgeWood)
                {
                    continue;
                }

                // Não coloca obstáculos colados à estrada (mantém respiro de 2 SQMs!)
                if (roadMask.Contains((wx + 1, wy)) || roadMask.Contains((wx - 1, wy)) ||
                    roadMask.Contains((wx, wy + 1)) || roadMask.Contains((wx, wy - 1)))
                {
                    continue;
                }

                var h01 = GlobalWorldNoiseField.Hash01(worldSeed, wx, wy, salt: 8181);
                var spec = biomeMap[cell.Biome];
                var density = cell.Biome is BiomeKind.Forest or BiomeKind.Jungle ? 0.14 :
                              cell.Biome is BiomeKind.Swamp or BiomeKind.Snow ? 0.10 : 0.07;
                if (h01 < density && spec.TreeAndFloraProps.Count > 0)
                {
                    var prop = spec.TreeAndFloraProps[rng.NextInt(0, spec.TreeAndFloraProps.Count)];
                    SetCityProp(grid, worldSeed, c, cell.Ground, prop, cell.Biome, light: 0);
                }
                else if (h01 > 0.975 && spec.RockAndHazardProps.Count > 0)
                {
                    var prop = spec.RockAndHazardProps[rng.NextInt(0, spec.RockAndHazardProps.Count)];
                    SetCityProp(grid, worldSeed, c, cell.Ground, prop, cell.Biome, light: 0);
                }
            }
        }
    }

    private static List<string> PickBiomeHuntMonsters(
        ImmutableWorldContent content,
        BiomeSpecDefinition biomeSpec,
        int speciesCount,
        DeterministicRng rng)
    {
        var candidates = biomeSpec.NativeMonsterIds
            .Where(id => content.Monsters.TryGetValue(id, out var m) && !m.IsBoss)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (candidates.Count == 0)
        {
            candidates = content.Monsters.Values
                .Where(m => !m.IsBoss)
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => m.Id)
                .ToList();
        }

        // Embaralha deterministicamente
        for (var i = candidates.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }

        var count = Math.Clamp(speciesCount, 1, Math.Min(3, Math.Max(1, candidates.Count)));
        return candidates.Take(count).ToList();
    }

    private static List<string> PickDungeonMonsterRoster(
        ImmutableWorldContent content,
        BiomeSpecDefinition biomeSpec,
        int desiredCount,
        DeterministicRng rng)
    {
        var roster = new List<string>();
        var native = biomeSpec.NativeMonsterIds
            .Where(id => content.Monsters.TryGetValue(id, out var m) && !m.IsBoss)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        for (var i = native.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (native[i], native[j]) = (native[j], native[i]);
        }
        roster.AddRange(native.Take(desiredCount));

        // Complementa com criaturas clássicas de masmorra (arqueiros/casters/esqueletos/sentinelas) até 3-4 variedades
        string[] dungeonStaples =
        [
            "ashen_skeleton", "cinder_acolyte", "stone_gargoyle", "ruin_sentinel",
            "grave_necromancer", "sand_wraith", "umbral_broodmother", "iron_golem"
        ];
        foreach (var staple in dungeonStaples)
        {
            if (roster.Count >= desiredCount)
                break;
            if (content.Monsters.TryGetValue(staple, out var m) && !m.IsBoss && !roster.Contains(staple, StringComparer.Ordinal))
                roster.Add(staple);
        }

        if (roster.Count == 0)
        {
            roster.AddRange(content.Monsters.Values
                .Where(m => !m.IsBoss)
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Take(Math.Max(1, desiredCount))
                .Select(m => m.Id));
        }

        return roster;
    }

    private static string PickBossTemplateForBiome(
        ImmutableWorldContent content,
        BiomeSpecDefinition biomeSpec,
        DeterministicRng rng)
    {
        var bosses = content.Monsters.Values
            .Where(m => m.IsBoss)
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
        if (bosses.Count > 0)
            return bosses[rng.NextInt(0, bosses.Count)].Id;

        var strongestNative = biomeSpec.NativeMonsterIds
            .Where(id => content.Monsters.ContainsKey(id))
            .OrderByDescending(id => content.Monsters[id].Level)
            .FirstOrDefault();
        return strongestNative ?? content.Monsters.Keys.First();
    }

    private static void CarveCorridorRect(
        WorldGrid3D grid,
        ulong worldSeed,
        int minX,
        int minY,
        int maxX,
        int maxY,
        sbyte z,
        BiomeKind biome,
        TerrainTileKind floor)
    {
        for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
                SetCityFloor(grid, worldSeed, new TileCoord(x, y, z), floor, biome, flags: TileSemanticFlags.HuntMainLoop);
    }

    private static void CarveLCorridor(
        WorldGrid3D grid,
        ulong worldSeed,
        int x0,
        int y0,
        int x1,
        int y1,
        sbyte z,
        BiomeKind biome,
        TerrainTileKind floor,
        int halfWidth)
    {
        var minX = Math.Min(x0, x1);
        var maxX = Math.Max(x0, x1);
        CarveCorridorRect(grid, worldSeed, minX - halfWidth, y0 - halfWidth, maxX + halfWidth, y0 + halfWidth, z, biome, floor);

        var minY = Math.Min(y0, y1);
        var maxY = Math.Max(y0, y1);
        CarveCorridorRect(grid, worldSeed, x1 - halfWidth, minY - halfWidth, x1 + halfWidth, maxY + halfWidth, z, biome, floor);
    }

    private static WorldRect2D ExpandRect(WorldRect2D r, int pad) =>
        new(r.MinX - pad, r.MinY - pad, r.MaxX + pad, r.MaxY + pad);

    private static void SetCityFloor(
        WorldGrid3D grid,
        ulong worldSeed,
        TileCoord coord,
        TerrainTileKind ground,
        BiomeKind biome,
        byte light = 0,
        TileSemanticFlags flags = TileSemanticFlags.None)
    {
        var variant = AutotileBorderResolver.PickNonRepeatingGroundVariant(coord.X, coord.Y, worldSeed);
        grid.SetRichCell(
            coord,
            new RichTileCell(ground, biome, TilePropKind.None, RichTileCell.PackVariantAndLight(variant, light), flags),
            respectHandLock: true);
    }

    private static void SetCityProp(
        WorldGrid3D grid,
        ulong worldSeed,
        TileCoord coord,
        TerrainTileKind ground,
        TilePropKind prop,
        BiomeKind biome,
        byte light = 0,
        TileSemanticFlags flags = TileSemanticFlags.None)
    {
        var variant = AutotileBorderResolver.PickNonRepeatingGroundVariant(coord.X, coord.Y, worldSeed);
        grid.SetRichCell(
            coord,
            new RichTileCell(ground, biome, prop, RichTileCell.PackVariantAndLight(variant, light), flags),
            respectHandLock: true);
    }
}
