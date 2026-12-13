using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sistema de Tiles Intermediários, Bordas e Quinas Estilo Tibia (Transição Gradual DENTRO do Mesmo Tile!):
/// Para cada terreno natural, pré-gera 12 peças pixel-art 32×32 com canal alpha:
/// - 4 Bordas cardinais orgânicas (EdgeN, EdgeE, EdgeS, EdgeW)
/// - 4 Quinas externas arredondadas (OuterNW, OuterNE, OuterSW, OuterSE)
/// - 4 Quinas internas diagonais suaves (InnerNW, InnerNE, InnerSW, InnerSE)
/// Assim, biomas vizinhos, praias, lagos e estradas se fundem suavemente no mesmo tile sem nenhum
/// tile solto jogado no meio de outro ambiente!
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
    private readonly Dictionary<TileType, int> _transitionRows = new();

    private static readonly TileType[] TransitionGroundOrder =
    [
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
        TileType.Grass
    ];

    public static int GetTerrainTransitionPriority(TileType tile) => tile switch
    {
        TileType.DeepWater => 1,
        TileType.Water => 2,
        TileType.Lava => 3,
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
        _ => 0
    };

    public bool TryGetTransitionSourceRect(TileType terrain, TerrainTransitionPiece piece, out Rectangle rect)
    {
        if (_transitionRows.TryGetValue(terrain, out var row))
        {
            rect = new Rectangle((int)piece * TileSize, row * TileSize, TileSize, TileSize);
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

            // Pinta uma amostra base rica do terreno para recortar todas as 12 peças com a textura autêntica dele!
            var baseSample = new TibiaPixelCanvas(TileSize, TileSize);
            PaintGroundTile(baseSample, tile, f: 0);

            for (var p = 0; p < 12; p++)
            {
                var piece = (TerrainTransitionPiece)p;
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                PaintTransitionPiece(cell, baseSample, tile, piece);
                atlas.BlitFrom(cell, p * TileSize, row * TileSize);
            }
        }

        return atlas;
    }

    private static void PaintTransitionPiece(
        TibiaPixelCanvas dst,
        TibiaPixelCanvas sample,
        TileType tile,
        TerrainTransitionPiece piece)
    {
        var seed = ((int)tile * 733) + ((int)piece * 97);
        var shadowTint = new Color(18, 22, 26, 118);

        for (var y = 0; y < TileSize; y++)
        {
            for (var x = 0; x < TileSize; x++)
            {
                // Calcula distância normalizada (0 = borda externa da transição, >1 = fora da área de invasão)
                var dist = EvaluatePieceDistance(x, y, piece);
                if (dist > 1.35f)
                    continue;

                // Recorte orgânico 100% periódico em 32px (Tau32): bordas vizinhas casam pixel-a-pixel sem costura!
                var axisCoord = piece is TerrainTransitionPiece.EdgeN or TerrainTransitionPiece.EdgeS ? x : (piece is TerrainTransitionPiece.EdgeW or TerrainTransitionPiece.EdgeE ? y : (x + y));
                var wave = MathF.Sin(axisCoord * 2f * Tau32) * 0.14f + MathF.Cos(axisCoord * 3f * Tau32) * 0.08f;
                var bayer = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.18f;
                var threshold = 0.90f + wave + bayer;

                if (dist <= threshold)
                {
                    var srcCol = sample.GetPixel(x, y);
                    // Leve realce iluminado nas bordas N/W e sombra sutil nas bordas S/E para relevo 3/4
                    if (dist > threshold - 0.18f)
                    {
                        var isLitEdge = piece is TerrainTransitionPiece.EdgeS or TerrainTransitionPiece.EdgeE or TerrainTransitionPiece.OuterSE or TerrainTransitionPiece.InnerSE;
                        srcCol = isLitEdge
                            ? TibiaPixelCanvas.HueShiftHighlight(srcCol, 0.14f)
                            : TibiaPixelCanvas.HueShiftShadow(srcCol, 0.16f);
                    }
                    dst.SetPixel(x, y, srcCol);
                }
                else if (dist <= threshold + 0.14f)
                {
                    // Sombra sutil de contato de 1px na borda da camada superior (efeito camadas Tibia!)
                    dst.SetPixel(x, y, shadowTint);
                }
            }
        }
    }

    private static float EvaluatePieceDistance(int x, int y, TerrainTransitionPiece piece)
    {
        const float edgeDepth = 7.5f;
        const float outerCornerR = 13.5f;
        const float innerCornerR = 8.5f;

        return piece switch
        {
            TerrainTransitionPiece.EdgeN => y / edgeDepth,
            TerrainTransitionPiece.EdgeS => (31 - y) / edgeDepth,
            TerrainTransitionPiece.EdgeW => x / edgeDepth,
            TerrainTransitionPiece.EdgeE => (31 - x) / edgeDepth,

            // Quinas externas arredondadas (quando o vizinho envolve 2 lados adjacentes, formando curva côncava suave!)
            TerrainTransitionPiece.OuterNW => MathF.Sqrt(x * x + y * y) / outerCornerR,
            TerrainTransitionPiece.OuterNE => MathF.Sqrt((31 - x) * (31 - x) + y * y) / outerCornerR,
            TerrainTransitionPiece.OuterSW => MathF.Sqrt(x * x + (31 - y) * (31 - y)) / outerCornerR,
            TerrainTransitionPiece.OuterSE => MathF.Sqrt((31 - x) * (31 - x) + (31 - y) * (31 - y)) / outerCornerR,

            // Quinas internas diagonais (pequeno bico suave arredondado quando apenas o vizinho diagonal muda)
            TerrainTransitionPiece.InnerNW => MathF.Sqrt(x * x + y * y) / innerCornerR,
            TerrainTransitionPiece.InnerNE => MathF.Sqrt((31 - x) * (31 - x) + y * y) / innerCornerR,
            TerrainTransitionPiece.InnerSW => MathF.Sqrt(x * x + (31 - y) * (31 - y)) / innerCornerR,
            TerrainTransitionPiece.InnerSE => MathF.Sqrt((31 - x) * (31 - x) + (31 - y) * (31 - y)) / innerCornerR,
            _ => 2f
        };
    }
}
