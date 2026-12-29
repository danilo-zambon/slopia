using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

/// <summary>
/// Contexto intermediário em memória das 9 camadas determinísticas do Gerador de Mundo v2:
/// Permite executar o pipeline completo (512×512 ou fatia jogável Fase 2) OU regenerar
/// individualmente uma camada / sub-região preservando 100% dos tiles marcados como HandLocked.
/// </summary>
public sealed class WorldGenPipelineContext
{
    public required ulong Seed { get; init; }
    public required int HalfExtent { get; init; }
    public required ImmutableWorldContent Content { get; init; }
    public required WorldGrid3D Grid { get; init; }
    public required BakedWorldDocument Document { get; init; }
    public bool IsPlayableSliceMode { get; init; }

    // Campos escalares 2D de superfície [-HalfExtent..+HalfExtent]
    public int Width => (HalfExtent * 2) + 1;
    public sbyte[,] SurfaceTopZ { get; set; } = new sbyte[0, 0];
    public float[,] ElevationFloat { get; set; } = new float[0, 0];
    public bool[,] IsWaterMask { get; set; } = new bool[0, 0];
    public bool[,] IsRiverMask { get; set; } = new bool[0, 0];
    public BiomeKind[,] SurfaceBiome { get; set; } = new BiomeKind[0, 0];

    public (int Ix, int Iy) ToIndex(int wx, int wy) => (wx + HalfExtent, wy + HalfExtent);
    public bool InBounds2D(int wx, int wy) => wx >= -HalfExtent && wx <= HalfExtent && wy >= -HalfExtent && wy <= HalfExtent;

    public DeterministicRng CreateLayerRng(WorldGenLayerId layer, int salt = 0)
    {
        var mixed = Seed ^ ((ulong)layer * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)salt * 0xBF58476D1CE4E5B9UL);
        return new DeterministicRng(mixed == 0 ? 0x510B1AUL : mixed);
    }
}

public static partial class LayeredWorldGeneratorV2
{
    private static readonly (int Dx, int Dy)[] Cardinal4 = [(0, -1), (1, 0), (0, 1), (-1, 0)];
    private static readonly (int Dx, int Dy)[] Neighbor8 = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    /// <summary>
    /// Gera a Fatia Jogável da Fase 2: 1 cidade completa (com treino, mercado por bancadas e esgoto),
    /// 3 hunts loopáveis (XP, Ouro, Loot) de 4–10 min, 1 dungeon multi-andar com boss + atalho,
    /// rios com cachoeira/pontes, patamares de relevo e acabamento visual final.
    /// </summary>
    public static BakedWorldDocument GeneratePlayableSlice(WorldGrid3D grid, ImmutableWorldContent content, ulong seed)
    {
        return RunPipelineInternal(grid, content, seed, halfExtentOverride: 96, playableSliceOnly: true);
    }

    /// <summary>
    /// Gera o Mundo Completo (512×512 SQMs por padrão em worldgen_v2_rules.json, 13 andares Z = -6..+6,
    /// 10 biomas geograficamente plausíveis, 5 cidades, 10 marcos, barcos/atalhos, 24 hunts loopáveis,
    /// 6 dungeons profundas até Z=-6, vilas P/M/G, ruínas narrativas, segredos, NPCs Utility-AI e fauna).
    /// </summary>
    public static BakedWorldDocument GenerateFullWorld(WorldGrid3D grid, ImmutableWorldContent content, ulong seed, int? halfExtentOverride = null)
    {
        var half = halfExtentOverride ?? Math.Clamp(content.WorldGenV2.Rules.HalfExtentSqm, 96, 512);
        return RunPipelineInternal(grid, content, seed, half, playableSliceOnly: false);
    }

    /// <summary>
    /// Regenera seletivamente uma camada (e decoração dependente se necessário) ou apenas um retângulo
    /// regional, preservando intactos todos os tiles com HandLocked == true.
    /// </summary>
    public static void RegenerateLayerOrRegion(
        WorldGrid3D grid,
        BakedWorldDocument doc,
        ImmutableWorldContent content,
        WorldGenLayerId layer,
        WorldRect2D? regionFilter = null,
        ulong? newLayerSeedOverride = null)
    {
        var effectiveSeed = newLayerSeedOverride ?? doc.Seed;
        var ctx = HydrateContextFromExistingGrid(grid, doc, content, effectiveSeed);

        ExecuteSingleLayer(ctx, layer, regionFilter);
        if (layer < WorldGenLayerId.AutotilingAndCausalDecoration)
            ExecuteSingleLayer(ctx, WorldGenLayerId.AutotilingAndCausalDecoration, regionFilter);

        EnsureFullRoundTripConnectivity(ctx, regionFilter);
    }

    private static BakedWorldDocument RunPipelineInternal(
        WorldGrid3D grid,
        ImmutableWorldContent content,
        ulong seed,
        int halfExtentOverride,
        bool playableSliceOnly)
    {
        var doc = new BakedWorldDocument
        {
            Seed = seed,
            HalfExtentSqm = halfExtentOverride,
            StarterTempleSpawn = new TileCoord(0, 0, 0)
        };
        grid.WorldBoundaryHalfExtent = halfExtentOverride;

        var w = (halfExtentOverride * 2) + 1;
        var ctx = new WorldGenPipelineContext
        {
            Seed = seed,
            HalfExtent = halfExtentOverride,
            Content = content,
            Grid = grid,
            Document = doc,
            IsPlayableSliceMode = playableSliceOnly,
            SurfaceTopZ = new sbyte[w, w],
            ElevationFloat = new float[w, w],
            IsWaterMask = new bool[w, w],
            IsRiverMask = new bool[w, w],
            SurfaceBiome = new BiomeKind[w, w]
        };

        for (byte l = 1; l <= 9; l++)
            ExecuteSingleLayer(ctx, (WorldGenLayerId)l, regionFilter: null);

        EnsureFullRoundTripConnectivity(ctx, regionFilter: null);
        return doc;
    }

    private static WorldGenPipelineContext HydrateContextFromExistingGrid(
        WorldGrid3D grid,
        BakedWorldDocument doc,
        ImmutableWorldContent content,
        ulong seed)
    {
        var h = doc.HalfExtentSqm;
        var w = (h * 2) + 1;
        var ctx = new WorldGenPipelineContext
        {
            Seed = seed,
            HalfExtent = h,
            Content = content,
            Grid = grid,
            Document = doc,
            IsPlayableSliceMode = doc.Cities.Count <= 1 && h <= 110,
            SurfaceTopZ = new sbyte[w, w],
            ElevationFloat = new float[w, w],
            IsWaterMask = new bool[w, w],
            IsRiverMask = new bool[w, w],
            SurfaceBiome = new BiomeKind[w, w]
        };

        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var c0 = grid.GetRichCell(new TileCoord(wx, wy, 0));
                ctx.SurfaceBiome[ix, iy] = c0.Biome;
                ctx.IsWaterMask[ix, iy] = c0.Ground is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;
                sbyte topZ = 0;
                for (sbyte z = 6; z >= 1; z--)
                {
                    if (grid.TryGetRichCell(new TileCoord(wx, wy, z), out var cz) &&
                        (cz.Ground == TerrainTileKind.MountainRock || (cz.SemanticFlags & TileSemanticFlags.MountainMassif) != 0))
                    {
                        topZ = z;
                        break;
                    }
                }
                ctx.SurfaceTopZ[ix, iy] = topZ;
            }
        }

        return ctx;
    }

    private static void ExecuteSingleLayer(WorldGenPipelineContext ctx, WorldGenLayerId layer, WorldRect2D? regionFilter)
    {
        switch (layer)
        {
            case WorldGenLayerId.ReliefAndElevation: RunLayer01_Relief(ctx, regionFilter); break;
            case WorldGenLayerId.Hydrology: RunLayer02_Hydrology(ctx, regionFilter); break;
            case WorldGenLayerId.ClimateAndBiomes: RunLayer03_ClimateAndBiomes(ctx, regionFilter); break;
            case WorldGenLayerId.CitiesLandmarksAndHarbors: RunLayer04_CitiesLandmarksHarbors(ctx, regionFilter); break;
            case WorldGenLayerId.RoadsAndBridges: RunLayer05_RoadsAndBridges(ctx, regionFilter); break;
            case WorldGenLayerId.LoopableHunts: RunLayer06_LoopableHunts(ctx, regionFilter); break;
            case WorldGenLayerId.DungeonsVillagesAndRuins: RunLayer07_DungeonsVillagesRuins(ctx, regionFilter); break;
            case WorldGenLayerId.AutotilingAndCausalDecoration: RunLayer08_CausalDecoration(ctx, regionFilter); break;
            case WorldGenLayerId.PopulationNpcsAndEvents: RunLayer09_PopulationAndNpcs(ctx, regionFilter); break;
        }
    }

    private static void SetCellRespectingLock(WorldGenPipelineContext ctx, TileCoord coord, RichTileCell cell, WorldRect2D? regionFilter = null)
    {
        if (regionFilter is not null && !regionFilter.Contains(coord.X, coord.Y))
            return;
        if (ctx.Grid.IsHandLocked(coord))
            return;

        var variant = cell.GroundVariant == 0
            ? AutotileBorderResolver.PickNonRepeatingGroundVariant(coord.X, coord.Y, ctx.Seed)
            : cell.GroundVariant;
        var packed = RichTileCell.PackVariantAndLight(variant, cell.LightRadius);
        ctx.Grid.SetRichCell(coord, cell with { VariantAndLight = packed }, respectHandLock: true);
    }

    // =========================================================================
    // CAMADA 1 — RELEVO E PATAMARES SUSTENTADOS (Z = 0..+6)
    // =========================================================================
    private static void RunLayer01_Relief(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        var seed = (int)(ctx.Seed & 0x7FFFFFFF);

        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var nx = wx / (float)h;
                var ny = wy / (float)h;
                var distOrigin = MathF.Sqrt((nx * nx) + (ny * ny));
                var nearMapEdge = wx <= -h + 3 || wx >= h - 3 || wy <= -h + 3 || wy >= h - 3;

                // Planície central acolhedora em torno de (0,0) para a Cidade Inicial e primeiras rotas
                var centerFlatten = Math.Clamp((distOrigin - 0.16f) / 0.22f, 0f, 1f);

                var fbm = Fbm2D(wx * 0.018f, wy * 0.018f, seed, octaves: 4);
                var ridge = 1.0f - MathF.Abs(Fbm2D((wx + 310) * 0.014f, (wy - 190) * 0.014f, seed ^ 0x55AA, octaves: 3) * 2.0f - 1.0f);

                // Cordilheira alpina ao Norte/Nordeste (sobe até Z=+6 no mundo completo) e Maciço Vulcânico a Sudeste
                var northRidgeBoost = Math.Clamp((-ny - 0.25f) * 1.4f, 0f, 1f) * Math.Clamp((nx + 0.55f), 0.2f, 1f);
                var seCalderaDist = MathF.Sqrt(((nx - 0.72f) * (nx - 0.72f)) + ((ny - 0.70f) * (ny - 0.70f)));
                var seCalderaBoost = (!ctx.IsPlayableSliceMode && seCalderaDist < 0.44f)
                    ? Math.Clamp((0.44f - seCalderaDist) * 2.2f, 0f, 1f)
                    : 0f;

                // Costa oeste suavemente rebaixada para formar litoral e arquipélago
                var westCoastDip = nx < -0.68f ? ((-0.68f - nx) * 2.6f) : 0f;

                var elev = ((fbm * 0.55f) + (ridge * 0.45f) + (northRidgeBoost * 0.65f) + (seCalderaBoost * 0.55f)) * centerFlatten - westCoastDip;

                // Bacia vulcânica caminhável em Z=0 no quadrante SE (caldeira interior explorável cercada de cristas!)
                if (!ctx.IsPlayableSliceMode)
                {
                    var vdx = nx - 0.68f;
                    var vdy = ny - 0.66f;
                    var vDist = MathF.Sqrt((vdx * vdx) + (vdy * vdy));
                    if (vDist < 0.16f)
                        elev = Math.Min(elev, 0.54f);
                }

                ctx.ElevationFloat[ix, iy] = elev;

                sbyte topZ = 0;
                if (!nearMapEdge && elev > 0.72f)
                {
                    var maxAllowedZ = ctx.IsPlayableSliceMode ? 3 : 6;
                    var rawZ = 1 + (int)MathF.Floor((elev - 0.72f) * 7.8f);
                    topZ = (sbyte)Math.Clamp(rawZ, 1, maxAllowedZ);
                }
                ctx.SurfaceTopZ[ix, iy] = topZ;
            }
        }

        // Garante aninhamento piramidal estrito: um patamar Z só existe se todos os 8 vizinhos em Z-1 tiverem altura >= Z-1
        // (elimina agulhas 1x1 artificiais e garante 100% de sustentação física de todo piso Z > 0!)
        for (sbyte z = 6; z >= 1; z--)
        {
            var changed = true;
            var passes = 0;
            while (changed && passes++ < 4)
            {
                changed = false;
                for (var wy = -h + 1; wy <= h - 1; wy++)
                {
                    for (var wx = -h + 1; wx <= h - 1; wx++)
                    {
                        var (ix, iy) = ctx.ToIndex(wx, wy);
                        if (ctx.SurfaceTopZ[ix, iy] < z)
                            continue;

                        var supportedNeighbors = 0;
                        foreach (var (dx, dy) in Neighbor8)
                        {
                            if (ctx.SurfaceTopZ[ix + dx, iy + dy] >= z - 1)
                                supportedNeighbors++;
                        }

                        var sameLevelCardinals = 0;
                        foreach (var (dx, dy) in Cardinal4)
                        {
                            if (ctx.SurfaceTopZ[ix + dx, iy + dy] >= z)
                                sameLevelCardinals++;
                        }

                        if (supportedNeighbors < 8 || sameLevelCardinals < 2)
                        {
                            ctx.SurfaceTopZ[ix, iy] = (sbyte)(z - 1);
                            changed = true;
                        }
                    }
                }
            }
        }

        // Inicializa o piso base Z=0 e os patamares sustentados Z=1..+6 + Rampas naturais de acesso entre patamares!
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var topZ = ctx.SurfaceTopZ[ix, iy];
                var baseFlags = topZ > 0 ? TileSemanticFlags.MountainMassif : TileSemanticFlags.None;
                var g0 = topZ > 0 ? TerrainTileKind.MountainRock : TerrainTileKind.Grass;
                SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), new RichTileCell(g0, BiomeKind.Fields, TilePropKind.None, 0, baseFlags), regionFilter);

                for (sbyte z = 1; z <= topZ; z++)
                {
                    var flagsZ = z < topZ ? TileSemanticFlags.MountainMassif : TileSemanticFlags.None;
                    SetCellRespectingLock(
                        ctx,
                        new TileCoord(wx, wy, z),
                        new RichTileCell(TerrainTileKind.MountainRock, BiomeKind.Mountains, TilePropKind.None, 0, flagsZ),
                        regionFilter);
                }
            }
        }

        // A conexão de rampas de montanha acontece ao fim da Camada 3 (após Hidrologia e Biomas)
        // para garantir que nenhuma rampa caia em cima de rio ou água!
    }

    private static void ConnectAllMountainTerracesWithRamps(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        for (sbyte z = 1; z <= 6; z++)
        {
            var visited = new HashSet<(int X, int Y)>();
            for (var wy = -h + 2; wy <= h - 2; wy++)
            {
                for (var wx = -h + 2; wx <= h - 2; wx++)
                {
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceTopZ[ix, iy] < z || !visited.Add((wx, wy)))
                        continue;

                    // BFS do platô caminhável exposto (SurfaceTopZ == z)
                    var comp = new List<(int X, int Y)>();
                    var q = new Queue<(int X, int Y)>();
                    q.Enqueue((wx, wy));
                    while (q.Count > 0)
                    {
                        var cur = q.Dequeue();
                        comp.Add(cur);
                        foreach (var (dx, dy) in Cardinal4)
                        {
                            var nx = cur.X + dx;
                            var ny = cur.Y + dy;
                            if (!ctx.InBounds2D(nx, ny)) continue;
                            var (nix, niy) = ctx.ToIndex(nx, ny);
                            if (ctx.SurfaceTopZ[nix, niy] >= z && visited.Add((nx, ny)))
                                q.Enqueue((nx, ny));
                        }
                    }

                    // Encontra uma borda seca e caminhável onde o pé da rampa (Z-1) e o topo (Z) são ambos caminháveis!
                    (int LowerX, int LowerY, int UpperX, int UpperY, TerrainTileKind RampKind)? chosen = null;
                    foreach (var (cx, cy) in comp)
                    {
                        var (cix, ciy) = ctx.ToIndex(cx, cy);
                        if (ctx.SurfaceTopZ[cix, ciy] != z)
                            continue;
                        if (!ctx.Grid.IsWalkableTerrain(new TileCoord(cx, cy, z)))
                            continue;

                        (int Dx, int Dy, TerrainTileKind RampToThis)[] probes =
                        [
                            (0, 1, TerrainTileKind.RampNorth),
                            (-1, 0, TerrainTileKind.RampEast),
                            (1, 0, TerrainTileKind.RampWest),
                            (0, -1, TerrainTileKind.RampSouth)
                        ];

                        foreach (var (sdx, sdy, rampKind) in probes)
                        {
                            var lx = cx + sdx;
                            var ly = cy + sdy;
                            if (!ctx.InBounds2D(lx, ly)) continue;
                            var (lix, liy) = ctx.ToIndex(lx, ly);
                            if (ctx.SurfaceTopZ[lix, liy] != z - 1)
                                continue;
                            var lowerCoord = new TileCoord(lx, ly, (sbyte)(z - 1));
                            if (z == 1 && ctx.IsWaterMask[lix, liy])
                                continue;
                            var lowerCell = ctx.Grid.GetRichCell(lowerCoord);
                            if (!ctx.Grid.IsWalkableTerrain(lowerCoord) || WorldCoherenceValidator.IsRamp(lowerCell.Ground))
                                continue;

                            chosen = (lx, ly, cx, cy, rampKind);
                            break;
                        }
                        if (chosen.HasValue)
                            break;
                    }

                    if (chosen is { } ch)
                    {
                        var rampCoord = new TileCoord(ch.LowerX, ch.LowerY, (sbyte)(z - 1));
                        var prev = ctx.Grid.GetRichCell(rampCoord);
                        SetCellRespectingLock(ctx, rampCoord, prev with { Ground = ch.RampKind, Prop = TilePropKind.None }, regionFilter);
                    }
                }
            }
        }
    }

    // =========================================================================
    // CAMADA 2 — HIDROLOGIA (RIOS MORRO ABAIXO, CACHOEIRAS, LAGOS E LITORAL/ILHAS)
    // =========================================================================
    private static void RunLayer02_Hydrology(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        var seed = (int)(ctx.Seed & 0x7FFFFFFF) ^ 0x13572468;

        // 1. Mar costeiro orgânico a Oeste + Ilhas costeiras (apenas no mundo completo; na fatia Fase 2 mantém lagos e 2 rios)
        if (!ctx.IsPlayableSliceMode)
        {
            for (var wy = -h; wy <= h; wy++)
            {
                for (var wx = -h; wx <= -h + 58; wx++)
                {
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceTopZ[ix, iy] > 0)
                        continue;

                    var coastWave = Fbm2D(wx * 0.035f, wy * 0.028f, seed + 77, 3) * 26f;
                    var shoreX = -h + 38 + coastWave;
                    if (wx < shoreX)
                    {
                        // Arquipélago: 2 ilhas orgânicas na faixa marítima!
                        var isl1 = MathF.Sqrt(MathF.Pow(wx - (-h + 19), 2) + MathF.Pow(wy - (-52), 2));
                        var isl2 = MathF.Sqrt(MathF.Pow(wx - (-h + 21), 2) + MathF.Pow(wy - 64, 2));
                        var islandNoise = (Fbm2D(wx * 0.09f, wy * 0.09f, seed + 303, 2) - 0.5f) * 7f;
                        if (isl1 + islandNoise < 13f || isl2 + islandNoise < 14f)
                            continue;

                        ctx.IsWaterMask[ix, iy] = true;
                        SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), new RichTileCell(TerrainTileKind.Water, BiomeKind.CoastAndIslands), regionFilter);
                    }
                }
            }
        }

        // 2. Rios que nascem no alto e correm morro abaixo com meandros orgânicos (e cachoeiras em quedas de Z!)
        var riverCount = ctx.IsPlayableSliceMode ? 2 : 4;
        for (var r = 0; r < riverCount; r++)
        {
            // Nascente nas encostas norte/nordeste (longe do Templo central!)
            var startX = ctx.IsPlayableSliceMode
                ? (r == 0 ? 44 : -48)
                : -90 + (r * 75);
            var startY = ctx.IsPlayableSliceMode
                ? -h + 14
                : -h + 28 + ((r & 1) * 18);

            CarveDownhillRiver(ctx, startX, startY, seed + (r * 997), regionFilter);
        }

        // 3. Lago natural em bacia baixa (sem tocar o Templo inicial!)
        var lakeCenters = ctx.IsPlayableSliceMode
            ? new (int X, int Y, float R)[] { (42, 38, 9.5f) }
            : new (int X, int Y, float R)[] { (62, 54, 13f), (-84, 92, 15f), (118, -74, 12f) };

        foreach (var (lx, ly, lr) in lakeCenters)
        {
            var bound = (int)MathF.Ceiling(lr + 6f);
            for (var dy = -bound; dy <= bound; dy++)
            {
                for (var dx = -bound; dx <= bound; dx++)
                {
                    var wx = lx + dx;
                    var wy = ly + dy;
                    if (!ctx.InBounds2D(wx, wy) || (Math.Abs(wx) < 34 && Math.Abs(wy) < 30))
                        continue;
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceTopZ[ix, iy] > 0)
                        continue;

                    var d = MathF.Sqrt((dx * dx) + (dy * dy));
                    var wobble = (Fbm2D(wx * 0.11f, wy * 0.11f, seed + 515, 2) - 0.5f) * 5.2f;
                    if (d + wobble <= lr)
                    {
                        ctx.IsWaterMask[ix, iy] = true;
                        SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), new RichTileCell(TerrainTileKind.Water, BiomeKind.Fields), regionFilter);
                    }
                }
            }
        }
    }

    private static void CarveDownhillRiver(WorldGenPipelineContext ctx, int startX, int startY, int riverSeed, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        float curX = Math.Clamp(startX, -h + 8, h - 8);
        float curY = Math.Clamp(startY, -h + 8, h - 8);
        var maxSteps = h * 3;

        for (var step = 0; step < maxSteps; step++)
        {
            var wx = (int)MathF.Round(curX);
            var wy = (int)MathF.Round(curY);
            if (wx <= -h + 3 || wx >= h - 3 || wy <= -h + 3 || wy >= h - 3)
                break;

            var (ix, iy) = ctx.ToIndex(wx, wy);
            var z = ctx.SurfaceTopZ[ix, iy];

            // Contorna organicamente o perímetro urbano da Capital (-34..+34, -28..+28) mantendo o canal 100% contínuo!
            if (Math.Abs(wx) < 38 && Math.Abs(wy) < 32)
            {
                curX = wx >= 0 ? MathF.Max(curX + 1.3f, 38.5f) : MathF.Min(curX - 1.3f, -38.5f);
                wx = (int)MathF.Round(curX);
                if (!ctx.InBounds2D(wx, wy)) break;
                (ix, iy) = ctx.ToIndex(wx, wy);
                z = ctx.SurfaceTopZ[ix, iy];
            }

            // Largura orgânica variável (2..3 de raio = 4..6 SQMs de largura, sempre contínua sob pontes!)
            var halfW = 2 + ((int)(Fbm2D(wx * 0.08f, wy * 0.08f, riverSeed, 2) * 2.1f) & 1);
            for (var oy = -halfW; oy <= halfW; oy++)
            {
                for (var ox = -halfW; ox <= halfW; ox++)
                {
                    if ((ox * ox) + (oy * oy) > (halfW * halfW) + 1)
                        continue;
                    var rx = wx + ox;
                    var ry = wy + oy;
                    if (!ctx.InBounds2D(rx, ry) || (Math.Abs(rx) < 34 && Math.Abs(ry) < 30))
                        continue;

                    var (rix, riy) = ctx.ToIndex(rx, ry);
                    var rz = ctx.SurfaceTopZ[rix, riy];
                    if (rz > z)
                        continue; // Nunca sobe morro acima!

                    // Verifica se há queda de patamar (cachoeira animada na face sul/leste!)
                    var isWaterfallEdge = rz > 0 &&
                        ((ctx.InBounds2D(rx, ry + 1) && ctx.SurfaceTopZ[rix, riy + 1] < rz) ||
                         (ctx.InBounds2D(rx - 1, ry) && ctx.SurfaceTopZ[rix - 1, riy] < rz));

                    var curGround = ctx.Grid.GetTerrain(new TileCoord(rx, ry, rz));
                    if (WorldCoherenceValidator.IsRamp(curGround))
                        continue;

                    ctx.IsRiverMask[rix, riy] = true;
                    if (rz == 0)
                        ctx.IsWaterMask[rix, riy] = true;

                    SetCellRespectingLock(
                        ctx,
                        new TileCoord(rx, ry, rz),
                        new RichTileCell(isWaterfallEdge ? TerrainTileKind.Waterfall : TerrainTileKind.Water, BiomeKind.Fields),
                        regionFilter);
                }
            }

            // Escoa para a direção de menor elevação combinada com gravidade Sul-Oeste e meandro senoidal suave
            var meanderAngle = (Fbm2D(curX * 0.032f, curY * 0.032f, riverSeed + 41, 2) - 0.5f) * 2.1f;
            var gradX = -0.32f + MathF.Sin(meanderAngle) * 0.78f;
            var gradY = 0.86f + MathF.Cos(meanderAngle) * 0.34f;

            // Segue declive real do terreno quando disponível
            if (ctx.InBounds2D(wx + 2, wy) && ctx.InBounds2D(wx - 2, wy))
                gradX += (ctx.ElevationFloat[ix - 2, iy] - ctx.ElevationFloat[ix + 2, iy]) * 1.4f;
            if (ctx.InBounds2D(wx, wy + 2) && ctx.InBounds2D(wx, wy - 2))
                gradY += (ctx.ElevationFloat[ix, iy - 2] - ctx.ElevationFloat[ix, iy + 2]) * 1.4f;

            var len = MathF.Max(0.01f, MathF.Sqrt((gradX * gradX) + (gradY * gradY)));
            curX += (gradX / len) * 1.1f;
            curY += (gradY / len) * 1.1f;
        }
    }

    // =========================================================================
    // CAMADA 3 — CLIMA E 10 BIOMAS PLAUSÍVEIS + FAIXAS DE TRANSIÇÃO GRADUAIS
    // =========================================================================
    private static void RunLayer03_ClimateAndBiomes(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        var seed = (int)(ctx.Seed & 0x7FFFFFFF) ^ 0x77112233;
        var rules = ctx.Content.WorldGenV2.Rules;
        var biomeMap = ctx.Content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);

        // Pré-calcula campo rápido de distância aproximada à água para umidade realista
        var moistureField = ComputeHydrologyMoistureField(ctx, seed);

        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var topZ = ctx.SurfaceTopZ[ix, iy];
                var nx = wx / (float)h;
                var ny = wy / (float)h;
                var distRatio = MathF.Sqrt((nx * nx) + (ny * ny));

                // Dither orgânico de transição (mistura faixas de 8-12 SQMs sem linha reta!)
                var ditherX = (Fbm2D(wx * 0.09f, wy * 0.09f, seed + 19, 2) - 0.5f) * (rules.BiomeTransitionBandWidthSqm / (float)h);
                var ditherY = (Fbm2D((wx + 97) * 0.09f, (wy - 53) * 0.09f, seed + 83, 2) - 0.5f) * (rules.BiomeTransitionBandWidthSqm / (float)h);
                var dnx = nx + ditherX;
                var dny = ny + ditherY;

                // Temperatura: mais fria ao norte (-Y) e em grandes altitudes (topZ), mais quente ao sul/leste
                var temp = 0.52f + (dny * 0.36f) + (dnx * 0.10f) - (topZ * 0.095f)
                         + ((Fbm2D(wx * 0.015f, wy * 0.015f, seed + 401, 2) - 0.5f) * 0.16f);
                temp = Math.Clamp(temp, 0f, 1f);

                // Umidade: alta perto de rios/litoral oeste, baixa na sombra de chuva a leste das montanhas
                var rainShadow = dnx > 0.25f ? (dnx - 0.25f) * 0.45f : 0f;
                var moist = Math.Clamp(moistureField[ix, iy] - rainShadow, 0f, 1f);

                ctx.SurfaceBiome[ix, iy] = ClassifyPlausibleBiome(ctx.IsPlayableSliceMode, dnx, dny, distRatio, topZ, temp, moist, ctx.IsWaterMask[ix, iy]);
            }
        }

        // Passo obrigatório de separação geográfica: insere faixa mediadora onde quer que dois biomas proibidos se toquem!
        EnforceForbiddenBiomeSeparation(ctx, biomeMap);

        // Aplica terrenos naturais primários/secundários e líquidos próprios de cada bioma (com manchas orgânicas suaves!)
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var biome = ctx.SurfaceBiome[ix, iy];
                var spec = biomeMap[biome];
                var topZ = ctx.SurfaceTopZ[ix, iy];

                for (sbyte z = 0; z <= topZ; z++)
                {
                    var coord = new TileCoord(wx, wy, z);
                    var cur = ctx.Grid.GetRichCell(coord);
                    if (WorldCoherenceValidator.IsRamp(cur.Ground))
                    {
                        SetCellRespectingLock(ctx, coord, cur with { Biome = biome }, regionFilter);
                        continue;
                    }

                    TerrainTileKind targetGround;
                    if (cur.Ground == TerrainTileKind.Waterfall)
                    {
                        targetGround = TerrainTileKind.Waterfall;
                    }
                    else if (cur.Ground == TerrainTileKind.Water || (z == 0 && ctx.IsWaterMask[ix, iy]))
                    {
                        targetGround = spec.LiquidTerrain;
                    }
                    else if (z < topZ)
                    {
                        targetGround = biome == BiomeKind.VolcanicLands ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock;
                    }
                    else
                    {
                        var patchNoise = Fbm2D(wx * 0.055f, wy * 0.055f, seed + ((int)biome * 71), 2);
                        // Lagoas orgânicas de pântano e poças/fissuras de lava na caldeira vulcânica
                        if (z == 0 && biome == BiomeKind.Swamp && patchNoise > 0.68f && !ctx.IsWaterMask[ix, iy])
                            targetGround = TerrainTileKind.SwampWater;
                        else if (z == 0 && biome == BiomeKind.VolcanicLands && patchNoise > 0.69f && !ctx.IsWaterMask[ix, iy])
                            targetGround = TerrainTileKind.Lava;
                        else
                            targetGround = patchNoise > 0.64f ? spec.SecondaryGround : spec.PrimaryGround;
                        if (z > 0 && biome is BiomeKind.Mountains or BiomeKind.VolcanicLands)
                            targetGround = spec.PrimaryGround;
                    }

                    var light = targetGround == TerrainTileKind.Lava ? 4 : 0;
                    SetCellRespectingLock(
                        ctx,
                        coord,
                        cur with
                        {
                            Ground = targetGround,
                            Biome = biome,
                            VariantAndLight = RichTileCell.PackVariantAndLight(
                                AutotileBorderResolver.PickNonRepeatingGroundVariant(wx, wy, ctx.Seed),
                                light)
                        },
                        regionFilter);
                }
            }
        }

        // Conecta agora os patamares de montanha com rampas em encostas secas e caminháveis!
        ConnectAllMountainTerracesWithRamps(ctx, regionFilter);
    }

    private static float[,] ComputeHydrologyMoistureField(WorldGenPipelineContext ctx, int seed)
    {
        var w = ctx.Width;
        var h = ctx.HalfExtent;
        var dist = new int[w, w];
        var q = new Queue<(int Ix, int Iy)>();

        for (var y = 0; y < w; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (ctx.IsWaterMask[x, y] || ctx.IsRiverMask[x, y])
                {
                    dist[x, y] = 0;
                    q.Enqueue((x, y));
                }
                else
                {
                    dist[x, y] = 999;
                }
            }
        }

        while (q.Count > 0)
        {
            var (cx, cy) = q.Dequeue();
            var nd = dist[cx, cy] + 1;
            if (nd > 64)
                continue;

            foreach (var (dx, dy) in Cardinal4)
            {
                var nx = cx + dx;
                var ny = cy + dy;
                if ((uint)nx >= (uint)w || (uint)ny >= (uint)w)
                    continue;
                if (nd < dist[nx, ny])
                {
                    dist[nx, ny] = nd;
                    q.Enqueue((nx, ny));
                }
            }
        }

        var moist = new float[w, w];
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var (ix, iy) = ctx.ToIndex(wx, wy);
                var hydro = 1.0f - Math.Clamp(dist[ix, iy] / 56f, 0f, 1f);
                var baseM = Fbm2D(wx * 0.014f, wy * 0.014f, seed + 211, 3);
                moist[ix, iy] = Math.Clamp((hydro * 0.58f) + (baseM * 0.48f), 0f, 1f);
            }
        }
        return moist;
    }

    private static BiomeKind ClassifyPlausibleBiome(
        bool sliceMode,
        float nx,
        float ny,
        float distRatio,
        sbyte topZ,
        float temp,
        float moist,
        bool isWater)
    {
        // Área inicial central sempre acolhedora (Campos + bosques leves)
        if (distRatio < 0.24f)
            return moist > 0.68f && distRatio > 0.14f ? BiomeKind.Forest : BiomeKind.Fields;

        if (sliceMode)
        {
            if (topZ >= 1) return BiomeKind.Mountains;
            if (moist > 0.70f && ny > 0.15f) return BiomeKind.Swamp;
            return moist > 0.52f ? BiomeKind.Forest : BiomeKind.Fields;
        }

        // Litoral oeste e arquipélago
        if (nx < -0.60f && temp >= 0.34f)
            return BiomeKind.CoastAndIslands;

        // Frio e alto ao Norte -> Neve (sempre cercada por Montanhas!)
        if (ny < -0.46f && (temp < 0.27f || topZ >= 3))
            return BiomeKind.Snow;

        // Terras Vulcânicas no Sudeste com fronteira orgânica arredondada (nunca caixa L reta!)
        var volcDist = MathF.Sqrt(((nx - 0.72f) * (nx - 0.72f)) + ((ny - 0.70f) * (ny - 0.70f)));
        if (volcDist < 0.36f && distRatio > 0.54f)
            return BiomeKind.VolcanicLands;

        // Terras Mortas no Leste/Nordeste árido afastado
        if (nx > 0.52f && ny is > -0.22f and <= 0.44f && moist < 0.34f && distRatio > 0.54f)
            return BiomeKind.DeadLands;

        // Montanhas (cordilheiras e cinturão divisor natural)
        if (topZ >= 1 || (ny < -0.34f && temp < 0.40f) || (nx > 0.38f && ny > 0.32f))
            return BiomeKind.Mountains;

        // Deserto: quente, seco, longe da água / atrás das montanhas a Leste-Centro-Sul
        if (temp > 0.64f && moist < 0.30f && nx > 0.18f && ny > -0.10f)
            return BiomeKind.Desert;

        // Pântano: terras baixas (Z=0) muito úmidas
        if (topZ == 0 && moist > 0.74f && temp is >= 0.40f and < 0.72f && !isWater)
            return BiomeKind.Swamp;

        // Selva: quente e muito úmida ao Sul/Sudoeste
        if (temp >= 0.66f && moist >= 0.62f && ny > 0.22f)
            return BiomeKind.Jungle;

        // Floresta temperada vs Campos abertos
        if (moist >= 0.50f)
            return BiomeKind.Forest;

        return BiomeKind.Fields;
    }

    private static void EnforceForbiddenBiomeSeparation(WorldGenPipelineContext ctx, Dictionary<BiomeKind, BiomeSpecDefinition> specs)
    {
        var w = ctx.Width;
        var buf = new BiomeKind[w, w];

        for (var pass = 0; pass < 24; pass++)
        {
            Array.Copy(ctx.SurfaceBiome, buf, ctx.SurfaceBiome.Length);
            var fixes = 0;
            for (var y = 0; y < w; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var cur = ctx.SurfaceBiome[x, y];
                    var curSpec = specs[cur];
                    foreach (var (dx, dy) in Cardinal4)
                    {
                        var nx = x + dx;
                        var ny = y + dy;
                        if ((uint)nx >= (uint)w || (uint)ny >= (uint)w)
                            continue;
                        var nb = ctx.SurfaceBiome[nx, ny];
                        if (nb == cur)
                            continue;
                        if (curSpec.ForbiddenAdjacentBiomes.Contains(nb) || specs[nb].ForbiddenAdjacentBiomes.Contains(cur))
                        {
                            // Preserva elevação de montanha quando possível e substitui o lado mais plano por mediador compatível
                            if (ctx.SurfaceTopZ[x, y] >= 1 && ctx.SurfaceTopZ[nx, ny] == 0)
                                continue;
                            var med = PickMutuallyCompatibleMediator(cur, nb, specs);
                            buf[x, y] = med;
                            fixes++;
                            break;
                        }
                    }
                }
            }
            Array.Copy(buf, ctx.SurfaceBiome, buf.Length);
            if (fixes == 0)
                break;
        }
    }

    private static BiomeKind PickMutuallyCompatibleMediator(
        BiomeKind a,
        BiomeKind b,
        Dictionary<BiomeKind, BiomeSpecDefinition> specs)
    {
        BiomeKind[] candidates = [BiomeKind.Mountains, BiomeKind.Fields, BiomeKind.Forest, BiomeKind.CoastAndIslands];
        foreach (var cand in candidates)
        {
            var cs = specs[cand];
            if (!cs.ForbiddenAdjacentBiomes.Contains(a) &&
                !cs.ForbiddenAdjacentBiomes.Contains(b) &&
                !specs[a].ForbiddenAdjacentBiomes.Contains(cand) &&
                !specs[b].ForbiddenAdjacentBiomes.Contains(cand))
            {
                return cand;
            }
        }
        return BiomeKind.Mountains;
    }

    // =========================================================================
    // CAMADA 4 — CIDADES ÚNICAS POR BIOMA, MARCOS VISUAIS, PORTOS E ESGOTOS
    // =========================================================================
    private static void RunLayer04_CitiesLandmarksHarbors(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        if (regionFilter is null)
        {
            ctx.Document.Cities.Clear();
            ctx.Document.Landmarks.Clear();
            ctx.Document.BoatRoutes.Clear();
        }

        // 1. Capital Inicial ("Bastião da Alvorada" em (0,0,0), Campos):
        // Integra fisicamente Templo PZ, Praça de Comércio com as 5 Bancadas e Vitrine, Pátio de Treino com Bonecos Imortais,
        // Depósito, Bairros Residenciais com 2º andar sustentado (Z=+1) e Esgotos Visitáveis (Z=-1)!
        StampStarterCapitalCity(ctx, regionFilter);

        if (!ctx.IsPlayableSliceMode)
        {
            var h = ctx.HalfExtent;
            (string Id, string Name, int TargetX, int TargetY, BiomeKind PreferredBiome, int Tier, bool HasHarbor)[] regionalCities =
            [
                ("city_harbor_tides", "Porto das Mares", -h + 62, 18, BiomeKind.CoastAndIslands, 2, true),
                ("city_broken_peak", "Forte do Pico Partido", -18, -118, BiomeKind.Mountains, 3, false),
                ("city_sandstone_oasis", "Oasis de Arenito", 142, 22, BiomeKind.Desert, 4, false),
                ("city_frost_bastion", "Bastião da Geada", 72, -168, BiomeKind.Snow, 5, false)
            ];

            foreach (var rc in regionalCities)
            {
                var center = FindFlatDrySiteNear(ctx, rc.TargetX, rc.TargetY, radius: 18, minDistanceToExistingCities: 110);
                StampRegionalBiomeCity(ctx, rc.Id, rc.Name, center, rc.PreferredBiome, rc.Tier, rc.HasHarbor, regionFilter);
            }

            // Conecta cidades portuárias/fluviais por rotas de barco bidirecionais!
            var harborCities = ctx.Document.Cities.Where(c => c.HarborDockTile.HasValue).ToList();
            for (var i = 0; i < harborCities.Count; i++)
            {
                for (var j = 0; j < harborCities.Count; j++)
                {
                    if (i == j) continue;
                    var fromC = harborCities[i];
                    var toC = harborCities[j];
                    var arrival = new TileCoord(toC.HarborDockTile!.Value.X, toC.HarborDockTile.Value.Y - 1, 0);
                    ctx.Document.BoatRoutes.Add(new BakedHarborBoatRoute(
                        $"boat_{fromC.CityId}_to_{toC.CityId}",
                        fromC.CityId,
                        fromC.HarborDockTile!.Value,
                        toC.CityId,
                        arrival,
                        FareGold: 35 * Math.Abs(i - j)));
                }
            }
        }

        // 2. Um Marco Visual Único por Região/Bioma presente no mapa para orientação espacial do jogador!
        StampRegionalLandmarks(ctx, regionFilter);
    }

    internal static void ClearUpperTerrainAbove(WorldGenPipelineContext ctx, int wx, int wy, sbyte startZ = 1, WorldRect2D? regionFilter = null)
    {
        if (regionFilter is not null && !regionFilter.Contains(wx, wy))
            return;
        for (var z = startZ; z <= WorldGrid3D.MaxZ; z++)
            ctx.Grid.ClearRichCell(new TileCoord(wx, wy, z), respectHandLock: true);
    }

    private static void StampStarterCapitalCity(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var bounds = new WorldRect2D(-30, -24, 30, 24);
        var h = ctx.HalfExtent;

        // Nivela e seca o perímetro urbano da capital (removendo patamares Z>=1 que existiam acima!)
        for (var y = bounds.MinY - 2; y <= bounds.MaxY + 2; y++)
        {
            for (var x = bounds.MinX - 2; x <= bounds.MaxX + 2; x++)
            {
                if (!ctx.InBounds2D(x, y)) continue;
                var (ix, iy) = ctx.ToIndex(x, y);
                ctx.IsWaterMask[ix, iy] = false;
                ctx.IsRiverMask[ix, iy] = false;
                ctx.SurfaceTopZ[ix, iy] = 0;
                ctx.SurfaceBiome[ix, iy] = BiomeKind.Fields;
                ClearUpperTerrainAbove(ctx, x, y, 1, regionFilter);

                var flags = TileSemanticFlags.StarterSafeRegion;
                var ground = (x >= bounds.MinX && x <= bounds.MaxX && y >= bounds.MinY && y <= bounds.MaxY)
                    ? TerrainTileKind.CobbleRoad
                    : TerrainTileKind.Grass;
                SetCellRespectingLock(ctx, new TileCoord(x, y, 0), new RichTileCell(ground, BiomeKind.Fields, TilePropKind.None, 0, flags), regionFilter);
            }
        }

        // Muralha externa com cantos arredondados e 4 portões largos de 3 SQMs (Norte, Sul, Leste, Oeste)
        for (var y = bounds.MinY; y <= bounds.MaxY; y++)
        {
            for (var x = bounds.MinX; x <= bounds.MaxX; x++)
            {
                var onPerim = x == bounds.MinX || x == bounds.MaxX || y == bounds.MinY || y == bounds.MaxY;
                if (!onPerim) continue;

                var isGate = (Math.Abs(x) <= 1 && (y == bounds.MinY || y == bounds.MaxY)) ||
                             (Math.Abs(y) <= 1 && (x == bounds.MinX || x == bounds.MaxX));
                if (isGate)
                {
                    var light = (Math.Abs(x) == 1 || Math.Abs(y) == 1) ? 5 : 0;
                    SetCellRespectingLock(ctx, new TileCoord(x, y, 0), new RichTileCell(
                        TerrainTileKind.CobbleRoad, BiomeKind.Fields, TilePropKind.None,
                        RichTileCell.PackVariantAndLight(0, light), TileSemanticFlags.StarterSafeRegion | TileSemanticFlags.RoadCorridor), regionFilter);
                }
                else
                {
                    SetCellRespectingLock(ctx, new TileCoord(x, y, 0), new RichTileCell(
                        TerrainTileKind.StoneWall, BiomeKind.Fields, TilePropKind.None, 0,
                        TileSemanticFlags.StarterSafeRegion | TileSemanticFlags.InsideStructure), regionFilter);
                }
            }
        }

        // 1) Templo Central Seguro (Protection Zone) em (-6..+6, -5..+5, 0) com 4 portas reais + Altar + Estátuas + Colunas!
        StampWalledBuilding(ctx, -6, -5, 6, 5, 0, TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.None,
            doors: [new(0, -5, 0), new(0, 5, 0), new(-6, 0, 0), new(6, 0, 0)], hasUpperRoof: false, regionFilter);
        SetCellRespectingLock(ctx, WorldZonesAndTradeLayout.TempleToTrainingPortal, new RichTileCell(
            TerrainTileKind.TeleportPortal, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 5),
            TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);
        SetCellRespectingLock(ctx, WorldZonesAndTradeLayout.TempleToTradePortal, new RichTileCell(
            TerrainTileKind.TeleportPortal, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 5),
            TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);

        // Mobília sagrada do Templo (duas estátuas douradas flanqueando o eixo central livre, sem tocar os portais)
        foreach (var (sx, sy) in new[] { (-4, 0), (4, 0) })
        {
            SetCellRespectingLock(ctx, new TileCoord(sx, sy, 0), new RichTileCell(
                TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.LandmarkMonument, RichTileCell.PackVariantAndLight(0, 5),
                TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);
        }
        foreach (var (px, py) in new[] { (-2, -3), (2, -3), (-2, 3), (2, 3) })
        {
            SetCellRespectingLock(ctx, new TileCoord(px, py, 0), new RichTileCell(
                TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.RuinedPillar, 0,
                TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);
        }
        foreach (var (bx, by) in new[] { (-4, -3), (4, -3), (-4, 3), (4, 3) })
        {
            SetCellRespectingLock(ctx, new TileCoord(bx, by, 0), new RichTileCell(
                TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.FlameLamppost, RichTileCell.PackVariantAndLight(0, 6),
                TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);
        }
        SetCellRespectingLock(ctx, new TileCoord(-4, 2, 0), new RichTileCell(
            TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.IndoorTable, 0,
            TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);
        SetCellRespectingLock(ctx, new TileCoord(4, 2, 0), new RichTileCell(
            TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.IndoorTable, 0,
            TileSemanticFlags.InsideStructure | TileSemanticFlags.StarterSafeRegion), regionFilter);

        // Mantém também as salas dedicadas dos destinos dos portais clássicos caso o jogador use o portal rápido,
        // conectando-as de volta E integrando praça comercial + pátio de treino físicos a pé dentro da cidade!
        if (h >= 75)
        {
            StampWalledBuilding(ctx, 54, -6, 66, 6, 0, TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.None,
                doors: [new(54, 0, 0)], hasUpperRoof: false, regionFilter);
            SetCellRespectingLock(ctx, WorldZonesAndTradeLayout.TrainingReturnPortal, new RichTileCell(
                TerrainTileKind.TeleportPortal, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 5),
                TileSemanticFlags.InsideStructure), regionFilter);

            StampWalledBuilding(ctx, -72, -7, -46, 7, 0, TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.None,
                doors: [new(-46, 0, 0)], hasUpperRoof: false, regionFilter);
            SetCellRespectingLock(ctx, WorldZonesAndTradeLayout.TradeReturnPortal, new RichTileCell(
                TerrainTileKind.TeleportPortal, BiomeKind.Fields, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 5),
                TileSemanticFlags.InsideStructure), regionFilter);
            foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
            {
                foreach (var ct in stall.CounterTiles)
                {
                    SetCellRespectingLock(ctx, ct, new RichTileCell(
                        TerrainTileKind.ShopCounter, BiomeKind.Fields, TilePropKind.None, 0,
                        TileSemanticFlags.InsideStructure), regionFilter);
                }
            }
        }

        // 2) Salão do Depósito a Noroeste do Templo (-26..-14, -19..-10, 0) com lockers, mesas e barris
        StampWalledBuilding(ctx, -26, -19, -14, -10, 0, TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.None,
            doors: [new(-20, -10, 0)], hasUpperRoof: true, regionFilter);
        var depotTile = new TileCoord(-22, -16, 0);
        foreach (var dx in new[] { -24, -22, -18, -16 })
        {
            SetCellRespectingLock(ctx, new TileCoord(dx, -17, 0), new RichTileCell(
                TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.DepotLocker, 0, TileSemanticFlags.InsideStructure), regionFilter);
        }
        SetCellRespectingLock(ctx, new TileCoord(-24, -12, 0), new RichTileCell(
            TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.Crate, 0, TileSemanticFlags.InsideStructure), regionFilter);
        SetCellRespectingLock(ctx, new TileCoord(-16, -12, 0), new RichTileCell(
            TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.Barrel, 0, TileSemanticFlags.InsideStructure), regionFilter);

        // 3) Galeria Comercial Integrada a Pé (-26..-10, 8..19, 0) com bancadas reais, caixotes, barris, mesas e braseiros!
        StampWalledBuilding(ctx, -26, 8, -10, 19, 0, TerrainTileKind.TownStone, BiomeKind.Fields, TilePropKind.None,
            doors: [new(-18, 8, 0)], hasUpperRoof: true, regionFilter);
        foreach (var bx in new[] { -24, -23, -22, -15, -14, -13 })
        {
            SetCellRespectingLock(ctx, new TileCoord(bx, 12, 0), new RichTileCell(
                TerrainTileKind.ShopCounter, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.InsideStructure), regionFilter);
            SetCellRespectingLock(ctx, new TileCoord(bx, 16, 0), new RichTileCell(
                TerrainTileKind.ShopCounter, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.InsideStructure), regionFilter);
        }
        foreach (var (cx, cy, prop) in new[]
        {
            (-24, 10, TilePropKind.Crate), (-23, 10, TilePropKind.Barrel),
            (-14, 10, TilePropKind.Crate), (-13, 10, TilePropKind.Barrel),
            (-24, 17, TilePropKind.Barrel), (-13, 17, TilePropKind.Crate),
            (-18, 14, TilePropKind.IndoorTable), (-20, 14, TilePropKind.FlameLamppost), (-16, 14, TilePropKind.FlameLamppost)
        })
        {
            SetCellRespectingLock(ctx, new TileCoord(cx, cy, 0), new RichTileCell(
                TerrainTileKind.TownStone, BiomeKind.Fields, prop,
                prop == TilePropKind.FlameLamppost ? RichTileCell.PackVariantAndLight(0, 6) : (byte)0,
                TileSemanticFlags.InsideStructure), regionFilter);
        }

        // 4) Quartel & Pátio de Treino Físico a Nordeste (12..26, -19..-9, 0) com escada encostada na parede norte e equipamentos!
        StampWalledBuilding(ctx, 12, -19, 26, -9, 0, TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.None,
            doors: [new(19, -9, 0)], hasUpperRoof: true, regionFilter);
        // Segundo andar Z=+1 e mirante Z=+2 da Torre do Quartel (100% sustentados por InsideStructure em Z=0 e Z=+1!)
        StampWalledBuilding(ctx, 14, -18, 24, -11, 1, TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.None,
            doors: [], hasUpperRoof: false, regionFilter);
        StampWalledBuilding(ctx, 15, -17, 23, -12, 2, TerrainTileKind.WoodFloor, BiomeKind.Fields, TilePropKind.None,
            doors: [], hasUpperRoof: false, regionFilter);
        PlacePairedStairs(ctx, 15, -17, lowerZ: 0, TerrainTileKind.WoodFloor, BiomeKind.Fields, regionFilter);
        PlacePairedStairs(ctx, 21, -16, lowerZ: 1, TerrainTileKind.WoodFloor, BiomeKind.Fields, regionFilter);
        foreach (var (tx, ty, prop) in new[]
        {
            (18, -15, TilePropKind.LandmarkMonument), (22, -15, TilePropKind.LandmarkMonument),
            (14, -12, TilePropKind.Crate), (15, -12, TilePropKind.Barrel),
            (22, -12, TilePropKind.IndoorTable), (23, -12, TilePropKind.IndoorChair),
            (18, -11, TilePropKind.FlameLamppost), (21, -11, TilePropKind.FlameLamppost)
        })
        {
            SetCellRespectingLock(ctx, new TileCoord(tx, ty, 0), new RichTileCell(
                TerrainTileKind.WoodFloor, BiomeKind.Fields, prop,
                prop == TilePropKind.FlameLamppost ? RichTileCell.PackVariantAndLight(0, 6) : (byte)0,
                TileSemanticFlags.InsideStructure), regionFilter);
        }

        // 5) Casa de Esgoto Urbano (12..24, 9..18, 0) descendo para Esgotos reais em Z=-1 com canal de água turva, ponte de pedra, tochas visíveis e barris!
        StampWalledBuilding(ctx, 12, 9, 24, 18, 0, TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.None,
            doors: [new(18, 9, 0)], hasUpperRoof: true, regionFilter);
        StampWalledBuilding(ctx, 10, 7, 26, 20, -1, TerrainTileKind.DungeonFloor, BiomeKind.Fields, TilePropKind.None,
            doors: [], hasUpperRoof: false, regionFilter);
        // Canal central de água escura de esgoto com bordas de pedra automáticas e ponte de pedra de 3 SQMs no meio!
        for (var sx = 12; sx <= 24; sx++)
        {
            var isBridge = sx is 17 or 18 or 19;
            for (var sy = 13; sy <= 14; sy++)
            {
                SetCellRespectingLock(ctx, new TileCoord(sx, sy, -1), new RichTileCell(
                    isBridge ? TerrainTileKind.BridgeStone : TerrainTileKind.Water, BiomeKind.Fields, TilePropKind.None, 0,
                    TileSemanticFlags.InsideStructure), regionFilter);
            }
        }
        PlacePairedStairs(ctx, 22, 10, lowerZ: -1, TerrainTileKind.DungeonFloor, BiomeKind.Fields, regionFilter);
        // Tochas de parede visíveis, barris, caixotes e ossos nos esgotos Z=-1!
        foreach (var (sx, sy, prop) in new[]
        {
            (13, 8, TilePropKind.WallTorch), (18, 8, TilePropKind.WallTorch), (21, 8, TilePropKind.WallTorch),
            (13, 18, TilePropKind.WallTorch), (21, 18, TilePropKind.WallTorch),
            (12, 10, TilePropKind.Barrel), (13, 10, TilePropKind.Crate),
            (15, 16, TilePropKind.BonePile), (23, 17, TilePropKind.Barrel), (16, 11, TilePropKind.SewerGrateDown)
        })
        {
            var light = prop == TilePropKind.WallTorch ? 6 : 0;
            SetCellRespectingLock(ctx, new TileCoord(sx, sy, -1), new RichTileCell(
                TerrainTileKind.DungeonFloor, BiomeKind.Fields, prop, RichTileCell.PackVariantAndLight(0, light),
                TileSemanticFlags.InsideStructure), regionFilter);
        }

        // Postes com chama nas avenidas principais da cidade
        (int Lx, int Ly)[] lamps = [(-8, -2), (8, -2), (-8, 2), (8, 2), (-2, -8), (2, -8), (-2, 8), (2, 8)];
        foreach (var (lx, ly) in lamps)
        {
            SetCellRespectingLock(ctx, new TileCoord(lx, ly, 0), new RichTileCell(
                TerrainTileKind.CobbleRoad, BiomeKind.Fields, TilePropKind.FlameLamppost,
                RichTileCell.PackVariantAndLight(0, 6), TileSemanticFlags.StarterSafeRegion), regionFilter);
        }

        // Enseada portuária real a Sudeste da muralha da capital (afastada 18 SQMs da estrada Sul!)
        // Água real (7×4) + píer de madeira entrando na enseada + barco ancorado sobre água real!
        TileCoord? capitalDock = null;
        if (!ctx.IsPlayableSliceMode)
        {
            var coveMinX = 15;
            var coveMaxX = 21;
            var coveMinY = bounds.MaxY + 3; // 27
            var coveMaxY = bounds.MaxY + 6; // 30
            for (var wy = coveMinY; wy <= coveMaxY; wy++)
            {
                for (var wx = coveMinX; wx <= coveMaxX; wx++)
                {
                    if (!ctx.InBounds2D(wx, wy)) continue;
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    ctx.IsWaterMask[ix, iy] = true;
                    ctx.SurfaceTopZ[ix, iy] = 0;
                    ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                    SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), new RichTileCell(
                        TerrainTileKind.Water, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.StarterSafeRegion), regionFilter);
                }
            }

            // Píer limpo de 3 SQMs de largura (17..19) saindo da margem seca (26) para dentro da enseada (27), com barco ao lado em água real (20, 27)
            capitalDock = new TileCoord(18, bounds.MaxY + 3, 0);
            for (var py = bounds.MaxY + 2; py <= bounds.MaxY + 3; py++)
            {
                for (var px = 17; px <= 19; px++)
                {
                    SetCellRespectingLock(ctx, new TileCoord(px, py, 0), new RichTileCell(
                        TerrainTileKind.BridgeWood, BiomeKind.Fields, TilePropKind.None, 0,
                        TileSemanticFlags.BridgeSpan | TileSemanticFlags.StarterSafeRegion), regionFilter);
                }
            }
            SetCellRespectingLock(ctx, new TileCoord(20, bounds.MaxY + 3, 0), new RichTileCell(
                TerrainTileKind.Water, BiomeKind.Fields, TilePropKind.BoatHull, 0,
                TileSemanticFlags.BridgeSpan | TileSemanticFlags.StarterSafeRegion), regionFilter);
        }

        var npcs = new List<(string NpcId, string RoleTag, TileCoord Position)>
        {
            ("npc_temple_warden", "TempleHealer", new TileCoord(0, -2, 0)),
            ("npc_depot_steward", "DepotKeeper", new TileCoord(-20, -15, 0)),
            ("npc_supply_quartermaster", "Merchant", new TileCoord(-18, 14, 0)),
            ("npc_frontier_scout", "FrontierGuide", new TileCoord(2, 10, 0))
        };

        ctx.Document.Cities.Add(new BakedCitySpec(
            "city_dawn_bastion",
            "Bastiao da Alvorada",
            BiomeKind.Fields,
            RegionEmotionKind.Fear,
            new TileCoord(0, 0, 0),
            depotTile,
            bounds,
            HasSewerSubfloor: true,
            HarborDockTile: capitalDock,
            Npcs: npcs,
            LogicalDifficultyTier: 1));
    }

    private static void StampRegionalBiomeCity(
        WorldGenPipelineContext ctx,
        string cityId,
        string name,
        TileCoord center,
        BiomeKind biome,
        int logicalTier,
        bool hasHarbor,
        WorldRect2D? regionFilter)
    {
        var bounds = new WorldRect2D(center.X - 18, center.Y - 15, center.X + 18, center.Y + 15);
        var wallProp = biome switch
        {
            BiomeKind.Desert => TilePropKind.SandstoneWall,
            BiomeKind.Snow => TilePropKind.SnowStoneWall,
            BiomeKind.CoastAndIslands => TilePropKind.WoodWall,
            _ => TilePropKind.None
        };
        var plazaGround = biome switch
        {
            BiomeKind.Desert => TerrainTileKind.Sand,
            BiomeKind.Snow => TerrainTileKind.CobbleRoad,
            BiomeKind.CoastAndIslands => TerrainTileKind.WoodFloor,
            _ => TerrainTileKind.CobbleRoad
        };

        var outerGround = ctx.Content.WorldGenV2.Biomes.First(b => b.Biome == biome).PrimaryGround;
        for (var y = bounds.MinY - 1; y <= bounds.MaxY + 1; y++)
        {
            for (var x = bounds.MinX - 1; x <= bounds.MaxX + 1; x++)
            {
                if (!ctx.InBounds2D(x, y)) continue;
                var (ix, iy) = ctx.ToIndex(x, y);
                var insideWallRect = x >= bounds.MinX && x <= bounds.MaxX && y >= bounds.MinY && y <= bounds.MaxY;
                ctx.IsWaterMask[ix, iy] = false;
                ctx.SurfaceTopZ[ix, iy] = 0;
                ClearUpperTerrainAbove(ctx, x, y, 1, regionFilter);
                var g = insideWallRect ? plazaGround : outerGround;
                SetCellRespectingLock(ctx, new TileCoord(x, y, 0), new RichTileCell(g, ctx.SurfaceBiome[ix, iy]), regionFilter);
            }
        }

        // Muralha temática da cidade com 4 portões de 3 SQMs
        for (var y = bounds.MinY; y <= bounds.MaxY; y++)
        {
            for (var x = bounds.MinX; x <= bounds.MaxX; x++)
            {
                var perim = x == bounds.MinX || x == bounds.MaxX || y == bounds.MinY || y == bounds.MaxY;
                if (!perim) continue;
                var gate = (Math.Abs(x - center.X) <= 1 && (y == bounds.MinY || y == bounds.MaxY)) ||
                           (Math.Abs(y - center.Y) <= 1 && (x == bounds.MinX || x == bounds.MaxX));
                if (gate)
                    continue;
                if (!ctx.InBounds2D(x, y)) continue;
                var (ix, iy) = ctx.ToIndex(x, y);
                SetCellRespectingLock(ctx, new TileCoord(x, y, 0), new RichTileCell(
                    wallProp == TilePropKind.None ? TerrainTileKind.StoneWall : plazaGround,
                    ctx.SurfaceBiome[ix, iy], wallProp, 0, TileSemanticFlags.InsideStructure), regionFilter);
            }
        }

        // Templo PZ central, Depósito e 2 casas temáticas com móveis internos
        StampWalledBuilding(ctx, center.X - 4, center.Y - 4, center.X + 4, center.Y + 4, 0,
            TerrainTileKind.TownStone, biome, wallProp,
            doors: [new(center.X, center.Y + 4, 0), new(center.X, center.Y - 4, 0)], hasUpperRoof: true, regionFilter);

        StampWalledBuilding(ctx, center.X - 15, center.Y - 12, center.X - 7, center.Y - 5, 0,
            TerrainTileKind.TownStone, biome, wallProp,
            doors: [new(center.X - 11, center.Y - 5, 0)], hasUpperRoof: true, regionFilter);
        var depotTile = new TileCoord(center.X - 11, center.Y - 9, 0);
        BiomeKind CellBiomeAt(int wx, int wy) => ctx.InBounds2D(wx, wy) ? ctx.SurfaceBiome[ctx.ToIndex(wx, wy).Ix, ctx.ToIndex(wx, wy).Iy] : biome;
        SetCellRespectingLock(ctx, new TileCoord(center.X - 13, center.Y - 10, 0), new RichTileCell(
            TerrainTileKind.TownStone, CellBiomeAt(center.X - 13, center.Y - 10), TilePropKind.DepotLocker, 0, TileSemanticFlags.InsideStructure), regionFilter);

        StampWalledBuilding(ctx, center.X + 7, center.Y - 12, center.X + 15, center.Y - 5, 0,
            TerrainTileKind.WoodFloor, biome, wallProp,
            doors: [new(center.X + 11, center.Y - 5, 0)], hasUpperRoof: true, regionFilter);
        SetCellRespectingLock(ctx, new TileCoord(center.X + 13, center.Y - 10, 0), new RichTileCell(
            TerrainTileKind.WoodFloor, CellBiomeAt(center.X + 13, center.Y - 10), TilePropKind.IndoorTable, 0, TileSemanticFlags.InsideStructure), regionFilter);
        SetCellRespectingLock(ctx, new TileCoord(center.X + 9, center.Y - 10, 0), new RichTileCell(
            TerrainTileKind.WoodFloor, CellBiomeAt(center.X + 9, center.Y - 10), TilePropKind.IndoorBed, 0, TileSemanticFlags.InsideStructure), regionFilter);

        TileCoord? dock = null;
        if (hasHarbor)
        {
            // Enseada portuária real a Sudoeste da muralha (longe do portão Oeste!), com água contínua + píer + barco
            var coveMinX = bounds.MinX - 5;
            var coveMaxX = bounds.MinX - 2;
            var coveMinY = center.Y + 5;
            var coveMaxY = center.Y + 8;
            for (var wy = coveMinY; wy <= coveMaxY; wy++)
            {
                for (var wx = coveMinX; wx <= coveMaxX; wx++)
                {
                    if (!ctx.InBounds2D(wx, wy)) continue;
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    ctx.IsWaterMask[ix, iy] = true;
                    ctx.SurfaceTopZ[ix, iy] = 0;
                    ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                    SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), new RichTileCell(
                        TerrainTileKind.Water, CellBiomeAt(wx, wy), TilePropKind.None, 0, TileSemanticFlags.None), regionFilter);
                }
            }

            // Acesso seco ao píer vindo da borda sul/oeste + píer reto de 3 SQMs de largura (bounds.MinX - 4 .. bounds.MinX - 2)!
            dock = new TileCoord(bounds.MinX - 3, center.Y + 5, 0);
            for (var wx = bounds.MinX - 4; wx <= bounds.MinX - 1; wx++)
            {
                if (!ctx.InBounds2D(wx, center.Y + 4)) continue;
                var (aix, aiy) = ctx.ToIndex(wx, center.Y + 4);
                ctx.IsWaterMask[aix, aiy] = false;
                ctx.SurfaceTopZ[aix, aiy] = 0;
                ClearUpperTerrainAbove(ctx, wx, center.Y + 4, 1, regionFilter);
                var isPierTile = wx >= bounds.MinX - 4 && wx <= bounds.MinX - 2;
                SetCellRespectingLock(ctx, new TileCoord(wx, center.Y + 4, 0), new RichTileCell(
                    isPierTile ? TerrainTileKind.BridgeWood : outerGround,
                    CellBiomeAt(wx, center.Y + 4),
                    TilePropKind.None,
                    0,
                    isPierTile ? TileSemanticFlags.BridgeSpan : TileSemanticFlags.None), regionFilter);
            }
            for (var px = bounds.MinX - 4; px <= bounds.MinX - 2; px++)
            {
                if (!ctx.InBounds2D(px, center.Y + 5)) continue;
                SetCellRespectingLock(ctx, new TileCoord(px, center.Y + 5, 0), new RichTileCell(
                    TerrainTileKind.BridgeWood, CellBiomeAt(px, center.Y + 5),
                    TilePropKind.None, 0, TileSemanticFlags.BridgeSpan), regionFilter);
            }
            SetCellRespectingLock(ctx, new TileCoord(bounds.MinX - 5, center.Y + 5, 0), new RichTileCell(
                TerrainTileKind.Water, CellBiomeAt(bounds.MinX - 5, center.Y + 5),
                TilePropKind.BoatHull, 0, TileSemanticFlags.BridgeSpan), regionFilter);
        }

        var npcs = new List<(string, string, TileCoord)>
        {
            ($"npc_{cityId}_healer", "TempleHealer", new TileCoord(center.X, center.Y - 1, 0)),
            ($"npc_{cityId}_depot", "DepotKeeper", depotTile),
            ($"npc_{cityId}_merchant", "Merchant", new TileCoord(center.X + 11, center.Y - 8, 0)),
            ($"npc_{cityId}_guide", "FrontierGuide", new TileCoord(center.X + 3, center.Y + 7, 0))
        };

        var emo = ctx.Content.WorldGenV2.Biomes.First(b => b.Biome == biome).DefaultOverlayEmotion;
        ctx.Document.Cities.Add(new BakedCitySpec(
            cityId, name, biome, emo, center, depotTile, bounds, HasSewerSubfloor: false, dock, npcs, logicalTier));
    }

    private static void StampRegionalLandmarks(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        var seenBiomes = new HashSet<BiomeKind>();

        foreach (var bSpec in ctx.Content.WorldGenV2.Biomes)
        {
            // Procura um ponto representativo desse bioma fora das cidades para erguer seu Marco Visual Único
            TileCoord? best = null;
            for (var wy = -h + 24; wy <= h - 24 && best is null; wy += 12)
            {
                for (var wx = -h + 24; wx <= h - 24; wx += 12)
                {
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceBiome[ix, iy] != bSpec.Biome || ctx.IsWaterMask[ix, iy])
                        continue;
                    if (ctx.Document.Cities.Any(c => Math.Abs(wx - c.TempleSpawn.X) < 42 && Math.Abs(wy - c.TempleSpawn.Y) < 42))
                        continue;

                    var z = ctx.SurfaceTopZ[ix, iy];
                    if (WorldCoherenceValidator.IsRamp(ctx.Grid.GetTerrain(new TileCoord(wx, wy, z))))
                        continue;
                    best = new TileCoord(wx, wy, z);
                    break;
                }
            }

            if (best is not { } lmPos || !seenBiomes.Add(bSpec.Biome))
                continue;

            // Pequena clareira cerimonial orgânica em diamante em torno do Marco Visual Único (sem retângulo artificial!)
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > 3)
                        continue;
                    var c = new TileCoord(lmPos.X + dx, lmPos.Y + dy, lmPos.Z);
                    if (!ctx.InBounds2D(c.X, c.Y)) continue;
                    var (cix, ciy) = ctx.ToIndex(c.X, c.Y);
                    if (ctx.SurfaceTopZ[cix, ciy] != lmPos.Z) continue;
                    var cur = ctx.Grid.GetRichCell(c);
                    if (WorldCoherenceValidator.IsRamp(cur.Ground) ||
                        (cur.SemanticFlags & (TileSemanticFlags.RoadCorridor | TileSemanticFlags.BridgeSpan)) != 0)
                        continue;

                    var prop = (dx == 0 && dy == 0) ? bSpec.LandmarkCenterProp
                        : (Math.Abs(dx) == 1 && Math.Abs(dy) == 2) ? TilePropKind.FlameLamppost
                        : (dx == 0 && dy == 2) ? TilePropKind.Signpost
                        : TilePropKind.None;
                    var light = prop == TilePropKind.FlameLamppost ? 6 : (dx == 0 && dy == 0 ? 4 : 0);
                    SetCellRespectingLock(ctx, c, cur with
                    {
                        Ground = bSpec.SecondaryGround,
                        Prop = prop,
                        VariantAndLight = RichTileCell.PackVariantAndLight(0, light)
                    }, regionFilter);
                }
            }

            ctx.Document.Landmarks.Add(new BakedRegionalLandmark(
                $"landmark_{bSpec.Biome.ToString().ToLowerInvariant()}",
                bSpec.LandmarkTitle,
                bSpec.Biome,
                lmPos,
                $"Marco regional unico de {bSpec.Biome}: {bSpec.LandmarkTitle}"));
        }
    }

    // =========================================================================
    // CAMADA 5 — ESTRADAS A* ORGÂNICAS, PONTES MARGEM-A-MARGEM E ATALHOS
    // =========================================================================
    private static void RunLayer05_RoadsAndBridges(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        if (regionFilter is null)
            ctx.Document.UnlockableShortcuts.Clear();

        if (ctx.Document.Cities.Count == 0)
            return;

        var capital = ctx.Document.Cities[0];
        var capitalSouthExit = new TileCoord(capital.TempleSpawn.X, capital.Bounds.MaxY + 1, 0);
        var capitalNorthExit = new TileCoord(capital.TempleSpawn.X, capital.Bounds.MinY - 1, 0);
        var capitalEastExit = new TileCoord(capital.Bounds.MaxX + 1, capital.TempleSpawn.Y, 0);
        var capitalWestExit = new TileCoord(capital.Bounds.MinX - 1, capital.TempleSpawn.Y, 0);

        TileCoord PickBestCapitalExit(TileCoord target)
        {
            var dx = target.X - capital.TempleSpawn.X;
            var dy = target.Y - capital.TempleSpawn.Y;
            if (Math.Abs(dx) > Math.Abs(dy))
                return dx >= 0 ? capitalEastExit : capitalWestExit;
            return dy >= 0 ? capitalSouthExit : capitalNorthExit;
        }

        // 0) Garante avenidas pavimentadas de 3 SQMs saindo limpas dos 4 portões da Capital (N, S, L, O)
        TileCoord[][] capitalBoulevards =
        [
            Enumerable.Range(1, 7).Select(i => new TileCoord(capital.TempleSpawn.X, capital.Bounds.MinY - i, 0)).ToArray(),
            Enumerable.Range(1, 10).Select(i => new TileCoord(capital.TempleSpawn.X, capital.Bounds.MaxY + i, 0)).ToArray(),
            Enumerable.Range(1, 7).Select(i => new TileCoord(capital.Bounds.MaxX + i, capital.TempleSpawn.Y, 0)).ToArray(),
            Enumerable.Range(1, 7).Select(i => new TileCoord(capital.Bounds.MinX - i, capital.TempleSpawn.Y, 0)).ToArray()
        ];
        foreach (var blvd in capitalBoulevards)
            PaintRoadPathWithBridges(ctx, blvd.ToList(), TerrainTileKind.CobbleRoad, halfWidth: 1, regionFilter);

        // 1) Rodovias principais pavimentadas (CobbleRoad, 3 SQMs) ligando a Capital às cidades regionais
        for (var i = 1; i < ctx.Document.Cities.Count; i++)
        {
            var dstCity = ctx.Document.Cities[i];
            var dstGate = PickBestCityGate(dstCity, capital.TempleSpawn);
            CarveOrganicRoadAStar(ctx, PickBestCapitalExit(dstGate), dstGate, TerrainTileKind.CobbleRoad, halfWidth: 1, regionFilter, branchToExistingRoad: false);
        }

        // 2) Ramais curtos de terra batida (3 SQMs) dos Marcos Visuais até a estrada mais próxima (sem criar teia paralela!)
        foreach (var lm in ctx.Document.Landmarks.Where(l => l.Center.Z == 0))
        {
            var target = new TileCoord(lm.Center.X, lm.Center.Y + 3, 0);
            if (ctx.InBounds2D(target.X, target.Y))
                CarveOrganicRoadAStar(ctx, PickBestCapitalExit(target), target, TerrainTileKind.Dirt, halfWidth: 1, regionFilter, branchToExistingRoad: true);
        }
    }

    internal static TileCoord PickBestCityGate(BakedCitySpec city, TileCoord towards)
    {
        var dx = towards.X - city.TempleSpawn.X;
        var dy = towards.Y - city.TempleSpawn.Y;
        if (Math.Abs(dx) > Math.Abs(dy))
        {
            return dx >= 0
                ? new TileCoord(city.Bounds.MaxX + 2, city.TempleSpawn.Y, 0)
                : new TileCoord(city.Bounds.MinX - 2, city.TempleSpawn.Y, 0);
        }
        return dy >= 0
            ? new TileCoord(city.TempleSpawn.X, city.Bounds.MaxY + 2, 0)
            : new TileCoord(city.TempleSpawn.X, city.Bounds.MinY - 2, 0);
    }

    internal static bool CarveOrganicRoadAStar(
        WorldGenPipelineContext ctx,
        TileCoord start,
        TileCoord goal,
        TerrainTileKind roadTerrain,
        int halfWidth,
        WorldRect2D? regionFilter,
        bool branchToExistingRoad = false)
    {
        if (!ctx.InBounds2D(start.X, start.Y) || !ctx.InBounds2D(goal.X, goal.Y))
            return false;

        if (branchToExistingRoad)
        {
            // Ramal curto: parte do destino (hunt/dungeon/marco) e conecta-se à estrada existente mais próxima ou ao portão da cidade!
            var branchPath = FindSurfaceRoadPath(ctx, goal, start, stopAtExistingRoad: true);
            PaintRoadPathWithBridges(ctx, branchPath, roadTerrain, halfWidth, regionFilter);
            if (branchPath.Count == 0)
                return false;
            var endCell = ctx.Grid.GetRichCell(branchPath[^1]);
            return Manhattan(branchPath[^1], start) <= 2 ||
                   (endCell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0;
        }

        // Rodovia troncal longa (Cidade -> Cidade): curva suave única via waypoint limpo (sem zigue-zague!)
        var midX = (start.X + goal.X) / 2;
        var midY = (start.Y + goal.Y) / 2;
        var perpX = -(goal.Y - start.Y) / 9;
        var perpY = (goal.X - start.X) / 9;
        var wp = new TileCoord(
            Math.Clamp(midX + Math.Clamp(perpX, -14, 14), -ctx.HalfExtent + 8, ctx.HalfExtent - 8),
            Math.Clamp(midY + Math.Clamp(perpY, -14, 14), -ctx.HalfExtent + 8, ctx.HalfExtent - 8),
            0);

        if (Manhattan(start, goal) > 42 && HasCleanDryRoadFootprint(ctx, wp.X, wp.Y))
        {
            var seg1 = FindSurfaceRoadPath(ctx, start, wp, stopAtExistingRoad: false);
            var seg2 = FindSurfaceRoadPath(ctx, wp, goal, stopAtExistingRoad: false);
            var combined = new List<TileCoord>(seg1.Count + seg2.Count);
            combined.AddRange(seg1);
            if (seg2.Count > 1)
                combined.AddRange(seg2.Skip(1));
            PaintRoadPathWithBridges(ctx, combined, roadTerrain, halfWidth, regionFilter);
            return seg1.Count > 0 && seg2.Count > 0 &&
                   Manhattan(seg1[^1], wp) <= 1 && Manhattan(seg2[^1], goal) <= 1;
        }
        else
        {
            var direct = FindSurfaceRoadPath(ctx, start, goal, stopAtExistingRoad: false);
            PaintRoadPathWithBridges(ctx, direct, roadTerrain, halfWidth, regionFilter);
            return direct.Count > 0 && Manhattan(direct[^1], goal) <= 1;
        }
    }

    private static bool IsLiquidTileRaw(WorldGenPipelineContext ctx, int wx, int wy)
    {
        if (!ctx.InBounds2D(wx, wy)) return false;
        var (ix, iy) = ctx.ToIndex(wx, wy);
        var g = ctx.Grid.GetTerrain(new TileCoord(wx, wy, 0));
        if (g is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
            return false;
        return ctx.IsWaterMask[ix, iy] || g is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;
    }

    internal static bool IsRealLiquidBody(WorldGenPipelineContext ctx, int startX, int startY, int minTiles = 10)
    {
        if (!IsLiquidTileRaw(ctx, startX, startY))
            return false;
        var (six, siy) = ctx.ToIndex(startX, startY);
        if (ctx.IsRiverMask[six, siy])
            return true;

        var visited = new HashSet<(int X, int Y)> { (startX, startY) };
        var q = new Queue<(int X, int Y)>();
        q.Enqueue((startX, startY));
        while (q.Count > 0 && visited.Count < minTiles)
        {
            var cur = q.Dequeue();
            foreach (var (dx, dy) in Cardinal4)
            {
                var nx = cur.X + dx;
                var ny = cur.Y + dy;
                if (!visited.Contains((nx, ny)) && IsLiquidTileRaw(ctx, nx, ny))
                {
                    visited.Add((nx, ny));
                    if (visited.Count >= minTiles)
                        return true;
                    q.Enqueue((nx, ny));
                }
            }
        }
        return visited.Count >= minTiles;
    }

    private static bool HasCleanDryRoadFootprint(WorldGenPipelineContext ctx, int cx, int cy)
    {
        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                var wx = cx + dx;
                var wy = cy + dy;
                if (!ctx.InBounds2D(wx, wy)) return false;
                var (ix, iy) = ctx.ToIndex(wx, wy);
                if (ctx.SurfaceTopZ[ix, iy] > 0 || IsLiquidTileRaw(ctx, wx, wy))
                    return false;
                var cell = ctx.Grid.GetRichCell(new TileCoord(wx, wy, 0));
                if (cell.IsInsideStructure ||
                    cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.TownStone or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                        or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor ||
                    WorldCoherenceValidator.IsRamp(cell.Ground))
                    return false;
            }
        }
        return true;
    }

    private static List<TileCoord> FindSurfaceRoadPath(
        WorldGenPipelineContext ctx,
        TileCoord start,
        TileCoord goal,
        bool stopAtExistingRoad)
    {
        // A* suave com penalidade de curva (elimina escadinha E,S,E,S!), folga 3x3 de paredes/montanhas/margens
        // e travessias retas perpendiculares sobre rios reais!
        var roadSeed = (int)(ctx.Seed & 0x7FFFFFFF) ^ 0x2468ACE1;
        var open = new PriorityQueue<(TileCoord Pos, int Dir), int>();
        var cameFrom = new Dictionary<(TileCoord Pos, int Dir), (TileCoord Pos, int Dir)>();
        var gScore = new Dictionary<(TileCoord Pos, int Dir), int>();

        var startState = (Pos: start, Dir: 4);
        gScore[startState] = 0;
        open.Enqueue(startState, Manhattan(start, goal) * 10);

        var expanded = 0;
        const int maxExpand = 120_000;
        var bestState = startState;
        var closestDist = Manhattan(start, goal);

        while (open.Count > 0 && expanded++ < maxExpand)
        {
            var cur = open.Dequeue();
            var dGoal = Manhattan(cur.Pos, goal);
            if (dGoal < closestDist)
            {
                closestDist = dGoal;
                bestState = cur;
            }
            if (cur.Pos == goal || dGoal <= 1)
            {
                bestState = cur;
                break;
            }

            if (stopAtExistingRoad && Manhattan(cur.Pos, start) >= 4)
            {
                var curCell = ctx.Grid.GetRichCell(cur.Pos);
                if ((curCell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 &&
                    curCell.Ground is TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.Dirt)
                {
                    bestState = cur;
                    break;
                }
            }

            var curG = gScore[cur];
            var curIsWater = IsLiquidTileRaw(ctx, cur.Pos.X, cur.Pos.Y);

            for (var dirIdx = 0; dirIdx < 4; dirIdx++)
            {
                var (dx, dy) = Cardinal4[dirIdx];
                var nx = cur.Pos.X + dx;
                var ny = cur.Pos.Y + dy;
                if (nx < -ctx.HalfExtent + 2 || nx > ctx.HalfExtent - 2 || ny < -ctx.HalfExtent + 2 || ny > ctx.HalfExtent - 2)
                    continue;

                var next = new TileCoord(nx, ny, 0);
                var cell = ctx.Grid.GetRichCell(next);

                // JAMAIS atravessa estruturas, paredes, portas, escadas, rampas ou buracos (nem encosta em escadas)!
                if (cell.IsInsideStructure ||
                    cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                        or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor ||
                    WorldCoherenceValidator.IsRamp(cell.Ground))
                {
                    continue;
                }

                var adjStairs = false;
                foreach (var (sdx, sdy) in Cardinal4)
                {
                    var sg = ctx.Grid.GetTerrain(new TileCoord(nx + sdx, ny + sdy, 0));
                    if (sg is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown)
                    {
                        adjStairs = true;
                        break;
                    }
                }
                if (adjStairs)
                    continue;

                var (nix, niy) = ctx.ToIndex(nx, ny);
                if (ctx.SurfaceTopZ[nix, niy] > 0)
                    continue; // Contorna montanhas pelo vale

                var nextIsWater = IsLiquidTileRaw(ctx, nx, ny);
                var stepCost = 10;
                if (cell.Ground is TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
                {
                    stepCost = 3; // Reaproveita estradas e pontes existentes!
                }
                else if (nextIsWater)
                {
                    stepCost = 38; // Só cruza água no ponto mais estreito!
                }

                // Penalidade forte de curva: mantém retas naturais e travessias de ponte perfeitamente retas!
                if (cur.Dir != 4 && cur.Dir != dirIdx)
                {
                    stepCost += (curIsWater || nextIsWater) ? 95 : 18;
                }

                // Folga 3×3 longe de montanhas, estruturas, escadas e margens de rio (evita estrangulamento e tábuas na beira!)
                var nearEndpoint = Manhattan(next, start) <= 4 || Manhattan(next, goal) <= 4;
                if (!nearEndpoint)
                {
                    var touchesObstacle = false;
                    var touchesRealWater = false;
                    foreach (var (odx, ody) in Neighbor8)
                    {
                        var ox = nx + odx;
                        var oy = ny + ody;
                        if (!ctx.InBounds2D(ox, oy)) continue;
                        var (oix, oiy) = ctx.ToIndex(ox, oy);
                        if (ctx.SurfaceTopZ[oix, oiy] > 0)
                        {
                            touchesObstacle = true;
                        }
                        else
                        {
                            var oc = ctx.Grid.GetRichCell(new TileCoord(ox, oy, 0));
                            if (oc.IsInsideStructure ||
                                oc.Ground is TerrainTileKind.StoneWall or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                                    or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor ||
                                WorldCoherenceValidator.IsRamp(oc.Ground))
                            {
                                touchesObstacle = true;
                            }
                            else if (!nextIsWater && (ctx.IsRiverMask[oix, oiy] || oc.Ground is TerrainTileKind.Water or TerrainTileKind.Lava))
                            {
                                touchesRealWater = true;
                            }
                        }
                    }

                    if (touchesObstacle)
                        stepCost += 46;
                    if (touchesRealWater && !curIsWater)
                        stepCost += 28;
                }

                // Suavidade macro de baixa frequência (curvas naturais de 20-35 SQMs, ZERO tremor por tile!)
                stepCost += (int)(Fbm2D(nx * 0.024f, ny * 0.024f, roadSeed, 2) * 3.5f);

                var nextState = (Pos: next, Dir: dirIdx);
                var tentative = curG + stepCost;
                if (!gScore.TryGetValue(nextState, out var prevG) || tentative < prevG)
                {
                    gScore[nextState] = tentative;
                    cameFrom[nextState] = cur;
                    open.Enqueue(nextState, tentative + (Manhattan(next, goal) * 10));
                }
            }
        }

        var path = new List<TileCoord>();
        var trace = bestState;
        path.Add(trace.Pos);
        while (cameFrom.TryGetValue(trace, out var parent))
        {
            trace = parent;
            path.Add(trace.Pos);
        }
        path.Reverse();
        return path;
    }

    internal static void PaintRoadPathWithBridges(
        WorldGenPipelineContext ctx,
        List<TileCoord> path,
        TerrainTileKind roadTerrain,
        int halfWidth,
        WorldRect2D? regionFilter)
    {
        if (path.Count == 0)
            return;

        // Todas as estradas têm exatamente 3 SQMs de largura (-1..+1)
        halfWidth = Math.Max(1, halfWidth);

        // Passo 1: classifica cada passo do eixo central como Ponte REAL (sobre corpo d'água >= 10 tiles) vs Estrada Seca!
        var stepIsBridge = new bool[path.Count];
        var stepBridgeKind = new TerrainTileKind[path.Count];
        for (var i = 0; i < path.Count; i++)
        {
            var c = path[i];
            if (!ctx.InBounds2D(c.X, c.Y)) continue;
            var cur = ctx.Grid.GetRichCell(c);
            if (cur.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
            {
                stepIsBridge[i] = true;
                stepBridgeKind[i] = cur.Ground;
            }
            else if (IsRealLiquidBody(ctx, c.X, c.Y, minTiles: 10))
            {
                stepIsBridge[i] = true;
                stepBridgeKind[i] = cur.Ground == TerrainTileKind.Lava ? TerrainTileKind.BridgeStone : TerrainTileKind.BridgeWood;
            }
        }

        // Fecha eventuais lacunas de 1..2 tiles secos imprensados entre dois lances de ponte
        for (var i = 1; i < path.Count - 1; i++)
        {
            if (!stepIsBridge[i] && stepIsBridge[i - 1] && stepIsBridge[i + 1])
            {
                stepIsBridge[i] = true;
                stepBridgeKind[i] = stepBridgeKind[i - 1];
            }
        }

        bool IsBlockedForRoadOrBridge(int wx, int wy, out RichTileCell cell)
        {
            cell = default;
            if (!ctx.InBounds2D(wx, wy)) return true;
            var (ix, iy) = ctx.ToIndex(wx, wy);
            if (ctx.SurfaceTopZ[ix, iy] > 0) return true;
            cell = ctx.Grid.GetRichCell(new TileCoord(wx, wy, 0));
            if (cell.IsInsideStructure ||
                cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.TownStone
                    or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                    or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp
                    or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor ||
                WorldCoherenceValidator.IsRamp(cell.Ground))
                return true;
            foreach (var (sdx, sdy) in Cardinal4)
            {
                var ng = ctx.Grid.GetTerrain(new TileCoord(wx + sdx, wy + sdy, 0));
                if (ng is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown)
                    return true;
            }
            return false;
        }

        void PaintDryRoadTile(int wx, int wy)
        {
            if (IsBlockedForRoadOrBridge(wx, wy, out var cell)) return;
            if (cell.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone) return;
            if (IsLiquidTileRaw(ctx, wx, wy))
            {
                if (IsRealLiquidBody(ctx, wx, wy, minTiles: 10))
                    return;
                var (ix, iy) = ctx.ToIndex(wx, wy);
                ctx.IsWaterMask[ix, iy] = false;
            }
            var finalRoadGround = (cell.Ground == TerrainTileKind.CobbleRoad && roadTerrain == TerrainTileKind.Dirt)
                ? TerrainTileKind.CobbleRoad
                : roadTerrain;
            SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), cell with
            {
                Ground = finalRoadGround,
                Prop = TilePropKind.None,
                SemanticFlags = (cell.SemanticFlags | TileSemanticFlags.RoadCorridor)
            }, regionFilter);
        }

        // Passo 2A: Pinta cada lance contínuo de ponte como um RETÂNGULO RETO DE EXATAMENTE 3 SQMs DE LARGURA!
        // Jamais dobra ou faz zigue-zague sobre a água.
        var idx = 0;
        while (idx < path.Count)
        {
            if (!stepIsBridge[idx])
            {
                idx++;
                continue;
            }

            var runStart = idx;
            while (idx + 1 < path.Count && stepIsBridge[idx + 1])
                idx++;
            var runEnd = idx;
            idx++;

            var startCoord = path[runStart];
            var endCoord = path[runEnd];
            var bKind = stepBridgeKind[runStart] == TerrainTileKind.BridgeStone
                ? TerrainTileKind.BridgeStone
                : TerrainTileKind.BridgeWood;

            var spanDx = Math.Abs(endCoord.X - startCoord.X);
            var spanDy = Math.Abs(endCoord.Y - startCoord.Y);
            // Se o lance tem apenas 1 passo, usa a direção de chegada/saída da estrada
            if (spanDx == 0 && spanDy == 0)
            {
                var before = runStart > 0 ? path[runStart - 1] : startCoord;
                var after = runEnd + 1 < path.Count ? path[runEnd + 1] : endCoord;
                spanDx = Math.Abs(after.X - before.X);
                spanDy = Math.Abs(after.Y - before.Y);
            }

            if (spanDx >= spanDy)
            {
                // Ponte Horizontal (Leste-Oeste): exatamente 3 SQMs de altura (centerY-1 .. centerY+1)
                var centerY = (startCoord.Y + endCoord.Y) / 2;
                var minX = Math.Min(startCoord.X, endCoord.X);
                var maxX = Math.Max(startCoord.X, endCoord.X);

                for (var wx = minX; wx <= maxX; wx++)
                {
                    for (var wy = centerY - 1; wy <= centerY + 1; wy++)
                    {
                        if (IsBlockedForRoadOrBridge(wx, wy, out var cell)) continue;
                        SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), cell with
                        {
                            Ground = bKind,
                            Prop = TilePropKind.None,
                            SemanticFlags = (cell.SemanticFlags | TileSemanticFlags.BridgeSpan | TileSemanticFlags.RoadCorridor)
                        }, regionFilter);
                    }
                }

                // Garante transição suave seca nas cabeceiras conectando ao eixo da estrada
                var leftEntryX = minX - 1;
                var rightExitX = maxX + 1;
                for (var wy = Math.Min(centerY - 1, Math.Min(startCoord.Y, endCoord.Y) - 1);
                     wy <= Math.Max(centerY + 1, Math.Max(startCoord.Y, endCoord.Y) + 1); wy++)
                {
                    PaintDryRoadTile(leftEntryX, wy);
                    PaintDryRoadTile(rightExitX, wy);
                }
            }
            else
            {
                // Ponte Vertical (Norte-Sul): exatamente 3 SQMs de largura (centerX-1 .. centerX+1)
                var centerX = (startCoord.X + endCoord.X) / 2;
                var minY = Math.Min(startCoord.Y, endCoord.Y);
                var maxY = Math.Max(startCoord.Y, endCoord.Y);

                for (var wy = minY; wy <= maxY; wy++)
                {
                    for (var wx = centerX - 1; wx <= centerX + 1; wx++)
                    {
                        if (IsBlockedForRoadOrBridge(wx, wy, out var cell)) continue;
                        SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), cell with
                        {
                            Ground = bKind,
                            Prop = TilePropKind.None,
                            SemanticFlags = (cell.SemanticFlags | TileSemanticFlags.BridgeSpan | TileSemanticFlags.RoadCorridor)
                        }, regionFilter);
                    }
                }

                var topEntryY = minY - 1;
                var botExitY = maxY + 1;
                for (var wx = Math.Min(centerX - 1, Math.Min(startCoord.X, endCoord.X) - 1);
                     wx <= Math.Max(centerX + 1, Math.Max(startCoord.X, endCoord.X) + 1); wx++)
                {
                    PaintDryRoadTile(wx, topEntryY);
                    PaintDryRoadTile(wx, botExitY);
                }
            }
        }

        // Passo 2B: Pinta os trechos secos de estrada (3 SQMs de largura, nunca sobrescrevendo pontes)
        for (var i = 0; i < path.Count; i++)
        {
            if (stepIsBridge[i])
                continue;
            var center = path[i];
            for (var dy = -halfWidth; dy <= halfWidth; dy++)
            {
                for (var dx = -halfWidth; dx <= halfWidth; dx++)
                    PaintDryRoadTile(center.X + dx, center.Y + dy);
            }
        }
    }

    private static int Manhattan(TileCoord a, TileCoord b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    internal static void StampWalledBuilding(
        WorldGenPipelineContext ctx,
        int minX,
        int minY,
        int maxX,
        int maxY,
        sbyte z,
        TerrainTileKind floorKind,
        BiomeKind biome,
        TilePropKind customWallProp,
        IReadOnlyList<TileCoord> doors,
        bool hasUpperRoof,
        WorldRect2D? regionFilter)
    {
        var doorSet = doors.ToHashSet();
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var c = new TileCoord(x, y, z);
                var cellBiome = (z == 0 && ctx.InBounds2D(x, y))
                    ? ctx.SurfaceBiome[ctx.ToIndex(x, y).Ix, ctx.ToIndex(x, y).Iy]
                    : biome;
                var isWall = x == minX || x == maxX || y == minY || y == maxY;
                var isDoor = doorSet.Contains(c);
                // Mantém tochas a pelo menos 2 tiles da parede Leste (maxX - 2) para evitar clipping 2.5D!
                var isTorchSpot = !isWall && ((x == minX + 1 && y == minY + 1) || (x == maxX - 2 && maxX - minX >= 4 && y == minY + 1));

                var flags = TileSemanticFlags.InsideStructure | (hasUpperRoof ? TileSemanticFlags.RoofCovered : TileSemanticFlags.None);
                if (z == 0 && Math.Abs(x) <= 32 && Math.Abs(y) <= 26)
                    flags |= TileSemanticFlags.StarterSafeRegion;

                if (isDoor)
                {
                    SetCellRespectingLock(ctx, c, new RichTileCell(
                        TerrainTileKind.OpenDoor, cellBiome, TilePropKind.None,
                        RichTileCell.PackVariantAndLight(0, 4), flags), regionFilter);
                }
                else if (isWall)
                {
                    var g = customWallProp == TilePropKind.None ? TerrainTileKind.StoneWall : floorKind;
                    SetCellRespectingLock(ctx, c, new RichTileCell(g, cellBiome, customWallProp, 0, flags), regionFilter);
                }
                else
                {
                    var prop = isTorchSpot ? TilePropKind.WallTorch : TilePropKind.None;
                    var light = isTorchSpot ? 5 : 0;
                    SetCellRespectingLock(ctx, c, new RichTileCell(
                        floorKind, cellBiome, prop, RichTileCell.PackVariantAndLight(0, light), flags), regionFilter);
                }
            }
        }
    }

    internal static void PlacePairedStairs(
        WorldGenPipelineContext ctx,
        int x,
        int y,
        sbyte lowerZ,
        TerrainTileKind surroundingFloor,
        BiomeKind biome,
        WorldRect2D? regionFilter)
    {
        var upperZ = (sbyte)(lowerZ + 1);
        var lower = new TileCoord(x, y, lowerZ);
        var upper = new TileCoord(x, y, upperZ);

        SetCellRespectingLock(ctx, lower, new RichTileCell(
            TerrainTileKind.StairsUp, biome, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 4),
            TileSemanticFlags.InsideStructure), regionFilter);
        SetCellRespectingLock(ctx, upper, new RichTileCell(
            TerrainTileKind.StairsDown, biome, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 4),
            TileSemanticFlags.InsideStructure), regionFilter);

        // Garante ao menos 1 tile interno caminhável ao lado da escada nos dois andares
        foreach (var (dx, dy) in Cardinal4)
        {
            foreach (var z in new[] { lowerZ, upperZ })
            {
                var adj = new TileCoord(x + dx, y + dy, z);
                var cur = ctx.Grid.GetRichCell(adj);
                if (!cur.IsInsideStructure)
                    continue;
                if (cur.Ground != TerrainTileKind.StoneWall && cur.Prop is not (TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall))
                {
                    SetCellRespectingLock(ctx, adj, cur with { Ground = surroundingFloor, Prop = TilePropKind.None }, regionFilter);
                }
            }
        }
    }

    internal static TileCoord FindFlatDrySiteNear(
        WorldGenPipelineContext ctx,
        int targetX,
        int targetY,
        int radius,
        int minDistanceToExistingCities)
    {
        var h = ctx.HalfExtent;
        for (var searchR = 0; searchR <= 90; searchR += 6)
        {
            for (var dy = -searchR; dy <= searchR; dy += 6)
            {
                for (var dx = -searchR; dx <= searchR; dx += 6)
                {
                    var cx = Math.Clamp(targetX + dx, -h + radius + 8, h - radius - 8);
                    var cy = Math.Clamp(targetY + dy, -h + radius + 8, h - radius - 8);
                    if (ctx.Document.Cities.Any(c => Math.Abs(cx - c.TempleSpawn.X) < minDistanceToExistingCities && Math.Abs(cy - c.TempleSpawn.Y) < minDistanceToExistingCities))
                        continue;

                    var (ix, iy) = ctx.ToIndex(cx, cy);
                    if (!ctx.IsWaterMask[ix, iy] && ctx.SurfaceTopZ[ix, iy] == 0)
                        return new TileCoord(cx, cy, 0);
                }
            }
        }
        return new TileCoord(Math.Clamp(targetX, -h + 25, h - 25), Math.Clamp(targetY, -h + 25, h - 25), 0);
    }

    private static float Fbm2D(float x, float y, int seed, int octaves)
    {
        var sum = 0f;
        var amp = 0.5f;
        var freq = 1f;
        var norm = 0f;
        for (var i = 0; i < octaves; i++)
        {
            sum += ValueNoise2D(x * freq, y * freq, seed + (i * 1013)) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return sum / MathF.Max(0.001f, norm);
    }

    private static float ValueNoise2D(float x, float y, int seed)
    {
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var ux = fx * fx * (3f - (2f * fx));
        var uy = fy * fy * (3f - (2f * fy));

        var n00 = Hash01(x0, y0, seed);
        var n10 = Hash01(x0 + 1, y0, seed);
        var n01 = Hash01(x0, y0 + 1, seed);
        var n11 = Hash01(x0 + 1, y0 + 1, seed);

        var nx0 = n00 + ((n10 - n00) * ux);
        var nx1 = n01 + ((n11 - n01) * ux);
        return nx0 + ((nx1 - nx0) * uy);
    }

    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
        }
    }
}
