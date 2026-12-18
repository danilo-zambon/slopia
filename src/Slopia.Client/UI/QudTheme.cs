using SadRogue.Primitives;

namespace Slopia.Client.UI;

/// <summary>
/// Paleta visual autêntica estilo Tibia clássico (granito/pedra ardósia texturizada em GPU,
/// chanfros 3D metálicos, poços rebaixados escuros, Vida vermelha e Mana azul clássicas).
/// </summary>
public static class QudTheme
{
    // PanelBg transparente permite que TODO texto de SlopiaRootScreen flutue diretamente sobre
    // o papel de parede de pedra e molduras 3D chanfradas GPU do TibiaUiChromeRenderer!
    public static readonly Color PanelBg = Color.Transparent;
    public static readonly Color PanelBgSolid = new(56, 58, 64);
    public static readonly Color VoidBg = new(22, 24, 28);
    public static readonly Color HeaderBg = new(36, 38, 44);
    public static readonly Color HoverBg = new(82, 84, 90);
    public static readonly Color SelectedBg = new(88, 78, 54);
    public static readonly Color DangerBg = new(96, 28, 28);

    public static readonly Color BorderTeal = new(134, 136, 142);
    public static readonly Color BorderBright = new(184, 184, 190);
    public static readonly Color BorderGold = new(218, 182, 88);
    public static readonly Color BorderCrimson = new(204, 62, 62);
    public static readonly Color BorderViolet = new(162, 122, 210);

    public static readonly Color TextPrimary = new(236, 234, 224);
    public static readonly Color TextMuted = new(182, 180, 174);
    public static readonly Color TextDim = new(134, 134, 140);

    public static readonly Color AccentCyan = new(136, 214, 240);
    public static readonly Color AccentGold = new(244, 206, 94);
    public static readonly Color AccentAmber = new(232, 160, 76);
    public static readonly Color AccentEmerald = new(88, 214, 108);
    public static readonly Color AccentCobalt = new(66, 132, 246);
    public static readonly Color AccentCrimson = new(224, 56, 56);
    public static readonly Color AccentMagenta = new(206, 130, 236);

    // Cores dos biomas e terrenos de Slopia (Foreground, Background)
    public static readonly (Color Fg, Color Bg) Grass = (new(76, 156, 98), new(12, 26, 20));
    public static readonly (Color Fg, Color Bg) GrassAlt = (new(98, 178, 110), new(13, 28, 21));
    public static readonly (Color Fg, Color Bg) Tree = (new(84, 194, 108), new(14, 32, 22));
    public static readonly (Color Fg, Color Bg) Water = (new(90, 194, 242), new(14, 42, 68));
    public static readonly (Color Fg, Color Bg) StoneWall = (new(138, 166, 180), new(24, 36, 48));
    public static readonly (Color Fg, Color Bg) Road = (new(194, 158, 104), new(30, 24, 17));
    public static readonly (Color Fg, Color Bg) TownFloor = (new(138, 158, 164), new(19, 30, 38));
    public static readonly (Color Fg, Color Bg) PvpGround = (new(192, 84, 82), new(34, 14, 17));
    public static readonly (Color Fg, Color Bg) DungeonPortal = (new(212, 134, 255), new(28, 14, 46));
    public static readonly (Color Fg, Color Bg) Swamp = (new(138, 178, 76), new(19, 28, 15));
    public static readonly (Color Fg, Color Bg) Sand = (new(224, 186, 112), new(38, 30, 16));
    public static readonly (Color Fg, Color Bg) Mountain = (new(174, 194, 206), new(26, 34, 44));
    public static readonly (Color Fg, Color Bg) DungeonFloor = (new(102, 126, 142), new(14, 20, 28));
    public static readonly (Color Fg, Color Bg) TreasureChest = (new(248, 210, 82), new(38, 28, 14));
    public static readonly (Color Fg, Color Bg) TrapTile = (new(244, 110, 78), new(34, 16, 16));
    public static readonly (Color Fg, Color Bg) Snow = (new(208, 232, 248), new(22, 36, 52));
    public static readonly (Color Fg, Color Bg) Lava = (new(252, 124, 48), new(58, 16, 10));
    public static readonly (Color Fg, Color Bg) RuinsFloor = (new(158, 132, 224), new(22, 18, 38));
    public static readonly (Color Fg, Color Bg) AbyssGround = (new(178, 78, 158), new(26, 11, 28));
    public static readonly (Color Fg, Color Bg) Crystal = (new(134, 236, 255), new(20, 28, 48));
    public static readonly (Color Fg, Color Bg) Bridge = (new(204, 154, 92), new(42, 28, 16));
    public static readonly (Color Fg, Color Bg) CherryGround = (new(244, 156, 202), new(34, 18, 28));
    public static readonly (Color Fg, Color Bg) MushroomFloor = (new(192, 114, 242), new(24, 14, 34));
    public static readonly (Color Fg, Color Bg) SavannaGrass = (new(218, 178, 84), new(36, 28, 14));
    public static readonly (Color Fg, Color Bg) GraveyardSoil = (new(132, 152, 156), new(18, 20, 26));
    public static readonly (Color Fg, Color Bg) JungleFloor = (new(74, 202, 118), new(10, 30, 18));
    public static readonly (Color Fg, Color Bg) AshGround = (new(168, 154, 150), new(28, 20, 20));
    public static readonly (Color Fg, Color Bg) StairsUp = (new(244, 212, 108), new(32, 38, 46));
    public static readonly (Color Fg, Color Bg) StairsDown = (new(152, 212, 232), new(16, 20, 30));
    public static readonly (Color Fg, Color Bg) Waystone = (new(126, 238, 255), new(20, 32, 54));
    public static readonly (Color Fg, Color Bg) DeepWater = (new(52, 134, 206), new(8, 22, 46));
    public static readonly (Color Fg, Color Bg) WoodWall = (new(168, 118, 72), new(36, 22, 14));
    public static readonly (Color Fg, Color Bg) HouseFloor = (new(164, 128, 86), new(30, 22, 15));
    public static readonly (Color Fg, Color Bg) Fountain = (new(124, 226, 255), new(20, 42, 62));
    public static readonly (Color Fg, Color Bg) Campfire = (new(255, 166, 62), new(44, 22, 12));
    public static readonly (Color Fg, Color Bg) Monument = (new(212, 218, 232), new(26, 30, 42));
    public static readonly (Color Fg, Color Bg) Palisade = (new(152, 98, 56), new(32, 18, 12));
    public static readonly (Color Fg, Color Bg) EnemyBanner = (new(236, 68, 74), new(36, 16, 18));
    public static readonly (Color Fg, Color Bg) CaveFloor = (new(124, 132, 142), new(18, 20, 26));
    public static readonly (Color Fg, Color Bg) CaveWall = (new(84, 92, 104), new(12, 14, 18));
    public static readonly (Color Fg, Color Bg) Cliff = (new(146, 154, 164), new(22, 26, 34));
    public static readonly (Color Fg, Color Bg) Altar = (new(222, 138, 255), new(32, 16, 46));
    public static readonly (Color Fg, Color Bg) FlowerBed = (new(244, 142, 206), new(16, 36, 24));
    public static readonly (Color Fg, Color Bg) Door = (new(202, 154, 92), new(34, 24, 15));
    public static readonly (Color Fg, Color Bg) MineRail = (new(178, 188, 202), new(22, 24, 30));
    public static readonly (Color Fg, Color Bg) Dock = (new(186, 138, 86), new(14, 38, 62));
    public static readonly (Color Fg, Color Bg) VoidAir = (new(28, 44, 62), new(8, 14, 24));

    public static Color FromHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;

        var span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
            span = span[1..];

        if (span.Length == 6 &&
            byte.TryParse(span[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(span[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(span[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return new Color(r, g, b);
        }

        if (span.Length == 3 &&
            byte.TryParse(span[0..1], System.Globalization.NumberStyles.HexNumber, null, out var r3) &&
            byte.TryParse(span[1..2], System.Globalization.NumberStyles.HexNumber, null, out var g3) &&
            byte.TryParse(span[2..3], System.Globalization.NumberStyles.HexNumber, null, out var b3))
        {
            return new Color((byte)(r3 * 17), (byte)(g3 * 17), (byte)(b3 * 17));
        }

        return fallback;
    }
}
