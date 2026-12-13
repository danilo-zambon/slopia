using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sprites 4-direcionais (Sul, Norte, Leste, Oeste) em alta definição 64×64 / 96×96 estilo Tibia 3/4:
/// - Norte (costas): capa esvoaçante completa com dobras e barra dourada, aljava/espada nas costas, nuca/elmo/chapéu vistos por trás!
/// - Leste / Oeste (perfil 3/4): silhueta lateral autêntica com cabeça de perfil, nariz/olho/crista, arma à frente, escudo/capa atrás e passada horizontal!
/// - Monstros & Chefes 64×64 / 96×96: costas (espinhos dorsais, asas, cauda, carapaça) e perfil lateral (focinho, garras, asas e cauda em movimento)!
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
            FacingDirection.West => (HeroesSideTexture, rect, SpriteEffects.FlipHorizontally),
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
            FacingDirection.West => (NpcsSideTexture, rect, SpriteEffects.FlipHorizontally),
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
                       _largeMonsterRows.TryGetValue(kind, out var largeRow);

        if (useLarge)
        {
            var r = new Rectangle(col * LargeMonsterSize, _largeMonsterRows[kind] * LargeMonsterSize, LargeMonsterSize, LargeMonsterSize);
            return direction switch
            {
                FacingDirection.North => (LargeMonstersNorthTexture, r, SpriteEffects.None),
                FacingDirection.East => (LargeMonstersSideTexture, r, SpriteEffects.None),
                FacingDirection.West => (LargeMonstersSideTexture, r, SpriteEffects.FlipHorizontally),
                _ => (LargeMonstersTexture, r, SpriteEffects.None)
            };
        }

        var rect = GetMonsterRect(kind, frame);
        return direction switch
        {
            FacingDirection.North => (MonstersNorthTexture, rect, SpriteEffects.None),
            FacingDirection.East => (MonstersSideTexture, rect, SpriteEffects.None),
            FacingDirection.West => (MonstersSideTexture, rect, SpriteEffects.FlipHorizontally),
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
                if (dir == FacingDirection.North)
                    PaintDetailedHero64North(cell, outfit, f);
                else
                    PaintDetailedHero64Side(cell, outfit, f);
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
        var capeSway = f == 1 ? -2 : (f == 3 ? 2 : 0);
        var (aLit, aMid, aDark, cape, accent, trim, hair) = GetHeroPalette(outfit);
        var leatherLit = new Color(134, 88, 52);
        var leatherMid = new Color(96, 62, 34);
        var leatherDark = new Color(58, 36, 18);
        var outline = new Color(18, 14, 20);

        // Arma levemente visível à direita/esquerda do corpo de costas
        if (outfit is HeroOutfitKind.Mage or HeroOutfitKind.Druid or HeroOutfitKind.Necromancer)
        {
            c.DrawLine(47, 50 + bob, 52, 16 + bob, leatherMid, 3);
            c.FillCircleShaded(52, 14 + bob, 4.5f, trim, accent, aDark);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.DrawLine(48, 42 + bob, 54, 15 + bob, new Color(224, 234, 248), 3);
            c.DrawLine(45, 38 + bob, 53, 39 + bob, accent, 2);
        }

        // Botas e pernas vistas por trás (calcanhares articulados!)
        c.FillRectShaded(22, 44 + lLeg, 8, 10, aMid, aDark, TibiaPixelCanvas.AdjustBrightness(aDark, -18));
        c.FillRectShaded(21, 52 + lLeg, 9, 8, leatherLit, leatherMid, leatherDark);
        c.FillRect(21, 58 + lLeg, 9, 2, new Color(36, 22, 14));
        c.FillRectShaded(34, 44 + rLeg, 8, 10, aMid, aDark, TibiaPixelCanvas.AdjustBrightness(aDark, -18));
        c.FillRectShaded(34, 52 + rLeg, 9, 8, leatherLit, leatherMid, leatherDark);
        c.FillRect(34, 58 + rLeg, 9, 2, new Color(36, 22, 14));

        // Braços laterais + Ombreiras vistas por trás
        c.FillCapsuleShaded(18, 30 + bob, 14, 40 + bob, 3.6f, aLit, aMid, aDark);
        c.FillCapsuleShaded(46, 30 + bob, 50, 40 + bob, 3.6f, aLit, aMid, aDark);
        c.FillEllipseShaded(20, 28 + bob, 6.5f, 5.0f, aLit, aMid, aDark);
        c.FillEllipseShaded(44, 28 + bob, 6.5f, 5.0f, aLit, aMid, aDark);

        // Capa completa em primeiro plano cobrindo as costas com dobras realistas e emblema!
        var capeLit = TibiaPixelCanvas.AdjustBrightness(cape, 28);
        var capeDark = TibiaPixelCanvas.AdjustBrightness(cape, -34);
        c.FillTriangle(20, 26 + bob, 44, 26 + bob, 49 + capeSway, 55 + bob, capeDark);
        c.FillTriangle(20, 26 + bob, 44, 26 + bob, 15 + capeSway, 55 + bob, cape);
        c.FillRectShaded(19 + capeSway / 2, 27 + bob, 26, 26, capeLit, cape, capeDark, ditherSeed: 13);
        c.DrawLine(25 + capeSway / 2, 29 + bob, 22 + capeSway, 53 + bob, capeDark, 2);
        c.DrawLine(32 + capeSway / 2, 29 + bob, 32 + capeSway, 53 + bob, capeLit, 1);
        c.DrawLine(39 + capeSway / 2, 29 + bob, 41 + capeSway, 53 + bob, capeDark, 2);
        c.DrawLine(17 + capeSway, 52 + bob, 47 + capeSway, 52 + bob, accent, 2);
        // Emblema / Aljava / Alaúde nas costas!
        if (outfit == HeroOutfitKind.Ranger)
        {
            c.FillCapsuleShaded(23, 27 + bob, 39, 43 + bob, 4.0f, leatherLit, leatherMid, leatherDark);
            c.DrawLine(20, 20 + bob, 24, 27 + bob, Color.White, 2);
            c.DrawLine(24, 19 + bob, 27, 27 + bob, new Color(230, 82, 72), 2);
        }
        else if (outfit == HeroOutfitKind.Bard)
        {
            c.FillEllipseShaded(32, 39 + bob, 7f, 8.5f, leatherLit, leatherMid, leatherDark);
            c.DrawLine(32, 31 + bob, 37, 17 + bob, leatherLit, 2);
            c.FillCircle(32, 40 + bob, 2.5f, leatherDark);
        }
        else
        {
            c.FillCircle(32 + capeSway / 2, 38 + bob, 4.2f, accent);
            c.FillCircle(32 + capeSway / 2, 38 + bob, 2.0f, trim);
        }

        // Cabeça vista por trás (sem rosto: cabelo / elmo / chapéu / capuz!)
        var hairLit = TibiaPixelCanvas.AdjustBrightness(hair, 22);
        var hairDark = TibiaPixelCanvas.AdjustBrightness(hair, -26);
        if (outfit == HeroOutfitKind.Mage)
        {
            c.FillCircleShaded(32, 19 + bob, 8.2f, hairLit, hair, hairDark);
            c.FillEllipseShaded(32, 13 + bob, 14.5f, 4.2f, aLit, aMid, aDark);
            c.FillTriangle(21, 12 + bob, 43, 12 + bob, 31, 1 + bob, aMid);
            c.FillTriangle(21, 12 + bob, 32, 12 + bob, 31, 2 + bob, aLit);
            c.FillRect(23, 11 + bob, 18, 2, accent);
        }
        else if (outfit is HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid)
        {
            c.FillEllipseShaded(32, 16 + bob, 11.2f, 10.2f, aLit, aMid, aDark);
            c.DrawLine(26, 23 + bob, 38, 23 + bob, accent, 2);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.FillCircleShaded(32, 17 + bob, 9.6f, aLit, aMid, aDark);
            c.FillRect(30, 6 + bob, 4, 15, cape); // Pluma vista de trás!
            c.FillRect(23, 22 + bob, 18, 4, aDark);
        }
        else
        {
            c.FillCircleShaded(32, 18 + bob, 9.2f, hairLit, hair, hairDark);
            c.FillRect(23, 13 + bob, 18, 3, accent);
            if (outfit == HeroOutfitKind.Bard)
                c.DrawLine(40, 12 + bob, 46, 5 + bob, new Color(255, 112, 188), 2);
        }

        c.AddOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    private static void PaintDetailedHero64Side(TibiaPixelCanvas c, HeroOutfitKind outfit, int f)
    {
        // Perfil 3/4 voltado para LESTE (direita) — espelhado automaticamente para OESTE!
        var bob = (f == 1 || f == 3) ? -2 : 0;
        var stride = f == 1 ? 6 : (f == 3 ? -6 : 0);
        var armSwing = f == 1 ? -4 : (f == 3 ? 4 : 0);
        var (aLit, aMid, aDark, cape, accent, trim, hair) = GetHeroPalette(outfit);
        var skinLit = new Color(252, 216, 182);
        var skinMid = new Color(234, 186, 148);
        var skinDark = new Color(184, 132, 98);
        var leatherLit = new Color(134, 88, 52);
        var leatherMid = new Color(96, 62, 34);
        var leatherDark = new Color(58, 36, 18);
        var outline = new Color(18, 14, 20);

        // 1. Capa tremulando ATRÁS (à esquerda!)
        var capeLit = TibiaPixelCanvas.AdjustBrightness(cape, 28);
        var capeDark = TibiaPixelCanvas.AdjustBrightness(cape, -34);
        var sway = f == 1 ? -3 : (f == 3 ? 2 : 0);
        c.FillTriangle(27, 27 + bob, 12 + sway, 52 + bob, 26, 50 + bob, capeDark);
        c.FillTriangle(29, 27 + bob, 15 + sway, 49 + bob, 27, 46 + bob, cape);
        c.DrawLine(13 + sway, 51 + bob, 25, 49 + bob, accent, 2);

        // 2. Perna traseira (passada horizontal real!)
        c.FillCapsuleShaded(31, 44 + bob, 31 - stride, 54, 4.0f, aDark, TibiaPixelCanvas.AdjustBrightness(aDark, -18), outline);
        c.FillRectShaded(27 - stride, 53, 10, 6, leatherMid, leatherDark, new Color(36, 22, 14));

        // 3. Perna dianteira (passada à frente!)
        c.FillCapsuleShaded(33, 44 + bob, 33 + stride, 54, 4.2f, aLit, aMid, aDark);
        c.FillRectShaded(29 + stride, 53, 11, 6, leatherLit, leatherMid, leatherDark);
        c.FillRect(30 + stride, 58, 11, 2, new Color(36, 22, 14));

        // 4. Torso em perfil 3/4 + Cinto com fivela lateral
        c.FillRectShaded(24, 27 + bob, 16, 18, aLit, aMid, aDark, ditherSeed: 29);
        c.FillRectShaded(23, 40 + bob, 18, 4, leatherLit, leatherMid, leatherDark);
        c.FillRect(35, 39 + bob, 5, 5, accent);

        // 5. Cabeça em perfil voltada para a direita (nariz, olho, sobrancelha e queixo!)
        c.FillCircleShaded(33, 18 + bob, 8.6f, skinLit, skinMid, skinDark);
        c.FillRect(40, 17 + bob, 3, 3, skinLit); // Nariz de perfil!
        c.FillRect(36, 16 + bob, 3, 3, Color.White);
        c.FillRect(37, 17 + bob, 2, 2, outfit == HeroOutfitKind.Necromancer ? new Color(204, 112, 255) : new Color(26, 32, 46));
        c.DrawLine(35, 14 + bob, 40, 15 + bob, TibiaPixelCanvas.AdjustBrightness(hair, -20));

        // Cabelo / Elmo / Chapéu de perfil
        var hairLit = TibiaPixelCanvas.AdjustBrightness(hair, 22);
        var hairDark = TibiaPixelCanvas.AdjustBrightness(hair, -26);
        if (outfit == HeroOutfitKind.Mage)
        {
            c.FillEllipseShaded(33, 12 + bob, 14.5f, 3.8f, aLit, aMid, aDark);
            c.FillTriangle(23, 11 + bob, 42, 11 + bob, 26, 1 + bob, aMid);
            c.FillTriangle(24, 11 + bob, 34, 11 + bob, 27, 2 + bob, aLit);
            c.FillRect(25, 10 + bob, 15, 2, accent);
        }
        else if (outfit is HeroOutfitKind.Knight or HeroOutfitKind.Paladin or HeroOutfitKind.Samurai)
        {
            c.FillCircleShaded(32, 16 + bob, 9.2f, aLit, aMid, aDark);
            c.FillRect(35, 15 + bob, 7, 3, new Color(28, 32, 44)); // Visor lateral!
            c.FillTriangle(25, 9 + bob, 34, 7 + bob, 19, 4 + bob, cape); // Pluma para trás!
        }
        else if (outfit is HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid)
        {
            c.FillEllipseShaded(31, 16 + bob, 10.5f, 9.5f, aLit, aMid, aDark);
            c.FillEllipse(36, 18 + bob, 5.2f, 5.4f, outfit == HeroOutfitKind.Necromancer ? new Color(28, 16, 42) : skinMid);
            c.FillRect(37, 17 + bob, 2, 2, outfit == HeroOutfitKind.Necromancer ? new Color(204, 112, 255) : new Color(26, 32, 46));
        }
        else
        {
            c.FillEllipseShaded(29, 14 + bob, 9f, 6f, hairLit, hair, hairDark);
            c.FillRect(24, 13 + bob, 16, 2, accent);
        }

        // 6. Braço dianteiro + Arma estendida à frente (Leste!)
        c.FillEllipseShaded(31, 29 + bob, 6.2f, 4.8f, aLit, aMid, aDark);
        c.FillCapsuleShaded(32, 31 + bob, 40 + armSwing / 2, 38 + bob, 3.5f, aLit, aMid, aDark);
        c.FillCircleShaded(41 + armSwing / 2, 38 + bob, 3.0f, skinLit, skinMid, skinDark);

        if (outfit is HeroOutfitKind.Mage or HeroOutfitKind.Druid or HeroOutfitKind.Necromancer)
        {
            c.DrawLine(42 + armSwing / 2, 46 + bob, 51 + armSwing / 2, 16 + bob, leatherLit, 3);
            c.FillCircleShaded(51 + armSwing / 2, 14 + bob, 4.8f, trim, accent, aDark);
        }
        else if (outfit == HeroOutfitKind.Ranger)
        {
            c.DrawLine(43 + armSwing / 2, 24 + bob, 48 + armSwing / 2, 36 + bob, leatherLit, 3);
            c.DrawLine(48 + armSwing / 2, 36 + bob, 43 + armSwing / 2, 48 + bob, leatherLit, 3);
            c.DrawLine(43 + armSwing / 2, 24 + bob, 43 + armSwing / 2, 48 + bob, new Color(230, 230, 214), 1);
        }
        else
        {
            // Espada/Lâmina apontando adiante!
            c.DrawLine(41 + armSwing / 2, 38 + bob, 56 + armSwing / 2, 22 + bob, new Color(224, 234, 248), 4);
            c.DrawLine(42 + armSwing / 2, 37 + bob, 56 + armSwing / 2, 22 + bob, Color.White, 1);
            c.DrawLine(39 + armSwing / 2, 34 + bob, 46 + armSwing / 2, 41 + bob, accent, 3);
        }

        c.AddOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 2. NPCs 64×64 — NORTE (COSTAS) & PERFIL 3/4
    // =========================================================================
    private TibiaPixelCanvas BuildNpcsDirectionalAtlas(FacingDirection dir)
    {
        var roles = Enum.GetValues<NpcRole>();
        var atlas = new TibiaPixelCanvas(Frames * HeroW, roles.Length * HeroH);
        for (var row = 0; row < roles.Length; row++)
        {
            var role = roles[row];
            var mappedOutfit = role switch
            {
                NpcRole.Merchant => HeroOutfitKind.Bard,
                NpcRole.Blacksmith => HeroOutfitKind.Monk,
                NpcRole.GuardCaptain => HeroOutfitKind.Paladin,
                NpcRole.QuestGuide => HeroOutfitKind.Mage,
                _ => HeroOutfitKind.Ranger
            };
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(HeroW, HeroH);
                if (dir == FacingDirection.North)
                    PaintDetailedHero64North(cell, mappedOutfit, f);
                else
                    PaintDetailedHero64Side(cell, mappedOutfit, f);
                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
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

    private static void PaintMonsterDirectional(TibiaPixelCanvas c, MonsterSpriteKind kind, FacingDirection dir, int f)
    {
        // Reutiliza a pintura detalhada de alta definição do monstro como base estrutural
        // e aplica transformação 3/4 autêntica de perspectiva para Costas (North) ou Perfil Lateral (East/West)!
        PaintDetailedMonster(c, kind, f);

        var sc = c.Width / 64f;
        int S(float v) => (int)MathF.Round(v * sc);
        float F(float v) => v * sc;
        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var stride = S(f == 1 ? 3f : (f == 3 ? -3f : 0f));

        // Amostra a cor dominante do corpo do monstro no centro para sombreado coerente de costas/perfil!
        var centerCol = c.GetPixel(S(32), S(34));
        if (centerCol.A < 120) centerCol = new Color(116, 108, 122);
        var bodyLit = TibiaPixelCanvas.AdjustBrightness(centerCol, 28);
        var bodyMid = centerCol;
        var bodyDark = TibiaPixelCanvas.AdjustBrightness(centerCol, -36);
        var outline = new Color(20, 14, 18);

        if (dir == FacingDirection.North)
        {
            // Vista de COSTAS: cobre os olhos frontais na região da cabeça com dorso/carapaça/espinhos/capa e adiciona cauda/costas!
            if (kind is MonsterSpriteKind.SlimeGreen or MonsterSpriteKind.SlimeSnow or MonsterSpriteKind.SlimeMagma or
                MonsterSpriteKind.SlimeMushroom or MonsterSpriteKind.SlimeCrystal or MonsterSpriteKind.SlimeSakura)
            {
                // Slime de costas: cúpula translúcida sem olhos frontais + brilho posterior!
                c.FillEllipseShaded(F(32), F(37) + bob, F(18f), F(13f), bodyLit, bodyMid, bodyDark);
                c.FillEllipse(F(27), F(32) + bob, F(6f), F(3.5f), TibiaPixelCanvas.AdjustBrightness(bodyLit, 32));
            }
            else if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Phoenix or MonsterSpriteKind.Demon or
                     MonsterSpriteKind.Hydra or MonsterSpriteKind.RaidBoss or MonsterSpriteKind.DungeonBoss)
            {
                // Chefes/Dragões de costas: placa dorsal blindada + espinhos vertebrais + cauda balançando!
                c.FillEllipseShaded(F(32), F(26) + bob, F(12f), F(13f), bodyMid, bodyDark, outline);
                for (var sy = 14; sy <= 42; sy += 6)
                    c.FillTriangle(F(29), F(sy) + bob, F(35), F(sy) + bob, F(32), F(sy - 4) + bob, bodyLit);
                c.FillCapsuleShaded(F(32), F(45) + bob, F(32 + stride * 2), F(58), F(3.2f), bodyLit, bodyMid, bodyDark);
            }
            else
            {
                // Criaturas quadrúpedes / humanoides de costas: nuca/dorso sombreado + crista/capa + cauda!
                c.FillCircleShaded(F(32), F(21) + bob, F(8.8f), bodyMid, bodyDark, outline);
                c.FillRectShaded(S(24), S(28) + bob, S(16), S(16), bodyLit, bodyMid, bodyDark, ditherSeed: 61);
                c.DrawLine(S(32), S(26) + bob, S(32), S(44) + bob, bodyDark, S(2));
                if (kind is MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost or MonsterSpriteKind.Lion or MonsterSpriteKind.Kitsune or MonsterSpriteKind.Peaceful)
                    c.FillCapsuleShaded(F(32), F(44) + bob, F(32 + stride * 2), F(56), F(3.0f), bodyLit, bodyMid, bodyDark);
            }
            c.AddOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);
        }
        else if (dir == FacingDirection.East)
        {
            // Vista de PERFIL 3/4 voltado para LESTE: desloca focinho/olho único para a direita + cauda/manto à esquerda!
            var shifted = new TibiaPixelCanvas(c.Width, c.Height);
            // Leve cisalhamento 3/4 de perfil caminhando para a direita!
            for (var y = 0; y < c.Height; y++)
            {
                var shear = (int)MathF.Round(((c.Height * 0.5f - y) / c.Height) * S(4f));
                for (var x = 0; x < c.Width; x++)
                {
                    var px = c.GetPixel(x, y);
                    if (px.A > 0)
                        shifted.SetPixel(x + shear + S(2f), y, px);
                }
            }
            Array.Copy(shifted.Pixels, c.Pixels, c.Pixels.Length);

            // Cauda / rastro à esquerda + focinho/perfil apontando para a direita!
            if (kind is MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost or MonsterSpriteKind.Lion or
                MonsterSpriteKind.Kitsune or MonsterSpriteKind.Dragon or MonsterSpriteKind.Serpent or MonsterSpriteKind.FireBeast)
            {
                c.FillCapsuleShaded(F(19), F(40) + bob, F(8), F(35 + stride), F(3.2f), bodyLit, bodyMid, bodyDark);
                c.FillEllipseShaded(F(44), F(24) + bob, F(7.5f), F(5.0f), bodyLit, bodyMid, bodyDark);
                c.FillCircle(F(44), F(22) + bob, F(1.7f), new Color(255, 224, 92));
            }
            c.AddOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);
        }
    }
}
