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
    public const int PropWidth = 64;
    public const int PropHeight = 64;
    public const int DecorCellSize = 64;
    public const int GiantPropWidth = 64;
    public const int GiantPropHeight = 96;
    public const int HdScale = 2;
    public const int HdTileSize = TileSize * HdScale;
    public const int HdPropWidth = PropWidth * HdScale;
    public const int HdPropHeight = PropHeight * HdScale;
    public const int HdDecorSize = DecorCellSize * HdScale;
    public const int HdGiantPropWidth = GiantPropWidth * HdScale;
    public const int HdGiantPropHeight = GiantPropHeight * HdScale;
    public const int FramesPerTile = 4;
    public const int GroundColumns = 16; // Matriz completa 4×4 (PatternX × PatternY) nativa dos pisos do Tibia!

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
        DoorWood,
        DoorVertical,
        DoorVerticalWood,
        TreeOak,
        TreePine,
        TreeCherry,
        TreePalm,
        TreeDead,
        TreeMushroom,
        TreeSwamp,
        Campfire,
        Forge,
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
        var isFullTibia = Slopia.Core.Sprites.OtspSpritePack.Preferred?.IsFullTibiaClientPack == true;

        // No modo cliente Tibia completo (pixelart/), preserva 100% os pixels originais 32×32 e 64×64
        // desenhados à mão (ZERO downsampling de 64×64->32×48 e ZERO filtro que borra a grama/pedra)!
        GroundTexture = (isFullTibia
            ? BuildGroundAtlas().UpscaleExact2x()
            : BuildGroundAtlas().UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.18f, wrapEdges: true)).ToTexture2D(device);
        PropsTexture = (isFullTibia
            ? BuildPropsAtlas().UpscaleExact2x()
            : BuildPropsAtlas().UpscaleToHd25D(PropWidth, PropHeight, reliefStrength: 0.22f)).ToTexture2D(device);
        ConnectedWallsTexture = (isFullTibia
            ? BuildConnectedWallsAtlas().UpscaleExact2x()
            : BuildConnectedWallsAtlas().UpscaleToHd25D(PropWidth, PropHeight, reliefStrength: 0.22f)).ToTexture2D(device);
        ConnectedGroundTexture = (isFullTibia
            ? BuildConnectedGroundAtlas().UpscaleExact2x()
            : BuildConnectedGroundAtlas().UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.18f)).ToTexture2D(device);
        TerrainTransitionsTexture = BuildTerrainTransitionsAtlas().ToTexture2D(device);
        ShoreEdgeTransitionsTexture = BuildShoreEdgeTransitionsAtlas().ToTexture2D(device);
        GiantPropsTexture = (isFullTibia
            ? BuildGiantPropsAtlas().UpscaleExact2x()
            : BuildGiantPropsAtlas().UpscaleToHd25D(GiantPropWidth, GiantPropHeight, reliefStrength: 0.22f)).ToTexture2D(device);
        DecorTexture = (isFullTibia
            ? BuildDecorAtlas().UpscaleExact2x()
            : BuildDecorAtlas().UpscaleToHd25D(DecorCellSize, DecorCellSize, reliefStrength: 0.22f)).ToTexture2D(device);
        RoofsTexture = (isFullTibia
            ? BuildRoofsAtlas().UpscaleExact2x()
            : BuildRoofsAtlas().UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.14f)).ToTexture2D(device);
        WallArchTexture = (isFullTibia
            ? BuildWallArchAtlas().UpscaleExact2x()
            : BuildWallArchAtlas().UpscaleToHd25D(TileSize, TileSize, reliefStrength: 0.14f)).ToTexture2D(device);
        LightHaloTexture = BuildLightHaloCanvas().ToTexture2D(device);
        ShadowEllipseTexture = BuildShadowEllipseCanvas().ToTexture2D(device);

        var px = new TibiaPixelCanvas(1, 1);
        px.SetPixel(0, 0, Color.White);
        WhitePixelTexture = px.ToTexture2D(device);
    }

    public Rectangle GetGroundSourceRect(TileType tile, int variantOrFrame)
    {
        var row = _groundRowByTile.TryGetValue(tile, out var r) ? r : 0;
        var col = ((variantOrFrame % GroundColumns) + GroundColumns) % GroundColumns;
        return new Rectangle(col * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
    }

    public Rectangle GetPropSourceRect(PropKind kind, int frame)
    {
        var row = _propRowByKind.TryGetValue(kind, out var r) ? r : 0;
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * HdPropWidth, row * HdPropHeight, HdPropWidth, HdPropHeight);
    }

    public static bool HasOverhangingProp(TileType tile) => tile is
        TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Cliff or
        TileType.Mountain or TileType.Palisade or TileType.Door or TileType.Tree or
        TileType.Campfire or TileType.Forge or TileType.Fountain or TileType.Waystone or TileType.TreasureChest or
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
        TileType.Forge => PropKind.Forge,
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
        // Flores e árvores NUNCA nascem sobre pedra/madeira/lajes — sempre sobre solo natural coerente!
        if (propTile is TileType.FlowerBed or TileType.Tree)
        {
            return biome switch
            {
                BiomeType.CherryBlossom => TileType.CherryGround,
                BiomeType.Jungle => TileType.JungleFloor,
                BiomeType.Savanna => TileType.SavannaGrass,
                BiomeType.Swamp => TileType.Swamp,
                BiomeType.MushroomGrove => TileType.MushroomFloor,
                BiomeType.Tundra or BiomeType.FrozenPeaks => propTile == TileType.FlowerBed ? TileType.Grass : TileType.Snow,
                BiomeType.Desert => propTile == TileType.FlowerBed ? TileType.Grass : TileType.Sand,
                BiomeType.CursedGraveyard => propTile == TileType.FlowerBed ? TileType.Grass : TileType.GraveyardSoil,
                BiomeType.Volcano or BiomeType.Ashlands => propTile == TileType.FlowerBed ? TileType.Grass : TileType.AshGround,
                BiomeType.CorruptedAbyss => propTile == TileType.FlowerBed ? TileType.Grass : TileType.AbyssGround,
                _ => TileType.Grass
            };
        }

        if (propTile is TileType.Fountain or TileType.Waystone or TileType.Door or TileType.Forge && biome == BiomeType.Town)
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

        var atlas = new TibiaPixelCanvas(GroundColumns * TileSize, groundTiles.Length * TileSize);

        for (var row = 0; row < groundTiles.Length; row++)
        {
            var tile = groundTiles[row];
            _groundRowByTile[tile] = row;

            for (var frame = 0; frame < GroundColumns; frame++)
            {
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                PaintGroundTile(cell, tile, frame);
                atlas.BlitFrom(cell, frame * TileSize, row * TileSize);
            }
        }

        return atlas;
    }

    private const float Tau32 = (MathF.PI * 2f) / 32f;

    public static bool HasTransparentGroundOverlay(TileType tile) => tile is
        TileType.FlowerBed or TileType.TrapTile or TileType.StairsUp or TileType.StairsDown;

    private static void PaintGroundTile(TibiaPixelCanvas c, TileType tile, int f)
    {
        if (TryPaintOtspGroundTile(c, tile, f))
            return;

        var seed = ((int)tile * 997) + (f * 131);

        switch (tile)
        {
            case TileType.Grass:
                // Grama 100% seamless estilo Tibia: ondas exatamente periódicas em 32px (Tau32) e mesma tonalidade nas bordas em todas variantes!
                c.FillRectNoisy(0, 0, 32, 32, new Color(64, 124, 46), 5, 701);
                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var patch = MathF.Sin(x * Tau32) * MathF.Cos(y * Tau32) + MathF.Sin((x + y) * Tau32) * 0.45f;
                        var d = TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f;
                        if (patch + d * 0.50f > 0.36f)
                            c.BlendPixel(x, y, new Color(86, 150, 54, 96));
                        else if (patch + d * 0.50f < -0.36f)
                            c.BlendPixel(x, y, new Color(44, 90, 34, 96));
                    }
                }
                for (var i = 0; i < 20; i++)
                {
                    var gx = TibiaPixelCanvas.PixelHash(i, 1, seed) % 24 + 4;
                    var gy = TibiaPixelCanvas.PixelHash(i, 2, seed) % 24 + 4;
                    c.SetPixel(gx, gy, new Color(38, 78, 28));
                    c.SetPixel(gx + 1, gy, new Color(48, 94, 36));
                    c.SetPixel(gx, gy - 1, new Color(92, 164, 58));
                    c.SetPixel(gx + 1, gy - 1, new Color(118, 188, 72));
                    if (i % 3 == 0)
                        c.SetPixel(gx - 1, gy - 2, new Color(142, 208, 88));
                }
                if (f == 2)
                {
                    c.SetPixel(10, 12, new Color(248, 224, 96));
                    c.SetPixel(11, 12, new Color(255, 248, 186));
                    c.SetPixel(10, 13, new Color(48, 96, 36));
                    c.SetPixel(22, 21, new Color(240, 242, 255));
                }
                else if (f == 3)
                {
                    c.FillRect(18, 14, 3, 2, new Color(118, 114, 106));
                    c.SetPixel(18, 14, new Color(168, 164, 154));
                    c.SetPixel(20, 15, new Color(76, 74, 68));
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
                // Magma animado 100% periódico em 32px (ZERO divisória entre tiles de lava!)
                c.FillRectNoisy(0, 0, 32, 32, new Color(196, 54, 16), 9, 911);
                var phase = f * 8;
                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var wave = MathF.Sin((x + phase) * Tau32) + MathF.Cos((y - phase) * Tau32) + 0.5f * MathF.Sin((x - y + phase) * Tau32);
                        var d = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.25f;
                        var v = wave + d;
                        if (v > 1.20f)
                            c.SetPixel(x, y, new Color(255, 234, 98));
                        else if (v > 0.55f)
                            c.SetPixel(x, y, new Color(255, 144, 34));
                        else if (v < -1.05f)
                            c.SetPixel(x, y, new Color(72, 24, 16));
                    }
                }
                c.FillCircle(10 + ((f * 4) % 12), 14 + ((f * 3) % 8), 2.0f, new Color(255, 248, 160));
                break;

            case TileType.Sand:
                // Areia 100% periódica em 32px (ondulações das dunas emendam sem costura de um tile ao outro!)
                c.FillRectNoisy(0, 0, 32, 32, new Color(216, 186, 118), 6, 922);
                for (var y = 4; y < 30; y += 8)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var wy = (y + (int)MathF.Round(MathF.Sin(x * Tau32) * 1.4f)) & 31;
                        c.SetPixel(x, wy, new Color(236, 210, 146));
                        c.SetPixel(x, (wy + 1) & 31, new Color(186, 154, 92));
                    }
                }
                if (f == 2)
                {
                    c.FillRect(14, 15, 2, 2, new Color(178, 148, 92));
                    c.SetPixel(14, 15, new Color(238, 218, 164));
                }
                break;

            case TileType.Swamp:
                // Solo pantanoso contínuo e periódico (sem círculo repetido no meio criando grade!)
                c.FillRectNoisy(0, 0, 32, 32, new Color(60, 84, 46), 6, 933);
                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var v = MathF.Sin(x * Tau32) * MathF.Sin(y * Tau32) + 0.5f * MathF.Cos((x + y) * Tau32);
                        var d = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.35f;
                        if (v + d > 0.42f)
                            c.BlendPixel(x, y, new Color(78, 118, 56, 130));
                        else if (v + d < -0.42f)
                            c.BlendPixel(x, y, new Color(38, 62, 36, 130));
                    }
                }
                var bx = 11 + ((f * 3) % 10);
                var by = 14 + (f % 3);
                c.DrawRing(bx, by, 2.0f, 1.0f, new Color(138, 194, 96));
                break;

            case TileType.Snow:
                // Neve fofa 100% periódica em 32px sem elipses cortadas na borda
                c.FillRectNoisy(0, 0, 32, 32, new Color(224, 238, 248), 4, 944);
                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        var drift = MathF.Sin((x + y * 0.5f) * Tau32);
                        var d = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.4f;
                        if (drift + d > 0.45f)
                            c.BlendPixel(x, y, new Color(244, 250, 255, 135));
                        else if (drift + d < -0.45f)
                            c.BlendPixel(x, y, new Color(190, 212, 232, 135));
                    }
                }
                c.SetPixel(8 + (f * 5) % 16, 10 + (f * 4) % 14, Color.White);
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
                // Overlay transparente de flores e talos — assenta sobre o piso real ao redor (Grass, CherryGround, etc.)!
                var sway = (f == 1 || f == 2) ? 1 : 0;
                Color[] petals = [new(244, 72, 86), new(252, 214, 62), new(102, 174, 255), new(246, 146, 224), new(255, 246, 220)];
                (int X, int Y)[] pts = [(7, 8), (18, 7), (25, 13), (11, 19), (21, 23), (7, 25)];
                for (var i = 0; i < pts.Length; i++)
                {
                    var fx = pts[i].X + (i % 2 == 0 ? sway : -sway);
                    var fy = pts[i].Y;
                    c.DrawLine(fx, fy + 1, fx, fy + 4, new Color(36, 98, 32));
                    c.SetPixel(fx - 1, fy + 3, new Color(56, 136, 46));
                    var pCol = petals[(i + f) % petals.Length];
                    c.FillCircle(fx, fy, 2.1f, pCol);
                    c.SetPixel(fx, fy, new Color(255, 244, 150));
                }
                break;

            case TileType.TrapTile:
                // Overlay transparente de armadilha metálica — assenta perfeitamente sobre o piso real da sala!
                c.FillRect(7, 7, 18, 18, new Color(56, 60, 70, 225));
                c.DrawLine(7, 7, 24, 7, new Color(128, 134, 148));
                c.DrawLine(7, 7, 7, 24, new Color(110, 116, 128));
                c.DrawLine(7, 24, 24, 24, new Color(30, 32, 40));
                c.DrawLine(24, 7, 24, 24, new Color(30, 32, 40));
                int[] sp = [10, 16, 22];
                foreach (var sy in sp)
                    foreach (var sx in sp)
                    {
                        c.SetPixel(sx, sy, new Color(220, 226, 238));
                        c.SetPixel(sx, sy + 1, new Color(124, 52, 52));
                    }
                break;

            case TileType.StairsUp:
                // Escadaria 3/4 SUBINDO com margem transparente nas bordas (encaixa em HouseFloor, TownFloor, CaveFloor ou Grass!)
                c.FillRect(3, 2, 26, 28, new Color(76, 74, 70));
                for (var step = 0; step < 5; step++)
                {
                    var sy = 4 + (step * 5);
                    var shade = 202 - (step * 15);
                    c.FillRect(6, sy, 20, 4, new Color(shade, shade - 4, shade - 10));
                    c.DrawLine(6, sy, 25, sy, new Color(Math.Min(255, shade + 28), Math.Min(255, shade + 24), Math.Min(255, shade + 18)));
                    c.DrawLine(6, sy + 4, 25, sy + 4, new Color(46, 44, 42));
                }
                c.FillRect(3, 2, 3, 28, new Color(142, 138, 130));
                c.FillRect(26, 2, 3, 28, new Color(98, 94, 88));
                c.DrawLine(3, 2, 28, 2, new Color(34, 32, 30));
                c.DrawLine(3, 29, 28, 29, new Color(34, 32, 30));
                // Seta dourada discreta indicando subida
                c.DrawLine(16, 7, 12, 11, new Color(255, 224, 96));
                c.DrawLine(16, 7, 20, 11, new Color(255, 224, 96));
                c.DrawLine(16, 7, 16, 14, new Color(255, 224, 96));
                break;

            case TileType.StairsDown:
                // Escadaria / alçapão 3/4 DESCENDO com borda transparente externa para harmonizar com o chão ao redor!
                c.FillRect(3, 3, 26, 26, new Color(20, 20, 28));
                for (var step = 0; step < 5; step++)
                {
                    var sy = 5 + (step * 4);
                    var shade = 148 - (step * 24);
                    c.FillRect(6 + step, sy, 20 - (step * 2), 3, new Color(shade, shade - 2, shade + 4));
                    c.DrawLine(6 + step, sy, 25 - step, sy, new Color(shade + 26, shade + 24, shade + 28));
                }
                c.DrawLine(3, 3, 28, 3, new Color(156, 152, 144));
                c.DrawLine(3, 3, 3, 28, new Color(132, 128, 120));
                c.DrawLine(28, 3, 28, 28, new Color(64, 62, 60));
                c.DrawLine(3, 28, 28, 28, new Color(64, 62, 60));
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
        // Água 100% periódica em 32px (Tau32): ondas contínuas sem nenhuma linha divisória entre tiles de mar/rio!
        c.FillRectNoisy(0, 0, 32, 32, deep, 4, 955);
        var shift = frame * 8;
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var wave = MathF.Sin((x + shift) * Tau32 + (y * Tau32)) + MathF.Cos((y * 2f * Tau32) - (shift * Tau32));
                var d = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.28f;
                var v = wave + d;
                if (v > 0.62f)
                    c.SetPixel(x, y, mid);
                if (v > 1.48f && ((x + y) & 1) == 0)
                    c.SetPixel(x, y, foam);
            }
        }
        // Reflexo especular deslizante dentro do interior seguro
        var glX = 6 + ((frame * 5) % 16);
        var glY = 8 + ((frame * 4) % 14);
        c.DrawLine(glX, glY, glX + 3, glY, foam);
        c.SetPixel(glX + 1, glY - 1, Color.White);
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
                if (!TryPaintOtspProp(cell, kind, frame))
                {
                    var legacy = new TibiaPixelCanvas(32, 48);
                    PaintProp(legacy, kind, frame);
                    legacy.RefinePixelArtInRect(1, 1, 30, 46, applyInternalAA: true);
                    cell.BlitFrom(legacy, 32, 16);
                }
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
                // Montanha facetada 3/4 estilo Tibia: 2 cristas rochosas assimétricas, plano iluminado NW, sombra SE, fendas e neve!
                for (var y = 4; y < 47; y++)
                {
                    var progress = (y - 4) / 42f;
                    var leftEdge = 15 - (int)(progress * 14.5f) + ((TibiaPixelCanvas.PixelHash(y / 3, 1, 88) % 3) - 1);
                    var rightEdge = 16 + (int)(progress * 14.8f) + ((TibiaPixelCanvas.PixelHash(y / 3, 2, 88) % 3) - 1);
                    var ridgeX = 15 + (int)(MathF.Sin(progress * 4.2f) * 2.2f);
                    leftEdge = Math.Clamp(leftEdge, 1, 15);
                    rightEdge = Math.Clamp(rightEdge, 16, 30);

                    for (var x = leftEdge; x <= rightEdge; x++)
                    {
                        var snowLine = 14 + (int)(MathF.Sin(x * 0.55f) * 2.5f) + (TibiaPixelCanvas.PixelHash(x, 3, 77) % 3);
                        var isSnow = y < snowLine;
                        var distFromRidge = (x - ridgeX) / Math.Max(1f, (rightEdge - leftEdge) * 0.5f);
                        var dither = (TibiaPixelCanvas.BayerThreshold(x, y) - 0.5f) * 0.22f;
                        var n = ((TibiaPixelCanvas.PixelHash(x, y, 311) % 15) - 7);

                        Color col;
                        if (isSnow)
                        {
                            var s = -distFromRidge + dither;
                            col = s > 0.15f ? new Color(246, 252, 255) : (s > -0.25f ? new Color(210, 226, 240) : new Color(164, 186, 212));
                        }
                        else
                        {
                            var s = -distFromRidge - (progress * 0.18f) + dither;
                            if (s > 0.38f) col = new Color(162, 150, 134);
                            else if (s > 0.02f) col = new Color(128, 118, 106);
                            else if (s > -0.35f) col = new Color(88, 82, 76);
                            else col = new Color(56, 52, 52);
                            col = TibiaPixelCanvas.AdjustBrightness(col, n);
                        }
                        c.SetPixel(x, y, col);
                    }
                }
                // Fendas rochosas profundas + crista secundária à esquerda
                c.DrawLine(15, 16, 10, 34, new Color(46, 42, 42));
                c.DrawLine(16, 17, 22, 36, new Color(42, 38, 40));
                c.DrawLine(14, 16, 9, 33, new Color(172, 162, 146, 160));
                // Base de cascalho/musgo ancorando a montanha ao chão
                for (var bx = 3; bx < 29; bx += 4)
                    c.FillEllipse(bx, 45, 2.2f, 1.4f, bx < 16 ? new Color(112, 104, 92) : new Color(66, 60, 56));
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
                PaintHorizontalDoor(c, isWoodWall: false, outline);
                break;

            case PropKind.DoorWood:
                PaintHorizontalDoor(c, isWoodWall: true, outline);
                break;

            case PropKind.DoorVertical:
                PaintVerticalDoor(c, isWoodWall: false, outline);
                break;

            case PropKind.DoorVerticalWood:
                PaintVerticalDoor(c, isWoodWall: true, outline);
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

            case PropKind.Forge:
                // Fornalha de alvenaria de pedra 3/4 com chaminé, brasas acesas animadas e bigorna metálica!
                c.FillRect(4, 20, 24, 22, new Color(92, 90, 96));
                c.FillRect(4, 20, 9, 22, new Color(124, 122, 128));
                c.FillRect(22, 20, 6, 22, new Color(62, 60, 66));
                // Chaminé superior em pedra escurecida
                c.FillRect(9, 6, 14, 15, new Color(76, 74, 80));
                c.FillRect(9, 6, 5, 15, new Color(104, 102, 108));
                c.FillRect(7, 5, 18, 3, new Color(138, 136, 142));
                // Boca arqueada da fornalha com brasas e fogo pulsante
                c.FillRect(9, 26, 14, 12, new Color(34, 18, 14));
                var forgeGlow = (f % 2 == 0) ? 1 : 0;
                c.FillEllipse(16, 35, 6, 3.2f, new Color(214, 58, 18));
                c.FillEllipse(16 + (f == 1 ? -1 : (f == 3 ? 1 : 0)), 33 - forgeGlow, 4.5f, 3.5f, new Color(255, 146, 26));
                c.FillEllipse(16, 34, 2.5f, 2f, new Color(255, 238, 128));
                // Bigorna metálica encostada à frente/direita
                c.FillRect(18, 38, 10, 4, new Color(86, 94, 108));
                c.FillRect(19, 37, 8, 2, new Color(156, 166, 182));
                c.FillRect(21, 41, 4, 4, new Color(58, 64, 76));
                // Fumaça leve saindo da chaminé
                c.SetPixel(14 + (f % 3), 3 - (f % 2), new Color(180, 182, 190, 180));
                c.SetPixel(17 - (f % 2), 2, new Color(150, 154, 164, 160));
                c.AddOutlineInRect(3, 4, 26, 42, outline);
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
                // Pedra de Teleporte (Waystone) com acabamento claro em pixel-art 3/4
                var wLight = new Color(255, 255, 255);
                var wMid = new Color(238, 240, 246);
                var wDark = new Color(196, 200, 212);
                var wRidge = new Color(176, 180, 194);

                // Base esculpida
                c.FillCircleShaded(11.5f, 38.5f, 5.2f, wLight, wMid, wDark);
                c.FillCircleShaded(20.5f, 38.5f, 5.2f, wLight, wMid, wDark);

                // Coluna central
                c.FillRect(11, 14, 10, 24, wMid);
                c.FillRect(11, 14, 3, 24, wLight);
                c.FillRect(18, 14, 3, 24, wDark);
                c.DrawLine(12, 16, 12, 35, Color.White);

                // Capitel arredondado
                c.FillEllipseShaded(16f, 11.5f, 6.2f, 5.2f, wLight, wMid, wDark);
                c.DrawLine(11, 15, 20, 15, wRidge);
                c.SetPixel(16, 7, wRidge);
                c.SetPixel(16, 8, wRidge);
                c.SetPixel(14, 9, Color.White);

                // Partícula mágica orbitando
                var ang = f * (MathF.PI * 0.5f);
                var ox = (int)(16 + MathF.Cos(ang) * 10);
                var oy = (int)(22 + MathF.Sin(ang) * 4);
                c.FillCircle(ox, oy, 1.5f, f is 1 or 2 ? Color.White : new Color(180, 242, 255));
                c.AddOutlineInRect(4, 4, 24, 42, outline);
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

    private static void PaintHorizontalDoor(TibiaPixelCanvas c, bool isWoodWall, Color outline)
    {
        // Moldura/batente conectado horizontalmente às paredes Oeste-Leste (passagem Norte <-> Sul)
        var topCol = isWoodWall ? new Color(156, 108, 60) : new Color(152, 150, 144);
        var frontCol = isWoodWall ? new Color(120, 78, 40) : new Color(112, 110, 106);
        var darkCol = isWoodWall ? new Color(78, 48, 24) : new Color(74, 72, 70);

        // Lintel superior + pilares laterais alinhados à altura das paredes conectadas (y=10..47)
        c.FillRect(0, 10, 32, 12, topCol);
        c.FillRect(0, 22, 7, 25, frontCol);
        c.FillRect(25, 22, 7, 25, frontCol);
        c.DrawLine(0, 10, 31, 10, outline);
        c.DrawLine(0, 21, 31, 21, darkCol);
        c.DrawLine(0, 47, 6, 47, outline);
        c.DrawLine(25, 47, 31, 47, outline);

        // Folha da porta arqueada em madeira nobre com ferragens e maçaneta dourada
        c.FillRect(7, 22, 18, 25, new Color(138, 88, 44));
        c.FillCircle(16, 23, 9, new Color(138, 88, 44));
        c.DrawLine(7, 22, 7, 46, outline);
        c.DrawLine(24, 22, 24, 46, outline);
        for (var x = 10; x <= 22; x += 4)
            c.DrawLine(x, 17, x, 46, new Color(94, 58, 28));
        c.FillRect(7, 28, 18, 2, new Color(68, 72, 80));
        c.FillRect(7, 40, 18, 2, new Color(68, 72, 80));
        c.FillCircle(21, 34, 1.5f, new Color(246, 206, 86)); // Maçaneta dourada
    }

    private static void PaintVerticalDoor(TibiaPixelCanvas c, bool isWoodWall, Color outline)
    {
        // Porta em perspectiva lateral 3/4 estilo Tibia encaixada em parede vertical Norte-Sul (passagem Oeste <-> Leste)
        var topCol = isWoodWall ? new Color(156, 108, 60) : new Color(152, 150, 144);
        var frontLit = isWoodWall ? new Color(138, 92, 48) : new Color(132, 130, 126);
        var frontMid = isWoodWall ? new Color(116, 74, 38) : new Color(110, 108, 104);
        var darkCol = isWoodWall ? new Color(74, 46, 22) : new Color(72, 70, 68);

        // Ombreira/pilar superior (conecta com o muro ao Norte em y=0..14)
        c.FillRect(8, 0, 16, 13, topCol);
        c.FillRect(8, 0, 4, 13, frontLit);
        c.FillRect(20, 0, 4, 13, darkCol);
        c.DrawLine(8, 0, 8, 13, outline);
        c.DrawLine(23, 0, 23, 13, outline);
        c.DrawLine(8, 13, 23, 13, outline);

        // Vão lateral iluminado / soleira de passagem Oeste <-> Leste (y=14..38)
        c.FillRect(11, 14, 10, 25, new Color(46, 36, 28, 120));

        // Folha da porta de madeira vista de perfil 3/4 (inclinada/aberta para Leste; FlipH vira para Oeste!)
        c.FillRect(12, 12, 8, 28, new Color(142, 92, 46));
        c.FillRect(12, 12, 3, 28, new Color(168, 114, 62));
        c.FillRect(18, 12, 2, 28, new Color(92, 56, 26));
        // Dobradiças e tiras de ferro horizontais em perspectiva
        c.FillRect(12, 18, 8, 2, new Color(64, 68, 76));
        c.FillRect(12, 31, 8, 2, new Color(64, 68, 76));
        // Maçaneta dourada voltada para o lado de fora (Leste)
        c.FillRect(19, 24, 3, 3, new Color(246, 206, 86));
        c.DrawLine(12, 12, 12, 39, outline);
        c.DrawLine(20, 12, 20, 39, outline);
        c.DrawLine(12, 39, 20, 39, outline);

        // Ombreira/pilar inferior (conecta com o muro ao Sul em y=39..47)
        c.FillRect(8, 39, 16, 9, frontMid);
        c.FillRect(8, 39, 4, 9, frontLit);
        c.FillRect(20, 39, 4, 9, darkCol);
        c.DrawLine(8, 39, 23, 39, outline);
        c.DrawLine(8, 39, 8, 47, outline);
        c.DrawLine(23, 39, 23, 47, outline);
    }

    private static void PaintTree(TibiaPixelCanvas c, Color trunkLit, Color trunkDark, Color leafLit, Color leafMid, Color leafDark, int f)
    {
        var sway = f == 1 ? 1 : (f == 3 ? -1 : 0);
        var trunkMid = TibiaPixelCanvas.LerpColor(trunkLit, trunkDark, 0.48f);
        var trunkDeep = TibiaPixelCanvas.HueShiftShadow(trunkDark, 0.35f);
        var leafDeep = TibiaPixelCanvas.HueShiftShadow(leafDark, 0.32f);

        // Raízes ancoradas + tronco cilíndrico com sulcos de casca em 4 tons + sombra sob a copa!
        c.FillCapsuleShaded(13, 41, 8, 45, 2.0f, trunkLit, trunkMid, trunkDark);
        c.FillCapsuleShaded(18, 41, 23, 45, 2.0f, trunkMid, trunkDark, trunkDeep);
        c.FillRectShaded(13, 27, 6, 17, trunkLit, trunkMid, trunkDark, ditherSeed: 51);
        c.DrawLine(15, 30, 15, 43, trunkDeep);
        c.DrawLine(17, 32, 17, 42, trunkDark);
        // Sombra de contato projetada pela copa na parte alta do tronco
        c.FillRect(13, 27, 6, 4, new Color(trunkDeep.R, trunkDeep.G, trunkDeep.B, (byte)210));

        // Camada 1 (Fundo sombreado da copa — dá profundidade 3D estilo Tibia!)
        c.FillLeafCluster(16 + sway, 24, 12.2f, 8.6f, leafMid, leafDark, leafDeep, seed: 101 + f);

        // Camada 2 (Galhos laterais volumosos com iluminação NW -> SE)
        c.FillLeafCluster(9 + sway, 21, 7.8f, 6.8f, leafLit, leafMid, leafDark, seed: 202 + f);
        c.FillLeafCluster(23 + sway, 22, 7.6f, 6.6f, leafMid, leafDark, leafDeep, seed: 303 + f);

        // Camada 3 (Miolo frontal + topo iluminado em clusters orgânicos de folhas)
        c.FillLeafCluster(16 + sway, 23, 8.2f, 6.2f, leafLit, leafMid, leafDark, seed: 404 + f);
        c.FillLeafCluster(15 + sway, 13, 9.6f, 7.6f, leafLit, leafMid, leafDark, seed: 505 + f);

        // Camada 4 (Coroa iluminada superior esquerda + pontinhos de luz especular nas folhas!)
        var leafSpec = TibiaPixelCanvas.HueShiftHighlight(leafLit, 0.36f);
        c.FillLeafCluster(12 + sway, 11, 5.2f, 4.0f, leafSpec, leafLit, leafMid, seed: 606 + f);
        c.SetPixel(11 + sway, 9, leafSpec);
        c.SetPixel(15 + sway, 10, leafSpec);
        c.SetPixel(8 + sway, 17, leafSpec);
        c.AddOutlineInRect(1, 3, 30, 44, new Color(18, 28, 16));
    }

    private static void PaintPineTree(TibiaPixelCanvas c, int f)
    {
        var sway = f == 1 ? 1 : 0;
        // Tronco sulcado + raízes na neve
        c.FillRectShaded(14, 34, 4, 11, new Color(128, 86, 52), new Color(96, 62, 36), new Color(58, 36, 22), ditherSeed: 71);
        var needleLit = new Color(78, 148, 96);
        var needleMid = new Color(46, 102, 68);
        var needleDark = new Color(24, 58, 42);

        // 4 camadas sobrepostas de ramos de pinheiro com franjas irregulares e neve sombreada!
        for (var layer = 3; layer >= 0; layer--)
        {
            var topY = 5 + (layer * 7);
            var h = 11;
            for (var dy = 0; dy < h; dy++)
            {
                var hw = (int)(dy * (0.68f + layer * 0.16f)) + 1;
                for (var x = 16 - hw + sway; x <= 16 + hw + sway; x++)
                {
                    // Recorte orgânico na base dos galhos
                    if (dy >= h - 2 && ((TibiaPixelCanvas.PixelHash(x, layer, 99) & 1) == 0))
                        continue;

                    var nx = (x - (16 + sway)) / Math.Max(1f, (float)hw);
                    var dither = (TibiaPixelCanvas.BayerThreshold(x, topY + dy) - 0.5f) * 0.25f;
                    var snowDepth = 3 + ((TibiaPixelCanvas.PixelHash(x, layer, 33) & 1));
                    Color col;
                    if (dy < snowDepth)
                    {
                        var s = -nx + dither;
                        col = s > 0.1f ? new Color(244, 250, 255) : (s > -0.3f ? new Color(206, 226, 242) : new Color(162, 188, 214));
                    }
                    else
                    {
                        var s = -nx - (dy > h - 4 ? 0.25f : 0f) + dither;
                        col = s > 0.2f ? needleLit : (s > -0.25f ? needleMid : needleDark);
                    }
                    c.SetPixel(x, topY + dy, col);
                }
            }
        }
        c.AddOutlineInRect(1, 3, 30, 44, new Color(16, 30, 26));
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
        TerrainTransitionsTexture.Dispose();
        ShoreEdgeTransitionsTexture.Dispose();
        GiantPropsTexture.Dispose();
        DecorTexture.Dispose();
        RoofsTexture.Dispose();
        WallArchTexture.Dispose();
        LightHaloTexture.Dispose();
        ShadowEllipseTexture.Dispose();
        WhitePixelTexture.Dispose();
    }
}
