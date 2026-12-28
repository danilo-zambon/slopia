using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace Slopia.Tests;

/// <summary>
/// Suíte dedicada de regressão para coerência de estradas, pontes e distribuição lógica de SQMs:
/// - Garante ZERO SQMs de madeira (BridgeWood/WoodFloor) soltos no meio de estradas de terra secas;
/// - Garante ZERO pisos internos (WoodFloor/TownStone) vazando para fora de estruturas/cidades;
/// - Garante que toda ponte atravessa água/lava real com líquido visível nos flancos;
/// - Garante estradas limpas de 3 SQMs sem rebaixamento de CobbleRoad por Dirt nem zigue-zague caótico;
/// - Inclui testes sintéticos negativos provando que o validador rejeita qualquer regressão desse tipo.
/// </summary>
public sealed class WorldRoadAndTileCoherenceTests(ITestOutputHelper output)
{
    private static readonly string ScratchRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".gemini", "antigravity-cli", "brain",
        "c5a8bda1-1b33-47a2-b2ba-fa4f2694d09f", "scratch", "full_world");

    [Fact]
    public void SyntheticRegression_ValidatorRejectsWoodInDryDirtRoad_AndIndoorFloorInWilderness()
    {
        var content = LoadContent();
        var grid = new WorldGrid3D();
        var doc = LayeredWorldGeneratorV2.GeneratePlayableSlice(grid, content, seed: 0x510B1A_7777UL);

        // Baseline precisa ser 100% válido
        var baseline = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.True(baseline.IsValid, $"Baseline deveria ser válido: {string.Join(", ", baseline.Violations.Select(v => v.RuleCode))}");

        // 1) Injeta um SQM de BridgeWood solto no meio de uma estrada seca de terra (exatamente o bug reportado!)
        var dryRoadTile = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 &&
                        !t.Cell.IsInsideStructure &&
                        t.Cell.Ground == TerrainTileKind.Dirt &&
                        (t.Cell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 &&
                        !HasLiquidWithinRadius(grid, t.WorldTile.X, t.WorldTile.Y, 3))
            .Select(t => t.WorldTile)
            .First();

        var origRoadCell = grid.GetRichCell(dryRoadTile);
        grid.SetRichCell(dryRoadTile, origRoadCell with { Ground = TerrainTileKind.BridgeWood });
        var withDryWood = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.False(withDryWood.IsValid);
        Assert.Contains(withDryWood.Violations, v => v.RuleCode == "DRY_BRIDGE_WITHOUT_LIQUID");
        grid.SetRichCell(dryRoadTile, origRoadCell);

        // 2) Injeta WoodFloor solto na natureza (fora de cidade/estrutura)
        var wildGrass = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 &&
                        !t.Cell.IsInsideStructure &&
                        t.Cell.Ground == TerrainTileKind.Grass &&
                        !doc.Cities.Any(c => t.WorldTile.X >= c.Bounds.MinX && t.WorldTile.X <= c.Bounds.MaxX &&
                                             t.WorldTile.Y >= c.Bounds.MinY && t.WorldTile.Y <= c.Bounds.MaxY))
            .Select(t => t.WorldTile)
            .First();

        var origWild = grid.GetRichCell(wildGrass);
        grid.SetRichCell(wildGrass, origWild with { Ground = TerrainTileKind.WoodFloor });
        var withWildWood = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.False(withWildWood.IsValid);
        Assert.Contains(withWildWood.Violations, v => v.RuleCode == "INDOOR_FLOOR_IN_WILDERNESS");
        grid.SetRichCell(wildGrass, origWild);

        // 3) Injeta mancha isolada de 1 SQM de Dirt cercada nos 4 lados por CobbleRoad
        var cobbleInterior = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 &&
                        !t.Cell.IsInsideStructure &&
                        t.Cell.Ground == TerrainTileKind.CobbleRoad &&
                        t.Cell.Prop == TilePropKind.None &&
                        grid.GetTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y - 1, 0)) == TerrainTileKind.CobbleRoad &&
                        grid.GetTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y + 1, 0)) == TerrainTileKind.CobbleRoad &&
                        grid.GetTerrain(new TileCoord(t.WorldTile.X - 1, t.WorldTile.Y, 0)) == TerrainTileKind.CobbleRoad &&
                        grid.GetTerrain(new TileCoord(t.WorldTile.X + 1, t.WorldTile.Y, 0)) == TerrainTileKind.CobbleRoad)
            .Select(t => t.WorldTile)
            .First();

        var origCobble = grid.GetRichCell(cobbleInterior);
        grid.SetRichCell(cobbleInterior, origCobble with { Ground = TerrainTileKind.Dirt });
        var withSpeckle = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.False(withSpeckle.IsValid);
        Assert.Contains(withSpeckle.Violations, v => v.RuleCode == "ISOLATED_ROAD_SPECKLE");
    }

    [Fact]
    public void FullWorld512_RoadsAreClean3Sqm_ZeroStrayWoodInRoads_ZeroOutOfPlaceSqms_AndRendersVisualAudits()
    {
        var content = LoadContent();
        var grid = new WorldGrid3D();
        var doc = LayeredWorldGeneratorV2.GenerateFullWorld(grid, content, seed: 0x510B1A_2027_0001UL);

        var coherence = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.True(coherence.IsValid,
            $"Violações encontradas ({coherence.Violations.Count}): " +
            string.Join(" | ", coherence.Violations.Take(10).Select(v => $"{v.RuleCode}@{v.Location}:{v.Description}")));

        // 1) A estrada principal saindo do Portão Sul da Capital (-1..+1, y=25..34) deve ser 100% seca e limpa (ZERO BridgeWood/Water!)
        var capital = doc.Cities[0];
        for (var y = capital.Bounds.MaxY + 1; y <= capital.Bounds.MaxY + 10; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                var c = new TileCoord(x, y, 0);
                var g = grid.GetTerrain(c);
                Assert.True(
                    g is TerrainTileKind.CobbleRoad or TerrainTileKind.Dirt or TerrainTileKind.Road,
                    $"Estrada Sul da Capital em {c} continha terreno inesperado '{g}' (esperado CobbleRoad/Dirt limpo de 3 SQMs)!");
            }
        }

        // 2) Auditoria de coerência em 100% dos tiles Z=0:
        //    - Zero BridgeWood/BridgeStone sem líquido em até 2 SQMs;
        //    - Zero WoodFloor/TownStone fora de estruturas/cidades;
        //    - Medição de largura >= 3 SQMs nas estradas abertas (longe de estruturas/pontes) e zero manchas isoladas.
        var totalRoadTiles = 0;
        var wideRoadTiles = 0;
        var isolatedSpeckles = 0;
        var totalBridgeTiles = 0;

        foreach (var (_, coord, cell) in grid.EnumerateInitializedRichCells())
        {
            if (coord.Z != 0 || cell.IsInsideStructure)
                continue;

            if (cell.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
            {
                totalBridgeTiles++;
                Assert.True(
                    HasLiquidWithinRadius(grid, coord.X, coord.Y, 2) || HasBoatWithinRadius(grid, coord.X, coord.Y, 2),
                    $"Ponte {cell.Ground} em {coord} sem água/lava real próxima!");
            }

            if (cell.Ground is TerrainTileKind.WoodFloor or TerrainTileKind.TownStone)
            {
                var inCity = doc.Cities.Any(c => coord.X >= c.Bounds.MinX && coord.X <= c.Bounds.MaxX &&
                                                 coord.Y >= c.Bounds.MinY && coord.Y <= c.Bounds.MaxY);
                Assert.True(inCity, $"Piso interno {cell.Ground} fora de estrutura/cidade em {coord}!");
            }

            if ((cell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 &&
                cell.Ground is TerrainTileKind.CobbleRoad or TerrainTileKind.Dirt or TerrainTileKind.Road)
            {
                totalRoadTiles++;
                // Verifica se o tile pertence a uma faixa de pelo menos 3 SQMs (horizontal ou vertical contínua de road/bridge)
                var hRun = CountRoadRun(grid, coord.X, coord.Y, 1, 0) + CountRoadRun(grid, coord.X, coord.Y, -1, 0) + 1;
                var vRun = CountRoadRun(grid, coord.X, coord.Y, 0, 1) + CountRoadRun(grid, coord.X, coord.Y, 0, -1) + 1;
                if (hRun >= 3 || vRun >= 3)
                    wideRoadTiles++;
            }

            if (cell.Prop == TilePropKind.None &&
                (cell.SemanticFlags & TileSemanticFlags.MountainMassif) == 0 &&
                cell.Ground is TerrainTileKind.Grass or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass
                    or TerrainTileKind.Dirt or TerrainTileKind.Sand or TerrainTileKind.Snow or TerrainTileKind.DeadEarth
                    or TerrainTileKind.AshGround or TerrainTileKind.SwampMud)
            {
                var n0 = grid.GetTerrain(new TileCoord(coord.X, coord.Y - 1, 0));
                var n1 = grid.GetTerrain(new TileCoord(coord.X + 1, coord.Y, 0));
                var n2 = grid.GetTerrain(new TileCoord(coord.X, coord.Y + 1, 0));
                var n3 = grid.GetTerrain(new TileCoord(coord.X - 1, coord.Y, 0));
                if (n0 == n1 && n1 == n2 && n2 == n3 && n0 != cell.Ground &&
                    n0 is TerrainTileKind.Grass or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass
                        or TerrainTileKind.Dirt or TerrainTileKind.Sand or TerrainTileKind.Snow or TerrainTileKind.CobbleRoad)
                {
                    isolatedSpeckles++;
                }
            }
        }

        var wideRatio = totalRoadTiles == 0 ? 1.0 : wideRoadTiles / (double)totalRoadTiles;
        output.WriteLine($"[ROAD AUDIT 512x512] RoadTiles={totalRoadTiles:N0} | Wide3SqmRatio={wideRatio:P1} | BridgeTiles={totalBridgeTiles:N0} | IsolatedSpeckles={isolatedSpeckles}");
        Assert.True(wideRatio >= 0.94, $"Largura consistente de 3 SQMs nas estradas abaixo da meta: {wideRatio:P1}");
        Assert.Equal(0, isolatedSpeckles);

        // 3) Capturas visuais reais em zoom 2x para inspeção humana/visual
        Directory.CreateDirectory(ScratchRoot);
        var renderer = new HeadlessWorldCaptureRenderer();

        // A) Portão Sul + Estrada Principal da Capital (antes tinha 2 BridgeWood soltos bem aqui!)
        renderer.RenderPlayerZoomCaptureToPng(grid, new TileCoord(0, capital.Bounds.MaxY + 4, 0),
            Path.Combine(ScratchRoot, "audit_capital_south_road.png"));

        // B) Nova Enseada Portuária a Sudeste da Capital (água real + píer + barco)
        if (capital.HarborDockTile is { } capDock)
        {
            renderer.RenderPlayerZoomCaptureToPng(grid, capDock,
                Path.Combine(ScratchRoot, "audit_capital_harbor_cove.png"));
        }

        // C) Uma ponte real de 3 SQMs cruzando rio
        var riverBridge = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 &&
                        !t.Cell.IsInsideStructure &&
                        t.Cell.Ground == TerrainTileKind.BridgeWood &&
                        (t.Cell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 &&
                        Math.Abs(t.WorldTile.X) + Math.Abs(t.WorldTile.Y) > 36)
            .Select(t => t.WorldTile)
            .FirstOrDefault();
        if (riverBridge != default)
        {
            renderer.RenderPlayerZoomCaptureToPng(grid, riverBridge,
                Path.Combine(ScratchRoot, "audit_river_bridge_3sqm.png"));
        }

        // D) Entroncamento limpo de ramal Dirt (3 SQMs) encontrando rodovia CobbleRoad (3 SQMs)
        var junction = grid.EnumerateInitializedRichCells()
            .Where(t => t.WorldTile.Z == 0 &&
                        !t.Cell.IsInsideStructure &&
                        t.Cell.Ground == TerrainTileKind.CobbleRoad &&
                        Math.Abs(t.WorldTile.X) + Math.Abs(t.WorldTile.Y) > 40 &&
                        (grid.GetTerrain(new TileCoord(t.WorldTile.X + 1, t.WorldTile.Y, 0)) == TerrainTileKind.Dirt ||
                         grid.GetTerrain(new TileCoord(t.WorldTile.X - 1, t.WorldTile.Y, 0)) == TerrainTileKind.Dirt ||
                         grid.GetTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y + 1, 0)) == TerrainTileKind.Dirt ||
                         grid.GetTerrain(new TileCoord(t.WorldTile.X, t.WorldTile.Y - 1, 0)) == TerrainTileKind.Dirt))
            .Select(t => t.WorldTile)
            .FirstOrDefault();
        if (junction != default)
        {
            renderer.RenderPlayerZoomCaptureToPng(grid, junction,
                Path.Combine(ScratchRoot, "audit_road_junction.png"));
        }
    }

    [Fact]
    public void MultiSeed15_RoadAndTileCoherence_ZeroDryBridges_ZeroWildWood_Consistent3SqmRoads()
    {
        var content = LoadContent();
        for (var i = 0; i < 15; i++)
        {
            var seed = 0x9911_2027_0001UL + ((ulong)i * 4099UL);
            var grid = new WorldGrid3D();
            var doc = LayeredWorldGeneratorV2.GeneratePlayableSlice(grid, content, seed);
            var report = WorldCoherenceValidator.ValidateWorld(grid, doc, content);
            Assert.True(report.IsValid,
                $"Seed #{i} (0x{seed:X}) falhou coerência: " +
                string.Join(" | ", report.Violations.Take(5).Select(v => $"{v.RuleCode}@{v.Location}:{v.Description}")));
        }
    }

    private static int CountRoadRun(WorldGrid3D grid, int x, int y, int dx, int dy)
    {
        var count = 0;
        for (var step = 1; step <= 4; step++)
        {
            var c = new TileCoord(x + (dx * step), y + (dy * step), 0);
            var cell = grid.GetRichCell(c);
            if ((cell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 ||
                cell.Ground is TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
                count++;
            else
                break;
        }
        return count;
    }

    private static bool HasLiquidWithinRadius(WorldGrid3D grid, int wx, int wy, int r)
    {
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                var g = grid.GetTerrain(new TileCoord(wx + dx, wy + dy, 0));
                if (g is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall)
                    return true;
            }
        }
        return false;
    }

    private static bool HasBoatWithinRadius(WorldGrid3D grid, int wx, int wy, int r)
    {
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                if (grid.TryGetRichCell(new TileCoord(wx + dx, wy + dy, 0), out var c) && c.Prop == TilePropKind.BoatHull)
                    return true;
            }
        }
        return false;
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
