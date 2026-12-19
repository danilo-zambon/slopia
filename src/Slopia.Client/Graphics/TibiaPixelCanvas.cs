using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Slopia.Client.Graphics;

/// <summary>
/// Materiais físicos suportados pelo motor de Pixel Art estilo Tibia.
/// Cada material define sua própria curva de Color Ramping, contraste especular,
/// padrão de textura (clustering) e nível de dithering.
/// </summary>
public enum PixelMaterial
{
    Default = 0,
    Metal,
    Gold,
    Cloth,
    Leather,
    Skin,
    Fur,
    Scale,
    Bone,
    Slime,
    Stone,
    Wood,
    Crystal,
    Energy
}

/// <summary>
/// Rampa de 6 tons baseada em Teoria das Cores com Hue-Shifting (luz quente NW -> sombra fria SE):
/// DeepShadow -> Shadow -> MidShadow -> Base -> Highlight -> Specular + Outline seletivo.
/// </summary>
public readonly record struct PixelRamp(
    Color Outline,
    Color DeepShadow,
    Color Shadow,
    Color Base,
    Color Highlight,
    Color Specular)
{
    public static PixelRamp FromThreeTones(Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var specBoost = material switch
        {
            PixelMaterial.Metal or PixelMaterial.Gold or PixelMaterial.Crystal or PixelMaterial.Slime => 0.46f,
            PixelMaterial.Bone or PixelMaterial.Energy => 0.36f,
            PixelMaterial.Cloth or PixelMaterial.Fur => 0.18f,
            _ => 0.28f
        };

        var deepBoost = material switch
        {
            PixelMaterial.Metal or PixelMaterial.Gold => 0.44f,
            PixelMaterial.Skin => 0.26f,
            _ => 0.36f
        };

        var spec = TibiaPixelCanvas.HueShiftHighlight(light, specBoost);
        var hi = TibiaPixelCanvas.HueShiftHighlight(light, 0.08f);
        var sh = TibiaPixelCanvas.HueShiftShadow(dark, 0.12f);
        var deep = TibiaPixelCanvas.HueShiftShadow(dark, deepBoost);
        var outl = TibiaPixelCanvas.HueShiftShadow(dark, 0.72f);

        return new PixelRamp(outl, deep, sh, mid, hi, spec);
    }

    public static PixelRamp FromBaseColor(Color baseCol, PixelMaterial material = PixelMaterial.Default)
    {
        var hiAmt = material switch
        {
            PixelMaterial.Metal or PixelMaterial.Gold or PixelMaterial.Crystal => 0.38f,
            PixelMaterial.Cloth or PixelMaterial.Fur => 0.22f,
            _ => 0.28f
        };
        var shAmt = material switch
        {
            PixelMaterial.Metal or PixelMaterial.Gold => 0.42f,
            PixelMaterial.Skin => 0.28f,
            _ => 0.36f
        };

        var light = TibiaPixelCanvas.HueShiftHighlight(baseCol, hiAmt);
        var dark = TibiaPixelCanvas.HueShiftShadow(baseCol, shAmt);
        return FromThreeTones(light, baseCol, dark, material);
    }
}

/// <summary>
/// Canvas pixel-art 32-bit RGBA avançado em estilo e qualidade autêntica de Tibia:
/// - Perspectiva oblíqua 3/4 com luz direcional estrita NW (evitando Pillow Shading!)
/// - Color Theory & Color Ramping com Hue-Shifting (realces quentes, sombras frias)
/// - Material & Texture Rendering (Metal, Ouro, Tecido, Couro, Pele, Pelo, Escamas, Osso, Pedra, Madeira, Slime, Cristal)
/// - Pixel Clustering orgânico, Dithering seletivo (Bayer 4×4 apenas em transições foscas)
/// - Sombras projetadas (Cast Shadows) e oclusão entre camadas anatômicas
/// - Selective Outlining (Sel-Out sensível à luz NW/SE), Anti-Aliasing interno de pixel-art e Pixel Art Cleanup!
/// </summary>
public sealed class TibiaPixelCanvas
{
    public int Width { get; }
    public int Height { get; }
    public Color[] Pixels { get; }

    public TibiaPixelCanvas(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new Color[width * height];
    }

    public void Clear() => Array.Clear(Pixels);

    public void Clear(Color color) => Array.Fill(Pixels, color);

    public Color GetPixel(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return Color.Transparent;
        return Pixels[(y * Width) + x];
    }

    public void SetPixel(int x, int y, Color c)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return;
        Pixels[(y * Width) + x] = c;
    }

    public void BlendPixel(int x, int y, Color src)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height || src.A == 0)
            return;
        var idx = (y * Width) + x;
        if (src.A == 255)
        {
            Pixels[idx] = src;
            return;
        }

        var dst = Pixels[idx];
        var sa = src.A / 255f;
        var da = dst.A / 255f;
        var outA = sa + da * (1f - sa);
        if (outA <= 0.0001f)
        {
            Pixels[idx] = Color.Transparent;
            return;
        }

        var r = (src.R * sa + dst.R * da * (1f - sa)) / outA;
        var g = (src.G * sa + dst.G * da * (1f - sa)) / outA;
        var b = (src.B * sa + dst.B * da * (1f - sa)) / outA;
        Pixels[idx] = new Color((int)Math.Clamp(r, 0, 255), (int)Math.Clamp(g, 0, 255), (int)Math.Clamp(b, 0, 255), (int)Math.Clamp(outA * 255f, 0, 255));
    }

    public void FillRect(int x, int y, int w, int h, Color c)
    {
        for (var py = y; py < y + h; py++)
            for (var px = x; px < x + w; px++)
                BlendPixel(px, py, c);
    }

    public void FillRectNoisy(int x, int y, int w, int h, Color baseCol, int variance, int seed)
    {
        // Usa clusters 2×1/2×2 sutis para evitar ruído granulado artificial ("TV static")
        for (var py = y; py < y + h; py++)
        {
            for (var px = x; px < x + w; px++)
            {
                var cluster = (PixelHash(px >> 1, py >> 1, seed) % (variance * 2 + 1)) - variance;
                var micro = (PixelHash(px, py, seed + 7) % (Math.Max(1, variance / 2) * 2 + 1)) - (variance / 2);
                var delta = (int)(cluster * 0.72f + micro * 0.28f);
                var col = delta >= 0
                    ? HueShiftHighlight(baseCol, Math.Clamp(delta / 180f, 0f, 0.22f))
                    : HueShiftShadow(baseCol, Math.Clamp(-delta / 160f, 0f, 0.24f));
                BlendPixel(px, py, col);
            }
        }
    }

    public void DrawLine(int x0, int y0, int x1, int y1, Color c, int thickness = 1)
    {
        var dx = Math.Abs(x1 - x0);
        var dy = Math.Abs(y1 - y0);
        var sx = x0 < x1 ? 1 : -1;
        var sy = y0 < y1 ? 1 : -1;
        var err = dx - dy;

        while (true)
        {
            if (thickness <= 1)
            {
                BlendPixel(x0, y0, c);
            }
            else
            {
                var r = thickness / 2;
                for (var oy = -r; oy <= r; oy++)
                    for (var ox = -r; ox <= r; ox++)
                        if ((ox * ox) + (oy * oy) <= r * r + 1)
                            BlendPixel(x0 + ox, y0 + oy, c);
            }

            if (x0 == x1 && y0 == y1)
                break;

            var e2 = err * 2;
            if (e2 > -dy) { err -= dy; x0 += sx; }
            if (e2 < dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>
    /// Desenha uma linha de vinco / contorno interno seletivo (escurece pixels existentes com Hue-Shifting)
    /// para separar placas de armadura, dobras de tecido e músculos sem usar preto chapado.
    /// </summary>
    public void DrawCreaseLine(int x0, int y0, int x1, int y1, float strength = 0.36f)
    {
        var dx = Math.Abs(x1 - x0);
        var dy = Math.Abs(y1 - y0);
        var sx = x0 < x1 ? 1 : -1;
        var sy = y0 < y1 ? 1 : -1;
        var err = dx - dy;

        while (true)
        {
            var cur = GetPixel(x0, y0);
            if (cur.A >= 160)
                SetPixel(x0, y0, HueShiftShadow(cur, strength));

            if (x0 == x1 && y0 == y1)
                break;

            var e2 = err * 2;
            if (e2 > -dy) { err -= dy; x0 += sx; }
            if (e2 < dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>
    /// Projeta uma sombra de contato/oclusão sobre pixels opacos já pintados (ex.: aba do elmo sobre o rosto,
    /// cabeça sobre o pescoço/peito, ombreiras sobre o tronco, cinto sobre a túnica).
    /// Essencial para eliminar aspecto chapado e criar volume 3D autêntico estilo Tibia!
    /// </summary>
    public void ApplyCastShadowEllipse(float cx, float cy, float rx, float ry, float strength = 0.32f)
    {
        var minX = (int)MathF.Floor(cx - rx);
        var maxX = (int)MathF.Ceiling(cx + rx);
        var minY = (int)MathF.Floor(cy - ry);
        var maxY = (int)MathF.Ceiling(cy + ry);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var nx = (x - cx) / Math.Max(0.5f, rx);
                var ny = (y - cy) / Math.Max(0.5f, ry);
                var d2 = (nx * nx) + (ny * ny);
                if (d2 > 1f) continue;

                var cur = GetPixel(x, y);
                if (cur.A < 160) continue;

                var falloff = 1f - MathF.Sqrt(d2) * 0.45f;
                SetPixel(x, y, HueShiftShadow(cur, Math.Clamp(strength * falloff, 0.08f, 0.58f)));
            }
        }
    }

    public void ApplyCastShadowRect(int x, int y, int w, int h, float strength = 0.30f)
    {
        for (var py = y; py < y + h; py++)
        {
            for (var px = x; px < x + w; px++)
            {
                var cur = GetPixel(px, py);
                if (cur.A < 160) continue;
                SetPixel(px, py, HueShiftShadow(cur, strength));
            }
        }
    }

    public void FillCircle(float cx, float cy, float radius, Color c)
    {
        var r2 = radius * radius;
        var minX = (int)MathF.Floor(cx - radius);
        var maxX = (int)MathF.Ceiling(cx + radius);
        var minY = (int)MathF.Floor(cy - radius);
        var maxY = (int)MathF.Ceiling(cy + radius);
        for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                if ((dx * dx) + (dy * dy) <= r2)
                    BlendPixel(x, y, c);
            }
    }

    // Matriz ordenada Bayer 4×4 (0..15 / 16) para dithering artesanal seletivo
    private static readonly float[] Bayer4x4 =
    [
        0f / 16f,  8f / 16f,  2f / 16f, 10f / 16f,
        12f / 16f, 4f / 16f, 14f / 16f,  6f / 16f,
        3f / 16f, 11f / 16f,  1f / 16f,  9f / 16f,
        15f / 16f, 7f / 16f, 13f / 16f,  5f / 16f
    ];

    public static float BayerThreshold(int x, int y) =>
        Bayer4x4[((y & 3) << 2) | (x & 3)];

    /// <summary>
    /// Teoria das Cores (Hue-Shifting real em espaço HSL/RGB):
    /// - Realces deslocam suavemente a matiz em direção ao amarelo-dourado quente (~52°),
    ///   elevando luminosidade e preservando vivacidade sem "lavar" para branco cinzento.
    /// - Sombras deslocam a matiz em direção ao azul-índigo/violeta frio (~245°),
    ///   aprofundando contraste sem "sujar" para marrom/cinza morto.
    /// </summary>
    public static Color HueShiftHighlight(Color c, float amount = 0.24f)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        RgbToHsl(c, out var h, out var s, out var l);

        // Desloca matiz em direção ao amarelo quente (52°) pelo caminho mais curto
        const float warmHue = 52f;
        var dh = ShortestAngleDelta(h, warmHue);
        h = WrapHue(h + dh * amount * 0.34f);

        // Eleva luminosidade com curva suave e leve desaturação apenas no pico especular
        l = Math.Clamp(l + (1f - l) * amount * 0.78f, 0f, 0.97f);
        s = l > 0.80f
            ? Math.Clamp(s * (1f - amount * 0.22f), 0f, 1f)
            : Math.Clamp(s + (1f - s) * amount * 0.12f, 0f, 1f);

        var shifted = HslToRgb(h, s, l, c.A);
        // Sutil reforço quente no canal R/G típico da paleta medieval do Tibia
        return new Color(
            Math.Clamp((int)(shifted.R + amount * 10f), 0, 255),
            Math.Clamp((int)(shifted.G + amount * 6f), 0, 255),
            Math.Clamp((int)(shifted.B - amount * 4f), 0, 255),
            c.A);
    }

    public static Color HueShiftShadow(Color c, float amount = 0.32f)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        RgbToHsl(c, out var h, out var s, out var l);

        // Desloca matiz em direção ao índigo/violeta frio (248°)
        const float coolHue = 248f;
        var dh = ShortestAngleDelta(h, coolHue);
        h = WrapHue(h + dh * amount * 0.38f);

        // Reduz luminosidade e enriquece saturação em sombras médias (clássico em pixel-art!)
        l = Math.Clamp(l * (1f - amount * 0.76f), 0.04f, 1f);
        s = l < 0.18f
            ? Math.Clamp(s * 0.88f, 0f, 1f)
            : Math.Clamp(s + (1f - s) * amount * 0.16f, 0f, 0.92f);

        var shifted = HslToRgb(h, s, l, c.A);
        return new Color(
            Math.Clamp((int)(shifted.R - amount * 6f), 0, 255),
            Math.Clamp((int)(shifted.G - amount * 4f), 0, 255),
            Math.Clamp((int)(shifted.B + amount * 8f), 0, 255),
            c.A);
    }

    private static float WrapHue(float h)
    {
        h %= 360f;
        return h < 0f ? h + 360f : h;
    }

    private static float ShortestAngleDelta(float fromDeg, float toDeg)
    {
        var diff = ((toDeg - fromDeg + 540f) % 360f) - 180f;
        return diff;
    }

    private static void RgbToHsl(Color c, out float h, out float s, out float l)
    {
        var r = c.R / 255f;
        var g = c.G / 255f;
        var b = c.B / 255f;
        var max = MathF.Max(r, MathF.Max(g, b));
        var min = MathF.Min(r, MathF.Min(g, b));
        var delta = max - min;
        l = (max + min) * 0.5f;

        if (delta < 0.0001f)
        {
            h = 0f;
            s = 0f;
            return;
        }

        s = l > 0.5f ? delta / (2f - max - min) : delta / (max + min);
        if (max == r)
            h = 60f * (((g - b) / delta) + (g < b ? 6f : 0f));
        else if (max == g)
            h = 60f * (((b - r) / delta) + 2f);
        else
            h = 60f * (((r - g) / delta) + 4f);
    }

    private static Color HslToRgb(float h, float s, float l, byte a)
    {
        if (s <= 0.0001f)
        {
            var v = (int)Math.Clamp(l * 255f, 0, 255);
            return new Color(v, v, v, a);
        }

        var q = l < 0.5f ? l * (1f + s) : l + s - (l * s);
        var p = 2f * l - q;
        var hk = WrapHue(h) / 360f;

        static float Hue2Rgb(float pVal, float qVal, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return pVal + (qVal - pVal) * 6f * t;
            if (t < 0.5f) return qVal;
            if (t < 2f / 3f) return pVal + (qVal - pVal) * (2f / 3f - t) * 6f;
            return pVal;
        }

        var r = Hue2Rgb(p, q, hk + 1f / 3f);
        var g = Hue2Rgb(p, q, hk);
        var b = Hue2Rgb(p, q, hk - 1f / 3f);
        return new Color(
            (int)Math.Clamp(MathF.Round(r * 255f), 0, 255),
            (int)Math.Clamp(MathF.Round(g * 255f), 0, 255),
            (int)Math.Clamp(MathF.Round(b * 255f), 0, 255),
            a);
    }

    /// <summary>
    /// Iluminação direcional estrita NW 3/4 estilo Tibia (L = normalize(-0.70, -0.64, 0.32)).
    /// EVITA PILLOW SHADING: não ilumina o centro da forma de modo artificial; o pico de luz fica
    /// deslocado para o quadrante superior esquerdo, com sombra núcleo (core shadow) no quadrante
    /// inferior direito e sutil luz rebatida (rim light) apenas na extremidade SE.
    /// </summary>
    private static float ComputeDirectionalShade(float nx, float ny, float nz)
    {
        // Produto escalar com fonte de luz superior esquerda oblíqua 3/4 (Tibia standard!)
        var ndotl = (-nx * 0.70f) + (-ny * 0.64f) + (nz * 0.32f);
        // Sutil luz rebatida ambiente (bounce light) na borda extrema SE para separar silhuetas escuras
        if (nz < 0.36f && nx > 0.32f && ny > 0.32f)
            ndotl += 0.24f;
        return Math.Clamp(ndotl, -1f, 1f);
    }

    /// <summary>
    /// Amostragem de cor sensível ao Material & Textura (Pixel Clustering + Dithering controlado).
    /// - Metal/Gold/Crystal: bandas especulares limpas e alto contraste (sem dithering ruidoso!).
    /// - Scale: padrão escamado em losangos agrupados com brilho por escama.
    /// - Fur: tufos direcionais agrupados (1×3) quebrando a linha de terminação.
    /// - Cloth/Stone/Wood: dithering ordenado Bayer 4×4 suave apenas nas fronteiras de sombra.
    /// </summary>
    public static Color SampleMaterialShade(int x, int y, float shade, in PixelRamp ramp, PixelMaterial material)
    {
        var s = shade;

        switch (material)
        {
            case PixelMaterial.Metal:
            case PixelMaterial.Gold:
                // Curva especular metálica nítida: pico brilhante concentrado + banda escura de reflexão!
                // Sem dithering para manter clusters metálicos limpos e reluzentes (estilo Tibia Golden/Crown Armor).
                if (s > 0.60f) return ramp.Specular;
                if (s > 0.28f) return ramp.Highlight;
                if (s > -0.05f) return ramp.Base;
                if (s > -0.34f) return ramp.DeepShadow; // Banda escura de contraste metálico
                if (s > -0.52f) return ramp.Shadow;     // Leve reflexo rebatido no metal
                return ramp.DeepShadow;

            case PixelMaterial.Scale:
            {
                // Escamas imbricadas 3×3 (clustering de escamas dracônicas/reptilianas)
                var sx = (x + ((y / 3) & 1) * 2) % 4;
                var sy = y % 3;
                var scaleMod = (sx == 0 && sy == 0) ? 0.26f : (sy == 2 ? -0.24f : 0f);
                s += scaleMod;
                break;
            }

            case PixelMaterial.Fur:
            {
                // Tufos verticais de pelagem quebrando a linha de luz/sombra
                var tuft = ((PixelHash(x, y / 3, 913) % 100) / 100f - 0.5f) * 0.32f;
                s += tuft;
                break;
            }

            case PixelMaterial.Leather:
            {
                // Grão suave de couro em clusters 2×2
                var grain = ((PixelHash(x >> 1, y >> 1, 521) % 100) / 100f - 0.5f) * 0.14f;
                s += grain;
                break;
            }

            case PixelMaterial.Stone:
            case PixelMaterial.Wood:
            {
                var grain = material == PixelMaterial.Wood
                    ? ((PixelHash(x >> 2, y, 617) % 100) / 100f - 0.5f) * 0.22f
                    : ((PixelHash(x >> 1, y >> 1, 733) % 100) / 100f - 0.5f) * 0.24f;
                s += grain + (BayerThreshold(x, y) - 0.5f) * 0.14f;
                break;
            }

            case PixelMaterial.Slime:
            case PixelMaterial.Crystal:
                // Superfície vítrea/gelatinosa limpa com especular afiado
                if (s > 0.58f) return ramp.Specular;
                if (s > 0.20f) return ramp.Highlight;
                if (s > -0.20f) return ramp.Base;
                if (s > -0.52f) return ramp.Shadow;
                return ramp.DeepShadow;

            case PixelMaterial.Skin:
                // Pele limpa e expressiva sem ruído Bayer (apenas clustering suave)
                if (s > 0.66f) return ramp.Specular;
                if (s > 0.24f) return ramp.Highlight;
                if (s > -0.18f) return ramp.Base;
                if (s > -0.54f) return ramp.Shadow;
                return ramp.DeepShadow;

            case PixelMaterial.Cloth:
            default:
                // Dithering ordenado sutil apenas na zona de transição (evita aspecto "quadriculado" no meio)
                s += (BayerThreshold(x, y) - 0.5f) * 0.11f;
                break;
        }

        if (s > 0.64f) return ramp.Specular;
        if (s > 0.22f) return ramp.Highlight;
        if (s > -0.18f) return ramp.Base;
        if (s > -0.54f) return ramp.Shadow;
        return ramp.DeepShadow;
    }

    private static Color SampleFiveToneShading(int x, int y, float shade, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        return SampleMaterialShade(x, y, shade, ramp, material);
    }

    public void FillCircleShaded(float cx, float cy, float radius, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        var r2 = radius * radius;
        var minX = (int)MathF.Floor(cx - radius);
        var maxX = (int)MathF.Ceiling(cx + radius);
        var minY = (int)MathF.Floor(cy - radius);
        var maxY = (int)MathF.Ceiling(cy + radius);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                var d2 = (dx * dx) + (dy * dy);
                if (d2 > r2) continue;

                var nx = dx / Math.Max(1f, radius);
                var ny = dy / Math.Max(1f, radius);
                var nz = MathF.Sqrt(MathF.Max(0f, 1f - (nx * nx + ny * ny)));
                var shade = ComputeDirectionalShade(nx, ny, nz);
                BlendPixel(x, y, SampleMaterialShade(x, y, shade, ramp, material));
            }
        }
    }

    public void FillEllipse(float cx, float cy, float rx, float ry, Color c)
    {
        var minX = (int)MathF.Floor(cx - rx);
        var maxX = (int)MathF.Ceiling(cx + rx);
        var minY = (int)MathF.Floor(cy - ry);
        var maxY = (int)MathF.Ceiling(cy + ry);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var nx = (x - cx) / Math.Max(0.5f, rx);
                var ny = (y - cy) / Math.Max(0.5f, ry);
                if ((nx * nx) + (ny * ny) <= 1f)
                    BlendPixel(x, y, c);
            }
        }
    }

    public void FillEllipseShaded(float cx, float cy, float rx, float ry, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        var minX = (int)MathF.Floor(cx - rx);
        var maxX = (int)MathF.Ceiling(cx + rx);
        var minY = (int)MathF.Floor(cy - ry);
        var maxY = (int)MathF.Ceiling(cy + ry);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var nx = (x - cx) / Math.Max(0.5f, rx);
                var ny = (y - cy) / Math.Max(0.5f, ry);
                var d2 = (nx * nx) + (ny * ny);
                if (d2 > 1f) continue;

                var nz = MathF.Sqrt(MathF.Max(0f, 1f - d2));
                var shade = ComputeDirectionalShade(nx, ny, nz);
                BlendPixel(x, y, SampleMaterialShade(x, y, shade, ramp, material));
            }
        }
    }

    /// <summary>
    /// Desenha um aglomerado orgânico de folhagem estilo árvores do Tibia (pixel clustering de folhas +
    /// 6 tons com hue-shifting + micro-folhas sombreadas por baixo, sem Pillow Shading).
    /// </summary>
    public void FillLeafCluster(float cx, float cy, float rx, float ry, Color light, Color mid, Color dark, int seed)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, PixelMaterial.Cloth);
        var minX = (int)MathF.Floor(cx - rx - 2);
        var maxX = (int)MathF.Ceiling(cx + rx + 2);
        var minY = (int)MathF.Floor(cy - ry - 2);
        var maxY = (int)MathF.Ceiling(cy + ry + 2);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var nx = (x - cx) / Math.Max(1f, rx);
                var ny = (y - cy) / Math.Max(1f, ry);
                var jitter = ((PixelHash(x >> 1, y >> 1, seed) % 100) / 100f - 0.5f) * 0.36f;
                var d2 = (nx * nx) + (ny * ny) + jitter;
                if (d2 > 1f) continue;

                // Clusters de folhas 2×2 para textura orgânica de copa Tibia
                var cluster = ((PixelHash(x >> 1, y >> 1, seed + 19) % 100) / 100f - 0.5f) * 0.34f;
                var nz = MathF.Sqrt(MathF.Max(0f, 1f - Math.Min(1f, d2)));
                var shade = ComputeDirectionalShade(nx, ny, nz) + cluster;
                BlendPixel(x, y, SampleMaterialShade(x, y, shade, ramp, PixelMaterial.Cloth));
            }
        }
    }

    public void FillTriangle(float x0, float y0, float x1, float y1, float x2, float y2, Color c)
    {
        var minX = (int)MathF.Floor(MathF.Min(x0, MathF.Min(x1, x2)));
        var maxX = (int)MathF.Ceiling(MathF.Max(x0, MathF.Max(x1, x2)));
        var minY = (int)MathF.Floor(MathF.Min(y0, MathF.Min(y1, y2)));
        var maxY = (int)MathF.Ceiling(MathF.Max(y0, MathF.Max(y1, y2)));

        static float Edge(float ax, float ay, float bx, float by, float px, float py) =>
            (px - ax) * (by - ay) - (py - ay) * (bx - ax);

        var area = Edge(x0, y0, x1, y1, x2, y2);
        if (MathF.Abs(area) < 0.0001f) return;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5f;
                var py = y + 0.5f;
                var w0 = Edge(x1, y1, x2, y2, px, py);
                var w1 = Edge(x2, y2, x0, y0, px, py);
                var w2 = Edge(x0, y0, x1, y1, px, py);
                if ((area > 0 && w0 >= 0 && w1 >= 0 && w2 >= 0) ||
                    (area < 0 && w0 <= 0 && w1 <= 0 && w2 <= 0))
                {
                    BlendPixel(x, y, c);
                }
            }
        }
    }

    /// <summary>
    /// Triângulo com sombreamento direcional NW baseado em material (ideal para capas, asas, elmos pontudos, cristas e lâminas).
    /// </summary>
    public void FillTriangleShaded(float x0, float y0, float x1, float y1, float x2, float y2, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        var minX = (int)MathF.Floor(MathF.Min(x0, MathF.Min(x1, x2)));
        var maxX = (int)MathF.Ceiling(MathF.Max(x0, MathF.Max(x1, x2)));
        var minY = (int)MathF.Floor(MathF.Min(y0, MathF.Min(y1, y2)));
        var maxY = (int)MathF.Ceiling(MathF.Max(y0, MathF.Max(y1, y2)));
        var spanX = MathF.Max(1f, maxX - minX);
        var spanY = MathF.Max(1f, maxY - minY);

        static float Edge(float ax, float ay, float bx, float by, float px, float py) =>
            (px - ax) * (by - ay) - (py - ay) * (bx - ax);

        var area = Edge(x0, y0, x1, y1, x2, y2);
        if (MathF.Abs(area) < 0.0001f) return;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5f;
                var py = y + 0.5f;
                var w0 = Edge(x1, y1, x2, y2, px, py);
                var w1 = Edge(x2, y2, x0, y0, px, py);
                var w2 = Edge(x0, y0, x1, y1, px, py);
                if ((area > 0 && w0 >= 0 && w1 >= 0 && w2 >= 0) ||
                    (area < 0 && w0 <= 0 && w1 <= 0 && w2 <= 0))
                {
                    var nx = ((x - minX) / spanX) * 2f - 1f;
                    var ny = ((y - minY) / spanY) * 2f - 1f;
                    var shade = ComputeDirectionalShade(nx * 0.85f, ny * 0.85f, 0.45f);
                    BlendPixel(x, y, SampleMaterialShade(x, y, shade, ramp, material));
                }
            }
        }
    }

    public void FillRectShaded(int x, int y, int w, int h, Color light, Color mid, Color dark, int ditherSeed = 0, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        for (var py = 0; py < h; py++)
        {
            for (var px = 0; px < w; px++)
            {
                // Sombreamento cilíndrico/planar direcional NW (evita bloco plano!)
                var nx = w > 1 ? (px / (float)(w - 1)) * 2f - 1f : 0f;
                var ny = h > 1 ? (py / (float)(h - 1)) * 2f - 1f : 0f;
                var cylZ = MathF.Sqrt(MathF.Max(0.05f, 1f - Math.Min(0.95f, nx * nx * 0.72f)));
                var s = ComputeDirectionalShade(nx * 0.88f, ny * 0.56f, cylZ * 0.48f);
                if (ditherSeed != 0 && material is not (PixelMaterial.Metal or PixelMaterial.Gold or PixelMaterial.Skin))
                {
                    var n = ((PixelHash((x + px) >> 1, (y + py) >> 1, ditherSeed) & 7) - 3.5f) * 0.035f;
                    s += n;
                }
                BlendPixel(x + px, y + py, SampleMaterialShade(x + px, y + py, s, ramp, material));
            }
        }
    }

    /// <summary>
    /// Desenha um torso/couraça anatomicamente esculpido (ombros largos afunilando para a cintura +
    /// placas de peitoral ou tecido drapeado) — elimina o visual de "retângulo colado"!
    /// </summary>
    public void FillTaperedTorso(int cx, int topY, int topHalfW, int botHalfW, int height, Color light, Color mid, Color dark, PixelMaterial material)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        for (var row = 0; row < height; row++)
        {
            var t = height > 1 ? row / (float)(height - 1) : 0f;
            // Curva anatômica suave: ombros -> peito cheio -> cintura afunilada
            var curve = MathF.Sin(t * MathF.PI) * 0.8f;
            var halfW = topHalfW + (botHalfW - topHalfW) * t + curve;
            var minX = (int)MathF.Floor(cx - halfW);
            var maxX = (int)MathF.Ceiling(cx + halfW);

            for (var x = minX; x <= maxX; x++)
            {
                var nx = halfW > 0.5f ? (x - cx) / halfW : 0f;
                var ny = t * 2f - 1f;
                var nz = MathF.Sqrt(MathF.Max(0.05f, 1f - Math.Min(0.95f, nx * nx)));
                var shade = ComputeDirectionalShade(nx, ny * 0.55f, nz * 0.45f);
                BlendPixel(x, topY + row, SampleMaterialShade(x, topY + row, shade, ramp, material));
            }
        }
    }

    /// <summary>
    /// Desenha uma capa drapeada com ondas reais de tecido (cristas iluminadas + vales sombreados) e barra decorativa.
    /// </summary>
    public void FillDrapedCape(int cx, int topY, int topHalfW, int botHalfW, int height, int swayX, Color capeBase, Color trimColor, int foldCount = 3)
    {
        var ramp = PixelRamp.FromBaseColor(capeBase, PixelMaterial.Cloth);
        var trimRamp = PixelRamp.FromBaseColor(trimColor, PixelMaterial.Gold);
        for (var row = 0; row < height; row++)
        {
            var t = height > 1 ? row / (float)(height - 1) : 0f;
            var center = cx + swayX * t * t;
            var halfW = topHalfW + (botHalfW - topHalfW) * t;
            var minX = (int)MathF.Floor(center - halfW);
            var maxX = (int)MathF.Ceiling(center + halfW);

            for (var x = minX; x <= maxX; x++)
            {
                var nx = halfW > 0.5f ? (x - center) / halfW : 0f;
                var foldPhase = nx * foldCount * MathF.PI + t * 0.6f;
                var foldHeight = MathF.Cos(foldPhase);
                // Normal horizontal modulada pelas pregas do tecido
                var foldNx = Math.Clamp(nx * 0.72f + MathF.Sin(foldPhase) * 0.42f, -1f, 1f);
                var shade = ComputeDirectionalShade(foldNx, t * 0.65f - 0.35f, 0.38f + foldHeight * 0.14f);

                var isHem = row >= height - 3 && row <= height - 2;
                var col = isHem
                    ? SampleMaterialShade(x, topY + row, shade + 0.18f, trimRamp, PixelMaterial.Gold)
                    : SampleMaterialShade(x, topY + row, shade, ramp, PixelMaterial.Cloth);
                BlendPixel(x, topY + row, col);
            }
        }
    }

    /// <summary>
    /// Desenha uma cápsula/membro afunilado com iluminação direcional NW e material específico
    /// (ideal para braços, pernas, caudas, chifres, tentáculos e patas).
    /// </summary>
    public void FillTaperedCapsule(float x0, float y0, float x1, float y1, float r0, float r1, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        var ramp = PixelRamp.FromThreeTones(light, mid, dark, material);
        var maxR = MathF.Max(r0, r1);
        var minX = (int)MathF.Floor(MathF.Min(x0, x1) - maxR);
        var maxX = (int)MathF.Ceiling(MathF.Max(x0, x1) + maxR);
        var minY = (int)MathF.Floor(MathF.Min(y0, y1) - maxR);
        var maxY = (int)MathF.Ceiling(MathF.Max(y0, y1) + maxR);
        var vx = x1 - x0;
        var vy = y1 - y0;
        var len2 = vx * vx + vy * vy;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var t = len2 > 0.0001f ? Math.Clamp(((x - x0) * vx + (y - y0) * vy) / len2, 0f, 1f) : 0f;
                var r = r0 + (r1 - r0) * t;
                var cx = x0 + vx * t;
                var cy = y0 + vy * t;
                var dx = x - cx;
                var dy = y - cy;
                var d2 = dx * dx + dy * dy;
                var r2 = r * r;
                if (d2 > r2) continue;

                var nx = dx / Math.Max(0.8f, r);
                var ny = dy / Math.Max(0.8f, r);
                var nz = MathF.Sqrt(MathF.Max(0f, 1f - (d2 / Math.Max(0.01f, r2))));
                var shade = ComputeDirectionalShade(nx, ny, nz);
                BlendPixel(x, y, SampleMaterialShade(x, y, shade, ramp, material));
            }
        }
    }

    public void FillCapsuleShaded(float x0, float y0, float x1, float y1, float radius, Color light, Color mid, Color dark, PixelMaterial material = PixelMaterial.Default)
    {
        FillTaperedCapsule(x0, y0, x1, y1, radius, radius, light, mid, dark, material);
    }

    /// <summary>
    /// Desenha uma lâmina metálica esculpida (espada, katana, machado, adaga) com fio especular NW,
    /// sulco central (fuller) e dorso sombreado SE — estilo armas icônicas do Tibia (Magic Sword, Giant Sword)!
    /// </summary>
    public void DrawMetallicBlade(float x0, float y0, float x1, float y1, float halfWidth, Color bladeMid, Color edgeGlow)
    {
        var ramp = PixelRamp.FromBaseColor(bladeMid, PixelMaterial.Metal);
        var vx = x1 - x0;
        var vy = y1 - y0;
        var len = MathF.Sqrt(vx * vx + vy * vy);
        if (len < 1f) return;
        var ux = vx / len;
        var uy = vy / len;
        // Normal perpendicular apontando para o lado superior-esquerdo (fio iluminado)
        var pxNorm = -uy;
        var pyNorm = ux;
        if (pxNorm + pyNorm > 0f) { pxNorm = -pxNorm; pyNorm = -pyNorm; }

        var steps = (int)MathF.Ceiling(len * 2f);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var taper = t > 0.78f ? (1f - (t - 0.78f) / 0.22f) : 1f;
            var hw = MathF.Max(0.6f, halfWidth * taper);
            var cx = x0 + vx * t;
            var cy = y0 + vy * t;

            for (var w = -hw; w <= hw; w += 0.55f)
            {
                var bx = (int)MathF.Round(cx + pxNorm * w);
                var by = (int)MathF.Round(cy + pyNorm * w);
                var side = w / MathF.Max(0.5f, hw); // +1 = fio NW iluminado, -1 = dorso SE sombreado

                Color col;
                if (side > 0.45f)
                    col = t > 0.85f ? edgeGlow : ramp.Specular;
                else if (side > 0.05f)
                    col = ramp.Highlight;
                else if (side > -0.25f)
                    col = ramp.DeepShadow; // Sulco central (fuller)
                else
                    col = ramp.Shadow;

                BlendPixel(bx, by, col);
            }
        }
    }

    public void DrawRing(float cx, float cy, float outerR, float innerR, Color c)
    {
        var rOut2 = outerR * outerR;
        var rIn2 = innerR * innerR;
        var minX = (int)MathF.Floor(cx - outerR);
        var maxX = (int)MathF.Ceiling(cx + outerR);
        var minY = (int)MathF.Floor(cy - outerR);
        var maxY = (int)MathF.Ceiling(cy + outerR);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                var d2 = (dx * dx) + (dy * dy);
                if (d2 <= rOut2 && d2 >= rIn2)
                    BlendPixel(x, y, c);
            }
        }
    }

    /// <summary>
    /// Desenha um bloco arquitetônico em perspectiva oblíqua 3/4 estilo Tibia
    /// (topo iluminado + face frontal detalhada com Hue-Shifting + sombra lateral direita + chanfro especular).
    /// </summary>
    public void DrawTibia34Block(int x, int y, int w, int topH, int frontH, Color topCol, Color frontCol, Color sideCol, Color outlineCol)
    {
        // Topo iluminado com leve gradiente direcional NW
        var topLit = HueShiftHighlight(topCol, 0.22f);
        var topDark = HueShiftShadow(topCol, 0.14f);
        FillRectShaded(x, y, w, topH, topLit, topCol, topDark, ditherSeed: 17, PixelMaterial.Stone);

        // Face frontal sombreada com textura de alvenaria
        var frontLit = HueShiftHighlight(frontCol, 0.14f);
        var frontDark = HueShiftShadow(frontCol, 0.24f);
        FillRectShaded(x, y + topH, w, frontH, frontLit, frontCol, frontDark, ditherSeed: 29, PixelMaterial.Stone);

        // Chanfro lateral direito mais escuro (sensação 3D oblíqua 3/4)
        FillRect(x + w - 3, y + 1, 3, topH + frontH - 1, sideCol);
        // Sombra projetada da cornija sobre o topo da face frontal
        ApplyCastShadowRect(x + 1, y + topH + 1, w - 4, 2, 0.26f);

        // Realce especular no topo esquerdo e quina frontal
        DrawLine(x + 1, y + 1, x + w - 3, y + 1, HueShiftHighlight(topCol, 0.36f));
        DrawLine(x + 1, y + topH, x + w - 3, y + topH, HueShiftHighlight(frontCol, 0.26f));

        // Contorno seletivo (NW mais suave, SE mais escuro)
        var nwOutline = LerpColor(outlineCol, HueShiftShadow(topCol, 0.62f), 0.45f);
        for (var px = x; px < x + w; px++)
        {
            BlendPixel(px, y, nwOutline);
            BlendPixel(px, y + topH + frontH - 1, outlineCol);
        }
        for (var py = y; py < y + topH + frontH; py++)
        {
            BlendPixel(x, py, nwOutline);
            BlendPixel(x + w - 1, py, outlineCol);
        }
    }

    /// <summary>
    /// Selective Outlining (Contorno Seletivo / Sel-Out) sensível à luz NW/SE estilo pixel-art Tibia:
    /// - Bordas voltadas para a luz (topo/esquerda) recebem contorno colorido mais claro e harmonizado com o material.
    /// - Bordas na sombra (base/direita) recebem contorno profundo e nítido para destacar a silhueta.
    /// - Evita "doubles" grossos em diagonais e preserva halos translúcidos!
    /// </summary>
    public void AddOutlineInRect(int rx, int ry, int rw, int rh, Color outlineColor)
    {
        AddSelectiveOutlineInRect(rx, ry, rw, rh, outlineColor);
    }

    public void AddSelectiveOutlineInRect(int rx, int ry, int rw, int rh, Color outlineColor)
    {
        rx = Math.Clamp(rx, 0, Width - 1);
        ry = Math.Clamp(ry, 0, Height - 1);
        rw = Math.Clamp(rw, 0, Width - rx);
        rh = Math.Clamp(rh, 0, Height - ry);
        if (rw <= 0 || rh <= 0) return;

        var copy = new Color[rw * rh];
        for (var y = 0; y < rh; y++)
            for (var x = 0; x < rw; x++)
                copy[(y * rw) + x] = GetPixel(rx + x, ry + y);

        for (var y = 0; y < rh; y++)
        {
            for (var x = 0; x < rw; x++)
            {
                if (copy[(y * rw) + x].A >= 160) continue;

                // Verifica 4-vizinhos ortogonais e mede direção da borda em relação à luz NW
                var hasUp = y > 0 && copy[((y - 1) * rw) + x].A >= 160;
                var hasDown = y + 1 < rh && copy[((y + 1) * rw) + x].A >= 160;
                var hasLeft = x > 0 && copy[(y * rw) + x - 1].A >= 160;
                var hasRight = x + 1 < rw && copy[(y * rw) + x + 1].A >= 160;

                if (!hasUp && !hasDown && !hasLeft && !hasRight)
                    continue;

                // Amostra o vizinho opaco prioritário
                Color sample = hasDown ? copy[((y + 1) * rw) + x]
                    : (hasRight ? copy[(y * rw) + x + 1]
                    : (hasUp ? copy[((y - 1) * rw) + x] : copy[(y * rw) + x - 1]));

                // Vetor normal apontando para fora do sprite:
                // Se hasDown ou hasRight (o sprite está abaixo/à direita), este pixel de contorno está no lado NW (iluminado)!
                var lightExposure = 0f;
                if (hasDown) lightExposure += 0.55f;
                if (hasRight) lightExposure += 0.45f;
                if (hasUp) lightExposure -= 0.55f;
                if (hasLeft) lightExposure -= 0.45f;

                // Sel-out dinâmico:
                // Lado NW iluminado -> 54% sombra profunda do próprio material + 46% contorno base (suave e luminoso!)
                // Lado SE sombreado -> 20% sombra do material + 80% contorno profundo (silhueta firme e ancorada!)
                var materialBlend = lightExposure > 0.1f ? 0.54f : (lightExposure < -0.1f ? 0.20f : 0.36f);
                var shadowDepth = lightExposure > 0.1f ? 0.56f : 0.76f;
                var tinted = LerpColor(outlineColor, HueShiftShadow(sample, shadowDepth), materialBlend);
                SetPixel(rx + x, ry + y, new Color(tinted.R, tinted.G, tinted.B, (byte)255));
            }
        }
    }

    /// <summary>
    /// Pixel Art Cleanup + Anti-Aliasing Interno (AA) de acabamento final em cada célula de sprite:
    /// 1. Remove pixels órfãos isolados (ruído 1px cercado por outra cor uniforme).
    /// 2. Suaviza degraus internos de alto contraste (jaggies) inserindo tom intermediário harmonizado
    ///    estritamente dentro da silhueta opaca (sem borrar bordas transparentes!).
    /// </summary>
    public void RefinePixelArtInRect(int rx, int ry, int rw, int rh, bool applyInternalAA = true)
    {
        rx = Math.Clamp(rx, 1, Width - 2);
        ry = Math.Clamp(ry, 1, Height - 2);
        rw = Math.Clamp(rw, 0, Width - rx - 1);
        rh = Math.Clamp(rh, 0, Height - ry - 1);
        if (rw <= 2 || rh <= 2) return;

        var copy = new Color[Width * Height];
        Array.Copy(Pixels, copy, Pixels.Length);

        static int ColorDistSq(Color a, Color b)
        {
            var dr = a.R - b.R;
            var dg = a.G - b.G;
            var db = a.B - b.B;
            return dr * dr + dg * dg + db * db;
        }

        // Passo 1: Cleanup de pixels órfãos isolados (mantém detalhes intencionais como olhos/faíscas brilhantes)
        for (var y = ry; y < ry + rh; y++)
        {
            for (var x = rx; x < rx + rw; x++)
            {
                var c = copy[(y * Width) + x];
                if (c.A < 220) continue;

                // Preserva realces especulares puros (olhos, brilho metálico 1px, estrelas)
                var lum = (c.R * 3 + c.G * 6 + c.B) / 10;
                if (lum > 235) continue;

                var n = copy[((y - 1) * Width) + x];
                var s = copy[((y + 1) * Width) + x];
                var w = copy[(y * Width) + (x - 1)];
                var e = copy[(y * Width) + (x + 1)];

                if (n.A < 220 || s.A < 220 || w.A < 220 || e.A < 220)
                    continue;

                // Se os 4 vizinhos são muito similares entre si, mas o centro diverge moderadamente (ruído órfão),
                // harmoniza o pixel órfão com o cluster vizinho
                if (ColorDistSq(n, s) < 420 && ColorDistSq(w, e) < 420 && ColorDistSq(n, w) < 520)
                {
                    var dCenter = ColorDistSq(c, n);
                    if (dCenter is > 1600 and < 18000)
                    {
                        SetPixel(x, y, LerpColor(c, n, 0.65f));
                    }
                }
            }
        }

        if (!applyInternalAA) return;

        // Passo 2: Anti-Aliasing interno suave em cantos côncavos de alto contraste (reduz "escadinha" / jaggies)
        Array.Copy(Pixels, copy, Pixels.Length);
        for (var y = ry; y < ry + rh; y++)
        {
            for (var x = rx; x < rx + rw; x++)
            {
                var c = copy[(y * Width) + x];
                if (c.A < 240) continue;

                var n = copy[((y - 1) * Width) + x];
                var s = copy[((y + 1) * Width) + x];
                var w = copy[(y * Width) + (x - 1)];
                var e = copy[(y * Width) + (x + 1)];
                if (n.A < 240 || s.A < 240 || w.A < 240 || e.A < 240) continue;

                // Detecta canto L de fronteira entre dois clusters distintos (ex.: N≈W ≠ S≈E e C≈S)
                if (ColorDistSq(n, w) < 350 && ColorDistSq(s, e) < 350 && ColorDistSq(n, s) > 4800)
                {
                    if (ColorDistSq(c, s) < 600)
                        SetPixel(x, y, LerpColor(c, n, 0.32f));
                }
                else if (ColorDistSq(n, e) < 350 && ColorDistSq(s, w) < 350 && ColorDistSq(n, s) > 4800)
                {
                    if (ColorDistSq(c, s) < 600)
                        SetPixel(x, y, LerpColor(c, n, 0.32f));
                }
            }
        }
    }

    public void BlitFrom(TibiaPixelCanvas src, int dstX, int dstY, bool flipX = false)
    {
        for (var y = 0; y < src.Height; y++)
        {
            for (var x = 0; x < src.Width; x++)
            {
                var sx = flipX ? (src.Width - 1 - x) : x;
                var c = src.Pixels[(y * src.Width) + sx];
                if (c.A > 0)
                    BlendPixel(dstX + x, dstY + y, c);
            }
        }
    }

    /// <summary>
    /// Desenha um buffer RGBA 32-bit (ex.: vindo do <see cref="Slopia.Core.Sprites.OtspSpritePack"/>) com
    /// recorte de origem opcional, escala nearest-neighbor nítida, flip horizontal e tintagem opcional.
    /// </summary>
    public void BlitRgba(
        byte[] rgba,
        int srcWidth,
        int srcHeight,
        int dstX,
        int dstY,
        int dstW,
        int dstH,
        int srcX = 0,
        int srcY = 0,
        int srcW = -1,
        int srcH = -1,
        Color? tint = null,
        float tintStrength = 0f,
        bool flipX = false,
        byte alphaScale = 255)
    {
        if (rgba.Length == 0 || srcWidth <= 0 || srcHeight <= 0 || dstW <= 0 || dstH <= 0)
            return;

        if (srcW <= 0) srcW = srcWidth - srcX;
        if (srcH <= 0) srcH = srcHeight - srcY;
        if (srcW <= 0 || srcH <= 0)
            return;

        var hasTint = tint.HasValue && tintStrength > 0.001f;
        var tc = tint ?? Color.White;
        var ts = Math.Clamp(tintStrength, 0f, 1f);

        for (var dy = 0; dy < dstH; dy++)
        {
            var py = dstY + dy;
            if (py < 0 || py >= Height)
                continue;

            var sy = srcY + (dy * srcH) / dstH;
            if (sy < 0 || sy >= srcHeight)
                continue;

            for (var dx = 0; dx < dstW; dx++)
            {
                var px = dstX + dx;
                if (px < 0 || px >= Width)
                    continue;

                var rawDx = flipX ? (dstW - 1 - dx) : dx;
                var sx = srcX + (rawDx * srcW) / dstW;
                if (sx < 0 || sx >= srcWidth)
                    continue;

                var idx = (sy * srcWidth + sx) * 4;
                var a = rgba[idx + 3];
                if (a == 0)
                    continue;

                var r = rgba[idx];
                var g = rgba[idx + 1];
                var b = rgba[idx + 2];

                if (hasTint)
                {
                    // Mistura suave entre a cor original da pixel art e a cor multiplicada pelo tint do bioma/variante
                    var mr = (r * tc.R) / 255f;
                    var mg = (g * tc.G) / 255f;
                    var mb = (b * tc.B) / 255f;
                    r = (byte)Math.Clamp((int)(r + (mr - r) * ts), 0, 255);
                    g = (byte)Math.Clamp((int)(g + (mg - g) * ts), 0, 255);
                    b = (byte)Math.Clamp((int)(b + (mb - b) * ts), 0, 255);
                }

                var outA = alphaScale == 255 ? a : (byte)((a * alphaScale) / 255);
                BlendPixel(px, py, new Color(r, g, b, outA));
            }
        }
    }

    /// <summary>
    /// Encaixa os pixels opacos de uma sprite OTSP preservando a proporção (aspect ratio),
    /// centralizando horizontalmente e alinhando na base (pés no chão) ou no centro da célula!
    /// </summary>
    public void BlitRgbaFitted(
        byte[] rgba,
        int srcWidth,
        int srcHeight,
        int targetX,
        int targetY,
        int targetW,
        int targetH,
        bool alignBottom = true,
        Color? tint = null,
        float tintStrength = 0f,
        bool flipX = false,
        float maxScale = 2.0f)
    {
        var (bx, by, bw, bh) = Slopia.Core.Sprites.OtspSpritePack.ComputeOpaqueBounds(rgba, srcWidth, srcHeight);
        if (bw <= 0 || bh <= 0)
            return;

        var scale = Math.Min((float)targetW / bw, (float)targetH / bh);
        scale = Math.Min(scale, maxScale);
        var drawW = Math.Max(1, (int)MathF.Round(bw * scale));
        var drawH = Math.Max(1, (int)MathF.Round(bh * scale));

        var dx = targetX + (targetW - drawW) / 2;
        var dy = alignBottom
            ? (targetY + targetH - drawH)
            : (targetY + (targetH - drawH) / 2);

        BlitRgba(rgba, srcWidth, srcHeight, dx, dy, drawW, drawH, bx, by, bw, bh, tint, tintStrength, flipX);
    }

    /// <summary>
    /// Recolore um efeito mágico do OTSP preservando a luminância original (silhueta, faíscas e núcleo branco)
    /// mapeada para a rampa (dark -> primary -> secondary -> accent) única de cada habilidade!
    /// </summary>
    public void BlitRgbaPaletteMapped(
        byte[] rgba,
        int srcWidth,
        int srcHeight,
        int dstX,
        int dstY,
        int dstW,
        int dstH,
        Color primary,
        Color secondary,
        Color accent,
        byte alphaScale = 255,
        bool flipX = false)
    {
        if (rgba.Length == 0 || srcWidth <= 0 || srcHeight <= 0 || dstW <= 0 || dstH <= 0)
            return;

        var dark = HueShiftShadow(primary, 0.45f);
        for (var dy = 0; dy < dstH; dy++)
        {
            var py = dstY + dy;
            if (py < 0 || py >= Height) continue;
            var sy = (dy * srcHeight) / dstH;

            for (var dx = 0; dx < dstW; dx++)
            {
                var px = dstX + dx;
                if (px < 0 || px >= Width) continue;
                var rawDx = flipX ? (dstW - 1 - dx) : dx;
                var sx = (rawDx * srcWidth) / dstW;

                var idx = (sy * srcWidth + sx) * 4;
                var a = rgba[idx + 3];
                if (a == 0) continue;

                var lum = (rgba[idx] * 0.299f + rgba[idx + 1] * 0.587f + rgba[idx + 2] * 0.114f) / 255f;
                Color mapped;
                if (lum < 0.30f)
                    mapped = LerpColor(dark, primary, lum / 0.30f);
                else if (lum < 0.65f)
                    mapped = LerpColor(primary, secondary, (lum - 0.30f) / 0.35f);
                else if (lum < 0.88f)
                    mapped = LerpColor(secondary, accent, (lum - 0.65f) / 0.23f);
                else
                    mapped = LerpColor(accent, Color.White, (lum - 0.88f) / 0.12f);

                var outA = alphaScale == 255 ? a : (byte)((a * alphaScale) / 255);
                BlendPixel(px, py, new Color(mapped.R, mapped.G, mapped.B, outA));
            }
        }
    }

    public Texture2D ToTexture2D(GraphicsDevice device)
    {
        var tex = new Texture2D(device, Width, Height, mipmap: false, SurfaceFormat.Color);
        tex.SetData(Pixels);
        return tex;
    }

    /// <summary>
    /// Eleva o atlas pixel-art para resolução 2× HD (ex.: 32×32 → 64×64, 32×48 → 64×96) com:
    /// 1) Scale2x / EPX consciente de bordas (suaviza diagonais sem borrar, respeitando os limites de cada célula do atlas para ZERO sangramento!);
    /// 2) Relevo direcional 2.5D HD (luz quente NW + sombra fria SE + micro-chanfro especular de silhueta).
    /// <summary>
    /// Duplica o canvas em escala inteira exata 2× (1 pixel 32×32 -> bloco nítido 2×2 em 64×64)
    /// preservando 100% os pixels originais desenhados à mão dos sprites do Tibia sem qualquer borramento ou filtro.
    /// </summary>
    public TibiaPixelCanvas UpscaleExact2x()
    {
        var dst = new TibiaPixelCanvas(Width * 2, Height * 2);
        for (var y = 0; y < Height; y++)
        {
            var dy = y * 2;
            var srcRow = y * Width;
            var dstRow0 = dy * dst.Width;
            var dstRow1 = (dy + 1) * dst.Width;
            for (var x = 0; x < Width; x++)
            {
                var p = Pixels[srcRow + x];
                var dx = x * 2;
                dst.Pixels[dstRow0 + dx] = p;
                dst.Pixels[dstRow0 + dx + 1] = p;
                dst.Pixels[dstRow1 + dx] = p;
                dst.Pixels[dstRow1 + dx + 1] = p;
            }
        }
        return dst;
    }

    /// <summary>
    /// Eleva o canvas para resolução 2.5D HD 2× detalhada (refinamento de curvas xBR/EPX com preservação
    /// estrita de contornos escuros 1px + micro-sombreamento direcional 2.5D NW→SE + wrapEdges seamless em terrenos!).
    /// Pré-calculado uma única vez no carregamento (0 ms por quadro em 60 FPS!).
    /// </summary>
    public TibiaPixelCanvas UpscaleToHd25D(int cellW = 0, int cellH = 0, float reliefStrength = 0.26f, bool wrapEdges = false)
    {
        var cw = cellW > 0 ? cellW : Width;
        var ch = cellH > 0 ? cellH : Height;
        var dst = new TibiaPixelCanvas(Width * 2, Height * 2);

        static bool IsDarkOutline(Color col) => col.A >= 180 && col.R < 34 && col.G < 34 && col.B < 40;

        static bool ColorNear(Color a, Color b)
        {
            if (a.A < 24 && b.A < 24) return true;
            if (a.A < 24 || b.A < 24) return false;
            return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 34;
        }

        static Color SculptCorner(Color center, Color side1, Color side2)
        {
            var avg = new Color(
                (byte)((side1.R + side2.R) >> 1),
                (byte)((side1.G + side2.G) >> 1),
                (byte)((side1.B + side2.B) >> 1),
                (byte)((side1.A + side2.A) >> 1));
            // Mantém nitidez alta (82% diagonal esculpida + 18% núcleo) sem borrar contornos!
            return LerpColor(center, avg, 0.82f);
        }

        for (var y = 0; y < Height; y++)
        {
            var cy0 = (y / ch) * ch;
            var cy1 = Math.Min(Height - 1, cy0 + ch - 1);
            var yUp = y > cy0 ? y - 1 : (wrapEdges ? cy1 : cy0);
            var yDn = y < cy1 ? y + 1 : (wrapEdges ? cy0 : cy1);

            for (var x = 0; x < Width; x++)
            {
                var cx0 = (x / cw) * cw;
                var cx1 = Math.Min(Width - 1, cx0 + cw - 1);
                var xLt = x > cx0 ? x - 1 : (wrapEdges ? cx1 : cx0);
                var xRt = x < cx1 ? x + 1 : (wrapEdges ? cx0 : cx1);

                var p = Pixels[y * Width + x];
                var a = Pixels[yUp * Width + x];  // Norte
                var b = Pixels[y * Width + xRt];  // Leste
                var c = Pixels[y * Width + xLt];  // Oeste
                var d = Pixels[yDn * Width + x];  // Sul

                Color e0 = p, e1 = p, e2 = p, e3 = p;
                // Preserva contornos pretos 1px intactos enquanto esculpe curvas internas e diagonais em 2.5D HD!
                if (!IsDarkOutline(p) && !ColorNear(c, b) && !ColorNear(a, d))
                {
                    if (ColorNear(a, c) && !IsDarkOutline(a)) e0 = SculptCorner(p, a, c);
                    if (ColorNear(a, b) && !IsDarkOutline(a)) e1 = SculptCorner(p, a, b);
                    if (ColorNear(d, c) && !IsDarkOutline(d)) e2 = SculptCorner(p, d, c);
                    if (ColorNear(d, b) && !IsDarkOutline(d)) e3 = SculptCorner(p, d, b);
                }

                var dx = x * 2;
                var dy = y * 2;
                dst.Pixels[dy * dst.Width + dx] = e0;
                dst.Pixels[dy * dst.Width + dx + 1] = e1;
                dst.Pixels[(dy + 1) * dst.Width + dx] = e2;
                dst.Pixels[(dy + 1) * dst.Width + dx + 1] = e3;
            }
        }

        if (reliefStrength > 0.01f)
            dst.Apply25DMicroRelief(cw * 2, ch * 2, reliefStrength, wrapEdges);

        return dst;
    }

    /// <summary>
    /// Aplica a paleta mestre unificada do Tibia clássico (saturação controlada nos terrenos,
    /// luz quente NW e sombras levemente frias SE) garantindo coesão visual entre todos os atlas.
    /// </summary>
    public void ApplyTibiaMasterPaletteGrade(bool isGround)
    {
        var satScale = isGround ? 0.84f : 0.96f;
        var contrast = isGround ? 1.08f : 1.05f;
        var lumaShift = isGround ? -0.025f : 0.005f;

        for (var i = 0; i < Pixels.Length; i++)
        {
            var p = Pixels[i];
            if (p.A < 24)
                continue;

            // Preserva contornos quase pretos (característica marcante do pixel art do Tibia)
            if (p.R < 26 && p.G < 26 && p.B < 30)
                continue;

            var r = p.R / 255f;
            var g = p.G / 255f;
            var b = p.B / 255f;

            var luma = 0.299f * r + 0.587f * g + 0.114f * b;

            // Ajusta saturação em direção à luminância (terrenos menos "neon", mais terrosos estilo Tibia)
            r = luma + (r - luma) * satScale;
            g = luma + (g - luma) * satScale;
            b = luma + (b - luma) * satScale;

            // Curva de contraste centrada em 0.48 + leve calor nos médios/claros e sombra fria nos escuros
            r = (r - 0.48f) * contrast + 0.48f + lumaShift;
            g = (g - 0.48f) * contrast + 0.48f + lumaShift;
            b = (b - 0.48f) * contrast + 0.48f + lumaShift;

            if (luma > 0.55f)
            {
                r += 0.014f;
                g += 0.006f;
                b -= 0.008f;
            }
            else if (luma < 0.35f)
            {
                r -= 0.008f;
                b += 0.010f;
            }

            Pixels[i] = new Color(
                Math.Clamp((int)MathF.Round(r * 255f), 0, 255),
                Math.Clamp((int)MathF.Round(g * 255f), 0, 255),
                Math.Clamp((int)MathF.Round(b * 255f), 0, 255),
                (int)p.A);
        }
    }

    /// <summary>
    /// Harmoniza sprite-sheets externos (ex.: monstros PNG 64×64/96×96) para a MESMA grade
    /// pixel-art crocante 2×2, paleta mestre e contorno escuro 1px (2px em HD) das criaturas OTSP do Tibia!
    /// </summary>
    public void SnapAndOutlineTibiaSprite(int nativeCellSize = 32)
    {
        if (Width < 16 || Height < 16 || nativeCellSize < 16)
            return;

        var step = Math.Max(2, Width / nativeCellSize);
        var lowW = Math.Max(1, Width / step);
        var lowH = Math.Max(1, Height / step);
        var low = new Color[lowW * lowH];

        // 1. Quantiza para a grade nativa 32×32 (ou 48×48 em chefes) com preservação de pixels sólidos
        for (var ly = 0; ly < lowH; ly++)
        {
            for (var lx = 0; lx < lowW; lx++)
            {
                var rSum = 0;
                var gSum = 0;
                var bSum = 0;
                var solidCount = 0;
                var total = step * step;

                for (var sy = 0; sy < step; sy++)
                {
                    var py = Math.Min(Height - 1, ly * step + sy);
                    for (var sx = 0; sx < step; sx++)
                    {
                        var px = Math.Min(Width - 1, lx * step + sx);
                        var c = Pixels[py * Width + px];
                        if (c.A >= 110)
                        {
                            rSum += c.R;
                            gSum += c.G;
                            bSum += c.B;
                            solidCount++;
                        }
                    }
                }

                if (solidCount * 2 >= total && solidCount > 0)
                {
                    // Quantização sutil de paleta (estilo rampa de 6 tons Tibia) para remover ruído fotográfico
                    var rr = ((rSum / solidCount + 4) / 8) * 8;
                    var gg = ((gSum / solidCount + 4) / 8) * 8;
                    var bb = ((bSum / solidCount + 4) / 8) * 8;
                    low[ly * lowW + lx] = new Color(Math.Clamp(rr, 0, 255), Math.Clamp(gg, 0, 255), Math.Clamp(bb, 0, 255), 255);
                }
                else
                {
                    low[ly * lowW + lx] = Color.Transparent;
                }
            }
        }

        // 2. Aplica contorno 1px estilo Tibia autêntico (#121218) ao redor da silhueta nativa
        var outlined = (Color[])low.Clone();
        var outlineCol = new Color(18, 18, 24, 255);
        for (var ly = 0; ly < lowH; ly++)
        {
            for (var lx = 0; lx < lowW; lx++)
            {
                if (low[ly * lowW + lx].A >= 128)
                    continue;

                var adj =
                    (lx > 0 && low[ly * lowW + (lx - 1)].A >= 128) ||
                    (lx + 1 < lowW && low[ly * lowW + (lx + 1)].A >= 128) ||
                    (ly > 0 && low[(ly - 1) * lowW + lx].A >= 128) ||
                    (ly + 1 < lowH && low[(ly + 1) * lowW + lx].A >= 128);
                if (adj)
                    outlined[ly * lowW + lx] = outlineCol;
            }
        }

        // 3. Reprojeta em blocos inteiros nítidos (step × step) + paleta mestre Tibia
        Clear();
        for (var ly = 0; ly < lowH; ly++)
        {
            for (var lx = 0; lx < lowW; lx++)
            {
                var c = outlined[ly * lowW + lx];
                if (c.A < 32)
                    continue;
                for (var sy = 0; sy < step; sy++)
                {
                    var py = ly * step + sy;
                    if (py >= Height) break;
                    for (var sx = 0; sx < step; sx++)
                    {
                        var px = lx * step + sx;
                        if (px >= Width) break;
                        Pixels[py * Width + px] = c;
                    }
                }
            }
        }

        ApplyTibiaMasterPaletteGrade(isGround: false);
    }

    /// <summary>
    /// Aplica micro-sombreamento de relevo 2.5D HD (luz quente NW → sombra fria SE + realce de bordas)
    /// respeitando rigorosamente os limites de cada célula (cellW × cellH) do atlas!
    /// Quando <paramref name="wrapEdges"/> é true (pisos contínuos), envolve as bordas da célula sem gerar divisórias entre tiles!
    /// </summary>
    public void Apply25DMicroRelief(int cellW = 0, int cellH = 0, float strength = 0.24f, bool wrapEdges = false)
    {
        if (strength <= 0.01f || Width < 4 || Height < 4)
            return;

        var cw = cellW > 0 ? cellW : Width;
        var ch = cellH > 0 ? cellH : Height;
        var src = (Color[])Pixels.Clone();

        static float Luma(Color col) =>
            col.A < 24 ? 0f : (0.299f * col.R + 0.587f * col.G + 0.114f * col.B) / 255f;

        for (var y = 0; y < Height; y++)
        {
            var cy0 = (y / ch) * ch;
            var cy1 = Math.Min(Height - 1, cy0 + ch - 1);
            var yUp = y > cy0 ? y - 1 : (wrapEdges ? cy1 : cy0);
            var yDn = y < cy1 ? y + 1 : (wrapEdges ? cy0 : cy1);

            for (var x = 0; x < Width; x++)
            {
                var idx = y * Width + x;
                var p = src[idx];
                if (p.A < 48) continue;

                var cx0 = (x / cw) * cw;
                var cx1 = Math.Min(Width - 1, cx0 + cw - 1);
                var xLt = x > cx0 ? x - 1 : (wrapEdges ? cx1 : cx0);
                var xRt = x < cx1 ? x + 1 : (wrapEdges ? cx0 : cx1);

                var pN = src[yUp * Width + x];
                var pS = src[yDn * Width + x];
                var pW = src[y * Width + xLt];
                var pE = src[y * Width + xRt];

                var lC = Luma(p);
                var lN = Luma(pN);
                var lS = Luma(pS);
                var lW = Luma(pW);
                var lE = Luma(pE);

                // Gradiente direcional NW -> SE (relevo 2.5D de pedra, madeira, folhas, armadura e escamas)
                var slopeNw = ((lC - lS) + (lC - lE)) - ((lC - lN) + (lC - lW));
                var edgeBevel = 0f;
                if (pN.A < 32 || pW.A < 32) edgeBevel += 0.26f;
                if (pS.A < 32 || pE.A < 32) edgeBevel -= 0.28f;

                var delta = Math.Clamp((slopeNw * 0.65f + edgeBevel) * strength, -0.22f, 0.22f);
                if (MathF.Abs(delta) < 0.015f)
                    continue;

                if (delta > 0f)
                {
                    // Realce quente sutil (sol vindo de Noroeste)
                    var r = Math.Clamp((int)MathF.Round(p.R + (255 - p.R) * delta * 0.78f), 0, 255);
                    var g = Math.Clamp((int)MathF.Round(p.G + (248 - p.G) * delta * 0.72f), 0, 255);
                    var b = Math.Clamp((int)MathF.Round(p.B + (232 - p.B) * delta * 0.58f), 0, 255);
                    Pixels[idx] = new Color(r, g, b, (int)p.A);
                }
                else
                {
                    // Sombra fria sutil (profundidade 2.5D para Sudeste)
                    var sh = -delta;
                    var r = Math.Clamp((int)MathF.Round(p.R * (1f - sh * 0.88f)), 0, 255);
                    var g = Math.Clamp((int)MathF.Round(p.G * (1f - sh * 0.84f)), 0, 255);
                    var b = Math.Clamp((int)MathF.Round(p.B * (1f - sh * 0.68f)), 0, 255);
                    Pixels[idx] = new Color(r, g, b, (int)p.A);
                }
            }
        }
    }

    public static Color AdjustBrightness(Color c, int delta) => new(
        Math.Clamp(c.R + delta, 0, 255),
        Math.Clamp(c.G + delta, 0, 255),
        Math.Clamp(c.B + delta, 0, 255),
        c.A);

    public static Color LerpColor(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new Color(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t),
            (int)(a.A + (b.A - a.A) * t));
    }

    public static Color FromHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 6 &&
            int.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            int.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            int.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return new Color(r, g, b, 255);
        }
        return fallback;
    }

    public static int PixelHash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (x * 374761393) ^ (y * 668265263) ^ (seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) & 0x7FFFFFFF;
        }
    }
}
