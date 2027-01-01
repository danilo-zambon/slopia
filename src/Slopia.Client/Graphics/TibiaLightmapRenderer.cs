using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Slopia.Client.Graphics;

public readonly record struct TibiaWorldLightSource(
    float WorldX,
    float WorldY,
    float RadiusTiles,
    float R,
    float G,
    float B,
    float Intensity);

/// <summary>
/// Motor de Iluminação Multiplicativa Clássica Estilo Tibia (Lightmap 2D suave com interpolação bilinear em GPU):
/// - Multiplica diretamente a cena renderizada (DstColor * SrcColor) após chão, paredes, objetos e criaturas
///   e ANTES de barras de vida, nomes, placas e VFX aditivos;
/// - Em áreas iluminadas a luz converge para cor natural fiel da sprite (zero névoa/círculo amarelo opaco!);
/// - Em cavernas (Z < 0) e à noite, o ambiente escurece suavemente enquanto tochas, fogueiras, lava,
///   Waystones, portais, magias e a visibilidade pessoal do personagem iluminam organicamente o ambiente.
/// </summary>
public sealed class TibiaLightmapRenderer : IDisposable
{
    public const int SubSamplesPerTile = 2;

    public static readonly BlendState MultiplicativeLightBlend = new()
    {
        ColorSourceBlend = Blend.DestinationColor,
        ColorDestinationBlend = Blend.Zero,
        ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add
    };

    private static readonly RasterizerState ScissorRasterizer = new()
    {
        CullMode = CullMode.None,
        ScissorTestEnable = true
    };

    private Texture2D? _lightmapTex;
    private Color[] _pixelBuffer = [];
    private int _texW;
    private int _texH;

    /// <summary>
    /// Calcula a cor ambiente base no estilo Tibia:
    /// - Superfície de dia (Z >= 0, ambient >= 0.99): branco puro (1, 1, 1);
    /// - Superfície à noite: azul luar suave preservando leitura;
    /// - Subsolo (Z < 0): escuridão atmosférica de caverna (tom ardósia frio ~15%..21%) que destaca tochas e magias.
    /// </summary>
    public static (float R, float G, float B) ComputeAmbientRgb(sbyte floorZ, double dayHour0To24)
    {
        if (floorZ < 0)
        {
            var depth = Math.Clamp(-floorZ - 1, 0, 4);
            var baseFloor = Math.Max(0.13f, 0.20f - (depth * 0.016f));
            return (baseFloor * 0.90f, baseFloor * 0.97f, baseFloor * 1.18f);
        }

        var ambient = TibiaClassicRenderRules.ComputeAmbientLight(floorZ, dayHour0To24);
        if (ambient >= 0.99f)
            return (1f, 1f, 1f);

        // Noite / crepúsculo estilo Tibia: luar azulado natural
        var nightFactor = Math.Clamp(1.0f - ambient, 0f, 1f);
        var r = Math.Clamp(ambient * (1.0f - (nightFactor * 0.16f)), 0.16f, 1f);
        var g = Math.Clamp(ambient * (1.0f - (nightFactor * 0.07f)), 0.19f, 1f);
        var b = Math.Clamp(ambient * (1.0f + (nightFactor * 0.18f)), 0.26f, 1f);
        return (r, g, b);
    }

    /// <summary>
    /// Preenche o buffer RGBA do lightmap ancorado em coordenadas inteiras de tiles do mundo
    /// (zero cintilação ao movimentar a câmera), combinando luz ambiente + todas as fontes ativas
    /// via atenuação suave estilo Tibia e acumulação tipo Screen (nunca estoura em amarelo chapado!).
    /// </summary>
    public static void FillLightmapPixels(
        Color[] buffer,
        int gridMinTileX,
        int gridMinTileY,
        int tilesW,
        int tilesH,
        sbyte floorZ,
        double dayHour0To24,
        IReadOnlyList<TibiaWorldLightSource> lights)
    {
        var texW = tilesW * SubSamplesPerTile;
        var texH = tilesH * SubSamplesPerTile;
        if (buffer.Length < texW * texH)
            return;

        var (ambR, ambG, ambB) = ComputeAmbientRgb(floorZ, dayHour0To24);
        var invSub = 1.0f / SubSamplesPerTile;
        var halfStep = invSub * 0.5f;
        var lightCount = lights.Count;

        for (var py = 0; py < texH; py++)
        {
            var wy = gridMinTileY + (py * invSub) + halfStep;
            var rowOff = py * texW;

            for (var px = 0; px < texW; px++)
            {
                var wx = gridMinTileX + (px * invSub) + halfStep;
                var lr = ambR;
                var lg = ambG;
                var lb = ambB;

                for (var i = 0; i < lightCount; i++)
                {
                    var src = lights[i];
                    var dx = wx - src.WorldX;
                    var dy = wy - src.WorldY;
                    var rad = src.RadiusTiles;
                    if (MathF.Abs(dx) >= rad || MathF.Abs(dy) >= rad)
                        continue;

                    var distSq = (dx * dx) + (dy * dy);
                    var radSq = rad * rad;
                    if (distSq >= radSq)
                        continue;

                    // Atenuação suave estilo Tibia: núcleo nítido de cor fiel + borda aveludada sem anel duro!
                    var dist = MathF.Sqrt(distSq);
                    var u = 1.0f - (dist / rad);
                    var smooth = u * u * (2.2f - (1.2f * u));
                    var strength = Math.Clamp(smooth * src.Intensity, 0f, 1f);

                    // Acumulação Screen por canal: preserva detalhes das sprites e converge suavemente para luz clara!
                    var addR = Math.Clamp(src.R * strength, 0f, 1f);
                    var addG = Math.Clamp(src.G * strength, 0f, 1f);
                    var addB = Math.Clamp(src.B * strength, 0f, 1f);
                    lr = 1.0f - ((1.0f - lr) * (1.0f - addR));
                    lg = 1.0f - ((1.0f - lg) * (1.0f - addG));
                    lb = 1.0f - ((1.0f - lb) * (1.0f - addB));
                }

                buffer[rowOff + px] = new Color(
                    (byte)Math.Clamp((int)MathF.Round(lr * 255f), 0, 255),
                    (byte)Math.Clamp((int)MathF.Round(lg * 255f), 0, 255),
                    (byte)Math.Clamp((int)MathF.Round(lb * 255f), 0, 255),
                    (byte)255);
            }
        }
    }

    public void DrawMultiplicativeLightmap(
        SpriteBatch sb,
        GraphicsDevice gd,
        int gridMinTileX,
        int gridMinTileY,
        int tilesW,
        int tilesH,
        int tilePx,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        sbyte floorZ,
        double dayHour0To24,
        IReadOnlyList<TibiaWorldLightSource> lights)
    {
        if (tilesW <= 0 || tilesH <= 0 || mapW <= 0 || mapH <= 0)
            return;

        var reqW = tilesW * SubSamplesPerTile;
        var reqH = tilesH * SubSamplesPerTile;
        if (_lightmapTex is null || _texW != reqW || _texH != reqH)
        {
            _lightmapTex?.Dispose();
            _texW = reqW;
            _texH = reqH;
            _lightmapTex = new Texture2D(gd, _texW, _texH, mipmap: false, SurfaceFormat.Color);
            _pixelBuffer = new Color[_texW * _texH];
        }

        FillLightmapPixels(_pixelBuffer, gridMinTileX, gridMinTileY, tilesW, tilesH, floorZ, dayHour0To24, lights);
        _lightmapTex.SetData(_pixelBuffer);

        var destRect = new Rectangle(
            (gridMinTileX * tilePx) - camLeftPx,
            (gridMinTileY * tilePx) - camTopPx,
            tilesW * tilePx,
            tilesH * tilePx);

        var prevScissor = gd.ScissorRectangle;
        sb.End();
        gd.ScissorRectangle = new Rectangle(0, 0, Math.Min(mapW, gd.Viewport.Width), Math.Min(mapH, gd.Viewport.Height));
        sb.Begin(SpriteSortMode.Deferred, MultiplicativeLightBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer);
        sb.Draw(_lightmapTex, destRect, Color.White);
        sb.End();
        gd.ScissorRectangle = prevScissor;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
    }

    public void Dispose()
    {
        _lightmapTex?.Dispose();
        _lightmapTex = null;
    }
}
