using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Atlas RGBA 32-bit em proporção e perspectiva oblíqua 3/4 estilo Tibia:
/// - Terrenos 32×32 com 4 quadros/variações orgânicas (grama detalhada, paralelepípedos, água ondulante,
///   lava borbulhante, pranchas, areia, neve, pântano, cerejeiras, cogumelos, cinzas, abismo, pontes e escadas)
/// - Objetos e arquitetura 3/4 em 32×48 (16px de projeção vertical sobre o tile traseiro, igual ao Tibia!)
///   com 4 quadros fluidos de animação para árvores, fogueiras, fontes, waystones, cristais, portais e bandeiras
/// - Texturas auxiliares de sombra suave, luz radial dinâmica e partículas ambientes 60 FPS.
/// </summary>
public sealed partial class TibiaTerrainAtlas : IDisposable
{
    public const int TileSize = 32;
    public const int PropWidth = 32;
    public const int PropHeight = 48;
    public const int GiantPropWidth = 64;
    public const int GiantPropHeight = 96;
    public const int FramesPerTile = 4;

    public Texture2D GroundTexture { get; }
    public Texture2D PropsTexture { get; }
    public Texture2D ConnectedWallsTexture { get; }
    public Texture2D ConnectedGroundTexture { get; }
    public Texture2D GiantPropsTexture { get; }
    public Texture2D LightHaloTexture { get; }
    public Texture2D ShadowEllipseTexture { get; }
    public Texture2D WhitePixelTexture { get; }

    private readonly Dictionary<TileType, int> _groundRowByTile = new();
    private readonly Dictionary<PropKind, int> _propRowByKind = new();
    private readonly Dictionary<ConnectedWallKind, int> _connectedWallRows = new();
    private readonly Dictionary<ConnectedGroundKind, int> _connectedGroundRows = new();
    private readonly Dictionary<GiantPropKind, int> _giantPropRows = new();

    public enum ConnectedWallKind
    {
        StoneWall,
        WoodWall,
        CaveWall,
        Palisade,
        Cliff
    }

    public enum ConnectedGroundKind
    {
        Road,
        Bridge,
        MineRail
    }

    public enum GiantPropKind
    {
        GiantTreeOak,
        GiantTreeCherry,
        GiantTreePine,
        GiantTreeSwamp,
        GiantTreeMushroom,
        GiantMountain,
        GiantVolcanicMountain
    }

    public enum PropKind
    {
        StoneWall,
        WoodWall,
        CaveWall,
        Cliff,
        Mountain,
        Palisade,
        Door,
        TreeOak,
        TreePine,
        TreeCherry,
        TreePalm,
        TreeDead,
        TreeMushroom,
        TreeSwamp,
        Campfire,
        Fountain,
        Waystone,
        TreasureChest,
        Crystal,
        Monument,
        Altar,
        EnemyBanner,
        DungeonPortal,
        CorpseRibcage,
        BattleSwords,
        EventBeacon
    }

    public TibiaTerrainAtlas(GraphicsDevice device)
    {
        GroundTexture = BuildGroundAtlas().ToTexture2D(device);
        PropsTexture = BuildPropsAtlas().ToTexture2D(device);
        ConnectedWallsTexture = BuildConnectedWallsAtlas().ToTexture2D(device);
        ConnectedGroundTexture = BuildConnectedGroundAtlas().ToTexture2D(device);
        GiantPropsTexture = BuildGiantPropsAtlas().ToTexture2D(device);
        LightHaloTexture = BuildLightHaloCanvas().ToTexture2D(device);
        ShadowEllipseTexture = BuildShadowEllipseCanvas().ToTexture2D(device);

        var px = new TibiaPixelCanvas(1, 1);
        px.SetPixel(0, 0, Color.White);
        WhitePixelTexture = px.ToTexture2D(device);
    }

    public Rectangle GetGroundSourceRect(TileType tile, int variantOrFrame)
    {
        var row = _groundRowByTile.TryGetValue(tile, out var r) ? r : 0;
        var col = ((variantOrFrame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * TileSize, row * TileSize, TileSize, TileSize);
    }

    public Rectangle GetPropSourceRect(PropKind kind, int frame)
    {
        var row = _propRowByKind.TryGetValue(kind, out var r) ? r : 0;
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * PropWidth, row * PropHeight, PropWidth, PropHeight);
    }

    public static bool HasOverhangingProp(TileType tile) => tile is
        TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Cliff or
        TileType.Mountain or TileType.Palisade or TileType.Door or TileType.Tree or
        TileType.Campfire or TileType.Fountain or TileType.Waystone or TileType.TreasureChest or
        TileType.Crystal or TileType.Monument or TileType.Altar or TileType.EnemyBanner or
        TileType.DungeonPortal;

    public static PropKind PickPropForTile(TileType tile, BiomeType biome) => tile switch
    {
        TileType.StoneWall => PropKind.StoneWall,
        TileType.WoodWall => PropKind.WoodWall,
        TileType.CaveWall => PropKind.CaveWall,
        TileType.Cliff => PropKind.Cliff,
        TileType.Mountain => PropKind.Mountain,
        TileType.Palisade => PropKind.Palisade,
        TileType.Door => PropKind.Door,
        TileType.Tree => biome switch
        {
            BiomeType.CherryBlossom => PropKind.TreeCherry,
            BiomeType.Tundra or BiomeType.FrozenPeaks => PropKind.TreePine,
            BiomeType.Desert or BiomeType.Savanna => PropKind.TreePalm,
            BiomeType.MushroomGrove => PropKind.TreeMushroom,
            BiomeType.Swamp => PropKind.TreeSwamp,
            BiomeType.CursedGraveyard or BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss => PropKind.TreeDead,
            _ => PropKind.TreeOak
        },
        TileType.Campfire => PropKind.Campfire,
        TileType.Fountain => PropKind.Fountain,
        TileType.Waystone => PropKind.Waystone,
        TileType.TreasureChest => PropKind.TreasureChest,
        TileType.Crystal => PropKind.Crystal,
        TileType.Monument => PropKind.Monument,
        TileType.Altar => PropKind.Altar,
        TileType.EnemyBanner => PropKind.EnemyBanner,
        TileType.DungeonPortal => PropKind.DungeonPortal,
        _ => PropKind.StoneWall
    };

    /// <summary>
    /// Retorna o piso base desenhado DEBAIXO de um objeto 3/4 (ex.: grama debaixo de uma árvore,
    /// piso da vila debaixo de uma fonte/waystone, solo da caverna debaixo de um cristal).
    /// </summary>
    public static TileType GetUnderlyingGroundForProp(TileType propTile, BiomeType biome)
    {
        if (propTile is TileType.Fountain or TileType.Waystone or TileType.Door && biome == BiomeType.Town)
            return TileType.TownFloor;

        return biome switch
        {
            BiomeType.Town => TileType.TownFloor,
            BiomeType.Desert => TileType.Sand,
            BiomeType.Savanna => TileType.SavannaGrass,
            BiomeType.Swamp => TileType.Swamp,
            BiomeType.Tundra or BiomeType.FrozenPeaks => TileType.Snow,
            BiomeType.CherryBlossom => TileType.CherryGround,
            BiomeType.MushroomGrove => TileType.MushroomFloor,
            BiomeType.CursedGraveyard => TileType.GraveyardSoil,
            BiomeType.Jungle => TileType.JungleFloor,
            BiomeType.Volcano or BiomeType.Ashlands => TileType.AshGround,
            BiomeType.ArcaneRuins => TileType.RuinsFloor,
            BiomeType.CorruptedAbyss => TileType.AbyssGround,
            BiomeType.CrystalCavern => TileType.CaveFloor,
            BiomeType.PvpFrontier => TileType.PvpGround,
            _ => TileType.Grass
        };
    }

    private TibiaPixelCanvas BuildGroundAtlas()
    {
        TileType[] groundTiles =
        [
            TileType.Grass, TileType.Road, TileType.TownFloor, TileType.HouseFloor,
            TileType.DungeonFloor, TileType.RuinsFloor, TileType.Water, TileType.DeepWater,
            TileType.Lava, TileType.Sand, TileType.Swamp, TileType.Snow,
            TileType.CherryGround, TileType.MushroomFloor, TileType.SavannaGrass, TileType.GraveyardSoil,
            TileType.JungleFloor, TileType.AshGround, TileType.AbyssGround, TileType.PvpGround,
            TileType.CaveFloor, TileType.Bridge, TileType.Dock, TileType.MineRail,
            TileType.FlowerBed, TileType.TrapTile, TileType.StairsUp, TileType.StairsDown,
            TileType.VoidAir
        ];

        var atlas = new TibiaPixelCanvas(FramesPerTile * TileSize, groundTiles.Length * TileSize);

        for (var row = 0; row < groundTiles.Length; row++)
        {
            var tile = groundTiles[row];
            _groundRowByTile[tile] = row;

            for (var frame = 0; frame < FramesPerTile; frame++)
            {
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                PaintGroundTile(cell, tile, frame);
                atlas.BlitFrom(cell, frame * TileSize, row * TileSize);
            }
        }

        return atlas;
    }

    private static void PaintGroundTile(TibiaPixelCanvas c, TileType tile, int f)
    {
        var seed = ((int)tile * 997) + (f * 131);

        switch (tile)
        {
            case TileType.Grass:
                // Grama clássica estilo Tibia: base verde rica + tufos de 3 tons + pedrinhas/trevos ocasionais
                c.FillRectNoisy(0, 0, 32, 32, new Color(66, 126, 46), 9, seed);
                for (var i = 0; i < 22; i++)
                {
                    var gx = TibiaPixelCanvas.PixelHash(i, 1, seed) % 28 + 2;
                    var gy = TibiaPixelCanvas.PixelHash(i, 2, seed) % 28 + 2;
                    c.SetPixel(gx, gy, new Color(46, 94, 34));
                    c.SetPixel(gx, gy - 1, new Color(92, 162, 58));
                    c.SetPixel(gx + 1, gy - 1, new Color(114, 184, 70));
                    if (i % 4 == 0)
                        c.SetPixel(gx - 1, gy - 2, new Color(132, 198, 82));
                }
                if (f == 2)
                {
                    c.SetPixel(10, 12, new Color(248, 224, 96));
                    c.SetPixel(11, 12, new Color(255, 246, 180));
                    c.SetPixel(23, 22, new Color(240, 240, 250));
                }
                else if (f == 3)
                {
                    c.FillRect(18, 14, 3, 2, new Color(128, 124, 114));
                    c.SetPixel(18, 14, new Color(164, 160, 150));
                }
                break;

            case TileType.Road:
                // Estrada de terra batida e pedrinhas estilo Tibia
                c.FillRectNoisy(0, 0, 32, 32, new Color(156, 126, 86), 11, seed);
                for (var i = 0; i < 26; i++)
                {
                    var rx = TibiaPixelCanvas.PixelHash(i, 3, seed) % 29 + 1;
                    var ry = TibiaPixelCanvas.PixelHash(i, 4, seed) % 29 + 1;
                    var bright = (i & 1) == 0;
                    c.SetPixel(rx, ry, bright ? new Color(188, 160, 116) : new Color(118, 92, 60));
                    if (i % 5 == 0)
                    {
                        c.SetPixel(rx + 1, ry, new Color(172, 152, 122));
                        c.SetPixel(rx, ry + 1, new Color(102, 82, 54));
                    }
                }
                break;

            case TileType.TownFloor:
                // Lajes de pedra clássicas de Thais/Carlin (4 blocos chanfrados por tile 32×32!)
                PaintFlagstones(c, new Color(152, 148, 138), new Color(184, 180, 170), new Color(96, 92, 84), new Color(72, 68, 62), seed, brickSize: 16);
                break;

            case TileType.HouseFloor:
                // Tábuas de carvalho quente com junções e pregos
                c.FillRectNoisy(0, 0, 32, 32, new Color(142, 98, 56), 7, seed);
                for (var y = 0; y < 32; y += 8)
                {
                    c.DrawLine(0, y, 31, y, new Color(84, 54, 28));
                    c.DrawLine(0, y + 1, 31, y + 1, new Color(168, 120, 72));
                    var jointX = ((y / 8) * 11 + 7) % 28 + 2;
                    c.DrawLine(jointX, y, jointX, y + 7, new Color(84, 54, 28));
                    c.SetPixel(jointX - 2, y + 3, new Color(62, 42, 24));
                    c.SetPixel(jointX + 2, y + 5, new Color(62, 42, 24));
                }
                break;

            case TileType.DungeonFloor:
                // Lajes escuras de masmorra com fissuras e musgo sutil
                PaintFlagstones(c, new Color(72, 74, 84), new Color(96, 98, 112), new Color(46, 48, 56), new Color(30, 32, 40), seed, brickSize: 16);
                if (f % 2 == 1)
                {
                    c.SetPixel(6, 15, new Color(54, 96, 52));
                    c.SetPixel(7, 15, new Color(70, 118, 64));
                }
                break;

            case TileType.RuinsFloor:
                // Mármore antigo trincado com musgo
                PaintFlagstones(c, new Color(128, 126, 118), new Color(158, 156, 146), new Color(86, 84, 78), new Color(56, 58, 52), seed, brickSize: 16);
                c.DrawLine(6, 5, 13, 12, new Color(52, 54, 48));
                c.DrawLine(19, 22, 26, 27, new Color(52, 54, 48));
                c.SetPixel(14, 15, new Color(66, 116, 56));
                c.SetPixel(15, 16, new Color(86, 138, 68));
                break;

            case TileType.Water:
                PaintAnimatedWater(c, new Color(34, 112, 174), new Color(54, 144, 206), new Color(142, 214, 248), f, seed);
                break;

            case TileType.DeepWater:
                PaintAnimatedWater(c, new Color(18, 62, 126), new Color(28, 86, 158), new Color(96, 166, 224), f, seed);
                break;

            case TileType.Lava:
                // Magma animado borbulhante com crosta de basalto e veias incandescentes!
                c.FillRectNoisy(0, 0, 32, 32, new Color(196, 54, 16), 14, seed);
                var phase = f * 8;
                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var wave = MathF.Sin((x + phase) * 0.28f) + MathF.Cos((y - phase * 0.5f) * 0.32f);
                        if (wave > 1.15f)
                            c.SetPixel(x, y, new Color(255, 232, 92));
                        else if (wave > 0.65f)
                            c.SetPixel(x, y, new Color(255, 144, 34));
                        else if (wave < -1.1f)
                            c.SetPixel(x, y, new Color(68, 22, 14));
                    }
                }
                c.FillCircle(8 + ((f * 5) % 16), 12 + ((f * 3) % 12), 2.2f, new Color(255, 248, 160));
                break;

            case TileType.Sand:
                c.FillRectNoisy(0, 0, 32, 32, new Color(216, 186, 118), 8, seed);
                for (var y = 4; y < 30; y += 9)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var wy = y + (int)(MathF.Sin((x + f * 6) * 0.25f) * 1.6f);
                        c.SetPixel(x, wy, new Color(236, 210, 146));
                        c.SetPixel(x, wy + 1, new Color(186, 154, 92));
                    }
                }
                break;

            case TileType.Swamp:
                c.FillRectNoisy(0, 0, 32, 32, new Color(62, 86, 48), 9, seed);
                c.FillEllipse(16, 16, 10, 7, new Color(46, 72, 42));
                c.FillEllipse(14, 15, 6, 4, new Color(72, 114, 58));
                // Bolha animada do pântano
                var bx = 11 + ((f * 3) % 10);
                var by = 14 + (f % 2);
                c.DrawRing(bx, by, 2.2f, 1.0f, new Color(138, 194, 96));
                break;

            case TileType.Snow:
                c.FillRectNoisy(0, 0, 32, 32, new Color(224, 238, 248), 6, seed);
                c.FillEllipse(10, 12, 8, 4, new Color(242, 250, 255));
                c.FillEllipse(22, 24, 7, 4, new Color(192, 214, 232));
                c.SetPixel(7 + (f * 6) % 24, 8 + (f * 5) % 20, Color.White);
                break;

            case TileType.CherryGround:
                c.FillRectNoisy(0, 0, 32, 32, new Color(78, 134, 62), 8, seed);
                for (var i = 0; i < 14; i++)
                {
                    var px = TibiaPixelCanvas.PixelHash(i, 7, seed) % 28 + 2;
                    var py = TibiaPixelCanvas.PixelHash(i, 8, seed) % 28 + 2;
                    c.SetPixel(px, py, (i & 1) == 0 ? new Color(248, 166, 206) : new Color(255, 206, 230));
                    c.SetPixel(px + 1, py, new Color(236, 132, 184));
                }
                break;

            case TileType.MushroomFloor:
                c.FillRectNoisy(0, 0, 32, 32, new Color(76, 62, 104), 9, seed);
                c.FillCircle(9, 12, 3f, new Color(156, 82, 214));
                c.SetPixel(8, 11, new Color(238, 186, 255));
                c.FillCircle(23, 22, 2.5f, new Color(76, 204, 186));
                c.SetPixel(22, 21, new Color(188, 255, 244));
                break;

            case TileType.SavannaGrass:
                c.FillRectNoisy(0, 0, 32, 32, new Color(172, 146, 64), 10, seed);
                for (var i = 0; i < 18; i++)
                {
                    var gx = TibiaPixelCanvas.PixelHash(i, 5, seed) % 28 + 2;
                    var gy = TibiaPixelCanvas.PixelHash(i, 6, seed) % 28 + 2;
                    c.SetPixel(gx, gy, new Color(128, 104, 42));
                    c.SetPixel(gx, gy - 1, new Color(214, 188, 92));
                }
                break;

            case TileType.GraveyardSoil:
                c.FillRectNoisy(0, 0, 32, 32, new Color(72, 66, 82), 9, seed);
                c.FillRect(12, 18, 4, 2, new Color(114, 108, 124));
                c.DrawLine(6, 9, 11, 12, new Color(48, 42, 58));
                break;

            case TileType.JungleFloor:
                c.FillRectNoisy(0, 0, 32, 32, new Color(36, 98, 42), 10, seed);
                for (var i = 0; i < 16; i++)
                {
                    var jx = TibiaPixelCanvas.PixelHash(i, 11, seed) % 26 + 3;
                    var jy = TibiaPixelCanvas.PixelHash(i, 12, seed) % 26 + 3;
                    c.DrawLine(jx - 2, jy, jx + 2, jy - 2, new Color(64, 148, 56));
                    c.SetPixel(jx, jy - 1, new Color(96, 182, 74));
                }
                break;

            case TileType.AshGround:
                c.FillRectNoisy(0, 0, 32, 32, new Color(64, 58, 60), 9, seed);
                c.SetPixel(8 + (f * 3) % 16, 10 + (f * 5) % 14, new Color(248, 108, 36));
                c.SetPixel(22 - (f * 2) % 12, 22, new Color(255, 168, 52));
                break;

            case TileType.AbyssGround:
                c.FillRectNoisy(0, 0, 32, 32, new Color(36, 22, 52), 8, seed);
                c.DrawLine(4, 10, 16, 18, new Color(168, 54, 224));
                c.DrawLine(16, 18, 27, 14, new Color(214, 96, 255));
                c.SetPixel(16, 18, new Color(255, 196, 255));
                break;

            case TileType.PvpGround:
                PaintFlagstones(c, new Color(116, 78, 74), new Color(146, 102, 96), new Color(76, 46, 46), new Color(48, 26, 28), seed, brickSize: 16);
                break;

            case TileType.CaveFloor:
                c.FillRectNoisy(0, 0, 32, 32, new Color(102, 92, 82), 11, seed);
                for (var i = 0; i < 14; i++)
                {
                    var rx = TibiaPixelCanvas.PixelHash(i, 19, seed) % 26 + 3;
                    var ry = TibiaPixelCanvas.PixelHash(i, 20, seed) % 26 + 3;
                    c.FillRect(rx, ry, 3, 2, new Color(132, 120, 106));
                    c.SetPixel(rx + 2, ry + 1, new Color(70, 62, 54));
                }
                break;

            case TileType.Bridge:
                // Ponte de madeira detalhada 3/4 com pranchas, parafusos e corrimões laterais
                c.FillRectNoisy(0, 0, 32, 32, new Color(148, 104, 58), 7, seed);
                for (var x = 0; x < 32; x += 6)
                {
                    c.DrawLine(x, 2, x, 29, new Color(82, 52, 26));
                    c.DrawLine(x + 1, 2, x + 1, 29, new Color(178, 130, 78));
                }
                c.FillRect(0, 0, 32, 3, new Color(108, 72, 38));
                c.DrawLine(0, 0, 31, 0, new Color(184, 138, 86));
                c.FillRect(0, 29, 32, 3, new Color(92, 60, 30));
                c.DrawLine(0, 31, 31, 31, new Color(52, 32, 16));
                break;

            case TileType.Dock:
                PaintAnimatedWater(c, new Color(28, 92, 148), new Color(46, 124, 184), new Color(122, 194, 232), f, seed);
                c.FillRectNoisy(2, 2, 28, 28, new Color(134, 96, 58), 7, seed);
                for (var y = 2; y < 30; y += 7)
                    c.DrawLine(2, y, 29, y, new Color(76, 50, 26));
                c.FillRect(2, 2, 4, 4, new Color(88, 60, 34));
                c.FillRect(26, 2, 4, 4, new Color(88, 60, 34));
                c.FillRect(2, 26, 4, 4, new Color(88, 60, 34));
                c.FillRect(26, 26, 4, 4, new Color(88, 60, 34));
                break;

            case TileType.MineRail:
                PaintGroundTile(c, TileType.CaveFloor, f);
                for (var y = 3; y < 30; y += 6)
                    c.FillRect(6, y, 20, 2, new Color(112, 76, 42));
                c.FillRect(9, 0, 2, 32, new Color(176, 186, 198));
                c.FillRect(21, 0, 2, 32, new Color(176, 186, 198));
                c.DrawLine(9, 0, 9, 31, new Color(224, 234, 246));
                c.DrawLine(21, 0, 21, 31, new Color(224, 234, 246));
                break;

            case TileType.FlowerBed:
                PaintGroundTile(c, TileType.Grass, 0);
                var sway = (f == 1 || f == 2) ? 1 : 0;
                Color[] petals = [new(244, 72, 86), new(252, 214, 62), new(102, 174, 255), new(246, 146, 224), new(255, 246, 220)];
                (int X, int Y)[] pts = [(7, 8), (18, 7), (25, 13), (11, 19), (21, 23), (7, 25)];
                for (var i = 0; i < pts.Length; i++)
                {
                    var fx = pts[i].X + (i % 2 == 0 ? sway : -sway);
                    var fy = pts[i].Y;
                    c.DrawLine(fx, fy + 1, fx, fy + 4, new Color(42, 108, 38));
                    var pCol = petals[(i + f) % petals.Length];
                    c.FillCircle(fx, fy, 2.1f, pCol);
                    c.SetPixel(fx, fy, new Color(255, 244, 150));
                }
                break;

            case TileType.TrapTile:
                PaintGroundTile(c, TileType.DungeonFloor, 0);
                c.FillRect(7, 7, 18, 18, new Color(62, 66, 76));
                c.DrawLine(7, 7, 24, 7, new Color(122, 128, 142));
                c.DrawLine(7, 24, 24, 24, new Color(34, 36, 44));
                // Pontas metálicas discretas
                int[] sp = [10, 16, 22];
                foreach (var sy in sp)
                    foreach (var sx in sp)
                    {
                        c.SetPixel(sx, sy, new Color(214, 220, 232));
                        c.SetPixel(sx, sy + 1, new Color(124, 52, 52));
                    }
                break;

            case TileType.StairsUp:
                // Escadaria 3/4 de pedra SUBINDO (degraus claros crescentes + corrimão lateral)
                c.FillRect(0, 0, 32, 32, new Color(76, 74, 70));
                for (var step = 0; step < 6; step++)
                {
                    var sy = 2 + (step * 5);
                    var shade = 198 - (step * 14);
                    c.FillRect(4, sy, 24, 4, new Color(shade, shade - 4, shade - 10));
                    c.DrawLine(4, sy, 27, sy, new Color(Math.Min(255, shade + 28), Math.Min(255, shade + 24), Math.Min(255, shade + 18)));
                    c.DrawLine(4, sy + 4, 27, sy + 4, new Color(46, 44, 42));
                }
                c.FillRect(1, 0, 3, 32, new Color(138, 134, 126));
                c.FillRect(28, 0, 3, 32, new Color(102, 98, 92));
                // Seta dourada discreta indicando subida
                c.DrawLine(16, 6, 12, 10, new Color(255, 224, 96));
                c.DrawLine(16, 6, 20, 10, new Color(255, 224, 96));
                c.DrawLine(16, 6, 16, 13, new Color(255, 224, 96));
                break;

            case TileType.StairsDown:
                // Escadaria 3/4 de pedra DESCENDO para a escuridão do subsolo!
                c.FillRect(0, 0, 32, 32, new Color(18, 18, 24));
                c.FillRect(2, 2, 28, 28, new Color(24, 24, 32));
                for (var step = 0; step < 5; step++)
                {
                    var sy = 4 + (step * 5);
                    var shade = 148 - (step * 24);
                    c.FillRect(5 + step, sy, 22 - (step * 2), 4, new Color(shade, shade - 2, shade + 4));
                    c.DrawLine(5 + step, sy, 26 - step, sy, new Color(shade + 26, shade + 24, shade + 28));
                }
                // Moldura de pedra ao redor do alçapão
                c.DrawLine(2, 2, 29, 2, new Color(156, 152, 144));
                c.DrawLine(2, 2, 2, 29, new Color(132, 128, 120));
                c.DrawLine(29, 2, 29, 29, new Color(72, 70, 68));
                c.DrawLine(2, 29, 29, 29, new Color(72, 70, 68));
                break;

            case TileType.VoidAir:
                c.FillRectNoisy(0, 0, 32, 32, new Color(24, 34, 56), 5, seed);
                if (f % 2 == 0)
                    c.FillEllipse(16, 16, 9, 4, new Color(36, 50, 78, 160));
                break;

            default:
                PaintGroundTile(c, TileType.Grass, f);
                break;
        }
    }

    private static void PaintFlagstones(TibiaPixelCanvas c, Color baseCol, Color hiCol, Color darkCol, Color mortarCol, int seed, int brickSize)
    {
        c.FillRectNoisy(0, 0, 32, 32, baseCol, 7, seed);
        for (var y = 0; y < 32; y += brickSize)
        {
            var offset = ((y / brickSize) & 1) == 1 ? brickSize / 2 : 0;
            c.DrawLine(0, y, 31, y, mortarCol);
            c.DrawLine(0, y + 1, 31, y + 1, hiCol);
            c.DrawLine(0, Math.Min(31, y + brickSize - 1), 31, Math.Min(31, y + brickSize - 1), darkCol);

            for (var x = offset; x < 32; x += brickSize)
            {
                c.DrawLine(x, y, x, Math.Min(31, y + brickSize - 1), mortarCol);
                if (x + 1 < 32)
                    c.DrawLine(x + 1, y + 1, x + 1, Math.Min(31, y + brickSize - 2), hiCol);
            }
        }
    }

    private static void PaintAnimatedWater(TibiaPixelCanvas c, Color deep, Color mid, Color foam, int frame, int seed)
    {
        c.FillRectNoisy(0, 0, 32, 32, deep, 6, seed);
        var shift = frame * 8;
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var wave = MathF.Sin(((x + shift) * 0.25f) + (y * 0.12f)) + MathF.Cos((y * 0.35f) - (shift * 0.1f));
                if (wave > 0.7f)
                    c.SetPixel(x, y, mid);
                if (wave > 1.38f && ((x + y + frame) % 3 == 0))
                    c.SetPixel(x, y, foam);
            }
        }
        // Reflexo especular deslizante
        var glX = (6 + frame * 7) % 24;
        var glY = (8 + frame * 5) % 24;
        c.DrawLine(glX, glY, glX + 4, glY, foam);
        c.SetPixel(glX + 2, glY - 1, Color.White);
    }

    private TibiaPixelCanvas BuildPropsAtlas()
    {
        var allProps = Enum.GetValues<PropKind>();
        var atlas = new TibiaPixelCanvas(FramesPerTile * PropWidth, allProps.Length * PropHeight);

        for (var row = 0; row < allProps.Length; row++)
        {
            var kind = allProps[row];
            _propRowByKind[kind] = row;
            for (var frame = 0; frame < FramesPerTile; frame++)
            {
                var cell = new TibiaPixelCanvas(PropWidth, PropHeight);
                PaintProp(cell, kind, frame);
                atlas.BlitFrom(cell, frame * PropWidth, row * PropHeight);
            }
        }

        return atlas;
    }

    private static void PaintProp(TibiaPixelCanvas c, PropKind kind, int f)
    {
        var outline = new Color(24, 20, 18);
        switch (kind)
        {
            case PropKind.StoneWall:
                // Muralha 3/4 de pedra estilo Tibia (topo em y=10..20 + face frontal tijolada em y=20..47)
                c.DrawTibia34Block(0, 10, 32, 11, 27, new Color(156, 154, 148), new Color(118, 116, 112), new Color(78, 76, 74), outline);
                for (var y = 21; y < 46; y += 6)
                {
                    c.DrawLine(1, y, 28, y, new Color(68, 66, 64));
                    var off = ((y / 6) & 1) == 0 ? 7 : 14;
                    for (var x = off; x < 28; x += 12)
                        c.DrawLine(x, y, x, Math.Min(46, y + 5), new Color(68, 66, 64));
                }
                // Ameias sutis no topo
                c.FillRect(3, 8, 8, 3, new Color(172, 170, 164));
                c.FillRect(18, 8, 8, 3, new Color(172, 170, 164));
                break;

            case PropKind.WoodWall:
                c.DrawTibia34Block(0, 12, 32, 10, 26, new Color(148, 96, 52), new Color(122, 78, 42), new Color(78, 48, 24), outline);
                // Vigas verticais + reboco creme medieval (enxaimel estilo Venore/Thais!)
                c.FillRect(4, 24, 22, 19, new Color(204, 188, 156));
                c.DrawLine(4, 24, 25, 42, new Color(96, 62, 32), 2);
                c.DrawLine(25, 24, 4, 42, new Color(96, 62, 32), 2);
                c.FillRect(2, 22, 3, 24, new Color(86, 54, 28));
                c.FillRect(26, 22, 3, 24, new Color(74, 46, 22));
                break;

            case PropKind.CaveWall:
                c.FillCircleShaded(16, 30, 16, new Color(118, 104, 90), new Color(82, 72, 62), new Color(48, 42, 36));
                c.FillRect(0, 18, 32, 30, new Color(74, 64, 56));
                c.FillRectNoisy(1, 12, 30, 35, new Color(84, 74, 64), 14, 441);
                c.FillRectNoisy(2, 10, 26, 11, new Color(114, 102, 88), 10, 442);
                c.DrawLine(6, 22, 14, 36, new Color(46, 40, 36));
                c.DrawLine(21, 20, 26, 34, new Color(46, 40, 36));
                break;

            case PropKind.Cliff:
                c.DrawTibia34Block(0, 8, 32, 12, 28, new Color(138, 124, 102), new Color(96, 84, 68), new Color(60, 52, 42), outline);
                for (var x = 4; x < 28; x += 6)
                    c.DrawLine(x, 20, x - 2, 46, new Color(56, 48, 38));
                break;

            case PropKind.Mountain:
                // Pico montanhoso 3/4 com cume nevado!
                for (var y = 4; y < 47; y++)
                {
                    var halfW = Math.Clamp((int)((y - 3) * 0.48f), 1, 15);
                    for (var x = 16 - halfW; x <= 16 + halfW; x++)
                    {
                        var isSnow = y < 16 + (TibiaPixelCanvas.PixelHash(x, 1, 77) % 4);
                        var isLit = x < 16;
                        var col = isSnow
                            ? (isLit ? new Color(244, 250, 255) : new Color(188, 206, 226))
                            : (isLit ? new Color(134, 122, 110) : new Color(78, 70, 64));
                        c.SetPixel(x, y, col);
                    }
                }
                c.AddOutlineInRect(0, 2, 32, 46, outline);
                break;

            case PropKind.Palisade:
                for (var sx = 2; sx <= 26; sx += 6)
                {
                    c.FillRect(sx, 16, 5, 30, new Color(128, 86, 46));
                    c.FillRect(sx, 16, 2, 30, new Color(164, 116, 66));
                    c.DrawLine(sx + 2, 11, sx, 16, new Color(178, 134, 84), 2);
                    c.DrawLine(sx + 2, 11, sx + 4, 16, new Color(94, 60, 30));
                }
                c.FillRect(0, 26, 32, 3, new Color(96, 64, 34));
                c.FillRect(0, 38, 32, 3, new Color(84, 54, 28));
                c.AddOutlineInRect(0, 9, 32, 39, outline);
                break;

            case PropKind.Door:
                c.DrawTibia34Block(0, 12, 32, 8, 28, new Color(136, 132, 126), new Color(102, 98, 94), new Color(72, 68, 66), outline);
                c.FillRect(7, 21, 18, 26, new Color(138, 88, 44));
                c.FillCircle(16, 22, 9, new Color(138, 88, 44));
                for (var x = 10; x <= 22; x += 4)
                    c.DrawLine(x, 16, x, 46, new Color(94, 58, 28));
                c.FillRect(7, 27, 18, 2, new Color(68, 72, 80));
                c.FillRect(7, 39, 18, 2, new Color(68, 72, 80));
                c.FillCircle(21, 33, 1.5f, new Color(246, 206, 86)); // Maçaneta dourada!
                break;

            case PropKind.TreeOak:
                PaintTree(c, new Color(118, 76, 40), new Color(82, 50, 26), new Color(116, 192, 68), new Color(66, 138, 44), new Color(36, 84, 28), f);
                break;
            case PropKind.TreeCherry:
                PaintTree(c, new Color(102, 66, 52), new Color(68, 42, 34), new Color(255, 198, 224), new Color(238, 132, 182), new Color(172, 72, 126), f);
                break;
            case PropKind.TreePine:
                PaintPineTree(c, f);
                break;
            case PropKind.TreePalm:
                PaintPalmTree(c, f);
                break;
            case PropKind.TreeDead:
                PaintDeadTree(c);
                break;
            case PropKind.TreeMushroom:
                PaintGiantMushroom(c, f);
                break;
            case PropKind.TreeSwamp:
                PaintSwampTree(c, f);
                break;

            case PropKind.Campfire:
                // Anel de pedras + lenha cruzada + chamas vivas de 4 quadros!
                c.DrawRing(16, 36, 10, 7, new Color(128, 124, 118));
                c.DrawLine(8, 39, 24, 32, new Color(118, 72, 36), 3);
                c.DrawLine(8, 32, 24, 39, new Color(92, 54, 26), 3);
                var fh = 9 + (f % 3) * 2;
                var fxOff = (f == 1 ? -1 : (f == 3 ? 1 : 0));
                c.FillEllipse(16 + fxOff, 32 - fh * 0.25f, 7, fh * 0.7f, new Color(228, 62, 18));
                c.FillEllipse(16 - fxOff * 0.5f, 32 - fh * 0.15f, 5, fh * 0.55f, new Color(255, 148, 28));
                c.FillEllipse(16, 33, 3, fh * 0.35f, new Color(255, 242, 132));
                // Fagulhas subindo!
                c.SetPixel(13 + (f * 2), 20 - (f * 3), new Color(255, 212, 86));
                c.SetPixel(19 - f, 16 - ((f + 2) % 4) * 3, new Color(255, 162, 54));
                break;

            case PropKind.Fountain:
                // Chafariz de mármore 3/4 com jatos de água azuis animados!
                c.FillEllipseShaded(16, 36, 13, 8, new Color(214, 212, 206), new Color(168, 166, 160), new Color(112, 110, 106));
                c.FillEllipse(16, 35, 10, 5.5f, new Color(46, 138, 208));
                c.FillRect(13, 18, 6, 17, new Color(196, 194, 188));
                c.FillEllipseShaded(16, 18, 7, 3.5f, new Color(228, 226, 220), new Color(176, 174, 168), new Color(122, 120, 116));
                var jetY = 12 + (f % 2);
                c.DrawLine(16, 17, 16, jetY, new Color(142, 224, 255), 2);
                c.DrawLine(16, jetY, 10, 26 + (f % 3), new Color(98, 194, 248));
                c.DrawLine(16, jetY, 22, 26 + ((f + 1) % 3), new Color(98, 194, 248));
                c.SetPixel(11 + f * 3, 35, Color.White);
                c.SetPixel(21 - f * 2, 37, new Color(188, 240, 255));
                c.AddOutlineInRect(1, 10, 30, 36, outline);
                break;

            case PropKind.Waystone:
                // Obelisco Rúnico de Teleporte estilo Minecraft/Tibia com runas orbitando!
                c.FillEllipseShaded(16, 40, 11, 5, new Color(148, 152, 162), new Color(104, 108, 118), new Color(64, 68, 78));
                c.FillRect(10, 12, 12, 28, new Color(96, 104, 118));
                c.FillRect(10, 12, 5, 28, new Color(138, 148, 166));
                c.DrawLine(16, 6, 10, 13, new Color(162, 172, 190), 2);
                c.DrawLine(16, 6, 21, 13, new Color(82, 90, 104), 2);
                // Runas brilhantes pulsando
                var glow = f is 1 or 2 ? new Color(132, 255, 255) : new Color(56, 212, 248);
                c.FillRect(14, 16, 4, 4, glow);
                c.FillRect(15, 23, 2, 7, glow);
                c.SetPixel(16, 17, Color.White);
                // Partícula rúnica orbitando
                var ang = f * (MathF.PI * 0.5f);
                var ox = (int)(16 + MathF.Cos(ang) * 10);
                var oy = (int)(22 + MathF.Sin(ang) * 4);
                c.FillCircle(ox, oy, 1.8f, new Color(255, 232, 124));
                c.AddOutlineInRect(4, 5, 24, 41, outline);
                break;

            case PropKind.TreasureChest:
                c.DrawTibia34Block(5, 22, 22, 8, 14, new Color(168, 108, 48), new Color(132, 80, 34), new Color(88, 52, 22), outline);
                // Faixas douradas e fechadura
                c.FillRect(8, 22, 3, 22, new Color(238, 192, 62));
                c.FillRect(21, 22, 3, 22, new Color(238, 192, 62));
                c.FillRect(14, 29, 4, 5, new Color(255, 224, 96));
                c.SetPixel(16, 31, new Color(46, 30, 14));
                if (f is 1 or 2)
                {
                    c.SetPixel(10, 24, Color.White);
                    c.SetPixel(22, 25, Color.White);
                }
                break;

            case PropKind.Crystal:
                var cHi = f % 2 == 0 ? new Color(186, 246, 255) : new Color(232, 252, 255);
                var cMid = new Color(72, 196, 244);
                var cDark = new Color(36, 104, 172);
                c.DrawLine(16, 10, 10, 38, cHi, 4);
                c.DrawLine(16, 10, 21, 38, cDark, 4);
                c.FillRect(12, 18, 8, 22, cMid);
                c.FillRect(12, 16, 4, 24, cHi);
                // Cristais menores laterais
                c.DrawLine(9, 24, 7, 40, cMid, 3);
                c.DrawLine(23, 22, 25, 40, cDark, 3);
                c.SetPixel(14, 15, Color.White);
                c.AddOutlineInRect(4, 8, 24, 35, new Color(20, 42, 76));
                break;

            case PropKind.Monument:
                c.DrawTibia34Block(6, 34, 20, 4, 9, new Color(172, 170, 164), new Color(132, 130, 124), new Color(88, 86, 82), outline);
                // Estátua heroica esculpida
                c.FillRect(12, 18, 8, 16, new Color(168, 166, 160));
                c.FillRect(12, 18, 3, 16, new Color(206, 204, 198));
                c.FillCircleShaded(16, 13, 4, new Color(214, 212, 206), new Color(168, 166, 160), new Color(114, 112, 108));
                c.DrawLine(21, 11, 21, 32, new Color(216, 224, 234), 2); // Espada da estátua!
                c.AddOutlineInRect(5, 8, 22, 39, outline);
                break;

            case PropKind.Altar:
                c.DrawTibia34Block(4, 22, 24, 8, 14, new Color(188, 182, 174), new Color(136, 130, 124), new Color(92, 86, 82), outline);
                c.FillRect(10, 24, 12, 18, new Color(168, 36, 48)); // Pano carmesim do altar
                c.FillRect(14, 26, 4, 12, new Color(246, 204, 76)); // Símbolo dourado
                // Duas velas acesas animadas!
                c.FillRect(7, 17, 2, 6, new Color(246, 238, 214));
                c.FillRect(23, 17, 2, 6, new Color(246, 238, 214));
                c.SetPixel(7 + (f % 2), 15, new Color(255, 224, 92));
                c.SetPixel(23 + ((f + 1) % 2), 15, new Color(255, 224, 92));
                break;

            case PropKind.EnemyBanner:
                c.FillRect(14, 8, 3, 38, new Color(118, 82, 46));
                c.FillCircle(15, 7, 2.5f, new Color(232, 188, 62));
                var wave = (f == 1 ? 1 : (f == 3 ? -1 : 0));
                c.FillRect(17, 11, 11, 14, new Color(188, 28, 38));
                c.FillRect(17, 11 + wave, 11, 4, new Color(224, 52, 58));
                c.FillRect(20, 15, 4, 5, new Color(248, 226, 150)); // Crânio/emblema
                c.AddOutlineInRect(12, 4, 18, 43, outline);
                break;

            case PropKind.DungeonPortal:
                c.DrawRing(16, 28, 12, 9, new Color(128, 124, 138));
                c.FillCircle(16, 28, 9, new Color(56, 22, 108));
                c.DrawRing(16, 28, 8 - (f % 2), 5 - (f % 2), new Color(164, 76, 255));
                c.FillCircle(16, 28, 3.5f + (f % 2) * 0.8f, new Color(118, 232, 255));
                c.SetPixel(16, 28, Color.White);
                break;

            case PropKind.CorpseRibcage:
                c.FillEllipse(16, 36, 10, 6, new Color(112, 22, 26, 190));
                c.FillCircle(12, 34, 3.5f, new Color(228, 222, 206));
                c.SetPixel(11, 34, outline); c.SetPixel(13, 34, outline);
                c.DrawLine(15, 36, 23, 36, new Color(214, 208, 192), 2);
                c.DrawLine(17, 33, 17, 39, new Color(214, 208, 192));
                c.DrawLine(20, 33, 20, 39, new Color(214, 208, 192));
                c.AddOutlineInRect(6, 28, 20, 16, outline);
                break;

            case PropKind.BattleSwords:
                var shift = f % 2;
                c.DrawLine(7 + shift, 39, 24 - shift, 14, new Color(216, 226, 238), 3);
                c.DrawLine(24 - shift, 39, 7 + shift, 14, new Color(216, 226, 238), 3);
                c.FillCircle(16, 26, 3 + shift, new Color(255, 224, 92));
                c.SetPixel(16, 26, Color.White);
                c.AddOutlineInRect(4, 11, 24, 32, outline);
                break;

            case PropKind.EventBeacon:
                var beamW = 4 + (f % 2) * 2;
                c.FillRect(16 - beamW / 2, 0, beamW, 44, new Color(255, 208, 72, 130));
                c.FillRect(15, 0, 2, 44, new Color(255, 248, 200, 220));
                c.DrawRing(16, 38, 10 + (f % 3), 8 + (f % 3), new Color(255, 112, 238));
                break;
        }
    }

    private static void PaintTree(TibiaPixelCanvas c, Color trunkLit, Color trunkDark, Color leafLit, Color leafMid, Color leafDark, int f)
    {
        var sway = f == 1 ? 1 : (f == 3 ? -1 : 0);
        // Tronco robusto com raízes em perspectiva 3/4
        c.FillRect(13, 28, 6, 16, trunkDark);
        c.FillRect(13, 28, 3, 16, trunkLit);
        c.DrawLine(13, 42, 9, 45, trunkLit, 2);
        c.DrawLine(18, 42, 22, 45, trunkDark, 2);
        // Copa 3D em 3 camadas ricas de folhagem!
        c.FillCircleShaded(10 + sway, 22, 8.5f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(22 + sway, 22, 8.5f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(16 + sway, 15, 10.5f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(16 + sway, 25, 8.5f, leafLit, leafMid, leafDark);
        // Detalhes de folhas iluminadas
        c.SetPixel(12 + sway, 10, TibiaPixelCanvas.AdjustBrightness(leafLit, 26));
        c.SetPixel(15 + sway, 12, TibiaPixelCanvas.AdjustBrightness(leafLit, 26));
        c.SetPixel(9 + sway, 18, TibiaPixelCanvas.AdjustBrightness(leafLit, 22));
        c.AddOutlineInRect(1, 3, 30, 44, new Color(22, 34, 18));
    }

    private static void PaintPineTree(TibiaPixelCanvas c, int f)
    {
        var sway = f == 1 ? 1 : 0;
        c.FillRect(14, 34, 4, 11, new Color(102, 68, 42));
        for (var layer = 0; layer < 3; layer++)
        {
            var topY = 6 + (layer * 9);
            var h = 13;
            for (var dy = 0; dy < h; dy++)
            {
                var hw = (int)(dy * (0.85f + layer * 0.15f)) + 1;
                for (var x = 16 - hw + sway; x <= 16 + hw + sway; x++)
                {
                    var col = dy < 4
                        ? new Color(228, 244, 255) // Neve nos galhos!
                        : (x < 16 ? new Color(64, 128, 86) : new Color(36, 82, 58));
                    c.SetPixel(x, topY + dy, col);
                }
            }
        }
        c.AddOutlineInRect(1, 4, 30, 43, new Color(18, 34, 28));
    }

    private static void PaintPalmTree(TibiaPixelCanvas c, int f)
    {
        var sway = f == 1 ? 1 : (f == 3 ? -1 : 0);
        c.DrawLine(15, 44, 17, 20, new Color(156, 112, 64), 4);
        c.DrawLine(14, 44, 16, 20, new Color(192, 146, 88), 2);
        c.DrawLine(17, 19, 5 + sway, 15, new Color(92, 166, 56), 3);
        c.DrawLine(17, 19, 28 + sway, 16, new Color(66, 134, 42), 3);
        c.DrawLine(17, 19, 9 + sway, 10, new Color(118, 194, 72), 3);
        c.DrawLine(17, 19, 25 + sway, 11, new Color(86, 158, 52), 3);
        c.DrawLine(17, 19, 16 + sway, 26, new Color(72, 142, 46), 3);
        c.FillCircle(15, 21, 2.2f, new Color(122, 76, 36));
        c.FillCircle(19, 21, 2.2f, new Color(102, 62, 28));
        c.AddOutlineInRect(2, 7, 28, 39, new Color(28, 38, 18));
    }

    private static void PaintDeadTree(TibiaPixelCanvas c)
    {
        c.DrawLine(16, 44, 16, 20, new Color(84, 72, 68), 4);
        c.DrawLine(15, 44, 15, 22, new Color(118, 104, 98), 2);
        c.DrawLine(16, 24, 7, 14, new Color(96, 82, 78), 2);
        c.DrawLine(16, 22, 25, 13, new Color(74, 62, 58), 2);
        c.DrawLine(11, 18, 9, 10, new Color(108, 94, 88), 1);
        c.DrawLine(21, 17, 24, 9, new Color(84, 72, 68), 1);
        c.AddOutlineInRect(4, 7, 24, 39, new Color(24, 20, 22));
    }

    private static void PaintGiantMushroom(TibiaPixelCanvas c, int f)
    {
        c.FillRect(12, 26, 8, 18, new Color(216, 206, 192));
        c.FillRect(12, 26, 3, 18, new Color(242, 236, 224));
        c.FillEllipseShaded(16, 21, 13, 9, new Color(206, 98, 248), new Color(148, 56, 206), new Color(92, 32, 142));
        var glow = f is 1 or 2 ? new Color(172, 255, 244) : new Color(108, 228, 216);
        c.FillCircle(11, 18, 2.2f, glow);
        c.FillCircle(20, 17, 2f, glow);
        c.FillCircle(16, 23, 1.8f, glow);
        c.AddOutlineInRect(2, 10, 28, 36, new Color(36, 16, 54));
    }

    private static TibiaPixelCanvas BuildLightHaloCanvas()
    {
        var c = new TibiaPixelCanvas(64, 64);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var dx = (x - 31.5f) / 31.5f;
                var dy = (y - 31.5f) / 31.5f;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= 1f) continue;
                var a = MathF.Pow(1f - d, 2.1f);
                c.SetPixel(x, y, new Color(255, 255, 255, (int)(a * 170f)));
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildShadowEllipseCanvas()
    {
        var c = new TibiaPixelCanvas(32, 16);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var dx = (x - 15.5f) / 13.5f;
                var dy = (y - 7.5f) / 6.0f;
                var d2 = dx * dx + dy * dy;
                if (d2 >= 1f) continue;
                var a = (1f - d2) * 0.48f;
                c.SetPixel(x, y, new Color(0, 0, 0, (int)(a * 255f)));
            }
        }
        return c;
    }

    public void Dispose()
    {
        GroundTexture.Dispose();
        PropsTexture.Dispose();
        ConnectedWallsTexture.Dispose();
        ConnectedGroundTexture.Dispose();
        GiantPropsTexture.Dispose();
        LightHaloTexture.Dispose();
        ShadowEllipseTexture.Dispose();
        WhitePixelTexture.Dispose();
    }
}
