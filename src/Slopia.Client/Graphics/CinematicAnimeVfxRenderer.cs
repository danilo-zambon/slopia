using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.UI;
using Slopia.Contracts;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador Cinemático de VFX 2D HD estilo anime em múltiplos passes sobre o grid do Tibia:
/// - Pass 1 (AlphaBlend): Tomada de cenário de Expansões de Domínio (Vazio Ilimitado cósmico, Santuário Malevolente colossal + chão carmesim);
/// - Pass 2 (AlphaBlend): Pós-imagens elétricas (Velocidade Relâmpago), núcleos opacos (Faísca Negra, Pilar Negro) e barras de canalização;
/// - Pass 3 (Additive + LinearClamp): Sprite sheets HD do Nano Banana com brilho real, orbes móveis (Roxo), feixes rotacionados,
///   colunas do céu (Raio Celeste), auras persistentes (Infinito, Godspeed, Zona) e Fio Elástico contínuo esticado entre entidades;
/// - Pass 4 (Post-FX Viewport): Flash de inversão de cor / Impact Frame (Faísca Negra), vinhetas de domínio e flash elétrico.
/// </summary>
public static class CinematicAnimeVfxRenderer
{
    public static void DrawDomainsUnderEntities(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double animNowSec)
    {
        // 0. Auras de solo com AlphaBlend (ex.: Massa Devoradora do Submundo — miasma roxo com olhos sob o conjurador!)
        foreach (var (entId, aura) in hud.ActorAuras)
        {
            if (!aura.ActiveAuraAssetIds.Contains("vfx_zagred_otherworldly_ooze"))
                continue;
            if (!hud.Entities.TryGetValue(entId, out var ent) || ent.LogicalPos.Z != selfZ)
                continue;
            if (sprites.GetAnimeVfxSheet("vfx_zagred_otherworldly_ooze") is not { } oozeSheet)
                continue;

            var cx = (ent.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (ent.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            var radPx = 4.2f * tilePx;
            if (cx + radPx < 0 || cy + radPx < 0 || cx - radPx > mapW || cy - radPx > mapH)
                continue;

            var pulse = 0.88f + (0.12f * MathF.Sin((float)animNowSec * 5.0f));
            var rot = (float)(animNowSec * 0.35);
            DrawLoopingSheetAtCenter(sb, oozeSheet, cx, cy, radPx * 2.0f, animNowSec, Color.White * (0.90f * pulse), rot);
        }

        if (hud.ActiveDomains.Count == 0)
            return;

        foreach (var dom in hud.ActiveDomains)
        {
            if (dom.Center.Z != selfZ)
                continue;

            var cx = (dom.Center.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (dom.Center.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            var radPx = (dom.RadiusSqm + 0.5f) * tilePx;
            var diamPx = (int)MathF.Round(radPx * 2f);
            if (cx + radPx < 0 || cy + radPx < 0 || cx - radPx > mapW || cy - radPx > mapH)
                continue;

            var domColor = NpcShopModalController.ParseHexColor(dom.PrimaryColorHex, new Color(99, 102, 241));
            var pulse = 0.88f + (0.12f * MathF.Sin((float)animNowSec * 4.5f));

            // 1. Backdrop cósmico ou piso escurecido do domínio ocupando todo o círculo!
            if (!string.IsNullOrWhiteSpace(dom.BackdropAssetId) && sprites.GetAnimeVfxSheet(dom.BackdropAssetId) is { } backdrop)
            {
                var rot = (float)(animNowSec * 0.22);
                var origin = new Vector2(backdrop.FrameWidth * 0.5f, backdrop.FrameHeight * 0.5f);
                var scale = (radPx * 2.15f) / Math.Max(1f, backdrop.FrameWidth);
                sb.Draw(
                    backdrop.Texture,
                    new Vector2(cx, cy),
                    new Rectangle(0, 0, backdrop.FrameWidth, backdrop.FrameHeight),
                    Color.White * (0.86f * pulse),
                    rot,
                    origin,
                    scale,
                    SpriteEffects.None,
                    0f);
            }
            else
            {
                // Santuário Malevolente / Domínio carmesim: piso escuro sangrento sobre toda a área circular
                sb.Draw(
                    sprites.CircleFilled,
                    new Rectangle((int)(cx - radPx), (int)(cy - radPx), diamPx, diamPx),
                    new Color((byte)(domColor.R / 3), (byte)(domColor.G / 4), (byte)(domColor.B / 4), (byte)135));
            }

            // Anel brilhante do perímetro da Expansão de Domínio
            sb.Draw(
                sprites.CircleRing,
                new Rectangle((int)(cx - radPx), (int)(cy - radPx), diamPx, diamPx),
                domColor * (0.85f * pulse));

            // 2. Centerpiece gigante (ex.: Santuário Malevolente 4.6x4.6 tiles erguido no centro!)
            if (!string.IsNullOrWhiteSpace(dom.CenterpieceAssetId) && sprites.GetAnimeVfxSheet(dom.CenterpieceAssetId) is { } centerSheet)
            {
                var drawSize = (int)MathF.Round(tilePx * 4.8f);
                var dst = new Rectangle(
                    (int)MathF.Round(cx - (drawSize * 0.5f)),
                    (int)MathF.Round(cy - (drawSize * 0.62f)),
                    drawSize,
                    drawSize);
                sb.Draw(
                    centerSheet.Texture,
                    dst,
                    new Rectangle(0, 0, centerSheet.FrameWidth, centerSheet.FrameHeight),
                    Color.White * 0.96f);
            }
        }
    }

    public static void DrawAfterimagesAndOpaqueCores(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double animNowSec)
    {
        // 1. Pós-imagens (Killua Velocidade Relâmpago)
        foreach (var (entId, trail) in hud.EntityAfterimages)
        {
            if (!hud.Entities.TryGetValue(entId, out var ent) || ent.LogicalPos.Z != selfZ)
                continue;
            foreach (var sample in trail)
            {
                var age = animNowSec - sample.TimestampSec;
                if (age < 0 || age > 0.35) continue;
                var alpha = (float)(1.0 - (age / 0.35)) * 0.52f;
                var sx = (int)MathF.Round(sample.RenderPos.X * tilePx) - camLeftPx;
                var sy = (int)MathF.Round(sample.RenderPos.Y * tilePx) - camTopPx;
                var tex = sprites.GetOutfitTexture(ent.OutfitId, sample.Facing, 1);
                var drawW = Math.Max(tilePx, (tex.Width / 32) * tilePx);
                var drawH = Math.Max(tilePx, (tex.Height / 32) * tilePx);
                sb.Draw(tex, new Rectangle(sx + tilePx - drawW, sy + tilePx - drawH, drawW, drawH), new Color(96, 195, 255) * alpha);
            }
        }

        // 2. Núcleos opacos / AlphaBlend de VFX HD (ex.: núcleo negro da Faísca Negra, Pilar Negro do Gon)
        foreach (var cv in hud.ActiveCinematicVfx)
        {
            if (cv.Packet.OriginTile.Z != selfZ) continue;
            var isAlphaPrimary = cv.Packet.BlendMode == VfxBlendMode.AlphaBlend;
            var isDualCore = cv.Packet.BlendMode == VfxBlendMode.DualCoreAndGlow && !string.IsNullOrWhiteSpace(cv.Packet.SecondaryAssetId);
            if (!isAlphaPrimary && !isDualCore) continue;

            var assetId = isDualCore ? cv.Packet.SecondaryAssetId! : cv.Packet.VfxAssetId;
            if (sprites.GetAnimeVfxSheet(assetId) is not { } sheet) continue;

            DrawCinematicSheetInstance(sb, hud, cv, sheet, camLeftPx, camTopPx, tilePx, animNowSec, Color.White);
        }

        // 3. Barras visuais de canalização (castTimeMs) acima/abaixo do conjurador
        foreach (var (entId, aura) in hud.ActorAuras)
        {
            if (string.IsNullOrWhiteSpace(aura.ChannelSkillId) || !hud.Entities.TryGetValue(entId, out var ent) || ent.LogicalPos.Z != selfZ)
                continue;

            var sx = (int)MathF.Round(ent.RenderPos.X * tilePx) - camLeftPx;
            var sy = (int)MathF.Round(ent.RenderPos.Y * tilePx) - camTopPx;
            var barW = 56;
            var bx = sx + (tilePx / 2) - (barW / 2);
            var by = sy + tilePx + 4;
            if (bx + barW < 0 || by < 0 || bx >= mapW || by >= mapH) continue;

            sb.Draw(sprites.WhitePixel, new Rectangle(bx - 1, by - 1, barW + 2, 7), Color.Black);
            sb.Draw(sprites.WhitePixel, new Rectangle(bx, by, (int)(barW * Math.Clamp(aura.ChannelProgress01, 0f, 1f)), 5), new Color(255, 210, 65));
        }
    }

    /// <summary>
    /// DEVE ser chamado dentro de SpriteBatch.Begin(Deferred, BlendState.Additive, SamplerState.LinearClamp)
    /// para brilho 2D estilo anime real sem halos escuros!
    /// </summary>
    public static void DrawAdditiveAnimeVfxAurasAndTethers(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double animNowSec)
    {
        // 1. Auras persistentes em volta de atores (Infinito, Godspeed, Zona, Carga do Jajanken)
        foreach (var (entId, aura) in hud.ActorAuras)
        {
            if (!hud.Entities.TryGetValue(entId, out var ent) || ent.LogicalPos.Z != selfZ)
                continue;

            var cx = (ent.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (ent.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx + tilePx * 3 < 0 || cy + tilePx * 3 < 0 || cx - tilePx * 3 > mapW || cy - tilePx * 3 > mapH)
                continue;

            if (aura.HasInfinityBarrier && sprites.GetAnimeVfxSheet("vfx_infinity_dome") is { } infSheet)
            {
                DrawLoopingSheetAtCenter(sb, infSheet, cx, cy, tilePx * 2.5f, animNowSec, Color.White * 0.92f, 0f);
            }

            foreach (var assetId in aura.ActiveAuraAssetIds)
            {
                if (assetId == "vfx_infinity_dome" && aura.HasInfinityBarrier)
                    continue;
                if (assetId == "vfx_zagred_otherworldly_ooze")
                    continue;
                if (sprites.GetAnimeVfxSheet(assetId) is { } aSheet)
                    DrawLoopingSheetAtCenter(sb, aSheet, cx, cy, tilePx * 2.35f, animNowSec, Color.White * 0.88f, 0f);
            }

            if (aura.InZoneState)
            {
                var pulse = 0.72f + (0.28f * MathF.Sin((float)animNowSec * 12f));
                var r = (int)(tilePx * 1.45f);
                sb.Draw(sprites.SoftRadialGlow, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), new Color(255, 25, 75) * (0.55f * pulse));
            }
        }

        // 2. Elásticos físicos vivos (Goma Elástica do Hisoka esticada em tempo real entre 2 entidades!)
        foreach (var tether in hud.ActiveTethers)
        {
            if (!hud.Entities.TryGetValue(tether.SourceEntityId, out var src) || src.LogicalPos.Z != selfZ)
                continue;

            Vector2 endTilePos;
            if (hud.Entities.TryGetValue(tether.TargetEntityId, out var tgt) && tgt.LogicalPos.Z == selfZ)
                endTilePos = tgt.RenderPos;
            else if (tether.TargetFallbackTile.Z == selfZ)
                endTilePos = new Vector2(tether.TargetFallbackTile.X, tether.TargetFallbackTile.Y);
            else
                continue;

            var p0 = new Vector2((src.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f), (src.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f));
            var p1 = new Vector2((endTilePos.X * tilePx) - camLeftPx + (tilePx * 0.5f), (endTilePos.Y * tilePx) - camTopPx + (tilePx * 0.5f));
            var isGoldenChain = string.Equals(tether.StyleKind, "golden_chain", StringComparison.OrdinalIgnoreCase);
            var col = NpcShopModalController.ParseHexColor(tether.ColorHex, isGoldenChain ? new Color(250, 204, 21) : new Color(244, 114, 182));

            DrawElasticTetherStrand(sb, sprites, p0, p1, col, animNowSec);

            var nodeAsset = isGoldenChain ? "vfx_kurapika_chain_jail" : "vfx_bungee_gum_node";
            if (sprites.GetAnimeVfxSheet(nodeAsset) is { } nodeSheet)
            {
                DrawLoopingSheetAtCenter(sb, nodeSheet, p0.X, p0.Y, tilePx * 1.25f, animNowSec, col * 0.9f, 0f);
                DrawLoopingSheetAtCenter(sb, nodeSheet, p1.X, p1.Y, tilePx * (isGoldenChain ? 2.0f : 1.55f), animNowSec, col, 0f);
            }
        }

        // 3. Efeitos Cinemáticos HD ativos (Additive + camada glow de DualCoreAndGlow)
        foreach (var cv in hud.ActiveCinematicVfx)
        {
            if (cv.Packet.OriginTile.Z != selfZ) continue;
            if (cv.Packet.BlendMode == VfxBlendMode.AlphaBlend) continue;

            if (sprites.GetAnimeVfxSheet(cv.Packet.VfxAssetId) is not { } sheet)
                continue;

            var tint = string.IsNullOrWhiteSpace(cv.Packet.TintHex)
                ? Color.White
                : NpcShopModalController.ParseHexColor(cv.Packet.TintHex, Color.White);

            DrawCinematicSheetInstance(sb, hud, cv, sheet, camLeftPx, camTopPx, tilePx, animNowSec, tint);
        }
    }

    public static void DrawScreenPostFx(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int mapW,
        int mapH,
        double realNowSec)
    {
        if (hud.ActiveScreenFlashMode == ScreenFlashMode.None || realNowSec >= hud.ActiveScreenFlashUntilSec)
            return;

        var rem = (float)(hud.ActiveScreenFlashUntilSec - realNowSec);
        var frac = Math.Clamp(rem / MathF.Max(0.05f, (float)hud.ActiveScreenFlashDurationSec), 0f, 1f);
        var vpRect = new Rectangle(0, 0, mapW, mapH);

        switch (hud.ActiveScreenFlashMode)
        {
            case ScreenFlashMode.BlackFlashInvert:
            {
                // MAPPA-style Black Flash impact frame: flash negro-carmesim de altíssimo contraste!
                if (frac > 0.58f)
                {
                    sb.Draw(sprites.WhitePixel, vpRect, new Color(12, 4, 8) * (0.72f * frac));
                    sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, 14), new Color(255, 20, 60) * frac);
                    sb.Draw(sprites.WhitePixel, new Rectangle(0, mapH - 14, mapW, 14), new Color(255, 20, 60) * frac);
                    sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, 14, mapH), new Color(255, 20, 60) * frac);
                    sb.Draw(sprites.WhitePixel, new Rectangle(mapW - 14, 0, 14, mapH), new Color(255, 20, 60) * frac);
                }
                else
                {
                    sb.Draw(sprites.WhitePixel, vpRect, new Color(220, 18, 48) * (0.34f * frac));
                }
                break;
            }
            case ScreenFlashMode.CosmicVoidVignette:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(36, 20, 96) * (0.42f * frac));
                break;
            case ScreenFlashMode.CrimsonDomainTint:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(185, 22, 32) * (0.38f * frac));
                break;
            case ScreenFlashMode.GoldenImpactFlash:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(255, 215, 90) * (0.36f * frac));
                break;
            case ScreenFlashMode.ElectricWhiteFlash:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(210, 240, 255) * (0.48f * frac));
                break;
            case ScreenFlashMode.ArchonWhiteWave:
                sb.Draw(sprites.WhitePixel, vpRect, Color.White * (0.55f * frac));
                break;
            case ScreenFlashMode.ArchonGravityVignette:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(40, 24, 6) * (0.42f * frac));
                break;
            case ScreenFlashMode.ArchonApocalypseSky:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(165, 32, 48) * (0.36f * frac));
                break;
            case ScreenFlashMode.ArchonTimeStopMono:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(180, 220, 255) * (0.45f * frac));
                break;
            case ScreenFlashMode.ArchonRewindSepia:
                sb.Draw(sprites.WhitePixel, vpRect, new Color(180, 128, 60) * (0.38f * frac));
                break;
            case ScreenFlashMode.ArchonBigBangCollapse:
                sb.Draw(sprites.WhitePixel, vpRect, (frac > 0.65f ? Color.Black : Color.White) * (0.72f * frac));
                break;
        }
    }

    private static void DrawCinematicSheetInstance(
        SpriteBatch sb,
        TibiaClientHudState hud,
        ActiveCinematicVfxView cv,
        LoadedAnimeVfxSheet sheet,
        int camLeftPx,
        int camTopPx,
        int tilePx,
        double animNowSec,
        Color tint)
    {
        var p = cv.Packet;
        var progress = (float)Math.Clamp((animNowSec - cv.SpawnTimeSec) / Math.Max(0.05, cv.DurationSec), 0.0, 0.999);
        var frameIdx = sheet.FrameCount > 1
            ? Math.Clamp((int)(progress * sheet.FrameCount), 0, sheet.FrameCount - 1)
            : 0;
        var srcRect = new Rectangle(frameIdx * sheet.FrameWidth, 0, sheet.FrameWidth, sheet.FrameHeight);

        Vector2 worldCenter;
        if (p.AnchorMode == VfxAnchorMode.AttachedToActor && p.AnchorEntityId != 0 && hud.Entities.TryGetValue(p.AnchorEntityId, out var anc))
        {
            worldCenter = anc.RenderPos;
        }
        else if (p.AnchorMode == VfxAnchorMode.MovingEntityOrOrb)
        {
            worldCenter = Vector2.Lerp(new Vector2(p.OriginTile.X, p.OriginTile.Y), new Vector2(p.TargetTile.X, p.TargetTile.Y), progress);
        }
        else if (p.AnchorMode == VfxAnchorMode.DirectionalBeam)
        {
            worldCenter = Vector2.Lerp(new Vector2(p.OriginTile.X, p.OriginTile.Y), new Vector2(p.TargetTile.X, p.TargetTile.Y), 0.52f);
        }
        else
        {
            worldCenter = new Vector2(p.TargetTile.X, p.TargetTile.Y);
        }

        var sx = (worldCenter.X * tilePx) - camLeftPx + (tilePx * 0.5f);
        var sy = (worldCenter.Y * tilePx) - camTopPx + (tilePx * 0.5f);

        var fadeAlpha = progress > 0.80f ? Math.Clamp(1f - ((progress - 0.80f) / 0.20f), 0f, 1f) : 1f;
        var basePx = Math.Max(1.0f, p.WorldScaleTiles) * tilePx;

        if (p.AnchorMode == VfxAnchorMode.SkyToGround)
        {
            // Ancorado na base inferior (pés do alvo / solo) estendendo-se para o topo da tela!
            var drawW = basePx * 0.72f;
            var drawH = basePx * 1.55f;
            var origin = new Vector2(sheet.FrameWidth * 0.5f, sheet.FrameHeight * 0.86f);
            var scale = new Vector2(drawW / Math.Max(1f, sheet.FrameWidth), drawH / Math.Max(1f, sheet.FrameHeight));
            sb.Draw(sheet.Texture, new Vector2(sx, sy), srcRect, tint * fadeAlpha, 0f, origin, scale, SpriteEffects.None, 0f);
            return;
        }

        var distTiles = Vector2.Distance(new Vector2(p.OriginTile.X, p.OriginTile.Y), new Vector2(p.TargetTile.X, p.TargetTile.Y));
        var scaleX = (p.AnchorMode == VfxAnchorMode.DirectionalBeam ? Math.Max(basePx, (distTiles + 1.2f) * tilePx) : basePx) / Math.Max(1f, sheet.FrameWidth);
        var scaleY = basePx / Math.Max(1f, sheet.FrameHeight);
        var rot = p.AnchorMode is VfxAnchorMode.DirectionalBeam or VfxAnchorMode.MovingEntityOrOrb ? p.RotationRad : 0f;
        var centerOrigin = new Vector2(sheet.FrameWidth * 0.5f, sheet.FrameHeight * 0.5f);

        sb.Draw(sheet.Texture, new Vector2(sx, sy), srcRect, tint * fadeAlpha, rot, centerOrigin, new Vector2(scaleX, scaleY), SpriteEffects.None, 0f);
    }

    private static void DrawLoopingSheetAtCenter(
        SpriteBatch sb,
        LoadedAnimeVfxSheet sheet,
        float cx,
        float cy,
        float targetPx,
        double nowSec,
        Color tint,
        float rotation)
    {
        var frameIdx = sheet.FrameCount > 1 ? ((int)(nowSec * sheet.Fps) % sheet.FrameCount) : 0;
        var srcRect = new Rectangle(frameIdx * sheet.FrameWidth, 0, sheet.FrameWidth, sheet.FrameHeight);
        var origin = new Vector2(sheet.FrameWidth * 0.5f, sheet.FrameHeight * 0.5f);
        var scale = targetPx / Math.Max(1f, sheet.FrameWidth);
        sb.Draw(sheet.Texture, new Vector2(cx, cy), srcRect, tint, rotation, origin, scale, SpriteEffects.None, 0f);
    }

    private static void DrawElasticTetherStrand(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        Vector2 p0,
        Vector2 p1,
        Color col,
        double nowSec)
    {
        var delta = p1 - p0;
        var len = delta.Length();
        if (len < 2f) return;

        var perp = new Vector2(-delta.Y / len, delta.X / len);
        var segments = Math.Clamp((int)(len / 12f), 6, 28);
        var prev = p0;

        for (var i = 1; i <= segments; i++)
        {
            var t = i / (float)segments;
            var wave = MathF.Sin(t * MathF.PI) * MathF.Sin((float)(nowSec * 14.0) + (t * 6.0f)) * 7.5f;
            var pt = Vector2.Lerp(p0, p1, t) + (perp * wave);
            var seg = pt - prev;
            var segLen = seg.Length();
            if (segLen > 0.5f)
            {
                var ang = MathF.Atan2(seg.Y, seg.X);
                sb.Draw(sprites.WhitePixel, prev, null, col * 0.48f, ang, new Vector2(0f, 0.5f), new Vector2(segLen, 10f), SpriteEffects.None, 0f);
                sb.Draw(sprites.WhitePixel, prev, null, col * 0.92f, ang, new Vector2(0f, 0.5f), new Vector2(segLen, 4.5f), SpriteEffects.None, 0f);
                sb.Draw(sprites.WhitePixel, prev, null, Color.White * 0.85f, ang, new Vector2(0f, 0.5f), new Vector2(segLen, 1.8f), SpriteEffects.None, 0f);
            }
            prev = pt;
        }
    }
}
