using SadRogue.Primitives;

namespace Slopia.Client.UI;

/// <summary>
/// Paleta de cores inspirada em Caves of Qud: fundo abissal azul-ardósia (#0A1118),
/// molduras turquesa/aço, acentos âmbar/latão e luminância alta para entidades.
/// </summary>
public static class QudTheme
{
    public static readonly Color VoidBg = new(10, 17, 24);
    public static readonly Color PanelBg = new(14, 23, 31);
    public static readonly Color HeaderBg = new(21, 37, 48);
    public static readonly Color HoverBg = new(34, 66, 80);
    public static readonly Color SelectedBg = new(44, 78, 86);
    public static readonly Color DangerBg = new(68, 18, 22);

    public static readonly Color BorderTeal = new(74, 128, 134);
    public static readonly Color BorderBright = new(122, 206, 196);
    public static readonly Color BorderGold = new(214, 168, 72);
    public static readonly Color BorderCrimson = new(206, 72, 78);
    public static readonly Color BorderViolet = new(166, 114, 214);

    public static readonly Color TextPrimary = new(209, 224, 222);
    public static readonly Color TextMuted = new(118, 146, 152);
    public static readonly Color TextDim = new(74, 98, 106);

    public static readonly Color AccentCyan = new(114, 214, 210);
    public static readonly Color AccentGold = new(235, 192, 82);
    public static readonly Color AccentAmber = new(224, 142, 68);
    public static readonly Color AccentEmerald = new(102, 204, 118);
    public static readonly Color AccentCobalt = new(96, 168, 236);
    public static readonly Color AccentCrimson = new(232, 84, 84);
    public static readonly Color AccentMagenta = new(206, 118, 226);

    // Cores de terreno Caves of Qud (Foreground, Background)
    public static readonly (Color Fg, Color Bg) Grass = (new(72, 142, 92), new(12, 24, 19));
    public static readonly (Color Fg, Color Bg) GrassAlt = (new(92, 162, 102), new(12, 24, 19));
    public static readonly (Color Fg, Color Bg) Tree = (new(76, 178, 98), new(14, 30, 22));
    public static readonly (Color Fg, Color Bg) Water = (new(82, 178, 226), new(14, 38, 62));
    public static readonly (Color Fg, Color Bg) StoneWall = (new(124, 150, 164), new(24, 36, 46));
    public static readonly (Color Fg, Color Bg) Road = (new(178, 144, 94), new(28, 22, 16));
    public static readonly (Color Fg, Color Bg) TownFloor = (new(126, 144, 146), new(18, 27, 34));
    public static readonly (Color Fg, Color Bg) PvpGround = (new(182, 74, 74), new(32, 13, 16));
    public static readonly (Color Fg, Color Bg) DungeonPortal = (new(196, 120, 252), new(26, 14, 42));
    public static readonly (Color Fg, Color Bg) Swamp = (new(128, 162, 68), new(18, 26, 15));
    public static readonly (Color Fg, Color Bg) Sand = (new(212, 174, 102), new(34, 27, 15));
    public static readonly (Color Fg, Color Bg) Mountain = (new(164, 182, 192), new(24, 32, 40));
    public static readonly (Color Fg, Color Bg) DungeonFloor = (new(92, 114, 128), new(13, 18, 25));
    public static readonly (Color Fg, Color Bg) TreasureChest = (new(242, 198, 72), new(34, 26, 14));
    public static readonly (Color Fg, Color Bg) TrapTile = (new(236, 102, 72), new(30, 16, 16));
}
