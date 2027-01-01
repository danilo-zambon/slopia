using System.IO.Compression;
using System.Text;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

/// <summary>
/// Sintetizador determinístico de folhas de sprites suplementares 32×32 (PNG sem compressão destrutiva,
/// 100% dentro da MasterPalette216, luz NW ~45° estilo PixelArt/Tibia clássico, 0 anti-serrilhado):
/// - Gera as 12 peças direcionais de autotile (N, E, S, W, CNW, CNE, CSE, CSW, DNW, DNE, DSE, DSW)
///   com margens orgânicas irregulares (e 4 quadros sincronizados para transições sobre água/lava);
/// - Gera animações faltantes no fallback (cachoeira 4f, fogueira 4f, poste com chama 4f, juncos ao vento 4f, armadilhas 4f)
///   e marcadores de exploração (rampa 4 direções, monte de pá, ponto de corda, barco, marco monumental).
/// </summary>
public static class WorldTileSupplementSynthesizer
{
    public const int TileSize = 32;

    // Ordem fixa das 12 colunas na folha de autotile (384×32 por linha estática ou 384×128 para 4 quadros animados)
    public static readonly BorderPieceFlags[] Ordered12Pieces =
    [
        BorderPieceFlags.North,
        BorderPieceFlags.East,
        BorderPieceFlags.South,
        BorderPieceFlags.West,
        BorderPieceFlags.ConvexNW,
        BorderPieceFlags.ConvexNE,
        BorderPieceFlags.ConvexSE,
        BorderPieceFlags.ConvexSW,
        BorderPieceFlags.ConcaveNW,
        BorderPieceFlags.ConcaveNE,
        BorderPieceFlags.ConcaveSE,
        BorderPieceFlags.ConcaveSW
    ];

    public static (Rgb24 Base, Rgb24 Light, Rgb24 Dark, Rgb24 EdgeTrim) GetTerrainMaterialPalette(TerrainTileKind terrain)
    {
        var p = MasterPalette216.Instance;
        return terrain switch
        {
            TerrainTileKind.Grass => (p.SnapNearest(46, 98, 36), p.SnapNearest(84, 144, 56), p.SnapNearest(24, 60, 18), p.SnapNearest(96, 144, 56)),
            TerrainTileKind.DarkGrass => (p.SnapNearest(30, 74, 28), p.SnapNearest(56, 96, 46), p.SnapNearest(16, 48, 16), p.SnapNearest(56, 96, 36)),
            TerrainTileKind.JungleGrass => (p.SnapNearest(24, 108, 44), p.SnapNearest(56, 144, 56), p.SnapNearest(16, 56, 24), p.SnapNearest(56, 144, 56)),
            TerrainTileKind.Sand => (p.SnapNearest(196, 168, 96), p.SnapNearest(244, 212, 144), p.SnapNearest(144, 112, 56), p.SnapNearest(196, 144, 96)),
            TerrainTileKind.Dirt or TerrainTileKind.CaveFloor => (p.SnapNearest(104, 68, 40), p.SnapNearest(144, 96, 56), p.SnapNearest(56, 38, 18), p.SnapNearest(96, 56, 36)),
            TerrainTileKind.SwampMud => (p.SnapNearest(64, 62, 34), p.SnapNearest(96, 96, 56), p.SnapNearest(36, 36, 16), p.SnapNearest(56, 56, 24)),
            TerrainTileKind.DeadEarth => (p.SnapNearest(92, 74, 58), p.SnapNearest(144, 96, 96), p.SnapNearest(56, 40, 28), p.SnapNearest(56, 56, 56)),
            TerrainTileKind.AshGround => (p.SnapNearest(72, 70, 74), p.SnapNearest(96, 96, 96), p.SnapNearest(42, 40, 44), p.SnapNearest(56, 56, 56)),
            TerrainTileKind.Snow => (p.SnapNearest(224, 232, 244), p.SnapNearest(244, 244, 244), p.SnapNearest(144, 168, 196), p.SnapNearest(196, 196, 244)),
            TerrainTileKind.Ice => (p.SnapNearest(144, 196, 244), p.SnapNearest(196, 244, 244), p.SnapNearest(96, 144, 196), p.SnapNearest(196, 244, 244)),
            TerrainTileKind.Road or TerrainTileKind.CobbleRoad => (p.SnapNearest(128, 118, 104), p.SnapNearest(168, 156, 144), p.SnapNearest(78, 72, 62), p.SnapNearest(96, 96, 96)),
            TerrainTileKind.MountainRock => (p.SnapNearest(96, 94, 92), p.SnapNearest(144, 144, 144), p.SnapNearest(56, 56, 56), p.SnapNearest(56, 56, 56)),
            TerrainTileKind.VolcanicRock => (p.SnapNearest(56, 44, 44), p.SnapNearest(96, 56, 56), p.SnapNearest(24, 16, 16), p.SnapNearest(196, 96, 36)),
            TerrainTileKind.TownStone or TerrainTileKind.DungeonFloor => (p.SnapNearest(124, 124, 128), p.SnapNearest(168, 168, 168), p.SnapNearest(68, 68, 74), p.SnapNearest(96, 96, 96)),
            TerrainTileKind.WoodFloor or TerrainTileKind.BridgeWood => (p.SnapNearest(132, 84, 44), p.SnapNearest(168, 112, 56), p.SnapNearest(82, 48, 22), p.SnapNearest(56, 36, 16)),
            TerrainTileKind.BridgeStone => (p.SnapNearest(138, 138, 142), p.SnapNearest(196, 196, 196), p.SnapNearest(76, 76, 82), p.SnapNearest(56, 56, 56)),
            TerrainTileKind.SwampWater => (p.SnapNearest(20, 62, 48), p.SnapNearest(64, 144, 86), p.SnapNearest(12, 34, 28), p.SnapNearest(112, 196, 96)),
            TerrainTileKind.Lava => (p.SnapNearest(218, 76, 20), p.SnapNearest(244, 144, 36), p.SnapNearest(144, 36, 16), p.SnapNearest(244, 196, 56)),
            _ => (p.SnapNearest(36, 96, 164), p.SnapNearest(96, 144, 196), p.SnapNearest(16, 56, 112), p.SnapNearest(144, 196, 244))
        };
    }

    /// <summary>
    /// Sintetiza uma folha RGBA 384×(32*frames) com as 12 peças orgânicas de autotile para um terreno invasor.
    /// </summary>
    public static (int Width, int Height, byte[] Rgba) SynthesizeAutotile12Sheet(TerrainTileKind invader, int frames = 1)
    {
        frames = Math.Clamp(frames, 1, 4);
        var width = Ordered12Pieces.Length * TileSize;
        var height = frames * TileSize;
        var rgba = new byte[width * height * 4];
        var (baseCol, lightCol, darkCol, trimCol) = GetTerrainMaterialPalette(invader);
        var seed = (int)invader * 7919 + 17;

        for (var f = 0; f < frames; f++)
        {
            for (var pIdx = 0; pIdx < Ordered12Pieces.Length; pIdx++)
            {
                var piece = Ordered12Pieces[pIdx];
                var ox = pIdx * TileSize;
                var oy = f * TileSize;

                for (var y = 0; y < TileSize; y++)
                {
                    for (var x = 0; x < TileSize; x++)
                    {
                        if (!EvaluateOrganicBorderMask(piece, x, y, seed, f, out var isEdgeTrim, out var isNwHighlight, out var isSeShadow))
                            continue;

                        var c = isEdgeTrim
                            ? trimCol
                            : isNwHighlight
                                ? lightCol
                                : isSeShadow
                                    ? darkCol
                                    : PickGrainTone(baseCol, lightCol, darkCol, x, y, seed + f * 13);

                        SetPixel(rgba, width, ox + x, oy + y, c);
                    }
                }
            }
        }

        return (width, height, rgba);
    }

    /// <summary>
    /// Sintetiza um piso base 32×32 orgânico (com suporte a 16 variações 0..15 e 4 quadros de animação líquida)
    /// usado quando o terreno novo não existe no pacote fallback ou para texturas complementares.
    /// </summary>
    public static byte[] SynthesizeGroundTile32(TerrainTileKind terrain, int variant0To15, int animPhase0To3)
    {
        var rgba = new byte[TileSize * TileSize * 4];
        var (baseCol, lightCol, darkCol, trimCol) = GetTerrainMaterialPalette(terrain);
        var isFluid = terrain is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;
        var seed = ((int)terrain * 3571) + (variant0To15 * 193);

        for (var y = 0; y < TileSize; y++)
        {
            for (var x = 0; x < TileSize; x++)
            {
                Rgb24 c;
                if (terrain == TerrainTileKind.Waterfall)
                {
                    // Queda d'água vertical animada em sincronia para baixo com espuma clara!
                    var flowY = (y - (animPhase0To3 * 8)) & 31;
                    var streak = ((x * 7 + flowY) % 11);
                    c = streak < 2 ? MasterPalette216.Instance.SnapNearest(244, 244, 244)
                        : streak < 5 ? lightCol
                        : streak < 9 ? baseCol : darkCol;
                }
                else if (terrain == TerrainTileKind.SwampWater)
                {
                    // Água profunda e borbulhante de pântano (escura/líquida com ondas e bolhas animadas — impossível confundir com chão!)
                    var wave = Math.Sin((((x * 1.1) + (y * 1.9) + (animPhase0To3 * 8)) * Math.PI * 2.0) / 32.0)
                             + 0.4 * Math.Cos((((x * 1.8) - y + (animPhase0To3 * 8)) * Math.PI * 2.0) / 32.0);
                    var bx = (10 + (variant0To15 * 7) + (animPhase0To3 * 3)) & 31;
                    var by = (12 + (variant0To15 * 11) - (animPhase0To3 * 4)) & 31;
                    var distSq = ((x - bx) * (x - bx)) + ((y - by) * (y - by));
                    if (distSq <= 2)
                        c = trimCol;
                    else if (distSq <= 6)
                        c = lightCol;
                    else
                        c = wave > 0.65 ? lightCol : (wave < -0.45 ? darkCol : baseCol);
                }
                else if (isFluid)
                {
                    // Ondas suaves e orgânicas sincronizadas em 32x32 (sem padrão pontilhado!)
                    var wave = Math.Sin((((x * 1.0) + (y * 2.0) + (animPhase0To3 * 8)) * Math.PI * 2.0) / 32.0)
                             + 0.35 * Math.Cos((((x * 2.0) - y + (animPhase0To3 * 8)) * Math.PI * 2.0) / 32.0);
                    c = terrain == TerrainTileKind.Lava
                        ? (wave > 0.90 ? trimCol : (wave > 0.25 ? lightCol : (wave < -0.55 ? darkCol : baseCol)))
                        : (wave > 0.55 ? lightCol : (wave < -0.55 ? darkCol : baseCol));
                }
                else if (terrain is TerrainTileKind.CobbleRoad or TerrainTileKind.TownStone or TerrainTileKind.BridgeStone)
                {
                    // Calçamento irregular de pedras sem linhas retas contínuas
                    var brickRow = y / 8;
                    var bx = (x + ((brickRow & 1) * 8) + (variant0To15 & 3)) & 15;
                    var by = y & 7;
                    var mortar = bx == 0 || by == 0;
                    c = mortar ? darkCol : ((bx == 1 || by == 1) ? lightCol : PickGrainTone(baseCol, lightCol, darkCol, x, y, seed));
                }
                else if (terrain is TerrainTileKind.BridgeWood or TerrainTileKind.WoodFloor)
                {
                    var plank = y & 7;
                    c = plank == 0 ? darkCol : (plank == 1 ? lightCol : PickGrainTone(baseCol, lightCol, darkCol, x, y, seed));
                }
                else
                {
                    c = PickGrainTone(baseCol, lightCol, darkCol, x, y, seed);
                    // Pequenos tufos/pedrinhas esparsos variados por variant0To15
                    var detailHash = Hash2D(x, y, seed + 911) & 127;
                    if (detailHash == 0)
                        c = trimCol;
                }

                SetPixel(rgba, TileSize, x, y, c);
            }
        }

        return rgba;
    }

    /// <summary>
    /// Sintetiza sprites 32×32 (com quadros animados quando aplicável) para objetos causais,
    /// pistas de segredos, armadilhas sinalizadas, fogueiras, postes com chama e juncos ao vento.
    /// </summary>
    public static byte[] SynthesizePropTile32(TilePropKind prop, int animPhase = 0)
    {
        var rgba = new byte[TileSize * TileSize * 4];
        var p = MasterPalette216.Instance;
        var outline = p.SnapNearest(16, 16, 16);
        var ph = animPhase & 3;

        switch (prop)
        {
            case TilePropKind.CampfireLit:
            case TilePropKind.CampfireUnlit:
            {
                var wood = p.SnapNearest(112, 64, 32);
                var ash = p.SnapNearest(72, 72, 72);
                DrawDisc(rgba, 16, 22, 8, ash, outline);
                DrawLine(rgba, 9, 24, 23, 19, 2, wood);
                DrawLine(rgba, 9, 19, 23, 24, 2, wood);
                if (prop == TilePropKind.CampfireLit)
                {
                    var flameOuter = p.SnapNearest(244, 96, 16);
                    var flameInner = p.SnapNearest(244, 212, 56);
                    var tipShift = (ph % 2 == 0) ? -1 : 1;
                    var hBoost = (ph == 1 || ph == 3) ? 2 : 0;
                    DrawTriangleFlame(rgba, 16 + tipShift, 8 - hBoost, 16, 22, 6, flameOuter, flameInner);
                }
                break;
            }

            case TilePropKind.WallTorch:
            case TilePropKind.FlameLamppost:
            {
                var iron = p.SnapNearest(56, 56, 56);
                var postTopY = prop == TilePropKind.FlameLamppost ? 7 : 13;
                DrawRect(rgba, 14, postTopY + 4, 4, 29 - (postTopY + 4), iron, outline);
                DrawDisc(rgba, 16, postTopY + 3, 4, p.SnapNearest(96, 96, 96), outline);
                var shift = (ph & 1) == 0 ? 0 : 1;
                DrawTriangleFlame(rgba, 16 + shift, postTopY - 4 - (ph >> 1), 16, postTopY + 3, 4, p.SnapNearest(244, 96, 16), p.SnapNearest(244, 244, 96));
                break;
            }

            case TilePropKind.SwayingReeds:
            case TilePropKind.Bush:
            {
                var sway = ph switch { 1 => 1, 3 => -1, _ => 0 };
                var leaf = p.SnapNearest(56, 144, 56);
                var darkLeaf = p.SnapNearest(16, 96, 36);
                if (prop == TilePropKind.SwayingReeds)
                {
                    int[] stalks = [9, 13, 17, 21, 24];
                    for (var i = 0; i < stalks.Length; i++)
                    {
                        var sx = stalks[i];
                        var topY = 7 + ((i * 3) % 6);
                        DrawLine(rgba, sx, 28, sx + sway, topY, 1, i % 2 == 0 ? leaf : darkLeaf);
                        DrawRect(rgba, sx + sway - 1, topY, 2, 4, p.SnapNearest(144, 96, 56), outline);
                    }
                }
                else
                {
                    DrawDisc(rgba, 16 + sway, 19, 9, darkLeaf, outline);
                    DrawDisc(rgba, 14 + sway, 17, 6, leaf, leaf);
                }
                break;
            }

            case TilePropKind.TalusRocks:
            case TilePropKind.Boulder:
            {
                var rBase = p.SnapNearest(96, 96, 96);
                var rLight = p.SnapNearest(144, 144, 144);
                if (prop == TilePropKind.Boulder)
                {
                    DrawDisc(rgba, 16, 18, 10, rBase, outline);
                    DrawDisc(rgba, 13, 15, 5, rLight, rLight);
                }
                else
                {
                    DrawDisc(rgba, 11, 21, 5, rBase, outline);
                    DrawDisc(rgba, 20, 23, 4, rLight, outline);
                    DrawDisc(rgba, 16, 15, 4, rBase, outline);
                }
                break;
            }

            case TilePropKind.BonePile:
            case TilePropKind.SkullTotem:
            {
                var bone = p.SnapNearest(244, 244, 196);
                var boneShade = p.SnapNearest(196, 196, 144);
                if (prop == TilePropKind.SkullTotem)
                {
                    DrawRect(rgba, 14, 10, 4, 20, p.SnapNearest(96, 56, 16), outline);
                    DrawDisc(rgba, 16, 10, 5, bone, outline);
                    SetPixel(rgba, TileSize, 14, 10, outline);
                    SetPixel(rgba, TileSize, 18, 10, outline);
                }
                else
                {
                    DrawLine(rgba, 8, 23, 24, 17, 2, boneShade);
                    DrawLine(rgba, 9, 16, 23, 24, 2, bone);
                    DrawDisc(rgba, 16, 19, 4, bone, outline);
                }
                break;
            }

            case TilePropKind.ShovelMound:
            {
                // Pista clara para Pá: monte de terra fofa cercado de pedrinhas
                DrawDisc(rgba, 16, 19, 9, p.SnapNearest(144, 96, 56), outline);
                DrawDisc(rgba, 14, 17, 5, p.SnapNearest(196, 144, 96), p.SnapNearest(196, 144, 96));
                DrawDisc(rgba, 8, 22, 2, p.SnapNearest(144, 144, 144), outline);
                DrawDisc(rgba, 24, 21, 2, p.SnapNearest(144, 144, 144), outline);
                break;
            }

            case TilePropKind.CrackedTrapWarning:
            case TilePropKind.SpikeTrapAnimated:
            case TilePropKind.FireVentTrapAnimated:
            {
                // Armadilhas SEMPRE têm fendas/entalhes visíveis no chão!
                DrawLine(rgba, 7, 10, 24, 23, 1, outline);
                DrawLine(rgba, 23, 9, 9, 24, 1, outline);
                DrawDisc(rgba, 16, 16, 5, p.SnapNearest(56, 56, 56), outline);
                if (prop == TilePropKind.SpikeTrapAnimated && ph >= 2)
                {
                    var steel = p.SnapNearest(196, 196, 244);
                    DrawTriangleFlame(rgba, 12, 8, 12, 20, 2, steel, steel);
                    DrawTriangleFlame(rgba, 20, 8, 20, 20, 2, steel, steel);
                    DrawTriangleFlame(rgba, 16, 6, 16, 18, 2, steel, steel);
                }
                else if (prop == TilePropKind.FireVentTrapAnimated && ph >= 1)
                {
                    DrawTriangleFlame(rgba, 16, 6 + (ph & 1), 16, 20, 5, p.SnapNearest(244, 96, 16), p.SnapNearest(244, 244, 96));
                }
                break;
            }

            case TilePropKind.LeverOff:
            case TilePropKind.LeverOn:
            {
                DrawDisc(rgba, 16, 23, 6, p.SnapNearest(96, 96, 96), outline);
                var topX = prop == TilePropKind.LeverOn ? 23 : 9;
                DrawLine(rgba, 16, 22, topX, 9, 2, p.SnapNearest(144, 96, 56));
                DrawDisc(rgba, topX, 9, 3, prop == TilePropKind.LeverOn ? p.SnapNearest(96, 244, 96) : p.SnapNearest(244, 96, 56), outline);
                break;
            }

            case TilePropKind.TreasureChest:
            case TilePropKind.DepotLocker:
            {
                var boxCol = prop == TilePropKind.TreasureChest ? p.SnapNearest(144, 96, 16) : p.SnapNearest(96, 96, 144);
                var goldTrim = p.SnapNearest(244, 196, 56);
                DrawRect(rgba, 6, 11, 20, 15, boxCol, outline);
                DrawRect(rgba, 6, 16, 20, 2, goldTrim, outline);
                DrawRect(rgba, 14, 15, 4, 4, goldTrim, outline);
                break;
            }

            case TilePropKind.Signpost:
            case TilePropKind.Milestone:
            {
                if (prop == TilePropKind.Signpost)
                {
                    DrawRect(rgba, 14, 12, 4, 17, p.SnapNearest(96, 56, 16), outline);
                    DrawRect(rgba, 6, 7, 20, 9, p.SnapNearest(144, 96, 56), outline);
                }
                else
                {
                    DrawRect(rgba, 10, 10, 12, 18, p.SnapNearest(144, 144, 144), outline);
                }
                break;
            }

            case TilePropKind.DungeonShortcutPortal:
            {
                var cyan = p.SnapNearest(56, 196, 244);
                var core = p.SnapNearest(196, 244, 244);
                DrawDisc(rgba, 16, 16, 10 + (ph & 1), cyan, outline);
                DrawDisc(rgba, 16, 16, 5, core, cyan);
                break;
            }

            case TilePropKind.BoatHull:
            {
                DrawRect(rgba, 4, 10, 24, 13, p.SnapNearest(144, 96, 56), outline);
                DrawRect(rgba, 15, 3, 2, 14, p.SnapNearest(96, 56, 16), outline);
                DrawTriangleFlame(rgba, 24, 8, 16, 14, 5, p.SnapNearest(244, 244, 244), p.SnapNearest(196, 196, 196));
                break;
            }

            case TilePropKind.LandmarkMonument:
            {
                DrawRect(rgba, 7, 22, 18, 7, p.SnapNearest(96, 96, 96), outline);
                DrawRect(rgba, 11, 5, 10, 18, p.SnapNearest(144, 144, 196), outline);
                DrawDisc(rgba, 16, 9, 3, p.SnapNearest(244, 196, 56), outline);
                break;
            }

            case TilePropKind.Waystone:
            {
                // Obelisco rúnico de pedra com cristal/runas pulsantes em ciano e ouro (MasterPalette216)
                var stoneDark = p.SnapNearest(68, 72, 82);
                var stoneMid = p.SnapNearest(116, 122, 134);
                var stoneHi = p.SnapNearest(168, 174, 188);
                var runeGlow = (ph & 1) == 0 ? p.SnapNearest(56, 224, 244) : p.SnapNearest(144, 244, 244);
                var goldTrim = p.SnapNearest(244, 196, 56);
                DrawRect(rgba, 6, 24, 20, 6, stoneDark, outline);     // Pedestal largo
                DrawRect(rgba, 9, 8, 14, 17, stoneMid, outline);     // Corpo do obelisco
                DrawRect(rgba, 11, 3, 10, 6, stoneHi, outline);      // Topo afilado
                DrawRect(rgba, 14, 10, 4, 11, runeGlow, stoneDark);  // Veio rúnico brilhante
                DrawRect(rgba, 13, 6, 6, 2, goldTrim, outline);      // Coroa dourada
                break;
            }

            default:
            {
                // Árvores / paredes temáticas / objetos genéricos
                var col = prop switch
                {
                    TilePropKind.SnowPineTree or TilePropKind.SnowStoneWall => p.SnapNearest(196, 244, 244),
                    TilePropKind.JungleTree or TilePropKind.PalmTree => p.SnapNearest(16, 144, 56),
                    TilePropKind.DeadTree => p.SnapNearest(96, 56, 36),
                    TilePropKind.SwampTree => p.SnapNearest(56, 96, 36),
                    TilePropKind.Cactus => p.SnapNearest(56, 196, 56),
                    TilePropKind.SandstoneWall => p.SnapNearest(196, 144, 96),
                    TilePropKind.WoodWall or TilePropKind.WoodFence or TilePropKind.Crate or TilePropKind.Barrel or TilePropKind.IndoorTable => p.SnapNearest(144, 96, 56),
                    _ => p.SnapNearest(36, 96, 36)
                };
                if (prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall or TilePropKind.RoofTile)
                    DrawRect(rgba, 1, 1, 30, 30, col, outline);
                else
                {
                    DrawRect(rgba, 13, 18, 6, 11, p.SnapNearest(96, 56, 16), outline);
                    DrawDisc(rgba, 16, 13, 10, col, outline);
                }
                break;
            }
        }

        return rgba;
    }

    /// <summary>
    /// Gera e salva em disco (data/sprites/world_supplements/*.png) os arquivos PNG suplementares validados
    /// pelo ArtStyleValidator, retornando as entradas de proveniência correspondentes.
    /// </summary>
    public static IReadOnlyList<ArtProvenanceEntry> EnsureSupplementPngAssetsOnDisk(string supplementDirectory)
    {
        Directory.CreateDirectory(supplementDirectory);
        var entries = new List<ArtProvenanceEntry>();
        var palette = MasterPalette216.Instance;

        (string FileName, TerrainTileKind Terrain, int Frames)[] borderSheets =
        [
            ("autotile_grass_12.png", TerrainTileKind.Grass, 1),
            ("autotile_dark_grass_12.png", TerrainTileKind.DarkGrass, 1),
            ("autotile_jungle_12.png", TerrainTileKind.JungleGrass, 1),
            ("autotile_sand_12.png", TerrainTileKind.Sand, 1),
            ("autotile_dirt_12.png", TerrainTileKind.Dirt, 1),
            ("autotile_swamp_mud_12.png", TerrainTileKind.SwampMud, 1),
            ("autotile_dead_earth_12.png", TerrainTileKind.DeadEarth, 1),
            ("autotile_ash_12.png", TerrainTileKind.AshGround, 1),
            ("autotile_cobble_road_12.png", TerrainTileKind.CobbleRoad, 1),
            ("autotile_mountain_rock_12.png", TerrainTileKind.MountainRock, 1),
            ("autotile_volcanic_rock_12.png", TerrainTileKind.VolcanicRock, 1),
            ("autotile_snow_12.png", TerrainTileKind.Snow, 1),
            ("autotile_swamp_water_12_4f.png", TerrainTileKind.SwampWater, 4),
            ("autotile_lava_12_4f.png", TerrainTileKind.Lava, 4)
        ];

        foreach (var (fileName, terrain, frames) in borderSheets)
        {
            var (w, h, rgba) = SynthesizeAutotile12Sheet(terrain, frames);
            var report = ArtStyleValidator.ValidateSpriteRgba(fileName, w, h, rgba, palette);
            if (!report.Passed)
                throw new InvalidOperationException($"Falha na validação de estilo do suplemento '{fileName}': {string.Join("; ", report.Errors)}");

            var fullPath = Path.Combine(supplementDirectory, fileName);
            WriteUncompressedPngRgba(fullPath, w, h, rgba);
            entries.Add(new ArtProvenanceEntry(
                $"data/sprites/world_supplements/{fileName}",
                "WorldAutotileSupplement",
                w,
                h,
                "Slopia WorldTileSupplementSynthesizer (MasterPalette216)",
                $"Folha de 12 bordas orgânicas de autotile ({terrain}, {frames} quadro(s), luz NW ~45°)",
                "Original Slopia Code/Art",
                "Approved"));
        }

        // Folha 128×192 (4 quadros × 6 linhas de animações ambientais: cachoeira, fogueira, poste chama, juncos, armadilha espinhos, fenda de fogo)
        TilePropKind[] animProps =
        [
            TilePropKind.CampfireLit,
            TilePropKind.FlameLamppost,
            TilePropKind.SwayingReeds,
            TilePropKind.SpikeTrapAnimated,
            TilePropKind.FireVentTrapAnimated
        ];
        const int animW = 4 * TileSize;
        var animH = (animProps.Length + 1) * TileSize;
        var animSheet = new byte[animW * animH * 4];
        for (var f = 0; f < 4; f++)
        {
            var wf = SynthesizeGroundTile32(TerrainTileKind.Waterfall, 0, f);
            BlitTile32(animSheet, animW, f * TileSize, 0, wf);
            for (var r = 0; r < animProps.Length; r++)
            {
                var pr = SynthesizePropTile32(animProps[r], f);
                BlitTile32(animSheet, animW, f * TileSize, (r + 1) * TileSize, pr);
            }
        }

        var animReport = ArtStyleValidator.ValidateSpriteRgba("world_animated_props_4f.png", animW, animH, animSheet, palette);
        if (!animReport.Passed)
            throw new InvalidOperationException($"Falha na validação de world_animated_props_4f.png: {string.Join("; ", animReport.Errors)}");

        WriteUncompressedPngRgba(Path.Combine(supplementDirectory, "world_animated_props_4f.png"), animW, animH, animSheet);
        entries.Add(new ArtProvenanceEntry(
            "data/sprites/world_supplements/world_animated_props_4f.png",
            "WorldAnimatedPropsSupplement",
            animW,
            animH,
            "Slopia WorldTileSupplementSynthesizer (MasterPalette216)",
            "Folha 4 quadros de cachoeira, fogueira, poste com chama, juncos ao vento e armadilhas sinalizadas",
            "Original Slopia Code/Art",
            "Approved"));

        return entries;
    }

    private static bool EvaluateOrganicBorderMask(
        BorderPieceFlags piece,
        int x,
        int y,
        int seed,
        int animPhase,
        out bool isEdgeTrim,
        out bool isNwHighlight,
        out bool isSeShadow)
    {
        isEdgeTrim = false;
        isNwHighlight = false;
        isSeShadow = false;

        // Ondulação orgânica periódica em 32px (garante encaixe contínuo nas extremidades 0 e 31 entre tiles vizinhos!)
        static int WavyDepth(int t, int s, int ph)
        {
            var rad1 = ((t + (ph * 8)) * Math.PI * 2.0) / 32.0;
            var rad2 = ((t * 2 + (s & 15)) * Math.PI * 2.0) / 32.0;
            var rad3 = ((t * 3 + ((s >> 4) & 15)) * Math.PI * 2.0) / 32.0;
            var v = 7.2 + (2.1 * Math.Sin(rad1)) + (1.3 * Math.Cos(rad2)) + (0.8 * Math.Sin(rad3));
            return Math.Clamp((int)Math.Round(v), 4, 12);
        }

        int dist, limit;
        switch (piece)
        {
            case BorderPieceFlags.North:
                dist = y;
                limit = WavyDepth(x, seed + 11, animPhase);
                if (dist >= limit) return false;
                isEdgeTrim = dist == limit - 1;
                isSeShadow = dist == limit - 2;
                return true;

            case BorderPieceFlags.South:
                dist = (TileSize - 1) - y;
                limit = WavyDepth(x, seed + 23, animPhase);
                if (dist >= limit) return false;
                isEdgeTrim = dist == limit - 1;
                isNwHighlight = dist == limit - 2;
                return true;

            case BorderPieceFlags.West:
                dist = x;
                limit = WavyDepth(y, seed + 37, animPhase);
                if (dist >= limit) return false;
                isEdgeTrim = dist == limit - 1;
                isSeShadow = dist == limit - 2;
                return true;

            case BorderPieceFlags.East:
                dist = (TileSize - 1) - x;
                limit = WavyDepth(y, seed + 53, animPhase);
                if (dist >= limit) return false;
                isEdgeTrim = dist == limit - 1;
                isNwHighlight = dist == limit - 2;
                return true;

            case BorderPieceFlags.ConvexNW:
            case BorderPieceFlags.ConvexNE:
            case BorderPieceFlags.ConvexSE:
            case BorderPieceFlags.ConvexSW:
            {
                var cx = piece is BorderPieceFlags.ConvexNW or BorderPieceFlags.ConvexSW ? 0 : TileSize - 1;
                var cy = piece is BorderPieceFlags.ConvexNW or BorderPieceFlags.ConvexNE ? 0 : TileSize - 1;
                var dx = x - cx;
                var dy = y - cy;
                var r = Math.Sqrt((dx * dx) + (dy * dy));
                var radLim = 7.5 + (1.1 * Math.Sin((dx + dy + animPhase * 3) * 0.6));
                if (r >= radLim) return false;
                isEdgeTrim = r >= radLim - 1.2;
                isSeShadow = cx == 0 && cy == 0 && r >= radLim - 2.2 && !isEdgeTrim;
                isNwHighlight = cx > 0 && cy > 0 && r >= radLim - 2.2 && !isEdgeTrim;
                return true;
            }

            case BorderPieceFlags.ConcaveNW:
            case BorderPieceFlags.ConcaveNE:
            case BorderPieceFlags.ConcaveSE:
            case BorderPieceFlags.ConcaveSW:
            {
                // Filete côncavo arredondado que une suavemente dois lados cardinais adjacentes
                var cx = piece is BorderPieceFlags.ConcaveNW or BorderPieceFlags.ConcaveSW ? 0 : TileSize - 1;
                var cy = piece is BorderPieceFlags.ConcaveNW or BorderPieceFlags.ConcaveNE ? 0 : TileSize - 1;
                var dx = Math.Abs(x - cx);
                var dy = Math.Abs(y - cy);
                if (dx > 15 || dy > 15) return false;
                var r = Math.Sqrt((dx * dx) + (dy * dy));
                var radLim = 13.8 + (1.0 * Math.Cos((dx - dy + animPhase * 2) * 0.5));
                if (r >= radLim) return false;
                isEdgeTrim = r >= radLim - 1.1;
                return true;
            }

            default:
                return false;
        }
    }

    private static Rgb24 PickGrainTone(Rgb24 baseCol, Rgb24 lightCol, Rgb24 darkCol, int x, int y, int seed)
    {
        var h = Hash2D(x, y, seed) & 15;
        return h switch
        {
            0 or 1 => lightCol,
            2 or 3 => darkCol,
            _ => baseCol
        };
    }

    private static int Hash2D(int x, int y, int seed)
    {
        unchecked
        {
            var n = (x * 374761393) + (y * 668265263) + (seed * 1442695041);
            n = (n ^ (n >> 13)) * 1274126177;
            return n ^ (n >> 16);
        }
    }

    private static void SetPixel(byte[] rgba, int strideW, int x, int y, Rgb24 c)
    {
        if ((uint)x >= (uint)strideW) return;
        var totalH = rgba.Length / (strideW * 4);
        if ((uint)y >= (uint)totalH) return;
        var idx = ((y * strideW) + x) * 4;
        rgba[idx] = c.R;
        rgba[idx + 1] = c.G;
        rgba[idx + 2] = c.B;
        rgba[idx + 3] = 255;
    }

    private static void BlitTile32(byte[] dst, int dstW, int ox, int oy, byte[] src32)
    {
        for (var y = 0; y < TileSize; y++)
        {
            Buffer.BlockCopy(src32, y * TileSize * 4, dst, (((oy + y) * dstW) + ox) * 4, TileSize * 4);
        }
    }

    private static void DrawRect(byte[] rgba, int rx, int ry, int rw, int rh, Rgb24 fill, Rgb24 outline)
    {
        for (var y = ry; y < ry + rh; y++)
        {
            for (var x = rx; x < rx + rw; x++)
            {
                var border = x == rx || x == rx + rw - 1 || y == ry || y == ry + rh - 1;
                SetPixel(rgba, TileSize, x, y, border ? outline : fill);
            }
        }
    }

    private static void DrawDisc(byte[] rgba, int cx, int cy, int r, Rgb24 fill, Rgb24 outline)
    {
        var rSq = r * r;
        var innerSq = Math.Max(0, (r - 1) * (r - 1));
        for (var y = cy - r; y <= cy + r; y++)
        {
            for (var x = cx - r; x <= cx + r; x++)
            {
                var dSq = ((x - cx) * (x - cx)) + ((y - cy) * (y - cy));
                if (dSq > rSq) continue;
                SetPixel(rgba, TileSize, x, y, dSq >= innerSq ? outline : fill);
            }
        }
    }

    private static void DrawLine(byte[] rgba, int x0, int y0, int x1, int y1, int halfThick, Rgb24 col)
    {
        var steps = Math.Max(1, Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)));
        for (var i = 0; i <= steps; i++)
        {
            var px = x0 + (int)Math.Round((x1 - x0) * (i / (double)steps));
            var py = y0 + (int)Math.Round((y1 - y0) * (i / (double)steps));
            for (var dy = -halfThick; dy <= halfThick; dy++)
                for (var dx = -halfThick; dx <= halfThick; dx++)
                    SetPixel(rgba, TileSize, px + dx, py + dy, col);
        }
    }

    private static void DrawTriangleFlame(byte[] rgba, int tipX, int tipY, int baseX, int baseY, int baseRadius, Rgb24 outer, Rgb24 inner)
    {
        var minY = Math.Min(tipY, baseY);
        var maxY = Math.Max(tipY, baseY);
        var spanY = Math.Max(1, maxY - minY);
        for (var y = minY; y <= maxY; y++)
        {
            var t = (y - minY) / (double)spanY;
            var cx = (int)Math.Round(tipX + ((baseX - tipX) * t));
            var halfW = Math.Max(1, (int)Math.Round(baseRadius * t));
            for (var x = cx - halfW; x <= cx + halfW; x++)
            {
                var isCore = Math.Abs(x - cx) <= Math.Max(0, halfW - 2) && t > 0.35;
                SetPixel(rgba, TileSize, x, y, isCore ? inner : outer);
            }
        }
    }

    /// <summary>
    /// Codificador PNG RGBA 32-bit padrão RFC 2083 puro em C# (sem dependências nativas externas).
    /// </summary>
    public static void WriteUncompressedPngRgba(string path, int width, int height, ReadOnlySpan<byte> rgba)
    {
        using var fs = File.Create(path);
        fs.Write([137, 80, 78, 71, 13, 10, 26, 10]); // PNG Signature

        Span<byte> ihdr = stackalloc byte[13];
        WriteBigEndianInt32(ihdr[..4], width);
        WriteBigEndianInt32(ihdr.Slice(4, 4), height);
        ihdr[8] = 8;  // Bit depth 8
        ihdr[9] = 6;  // RGBA
        ihdr[10] = 0; // Compression
        ihdr[11] = 0; // Filter
        ihdr[12] = 0; // Interlace
        WritePngChunk(fs, "IHDR", ihdr);

        using var rawMs = new MemoryStream();
        using (var zlib = new ZLibStream(rawMs, CompressionLevel.Fastest, leaveOpen: true))
        {
            var rowStride = width * 4;
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0); // Filter type 0 (None)
                zlib.Write(rgba.Slice(y * rowStride, rowStride));
            }
        }
        WritePngChunk(fs, "IDAT", rawMs.ToArray());
        WritePngChunk(fs, "IEND", ReadOnlySpan<byte>.Empty);
    }

    private static void WritePngChunk(Stream s, string fourCc, ReadOnlySpan<byte> data)
    {
        Span<byte> lenBuf = stackalloc byte[4];
        WriteBigEndianInt32(lenBuf, data.Length);
        s.Write(lenBuf);

        Span<byte> typeBytes = stackalloc byte[4];
        Encoding.ASCII.GetBytes(fourCc, typeBytes);
        s.Write(typeBytes);
        if (data.Length > 0)
            s.Write(data);

        var crc = ComputeCrc32(typeBytes, data);
        Span<byte> crcBuf = stackalloc byte[4];
        WriteBigEndianUInt32(crcBuf, crc);
        s.Write(crcBuf);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = 0; i < a.Length; i++)
            crc = StepCrc(crc, a[i]);
        for (var i = 0; i < b.Length; i++)
            crc = StepCrc(crc, b[i]);
        return crc ^ 0xFFFFFFFFu;
    }

    private static uint StepCrc(uint crc, byte v)
    {
        crc ^= v;
        for (var k = 0; k < 8; k++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        return crc;
    }

    private static void WriteBigEndianInt32(Span<byte> dst, int v) => WriteBigEndianUInt32(dst, (uint)v);
    private static void WriteBigEndianUInt32(Span<byte> dst, uint v)
    {
        dst[0] = (byte)(v >> 24);
        dst[1] = (byte)(v >> 16);
        dst[2] = (byte)(v >> 8);
        dst[3] = (byte)v;
    }
}
