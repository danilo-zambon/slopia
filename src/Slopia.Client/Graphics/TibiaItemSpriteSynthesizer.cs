using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sintetizador RGBA 32-bit de sprites pixel-art 32×32 estilo Tibia para TODOS os itens de Slopia:
/// - Lâminas metálicas com fio especular NW + sulco central (fuller)
/// - Materiais físicos distintos (Metal, Ouro, Madeira, Couro, Cristal, Vidro/Poção)
/// - Color Ramping com Hue-Shifting, Pixel Clustering, Anti-Aliasing interno, Cleanup e Selective Outlining!
/// </summary>
public sealed class TibiaItemSpriteSynthesizer : IDisposable
{
    public const int IconSize = 32;
    private const int MaxCachedIcons = 512;

    private readonly GraphicsDevice _device;
    private readonly Dictionary<int, Texture2D> _cache = new();
    private readonly Queue<int> _lru = new();

    public TibiaItemSpriteSynthesizer(GraphicsDevice device)
    {
        _device = device;
    }

    public Texture2D GetOrSynthesize(GameSpriteBlueprint blueprint)
    {
        var key = HashCode.Combine(blueprint.VisualSeed, blueprint.Archetype, blueprint.PrimaryColorHex, blueprint.HasAura);
        if (_cache.TryGetValue(key, out var existing))
            return existing;

        if (_cache.Count >= MaxCachedIcons && _lru.Count > 0)
        {
            var oldest = _lru.Dequeue();
            if (_cache.Remove(oldest, out var oldTex))
                oldTex.Dispose();
        }

        var canvas = SynthesizeItemCanvas(blueprint);
        var tex = canvas.ToTexture2D(_device);
        _cache[key] = tex;
        _lru.Enqueue(key);
        return tex;
    }

    public static TibiaPixelCanvas SynthesizeItemCanvas(GameSpriteBlueprint bp)
    {
        if (TrySynthesizeOtspItemCanvas(bp, out var otspCanvas))
            return otspCanvas;

        var c = new TibiaPixelCanvas(IconSize, IconSize);
        var pri = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(180, 196, 214));
        var sec = TibiaPixelCanvas.FromHex(bp.SecondaryColorHex, new Color(224, 234, 246));
        var acc = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
        var outl = TibiaPixelCanvas.FromHex(bp.OutlineColorHex, new Color(20, 16, 26));
        var dark = TibiaPixelCanvas.HueShiftShadow(pri, 0.42f);
        var woodLit = new Color(164, 112, 62);
        var wood = new Color(122, 78, 40);
        var woodDark = new Color(68, 40, 20);
        var goldLit = new Color(255, 236, 134);
        var gold = new Color(226, 178, 54);
        var goldDark = new Color(138, 94, 24);

        if (bp.HasAura)
        {
            c.FillCircle(16, 16, 14f, new Color(pri.R, pri.G, pri.B, (byte)38));
            c.DrawRing(16, 16, 13.5f, 12.0f, new Color(acc.R, acc.G, acc.B, (byte)85));
        }

        Enum.TryParse<ItemSpriteArchetype>(bp.Archetype, ignoreCase: true, out var arch);

        switch (arch)
        {
            case ItemSpriteArchetype.Sword:
                c.DrawMetallicBlade(9, 23, 25, 7, 2.0f, pri, acc);
                c.DrawLine(7, 19, 13, 25, gold, 2);
                c.DrawLine(5, 27, 9, 23, wood, 2);
                c.FillCircleShaded(5, 27, 1.6f, goldLit, gold, goldDark, PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Greatsword:
                c.DrawMetallicBlade(7, 25, 26, 6, 3.0f, pri, acc);
                c.DrawLine(6, 18, 14, 26, gold, 3);
                c.DrawLine(4, 28, 9, 23, woodDark, 2);
                c.FillCircleShaded(4, 28, 1.8f, goldLit, gold, goldDark, PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Katana:
                c.DrawMetallicBlade(8, 24, 26, 6, 1.6f, sec, acc);
                c.DrawLine(8, 21, 11, 24, gold, 2);
                c.DrawLine(5, 27, 9, 23, dark, 2);
                break;

            case ItemSpriteArchetype.Dagger:
                c.DrawMetallicBlade(11, 21, 23, 9, 1.5f, pri, acc);
                c.DrawLine(9, 19, 13, 23, gold, 2);
                c.DrawLine(7, 25, 11, 21, wood, 2);
                break;

            case ItemSpriteArchetype.Axe:
                c.FillTaperedCapsule(7, 26, 22, 10, 1.4f, 1.4f, woodLit, wood, woodDark, PixelMaterial.Wood);
                c.FillCircleShaded(20, 11, 6.6f, sec, pri, dark, PixelMaterial.Metal);
                c.FillCircle(17, 13, 3.2f, Color.Transparent);
                c.DrawLine(24, 7, 25, 14, acc, 1);
                break;

            case ItemSpriteArchetype.Staff:
                c.FillTaperedCapsule(6, 26, 22, 10, 1.3f, 1.5f, woodLit, wood, woodDark, PixelMaterial.Wood);
                c.FillCircleShaded(23, 9, 5.2f, acc, pri, dark, PixelMaterial.Crystal);
                c.FillCircle(21.5f, 7.5f, 1.6f, Color.White);
                break;

            case ItemSpriteArchetype.Bow:
                for (var a = -1.2f; a <= 1.2f; a += 0.08f)
                {
                    var bx = 13 + MathF.Cos(a) * 10f;
                    var by = 16 + MathF.Sin(a) * 11f;
                    c.FillCircleShaded(bx, by, 1.4f, woodLit, pri, dark, PixelMaterial.Wood);
                }
                c.DrawLine(16, 6, 16, 26, new Color(238, 232, 214), 1);
                c.DrawLine(10, 16, 25, 16, acc, 1);
                break;

            case ItemSpriteArchetype.Spear:
                c.FillTaperedCapsule(6, 26, 22, 10, 1.2f, 1.3f, woodLit, wood, woodDark, PixelMaterial.Wood);
                c.FillTriangleShaded(27, 5, 19, 9, 23, 13, Color.White, sec, dark, PixelMaterial.Metal);
                c.DrawLine(21, 11, 27, 5, acc, 1);
                break;

            case ItemSpriteArchetype.Mace:
                c.FillTaperedCapsule(7, 25, 19, 13, 1.4f, 1.5f, woodLit, wood, woodDark, PixelMaterial.Wood);
                c.FillCircleShaded(22, 10, 5.6f, sec, pri, dark, PixelMaterial.Metal);
                c.SetPixel(22, 4, acc);
                c.SetPixel(28, 10, acc);
                c.SetPixel(26, 6, acc);
                break;

            case ItemSpriteArchetype.Scythe:
                c.FillTaperedCapsule(8, 27, 21, 7, 1.3f, 1.4f, wood, woodDark, outl, PixelMaterial.Wood);
                c.DrawMetallicBlade(21, 7, 7, 14, 2.0f, pri, acc);
                break;

            case ItemSpriteArchetype.Grimoire:
                c.FillRectShaded(8, 6, 16, 20, sec, pri, dark, material: PixelMaterial.Leather);
                c.FillRectShaded(8, 6, 3, 20, pri, dark, outl, material: PixelMaterial.Leather);
                c.FillRectShaded(12, 10, 9, 10, goldLit, gold, goldDark, material: PixelMaterial.Gold);
                c.FillCircleShaded(16, 15, 2.5f, Color.White, acc, dark, PixelMaterial.Crystal);
                break;

            case ItemSpriteArchetype.Gauntlets:
                c.FillRectShaded(9, 12, 14, 12, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(9, 8, 3, 5, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(13, 7, 3, 6, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(17, 7, 3, 6, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(21, 9, 3, 5, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(9, 21, 14, 3, goldLit, gold, goldDark, material: PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Instrument:
                c.FillEllipseShaded(13, 20, 7.2f, 6.2f, sec, pri, dark, PixelMaterial.Wood);
                c.FillTaperedCapsule(17, 15, 25, 6, 1.4f, 1.1f, woodLit, wood, woodDark, PixelMaterial.Wood);
                c.FillCircle(13, 20, 2.2f, dark);
                c.DrawLine(12, 22, 24, 7, acc, 1);
                break;

            case ItemSpriteArchetype.Shield:
                c.FillRectShaded(8, 6, 16, 12, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillTriangleShaded(8, 18, 24, 18, 16, 27, sec, pri, dark, PixelMaterial.Metal);
                c.DrawLine(16, 8, 16, 24, gold, 2);
                c.DrawLine(10, 14, 22, 14, gold, 2);
                c.FillCircleShaded(16, 14, 2.3f, Color.White, acc, dark, PixelMaterial.Crystal);
                break;

            case ItemSpriteArchetype.OffhandFocus:
                c.FillCircleShaded(16, 16, 8.5f, acc, pri, dark, PixelMaterial.Crystal);
                c.DrawRing(16, 16, 11f, 9.5f, gold);
                c.FillCircle(13.5f, 12.5f, 2.2f, Color.White);
                break;

            case ItemSpriteArchetype.Helmet:
                c.FillCircleShaded(16, 15, 9f, sec, pri, dark, PixelMaterial.Metal);
                c.FillRectShaded(8, 15, 16, 10, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRect(11, 17, 10, 3, new Color(18, 16, 26));
                c.FillRectShaded(15, 6, 2, 11, goldLit, gold, goldDark, material: PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Armor:
                c.FillTaperedTorso(16, 7, 8, 6, 18, sec, pri, dark, PixelMaterial.Metal);
                c.FillEllipseShaded(7, 10, 3.2f, 3.6f, sec, pri, dark, PixelMaterial.Metal);
                c.FillEllipseShaded(25, 10, 3.2f, 3.6f, sec, pri, dark, PixelMaterial.Metal);
                c.FillRect(12, 7, 8, 3, new Color(24, 20, 30));
                c.FillRectShaded(9, 19, 14, 2, goldLit, gold, goldDark, material: PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Pants:
                c.FillRectShaded(9, 7, 14, 6, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(9, 13, 6, 13, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(17, 13, 6, 13, sec, pri, dark, material: PixelMaterial.Metal);
                c.FillRectShaded(9, 7, 14, 2, goldLit, gold, goldDark, material: PixelMaterial.Gold);
                break;

            case ItemSpriteArchetype.Boots:
                c.FillRectShaded(7, 10, 7, 12, sec, pri, dark, material: PixelMaterial.Leather);
                c.FillRectShaded(7, 20, 10, 5, pri, dark, outl, material: PixelMaterial.Leather);
                c.FillRectShaded(17, 11, 7, 11, sec, pri, dark, material: PixelMaterial.Leather);
                c.FillRectShaded(17, 20, 10, 5, pri, dark, outl, material: PixelMaterial.Leather);
                break;

            case ItemSpriteArchetype.Ring:
                c.DrawRing(16, 17, 8.5f, 5.2f, gold);
                c.DrawRing(15.5f, 16.5f, 7.6f, 6.2f, goldLit);
                c.FillCircleShaded(16, 9, 3.8f, acc, pri, dark, PixelMaterial.Crystal);
                c.SetPixel(15, 8, Color.White);
                break;

            case ItemSpriteArchetype.Amulet or ItemSpriteArchetype.ProtectionAmulet:
                c.DrawRing(16, 12, 7.5f, 6.2f, gold);
                c.FillCircleShaded(16, 21, 6.2f, acc, pri, dark, PixelMaterial.Crystal);
                c.FillCircle(14.5f, 18.5f, 1.8f, Color.White);
                break;

            case ItemSpriteArchetype.PotionHp or ItemSpriteArchetype.PotionMp or ItemSpriteArchetype.Elixir:
                c.FillRectShaded(13, 6, 6, 3, woodLit, wood, woodDark, material: PixelMaterial.Wood);
                c.FillRectShaded(12, 9, 8, 3, Color.White, new Color(210, 226, 244), new Color(132, 152, 178), material: PixelMaterial.Crystal);
                c.FillCircleShaded(16, 19, 8.2f, sec, pri, dark, PixelMaterial.Slime);
                c.FillEllipse(13, 15.5f, 2.4f, 1.4f, new Color(255, 255, 255, 225));
                if (arch == ItemSpriteArchetype.Elixir)
                {
                    c.DrawRing(16, 19, 9.2f, 8.0f, gold);
                }
                break;

            default:
                c.FillCircleShaded(16, 16, 8f, sec, pri, dark, PixelMaterial.Crystal);
                break;
        }

        c.RefinePixelArtInRect(1, 1, IconSize - 2, IconSize - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, IconSize - 2, IconSize - 2, outl);
        return c;
    }

    private static bool TrySynthesizeOtspItemCanvas(GameSpriteBlueprint bp, out TibiaPixelCanvas canvas)
    {
        canvas = null!;
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        Enum.TryParse<ItemSpriteArchetype>(bp.Archetype, ignoreCase: true, out var arch);

        int[] pool = pack.IsFullTibiaClientPack
            ? arch switch
            {
                ItemSpriteArchetype.Sword => [3264, 3271, 860, 3278],
                ItemSpriteArchetype.Greatsword => [3265, 3278, 860],
                ItemSpriteArchetype.Katana => [3300, 3271],
                ItemSpriteArchetype.Dagger => [3267, 3290, 3299, 7404],
                ItemSpriteArchetype.Axe => [3274, 3268, 3266, 3275, 919],
                ItemSpriteArchetype.Staff => [3289, 3321, 3324, 3341, 3343, 3071, 3073],
                ItemSpriteArchetype.Bow => [3350, 3349],
                ItemSpriteArchetype.Spear => [3277, 3347, 7367, 7378],
                ItemSpriteArchetype.Mace => [3286, 3311, 3312, 3333, 3279, 3309, 3322],
                ItemSpriteArchetype.Scythe => [3453, 3345, 9384],
                ItemSpriteArchetype.Grimoire => [3059, 648, 8072, 8073],
                ItemSpriteArchetype.Gauntlets => [17828, 5919, 5930],
                ItemSpriteArchetype.Instrument => [3014, 3076, 895],
                ItemSpriteArchetype.Shield => [3412, 3411, 3409, 3410, 3413, 3419, 3414],
                ItemSpriteArchetype.OffhandFocus => [3076, 3061, 942, 8072],
                ItemSpriteArchetype.Helmet => [3385, 3210, 3573, 830, 9645, 3011],
                ItemSpriteArchetype.Armor => [3361, 3358, 3359, 3357, 3381, 3360, 3366],
                ItemSpriteArchetype.Pants => [3362, 645, 812, 821, 822, 3382, 3363],
                ItemSpriteArchetype.Boots => [3079, 3549, 813, 818, 820, 3246],
                ItemSpriteArchetype.Ring => [3007, 3091, 3092, 3093, 907, 349],
                ItemSpriteArchetype.Amulet => [3013, 3014, 3018, 3008, 814, 815, 817],
                ItemSpriteArchetype.ProtectionAmulet => [3013, 3014, 3018],
                ItemSpriteArchetype.PotionHp => [7876, 266, 236, 239, 7643],
                ItemSpriteArchetype.PotionMp => [268, 237, 238],
                ItemSpriteArchetype.Elixir => [3152, 3153, 3155, 3192],
                _ => [5880, 6499, 9238, 942, 3061, 281]
            }
            : arch switch
            {
                ItemSpriteArchetype.Sword => [1679, 1680, 1685, 1686, 1690, 1698, 1711, 1729, 1763, 1789],
                ItemSpriteArchetype.Greatsword => [1732, 1734, 1736, 1763, 1786, 1788, 1796],
                ItemSpriteArchetype.Katana => [1683, 1691, 1707, 1715, 1724, 1733, 1758],
                ItemSpriteArchetype.Dagger => [1677, 1681, 1688, 1692, 1701, 1751, 1752],
                ItemSpriteArchetype.Axe => [1819, 1824, 1828, 1842, 1846, 1851, 1854, 1865, 1867, 1868],
                ItemSpriteArchetype.Staff => [1897, 1898, 1900, 1901, 1902, 1903, 1906, 1908, 1909],
                ItemSpriteArchetype.Bow => [1870, 1872, 1877, 1878, 1882, 1883, 1885, 1886, 1888],
                ItemSpriteArchetype.Spear => [1830, 1857, 1858, 1860, 1861],
                ItemSpriteArchetype.Mace => [1802, 1803, 1804, 1805, 1808, 1812, 1813, 1814, 1815],
                ItemSpriteArchetype.Scythe => [1831, 1863, 1859],
                ItemSpriteArchetype.Grimoire => [1899, 1904, 1905],
                ItemSpriteArchetype.Gauntlets => [2155, 2156, 2159],
                ItemSpriteArchetype.Instrument => [2168, 2118, 2124],
                ItemSpriteArchetype.Shield => [1910, 1913, 1916, 1921, 1924, 1927, 1929, 1933, 1938, 1940, 1992],
                ItemSpriteArchetype.OffhandFocus => [2161, 2163, 2124, 2219, 2220],
                ItemSpriteArchetype.Helmet => [1945, 1948, 1949, 1950, 1952, 1957, 1958, 1966, 1976, 1977, 1980, 1983, 1990],
                ItemSpriteArchetype.Armor => [1995, 1997, 2000, 2001, 2006, 2011, 2014, 2017, 2021, 2029, 2037, 2045, 2050, 2059, 2068, 2074],
                ItemSpriteArchetype.Pants => [2077, 2078, 2080, 2082, 2084, 2085, 2086, 2087, 2088, 2089],
                ItemSpriteArchetype.Boots => [2090, 2091, 2092, 2093, 2094, 2095, 2096, 2097, 2098],
                ItemSpriteArchetype.Ring => [2145, 2146, 2147, 2148, 2149, 2150, 2151],
                ItemSpriteArchetype.Amulet => [2139, 2140, 2141, 2142],
                ItemSpriteArchetype.ProtectionAmulet => [2140, 2142, 2124],
                ItemSpriteArchetype.PotionHp => [2129, 2131, 2134],
                ItemSpriteArchetype.PotionMp => [2128, 2130, 2132],
                ItemSpriteArchetype.Elixir => [2125, 2126, 2127, 2133],
                _ => [2219, 2220, 2207, 2211, 2213, 2215]
            };

        var idx = Math.Abs(bp.VisualSeed) % pool.Length;
        var itemId = pool[idx];
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
            return false;

        canvas = new TibiaPixelCanvas(IconSize, IconSize);
        if (bp.HasAura)
        {
            var pri = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(248, 208, 86));
            var acc = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
            canvas.FillCircle(16, 16, 14f, new Color(pri.R, pri.G, pri.B, (byte)44));
            canvas.DrawRing(16, 16, 14f, 12.6f, new Color(acc.R, acc.G, acc.B, (byte)96));
        }

        canvas.BlitRgba(rgba, w, h, 0, 0, IconSize, IconSize);
        canvas.Apply25DMicroRelief(IconSize, IconSize, strength: 0.16f);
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
