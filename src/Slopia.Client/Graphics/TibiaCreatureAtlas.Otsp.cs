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
        var hasSeparateWalk = thing.WalkGroup is { Phases: > 0 };
        var targetPhase = hasSeparateWalk ? (frame & 3) : WalkFrameToPhase(frame, thing.Phases);
        int[] usedPhases = hasSeparateWalk
            ? [0, 1, 2, 3]
            :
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

        var hdCrop = pack.IsFullTibiaClientPack
            ? rawCrop.UpscaleExact2x()
            : rawCrop.UpscaleToHd25D(unionW, unionH, reliefStrength: 0.24f);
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
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var (outfitId, addonMask, head, primary, secondary, detail) = full
            ? outfit switch
            {
                HeroOutfitKind.Knight => (131, 3, new Color(196, 204, 218), new Color(168, 36, 44), new Color(76, 82, 98), new Color(242, 198, 76)),
                HeroOutfitKind.Paladin => (134, 3, new Color(238, 208, 108), new Color(232, 228, 214), new Color(56, 118, 204), new Color(248, 212, 74)),
                HeroOutfitKind.Mage => (130, 3, new Color(64, 46, 96), new Color(52, 98, 212), new Color(34, 44, 92), new Color(246, 206, 86)),
                HeroOutfitKind.Ranger => (129, 3, new Color(92, 64, 38), new Color(52, 128, 62), new Color(86, 58, 36), new Color(214, 182, 86)),
                HeroOutfitKind.Rogue => (152, 3, new Color(36, 36, 46), new Color(52, 54, 68), new Color(172, 34, 48), new Color(216, 184, 78)),
                HeroOutfitKind.Samurai => (335, 3, new Color(32, 32, 42), new Color(184, 36, 46), new Color(40, 44, 58), new Color(246, 208, 84)),
                HeroOutfitKind.Necromancer => (145, 3, new Color(224, 220, 210), new Color(72, 32, 108), new Color(28, 26, 36), new Color(136, 242, 174)),
                HeroOutfitKind.Bard => (132, 3, new Color(168, 102, 48), new Color(56, 168, 162), new Color(186, 48, 112), new Color(248, 218, 88)),
                HeroOutfitKind.Druid => (144, 3, new Color(118, 78, 44), new Color(48, 138, 74), new Color(96, 68, 42), new Color(164, 238, 132)),
                HeroOutfitKind.Monk => (146, 3, new Color(44, 34, 28), new Color(224, 114, 34), new Color(148, 62, 22), new Color(248, 212, 74)),
                _ => (128, 3, new Color(102, 68, 38), new Color(72, 126, 198), new Color(56, 64, 82), new Color(240, 200, 78))
            }
            : outfit switch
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
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var (outfitId, addonMask, head, primary, secondary, detail) = full
            ? role switch
            {
                NpcRole.Merchant => (128, 3, new Color(148, 96, 52), new Color(172, 42, 72), new Color(92, 54, 38), new Color(244, 202, 74)),
                NpcRole.Blacksmith => (143, 3, new Color(88, 52, 30), new Color(138, 82, 44), new Color(64, 52, 44), new Color(214, 152, 68)),
                NpcRole.GuardCaptain => (131, 3, new Color(218, 222, 232), new Color(46, 98, 196), new Color(188, 194, 208), new Color(248, 212, 82)),
                NpcRole.QuestGuide => (133, 3, new Color(214, 214, 222), new Color(72, 52, 138), new Color(42, 92, 128), new Color(244, 206, 86)),
                _ => (151, 2, new Color(118, 72, 38), new Color(164, 98, 48), new Color(68, 54, 42), new Color(238, 196, 88))
            }
            : role switch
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

    /// <summary>
    /// Mapeamento 100% fidedigno das 39 espécies/arquétipos de monstros e chefes para as criaturas reais
    /// 4-direcionais com animação de caminhada do cliente Tibia completo (<c>pixelart/</c> 10.98 / 8.60).
    /// </summary>
    private static (int OutfitId, Color? Tint, float TintStrength) GetFullTibiaClientMonsterMapping(OtspSpritePack pack, MonsterSpriteKind kind) => kind switch
    {
        MonsterSpriteKind.Goblin => (5, null, 0f),                                                     // Orc / Goblinoid
        MonsterSpriteKind.SlimeGreen => (19, null, 0f),                                                // Slime verde clássico
        MonsterSpriteKind.SlimeSnow => (19, new Color(132, 226, 255), 0.62f),                          // Slime glacial
        MonsterSpriteKind.SlimeMagma => (238, new Color(255, 102, 28), 0.56f),                         // Defiler / Slime de magma
        MonsterSpriteKind.SlimeMushroom => (238, new Color(188, 86, 248), 0.56f),                      // Slime fúngico
        MonsterSpriteKind.SlimeCrystal => (19, new Color(86, 244, 255), 0.60f),                        // Slime prismático
        MonsterSpriteKind.SlimeSakura => (19, new Color(255, 136, 198), 0.58f),                        // Slime de pétalas
        MonsterSpriteKind.Wolf => (27, null, 0f),                                                      // Lobo real do Tibia (walk=8!)
        MonsterSpriteKind.WolfFrost => (52, null, 0f),                                                 // Winter Wolf real do Tibia (walk=8!)
        MonsterSpriteKind.Lion => (41, null, 0f),                                                      // Leão real do Tibia (walk=8!)
        MonsterSpriteKind.Kitsune => pack.TryGetOutfit(859, out _)
            ? (859, new Color(255, 166, 72), 0.24f)                                                    // Werefox / Raposa espiritual (walk=8!)
            : (27, new Color(255, 148, 52), 0.45f),
        MonsterSpriteKind.Bandit => (152, null, 0f),                                                   // Assassino / Bandido
        MonsterSpriteKind.Samurai => (335, null, 0f),                                                  // Warmaster Samurai
        MonsterSpriteKind.Knight => (306, null, 0f),                                                   // Undead Gladiator / Cavaleiro Negro
        MonsterSpriteKind.Skeleton => (33, null, 0f),                                                  // Esqueleto real do Tibia (walk=8!)
        MonsterSpriteKind.Vampire => (68, null, 0f),                                                   // Vampiro real do Tibia
        MonsterSpriteKind.Spider => (38, null, 0f),                                                    // Giant Spider real do Tibia (walk=8!)
        MonsterSpriteKind.SpiderLava => (219, new Color(255, 96, 32), 0.44f),                          // Tarantula ígnea (walk=8!)
        MonsterSpriteKind.SpiderIce => (263, null, 0f),                                                // Crystal Spider real do Tibia!
        MonsterSpriteKind.Bat => (122, null, 0f),                                                      // Morcego real do Tibia (walk=8!)
        MonsterSpriteKind.Dragon => (34, null, 0f),                                                    // Dragão real do Tibia (walk=8!)
        MonsterSpriteKind.Phoenix => pack.TryGetOutfit(992, out _)
            ? (992, null, 0f)                                                                          // Fênix flamejante dourada (walk=8!)
            : (39, new Color(255, 188, 56), 0.34f),
        MonsterSpriteKind.Demon => (35, null, 0f),                                                     // Demônio real do Tibia (walk=8!)
        MonsterSpriteKind.Gargoyle => (95, null, 0f),                                                  // Gárgula real do Tibia
        MonsterSpriteKind.Hydra => (121, null, 0f),                                                    // Hidra de 3 cabeças real do Tibia!
        MonsterSpriteKind.Serpent => (220, null, 0f),                                                  // Serpent Spawn real do Tibia!
        MonsterSpriteKind.Ent => (310, null, 0f),                                                      // Haunted Treeling / Ent real do Tibia!
        MonsterSpriteKind.Mushroom => pack.TryGetOutfit(488, out _)
            ? (488, null, 0f)                                                                          // Humongous Fungus real do Tibia!
            : (310, new Color(196, 108, 246), 0.38f),
        MonsterSpriteKind.Plant => (120, null, 0f),                                                    // Carniphila (Planta Carnívora real, walk=8!)
        MonsterSpriteKind.Golem => (67, null, 0f),                                                     // Stone Golem real do Tibia!
        MonsterSpriteKind.Yeti => (110, null, 0f),                                                     // Yeti real do Tibia!
        MonsterSpriteKind.FireBeast => (240, null, 0f),                                                // Hellhound real do Tibia!
        MonsterSpriteKind.Elemental => (243, null, 0f),                                                // Hellfire Fighter / Elemental!
        MonsterSpriteKind.Specter => (241, null, 0f),                                                  // Phantasm / Espectro (walk=8!)
        MonsterSpriteKind.Cosmic => (300, new Color(188, 122, 255), 0.24f),                            // Grim Reaper / Ceifador Abissal
        MonsterSpriteKind.Peaceful => (16, null, 0f),                                                  // Urso da floresta (walk=8!)
        MonsterSpriteKind.SummonAlly => (326, new Color(128, 224, 255), 0.22f),                        // War Golem / Guardião Invocado
        MonsterSpriteKind.DungeonBoss => (39, null, 0f),                                               // Dragon Lord / Chefe de Masmorra (walk=8!)
        MonsterSpriteKind.RaidBoss => (12, null, 0f),                                                  // Archdemon Boss (Orshabaal/Morgaroth, walk=8!)
        _ => (22, null, 0f)
    };

    private static bool TryPaintOtspMonster(TibiaPixelCanvas c, MonsterSpriteKind kind, FacingDirection dir, int frame)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        int outfitId;
        Color? tint;
        float tintStr;

        if (pack.IsFullTibiaClientPack)
        {
            (outfitId, tint, tintStr) = GetFullTibiaClientMonsterMapping(pack, kind);
        }
        else
        {
            var mapped = TryGetVerifiedOtspMonsterMapping(kind);
            if (mapped is null)
                return false;
            (outfitId, tint, tintStr) = mapped.Value;
        }

        if (!pack.TryGetOutfit(outfitId, out var thing))
            return false;

        var useMask = thing.Layers >= 2;
        // Archdemon RaidBoss (#12) usa máscara de cor clássica de Orshabaal/Morgaroth (vermelho sangue + negro + chifres dourados!)
        var isArchdemon = pack.IsFullTibiaClientPack && outfitId == 12;
        return BlitOtspOutfitStable(
            c,
            pack,
            outfitId,
            dir,
            frame,
            addonMask: useMask ? 3 : 0,
            headColor: useMask ? (isArchdemon ? ((byte)214, (byte)28, (byte)36) : ((byte)38, (byte)34, (byte)46)) : null,
            primaryColor: useMask ? (isArchdemon ? ((byte)148, (byte)18, (byte)28) : ((byte)184, (byte)36, (byte)48)) : null,
            secondaryColor: useMask ? (isArchdemon ? ((byte)28, (byte)24, (byte)34) : ((byte)54, (byte)58, (byte)74)) : null,
            detailColor: useMask ? (isArchdemon ? ((byte)248, (byte)204, (byte)72) : ((byte)238, (byte)196, (byte)76)) : null,
            tint: tint,
            tintStrength: tintStr,
            padBottom: 0);
    }
}
