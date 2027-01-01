using Slopia.Client.Sprites;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador Headless fiel ao zoom real do jogador (2× = 64px por SQM, janela 15×11 = 960×704 px)
/// e gerador de mapa macro por andar Z para o Visualizador (/world-viewer):
/// - Usa IDs 100% auditados visualmente de PixelArt/tibia1000 (variações 4×4 sem repetição adjacente,
///   portas reais horizontais/verticais, pilares maciços, árvores 2×2 reais, tochas e móveis pixel-art);
/// - Vazio subterrâneo escuro em tiles não-inicializados de Z &lt; 0 (zero vazamento de grama externa!);
/// - Iluminação radial euclidiana suave por pixel com brilho quente de tochas/fogueiras/lava em cavernas e à noite.
/// </summary>
public sealed class HeadlessWorldCaptureRenderer
{
    private readonly SpritePackLoader? _pack;
    private readonly bool _isFullPack;
    private readonly Dictionary<(TerrainTileKind Terrain, int Variant, int Phase), byte[]> _groundCache = [];
    private readonly Dictionary<(TerrainTileKind Invader, int Phase), (int W, int H, byte[] Rgba)> _autotileCache = [];
    private readonly Dictionary<(TilePropKind Prop, int Variant, int Phase), (int W, int H, byte[] Rgba)> _propCache = [];
    private readonly Dictionary<StoneWallPiece, (int W, int H, byte[] Rgba)> _wallCache = [];
    private readonly Dictionary<(TilePropKind WallProp, StoneWallPiece Piece), (int W, int H, byte[] Rgba)> _themedWallCache = [];
    private readonly Dictionary<(bool IsVolcanic, bool OpenE, bool OpenS), (int W, int H, byte[] Rgba)> _mountainCliffCache = [];
    private readonly Dictionary<StairsVisualPiece, (int W, int H, byte[] Rgba)> _stairsCache = [];
    private readonly Dictionary<int, (int W, int H, byte[] Rgba)> _rawItemCache = [];

    public HeadlessWorldCaptureRenderer(SpritePackLoader? pack = null)
    {
        _pack = pack ?? SpritePackLoader.Preferred;
        _isFullPack = _pack is { ItemCount: >= 10000 };
    }

    public static int[] GetGroundItemIdCandidates(TerrainTileKind terrain, int variant0To15, bool isFull)
    {
        static int Pick(ReadOnlySpan<int> opts, int v) => opts[Math.Abs(v) % opts.Length];

        if (!isFull)
        {
            return terrain switch
            {
                TerrainTileKind.Grass => [106, 102],
                TerrainTileKind.DarkGrass => [107, 106],
                TerrainTileKind.JungleGrass => [123, 106],
                TerrainTileKind.TownStone => [159, 104],
                TerrainTileKind.Road or TerrainTileKind.CobbleRoad => [152, 104],
                TerrainTileKind.Dirt => [135, 136],
                TerrainTileKind.CaveFloor => [138, 139],
                TerrainTileKind.SwampMud => [141, 142],
                TerrainTileKind.Sand => [126, 127],
                TerrainTileKind.Water => [2260, 2261],
                TerrainTileKind.MountainRock => [160, 161],
                TerrainTileKind.WoodFloor or TerrainTileKind.BridgeWood => [171, 159],
                TerrainTileKind.DungeonFloor or TerrainTileKind.BridgeStone => [165, 159],
                TerrainTileKind.TeleportPortal => [1122],
                TerrainTileKind.ShopCounter => [1104],
                _ => []
            };
        }

        // Todos os IDs abaixo foram auditados visualmente com coerência tonal (sem quadrados destoantes ou listras zebra!)
        return terrain switch
        {
            TerrainTileKind.Grass => [Pick([4526, 4527, 4528, 4529, 4530], variant0To15), 4526],
            TerrainTileKind.DarkGrass => [Pick([4528, 4529, 4530, 4527, 4526], variant0To15), 4528],
            TerrainTileKind.JungleGrass => [Pick([4526, 4527, 4529, 4530], variant0To15), 4526],
            TerrainTileKind.TownStone => [Pick([415, 419, 420, 421, 422, 424, 425], variant0To15), 415],
            TerrainTileKind.Road or TerrainTileKind.CobbleRoad => [870],
            TerrainTileKind.Dirt => [351],
            TerrainTileKind.CaveFloor => [352],
            TerrainTileKind.SwampMud => [103],
            // Água profunda borbulhante de pântano clássica do Tibia (Venore — visualmente inconfundível como líquido intransponível!)
            TerrainTileKind.SwampWater => [Pick([4691, 4692, 4693, 4694], variant0To15), 4691],
            TerrainTileKind.Sand => [231],
            TerrainTileKind.Snow => [6580 + (Math.Abs(variant0To15) % 12), 6580],
            TerrainTileKind.Ice => [800, 799],
            TerrainTileKind.Water => [Pick([629, 630, 631, 632], variant0To15), 629],
            TerrainTileKind.Lava => [Pick([727, 728, 729, 730], variant0To15), 728],
            TerrainTileKind.MountainRock => [],
            TerrainTileKind.VolcanicRock => [],
            TerrainTileKind.AshGround => [],
            TerrainTileKind.DeadEarth => [368],
            TerrainTileKind.WoodFloor => [408],
            TerrainTileKind.BridgeWood => [486],
            TerrainTileKind.DungeonFloor or TerrainTileKind.BridgeStone => [Pick([410, 505, 506, 507, 410, 410], variant0To15), 410],
            TerrainTileKind.CaveHoleDown => [868, 386],
            TerrainTileKind.RopeSpotUp => [386, 352],
            TerrainTileKind.TeleportPortal => [1949, 1959],
            TerrainTileKind.ShopCounter => [2317, 2318],
            _ => []
        };
    }

    public static int[] GetPropItemIdCandidates(TilePropKind prop, int variant, bool isFull)
    {
        if (!isFull)
        {
            return prop switch
            {
                TilePropKind.TemperateTree or TilePropKind.PineTree => [1509, 1510, 1511],
                TilePropKind.SnowPineTree => [741, 1087],
                TilePropKind.JungleTree => [1490, 1498, 1499],
                _ => []
            };
        }

        int Pick(ReadOnlySpan<int> opts) => opts[Math.Abs(variant) % opts.Length];
        return prop switch
        {
            TilePropKind.TemperateTree => [Pick([3616, 3617, 3618, 3619, 3620]), 3616],
            TilePropKind.PineTree => [Pick([3614, 3615, 3621, 3622]), 3614],
            TilePropKind.SnowPineTree => [Pick([3614, 3615, 3621]), 3614],
            TilePropKind.JungleTree => [Pick([3616, 3617, 3625, 3626]), 3616],
            TilePropKind.SwampTree => [Pick([3623, 3624, 3625, 3631, 3632]), 3625],
            TilePropKind.PalmTree => [Pick([3639, 3640]), 3639],
            TilePropKind.Cactus => [Pick([3637, 3638, 3641, 3642, 3645, 3646]), 3637],
            TilePropKind.DeadTree => [Pick([3623, 3624, 3631, 3632, 3633]), 3623],
            TilePropKind.Bush => [Pick([3681, 3682, 3699, 3700]), 3681],
            TilePropKind.SwayingReeds => [Pick([3683, 3685, 3689, 3690, 3697]), 3683],
            TilePropKind.Boulder => [Pick([1772, 1777]), 1772],
            TilePropKind.TalusRocks => [Pick([1772, 1777]), 1777],
            TilePropKind.CampfireLit => [1998, 1999],
            TilePropKind.CampfireUnlit => [1997, 1996],
            TilePropKind.WallTorch => [2921, 2923, 3513],
            TilePropKind.FlameLamppost => [3513, 2003],
            TilePropKind.Signpost => [Pick([2012, 2013, 2014, 2015, 2016]), 2012],
            TilePropKind.Milestone => [Pick([2038, 2040, 2041]), 2038],
            TilePropKind.TreasureChest => [2472, 2473],
            TilePropKind.DepotLocker => [3502],
            TilePropKind.IndoorTable => [Pick([2315, 2316, 2317, 2318]), 2315],
            TilePropKind.IndoorChair => [2319],
            TilePropKind.IndoorBed => [2487, 2493],
            TilePropKind.Barrel => [Pick([2480, 2481, 2520, 2521]), 2480],
            TilePropKind.Crate => [Pick([2469, 2471, 405]), 2469],
            TilePropKind.LandmarkMonument => [Pick([2027, 2031, 2034, 2035, 2059]), 2027],
            TilePropKind.Waystone => [2059, 2034, 2027],
            TilePropKind.RuinedPillar => [1570],
            TilePropKind.BonePile => [Pick([279, 835, 396]), 835],
            TilePropKind.SkullTotem => [Pick([2029, 2030, 2043]), 2029],
            TilePropKind.SpikeTrapAnimated => [Pick([388, 389, 392, 393]), 388],
            TilePropKind.DungeonShortcutPortal => [1959, 1949],
            TilePropKind.BoatHull => [1755],
            TilePropKind.LeverOff => [2772],
            TilePropKind.LeverOn => [2773],
            TilePropKind.SewerGrateDown => [435],
            TilePropKind.LadderUp => [1948],
            TilePropKind.ShovelMound => [1713, 1714],
            TilePropKind.WoodWall => [1512, 1515],
            TilePropKind.SandstoneWall => [1744, 1745],
            TilePropKind.SnowStoneWall => [1400, 1403],
            _ => []
        };
    }

    /// <summary>
    /// Renderiza uma captura PNG no zoom real do jogador (2× = 64px por tile, 15×11 tiles = 960×704 px)
    /// centrada em center, com autotiling limpo, variações não-repetitivas, objetos 2×2 e luz radial suave.
    /// </summary>
    public void RenderPlayerZoomCaptureToPng(
        WorldGrid3D grid,
        TileCoord center,
        string outputPngPath,
        int zoomFactor = 2,
        double dayHour = 12.0,
        int animTick = 0,
        int cols = TibiaClassicRenderRules.ViewportColumns,
        int rows = TibiaClassicRenderRules.ViewportRows)
    {
        zoomFactor = Math.Clamp(zoomFactor, 1, 3);
        var baseW = cols * 32;
        var baseH = rows * 32;
        var canvas1x = new byte[baseW * baseH * 4];

        var minX = center.X - (cols / 2);
        var minY = center.Y - (rows / 2);
        var z = center.Z;
        var waterPhase = animTick & 3;

        // Preenche fundo base escuro de caverna (garante zero vazamento de grama em Z < 0!)
        for (var i = 0; i < canvas1x.Length; i += 4)
        {
            canvas1x[i] = 10; canvas1x[i + 1] = 11; canvas1x[i + 2] = 15; canvas1x[i + 3] = 255;
        }

        // Coleta fontes de luz próximas para iluminação radial suave euclidiana por pixel
        var lights = new List<(float Px, float Py, float RadiusPx, bool WarmFire)>();
        if (z < 0)
            lights.Add((((cols / 2) + 0.5f) * 32f, ((rows / 2) + 0.5f) * 32f, 4.4f * 32f, true));

        for (var ty = minY - 6; ty <= minY + rows + 5; ty++)
        {
            for (var tx = minX - 6; tx <= minX + cols + 5; tx++)
            {
                var c = new TileCoord(tx, ty, z);
                if (z < 0 && !grid.TryGetRichCell(c, out _))
                    continue;
                var cell = grid.GetRichCell(c);
                var radiusTiles = (int)cell.LightRadius;
                var isFire = cell.Prop is TilePropKind.CampfireLit or TilePropKind.FlameLamppost or TilePropKind.WallTorch
                             || cell.Ground == TerrainTileKind.Lava;
                if (radiusTiles <= 0)
                {
                    if (isFire) radiusTiles = cell.Ground == TerrainTileKind.Lava ? 4 : 5;
                    else if (cell.Prop is TilePropKind.DungeonShortcutPortal or TilePropKind.Waystone || cell.Ground == TerrainTileKind.TeleportPortal) radiusTiles = cell.Prop == TilePropKind.Waystone ? 5 : 4;
                }
                if (radiusTiles > 0)
                {
                    lights.Add((((tx - minX) + 0.5f) * 32f, ((ty - minY) + 0.5f) * 32f, radiusTiles * 32f, isFire));
                }
            }
        }

        Span<AutotileOverlayLayer> overlays = stackalloc AutotileOverlayLayer[4];

        // Passo 1: Piso Base (com variações não-repetitivas) + Bordas Orgânicas de Autotile (12 peças)
        for (var ry = 0; ry < rows; ry++)
        {
            for (var rx = 0; rx < cols; rx++)
            {
                var wx = minX + rx;
                var wy = minY + ry;
                var coord = new TileCoord(wx, wy, z);
                if (z < 0 && !grid.TryGetRichCell(coord, out _))
                    continue; // Vazio subterrâneo puro (#0A0B0F) — NUNCA grama!

                var cell = grid.GetRichCell(coord);

                // Em Z < 0, paredes de perímetro encostadas no vazio subterrâneo mantêm fundo preto puro (sem triângulos cinzas vazando!)
                var wallOnUndergroundVoid = z < 0 &&
                    cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor &&
                    (!grid.TryGetRichCell(new TileCoord(wx, wy - 1, z), out _) ||
                     !grid.TryGetRichCell(new TileCoord(wx, wy + 1, z), out _) ||
                     !grid.TryGetRichCell(new TileCoord(wx - 1, wy, z), out _) ||
                     !grid.TryGetRichCell(new TileCoord(wx + 1, wy, z), out _));

                var baseGround = ResolveVisualBaseGround(grid, coord, cell);
                if (!wallOnUndergroundVoid)
                {
                    var groundPixels = GetGround32(baseGround, cell.GroundVariant, waterPhase);
                    BlitOpaque32(canvas1x, baseW, rx * 32, ry * 32, groundPixels);
                }

                var isBlockingMtn = IsBlockingMountain(grid, wx, wy, z);
                var isWallOrDoorTile = IsWallOrDoor(grid, wx, wy, z);
                var ovCount = (isBlockingMtn || isWallOrDoorTile)
                    ? 0
                    : AutotileBorderResolver.ComputeOverlays(
                        z,
                        (qx, qy) =>
                        {
                            var qc = new TileCoord(qx, qy, z);
                            if (z < 0 && !grid.TryGetRichCell(qc, out _))
                                return baseGround;
                            if (IsWallOrDoor(grid, qx, qy, z) || IsBlockingMountain(grid, qx, qy, z))
                                return baseGround;
                            return grid.GetTerrain(qc);
                        },
                        wx,
                        wy,
                        overlays);

                for (var oi = 0; oi < ovCount; oi++)
                {
                    DrawAutotilePieces(canvas1x, baseW, rx * 32, ry * 32, overlays[oi].InvaderTerrain, overlays[oi].Pieces, waterPhase);
                }
            }
        }

        // Passo 2: Estruturas 2.5D, Portas Orientadas, Pilares, Escadas, Rampas e Objetos Causais / Árvores 2×2
        for (var ry = -1; ry <= rows; ry++)
        {
            for (var rx = -1; rx <= cols; rx++)
            {
                var wx = minX + rx;
                var wy = minY + ry;
                var coord = new TileCoord(wx, wy, z);
                if (z < 0 && !grid.TryGetRichCell(coord, out _))
                    continue;

                var cell = grid.GetRichCell(coord);
                var sx = rx * 32;
                var sy = ry * 32;
                var isThemedWall = cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;

                if (IsBlockingMountain(grid, wx, wy, z))
                {
                    var isVolcanic = cell.Ground == TerrainTileKind.VolcanicRock || cell.Biome == BiomeKind.VolcanicLands;
                    var openE = !IsBlockingMountain(grid, wx + 1, wy, z);
                    var openS = !IsBlockingMountain(grid, wx, wy + 1, z);
                    var (cw, ch, crgba) = GetMountainCliffRgba(isVolcanic, openE, openS);
                    BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, cw, ch, crgba);
                }
                else if (cell.Ground == TerrainTileKind.StoneWall || isThemedWall)
                {
                    var hasN = IsWallOrDoor(grid, wx, wy - 1, z);
                    var hasS = IsWallOrDoor(grid, wx, wy + 1, z);
                    var hasW = IsWallOrDoor(grid, wx - 1, wy, z);
                    var hasE = IsWallOrDoor(grid, wx + 1, wy, z);

                    // Coluna isolada (ex: pilares táticos da arena de boss ou do templo) -> renderiza pilar arquitetônico maciço!
                    if (!hasN && !hasS && !hasW && !hasE && !isThemedWall)
                    {
                        var pillarId = z < 0 ? 1570 : 2153;
                        if (TryGetRawItemRgba(pillarId, out var pw2, out var ph2, out var prgba2))
                            BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, pw2, ph2, prgba2);
                    }
                    else
                    {
                        var piece = GpuSpriteCache.ResolveStoneWallPiece(hasN, hasS, hasW, hasE);
                        var (ww, wh, wrgba) = GetThemedWallRgba(isThemedWall ? cell.Prop : TilePropKind.None, piece);
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, ww, wh, wrgba);
                    }
                }
                else if (cell.Ground is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor)
                {
                    var hasN = IsWallOrDoor(grid, wx, wy - 1, z);
                    var hasS = IsWallOrDoor(grid, wx, wy + 1, z);
                    var isVerticalWall = hasN || hasS;
                    // IDs auditados na sheet2: 1482/1468 = arco aberto / porta fechada HORIZONTAL (W-E, parede Norte/Sul);
                    // 1465/1466 = arco aberto / porta fechada VERTICAL (N-S, parede Oeste/Leste)!
                    var doorItemId = (cell.Ground == TerrainTileKind.OpenDoor, isVerticalWall) switch
                    {
                        (true, false) => 1482,
                        (false, false) => 1468,
                        (true, true) => 1465,
                        (false, true) => 1466
                    };
                    if (_isFullPack && TryGetRawItemRgba(doorItemId, out var dw, out var dh, out var drgba))
                    {
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, dw, dh, drgba);
                    }
                }
                else if (cell.Ground is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp)
                {
                    var baseFl = ResolveVisualBaseGround(grid, coord, cell);
                    var sp = GpuSpriteCache.ResolveStairsPiece(cell.Ground, z, baseFl);
                    var (sw, sh, srgba) = GetStairsRgba(sp);
                    BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, sw, sh, srgba);
                }
                else if (cell.Ground == TerrainTileKind.ShopCounter)
                {
                    if (_isFullPack && TryGetRawItemRgba(2317, out var cw, out var ch, out var crgba))
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, cw, ch, crgba);
                }
                else if (cell.Ground == TerrainTileKind.TeleportPortal)
                {
                    if (_isFullPack && TryGetRawItemRgba(1949, out var tw, out var th, out var trgba, waterPhase))
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, tw, th, trgba);
                }
                else if (WorldCoherenceValidator.IsRamp(cell.Ground))
                {
                    var rampId = cell.Ground switch
                    {
                        TerrainTileKind.RampNorth => 1950,
                        TerrainTileKind.RampEast => 1951,
                        TerrainTileKind.RampSouth => 1952,
                        _ => 1953
                    };
                    if (_isFullPack && TryGetRawItemRgba(rampId, out var rw, out var rh, out var rrgba))
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, rw, rh, rrgba);
                    else
                        BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, 32, 32, GetSpecialStructuralTile32(cell.Ground, waterPhase));
                }
                else if (cell.Ground is TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp)
                {
                    var special = GetSpecialStructuralTile32(cell.Ground, waterPhase);
                    BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, 32, 32, special);
                }

                if (cell.Prop != TilePropKind.None && !isThemedWall)
                {
                    // Fogueiras, tochas e vegetação começam em quadros diferentes por coordenada!
                    var propPhase = (animTick + (wx * 31) + (wy * 17)) & 3;
                    var propVariant = Math.Abs((wx * 37) ^ (wy * 19) ^ cell.GroundVariant);
                    var (pw, ph, prgba) = GetPropRgba(cell.Prop, propVariant, propPhase);
                    BlitAlphaAnchoredBottomRight(canvas1x, baseW, baseH, sx + 32, sy + 32, pw, ph, prgba);
                }
            }
        }

        // Passo 3: Iluminação Radial Euclidiana Suave por Pixel (cavernas escuras e noite com brilho quente de fogo!)
        var ambient = TibiaClassicRenderRules.ComputeAmbientLight(z, dayHour);
        if (ambient < 0.99f)
        {
            ApplySmoothRadialLighting(canvas1x, baseW, baseH, ambient, lights);
        }

        // Passo 4: Ampliação por fator inteiro exato (2× = 960×704 px, PointClamp sem blur!)
        var outW = baseW * zoomFactor;
        var outH = baseH * zoomFactor;
        var scaled = zoomFactor == 1 ? canvas1x : ScaleNearestNeighbor(canvas1x, baseW, baseH, zoomFactor);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPngPath))!);
        WorldTileSupplementSynthesizer.WriteUncompressedPngRgba(outputPngPath, outW, outH, scaled);
    }

    private static bool IsWallOrDoor(WorldGrid3D grid, int wx, int wy, sbyte z)
    {
        var c = new TileCoord(wx, wy, z);
        if (z < 0 && !grid.TryGetRichCell(c, out _))
            return false;
        var cell = grid.GetRichCell(c);
        return cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor ||
               cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;
    }

    private static bool IsBlockingMountain(WorldGrid3D grid, int wx, int wy, sbyte z)
    {
        var c = new TileCoord(wx, wy, z);
        if (!grid.TryGetRichCell(c, out var cell))
            return false;
        return (cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 &&
               !cell.IsInsideStructure &&
               cell.Ground is not (TerrainTileKind.CaveFloor or TerrainTileKind.DungeonFloor or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                   or TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest);
    }

    /// <summary>
    /// Renderiza mapa macro de um andar Z completo com sombreamento topográfico de relevo (em Z=0 exibe patamares Z=+1..+6),
    /// overlays de rotas loopáveis de hunt, níveis lógicos de dificuldade e mapa de calor de mortes (/world-viewer).
    /// </summary>
    public static (int Width, int Height, byte[] Rgba) RenderMacroFloorOverviewRgba(
        WorldGrid3D grid,
        BakedWorldDocument doc,
        sbyte floorZ,
        bool showHuntRoutes = true,
        bool showDifficultyBands = false,
        IReadOnlyList<(TileCoord Pos, int DeathCount)>? deathHeatmap = null)
    {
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
                    // Mostra o relevo real visível de cima (patamares Z=+1..+6 sombreados topograficamente!)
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
                else
                {
                    if (!grid.TryGetRichCell(new TileCoord(wx, wy, floorZ), out cell))
                    {
                        rgba[idx] = 12; rgba[idx + 1] = 14; rgba[idx + 2] = 19; rgba[idx + 3] = 255;
                        continue;
                    }
                }

                var (baseCol, lightCol, darkCol, _) = WorldTileSupplementSynthesizer.GetTerrainMaterialPalette(cell.Ground);
                var col = cell.Ground == TerrainTileKind.StoneWall ? darkCol
                    : (cell.Prop != TilePropKind.None ? lightCol : baseCol);

                // Sombreamento topográfico 3D sutil para patamares Z > 0 (luz NW, sombra SE)
                var shade = 1.0f + (displayZ * 0.085f);
                if (floorZ == 0 && displayZ > 0)
                {
                    var hasHigherNW = grid.TryGetRichCell(new TileCoord(wx - 1, wy - 1, (sbyte)(displayZ + 1)), out _);
                    var hasLowerSE = !grid.TryGetRichCell(new TileCoord(wx + 1, wy + 1, displayZ), out _);
                    if (hasHigherNW) shade -= 0.14f;
                    if (hasLowerSE) shade -= 0.18f;
                }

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
                DrawMacroCircle(rgba, size, hunt.EntranceTile.X + h, hunt.EntranceTile.Y + h, 14, rCol, gCol, 55);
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
                {
                    var a = hunt.MainLoopWaypoints[i];
                    var nx = hunt.MainLoopWaypoints[i + 1];
                    DrawMacroLine(rgba, size, a.X + h, a.Y + h, nx.X + h, nx.Y + h, r, g, b);
                }
                for (var i = 0; i < hunt.RiskVariantWaypoints.Count - 1; i++)
                {
                    var a = hunt.RiskVariantWaypoints[i];
                    var nx = hunt.RiskVariantWaypoints[i + 1];
                    DrawMacroLine(rgba, size, a.X + h, a.Y + h, nx.X + h, nx.Y + h, 255, 95, 65);
                }
            }
        }

        if (deathHeatmap is not null)
        {
            foreach (var (pos, deaths) in deathHeatmap)
            {
                if (pos.Z != floorZ || deaths <= 0) continue;
                var rad = Math.Clamp(2 + deaths, 3, 10);
                DrawMacroHeatBlob(rgba, size, pos.X + h, pos.Y + h, rad);
            }
        }

        return (size, size, rgba);
    }

    private static TerrainTileKind LookupNonWallGround(WorldGrid3D grid, int x, int y, sbyte z, TerrainTileKind fallback)
    {
        var tc = new TileCoord(x, y, z);
        if (!grid.TryGetRichCell(tc, out var cell))
            return fallback;
        if (cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor ||
            cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall ||
            cell.Ground is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.TeleportPortal)
            return fallback;
        return cell.Ground == TerrainTileKind.ShopCounter ? TerrainTileKind.TownStone : cell.Ground;
    }

    private TerrainTileKind ResolveVisualBaseGround(WorldGrid3D grid, TileCoord c, RichTileCell cell)
    {
        var isThemedWall = cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;
        if (cell.Ground == TerrainTileKind.StoneWall || isThemedWall)
        {
            if (c.Z < 0)
                return TerrainTileKind.DungeonFloor;

            // Projeção oblíqua 45° do Tibia: o chão exposto sob o SQM de qualquer parede pertence SEMPRE ao lado NW:
            // Parede Vertical (borda Leste) -> vizinho Oeste (x-1, y); Horizontal (borda Sul) -> vizinho Norte (x, y-1);
            // Canto SE / Pilar NW -> vizinho Noroeste (x-1, y-1). Zero piso interno vazando para fora das paredes!
            var hasN = IsWallOrDoor(grid, c.X, c.Y - 1, c.Z);
            var hasW = IsWallOrDoor(grid, c.X - 1, c.Y, c.Z);
            var fallback = c.Z > 0 ? TerrainTileKind.WoodFloor : TerrainTileKind.Grass;

            if (hasN && !hasW)
                return LookupNonWallGround(grid, c.X - 1, c.Y, c.Z, LookupNonWallGround(grid, c.X - 1, c.Y - 1, c.Z, fallback));
            if (hasW && !hasN)
                return LookupNonWallGround(grid, c.X, c.Y - 1, c.Z, LookupNonWallGround(grid, c.X - 1, c.Y - 1, c.Z, fallback));

            var nw = LookupNonWallGround(grid, c.X - 1, c.Y - 1, c.Z, TerrainTileKind.TreeBlocked);
            if (nw != TerrainTileKind.TreeBlocked) return nw;
            var w = LookupNonWallGround(grid, c.X - 1, c.Y, c.Z, TerrainTileKind.TreeBlocked);
            if (w != TerrainTileKind.TreeBlocked) return w;
            return LookupNonWallGround(grid, c.X, c.Y - 1, c.Z, fallback);
        }
        if (cell.Ground is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor)
        {
            if (c.Z < 0)
                return TerrainTileKind.DungeonFloor;
            var isVert = IsWallOrDoor(grid, c.X, c.Y - 1, c.Z) || IsWallOrDoor(grid, c.X, c.Y + 1, c.Z);
            var fallback = c.Z > 0 ? TerrainTileKind.WoodFloor : TerrainTileKind.TownStone;
            return isVert
                ? LookupNonWallGround(grid, c.X - 1, c.Y, c.Z, fallback)
                : LookupNonWallGround(grid, c.X, c.Y - 1, c.Z, fallback);
        }
        if (IsBlockingMountain(grid, c.X, c.Y, c.Z))
        {
            var openN = !IsBlockingMountain(grid, c.X, c.Y - 1, c.Z);
            var openW = !IsBlockingMountain(grid, c.X - 1, c.Y, c.Z);
            var openE = !IsBlockingMountain(grid, c.X + 1, c.Y, c.Z);
            var openS = !IsBlockingMountain(grid, c.X, c.Y + 1, c.Z);
            var fb = cell.Ground == TerrainTileKind.VolcanicRock || cell.Biome == BiomeKind.VolcanicLands
                ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock;
            if (openN || openW || openE || openS)
            {
                if (openN)
                {
                    var ng = LookupNonWallGround(grid, c.X, c.Y - 1, c.Z, TerrainTileKind.TreeBlocked);
                    if (ng != TerrainTileKind.TreeBlocked) return ng;
                }
                if (openW)
                {
                    var wg = LookupNonWallGround(grid, c.X - 1, c.Y, c.Z, TerrainTileKind.TreeBlocked);
                    if (wg != TerrainTileKind.TreeBlocked) return wg;
                }
                if (openS)
                {
                    var sg = LookupNonWallGround(grid, c.X, c.Y + 1, c.Z, TerrainTileKind.TreeBlocked);
                    if (sg != TerrainTileKind.TreeBlocked) return sg;
                }
                if (openE)
                {
                    var eg = LookupNonWallGround(grid, c.X + 1, c.Y, c.Z, TerrainTileKind.TreeBlocked);
                    if (eg != TerrainTileKind.TreeBlocked) return eg;
                }
                if (!IsBlockingMountain(grid, c.X + 1, c.Y + 1, c.Z))
                    return LookupNonWallGround(grid, c.X + 1, c.Y + 1, c.Z, fb);
            }
            return fb;
        }
        if (cell.Ground is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.ShopCounter or TerrainTileKind.TeleportPortal)
        {
            TerrainTileKind[] neighbors =
            [
                GetInitializedOrDefault(grid, c.X, c.Y - 1, c.Z),
                GetInitializedOrDefault(grid, c.X, c.Y + 1, c.Z),
                GetInitializedOrDefault(grid, c.X - 1, c.Y, c.Z),
                GetInitializedOrDefault(grid, c.X + 1, c.Y, c.Z)
            ];
            foreach (var n in neighbors)
            {
                if (n is TerrainTileKind.TownStone or TerrainTileKind.DungeonFloor or TerrainTileKind.WoodFloor
                    or TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.CaveFloor or TerrainTileKind.Sand)
                    return n;
            }
            return c.Z < 0 ? TerrainTileKind.DungeonFloor : (c.Z > 0 ? TerrainTileKind.WoodFloor : TerrainTileKind.TownStone);
        }
        if (WorldCoherenceValidator.IsRamp(cell.Ground))
            return TerrainTileKind.MountainRock;
        if (cell.Ground is TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp)
            return c.Z < 0 ? TerrainTileKind.CaveFloor : TerrainTileKind.Dirt;
        return cell.Ground;
    }

    private static TerrainTileKind GetInitializedOrDefault(WorldGrid3D grid, int x, int y, sbyte z)
    {
        var tc = new TileCoord(x, y, z);
        if (!grid.TryGetRichCell(tc, out var cell))
            return z < 0 ? TerrainTileKind.DungeonFloor : TerrainTileKind.Grass;
        return cell.Ground;
    }

    private byte[] GetGround32(TerrainTileKind terrain, int variant0To15, int animPhase)
    {
        var effPhase = terrain is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall
            ? (animPhase & 3)
            : 0;
        var key = (terrain, variant0To15 & 15, effPhase);
        if (_groundCache.TryGetValue(key, out var cached))
            return cached;

        byte[]? pixels = null;
        if (_pack is not null && terrain != TerrainTileKind.Waterfall)
        {
            foreach (var id in GetGroundItemIdCandidates(terrain, key.Item2, _isFullPack))
            {
                var px = key.Item2 & 3;
                var py = (key.Item2 >> 2) & 3;
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, effPhase, px, py) && w == 32 && h == 32)
                {
                    pixels = rgba;
                    break;
                }
            }
        }

        pixels ??= WorldTileSupplementSynthesizer.SynthesizeGroundTile32(terrain, key.Item2, effPhase);
        _groundCache[key] = pixels;
        return pixels;
    }

    private void DrawAutotilePieces(byte[] dst, int dstW, int ox, int oy, TerrainTileKind invader, BorderPieceFlags pieces, int waterPhase)
    {
        var isAnim = invader is TerrainTileKind.SwampWater or TerrainTileKind.Lava;
        var ph = isAnim ? (waterPhase & 3) : 0;
        var key = (invader, ph);
        if (!_autotileCache.TryGetValue(key, out var sheet))
        {
            var full = WorldTileSupplementSynthesizer.SynthesizeAutotile12Sheet(invader, isAnim ? 4 : 1);
            if (!isAnim)
            {
                sheet = full;
            }
            else
            {
                var rowBytes = full.Width * 32 * 4;
                var slice = new byte[rowBytes];
                Buffer.BlockCopy(full.Rgba, ph * rowBytes, slice, 0, rowBytes);
                sheet = (full.Width, 32, slice);
            }
            _autotileCache[key] = sheet;
        }

        for (var i = 0; i < WorldTileSupplementSynthesizer.Ordered12Pieces.Length; i++)
        {
            var flag = WorldTileSupplementSynthesizer.Ordered12Pieces[i];
            if ((pieces & flag) == 0)
                continue;
            BlitAlphaSubRect(dst, dstW, ox, oy, sheet.Rgba, sheet.W, i * 32, 0, 32, 32);
        }
    }

    private bool TryGetRawItemRgba(int itemId, out int w, out int h, out byte[] rgba, int phase = 0)
    {
        var key = (itemId * 8) + (phase & 7);
        if (_rawItemCache.TryGetValue(key, out var cached))
        {
            w = cached.W; h = cached.H; rgba = cached.Rgba;
            return true;
        }

        if (_pack is not null && _pack.TryComposeItem(itemId, out w, out h, out rgba, phase))
        {
            _rawItemCache[key] = (w, h, rgba);
            return true;
        }

        w = 0; h = 0; rgba = [];
        return false;
    }

    private (int W, int H, byte[] Rgba) GetThemedWallRgba(TilePropKind wallProp, StoneWallPiece piece)
    {
        var key = (wallProp, piece);
        if (_themedWallCache.TryGetValue(key, out var cached))
            return cached;

        if (_pack is not null)
        {
            if (_isFullPack && wallProp == TilePropKind.SandstoneWall && piece == StoneWallPiece.Corner &&
                _pack.TryComposeItem(1745, out var vw, out var vh, out var vrgba) &&
                _pack.TryComposeItem(1744, out var hw, out var hh, out var hrgba) &&
                vw == hw && vh == hh)
            {
                var merged = new byte[vw * vh * 4];
                Buffer.BlockCopy(vrgba, 0, merged, 0, merged.Length);
                for (var i = 0; i < merged.Length; i += 4)
                {
                    if (hrgba[i + 3] == 0) continue;
                    merged[i] = hrgba[i]; merged[i + 1] = hrgba[i + 1]; merged[i + 2] = hrgba[i + 2]; merged[i + 3] = 255;
                }
                _themedWallCache[key] = (vw, vh, merged);
                return (vw, vh, merged);
            }

            int[] cands = wallProp switch
            {
                TilePropKind.WoodWall => piece switch
                {
                    StoneWallPiece.Vertical => _isFullPack ? [1512, 1415] : [935],
                    StoneWallPiece.Horizontal => _isFullPack ? [1513, 1416] : [936],
                    StoneWallPiece.Corner => _isFullPack ? [1516, 1418] : [944, 935],
                    _ => _isFullPack ? [1514, 1417] : [937, 935]
                },
                TilePropKind.SandstoneWall => piece switch
                {
                    StoneWallPiece.Vertical => _isFullPack ? [1745, 1450] : [935],
                    StoneWallPiece.Horizontal => _isFullPack ? [1744, 1451] : [936],
                    StoneWallPiece.Corner => _isFullPack ? [1285, 1454] : [944, 935],
                    _ => _isFullPack ? [1748, 1452] : [937, 935]
                },
                TilePropKind.SnowStoneWall => piece switch
                {
                    StoneWallPiece.Vertical => _isFullPack ? [1281, 1450] : [935],
                    StoneWallPiece.Horizontal => _isFullPack ? [1282, 1451] : [936],
                    StoneWallPiece.Corner => _isFullPack ? [1285, 1454] : [944, 935],
                    _ => _isFullPack ? [1283, 1452] : [937, 935]
                },
                _ => piece switch
                {
                    StoneWallPiece.Vertical => _isFullPack ? [1450, 1294] : [935],
                    StoneWallPiece.Horizontal => _isFullPack ? [1451, 1295] : [936],
                    StoneWallPiece.Corner => _isFullPack ? [1454, 1298] : [944, 935],
                    _ => _isFullPack ? [1452, 1296] : [937, 935]
                }
            };
            foreach (var id in cands)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    _themedWallCache[key] = (w, h, rgba);
                    return (w, h, rgba);
                }
            }
        }

        var fb = WorldTileSupplementSynthesizer.SynthesizePropTile32(TilePropKind.SnowStoneWall);
        _themedWallCache[key] = (32, 32, fb);
        return (32, 32, fb);
    }

    private (int W, int H, byte[] Rgba) GetMountainCliffRgba(bool isVolcanic, bool openEast, bool openSouth)
    {
        var key = (isVolcanic, openEast, openSouth);
        if (_mountainCliffCache.TryGetValue(key, out var cached))
            return cached;

        if (_pack is not null && _isFullPack)
        {
            int[] cands = isVolcanic
                ? (openEast, openSouth) switch
                {
                    (true, true) => [1028, 1029],
                    (true, false) => [1027, 1029],
                    (false, true) => [1026, 1029],
                    _ => [1029, 1026]
                }
                : (openEast, openSouth) switch
                {
                    (true, true) => [4469, 4468],
                    (true, false) => [4471, 4468],
                    (false, true) => [4470, 4468],
                    _ => [4468, 4483]
                };
            foreach (var id in cands)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    _mountainCliffCache[key] = (w, h, rgba);
                    return (w, h, rgba);
                }
            }
        }

        var fb = WorldTileSupplementSynthesizer.SynthesizeGroundTile32(isVolcanic ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock, 0, 0);
        _mountainCliffCache[key] = (32, 32, fb);
        return (32, 32, fb);
    }

    private (int W, int H, byte[] Rgba) GetStoneWallRgba(StoneWallPiece piece) =>
        GetThemedWallRgba(TilePropKind.None, piece);

    private (int W, int H, byte[] Rgba) GetStairsRgba(StairsVisualPiece piece)
    {
        if (_stairsCache.TryGetValue(piece, out var cached))
            return cached;

        if (_pack is not null)
        {
            foreach (var id in GpuSpriteCache.GetStairsItemIdCandidates(piece, _isFullPack))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    _stairsCache[piece] = (w, h, rgba);
                    return (w, h, rgba);
                }
            }
        }

        var fb = WorldTileSupplementSynthesizer.SynthesizeGroundTile32(TerrainTileKind.WoodFloor, 0, 0);
        _stairsCache[piece] = (32, 32, fb);
        return (32, 32, fb);
    }

    private byte[] GetSpecialStructuralTile32(TerrainTileKind kind, int phase)
    {
        if (_pack is not null)
        {
            foreach (var id in GetGroundItemIdCandidates(kind, 0, _isFullPack))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, phase) && w == 32 && h == 32)
                    return rgba;
            }
        }

        var buf = new byte[32 * 32 * 4];
        var p = MasterPalette216.Instance;
        var dark = p.SnapNearest(16, 16, 16);
        if (WorldCoherenceValidator.IsRamp(kind))
        {
            var stepLight = p.SnapNearest(168, 156, 144);
            var stepBase = p.SnapNearest(112, 102, 92);
            for (var s = 0; s < 4; s++)
            {
                var y0 = 4 + (s * 6);
                for (var y = y0; y < y0 + 5; y++)
                    for (var x = 4; x < 28; x++)
                        SetRgba(buf, 32, x, y, y == y0 ? stepLight : (y == y0 + 4 ? dark : stepBase));
            }
        }
        else if (kind == TerrainTileKind.CaveHoleDown)
        {
            for (var y = 7; y < 25; y++)
                for (var x = 6; x < 26; x++)
                    if (((x - 16) * (x - 16)) + ((y - 16) * (y - 16)) <= 84)
                        SetRgba(buf, 32, x, y, dark);
        }
        else if (kind == TerrainTileKind.RopeSpotUp)
        {
            var lightPatch = p.SnapNearest(196, 168, 96);
            for (var y = 9; y < 23; y++)
                for (var x = 9; x < 23; x++)
                    if (((x - 16) * (x - 16)) + ((y - 16) * (y - 16)) <= 42)
                        SetRgba(buf, 32, x, y, lightPatch);
        }
        return buf;
    }

    private (int W, int H, byte[] Rgba) GetPropRgba(TilePropKind prop, int variant, int phase)
    {
        var key = (prop, variant & 7, phase & 3);
        if (_propCache.TryGetValue(key, out var cached))
            return cached;

        // Sprites compostos 2-tiles verticais (cama completa cabeceira+cobertor 2487+2488; barco completo proa+popa 1755+1759!)
        if (_pack is not null && _isFullPack && prop is TilePropKind.IndoorBed or TilePropKind.BoatHull)
        {
            var topId = prop == TilePropKind.IndoorBed ? 2487 : 1755;
            var botId = prop == TilePropKind.IndoorBed ? 2488 : 1759;
            if (_pack.TryComposeItem(topId, out var tw, out var th, out var trgba) &&
                _pack.TryComposeItem(botId, out var bw, out var bh, out var brgba) &&
                tw == 32 && th == 32 && bw == 32 && bh == 32)
            {
                var full = new byte[32 * 64 * 4];
                Buffer.BlockCopy(trgba, 0, full, 0, 32 * 32 * 4);
                Buffer.BlockCopy(brgba, 0, full, 32 * 32 * 4, 32 * 32 * 4);
                _propCache[key] = (32, 64, full);
                return (32, 64, full);
            }
        }

        if (_pack is not null)
        {
            foreach (var id in GetPropItemIdCandidates(prop, key.Item2, _isFullPack))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, key.Item3))
                {
                    _propCache[key] = (w, h, rgba);
                    return (w, h, rgba);
                }
            }
        }

        var synth = WorldTileSupplementSynthesizer.SynthesizePropTile32(prop, key.Item3);
        _propCache[key] = (32, 32, synth);
        return (32, 32, synth);
    }

    private static void SetRgba(byte[] dst, int strideW, int x, int y, Rgb24 c)
    {
        var idx = ((y * strideW) + x) * 4;
        dst[idx] = c.R; dst[idx + 1] = c.G; dst[idx + 2] = c.B; dst[idx + 3] = 255;
    }

    private static void BlitOpaque32(byte[] dst, int dstW, int ox, int oy, byte[] src32)
    {
        for (var y = 0; y < 32; y++)
            Buffer.BlockCopy(src32, y * 32 * 4, dst, (((oy + y) * dstW) + ox) * 4, 32 * 4);
    }

    private static void BlitAlphaSubRect(byte[] dst, int dstW, int dstX, int dstY, byte[] src, int srcW, int srcX, int srcY, int w, int h)
    {
        var dstH = dst.Length / (dstW * 4);
        for (var y = 0; y < h; y++)
        {
            var py = dstY + y;
            if ((uint)py >= (uint)dstH) continue;
            for (var x = 0; x < w; x++)
            {
                var px = dstX + x;
                if ((uint)px >= (uint)dstW) continue;
                var si = (((srcY + y) * srcW) + (srcX + x)) * 4;
                if (src[si + 3] == 0) continue;
                var di = ((py * dstW) + px) * 4;
                dst[di] = src[si];
                dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2];
                dst[di + 3] = 255;
            }
        }
    }

    private static void BlitAlphaAnchoredBottomRight(byte[] dst, int dstW, int dstH, int rightX, int bottomY, int srcW, int srcH, byte[] src)
    {
        var startX = rightX - srcW;
        var startY = bottomY - srcH;
        for (var y = 0; y < srcH; y++)
        {
            var py = startY + y;
            if ((uint)py >= (uint)dstH) continue;
            for (var x = 0; x < srcW; x++)
            {
                var px = startX + x;
                if ((uint)px >= (uint)dstW) continue;
                var si = ((y * srcW) + x) * 4;
                if (src[si + 3] == 0) continue;
                var di = ((py * dstW) + px) * 4;
                dst[di] = src[si];
                dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2];
                dst[di + 3] = 255;
            }
        }
    }

    /// <summary>
    /// Iluminação radial euclidiana contínua por pixel (zero faixas quadradas!) com brilho suave alaranjado de fogo.
    /// </summary>
    private static void ApplySmoothRadialLighting(
        byte[] canvas,
        int canvasW,
        int canvasH,
        float ambient,
        List<(float Px, float Py, float RadiusPx, bool WarmFire)> lights)
    {
        var count = lights.Count;
        for (var y = 0; y < canvasH; y++)
        {
            var row = y * canvasW * 4;
            for (var x = 0; x < canvasW; x++)
            {
                var light = ambient;
                var warm = 0f;

                for (var i = 0; i < count; i++)
                {
                    var (lx, ly, rad, isWarm) = lights[i];
                    var dx = x - lx;
                    var dy = y - ly;
                    var distSq = (dx * dx) + (dy * dy);
                    var radSq = rad * rad;
                    if (distSq >= radSq) continue;

                    var t = 1.0f - (MathF.Sqrt(distSq) / rad);
                    var smooth = t * t * (3.0f - (2.0f * t)); // Hermite smoothstep circular!
                    var contrib = ambient + ((1.0f - ambient) * smooth);
                    if (contrib > light)
                        light = contrib;
                    if (isWarm)
                        warm = Math.Max(warm, smooth * 0.34f);
                }

                var rMult = Math.Clamp(light + (warm * 0.62f), 0.14f, 1.15f);
                var gMult = Math.Clamp(light + (warm * 0.24f), 0.14f, 1.06f);
                var bMult = Math.Clamp((light * 1.04f) - (warm * 0.22f), 0.16f, 1.02f);

                var idx = row + (x * 4);
                canvas[idx] = (byte)Math.Clamp((int)(canvas[idx] * rMult), 0, 255);
                canvas[idx + 1] = (byte)Math.Clamp((int)(canvas[idx + 1] * gMult), 0, 255);
                canvas[idx + 2] = (byte)Math.Clamp((int)(canvas[idx + 2] * bMult), 0, 255);
            }
        }
    }

    private static byte[] ScaleNearestNeighbor(byte[] src, int srcW, int srcH, int factor)
    {
        var dstW = srcW * factor;
        var dstH = srcH * factor;
        var dst = new byte[dstW * dstH * 4];
        for (var y = 0; y < dstH; y++)
        {
            var sy = y / factor;
            for (var x = 0; x < dstW; x++)
            {
                var sx = x / factor;
                var si = ((sy * srcW) + sx) * 4;
                var di = ((y * dstW) + x) * 4;
                dst[di] = src[si];
                dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2];
                dst[di + 3] = src[si + 3];
            }
        }
        return dst;
    }

    private static void DrawMacroLine(byte[] rgba, int size, int x0, int y0, int x1, int y1, byte r, byte g, byte b)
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

    private static void DrawMacroCircle(byte[] rgba, int size, int cx, int cy, int rad, byte r, byte g, byte b)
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

    private static void DrawMacroHeatBlob(byte[] rgba, int size, int cx, int cy, int rad)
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
