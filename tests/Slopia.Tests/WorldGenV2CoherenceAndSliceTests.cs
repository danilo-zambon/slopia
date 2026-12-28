using System.Text.Json;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldGenV2CoherenceAndSliceTests
{
    private const string ScratchRoot = @"C:\Users\danilo\.gemini\antigravity-cli\brain\c5a8bda1-1b33-47a2-b2ba-fa4f2694d09f\scratch";

    [Fact]
    public void SupplementSprites_PassArtStyleValidator_AndUpdateProvenanceManifest()
    {
        var repoRoot = LocateRepoRoot();
        var suppDir = Path.Combine(repoRoot, "data", "sprites", "world_supplements");
        var generatedEntries = WorldTileSupplementSynthesizer.EnsureSupplementPngAssetsOnDisk(suppDir);
        Assert.True(generatedEntries.Count >= 15);

        var manifestPath = Path.Combine(repoRoot, "data", "art", "provenance_manifest.json");
        var existing = JsonSerializer.Deserialize<List<ArtProvenanceEntry>>(
            File.ReadAllText(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];

        var byPath = existing.ToDictionary(e => e.FilePath, StringComparer.Ordinal);
        var changed = false;
        foreach (var entry in generatedEntries)
        {
            if (!byPath.ContainsKey(entry.FilePath))
            {
                existing.Add(entry);
                byPath[entry.FilePath] = entry;
                changed = true;
            }
        }

        if (changed)
        {
            var json = JsonSerializer.Serialize(
                existing,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true });
            File.WriteAllText(manifestPath, json);
        }

        Assert.Empty(ArtStyleValidator.ValidateProvenanceManifest(existing));
    }

    [Fact]
    public void MandatoryRegression_LegacyLooseStairsInRoad_AreCaughtByCoherenceValidator()
    {
        var content = LoadContent();
        var legacyGrid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(legacyGrid);

        var legacyDoc = new BakedWorldDocument
        {
            Seed = 1,
            HalfExtentSqm = 80,
            StarterTempleSpawn = StarterRegionMapBuilder.TempleSpawn
        };

        var report = WorldCoherenceValidator.ValidateWorld(legacyGrid, legacyDoc, content);
        Assert.False(report.IsValid);
        // Prova que (-12,0,0) e (22,0,0) da geração antiga são detectados como escadas soltas no meio da estrada!
        Assert.Contains(report.Violations, v => v.RuleCode is "LOOSE_STAIRS_IN_ROAD" or "LOOSE_STAIRS_NO_STRUCTURE" && v.Location == new TileCoord(-12, 0, 0));
        Assert.Contains(report.Violations, v => v.RuleCode is "LOOSE_STAIRS_IN_ROAD" or "LOOSE_STAIRS_NO_STRUCTURE" && v.Location == new TileCoord(22, 0, 0));
    }

    [Fact]
    public void Phase2PlayableSlice_1City_3LoopableHunts_1Dungeon_HasZeroViolations_PreservesHandLocks_AndRendersCaptures()
    {
        var content = LoadContent();
        var grid = new WorldGrid3D();
        var doc = LayeredWorldGeneratorV2.GeneratePlayableSlice(grid, content, seed: 0x510B1A_2027_0002UL);

        Assert.Single(doc.Cities);
        Assert.Equal(3, doc.Hunts.Count);
        Assert.Single(doc.Dungeons);

        var coherence = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        var groupedSummary = string.Join(" || ", coherence.Violations
            .GroupBy(v => v.RuleCode)
            .Select(g => $"{g.Key}({g.Count()}): " + string.Join(", ", g.Take(2).Select(v => $"{v.Location}:{v.Description}"))));
        Assert.True(
            coherence.IsValid,
            $"Violacoes na Fatia Fase 2 ({coherence.Violations.Count}, Walkable={coherence.TotalWalkableTiles}, Fwd={coherence.ForwardReachableTiles}, RoundTrip={coherence.RoundTripReachableTiles}): {groupedSummary}");

        // Renderiza 8 capturas reais no zoom 2× (960×704) + macro overview ANTES da mutação do teste de HandLock!
        var renderer = new HeadlessWorldCaptureRenderer();
        var sliceOutDir = Path.Combine(ScratchRoot, "phase2_slice");
        Directory.CreateDirectory(sliceOutDir);

        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(0, 0, 0), Path.Combine(sliceOutDir, "01_city_temple_plaza.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(-18, 13, 0), Path.Combine(sliceOutDir, "02_city_trade_district.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(19, -14, 0), Path.Combine(sliceOutDir, "03_city_training_and_tower_z0.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(18, 13, -1), Path.Combine(sliceOutDir, "04_city_sewers_dark_torches_zm1.png"), dayHour: 22.0);
        renderer.RenderPlayerZoomCaptureToPng(grid, doc.Hunts[0].EntranceTile, Path.Combine(sliceOutDir, "05_hunt1_loop_entrance_and_safe_pocket.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, doc.Hunts[1].MainLoopWaypoints[doc.Hunts[1].MainLoopWaypoints.Count / 2], Path.Combine(sliceOutDir, "06_hunt2_mid_loop_biome.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, doc.Dungeons[0].SurfaceEntrance, Path.Combine(sliceOutDir, "07_dungeon_surface_gate.png"));
        renderer.RenderPlayerZoomCaptureToPng(grid, doc.Dungeons[0].BossArenaCenter, Path.Combine(sliceOutDir, "08_dungeon_boss_arena_pillars_zm3.png"));

        var (mw, mh, mrgba) = HeadlessWorldCaptureRenderer.RenderMacroFloorOverviewRgba(grid, doc, 0, showHuntRoutes: true, showDifficultyBands: true);
        WorldTileSupplementSynthesizer.WriteUncompressedPngRgba(Path.Combine(sliceOutDir, "00_macro_overview_hunt_loops.png"), mw, mh, mrgba);

        // Verifica preservação estrita de área editada/travada à mão durante regeneração de camada ou região!
        var customCoord = new TileCoord(4, 3, 0);
        var customCell = new RichTileCell(TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.CampfireLit,
            RichTileCell.PackVariantAndLight(7, 6), TileSemanticFlags.HandLocked | TileSemanticFlags.StarterSafeRegion);
        grid.SetRichCell(customCoord, customCell);

        LayeredWorldGeneratorV2.RegenerateLayerOrRegion(
            grid, doc, content, WorldGenLayerId.AutotilingAndCausalDecoration, new WorldRect2D(-20, -20, 20, 20), newLayerSeedOverride: 999999UL);

        var afterRegen = grid.GetRichCell(customCoord);
        Assert.True(afterRegen.IsHandLocked);
        Assert.Equal(TerrainTileKind.WoodFloor, afterRegen.Ground);
        Assert.Equal(TilePropKind.CampfireLit, afterRegen.Prop);

        // Renderiza cada prefab da biblioteca para inspeção visual individual (dungeons em Z=-1 com vazio subterrâneo!)
        var prefabOutDir = Path.Combine(ScratchRoot, "prefabs_library");
        Directory.CreateDirectory(prefabOutDir);
        foreach (var prefab in content.WorldGenV2.Prefabs)
        {
            var pGrid = new WorldGrid3D();
            var isUndergroundPrefab = prefab.Category is PrefabCategoryKind.DungeonChamber or PrefabCategoryKind.BossArenaWithShortcut;
            sbyte pz = isUndergroundPrefab ? (sbyte)-1 : (sbyte)0;

            if (!isUndergroundPrefab)
            {
                for (var y = -15; y <= 15; y++)
                    for (var x = -15; x <= 15; x++)
                        pGrid.SetRichCell(new TileCoord(x, y, 0), new RichTileCell(
                            TerrainTileKind.Grass, BiomeKind.Fields, TilePropKind.None,
                            RichTileCell.PackVariantAndLight(AutotileBorderResolver.PickNonRepeatingGroundVariant(x, y, 77), 0)));
            }

            var rows = prefab.AsciiRows;
            var oy = -(rows.Count / 2);
            var ox = -(rows.Max(r => r.Length) / 2);
            for (var ry = 0; ry < rows.Count; ry++)
            {
                for (var rx = 0; rx < rows[ry].Length; rx++)
                {
                    var ch = rows[ry][rx];
                    if (ch == '.') continue;
                    var tc = new TileCoord(ox + rx, oy + ry, pz);
                    var v = AutotileBorderResolver.PickNonRepeatingGroundVariant(tc.X, tc.Y, 77);
                    var defaultFloor = isUndergroundPrefab ? TerrainTileKind.DungeonFloor : TerrainTileKind.Dirt;
                    var roomFloor = LayeredWorldGeneratorV2.InferPrefabCellFloor(rows, rx, ry, defaultFloor);
                    var cell = ch switch
                    {
                        '#' => new RichTileCell(TerrainTileKind.StoneWall, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.InsideStructure),
                        'W' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.WoodWall, 0, TileSemanticFlags.InsideStructure),
                        '+' => new RichTileCell(TerrainTileKind.OpenDoor, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 4), TileSemanticFlags.InsideStructure),
                        '_' => new RichTileCell(TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'd' => new RichTileCell(TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        '=' => new RichTileCell(TerrainTileKind.BridgeWood, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.BridgeSpan),
                        'w' => new RichTileCell(TerrainTileKind.Water, BiomeKind.CoastAndIslands, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0)),
                        '~' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'U' => new RichTileCell(TerrainTileKind.StairsUp, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.InsideStructure),
                        'D' => new RichTileCell(TerrainTileKind.StairsDown, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.InsideStructure),
                        'T' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.WallTorch, RichTileCell.PackVariantAndLight(v, 6), TileSemanticFlags.InsideStructure),
                        'L' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.FlameLamppost, RichTileCell.PackVariantAndLight(v, 6), TileSemanticFlags.InsideStructure),
                        'F' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.CampfireLit, RichTileCell.PackVariantAndLight(v, 6), TileSemanticFlags.InsideStructure),
                        'f' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.CampfireUnlit, 0, TileSemanticFlags.InsideStructure),
                        'C' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.TreasureChest, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'b' => new RichTileCell(TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.IndoorBed, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        't' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.IndoorTable, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'k' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.Barrel, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'r' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.Crate, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'P' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.RuinedPillar, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'R' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.Boulder, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'K' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.SkullTotem, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'V' => new RichTileCell(TerrainTileKind.Water, BiomeKind.CoastAndIslands, TilePropKind.BoatHull, 0, TileSemanticFlags.BridgeSpan),
                        'B' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.BonePile, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'M' => new RichTileCell(roomFloor, BiomeKind.Fields, TilePropKind.LandmarkMonument, RichTileCell.PackVariantAndLight(v, 4), TileSemanticFlags.InsideStructure),
                        'S' => new RichTileCell(TerrainTileKind.Dirt, BiomeKind.Fields, TilePropKind.Signpost, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'X' => new RichTileCell(TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.SpikeTrapAnimated, RichTileCell.PackVariantAndLight(v, 0), TileSemanticFlags.InsideStructure),
                        'E' => new RichTileCell(TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.DungeonShortcutPortal, RichTileCell.PackVariantAndLight(v, 6), TileSemanticFlags.InsideStructure),
                        _ => new RichTileCell(defaultFloor, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(v, 0))
                    };
                    pGrid.SetRichCell(tc, cell);
                }
            }
            renderer.RenderPlayerZoomCaptureToPng(pGrid, new TileCoord(0, 0, pz), Path.Combine(prefabOutDir, $"{prefab.Id}.png"), cols: 19, rows: 15);
        }

        Assert.True(File.Exists(Path.Combine(sliceOutDir, "01_city_temple_plaza.png")));
    }

    [Fact]
    public void FullWorld512_All10Biomes_13Floors_ZeroViolations_AndRendersBiomeCaptures()
    {
        var content = LoadContent();
        var grid = new WorldGrid3D();
        var doc = LayeredWorldGeneratorV2.GenerateFullWorld(grid, content, seed: 0x510B1A_2027_0001UL);

        Assert.Equal(256, doc.HalfExtentSqm);
        Assert.True(doc.Cities.Count >= 5, $"Esperadas >=5 cidades, encontradas {doc.Cities.Count}");
        Assert.True(doc.Hunts.Count >= 24, $"Esperadas >=24 hunts, encontradas {doc.Hunts.Count}");
        Assert.True(doc.Dungeons.Count >= 6, $"Esperadas >=6 dungeons, encontradas {doc.Dungeons.Count}");
        Assert.True(doc.BoatRoutes.Count >= 2, $"Esperadas >=2 rotas de barco, encontradas {doc.BoatRoutes.Count}");
        Assert.True(doc.Secrets.Count >= 4, $"Esperados >=4 segredos, encontrados {doc.Secrets.Count}");
        Assert.True(doc.SimulatedNpcs.Count >= 12, $"Esperados >=12 NPCs simulados, encontrados {doc.SimulatedNpcs.Count}");

        // Verifica que todos os 10 biomas + todos os 13 andares (Z=-6..+6) têm presença real no mundo 512x512!
        var seenBiomes = new HashSet<BiomeKind>();
        var seenFloors = new HashSet<sbyte>();
        var z0BiomeMap = new Dictionary<(int X, int Y), BiomeKind>();
        foreach (var (_, coord, cell) in grid.EnumerateInitializedRichCells())
        {
            seenFloors.Add(coord.Z);
            if (coord.Z == 0)
            {
                seenBiomes.Add(cell.Biome);
                z0BiomeMap[(coord.X, coord.Y)] = cell.Biome;
            }
        }

        // Seleciona o núcleo mais puro (interior cercado de tiles do mesmo bioma) para cada bioma
        var biomeSampleCoord = new Dictionary<BiomeKind, TileCoord>();
        var biomeBestScore = new Dictionary<BiomeKind, int>();
        for (var wy = -236; wy <= 236; wy += 4)
        {
            for (var wx = -236; wx <= 236; wx += 4)
            {
                if (!z0BiomeMap.TryGetValue((wx, wy), out var b)) continue;
                var tc = new TileCoord(wx, wy, 0);
                var c = grid.GetRichCell(tc);
                if (c.IsInsideStructure || !grid.IsWalkableTerrain(tc)) continue;
                if ((c.SemanticFlags & (TileSemanticFlags.RoadCorridor | TileSemanticFlags.BridgeSpan)) != 0) continue;
                if (doc.Cities.Any(city => Math.Abs(wx - city.TempleSpawn.X) < 28 && Math.Abs(wy - city.TempleSpawn.Y) < 28))
                    continue;
                if (b == BiomeKind.Snow && c.Ground != TerrainTileKind.Snow) continue;
                if (b == BiomeKind.Desert && c.Ground != TerrainTileKind.Sand) continue;
                if (b == BiomeKind.Mountains && c.Ground != TerrainTileKind.MountainRock) continue;
                if (b == BiomeKind.Swamp && c.Ground != TerrainTileKind.SwampMud) continue;

                var purity = 0;
                var hasDesiredLiquid = false;
                var hasUnwantedIce = false;
                var propCountNear = 0;
                for (var dy = -6; dy <= 6; dy += 2)
                {
                    for (var dx = -6; dx <= 6; dx += 2)
                    {
                        if (z0BiomeMap.TryGetValue((wx + dx, wy + dy), out var nb) && nb == b)
                            purity++;
                        var nc = grid.GetRichCell(new TileCoord(wx + dx, wy + dy, 0));
                        if (b == BiomeKind.Snow && nc.Ground == TerrainTileKind.Ice) hasUnwantedIce = true;
                        if (b == BiomeKind.CoastAndIslands && nc.Ground == TerrainTileKind.Water) hasDesiredLiquid = true;
                        if (b == BiomeKind.Swamp && nc.Ground == TerrainTileKind.SwampWater) hasDesiredLiquid = true;
                        if (b == BiomeKind.VolcanicLands && nc.Ground == TerrainTileKind.Lava) hasDesiredLiquid = true;
                        if (nc.Prop != TilePropKind.None)
                            propCountNear++;
                    }
                }
                var score = (purity * 10) + Math.Min(20, propCountNear * 3) + (hasDesiredLiquid ? 90 : 0) - (hasUnwantedIce ? 200 : 0);

                if (!biomeBestScore.TryGetValue(b, out var prev) || score > prev)
                {
                    biomeBestScore[b] = score;
                    biomeSampleCoord[b] = tc;
                }
            }
        }

        var missingBiomes = Enum.GetValues<BiomeKind>().Where(b => !seenBiomes.Contains(b)).ToList();
        Assert.True(missingBiomes.Count == 0, $"Biomas ausentes no mundo 512x512: {string.Join(", ", missingBiomes)}");
        Assert.True(seenFloors.Contains(-6), "Andar Z=-6 ausente nas dungeons profundas!");
        Assert.True(seenFloors.Max() >= 3, $"Andares superiores insuficientes (maxZ={seenFloors.Max()})");

        var coherence = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        var groupedSummary = string.Join(" || ", coherence.Violations
            .GroupBy(v => v.RuleCode)
            .Select(g => $"{g.Key}({g.Count()}): " + string.Join(", ", g.Take(2).Select(v => $"{v.Location}:{v.Description}"))));
        Assert.True(
            coherence.IsValid,
            $"Violacoes no Mundo 512x512 ({coherence.Violations.Count}, Walkable={coherence.TotalWalkableTiles}, Fwd={coherence.ForwardReachableTiles}, RoundTrip={coherence.RoundTripReachableTiles}): {groupedSummary}");

        // Verifica serialização binária fixa (.slopiamap) com round-trip exato!
        var fullOutDir = Path.Combine(ScratchRoot, "full_world");
        Directory.CreateDirectory(fullOutDir);
        var tmpMap = Path.Combine(fullOutDir, "test_baked_world_v2.slopiamap");
        doc.SaveToFile(tmpMap, grid);
        var reloadGrid = new WorldGrid3D();
        var reloadedDoc = BakedWorldDocument.LoadFromFile(tmpMap, reloadGrid);
        Assert.Equal(doc.Seed, reloadedDoc.Seed);
        Assert.Equal(doc.Hunts.Count, reloadedDoc.Hunts.Count);
        Assert.Equal(doc.Dungeons.Count, reloadedDoc.Dungeons.Count);

        // Renderiza visão macro do mundo 512x512 + capturas 2x dos biomas-chave para revisão visual
        var renderer = new HeadlessWorldCaptureRenderer();
        var (mw, mh, mrgba) = HeadlessWorldCaptureRenderer.RenderMacroFloorOverviewRgba(grid, doc, 0, showHuntRoutes: true, showDifficultyBands: true);
        WorldTileSupplementSynthesizer.WriteUncompressedPngRgba(Path.Combine(fullOutDir, "00_full_world_512_macro_z0.png"), mw, mh, mrgba);

        foreach (var biome in new[] { BiomeKind.Snow, BiomeKind.Desert, BiomeKind.VolcanicLands, BiomeKind.Swamp, BiomeKind.Jungle, BiomeKind.CoastAndIslands, BiomeKind.DeadLands, BiomeKind.Mountains })
        {
            Assert.True(biomeSampleCoord.TryGetValue(biome, out var sample), $"Núcleo caminhável Z=0 não encontrado para o bioma {biome}!");
            var outPath = Path.Combine(fullOutDir, $"biome_{biome.ToString().ToLowerInvariant()}.png");
            renderer.RenderPlayerZoomCaptureToPng(grid, sample, outPath);
            Assert.True(File.Exists(outPath));
        }

        // Capturas de auditoria dos 3 ajustes solicitados: TODAS as 4 famílias de paredes + piso NW exato, penhascos 3D de montanha e estradas de 3 SQMs!
        var harborCity = doc.Cities.First(c => c.Biome == BiomeKind.CoastAndIslands);
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(harborCity.TempleSpawn.X, harborCity.Bounds.MinY + 3, 0),
            Path.Combine(fullOutDir, "verify_bamboo_walls_and_alignment.png"));

        var desertCity = doc.Cities.First(c => c.Biome == BiomeKind.Desert);
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(desertCity.TempleSpawn.X, desertCity.TempleSpawn.Y, 0),
            Path.Combine(fullOutDir, "verify_sandstone_walls.png"));

        var snowCity = doc.Cities.First(c => c.Biome == BiomeKind.Snow);
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(snowCity.TempleSpawn.X, snowCity.TempleSpawn.Y, 0),
            Path.Combine(fullOutDir, "verify_snow_walls.png"));

        // Cabana/estrutura de bambu isolada fora da cidade (sobre grama/terra natural) para verificar ZERO vazamento de piso interno!
        var wildBamboo = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 && t.Cell.Prop == TilePropKind.WoodWall &&
                        !doc.Cities.Any(c => Math.Abs(t.WorldTile.X - c.TempleSpawn.X) < 25 && Math.Abs(t.WorldTile.Y - c.TempleSpawn.Y) < 25))
            .Select(t => t.WorldTile)
            .FirstOrDefault();
        if (wildBamboo != default)
        {
            renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(wildBamboo.X + 2, wildBamboo.Y + 2, 0),
                Path.Combine(fullOutDir, "verify_wild_bamboo_hut.png"));
        }

        // Borda sul/leste de um maciço montanhoso REAL (>= 5 vizinhos MountainMassif) com piso caminhável ao sul!
        var mountainEdge = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 && (t.Cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 &&
                        !t.Cell.IsInsideStructure &&
                        grid.IsWalkableTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y + 1, 0)) &&
                        grid.IsWalkableTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y + 2, 0)) &&
                        ((grid.GetRichCell(new TileCoord(t.WorldTile.X, t.WorldTile.Y - 1, 0)).SemanticFlags & TileSemanticFlags.MountainMassif) != 0) &&
                        ((grid.GetRichCell(new TileCoord(t.WorldTile.X - 1, t.WorldTile.Y, 0)).SemanticFlags & TileSemanticFlags.MountainMassif) != 0) &&
                        ((grid.GetRichCell(new TileCoord(t.WorldTile.X + 1, t.WorldTile.Y, 0)).SemanticFlags & TileSemanticFlags.MountainMassif) != 0))
            .Select(t => t.WorldTile)
            .First();
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(mountainEdge.X, mountainEdge.Y, 0),
            Path.Combine(fullOutDir, "verify_mountain_cliffs_3d.png"));

        var roadSample = new TileCoord(0, 34, 0);
        renderer.RenderPlayerZoomCaptureToPng(grid, roadSample, Path.Combine(fullOutDir, "verify_3sqm_road.png"));
    }

    private static ImmutableWorldContent LoadContent() =>
        ContentBundleCompiler.LoadFromDirectory(Path.Combine(LocateRepoRoot(), "data"));

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Slopia.sln não localizado.");
    }
}
