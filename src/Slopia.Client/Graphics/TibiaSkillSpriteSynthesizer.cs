using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Effects;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sintetizador de alta definição (64×64 × 6 quadros = 384×64 RGBA 32-bit) de sprites/efeitos ÚNICOS por habilidade:
/// Produz efeitos detalhados em múltiplas camadas (halo volumétrico, núcleo incandescente, trilhas geométricas,
/// runas, relâmpagos ramificados, cúpulas facetadas, pétalas e partículas específicas do estilo da skill).
/// </summary>
public sealed class TibiaSkillSpriteSynthesizer : IDisposable
{
    public const int FrameSize = 64;
    public const int FrameCount = 6;
    private const int MaxCachedSheets = 512;

    private readonly GraphicsDevice _device;
    private readonly Dictionary<int, Texture2D> _cache = new();
    private readonly Queue<int> _lru = new();

    public TibiaSkillSpriteSynthesizer(GraphicsDevice device)
    {
        _device = device;
    }

    public Texture2D GetOrSynthesize(SkillVisualBlueprint blueprint)
    {
        if (_cache.TryGetValue(blueprint.VisualSeed, out var existing))
            return existing;

        if (_cache.Count >= MaxCachedSheets && _lru.Count > 0)
        {
            var oldest = _lru.Dequeue();
            if (_cache.Remove(oldest, out var oldTex))
                oldTex.Dispose();
        }

        var safeBp = blueprint with
        {
            FrameCount = Math.Max(FrameCount, blueprint.FrameCount),
            Scale = Math.Clamp(blueprint.Scale, 0.75, 1.85)
        };

        var canvas = SynthesizeSpriteSheetCanvas(safeBp);
        var tex = canvas.ToTexture2D(_device);
        _cache[blueprint.VisualSeed] = tex;
        _lru.Enqueue(blueprint.VisualSeed);
        return tex;
    }

    public static Rectangle GetFrameSourceRect(int frameIndex)
    {
        var f = ((frameIndex % FrameCount) + FrameCount) % FrameCount;
        return new Rectangle(f * FrameSize, 0, FrameSize, FrameSize);
    }

    /// <summary>
    /// Gera a sprite-sheet RGBA 384×64 (6 quadros fluidos de 64×64) em memória,
    /// determinística, detalhada e 100% única para cada SkillVisualBlueprint.
    /// </summary>
    public static TibiaPixelCanvas SynthesizeSpriteSheetCanvas(SkillVisualBlueprint bp)
    {
        if (TrySynthesizeOtspSkillSheet(bp, out var otspSheet))
            return otspSheet;

        var sheet = new TibiaPixelCanvas(FrameSize * FrameCount, FrameSize);

        var primary = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(110, 210, 255));
        var secondary = TibiaPixelCanvas.FromHex(bp.SecondaryColorHex, new Color(196, 240, 255));
        var accent = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
        var outline = TibiaPixelCanvas.FromHex(bp.OutlineColorHex, new Color(24, 18, 32));

        for (var f = 0; f < FrameCount; f++)
        {
            var cell = new TibiaPixelCanvas(FrameSize, FrameSize);
            var t = f / (float)(FrameCount - 1);
            PaintSkillFrame(cell, bp, t, f, primary, secondary, accent, outline);
            cell.RefinePixelArtInRect(1, 1, FrameSize - 2, FrameSize - 2, applyInternalAA: true);
            cell.AddSelectiveOutlineInRect(1, 1, FrameSize - 2, FrameSize - 2, new Color(outline.R, outline.G, outline.B, (byte)215));
            sheet.BlitFrom(cell, f * FrameSize, 0);
        }

        return sheet;
    }

    private static void PaintSkillFrame(
        TibiaPixelCanvas c,
        SkillVisualBlueprint bp,
        float t,
        int f,
        Color primary,
        Color secondary,
        Color accent,
        Color outline)
    {
        var rng = new Random(bp.VisualSeed ^ 0x5A17);
        var cx = FrameSize * 0.5f;
        var cy = FrameSize * 0.5f;
        var baseRot = (float)(rng.NextDouble() * Math.PI * 2.0);
        var spin = baseRot + (t * MathF.PI * 1.75f);
        var petalsOrSpikes = 3 + (bp.CoreShape % 6);
        var pulse = 0.80f + (MathF.Sin(t * MathF.PI) * 0.34f);
        var glowSoft = new Color(primary.R, primary.G, primary.B, (byte)70);
        var glowMid = new Color(secondary.R, secondary.G, secondary.B, (byte)125);

        // Halo atmosférico suave sob o núcleo da habilidade
        c.FillCircle(cx, cy, 24f * pulse, new Color(primary.R, primary.G, primary.B, (byte)32));

        switch (bp.Archetype)
        {
            case SkillVisualArchetype.SlashArc:
            {
                // Duplo arco cortante volumétrico com lâmina incandescente, rastro translúcido e brilhos metálicos!
                var sweepStart = -1.45f + (t * 0.72f);
                var sweepEnd = sweepStart + 2.15f;
                var radius = 20f + (bp.CoreShape % 5);
                for (var a = sweepStart; a <= sweepEnd; a += 0.032f)
                {
                    var frac = (a - sweepStart) / (sweepEnd - sweepStart);
                    var w = MathF.Sin(frac * MathF.PI);
                    var outerR = radius + (w * 3.5f);
                    var px = cx + MathF.Cos(a) * outerR;
                    var py = cy + MathF.Sin(a) * outerR * 0.86f;
                    c.FillCircle(px, py, 2.5f + w * 4.2f, glowSoft);
                    c.FillCircle(px, py, 1.8f + w * 2.8f, frac > 0.68f ? accent : (frac > 0.32f ? secondary : primary));
                    if (frac > 0.55f)
                        c.FillCircle(cx + MathF.Cos(a) * (outerR + 1.6f), cy + MathF.Sin(a) * (outerR + 1.6f) * 0.86f, 1.3f, Color.White);
                }
                // Rastro interno secundário
                for (var a = sweepStart + 0.25f; a <= sweepEnd - 0.15f; a += 0.05f)
                    c.FillCircle(cx + MathF.Cos(a) * (radius - 6f), cy + MathF.Sin(a) * (radius - 6f) * 0.86f, 1.4f, glowMid);
                if (bp.CoreShape % 2 == 0)
                {
                    c.DrawLine((int)(cx - 19), (int)(cy + 16 - t * 26), (int)(cx + 21), (int)(cy - 18 + t * 24), primary, 4);
                    c.DrawLine((int)(cx - 18), (int)(cy + 15 - t * 26), (int)(cx + 20), (int)(cy - 17 + t * 24), Color.White, 1);
                }
                break;
            }

            case SkillVisualArchetype.EnergyOrb:
            {
                // Esfera plasmática com anéis orbitais inclinados, cauda helicoidal dupla e núcleo branco brilhante!
                var r = (10.5f + (bp.CoreShape % 4)) * pulse;
                c.FillCircle(cx + 3, cy, r + 5.5f, glowSoft);
                // Cauda flamejante/plasmática dupla à esquerda
                for (var i = 1; i <= 8; i++)
                {
                    var frac = i / 8f;
                    var tx = cx + 2 - (i * 3.4f);
                    var wave1 = MathF.Sin(t * 10f + i * 0.9f) * (3.2f + (bp.CoreShape % 3));
                    var wave2 = -wave1 * 0.7f;
                    c.FillCircle(tx, cy + wave1, MathF.Max(1.6f, r * (0.72f - frac * 0.58f)), i % 2 == 0 ? secondary : primary);
                    c.FillCircle(tx, cy + wave2, MathF.Max(1.2f, r * (0.45f - frac * 0.35f)), accent);
                }
                c.FillCircleShaded(cx + 4, cy, r, secondary, primary, outline);
                c.DrawRing(cx + 4, cy, r + 3.2f, r + 1.8f, new Color(accent.R, accent.G, accent.B, (byte)160));
                c.FillCircle(cx + 4, cy, r * 0.56f, accent);
                c.FillCircle(cx + 2, cy - 2, r * 0.30f, Color.White);
                for (var s = 0; s < petalsOrSpikes; s++)
                {
                    var ang = spin + (s * MathF.Tau / petalsOrSpikes);
                    var ox = cx + 4 + MathF.Cos(ang) * (r + 5.2f);
                    var oy = cy + MathF.Sin(ang) * (r + 5.2f) * 0.75f;
                    c.FillCircle(ox, oy, 2.2f, accent);
                    c.SetPixel((int)ox, (int)oy, Color.White);
                }
                break;
            }

            case SkillVisualArchetype.ElementalBeam:
            {
                // Feixe de alta potência com 4 camadas concêntricas, espirais duplas e anéis de foco!
                var beamH = 6 + (int)(MathF.Sin(t * MathF.PI) * 9f) + (bp.CoreShape % 3);
                c.FillRect(2, (int)(cy - beamH - 4), FrameSize - 4, (beamH + 4) * 2, glowSoft);
                c.FillRect(2, (int)(cy - beamH), FrameSize - 4, beamH * 2, new Color(primary.R, primary.G, primary.B, (byte)225));
                c.FillRect(2, (int)(cy - beamH * 0.58f), FrameSize - 4, Math.Max(3, (int)(beamH * 1.16f)), secondary);
                c.FillRect(2, (int)(cy - 2.5f), FrameSize - 4, 5, accent);
                c.FillRect(2, (int)(cy - 1f), FrameSize - 4, 2, Color.White);

                // Anéis de compressão ao longo do raio
                for (var rx = 10 + (f * 6) % 14; rx < FrameSize - 6; rx += 15)
                {
                    c.FillEllipse(rx, cy, 3f, beamH + 4f, glowMid);
                    c.DrawLine(rx, (int)(cy - beamH - 3), rx, (int)(cy + beamH + 3), Color.White);
                }
                // Dupla hélice energética
                for (var x = 4; x < FrameSize - 4; x += 2)
                {
                    var w1 = MathF.Sin((x * 0.24f) - (t * 16f)) * (beamH + 3.5f);
                    c.FillCircle(x, cy + w1, 1.8f, accent);
                    c.FillCircle(x, cy - w1 * 0.8f, 1.4f, Color.White);
                }
                break;
            }

            case SkillVisualArchetype.MeteorDrop:
            {
                // Meteoro rochoso incandescente com fissuras de lava, cauda de chamas e onda de choque ao impactar!
                var r = 12.5f + (bp.CoreShape % 4);
                // Cauda flamejante ascendente
                for (var i = 0; i < 10; i++)
                {
                    var fx = cx + ((i - 4.5f) * 3.4f);
                    var fy = cy - 10 - ((i * 5 + f * 3) % 18);
                    c.DrawLine((int)cx, (int)(cy + 3), (int)fx, (int)fy, i % 3 == 0 ? accent : (i % 2 == 0 ? secondary : primary), 4);
                }
                c.FillCircle(cx, cy + 4, r + 4.5f, glowSoft);
                c.FillCircleShaded(cx, cy + 4, r, secondary, primary, outline);
                // Fissuras incandescentes na rocha do meteoro
                c.DrawLine((int)(cx - 6), (int)(cy - 2), (int)(cx + 4), (int)(cy + 8), accent, 2);
                c.DrawLine((int)(cx + 5), (int)(cy - 1), (int)(cx - 3), (int)(cy + 10), Color.White, 1);
                c.FillCircle(cx - 3, cy + 1, r * 0.42f, accent);
                c.FillCircle(cx - 4, cy, r * 0.22f, Color.White);
                if (f >= 3)
                {
                    var shockR = 17f + (f - 3) * 4.5f;
                    c.DrawRing(cx, cy + 6, shockR, shockR - 3.5f, primary);
                    c.DrawRing(cx, cy + 6, shockR - 1f, shockR - 2.4f, accent);
                }
                break;
            }

            case SkillVisualArchetype.ShockwaveNova:
            {
                var rad = 8f + (t * 21f);
                c.DrawRing(cx, cy, rad + 3f, MathF.Max(1f, rad - 5.5f), glowSoft);
                c.DrawRing(cx, cy, rad, MathF.Max(1f, rad - 4.5f), primary);
                c.DrawRing(cx, cy, MathF.Max(2f, rad - 1.2f), MathF.Max(0.5f, rad - 3.0f), secondary);
                c.DrawRing(cx, cy, MathF.Max(1f, rad * 0.58f), MathF.Max(0.5f, rad * 0.58f - 2.2f), accent);
                DrawStarBurst(c, cx, cy, petalsOrSpikes * 2, rad * 0.92f, spin, secondary);
                DrawStarBurst(c, cx, cy, petalsOrSpikes, rad * 0.72f, -spin * 0.7f, Color.White);
                c.FillCircle(cx, cy, MathF.Max(2.5f, 8.5f * (1f - t * 0.55f)), Color.White);
                break;
            }

            case SkillVisualArchetype.RunicCircle or SkillVisualArchetype.DomainExpansion:
            {
                // Selo Rúnico / Expansão de Domínio complexo com anéis triplos, polígono inscrito e runas brilhantes!
                var rad = bp.Archetype == SkillVisualArchetype.DomainExpansion ? 26f : 22f;
                c.FillCircle(cx, cy, rad, new Color(primary.R, primary.G, primary.B, (byte)42));
                c.DrawRing(cx, cy, rad, rad - 3.2f, primary);
                c.DrawRing(cx, cy, rad - 1.2f, rad - 2.2f, Color.White);
                c.DrawRing(cx, cy, rad * 0.72f, rad * 0.72f - 2.6f, secondary);
                c.DrawRing(cx, cy, rad * 0.38f, rad * 0.38f - 1.8f, accent);

                var pts = new Vector2[petalsOrSpikes];
                for (var i = 0; i < petalsOrSpikes; i++)
                {
                    var a = spin + (i * MathF.Tau / petalsOrSpikes);
                    pts[i] = new Vector2(cx + MathF.Cos(a) * (rad - 3f), cy + MathF.Sin(a) * (rad - 3f));
                }
                var step = petalsOrSpikes >= 5 ? 2 : 1;
                for (var i = 0; i < petalsOrSpikes; i++)
                {
                    var next = pts[(i + step) % petalsOrSpikes];
                    c.DrawLine((int)pts[i].X, (int)pts[i].Y, (int)next.X, (int)next.Y, primary, 3);
                    c.DrawLine((int)pts[i].X, (int)pts[i].Y, (int)next.X, (int)next.Y, accent, 1);
                    c.FillCircle(pts[i].X, pts[i].Y, 3.0f, secondary);
                    c.FillCircle(pts[i].X, pts[i].Y, 1.5f, Color.White);
                }
                // Glifos rúnicos entre os anéis
                for (var g = 0; g < 12; g++)
                {
                    var ga = -spin * 0.8f + (g * MathF.Tau / 12f);
                    var gx = cx + MathF.Cos(ga) * (rad * 0.86f);
                    var gy = cy + MathF.Sin(ga) * (rad * 0.86f);
                    c.FillRect((int)gx - 1, (int)gy - 1, 2, 2, g % 2 == 0 ? Color.White : accent);
                }
                c.FillCircle(cx, cy, 5.2f * pulse, secondary);
                c.FillCircle(cx, cy, 2.6f * pulse, Color.White);
                break;
            }

            case SkillVisualArchetype.LightningStrike or SkillVisualArchetype.ChainArc:
            {
                var boltRng = new Random(bp.VisualSeed ^ (f * 4999));
                var px = (int)cx;
                var py = 3;
                for (var seg = 0; seg < 7; seg++)
                {
                    var nx = Math.Clamp((int)cx + boltRng.Next(-15, 16), 6, FrameSize - 7);
                    var ny = Math.Min(FrameSize - 6, py + 8);
                    c.DrawLine(px, py, nx, ny, glowSoft, 9);
                    c.DrawLine(px, py, nx, ny, primary, 5);
                    c.DrawLine(px, py, nx, ny, secondary, 3);
                    c.DrawLine(px, py, nx, ny, Color.White, 1);
                    if (seg % 2 == 1)
                    {
                        var bx = Math.Clamp(nx + boltRng.Next(-13, 14), 5, FrameSize - 6);
                        var by = Math.Min(FrameSize - 5, ny + 8);
                        c.DrawLine(nx, ny, bx, by, primary, 3);
                        c.DrawLine(nx, ny, bx, by, Color.White, 1);
                    }
                    px = nx; py = ny;
                }
                c.DrawRing(px, py, 10f * pulse, 7.5f * pulse, primary);
                c.FillCircle(px, py, 6.5f * pulse, secondary);
                c.FillCircle(px, py, 3.2f, Color.White);
                break;
            }

            case SkillVisualArchetype.ShadowVortex:
            {
                var arms = Math.Max(4, petalsOrSpikes);
                for (var arm = 0; arm < arms; arm++)
                {
                    var baseA = spin + (arm * MathF.Tau / arms);
                    for (var s = 0; s < 18; s++)
                    {
                        var frac = s / 17f;
                        var r = 4f + frac * 22f;
                        var a = baseA + frac * 2.8f;
                        var vx = cx + MathF.Cos(a) * r;
                        var vy = cy + MathF.Sin(a) * r;
                        c.FillCircle(vx, vy, 3.8f - frac * 1.8f, s < 6 ? accent : (s < 12 ? secondary : primary));
                    }
                }
                c.FillCircle(cx, cy, 7.5f, outline);
                c.DrawRing(cx, cy, 9.2f, 7.2f, accent);
                c.DrawRing(cx, cy, 12.0f, 10.5f, primary);
                break;
            }

            case SkillVisualArchetype.ShieldDome:
            {
                var rad = 19f + (MathF.Sin(t * MathF.PI) * 4.5f);
                c.FillCircle(cx, cy, rad, new Color(primary.R, primary.G, primary.B, (byte)85));
                c.DrawRing(cx, cy, rad + 2f, rad - 3.5f, primary);
                c.DrawRing(cx, cy, rad - 1f, rad - 2.6f, secondary);
                c.DrawRing(cx, cy, rad * 0.62f, rad * 0.62f - 1.6f, new Color(accent.R, accent.G, accent.B, (byte)150));
                DrawStarBurst(c, cx, cy, 6, rad * 0.85f, baseRot + t * 0.6f, new Color(accent.R, accent.G, accent.B, (byte)190));
                c.FillCircle(cx - 7, cy - 7, 4.2f, new Color(255, 255, 255, 210));
                c.FillCircle(cx - 9, cy - 9, 2.0f, Color.White);
                break;
            }

            case SkillVisualArchetype.HealingBloom:
            {
                var bloomR = 8f + (t * 14f);
                c.DrawRing(cx, cy, bloomR + 4f, bloomR + 1.5f, glowMid);
                for (var p = 0; p < petalsOrSpikes + 2; p++)
                {
                    var a = spin * 0.45f + (p * MathF.Tau / (petalsOrSpikes + 2));
                    var px = cx + MathF.Cos(a) * bloomR;
                    var py = cy + MathF.Sin(a) * bloomR;
                    c.FillCircleShaded(px, py, 6.2f, accent, secondary, primary);
                    c.FillCircle(px, py, 2.2f, Color.White);
                }
                c.FillCircle(cx, cy, 9.5f, glowMid);
                c.FillRect((int)cx - 3, (int)cy - 10, 6, 20, accent);
                c.FillRect((int)cx - 10, (int)cy - 3, 20, 6, accent);
                c.FillRect((int)cx - 2, (int)cy - 8, 4, 16, Color.White);
                c.FillRect((int)cx - 8, (int)cy - 2, 16, 4, Color.White);
                break;
            }

            case SkillVisualArchetype.SummonPortal:
            {
                var w = 10f + (t * 15f);
                c.FillEllipse(cx, cy + 12, w + 3f, (w + 3f) * 0.45f, glowSoft);
                c.FillEllipse(cx, cy + 12, w, w * 0.44f, primary);
                c.FillEllipse(cx, cy + 12, w * 0.68f, w * 0.30f, secondary);
                c.FillEllipse(cx, cy + 12, w * 0.36f, w * 0.16f, Color.White);
                c.FillRect((int)(cx - w * 0.55f), (int)(cy - 20), (int)(w * 1.1f), 32, new Color(primary.R, primary.G, primary.B, (byte)95));
                c.FillRect((int)(cx - w * 0.28f), (int)(cy - 22), (int)(w * 0.56f), 34, new Color(secondary.R, secondary.G, secondary.B, (byte)155));
                c.FillRect((int)(cx - 2), (int)(cy - 24), 4, 36, Color.White);
                break;
            }

            case SkillVisualArchetype.FangBite:
            {
                var gap = (1f - MathF.Sin(t * MathF.PI)) * 14f + 2.5f;
                c.FillEllipse(cx, cy, 22f, 12f, glowSoft);
                for (var i = -2; i <= 2; i++)
                {
                    var fx = cx + i * 8.2f;
                    var len = i == 0 ? 10f : (Math.Abs(i) == 1 ? 14f : 8f);
                    c.FillTriangle(fx - 3.5f, cy - gap - len, fx + 3.5f, cy - gap - len, fx, cy - gap, i % 2 == 0 ? accent : secondary);
                    c.FillTriangle(fx - 3.5f, cy + gap + len, fx + 3.5f, cy + gap + len, fx, cy + gap, i % 2 == 0 ? accent : primary);
                    c.DrawLine((int)fx, (int)(cy - gap - len), (int)fx, (int)(cy - gap), Color.White);
                }
                break;
            }

            case SkillVisualArchetype.ChronoClock:
            {
                c.FillCircle(cx, cy, 23f, new Color(primary.R, primary.G, primary.B, (byte)52));
                c.DrawRing(cx, cy, 24f, 20f, primary);
                c.DrawRing(cx, cy, 20.5f, 18.8f, accent);
                c.DrawRing(cx, cy, 14f, 12.6f, secondary);
                for (var h = 0; h < 12; h++)
                {
                    var a = h * (MathF.Tau / 12f);
                    c.FillCircle(cx + MathF.Cos(a) * 16.5f, cy + MathF.Sin(a) * 16.5f, h % 3 == 0 ? 2.0f : 1.2f, Color.White);
                }
                var hAng = spin * 0.7f;
                var mAng = spin * 2.8f;
                c.DrawLine((int)cx, (int)cy, (int)(cx + MathF.Cos(hAng) * 11), (int)(cy + MathF.Sin(hAng) * 11), secondary, 3);
                c.DrawLine((int)cx, (int)cy, (int)(cx + MathF.Cos(mAng) * 16), (int)(cy + MathF.Sin(mAng) * 16), Color.White, 2);
                c.FillCircle(cx, cy, 3.2f, accent);
                break;
            }

            case SkillVisualArchetype.BladeBarrage:
            {
                var count = 4 + (bp.CoreShape % 3);
                for (var i = 0; i < count; i++)
                {
                    var offset = (i - (count - 1) * 0.5f) * 8.5f;
                    var advance = (t - 0.5f) * 14f;
                    var sx = cx - 15 + advance + (i % 2) * 4;
                    var sy = cy + offset;
                    c.DrawLine((int)sx, (int)sy, (int)(sx + 23), (int)(sy - 6), glowSoft, 6);
                    c.DrawLine((int)sx, (int)sy, (int)(sx + 23), (int)(sy - 6), primary, 4);
                    c.DrawLine((int)(sx + 2), (int)sy, (int)(sx + 24), (int)(sy - 6), Color.White, 1);
                    c.DrawLine((int)(sx + 2), (int)(sy - 3), (int)(sx + 5), (int)(sy + 3), accent, 2);
                }
                break;
            }
        }

        // Partículas estilizadas específicas do SkillVisualParticleStyle ao redor da habilidade!
        PaintStyledSignatureParticles(c, bp, cx, cy, f, primary, secondary, accent);
    }

    private static void PaintStyledSignatureParticles(
        TibiaPixelCanvas c,
        SkillVisualBlueprint bp,
        float cx,
        float cy,
        int f,
        Color primary,
        Color secondary,
        Color accent)
    {
        var pRng = new Random(bp.VisualSeed ^ (f * 919));
        for (var p = 0; p < 12; p++)
        {
            var pa = (float)(pRng.NextDouble() * Math.PI * 2.0);
            var pr = 12f + (float)(pRng.NextDouble() * 16f);
            var px = (int)(cx + MathF.Cos(pa) * pr);
            var py = (int)(cy + MathF.Sin(pa) * pr);

            switch (bp.ParticleStyle)
            {
                case SkillVisualParticleStyle.IceShards:
                    c.DrawLine(px - 2, py, px + 2, py, Color.White);
                    c.DrawLine(px, py - 2, px, py + 2, secondary);
                    break;
                case SkillVisualParticleStyle.Embers:
                    c.FillCircle(px, py, 1.8f, p % 2 == 0 ? accent : primary);
                    c.SetPixel(px, py - 2, secondary);
                    break;
                case SkillVisualParticleStyle.Stars or SkillVisualParticleStyle.Runes:
                    c.SetPixel(px, py, Color.White);
                    c.SetPixel(px - 1, py, accent);
                    c.SetPixel(px + 1, py, accent);
                    c.SetPixel(px, py - 1, secondary);
                    c.SetPixel(px, py + 1, secondary);
                    break;
                case SkillVisualParticleStyle.Bubbles:
                    c.DrawRing(px, py, 2.4f, 1.2f, secondary);
                    c.SetPixel(px - 1, py - 1, Color.White);
                    break;
                case SkillVisualParticleStyle.Petals:
                    c.FillEllipse(px, py, 2.4f, 1.4f, p % 2 == 0 ? accent : secondary);
                    break;
                case SkillVisualParticleStyle.BloodDrops:
                    c.FillCircle(px, py, 1.8f, primary);
                    c.SetPixel(px, py - 2, accent);
                    break;
                default:
                    c.FillCircle(px, py, 1.5f, p % 2 == 0 ? accent : secondary);
                    break;
            }
        }
    }

    private static void DrawStarBurst(TibiaPixelCanvas c, float cx, float cy, int spikes, float radius, float rotation, Color color)
    {
        for (var i = 0; i < spikes; i++)
        {
            var a = rotation + (i * MathF.Tau / spikes);
            var x2 = (int)(cx + MathF.Cos(a) * radius);
            var y2 = (int)(cy + MathF.Sin(a) * radius);
            c.DrawLine((int)cx, (int)cy, x2, y2, color, 2);
        }
    }

    private static bool TrySynthesizeOtspSkillSheet(SkillVisualBlueprint bp, out TibiaPixelCanvas sheet)
    {
        sheet = null!;
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        // Mapeia cada arquétipo de skill para os efeitos mágicos animados reais do Tibia (pixelart/ E#1..E#50 ou OTSP E#01..E#15)
        var (primaryEffectId, secondaryEffectId, drawSigil) = full
            ? bp.Archetype switch
            {
                SkillVisualArchetype.SlashArc => (42, 4, false),          // Whirlwind / Sparks
                SkillVisualArchetype.BladeBarrage => (42, 18, false),     // Whirlwind / Sudden Death
                SkillVisualArchetype.EnergyOrb => (12, 13, false),        // Energy Area / Magic Blue
                SkillVisualArchetype.ElementalBeam => (11, 7, false),     // Energy Damage / Fire Area
                SkillVisualArchetype.MeteorDrop => (37, 6, false),        // Giant Explosion / Explosion
                SkillVisualArchetype.ShockwaveNova => (5, 12, true),      // Explosion Area / Energy
                SkillVisualArchetype.RunicCircle => (48, 13, true),       // Holy Area / Magic Blue
                SkillVisualArchetype.LightningStrike => (40, 11, false),  // Thunder / Energy
                SkillVisualArchetype.ShadowVortex => (18, 14, true),      // Mort Area / Red Shimmer
                SkillVisualArchetype.ShieldDome => (13, 48, true),        // Magic Blue / Holy Shield
                SkillVisualArchetype.HealingBloom => (15, 13, true),      // Green Shimmer / Magic Blue
                SkillVisualArchetype.SummonPortal => (11, 13, true),      // Teleport / Shimmer
                SkillVisualArchetype.ChainArc => (40, 4, false),          // Thunder / Sparks
                SkillVisualArchetype.FangBite => (1, 16, false),          // Draw Blood / Fire Hit
                SkillVisualArchetype.ChronoClock => (43, 13, true),       // Ice Tornado / Magic Blue
                SkillVisualArchetype.DomainExpansion => (37, 48, true),   // Giant Explosion / Holy Domain
                _ => (13, 12, false)
            }
            : bp.Archetype switch
            {
                SkillVisualArchetype.SlashArc => (15, 1, false),
                SkillVisualArchetype.BladeBarrage => (15, 13, false),
                SkillVisualArchetype.EnergyOrb => (2, 8, false),
                SkillVisualArchetype.ElementalBeam => (11, 4, false),
                SkillVisualArchetype.MeteorDrop => (14, 12, false),
                SkillVisualArchetype.ShockwaveNova => (12, 2, true),
                SkillVisualArchetype.RunicCircle => (5, 2, true),
                SkillVisualArchetype.LightningStrike => (4, 13, false),
                SkillVisualArchetype.ShadowVortex => (3, 10, true),
                SkillVisualArchetype.ShieldDome => (2, 5, true),
                SkillVisualArchetype.HealingBloom => (5, 7, true),
                SkillVisualArchetype.SummonPortal => (3, 5, true),
                SkillVisualArchetype.ChainArc => (4, 1, false),
                SkillVisualArchetype.FangBite => (1, 9, false),
                SkillVisualArchetype.ChronoClock => (5, 8, true),
                SkillVisualArchetype.DomainExpansion => (13, 12, true),
                _ => (2, 5, false)
            };

        if (!pack.TryGetEffect(primaryEffectId, out var primaryThing))
            return false;

        var primary = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(110, 210, 255));
        var secondary = TibiaPixelCanvas.FromHex(bp.SecondaryColorHex, new Color(196, 240, 255));
        var accent = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
        var flip = (bp.VisualSeed & 1) == 1;
        var hasSecondary = pack.TryGetEffect(secondaryEffectId, out var secondaryThing);

        sheet = new TibiaPixelCanvas(FrameSize * FrameCount, FrameSize);

        for (var f = 0; f < FrameCount; f++)
        {
            var cell = new TibiaPixelCanvas(FrameSize, FrameSize);
            var t = f / (float)(FrameCount - 1);
            var cx = FrameSize * 0.5f;
            var cy = FrameSize * 0.5f;

            // Halo suave + círculo rúnico de chão se a habilidade tiver sigilo/domínio
            var pulse = 0.85f + MathF.Sin(t * MathF.PI) * 0.25f;
            cell.FillCircle(cx, cy, 22f * pulse, new Color(primary.R, primary.G, primary.B, (byte)34));
            if (drawSigil || bp.HasGroundSigil)
            {
                var ringR = (bp.Archetype == SkillVisualArchetype.DomainExpansion ? 26f : 21f) * (0.85f + t * 0.2f);
                cell.DrawRing(cx, cy, ringR, ringR - 2.4f, new Color(secondary.R, secondary.G, secondary.B, (byte)150));
                cell.DrawRing(cx, cy, ringR * 0.68f, ringR * 0.68f - 1.5f, new Color(accent.R, accent.G, accent.B, (byte)125));
            }

            // Camada de fundo: efeito secundário OTSP sutil em fase deslocada
            if (hasSecondary)
            {
                var secPhase = secondaryThing.Phases > 0
                    ? ((f + (bp.CoreShape % Math.Max(1, (int)secondaryThing.Phases))) * secondaryThing.Phases) / FrameCount
                    : 0;
                if (pack.TryComposeEffect(secondaryEffectId, secPhase, out var sw, out var sh, out var sRgba))
                {
                    var sSize = sw >= 64 ? 60 : 48;
                    var sOff = (FrameSize - sSize) / 2;
                    cell.BlitRgbaPaletteMapped(sRgba, sw, sh, sOff, sOff, sSize, sSize,
                        primary, secondary, accent, alphaScale: 155, flipX: !flip);
                }
            }

            // Camada principal: efeito animado real do OTSP mapeado ao longo dos 6 quadros!
            var priPhase = primaryThing.Phases > 0
                ? (f * primaryThing.Phases) / FrameCount
                : 0;
            if (pack.TryComposeEffect(primaryEffectId, priPhase, out var pw, out var ph, out var pRgba))
            {
                var pSize = pw >= 64 ? 64 : 56;
                var pOff = (FrameSize - pSize) / 2;
                cell.BlitRgbaPaletteMapped(pRgba, pw, ph, pOff, pOff, pSize, pSize,
                    primary, secondary, accent, alphaScale: 255, flipX: flip);
            }

            // Micro-partículas estilizadas para manter a unicidade entre habilidades da mesma escola
            PaintStyledSignatureParticles(cell, bp, cx, cy, f, primary, secondary, accent);

            sheet.BlitFrom(cell, f * FrameSize, 0);
        }

        return true;
    }

    public void Dispose()
    {
        foreach (var tex in _cache.Values)
            tex.Dispose();
        _cache.Clear();
        _lru.Clear();
    }
}
