param(
    [Parameter(Mandatory=$true)][string]$InputPath,
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [ValidateSet("1x1", "2x2")][string]$Grid = "1x1",
    [ValidateSet("chroma_green", "additive_black")][string]$KeyMode = "chroma_green",
    [int]$TargetSize = 256,
    [switch]$CenterVertically
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$cs = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class SlopiaHdPixelArtProcessor
{
    private static Bitmap ApplyCrispUnsharp(Bitmap dst)
    {
        int w = dst.Width, h = dst.Height;
        var sharp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var c = dst.GetPixel(x, y);
                if (c.A < 30 || x == 0 || y == 0 || x == w - 1 || y == h - 1)
                {
                    sharp.SetPixel(x, y, c);
                    continue;
                }
                var n1 = dst.GetPixel(x - 1, y);
                var n2 = dst.GetPixel(x + 1, y);
                var n3 = dst.GetPixel(x, y - 1);
                var n4 = dst.GetPixel(x, y + 1);
                if (n1.A < 128 || n2.A < 128 || n3.A < 128 || n4.A < 128)
                {
                    sharp.SetPixel(x, y, c);
                    continue;
                }
                float amount = 0.45f;
                int r = (int)Math.Round(c.R + amount * (4 * c.R - n1.R - n2.R - n3.R - n4.R) * 0.25f);
                int gr = (int)Math.Round(c.G + amount * (4 * c.G - n1.G - n2.G - n3.G - n4.G) * 0.25f);
                int b = (int)Math.Round(c.B + amount * (4 * c.B - n1.B - n2.B - n3.B - n4.B) * 0.25f);
                sharp.SetPixel(x, y, Color.FromArgb(c.A, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gr)), Math.Max(0, Math.Min(255, b))));
            }
        }
        return sharp;
    }

    private static bool IsExteriorChromaOrShadow(Color c)
    {
        int maxRB = Math.Max(c.R, c.B);
        int gDiff = c.G - maxRB;
        // Matches pure neon chroma #00FF00 and green ground shadows on #00FF00 while rejecting dark forest foliage/moss
        return c.G > 120 && gDiff > 55 && maxRB < 90;
    }

    private static bool IsPureNeonChromaInterior(Color c)
    {
        // Matches #00FF00 enclosed pockets (even with JPEG compression)
        int maxRB = Math.Max(c.R, c.B);
        int gDiff = c.G - maxRB;
        return c.G >= 195 && gDiff >= 120 && maxRB < 85;
    }

    private static bool IsDarkOutlineOrShadow(Color c)
    {
        return c.R < 85 && c.G < 85 && c.B < 85;
    }

    private static Bitmap KeyCell(Bitmap src, int sx, int sy, int cw, int ch, bool additiveBlack, out int minX, out int minY, out int maxX, out int maxY)
    {
        var keyed = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
        minX = cw; minY = ch; maxX = 0; maxY = 0;

        if (additiveBlack)
        {
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++)
                {
                    var c = src.GetPixel(sx + x, sy + y);
                    int mx = Math.Max(c.R, Math.Max(c.G, c.B));
                    int alpha = mx <= 14 ? 0 : Math.Min(255, (int)Math.Round((mx - 14) * (255.0 / 241.0)));
                    keyed.SetPixel(x, y, Color.FromArgb(alpha, c.R, c.G, c.B));
                    if (alpha > 20)
                    {
                        if (x < minX) minX = x; if (y < minY) minY = y;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                    }
                }
            }
            return keyed;
        }

        // Border flood-fill chroma key: removes exterior #00FF00 + dark-green ground shadows + pure neon interior gaps
        // without EVER damaging green moss, leaves, emerald crystals, or green armor inside dark outlines!
        var pixels = new Color[cw * ch];
        var isBg = new bool[cw * ch];
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
                pixels[y * cw + x] = src.GetPixel(sx + x, sy + y);

        var q = new Queue<int>();
        for (int x = 0; x < cw; x++)
        {
            int top = x;
            int bot = (ch - 1) * cw + x;
            if (!isBg[top] && IsExteriorChromaOrShadow(pixels[top])) { isBg[top] = true; q.Enqueue(top); }
            if (!isBg[bot] && IsExteriorChromaOrShadow(pixels[bot])) { isBg[bot] = true; q.Enqueue(bot); }
        }
        for (int y = 1; y < ch - 1; y++)
        {
            int left = y * cw;
            int right = y * cw + (cw - 1);
            if (!isBg[left] && IsExteriorChromaOrShadow(pixels[left])) { isBg[left] = true; q.Enqueue(left); }
            if (!isBg[right] && IsExteriorChromaOrShadow(pixels[right])) { isBg[right] = true; q.Enqueue(right); }
        }

        while (q.Count > 0)
        {
            int idx = q.Dequeue();
            int cx = idx % cw;
            int cy = idx / cw;
            if (cx > 0) { int n = idx - 1; if (!isBg[n] && IsExteriorChromaOrShadow(pixels[n])) { isBg[n] = true; q.Enqueue(n); } }
            if (cx + 1 < cw) { int n = idx + 1; if (!isBg[n] && IsExteriorChromaOrShadow(pixels[n])) { isBg[n] = true; q.Enqueue(n); } }
            if (cy > 0) { int n = idx - cw; if (!isBg[n] && IsExteriorChromaOrShadow(pixels[n])) { isBg[n] = true; q.Enqueue(n); } }
            if (cy + 1 < ch) { int n = idx + cw; if (!isBg[n] && IsExteriorChromaOrShadow(pixels[n])) { isBg[n] = true; q.Enqueue(n); } }
        }

        // Now inspect enclosed interior neon-green pockets: only remove a connected pocket if
        // its perimeter is predominantly dark pixel-art outlines (never glowing emerald gems/potions/eyes!)
        var visited = new bool[cw * ch];
        for (int i = 0; i < pixels.Length; i++)
        {
            if (isBg[i] || visited[i] || !IsPureNeonChromaInterior(pixels[i])) continue;
            var comp = new List<int>();
            var cq = new Queue<int>();
            visited[i] = true;
            cq.Enqueue(i);
            int maxGreen = 0;
            int pureChromaCount = 0;
            bool hasBrightHighlightNeighbor = false;

            while (cq.Count > 0)
            {
                int idx = cq.Dequeue();
                comp.Add(idx);
                var pc = pixels[idx];
                if (pc.G > maxGreen) maxGreen = pc.G;
                if (pc.G >= 238 && pc.R < 35 && pc.B < 35) pureChromaCount++;
                int cx = idx % cw;
                int cy = idx / cw;
                int[] nbrs = new int[] {
                    cx > 0 ? idx - 1 : -1,
                    cx + 1 < cw ? idx + 1 : -1,
                    cy > 0 ? idx - cw : -1,
                    cy + 1 < ch ? idx + cw : -1
                };
                for (int k = 0; k < 4; k++)
                {
                    int n = nbrs[k];
                    if (n < 0 || isBg[n]) continue;
                    if (IsExteriorChromaOrShadow(pixels[n]))
                    {
                        if (!visited[n]) { visited[n] = true; cq.Enqueue(n); }
                    }
                    else
                    {
                        var nc = pixels[n];
                        // Bright white/cyan/emerald highlight touching the green region -> glowing gem/eye/magic!
                        if ((nc.R > 155 && nc.G > 185 && nc.B > 145) || (nc.B > 130 && nc.G > 170))
                            hasBrightHighlightNeighbor = true;
                    }
                }
            }

            // A true chroma-key background pocket reaches pure neon green without gem highlights, OR has a large flat pure-#00FF00 core (e.g. inside serpent coils touching cyan fins)
            if ((!hasBrightHighlightNeighbor && maxGreen >= 220) || pureChromaCount >= 18)
            {
                foreach (var pIdx in comp) isBg[pIdx] = true;
            }
        }

        // 1-pixel edge despill on pixels directly adjacent to removed background
        for (int y = 0; y < ch; y++)
        {
            for (int x = 0; x < cw; x++)
            {
                int idx = y * cw + x;
                if (isBg[idx])
                {
                    keyed.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
                    continue;
                }
                var c = pixels[idx];
                bool touchesBg = (x > 0 && isBg[idx - 1]) || (x + 1 < cw && isBg[idx + 1]) || (y > 0 && isBg[idx - cw]) || (y + 1 < ch && isBg[idx + cw]);
                int alpha = 255;
                int gVal = c.G;
                if (touchesBg)
                {
                    int maxRB = Math.Max(c.R, c.B);
                    int gDiff = c.G - maxRB;
                    if (gDiff > 18 && c.G > 90)
                    {
                        alpha = Math.Max(0, 255 - (gDiff - 18) * 10);
                        gVal = Math.Min((int)c.G, maxRB + 12);
                    }
                }
                keyed.SetPixel(x, y, Color.FromArgb(alpha, c.R, Math.Min(255, gVal), c.B));
                if (alpha > 40)
                {
                    if (x < minX) minX = x; if (y < minY) minY = y;
                    if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                }
            }
        }
        return keyed;
    }

    private static Bitmap RenderFrame(Bitmap keyed, int minX, int minY, int maxX, int maxY, int targetSize, bool bottomAlign)
    {
        using (var dst = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (maxX > minX && maxY > minY)
                {
                    int bw = maxX - minX + 1;
                    int bh = maxY - minY + 1;
                    float scale = Math.Min((targetSize * 0.92f) / bw, (targetSize * 0.92f) / bh);
                    int dw = Math.Max(1, (int)Math.Round(bw * scale));
                    int dh = Math.Max(1, (int)Math.Round(bh * scale));
                    int dx = (targetSize - dw) / 2;
                    int dy = bottomAlign ? (targetSize - dh - (int)(targetSize * 0.03f)) : ((targetSize - dh) / 2);
                    g.DrawImage(keyed, new Rectangle(dx, dy, dw, dh), new Rectangle(minX, minY, bw, bh), GraphicsUnit.Pixel);
                }
            }
            return ApplyCrispUnsharp(dst);
        }
    }

    public static void Process(string rawPath, string outPath, bool is2x2, bool additiveBlack, int targetSize, bool bottomAlign)
    {
        using (var src = new Bitmap(rawPath))
        {
            if (!is2x2)
            {
                int minX, minY, maxX, maxY;
                using (var keyed = KeyCell(src, 0, 0, src.Width, src.Height, additiveBlack, out minX, out minY, out maxX, out maxY))
                using (var frame = RenderFrame(keyed, minX, minY, maxX, maxY, targetSize, bottomAlign))
                {
                    frame.Save(outPath, ImageFormat.Png);
                }
                return;
            }

            int cellW = src.Width / 2;
            int cellH = src.Height / 2;
            int trimX = Math.Max(3, (int)(cellW * 0.02));
            int trimY = Math.Max(3, (int)(cellH * 0.02));
            using (var strip = new Bitmap(targetSize * 4, targetSize, PixelFormat.Format32bppArgb))
            {
                using (var gStrip = Graphics.FromImage(strip))
                {
                    gStrip.Clear(Color.Transparent);
                    int idx = 0;
                    for (int r = 0; r < 2; r++)
                    {
                        for (int c = 0; c < 2; c++)
                        {
                            int minX, minY, maxX, maxY;
                            using (var keyed = KeyCell(src, c * cellW + trimX, r * cellH + trimY, cellW - trimX * 2, cellH - trimY * 2, additiveBlack, out minX, out minY, out maxX, out maxY))
                            using (var frame = RenderFrame(keyed, minX, minY, maxX, maxY, targetSize, bottomAlign))
                            {
                                gStrip.DrawImage(frame, new Rectangle(idx * targetSize, 0, targetSize, targetSize));
                            }
                            idx++;
                        }
                    }
                }
                strip.Save(outPath, ImageFormat.Png);
            }
        }
    }
}
"@

Add-Type -TypeDefinition $cs -ReferencedAssemblies System.Drawing
$outDir = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
[SlopiaHdPixelArtProcessor]::Process($InputPath, $OutputPath, ($Grid -eq "2x2"), ($KeyMode -eq "additive_black"), $TargetSize, (-not $CenterVertically.IsPresent))
Write-Output "[HD-PX OK] $OutputPath ($Grid, $KeyMode, ${TargetSize}px)"
