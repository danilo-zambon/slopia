using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador 60 FPS interpolado do Motor Físico 20 Hz do Porão (The Binding of Isaac):
/// - Pass 1 (AlphaBlend sob entidades): Poças de Creep (ácido, sangue, piche, gelo, luz, limão) e Mira vermelha do Epic Fetus;
/// - Pass 2 (AlphaBlend sobre entidades): Lágrimas com sombra no chão, Fetos C Section (com Faca/Brimstone/Espada),
///   Bombas Dr. Fetus com pavio piscando, Facas bumerangue Mom's Knife, Olhos Pop!, Foices, Ossos, Moscas Azuis e Aranhas;
/// - Pass 3 (Additive Glow): Anéis Tech X / Brimstone Ring / Maw Ring, Halos dourados do Godhead em voo
///   e arcos elétricos vivos do Technology Zero ligando pares de lágrimas no ar!
/// </summary>
public static class PoraoPhysicsRenderer
{
    public static Vector2 ComputeInterpolatedPos(ClientPhysicsProjectileView p, double nowSec)
    {
        var elapsed = (float)Math.Clamp(nowSec - p.LastSyncSec, 0.0, 0.12);
        var t = Math.Clamp(elapsed / 0.05f, 0f, 1f);
        var pos = Vector2.Lerp(p.PrevPos, p.CurPos, t);
        if (elapsed > 0.05f)
        {
            var extra = elapsed - 0.05f;
            pos += new Vector2(p.Vx * extra, p.Vy * extra);
        }
        return pos;
    }

    public static void DrawGroundCreepsAndReticles(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double nowSec)
    {
        // 1. Poças de Creep persistentes no chão
        for (var i = 0; i < hud.LiveGroundCreeps.Count; i++)
        {
            var c = hud.LiveGroundCreeps[i];
            if (c.Z != selfZ) continue;
            var sx = (c.TileX * tilePx) - camLeftPx;
            var sy = (c.TileY * tilePx) - camTopPx;
            if (sx + tilePx < 0 || sy + tilePx < 0 || sx >= mapW || sy >= mapH)
                continue;

            var col = (PoraoCreepKind)c.CreepKind switch
            {
                PoraoCreepKind.AcidGreen => new Color(132, 204, 22),
                PoraoCreepKind.BloodRed => new Color(185, 28, 28),
                PoraoCreepKind.HolyLight => new Color(186, 230, 253),
                PoraoCreepKind.TarSlow => new Color(30, 27, 46),
                PoraoCreepKind.IceFreeze => new Color(103, 232, 249),
                PoraoCreepKind.LemonYellow => new Color(250, 204, 21),
                _ => new Color(132, 204, 22)
            };
            var alpha = Math.Clamp(c.RemainingRatio01 * 1.4f, 0.22f, 0.72f);
            var pulse = 0.92f + (0.08f * MathF.Sin((float)(nowSec * 5.0 + c.TileX + c.TileY)));
            var pad = (int)(tilePx * 0.12f * (2f - pulse));
            sb.Draw(sprites.CircleFilled, new Rectangle(sx + pad, sy + pad + 4, tilePx - (pad * 2), Math.Max(8, tilePx - (pad * 2) - 6)), col * alpha);
            sb.Draw(sprites.CircleRing, new Rectangle(sx + pad + 4, sy + pad + 7, Math.Max(6, tilePx - (pad * 2) - 8), Math.Max(6, tilePx - (pad * 2) - 12)), Color.White * (alpha * 0.28f));
        }

        // 2. Mira vermelha pulsante do Epic Fetus no chão
        foreach (var p in hud.LivePhysicsProjectiles.Values)
        {
            if (p.Z != selfZ || p.VisualKind != PoraoPhysicsVisualKind.EpicFetusReticle)
                continue;
            var pos = ComputeInterpolatedPos(p, nowSec);
            var cx = (pos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (pos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx + tilePx * 2 < 0 || cy + tilePx * 2 < 0 || cx - tilePx * 2 > mapW || cy - tilePx * 2 > mapH)
                continue;

            var pulse = 0.70f + (0.30f * MathF.Sin((float)(nowSec * 16.0)));
            var r = (int)(tilePx * 0.78f * (0.9f + 0.15f * pulse));
            var col = new Color(245, 40, 40) * (0.85f * pulse);
            sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), col);
            sb.Draw(sprites.WhitePixel, new Rectangle((int)(cx - r - 4), (int)(cy - 1), (r * 2) + 8, 3), col);
            sb.Draw(sprites.WhitePixel, new Rectangle((int)(cx - 1), (int)(cy - r - 4), 3, (r * 2) + 8), col);
        }
    }

    public static void DrawPhysicsProjectilesAlpha(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double nowSec)
    {
        foreach (var p in hud.LivePhysicsProjectiles.Values)
        {
            if (p.Z != selfZ) continue;
            if (p.VisualKind is PoraoPhysicsVisualKind.EpicFetusReticle or PoraoPhysicsVisualKind.TechXRing or PoraoPhysicsVisualKind.BrimstoneRing or PoraoPhysicsVisualKind.MawRing)
                continue;

            var pos = ComputeInterpolatedPos(p, nowSec);
            var cx = (pos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (pos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx + tilePx * 2 < 0 || cy + tilePx * 2 < 0 || cx - tilePx * 2 > mapW || cy - tilePx * 2 > mapH)
                continue;

            var baseCol = UnpackRgba(p.ColorRgba);
            var flags = (PoraoPhysicsVisualFlags)p.Flags;
            var alpha = (flags & PoraoPhysicsVisualFlags.IsSpectral) != 0 ? 0.78f : 1.0f;
            var bob = MathF.Sin((float)(nowSec * 9.0 + p.ProjId)) * 2.5f;
            var flyHeightY = p.VisualKind is PoraoPhysicsVisualKind.BlueSpider ? 0f : -8f + bob;
            var drawY = cy + flyHeightY;

            // Sombra clássica no chão estilo Isaac (dá percepção de altura voando no ar!)
            var shadR = (int)Math.Clamp(8f * p.Scale, 5f, 18f);
            sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - shadR), (int)(cy + 6), shadR * 2, Math.Max(4, shadR / 2)), new Color(0, 0, 0, 95));

            switch (p.VisualKind)
            {
                case PoraoPhysicsVisualKind.CSectionFetus:
                case PoraoPhysicsVisualKind.CSectionKnife:
                case PoraoPhysicsVisualKind.CSectionBrimstone:
                case PoraoPhysicsVisualKind.CSectionSword:
                {
                    var sz = (int)Math.Clamp(tilePx * 0.85f * p.Scale, 32f, 88f);
                    if (sprites.GetAnimeVfxSheet("vfx_porao_csection_fetus") is { } fSheet)
                    {
                        var fIdx = ((int)(nowSec * fSheet.Fps) + (int)p.ProjId) % Math.Max(1, fSheet.FrameCount);
                        var src = new Rectangle(fIdx * fSheet.FrameWidth, 0, fSheet.FrameWidth, fSheet.FrameHeight);
                        sb.Draw(fSheet.Texture, new Rectangle((int)(cx - sz * 0.5f), (int)(drawY - sz * 0.5f), sz, sz), src, Color.White * alpha);
                    }
                    else
                    {
                        sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - 12), (int)(drawY - 12), 24, 24), new Color(244, 114, 182));
                    }

                    // Indicador visual da sinergia carregada PELO FETO!
                    if (p.VisualKind == PoraoPhysicsVisualKind.CSectionKnife)
                    {
                        var kRot = (float)(nowSec * 12.0 + p.ProjId);
                        sb.Draw(sprites.WhitePixel, new Vector2(cx + 8, drawY), null, new Color(235, 240, 248), kRot, new Vector2(0f, 0.5f), new Vector2(18f, 4f), SpriteEffects.None, 0f);
                    }
                    else if (p.VisualKind == PoraoPhysicsVisualKind.CSectionBrimstone)
                    {
                        sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - sz * 0.36f), (int)(drawY - sz * 0.36f), (int)(sz * 0.72f), (int)(sz * 0.72f)), new Color(225, 29, 72) * 0.9f);
                    }
                    else if (p.VisualKind == PoraoPhysicsVisualKind.CSectionSword)
                    {
                        var sRot = (float)(nowSec * 14.0);
                        sb.Draw(sprites.WhitePixel, new Vector2(cx, drawY), null, new Color(103, 232, 249), sRot, new Vector2(0f, 0.5f), new Vector2(22f, 4f), SpriteEffects.None, 0f);
                    }
                    break;
                }

                case PoraoPhysicsVisualKind.DrFetusBomb:
                {
                    var br = (int)Math.Clamp(11f * p.Scale, 9f, 22f);
                    var flash = (flags & PoraoPhysicsVisualFlags.IsFlashingFuse) != 0 && ((int)(nowSec * 20.0) % 2 == 0);
                    var bodyCol = flash ? new Color(255, 75, 55) : new Color(45, 50, 62);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - br - 1), (int)(drawY - br - 1), (br * 2) + 2, (br * 2) + 2), Color.Black);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - br), (int)(drawY - br), br * 2, br * 2), bodyCol);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - br * 0.45f), (int)(drawY - br * 0.55f), Math.Max(3, br / 2), Math.Max(3, br / 2)), new Color(210, 220, 235) * 0.7f);
                    // Pavio aceso faiscando!
                    sb.Draw(sprites.WhitePixel, new Rectangle((int)(cx - 1), (int)(drawY - br - 5), 3, 6), new Color(180, 145, 95));
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - 3), (int)(drawY - br - 9), 7, 7), flash ? Color.White : new Color(255, 190, 45));
                    break;
                }

                case PoraoPhysicsVisualKind.MomsKnife:
                case PoraoPhysicsVisualKind.Scythe:
                {
                    var rot = MathF.Atan2(p.Vy, p.Vx);
                    if (p.VisualKind == PoraoPhysicsVisualKind.Scythe) rot += (float)(nowSec * 14.0);
                    if (sprites.GetAnimeVfxSheet("vfx_porao_moms_knife") is { } kSheet)
                    {
                        var sc = (tilePx * 0.95f * p.Scale) / Math.Max(1f, kSheet.FrameWidth);
                        sb.Draw(kSheet.Texture, new Vector2(cx, drawY), new Rectangle(0, 0, kSheet.FrameWidth, kSheet.FrameHeight), Color.White, rot, new Vector2(kSheet.FrameWidth * 0.5f, kSheet.FrameHeight * 0.5f), sc, SpriteEffects.None, 0f);
                    }
                    break;
                }

                case PoraoPhysicsVisualKind.BlueFly:
                case PoraoPhysicsVisualKind.BlueSpider:
                {
                    var asset = p.VisualKind == PoraoPhysicsVisualKind.BlueSpider ? "vfx_porao_spider_swarm" : "vfx_porao_guppy_fly";
                    var sz = (int)Math.Clamp(tilePx * 0.62f * p.Scale, 24f, 64f);
                    if (sprites.GetAnimeVfxSheet(asset) is { } sSheet)
                    {
                        var fIdx = ((int)(nowSec * sSheet.Fps) + (int)p.ProjId) % Math.Max(1, sSheet.FrameCount);
                        var src = new Rectangle(fIdx * sSheet.FrameWidth, 0, sSheet.FrameWidth, sSheet.FrameHeight);
                        sb.Draw(sSheet.Texture, new Rectangle((int)(cx - sz * 0.5f), (int)(drawY - sz * 0.5f), sz, sz), src, Color.White);
                    }
                    else
                    {
                        sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - 6), (int)(drawY - 6), 12, 12), new Color(96, 165, 250));
                    }
                    break;
                }

                case PoraoPhysicsVisualKind.PopEyeball:
                {
                    var er = (int)Math.Clamp(9f * p.Scale, 7f, 20f);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - er - 1), (int)(drawY - er - 1), (er * 2) + 2, (er * 2) + 2), Color.Black);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - er), (int)(drawY - er), er * 2, er * 2), Color.White);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - er * 0.45f), (int)(drawY - er * 0.45f), (int)(er * 0.9f), (int)(er * 0.9f)), baseCol);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - er * 0.22f), (int)(drawY - er * 0.22f), Math.Max(3, (int)(er * 0.45f)), Math.Max(3, (int)(er * 0.45f))), Color.Black);
                    break;
                }

                case PoraoPhysicsVisualKind.BoneShard:
                {
                    var rot = (float)(nowSec * 15.0 + p.ProjId);
                    sb.Draw(sprites.WhitePixel, new Vector2(cx, drawY), null, new Color(241, 245, 249), rot, new Vector2(0.5f, 0.5f), new Vector2(18f * p.Scale, 5f * p.Scale), SpriteEffects.None, 0f);
                    break;
                }

                default:
                {
                    // Lágrima clássica de The Binding of Isaac (esfera luminosa com contorno escuro + ponto branco de brilho!)
                    var r = (int)Math.Clamp((p.VisualKind == PoraoPhysicsVisualKind.LudovicoOrb ? 15f : 9.5f) * p.Scale, 6f, 28f);
                    if (p.VisualKind == PoraoPhysicsVisualKind.IpecacGlob) baseCol = new Color(132, 204, 22);
                    else if (p.VisualKind == PoraoPhysicsVisualKind.HaemoBlob) baseCol = new Color(190, 18, 60);
                    else if (p.VisualKind == PoraoPhysicsVisualKind.DiamondTear) baseCol = new Color(56, 189, 248);

                    var rimCol = new Color((byte)(baseCol.R / 3), (byte)(baseCol.G / 3), (byte)(baseCol.B / 3)) * alpha;
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - r - 2), (int)(drawY - r - 2), (r * 2) + 4, (r * 2) + 4), rimCol);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - r), (int)(drawY - r), r * 2, r * 2), baseCol * alpha);
                    var hi = Math.Max(3, (int)(r * 0.42f));
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - r * 0.52f), (int)(drawY - r * 0.58f), hi, hi), Color.White * (0.90f * alpha));
                    break;
                }
            }
        }
    }

    public static void DrawPhysicsProjectilesAdditive(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double nowSec)
    {
        var techZeroPts = new List<Vector2>(16);

        foreach (var p in hud.LivePhysicsProjectiles.Values)
        {
            if (p.Z != selfZ) continue;
            var pos = ComputeInterpolatedPos(p, nowSec);
            var cx = (pos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (pos.Y * tilePx) - camTopPx + (tilePx * 0.5f) - 8f;
            if (cx + tilePx * 3 < 0 || cy + tilePx * 3 < 0 || cx - tilePx * 3 > mapW || cy - tilePx * 3 > mapH)
                continue;

            var flags = (PoraoPhysicsVisualFlags)p.Flags;
            if ((flags & PoraoPhysicsVisualFlags.HasTechZeroLink) != 0)
                techZeroPts.Add(new Vector2(cx, cy));

            // 1. Anéis Tech X / Brimstone Ring / Maw of the Void Ring
            if (p.VisualKind is PoraoPhysicsVisualKind.TechXRing or PoraoPhysicsVisualKind.BrimstoneRing or PoraoPhysicsVisualKind.MawRing)
            {
                var ringCol = p.VisualKind == PoraoPhysicsVisualKind.BrimstoneRing
                    ? new Color(225, 29, 72)
                    : p.VisualKind == PoraoPhysicsVisualKind.MawRing
                        ? new Color(126, 34, 206)
                        : new Color(56, 189, 248);
                var sz = tilePx * 1.85f * p.Scale;
                if (sprites.GetAnimeVfxSheet("vfx_porao_techx_ring") is { } rSheet)
                {
                    var fIdx = ((int)(nowSec * rSheet.Fps) + (int)p.ProjId) % Math.Max(1, rSheet.FrameCount);
                    var src = new Rectangle(fIdx * rSheet.FrameWidth, 0, rSheet.FrameWidth, rSheet.FrameHeight);
                    var sc = sz / Math.Max(1f, rSheet.FrameWidth);
                    sb.Draw(rSheet.Texture, new Vector2(cx, cy), src, ringCol, (float)(nowSec * 3.0), new Vector2(rSheet.FrameWidth * 0.5f, rSheet.FrameHeight * 0.5f), sc, SpriteEffects.None, 0f);
                }
            }

            // 2. Halo Dourado do Godhead acompanhando cada lágrima em voo!
            if ((flags & PoraoPhysicsVisualFlags.HasGodheadHalo) != 0)
            {
                var gSz = tilePx * 1.75f * p.Scale;
                if (sprites.GetAnimeVfxSheet("vfx_porao_godhead_aura") is { } gSheet)
                {
                    var fIdx = (int)(nowSec * gSheet.Fps) % Math.Max(1, gSheet.FrameCount);
                    var src = new Rectangle(fIdx * gSheet.FrameWidth, 0, gSheet.FrameWidth, gSheet.FrameHeight);
                    var sc = gSz / Math.Max(1f, gSheet.FrameWidth);
                    sb.Draw(gSheet.Texture, new Vector2(cx, cy), src, new Color(254, 240, 138) * 0.85f, 0f, new Vector2(gSheet.FrameWidth * 0.5f, gSheet.FrameHeight * 0.5f), sc, SpriteEffects.None, 0f);
                }
            }
            else if ((flags & PoraoPhysicsVisualFlags.IsHoming) != 0)
            {
                var hRad = (int)(16f * p.Scale);
                sb.Draw(sprites.SoftRadialGlow, new Rectangle((int)(cx - hRad), (int)(cy - hRad), hRad * 2, hRad * 2), new Color(192, 38, 211) * 0.36f);
            }
        }

        // 3. Arcos elétricos vivos do Technology Zero conectando pares de lágrimas no ar!
        if (techZeroPts.Count >= 2)
        {
            var maxLinkPx = tilePx * 3.8f;
            var maxLinkPx2 = maxLinkPx * maxLinkPx;
            for (var i = 0; i < techZeroPts.Count; i++)
            {
                for (var j = i + 1; j < techZeroPts.Count; j++)
                {
                    var p0 = techZeroPts[i];
                    var p1 = techZeroPts[j];
                    var delta = p1 - p0;
                    var d2 = delta.LengthSquared();
                    if (d2 < 100f || d2 > maxLinkPx2) continue;
                    var len = MathF.Sqrt(d2);
                    var ang = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(sprites.WhitePixel, p0, null, new Color(34, 211, 238) * 0.55f, ang, new Vector2(0f, 0.5f), new Vector2(len, 6f), SpriteEffects.None, 0f);
                    sb.Draw(sprites.WhitePixel, p0, null, Color.White * 0.90f, ang, new Vector2(0f, 0.5f), new Vector2(len, 2f), SpriteEffects.None, 0f);
                }
            }
        }
    }

    private static Color UnpackRgba(uint rgba) =>
        new((byte)((rgba >> 24) & 0xFF), (byte)((rgba >> 16) & 0xFF), (byte)((rgba >> 8) & 0xFF), (byte)(rgba & 0xFF));
}
