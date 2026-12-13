using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Slopia.Client.Graphics;

/// <summary>
/// Canvas pixel-art 32-bit RGBA otimizado para proporções e perspectiva oblíqua 3/4 estilo Tibia:
/// iluminação vinda do canto superior esquerdo, sombreamento suave em 4 tons, dithering orgânico,
/// contornos nítidos escuros e conversão direta para Texture2D acelerado por GPU.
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
        for (var py = y; py < y + h; py++)
        {
            for (var px = x; px < x + w; px++)
            {
                var n = (PixelHash(px, py, seed) % (variance * 2 + 1)) - variance;
                BlendPixel(px, py, AdjustBrightness(baseCol, n));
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

    public void FillCircleShaded(float cx, float cy, float radius, Color light, Color mid, Color dark)
    {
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

                // Iluminação oblíqua 3/4 estilo Tibia (luz vinda de cima-esquerda!)
                var nx = dx / Math.Max(1f, radius);
                var ny = dy / Math.Max(1f, radius);
                var shade = (-nx * 0.55f) + (-ny * 0.65f);
                var col = shade > 0.25f ? light : (shade < -0.22f ? dark : mid);
                BlendPixel(x, y, col);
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

    public void FillEllipseShaded(float cx, float cy, float rx, float ry, Color light, Color mid, Color dark)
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
                if ((nx * nx) + (ny * ny) > 1f) continue;
                var shade = (-nx * 0.55f) + (-ny * 0.65f);
                var col = shade > 0.28f ? light : (shade < -0.22f ? dark : mid);
                BlendPixel(x, y, col);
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

    public void FillRectShaded(int x, int y, int w, int h, Color light, Color mid, Color dark, int ditherSeed = 0)
    {
        for (var py = 0; py < h; py++)
        {
            for (var px = 0; px < w; px++)
            {
                var nx = w > 1 ? (px / (float)(w - 1)) : 0.5f;
                var ny = h > 1 ? (py / (float)(h - 1)) : 0.5f;
                var s = (1f - nx) * 0.60f + (1f - ny) * 0.40f;
                if (ditherSeed != 0)
                {
                    var n = ((PixelHash(x + px, y + py, ditherSeed) & 7) - 3.5f) * 0.025f;
                    s += n;
                }
                var col = s > 0.66f ? light : (s < 0.34f ? dark : mid);
                BlendPixel(x + px, y + py, col);
            }
        }
    }

    public void FillCapsuleShaded(float x0, float y0, float x1, float y1, float radius, Color light, Color mid, Color dark)
    {
        var minX = (int)MathF.Floor(MathF.Min(x0, x1) - radius);
        var maxX = (int)MathF.Ceiling(MathF.Max(x0, x1) + radius);
        var minY = (int)MathF.Floor(MathF.Min(y0, y1) - radius);
        var maxY = (int)MathF.Ceiling(MathF.Max(y0, y1) + radius);
        var vx = x1 - x0;
        var vy = y1 - y0;
        var len2 = vx * vx + vy * vy;
        var r2 = radius * radius;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var t = len2 > 0.0001f ? Math.Clamp(((x - x0) * vx + (y - y0) * vy) / len2, 0f, 1f) : 0f;
                var cx = x0 + vx * t;
                var cy = y0 + vy * t;
                var dx = x - cx;
                var dy = y - cy;
                var d2 = dx * dx + dy * dy;
                if (d2 > r2) continue;

                var nx = dx / Math.Max(1f, radius);
                var ny = dy / Math.Max(1f, radius);
                var shade = (-nx * 0.55f) + (-ny * 0.65f);
                var col = shade > 0.25f ? light : (shade < -0.22f ? dark : mid);
                BlendPixel(x, y, col);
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
    /// (topo iluminado + face frontal detalhada + sombra lateral direita).
    /// </summary>
    public void DrawTibia34Block(int x, int y, int w, int topH, int frontH, Color topCol, Color frontCol, Color sideCol, Color outlineCol)
    {
        // Topo iluminado
        FillRect(x, y, w, topH, topCol);
        // Face frontal sombreada
        FillRect(x, y + topH, w, frontH, frontCol);
        // Chanfro lateral direito mais escuro (sensação 3D oblíqua 3/4)
        FillRect(x + w - 3, y + 1, 3, topH + frontH - 1, sideCol);
        // Realce especular no topo esquerdo
        DrawLine(x + 1, y + 1, x + w - 3, y + 1, AdjustBrightness(topCol, 28));
        DrawLine(x + 1, y + topH, x + w - 3, y + topH, AdjustBrightness(frontCol, 18));
        // Contorno externo nítido
        for (var px = x; px < x + w; px++)
        {
            BlendPixel(px, y, outlineCol);
            BlendPixel(px, y + topH + frontH - 1, outlineCol);
        }
        for (var py = y; py < y + topH + frontH; py++)
        {
            BlendPixel(x, py, outlineCol);
            BlendPixel(x + w - 1, py, outlineCol);
        }
    }

    /// <summary>
    /// Adiciona contorno pixel-art nítido de 1px ao redor de uma sub-região do canvas (estilo sprites Tibia!).
    /// </summary>
    public void AddOutlineInRect(int rx, int ry, int rw, int rh, Color outlineColor)
    {
        var copy = new bool[rw * rh];
        for (var y = 0; y < rh; y++)
            for (var x = 0; x < rw; x++)
                copy[(y * rw) + x] = GetPixel(rx + x, ry + y).A >= 160;

        for (var y = 0; y < rh; y++)
        {
            for (var x = 0; x < rw; x++)
            {
                if (copy[(y * rw) + x]) continue;
                var hasOpaqueNeighbor =
                    (x > 0 && copy[(y * rw) + x - 1]) ||
                    (x + 1 < rw && copy[(y * rw) + x + 1]) ||
                    (y > 0 && copy[((y - 1) * rw) + x]) ||
                    (y + 1 < rh && copy[((y + 1) * rw) + x]);

                if (hasOpaqueNeighbor)
                    SetPixel(rx + x, ry + y, outlineColor);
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

    public Texture2D ToTexture2D(GraphicsDevice device)
    {
        var tex = new Texture2D(device, Width, Height, mipmap: false, SurfaceFormat.Color);
        tex.SetData(Pixels);
        return tex;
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
