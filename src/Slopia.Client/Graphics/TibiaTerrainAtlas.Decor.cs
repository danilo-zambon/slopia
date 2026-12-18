using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Atlas GPU de 32 objetos decorativos vivos do OpenTibia Sprite Pack (vasos de plantas, arbustos,
/// samambaias, flores variadas, cactos, vitórias-régias, cogumelos, barris, caixotes, bancos,
/// mesas, estantes, postes de luz, teias de aranha, rochas com cristais, ossadas e troncos caídos)
/// para povoar cidades, casas, florestas, desertos, pântanos, cavernas e masmorras sem obstruir caminhos!
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    public enum DecorKind : byte
    {
        PottedPlantFlower = 0, // 1088 Vaso com flor
        PottedPlantSprout = 1, // 1089 Vaso com muda
        CeramicVase = 2,       // 2700 Vaso de cerâmica
        BarrelWood = 3,        // 1110 Barril
        BarrelLarge = 4,       // 1185 Barril grande
        CrateWood = 5,         // 1108 Caixote
        CrateStacked = 6,      // 1115 Caixote grande
        WoodTable = 7,         // 1104 Mesa
        WoodChair = 8,         // 1095 Cadeira
        VelvetChair = 9,       // 1102 Poltrona
        BenchWood = 10,        // 1098 Banco
        Bookshelf = 11,        // 1209 Estante de livros
        StreetLamp = 12,       // 1169 Poste/lamparina (emite luz à noite!)
        LogPile = 13,          // 1143 Pilha de lenha
        StoneWell = 14,        // 1153 Bacia/poço de pedra
        SpiderWeb = 15,        // 1271 Teia de aranha
        FlowerBlue = 16,       // 1315 Flor azul
        FlowerWhite = 17,      // 1342 Flor branca
        FlowerPurple = 18,     // 1344 Lavanda/roxa
        FlowerRed = 19,        // 1401 Flores vermelhas
        LilyPad = 20,          // 1394 Vitória-régia
        MushroomRed = 21,      // 1405 Cogumelo vermelho
        MushroomGold = 22,     // 1406 Cogumelo dourado
        BerryBush = 23,        // 1479 Arbusto frutífero
        LeafyBush = 24,        // 1480 Arbusto florido
        FernPlant = 25,        // 1491 Samambaia
        FallenLog = 26,        // 1589 Tronco caído
        Pebbles = 27,          // 1613 Pedrinhas
        CrystalRock = 28,      // 1646 Pedra com cristal azul
        Bones = 29,            // 1649 Ossada
        CactusTall = 30,       // 2583 Cacto grande
        CactusCluster = 31     // 2585 Cacto pequeno
    }

    public Texture2D DecorTexture { get; private set; } = null!;

    private static readonly int[] DecorOtspItemIds =
    [
        1088, 1089, 2700, 1110, 1185, 1108, 1115, 1104,
        1095, 1103, 1100, 1189, 1167, 1143, 1153, 1271,
        1315, 1342, 1344, 1401, 1394, 1405, 1406, 1479,
        1480, 1491, 1589, 1613, 1646, 1649, 2583, 2585
    ];

    public Rectangle GetDecorSourceRect(DecorKind kind)
    {
        var idx = (int)kind;
        var col = idx % 8;
        var row = idx / 8;
        return new Rectangle(col * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
    }

    public static bool IsLightEmittingDecor(DecorKind kind) => kind == DecorKind.StreetLamp;

    private TibiaPixelCanvas BuildDecorAtlas()
    {
        var atlas = new TibiaPixelCanvas(8 * TileSize, 4 * TileSize);
        var pack = OtspSpritePack.Default;
        if (pack is null)
            return atlas;

        for (var i = 0; i < DecorOtspItemIds.Length; i++)
        {
            var col = i % 8;
            var row = i / 8;
            var itemId = DecorOtspItemIds[i];
            if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
                continue;

            var cell = new TibiaPixelCanvas(TileSize, TileSize);
            var isGroundFlat = (DecorKind)i is DecorKind.Pebbles or DecorKind.LilyPad or DecorKind.SpiderWeb or DecorKind.Bones;
            var pad = isGroundFlat ? 2 : 3;
            cell.BlitRgbaFitted(rgba, w, h, pad, pad, TileSize - pad * 2, TileSize - pad * 2,
                alignBottom: !isGroundFlat, maxScale: isGroundFlat ? 1.1f : 1.0f);
            atlas.BlitFrom(cell, col * TileSize, row * TileSize);
        }

        return atlas;
    }
}
