using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sintetizador RGBA 32-bit de sprites pixel-art 32×32 para TODOS os itens de Slopia
/// (armas, escudos, armaduras, elmos, calças, botas, anéis, amuletos, poções e relíquias IA),
/// renderizando diretamente a partir da GameSpriteBlueprint auditada pela IA de Coerência de Sprites.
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
        var c = new TibiaPixelCanvas(IconSize, IconSize);
        var pri = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(180, 196, 214));
        var sec = TibiaPixelCanvas.FromHex(bp.SecondaryColorHex, new Color(224, 234, 246));
        var acc = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
        var outl = TibiaPixelCanvas.FromHex(bp.OutlineColorHex, new Color(20, 18, 28));
        var dark = TibiaPixelCanvas.AdjustBrightness(pri, -45);
        var wood = new Color(128, 82, 42);
        var woodDark = new Color(76, 46, 22);
        var gold = new Color(235, 192, 68);

        if (bp.HasAura)
        {
            c.FillCircle(16, 16, 14f, new Color(pri.R, pri.G, pri.B, (byte)42));
            c.DrawRing(16, 16, 13.5f, 11.8f, new Color(acc.R, acc.G, acc.B, (byte)90));
        }

        Enum.TryParse<ItemSpriteArchetype>(bp.Archetype, ignoreCase: true, out var arch);

        switch (arch)
        {
            case ItemSpriteArchetype.Sword:
                c.DrawLine(8, 24, 24, 8, pri, 3);
                c.DrawLine(9, 23, 24, 8, sec, 1);
                c.DrawLine(7, 20, 12, 25, gold, 2);
                c.DrawLine(5, 27, 9, 23, wood, 2);
                c.SetPixel(25, 7, acc);
                break;

            case ItemSpriteArchetype.Greatsword:
                c.DrawLine(6, 26, 26, 6, pri, 5);
                c.DrawLine(8, 24, 26, 6, sec, 2);
                c.DrawLine(6, 19, 13, 26, gold, 3);
                c.DrawLine(4, 28, 9, 23, woodDark, 2);
                c.FillCircle(26, 6, 1.6f, acc);
                break;

            case ItemSpriteArchetype.Katana:
                c.DrawLine(7, 24, 25, 6, sec, 2);
                c.DrawLine(8, 25, 26, 7, pri, 1);
                c.DrawLine(8, 21, 11, 24, gold, 2);
                c.DrawLine(5, 27, 9, 23, dark, 2);
                c.SetPixel(26, 6, acc);
                break;

            case ItemSpriteArchetype.Dagger:
                c.DrawLine(11, 21, 22, 10, pri, 2);
                c.DrawLine(12, 20, 22, 10, sec, 1);
                c.DrawLine(9, 19, 13, 23, gold, 2);
                c.DrawLine(8, 24, 11, 21, wood, 2);
                break;

            case ItemSpriteArchetype.Axe:
                c.DrawLine(7, 26, 22, 10, wood, 2);
                c.FillCircleShaded(20, 11, 6.5f, sec, pri, dark);
                c.FillCircle(17, 13, 3.2f, Color.Transparent);
                c.DrawLine(24, 7, 25, 14, acc, 1);
                break;

            case ItemSpriteArchetype.Staff:
                c.DrawLine(7, 26, 22, 10, wood, 2);
                c.FillCircleShaded(23, 9, 5f, acc, pri, dark);
                c.FillCircle(22, 8, 2f, Color.White);
                break;

            case ItemSpriteArchetype.Bow:
                for (var a = -1.2f; a <= 1.2f; a += 0.08f)
                {
                    var bx = 13 + MathF.Cos(a) * 10f;
                    var by = 16 + MathF.Sin(a) * 11f;
                    c.FillCircle(bx, by, 1.4f, pri);
                }
                c.DrawLine(16, 6, 16, 26, sec, 1);
                c.DrawLine(10, 16, 25, 16, acc, 1);
                break;

            case ItemSpriteArchetype.Spear:
                c.DrawLine(6, 26, 22, 10, wood, 2);
                c.FillTriangle(27, 5, 19, 9, 23, 13, pri);
                c.DrawLine(21, 11, 27, 5, acc, 1);
                break;

            case ItemSpriteArchetype.Mace:
                c.DrawLine(7, 25, 19, 13, wood, 2);
                c.FillCircleShaded(22, 10, 5.5f, sec, pri, dark);
                c.SetPixel(22, 4, acc);
                c.SetPixel(28, 10, acc);
                c.SetPixel(26, 6, acc);
                break;

            case ItemSpriteArchetype.Scythe:
                c.DrawLine(8, 27, 21, 7, woodDark, 2);
                c.DrawLine(21, 7, 11, 9, pri, 3);
                c.DrawLine(11, 9, 7, 15, sec, 2);
                break;

            case ItemSpriteArchetype.Grimoire:
                c.FillRectShaded(8, 6, 16, 20, sec, pri, dark);
                c.FillRect(8, 6, 3, 20, dark);
                c.FillRect(12, 10, 9, 10, gold);
                c.FillCircle(16, 15, 2.5f, acc);
                break;

            case ItemSpriteArchetype.Gauntlets:
                c.FillRectShaded(9, 12, 14, 12, sec, pri, dark);
                c.FillRectShaded(9, 8, 3, 5, sec, pri, dark);
                c.FillRectShaded(13, 7, 3, 6, sec, pri, dark);
                c.FillRectShaded(17, 7, 3, 6, sec, pri, dark);
                c.FillRectShaded(21, 9, 3, 5, sec, pri, dark);
                c.FillRect(9, 21, 14, 3, gold);
                break;

            case ItemSpriteArchetype.Instrument:
                c.FillEllipseShaded(13, 20, 7f, 6f, sec, pri, dark);
                c.DrawLine(17, 15, 25, 6, wood, 2);
                c.FillCircle(13, 20, 2.2f, dark);
                c.DrawLine(12, 22, 24, 7, acc, 1);
                break;

            case ItemSpriteArchetype.Shield:
                c.FillRectShaded(8, 6, 16, 12, sec, pri, dark);
                c.FillTriangle(8, 18, 24, 18, 16, 27, pri);
                c.DrawLine(16, 8, 16, 24, gold, 2);
                c.DrawLine(10, 14, 22, 14, gold, 2);
                c.FillCircle(16, 14, 2.2f, acc);
                break;

            case ItemSpriteArchetype.OffhandFocus:
                c.FillCircleShaded(16, 16, 8.5f, acc, pri, dark);
                c.DrawRing(16, 16, 11f, 9.5f, gold);
                c.FillCircle(14, 13, 2.5f, Color.White);
                break;

            case ItemSpriteArchetype.Helmet:
                c.FillCircleShaded(16, 15, 9f, sec, pri, dark);
                c.FillRect(8, 15, 16, 10, pri);
                c.FillRect(11, 17, 10, 3, new Color(18, 20, 28));
                c.FillRect(15, 6, 2, 11, gold);
                break;

            case ItemSpriteArchetype.Armor:
                c.FillRectShaded(8, 7, 16, 18, sec, pri, dark);
                c.FillRectShaded(5, 8, 4, 7, sec, pri, dark);
                c.FillRectShaded(23, 8, 4, 7, sec, pri, dark);
                c.FillRect(12, 7, 8, 3, new Color(24, 22, 30));
                c.FillRect(8, 19, 16, 2, gold);
                break;

            case ItemSpriteArchetype.Pants:
                c.FillRectShaded(9, 7, 14, 6, sec, pri, dark);
                c.FillRectShaded(9, 13, 6, 13, sec, pri, dark);
                c.FillRectShaded(17, 13, 6, 13, sec, pri, dark);
                c.FillRect(9, 7, 14, 2, gold);
                break;

            case ItemSpriteArchetype.Boots:
                c.FillRectShaded(7, 10, 7, 12, sec, pri, dark);
                c.FillRectShaded(7, 20, 10, 5, pri, dark, outl);
                c.FillRectShaded(17, 11, 7, 11, sec, pri, dark);
                c.FillRectShaded(17, 20, 10, 5, pri, dark, outl);
                break;

            case ItemSpriteArchetype.Ring:
                c.DrawRing(16, 17, 8.5f, 5.2f, gold);
                c.FillCircleShaded(16, 9, 3.8f, acc, pri, dark);
                c.SetPixel(15, 8, Color.White);
                break;

            case ItemSpriteArchetype.Amulet or ItemSpriteArchetype.ProtectionAmulet:
                c.DrawRing(16, 12, 7.5f, 6.2f, gold);
                c.FillCircleShaded(16, 21, 6f, acc, pri, dark);
                c.FillCircle(15, 19, 2f, Color.White);
                break;

            case ItemSpriteArchetype.PotionHp or ItemSpriteArchetype.PotionMp or ItemSpriteArchetype.Elixir:
                c.FillRect(13, 6, 6, 3, wood);
                c.FillRect(12, 9, 8, 3, new Color(210, 225, 240));
                c.FillCircleShaded(16, 19, 8.2f, sec, pri, dark);
                c.FillCircle(13, 16, 2.2f, acc);
                if (arch == ItemSpriteArchetype.Elixir)
                {
                    c.DrawRing(16, 19, 9.2f, 8.0f, gold);
                }
                break;

            default:
                c.FillCircleShaded(16, 16, 8f, sec, pri, dark);
                break;
        }

        c.AddOutlineInRect(1, 1, IconSize - 2, IconSize - 2, outl);
        return c;
    }

    public void Dispose()
    {
        foreach (var tex in _cache.Values)
            tex.Dispose();
        _cache.Clear();
        _lru.Clear();
    }
}
