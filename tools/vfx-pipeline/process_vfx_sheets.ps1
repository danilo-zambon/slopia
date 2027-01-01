param(
    [string]$ArtifactDir = "C:\Users\danilo\.gemini\antigravity-cli\brain\7c09010a-13bb-41d9-902e-896bd07a3fab",
    [string]$RawDir = "data/sprites/vfx/raw",
    [string]$OutDir = "data/sprites/vfx",
    [string]$ManifestPath = "data/sprites/vfx/vfx_manifest.json"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

if (-not (Test-Path $RawDir)) { New-Item -ItemType Directory -Path $RawDir -Force | Out-Null }
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

# 1. Copy latest Nano Banana generated raw assets from artifact dir if present
$copyMap = @{
    "vfx_infinity_dome_raw"            = "vfx_infinity_dome_raw*.jpg"
    "vfx_blue_vortex_raw"              = "vfx_blue_vortex_raw*.jpg"
    "vfx_red_repulsion_raw"            = "vfx_red_repulsion_raw*.jpg"
    "vfx_hollow_purple_orb_raw"        = "vfx_hollow_purple_orb_raw_v2*.jpg"
    "vfx_unlimited_void_backdrop_raw"  = "vfx_unlimited_void_backdrop_raw*.jpg"
    "vfx_dismantle_slashes_raw"        = "vfx_dismantle_slashes_raw*.jpg"
    "vfx_cleave_web_raw"               = "vfx_cleave_web_raw*.jpg"
    "vfx_fuga_flame_arrow_raw"         = "vfx_fuga_flame_arrow_raw*.jpg"
    "vfx_fuga_thermobaric_pillar_raw"  = "vfx_fuga_thermobaric_pillar_raw*.jpg"
    "vfx_malevolent_shrine_center_raw" = "vfx_malevolent_shrine_center_oblique*.jpg"
    "vfx_divergent_fist_echo_raw"      = "vfx_divergent_fist_echo_raw*.jpg"
    "vfx_black_flash_lightning_raw"    = "vfx_black_flash_lightning_raw*.jpg"
    "vfx_black_flash_core_raw"         = "vfx_black_flash_core_raw*.jpg"
    "vfx_debris_smash_raw"             = "vfx_debris_smash_raw*.jpg"
    "vfx_jajanken_charge_aura_raw"     = "vfx_jajanken_charge_aura_raw*.jpg"
    "vfx_jajanken_rock_impact_raw"     = "vfx_jajanken_rock_impact_raw*.jpg"
    "vfx_jajanken_scissors_blade_raw"  = "vfx_jajanken_scissors_blade_raw*.jpg"
    "vfx_jajanken_paper_orb_raw"       = "vfx_jajanken_paper_orb_raw*.jpg"
    "vfx_sacrifice_vow_pillar_raw"     = "vfx_sacrifice_vow_pillar_raw*.jpg"
    "vfx_lightning_palm_raw"           = "vfx_lightning_palm_raw*.jpg"
    "vfx_thunderbolt_sky_beam_raw"     = "vfx_thunderbolt_sky_beam_raw*.jpg"
    "vfx_godspeed_aura_raw"            = "vfx_godspeed_aura_raw*.jpg"
    "vfx_whirlwind_counter_raw"        = "vfx_whirlwind_counter_raw*.jpg"
    "vfx_bungee_gum_node_raw"          = "vfx_bungee_gum_node_raw*.jpg"
    "vfx_shu_cards_fan_raw"            = "vfx_shu_cards_fan_raw*.jpg"
    "vfx_texture_surprise_decoy_raw"   = "vfx_texture_surprise_decoy_raw*.jpg"
    # Wave 2
    "vfx_geto_curse_orb_raw"           = "vfx_geto_curse_orb_raw*.jpg"
    "vfx_geto_centipede_swarm_raw"     = "vfx_geto_centipede_swarm_raw*.jpg"
    "vfx_geto_curse_portal_raw"        = "vfx_geto_curse_portal_raw*.jpg"
    "vfx_geto_uzumaki_spiral_raw"      = "vfx_geto_uzumaki_spiral_raw*.jpg"
    "vfx_megumi_divine_dog_raw"        = "vfx_megumi_divine_dog_raw*.jpg"
    "vfx_megumi_nue_lightning_raw"     = "vfx_megumi_nue_lightning_raw*.jpg"
    "vfx_megumi_shadow_garden_raw"     = "vfx_megumi_shadow_garden_raw*.jpg"
    "vfx_megumi_mahoraga_wheel_raw"    = "vfx_megumi_mahoraga_wheel_raw*.jpg"
    "vfx_yuta_rika_aura_raw"           = "vfx_yuta_rika_aura_raw*.jpg"
    "vfx_yuta_cursed_speech_raw"       = "vfx_yuta_cursed_speech_raw*.jpg"
    "vfx_yuta_katana_arc_raw"          = "vfx_yuta_katana_arc_raw*.jpg"
    "vfx_yuta_love_beam_raw"           = "vfx_yuta_love_beam_raw*.jpg"
    "vfx_yuta_domain_katanas_raw"      = "vfx_yuta_domain_katanas_raw*.jpg"
    "vfx_kurapika_emperor_aura_raw"    = "vfx_kurapika_emperor_aura_raw*.jpg"
    "vfx_kurapika_chain_jail_raw"      = "vfx_kurapika_chain_jail_raw*.jpg"
    "vfx_kurapika_holy_chain_raw"      = "vfx_kurapika_holy_chain_raw*.jpg"
    "vfx_kurapika_judgment_chain_raw"  = "vfx_kurapika_judgment_chain_raw*.jpg"
    "vfx_netero_guanyin_hand_raw"      = "vfx_netero_guanyin_hand_raw*.jpg"
    "vfx_netero_clap_wave_raw"         = "vfx_netero_clap_wave_raw*.jpg"
    "vfx_netero_99_barrage_raw"        = "vfx_netero_99_barrage_raw*.jpg"
    "vfx_netero_zero_hand_raw"         = "vfx_netero_zero_hand_raw*.jpg"
    "vfx_zagred_storm_blades_raw"      = "vfx_zagred_storm_blades_raw*.jpg"
    "vfx_zagred_word_reflect_raw"      = "vfx_zagred_word_reflect_raw*.jpg"
    "vfx_zagred_trident_lance_raw"            = "vfx_zagred_trident_lance_raw*.jpg"
    "vfx_zagred_otherworldly_ooze_raw"        = "vfx_zagred_otherworldly_ooze_raw*.jpg"
    # Dedicated Summon Attack VFX (10 Shadows + Rika)
    "vfx_shadow_great_serpent_bite_raw"       = "vfx_shadow_great_serpent_bite_raw*.jpg"
    "vfx_shadow_toad_tongue_whip_raw"         = "vfx_shadow_toad_tongue_whip_raw*.jpg"
    "vfx_shadow_max_elephant_flood_raw"       = "vfx_shadow_max_elephant_flood_raw*.jpg"
    "vfx_shadow_rabbit_swarm_burst_raw"       = "vfx_shadow_rabbit_swarm_burst_raw*.jpg"
    "vfx_shadow_round_deer_rct_aura_raw"      = "vfx_shadow_round_deer_rct_aura_raw*.jpg"
    "vfx_shadow_piercing_ox_charge_raw"       = "vfx_shadow_piercing_ox_charge_raw*.jpg"
    "vfx_shadow_tiger_funeral_claws_raw"      = "vfx_shadow_tiger_funeral_claws_raw*.jpg"
    "vfx_shadow_mahoraga_extermination_slash_raw" = "vfx_shadow_mahoraga_extermination_slash_raw*.jpg"
    "vfx_yuta_rika_claw_slam_raw"             = "vfx_yuta_rika_claw_slam_raw*.jpg"
    # The Binding of Isaac (Porao) HD 2D VFX
    "vfx_porao_tear_splash_raw"               = "vfx_porao_tear_splash_raw*.jpg"
    "vfx_porao_brimstone_beam_raw"            = "vfx_porao_brimstone_beam_raw*.jpg"
    "vfx_porao_techx_ring_raw"                = "vfx_porao_techx_ring_raw*.jpg"
    "vfx_porao_csection_fetus_raw"            = "vfx_porao_csection_fetus_raw*.jpg"
    "vfx_porao_ipecac_explosion_raw"          = "vfx_porao_ipecac_explosion_raw*.jpg"
    "vfx_porao_moms_knife_raw"                = "vfx_porao_moms_knife_raw*.jpg"
    "vfx_porao_holy_light_beam_raw"           = "vfx_porao_holy_light_beam_raw*.jpg"
    "vfx_porao_jacobs_lightning_raw"          = "vfx_porao_jacobs_lightning_raw*.jpg"
    "vfx_porao_godhead_aura_raw"              = "vfx_porao_godhead_aura_raw*.jpg"
    "vfx_porao_guppy_fly_raw"                 = "vfx_porao_guppy_fly_raw*.jpg"
    "vfx_porao_spider_swarm_raw"              = "vfx_porao_spider_swarm_raw*.jpg"
    "vfx_porao_tmtrainer_glitch_raw"          = "vfx_porao_tmtrainer_glitch_raw*.jpg"
    "vfx_porao_holy_mantle_raw"               = "vfx_porao_holy_mantle_raw*.jpg"
    "vfx_porao_d6_reroll_raw"                 = "vfx_porao_d6_reroll_raw*.jpg"
}

if (Test-Path $ArtifactDir) {
    foreach ($kv in $copyMap.GetEnumerator()) {
        $found = Get-ChildItem -Path $ArtifactDir -Filter $kv.Value -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($null -ne $found) {
            Copy-Item -Path $found.FullName -Destination (Join-Path $RawDir ($kv.Key + ".jpg")) -Force
        }
    }
}

$csharpCode = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class VfxSheetProcessor
{
    public static void ProcessNanoBananaSheet(
        string inputPath,
        string outputPath,
        int gridCols,
        int gridRows,
        int outFrameW,
        int outFrameH,
        string mode)
    {
        using (var src = new Bitmap(inputPath))
        {
            int cellW = src.Width / gridCols;
            int cellH = src.Height / gridRows;
            int totalFrames = gridCols * gridRows;

            using (var strip = new Bitmap(outFrameW * totalFrames, outFrameH, PixelFormat.Format32bppArgb))
            {
                using (var gClear = Graphics.FromImage(strip))
                    gClear.Clear(Color.Transparent);

                int fIdx = 0;
                for (int r = 0; r < gridRows; r++)
                {
                    for (int c = 0; c < gridCols; c++)
                    {
                        int trimX = gridCols > 1 ? Math.Max(3, (int)(cellW * 0.025)) : 0;
                        int trimY = gridRows > 1 ? Math.Max(3, (int)(cellH * 0.025)) : 0;
                        var cropRect = new Rectangle(
                            c * cellW + trimX,
                            r * cellH + trimY,
                            Math.Max(1, cellW - trimX * 2),
                            Math.Max(1, cellH - trimY * 2));

                        using (var cellBmp = new Bitmap(cropRect.Width, cropRect.Height, PixelFormat.Format32bppArgb))
                        {
                            using (var g = Graphics.FromImage(cellBmp))
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                g.DrawImage(src, new Rectangle(0, 0, cellBmp.Width, cellBmp.Height), cropRect, GraphicsUnit.Pixel);
                            }

                            ApplyKeying(cellBmp, mode);
                            var bounds = FindOpaqueBounds(cellBmp, 16);

                            using (var frameBmp = new Bitmap(outFrameW, outFrameH, PixelFormat.Format32bppArgb))
                            {
                                using (var g = Graphics.FromImage(frameBmp))
                                {
                                    g.Clear(Color.Transparent);
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.SmoothingMode = SmoothingMode.HighQuality;
                                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                                    if (bounds.Width > 6 && bounds.Height > 6)
                                    {
                                        float maxW = outFrameW * 0.92f;
                                        float maxH = outFrameH * 0.92f;
                                        float scale = Math.Min(maxW / bounds.Width, maxH / bounds.Height);
                                        int drawW = Math.Max(1, (int)Math.Round(bounds.Width * scale));
                                        int drawH = Math.Max(1, (int)Math.Round(bounds.Height * scale));
                                        int dx = (outFrameW - drawW) / 2;
                                        int dy = (outFrameH - drawH) / 2;
                                        g.DrawImage(cellBmp, new Rectangle(dx, dy, drawW, drawH), bounds, GraphicsUnit.Pixel);
                                    }
                                    else
                                    {
                                        g.DrawImage(cellBmp, new Rectangle(0, 0, outFrameW, outFrameH));
                                    }
                                }

                                using (var gStrip = Graphics.FromImage(strip))
                                {
                                    gStrip.CompositingMode = CompositingMode.SourceCopy;
                                    gStrip.DrawImage(frameBmp, new Rectangle(fIdx * outFrameW, 0, outFrameW, outFrameH));
                                }
                            }
                        }

                        fIdx++;
                    }
                }

                strip.Save(outputPath, ImageFormat.Png);
            }
        }
    }

    private static void ApplyKeying(Bitmap bmp, string mode)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int byteCount = Math.Abs(data.Stride) * bmp.Height;
        byte[] pixels = new byte[byteCount];
        Marshal.Copy(data.Scan0, pixels, 0, byteCount);

        bool isChromaGreen = string.Equals(mode, "chroma_green", StringComparison.OrdinalIgnoreCase);
        bool isAdditiveBlack = string.Equals(mode, "additive_black", StringComparison.OrdinalIgnoreCase);
        bool isCosmicBackdrop = string.Equals(mode, "cosmic_backdrop", StringComparison.OrdinalIgnoreCase);

        int w = bmp.Width;
        int h = bmp.Height;
        float cx = w * 0.5f;
        float cy = h * 0.5f;
        float maxRad = Math.Min(w, h) * 0.49f;

        for (int y = 0; y < h; y++)
        {
            int row = y * data.Stride;
            for (int x = 0; x < w; x++)
            {
                int i = row + (x * 4);
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];

                if (isAdditiveBlack)
                {
                    int maxC = Math.Max(r, Math.Max(g, b));
                    if (maxC <= 18)
                    {
                        pixels[i] = 0; pixels[i + 1] = 0; pixels[i + 2] = 0; pixels[i + 3] = 0;
                    }
                    else
                    {
                        float t = Math.Min(1f, (maxC - 18f) / 42f);
                        byte newA = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(Math.Pow(t, 0.85) * 255f)));
                        pixels[i + 3] = newA;
                    }
                }
                else if (isCosmicBackdrop)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float norm = dist / Math.Max(1f, maxRad);
                    if (norm >= 1.0f)
                    {
                        pixels[i] = 0; pixels[i + 1] = 0; pixels[i + 2] = 0; pixels[i + 3] = 0;
                    }
                    else
                    {
                        float radialFade = norm > 0.76f ? Math.Max(0f, 1f - ((norm - 0.76f) / 0.24f)) : 1f;
                        int maxC = Math.Max(r, Math.Max(g, b));
                        float alpha = radialFade * (maxC < 12 ? 0.84f : 0.96f);
                        pixels[i + 3] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255f)));
                    }
                }
                else if (isChromaGreen)
                {
                    int maxRB = Math.Max(r, b);
                    int greenExcess = g - maxRB;
                    if (g > 90 && greenExcess > 30)
                    {
                        if (greenExcess > 68)
                        {
                            pixels[i] = 0; pixels[i + 1] = 0; pixels[i + 2] = 0; pixels[i + 3] = 0;
                        }
                        else
                        {
                            float keep = 1f - ((greenExcess - 30f) / 38f);
                            pixels[i + 1] = (byte)Math.Min(g, maxRB + 6);
                            pixels[i + 3] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(keep * 255f)));
                        }
                    }
                    else
                    {
                        if (g > maxRB + 16 && g > 70)
                            pixels[i + 1] = (byte)Math.Min(g, maxRB + 10);
                        pixels[i + 3] = 255;
                    }
                }
            }
        }

        Marshal.Copy(pixels, 0, data.Scan0, byteCount);
        bmp.UnlockBits(data);
    }

    private static Rectangle FindOpaqueBounds(Bitmap bmp, byte alphaThreshold)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int byteCount = Math.Abs(data.Stride) * bmp.Height;
        byte[] pixels = new byte[byteCount];
        Marshal.Copy(data.Scan0, pixels, 0, byteCount);
        bmp.UnlockBits(data);

        int minX = bmp.Width, minY = bmp.Height, maxX = -1, maxY = -1;
        for (int y = 0; y < bmp.Height; y++)
        {
            int row = y * data.Stride;
            for (int x = 0; x < bmp.Width; x++)
            {
                if (pixels[row + x * 4 + 3] >= alphaThreshold)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY) return new Rectangle(0, 0, bmp.Width, bmp.Height);
        return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    public static void SynthesizeHdAnimeSheet(string assetId, string outputPath, int frames, int fw, int fh)
    {
        using (var strip = new Bitmap(fw * frames, fh, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(strip))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            for (int f = 0; f < frames; f++)
            {
                float t = frames > 1 ? f / (float)(frames - 1) : 0.5f;
                float ox = f * fw;
                float cx = ox + fw * 0.5f;
                float cy = fh * 0.5f;
                var rng = new Random(assetId.GetHashCode() ^ (f * 7919 + 1337));

                g.SetClip(new RectangleF(ox, 0, fw, fh));

                switch (assetId)
                {
                    case "vfx_dismantle_slashes": DrawDismantleSlashes(g, cx, cy, fw, t, rng); break;
                    case "vfx_fuga_flame_arrow": DrawFugaFlameArrow(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_fuga_thermobaric_pillar": DrawFugaThermobaricPillar(g, ox, cx, cy, fw, fh, t, rng); break;
                    case "vfx_divergent_fist_echo": DrawDivergentFistEcho(g, cx, cy, fw, t, rng); break;
                    case "vfx_black_flash_lightning": DrawBlackFlashLightning(g, cx, cy, fw, t, rng); break;
                    case "vfx_black_flash_core": DrawBlackFlashCore(g, cx, cy, fw, t, rng); break;
                    case "vfx_debris_smash": DrawDebrisSmash(g, cx, cy, fw, t, rng); break;
                    case "vfx_jajanken_scissors_blade": DrawScissorsBlade(g, ox, cy, fw, fh, t); break;
                    case "vfx_sacrifice_vow_pillar": DrawSacrificeVowPillar(g, ox, cx, fw, fh, rng); break;
                    case "vfx_lightning_palm": DrawLightningBurst(g, cx, cy, fw * 0.42f, t, rng, Color.FromArgb(255, 56, 189, 248), Color.FromArgb(255, 240, 250, 255), 11); break;
                    case "vfx_thunderbolt_sky_beam": DrawThunderboltSkyBeam(g, cx, fw, fh, t, rng); break;
                    case "vfx_godspeed_aura": DrawGodspeedAura(g, cx, cy, fw, t, rng); break;
                    case "vfx_whirlwind_counter": DrawWhirlwindCounter(g, cx, cy, fw, t, rng); break;
                    case "vfx_shu_cards_fan": DrawShuCardsFan(g, ox, cy, fw, fh, t); break;
                    // Wave 2 HD 2D RGBA synthesizers (auto-replaced when Nano Banana raw JPGs drop in)
                    case "vfx_geto_curse_orb": DrawWave2SpiralOrb(g, cx, cy, fw, t, rng, Color.FromArgb(220, 147, 51, 234), Color.FromArgb(255, 240, 171, 252)); break;
                    case "vfx_geto_centipede_swarm": DrawWave2Swarm(g, ox, cy, fw, fh, t, rng, Color.FromArgb(230, 126, 34, 206), Color.FromArgb(255, 244, 63, 94)); break;
                    case "vfx_geto_curse_portal": DrawWave2RingRune(g, cx, cy, fw, t, rng, Color.FromArgb(230, 168, 85, 247), Color.FromArgb(255, 250, 232, 255)); break;
                    case "vfx_megumi_divine_dog": DrawWave2ClawSlash(g, cx, cy, fw, t, Color.FromArgb(235, 30, 64, 175), Color.FromArgb(255, 191, 219, 254)); break;
                    case "vfx_megumi_nue_lightning": DrawThunderboltSkyBeam(g, cx, fw, fh, t, rng); break;
                    case "vfx_megumi_shadow_garden": DrawWave2ShadowGarden(g, cx, cy, fw, rng); break;
                    case "vfx_yuta_rika_aura": DrawWave2HollowAura(g, cx, cy, fw, t, rng, Color.FromArgb(220, 56, 189, 248), Color.FromArgb(240, 232, 121, 249)); break;
                    case "vfx_yuta_cursed_speech": DrawWave2SonicRings(g, ox, cy, fw, t, Color.FromArgb(230, 129, 140, 248), Color.FromArgb(255, 224, 242, 254)); break;
                    case "vfx_yuta_katana_arc": DrawWave2BladeArc(g, ox, cy, fw, fh, t, Color.FromArgb(235, 34, 211, 238), Color.FromArgb(255, 240, 253, 250)); break;
                    case "vfx_kurapika_chain_jail": DrawWave2ChainSpiral(g, cx, cy, fw, t, Color.FromArgb(245, 250, 204, 21), Color.FromArgb(255, 254, 249, 195)); break;
                    case "vfx_kurapika_holy_chain": DrawWave2HolyCross(g, cx, cy, fw, t, Color.FromArgb(240, 74, 222, 128), Color.FromArgb(255, 254, 240, 138)); break;
                    case "vfx_kurapika_judgment_chain": DrawWave2ChainSpiral(g, cx, cy, fw, t, Color.FromArgb(245, 239, 68, 68), Color.FromArgb(255, 254, 215, 170)); break;
                    case "vfx_netero_clap_wave": DrawWave2GoldenShock(g, cx, cy, fw, t, rng); break;
                    case "vfx_netero_99_barrage": DrawWave2GoldenBarrage(g, cx, cy, fw, t, rng); break;
                    case "vfx_netero_zero_hand": DrawWave2SolarBeam(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_zagred_storm_blades": DrawWave2SwordRain(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_yuta_domain_katanas": DrawWave2YutaDomainKatanas(g, cx, cy, fw, rng); break;
                    case "vfx_zagred_word_reflect": DrawWave2RingRune(g, cx, cy, fw, t, rng, Color.FromArgb(240, 192, 38, 211), Color.FromArgb(255, 252, 165, 165)); break;
                    // Dedicated Summon Attack VFX (auto-replaced when Nano Banana raw JPGs drop in)
                    case "vfx_shadow_great_serpent_bite": DrawWave2Swarm(g, ox, cy, fw, fh, t, rng, Color.FromArgb(235, 226, 232, 240), Color.FromArgb(255, 250, 204, 21)); break;
                    case "vfx_shadow_toad_tongue_whip": DrawWave2BladeArc(g, ox, cy, fw, fh, t, Color.FromArgb(240, 244, 114, 182), Color.FromArgb(255, 253, 242, 248)); break;
                    case "vfx_shadow_max_elephant_flood": DrawWave2SolarBeam(g, ox, cy, fw, fh, t, rng); DrawWave2RingRune(g, cx, cy, fw, t, rng, Color.FromArgb(235, 14, 165, 233), Color.FromArgb(255, 224, 242, 254)); break;
                    case "vfx_shadow_rabbit_swarm_burst": DrawWave2GoldenShock(g, cx, cy, fw, t, rng); DrawGlowCircle(g, cx, cy, fw * 0.36f, Color.FromArgb(215, 248, 250, 252)); break;
                    case "vfx_shadow_round_deer_rct_aura": DrawWave2HolyCross(g, cx, cy, fw, t, Color.FromArgb(235, 250, 204, 21), Color.FromArgb(255, 125, 211, 252)); break;
                    case "vfx_shadow_piercing_ox_charge": DrawWave2GoldenBarrage(g, cx, cy, fw, t, rng); DrawWave2ClawSlash(g, cx, cy, fw, t, Color.FromArgb(235, 220, 38, 38), Color.FromArgb(255, 254, 240, 138)); break;
                    case "vfx_shadow_tiger_funeral_claws": DrawWave2ClawSlash(g, cx, cy, fw, t, Color.FromArgb(240, 147, 51, 234), Color.FromArgb(255, 250, 204, 21)); break;
                    case "vfx_shadow_mahoraga_extermination_slash": DrawWave2BladeArc(g, ox, cy, fw, fh, t, Color.FromArgb(245, 250, 204, 21), Color.White); break;
                    case "vfx_yuta_rika_claw_slam": DrawWave2ClawSlash(g, cx, cy, fw, t, Color.FromArgb(240, 192, 38, 211), Color.FromArgb(255, 103, 232, 249)); break;
                    // The Binding of Isaac (Porao) faithful HD 2D VFX synthesizers (auto-upgraded when Nano Banana raw JPGs drop in)
                    case "vfx_porao_tear_splash": DrawPoraoTearSplash(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_brimstone_beam": DrawPoraoBrimstoneBeam(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_porao_techx_ring": DrawPoraoTechXRing(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_csection_fetus": DrawPoraoCSectionFetus(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_ipecac_explosion": DrawPoraoIpecacExplosion(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_moms_knife": DrawPoraoMomsKnife(g, ox, cy, fw, fh, t); break;
                    case "vfx_porao_holy_light_beam": DrawPoraoHolyLightBeam(g, cx, fw, fh, t, rng); break;
                    case "vfx_porao_jacobs_lightning": DrawPoraoJacobsLightning(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_porao_godhead_aura": DrawPoraoGodheadAura(g, cx, cy, fw, t); break;
                    case "vfx_porao_guppy_fly": DrawPoraoGuppyFly(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_spider_swarm": DrawPoraoSpiderSwarm(g, cx, cy, fw, t, rng); break;
                    case "vfx_porao_tmtrainer_glitch": DrawPoraoTmTrainerGlitch(g, ox, cy, fw, fh, t, rng); break;
                    case "vfx_porao_holy_mantle": DrawPoraoHolyMantle(g, cx, cy, fw, t); break;
                    case "vfx_porao_d6_reroll": DrawPoraoD6Reroll(g, cx, cy, fw, t); break;
                    default: DrawGlowCircle(g, cx, cy, fw * 0.35f, Color.FromArgb(200, 120, 220, 255)); break;
                }
                g.ResetClip();
            }

            strip.Save(outputPath, ImageFormat.Png);
        }
    }

    private static void DrawGlowCircle(Graphics g, float cx, float cy, float r, Color c)
    {
        if (r < 2f) return;
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
            using (var pgb = new PathGradientBrush(path))
            {
                pgb.CenterColor = c;
                pgb.SurroundColors = new[] { Color.FromArgb(0, c.R, c.G, c.B) };
                g.FillPath(pgb, path);
            }
        }
    }

    private static void DrawBolt(Graphics g, PointF a, PointF b, int depth, float jitter, Color glowCol, Color coreCol, float width, Random rng)
    {
        var pts = new List<PointF> { a, b };
        float disp = jitter;
        for (int d = 0; d < depth; d++)
        {
            var next = new List<PointF>(pts.Count * 2);
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var p0 = pts[i];
                var p1 = pts[i + 1];
                float mx = (p0.X + p1.X) * 0.5f;
                float my = (p0.Y + p1.Y) * 0.5f;
                float dx = p1.X - p0.X;
                float dy = p1.Y - p0.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len > 1f)
                {
                    float nx = -dy / len;
                    float ny = dx / len;
                    float off = ((float)rng.NextDouble() * 2f - 1f) * disp;
                    mx += nx * off;
                    my += ny * off;
                }
                next.Add(p0);
                next.Add(new PointF(mx, my));
            }
            next.Add(pts[pts.Count - 1]);
            pts = next;
            disp *= 0.55f;
        }

        var arr = pts.ToArray();
        using (var penOuter = new Pen(Color.FromArgb(85, glowCol.R, glowCol.G, glowCol.B), width * 4.2f))
        {
            penOuter.StartCap = LineCap.Round; penOuter.EndCap = LineCap.Round; penOuter.LineJoin = LineJoin.Round;
            g.DrawLines(penOuter, arr);
        }
        using (var penMid = new Pen(Color.FromArgb(190, glowCol.R, glowCol.G, glowCol.B), width * 2.0f))
        {
            penMid.StartCap = LineCap.Round; penMid.EndCap = LineCap.Round; penMid.LineJoin = LineJoin.Round;
            g.DrawLines(penMid, arr);
        }
        using (var penCore = new Pen(coreCol, Math.Max(1.2f, width * 0.78f)))
        {
            penCore.StartCap = LineCap.Round; penCore.EndCap = LineCap.Round; penCore.LineJoin = LineJoin.Round;
            g.DrawLines(penCore, arr);
        }
    }

    private static void DrawDismantleSlashes(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        DrawGlowCircle(g, cx, cy, size * 0.36f, Color.FromArgb(75, 220, 38, 38));
        for (int i = 0; i < 6; i++)
        {
            float angle = -0.75f + (i * 0.28f) + (t * 0.45f) + ((float)rng.NextDouble() - 0.5f) * 0.15f;
            float len = size * (0.34f + (i % 3) * 0.08f);
            float offY = (i - 2.5f) * (size * 0.09f);
            float bx = cx - (float)Math.Cos(angle) * len;
            float by = cy + offY - (float)Math.Sin(angle) * len;
            float ex = cx + (float)Math.Cos(angle) * len;
            float ey = cy + offY + (float)Math.Sin(angle) * len;
            float mx = (bx + ex) * 0.5f - (float)Math.Sin(angle) * (size * 0.08f);
            float my = (by + ey) * 0.5f + (float)Math.Cos(angle) * (size * 0.08f);

            using (var path = new GraphicsPath())
            using (var pGlow = new Pen(Color.FromArgb(140, 239, 68, 68), 11f))
            using (var pSilver = new Pen(Color.FromArgb(245, 248, 250, 252), 3.6f))
            {
                pGlow.StartCap = LineCap.Triangle; pGlow.EndCap = LineCap.Triangle;
                pSilver.StartCap = LineCap.Triangle; pSilver.EndCap = LineCap.Triangle;
                path.AddBezier(bx, by, mx, my, mx, my, ex, ey);
                g.DrawPath(pGlow, path);
                g.DrawPath(pSilver, path);
            }
        }
    }

    private static void DrawFugaFlameArrow(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        float xStart = ox + fw * 0.10f;
        float xTip = ox + fw * 0.90f;
        DrawGlowCircle(g, ox + fw * 0.65f, cy, fw * 0.34f, Color.FromArgb(180, 251, 146, 60));
        DrawGlowCircle(g, ox + fw * 0.78f, cy, fw * 0.22f, Color.FromArgb(240, 254, 240, 138));

        for (int i = 0; i < 9; i++)
        {
            float ph = (float)i / 9f;
            float x0 = xStart + ph * (xTip - xStart) * 0.7f;
            float amp = (14f + (i % 3) * 8f) * (1f - ph * 0.45f);
            float sgn = (i % 2 == 0) ? 1f : -1f;
            using (var p = new Pen(Color.FromArgb(165, 234, 88, 12), 7f - ph * 3f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawBezier(p, x0, cy, x0 + 28f, cy + sgn * amp * (1f + 0.3f * (float)Math.Sin(t * 6f + i)), xTip - 32f, cy - sgn * amp * 0.5f, xTip - 10f, cy);
            }
        }

        var pts = new[] {
            new PointF(xStart, cy),
            new PointF(xTip - 36f, cy - 12f),
            new PointF(xTip, cy),
            new PointF(xTip - 36f, cy + 12f)
        };
        using (var bOuter = new SolidBrush(Color.FromArgb(230, 253, 224, 71)))
        using (var bCore = new SolidBrush(Color.FromArgb(255, 255, 255, 245)))
        using (var shaft = new Pen(Color.White, 5.5f))
        {
            shaft.StartCap = LineCap.Round; shaft.EndCap = LineCap.Triangle;
            g.FillPolygon(bOuter, pts);
            g.DrawLine(shaft, xStart + 10f, cy, xTip - 4f, cy);
            g.FillEllipse(bCore, xTip - 32f, cy - 7f, 26f, 14f);
        }
    }

    private static void DrawFugaThermobaricPillar(Graphics g, float ox, float cx, float cy, float fw, float fh, float t, Random rng)
    {
        float expand = 0.68f + (t * 0.34f);
        DrawGlowCircle(g, cx, cy + fh * 0.14f, fw * 0.44f * expand, Color.FromArgb(205, 220, 38, 38));
        DrawGlowCircle(g, cx, cy, fw * 0.36f * expand, Color.FromArgb(235, 249, 115, 22));

        float colW = fw * 0.36f * expand;
        using (var br = new LinearGradientBrush(new RectangleF(cx - colW, 0, colW * 2f, fh), Color.FromArgb(220, 254, 240, 138), Color.FromArgb(245, 234, 88, 12), LinearGradientMode.Vertical))
            g.FillEllipse(br, cx - colW * 0.55f, fh * 0.06f, colW * 1.1f, fh * 0.84f);
        using (var brCore = new SolidBrush(Color.FromArgb(245, 255, 253, 235)))
            g.FillEllipse(brCore, cx - colW * 0.25f, fh * 0.12f, colW * 0.5f, fh * 0.72f);

        for (int r = 0; r < 3; r++)
        {
            float rw = fw * (0.28f + r * 0.11f) * expand;
            float rh = rw * 0.42f;
            using (var pen = new Pen(Color.FromArgb(200 - r * 45, 254, 215, 170), 5f - r))
                g.DrawEllipse(pen, cx - rw, cy + fh * 0.24f - rh * 0.5f, rw * 2f, rh);
        }
        using (var eb = new SolidBrush(Color.FromArgb(230, 255, 230, 130)))
        {
            for (int e = 0; e < 24; e++)
            {
                float ex = cx + ((float)rng.NextDouble() * 2f - 1f) * fw * 0.42f;
                float ey = fh * 0.08f + (float)rng.NextDouble() * fh * 0.84f;
                float sz = 2.5f + (float)rng.NextDouble() * 5f;
                g.FillEllipse(eb, ex, ey, sz, sz);
            }
        }
    }

    private static void DrawDivergentFistEcho(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float rad = size * (0.22f + t * 0.24f);
        DrawGlowCircle(g, cx, cy, rad * 1.3f, Color.FromArgb(190, 14, 165, 233));
        DrawGlowCircle(g, cx, cy, rad * 0.65f, Color.FromArgb(245, 224, 242, 254));
        using (var ring1 = new Pen(Color.FromArgb(230, 56, 189, 248), 7f))
        using (var ring2 = new Pen(Color.FromArgb(210, 186, 230, 253), 3f))
        {
            g.DrawEllipse(ring1, cx - rad, cy - rad, rad * 2f, rad * 2f);
            g.DrawEllipse(ring2, cx - rad * 0.72f, cy - rad * 0.72f, rad * 1.44f, rad * 1.44f);
        }
        for (int i = 0; i < 12; i++)
        {
            float a = (float)(i * Math.PI * 2.0 / 12.0) + t * 0.5f;
            var p0 = new PointF(cx + (float)Math.Cos(a) * rad * 0.45f, cy + (float)Math.Sin(a) * rad * 0.45f);
            var p1 = new PointF(cx + (float)Math.Cos(a) * rad * 1.35f, cy + (float)Math.Sin(a) * rad * 1.35f);
            DrawBolt(g, p0, p1, 3, 10f, Color.FromArgb(255, 56, 189, 248), Color.White, 2.2f, rng);
        }
    }

    private static void DrawBlackFlashLightning(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        DrawGlowCircle(g, cx, cy, size * 0.44f, Color.FromArgb(185, 220, 20, 45));
        DrawGlowCircle(g, cx, cy, size * 0.24f, Color.FromArgb(240, 255, 30, 86));
        int bolts = 14;
        for (int i = 0; i < bolts; i++)
        {
            float a = (float)(i * Math.PI * 2.0 / bolts) + t * 0.4f + ((float)rng.NextDouble() - 0.5f) * 0.25f;
            float r0 = size * 0.06f;
            float r1 = size * (0.36f + (float)rng.NextDouble() * 0.12f);
            var p0 = new PointF(cx + (float)Math.Cos(a) * r0, cy + (float)Math.Sin(a) * r0);
            var p1 = new PointF(cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1);
            DrawBolt(g, p0, p1, 4, 18f, Color.FromArgb(255, 225, 20, 50), Color.FromArgb(255, 255, 225, 230), 2.8f, rng);
        }
    }

    private static void DrawBlackFlashCore(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        int spikes = 16;
        var pts = new PointF[spikes * 2];
        for (int i = 0; i < spikes * 2; i++)
        {
            float a = (float)(i * Math.PI / spikes) + t * 0.25f;
            bool outer = (i % 2 == 0);
            float rad = outer
                ? size * (0.28f + (float)rng.NextDouble() * 0.18f)
                : size * (0.09f + (float)rng.NextDouble() * 0.07f);
            pts[i] = new PointF(cx + (float)Math.Cos(a) * rad, cy + (float)Math.Sin(a) * rad);
        }
        using (var redRim = new Pen(Color.FromArgb(255, 220, 20, 50), 5.5f))
        using (var blackFill = new SolidBrush(Color.FromArgb(250, 5, 5, 8)))
        {
            redRim.LineJoin = LineJoin.Miter;
            g.DrawPolygon(redRim, pts);
            g.FillPolygon(blackFill, pts);
        }
    }

    private static void DrawDebrisSmash(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float rad = size * (0.22f + t * 0.23f);
        DrawGlowCircle(g, cx, cy, rad * 1.25f, Color.FromArgb(190, 245, 158, 11));
        using (var pen = new Pen(Color.FromArgb(225, 254, 243, 199), 6f))
            g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2f, rad * 2f);
        using (var br = new SolidBrush(Color.FromArgb(235, 251, 191, 36)))
        {
            for (int i = 0; i < 10; i++)
            {
                float a = (float)(i * Math.PI * 2.0 / 10.0) + t * 0.3f;
                float dist = rad * (0.65f + (float)rng.NextDouble() * 0.55f);
                float rx = cx + (float)Math.Cos(a) * dist;
                float ry = cy + (float)Math.Sin(a) * dist;
                var poly = new[] {
                    new PointF(rx - 9f, ry - 4f),
                    new PointF(rx + 6f, ry - 10f),
                    new PointF(rx + 10f, ry + 5f),
                    new PointF(rx - 4f, ry + 9f)
                };
                g.FillPolygon(br, poly);
            }
        }
    }

    private static void DrawScissorsBlade(Graphics g, float ox, float cy, float fw, float fh, float t)
    {
        float startA = -1.15f + (t * 0.55f);
        float sweep = 2.15f;
        float r = fw * 0.39f;
        float cx = ox + fw * 0.36f;
        DrawGlowCircle(g, ox + fw * 0.60f, cy, fw * 0.36f, Color.FromArgb(170, 245, 158, 11));
        using (var pOuter = new Pen(Color.FromArgb(165, 250, 204, 21), 22f))
        using (var pMid = new Pen(Color.FromArgb(235, 254, 240, 138), 11f))
        using (var pCore = new Pen(Color.White, 4.5f))
        {
            pOuter.StartCap = LineCap.Triangle; pOuter.EndCap = LineCap.Triangle;
            pMid.StartCap = LineCap.Triangle; pMid.EndCap = LineCap.Triangle;
            pCore.StartCap = LineCap.Triangle; pCore.EndCap = LineCap.Triangle;
            g.DrawArc(pOuter, cx - r, cy - r, r * 2f, r * 2f, startA * 57.3f, sweep * 57.3f);
            g.DrawArc(pMid, cx - r, cy - r, r * 2f, r * 2f, startA * 57.3f, sweep * 57.3f);
            g.DrawArc(pCore, cx - r, cy - r, r * 2f, r * 2f, startA * 57.3f, sweep * 57.3f);
        }
    }

    private static void DrawSacrificeVowPillar(Graphics g, float ox, float cx, float fw, float fh, Random rng)
    {
        DrawGlowCircle(g, cx, fh * 0.78f, fw * 0.45f, Color.FromArgb(190, 126, 34, 206));
        DrawGlowCircle(g, cx, fh * 0.50f, fw * 0.42f, Color.FromArgb(150, 245, 158, 11));
        var colPts = new List<PointF>();
        for (int y = (int)(fh * 0.94f); y >= (int)(fh * 0.04f); y -= 18)
            colPts.Add(new PointF(cx - fw * 0.22f + ((float)rng.NextDouble() * 16f - 8f), y));
        for (int y = (int)(fh * 0.04f); y <= (int)(fh * 0.94f); y += 18)
            colPts.Add(new PointF(cx + fw * 0.22f + ((float)rng.NextDouble() * 16f - 8f), y));
        using (var penEdge = new Pen(Color.FromArgb(240, 245, 158, 11), 6f))
        using (var blackBr = new SolidBrush(Color.FromArgb(245, 8, 6, 14)))
        {
            g.DrawPolygon(penEdge, colPts.ToArray());
            g.FillPolygon(blackBr, colPts.ToArray());
        }
        for (int i = 0; i < 6; i++)
        {
            float sx = cx + ((float)rng.NextDouble() * 2f - 1f) * fw * 0.22f;
            DrawBolt(g, new PointF(sx, fh * 0.92f), new PointF(sx + ((float)rng.NextDouble() * 40f - 20f), fh * 0.06f), 4, 16f, Color.FromArgb(255, 250, 204, 21), Color.White, 2.2f, rng);
        }
    }

    private static void DrawLightningBurst(Graphics g, float cx, float cy, float maxR, float t, Random rng, Color glow, Color core, int count)
    {
        DrawGlowCircle(g, cx, cy, maxR * 1.05f, Color.FromArgb(180, glow.R, glow.G, glow.B));
        DrawGlowCircle(g, cx, cy, maxR * 0.42f, Color.FromArgb(245, core.R, core.G, core.B));
        for (int i = 0; i < count; i++)
        {
            float a = (float)(i * Math.PI * 2.0 / count) + t * 0.7f;
            var p1 = new PointF(cx + (float)Math.Cos(a) * maxR, cy + (float)Math.Sin(a) * maxR);
            DrawBolt(g, new PointF(cx, cy), p1, 4, 14f, glow, core, 2.4f, rng);
        }
    }

    private static void DrawThunderboltSkyBeam(Graphics g, float cx, float fw, float fh, float t, Random rng)
    {
        float groundY = fh * 0.84f;
        DrawGlowCircle(g, cx, groundY, fw * 0.44f, Color.FromArgb(220, 56, 189, 248));
        DrawGlowCircle(g, cx, groundY, fw * 0.24f, Color.FromArgb(250, 255, 255, 255));
        DrawBolt(g, new PointF(cx, 6f), new PointF(cx, groundY), 5, 24f, Color.FromArgb(255, 56, 189, 248), Color.White, 5.2f, rng);
        DrawBolt(g, new PointF(cx - 18f, 10f), new PointF(cx - 42f, groundY - 22f), 4, 18f, Color.FromArgb(255, 125, 211, 252), Color.White, 2.4f, rng);
        DrawBolt(g, new PointF(cx + 18f, 10f), new PointF(cx + 42f, groundY - 18f), 4, 18f, Color.FromArgb(255, 125, 211, 252), Color.White, 2.4f, rng);
        using (var ring = new Pen(Color.FromArgb(230, 186, 230, 253), 4.5f))
        {
            float rw = fw * (0.30f + t * 0.14f);
            g.DrawEllipse(ring, cx - rw, groundY - rw * 0.35f, rw * 2f, rw * 0.70f);
        }
    }

    private static void DrawGodspeedAura(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * 0.34f;
        DrawGlowCircle(g, cx, cy, r * 1.25f, Color.FromArgb(130, 56, 189, 248));
        for (int i = 0; i < 8; i++)
        {
            float a0 = (float)(i * Math.PI * 2.0 / 8.0) + t * 1.4f;
            float a1 = a0 + 0.75f;
            var p0 = new PointF(cx + (float)Math.Cos(a0) * r, cy + (float)Math.Sin(a0) * r);
            var p1 = new PointF(cx + (float)Math.Cos(a1) * r, cy + (float)Math.Sin(a1) * r);
            DrawBolt(g, p0, p1, 3, 12f, Color.FromArgb(255, 96, 165, 250), Color.FromArgb(255, 240, 249, 255), 2.3f, rng);
        }
    }

    private static void DrawWhirlwindCounter(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * 0.38f;
        DrawGlowCircle(g, cx, cy, r * 1.15f, Color.FromArgb(190, 37, 99, 235));
        using (var p1 = new Pen(Color.FromArgb(215, 56, 189, 248), 12f))
        using (var p2 = new Pen(Color.White, 4f))
        {
            p1.StartCap = LineCap.Triangle; p1.EndCap = LineCap.Triangle;
            p2.StartCap = LineCap.Triangle; p2.EndCap = LineCap.Triangle;
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) + (t * 140f);
                g.DrawArc(p1, cx - r, cy - r, r * 2f, r * 2f, a, 75f);
                g.DrawArc(p2, cx - r, cy - r, r * 2f, r * 2f, a, 75f);
            }
        }
        DrawLightningBurst(g, cx, cy, r, t, rng, Color.FromArgb(255, 125, 211, 252), Color.White, 8);
    }

    private static void DrawShuCardsFan(Graphics g, float ox, float cy, float fw, float fh, float t)
    {
        float[] yOffs = { -32f, 0f, 32f };
        float[] angles = { -16f, 0f, 16f };
        using (var trail = new Pen(Color.FromArgb(190, 236, 72, 153), 10f))
        using (var coreTrail = new Pen(Color.FromArgb(240, 253, 242, 248), 3f))
        using (var auraPen = new Pen(Color.FromArgb(230, 236, 72, 153), 5f))
        using (var cardFill = new SolidBrush(Color.FromArgb(255, 252, 250, 255)))
        using (var suitBr = new SolidBrush(Color.FromArgb(255, 225, 29, 72)))
        {
            trail.StartCap = LineCap.Triangle; trail.EndCap = LineCap.Round;
            for (int i = 0; i < 3; i++)
            {
                float cx = ox + fw * (0.36f + t * 0.36f);
                float y = cy + yOffs[i];
                g.DrawLine(trail, ox + fw * 0.08f, y, cx, y);
                g.DrawLine(coreTrail, ox + fw * 0.14f, y, cx, y);

                var state = g.Save();
                g.TranslateTransform(cx, y);
                g.RotateTransform(angles[i] + t * 25f);
                g.DrawRectangle(auraPen, -16, -11, 32, 22);
                g.FillRectangle(cardFill, -15, -10, 30, 20);
                var dia = new[] { new PointF(0, -6), new PointF(5, 0), new PointF(0, 6), new PointF(-5, 0) };
                g.FillPolygon(suitBr, dia);
                g.Restore(state);
            }
        }
    }

    private static void DrawWave2SpiralOrb(Graphics g, float cx, float cy, float size, float t, Random rng, Color outer, Color core)
    {
        float r = size * (0.28f + 0.10f * t);
        DrawGlowCircle(g, cx, cy, r * 1.45f, Color.FromArgb(180, outer.R, outer.G, outer.B));
        DrawGlowCircle(g, cx, cy, r * 0.55f, Color.FromArgb(245, core.R, core.G, core.B));
        using (var p = new Pen(outer, 5f))
        using (var c = new Pen(Color.White, 2.2f))
        {
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + t * 180f;
                g.DrawArc(p, cx - r, cy - r, r * 2f, r * 2f, a, 65f);
                g.DrawArc(c, cx - r * 0.7f, cy - r * 0.7f, r * 1.4f, r * 1.4f, a + 20f, 50f);
            }
        }
    }

    private static void DrawWave2Swarm(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng, Color glow, Color eye)
    {
        using (var p = new Pen(glow, 11f))
        using (var c = new Pen(Color.FromArgb(230, 240, 171, 252), 3.5f))
        using (var eb = new SolidBrush(eye))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            for (int s = 0; s < 5; s++)
            {
                float y0 = cy + (s - 2) * (fh * 0.14f);
                var pts = new PointF[6];
                for (int k = 0; k < 6; k++)
                {
                    float frac = k / 5f;
                    float x = ox + fw * (0.08f + frac * (0.68f + t * 0.18f));
                    float y = y0 + (float)Math.Sin(frac * 7.5 + t * 6.0 + s) * 14f;
                    pts[k] = new PointF(x, y);
                }
                g.DrawCurve(p, pts);
                g.DrawCurve(c, pts);
                g.FillEllipse(eb, pts[5].X - 4, pts[5].Y - 4, 8, 8);
            }
        }
    }

    private static void DrawWave2RingRune(Graphics g, float cx, float cy, float size, float t, Random rng, Color glow, Color core)
    {
        float r = size * (0.28f + 0.12f * t);
        DrawGlowCircle(g, cx, cy, r * 1.35f, Color.FromArgb(165, glow.R, glow.G, glow.B));
        using (var p1 = new Pen(glow, 7f))
        using (var p2 = new Pen(core, 2.8f))
        {
            g.DrawEllipse(p1, cx - r, cy - r, r * 2f, r * 2f);
            g.DrawEllipse(p2, cx - r * 0.72f, cy - r * 0.72f, r * 1.44f, r * 1.44f);
            for (int i = 0; i < 6; i++)
            {
                float a = (float)(i * Math.PI / 3.0) + t * 1.4f;
                float a2 = a + (float)(Math.PI * 2.0 / 3.0);
                g.DrawLine(p2, cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r, cx + (float)Math.Cos(a2) * r, cy + (float)Math.Sin(a2) * r);
            }
        }
    }

    private static void DrawWave2ClawSlash(Graphics g, float cx, float cy, float size, float t, Color glow, Color core)
    {
        float r = size * (0.34f + 0.08f * t);
        DrawGlowCircle(g, cx, cy, r, Color.FromArgb(160, glow.R, glow.G, glow.B));
        using (var p1 = new Pen(glow, 12f))
        using (var p2 = new Pen(core, 4.2f))
        {
            p1.StartCap = LineCap.Triangle; p1.EndCap = LineCap.Triangle;
            p2.StartCap = LineCap.Triangle; p2.EndCap = LineCap.Triangle;
            for (int k = -1; k <= 1; k++)
            {
                float off = k * 20f;
                g.DrawArc(p1, cx - r + off, cy - r + off * 0.4f, r * 2f, r * 2f, -65f + t * 40f, 120f);
                g.DrawArc(p2, cx - r + off, cy - r + off * 0.4f, r * 2f, r * 2f, -65f + t * 40f, 120f);
            }
        }
    }

    private static void DrawWave2ShadowGarden(Graphics g, float cx, float cy, float size, Random rng)
    {
        float r = size * 0.46f;
        DrawGlowCircle(g, cx, cy, r, Color.FromArgb(225, 15, 23, 42));
        DrawGlowCircle(g, cx, cy, r * 0.82f, Color.FromArgb(190, 49, 46, 129));
        using (var ring = new Pen(Color.FromArgb(215, 56, 189, 248), 5f))
        using (var inner = new Pen(Color.FromArgb(180, 99, 102, 241), 3f))
        {
            g.DrawEllipse(ring, cx - r * 0.85f, cy - r * 0.85f, r * 1.7f, r * 1.7f);
            g.DrawEllipse(inner, cx - r * 0.52f, cy - r * 0.52f, r * 1.04f, r * 1.04f);
        }
    }

    private static void DrawWave2HollowAura(Graphics g, float cx, float cy, float size, float t, Random rng, Color c1, Color c2)
    {
        float r = size * 0.35f;
        using (var p1 = new Pen(Color.FromArgb(185, c1.R, c1.G, c1.B), 16f))
        using (var p2 = new Pen(Color.FromArgb(215, c2.R, c2.G, c2.B), 7f))
        using (var pw = new Pen(Color.White, 2.5f))
        {
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + t * 120f;
                g.DrawArc(p1, cx - r, cy - r, r * 2f, r * 2f, a, 75f);
                g.DrawArc(p2, cx - r * 0.94f, cy - r * 0.94f, r * 1.88f, r * 1.88f, a + 15f, 65f);
                g.DrawArc(pw, cx - r * 0.96f, cy - r * 0.96f, r * 1.92f, r * 1.92f, a + 20f, 45f);
            }
        }
    }

    private static void DrawWave2SonicRings(Graphics g, float ox, float cy, float fw, float t, Color glow, Color core)
    {
        using (var p1 = new Pen(glow, 9f))
        using (var p2 = new Pen(core, 3.2f))
        {
            for (int i = 0; i < 4; i++)
            {
                float x = ox + fw * (0.20f + i * 0.19f + t * 0.10f);
                float h = fw * (0.26f + i * 0.15f);
                g.DrawArc(p1, x - h * 0.35f, cy - h * 0.5f, h * 0.7f, h, -65f, 130f);
                g.DrawArc(p2, x - h * 0.35f, cy - h * 0.5f, h * 0.7f, h, -65f, 130f);
            }
        }
    }

    private static void DrawWave2BladeArc(Graphics g, float ox, float cy, float fw, float fh, float t, Color glow, Color core)
    {
        float r = fw * 0.40f;
        float cx = ox + fw * 0.45f;
        DrawGlowCircle(g, cx + 18f, cy, r * 0.9f, Color.FromArgb(150, glow.R, glow.G, glow.B));
        using (var p1 = new Pen(glow, 16f))
        using (var p2 = new Pen(core, 5f))
        {
            p1.StartCap = LineCap.Triangle; p1.EndCap = LineCap.Triangle;
            p2.StartCap = LineCap.Triangle; p2.EndCap = LineCap.Triangle;
            g.DrawArc(p1, cx - r, cy - r, r * 2f, r * 2f, -85f + t * 35f, 170f);
            g.DrawArc(p2, cx - r, cy - r, r * 2f, r * 2f, -85f + t * 35f, 170f);
        }
    }

    private static void DrawWave2ChainSpiral(Graphics g, float cx, float cy, float size, float t, Color gold, Color core)
    {
        float r = size * (0.30f + 0.08f * t);
        DrawGlowCircle(g, cx, cy, r * 1.25f, Color.FromArgb(170, gold.R, gold.G, gold.B));
        using (var p = new Pen(gold, 6f))
        using (var pc = new Pen(core, 2.4f))
        {
            for (int i = 0; i < 12; i++)
            {
                float a = (float)(i * Math.PI * 2.0 / 12.0) + t * 1.2f;
                float lx = cx + (float)Math.Cos(a) * r;
                float ly = cy + (float)Math.Sin(a) * r;
                g.DrawEllipse(p, lx - 10, ly - 7, 20, 14);
                g.DrawEllipse(pc, lx - 8, ly - 5, 16, 10);
            }
        }
    }

    private static void DrawWave2HolyCross(Graphics g, float cx, float cy, float size, float t, Color glow, Color core)
    {
        float r = size * (0.32f + 0.10f * t);
        DrawGlowCircle(g, cx, cy, r * 1.35f, Color.FromArgb(190, glow.R, glow.G, glow.B));
        DrawGlowCircle(g, cx, cy, r * 0.55f, Color.FromArgb(245, core.R, core.G, core.B));
        using (var p1 = new Pen(glow, 14f))
        using (var p2 = new Pen(Color.White, 5f))
        {
            p1.StartCap = LineCap.Round; p1.EndCap = LineCap.Round;
            g.DrawLine(p1, cx, cy - r, cx, cy + r);
            g.DrawLine(p1, cx - r * 0.72f, cy - r * 0.18f, cx + r * 0.72f, cy - r * 0.18f);
            g.DrawLine(p2, cx, cy - r * 0.85f, cx, cy + r * 0.85f);
            g.DrawLine(p2, cx - r * 0.60f, cy - r * 0.18f, cx + r * 0.60f, cy - r * 0.18f);
        }
    }

    private static void DrawWave2GoldenShock(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * (0.26f + 0.16f * t);
        DrawGlowCircle(g, cx, cy, r * 1.35f, Color.FromArgb(220, 245, 158, 11));
        DrawGlowCircle(g, cx, cy, r * 0.55f, Color.FromArgb(250, 255, 251, 235));
        using (var p1 = new Pen(Color.FromArgb(235, 250, 204, 21), 11f))
        using (var p2 = new Pen(Color.White, 4f))
        {
            g.DrawEllipse(p1, cx - r, cy - r * 0.75f, r * 2f, r * 1.5f);
            g.DrawEllipse(p2, cx - r * 0.75f, cy - r * 0.55f, r * 1.5f, r * 1.1f);
        }
    }

    private static void DrawWave2GoldenBarrage(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        DrawGlowCircle(g, cx, cy, size * 0.44f, Color.FromArgb(195, 245, 158, 11));
        for (int i = 0; i < 6; i++)
        {
            float a = (float)(i * Math.PI / 3.0) + t * 2.2f;
            float r = size * 0.24f;
            float px = cx + (float)Math.Cos(a) * r;
            float py = cy + (float)Math.Sin(a) * r;
            DrawGlowCircle(g, px, py, size * 0.16f, Color.FromArgb(230, 253, 224, 71));
            DrawGlowCircle(g, px, py, size * 0.08f, Color.White);
        }
    }

    private static void DrawWave2SolarBeam(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        float h = fh * (0.34f + 0.14f * t);
        DrawGlowCircle(g, ox + fw * 0.22f, cy, h * 0.85f, Color.FromArgb(235, 245, 158, 11));
        using (var outer = new Pen(Color.FromArgb(220, 245, 158, 11), h * 0.65f))
        using (var mid = new Pen(Color.FromArgb(245, 254, 240, 138), h * 0.34f))
        using (var core = new Pen(Color.White, h * 0.16f))
        {
            outer.StartCap = LineCap.Round; outer.EndCap = LineCap.Round;
            g.DrawLine(outer, ox + fw * 0.10f, cy, ox + fw * 0.92f, cy);
            g.DrawLine(mid, ox + fw * 0.10f, cy, ox + fw * 0.92f, cy);
            g.DrawLine(core, ox + fw * 0.10f, cy, ox + fw * 0.92f, cy);
        }
    }

    private static void DrawWave2SwordRain(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        using (var pGlow = new Pen(Color.FromArgb(225, 147, 51, 234), 10f))
        using (var pBlade = new Pen(Color.FromArgb(250, 248, 250, 252), 3.6f))
        using (var pEdge = new Pen(Color.FromArgb(220, 220, 38, 38), 2.0f))
        {
            pGlow.EndCap = LineCap.Triangle; pBlade.EndCap = LineCap.Triangle;
            for (int i = 0; i < 5; i++)
            {
                float sx = ox + fw * (0.16f + i * 0.16f);
                float sy = fh * (0.08f + ((i % 2) * 0.12f) + t * 0.14f);
                float ex = sx + 22f;
                float ey = sy + fh * 0.56f;
                g.DrawLine(pGlow, sx, sy, ex, ey);
                g.DrawLine(pBlade, sx, sy, ex, ey);
                g.DrawLine(pEdge, sx - 6f, sy + 14f, sx + 12f, sy + 6f);
            }
        }
    }

    private static void DrawWave2YutaDomainKatanas(Graphics g, float cx, float cy, float size, Random rng)
    {
        float rad = size * 0.46f;
        using (var bg = new SolidBrush(Color.FromArgb(148, 26, 20, 44)))
            g.FillEllipse(bg, cx - rad, cy - rad, rad * 2f, rad * 2f);
        using (var knot = new Pen(Color.FromArgb(180, 236, 72, 153), 4.5f))
        using (var knot2 = new Pen(Color.FromArgb(150, 96, 165, 250), 2.5f))
        {
            g.DrawEllipse(knot, cx - rad * 0.92f, cy - rad * 0.92f, rad * 1.84f, rad * 1.84f);
            g.DrawEllipse(knot2, cx - rad * 0.84f, cy - rad * 0.84f, rad * 1.68f, rad * 1.68f);
        }
        using (var crossPen = new Pen(Color.FromArgb(120, 148, 163, 184), 6f))
        {
            for (int c = 0; c < 6; c++)
            {
                double a = c * Math.PI / 3.0;
                float px = cx + (float)Math.Cos(a) * rad * 0.58f;
                float py = cy + (float)Math.Sin(a) * rad * 0.58f;
                g.DrawLine(crossPen, px, py - 24f, px, py + 24f);
                g.DrawLine(crossPen, px - 14f, py - 8f, px + 14f, py - 8f);
            }
        }
        using (var bladePen = new Pen(Color.FromArgb(235, 226, 232, 240), 2.4f))
        using (var hiltPen = new Pen(Color.FromArgb(245, 244, 114, 182), 3.4f))
        {
            for (int k = 0; k < 32; k++)
            {
                double ang = k * 2.39996;
                float dist = (float)(Math.Sqrt((k + 0.5) / 32.0) * rad * 0.84);
                float kx = cx + (float)Math.Cos(ang) * dist;
                float ky = cy + (float)Math.Sin(ang) * dist;
                float tilt = (float)Math.Sin(k * 1.9) * 7f;
                g.DrawLine(bladePen, kx, ky, kx + tilt, ky - 24f);
                g.DrawLine(hiltPen, kx + tilt - 5f, ky - 19f, kx + tilt + 5f, ky - 19f);
            }
        }
    }

    // === THE BINDING OF ISAAC (PORAO) FAITHFUL HD 2D VFX ===
    private static void DrawPoraoTearSplash(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * (0.18f + 0.22f * t);
        DrawGlowCircle(g, cx, cy, r * 1.45f, Color.FromArgb(190, 96, 200, 255));
        using (var ring = new Pen(Color.FromArgb((int)(240 * (1f - t * 0.4f)), 186, 230, 253), 5.5f))
            g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
        using (var dropBr = new SolidBrush(Color.FromArgb(245, 224, 242, 254)))
        using (var coreBr = new SolidBrush(Color.White))
        {
            if (t < 0.45f)
            {
                float dr = size * 0.14f;
                g.FillEllipse(dropBr, cx - dr, cy - dr, dr * 2f, dr * 2f);
                g.FillEllipse(coreBr, cx - dr * 0.45f, cy - dr * 0.55f, dr * 0.5f, dr * 0.5f);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = (float)(i * Math.PI * 2.0 / 8.0) + t * 0.35f;
                float dist = size * (0.14f + t * 0.28f);
                float px = cx + (float)Math.Cos(a) * dist;
                float py = cy + (float)Math.Sin(a) * dist;
                float sz = (1f - t * 0.45f) * 11f;
                g.FillEllipse(dropBr, px - sz * 0.5f, py - sz * 0.5f, sz, sz);
            }
        }
    }

    private static void DrawPoraoBrimstoneBeam(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        float pulse = 0.85f + 0.22f * (float)Math.Sin(t * Math.PI);
        float beamH = fh * 0.30f * pulse;
        DrawGlowCircle(g, ox + fw * 0.16f, cy, beamH * 0.95f, Color.FromArgb(230, 225, 29, 72));
        DrawGlowCircle(g, ox + fw * 0.86f, cy, beamH * 0.85f, Color.FromArgb(220, 225, 29, 72));
        using (var pDark = new Pen(Color.FromArgb(215, 159, 18, 57), beamH * 1.15f))
        using (var pRed = new Pen(Color.FromArgb(245, 239, 68, 68), beamH * 0.72f))
        using (var pCore = new Pen(Color.FromArgb(255, 255, 228, 230), beamH * 0.32f))
        {
            pDark.StartCap = LineCap.Round; pDark.EndCap = LineCap.Round;
            pRed.StartCap = LineCap.Round; pRed.EndCap = LineCap.Round;
            pCore.StartCap = LineCap.Round; pCore.EndCap = LineCap.Round;
            g.DrawLine(pDark, ox + fw * 0.08f, cy, ox + fw * 0.92f, cy);
            g.DrawLine(pRed, ox + fw * 0.08f, cy, ox + fw * 0.92f, cy);
            g.DrawLine(pCore, ox + fw * 0.08f, cy, ox + fw * 0.92f, cy);
        }
        using (var wavePen = new Pen(Color.FromArgb(220, 255, 241, 242), 3.2f))
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                float frac = i / 9f;
                float x = ox + fw * (0.10f + frac * 0.80f);
                float y = cy + (float)Math.Sin(frac * 14.0 + t * 8.0) * (beamH * 0.28f);
                pts[i] = new PointF(x, y);
            }
            g.DrawCurve(wavePen, pts);
        }
    }

    private static void DrawPoraoTechXRing(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * (0.24f + 0.16f * t);
        DrawGlowCircle(g, cx, cy, r * 1.32f, Color.FromArgb(140, 56, 189, 248));
        using (var pGlow = new Pen(Color.FromArgb(215, 14, 165, 233), 16f))
        using (var pMid = new Pen(Color.FromArgb(245, 125, 211, 252), 8f))
        using (var pCore = new Pen(Color.White, 3.2f))
        {
            g.DrawEllipse(pGlow, cx - r, cy - r, r * 2f, r * 2f);
            g.DrawEllipse(pMid, cx - r, cy - r, r * 2f, r * 2f);
            g.DrawEllipse(pCore, cx - r, cy - r, r * 2f, r * 2f);
        }
        for (int i = 0; i < 6; i++)
        {
            float a = (float)(i * Math.PI / 3.0) + t * 2.1f;
            var p0 = new PointF(cx + (float)Math.Cos(a) * (r * 0.86f), cy + (float)Math.Sin(a) * (r * 0.86f));
            var p1 = new PointF(cx + (float)Math.Cos(a + 0.55f) * (r * 1.05f), cy + (float)Math.Sin(a + 0.55f) * (r * 1.05f));
            DrawBolt(g, p0, p1, 3, 7f, Color.FromArgb(255, 56, 189, 248), Color.White, 2.0f, rng);
        }
    }

    private static void DrawPoraoCSectionFetus(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float bob = (float)Math.Sin(t * Math.PI * 2.0) * 8f;
        float r = size * 0.24f;
        DrawGlowCircle(g, cx, cy + bob, r * 1.85f, Color.FromArgb(200, 244, 114, 182));
        using (var trailPen = new Pen(Color.FromArgb(190, 236, 72, 153), 10f))
        using (var headBr = new SolidBrush(Color.FromArgb(245, 253, 214, 232)))
        using (var bodyBr = new SolidBrush(Color.FromArgb(235, 249, 168, 212)))
        using (var rimPen = new Pen(Color.FromArgb(245, 190, 24, 93), 4f))
        using (var eyeBr = new SolidBrush(Color.FromArgb(255, 30, 18, 40)))
        {
            g.DrawArc(trailPen, cx - r * 1.35f, cy - r * 1.35f + bob, r * 2.7f, r * 2.7f, t * 180f, 140f);
            // Curled spectral fetus silhouette (head + curled body)
            g.FillEllipse(bodyBr, cx - r * 0.65f, cy + bob + r * 0.05f, r * 1.25f, r * 0.95f);
            g.DrawEllipse(rimPen, cx - r * 0.65f, cy + bob + r * 0.05f, r * 1.25f, r * 0.95f);
            g.FillEllipse(headBr, cx - r * 0.72f, cy + bob - r * 0.78f, r * 1.44f, r * 1.22f);
            g.DrawEllipse(rimPen, cx - r * 0.72f, cy + bob - r * 0.78f, r * 1.44f, r * 1.22f);
            // Classic closed/cute eyes + pink glow shine
            g.FillEllipse(eyeBr, cx - r * 0.36f, cy + bob - r * 0.25f, r * 0.24f, r * 0.28f);
            g.FillEllipse(eyeBr, cx + r * 0.14f, cy + bob - r * 0.25f, r * 0.24f, r * 0.28f);
        }
    }

    private static void DrawPoraoIpecacExplosion(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        float r = size * (0.24f + 0.22f * t);
        DrawGlowCircle(g, cx, cy, r * 1.38f, Color.FromArgb(215, 132, 204, 22));
        DrawGlowCircle(g, cx, cy, r * 0.78f, Color.FromArgb(245, 250, 204, 21));
        DrawGlowCircle(g, cx, cy, r * 0.42f, Color.FromArgb(255, 255, 255, 240));
        using (var shock = new Pen(Color.FromArgb(220, 163, 230, 53), 7f))
            g.DrawEllipse(shock, cx - r, cy - r, r * 2f, r * 2f);
        using (var acidBr = new SolidBrush(Color.FromArgb(225, 132, 204, 22)))
        {
            for (int i = 0; i < 12; i++)
            {
                float a = (float)(i * Math.PI * 2.0 / 12.0) + t * 0.4f;
                float dist = r * (0.55f + (float)rng.NextDouble() * 0.55f);
                float px = cx + (float)Math.Cos(a) * dist;
                float py = cy + (float)Math.Sin(a) * dist;
                float sz = 10f + (float)rng.NextDouble() * 12f;
                g.FillEllipse(acidBr, px - sz * 0.5f, py - sz * 0.5f, sz, sz);
            }
        }
    }

    private static void DrawPoraoMomsKnife(Graphics g, float ox, float cy, float fw, float fh, float t)
    {
        float cx = ox + fw * 0.50f;
        DrawGlowCircle(g, cx, cy, fw * 0.35f, Color.FromArgb(165, 225, 29, 72));
        using (var slashGlow = new Pen(Color.FromArgb(215, 239, 68, 68), 14f))
        using (var bladeFill = new SolidBrush(Color.FromArgb(250, 241, 245, 249)))
        using (var bladeRim = new Pen(Color.FromArgb(245, 225, 29, 72), 3f))
        using (var handleBr = new SolidBrush(Color.FromArgb(245, 120, 53, 15)))
        {
            float r = fw * 0.36f;
            g.DrawArc(slashGlow, cx - r, cy - r, r * 2f, r * 2f, -70f + t * 55f, 155f);
            var st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(-25f + t * 75f);
            var blade = new[] { new PointF(-12, -10), new PointF(68, 0), new PointF(-12, 16) };
            g.FillPolygon(bladeFill, blade);
            g.DrawPolygon(bladeRim, blade);
            g.FillRectangle(handleBr, -42, -7, 30, 14);
            g.Restore(st);
        }
    }

    private static void DrawPoraoHolyLightBeam(Graphics g, float cx, float fw, float fh, float t, Random rng)
    {
        float groundY = fh * 0.86f;
        float colW = fw * (0.28f + 0.12f * (float)Math.Sin(t * Math.PI));
        DrawGlowCircle(g, cx, groundY, fw * 0.45f, Color.FromArgb(235, 250, 204, 21));
        DrawGlowCircle(g, cx, groundY, fw * 0.22f, Color.White);
        using (var outer = new Pen(Color.FromArgb(195, 250, 204, 21), colW * 1.45f))
        using (var mid = new Pen(Color.FromArgb(235, 254, 249, 195), colW * 0.85f))
        using (var core = new Pen(Color.White, colW * 0.38f))
        {
            g.DrawLine(outer, cx, 4f, cx, groundY);
            g.DrawLine(mid, cx, 4f, cx, groundY);
            g.DrawLine(core, cx, 4f, cx, groundY);
        }
        using (var halo = new Pen(Color.FromArgb(240, 254, 240, 138), 5f))
        {
            float rw = fw * (0.30f + t * 0.15f);
            g.DrawEllipse(halo, cx - rw, groundY - rw * 0.32f, rw * 2f, rw * 0.64f);
        }
    }

    private static void DrawPoraoJacobsLightning(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        DrawGlowCircle(g, ox + fw * 0.5f, cy, fh * 0.34f, Color.FromArgb(150, 34, 211, 238));
        DrawBolt(g, new PointF(ox + fw * 0.08f, cy), new PointF(ox + fw * 0.92f, cy), 5, 22f, Color.FromArgb(255, 34, 211, 238), Color.White, 4.5f, rng);
        DrawBolt(g, new PointF(ox + fw * 0.12f, cy - 16f), new PointF(ox + fw * 0.88f, cy + 16f), 4, 16f, Color.FromArgb(255, 125, 211, 252), Color.White, 2.2f, rng);
    }

    private static void DrawPoraoGodheadAura(Graphics g, float cx, float cy, float size, float t)
    {
        float r = size * (0.30f + 0.10f * t);
        DrawGlowCircle(g, cx, cy, r * 1.38f, Color.FromArgb(195, 254, 240, 138));
        DrawGlowCircle(g, cx, cy, r * 0.62f, Color.FromArgb(230, 255, 255, 245));
        using (var outer = new Pen(Color.FromArgb(230, 250, 204, 21), 8f))
        using (var inner = new Pen(Color.White, 3f))
        {
            g.DrawEllipse(outer, cx - r, cy - r, r * 2f, r * 2f);
            // Iconic Godhead sacred triangle inside the golden halo!
            var tri = new[] {
                new PointF(cx, cy - r * 0.72f),
                new PointF(cx + r * 0.64f, cy + r * 0.44f),
                new PointF(cx - r * 0.64f, cy + r * 0.44f)
            };
            g.DrawPolygon(inner, tri);
            g.DrawEllipse(inner, cx - r * 0.18f, cy - r * 0.08f, r * 0.36f, r * 0.24f);
        }
    }

    private static void DrawPoraoGuppyFly(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        DrawGlowCircle(g, cx, cy, size * 0.36f, Color.FromArgb(175, 59, 130, 246));
        using (var body = new SolidBrush(Color.FromArgb(255, 96, 165, 250)))
        using (var wing = new SolidBrush(Color.FromArgb(215, 224, 242, 254)))
        using (var rim = new Pen(Color.FromArgb(245, 30, 58, 138), 2.5f))
        {
            for (int i = 0; i < 4; i++)
            {
                float a = (float)(i * Math.PI * 0.5) + t * 3.5f;
                float dist = size * (0.12f + (i % 2) * 0.10f);
                float fx = cx + (float)Math.Cos(a) * dist;
                float fy = cy + (float)Math.Sin(a) * dist;
                float flap = (float)Math.Sin(t * 16.0 + i * 2.0) * 6f;
                g.FillEllipse(wing, fx - 16f, fy - 12f + flap * 0.5f, 14f, 9f);
                g.FillEllipse(wing, fx + 2f, fy - 12f - flap * 0.5f, 14f, 9f);
                g.FillEllipse(body, fx - 9f, fy - 8f, 18f, 16f);
                g.DrawEllipse(rim, fx - 9f, fy - 8f, 18f, 16f);
            }
        }
    }

    private static void DrawPoraoSpiderSwarm(Graphics g, float cx, float cy, float size, float t, Random rng)
    {
        DrawGlowCircle(g, cx, cy, size * 0.34f, Color.FromArgb(165, 148, 163, 184));
        using (var body = new SolidBrush(Color.FromArgb(255, 96, 165, 250)))
        using (var leg = new Pen(Color.FromArgb(245, 226, 232, 240), 3f))
        {
            for (int i = 0; i < 3; i++)
            {
                float a = (float)(i * Math.PI * 2.0 / 3.0) + t * 2.4f;
                float sx = cx + (float)Math.Cos(a) * size * 0.16f;
                float sy = cy + (float)Math.Sin(a) * size * 0.16f;
                for (int l = -1; l <= 1; l++)
                {
                    g.DrawLine(leg, sx - 16f, sy + l * 7f, sx + 16f, sy - l * 7f);
                }
                g.FillEllipse(body, sx - 9f, sy - 7f, 18f, 14f);
            }
        }
    }

    private static void DrawPoraoTmTrainerGlitch(Graphics g, float ox, float cy, float fw, float fh, float t, Random rng)
    {
        Color[] cols = {
            Color.FromArgb(235, 0, 255, 170),
            Color.FromArgb(235, 255, 0, 170),
            Color.FromArgb(235, 250, 204, 21),
            Color.FromArgb(235, 56, 189, 248),
            Color.FromArgb(245, 255, 255, 255)
        };
        DrawGlowCircle(g, ox + fw * 0.5f, cy, fw * 0.38f, Color.FromArgb(150, 0, 255, 170));
        for (int i = 0; i < 22; i++)
        {
            float rx = ox + fw * (0.14f + (float)rng.NextDouble() * 0.64f);
            float ry = fh * (0.14f + (float)rng.NextDouble() * 0.64f);
            float rw = 10f + (float)rng.NextDouble() * 44f;
            float rh = 5f + (float)rng.NextDouble() * 18f;
            using (var br = new SolidBrush(cols[rng.Next(cols.Length)]))
                g.FillRectangle(br, rx, ry, rw, rh);
        }
    }

    private static void DrawPoraoHolyMantle(Graphics g, float cx, float cy, float size, float t)
    {
        float r = size * (0.30f + 0.14f * t);
        DrawGlowCircle(g, cx, cy, r * 1.35f, Color.FromArgb(190, 125, 211, 252));
        using (var p1 = new Pen(Color.FromArgb(240, 186, 230, 253), 10f))
        using (var p2 = new Pen(Color.White, 4f))
        {
            g.DrawEllipse(p1, cx - r, cy - r, r * 2f, r * 2f);
            g.DrawEllipse(p2, cx - r * 0.86f, cy - r * 0.86f, r * 1.72f, r * 1.72f);
            // Sacred cross sheen inside mantle shatter
            g.DrawLine(p2, cx, cy - r * 0.65f, cx, cy + r * 0.65f);
            g.DrawLine(p2, cx - r * 0.45f, cy - r * 0.12f, cx + r * 0.45f, cy - r * 0.12f);
        }
    }

    private static void DrawPoraoD6Reroll(Graphics g, float cx, float cy, float size, float t)
    {
        float r = size * 0.24f;
        DrawGlowCircle(g, cx, cy, size * 0.42f, Color.FromArgb(215, 239, 68, 68));
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(t * 270f);
        using (var fill = new SolidBrush(Color.FromArgb(245, 220, 38, 38)))
        using (var rim = new Pen(Color.FromArgb(255, 254, 240, 138), 5f))
        using (var pip = new SolidBrush(Color.White))
        {
            g.FillRectangle(fill, -r, -r, r * 2f, r * 2f);
            g.DrawRectangle(rim, -r, -r, r * 2f, r * 2f);
            float o = r * 0.48f;
            float ps = r * 0.26f;
            g.FillEllipse(pip, -o - ps * 0.5f, -o - ps * 0.5f, ps, ps);
            g.FillEllipse(pip, o - ps * 0.5f, -o - ps * 0.5f, ps, ps);
            g.FillEllipse(pip, -o - ps * 0.5f, -ps * 0.5f, ps, ps);
            g.FillEllipse(pip, o - ps * 0.5f, -ps * 0.5f, ps, ps);
            g.FillEllipse(pip, -o - ps * 0.5f, o - ps * 0.5f, ps, ps);
            g.FillEllipse(pip, o - ps * 0.5f, o - ps * 0.5f, ps, ps);
        }
        g.Restore(st);
    }
}
"@

Add-Type -TypeDefinition $csharpCode -ReferencedAssemblies System.Drawing

$specs = @(
    @{ id="vfx_infinity_dome";           raw="vfx_infinity_dome_raw.jpg";           cols=2; rows=2; fw=192; fh=192; fps=10; mode="additive_black";  blend="Additive" },
    @{ id="vfx_blue_vortex";             raw="vfx_blue_vortex_raw.jpg";             cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_red_repulsion";           raw="vfx_red_repulsion_raw.jpg";           cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_hollow_purple_orb";       raw="vfx_hollow_purple_orb_raw.jpg";       cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_unlimited_void_backdrop"; raw="vfx_unlimited_void_backdrop_raw.jpg"; cols=1; rows=1; fw=384; fh=384; fps=4;  mode="cosmic_backdrop"; blend="AlphaBlend" },

    @{ id="vfx_dismantle_slashes";       raw="vfx_dismantle_slashes_raw.jpg";       cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_cleave_web";              raw="vfx_cleave_web_raw.jpg";              cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_fuga_flame_arrow";        raw="vfx_fuga_flame_arrow_raw.jpg";        cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_fuga_thermobaric_pillar"; raw="vfx_fuga_thermobaric_pillar_raw.jpg"; cols=2; rows=2; fw=256; fh=256; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_malevolent_shrine_center";raw="vfx_malevolent_shrine_center_raw.jpg";cols=1; rows=1; fw=384; fh=384; fps=4;  mode="chroma_green";    blend="AlphaBlend" },

    @{ id="vfx_divergent_fist_echo";     raw="vfx_divergent_fist_echo_raw.jpg";     cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_black_flash_lightning";   raw="vfx_black_flash_lightning_raw.jpg";   cols=2; rows=2; fw=256; fh=256; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_black_flash_core";        raw="vfx_black_flash_core_raw.jpg";        cols=2; rows=2; fw=224; fh=224; fps=16; mode="chroma_green";    blend="AlphaBlend" },
    @{ id="vfx_debris_smash";            raw="vfx_debris_smash_raw.jpg";            cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },

    @{ id="vfx_jajanken_charge_aura";    raw="vfx_jajanken_charge_aura_raw.jpg";    cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_jajanken_rock_impact";    raw="vfx_jajanken_rock_impact_raw.jpg";    cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_jajanken_scissors_blade"; raw="vfx_jajanken_scissors_blade_raw.jpg"; cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_jajanken_paper_orb";      raw="vfx_jajanken_paper_orb_raw.jpg";      cols=2; rows=2; fw=192; fh=192; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_sacrifice_vow_pillar";    raw="vfx_sacrifice_vow_pillar_raw.jpg";    cols=1; rows=1; fw=256; fh=384; fps=6;  mode="chroma_green";    blend="AlphaBlend" },

    @{ id="vfx_lightning_palm";          raw="vfx_lightning_palm_raw.jpg";          cols=2; rows=2; fw=192; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_thunderbolt_sky_beam";    raw="vfx_thunderbolt_sky_beam_raw.jpg";    cols=2; rows=2; fw=192; fh=384; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_godspeed_aura";           raw="vfx_godspeed_aura_raw.jpg";           cols=2; rows=2; fw=192; fh=192; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_whirlwind_counter";       raw="vfx_whirlwind_counter_raw.jpg";       cols=2; rows=2; fw=224; fh=224; fps=18; mode="additive_black";  blend="Additive" },

    @{ id="vfx_bungee_gum_node";         raw="vfx_bungee_gum_node_raw.jpg";         cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shu_cards_fan";           raw="vfx_shu_cards_fan_raw.jpg";           cols=2; rows=2; fw=192; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_texture_surprise_decoy";  raw="vfx_texture_surprise_decoy_raw.jpg";  cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },

    # Wave 2 (Geto, Megumi, Yuta, Kurapika, Netero, Zagred)
    @{ id="vfx_geto_curse_orb";          raw="vfx_geto_curse_orb_raw.jpg";          cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_geto_centipede_swarm";    raw="vfx_geto_centipede_swarm_raw.jpg";    cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_geto_curse_portal";       raw="vfx_geto_curse_portal_raw.jpg";       cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_geto_uzumaki_spiral";     raw="vfx_geto_uzumaki_spiral_raw.jpg";     cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },

    @{ id="vfx_megumi_divine_dog";       raw="vfx_megumi_divine_dog_raw.jpg";       cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_megumi_nue_lightning";    raw="vfx_megumi_nue_lightning_raw.jpg";    cols=2; rows=2; fw=192; fh=384; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_megumi_shadow_garden";    raw="vfx_megumi_shadow_garden_raw.jpg";    cols=1; rows=1; fw=384; fh=384; fps=4;  mode="cosmic_backdrop"; blend="AlphaBlend" },
    @{ id="vfx_megumi_mahoraga_wheel";   raw="vfx_megumi_mahoraga_wheel_raw.jpg";   cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },

    @{ id="vfx_yuta_rika_aura";          raw="vfx_yuta_rika_aura_raw.jpg";          cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_yuta_cursed_speech";      raw="vfx_yuta_cursed_speech_raw.jpg";      cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_yuta_katana_arc";         raw="vfx_yuta_katana_arc_raw.jpg";         cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_yuta_love_beam";          raw="vfx_yuta_love_beam_raw.jpg";          cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_yuta_domain_katanas";     raw="vfx_yuta_domain_katanas_raw.jpg";     cols=1; rows=1; fw=384; fh=384; fps=4;  mode="chroma_green";    blend="AlphaBlend" },

    @{ id="vfx_kurapika_emperor_aura";   raw="vfx_kurapika_emperor_aura_raw.jpg";   cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_kurapika_chain_jail";     raw="vfx_kurapika_chain_jail_raw.jpg";     cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_kurapika_holy_chain";     raw="vfx_kurapika_holy_chain_raw.jpg";     cols=2; rows=2; fw=192; fh=192; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_kurapika_judgment_chain"; raw="vfx_kurapika_judgment_chain_raw.jpg"; cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },

    @{ id="vfx_netero_guanyin_hand";     raw="vfx_netero_guanyin_hand_raw.jpg";     cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_netero_clap_wave";        raw="vfx_netero_clap_wave_raw.jpg";        cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_netero_99_barrage";       raw="vfx_netero_99_barrage_raw.jpg";       cols=2; rows=2; fw=224; fh=224; fps=18; mode="additive_black";  blend="Additive" },
    @{ id="vfx_netero_zero_hand";        raw="vfx_netero_zero_hand_raw.jpg";        cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },

    @{ id="vfx_zagred_storm_blades";     raw="vfx_zagred_storm_blades_raw.jpg";     cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_zagred_word_reflect";     raw="vfx_zagred_word_reflect_raw.jpg";     cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_zagred_trident_lance";                 raw="vfx_zagred_trident_lance_raw.jpg";                 cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_zagred_otherworldly_ooze";             raw="vfx_zagred_otherworldly_ooze_raw.jpg";             cols=1; rows=1; fw=384; fh=384; fps=6;  mode="chroma_green";    blend="AlphaBlend" },

    # Dedicated Summon Attack VFX (10 Shadows + Rika)
    @{ id="vfx_shadow_great_serpent_bite";            raw="vfx_shadow_great_serpent_bite_raw.jpg";            cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_toad_tongue_whip";              raw="vfx_shadow_toad_tongue_whip_raw.jpg";              cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_max_elephant_flood";            raw="vfx_shadow_max_elephant_flood_raw.jpg";            cols=2; rows=2; fw=256; fh=256; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_rabbit_swarm_burst";            raw="vfx_shadow_rabbit_swarm_burst_raw.jpg";            cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_round_deer_rct_aura";           raw="vfx_shadow_round_deer_rct_aura_raw.jpg";           cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_piercing_ox_charge";            raw="vfx_shadow_piercing_ox_charge_raw.jpg";            cols=2; rows=2; fw=256; fh=256; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_tiger_funeral_claws";           raw="vfx_shadow_tiger_funeral_claws_raw.jpg";           cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_shadow_mahoraga_extermination_slash";  raw="vfx_shadow_mahoraga_extermination_slash_raw.jpg";  cols=2; rows=2; fw=256; fh=256; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_yuta_rika_claw_slam";                  raw="vfx_yuta_rika_claw_slam_raw.jpg";                  cols=2; rows=2; fw=256; fh=256; fps=16; mode="additive_black";  blend="Additive" },

    # The Binding of Isaac (Porao) faithful HD 2D VFX sheets
    @{ id="vfx_porao_tear_splash";                    raw="vfx_porao_tear_splash_raw.jpg";                    cols=2; rows=2; fw=192; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_brimstone_beam";                 raw="vfx_porao_brimstone_beam_raw.jpg";                 cols=2; rows=2; fw=256; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_techx_ring";                     raw="vfx_porao_techx_ring_raw.jpg";                     cols=2; rows=2; fw=224; fh=224; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_csection_fetus";                 raw="vfx_porao_csection_fetus_raw.jpg";                 cols=2; rows=2; fw=192; fh=192; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_ipecac_explosion";               raw="vfx_porao_ipecac_explosion_raw.jpg";               cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_moms_knife";                     raw="vfx_porao_moms_knife_raw.jpg";                     cols=2; rows=2; fw=224; fh=224; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_holy_light_beam";                raw="vfx_porao_holy_light_beam_raw.jpg";                cols=2; rows=2; fw=192; fh=384; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_jacobs_lightning";               raw="vfx_porao_jacobs_lightning_raw.jpg";               cols=2; rows=2; fw=224; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_godhead_aura";                   raw="vfx_porao_godhead_aura_raw.jpg";                   cols=2; rows=2; fw=224; fh=224; fps=12; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_guppy_fly";                      raw="vfx_porao_guppy_fly_raw.jpg";                      cols=2; rows=2; fw=192; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_spider_swarm";                   raw="vfx_porao_spider_swarm_raw.jpg";                   cols=2; rows=2; fw=192; fh=192; fps=16; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_tmtrainer_glitch";               raw="vfx_porao_tmtrainer_glitch_raw.jpg";               cols=2; rows=2; fw=224; fh=224; fps=18; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_holy_mantle";                    raw="vfx_porao_holy_mantle_raw.jpg";                    cols=2; rows=2; fw=192; fh=192; fps=14; mode="additive_black";  blend="Additive" },
    @{ id="vfx_porao_d6_reroll";                      raw="vfx_porao_d6_reroll_raw.jpg";                      cols=2; rows=2; fw=192; fh=192; fps=14; mode="additive_black";  blend="Additive" }
)

$manifestEntries = @()
$nanoCount = 0
$synthCount = 0

foreach ($s in $specs) {
    $rawFile = Join-Path $RawDir $s.raw
    $outFile = Join-Path $OutDir ($s.id + ".png")
    $frames = $s.cols * $s.rows

    if (Test-Path $rawFile) {
        [VfxSheetProcessor]::ProcessNanoBananaSheet($rawFile, $outFile, $s.cols, $s.rows, $s.fw, $s.fh, $s.mode)
        $srcKind = "NanoBanana_Offline_Anime2DHD"
        $nanoCount++
    } else {
        [VfxSheetProcessor]::SynthesizeHdAnimeSheet($s.id, $outFile, $frames, $s.fw, $s.fh)
        $srcKind = "HdAnime2DSynthesizer_AwaitingNanoBananaQuota"
        $synthCount++
    }

    $manifestEntries += [ordered]@{
        assetId      = $s.id
        relativePath = "data/sprites/vfx/$($s.id).png"
        frameWidth   = $s.fw
        frameHeight  = $s.fh
        frameCount   = $frames
        fps          = $s.fps
        blendMode    = $s.blend
        keyMode      = $s.mode
        source       = $srcKind
    }
    Write-Output "[$srcKind] $($s.id).png ($frames frames @ $($s.fw)x$($s.fh), $($s.blend))"
}

$manifestObj = [ordered]@{
    version         = 1
    generatedAt     = (Get-Date).ToString("yyyy-MM-ddTHH:mm:ssZ")
    nanoBananaCount = $nanoCount
    hdSynthCount    = $synthCount
    assets          = $manifestEntries
}
$manifestObj | ConvertTo-Json -Depth 5 | Set-Content -Path $ManifestPath -Encoding UTF8
Write-Output "=== COMPLETE: Total=$($manifestEntries.Count) | NanoBanana=$nanoCount | HdAnimeSynth=$synthCount ==="
