using System.Text.Json;
using ApprovalStudio.Web.Models;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;

namespace ApprovalStudio.Web.Services;

/// <summary>
/// Serviço do Visualizador de Mundo (/world-viewer):
/// renderiza os 13 andares (Z = -6..+6), rotas loopáveis de hunts (XP/Ouro/Loot/Risco),
/// faixas lógicas de dificuldade (nunca exibidas no HUD do jogador) e mapa de calor de mortes.
/// </summary>
public sealed class WorldViewerService
{
    private readonly StudioWebOptions _options;
    private readonly object _gate = new();
    private WorldGrid3D? _grid;
    private BakedWorldDocument? _doc;
    private readonly List<(TileCoord Pos, int DeathCount)> _recordedDeaths = [];

    public WorldViewerService(StudioWebOptions options)
    {
        _options = options;
    }

    public (WorldGrid3D Grid, BakedWorldDocument Doc) EnsureLoaded()
    {
        lock (_gate)
        {
            if (_grid is not null && _doc is not null)
                return (_grid, _doc);

            var grid = new WorldGrid3D();
            var bakedPath = Path.Combine(_options.DataDirectory, "world", "baked_world_v2.slopiamap");
            BakedWorldDocument doc;
            if (File.Exists(bakedPath))
            {
                doc = BakedWorldDocument.LoadFromFile(bakedPath, grid);
            }
            else
            {
                var content = ContentBundleCompiler.LoadFromDirectory(_options.DataDirectory);
                doc = LayeredWorldGeneratorV2.GenerateFullWorld(grid, content, content.WorldGenV2.Rules.DefaultWorldSeed);
            }

            _grid = grid;
            _doc = doc;
            return (grid, doc);
        }
    }

    public void RecordDeathForHeatmap(TileCoord pos, int count = 1)
    {
        lock (_gate)
        {
            _recordedDeaths.Add((pos, Math.Max(1, count)));
        }
    }

    public object GetSummary()
    {
        var (_, doc) = EnsureLoaded();
        List<(TileCoord Pos, int DeathCount)> deaths;
        lock (_gate)
            deaths = [.. _recordedDeaths];

        return new
        {
            seed = doc.Seed,
            halfExtentSqm = doc.HalfExtentSqm,
            minFloorZ = WorldGrid3D.MinZ,
            maxFloorZ = WorldGrid3D.MaxZ,
            cities = doc.Cities.Select(c => new
            {
                c.CityId,
                c.Name,
                biome = c.Biome.ToString(),
                c.LogicalDifficultyTier,
                c.HasSewerSubfloor,
                spawn = new { c.TempleSpawn.X, c.TempleSpawn.Y, c.TempleSpawn.Z }
            }),
            hunts = doc.Hunts.Select(h => new
            {
                h.HuntId,
                h.Title,
                biome = h.Biome.ToString(),
                h.TargetLevel,
                focus = h.Focus.ToString(),
                h.EstimatedLapSeconds,
                h.ConfiguredRespawnSeconds,
                waypointCount = h.MainLoopWaypoints.Count,
                hasRiskVariant = h.RiskVariantWaypoints.Count > 0,
                entrance = new { h.EntranceTile.X, h.EntranceTile.Y, h.EntranceTile.Z }
            }),
            dungeons = doc.Dungeons.Select(d => new
            {
                d.DungeonId,
                d.Title,
                biome = d.Biome.ToString(),
                d.RecommendedLevel,
                d.FloorCount,
                d.FinalBossTemplateId,
                entrance = new { d.SurfaceEntrance.X, d.SurfaceEntrance.Y, d.SurfaceEntrance.Z }
            }),
            boatRouteCount = doc.BoatRoutes.Count,
            secretCount = doc.Secrets.Count,
            simulatedNpcCount = doc.SimulatedNpcs.Count,
            recordedDeathPoints = deaths.Count
        };
    }

    public byte[] RenderFloorPngBytes(sbyte floorZ, bool showHuntRoutes, bool showDifficultyBands, bool showDeathHeatmap)
    {
        floorZ = (sbyte)Math.Clamp((int)floorZ, WorldGrid3D.MinZ, WorldGrid3D.MaxZ);
        var (grid, doc) = EnsureLoaded();
        List<(TileCoord Pos, int DeathCount)>? deaths = null;
        if (showDeathHeatmap)
        {
            lock (_gate)
            {
                deaths = _recordedDeaths.Count > 0
                    ? [.. _recordedDeaths]
                    : doc.Hunts.Select(h => (h.MainLoopWaypoints[h.MainLoopWaypoints.Count / 2], Math.Max(1, h.TargetLevel / 18))).ToList();
            }
        }

        var h = doc.HalfExtentSqm;
        var size = (h * 2) + 1;
        var rgba = new byte[size * size * 4];

        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var px = wx + h;
                var py = wy + h;
                var idx = ((py * size) + px) * 4;

                sbyte displayZ = floorZ;
                RichTileCell cell = default;
                if (floorZ == 0)
                {
                    for (sbyte tz = WorldGrid3D.MaxZ; tz >= 0; tz--)
                    {
                        if (grid.TryGetRichCell(new TileCoord(wx, wy, tz), out var topCell))
                        {
                            displayZ = tz;
                            cell = topCell;
                            break;
                        }
                    }
                }
                else if (!grid.TryGetRichCell(new TileCoord(wx, wy, floorZ), out cell))
                {
                    rgba[idx] = 12; rgba[idx + 1] = 14; rgba[idx + 2] = 19; rgba[idx + 3] = 255;
                    continue;
                }

                var (baseCol, lightCol, darkCol, _) = WorldTileSupplementSynthesizer.GetTerrainMaterialPalette(cell.Ground);
                var col = cell.Ground == TerrainTileKind.StoneWall ? darkCol
                    : (cell.Prop != TilePropKind.None ? lightCol : baseCol);
                var shade = 1.0f + (displayZ * 0.085f);

                rgba[idx] = (byte)Math.Clamp((int)(col.R * shade), 0, 255);
                rgba[idx + 1] = (byte)Math.Clamp((int)(col.G * shade), 0, 255);
                rgba[idx + 2] = (byte)Math.Clamp((int)(col.B * shade), 0, 255);
                rgba[idx + 3] = 255;
            }
        }

        if (showDifficultyBands && floorZ == 0)
        {
            foreach (var hunt in doc.Hunts)
            {
                var tierRatio = Math.Clamp(hunt.TargetLevel / 85.0, 0.0, 1.0);
                var rCol = (byte)(60 + (int)(195 * tierRatio));
                var gCol = (byte)(220 - (int)(170 * tierRatio));
                DrawCircle(rgba, size, hunt.EntranceTile.X + h, hunt.EntranceTile.Y + h, 14, rCol, gCol, 55);
            }
        }

        if (showHuntRoutes && floorZ == 0)
        {
            foreach (var hunt in doc.Hunts)
            {
                var (r, g, b) = hunt.Focus switch
                {
                    HuntRewardFocusKind.Xp => ((byte)80, (byte)220, (byte)255),
                    HuntRewardFocusKind.Gold => ((byte)255, (byte)215, (byte)64),
                    HuntRewardFocusKind.Loot => ((byte)210, (byte)120, (byte)255),
                    _ => ((byte)120, (byte)255, (byte)160)
                };
                for (var i = 0; i < hunt.MainLoopWaypoints.Count - 1; i++)
                    DrawLine(rgba, size, hunt.MainLoopWaypoints[i].X + h, hunt.MainLoopWaypoints[i].Y + h, hunt.MainLoopWaypoints[i + 1].X + h, hunt.MainLoopWaypoints[i + 1].Y + h, r, g, b);
                for (var i = 0; i < hunt.RiskVariantWaypoints.Count - 1; i++)
                    DrawLine(rgba, size, hunt.RiskVariantWaypoints[i].X + h, hunt.RiskVariantWaypoints[i].Y + h, hunt.RiskVariantWaypoints[i + 1].X + h, hunt.RiskVariantWaypoints[i + 1].Y + h, 255, 95, 65);
            }
        }

        if (deaths is not null)
        {
            foreach (var (pos, count) in deaths)
            {
                if (pos.Z != floorZ || count <= 0) continue;
                DrawHeatBlob(rgba, size, pos.X + h, pos.Y + h, Math.Clamp(3 + count, 4, 12));
            }
        }

        var tmpPath = Path.Combine(Path.GetTempPath(), $"slopia_wv_{Guid.NewGuid():N}.png");
        try
        {
            WorldTileSupplementSynthesizer.WriteUncompressedPngRgba(tmpPath, size, size, rgba);
            return File.ReadAllBytes(tmpPath);
        }
        finally
        {
            if (File.Exists(tmpPath))
                File.Delete(tmpPath);
        }
    }

    private static void DrawLine(byte[] rgba, int size, int x0, int y0, int x1, int y1, byte r, byte g, byte b)
    {
        var steps = Math.Max(1, Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)));
        for (var i = 0; i <= steps; i++)
        {
            var px = x0 + ((x1 - x0) * i / steps);
            var py = y0 + ((y1 - y0) * i / steps);
            if ((uint)px >= (uint)size || (uint)py >= (uint)size) continue;
            var idx = ((py * size) + px) * 4;
            rgba[idx] = r; rgba[idx + 1] = g; rgba[idx + 2] = b; rgba[idx + 3] = 255;
        }
    }

    private static void DrawCircle(byte[] rgba, int size, int cx, int cy, int rad, byte r, byte g, byte b)
    {
        for (var a = 0; a < 48; a++)
        {
            var th = a * Math.PI * 2.0 / 48.0;
            var px = cx + (int)Math.Round(Math.Cos(th) * rad);
            var py = cy + (int)Math.Round(Math.Sin(th) * rad);
            if ((uint)px >= (uint)size || (uint)py >= (uint)size) continue;
            var idx = ((py * size) + px) * 4;
            rgba[idx] = r; rgba[idx + 1] = g; rgba[idx + 2] = b; rgba[idx + 3] = 255;
        }
    }

    private static void DrawHeatBlob(byte[] rgba, int size, int cx, int cy, int rad)
    {
        for (var dy = -rad; dy <= rad; dy++)
        {
            for (var dx = -rad; dx <= rad; dx++)
            {
                var d2 = (dx * dx) + (dy * dy);
                if (d2 > rad * rad) continue;
                var px = cx + dx;
                var py = cy + dy;
                if ((uint)px >= (uint)size || (uint)py >= (uint)size) continue;
                var idx = ((py * size) + px) * 4;
                var alpha = 1.0f - (MathF.Sqrt(d2) / (rad + 0.5f));
                rgba[idx] = (byte)Math.Clamp(rgba[idx] + (int)(220 * alpha), 0, 255);
                rgba[idx + 1] = (byte)Math.Clamp((int)(rgba[idx + 1] * (1f - 0.5f * alpha)), 0, 255);
                rgba[idx + 2] = (byte)Math.Clamp((int)(rgba[idx + 2] * (1f - 0.7f * alpha)), 0, 255);
            }
        }
    }
}
