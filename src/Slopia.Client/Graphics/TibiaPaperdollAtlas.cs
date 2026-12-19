using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Compositor Paperdoll 4-Direcional GPU 64×64 (Sul, Norte, Leste, Oeste × 4 quadros = 256×256)
/// combinando corpo/capa/cabelo/pele customizados + arma equipada na mão principal + escudo/off-hand,
/// com cache LRU de <see cref="Texture2D"/> por <see cref="HeroVisualSignatureDto.CacheKey"/> para 60 FPS cravados!
/// </summary>
public sealed class TibiaPaperdollAtlas : IDisposable
{
    public const int CellSize = 64;
    public const int Frames = 4;
    private const int MaxCachedSheets = 96;

    private readonly GraphicsDevice _device;
    private readonly Dictionary<string, Texture2D> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _lru = new();

    public TibiaPaperdollAtlas(GraphicsDevice device)
    {
        _device = device;
    }

    public (Texture2D Texture, Rectangle SourceRect, SpriteEffects Effects) GetPaperdollSprite(
        HeroVisualSignatureDto signature,
        FacingDirection facing,
        int walkFrame)
    {
        var key = signature.CacheKey;
        if (!_cache.TryGetValue(key, out var tex))
        {
            if (_cache.Count >= MaxCachedSheets && _lru.Count > 0)
            {
                var oldest = _lru.Dequeue();
                if (_cache.Remove(oldest, out var oldTex))
                    oldTex.Dispose();
            }
            tex = SynthesizeSheet(signature);
            _cache[key] = tex;
            _lru.Enqueue(key);
        }

        var col = ((walkFrame % Frames) + Frames) % Frames;
        var has4Rows = tex.Height >= CellSize * 4;
        var row = facing switch
        {
            FacingDirection.South => 0,
            FacingDirection.North => 1,
            FacingDirection.East => 2,
            FacingDirection.West => has4Rows ? 3 : 2,
            _ => 0
        };
        var fx = (facing == FacingDirection.West && !has4Rows) ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        return (tex, new Rectangle(col * CellSize, row * CellSize, CellSize, CellSize), fx);
    }

    private Texture2D SynthesizeSheet(HeroVisualSignatureDto sig)
    {
        if (TrySynthesizeOtspSheet(sig, out var otspCanvas))
        {
            otspCanvas.Apply25DMicroRelief(CellSize, CellSize, strength: 0.22f);
            return otspCanvas.ToTexture2D(_device);
        }

        var sheet = new TibiaPixelCanvas(CellSize * Frames, CellSize * 3);
        var cloak = TibiaPixelCanvas.FromHex(sig.Appearance.CloakColorHex, new Color(58, 110, 165));
        var hair = TibiaPixelCanvas.FromHex(sig.Appearance.HairColorHex, new Color(74, 50, 34));
        var skin = TibiaPixelCanvas.FromHex(sig.Appearance.SkinToneHex, new Color(241, 194, 155));
        var trim = new Color(224, 188, 78);
        var metal = sig.MaxEquippedRarity >= ItemRarity.Lendario
            ? new Color(248, 212, 92)
            : (sig.MaxEquippedRarity >= ItemRarity.Epico ? new Color(196, 148, 255) : new Color(196, 206, 218));
        var edgeGlow = sig.MaxEquippedRarity >= ItemRarity.Lendario ? Color.White : new Color(235, 245, 255);
        var wood = new Color(138, 92, 52);

        var (clL, clM, clD) = ShadeTriplet(cloak);
        var (hrL, hrM, hrD) = ShadeTriplet(hair);
        var (skL, skM, skD) = ShadeTriplet(skin);
        var (lgL, lgM, lgD) = ShadeTriplet(new Color(56, 50, 62));
        var (btL, btM, btD) = ShadeTriplet(new Color(42, 32, 26));
        var (blL, blM, blD) = ShadeTriplet(new Color(110, 74, 38));
        var (gdL, gdM, gdD) = ShadeTriplet(trim);

        FacingDirection[] dirs = [FacingDirection.South, FacingDirection.North, FacingDirection.East];
        for (var r = 0; r < 3; r++)
        {
            var dir = dirs[r];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(CellSize, CellSize);
                var bob = (f & 1) == 1 ? -1 : 0;
                var stride = f switch { 1 => -3, 3 => 3, _ => 0 };
                var sway = f switch { 1 => -2, 3 => 2, _ => 0 };

                if (dir != FacingDirection.North)
                {
                    cell.FillDrapedCape(32, 25 + bob, 11, 14, 24, sway, clD, trim, foldCount: 3);
                }

                // Pernas e Botas
                cell.FillRectShaded(24, 43 + Math.Max(0, stride / 2), 6, 13, lgL, lgM, lgD, 1, PixelMaterial.Leather);
                cell.FillRectShaded(34, 43 + Math.Max(0, -stride / 2), 6, 13, lgL, lgM, lgD, 2, PixelMaterial.Leather);
                cell.FillRectShaded(23, 53 + Math.Max(0, stride / 2), 8, 4, btL, btM, btD, 3, PixelMaterial.Leather);
                cell.FillRectShaded(33, 53 + Math.Max(0, -stride / 2), 8, 4, btL, btM, btD, 4, PixelMaterial.Leather);

                // Torso / Armadura + cinto
                cell.FillTaperedTorso(32, 24 + bob, 12, 9, 18, clL, clM, clD, PixelMaterial.Cloth);
                cell.FillRectShaded(21, 39 + bob, 22, 4, blL, blM, blD, 5, PixelMaterial.Leather);
                cell.FillRectShaded(30, 39 + bob, 4, 4, gdL, gdM, gdD, 6, PixelMaterial.Gold);

                // Cabeça + Cabelo
                cell.FillEllipseShaded(32, 16 + bob, 8, 8, skL, skM, skD, PixelMaterial.Skin);
                if (dir == FacingDirection.South)
                {
                    cell.SetPixel(29, 17 + bob, new Color(24, 26, 36));
                    cell.SetPixel(35, 17 + bob, new Color(24, 26, 36));
                    cell.FillEllipseShaded(32, 11 + bob, 9, 5, hrL, hrM, hrD, PixelMaterial.Fur);
                }
                else if (dir == FacingDirection.North)
                {
                    cell.FillEllipseShaded(32, 15 + bob, 9, 8, hrL, hrM, hrD, PixelMaterial.Fur);
                    cell.FillDrapedCape(32, 24 + bob, 13, 16, 27, sway, clM, trim, foldCount: 4);
                }
                else
                {
                    cell.SetPixel(36, 17 + bob, new Color(24, 26, 36));
                    cell.FillEllipseShaded(30, 12 + bob, 9, 6, hrL, hrM, hrD, PixelMaterial.Fur);
                }

                // Off-Hand + MainHand
                DrawOffHand(cell, sig.OffHandArchetype, dir, bob, metal, edgeGlow, cloak);
                DrawMainHand(cell, sig.MainHandArchetype, dir, bob, metal, edgeGlow, wood, cloak);

                cell.RefinePixelArtInRect(2, 2, CellSize - 4, CellSize - 4, applyInternalAA: true);
                cell.AddSelectiveOutlineInRect(2, 2, CellSize - 4, CellSize - 4, new Color(20, 18, 28, 230));
                sheet.BlitFrom(cell, f * CellSize, r * CellSize);
            }
        }

        return sheet.ToTexture2D(_device);
    }

    private static bool TrySynthesizeOtspSheet(HeroVisualSignatureDto sig, out TibiaPixelCanvas sheet)
    {
        sheet = null!;
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var outfitKind = TibiaCreatureAtlas.PickHeroOutfit(sig.ClassId);
        var hasWeapon = sig.MainHandArchetype != "none";
        var hasOffhand = sig.OffHandArchetype != "none";
        var fullAddon = (hasWeapon ? 1 : 0) | (hasOffhand ? 2 : 1);
        var (outfitId, addonMask) = full
            ? outfitKind switch
            {
                TibiaCreatureAtlas.HeroOutfitKind.Knight => (131, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Paladin => (134, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Mage => (130, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Ranger => (129, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Rogue => (152, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Samurai => (335, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Necromancer => (145, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Bard => (132, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Druid => (144, fullAddon),
                TibiaCreatureAtlas.HeroOutfitKind.Monk => (146, fullAddon),
                _ => (128, fullAddon)
            }
            : outfitKind switch
            {
                TibiaCreatureAtlas.HeroOutfitKind.Samurai or TibiaCreatureAtlas.HeroOutfitKind.Necromancer => (20, hasWeapon ? 3 : 1),
                TibiaCreatureAtlas.HeroOutfitKind.Mage or TibiaCreatureAtlas.HeroOutfitKind.Druid => (21, hasWeapon ? 3 : 1),
                TibiaCreatureAtlas.HeroOutfitKind.Bard => (18, 0),
                TibiaCreatureAtlas.HeroOutfitKind.Rogue => (16, 0),
                TibiaCreatureAtlas.HeroOutfitKind.Ranger => (44, hasWeapon ? 3 : 1),
                TibiaCreatureAtlas.HeroOutfitKind.Knight or TibiaCreatureAtlas.HeroOutfitKind.Paladin or TibiaCreatureAtlas.HeroOutfitKind.Monk => (45, hasWeapon ? 3 : 1),
                _ => (17, 0)
            };

        if (!pack.TryGetOutfit(outfitId, out _))
            return false;

        var cloak = TibiaPixelCanvas.FromHex(sig.Appearance.CloakColorHex, new Color(58, 110, 165));
        var hair = TibiaPixelCanvas.FromHex(sig.Appearance.HairColorHex, new Color(74, 50, 34));
        var skin = TibiaPixelCanvas.FromHex(sig.Appearance.SkinToneHex, new Color(241, 194, 155));
        var secondary = TibiaPixelCanvas.HueShiftShadow(cloak, 0.32f);
        var detail = sig.MaxEquippedRarity >= ItemRarity.Mitico
            ? new Color(255, 112, 232)
            : (sig.MaxEquippedRarity >= ItemRarity.Lendario
                ? new Color(255, 214, 78)
                : (sig.MaxEquippedRarity >= ItemRarity.Epico ? new Color(186, 134, 255) : new Color(214, 186, 98)));

        var skinTintStrength = MathF.Min(0.14f, MathF.Abs(skin.R - 235) / 800f);

        // 4 linhas reais (Sul, Norte, Leste, Oeste) — ZERO FlipHorizontally quebrando a perspectiva 3/4!
        sheet = new TibiaPixelCanvas(CellSize * Frames, CellSize * 4);
        FacingDirection[] dirs = [FacingDirection.South, FacingDirection.North, FacingDirection.East, FacingDirection.West];

        for (var r = 0; r < 4; r++)
        {
            var dir = dirs[r];
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(CellSize, CellSize);

                if (sig.MaxEquippedRarity >= ItemRarity.Lendario)
                {
                    var auraCol = sig.MaxEquippedRarity >= ItemRarity.Mitico
                        ? new Color(224, 96, 255, 48)
                        : new Color(255, 212, 78, 44);
                    cell.FillEllipse(32, 36, 24, 24, auraCol);
                }

                if (!TibiaCreatureAtlas.BlitOtspOutfitStable(
                    cell,
                    pack,
                    outfitId,
                    dir,
                    f,
                    addonMask,
                    headColor: (hair.R, hair.G, hair.B),
                    primaryColor: (cloak.R, cloak.G, cloak.B),
                    secondaryColor: (secondary.R, secondary.G, secondary.B),
                    detailColor: (detail.R, detail.G, detail.B),
                    tint: skinTintStrength > 0.02f ? skin : null,
                    tintStrength: skinTintStrength))
                {
                    return false;
                }

                sheet.BlitFrom(cell, f * CellSize, r * CellSize);
            }
        }

        return true;
    }

    private static (Color Light, Color Mid, Color Dark) ShadeTriplet(Color baseCol)
    {
        var light = new Color(
            (byte)Math.Min(255, (int)(baseCol.R * 1.24f + 16)),
            (byte)Math.Min(255, (int)(baseCol.G * 1.22f + 14)),
            (byte)Math.Min(255, (int)(baseCol.B * 1.18f + 10)));
        var dark = new Color(
            (byte)(baseCol.R * 0.62f),
            (byte)(baseCol.G * 0.62f),
            (byte)(baseCol.B * 0.68f));
        return (light, baseCol, dark);
    }

    private static void DrawOffHand(TibiaPixelCanvas cell, string arch, FacingDirection dir, int bob, Color metal, Color edgeGlow, Color cloak)
    {
        if (arch == "none") return;
        var ox = dir == FacingDirection.North ? 43 : 14;
        var oy = 30 + bob;
        var (mtL, mtM, mtD) = ShadeTriplet(metal);
        var (clL, clM, clD) = ShadeTriplet(cloak);
        var (obL, obM, obD) = ShadeTriplet(new Color(110, 232, 255));
        switch (arch)
        {
            case "shield":
                cell.FillRectShaded(ox - 2, oy, 11, 14, mtL, mtM, mtD, 11, PixelMaterial.Metal);
                cell.FillRectShaded(ox, oy + 2, 7, 10, clL, clM, clD, 12, PixelMaterial.Cloth);
                break;
            case "dagger":
                cell.DrawMetallicBlade(ox + 2, oy + 6, ox - 4, oy + 14, 1.8f, metal, edgeGlow);
                break;
            case "orb":
                cell.FillEllipseShaded(ox + 2, oy + 5, 4, 4, obL, obM, obD, PixelMaterial.Crystal);
                break;
        }
    }

    private static void DrawMainHand(TibiaPixelCanvas cell, string arch, FacingDirection dir, int bob, Color metal, Color edgeGlow, Color wood, Color cloak)
    {
        if (arch == "none") return;
        var hx = dir == FacingDirection.North ? 16 : (dir == FacingDirection.East ? 44 : 45);
        var hy = 34 + bob;
        var (wdL, wdM, wdD) = ShadeTriplet(wood);
        var (mtL, mtM, mtD) = ShadeTriplet(metal);
        var (gdL, gdM, gdD) = ShadeTriplet(new Color(224, 184, 68));
        var (clL, clM, clD) = ShadeTriplet(cloak);
        var (pgL, pgM, pgD) = ShadeTriplet(new Color(245, 228, 178));
        var (crL, crM, crD) = ShadeTriplet(new Color(116, 224, 255));

        switch (arch)
        {
            case "sword":
                cell.DrawMetallicBlade(hx, hy, hx + 6, hy - 18, 2.2f, metal, edgeGlow);
                cell.FillRectShaded(hx - 3, hy - 1, 8, 3, gdL, gdM, gdD, 20, PixelMaterial.Gold);
                break;
            case "staff":
                cell.FillRectShaded(hx, hy - 20, 3, 34, wdL, wdM, wdD, 21, PixelMaterial.Wood);
                cell.FillEllipseShaded(hx + 1, hy - 22, 4, 4, crL, crM, crD, PixelMaterial.Crystal);
                break;
            case "bow":
                for (var i = -10; i <= 10; i++)
                {
                    var bx = hx + 4 - (int)(i * i * 0.04f);
                    cell.FillRectShaded(bx, hy - 4 + i, 2, 2, wdL, wdM, wdD, 22, PixelMaterial.Wood);
                }
                break;
            case "scythe":
                cell.FillRectShaded(hx, hy - 18, 3, 32, wdL, wdM, wdD, 23, PixelMaterial.Wood);
                cell.DrawMetallicBlade(hx + 2, hy - 18, hx - 12, hy - 10, 2.5f, metal, edgeGlow);
                break;
            case "axe":
                cell.FillRectShaded(hx, hy - 14, 3, 24, wdL, wdM, wdD, 24, PixelMaterial.Wood);
                cell.FillRectShaded(hx + 2, hy - 14, 9, 10, mtL, mtM, mtD, 25, PixelMaterial.Metal);
                break;
            case "dagger":
                cell.DrawMetallicBlade(hx, hy + 2, hx + 8, hy - 7, 1.6f, metal, edgeGlow);
                break;
            case "spear":
                cell.FillRectShaded(hx, hy - 22, 3, 38, wdL, wdM, wdD, 26, PixelMaterial.Wood);
                cell.DrawMetallicBlade(hx + 1, hy - 22, hx + 1, hy - 30, 2.0f, metal, edgeGlow);
                break;
            case "grimoire":
                cell.FillRectShaded(hx - 2, hy - 5, 10, 12, clL, clM, clD, 27, PixelMaterial.Leather);
                cell.FillRectShaded(hx, hy - 3, 6, 8, pgL, pgM, pgD, 28, PixelMaterial.Cloth);
                break;
        }
    }

    public void Dispose()
    {
        foreach (var tex in _cache.Values)
            tex.Dispose();
        _cache.Clear();
        _lru.Clear();
    }
}
