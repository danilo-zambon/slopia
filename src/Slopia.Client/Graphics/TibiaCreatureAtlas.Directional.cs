using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sprites 4-direcionais (Sul, Norte, Leste, Oeste) em alta definição 64×64 / 96×96 estilo Tibia 3/4:
/// - Norte (costas): capa drapeada com dobras reais e barra dourada, aljava/alaúde/mochila nas costas, nuca/elmo/chapéu vistos por trás!
/// - Leste / Oeste (perfil 3/4): silhueta lateral autêntica com cabeça de perfil, nariz/olho/crista, arma metálica à frente, capa atrás e passada horizontal!
/// - NPCs exclusivos (Mercador, Ferreiro, Capitã da Guarda, Guia de Missões, Estalajadeiro) em todas as 4 direções!
/// - Monstros & Chefes 64×64 / 96×96: costas (placas dorsais, espinhos, asas, cauda) e perfil lateral com sombreamento direcional NW + Sel-Out + Cleanup!
/// </summary>
public sealed partial class TibiaCreatureAtlas
{
    public (Texture2D Texture, Rectangle SourceRect, SpriteEffects Effects) GetHeroDirectionalSprite(
        HeroOutfitKind outfit,
        FacingDirection direction,
        int frame)
    {
        var rect = GetHeroRect(outfit, frame);
        return direction switch
        {
            FacingDirection.North => (HeroesNorthTexture, rect, SpriteEffects.None),
            FacingDirection.East => (HeroesSideTexture, rect, SpriteEffects.None),
            FacingDirection.West => (HeroesWestTexture, rect, SpriteEffects.None),
            _ => (HeroesTexture, rect, SpriteEffects.None)
        };
    }

    public (Texture2D Texture, Rectangle SourceRect, SpriteEffects Effects) GetNpcDirectionalSprite(
        NpcRole role,
        FacingDirection direction,
        int frame)
    {
        var rect = GetNpcRect(role, frame);
        return direction switch
        {
            FacingDirection.North => (NpcsNorthTexture, rect, SpriteEffects.None),
            FacingDirection.East => (NpcsSideTexture, rect, SpriteEffects.None),
            FacingDirection.West => (NpcsWestTexture, rect, SpriteEffects.None),
            _ => (NpcsTexture, rect, SpriteEffects.None)
        };
    }

    public (Texture2D Texture, Rectangle SourceRect, SpriteEffects Effects) GetMonsterDirectionalSprite(
        MonsterSpriteKind kind,
        FacingDirection direction,
        int frame,
        int tileFootprint = 1)
    {
        var col = ((frame % Frames) + Frames) % Frames;
        var useLarge = (tileFootprint > 1 || kind is MonsterSpriteKind.DungeonBoss or MonsterSpriteKind.RaidBoss) &&
                       _largeMonsterRows.TryGetValue(kind, out _);

        if (useLarge)
        {
            var r = new Rectangle(col * LargeMonsterSize, _largeMonsterRows[kind] * LargeMonsterSize, LargeMonsterSize, LargeMonsterSize);
            return direction switch
            {
                FacingDirection.North => (LargeMonstersNorthTexture, r, SpriteEffects.None),
                FacingDirection.East => (LargeMonstersSideTexture, r, SpriteEffects.None),
                FacingDirection.West => (LargeMonstersWestTexture, r, SpriteEffects.None),
                _ => (LargeMonstersTexture, r, SpriteEffects.None)
            };
        }

        var rect = GetMonsterRect(kind, frame);
        return direction switch
        {
            FacingDirection.North => (MonstersNorthTexture, rect, SpriteEffects.None),
            FacingDirection.East => (MonstersSideTexture, rect, SpriteEffects.None),
            FacingDirection.West => (MonstersWestTexture, rect, SpriteEffects.None),
            _ => (MonstersTexture, rect, SpriteEffects.None)
        };
    }

    // =========================================================================
    // 1. HERÓIS 64×64 — NORTE (COSTAS) & LESTE/OESTE (PERFIL 3/4)
    // =========================================================================
    private TibiaPixelCanvas BuildHeroesDirectionalAtlas(FacingDirection dir)
    {
        var outfits = Enum.GetValues<HeroOutfitKind>();
        var atlas = new TibiaPixelCanvas(Frames * HeroW, outfits.Length * HeroH);
        for (var row = 0; row < outfits.Length; row++)
        {
            var outfit = outfits[row];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(HeroW, HeroH);
                if (!TryPaintOtspHero(cell, outfit, dir, f))
                {
                    if (dir == FacingDirection.North)
                        PaintDetailedHero64North(cell, outfit, f);
                    else
                        PaintDetailedHero64Side(cell, outfit, f);
                }
                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
    }

    private static (Color ALit, Color AMid, Color ADark, Color Cape, Color Accent, Color Trim, Color Hair) GetHeroPalette(HeroOutfitKind outfit) => outfit switch
    {
        HeroOutfitKind.Paladin => (new Color(255, 232, 134), new Color(216, 174, 62), new Color(132, 96, 26), new Color(240, 246, 255), new Color(98, 224, 255), new Color(252, 212, 82), new Color(242, 212, 118)),
        HeroOutfitKind.Mage => (new Color(108, 148, 244), new Color(56, 84, 186), new Color(28, 44, 116), new Color(152, 52, 212), new Color(254, 218, 86), new Color(128, 236, 255), new Color(224, 230, 242)),
        HeroOutfitKind.Ranger => (new Color(112, 184, 86), new Color(62, 124, 52), new Color(34, 72, 28), new Color(124, 82, 44), new Color(230, 188, 92), new Color(168, 122, 68), new Color(96, 62, 34)),
        HeroOutfitKind.Rogue => (new Color(104, 108, 128), new Color(58, 62, 78), new Color(30, 32, 44), new Color(188, 34, 48), new Color(228, 236, 248), new Color(236, 182, 68), new Color(38, 38, 48)),
        HeroOutfitKind.Samurai => (new Color(226, 58, 66), new Color(162, 30, 40), new Color(94, 14, 24), new Color(34, 38, 54), new Color(254, 212, 82), new Color(238, 244, 255), new Color(28, 28, 36)),
        HeroOutfitKind.Necromancer => (new Color(92, 64, 132), new Color(52, 32, 84), new Color(26, 14, 48), new Color(36, 22, 52), new Color(196, 98, 255), new Color(128, 252, 198), new Color(186, 178, 206)),
        HeroOutfitKind.Bard => (new Color(72, 208, 192), new Color(38, 148, 142), new Color(20, 88, 88), new Color(208, 54, 124), new Color(254, 222, 92), new Color(255, 134, 192), new Color(172, 104, 46)),
        HeroOutfitKind.Druid => (new Color(102, 192, 96), new Color(56, 132, 60), new Color(30, 78, 34), new Color(138, 92, 48), new Color(164, 252, 132), new Color(228, 194, 104), new Color(84, 132, 54)),
        HeroOutfitKind.Monk => (new Color(248, 146, 52), new Color(204, 92, 24), new Color(132, 50, 14), new Color(248, 212, 74), new Color(255, 242, 152), new Color(226, 46, 46), new Color(34, 26, 22)),
        _ => (new Color(208, 222, 240), new Color(138, 156, 182), new Color(76, 88, 112), new Color(196, 38, 48), new Color(250, 210, 76), new Color(242, 248, 255), new Color(102, 68, 38))
    };

    private static void PaintDetailedHero64North(TibiaPixelCanvas c, HeroOutfitKind outfit, int f)
    {
        var bob = (f == 1 || f == 3) ? -2 : 0;
        var lLeg = f == 1 ? -4 : (f == 3 ? 2 : 0);
        var rLeg = f == 3 ? -4 : (f == 1 ? 2 : 0);
        var capeSway = f == 1 ? -3 : (f == 3 ? 3 : 0);
        var (aLit, aMid, aDark, cape, accent, trim, hair) = GetHeroPalette(outfit);
        var armorMat = GetHeroArmorMaterial(outfit);
        var leatherLit = new Color(144, 94, 54);
        var leatherMid = new Color(98, 60, 34);
        var leatherDark = new Color(56, 32, 20);
        var legDark = TibiaPixelCanvas.HueShiftShadow(aDark, 0.24f);
        var outline = new Color(20, 14, 24);

        // Arma levemente visível à direita do corpo visto de costas
        if (outfit is HeroOutfitKind.Mage or HeroOutfitKind.Druid or HeroOutfitKind.Necromancer)
        {
            c.FillTaperedCapsule(47, 50 + bob, 52, 16 + bob, 1.8f, 2.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
            c.FillCircleShaded(52, 14 + bob, 4.6f, Color.White, accent, aDark, PixelMaterial.Crystal);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.DrawMetallicBlade(48, 42 + bob, 55, 14 + bob, 2.2f, new Color(188, 204, 228), Color.White);
            c.DrawLine(45, 38 + bob, 53, 39 + bob, accent, 2);
        }

        // Botas e pernas vistas por trás
        c.FillTaperedCapsule(26, 44 + lLeg, 25, 53 + lLeg, 4.0f, 3.4f, aMid, aDark, legDark, armorMat);
        c.FillRectShaded(21, 52 + lLeg, 9, 8, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRect(21, 58 + lLeg, 9, 2, new Color(34, 20, 18));
        c.FillTaperedCapsule(38, 44 + rLeg, 39, 53 + rLeg, 4.0f, 3.4f, aMid, aDark, legDark, armorMat);
        c.FillRectShaded(34, 52 + rLeg, 9, 8, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRect(34, 58 + rLeg, 9, 2, new Color(34, 20, 18));

        // Braços laterais + Ombreiras vistas por trás
        c.FillTaperedCapsule(18, 30 + bob, 14, 40 + bob, 3.8f, 3.0f, aLit, aMid, aDark, armorMat);
        c.FillTaperedCapsule(46, 30 + bob, 50, 40 + bob, 3.8f, 3.0f, aLit, aMid, aDark, armorMat);
        c.FillEllipseShaded(20, 28 + bob, 6.5f, 4.8f, aLit, aMid, aDark, armorMat);
        c.FillEllipseShaded(44, 28 + bob, 6.5f, 4.8f, aLit, aMid, aDark, armorMat);

        // Capa drapeada em primeiro plano cobrindo as costas com ondas realistas e emblema
        c.FillDrapedCape(32, 26 + bob, 12, 16, 29, capeSway, cape, accent, foldCount: 4);

        if (outfit == HeroOutfitKind.Ranger)
        {
            c.FillTaperedCapsule(23, 27 + bob, 39, 43 + bob, 4.2f, 3.2f, leatherLit, leatherMid, leatherDark, PixelMaterial.Leather);
            c.DrawLine(20, 20 + bob, 24, 27 + bob, Color.White, 2);
            c.DrawLine(24, 19 + bob, 27, 27 + bob, new Color(230, 82, 72), 2);
        }
        else if (outfit == HeroOutfitKind.Bard)
        {
            c.FillEllipseShaded(32, 39 + bob, 7.2f, 8.6f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
            c.DrawLine(32, 31 + bob, 37, 17 + bob, leatherLit, 2);
            c.FillCircle(32, 40 + bob, 2.5f, leatherDark);
        }
        else
        {
            c.FillCircleShaded(32 + capeSway / 2, 38 + bob, 4.2f, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.40f), PixelMaterial.Gold);
        }

        // Cabeça vista por trás (sem rosto: cabelo / elmo / chapéu / capuz!)
        var hairLit = TibiaPixelCanvas.HueShiftHighlight(hair, 0.24f);
        var hairDark = TibiaPixelCanvas.HueShiftShadow(hair, 0.30f);
        c.ApplyCastShadowEllipse(32, 27 + bob, 8.5f, 3.2f, 0.34f);

        if (outfit == HeroOutfitKind.Mage)
        {
            c.FillCircleShaded(32, 19 + bob, 8.2f, hairLit, hair, hairDark, PixelMaterial.Fur);
            c.FillEllipseShaded(32, 13 + bob, 14.8f, 4.2f, aLit, aMid, aDark, PixelMaterial.Cloth);
            c.FillTriangleShaded(21, 12 + bob, 43, 12 + bob, 31, 1 + bob, aLit, aMid, aDark, PixelMaterial.Cloth);
            c.FillRectShaded(23, 11 + bob, 18, 2, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
        }
        else if (outfit is HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid)
        {
            c.FillEllipseShaded(32, 16 + bob, 11.2f, 10.2f, aLit, aMid, aDark, armorMat);
            c.DrawLine(25, 23 + bob, 39, 23 + bob, accent, 2);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.FillCircleShaded(32, 17 + bob, 9.6f, aLit, aMid, aDark, armorMat);
            c.FillRectShaded(30, 6 + bob, 4, 15, TibiaPixelCanvas.HueShiftHighlight(cape, 0.26f), cape, TibiaPixelCanvas.HueShiftShadow(cape, 0.34f), material: PixelMaterial.Fur);
            c.FillRectShaded(23, 22 + bob, 18, 4, aMid, aDark, legDark, material: armorMat);
        }
        else
        {
            c.FillCircleShaded(32, 18 + bob, 9.2f, hairLit, hair, hairDark, PixelMaterial.Fur);
            c.FillRectShaded(23, 13 + bob, 18, 3, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Cloth);
            if (outfit == HeroOutfitKind.Bard)
                c.FillTaperedCapsule(40, 12 + bob, 47, 4 + bob, 2.0f, 1.0f, Color.White, trim, TibiaPixelCanvas.HueShiftShadow(trim, 0.35f), PixelMaterial.Fur);
        }

        c.RefinePixelArtInRect(1, 1, HeroW - 2, HeroH - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    private static void PaintDetailedHero64Side(TibiaPixelCanvas c, HeroOutfitKind outfit, int f)
    {
        var bob = (f == 1 || f == 3) ? -2 : 0;
        var stride = f == 1 ? 6 : (f == 3 ? -6 : 0);
        var armSwing = f == 1 ? -4 : (f == 3 ? 4 : 0);
        var (aLit, aMid, aDark, cape, accent, trim, hair) = GetHeroPalette(outfit);
        var armorMat = GetHeroArmorMaterial(outfit);
        var skinLit = new Color(252, 218, 184);
        var skinMid = new Color(232, 182, 144);
        var skinDark = new Color(176, 122, 92);
        var leatherLit = new Color(144, 94, 54);
        var leatherMid = new Color(98, 60, 34);
        var leatherDark = new Color(56, 32, 20);
        var legDark = TibiaPixelCanvas.HueShiftShadow(aDark, 0.24f);
        var outline = new Color(20, 14, 24);

        // 1. Capa tremulando atrás (à esquerda)
        var sway = f == 1 ? -3 : (f == 3 ? 2 : 0);
        var capeLit = TibiaPixelCanvas.HueShiftHighlight(cape, 0.24f);
        var capeDark = TibiaPixelCanvas.HueShiftShadow(cape, 0.34f);
        c.FillTriangleShaded(28, 26 + bob, 11 + sway, 53 + bob, 26, 50 + bob, capeLit, cape, capeDark, PixelMaterial.Cloth);
        c.DrawLine(12 + sway, 52 + bob, 25, 49 + bob, accent, 2);

        // 2. Perna traseira (sombreada para profundidade 3/4)
        c.FillTaperedCapsule(31, 44 + bob, 31 - stride, 54, 4.0f, 3.3f, aDark, legDark, outline, armorMat);
        c.FillRectShaded(27 - stride, 53, 10, 6, leatherMid, leatherDark, new Color(34, 20, 18), material: PixelMaterial.Leather);

        // 3. Perna dianteira iluminada
        c.FillTaperedCapsule(33, 44 + bob, 33 + stride, 54, 4.2f, 3.5f, aLit, aMid, aDark, armorMat);
        c.FillRectShaded(29 + stride, 53, 11, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRect(30 + stride, 58, 11, 2, new Color(34, 20, 18));

        // 4. Torso em perfil 3/4 + Cinto com sombra projetada e fivela lateral
        c.FillTaperedTorso(32, 26 + bob, 8, 7, 19, aLit, aMid, aDark, armorMat);
        c.ApplyCastShadowRect(24, 42 + bob, 16, 3, 0.30f);
        c.FillRectShaded(23, 39 + bob, 18, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRectShaded(35, 38 + bob, 5, 5, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);

        // 5. Cabeça em perfil voltada para Leste
        c.ApplyCastShadowEllipse(32, 26 + bob, 7.0f, 2.8f, 0.34f);
        c.FillCircleShaded(33, 18 + bob, 8.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
        c.FillRect(40, 17 + bob, 3, 3, skinLit);
        c.FillRect(36, 16 + bob, 3, 3, Color.White);
        c.FillRect(37, 17 + bob, 2, 2, outfit == HeroOutfitKind.Necromancer ? new Color(212, 118, 255) : new Color(28, 34, 52));
        c.DrawLine(35, 14 + bob, 40, 15 + bob, TibiaPixelCanvas.HueShiftShadow(hair, 0.30f));

        var hairLit = TibiaPixelCanvas.HueShiftHighlight(hair, 0.24f);
        var hairDark = TibiaPixelCanvas.HueShiftShadow(hair, 0.30f);
        if (outfit == HeroOutfitKind.Mage)
        {
            c.FillEllipseShaded(33, 12 + bob, 14.5f, 3.8f, aLit, aMid, aDark, PixelMaterial.Cloth);
            c.FillTriangleShaded(23, 11 + bob, 42, 11 + bob, 26, 1 + bob, aLit, aMid, aDark, PixelMaterial.Cloth);
            c.FillRectShaded(25, 10 + bob, 15, 2, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.FillCircleShaded(32, 16 + bob, 9.2f, aLit, aMid, aDark, armorMat);
            c.FillRect(35, 15 + bob, 7, 3, new Color(22, 24, 36));
            c.FillTriangleShaded(25, 9 + bob, 34, 7 + bob, 18, 4 + bob, capeLit, cape, capeDark, PixelMaterial.Fur);
        }
        else if (outfit is HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid)
        {
            c.FillEllipseShaded(31, 16 + bob, 10.6f, 9.5f, aLit, aMid, aDark, armorMat);
            c.FillEllipse(36, 18 + bob, 5.2f, 5.4f, outfit == HeroOutfitKind.Necromancer ? new Color(24, 14, 40) : skinMid);
            c.FillRect(37, 17 + bob, 2, 2, outfit == HeroOutfitKind.Necromancer ? new Color(212, 118, 255) : new Color(28, 34, 52));
        }
        else
        {
            c.FillEllipseShaded(29, 14 + bob, 9f, 6f, hairLit, hair, hairDark, PixelMaterial.Fur);
            c.FillRect(24, 13 + bob, 16, 2, accent);
        }

        // 6. Braço dianteiro + Arma metálica esculpida apontando para Leste
        c.FillEllipseShaded(31, 29 + bob, 6.2f, 4.6f, aLit, aMid, aDark, armorMat);
        c.FillTaperedCapsule(32, 31 + bob, 40 + armSwing / 2, 38 + bob, 3.6f, 3.0f, aLit, aMid, aDark, armorMat);
        c.FillCircleShaded(41 + armSwing / 2, 38 + bob, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);

        if (outfit is HeroOutfitKind.Mage or HeroOutfitKind.Druid or HeroOutfitKind.Necromancer)
        {
            c.FillTaperedCapsule(42 + armSwing / 2, 46 + bob, 51 + armSwing / 2, 16 + bob, 1.8f, 2.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
            c.FillCircleShaded(51 + armSwing / 2, 14 + bob, 4.8f, Color.White, accent, aDark, PixelMaterial.Crystal);
        }
        else if (outfit == HeroOutfitKind.Ranger)
        {
            c.FillTaperedCapsule(43 + armSwing / 2, 24 + bob, 48 + armSwing / 2, 36 + bob, 1.8f, 2.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
            c.FillTaperedCapsule(48 + armSwing / 2, 36 + bob, 43 + armSwing / 2, 48 + bob, 2.0f, 1.8f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
            c.DrawLine(43 + armSwing / 2, 24 + bob, 43 + armSwing / 2, 48 + bob, new Color(238, 232, 214), 1);
        }
        else
        {
            c.DrawMetallicBlade(41 + armSwing / 2, 38 + bob, 57 + armSwing / 2, 21 + bob, 2.2f, new Color(188, 204, 228), Color.White);
            c.DrawLine(39 + armSwing / 2, 34 + bob, 46 + armSwing / 2, 41 + bob, accent, 3);
        }

        c.RefinePixelArtInRect(1, 1, HeroW - 2, HeroH - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 2. NPCs DEDICADOS 64×64 — NORTE (COSTAS) & PERFIL 3/4
    // =========================================================================
    private TibiaPixelCanvas BuildNpcsDirectionalAtlas(FacingDirection dir)
    {
        var roles = Enum.GetValues<NpcRole>();
        var atlas = new TibiaPixelCanvas(Frames * HeroW, roles.Length * HeroH);
        for (var row = 0; row < roles.Length; row++)
        {
            var role = roles[row];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(HeroW, HeroH);
                PaintDedicatedNpcDirectional64(cell, role, dir, f);
                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
    }

    private static void PaintDedicatedNpcDirectional64(TibiaPixelCanvas c, NpcRole role, FacingDirection dir, int f)
    {
        if (TryPaintOtspNpc(c, role, dir, f))
            return;

        var bob = (f == 1 || f == 3) ? -2 : 0;
        var stride = f == 1 ? 5 : (f == 3 ? -5 : 0);
        var sway = f == 1 ? -2 : (f == 3 ? 2 : 0);
        var outline = new Color(20, 14, 24);
        var skinLit = new Color(252, 218, 184);
        var skinMid = new Color(232, 182, 144);
        var skinDark = new Color(176, 122, 92);
        var leatherLit = new Color(148, 96, 56);
        var leatherMid = new Color(100, 62, 34);
        var leatherDark = new Color(56, 32, 20);
        var goldLit = new Color(255, 236, 138);
        var goldMid = new Color(224, 174, 52);
        var goldDark = new Color(138, 94, 24);

        var (tLit, tMid, tDark, mat) = role switch
        {
            NpcRole.Merchant => (new Color(196, 64, 92), new Color(142, 34, 62), new Color(82, 18, 38), PixelMaterial.Cloth),
            NpcRole.Blacksmith => (new Color(148, 96, 56), new Color(100, 62, 34), new Color(56, 32, 20), PixelMaterial.Leather),
            NpcRole.GuardCaptain => (new Color(222, 234, 250), new Color(148, 164, 192), new Color(78, 90, 118), PixelMaterial.Metal),
            NpcRole.QuestGuide => (new Color(96, 134, 224), new Color(52, 76, 164), new Color(26, 38, 96), PixelMaterial.Cloth),
            _ => (new Color(116, 168, 86), new Color(68, 114, 52), new Color(36, 66, 30), PixelMaterial.Cloth)
        };

        if (dir == FacingDirection.North)
        {
            var lLeg = f == 1 ? -3 : (f == 3 ? 2 : 0);
            var rLeg = f == 3 ? -3 : (f == 1 ? 2 : 0);
            c.FillRectShaded(23, 45 + lLeg, 7, 10, tMid, tDark, outline, material: mat);
            c.FillRectShaded(34, 45 + rLeg, 7, 10, tMid, tDark, outline, material: mat);
            c.FillRectShaded(21, 53 + lLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
            c.FillRectShaded(34, 53 + rLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

            c.FillTaperedTorso(32, 26 + bob, 12, 12, 22, tLit, tMid, tDark, mat);
            c.FillTaperedCapsule(20, 30 + bob, 14, 40 + bob, 3.8f, 3.2f, tLit, tMid, tDark, mat);
            c.FillTaperedCapsule(44, 30 + bob, 50, 40 + bob, 3.8f, 3.2f, tLit, tMid, tDark, mat);

            if (role == NpcRole.Merchant)
            {
                // Mochila volumosa nas costas do mercador com pergaminhos e ouro
                c.FillRectShaded(20, 26 + bob, 24, 18, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(22, 24 + bob, 20, 4, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);
                c.FillEllipseShaded(32, 15 + bob, 11.5f, 7.5f, tLit, tMid, tDark, PixelMaterial.Cloth);
            }
            else if (role == NpcRole.GuardCaptain)
            {
                c.FillDrapedCape(32, 26 + bob, 12, 15, 29, sway, new Color(204, 38, 52), goldMid, 3);
                c.FillCircleShaded(32, 17 + bob, 9.2f, tLit, tMid, tDark, PixelMaterial.Metal);
                c.FillRectShaded(30, 6 + bob, 4, 14, new Color(242, 92, 102), new Color(204, 38, 52), new Color(116, 18, 30), material: PixelMaterial.Fur);
            }
            else if (role == NpcRole.QuestGuide)
            {
                c.FillDrapedCape(32, 26 + bob, 11, 15, 30, sway, tDark, goldMid, 3);
                c.FillEllipseShaded(32, 16 + bob, 11.2f, 9.8f, tLit, tMid, tDark, PixelMaterial.Cloth);
            }
            else if (role == NpcRole.Blacksmith)
            {
                c.DrawLine(24, 28 + bob, 40, 42 + bob, leatherDark, 2);
                c.DrawLine(40, 28 + bob, 24, 42 + bob, leatherDark, 2);
                c.FillCircleShaded(32, 17 + bob, 8.6f, new Color(156, 92, 48), new Color(108, 60, 30), new Color(62, 32, 18), PixelMaterial.Fur);
                c.FillRectShaded(23, 10 + bob, 18, 5, new Color(224, 68, 62), new Color(168, 36, 36), new Color(98, 18, 24), material: PixelMaterial.Cloth);
            }
            else
            {
                c.DrawLine(23, 40 + bob, 41, 40 + bob, new Color(242, 236, 218), 2);
                c.FillCircleShaded(32, 17 + bob, 8.6f, new Color(156, 102, 58), new Color(108, 66, 36), new Color(62, 36, 20), PixelMaterial.Fur);
            }
        }
        else
        {
            // Perfil 3/4 voltado para Leste
            c.FillTaperedCapsule(31, 45 + bob, 31 - stride, 54, 3.8f, 3.2f, tDark, outline, outline, mat);
            c.FillRectShaded(27 - stride, 53, 10, 6, leatherMid, leatherDark, outline, material: PixelMaterial.Leather);
            c.FillTaperedCapsule(33, 45 + bob, 33 + stride, 54, 4.0f, 3.4f, tLit, tMid, tDark, mat);
            c.FillRectShaded(29 + stride, 53, 11, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

            if (role == NpcRole.Merchant)
                c.FillRectShaded(16, 26 + bob, 10, 16, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
            else if (role is NpcRole.GuardCaptain or NpcRole.QuestGuide)
                c.FillTriangleShaded(28, 26 + bob, 13 + sway, 53 + bob, 26, 50 + bob, tLit, role == NpcRole.GuardCaptain ? new Color(204, 38, 52) : tMid, tDark, PixelMaterial.Cloth);

            c.FillTaperedTorso(32, 26 + bob, 8, 8, 20, tLit, tMid, tDark, mat);
            c.FillCircleShaded(33, 18 + bob, 8.4f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
            c.FillRect(40, 17 + bob, 3, 3, skinLit);
            c.FillRect(36, 16 + bob, 3, 2, Color.White);
            c.SetPixel(37, 17 + bob, new Color(28, 34, 48));

            if (role == NpcRole.GuardCaptain)
            {
                c.FillCircleShaded(32, 16 + bob, 9.0f, tLit, tMid, tDark, PixelMaterial.Metal);
                c.FillTaperedCapsule(42, 54 + bob, 46, 10 + bob, 1.6f, 1.6f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.FillTriangleShaded(46, 12 + bob, 55, 17 + bob, 46, 24 + bob, Color.White, tLit, tDark, PixelMaterial.Metal);
            }
            else if (role == NpcRole.Blacksmith)
            {
                c.FillRectShaded(24, 10 + bob, 17, 4, new Color(224, 68, 62), new Color(168, 36, 36), new Color(98, 18, 24), material: PixelMaterial.Cloth);
                c.FillTaperedCapsule(40, 42 + bob, 49, 20 + bob, 1.8f, 1.8f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.FillRectShaded(44, 15 + bob, 12, 7, new Color(198, 208, 224), new Color(128, 138, 156), new Color(68, 74, 92), material: PixelMaterial.Metal);
            }
            else if (role == NpcRole.QuestGuide)
            {
                c.FillEllipseShaded(31, 16 + bob, 10.6f, 9.5f, tLit, tMid, tDark, PixelMaterial.Cloth);
                c.FillCircle(49, 41 + bob, 6.5f, new Color(255, 226, 98, 85));
                c.FillRectShaded(46, 37 + bob, 6, 8, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);
            }
            else if (role == NpcRole.Merchant)
            {
                c.FillEllipseShaded(32, 11 + bob, 11.5f, 4.5f, tLit, tMid, tDark, PixelMaterial.Cloth);
                c.FillCircleShaded(46, 42 + bob, 4.8f, goldLit, goldMid, goldDark, PixelMaterial.Gold);
            }
            else
            {
                c.FillEllipseShaded(29, 13 + bob, 8.8f, 5.5f, new Color(156, 102, 58), new Color(108, 66, 36), new Color(62, 36, 20), PixelMaterial.Fur);
                c.FillRectShaded(44, 33 + bob, 7, 8, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Wood);
                c.FillEllipse(47, 32 + bob, 4.0f, 2.2f, Color.White);
            }
        }

        c.RefinePixelArtInRect(1, 1, HeroW - 2, HeroH - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 3. MONSTROS 64×64 & GIGANTES 96×96 — NORTE (COSTAS) & PERFIL 3/4
    // =========================================================================
    private TibiaPixelCanvas BuildMonstersDirectionalAtlas(FacingDirection dir)
    {
        var kinds = Enum.GetValues<MonsterSpriteKind>();
        var atlas = new TibiaPixelCanvas(Frames * MonsterSize, kinds.Length * MonsterSize);
        for (var row = 0; row < kinds.Length; row++)
        {
            var kind = kinds[row];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(MonsterSize, MonsterSize);
                PaintMonsterDirectional(cell, kind, dir, f);
                atlas.BlitFrom(cell, f * MonsterSize, row * MonsterSize);
            }
        }
        return atlas;
    }

    private TibiaPixelCanvas BuildLargeMonstersDirectionalAtlas(FacingDirection dir)
    {
        var atlas = new TibiaPixelCanvas(Frames * LargeMonsterSize, LargeKinds.Length * LargeMonsterSize);
        for (var row = 0; row < LargeKinds.Length; row++)
        {
            var kind = LargeKinds[row];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(LargeMonsterSize, LargeMonsterSize);
                PaintMonsterDirectional(cell, kind, dir, f);
                atlas.BlitFrom(cell, f * LargeMonsterSize, row * LargeMonsterSize);
            }
        }
        return atlas;
    }

    private static PixelMaterial GetMonsterMaterial(MonsterSpriteKind kind) => kind switch
    {
        MonsterSpriteKind.SlimeGreen or MonsterSpriteKind.SlimeSnow or MonsterSpriteKind.SlimeMagma or
        MonsterSpriteKind.SlimeMushroom or MonsterSpriteKind.SlimeCrystal or MonsterSpriteKind.SlimeSakura => PixelMaterial.Slime,
        MonsterSpriteKind.Dragon or MonsterSpriteKind.Hydra or MonsterSpriteKind.Serpent => PixelMaterial.Scale,
        MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost or MonsterSpriteKind.Lion or MonsterSpriteKind.Kitsune or
        MonsterSpriteKind.Yeti or MonsterSpriteKind.Peaceful => PixelMaterial.Fur,
        MonsterSpriteKind.Skeleton => PixelMaterial.Bone,
        MonsterSpriteKind.Knight or MonsterSpriteKind.Samurai or MonsterSpriteKind.DungeonBoss or MonsterSpriteKind.RaidBoss => PixelMaterial.Metal,
        MonsterSpriteKind.Golem or MonsterSpriteKind.Gargoyle => PixelMaterial.Stone,
        MonsterSpriteKind.Ent => PixelMaterial.Wood,
        MonsterSpriteKind.Elemental or MonsterSpriteKind.Cosmic => PixelMaterial.Crystal,
        _ => PixelMaterial.Leather
    };

    private void PaintMonsterDirectional(TibiaPixelCanvas c, MonsterSpriteKind kind, FacingDirection dir, int f)
    {
        if (TryPaintOtspMonster(c, kind, dir, f))
            return;
        if (TryPaintPngMonster(c, kind, dir, f))
            return;
        if (TryPaintTibiaPixelMonster(c, kind, dir, f))
            return;

        PaintDetailedMonster(c, kind, f);

        var sc = c.Width / 64f;
        int S(float v) => (int)MathF.Round(v * sc);
        float F(float v) => v * sc;
        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var stride = S(f == 1 ? 3f : (f == 3 ? -3f : 0f));
        var mat = GetMonsterMaterial(kind);

        var centerCol = c.GetPixel(S(32), S(34));
        if (centerCol.A < 120) centerCol = new Color(116, 108, 122);
        var bodyLit = TibiaPixelCanvas.HueShiftHighlight(centerCol, 0.26f);
        var bodyMid = centerCol;
        var bodyDark = TibiaPixelCanvas.HueShiftShadow(centerCol, 0.34f);
        var outline = new Color(20, 14, 24);

        if (dir == FacingDirection.North)
        {
            if (mat == PixelMaterial.Slime)
            {
                c.FillEllipseShaded(F(32), F(38) + bob, F(18.5f), F(13.5f), bodyLit, bodyMid, bodyDark, PixelMaterial.Slime);
                c.FillEllipse(F(26), F(32) + bob, F(5.5f), F(2.8f), new Color(255, 255, 255, 185));
            }
            else if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Phoenix or MonsterSpriteKind.Demon or
                     MonsterSpriteKind.Hydra or MonsterSpriteKind.RaidBoss or MonsterSpriteKind.DungeonBoss)
            {
                c.FillEllipseShaded(F(32), F(26) + bob, F(12.2f), F(13.5f), bodyLit, bodyMid, bodyDark, mat);
                for (var sy = 14; sy <= 42; sy += 6)
                    c.FillTriangleShaded(F(29), F(sy) + bob, F(35), F(sy) + bob, F(32), F(sy - 4.5f) + bob, Color.White, bodyLit, bodyDark, PixelMaterial.Bone);
                c.FillTaperedCapsule(F(32), F(45) + bob, F(32 + stride * 2), F(58), F(3.8f), F(1.8f), bodyLit, bodyMid, bodyDark, mat);
            }
            else
            {
                c.FillCircleShaded(F(32), F(20) + bob, F(9.0f), bodyLit, bodyMid, bodyDark, mat);
                c.FillTaperedTorso(S(32), S(27) + bob, S(9), S(8), S(17), bodyLit, bodyMid, bodyDark, mat);
                c.DrawCreaseLine(S(32), S(26) + bob, S(32), S(44) + bob, 0.34f);
                if (mat == PixelMaterial.Fur)
                    c.FillTaperedCapsule(F(32), F(44) + bob, F(32 + stride * 2), F(56), F(3.4f), F(1.8f), bodyLit, bodyMid, bodyDark, PixelMaterial.Fur);
            }
            c.RefinePixelArtInRect(1, 1, c.Width - 2, c.Height - 2, applyInternalAA: true);
            c.AddSelectiveOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);
        }
        else if (dir is FacingDirection.East or FacingDirection.West)
        {
            var shifted = new TibiaPixelCanvas(c.Width, c.Height);
            for (var y = 0; y < c.Height; y++)
            {
                var shear = (int)MathF.Round(((c.Height * 0.5f - y) / c.Height) * S(3.5f));
                for (var x = 0; x < c.Width; x++)
                {
                    var px = c.GetPixel(x, y);
                    if (px.A > 0)
                        shifted.SetPixel(x + shear + S(2f), y, px);
                }
            }
            Array.Copy(shifted.Pixels, c.Pixels, c.Pixels.Length);

            if (kind is MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost or MonsterSpriteKind.Lion or
                MonsterSpriteKind.Kitsune or MonsterSpriteKind.Dragon or MonsterSpriteKind.Serpent or MonsterSpriteKind.FireBeast)
            {
                c.FillTaperedCapsule(F(19), F(40) + bob, F(7), F(34 + stride), F(3.4f), F(1.6f), bodyLit, bodyMid, bodyDark, mat);
                c.FillEllipseShaded(F(45), F(24) + bob, F(7.8f), F(5.2f), bodyLit, bodyMid, bodyDark, mat);
                c.FillCircle(F(45), F(22) + bob, F(1.8f), new Color(255, 224, 92));
                c.SetPixel(S(46), S(22) + bob, new Color(24, 14, 18));
            }
            c.RefinePixelArtInRect(1, 1, c.Width - 2, c.Height - 2, applyInternalAA: true);
            c.AddSelectiveOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);

            if (dir == FacingDirection.West)
            {
                var mirrored = new TibiaPixelCanvas(c.Width, c.Height);
                for (var y = 0; y < c.Height; y++)
                {
                    for (var x = 0; x < c.Width; x++)
                        mirrored.SetPixel(c.Width - 1 - x, y, c.GetPixel(x, y));
                }
                Array.Copy(mirrored.Pixels, c.Pixels, c.Pixels.Length);
            }
        }
    }
}
