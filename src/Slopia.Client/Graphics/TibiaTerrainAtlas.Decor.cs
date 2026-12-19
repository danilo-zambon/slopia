using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Atlas GPU 64×64 nativo (1:1 pixel-exact com Tibia 10.98 / 8.60) de 32 objetos decorativos vivos:
/// vasos de plantas, arbustos, samambaias, flores variadas, cactos gigantes 2×2, vitórias-régias, cogumelos,
/// barris com aros de ferro, caixotes, bancos duplos, mesas, estantes cheias de livros coloridos,
/// postes de luz animados 2×2, poços de pedra, teias de aranha, cristais, ossadas e troncos caídos.
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    public enum DecorKind : byte
    {
        PottedPlantFlower = 0, // Vaso com flor
        PottedPlantSprout = 1, // Vaso com muda
        CeramicVase = 2,       // Vaso de cerâmica
        BarrelWood = 3,        // Barril de madeira com aros de ferro (#2519)
        BarrelLarge = 4,       // Tonel grande (#2481)
        CrateWood = 5,         // Caixote de madeira (#2471)
        CrateStacked = 6,      // Baú/caixote reforçado (#2469)
        WoodTable = 7,         // Mesa de madeira Tibia 64×64 (#2350)
        WoodChair = 8,         // Cadeira de madeira (#2358)
        VelvetChair = 9,       // Poltrona estofada vermelha (#2374)
        BenchWood = 10,        // Banco comprido de madeira (#2370+#2371)
        Bookshelf = 11,        // Estante 64×64 repleta de livros coloridos (#2463)
        StreetLamp = 12,       // Poste de luz medieval 64×64 animado (#2109)
        LogPile = 13,          // Pilha de lenha (#3718)
        StoneWell = 14,        // Poço de pedra 64×64 (#1930)
        SpiderWeb = 15,        // Teia de aranha (#182)
        FlowerBlue = 16,       // Flores silvestres azuis (#3678)
        FlowerWhite = 17,      // Flores silvestres brancas (#3680)
        FlowerPurple = 18,     // Flores silvestres roxas (#3679)
        FlowerRed = 19,        // Flores silvestres vermelhas (#3677)
        LilyPad = 20,          // Vitória-régia florida (#3672)
        MushroomRed = 21,      // Cogumelo vermelho (#3724)
        MushroomGold = 22,     // Cogumelos dourados (#3726)
        BerryBush = 23,        // Arbusto com frutas (#3699)
        LeafyBush = 24,        // Arbusto frondoso (#3681)
        FernPlant = 25,        // Samambaia 64×64 (#3745)
        FallenLog = 26,        // Tronco caído (#3719)
        Pebbles = 27,          // Pedrinhas (#4573)
        CrystalRock = 28,      // Aglomerado de cristal azul (#608)
        Bones = 29,            // Ossada (#3115)
        CactusTall = 30,       // Cacto saguaro gigante 64×64 (#3641)
        CactusCluster = 31     // Cacto florido 64×64 (#3638)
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

    // IDs 100% verificados visualmente nos contact sheets PNG de pixelart/Clientes/tibia1000/Tibia.dat
    private static readonly int[] DecorFullTibiaItemIds =
    [
        2983, // 0: PottedPlantFlower
        2984, // 1: PottedPlantSprout
        306,  // 2: CeramicVase
        2519, // 3: BarrelWood (barril de madeira real com aros de ferro!)
        2481, // 4: BarrelLarge (tonel grande de madeira!)
        2471, // 5: CrateWood (caixote de madeira real!)
        2469, // 6: CrateStacked (caixote reforçado!)
        2350, // 7: WoodTable (mesa de madeira real 64×64 do Tibia!)
        2358, // 8: WoodChair (cadeira de madeira real do Tibia!)
        2374, // 9: VelvetChair (poltrona estofada vermelha real do Tibia!)
        2370, // 10: BenchWood (composto com #2371 p/ banco inteiro!)
        2463, // 11: Bookshelf (estante 64×64 real repleta de livros coloridos!)
        2109, // 12: StreetLamp (poste de luz 64×64 real animado do Tibia!)
        3718, // 13: LogPile
        1930, // 14: StoneWell (poço de pedra 64×64 real com corda e balde!)
        182,  // 15: SpiderWeb
        3678, // 16: FlowerBlue
        3680, // 17: FlowerWhite
        3679, // 18: FlowerPurple
        3677, // 19: FlowerRed
        3672, // 20: LilyPad (vitória-régia real com flor de lótus!)
        3724, // 21: MushroomRed
        3726, // 22: MushroomGold
        3699, // 23: BerryBush
        3681, // 24: LeafyBush
        3745, // 25: FernPlant (samambaia frondosa 64×64 real do Tibia!)
        3719, // 26: FallenLog
        4573, // 27: Pebbles (pedrinhas naturais do chão do Tibia!)
        608,  // 28: CrystalRock (cristais azuis reais do Tibia!)
        3115, // 29: Bones
        3641, // 30: CactusTall (cacto saguaro 64×64 real do Tibia!)
        3638  // 31: CactusCluster (cacto florido 64×64 real do Tibia!)
    ];

    public Rectangle GetDecorSourceRect(DecorKind kind, int frame = 0)
    {
        var row = (int)kind;
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * HdDecorSize, row * HdDecorSize, HdDecorSize, HdDecorSize);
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
        // 4 quadros animados (colunas 0..3) × 32 objetos decorativos em células nativas 64×64 (ZERO perda de pixels!)
        var atlas = new TibiaPixelCanvas(FramesPerTile * DecorCellSize, DecorOtspItemIds.Length * DecorCellSize);
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return atlas;

        if (pack.IsFullTibiaClientPack)
        {
            for (var i = 0; i < DecorFullTibiaItemIds.Length; i++)
            {
                var kind = (DecorKind)i;
                var itemId = DecorFullTibiaItemIds[i];

                for (var f = 0; f < FramesPerTile; f++)
                {
                    var cell = new TibiaPixelCanvas(DecorCellSize, DecorCellSize);

                    if (kind == DecorKind.StreetLamp && pack.TryGetItem(2109, out var lampThing))
                    {
                        var phase = lampThing.Phases > 1 ? ((f * 2) % lampThing.Phases) : 0;
                        if (pack.TryComposeItem(2109, out var lw, out var lh, out var lRgba, phase: phase))
                        {
                            var cw = Math.Min(64, lw);
                            var ch = Math.Min(64, lh);
                            cell.BlitRgba(lRgba, lw, lh, 64 - cw, 64 - ch, cw, ch, lw - cw, lh - ch, cw, ch);
                        }
                        else
                        {
                            var sub = new TibiaPixelCanvas(32, 32);
                            PaintMedievalStreetLamp(sub, f);
                            cell.BlitFrom(sub, 32, 32);
                        }
                    }
                    else if (kind == DecorKind.StoneWell &&
                             pack.TryComposeItem(1930, out var ww1, out var wh1, out var wRgba1) &&
                             pack.TryComposeItem(1931, out var ww2, out var wh2, out var wRgba2))
                    {
                        // Compõe as 2 metades reais do poço do Tibia (#1930 esq + #1931 dir) sem corte lateral!
                        var cw1 = Math.Min(64, ww1);
                        var ch1 = Math.Min(64, wh1);
                        cell.BlitRgba(wRgba1, ww1, wh1, Math.Max(0, 48 - cw1), 64 - ch1, cw1, ch1, ww1 - cw1, wh1 - ch1, cw1, ch1);
                        var cw2 = Math.Min(32, ww2);
                        var ch2 = Math.Min(64, wh2);
                        cell.BlitRgba(wRgba2, ww2, wh2, 48, 64 - ch2, Math.Min(16, cw2), ch2, 0, wh2 - ch2, Math.Min(16, cw2), ch2);
                        ApplyDecorFrameAnimation(cell, kind, f);
                    }
                    else if (kind == DecorKind.BenchWood &&
                             pack.TryComposeItem(2370, out var bw1, out var bh1, out var bRgba1) &&
                             pack.TryComposeItem(2371, out var bw2, out var bh2, out var bRgba2))
                    {
                        // Compõe as 2 metades reais (#2370 + #2371) formando um banco de madeira Tibia completo!
                        cell.BlitRgba(bRgba1, bw1, bh1, 16, 64 - Math.Min(32, bh1), Math.Min(32, bw1), Math.Min(32, bh1));
                        cell.BlitRgba(bRgba2, bw2, bh2, 32, 64 - Math.Min(32, bh2), Math.Min(32, bw2), Math.Min(32, bh2));
                    }
                    else if (pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
                    {
                        // Âncora 1:1 nativa do Tibia no canto inferior-direito (64 - w, 64 - h) — ZERO downsampling!
                        var cw = Math.Min(64, w);
                        var ch = Math.Min(64, h);
                        cell.BlitRgba(rgba, w, h, 64 - cw, 64 - ch, cw, ch, w - cw, h - ch, cw, ch);
                        ApplyDecorFrameAnimation(cell, kind, f);
                    }

                    atlas.BlitFrom(cell, f * DecorCellSize, i * DecorCellSize);
                }
            }

            return atlas;
        }

        // Fallback CC-BY-4.0 (otsp.dat 32×32 posicionado no quadrante âncora inferior-direito 32,32)
        for (var i = 0; i < DecorOtspItemIds.Length; i++)
        {
            var kind = (DecorKind)i;
            var itemId = DecorOtspItemIds[i];
            if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
                continue;

            var isGroundFlat = kind is DecorKind.Pebbles or DecorKind.LilyPad or DecorKind.SpiderWeb or DecorKind.Bones;
            var pad = isGroundFlat ? 2 : 3;

            for (var f = 0; f < FramesPerTile; f++)
            {
                var sub = new TibiaPixelCanvas(TileSize, TileSize);
                if (kind == DecorKind.StreetLamp)
                {
                    PaintMedievalStreetLamp(sub, f);
                }
                else
                {
                    sub.BlitRgbaFitted(rgba, w, h, pad, pad, TileSize - pad * 2, TileSize - pad * 2,
                        alignBottom: !isGroundFlat, maxScale: isGroundFlat ? 1.1f : 1.0f);
                    ApplyDecorFrameAnimation(sub, kind, f);
                }

                var cell = new TibiaPixelCanvas(DecorCellSize, DecorCellSize);
                cell.BlitFrom(sub, 32, 32);
                atlas.BlitFrom(cell, f * DecorCellSize, i * DecorCellSize);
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

        c.FillRect(11, 26, 10, 4, stoneMid);
        c.FillRect(11, 29, 10, 1, stoneDark);
        c.FillRect(14, 10, 4, 17, ironMid);
        c.DrawLine(14, 10, 14, 26, ironLit);
        c.DrawLine(17, 10, 17, 26, ironDark);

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
        var off = cell.Width >= 64 ? 32 : 0;

        switch (kind)
        {
            // Arbustos: planta INTEIRA balança organicamente com base mínima (2px) fixa na raiz!
            case DecorKind.BerryBush:
            case DecorKind.LeafyBush:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 2, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
                if (kind == DecorKind.BerryBush && f is 1 or 2)
                    cell.BlendPixel(off + 13 + (f * 2), off + 17, new Color(255, 118, 132, 185));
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
                cell.FillCircle(off + 16, off + 10, 6.5f, new Color(255, 204, 88, glowA));
                cell.BlendPixel(off + 16 + (f == 1 ? -1 : f == 3 ? 1 : 0), off + 9 - (f & 1), new Color(255, 250, 198, 245));
                break;
            }

            // Cogumelos com esporos sutis brilhando
            case DecorKind.MushroomRed:
            case DecorKind.MushroomGold:
                if (f is 1 or 2)
                {
                    var sporeCol = kind == DecorKind.MushroomGold ? new Color(255, 240, 132, 215) : new Color(255, 214, 196, 200);
                    cell.BlendPixel(off + 13 + f * 2, off + 11 - (f & 1) * 2, sporeCol);
                }
                break;

            // Rocha com cristal: brilho cintilante
            case DecorKind.CrystalRock:
                cell.BlendPixel(off + 12 + (f * 2), off + 14 + (f & 1) * 2, new Color(216, 252, 255, 235));
                if (f is 1 or 3)
                    cell.BlendPixel(off + 19 - f, off + 18, new Color(138, 234, 255, 200));
                break;

            // Teia de aranha tremulando levemente na corrente de ar
            case DecorKind.SpiderWeb:
                ApplyPixelWindSway(cell, f, lockedBottomRows: 6, maxShiftX: 1, clothRipple: true);
                break;

            // Poço de pedra: brilho sutil da água lá dentro
            case DecorKind.StoneWell:
                cell.BlendPixel(off + 14 + (f & 1) * 3, off + 15 + ((f >> 1) & 1), new Color(184, 236, 255, 210));
                break;
        }
    }
}
