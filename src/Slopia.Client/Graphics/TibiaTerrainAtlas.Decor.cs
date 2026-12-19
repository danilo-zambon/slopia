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

    // IDs no pacote fallback CC-BY-4.0 (otsp.dat)
    private static readonly int[] DecorOtspItemIds =
    [
        1088, 1089, 2700, 1110, 1185, 1108, 1115, 1104,
        1095, 1103, 1100, 1209, 1167, 1143, 1153, 1271,
        1315, 1342, 1344, 1401, 1394, 1405, 1406, 1479,
        1480, 1491, 1589, 1613, 1646, 1649, 2583, 2585
    ];

    // IDs verificados no cliente Tibia completo (pixelart/ Tibia.dat 10.98 / 8.60)
    private static readonly int[] DecorFullTibiaItemIds =
    [
        2983, // 0: PottedPlantFlower (flower bowl)
        2984, // 1: PottedPlantSprout (honey flower)
        306,  // 2: CeramicVase (flower pot)
        2431, // 3: BarrelWood
        2432, // 4: BarrelLarge
        2471, // 5: CrateWood
        2469, // 6: CrateStacked
        2318, // 7: WoodTable
        2359, // 8: WoodChair (virada natural p/ mesa!)
        2403, // 9: VelvetChair (poltrona estofada)
        2362, // 10: BenchWood (banco de madeira)
        2441, // 11: Bookshelf (estante de livros)
        2914, // 12: StreetLamp (renderiza PaintMedievalStreetLamp + luz!)
        3705, // 13: LogPile
        1977, // 14: StoneWell
        182,  // 15: SpiderWeb (teia de aranha real Tibia)
        2981, // 16: FlowerBlue / god flowers
        102,  // 17: FlowerWhite
        2984, // 18: FlowerPurple
        2983, // 19: FlowerRed
        3669, // 20: LilyPad (vitória-régia)
        3724, // 21: MushroomRed (red mushroom)
        3726, // 22: MushroomGold (orange/gold mushroom)
        3700, // 23: BerryBush (arbusto Tibia animado!)
        3699, // 24: LeafyBush (arbusto Tibia animado!)
        3738, // 25: FernPlant (samambaia Tibia animada!)
        3706, // 26: FallenLog (tronco caído 2x1!)
        3737, // 27: Pebbles / rasteira
        3061, // 28: CrystalRock (life crystal)
        3115, // 29: Bones (ossada real Tibia)
        3702, // 30: CactusTall (cacto gigante Tibia!)
        3701  // 31: CactusCluster (cacto médio Tibia!)
    ];

    public Rectangle GetDecorSourceRect(DecorKind kind, int frame = 0)
    {
        var row = (int)kind;
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
    }

    public static bool IsLightEmittingDecor(DecorKind kind) => kind == DecorKind.StreetLamp;

    public static bool IsAnimatedDecor(DecorKind kind) => kind is
        DecorKind.BerryBush or DecorKind.LeafyBush or DecorKind.FernPlant or
        DecorKind.FlowerBlue or DecorKind.FlowerWhite or DecorKind.FlowerPurple or DecorKind.FlowerRed or
        DecorKind.PottedPlantFlower or DecorKind.PottedPlantSprout or
        DecorKind.LilyPad or DecorKind.StreetLamp or
        DecorKind.MushroomRed or DecorKind.MushroomGold or
        DecorKind.CrystalRock or DecorKind.SpiderWeb or DecorKind.StoneWell;

    public static bool IsFastAnimatedDecor(DecorKind kind) => kind is
        DecorKind.StreetLamp or DecorKind.CrystalRock or DecorKind.StoneWell;

    private TibiaPixelCanvas BuildDecorAtlas()
    {
        // 4 quadros animados (colunas 0..3) × 32 objetos decorativos (linhas 0..31) — 0ms por frame em 60 FPS!
        var atlas = new TibiaPixelCanvas(FramesPerTile * TileSize, DecorOtspItemIds.Length * TileSize);
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return atlas;

        var idTable = pack.IsFullTibiaClientPack ? DecorFullTibiaItemIds : DecorOtspItemIds;

        for (var i = 0; i < idTable.Length; i++)
        {
            var kind = (DecorKind)i;
            var itemId = idTable[i];
            if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
                continue;

            var isGroundFlat = kind is DecorKind.Pebbles or DecorKind.LilyPad or DecorKind.SpiderWeb or DecorKind.Bones;
            var pad = isGroundFlat ? 2 : 3;

            for (var f = 0; f < FramesPerTile; f++)
            {
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                if (kind == DecorKind.StreetLamp)
                {
                    // Poste de ferro forjado estilo Tibia com base de pedra e lanterna de vidro acesa!
                    PaintMedievalStreetLamp(cell, f);
                }
                else
                {
                    cell.BlitRgbaFitted(rgba, w, h, pad, pad, TileSize - pad * 2, TileSize - pad * 2,
                        alignBottom: !isGroundFlat, maxScale: isGroundFlat ? 1.1f : 1.0f);
                    ApplyDecorFrameAnimation(cell, kind, f);
                }
                atlas.BlitFrom(cell, f * TileSize, i * TileSize);
            }
        }

        return atlas;
    }

    private static void PaintMedievalStreetLamp(TibiaPixelCanvas c, int f)
    {
        var ironLit = new Color(118, 124, 138);
        var ironMid = new Color(68, 72, 84);
        var ironDark = new Color(36, 38, 46);
        var stoneMid = new Color(138, 136, 132);
        var stoneDark = new Color(76, 76, 80);

        // Pedestal de pedra + mastro vertical de ferro
        c.FillRect(11, 26, 10, 4, stoneMid);
        c.FillRect(11, 29, 10, 1, stoneDark);
        c.FillRect(14, 10, 4, 17, ironMid);
        c.DrawLine(14, 10, 14, 26, ironLit);
        c.DrawLine(17, 10, 17, 26, ironDark);

        // Cabeça da lanterna medieval + vidro com chama quente animada
        c.FillRect(11, 4, 10, 2, ironLit);
        c.FillRect(12, 6, 8, 6, new Color(255, 194, 72));
        var flameShift = f == 1 ? -1 : (f == 3 ? 1 : 0);
        c.FillRect(14 + flameShift, 7, 4, 4, new Color(255, 246, 176));
        c.FillRect(11, 12, 10, 2, ironMid);
        c.DrawLine(12, 6, 12, 11, ironDark);
        c.DrawLine(19, 6, 19, 11, ironDark);
        c.AddSelectiveOutlineInRect(9, 2, 14, 29, new Color(18, 18, 24));

        var glowA = f switch { 1 => 92, 2 => 130, 3 => 92, _ => 66 };
        c.FillCircle(16, 9, 7.2f, new Color(255, 204, 88, glowA));
    }

    private static void ApplyDecorFrameAnimation(TibiaPixelCanvas cell, DecorKind kind, int f)
    {
        switch (kind)
        {
            // Arbustos: planta INTEIRA balança organicamente com base mínima (2px) fixa na raiz!
            case DecorKind.BerryBush:
            case DecorKind.LeafyBush:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 2, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
                if (kind == DecorKind.BerryBush && f is 1 or 2)
                    cell.BlendPixel(13 + (f * 2), 17, new Color(255, 118, 132, 185));
                break;

            // Samambaias e flores silvestres: planta INTEIRA balança suavemente na brisa!
            case DecorKind.FernPlant:
            case DecorKind.FlowerBlue:
            case DecorKind.FlowerWhite:
            case DecorKind.FlowerPurple:
            case DecorKind.FlowerRed:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 2, maxShiftX: 1, clothRipple: false, wholeFoliageBreathe: true);
                break;

            // Vasos com plantas: vaso imóvel na base (11px), toda a folhagem acima balança!
            case DecorKind.PottedPlantFlower:
            case DecorKind.PottedPlantSprout:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 11, maxShiftX: 1, clothRipple: false, wholeFoliageBreathe: true);
                break;

            // Vitória-régia flutuando suavemente na água
            case DecorKind.LilyPad:
                if (f != 0)
                {
                    var dx = f == 1 ? 1 : (f == 3 ? -1 : 0);
                    var dy = f == 2 ? -1 : 0;
                    var src = (Color[])cell.Pixels.Clone();
                    Array.Clear(cell.Pixels, 0, cell.Pixels.Length);
                    for (var y = 0; y < cell.Height; y++)
                    {
                        var ny = y + dy;
                        if (ny < 0 || ny >= cell.Height) continue;
                        for (var x = 0; x < cell.Width; x++)
                        {
                            var nx = x + dx;
                            if (nx < 0 || nx >= cell.Width) continue;
                            cell.Pixels[ny * cell.Width + nx] = src[y * cell.Width + x];
                        }
                    }
                }
                break;

            // Poste/lamparina com chama cintilante viva!
            case DecorKind.StreetLamp:
            {
                var glowA = f switch { 1 => 96, 2 => 136, 3 => 96, _ => 68 };
                cell.FillCircle(16, 10, 6.5f, new Color(255, 204, 88, glowA));
                cell.BlendPixel(16 + (f == 1 ? -1 : f == 3 ? 1 : 0), 9 - (f & 1), new Color(255, 250, 198, 245));
                break;
            }

            // Cogumelos com esporos sutis brilhando
            case DecorKind.MushroomRed:
            case DecorKind.MushroomGold:
                if (f is 1 or 2)
                {
                    var sporeCol = kind == DecorKind.MushroomGold ? new Color(255, 240, 132, 215) : new Color(255, 214, 196, 200);
                    cell.BlendPixel(13 + f * 2, 11 - (f & 1) * 2, sporeCol);
                }
                break;

            // Rocha com cristal: brilho cintilante
            case DecorKind.CrystalRock:
                cell.BlendPixel(12 + (f * 2), 14 + (f & 1) * 2, new Color(216, 252, 255, 235));
                if (f is 1 or 3)
                    cell.BlendPixel(19 - f, 18, new Color(138, 234, 255, 200));
                break;

            // Teia de aranha tremulando levemente na corrente de ar
            case DecorKind.SpiderWeb:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 6, maxShiftX: 1, clothRipple: true);
                break;

            // Poço de pedra: brilho sutil da água lá dentro
            case DecorKind.StoneWell:
                cell.BlendPixel(14 + (f & 1) * 3, 15 + ((f >> 1) & 1), new Color(184, 236, 255, 210));
                break;
        }
    }
}
