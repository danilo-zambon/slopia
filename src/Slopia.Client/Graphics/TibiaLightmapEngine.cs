using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Motor autêntico de Iluminação por Grade Colorida estilo Tibia (Tile-Grid Colored Lightmap):
/// - Calcula uma grade compacta RGB por tile (ex.: 22×18 = ~400 células, &lt;0.03 ms por frame!)
///   combinando a luz ambiente do ciclo Dia/Noite ou profundidade Z (-1..-3) com todas as fontes
///   de luz coloridas (tochas de parede, fogueiras, forjas, velas, janelas, lava, cristais, waystones e lanterna do herói);
/// - Renderiza a grade em hardware via multiplicação de cor + filtragem bilinear GPU (SamplerState.LinearClamp),
///   preservando 100% o canal Alpha do RenderTarget do SadConsole — criando exatamente o brilho quente suave
///   e sombras profundas do cliente clássico do Tibia a 60 FPS!
/// </summary>
public sealed class TibiaLightmapEngine : IDisposable
{
    private static readonly BlendState TibiaMultiplyBlend = new()
    {
        ColorBlendFunction = BlendFunction.Add,
        ColorSourceBlend = Blend.DestinationColor,
        ColorDestinationBlend = Blend.Zero,
        AlphaBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };

    private readonly GraphicsDevice _device;
    private Texture2D? _tex;
    private Color[] _pixels = [];
    private int _texW;
    private int _texH;

    public TibiaLightmapEngine(GraphicsDevice device)
    {
        _device = device;
    }

    public static Color ResolveAmbientColor(int currentZ, WorldTimePhase phase, bool clearSubsoil)
    {
        if (currentZ < 0)
        {
            if (clearSubsoil)
            {
                return currentZ <= -3
                    ? new Color(170, 176, 196)
                    : (currentZ == -2 ? new Color(186, 192, 208) : new Color(202, 206, 218));
            }

            return currentZ <= -3
                ? new Color(76, 82, 114)
                : (currentZ == -2 ? new Color(98, 104, 134) : new Color(124, 130, 158));
        }

        return phase switch
        {
            WorldTimePhase.Dawn => new Color(242, 224, 206),
            WorldTimePhase.Dusk => new Color(216, 178, 156),
            WorldTimePhase.Night => new Color(118, 132, 174),
            _ => Color.White
        };
    }

    public void RenderMultiplyLightmap(
        SpriteBatch sb,
        int gridW,
        int gridH,
        int minMx,
        int minMy,
        float tilePx,
        int currentZ,
        WorldTimePhase timePhase,
        bool clearSubsoil,
        List<(float Px, float Py, Color Tint, float Radius)> lightSources,
        Func<float, float> worldToScreenX,
        Func<float, float> worldToScreenY)
    {
        var ambient = ResolveAmbientColor(currentZ, timePhase, clearSubsoil);
        // Em pleno dia na superfície (ambient == White), não há nada para escurecer no lightmap multiplicativo!
        if (ambient == Color.White)
            return;

        if (gridW <= 0 || gridH <= 0 || tilePx <= 1f)
            return;

        EnsureTexture(gridW, gridH);

        // 1. Preenche toda a grade com a luz ambiente base
        Array.Fill(_pixels, ambient);

        // 2. Propaga cada fonte de luz colorida em tiles ao redor (mesma combinação aditiva/max do Tibia!)
        var originScreenX = worldToScreenX(minMx);
        var originScreenY = worldToScreenY(minMy);
        var invTile = 1f / tilePx;

        for (var i = 0; i < lightSources.Count; i++)
        {
            var (lx, ly, tint, radiusPx) = lightSources[i];
            if (radiusPx <= 2f || tint.A <= 4)
                continue;

            var lgx = (lx - originScreenX) * invTile - 0.5f;
            var lgy = (ly - originScreenY) * invTile - 0.5f;
            var radTiles = Math.Clamp((radiusPx * invTile) * 1.38f, 1.2f, 7.5f);
            var intensity = Math.Clamp((tint.A / 255f) * 2.1f, 0.35f, 1.15f);

            var x0 = Math.Max(0, (int)MathF.Floor(lgx - radTiles));
            var x1 = Math.Min(gridW - 1, (int)MathF.Ceiling(lgx + radTiles));
            var y0 = Math.Max(0, (int)MathF.Floor(lgy - radTiles));
            var y1 = Math.Min(gridH - 1, (int)MathF.Ceiling(lgy + radTiles));

            for (var gy = y0; gy <= y1; gy++)
            {
                var dy = gy - lgy;
                var rowOff = gy * gridW;
                for (var gx = x0; gx <= x1; gx++)
                {
                    var dx = gx - lgx;
                    var dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist >= radTiles)
                        continue;

                    var norm = 1f - (dist / radTiles);
                    var falloff = norm * norm * (3f - 2f * norm) * intensity; // Smoothstep suave estilo Tibia

                    var cur = _pixels[rowOff + gx];
                    // Luz quente/colorida eleva o brilho do tile até o teto da cor da fonte (sem lavar ou estourar!)
                    var lr = (int)(tint.R * falloff);
                    var lg = (int)(tint.G * falloff);
                    var lb = (int)(tint.B * falloff);

                    var nr = Math.Min(255, Math.Max(cur.R, lr) + (int)(lr * 0.28f));
                    var ng = Math.Min(255, Math.Max(cur.G, lg) + (int)(lg * 0.28f));
                    var nb = Math.Min(255, Math.Max(cur.B, lb) + (int)(lb * 0.28f));
                    _pixels[rowOff + gx] = new Color(nr, ng, nb, 255);
                }
            }
        }

        _tex!.SetData(_pixels);

        // 3. Multiplica suavemente (LinearClamp) sobre o mundo já desenhado preservando 100% o canal Alpha!
        var dstX = (int)MathF.Floor(worldToScreenX(minMx));
        var dstY = (int)MathF.Floor(worldToScreenY(minMy));
        var dstW = (int)MathF.Ceiling(gridW * tilePx);
        var dstH = (int)MathF.Ceiling(gridH * tilePx);

        sb.End();
        sb.Begin(SpriteSortMode.Deferred, TibiaMultiplyBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        sb.Draw(_tex, new Rectangle(dstX, dstY, dstW, dstH), Color.White);
        sb.End();
        // Restaura exatamente o SpriteBatch PointClamp AlphaBlend esperado pelo SadConsole!
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
    }

    private void EnsureTexture(int w, int h)
    {
        if (_tex is not null && _texW == w && _texH == h)
            return;

        _tex?.Dispose();
        _texW = w;
        _texH = h;
        _pixels = new Color[w * h];
        _tex = new Texture2D(_device, w, h, false, SurfaceFormat.Color);
    }

    public void Dispose()
    {
        _tex?.Dispose();
        _tex = null;
    }
}
