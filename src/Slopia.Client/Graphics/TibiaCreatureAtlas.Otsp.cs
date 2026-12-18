using Microsoft.Xna.Framework;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderização 4-direcional nativa (Norte, Leste, Sul, Oeste — ZERO flip invertido!) de Heróis, NPCs,
/// Monstros e Chefes Gigantes diretamente dos 46 Outfits do OpenTibia Sprite Pack (CC-BY-4.0).
/// Usa união de bounding boxes entre todos os quadros da animação para garantir ZERO tremor e ZERO pulo de escala!
/// </summary>
public sealed partial class TibiaCreatureAtlas
{
    internal static int ToTibiaDirection(FacingDirection dir) => dir switch
    {
        FacingDirection.North => 0,
        FacingDirection.East => 1,
        FacingDirection.South => 2,
        FacingDirection.West => 3,
        _ => 2
    };

    /// <summary>
    /// Mapeia os 4 quadros do ciclo de caminhada (0=parado, 1=passo A, 2=transição/parado, 3=passo B)
    /// para as fases reais de caminhada do OTSP (inclusive monstros multi-fase com PH=6..9 como Dragão, Yeti e Demônio!).
    /// </summary>
    internal static int WalkFrameToPhase(int frame, int totalPhases)
    {
        if (totalPhases <= 1) return 0;
        if (totalPhases == 2) return (frame & 1);
        if (totalPhases == 3)
        {
            return (frame & 3) switch
            {
                1 => 1,
                3 => 2,
                _ => 0
            };
        }

        // Outfits com 4..9 fases (ex.: #25 Dragão PH=6, #12 Yeti PH=8, #46 Demônio PH=9):
        // percorre as fases reais de passada ao longo de toda a animação!
        return (frame & 3) switch
        {
            0 => 0,
            1 => Math.Max(1, totalPhases / 3),
            2 => Math.Max(2, (totalPhases * 2) / 3),
            _ => totalPhases - 1
        };
    }

    internal static (byte R, byte G, byte B) ToRgb(Color c) => (c.R, c.G, c.B);

    /// <summary>
    /// Calcula a união das caixas delimitadoras opacas sobre as fases usadas (0, 1, 2) naquela direção
    /// e desenha o quadro atual usando a MESMA escala e âncora fixa para todos os quadros da animação!
    /// </summary>
    internal static bool BlitOtspOutfitStable(
        TibiaPixelCanvas dst,
        OtspSpritePack pack,
        int outfitId,
        FacingDirection dir,
        int frame,
        int addonMask,
        (byte R, byte G, byte B)? headColor,
        (byte R, byte G, byte B)? primaryColor,
        (byte R, byte G, byte B)? secondaryColor,
        (byte R, byte G, byte B)? detailColor,
        Color? tint = null,
        float tintStrength = 0f,
        int padX = 2,
        int padTop = 2,
        int padBottom = 2)
    {
        if (!pack.TryGetOutfit(outfitId, out var thing))
            return false;

        var tibiaDir = ToTibiaDirection(dir);
        var targetPhase = WalkFrameToPhase(frame, thing.Phases);
        int[] usedPhases =
        [
            WalkFrameToPhase(0, thing.Phases),
            WalkFrameToPhase(1, thing.Phases),
            WalkFrameToPhase(2, thing.Phases),
            WalkFrameToPhase(3, thing.Phases)
        ];

        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = -1;
        var maxY = -1;
        int curW = 0, curH = 0;
        int curMaxY = -1;
        byte[]? curRgba = null;

        foreach (var ph in usedPhases.Distinct())
        {
            if (!pack.TryComposeOutfit(
                outfitId,
                tibiaDir,
                ph,
                out var w,
                out var h,
                out var rgba,
                addonMask: addonMask,
                headColor: headColor,
                primaryColor: primaryColor,
                secondaryColor: secondaryColor,
                detailColor: detailColor))
            {
                continue;
            }

            var (bx, by, bw, bh) = OtspSpritePack.ComputeOpaqueBounds(rgba, w, h);
            if (bw > 0 && bh > 0)
            {
                if (bx < minX) minX = bx;
                if (by < minY) minY = by;
                if (bx + bw - 1 > maxX) maxX = bx + bw - 1;
                if (by + bh - 1 > maxY) maxY = by + bh - 1;
            }

            if (ph == targetPhase)
            {
                curW = w;
                curH = h;
                curRgba = rgba;
                curMaxY = bh > 0 ? (by + bh - 1) : -1;
            }
        }

        if (curRgba is null || maxX < minX || maxY < minY)
            return false;

        var unionW = maxX - minX + 1;
        var unionH = maxY - minY + 1;
        var availW = dst.Width - padX * 2;
        var availH = dst.Height - padTop - padBottom;

        // Escala fiel às proporções do Tibia: preenche o quadro 64×64/96×96 sem desperdiçar borda vazia
        var isLargeCell = dst.Width >= LargeMonsterSize;
        var maxScale = isLargeCell
            ? (thing.Width >= 2 ? 1.85f : 2.25f)
            : (thing.Width >= 2 ? 1.85f : 2.15f);

        var scale = MathF.Min(MathF.Min((float)availW / unionW, (float)availH / unionH), maxScale);
        var drawW = Math.Max(1, (int)MathF.Round(unionW * scale));
        var drawH = Math.Max(1, (int)MathF.Round(unionH * scale));
        var dx = padX + (availW - drawW) / 2;
        // Ancora a base real (pés/patas) do quadro atual diretamente no chão (dst.Height - padBottom),
        // preservando a escala constante da união sem deixar nenhum quadro "flutuando" acima da sombra!
        var curBottomDrop = curMaxY >= minY ? (int)MathF.Round((maxY - curMaxY) * scale) : 0;
        var dy = Math.Max(0, dst.Height - padBottom - drawH + curBottomDrop);

        // Eleva o recorte OTSP para 2× HD 2.5D (Scale2x + micro-relevo direcional NW) antes de encaixar na célula!
        var rawCrop = new TibiaPixelCanvas(unionW, unionH);
        rawCrop.BlitRgba(
            curRgba,
            curW,
            curH,
            0,
            0,
            unionW,
            unionH,
            srcX: minX,
            srcY: minY,
            srcW: unionW,
            srcH: unionH,
            tint: tint,
            tintStrength: tintStrength);

        var hdCrop = rawCrop.UpscaleToHd25D(unionW, unionH, reliefStrength: 0.24f);
        var hdRgba = new byte[hdCrop.Width * hdCrop.Height * 4];
        for (var i = 0; i < hdCrop.Pixels.Length; i++)
        {
            var col = hdCrop.Pixels[i];
            var o = i * 4;
            hdRgba[o] = col.R;
            hdRgba[o + 1] = col.G;
            hdRgba[o + 2] = col.B;
            hdRgba[o + 3] = col.A;
        }

        dst.BlitRgba(
            hdRgba,
            hdCrop.Width,
            hdCrop.Height,
            dx,
            dy,
            drawW,
            drawH);

        return true;
    }

    private static bool TryPaintOtspHero(TibiaPixelCanvas c, HeroOutfitKind outfit, FacingDirection dir, int frame)
    {
        var pack = OtspSpritePack.Default;
        if (pack is null)
            return false;

        var (outfitId, addonMask, head, primary, secondary, detail) = outfit switch
        {
            HeroOutfitKind.Knight => (3, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Paladin => (22, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Mage => (15, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Ranger => (19, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Rogue => (16, 0, new Color(42, 42, 54), new Color(186, 38, 52), new Color(46, 50, 68), new Color(224, 184, 72)),
            HeroOutfitKind.Samurai => (20, 0, new Color(36, 36, 46), new Color(178, 36, 46), new Color(42, 46, 62), new Color(246, 208, 84)),
            HeroOutfitKind.Necromancer => (34, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Bard => (18, 0, new Color(168, 102, 48), new Color(56, 178, 170), new Color(196, 56, 122), new Color(248, 218, 88)),
            HeroOutfitKind.Druid => (33, 0, Color.White, Color.White, Color.White, Color.White),
            HeroOutfitKind.Monk => (45, 1, new Color(44, 34, 28), new Color(224, 114, 34), new Color(148, 62, 22), new Color(248, 212, 74)),
            _ => (17, 0, new Color(102, 68, 38), new Color(72, 126, 198), new Color(56, 64, 82), new Color(240, 200, 78))
        };

        if (!pack.TryGetOutfit(outfitId, out var thing))
            return false;

        var useMask = thing.Layers >= 2;
        return BlitOtspOutfitStable(
            c,
            pack,
            outfitId,
            dir,
            frame,
            addonMask,
            headColor: useMask ? ToRgb(head) : null,
            primaryColor: useMask ? ToRgb(primary) : null,
            secondaryColor: useMask ? ToRgb(secondary) : null,
            detailColor: useMask ? ToRgb(detail) : null);
    }

    private static bool TryPaintOtspNpc(TibiaPixelCanvas c, NpcRole role, FacingDirection dir, int frame)
    {
        var pack = OtspSpritePack.Default;
        if (pack is null)
            return false;

        var (outfitId, addonMask, head, primary, secondary, detail) = role switch
        {
            NpcRole.Merchant => (18, 0, new Color(148, 96, 52), new Color(172, 42, 72), new Color(92, 54, 38), new Color(244, 202, 74)),
            NpcRole.Blacksmith => (45, 1, new Color(108, 62, 34), new Color(138, 86, 48), new Color(76, 56, 44), new Color(214, 152, 68)),
            NpcRole.GuardCaptain => (23, 0, Color.White, Color.White, Color.White, Color.White),
            NpcRole.QuestGuide => (32, 0, Color.White, Color.White, Color.White, Color.White),
            _ => (26, 0, Color.White, Color.White, Color.White, Color.White)
        };

        if (!pack.TryGetOutfit(outfitId, out var thing))
            return false;

        var useMask = thing.Layers >= 2;
        return BlitOtspOutfitStable(
            c,
            pack,
            outfitId,
            dir,
            frame,
            addonMask,
            headColor: useMask ? ToRgb(head) : null,
            primaryColor: useMask ? ToRgb(primary) : null,
            secondaryColor: useMask ? ToRgb(secondary) : null,
            detailColor: useMask ? ToRgb(detail) : null);
    }

    /// <summary>
    /// Retorna o outfit OTSP verificado para um MonsterSpriteKind APENAS quando existe correspondência
    /// biológica/visual real em otsp.dat (validada por MonsterSpriteValidator).
    /// Espécies sem outfit real no pack (Lobo, Slime, Aranha, Serpente, Morcego, Fênix, Hidra, Ent,
    /// Golem, Cogumelo, Planta Carnívora, Salamandra) retornam null para usar suas sprites 64×64/96×96 dedicadas!
    /// </summary>
    public static (int OutfitId, Color? Tint, float TintStrength)? TryGetVerifiedOtspMonsterMapping(MonsterSpriteKind kind)
    {
        (int OutfitId, Color? Tint, float TintStrength)? mapped = kind switch
        {
            MonsterSpriteKind.Goblin => (7, (Color?)null, 0f),
            MonsterSpriteKind.Lion => (11, (Color?)null, 0f),
            MonsterSpriteKind.Bandit => (19, new Color(196, 148, 132), 0.22f),
            MonsterSpriteKind.Samurai => (21, (Color?)null, 0f),
            MonsterSpriteKind.Knight => (23, (Color?)null, 0f),
            MonsterSpriteKind.Skeleton => (3, (Color?)null, 0f),
            MonsterSpriteKind.Vampire => (36, (Color?)null, 0f),
            MonsterSpriteKind.Dragon => (25, (Color?)null, 0f),
            MonsterSpriteKind.Demon => (46, (Color?)null, 0f),
            MonsterSpriteKind.Gargoyle => (39, (Color?)null, 0f),
            MonsterSpriteKind.Yeti => (12, (Color?)null, 0f),
            MonsterSpriteKind.Elemental => (27, (Color?)null, 0f),
            MonsterSpriteKind.Specter => (41, (Color?)null, 0f),
            MonsterSpriteKind.Cosmic => (28, (Color?)null, 0f),
            MonsterSpriteKind.Peaceful => (6, (Color?)null, 0f),
            MonsterSpriteKind.SummonAlly => (38, (Color?)null, 0f),
            MonsterSpriteKind.DungeonBoss => (46, new Color(255, 188, 116), 0.22f),
            MonsterSpriteKind.RaidBoss => (46, new Color(238, 112, 255), 0.32f),
            _ => null
        };

        if (mapped is null)
            return null;

        // Trava de segurança automática: impede qualquer regressão onde um outfit incompatível (ex: Gato #1 em Lobo) seja aceito!
        if (!Enum.TryParse<EnemySpriteArchetype>(kind.ToString(), ignoreCase: true, out var arch) ||
            !MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(arch, mapped.Value.OutfitId))
        {
            return null;
        }

        return mapped;
    }

    private static bool TryPaintOtspMonster(TibiaPixelCanvas c, MonsterSpriteKind kind, FacingDirection dir, int frame)
    {
        var pack = OtspSpritePack.Default;
        if (pack is null)
            return false;

        var mapped = TryGetVerifiedOtspMonsterMapping(kind);
        if (mapped is null)
            return false;

        var (outfitId, tint, tintStr) = mapped.Value;

        if (!pack.TryGetOutfit(outfitId, out var thing))
            return false;

        var useMask = thing.Layers >= 2;
        return BlitOtspOutfitStable(
            c,
            pack,
            outfitId,
            dir,
            frame,
            addonMask: useMask ? 3 : 0,
            headColor: useMask ? ((byte)38, (byte)34, (byte)46) : null,
            primaryColor: useMask ? ((byte)184, (byte)36, (byte)48) : null,
            secondaryColor: useMask ? ((byte)54, (byte)58, (byte)74) : null,
            detailColor: useMask ? ((byte)238, (byte)196, (byte)76) : null,
            tint: tint,
            tintStrength: tintStr,
            padBottom: 0);
    }
}
