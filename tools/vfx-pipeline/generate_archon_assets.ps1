Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$vfxDir = Join-Path $repoRoot "data\sprites\vfx"
$vfxRawDir = Join-Path $vfxDir "raw"
$manifestPath = Join-Path $vfxDir "vfx_manifest.json"
$summonDir = Join-Path $repoRoot "data\sprites\summons"
$creaturesPath = Join-Path $repoRoot "data\balance\archon_creation_creatures.json"
$queuePath = Join-Path $repoRoot "tools\vfx-pipeline\nano_banana_queue.json"

New-Item -ItemType Directory -Force -Path $vfxDir, $vfxRawDir, $summonDir | Out-Null

$cs = @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class ArchonAssetGenerator
{
    private static Color Hex(string hex, int alpha = 255)
    {
        hex = hex.TrimStart('#');
        int r = Convert.ToInt32(hex.Substring(0, 2), 16);
        int g = Convert.ToInt32(hex.Substring(2, 2), 16);
        int b = Convert.ToInt32(hex.Substring(4, 2), 16);
        return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), r, g, b);
    }

    public static void ProcessRawVfxToStrip(string rawPath, string outPath, int frameSize, int frames, string keyMode)
    {
        using (var src = new Bitmap(rawPath))
        using (var dst = new Bitmap(frameSize * frames, frameSize, PixelFormat.Format32bppArgb))
        using (var gDst = Graphics.FromImage(dst))
        {
            gDst.Clear(Color.Transparent);
            gDst.SmoothingMode = SmoothingMode.None;
            gDst.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int cols = frames == 1 ? 1 : 2;
            int rows = frames == 1 ? 1 : 2;
            int cellW = src.Width / cols;
            int cellH = src.Height / rows;
            bool isCosmic = string.Equals(keyMode, "cosmic_backdrop", StringComparison.OrdinalIgnoreCase);

            for (int f = 0; f < frames; f++)
            {
                int col = f % cols;
                int row = f / cols;
                int trimX = cols > 1 ? Math.Max(4, (int)(cellW * 0.025)) : 0;
                int trimY = rows > 1 ? Math.Max(4, (int)(cellH * 0.025)) : 0;
                int cw = Math.Max(1, cellW - trimX * 2);
                int ch = Math.Max(1, cellH - trimY * 2);

                using (var cell = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
                {
                    float cx = cw * 0.5f;
                    float cy = ch * 0.5f;
                    float maxRad = Math.Min(cw, ch) * 0.49f;
                    int minX = cw, minY = ch, maxX = -1, maxY = -1;

                    for (int y = 0; y < ch; y++)
                    {
                        for (int x = 0; x < cw; x++)
                        {
                            var c = src.GetPixel(col * cellW + trimX + x, row * cellH + trimY + y);
                            int a;
                            if (isCosmic)
                            {
                                float dx = x - cx;
                                float dy = y - cy;
                                float norm = (float)Math.Sqrt(dx * dx + dy * dy) / Math.Max(1f, maxRad);
                                a = norm >= 1.0f ? 0 : (norm <= 0.78f ? 255 : (int)Math.Round((1.0f - (norm - 0.78f) / 0.22f) * 255f));
                            }
                            else
                            {
                                int maxC = Math.Max(c.R, Math.Max(c.G, c.B));
                                if (maxC <= 26) a = 0;
                                else
                                {
                                    float t = Math.Min(1f, (maxC - 26f) / 40f);
                                    a = Math.Max(0, Math.Min(255, (int)Math.Round(Math.Pow(t, 0.85) * 255f)));
                                }
                            }
                            cell.SetPixel(x, y, Color.FromArgb(a, c.R, c.G, c.B));
                            if (a > 16)
                            {
                                if (x < minX) minX = x;
                                if (y < minY) minY = y;
                                if (x > maxX) maxX = x;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }

                    // Quantiza suavemente para pixel art nítida (frameSize / 2 -> NearestNeighbor para frameSize) preservando clusters de pixel!
                    int pxGrid = Math.Max(64, frameSize / 2);
                    using (var pxSmall = new Bitmap(pxGrid, pxGrid, PixelFormat.Format32bppArgb))
                    using (var gSmall = Graphics.FromImage(pxSmall))
                    {
                        gSmall.Clear(Color.Transparent);
                        gSmall.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        if (maxX > minX + 6 && maxY > minY + 6)
                        {
                            var bounds = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                            float maxW = pxGrid * 0.92f;
                            float maxH = pxGrid * 0.92f;
                            float scale = Math.Min(maxW / bounds.Width, maxH / bounds.Height);
                            int dw = Math.Max(1, (int)Math.Round(bounds.Width * scale));
                            int dh = Math.Max(1, (int)Math.Round(bounds.Height * scale));
                            gSmall.DrawImage(cell, new Rectangle((pxGrid - dw) / 2, (pxGrid - dh) / 2, dw, dh), bounds, GraphicsUnit.Pixel);
                        }
                        else
                        {
                            gSmall.DrawImage(cell, new Rectangle(0, 0, pxGrid, pxGrid));
                        }

                        gDst.InterpolationMode = InterpolationMode.NearestNeighbor;
                        gDst.PixelOffsetMode = PixelOffsetMode.Half;
                        gDst.DrawImage(pxSmall, new Rectangle(f * frameSize, 0, frameSize, frameSize));
                    }
                }
            }
            dst.Save(outPath, ImageFormat.Png);
        }
    }

    public static void ProcessRawChromaCreatureToSprites(string rawPath, string outBasePath, string outWalkPath, int size)
    {
        using (var src = new Bitmap(rawPath))
        using (var keyed = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
        {
            int minX = src.Width, minY = src.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < src.Height; y++)
            {
                for (int x = 0; x < src.Width; x++)
                {
                    var c = src.GetPixel(x, y);
                    int greenExcess = c.G - Math.Max(c.R, c.B);
                    int a = 255;
                    int r = c.R, g = c.G, b = c.B;
                    if (c.G > 110 && greenExcess > 38)
                        a = 0;
                    else if (c.G > 90 && greenExcess > 18)
                    {
                        a = Math.Max(0, Math.Min(255, (38 - greenExcess) * 255 / 20));
                        g = Math.Min(g, Math.Max(r, b));
                    }
                    keyed.SetPixel(x, y, Color.FromArgb(a, r, g, b));
                    if (a > 24)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            var bounds = (maxX > minX + 8 && maxY > minY + 8)
                ? new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1)
                : new Rectangle(0, 0, src.Width, src.Height);

            int pxGrid = Math.Max(48, size / 2);
            using (var small = new Bitmap(pxGrid, pxGrid, PixelFormat.Format32bppArgb))
            using (var gs = Graphics.FromImage(small))
            {
                gs.Clear(Color.Transparent);
                gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float scale = Math.Min((pxGrid * 0.88f) / bounds.Width, (pxGrid * 0.88f) / bounds.Height);
                int dw = Math.Max(1, (int)Math.Round(bounds.Width * scale));
                int dh = Math.Max(1, (int)Math.Round(bounds.Height * scale));
                gs.DrawImage(keyed, new Rectangle((pxGrid - dw) / 2, (pxGrid - dh) - 2, dw, dh), bounds, GraphicsUnit.Pixel);

                using (var baseBmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                using (var gb = Graphics.FromImage(baseBmp))
                {
                    gb.Clear(Color.Transparent);
                    gb.InterpolationMode = InterpolationMode.NearestNeighbor;
                    gb.PixelOffsetMode = PixelOffsetMode.Half;
                    gb.DrawImage(small, new Rectangle(0, 0, size, size));
                    baseBmp.Save(outBasePath, ImageFormat.Png);
                }

                // Gera strip 4F animada (bob/stride/squash-stretch nítido em pixel art)
                using (var walkBmp = new Bitmap(size * 4, size, PixelFormat.Format32bppArgb))
                using (var gw = Graphics.FromImage(walkBmp))
                {
                    gw.Clear(Color.Transparent);
                    gw.InterpolationMode = InterpolationMode.NearestNeighbor;
                    gw.PixelOffsetMode = PixelOffsetMode.Half;
                    int[] dyOffsets = new[] { 0, -4, 0, -2 };
                    int[] dxOffsets = new[] { 0, 2, 0, -2 };
                    for (int f = 0; f < 4; f++)
                        gw.DrawImage(small, new Rectangle(f * size + dxOffsets[f], dyOffsets[f], size, size));
                    walkBmp.Save(outWalkPath, ImageFormat.Png);
                }
            }
        }
    }

    public static void SynthArchonVfxStrip(string outPath, string primaryHex, string secondaryHex, string accentHex, int frameSize, int frames, int styleSeed)
    {
        var c1 = Hex(primaryHex);
        var c2 = Hex(secondaryHex);
        var c3 = Hex(accentHex);

        using (var bmp = new Bitmap(frameSize * frames, frameSize, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            for (int f = 0; f < frames; f++)
            {
                float t = frames <= 1 ? 0.5f : (float)f / (frames - 1);
                float cx = f * frameSize + frameSize * 0.5f;
                float cy = frameSize * 0.5f;
                float maxR = frameSize * 0.44f;

                // Halo radial suave
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - maxR, cy - maxR, maxR * 2, maxR * 2);
                    using (var pgb = new PathGradientBrush(path))
                    {
                        pgb.CenterColor = Color.FromArgb(220, c1);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, c2) };
                        g.FillPath(pgb, path);
                    }
                }

                // Anéis concêntricos e raios rúnicos giratórios
                int rings = 2 + (styleSeed % 3);
                for (int r = 0; r < rings; r++)
                {
                    float rad = maxR * (0.28f + 0.22f * r + 0.10f * (float)Math.Sin(t * Math.PI + r));
                    using (var pen = new Pen(Color.FromArgb(200 - r * 35, r % 2 == 0 ? c1 : c3), 2.5f + (rings - r)))
                        g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
                }

                int rays = 6 + (styleSeed % 7);
                for (int k = 0; k < rays; k++)
                {
                    double ang = (k * Math.PI * 2.0 / rays) + (t * Math.PI * 0.75) + (styleSeed * 0.3);
                    float rIn = maxR * 0.18f;
                    float rOut = maxR * (0.72f + 0.22f * (float)Math.Sin(t * Math.PI * 2.0 + k));
                    float x1 = cx + (float)Math.Cos(ang) * rIn;
                    float y1 = cy + (float)Math.Sin(ang) * rIn;
                    float x2 = cx + (float)Math.Cos(ang) * rOut;
                    float y2 = cy + (float)Math.Sin(ang) * rOut;
                    using (var pen = new Pen(Color.FromArgb(215, k % 2 == 0 ? c3 : c2), 3.0f))
                        g.DrawLine(pen, x1, y1, x2, y2);
                }

                // Núcleo brilhante (ou esfera negra para buraco negro / chibaku)
                float coreR = maxR * (0.20f + 0.08f * (float)Math.Sin(t * Math.PI));
                bool darkCore = (styleSeed == 15 || styleSeed == 21);
                using (var br = new SolidBrush(darkCore ? Color.FromArgb(250, 8, 8, 12) : Color.FromArgb(240, c3)))
                    g.FillEllipse(br, cx - coreR, cy - coreR, coreR * 2, coreR * 2);
                if (darkCore)
                {
                    using (var pen = new Pen(Color.FromArgb(240, c1), 3.5f))
                        g.DrawEllipse(pen, cx - coreR * 1.15f, cy - coreR * 1.15f, coreR * 2.3f, coreR * 2.3f);
                }
            }
            bmp.Save(outPath, ImageFormat.Png);
        }
    }

    public static void SynthColossalCreatureSprite(string outPath, string walkOutPath, string primaryHex, string secondaryHex, int index, int size)
    {
        var c1 = Hex(primaryHex);
        var c2 = Hex(secondaryHex);

        // Base idle sprite (1x1 HD)
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawCreatureFrame(g, 0, 0, size, c1, c2, index, 0);
            bmp.Save(outPath, ImageFormat.Png);
        }

        // 4-frame walk strip (4x1 horizontal)
        using (var walk = new Bitmap(size * 4, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(walk))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int f = 0; f < 4; f++)
                DrawCreatureFrame(g, f * size, 0, size, c1, c2, index, f);
            walk.Save(walkOutPath, ImageFormat.Png);
        }
    }

    private static void DrawCreatureFrame(Graphics g, int ox, int oy, int size, Color c1, Color c2, int index, int frame)
    {
        float cx = ox + size * 0.5f;
        float bob = (frame == 1 ? -3f : (frame == 3 ? 2f : 0f)) * (size / 96f);
        float cy = oy + size * 0.54f + bob;
        float s = size / 96f;

        // Sombra no chão
        using (var sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            g.FillEllipse(sh, cx - 26 * s, oy + size * 0.80f, 52 * s, 14 * s);

        // Aura divina colossal
        using (var aura = new SolidBrush(Color.FromArgb(55, c1)))
            g.FillEllipse(aura, cx - 38 * s, cy - 38 * s, 76 * s, 76 * s);

        int silhouette = index % 5; // 0=Serpente/Dragão, 1=Titã/Golem, 2=Alado/Anjo/Fênix, 3=Besta/Lobo/Escorpião, 4=Cósmico/Espectral/Kraken
        using (var bodyBrush = new LinearGradientBrush(new RectangleF(cx - 32 * s, cy - 34 * s, 64 * s, 68 * s), c1, c2, 55f))
        using (var outlinePen = new Pen(Color.FromArgb(235, 18, 16, 26), 2.6f * s))
        using (var glowPen = new Pen(Color.FromArgb(220, c1), 2.0f * s))
        {
            if (silhouette == 2) // Asas majestosas
            {
                float flap = (frame % 2 == 0 ? 0f : -6f) * s;
                var lw = new[] { new PointF(cx - 6 * s, cy - 6 * s), new PointF(cx - 42 * s, cy - 26 * s + flap), new PointF(cx - 34 * s, cy + 8 * s) };
                var rw = new[] { new PointF(cx + 6 * s, cy - 6 * s), new PointF(cx + 42 * s, cy - 26 * s + flap), new PointF(cx + 34 * s, cy + 8 * s) };
                g.FillPolygon(bodyBrush, lw); g.DrawPolygon(outlinePen, lw);
                g.FillPolygon(bodyBrush, rw); g.DrawPolygon(outlinePen, rw);
            }
            else if (silhouette == 0) // Corpo serpentino/dragão
            {
                using (var tailPen = new Pen(c1, 12 * s))
                {
                    tailPen.StartCap = LineCap.Round; tailPen.EndCap = LineCap.Round;
                    g.DrawBezier(tailPen, cx - 26 * s, cy + 20 * s, cx - 10 * s, cy - 24 * s, cx + 18 * s, cy + 22 * s, cx + 22 * s, cy - 18 * s);
                }
            }
            else if (silhouette == 4) // Tentáculos / fendas / manto espectral
            {
                for (int t = -2; t <= 2; t++)
                {
                    float sway = (float)Math.Sin(frame * 1.5 + t) * 4 * s;
                    g.DrawLine(glowPen, cx + t * 8 * s, cy + 4 * s, cx + t * 14 * s + sway, cy + 30 * s);
                }
            }

            // Tronco / Carapaça colossal
            var torso = new RectangleF(cx - 20 * s, cy - 20 * s, 40 * s, 38 * s);
            g.FillEllipse(bodyBrush, torso);
            g.DrawEllipse(outlinePen, torso);

            // Cabeça + Chifres/Coroa
            var head = new RectangleF(cx - 13 * s, cy - 34 * s, 26 * s, 22 * s);
            g.FillEllipse(bodyBrush, head);
            g.DrawEllipse(outlinePen, head);

            // Chifres/Coroa
            var lh = new[] { new PointF(cx - 10 * s, cy - 30 * s), new PointF(cx - 18 * s, cy - 42 * s), new PointF(cx - 4 * s, cy - 33 * s) };
            var rh = new[] { new PointF(cx + 10 * s, cy - 30 * s), new PointF(cx + 18 * s, cy - 42 * s), new PointF(cx + 4 * s, cy - 33 * s) };
            g.FillPolygon(Brushes.Gold, lh);
            g.FillPolygon(Brushes.Gold, rh);

            // Olhos brilhantes
            using (var eye = new SolidBrush(Color.White))
            {
                g.FillEllipse(eye, cx - 7 * s, cy - 26 * s, 4.5f * s, 4.5f * s);
                g.FillEllipse(eye, cx + 2.5f * s, cy - 26 * s, 4.5f * s, 4.5f * s);
            }

            // Pernas animadas nos 4 frames
            float legShift = (frame == 1 ? 4f : (frame == 3 ? -4f : 0f)) * s;
            using (var legBrush = new SolidBrush(c2))
            {
                g.FillRectangle(legBrush, cx - 14 * s, cy + 12 * s + legShift, 9 * s, 16 * s);
                g.FillRectangle(legBrush, cx + 5 * s, cy + 12 * s - legShift, 9 * s, 16 * s);
            }
        }
    }
}
"@

Add-Type -TypeDefinition $cs -ReferencedAssemblies System.Drawing

# ==============================================================================
# 1. PROCESSAR / GERAR AS 22 FOLHAS VFX DO ARCONTE DA ORIGEM
# ==============================================================================
$vfxSpecs = @(
    @{ id="vfx_archon_infinite_source";   c1="#FFFDF5"; c2="#FACC15"; c3="#60A5FA"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=1 }
    @{ id="vfx_archon_submission_decree"; c1="#FDE047"; c2="#B45309"; c3="#FEF9C3"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=2 }
    @{ id="vfx_archon_six_paths";         c1="#FB923C"; c2="#A855F7"; c3="#FEF08A"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=3 }
    @{ id="vfx_archon_creation_portal";   c1="#FBBF24"; c2="#6366F1"; c3="#FFFBEB"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=4 }
    @{ id="vfx_archon_mycelium_spores";   c1="#4ADE80"; c2="#9333EA"; c3="#D9F99D"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=5 }
    @{ id="vfx_archon_pantheon_domain";   c1="#FDE047"; c2="#312E81"; c3="#E0E7FF"; sz=384; fr=1; blend="AlphaBlend"; key="cosmic_backdrop"; seed=6 }
    @{ id="vfx_archon_pantheon_mandala";  c1="#FDE047"; c2="#4F46E5"; c3="#FFFFFF"; sz=384; fr=1; blend="Additive";   key="additive_black"; seed=22 }
    @{ id="vfx_archon_heavens_judgment";  c1="#EF4444"; c2="#F97316"; c3="#A855F7"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=7 }
    @{ id="vfx_archon_reflection_clone";  c1="#38BDF8"; c2="#F472B6"; c3="#FEF08A"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=8 }
    @{ id="vfx_archon_inviolable_film";   c1="#FFFBEB"; c2="#FDE68A"; c3="#EF4444"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=9 }
    @{ id="vfx_archon_dragon_dive";       c1="#FACC15"; c2="#F59E0B"; c3="#FFFBEB"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=10 }
    @{ id="vfx_archon_roulette_wheel";    c1="#FDE047"; c2="#EC4899"; c3="#22D3EE"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=11 }
    @{ id="vfx_archon_nonexistence_veil"; c1="#E2E8F0"; c2="#94A3B8"; c3="#FEF08A"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=12 }
    @{ id="vfx_archon_sovereign_will";    c1="#C084FC"; c2="#7E22CE"; c3="#EF4444"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=13 }
    @{ id="vfx_archon_absolute_sentence"; c1="#DC2626"; c2="#111827"; c3="#FACC15"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=14 }
    @{ id="vfx_archon_black_hole";        c1="#F97316"; c2="#09090B"; c3="#C084FC"; sz=320; fr=1; blend="Additive";   key="additive_black"; seed=15 }
    @{ id="vfx_archon_eternal_flame";     c1="#F97316"; c2="#38BDF8"; c3="#FACC15"; sz=224; fr=4; blend="Additive";   key="additive_black"; seed=16 }
    @{ id="vfx_archon_pantheon_blessing"; c1="#FEF08A"; c2="#38BDF8"; c3="#4ADE80"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=17 }
    @{ id="vfx_archon_time_zero";         c1="#93C5FD"; c2="#1E293B"; c3="#F8FAFC"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=18 }
    @{ id="vfx_archon_time_reversal";     c1="#F59E0B"; c2="#78350F"; c3="#FEF3C7"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=19 }
    @{ id="vfx_archon_big_bang";          c1="#FFFFFF"; c2="#A855F7"; c3="#FACC15"; sz=320; fr=4; blend="Additive";   key="additive_black"; seed=20 }
    @{ id="vfx_archon_chibaku_tensei";    c1="#FACC15"; c2="#9333EA"; c3="#18181B"; sz=256; fr=4; blend="Additive";   key="additive_black"; seed=21 }
)

$manifest = Get-Content $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$existingAssets = @($manifest.assets | Where-Object { -not $_.assetId.StartsWith("vfx_archon_") })
$nanoUsed = 0

foreach ($v in $vfxSpecs) {
    $outPng = Join-Path $vfxDir "$($v.id).png"
    $rawJpg = Join-Path $vfxRawDir "$($v.id)_raw.jpg"
    $rawPng = Join-Path $vfxRawDir "$($v.id)_raw.png"
    $rawFile = if (Test-Path $rawJpg) { $rawJpg } elseif (Test-Path $rawPng) { $rawPng } else { $null }
    $sourceTag = "HdAnime2D_ArchonSynth"
    if ($null -ne $rawFile) {
        [ArchonAssetGenerator]::ProcessRawVfxToStrip($rawFile, $outPng, $v.sz, $v.fr, $v.key)
        $sourceTag = "LocalComfyUI_QwenEdit_HdPixelArt"
        $nanoUsed++
    }
    else {
        [ArchonAssetGenerator]::SynthArchonVfxStrip($outPng, $v.c1, $v.c2, $v.c3, $v.sz, $v.fr, $v.seed)
    }

    $existingAssets += [ordered]@{
        assetId = $v.id
        relativePath = "data/sprites/vfx/$($v.id).png"
        frameWidth = $v.sz
        frameHeight = $v.sz
        frameCount = $v.fr
        fps = if ($v.fr -eq 1) { 4 } else { 12 }
        blendMode = $v.blend
        keyMode = $v.key
        source = $sourceTag
    }
}

$nbCount = @($existingAssets | Where-Object { $_.source -like "NanoBanana*" -or $_.source -like "LocalComfyUI*" }).Count
$synthCount = $existingAssets.Count - $nbCount
$newManifest = [ordered]@{
    version = 1
    generatedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    nanoBananaCount = $nbCount
    hdSynthCount = $synthCount
    assets = $existingAssets
}
[System.IO.File]::WriteAllText($manifestPath, ($newManifest | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "[ArchonAssets] VFX processados: $($vfxSpecs.Count) folhas ($nanoUsed LocalComfyUI/AI + $($vfxSpecs.Count - $nanoUsed) HD Synth). Total manifesto: $($existingAssets.Count)"

# ==============================================================================
# 2. GERAR AS 25 SPRITES UNICAS + 25 STRIPS DE ANDAR 4F (outfit_9201..9225)
# ==============================================================================
$summonRawDir = Join-Path $summonDir "raw"
$creatures = Get-Content $creaturesPath -Raw -Encoding UTF8 | ConvertFrom-Json
$localCreatures = 0
foreach ($c in $creatures) {
    $outBase = Join-Path $summonDir "outfit_$($c.outfitId).png"
    $outWalk = Join-Path $summonDir "outfit_$($c.outfitId)_walk.png"
    $rawCreatureJpg = Join-Path $summonRawDir "archon_creature_$($c.outfitId)_raw.jpg"
    if (Test-Path $rawCreatureJpg) {
        [ArchonAssetGenerator]::ProcessRawChromaCreatureToSprites($rawCreatureJpg, $outBase, $outWalk, 128)
        $localCreatures++
    }
    else {
        [ArchonAssetGenerator]::SynthColossalCreatureSprite($outBase, $outWalk, $c.primaryColorHex, $c.secondaryColorHex, [int]$c.index, 128)
    }
}
Write-Host "[ArchonAssets] 25 sprites unicas + 25 strips 4F geradas em $summonDir ($localCreatures LocalComfyUI + $(25 - $localCreatures) Synth)"
