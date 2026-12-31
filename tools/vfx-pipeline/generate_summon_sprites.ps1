Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$outDir = "data/sprites/summons"
$rawDir = "data/sprites/summons/raw"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $rawDir | Out-Null

$csCode = @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class AnimeSummonSpriteGen
{
    private static PointF P(float x, float y) { return new PointF(x, y); }

    public static void ProcessRawChromaGreen(string rawPath, string outPath, int targetSize)
    {
        using (var src = new Bitmap(rawPath))
        {
            int w = src.Width, h = src.Height;
            using (var keyed = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                int minX = w, minY = h, maxX = 0, maxY = 0;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        var c = src.GetPixel(x, y);
                        int gDiff = c.G - Math.Max(c.R, c.B);
                        if (c.G > 130 && gDiff > 35)
                        {
                            keyed.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
                        }
                        else
                        {
                            int alpha = gDiff > 15 ? Math.Max(0, 255 - (gDiff - 15) * 10) : 255;
                            int gVal = Math.Min((int)c.G, Math.Max((int)c.R, (int)c.B) + 20);
                            keyed.SetPixel(x, y, Color.FromArgb(alpha, c.R, Math.Min(255, gVal), c.B));
                            if (alpha > 40)
                            {
                                if (x < minX) minX = x;
                                if (y < minY) minY = y;
                                if (x > maxX) maxX = x;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }
                }

                using (var dst = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(dst))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        if (maxX > minX && maxY > minY)
                        {
                            int cw = maxX - minX + 1;
                            int ch = maxY - minY + 1;
                            float scale = Math.Min((targetSize * 0.90f) / cw, (targetSize * 0.90f) / ch);
                            int dw = Math.Max(1, (int)(cw * scale));
                            int dh = Math.Max(1, (int)(ch * scale));
                            int dx = (targetSize - dw) / 2;
                            int dy = targetSize - dh - (int)(targetSize * 0.04f);
                            g.DrawImage(keyed, new Rectangle(dx, dy, dw, dh), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
                        }
                    }
                    dst.Save(outPath, ImageFormat.Png);
                }
            }
        }
    }

    public static void ProcessRawChromaGreenWalkSheet(string rawPath, string outPath, int targetSize)
    {
        using (var src = new Bitmap(rawPath))
        {
            int cellW = src.Width / 2;
            int cellH = src.Height / 2;
            using (var strip = new Bitmap(targetSize * 4, targetSize, PixelFormat.Format32bppArgb))
            {
                using (var gStrip = Graphics.FromImage(strip))
                {
                    gStrip.Clear(Color.Transparent);
                    gStrip.SmoothingMode = SmoothingMode.HighQuality;
                    gStrip.InterpolationMode = InterpolationMode.HighQualityBicubic;

                    int fIdx = 0;
                    for (int r = 0; r < 2; r++)
                    {
                        for (int c = 0; c < 2; c++)
                        {
                            int trimX = Math.Max(3, (int)(cellW * 0.025));
                            int trimY = Math.Max(3, (int)(cellH * 0.025));
                            int cropW = Math.Max(1, cellW - trimX * 2);
                            int cropH = Math.Max(1, cellH - trimY * 2);
                            using (var keyed = new Bitmap(cropW, cropH, PixelFormat.Format32bppArgb))
                            {
                                int minX = cropW, minY = cropH, maxX = 0, maxY = 0;
                                for (int y = 0; y < cropH; y++)
                                {
                                    for (int x = 0; x < cropW; x++)
                                    {
                                        var col = src.GetPixel(c * cellW + trimX + x, r * cellH + trimY + y);
                                        int gDiff = col.G - Math.Max(col.R, col.B);
                                        if (col.G > 130 && gDiff > 35)
                                        {
                                            keyed.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
                                        }
                                        else
                                        {
                                            int alpha = gDiff > 15 ? Math.Max(0, 255 - (gDiff - 15) * 10) : 255;
                                            int gVal = Math.Min((int)col.G, Math.Max((int)col.R, (int)col.B) + 20);
                                            keyed.SetPixel(x, y, Color.FromArgb(alpha, col.R, Math.Min(255, gVal), col.B));
                                            if (alpha > 40)
                                            {
                                                if (x < minX) minX = x;
                                                if (y < minY) minY = y;
                                                if (x > maxX) maxX = x;
                                                if (y > maxY) maxY = y;
                                            }
                                        }
                                    }
                                }

                                if (maxX > minX && maxY > minY)
                                {
                                    int cw = maxX - minX + 1;
                                    int ch = maxY - minY + 1;
                                    float scale = Math.Min((targetSize * 0.90f) / cw, (targetSize * 0.90f) / ch);
                                    int dw = Math.Max(1, (int)(cw * scale));
                                    int dh = Math.Max(1, (int)(ch * scale));
                                    int dx = fIdx * targetSize + (targetSize - dw) / 2;
                                    int dy = targetSize - dh - (int)(targetSize * 0.04f);
                                    gStrip.DrawImage(keyed, new Rectangle(dx, dy, dw, dh), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
                                }
                            }
                            fIdx++;
                        }
                    }
                }
                strip.Save(outPath, ImageFormat.Png);
            }
        }
    }

    public static void SynthesizeWalkStripFromStatic(string staticPngPath, string outPath, string kind, int targetSize)
    {
        using (var src = new Bitmap(staticPngPath))
        using (var strip = new Bitmap(targetSize * 4, targetSize, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(strip))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            bool isHover = (kind == "nue" || kind == "rika" || kind == "chimera");
            bool isHop = (kind == "rabbit" || kind == "toad");
            bool isSlither = (kind == "serpent");

            float[] yShifts = isHover
                ? new float[] { 0f, -6f, -2f, 4f }
                : (isHop
                    ? new float[] { 0f, -9f, -1f, -6f }
                    : new float[] { 0f, -4f, 1f, -4f });
            float[] xShifts = isSlither
                ? new float[] { 0f, -4f, 0f, 4f }
                : new float[] { 0f, -2.5f, 0f, 2.5f };
            float[] angles = isHover
                ? new float[] { 0f, -3.5f, 0f, 3.5f }
                : (isSlither
                    ? new float[] { 0f, -4.5f, 0f, 4.5f }
                    : new float[] { 0f, -3.2f, 0f, 3.2f });
            float[] scaleX = new float[] { 1.00f, 1.04f, 0.97f, 1.03f };
            float[] scaleY = isHop
                ? new float[] { 1.00f, 1.06f, 0.93f, 1.04f }
                : new float[] { 1.00f, 0.97f, 1.03f, 0.97f };

            float s = targetSize / 128f;
            for (int f = 0; f < 4; f++)
            {
                var state = g.Save();
                g.SetClip(new Rectangle(f * targetSize, 0, targetSize, targetSize));
                float pivotX = f * targetSize + targetSize * 0.5f + xShifts[f] * s;
                float pivotY = targetSize * 0.88f + yShifts[f] * s;
                g.TranslateTransform(pivotX, pivotY);
                g.RotateTransform(angles[f]);
                g.ScaleTransform(scaleX[f], scaleY[f]);
                g.DrawImage(src, new RectangleF(-targetSize * 0.5f, -targetSize * 0.88f, targetSize, targetSize));
                g.Restore(state);
            }
            strip.Save(outPath, ImageFormat.Png);
        }
    }

    public static void GenerateCreature(string kind, string outPath, int size)
    {
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(95, 10, 8, 18)))
        using (var ink = new Pen(Color.FromArgb(240, 14, 12, 22), Math.Max(1.6f, 1.8f * (size / 64f))))
        using (var thinInk = new Pen(Color.FromArgb(215, 18, 16, 28), Math.Max(1.0f, 1.1f * (size / 64f))))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = size / 64f;
            g.FillEllipse(shadowBrush, 10 * s, 51 * s, 44 * s, 10 * s);

            if (kind == "dog_white" || kind == "dog_black")
            {
                bool isWhite = kind == "dog_white";
                using (var bFill = new SolidBrush(isWhite ? Color.FromArgb(245, 244, 248) : Color.FromArgb(30, 32, 42)))
                using (var sFill = new SolidBrush(isWhite ? Color.FromArgb(196, 200, 215) : Color.FromArgb(14, 15, 22)))
                using (var eFill = new SolidBrush(isWhite ? Color.FromArgb(220, 40, 55) : Color.FromArgb(250, 200, 55)))
                using (var aura = new SolidBrush(Color.FromArgb(80, 45, 25, 85)))
                using (var mark = new SolidBrush(Color.FromArgb(220, 185, 28, 28)))
                {
                    g.FillEllipse(aura, 8 * s, 42 * s, 48 * s, 14 * s);
                    g.FillEllipse(bFill, 14 * s, 26 * s, 36 * s, 22 * s); g.DrawEllipse(ink, 14 * s, 26 * s, 36 * s, 22 * s);
                    var tail = new PointF[] { P(46*s,30*s), P(60*s,18*s), P(56*s,34*s) };
                    g.FillPolygon(sFill, tail); g.DrawPolygon(ink, tail);
                    g.FillRectangle(sFill, 18 * s, 42 * s, 7 * s, 13 * s); g.DrawRectangle(ink, 18 * s, 42 * s, 7 * s, 13 * s);
                    g.FillRectangle(bFill, 27 * s, 43 * s, 7 * s, 12 * s); g.DrawRectangle(ink, 27 * s, 43 * s, 7 * s, 12 * s);
                    g.FillRectangle(sFill, 39 * s, 42 * s, 7 * s, 13 * s); g.DrawRectangle(ink, 39 * s, 42 * s, 7 * s, 13 * s);
                    g.FillEllipse(bFill, 10 * s, 14 * s, 22 * s, 19 * s); g.DrawEllipse(ink, 10 * s, 14 * s, 22 * s, 19 * s);
                    var ear1 = new PointF[] { P(13*s,16*s), P(11*s,4*s), P(20*s,14*s) };
                    var ear2 = new PointF[] { P(23*s,15*s), P(29*s,4*s), P(30*s,17*s) };
                    g.FillPolygon(sFill, ear1); g.DrawPolygon(ink, ear1);
                    g.FillPolygon(sFill, ear2); g.DrawPolygon(ink, ear2);
                    g.FillEllipse(eFill, 14 * s, 21 * s, 4 * s, 4 * s);
                    g.FillEllipse(eFill, 22 * s, 21 * s, 4 * s, 4 * s);
                    g.FillEllipse(mark, 18 * s, 16 * s, 4 * s, 3 * s);
                }
            }
            else if (kind == "nue")
            {
                using (var wingBrush = new SolidBrush(Color.FromArgb(145, 72, 34)))
                using (var bodyBrush = new SolidBrush(Color.FromArgb(175, 92, 42)))
                using (var maskBrush = new SolidBrush(Color.FromArgb(245, 240, 232)))
                using (var darkEye = new SolidBrush(Color.FromArgb(240, 25, 20, 30)))
                using (var boltPen = new Pen(Color.FromArgb(245, 250, 220, 60), 2.2f * s))
                {
                    var leftWing = new PointF[] { P(24*s,28*s), P(3*s,10*s), P(6*s,34*s), P(18*s,38*s) };
                    var rightWing = new PointF[] { P(40*s,28*s), P(61*s,10*s), P(58*s,34*s), P(46*s,38*s) };
                    g.FillPolygon(wingBrush, leftWing); g.DrawPolygon(ink, leftWing);
                    g.FillPolygon(wingBrush, rightWing); g.DrawPolygon(ink, rightWing);
                    g.FillEllipse(bodyBrush, 20 * s, 22 * s, 24 * s, 28 * s); g.DrawEllipse(ink, 20 * s, 22 * s, 24 * s, 28 * s);
                    g.FillEllipse(maskBrush, 22 * s, 12 * s, 20 * s, 17 * s); g.DrawEllipse(ink, 22 * s, 12 * s, 20 * s, 17 * s);
                    g.FillEllipse(darkEye, 26 * s, 18 * s, 4 * s, 5 * s); g.FillEllipse(darkEye, 34 * s, 18 * s, 4 * s, 5 * s);
                    g.DrawLines(boltPen, new PointF[] { P(8*s,16*s), P(16*s,22*s), P(10*s,30*s), P(19*s,35*s) });
                    g.DrawLines(boltPen, new PointF[] { P(56*s,16*s), P(48*s,22*s), P(54*s,30*s), P(45*s,35*s) });
                }
            }
            else if (kind == "serpent")
            {
                using (var coilPen = new Pen(Color.FromArgb(245, 232, 236, 244), 10f * s))
                using (var outlinePen = new Pen(Color.FromArgb(240, 18, 20, 30), 13.5f * s))
                using (var headBrush = new SolidBrush(Color.FromArgb(240, 244, 248)))
                using (var eyeB = new SolidBrush(Color.FromArgb(250, 245, 190, 25)))
                using (var tongue = new Pen(Color.FromArgb(230, 220, 38, 38), 1.8f * s))
                {
                    coilPen.StartCap = LineCap.Round; coilPen.EndCap = LineCap.Round;
                    outlinePen.StartCap = LineCap.Round; outlinePen.EndCap = LineCap.Round;
                    var pts = new PointF[] { P(52*s,52*s), P(18*s,46*s), P(46*s,32*s), P(22*s,20*s), P(34*s,12*s) };
                    g.DrawCurve(outlinePen, pts, 0.55f);
                    g.DrawCurve(coilPen, pts, 0.55f);
                    g.FillEllipse(headBrush, 24 * s, 6 * s, 20 * s, 14 * s); g.DrawEllipse(ink, 24 * s, 6 * s, 20 * s, 14 * s);
                    g.FillEllipse(eyeB, 28 * s, 10 * s, 4 * s, 4 * s); g.FillEllipse(eyeB, 36 * s, 10 * s, 4 * s, 4 * s);
                    g.DrawLine(tongue, 34 * s, 20 * s, 34 * s, 27 * s);
                }
            }
            else if (kind == "toad")
            {
                using (var skin = new SolidBrush(Color.FromArgb(62, 138, 96)))
                using (var belly = new SolidBrush(Color.FromArgb(210, 225, 185)))
                using (var tongue = new SolidBrush(Color.FromArgb(238, 108, 148)))
                using (var goldEye = new SolidBrush(Color.FromArgb(250, 245, 200, 45)))
                {
                    g.FillEllipse(skin, 12 * s, 22 * s, 40 * s, 30 * s); g.DrawEllipse(ink, 12 * s, 22 * s, 40 * s, 30 * s);
                    g.FillEllipse(belly, 20 * s, 32 * s, 24 * s, 18 * s);
                    g.FillEllipse(skin, 16 * s, 12 * s, 12 * s, 12 * s); g.DrawEllipse(ink, 16 * s, 12 * s, 12 * s, 12 * s);
                    g.FillEllipse(skin, 36 * s, 12 * s, 12 * s, 12 * s); g.DrawEllipse(ink, 36 * s, 12 * s, 12 * s, 12 * s);
                    g.FillEllipse(goldEye, 19 * s, 15 * s, 6 * s, 6 * s); g.FillEllipse(goldEye, 39 * s, 15 * s, 6 * s, 6 * s);
                    g.FillEllipse(tongue, 30 * s, 30 * s, 26 * s, 7 * s); g.DrawEllipse(thinInk, 30 * s, 30 * s, 26 * s, 7 * s);
                }
            }
            else if (kind == "elephant")
            {
                using (var body = new SolidBrush(Color.FromArgb(88, 62, 122)))
                using (var ear = new SolidBrush(Color.FromArgb(118, 86, 156)))
                using (var tusk = new SolidBrush(Color.FromArgb(248, 245, 230)))
                using (var water = new SolidBrush(Color.FromArgb(190, 56, 189, 248)))
                {
                    g.FillEllipse(ear, 6 * s, 12 * s, 18 * s, 26 * s); g.DrawEllipse(ink, 6 * s, 12 * s, 18 * s, 26 * s);
                    g.FillEllipse(ear, 40 * s, 12 * s, 18 * s, 26 * s); g.DrawEllipse(ink, 40 * s, 12 * s, 18 * s, 26 * s);
                    g.FillEllipse(body, 14 * s, 10 * s, 36 * s, 38 * s); g.DrawEllipse(ink, 14 * s, 10 * s, 36 * s, 38 * s);
                    g.FillRectangle(body, 16 * s, 40 * s, 11 * s, 15 * s); g.DrawRectangle(ink, 16 * s, 40 * s, 11 * s, 15 * s);
                    g.FillRectangle(body, 37 * s, 40 * s, 11 * s, 15 * s); g.DrawRectangle(ink, 37 * s, 40 * s, 11 * s, 15 * s);
                    g.FillRectangle(body, 27 * s, 26 * s, 10 * s, 22 * s); g.DrawRectangle(ink, 27 * s, 26 * s, 10 * s, 22 * s);
                    var t1 = new PointF[] { P(26*s,30*s), P(14*s,40*s), P(24*s,36*s) };
                    var t2 = new PointF[] { P(38*s,30*s), P(50*s,40*s), P(40*s,36*s) };
                    g.FillPolygon(tusk, t1); g.DrawPolygon(thinInk, t1);
                    g.FillPolygon(tusk, t2); g.DrawPolygon(thinInk, t2);
                    g.FillEllipse(water, 22 * s, 44 * s, 20 * s, 12 * s);
                }
            }
            else if (kind == "rabbit")
            {
                using (var fur = new SolidBrush(Color.FromArgb(248, 248, 255)))
                using (var innerEar = new SolidBrush(Color.FromArgb(244, 168, 188)))
                using (var redEye = new SolidBrush(Color.FromArgb(245, 225, 25, 45)))
                {
                    g.FillEllipse(fur, 21 * s, 6 * s, 8 * s, 22 * s); g.DrawEllipse(ink, 21 * s, 6 * s, 8 * s, 22 * s);
                    g.FillEllipse(fur, 35 * s, 6 * s, 8 * s, 22 * s); g.DrawEllipse(ink, 35 * s, 6 * s, 8 * s, 22 * s);
                    g.FillEllipse(innerEar, 23 * s, 10 * s, 4 * s, 14 * s); g.FillEllipse(innerEar, 37 * s, 10 * s, 4 * s, 14 * s);
                    g.FillEllipse(fur, 16 * s, 24 * s, 32 * s, 28 * s); g.DrawEllipse(ink, 16 * s, 24 * s, 32 * s, 28 * s);
                    g.FillEllipse(redEye, 23 * s, 32 * s, 5 * s, 5 * s); g.FillEllipse(redEye, 36 * s, 32 * s, 5 * s, 5 * s);
                }
            }
            else if (kind == "deer")
            {
                using (var glow = new SolidBrush(Color.FromArgb(75, 52, 211, 153)))
                using (var fur = new SolidBrush(Color.FromArgb(228, 215, 195)))
                using (var antler = new Pen(Color.FromArgb(250, 234, 179, 8), 3.0f * s))
                using (var rctEye = new SolidBrush(Color.FromArgb(250, 52, 211, 153)))
                {
                    antler.StartCap = LineCap.Round; antler.EndCap = LineCap.Round;
                    g.FillEllipse(glow, 6 * s, 8 * s, 52 * s, 48 * s);
                    g.DrawLine(antler, 25 * s, 18 * s, 14 * s, 5 * s); g.DrawLine(antler, 18 * s, 11 * s, 22 * s, 4 * s);
                    g.DrawLine(antler, 39 * s, 18 * s, 50 * s, 5 * s); g.DrawLine(antler, 46 * s, 11 * s, 42 * s, 4 * s);
                    g.FillEllipse(fur, 18 * s, 28 * s, 28 * s, 22 * s); g.DrawEllipse(ink, 18 * s, 28 * s, 28 * s, 22 * s);
                    g.FillEllipse(fur, 21 * s, 15 * s, 22 * s, 18 * s); g.DrawEllipse(ink, 21 * s, 15 * s, 22 * s, 18 * s);
                    g.FillEllipse(rctEye, 25 * s, 21 * s, 4 * s, 4 * s); g.FillEllipse(rctEye, 35 * s, 21 * s, 4 * s, 4 * s);
                    g.FillEllipse(rctEye, 27 * s, 17 * s, 3 * s, 3 * s); g.FillEllipse(rctEye, 34 * s, 17 * s, 3 * s, 3 * s);
                }
            }
            else if (kind == "ox")
            {
                using (var body = new SolidBrush(Color.FromArgb(55, 58, 72)))
                using (var horn = new SolidBrush(Color.FromArgb(235, 225, 200)))
                using (var eye = new SolidBrush(Color.FromArgb(250, 239, 68, 68)))
                {
                    var h1 = new PointF[] { P(18*s,22*s), P(4*s,8*s), P(14*s,28*s) };
                    var h2 = new PointF[] { P(46*s,22*s), P(60*s,8*s), P(50*s,28*s) };
                    g.FillPolygon(horn, h1); g.DrawPolygon(ink, h1);
                    g.FillPolygon(horn, h2); g.DrawPolygon(ink, h2);
                    g.FillEllipse(body, 12 * s, 18 * s, 40 * s, 32 * s); g.DrawEllipse(ink, 12 * s, 18 * s, 40 * s, 32 * s);
                    g.FillRectangle(body, 17 * s, 44 * s, 9 * s, 12 * s); g.DrawRectangle(ink, 17 * s, 44 * s, 9 * s, 12 * s);
                    g.FillRectangle(body, 38 * s, 44 * s, 9 * s, 12 * s); g.DrawRectangle(ink, 38 * s, 44 * s, 9 * s, 12 * s);
                    g.FillEllipse(eye, 22 * s, 28 * s, 5 * s, 5 * s); g.FillEllipse(eye, 37 * s, 28 * s, 5 * s, 5 * s);
                }
            }
            else if (kind == "tiger")
            {
                using (var fur = new SolidBrush(Color.FromArgb(215, 118, 38)))
                using (var stripe = new Pen(Color.FromArgb(235, 20, 16, 28), 2.5f * s))
                using (var aura = new SolidBrush(Color.FromArgb(80, 126, 34, 206)))
                using (var eye = new SolidBrush(Color.FromArgb(255, 250, 204, 21)))
                {
                    g.FillEllipse(aura, 8 * s, 14 * s, 48 * s, 40 * s);
                    g.FillEllipse(fur, 14 * s, 22 * s, 36 * s, 28 * s); g.DrawEllipse(ink, 14 * s, 22 * s, 36 * s, 28 * s);
                    g.DrawLine(stripe, 22 * s, 24 * s, 20 * s, 36 * s); g.DrawLine(stripe, 32 * s, 22 * s, 32 * s, 35 * s); g.DrawLine(stripe, 42 * s, 24 * s, 44 * s, 36 * s);
                    g.FillEllipse(fur, 18 * s, 10 * s, 28 * s, 22 * s); g.DrawEllipse(ink, 18 * s, 10 * s, 28 * s, 22 * s);
                    g.FillEllipse(eye, 24 * s, 18 * s, 5 * s, 4 * s); g.FillEllipse(eye, 35 * s, 18 * s, 5 * s, 4 * s);
                }
            }
            else if (kind == "mahoraga")
            {
                using (var wheelPen = new Pen(Color.FromArgb(255, 234, 179, 8), 3.0f * s))
                using (var wheelGlow = new SolidBrush(Color.FromArgb(70, 250, 204, 21)))
                using (var skin = new SolidBrush(Color.FromArgb(242, 242, 248)))
                using (var cloth = new SolidBrush(Color.FromArgb(30, 32, 46)))
                using (var blade = new SolidBrush(Color.FromArgb(250, 254, 240, 138)))
                {
                    g.FillEllipse(wheelGlow, 14 * s, 1 * s, 36 * s, 24 * s);
                    g.DrawEllipse(wheelPen, 19 * s, 3 * s, 26 * s, 18 * s);
                    for (int a = 0; a < 8; a++)
                    {
                        double rad = a * Math.PI / 4.0;
                        g.DrawLine(wheelPen, 32 * s, 12 * s, (float)(32 + Math.Cos(rad) * 16) * s, (float)(12 + Math.Sin(rad) * 11) * s);
                    }
                    g.FillEllipse(skin, 16 * s, 20 * s, 32 * s, 26 * s); g.DrawEllipse(ink, 16 * s, 20 * s, 32 * s, 26 * s);
                    g.FillRectangle(cloth, 20 * s, 42 * s, 24 * s, 14 * s); g.DrawRectangle(ink, 20 * s, 42 * s, 24 * s, 14 * s);
                    g.FillEllipse(skin, 23 * s, 11 * s, 18 * s, 14 * s); g.DrawEllipse(ink, 23 * s, 11 * s, 18 * s, 14 * s);
                    var wL = new PointF[] { P(23*s,16*s), P(10*s,10*s), P(16*s,20*s) };
                    var wR = new PointF[] { P(41*s,16*s), P(54*s,10*s), P(48*s,20*s) };
                    g.FillPolygon(skin, wL); g.DrawPolygon(thinInk, wL);
                    g.FillPolygon(skin, wR); g.DrawPolygon(thinInk, wR);
                    var sword = new PointF[] { P(46*s,28*s), P(62*s,40*s), P(56*s,46*s), P(44*s,34*s) };
                    g.FillPolygon(blade, sword); g.DrawPolygon(ink, sword);
                }
            }
            else if (kind == "rika")
            {
                using (var aura = new SolidBrush(Color.FromArgb(95, 124, 58, 237)))
                using (var cyanGlow = new SolidBrush(Color.FromArgb(80, 56, 189, 248)))
                using (var body = new SolidBrush(Color.FromArgb(238, 232, 248)))
                using (var hair = new SolidBrush(Color.FromArgb(24, 18, 38)))
                using (var eye = new SolidBrush(Color.FromArgb(255, 244, 114, 182)))
                {
                    g.FillEllipse(aura, 4 * s, 4 * s, 56 * s, 54 * s);
                    g.FillEllipse(cyanGlow, 10 * s, 10 * s, 44 * s, 42 * s);
                    var cloak = new PointF[] { P(14*s,54*s), P(20*s,22*s), P(44*s,22*s), P(50*s,54*s) };
                    g.FillPolygon(hair, cloak); g.DrawPolygon(ink, cloak);
                    g.FillEllipse(body, 18 * s, 12 * s, 28 * s, 24 * s); g.DrawEllipse(ink, 18 * s, 12 * s, 28 * s, 24 * s);
                    g.FillEllipse(eye, 27 * s, 20 * s, 10 * s, 7 * s); g.DrawEllipse(thinInk, 27 * s, 20 * s, 10 * s, 7 * s);
                    var cL = new PointF[] { P(16*s,34*s), P(5*s,46*s), P(14*s,44*s) };
                    var cR = new PointF[] { P(48*s,34*s), P(59*s,46*s), P(50*s,44*s) };
                    g.FillPolygon(body, cL); g.DrawPolygon(ink, cL);
                    g.FillPolygon(body, cR); g.DrawPolygon(ink, cR);
                }
            }
            else if (kind == "chimera")
            {
                using (var aura = new SolidBrush(Color.FromArgb(95, 51, 65, 85)))
                using (var body = new SolidBrush(Color.FromArgb(30, 41, 59)))
                using (var wing = new SolidBrush(Color.FromArgb(71, 85, 105)))
                using (var glow = new Pen(Color.FromArgb(240, 250, 204, 21), 2.0f * s))
                using (var eye = new SolidBrush(Color.FromArgb(255, 248, 113, 113)))
                {
                    g.FillEllipse(aura, 6 * s, 8 * s, 52 * s, 46 * s);
                    var wL = new PointF[] { P(22*s,24*s), P(4*s,10*s), P(10*s,36*s) };
                    var wR = new PointF[] { P(42*s,24*s), P(60*s,10*s), P(54*s,36*s) };
                    g.FillPolygon(wing, wL); g.DrawPolygon(ink, wL);
                    g.FillPolygon(wing, wR); g.DrawPolygon(ink, wR);
                    g.FillEllipse(body, 18 * s, 14 * s, 28 * s, 36 * s); g.DrawEllipse(ink, 18 * s, 14 * s, 28 * s, 36 * s);
                    g.FillEllipse(eye, 24 * s, 22 * s, 5 * s, 5 * s); g.FillEllipse(eye, 35 * s, 22 * s, 5 * s, 5 * s);
                    g.DrawArc(glow, 14 * s, 12 * s, 36 * s, 36 * s, 200, 140);
                }
            }
            else if (kind == "training_dummy")
            {
                using (var woodDark = new SolidBrush(Color.FromArgb(118, 76, 42)))
                using (var woodMid = new SolidBrush(Color.FromArgb(164, 114, 66)))
                using (var straw = new SolidBrush(Color.FromArgb(228, 192, 108)))
                using (var redRing = new SolidBrush(Color.FromArgb(215, 42, 48)))
                using (var whiteRing = new SolidBrush(Color.FromArgb(248, 245, 238)))
                using (var iron = new SolidBrush(Color.FromArgb(108, 116, 130)))
                {
                    // Wooden base stand + post
                    g.FillEllipse(woodDark, 15 * s, 48 * s, 34 * s, 10 * s); g.DrawEllipse(ink, 15 * s, 48 * s, 34 * s, 10 * s);
                    g.FillRectangle(woodDark, 28 * s, 36 * s, 8 * s, 16 * s); g.DrawRectangle(ink, 28 * s, 36 * s, 8 * s, 16 * s);
                    // Crossbar arms with straw tufts
                    g.FillRectangle(woodMid, 9 * s, 24 * s, 46 * s, 6 * s); g.DrawRectangle(ink, 9 * s, 24 * s, 46 * s, 6 * s);
                    g.FillEllipse(straw, 5 * s, 22 * s, 8 * s, 10 * s); g.DrawEllipse(thinInk, 5 * s, 22 * s, 8 * s, 10 * s);
                    g.FillEllipse(straw, 51 * s, 22 * s, 8 * s, 10 * s); g.DrawEllipse(thinInk, 51 * s, 22 * s, 8 * s, 10 * s);
                    // Stuffed torso + bullseye target
                    g.FillRectangle(straw, 20 * s, 20 * s, 24 * s, 20 * s); g.DrawRectangle(ink, 20 * s, 20 * s, 24 * s, 20 * s);
                    g.FillEllipse(redRing, 23 * s, 22 * s, 18 * s, 16 * s); g.DrawEllipse(thinInk, 23 * s, 22 * s, 18 * s, 16 * s);
                    g.FillEllipse(whiteRing, 26.5f * s, 25 * s, 11 * s, 10 * s);
                    g.FillEllipse(redRing, 29.5f * s, 27.5f * s, 5 * s, 5 * s);
                    // Burlap head + iron training helmet
                    g.FillEllipse(straw, 23 * s, 7 * s, 18 * s, 15 * s); g.DrawEllipse(ink, 23 * s, 7 * s, 18 * s, 15 * s);
                    g.FillPie(iron, 22 * s, 5 * s, 20 * s, 14 * s, 180, 180); g.DrawPie(ink, 22 * s, 5 * s, 20 * s, 14 * s, 180, 180);
                    g.DrawLine(thinInk, 28 * s, 15 * s, 30 * s, 17 * s); g.DrawLine(thinInk, 30 * s, 15 * s, 28 * s, 17 * s);
                    g.DrawLine(thinInk, 34 * s, 15 * s, 36 * s, 17 * s); g.DrawLine(thinInk, 36 * s, 15 * s, 34 * s, 17 * s);
                }
            }

            bmp.Save(outPath, ImageFormat.Png);
        }
    }
}
"@

Add-Type -TypeDefinition $csCode -ReferencedAssemblies System.Drawing

$specs = @(
    @{ Id = 9001; Name = "summon_sh_divine_dog_white"; Kind = "dog_white"; Size = 128 },
    @{ Id = 9002; Name = "summon_sh_divine_dog_black"; Kind = "dog_black"; Size = 128 },
    @{ Id = 9003; Name = "summon_sh_nue";              Kind = "nue";       Size = 128 },
    @{ Id = 9004; Name = "summon_sh_great_serpent";    Kind = "serpent";   Size = 128 },
    @{ Id = 9005; Name = "summon_sh_toad";             Kind = "toad";      Size = 128 },
    @{ Id = 9006; Name = "summon_sh_max_elephant";     Kind = "elephant";  Size = 192 },
    @{ Id = 9007; Name = "summon_sh_rabbit_escape";    Kind = "rabbit";    Size = 64  },
    @{ Id = 9008; Name = "summon_sh_round_deer";       Kind = "deer";      Size = 128 },
    @{ Id = 9009; Name = "summon_sh_piercing_ox";      Kind = "ox";        Size = 128 },
    @{ Id = 9010; Name = "summon_sh_tiger_funeral";    Kind = "tiger";     Size = 128 },
    @{ Id = 9011; Name = "summon_sh_mahoraga";         Kind = "mahoraga";  Size = 192 },
    @{ Id = 9012; Name = "summon_yuta_rika";           Kind = "rika";           Size = 192; StaticOnly = $false },
    @{ Id = 9013; Name = "summon_sh_chimera";          Kind = "chimera";        Size = 128; StaticOnly = $false },
    @{ Id = 9014; Name = "prop_training_dummy";        Kind = "training_dummy"; Size = 96;  StaticOnly = $true  }
)

$nbCount = 0
$synthCount = 0
$walkNbCount = 0
$walkSynthCount = 0
foreach ($sp in $specs) {
    $outPath = Join-Path $outDir ("outfit_" + $sp.Id + ".png")
    $rawPath = Join-Path $rawDir ($sp.Name + "_raw.jpg")
    if (Test-Path $rawPath) {
        [AnimeSummonSpriteGen]::ProcessRawChromaGreen($rawPath, $outPath, $sp.Size)
        $nbCount++
    } else {
        [AnimeSummonSpriteGen]::GenerateCreature($sp.Kind, $outPath, $sp.Size)
        $synthCount++
    }

    if ($sp.ContainsKey("StaticOnly") -and $sp.StaticOnly) { continue }

    $walkOutPath = Join-Path $outDir ("outfit_" + $sp.Id + "_walk.png")
    $walkRawPath = Join-Path $rawDir ($sp.Name + "_walk_raw.jpg")
    if (Test-Path $walkRawPath) {
        [AnimeSummonSpriteGen]::ProcessRawChromaGreenWalkSheet($walkRawPath, $walkOutPath, $sp.Size)
        $walkNbCount++
    } else {
        [AnimeSummonSpriteGen]::SynthesizeWalkStripFromStatic($outPath, $walkOutPath, $sp.Kind, $sp.Size)
        $walkSynthCount++
    }
}

Write-Output "=== SUMMON SPRITES GENERATED: Base(Total=$($specs.Count) NanoBanana=$nbCount Synth=$synthCount) | Walk4F(NanoBanana=$walkNbCount Synth=$walkSynthCount) ==="
