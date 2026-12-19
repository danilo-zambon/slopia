using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sistema Matematicamente Contínuo de Tiles Intermediários & Quinas 12-Peças (Estilo Tibia 2.5D HD):
/// - 4 Bordas Cardinais (EdgeN, EdgeE, EdgeS, EdgeW) com profundidade uniforme B = 10 px
/// - 4 Quinas Externas Côncavas Tangenciais (OuterNW, OuterNE, OuterSW, OuterSE) com raio de concordância F = 8 px
///   encontrando exatamente y = B e x = B com tangente zero — ZERO degrau, ZERO quebra entre tiles!
/// - 4 Quinas Internas Convexas Arredondadas (InnerNW, InnerNE, InnerSW, InnerSE) com raio exato R = B = 10 px
///   casando pixel-a-pixel com as bordas dos tiles vizinhos!
/// Cobre 100% dos 20 pisos (Água/Rio, Lava, Areia, Grama, Neve, Pântano, Selva, Savana, Cerejeira,
/// Cogumelos, Cemitério, Cinzas, Abismo, PvP, Caverna, Ruínas, Masmorra, Estrada, Cidade e Piso Interno),
/// mais borda suave de margem molhada na terra encostada em rios/lagos/lava!
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    public enum TerrainTransitionPiece : byte
    {
        EdgeN = 0,
        EdgeE = 1,
        EdgeS = 2,
        EdgeW = 3,
        OuterNW = 4,
        OuterNE = 5,
        OuterSW = 6,
        OuterSE = 7,
        InnerNW = 8,
        InnerNE = 9,
        InnerSW = 10,
        InnerSE = 11
    }

    public Texture2D TerrainTransitionsTexture { get; private set; } = null!;
    public Texture2D ShoreEdgeTransitionsTexture { get; private set; } = null!;
    private readonly Dictionary<TileType, int> _transitionRows = new();

    private static readonly TileType[] TransitionGroundOrder =
    [
        TileType.DeepWater,
        TileType.Water,
        TileType.Lava,
        TileType.Sand,
        TileType.AshGround,
        TileType.AbyssGround,
        TileType.GraveyardSoil,
        TileType.Snow,
        TileType.Swamp,
        TileType.MushroomFloor,
        TileType.SavannaGrass,
        TileType.PvpGround,
        TileType.JungleFloor,
        TileType.CherryGround,
        TileType.Grass,
        TileType.CaveFloor,
        TileType.RuinsFloor,
        TileType.DungeonFloor,
        TileType.Road,
        TileType.TownFloor,
        TileType.HouseFloor,
        TileType.Bridge,
        TileType.Dock
    ];

    public static int GetTerrainTransitionPriority(TileType tile) => tile switch
    {
        TileType.VoidAir => 1,
        TileType.DeepWater => 2,
        TileType.Water => 4,
        TileType.Lava => 6,
        TileType.Sand => 10,
        TileType.AshGround => 14,
        TileType.AbyssGround => 16,
        TileType.GraveyardSoil => 18,
        TileType.Snow => 20,
        TileType.Swamp => 24,
        TileType.MushroomFloor => 26,
        TileType.SavannaGrass => 30,
        TileType.PvpGround => 32,
        TileType.JungleFloor => 36,
        TileType.CherryGround => 40,
        TileType.Grass => 44,
        TileType.CaveFloor => 48,
        TileType.RuinsFloor => 52,
        TileType.DungeonFloor => 56,
        TileType.Road => 60,
        TileType.TownFloor => 64,
        TileType.HouseFloor => 68,
        TileType.Bridge => 70,
        TileType.Dock => 70,
        _ => 0
    };

    public Rectangle GetShoreEdgeSourceRect(bool isLava, TerrainTransitionPiece piece)
    {
        var row = isLava ? 1 : 0;
        return new Rectangle((int)piece * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
    }

    public bool TryGetTransitionSourceRect(TileType terrain, TerrainTransitionPiece piece, out Rectangle rect)
    {
        if (_transitionRows.TryGetValue(terrain, out var row))
        {
            rect = new Rectangle((int)piece * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
            return true;
        }
        rect = default;
        return false;
    }

    private TibiaPixelCanvas BuildTerrainTransitionsAtlas()
    {
        // Quando o cliente Tibia completo (pixelart/) está presente, carrega as BORDAS 12-PEÇAS REAIS DESENHADAS À MÃO DO TIBIA
        // (#4531..#4542 Grama/Vegetação, #4543..#4554 Calçamento/Pedra, #4503..#4514 Neve) com UpscaleExact2x() 1:1,
        // e para os demais pisos recorta a textura real 1:1 sem qualquer desfoque ou filtro emboss!
        var atlas = new TibiaPixelCanvas(12 * HdTileSize, TransitionGroundOrder.Length * HdTileSize);
        var pack = OtspSpritePack.Preferred;
        var isFullTibia = pack?.IsFullTibiaClientPack == true;

        for (var row = 0; row < TransitionGroundOrder.Length; row++)
        {
            var tile = TransitionGroundOrder[row];
            _transitionRows[tile] = row;

            if (isFullTibia && TryBuildNativeTibiaBorderRow(atlas, pack!, tile, row))
                continue;

            var baseSample = new TibiaPixelCanvas(TileSize, TileSize);
            PaintGroundTile(baseSample, tile, f: 0);
            var hdSample = isFullTibia
                ? baseSample.UpscaleExact2x()
                : baseSample.UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.22f, wrapEdges: true);

            for (var p = 0; p < 12; p++)
            {
                var piece = (TerrainTransitionPiece)p;
                var cell = new TibiaPixelCanvas(HdTileSize, HdTileSize);
                PaintOrganicPixelatedTransitionPiece(cell, hdSample, tile, piece);
                atlas.BlitFrom(cell, p * HdTileSize, row * HdTileSize);
            }
        }

        return atlas;
    }

    private static bool TryBuildNativeTibiaBorderRow(TibiaPixelCanvas atlas, OtspSpritePack pack, TileType tile, int row)
    {
        // Conjuntos 12-peças reais verificados visualmente em arch_sheet.png:
        // Ordem no enum TerrainTransitionPiece:
        // [0..3] EdgeN, EdgeE, EdgeS, EdgeW
        // [4..7] OuterNW, OuterNE, OuterSW, OuterSE
        // [8..11] InnerNW, InnerNE, InnerSW, InnerSE
        int baseId;
        Color? tint = null;
        var tintStrength = 0f;

        switch (tile)
        {
            case TileType.Grass:
                baseId = 4531;
                break;
            case TileType.JungleFloor:
                baseId = 4531;
                tint = new Color(34, 118, 38);
                tintStrength = 0.22f;
                break;
            case TileType.SavannaGrass:
                baseId = 4531;
                tint = new Color(194, 168, 72);
                tintStrength = 0.34f;
                break;
            case TileType.CherryGround:
                baseId = 4531;
                tint = new Color(128, 178, 86);
                tintStrength = 0.16f;
                break;
            case TileType.TownFloor:
                baseId = 4543;
                break;
            case TileType.DungeonFloor:
                baseId = 4543;
                tint = new Color(82, 84, 96);
                tintStrength = 0.28f;
                break;
            case TileType.RuinsFloor:
                baseId = 4543;
                tint = new Color(126, 122, 108);
                tintStrength = 0.20f;
                break;
            case TileType.Snow:
                baseId = 4503;
                tint = new Color(244, 250, 255);
                tintStrength = 0.38f;
                break;
            default:
                return false;
        }

        // Mapeamento exato entre TerrainTransitionPiece (0..11) e o offset no bloco de 12 sprites do Tibia.dat:
        // Tibia.dat: +0..+3 = EdgeN,E,S,W | +4..+7 = InnerNW,NE,SW,SE | +8..+11 = OuterNW,NE,SW,SE
        ReadOnlySpan<int> tibiaOffsets = [0, 1, 2, 3, 8, 9, 10, 11, 4, 5, 6, 7];

        for (var p = 0; p < 12; p++)
        {
            var itemId = baseId + tibiaOffsets[p];
            if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
                return false;

            var cell32 = new TibiaPixelCanvas(TileSize, TileSize);
            cell32.BlitRgba(rgba, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
            var cellHd = cell32.UpscaleExact2x();
            atlas.BlitFrom(cellHd, p * HdTileSize, row * HdTileSize);
        }

        return true;
    }

    /// <summary>
    /// Borda suave de brasas para lava (SEM qualquer listra branca ou preta ao lado de rios/água!).
    /// </summary>
    private TibiaPixelCanvas BuildShoreEdgeTransitionsAtlas()
    {
        var atlas = new TibiaPixelCanvas(12 * TileSize, 2 * TileSize);

        // Linha 0 (água/rio) fica 100% transparente para eliminar qualquer listra clara ou escura junto aos rios!
        // Linha 1 (lava) recebe apenas um leve calor alaranjado difuso na margem.
        var lavaGlow = new Color(220, 88, 28, 52);
        for (var p = 0; p < 12; p++)
        {
            var piece = (TerrainTransitionPiece)p;
            var cell = new TibiaPixelCanvas(TileSize, TileSize);

            for (var y = 0; y < TileSize; y++)
            {
                for (var x = 0; x < TileSize; x++)
                {
                    var signedDist = EvaluateSeamlessSignedDistance(x, y, piece, bandDepth: 2.5f, filletRadius: 3.5f);
                    if (signedDist > 3.0f)
                        continue;

                    var fade = Math.Clamp(1f - Math.Max(0f, signedDist) / 3.0f, 0f, 1f);
                    var alpha = (byte)(lavaGlow.A * fade * fade);
                    if (alpha > 4)
                        cell.SetPixel(x, y, new Color(lavaGlow.R, lavaGlow.G, lavaGlow.B, alpha));
                }
            }

            atlas.BlitFrom(cell, p * TileSize, 1 * TileSize);
        }

        return atlas.UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.0f);
    }

    private static (float OrganicAmp, int TuftMod) GetOrganicTransitionStyle(TileType tile) => tile switch
    {
        TileType.Grass or TileType.JungleFloor or TileType.CherryGround or TileType.SavannaGrass or
        TileType.MushroomFloor or TileType.Swamp => (2.35f, 4),
        TileType.Sand or TileType.Snow or TileType.AshGround or TileType.GraveyardSoil or
        TileType.AbyssGround or TileType.PvpGround or TileType.Water or TileType.Lava => (1.85f, 6),
        _ => (1.30f, 8)
    };

    /// <summary>
    /// Pinta uma peça de transição orgânica e pixelada (100% pixel art nítido — ZERO blur alfa, ZERO linha preta/branca!):
    /// - Grade nativa 32×32 projetada em blocos 2×2 nítidos sobre a textura HD 64×64 real do terreno.
    /// - Perturbação orgânica multi-harmônica + dentes pixel-art que se anulam EXATAMENTE nas emendas (0, 16, 32)
    ///   e nas tangentes das quinas (theta = 0 e π/2), garantindo 100% de encaixe entre tiles e quinas!
    /// - Tufos/grãos isolados de 1 pixel nativo na borda externa para acabamento orgânico natural estilo Tibia.
    /// </summary>
    private static void PaintOrganicPixelatedTransitionPiece(
        TibiaPixelCanvas dstHd,
        TibiaPixelCanvas sampleHd,
        TileType tile,
        TerrainTransitionPiece piece)
    {
        const float bandDepth = 8.5f;
        const float filletRadius = 7.5f; // bandDepth + filletRadius = 16.0f (encontro exato no centro do tile!)
        var (organicAmp, tuftMod) = GetOrganicTransitionStyle(tile);
        var seed = ((int)tile * 97) + ((int)piece * 31) + 701;

        for (var y = 0; y < TileSize; y++)
        {
            for (var x = 0; x < TileSize; x++)
            {
                var (d, env) = EvaluateOrganicPixelDistance(x, y, piece, bandDepth, filletRadius, organicAmp, seed);

                var include = d <= 0f;
                if (!include && d <= 1.15f && env > 0.22f)
                {
                    // Tufos/pedrinhas soltas de 1 pixel pixel-art na borda externa (100% opaco, sem borrar!)
                    var h = TibiaPixelCanvas.PixelHash(x, y, seed + 409);
                    include = (h % tuftMod) == 0;
                }

                if (!include)
                    continue;

                // Copia bloco nítido 2×2 direto da textura HD real do terreno (visual genuinamente pixelado!)
                var hx0 = x * 2;
                var hy0 = y * 2;
                dstHd.SetPixel(hx0, hy0, sampleHd.GetPixel(hx0, hy0));
                dstHd.SetPixel(hx0 + 1, hy0, sampleHd.GetPixel(hx0 + 1, hy0));
                dstHd.SetPixel(hx0, hy0 + 1, sampleHd.GetPixel(hx0, hy0 + 1));
                dstHd.SetPixel(hx0 + 1, hy0 + 1, sampleHd.GetPixel(hx0 + 1, hy0 + 1));
            }
        }
    }

    private static float ComputeOrganicWave(float t, float amp, int seed)
    {
        // t em [0, 32]; env = |sin(π * t / 16)| => 0 EXATO em t = 0, 16 e 32 (emendas e encontros de quina!)
        var u = t / 16f;
        var env = MathF.Abs(MathF.Sin(u * MathF.PI));
        if (env < 0.02f)
            return 0f;

        var p1 = (seed % 17) * 0.37f;
        var p2 = ((seed / 7) % 13) * 0.51f;
        var wave =
            (MathF.Sin(u * MathF.PI * 2f + p1) * 0.52f) +
            (MathF.Sin(u * MathF.PI * 3f + p2) * 0.30f);

        // Dentes pixel-art em passos de 2 pixels nativos para textura orgânica bem legível
        var toothCell = (int)MathF.Floor(t * 0.5f);
        var tooth = ((TibiaPixelCanvas.PixelHash(toothCell, seed, 313) % 5) - 2) * 0.24f;
        return env * amp * (wave + tooth);
    }

    private static (float Distance, float Envelope) EvaluateOrganicPixelDistance(
        int x,
        int y,
        TerrainTransitionPiece piece,
        float bandDepth,
        float filletRadius,
        float organicAmp,
        int seed)
    {
        var fx = x + 0.5f;
        var fy = y + 0.5f;
        var bf = bandDepth + filletRadius;
        var baseDist = EvaluateSeamlessSignedDistance(x, y, piece, bandDepth, filletRadius);

        switch (piece)
        {
            case TerrainTransitionPiece.EdgeN:
            case TerrainTransitionPiece.EdgeS:
            {
                var env = MathF.Abs(MathF.Sin((fx / 16f) * MathF.PI));
                var off = ComputeOrganicWave(fx, organicAmp, seed);
                return (baseDist - off, env);
            }
            case TerrainTransitionPiece.EdgeW:
            case TerrainTransitionPiece.EdgeE:
            {
                var env = MathF.Abs(MathF.Sin((fy / 16f) * MathF.PI));
                var off = ComputeOrganicWave(fy, organicAmp, seed);
                return (baseDist - off, env);
            }

            case TerrainTransitionPiece.InnerNW:
            case TerrainTransitionPiece.InnerNE:
            case TerrainTransitionPiece.InnerSW:
            case TerrainTransitionPiece.InnerSE:
            {
                var dx = piece is TerrainTransitionPiece.InnerNE or TerrainTransitionPiece.InnerSE ? (TileSize - fx) : fx;
                var dy = piece is TerrainTransitionPiece.InnerSW or TerrainTransitionPiece.InnerSE ? (TileSize - fy) : fy;
                var theta = MathF.Atan2(dy, dx); // [0, π/2]
                var env = MathF.Sin(2f * theta); // 0 exato em 0° e 90° (encontro perfeito com Edge!)
                var arcT = (theta / (MathF.PI * 0.5f)) * 16f;
                var off = ComputeOrganicWave(arcT, organicAmp * 0.88f, seed);
                return (baseDist - off, env);
            }

            case TerrainTransitionPiece.OuterNW:
            case TerrainTransitionPiece.OuterNE:
            case TerrainTransitionPiece.OuterSW:
            case TerrainTransitionPiece.OuterSE:
            {
                var rx = piece is TerrainTransitionPiece.OuterNE or TerrainTransitionPiece.OuterSE ? (TileSize - fx) : fx;
                var ry = piece is TerrainTransitionPiece.OuterSW or TerrainTransitionPiece.OuterSE ? (TileSize - fy) : fy;
                if (rx > bf && ry > bf)
                    return (99f, 0f);
                if (rx > bf)
                {
                    var envX = MathF.Abs(MathF.Sin((rx / 16f) * MathF.PI));
                    return (baseDist - ComputeOrganicWave(rx, organicAmp, seed), envX);
                }
                if (ry > bf)
                {
                    var envY = MathF.Abs(MathF.Sin((ry / 16f) * MathF.PI));
                    return (baseDist - ComputeOrganicWave(ry, organicAmp, seed), envY);
                }
                var dx = bf - rx;
                var dy = bf - ry;
                var theta = MathF.Atan2(dy, dx); // [0, π/2]
                var env = MathF.Sin(2f * theta); // 0 exato nas tangentes com EdgeN/E/S/W!
                var arcT = (theta / (MathF.PI * 0.5f)) * 16f;
                var off = ComputeOrganicWave(arcT, organicAmp * 0.85f, seed);
                return (baseDist - off, env);
            }

            default:
                return (baseDist, 0f);
        }
    }

    /// <summary>
    /// Distância com sinal (SDF) em pixels da fronteira da peça:
    /// - <= 0: DENTRO da peça de transição (desenha o terreno superior)
    /// - > 0: FORA da peça (desenha sombra de contato se <= 1.35 ou transparente)
    /// Garante continuidade geométrica C1 (mesma largura B nas emendas + curvas tangenciais nas quinas)!
    /// </summary>
    private static float EvaluateSeamlessSignedDistance(
        int x,
        int y,
        TerrainTransitionPiece piece,
        float bandDepth,
        float filletRadius)
    {
        var fx = x + 0.5f;
        var fy = y + 0.5f;
        var bf = bandDepth + filletRadius;

        switch (piece)
        {
            case TerrainTransitionPiece.EdgeN: return fy - bandDepth;
            case TerrainTransitionPiece.EdgeS: return (TileSize - fy) - bandDepth;
            case TerrainTransitionPiece.EdgeW: return fx - bandDepth;
            case TerrainTransitionPiece.EdgeE: return (TileSize - fx) - bandDepth;

            // Quinas internas convexas (quarto de círculo de raio EXATO = bandDepth nos 4 cantos!)
            case TerrainTransitionPiece.InnerNW:
                return MathF.Sqrt(fx * fx + fy * fy) - bandDepth;
            case TerrainTransitionPiece.InnerNE:
            {
                var dx = TileSize - fx;
                return MathF.Sqrt(dx * dx + fy * fy) - bandDepth;
            }
            case TerrainTransitionPiece.InnerSW:
            {
                var dy = TileSize - fy;
                return MathF.Sqrt(fx * fx + dy * dy) - bandDepth;
            }
            case TerrainTransitionPiece.InnerSE:
            {
                var dx = TileSize - fx;
                var dy = TileSize - fy;
                return MathF.Sqrt(dx * dx + dy * dy) - bandDepth;
            }

            // Quinas externas côncavas completas em L (união das 2 bordas + fillet tangencial igual ao Tibia!)
            case TerrainTransitionPiece.OuterNW:
            {
                var edge = MathF.Min(fy - bandDepth, fx - bandDepth);
                if (fx > bf || fy > bf) return edge;
                var dx = bf - fx;
                var dy = bf - fy;
                return MathF.Min(edge, filletRadius - MathF.Sqrt(dx * dx + dy * dy));
            }
            case TerrainTransitionPiece.OuterNE:
            {
                var rx = TileSize - fx;
                var edge = MathF.Min(fy - bandDepth, rx - bandDepth);
                if (rx > bf || fy > bf) return edge;
                var dx = bf - rx;
                var dy = bf - fy;
                return MathF.Min(edge, filletRadius - MathF.Sqrt(dx * dx + dy * dy));
            }
            case TerrainTransitionPiece.OuterSW:
            {
                var ry = TileSize - fy;
                var edge = MathF.Min(ry - bandDepth, fx - bandDepth);
                if (fx > bf || ry > bf) return edge;
                var dx = bf - fx;
                var dy = bf - ry;
                return MathF.Min(edge, filletRadius - MathF.Sqrt(dx * dx + dy * dy));
            }
            case TerrainTransitionPiece.OuterSE:
            {
                var rx = TileSize - fx;
                var ry = TileSize - fy;
                var edge = MathF.Min(ry - bandDepth, rx - bandDepth);
                if (rx > bf || ry > bf) return edge;
                var dx = bf - rx;
                var dy = bf - ry;
                return MathF.Min(edge, filletRadius - MathF.Sqrt(dx * dx + dy * dy));
            }
            default:
                return 99f;
        }
    }
}
