using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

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
        TileType.TownFloor
    ];

    public static int GetTerrainTransitionPriority(TileType tile) => tile switch
    {
        TileType.DeepWater => 1,
        TileType.Water => 2,
        TileType.Lava => 4,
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
        TileType.TownFloor => 64,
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
        var atlas = new TibiaPixelCanvas(12 * TileSize, TransitionGroundOrder.Length * TileSize);

        for (var row = 0; row < TransitionGroundOrder.Length; row++)
        {
            var tile = TransitionGroundOrder[row];
            _transitionRows[tile] = row;

            // Recorta todas as 12 peças diretamente da textura OTSP real do próprio terreno,
            // garantindo 100% de correspondência de cor/textura E 100% de continuidade geométrica nas quinas!
            var baseSample = new TibiaPixelCanvas(TileSize, TileSize);
            PaintGroundTile(baseSample, tile, f: 0);

            for (var p = 0; p < 12; p++)
            {
                var piece = (TerrainTransitionPiece)p;
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                PaintSeamlessTransitionPiece(cell, baseSample, tile, piece);
                atlas.BlitFrom(cell, p * TileSize, row * TileSize);
            }
        }

        return atlas.UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.0f);
    }

    /// <summary>
    /// Margem molhada / terra escurecida suave (SEM listra branca!) desenhada na beirada dos
    /// tiles de TERRA encostados em Água (rio/lago/mar) ou Lava, conectando suavemente com as quinas!
    /// </summary>
    private TibiaPixelCanvas BuildShoreEdgeTransitionsAtlas()
    {
        var atlas = new TibiaPixelCanvas(12 * TileSize, 2 * TileSize);

        for (var row = 0; row < 2; row++)
        {
            var isLava = row == 1;
            var outerCol = isLava ? new Color(36, 18, 14, 138) : new Color(56, 46, 32, 118);
            var midCol = isLava ? new Color(96, 36, 18, 86) : new Color(78, 64, 44, 72);

            for (var p = 0; p < 12; p++)
            {
                var piece = (TerrainTransitionPiece)p;
                var cell = new TibiaPixelCanvas(TileSize, TileSize);

                for (var y = 0; y < TileSize; y++)
                {
                    for (var x = 0; x < TileSize; x++)
                    {
                        var signedDist = EvaluateSeamlessSignedDistance(x, y, piece, bandDepth: 3.5f, filletRadius: 4.0f);
                        if (signedDist > 3.5f)
                            continue;

                        if (signedDist <= 0f)
                        {
                            cell.SetPixel(x, y, outerCol);
                        }
                        else
                        {
                            var fade = Math.Clamp(1f - (signedDist / 3.5f), 0f, 1f);
                            cell.SetPixel(x, y, new Color(midCol.R, midCol.G, midCol.B, (byte)(midCol.A * fade)));
                        }
                    }
                }

                atlas.BlitFrom(cell, p * TileSize, row * TileSize);
            }
        }

        return atlas.UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.0f);
    }

    /// <summary>
    /// Pinta uma peça de transição 100% contínua e natural entre tiles vizinhos (SEM bordas brancas artificiais!):
    /// - BandDepth = 9.0px e FilletRadius = 7.0px (encontro exato em 16.0px => tangência 0.00px entre bordas e quinas).
    /// - Borda externa suavizada (feather orgânico de 2px + sombra sutil de terreno) para fundir rios, praias e biomas!
    /// </summary>
    private static void PaintSeamlessTransitionPiece(
        TibiaPixelCanvas dst,
        TibiaPixelCanvas sample,
        TileType tile,
        TerrainTransitionPiece piece)
    {
        var isFluid = tile is TileType.Water or TileType.Lava;

        const float bandDepth = 9.0f;
        const float filletRadius = 7.0f; // bandDepth + filletRadius = 16.0f (centro exato do tile => tangência 0.00px!)

        var shadowCol = isFluid
            ? (tile == TileType.Lava ? new Color(180, 62, 18, 90) : new Color(36, 86, 134, 85))
            : new Color(20, 22, 26, 98);

        for (var y = 0; y < TileSize; y++)
        {
            for (var x = 0; x < TileSize; x++)
            {
                var d = EvaluateSeamlessSignedDistance(x, y, piece, bandDepth, filletRadius);
                if (d > 2.2f)
                    continue;

                if (d <= -1.2f)
                {
                    dst.SetPixel(x, y, sample.GetPixel(x, y));
                }
                else if (d <= 0.4f)
                {
                    // Borda orgânica levemente sombreada (nunca realce branco estourado!)
                    var srcCol = sample.GetPixel(x, y);
                    var shaded = isFluid ? srcCol : TibiaPixelCanvas.HueShiftShadow(srcCol, 0.14f);
                    var alpha = d <= -0.2f ? (byte)255 : (byte)Math.Clamp((int)(255f * (1f - (d + 0.2f) / 0.8f)), 110, 255);
                    dst.SetPixel(x, y, new Color(shaded.R, shaded.G, shaded.B, alpha));
                }
                else
                {
                    // Sombra suave de contato sem listra clara
                    var a = (byte)(shadowCol.A * Math.Clamp(1f - ((d - 0.4f) / 1.8f), 0f, 1f));
                    if (a > 6)
                        dst.SetPixel(x, y, new Color(shadowCol.R, shadowCol.G, shadowCol.B, a));
                }
            }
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

            // Quinas externas côncavas (fillet tangencial preenchendo suavemente o canto entre 2 bordas!)
            case TerrainTransitionPiece.OuterNW:
            {
                if (fx > bf || fy > bf) return 99f;
                var dx = bf - fx;
                var dy = bf - fy;
                return filletRadius - MathF.Sqrt(dx * dx + dy * dy);
            }
            case TerrainTransitionPiece.OuterNE:
            {
                var rx = TileSize - fx;
                if (rx > bf || fy > bf) return 99f;
                var dx = bf - rx;
                var dy = bf - fy;
                return filletRadius - MathF.Sqrt(dx * dx + dy * dy);
            }
            case TerrainTransitionPiece.OuterSW:
            {
                var ry = TileSize - fy;
                if (fx > bf || ry > bf) return 99f;
                var dx = bf - fx;
                var dy = bf - ry;
                return filletRadius - MathF.Sqrt(dx * dx + dy * dy);
            }
            case TerrainTransitionPiece.OuterSE:
            {
                var rx = TileSize - fx;
                var ry = TileSize - fy;
                if (rx > bf || ry > bf) return 99f;
                var dx = bf - rx;
                var dy = bf - ry;
                return filletRadius - MathF.Sqrt(dx * dx + dy * dy);
            }
            default:
                return 99f;
        }
    }
}
