using SadConsole;
using SadConsole.Host;
using SadRogue.Primitives;
using Slopia.Core.Models;

namespace Slopia.Client.UI;

/// <summary>
/// Índices do atlas pixel-art 32×32 de alta definição de Slopia (16 colunas × 16 linhas = 256 sprites).
/// Índices 0..127 = Frame A (base) | Índices 128..255 = Frame B (animação viva para herói, NPCs, monstros e objetos).
/// </summary>
public enum QudGlyph : int
{
    Solid = 0,
    Empty = 1,
    Grass1 = 2,
    Grass2 = 3,
    Grass3 = 4,
    Tree1 = 5,
    Tree2 = 6,
    Water1 = 7,
    Water2 = 8,
    StoneWall = 9,
    Road = 10,
    TownFloor = 11,
    PvpGround = 12,
    DungeonPortal1 = 13,
    DungeonPortal2 = 14,
    Swamp = 15,
    Sand1 = 16,
    Sand2 = 17,
    Mountain = 18,
    DungeonFloor = 19,
    TreasureChest = 20,
    TrapTile = 21,
    HeroSelf = 22,
    OtherPlayer = 23,
    PartyAlly = 24,
    NpcMerchant = 25,
    NpcBlacksmith = 26,
    NpcGuard = 27,
    NpcQuestGuide = 28,
    NpcDistressed = 29,
    MonsterGoblin = 30,
    MonsterSlime = 31,
    MonsterWolf = 32,
    MonsterEnt = 33,
    MonsterSpecter = 34,
    MonsterHydra = 35,
    MonsterGolem = 36,
    MonsterBandit = 37,
    MonsterCosmic = 38,
    BossDungeon = 39,
    BossRaid = 40,
    BattleSwords = 41,
    CorpseRibcage = 42,
    EventBeacon = 43,
    HoverReticle = 44,
    FxSlash1 = 45,
    FxSlash2 = 46,
    FxFireball = 47,
    FxArcaneBolt = 48,
    FxHealSparkle = 49,
    FxShieldAura = 50,
    FxAmbientMote = 51,
    FxGroundShadow = 52,
    FxLightning = 53,
    FxMeteor = 54,
    FxDomainRing = 55,
    FxSummonCircle = 56,
    FxTransformBurst = 57,
    FxDevourVortex = 58,
    FxCurseSkull = 59,
    FxChronoClock = 60,
    FxAnomalyStar = 61,
    SummonAlly = 62,
    Snow = 63,
    Lava1 = 64,
    Lava2 = 65,
    RuinsFloor = 66,
    AbyssGround = 67,
    Crystal = 68,
    Bridge = 69,
    MonsterPeaceful = 70,
    MonsterYeti = 71,
    MonsterFireBeast = 72,
    MonsterKnight = 73,
    FxCounterRing = 74,
    FxMarkReticle = 75,
    FxChargeOrb = 76,
    MonsterSpider = 77,
    MonsterSkeleton = 78,
    MonsterDragon = 79,
    MonsterDemon = 80,
    MonsterElemental = 81,
    MonsterGargoyle = 82,
    MonsterSerpent = 83,
    MonsterBat = 84,
    MonsterSlimeSnow = 85,
    MonsterSlimeMagma = 86,
    MonsterSlimeMushroom = 87,
    MonsterSlimeCrystal = 88,
    MonsterSlimeSakura = 89,
    MonsterWolfFrost = 90,
    MonsterSpiderLava = 91,
    MonsterSpiderIce = 92,
    MonsterMushroom = 93,
    MonsterLion = 94,
    MonsterVampire = 95,
    MonsterPlant = 96,
    MonsterKitsune = 97,
    MonsterPhoenix = 98,
    MonsterSamurai = 99,
    MonsterCobra = 100,
    CherryGround = 101,
    MushroomFloor = 102,
    SavannaGrass = 103,
    GraveyardSoil = 104,
    JungleFloor = 105,
    AshGround = 106,
    StairsUp = 107,
    StairsDown = 108,
    Waystone = 109,
    DeepWater = 110,
    WoodWall = 111,
    HouseFloor = 112,
    Fountain = 113,
    Campfire = 114,
    Monument = 115,
    Palisade = 116,
    EnemyBanner = 117,
    CaveFloor = 118,
    CaveWall = 119,
    Cliff = 120,
    Altar = 121,
    FlowerBed = 122,
    Door = 123,
    MineRail = 124,
    Dock = 125,
    VoidAir = 126
}

/// <summary>
/// Constrói proceduralmente o tileset pixel-art 32×32 de alta definição de Slopia
/// (5 níveis de luminância + contorno nítido + brilho especular de borda + tinting completo),
/// 100% cross-platform em Windows e Linux via SadConsole GameTexture + SadFont.
/// </summary>
public static class QudTilesetFactory
{
    public const int GlyphSize = 32;
    public const int Columns = 16;
    public const int Rows = 16;
    public const int AnimFrameBOffset = 128;
    public const int AtlasWidth = Columns * GlyphSize;  // 512
    public const int AtlasHeight = Rows * GlyphSize;    // 512

    private static readonly Color ShadeSpec = new(255, 255, 255, 255);
    private static readonly Color ShadeBright = new(238, 242, 246, 255);
    private static readonly Color ShadeMid = new(184, 192, 200, 255);
    private static readonly Color ShadeDark = new(118, 126, 136, 255);
    private static readonly Color ShadeOutline = new(44, 52, 62, 255);
    private static readonly Color Transparent = new(0, 0, 0, 0);

    public static SadFont CreateQudFont()
    {
        var pixels = BuildPixelAtlas();
        var texture = new GameTexture(AtlasWidth, AtlasHeight, pixels);
        return new SadFont(
            glyphWidth: GlyphSize,
            glyphHeight: GlyphSize,
            glyphPadding: 0,
            rows: Rows,
            columns: Columns,
            solidGlyphIndex: (int)QudGlyph.Solid,
            image: texture,
            name: "SlopiaSprites32x32");
    }

    /// <summary>
    /// Gera o buffer RGBA 512×512 do atlas 32×32 (Frame A base + Frame B animado) com realce especular e contornos nítidos.
    /// </summary>
    public static Color[] BuildPixelAtlas()
    {
        var pixels = new Color[AtlasWidth * AtlasHeight];
        Array.Fill(pixels, Transparent);

        // Glyph 0: bloco sólido branco (obrigatório para fundos do SadConsole)
        FillSolidGlyph(pixels, QudGlyph.Solid, ShadeSpec);

        foreach (var (glyph, pattern) in SpritePatterns)
        {
            StampEnhanced32Pattern(pixels, (int)glyph, pattern, isEntityOrFx: (int)glyph >= (int)QudGlyph.TreasureChest);
            if (HasAnimatedFrameB(glyph))
            {
                var frameB = BuildAnimatedFrameBPattern(glyph, pattern);
                StampEnhanced32Pattern(pixels, (int)glyph + AnimFrameBOffset, frameB, isEntityOrFx: (int)glyph >= (int)QudGlyph.TreasureChest);
            }
        }

        // Sprites novos de biomas, criaturas e efeitos táticos
        foreach (var (glyph, pattern) in ExtraSpritePatterns)
        {
            var isEntityOrFx = !IsGroundTileGlyph(glyph);
            StampEnhanced32Pattern(pixels, (int)glyph, pattern, isEntityOrFx);
            if (HasAnimatedFrameB(glyph))
            {
                var frameB = BuildAnimatedFrameBPattern(glyph, pattern);
                StampEnhanced32Pattern(pixels, (int)glyph + AnimFrameBOffset, frameB, isEntityOrFx);
            }
        }

        return pixels;
    }

    private static bool IsGroundTileGlyph(QudGlyph glyph) => glyph is
        QudGlyph.Snow or QudGlyph.Lava1 or QudGlyph.Lava2 or QudGlyph.RuinsFloor or
        QudGlyph.AbyssGround or QudGlyph.Bridge or QudGlyph.CherryGround or
        QudGlyph.MushroomFloor or QudGlyph.SavannaGrass or QudGlyph.GraveyardSoil or
        QudGlyph.JungleFloor or QudGlyph.AshGround or QudGlyph.DeepWater or
        QudGlyph.HouseFloor or QudGlyph.CaveFloor or QudGlyph.CaveWall or
        QudGlyph.Cliff or QudGlyph.FlowerBed or QudGlyph.MineRail or
        QudGlyph.Dock or QudGlyph.VoidAir or QudGlyph.WoodWall or QudGlyph.Palisade or QudGlyph.Door;

    public static bool HasAnimatedFrameB(QudGlyph glyph) => glyph switch
    {
        QudGlyph.Tree1 or QudGlyph.Tree2 or QudGlyph.TreasureChest or QudGlyph.TrapTile or QudGlyph.Crystal or
        QudGlyph.Waystone or QudGlyph.Fountain or QudGlyph.Campfire or QudGlyph.EnemyBanner or QudGlyph.Altar or QudGlyph.Monument or
        QudGlyph.HeroSelf or QudGlyph.OtherPlayer or QudGlyph.PartyAlly or QudGlyph.SummonAlly or
        QudGlyph.NpcMerchant or QudGlyph.NpcBlacksmith or QudGlyph.NpcGuard or QudGlyph.NpcQuestGuide or QudGlyph.NpcDistressed or
        QudGlyph.MonsterGoblin or QudGlyph.MonsterSlime or QudGlyph.MonsterWolf or QudGlyph.MonsterEnt or
        QudGlyph.MonsterSpecter or QudGlyph.MonsterHydra or QudGlyph.MonsterGolem or QudGlyph.MonsterBandit or
        QudGlyph.MonsterCosmic or QudGlyph.MonsterPeaceful or QudGlyph.MonsterYeti or QudGlyph.MonsterFireBeast or
        QudGlyph.MonsterKnight or QudGlyph.MonsterSpider or QudGlyph.MonsterSkeleton or QudGlyph.MonsterDragon or
        QudGlyph.MonsterDemon or QudGlyph.MonsterElemental or QudGlyph.MonsterGargoyle or QudGlyph.MonsterSerpent or
        QudGlyph.MonsterBat or QudGlyph.MonsterSlimeSnow or QudGlyph.MonsterSlimeMagma or QudGlyph.MonsterSlimeMushroom or
        QudGlyph.MonsterSlimeCrystal or QudGlyph.MonsterSlimeSakura or QudGlyph.MonsterWolfFrost or
        QudGlyph.MonsterSpiderLava or QudGlyph.MonsterSpiderIce or QudGlyph.MonsterMushroom or QudGlyph.MonsterLion or
        QudGlyph.MonsterVampire or QudGlyph.MonsterPlant or QudGlyph.MonsterKitsune or QudGlyph.MonsterPhoenix or
        QudGlyph.MonsterSamurai or QudGlyph.MonsterCobra or QudGlyph.BossDungeon or QudGlyph.BossRaid or
        QudGlyph.BattleSwords or QudGlyph.CorpseRibcage or QudGlyph.EventBeacon => true,
        _ => false
    };

    /// <summary>
    /// Retorna o índice de sprite animado (Frame A ou Frame B) para entidades, NPCs, monstros e objetos.
    /// </summary>
    public static int GetAnimatedGlyph(QudGlyph baseGlyph, bool useFrameB) =>
        useFrameB && HasAnimatedFrameB(baseGlyph)
            ? (int)baseGlyph + AnimFrameBOffset
            : (int)baseGlyph;

    public static QudGlyph PickTerrainGlyph(TileType tile, int x, int y, bool animFrame)
    {
        var hash = unchecked((uint)((x * 73856093) ^ (y * 19349663)));
        return tile switch
        {
            TileType.Grass => (hash % 3) switch
            {
                0 => QudGlyph.Grass1,
                1 => QudGlyph.Grass2,
                _ => QudGlyph.Grass3
            },
            TileType.Tree => (hash % 2 == 0) ? QudGlyph.Tree1 : QudGlyph.Tree2,
            TileType.Water => animFrame ? QudGlyph.Water1 : QudGlyph.Water2,
            TileType.StoneWall => QudGlyph.StoneWall,
            TileType.Road => QudGlyph.Road,
            TileType.TownFloor => QudGlyph.TownFloor,
            TileType.PvpGround => QudGlyph.PvpGround,
            TileType.DungeonPortal => animFrame ? QudGlyph.DungeonPortal1 : QudGlyph.DungeonPortal2,
            TileType.Swamp => QudGlyph.Swamp,
            TileType.Sand => (hash % 3 == 0) ? QudGlyph.Sand2 : QudGlyph.Sand1,
            TileType.Mountain => QudGlyph.Mountain,
            TileType.DungeonFloor => QudGlyph.DungeonFloor,
            TileType.TreasureChest => QudGlyph.TreasureChest,
            TileType.TrapTile => QudGlyph.TrapTile,
            TileType.Snow => QudGlyph.Snow,
            TileType.Lava => animFrame ? QudGlyph.Lava1 : QudGlyph.Lava2,
            TileType.RuinsFloor => QudGlyph.RuinsFloor,
            TileType.AbyssGround => QudGlyph.AbyssGround,
            TileType.Crystal => QudGlyph.Crystal,
            TileType.Bridge => QudGlyph.Bridge,
            TileType.CherryGround => QudGlyph.CherryGround,
            TileType.MushroomFloor => QudGlyph.MushroomFloor,
            TileType.SavannaGrass => QudGlyph.SavannaGrass,
            TileType.GraveyardSoil => QudGlyph.GraveyardSoil,
            TileType.JungleFloor => QudGlyph.JungleFloor,
            TileType.AshGround => QudGlyph.AshGround,
            TileType.StairsUp => QudGlyph.StairsUp,
            TileType.StairsDown => QudGlyph.StairsDown,
            TileType.Waystone => QudGlyph.Waystone,
            TileType.DeepWater => QudGlyph.DeepWater,
            TileType.WoodWall => QudGlyph.WoodWall,
            TileType.HouseFloor => QudGlyph.HouseFloor,
            TileType.Fountain => QudGlyph.Fountain,
            TileType.Campfire => QudGlyph.Campfire,
            TileType.Forge => QudGlyph.Campfire,
            TileType.Monument => QudGlyph.Monument,
            TileType.Palisade => QudGlyph.Palisade,
            TileType.EnemyBanner => QudGlyph.EnemyBanner,
            TileType.CaveFloor => QudGlyph.CaveFloor,
            TileType.CaveWall => QudGlyph.CaveWall,
            TileType.Cliff => QudGlyph.Cliff,
            TileType.Altar => QudGlyph.Altar,
            TileType.FlowerBed => QudGlyph.FlowerBed,
            TileType.Door => QudGlyph.Door,
            TileType.MineRail => QudGlyph.MineRail,
            TileType.Dock => QudGlyph.Dock,
            TileType.VoidAir => QudGlyph.VoidAir,
            _ => QudGlyph.Grass1
        };
    }

    public static QudGlyph PickNpcGlyph(NpcRole role) => role switch
    {
        NpcRole.Merchant => QudGlyph.NpcMerchant,
        NpcRole.Blacksmith => QudGlyph.NpcBlacksmith,
        NpcRole.GuardCaptain => QudGlyph.NpcGuard,
        NpcRole.QuestGuide => QudGlyph.NpcQuestGuide,
        NpcRole.DistressedTraveler => QudGlyph.NpcDistressed,
        _ => QudGlyph.NpcMerchant
    };

    public static QudGlyph PickMonsterGlyph(MonsterSummaryDto m)
    {
        var lower = m.Name.ToLowerInvariant();
        if (m.Glyph is 'Ω' or 'I' or 'K' or 'N' || lower.Contains("soberano") || lower.Contains("arquivista") || lower.Contains("rainha") || lower.Contains("devorador"))
            return QudGlyph.BossRaid;
        if (m.IsChestGuard || lower.Contains("guardiao") || lower.Contains("colosso") || lower.Contains("avatar"))
            return QudGlyph.BossDungeon;

        // Variantes específicas de bioma (sprites exclusivos por tema!)
        if (lower.Contains("slime"))
        {
            if (lower.Contains("neve") || lower.Contains("nevasca") || lower.Contains("gelo") || lower.Contains("glacial"))
                return QudGlyph.MonsterSlimeSnow;
            if (lower.Contains("magma") || lower.Contains("lava") || lower.Contains("cinza") || lower.Contains("fogo"))
                return QudGlyph.MonsterSlimeMagma;
            if (lower.Contains("fung") || lower.Contains("cogumelo") || lower.Contains("esporo"))
                return QudGlyph.MonsterSlimeMushroom;
            if (lower.Contains("prism") || lower.Contains("cristal") || lower.Contains("arcano") || lower.Contains("abiss"))
                return QudGlyph.MonsterSlimeCrystal;
            if (lower.Contains("petala") || lower.Contains("sakura") || lower.Contains("cerej") || lower.Contains("tropic"))
                return QudGlyph.MonsterSlimeSakura;
            return QudGlyph.MonsterSlime;
        }
        if (lower.Contains("aranha"))
        {
            if (lower.Contains("magma") || lower.Contains("lava") || lower.Contains("vulc") || lower.Contains("cinza"))
                return QudGlyph.MonsterSpiderLava;
            if (lower.Contains("geada") || lower.Contains("neve") || lower.Contains("cristal") || lower.Contains("gelo"))
                return QudGlyph.MonsterSpiderIce;
            return QudGlyph.MonsterSpider;
        }
        if (lower.Contains("lobo"))
        {
            if (lower.Contains("glacial") || lower.Contains("neve") || lower.Contains("invernal") || lower.Contains("cinza"))
                return QudGlyph.MonsterWolfFrost;
            return QudGlyph.MonsterWolf;
        }
        if (lower.Contains("miconide") || lower.Contains("cogumelo") || lower.Contains("esporo"))
            return QudGlyph.MonsterMushroom;
        if (lower.Contains("leao") || lower.Contains("jaguar") || lower.Contains("hiena") || lower.Contains("pantera") || lower.Contains("tigre"))
            return QudGlyph.MonsterLion;
        if (lower.Contains("vampiro") || lower.Contains("nosferatu") || lower.Contains("carmim"))
            return QudGlyph.MonsterVampire;
        if (lower.Contains("planta") || lower.Contains("carnivora") || lower.Contains("flor") || lower.Contains("tangle"))
            return QudGlyph.MonsterPlant;
        if (lower.Contains("kitsune") || lower.Contains("tanuki"))
            return QudGlyph.MonsterKitsune;
        if (lower.Contains("fenix") || lower.Contains("grifo") || lower.Contains("aguia") || lower.Contains("falcao") || lower.Contains("corvo") || lower.Contains("mariposa"))
            return QudGlyph.MonsterPhoenix;
        if (lower.Contains("samurai") || lower.Contains("ronin") || lower.Contains("oni"))
            return QudGlyph.MonsterSamurai;
        if (lower.Contains("cobra") || lower.Contains("naja") || lower.Contains("vibora") || lower.Contains("sucuri"))
            return QudGlyph.MonsterCobra;

        if (lower.Contains("dragao") || lower.Contains("draco") || lower.Contains("serpe") || lower.Contains("wyvern"))
            return QudGlyph.MonsterDragon;
        if (lower.Contains("demonio") || lower.Contains("diabrete") || lower.Contains("senhor das cinzas"))
            return QudGlyph.MonsterDemon;
        if (lower.Contains("esqueleto") || lower.Contains("mumia") || lower.Contains("lich") || lower.Contains("zumbi") || lower.Contains("coveiro"))
            return QudGlyph.MonsterSkeleton;
        if (lower.Contains("gargula"))
            return QudGlyph.MonsterGargoyle;
        if (lower.Contains("serpente") || lower.Contains("basilisco") || lower.Contains("sanguessuga") || lower.Contains("crocodilo"))
            return QudGlyph.MonsterSerpent;
        if (lower.Contains("morcego") || lower.Contains("coruja") || lower.Contains("vespa") || lower.Contains("gafanhoto"))
            return QudGlyph.MonsterBat;
        if (lower.Contains("elemental") || lower.Contains("automato") || lower.Contains("constructo") || lower.Contains("esfinge"))
            return QudGlyph.MonsterElemental;
        if (!m.IsAggressive && (lower.Contains("cervo") || lower.Contains("raposa") || lower.Contains("tartaruga") || lower.Contains("espirito") || lower.Contains("gazela")))
            return QudGlyph.MonsterPeaceful;
        if (lower.Contains("yeti") || lower.Contains("valquiria") || lower.Contains("nevasca") || lower.Contains("urso") || lower.Contains("gorila"))
            return QudGlyph.MonsterYeti;
        if (lower.Contains("salamandra") || lower.Contains("magma") || lower.Contains("escorpiao") || lower.Contains("javali") || lower.Contains("rinoceronte") || lower.Contains("escaravelho"))
            return QudGlyph.MonsterFireBeast;
        if (lower.Contains("cavaleiro") || lower.Contains("sentinela") || lower.Contains("arquimago") || lower.Contains("mago") || lower.Contains("xama") || lower.Contains("necromante"))
            return QudGlyph.MonsterKnight;
        if (lower.Contains("sapo")) return QudGlyph.MonsterSlime;
        if (lower.Contains("ent") || lower.Contains("treant")) return QudGlyph.MonsterEnt;
        if (lower.Contains("espectro") || lower.Contains("banshee") || lower.Contains("alma") || lower.Contains("sombra")) return QudGlyph.MonsterSpecter;
        if (lower.Contains("hidra")) return QudGlyph.MonsterHydra;
        if (lower.Contains("golem") || lower.Contains("mamute") || lower.Contains("troll") || lower.Contains("gigante")) return QudGlyph.MonsterGolem;
        if (lower.Contains("bandido") || lower.Contains("saqueador") || lower.Contains("corsario") || lower.Contains("mercenario") || lower.Contains("renegado") || lower.Contains("cacador"))
            return QudGlyph.MonsterBandit;
        if (lower.Contains("estelar") || lower.Contains("meteor") || lower.Contains("abiss") || lower.Contains("vazio") || m.Glyph == '*') return QudGlyph.MonsterCosmic;
        return QudGlyph.MonsterGoblin;
    }

    private static void FillSolidGlyph(Color[] pixels, QudGlyph glyph, Color color)
    {
        var (gx, gy) = GetOrigin(glyph);
        for (var y = 0; y < GlyphSize; y++)
            for (var x = 0; x < GlyphSize; x++)
                pixels[((gy + y) * AtlasWidth) + (gx + x)] = color;
    }

    /// <summary>
    /// Renderiza cada sprite em resolução nativa 32×32 com:
    /// - Relevo especular (borda superior-esquerda mais luminosa, inferior-direita sombreada)
    /// - Contorno escuro fino ao redor da silhueta de entidades/objetos para destaque nítido sobre qualquer terreno!
    /// </summary>
    private static void StampEnhanced32Pattern(Color[] pixels, int glyphIndex, string[] rows, bool isEntityOrFx)
    {
        var (gx, gy) = GetOriginByIndex(glyphIndex);
        var srcH = Math.Min(16, rows.Length);
        var srcW = 16;

        bool IsFilled(int sx, int sy)
        {
            if (sx < 0 || sy < 0 || sx >= srcW || sy >= srcH) return false;
            var r = rows[sy];
            return sx < r.Length && r[sx] is '#' or '+' or '-';
        }

        // 1. Preenche blocos 2×2 com sombreamento bevelado de 4 tons para profundidade pixel-art 32×32
        for (var sy = 0; sy < srcH; sy++)
        {
            var row = rows[sy];
            for (var sx = 0; sx < Math.Min(srcW, row.Length); sx++)
            {
                var ch = row[sx];
                if (ch is not ('#' or '+' or '-'))
                    continue;

                var hasTop = IsFilled(sx, sy - 1);
                var hasLeft = IsFilled(sx - 1, sy);
                var hasBottom = IsFilled(sx, sy + 1);
                var hasRight = IsFilled(sx + 1, sy);

                var (tl, tr, bl, br) = ch switch
                {
                    '#' => (
                        (!hasTop || !hasLeft) ? ShadeSpec : ShadeBright,
                        !hasTop ? ShadeSpec : ShadeBright,
                        !hasLeft ? ShadeBright : ShadeMid,
                        (!hasBottom && !hasRight) ? ShadeMid : ShadeBright),
                    '+' => (
                        (!hasTop && !hasLeft) ? ShadeBright : ShadeMid,
                        ShadeMid,
                        ShadeMid,
                        (!hasBottom || !hasRight) ? ShadeDark : ShadeMid),
                    _ => (
                        ShadeDark,
                        ShadeDark,
                        ShadeDark,
                        (!hasBottom || !hasRight) ? ShadeOutline : ShadeDark)
                };

                var px = gx + (sx * 2);
                var py = gy + (sy * 2);
                pixels[(py * AtlasWidth) + px] = tl;
                pixels[(py * AtlasWidth) + px + 1] = tr;
                pixels[((py + 1) * AtlasWidth) + px] = bl;
                pixels[((py + 1) * AtlasWidth) + px + 1] = br;
            }
        }

        // 2. Contorno fino 1px em entidades/efeitos para nitidez cristalina em 2K/4K!
        if (isEntityOrFx)
        {
            var outlineMask = new bool[GlyphSize, GlyphSize];
            for (var y = 0; y < GlyphSize; y++)
            {
                for (var x = 0; x < GlyphSize; x++)
                {
                    if (pixels[((gy + y) * AtlasWidth) + (gx + x)].A > 0)
                        continue;

                    var touches =
                        (x > 0 && pixels[((gy + y) * AtlasWidth) + (gx + x - 1)].A > 0) ||
                        (x < GlyphSize - 1 && pixels[((gy + y) * AtlasWidth) + (gx + x + 1)].A > 0) ||
                        (y > 0 && pixels[((gy + y - 1) * AtlasWidth) + (gx + x)].A > 0) ||
                        (y < GlyphSize - 1 && pixels[((gy + y + 1) * AtlasWidth) + (gx + x)].A > 0);
                    outlineMask[x, y] = touches;
                }
            }

            for (var y = 0; y < GlyphSize; y++)
            {
                for (var x = 0; x < GlyphSize; x++)
                {
                    if (outlineMask[x, y])
                        pixels[((gy + y) * AtlasWidth) + (gx + x)] = ShadeOutline;
                }
            }
        }
    }

    private static (int X, int Y) GetOrigin(QudGlyph glyph) => GetOriginByIndex((int)glyph);

    private static (int X, int Y) GetOriginByIndex(int idx) =>
        ((idx % Columns) * GlyphSize, (idx / Columns) * GlyphSize);

    /// <summary>
    /// Gera o quadro animado (Frame B) proceduralmente com movimento característico para cada categoria:
    /// - Árvores: balanço de copa ao vento
    /// - Objetos (baú, cristal, armadilha, espadas, cadáver, farol): brilho especular / chispas / movimento
    /// - Voadores/Espectrais (dragão, morcego, demônio, gárgula, espectro, elemental, invocação): batimento de asas / flutuação
    /// - Slimes/Serpentes/Hidras: compressão elástica (squish &amp; bounce)
    /// - Heróis, NPCs, monstros bípedes e chefes: respiração viva com pés ancorados + leve balanço de armas/capa!
    /// </summary>
    private static string[] BuildAnimatedFrameBPattern(QudGlyph glyph, string[] baseRows)
    {
        var grid = new char[16, 16];
        for (var y = 0; y < 16; y++)
        {
            var r = y < baseRows.Length ? baseRows[y] : "";
            for (var x = 0; x < 16; x++)
                grid[x, y] = x < r.Length ? r[x] : '.';
        }

        var dst = new char[16, 16];
        for (var y = 0; y < 16; y++)
            for (var x = 0; x < 16; x++)
                dst[x, y] = '.';

        void CopyRowShifted(int srcY, int dstY, int dx)
        {
            if (srcY < 0 || srcY >= 16 || dstY < 0 || dstY >= 16) return;
            for (var x = 0; x < 16; x++)
            {
                var nx = x + dx;
                if (nx >= 0 && nx < 16 && grid[x, srcY] != '.')
                    dst[nx, dstY] = grid[x, srcY];
            }
        }

        void SetPixel(int x, int y, char c)
        {
            if (x >= 0 && x < 16 && y >= 0 && y < 16)
                dst[x, y] = c;
        }

        switch (glyph)
        {
            case QudGlyph.Tree1:
            case QudGlyph.Tree2:
                // Copa balança 1px ao vento, tronco permanece ancorado!
                for (var y = 0; y < 10; y++) CopyRowShifted(y, y, dx: 1);
                for (var y = 10; y < 16; y++) CopyRowShifted(y, y, dx: 0);
                break;

            case QudGlyph.TreasureChest:
                // Baú cintilante com reflexos dourados no tampo!
                for (var y = 0; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(3, 2, '#');
                SetPixel(12, 2, '#');
                SetPixel(7, 1, '+');
                SetPixel(8, 1, '#');
                SetPixel(13, 5, '#');
                break;

            case QudGlyph.Crystal:
                // Cristal pulsar com partículas luminosas orbitando!
                for (var y = 0; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(7, 0, '#');
                SetPixel(8, 0, '#');
                SetPixel(2, 4, '+');
                SetPixel(13, 5, '#');
                SetPixel(3, 10, '#');
                SetPixel(12, 11, '+');
                break;

            case QudGlyph.TrapTile:
                // Lâminas/espinhos da armadilha reluzem
                for (var y = 0; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(4, 4, '#');
                SetPixel(11, 4, '#');
                SetPixel(7, 7, '#');
                SetPixel(8, 8, '#');
                SetPixel(4, 11, '#');
                SetPixel(11, 11, '#');
                break;

            case QudGlyph.BattleSwords:
                // Espadas se chocam com faísca brilhante no centro!
                for (var y = 0; y < 16; y++) CopyRowShifted(y, Math.Max(0, y - 1), 0);
                SetPixel(7, 6, '#');
                SetPixel(8, 6, '#');
                SetPixel(7, 7, '#');
                SetPixel(8, 7, '#');
                SetPixel(6, 5, '+');
                SetPixel(9, 5, '+');
                break;

            case QudGlyph.CorpseRibcage:
                // Fogo-fátuo espectral sobe acima dos ossos!
                for (var y = 0; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(6, 1, '+');
                SetPixel(7, 0, '#');
                SetPixel(10, 2, '+');
                break;

            case QudGlyph.EventBeacon:
                // Farol de evento expande raios pulsantes
                for (var y = 0; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(2, 2, '#');
                SetPixel(13, 2, '#');
                SetPixel(1, 7, '#');
                SetPixel(14, 7, '#');
                SetPixel(7, 0, '#');
                SetPixel(8, 0, '#');
                break;

            case QudGlyph.MonsterSlime:
            case QudGlyph.MonsterSlimeSnow:
            case QudGlyph.MonsterSlimeMagma:
            case QudGlyph.MonsterSlimeMushroom:
            case QudGlyph.MonsterSlimeCrystal:
            case QudGlyph.MonsterSlimeSakura:
            case QudGlyph.MonsterHydra:
            case QudGlyph.MonsterSerpent:
            case QudGlyph.MonsterCobra:
            case QudGlyph.MonsterSpider:
            case QudGlyph.MonsterSpiderLava:
            case QudGlyph.MonsterSpiderIce:
            case QudGlyph.MonsterPlant:
                // Compressão elástica (squish vertical + leve abertura lateral)
                for (var y = 1; y < 15; y++) CopyRowShifted(y - 1, y, 0);
                for (var y = 12; y < 16; y++) CopyRowShifted(y, y, 0);
                SetPixel(2, 11, '+');
                SetPixel(13, 11, '+');
                break;

            case QudGlyph.MonsterBat:
            case QudGlyph.MonsterDragon:
            case QudGlyph.MonsterDemon:
            case QudGlyph.MonsterGargoyle:
            case QudGlyph.MonsterSpecter:
            case QudGlyph.MonsterElemental:
            case QudGlyph.MonsterCosmic:
            case QudGlyph.MonsterVampire:
            case QudGlyph.MonsterPhoenix:
            case QudGlyph.SummonAlly:
                // Flutuação / bater de asas (sobe 1px + chispas nas extremidades das asas!)
                for (var y = 1; y < 16; y++) CopyRowShifted(y, y - 1, 0);
                SetPixel(1, 3, '#');
                SetPixel(14, 3, '#');
                break;

            default:
                // Herói, Jogadores, NPCs, Monstros bípedes e Chefes:
                // Tronco respira (desce 1px nas linhas 1..11) com pés ancorados (linhas 12..15) + brilho na arma/ombral!
                for (var y = 11; y >= 1; y--) CopyRowShifted(y - 1, y, 0);
                for (var y = 12; y < 16; y++) CopyRowShifted(y, y, 0);
                // Realce dinâmico em ombros/armas/ferramentas
                if (glyph is QudGlyph.HeroSelf or QudGlyph.OtherPlayer or QudGlyph.PartyAlly or QudGlyph.NpcGuard or QudGlyph.MonsterKnight or QudGlyph.BossDungeon or QudGlyph.BossRaid)
                {
                    SetPixel(13, 4, '#');
                    SetPixel(14, 3, '+');
                }
                else if (glyph is QudGlyph.NpcBlacksmith)
                {
                    SetPixel(12, 2, '#');
                    SetPixel(13, 2, '#');
                    SetPixel(13, 3, '+');
                }
                else if (glyph is QudGlyph.NpcMerchant or QudGlyph.NpcQuestGuide or QudGlyph.NpcDistressed)
                {
                    SetPixel(3, 3, '#');
                    SetPixel(12, 3, '+');
                }
                break;
        }

        var result = new string[16];
        for (var y = 0; y < 16; y++)
        {
            var line = new char[16];
            for (var x = 0; x < 16; x++) line[x] = dst[x, y];
            result[y] = new string(line);
        }
        return result;
    }

    private static readonly Dictionary<QudGlyph, string[]> ExtraSpritePatterns = new()
    {
        [QudGlyph.Snow] =
        [
            "................",
            "..+.........-...",
            ".+#+........+...",
            "..+.............",
            "................",
            ".........+......",
            "........+#+.....",
            ".........+......",
            "................",
            "...-............",
            "...+.......-....",
            "..........+#+...",
            "...........+....",
            "................",
            ".....+..........",
            "................"
        ],
        [QudGlyph.Lava1] =
        [
            "................",
            "..-+###+-.......",
            ".-+#+++##+-..-..",
            "....---+--..+#..",
            "............-+..",
            "......-+##+-....",
            ".....+#++++#+...",
            "....-+------+-..",
            "................",
            ".-+##+-.........",
            ".+#+++#+-..-+##.",
            "..------+..+#++.",
            "............---.",
            "....-+###+-.....",
            "....-+++++-.....",
            "................"
        ],
        [QudGlyph.Lava2] =
        [
            "................",
            "......-+###+-...",
            ".....-+#+++##+-.",
            ".-......---+--..",
            ".#+.............",
            ".+-.......-+##+.",
            ".........+#++++#",
            "........-+------",
            "................",
            ".....-+##+-.....",
            ".##+-+#+++#+-...",
            ".++#+------+....",
            ".---............",
            ".........-+###+.",
            ".........-+++++.",
            "................"
        ],
        [QudGlyph.RuinsFloor] =
        [
            "----------------",
            "-++..+----..++.-",
            "-+....+--+....+-",
            "-....+-##-+....-",
            "-....-####-....-",
            "-....+-##-+....-",
            "-+....+--+....+-",
            "-++..+----..++.-",
            "----------------",
            "-..++......++..-",
            "-..+........+..-",
            "-......++......-",
            "-.....+##+.....-",
            "-......++......-",
            "-..++......++..-",
            "----------------"
        ],
        [QudGlyph.AbyssGround] =
        [
            "................",
            "..-........-....",
            "...+..--..+.....",
            "....-+##+-......",
            "...-+####+-.....",
            "....-+##+-......",
            ".....-++-.......",
            "................",
            "........-.......",
            ".......+#+......",
            "..-.....+....-..",
            "..+..........+..",
            "................",
            ".....-....-.....",
            "......+..+......",
            "................"
        ],
        [QudGlyph.Crystal] =
        [
            ".......##.......",
            "......####......",
            ".....##+##......",
            ".....#+++#......",
            "....##++###.....",
            "...###+++#++....",
            "...#++++++##....",
            "..##++##+++#....",
            "..#+++##+++##...",
            "..#+++++++++#...",
            "...##+++++##....",
            "...-+#####+-....",
            "....-+++++-.....",
            "....--+++--.....",
            ".....-----......",
            "................"
        ],
        [QudGlyph.Bridge] =
        [
            "################",
            "----------------",
            "+##++##++##++##+",
            "+##++##++##++##+",
            "----------------",
            "+##++##++##++##+",
            "+##++##++##++##+",
            "----------------",
            "+##++##++##++##+",
            "+##++##++##++##+",
            "----------------",
            "+##++##++##++##+",
            "+##++##++##++##+",
            "----------------",
            "################",
            "................"
        ],
        [QudGlyph.MonsterPeaceful] =
        [
            "...#.......#....",
            "..#+#.....#+#...",
            "...##.....##....",
            "....+#####+.....",
            "....##+#+##.....",
            ".....#####......",
            "....+#####+.....",
            "...#########....",
            "...##+++++##....",
            "...#########....",
            "....#######.....",
            "....##...##.....",
            "....##...##.....",
            "....##...##.....",
            "...--.....--....",
            "................"
        ],
        [QudGlyph.MonsterYeti] =
        [
            ".....######.....",
            "...##########...",
            "..###-####-###..",
            "..############..",
            ".####++++++####.",
            "#####++++++#####",
            "####++++++++####",
            "###++++++++++###",
            "###++######++###",
            "..###++++++###..",
            "..############..",
            "...####..####...",
            "...###....###...",
            "..####....####..",
            "..---......---..",
            "................"
        ],
        [QudGlyph.MonsterFireBeast] =
        [
            "....#.....#.....",
            "...###...###....",
            "..#####+#####...",
            ".###-#####-###..",
            "..###########...",
            "...#########....",
            "..###+++++###...",
            ".####+++++####..",
            "#..#########..#.",
            "##..#######..##.",
            ".##.#######.##..",
            "..###.###.###...",
            "....##...##.....",
            "...###...###....",
            "...--.....--....",
            "................"
        ],
        [QudGlyph.MonsterKnight] =
        [
            "......####......",
            ".....######.....",
            "....###--###....",
            "....########....",
            "...-########-...",
            "..###++++++###..",
            ".####++##++####.",
            ".#.##++++++##.#.",
            ".#.##########.#.",
            "...##########...",
            "....########....",
            "....###..###....",
            "....###..###....",
            "...####..####...",
            "...---....---...",
            "................"
        ],
        [QudGlyph.FxCounterRing] =
        [
            "....########....",
            "..###++++++###..",
            ".##++......++##.",
            ".#+....##....+#.",
            "##...######...##",
            "#+...##++##...+#",
            "#+..###++###..+#",
            "#+..##++++##..+#",
            "#+..###++###..+#",
            "#+...##++##...+#",
            "##...######...##",
            ".#+....##....+#.",
            ".##++......++##.",
            "..###++++++###..",
            "....########....",
            "................"
        ],
        [QudGlyph.FxMarkReticle] =
        [
            ".......##.......",
            ".......##.......",
            "....+######+....",
            "...##++..++##...",
            "..##+..##..+##..",
            "..#+...##...+#..",
            "######.##.######",
            "######....######",
            "..#+...##...+#..",
            "..##+..##..+##..",
            "...##++..++##...",
            "....+######+....",
            ".......##.......",
            ".......##.......",
            "................",
            "................"
        ],
        [QudGlyph.FxChargeOrb] =
        [
            "................",
            ".......##.......",
            "......####......",
            "....+######+....",
            "...###++++###...",
            "..###++##++###..",
            "..##++####++##..",
            ".###+######+###.",
            ".###+######+###.",
            "..##++####++##..",
            "..###++##++###..",
            "...###++++###...",
            "....+######+....",
            "......####......",
            ".......##.......",
            "................"
        ],
        // === 16 NOVOS SPRITES EXCLUSIVOS DE INIMIGOS E VARIANTES POR BIOMA ===
        [QudGlyph.MonsterSlimeSnow] =
        [
            ".......##.......",
            "....#..##..#....",
            ".....+####+.....",
            "...+########+...",
            "..####++++####..",
            ".###++++++++###.",
            ".##++-####-++##.",
            ".##++######++##.",
            "###++++++++++###",
            "##++++####++++##",
            "##++++++++++++##",
            ".###++++++++###.",
            "..############..",
            "...----------...",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSlimeMagma] =
        [
            ".....#....#.....",
            "....##.##.##....",
            "...+########+...",
            "..####++++####..",
            ".###++####++###.",
            ".##++######++##.",
            "###++-####-++###",
            "##++++####++++##",
            "##++########++##",
            "###++++++++++###",
            "####++++++++####",
            ".##############.",
            "..--########--..",
            "...----------...",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSlimeMushroom] =
        [
            "....########....",
            "..###++##++###..",
            ".##++######++##.",
            ".##############.",
            "..-##########-..",
            "...+########+...",
            "..###++++++###..",
            "..##+-####-+##..",
            ".###++++++++###.",
            ".##++++++++++##.",
            ".###++++++++###.",
            "..############..",
            "...----------...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSlimeCrystal] =
        [
            ".......##.......",
            "......####......",
            "....#+####+#....",
            "...####++####...",
            "..##++####++##..",
            ".##++######++##.",
            ".##++-####-++##.",
            "###++++++++++###",
            "##++##++++##++##",
            ".##++++++++++##.",
            "..###++++++###..",
            "...##########...",
            "....--------....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSlimeSakura] =
        [
            ".....##..##.....",
            "....########....",
            ".....##++##.....",
            "...+########+...",
            "..###++++++###..",
            ".###++++++++###.",
            ".##++-####-++##.",
            ".##++++++++++##.",
            "###++######++###",
            "##++++++++++++##",
            ".###++++++++###.",
            "..############..",
            "...----------...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterWolfFrost] =
        [
            "..##........##..",
            "..###......###..",
            "..############..",
            ".###-######-###.",
            ".##############.",
            "..###++++++###..",
            ".##+########+##.",
            "###++######++###",
            "##+++######+++##",
            ".##++######++##.",
            "..############..",
            "..###..##..###..",
            "..##...##...##..",
            ".###........###.",
            ".--..........--.",
            "................"
        ],
        [QudGlyph.MonsterSpiderLava] =
        [
            ".#...#....#...#.",
            "..#..######..#..",
            "...##########...",
            "#..###++++###..#",
            ".#.##+####+##.#.",
            "..###-####-###..",
            ".##############.",
            "#..###++++###..#",
            "..##++++++++##..",
            ".#..########..#.",
            "#...##.##.##...#",
            "....#..##..#....",
            "...#........#...",
            "..#..........#..",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSpiderIce] =
        [
            "#.....####.....#",
            ".#...##++##...#.",
            "..#.##++++##.#..",
            "...##########...",
            ".#.##-####-##.#.",
            "#..###++++###..#",
            "..####++++####..",
            ".#.##++++++##.#.",
            "#...########...#",
            "..#..######..#..",
            ".#...##..##...#.",
            "#...#......#...#",
            "...#........#...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterMushroom] =
        [
            "....########....",
            "..###++##++###..",
            ".##++######++##.",
            "###+##++++##+###",
            "################",
            ".--------------.",
            "....########....",
            "....##-##-##....",
            "....########....",
            "...###++++###...",
            "..##.######.##..",
            "..#..######..#..",
            ".....##..##.....",
            "....###..###....",
            "....--....--....",
            "................"
        ],
        [QudGlyph.MonsterLion] =
        [
            "...##########...",
            "..###++++++###..",
            ".###+######+###.",
            ".##+#-####-#+##.",
            ".###+######+###.",
            "..###++##++###..",
            "...##########...",
            "..############..",
            ".###++++++++###.",
            ".##++++++++++##.",
            "..############..",
            "..###......###..",
            "..##........##..",
            ".###........###.",
            ".--..........--.",
            "................"
        ],
        [QudGlyph.MonsterVampire] =
        [
            ".....######.....",
            "....########....",
            "....##-##-##....",
            "...##########...",
            ".####++++++####.",
            "##.###++++###.##",
            "##..########..##",
            "###.########.###",
            "###..######..###",
            ".##..######..##.",
            "..#..######..#..",
            ".....##..##.....",
            "....###..###....",
            "....##....##....",
            "...--......--...",
            "................"
        ],
        [QudGlyph.MonsterPlant] =
        [
            "...##..##..##...",
            "..####+##+####..",
            ".###++++++++###.",
            ".##+########+##.",
            ".###+#-##-#+###.",
            "..############..",
            "...##########...",
            ".....######.....",
            "..##..####..##..",
            ".####.####.####.",
            "..###.####.###..",
            "......####......",
            ".....######.....",
            "....###++###....",
            "...---....---...",
            "................"
        ],
        [QudGlyph.MonsterKitsune] =
        [
            ".##........##...",
            ".###......###...",
            "..##########..#.",
            "..##-####-##.##.",
            "...########.###.",
            "....######..###.",
            "...########.###.",
            "..###++++#####..",
            "..##++++++###...",
            "..##########....",
            "...###..###.....",
            "...##....##.....",
            "..###....###....",
            "..--......--....",
            "................",
            "................"
        ],
        [QudGlyph.MonsterPhoenix] =
        [
            ".......##.......",
            "#.....####.....#",
            "##...######...##",
            "###.##+##+##.###",
            "####+######+####",
            ".#####++++#####.",
            "..####++++####..",
            "...###+##+###...",
            ".....######.....",
            "....###++###....",
            "...##.####.##...",
            "..#...####...#..",
            ".....##..##.....",
            "....#..##..#....",
            "...#........#...",
            "................"
        ],
        [QudGlyph.MonsterSamurai] =
        [
            "..#...####...#..",
            "...##########...",
            "....########....",
            "....##-##-##....",
            "...##########...",
            "..###++++++###.#",
            ".####++##++####.",
            ".#.##++++++##.#.",
            "...##########...",
            "..############..",
            "..###.####.###..",
            "...##..##..##...",
            "...##......##...",
            "..###......###..",
            "..--........--..",
            "................"
        ],
        [QudGlyph.MonsterCobra] =
        [
            ".....######.....",
            "...##########...",
            "..###-####-###..",
            ".####++++++####.",
            ".###++####++###.",
            ".###++++++++###.",
            "..###++++++###..",
            "....########....",
            ".....######.....",
            "....########....",
            "...###++++###...",
            "..###++++++###..",
            "..############..",
            "...##########...",
            "....--------....",
            "................"
        ],
        // === 6 NOVOS TERRENOS DE BIOMA ===
        [QudGlyph.CherryGround] =
        [
            "................",
            "...+........+...",
            "..+#+......+#...",
            "...+............",
            "................",
            "..........+.....",
            ".........+#+....",
            "..........+.....",
            "................",
            "....+...........",
            "...+#+.....+....",
            "....+.....+#+...",
            "...........+....",
            "................",
            ".......+........",
            "................"
        ],
        [QudGlyph.MushroomFloor] =
        [
            "................",
            "...++...........",
            "..+##+..........",
            "...--.......++..",
            "...+.......+##+.",
            "............--..",
            "............+...",
            ".......++.......",
            "......+##+......",
            ".......--.......",
            ".......+........",
            "..++............",
            ".+##+.......++..",
            "..--.......+##+.",
            "..+.........--..",
            "................"
        ],
        [QudGlyph.SavannaGrass] =
        [
            "................",
            "..+.....+.......",
            "..+.....+....+..",
            ".++....++....+..",
            "............++..",
            "................",
            ".....+..........",
            ".....+.....+....",
            "....++.....+....",
            "..........++....",
            "..+.............",
            "..+....+........",
            ".++....+.....+..",
            "......++.....+..",
            "............++..",
            "................"
        ],
        [QudGlyph.GraveyardSoil] =
        [
            "................",
            ".....+..........",
            "....+#+.........",
            ".....+..........",
            ".....-......-...",
            "...........---..",
            "................",
            "................",
            "..-........+....",
            ".---......+#+...",
            "...........+....",
            "...........-....",
            "......--........",
            ".....----.......",
            "................",
            "................"
        ],
        [QudGlyph.JungleFloor] =
        [
            "................",
            ".++......++.....",
            "..+#+.....+#+...",
            "...++......++...",
            "................",
            "..........++....",
            "...++......+#+..",
            "....+#+.....++..",
            ".....++.........",
            "................",
            ".++.......++....",
            "..+#+......+#+..",
            "...++.......++..",
            "................",
            "......++........",
            "................"
        ],
        [QudGlyph.AshGround] =
        [
            "................",
            "..--.......-....",
            ".----+....--+...",
            "................",
            ".......--.......",
            "......---.......",
            "................",
            "...........--...",
            "...-......---+..",
            "..--+...........",
            "................",
            "........--......",
            "..--...----.....",
            ".---+...........",
            "................",
            "................"
        ]
    };

    // Sprites pixel-art 16×16 base convertidos com realce especular e contorno para 32×32:
    // '#' = brilho principal, '+' = meio-tom, '-' = sombra/contorno, '.' = fundo
    private static readonly Dictionary<QudGlyph, string[]> SpritePatterns = new()
    {
        [QudGlyph.Grass1] =
        [
            "................",
            "................",
            "....-...........",
            "....+...........",
            "...-+......-....",
            "...........+....",
            "................",
            "........-.......",
            ".......-+.......",
            "..-.............",
            "..+-........-...",
            "............+...",
            "......-.........",
            ".....-+..-......",
            "................",
            "................"
        ],
        [QudGlyph.Grass2] =
        [
            "................",
            "..........-.....",
            ".........+#.....",
            "..........+.....",
            "................",
            "...-............",
            "..-+.-..........",
            "................",
            "............-...",
            "...........-+...",
            ".....-..........",
            "....+#-.........",
            ".....+..........",
            "................",
            "..-.......-.....",
            "................"
        ],
        [QudGlyph.Grass3] =
        [
            "................",
            "................",
            ".......--.......",
            "................",
            "..-.............",
            "..+.............",
            "...........--...",
            "................",
            ".....-..........",
            "....-+..........",
            "................",
            "..........-.....",
            ".........-+.....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Tree1] =
        [
            ".....++++++.....",
            "...++######++...",
            "..+#++####++#+..",
            ".+##+######+##+.",
            ".+###+####+###+.",
            "..++###++###++..",
            "...--++##++--...",
            "......+##+......",
            "......-##-......",
            "......-##-......",
            ".....--##--.....",
            "......-##-......",
            ".....--##--.....",
            "....--####--....",
            "...--..--..--...",
            "................"
        ],
        [QudGlyph.Tree2] =
        [
            ".......##.......",
            "......+##+......",
            ".....+####+.....",
            "....++####++....",
            ".....+####+.....",
            "....++####++....",
            "...+########+...",
            "....++####++....",
            "...+########+...",
            "..++########++..",
            "....--+##+--....",
            "......-##-......",
            "......-##-......",
            ".....--##--.....",
            "....--....--....",
            "................"
        ],
        [QudGlyph.Water1] =
        [
            "................",
            "..++......++....",
            ".+##++..++##++..",
            "....++##++..++..",
            "................",
            "......--....--..",
            "....--..--......",
            "................",
            "....++......++..",
            "..++##++..++##+.",
            ".+....++##++....",
            "................",
            "..--......--....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Water2] =
        [
            "................",
            "....++......++..",
            "..++##++..++##+.",
            ".+....++##++....",
            "................",
            "..--......--....",
            "................",
            "................",
            "..++......++....",
            ".+##++..++##++..",
            "....++##++..++..",
            "................",
            "......--....--..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.StoneWall] =
        [
            "################",
            "#++++++-#++++++-",
            "#++++++-#++++++-",
            "#++++++-#++++++-",
            "----------------",
            "+++-#++++++-#+++",
            "+++-#++++++-#+++",
            "+++-#++++++-#+++",
            "----------------",
            "#++++++-#++++++-",
            "#++++++-#++++++-",
            "#++++++-#++++++-",
            "----------------",
            "+++-#++++++-#+++",
            "+++-#++++++-#+++",
            "----------------"
        ],
        [QudGlyph.Road] =
        [
            "................",
            "..---.....---...",
            ".-+++-...-+++-..",
            "..---.....---...",
            "......---.......",
            ".....-+++-......",
            "......---.......",
            ".---........---.",
            "-+++-......-+++-",
            ".---........---.",
            ".....---........",
            "....-+++-..---..",
            ".....---..-+++-.",
            "...........---..",
            "................",
            "................"
        ],
        [QudGlyph.TownFloor] =
        [
            "................",
            ".--------------.",
            ".-............-.",
            ".-..--....--..-.",
            ".-............-.",
            ".-............-.",
            ".-.....++.....-.",
            ".-....+--+....-.",
            ".-....+--+....-.",
            ".-.....++.....-.",
            ".-............-.",
            ".-............-.",
            ".-..--....--..-.",
            ".-............-.",
            ".--------------.",
            "................"
        ],
        [QudGlyph.PvpGround] =
        [
            "................",
            "...-........-...",
            "....-......-....",
            ".....+....+.....",
            "......-..-......",
            ".......++.......",
            "......+..+......",
            ".....-....-.....",
            "...--......--...",
            "..-..........-..",
            "......-..-......",
            ".....+....+.....",
            "....-......-....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.DungeonPortal1] =
        [
            "....++++++++....",
            "..++########++..",
            ".+##++----++##+.",
            ".+#+-..##..-+##.",
            "+#+-.+####+.-+#+",
            "+#+-+#+--+#+-+#+",
            "+#+-+#-##-#+-+#+",
            "+#+-+#-##-#+-+#+",
            "+#+-+#+--+#+-+#+",
            "+#+-.+####+.-+#+",
            "+#+-...++...-+#+",
            "+#+..........+#+",
            "+#+..........+#+",
            "+#+..........+#+",
            "###----------###",
            "................"
        ],
        [QudGlyph.DungeonPortal2] =
        [
            "....++++++++....",
            "..++########++..",
            ".+##++----++##+.",
            ".+#+-..++..-+##.",
            "+#+-..####..-+#+",
            "+#+-.+#--#+.-+#+",
            "+#+-+#+##+#+-+#+",
            "+#+-+#+##+#+-+#+",
            "+#+-.+#--#+.-+#+",
            "+#+-..####..-+#+",
            "+#+-...##...-+#+",
            "+#+..........+#+",
            "+#+..........+#+",
            "+#+..........+#+",
            "###----------###",
            "................"
        ],
        [QudGlyph.Swamp] =
        [
            "................",
            "...+............",
            "...+.......++...",
            "..-+......+##+..",
            "...........++...",
            "......--........",
            ".....-++-.......",
            "......--........",
            "............+...",
            "..++........+...",
            ".+##+......-+...",
            "..++............",
            "........--......",
            ".......-++-.....",
            "................",
            "................"
        ],
        [QudGlyph.Sand1] =
        [
            "................",
            "................",
            "..---........... ",
            ".-+++---........",
            "......---.......",
            "................",
            "........---.....",
            ".......-+++---..",
            ".............--.",
            "................",
            "...---..........",
            "..-+++---.......",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Sand2] =
        [
            "................",
            "........+.......",
            "......+.+.......",
            "......+++.+.....",
            "........+++.....",
            "........+.......",
            "........+.......",
            ".......-+-......",
            "................",
            "..---...........",
            ".-+++---........",
            "................",
            "..........--....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Mountain] =
        [
            "................",
            ".......##.......",
            "......####......",
            ".....##++##.....",
            "....##++++##....",
            "...##++++++##...",
            "...#++-+++++#...",
            "..##+-++++++##..",
            "..#+-++++-+++#..",
            ".##+-++++-+++##.",
            ".#+-+++++--+++#.",
            "##+-+++++---++##",
            "#+-++++++----++#",
            "################",
            "----------------",
            "................"
        ],
        [QudGlyph.DungeonFloor] =
        [
            "................",
            "................",
            "..-........-....",
            "................",
            "................",
            ".......-........",
            "................",
            "................",
            "............-...",
            "................",
            "....-...........",
            "................",
            ".........-......",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.TreasureChest] =
        [
            "................",
            "................",
            "..############..",
            ".#+##########+#.",
            ".#+----------+##",
            ".##############.",
            ".#+++++##+++++#.",
            ".#+++++##+++++#.",
            ".##############.",
            ".#+++++##+++++#.",
            ".#++++++++++++#.",
            ".#++++++++++++#.",
            ".##############.",
            "..------------..",
            "................",
            "................"
        ],
        [QudGlyph.TrapTile] =
        [
            "................",
            "................",
            "...#........#...",
            "..###......###..",
            "...#...##...#...",
            "......####......",
            "....---##---....",
            "...-++----++-...",
            "...-++----++-...",
            "....---##---....",
            "......####......",
            "...#...##...#...",
            "..###......###..",
            "...#........#...",
            "................",
            "................"
        ],
        [QudGlyph.HeroSelf] =
        [
            "......####......",
            ".....######.....",
            "....##++++##....",
            "....#+####+#....",
            ".....######.....",
            "....++####++..#.",
            "...+##++++##..#.",
            "..+##+####+##.#.",
            "..+#++####++###.",
            "..+#.+####+.#...",
            ".....+####+.....",
            ".....+##+##.....",
            ".....+##.##.....",
            ".....+#...#.....",
            "....###...###...",
            "................"
        ],
        [QudGlyph.OtherPlayer] =
        [
            "......####......",
            ".....######.....",
            ".....#+##+#.....",
            ".....######.....",
            "......++++......",
            "....++####++....",
            "...+##++++##+...",
            "...+#+####+#+...",
            "...+#.####.#+...",
            "......####......",
            ".....+####+.....",
            ".....##..##.....",
            ".....##..##.....",
            ".....##..##.....",
            "....###..###....",
            "................"
        ],
        [QudGlyph.PartyAlly] =
        [
            "..#...####......",
            ".###.######.....",
            "..#..#+##+#.....",
            ".....######.....",
            "....++####++....",
            "...+##++++##+...",
            "...+#+####+#+...",
            "...+#.####.#+...",
            "......####......",
            ".....+####+.....",
            ".....##..##.....",
            ".....##..##.....",
            ".....##..##.....",
            "....###..###....",
            "................",
            "................"
        ],
        [QudGlyph.NpcMerchant] =
        [
            ".....######.....",
            "....########....",
            "....#+####+#....",
            ".....######.....",
            "...++++++++++...",
            "..++########++..",
            ".++##+####+##++.",
            ".+##++####++##+.",
            ".+##.+####+.##+.",
            "..++.+####+.++..",
            ".....######.....",
            "....########....",
            "....##++++##....",
            "....########....",
            "....--....--....",
            "................"
        ],
        [QudGlyph.NpcBlacksmith] =
        [
            "......####...##.",
            ".....######.###.",
            ".....#+##+#..##.",
            ".....######..+..",
            "...++######++...",
            "..+##++++++##...",
            "..+#+######+#...",
            "..+#+######+#...",
            "....+######+....",
            ".....######.....",
            ".....##..##.....",
            ".....##..##.....",
            "....###..###....",
            "....---..---....",
            "................",
            "................"
        ],
        [QudGlyph.NpcGuard] =
        [
            ".......##.......",
            ".....######.....",
            ".....#+##+#.....",
            ".....######...#.",
            "..++++####++..#.",
            ".+####+##+###.#.",
            ".+#++#+##++####.",
            ".+#++#+##+..#...",
            ".+####+##+..#...",
            "..++++####..#...",
            ".....##..##.#...",
            ".....##..##.#...",
            ".....##..##.....",
            "....###..###....",
            "................",
            "................"
        ],
        [QudGlyph.NpcQuestGuide] =
        [
            ".......##.......",
            "......####......",
            ".....######.....",
            "....##+##+##....",
            ".....######..##.",
            "....+######+.##.",
            "...+##++++##.+..",
            "...+#+####+#.+..",
            "...+#+####+#.+..",
            "....+######+.+..",
            "....########.+..",
            "....########....",
            "....##++++##....",
            "....########....",
            "................",
            "................"
        ],
        [QudGlyph.NpcDistressed] =
        [
            ".......##.......",
            ".......##.......",
            "................",
            "......####......",
            "..#..######..#..",
            "..#.+#+##+#+.#..",
            "..##.######.##..",
            "...++######++...",
            ".....######.....",
            ".....+####+.....",
            ".....##..##.....",
            ".....##..##.....",
            "....###..###....",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterGoblin] =
        [
            "................",
            "..##........##..",
            "...###....###...",
            "....########....",
            "....#+#++#+#....",
            "....########....",
            ".....+####+...#.",
            "...++######++#..",
            "..+#+######+#...",
            "..+#.+####+.....",
            ".....##..##.....",
            "....##....##....",
            "...###....###...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSlime] =
        [
            "................",
            "................",
            "................",
            "......++++......",
            "....++####++....",
            "...+##++++##+...",
            "..+#++####++#+..",
            "..+#+##++##+#+..",
            ".+##++####++##+.",
            ".+##++++++++##+.",
            ".+############+.",
            "..############..",
            "...--######--...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterWolf] =
        [
            "................",
            "................",
            "..#...#.........",
            "..##.##.........",
            "..#####.........",
            ".##+#####++++...",
            ".#############..",
            "..#############+",
            "...+#########++#",
            "....##+++++##...",
            "....##.....##...",
            "...##......##...",
            "...##......##...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterEnt] =
        [
            "...++######++...",
            "..+##+####+##+..",
            ".+###+####+###+.",
            "..++########++..",
            "....##+##+##....",
            "...+##++++##+...",
            "..+##+####+##+..",
            ".+#..######..#+.",
            ".....######.....",
            "....###++###....",
            "....##....##....",
            "...###....###...",
            "..###......###..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSpecter] =
        [
            ".....######.....",
            "....########....",
            "...##++++++##...",
            "...#+##++##+#...",
            "...##++++++##...",
            "..+##########+..",
            "..+##++++++##+..",
            "..+##+####+##+..",
            "...##########...",
            "...+##+##+##+...",
            "...+#..##..#+...",
            "....+..++..+....",
            ".......+........",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterHydra] =
        [
            "..##...##...##..",
            ".#+#..#+#..#+#..",
            "..##...##...##..",
            "...+#..##..#+...",
            "....+#.##.#+....",
            ".....######.....",
            "....########....",
            "...##++++++##...",
            "..+##+####+##+..",
            "..############..",
            "...###++++###...",
            "..###......###..",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterGolem] =
        [
            ".....######.....",
            "....########....",
            "....#+####+#....",
            "..############..",
            ".##############.",
            ".###+######+###.",
            ".###+######+###.",
            ".###.######.###.",
            "..##.######.##..",
            ".....######.....",
            "....###..###....",
            "....###..###....",
            "...####..####...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterBandit] =
        [
            ".....######.....",
            "....########....",
            "....#-####-#....",
            "....########....",
            ".#...++++++...#.",
            "..#.+######+.#..",
            "...#+######+#...",
            "....+######+....",
            ".....######.....",
            ".....##..##.....",
            "....##....##....",
            "....##....##....",
            "...###....###...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterCosmic] =
        [
            ".......##.......",
            ".......##.......",
            "..#...####...#..",
            "...#.######.#...",
            "....##++++##....",
            "..###+#++#+###..",
            "######+##+######",
            "######+##+######",
            "..###+#++#+###..",
            "....##++++##....",
            "...#.######.#...",
            "..#...####...#..",
            ".......##.......",
            ".......##.......",
            "................",
            "................"
        ],
        [QudGlyph.BossDungeon] =
        [
            ".##..........##.",
            "..###..##..###..",
            "...##########...",
            "...##+#++#+##...",
            "....########....",
            "..############..",
            ".###++####++###.",
            ".###+######+###.",
            ".##.+######+.##.",
            "....+######+....",
            "...####++####...",
            "...###....###...",
            "..####....####..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.BossRaid] =
        [
            ".#..#..##..#..#.",
            "###.########.###",
            "####+######+####",
            "###+##+##+##+###",
            "##++########++##",
            ".++##########++.",
            "..###+####+###..",
            ".####+####+####.",
            ".###.+####+.###.",
            ".....######.....",
            "....###++###....",
            "...###....###...",
            "..####....####..",
            ".####......####.",
            "................",
            "................"
        ],
        [QudGlyph.BattleSwords] =
        [
            "................",
            ".##..........##.",
            ".###........###.",
            "..###......###..",
            "...###....###...",
            "....###..###....",
            ".....######.....",
            "......####......",
            ".....######.....",
            "....###..###....",
            "..####....####..",
            "...##......##...",
            "..##........##..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.CorpseRibcage] =
        [
            "................",
            ".....######.....",
            "....########....",
            "....#+#++#+#....",
            ".....######.....",
            "......####......",
            "....###++###....",
            ".....++##++.....",
            "....###++###....",
            ".....++##++.....",
            "....###++###....",
            "......####......",
            "...###....###...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.EventBeacon] =
        [
            ".......##.......",
            "......####......",
            ".....######.....",
            "....###++###....",
            "...###+##+###...",
            "..###+####+###..",
            ".###+######+###.",
            "..###+####+###..",
            "...###+##+###...",
            "....###++###....",
            ".....######.....",
            "......####......",
            ".......##.......",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.HoverReticle] =
        [
            "####........####",
            "#..............#",
            "#..............#",
            "#..............#",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "#..............#",
            "#..............#",
            "#..............#",
            "####........####"
        ],
        [QudGlyph.FxSlash1] =
        [
            "............###.",
            "...........####.",
            "..........####..",
            ".........####+..",
            "........####+...",
            ".......####+....",
            "......####+.....",
            ".....####+......",
            "....####+.......",
            "...####+........",
            "..####+.........",
            ".####+..........",
            ".###+...........",
            ".##.............",
            "................",
            "................"
        ],
        [QudGlyph.FxSlash2] =
        [
            ".##..........##.",
            "..###......###..",
            "...###....###...",
            "....###..###....",
            ".....######.....",
            "......####......",
            "....########....",
            "......####......",
            ".....######.....",
            "....###..###....",
            "...###....###...",
            "..###......###..",
            ".##..........##.",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxFireball] =
        [
            "......-++.......",
            "....-+####-.....",
            "...+########+...",
            "..+###++++###+..",
            ".+###+####+###+.",
            ".+###+####+###+.",
            "..+###++++###+..",
            "...+########+...",
            "..-+########+-..",
            ".-+..+####+..-..",
            ".....-+##+-.....",
            ".......++.......",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxArcaneBolt] =
        [
            ".......##.......",
            "......####......",
            "..#...####...#..",
            "...#..+##+..#...",
            "....#.####.#....",
            ".....######.....",
            "################",
            "################",
            ".....######.....",
            "....#.####.#....",
            "...#..+##+..#...",
            "..#...####...#..",
            "......####......",
            ".......##.......",
            "................",
            "................"
        ],
        [QudGlyph.FxHealSparkle] =
        [
            ".......##.......",
            ".......##.......",
            "..+...####...+..",
            "......####......",
            ".....######.....",
            "..############..",
            "..############..",
            ".....######.....",
            "......####......",
            "..+...####...+..",
            ".......##.......",
            ".......##.......",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxShieldAura] =
        [
            "....++++++++....",
            "..++########++..",
            ".+#+........+#+.",
            "+#+..........+#+",
            "+#............#+",
            "+#............#+",
            "+#............#+",
            "+#............#+",
            "+#............#+",
            "+#............#+",
            "+#+..........+#+",
            ".+#+........+#+.",
            "..++########++..",
            "....++++++++....",
            "................",
            "................"
        ],
        [QudGlyph.FxAmbientMote] =
        [
            "................",
            "................",
            "................",
            "................",
            "................",
            ".......+........",
            "......+#+.......",
            ".......+........",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxGroundShadow] =
        [
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "....--------....",
            "..------------+.",
            ".--------------.",
            "..------------..",
            "....--------....",
            "................"
        ],
        [QudGlyph.FxLightning] =
        [
            ".........###....",
            "........###+....",
            ".......###+.....",
            "......###+......",
            ".....####.......",
            "....########....",
            "....+#######....",
            "........###+....",
            ".......###+.....",
            "......###+......",
            ".....###+.......",
            "....###+........",
            "...###+.........",
            "..##+...........",
            ".#+.............",
            "................"
        ],
        [QudGlyph.FxMeteor] =
        [
            "..--............",
            "...-++-.........",
            "....-+++-.......",
            ".....+###+-.....",
            "......+####+....",
            "......-#####+...",
            ".......#######..",
            ".......###++###.",
            "........##+####.",
            "........#######.",
            ".........#####..",
            "..........###...",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxDomainRing] =
        [
            "....++++++++....",
            "..++##....##++..",
            ".+#....++....#+.",
            ".#...+#++#+...#.",
            "+#..+#....#+..#+",
            "+..+#..##..#+..+",
            "+..#..####..#..+",
            "+..#..####..#..+",
            "+..+#..##..#+..+",
            "+#..+#....#+..#+",
            ".#...+#++#+...#.",
            ".+#....++....#+.",
            "..++##....##++..",
            "....++++++++....",
            "................",
            "................"
        ],
        [QudGlyph.FxSummonCircle] =
        [
            ".......##.......",
            "......#++#......",
            "....+#....#+....",
            "..+#..####..#+..",
            ".+#..#....#..#+.",
            ".#..#..##..#..#.",
            "#####.####.#####",
            ".#..#..##..#..#.",
            ".+#..#....#..#+.",
            "..+#..####..#+..",
            "....+#....#+....",
            "......#++#......",
            ".......##.......",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxTransformBurst] =
        [
            ".......##.......",
            "..#....##....#..",
            "...#+..##..+#...",
            "....#+.++.#+....",
            ".#...######...#.",
            "..##+######+##..",
            "....########....",
            "################",
            "....########....",
            "..##+######+##..",
            ".#...######...#.",
            "....#+.++.#+....",
            "...#+..##..+#...",
            "..#....##....#..",
            ".......##.......",
            "................"
        ],
        [QudGlyph.FxDevourVortex] =
        [
            ".....+++++......",
            "...++#####++....",
            "..+##-----##+...",
            ".+#--+++++--#+..",
            ".#-++####++-#...",
            "+#-+#----#+-#+..",
            "+#-#-+##+-#-#+..",
            "+#-#-####-#-#+..",
            "+#-+#----#+-#+..",
            ".#-++####++-#...",
            ".+#--+++++--#+..",
            "..+##-----##+...",
            "...++#####++....",
            ".....+++++......",
            "................",
            "................"
        ],
        [QudGlyph.FxCurseSkull] =
        [
            "....++++++++....",
            "...+########+...",
            "..############..",
            "..############..",
            "..##--####--##..",
            "..##--####--##..",
            "..#####--#####..",
            "...##########...",
            "....#+####+#....",
            "....#.#..#.#....",
            "...-+......+-...",
            "..--........--..",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxChronoClock] =
        [
            "..############..",
            "..++++++++++++..",
            "...#........#...",
            "....#..++..#....",
            ".....#+##+#.....",
            "......####......",
            ".......##.......",
            "......####......",
            ".....#+##+#.....",
            "....#..++..#....",
            "...#..####..#...",
            "..++++++++++++..",
            "..############..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.FxAnomalyStar] =
        [
            ".......##.......",
            ".#.....##.....#.",
            "..#+..####..+#..",
            "...##.####.##...",
            "....########....",
            "..############..",
            ".##############.",
            "################",
            ".##############.",
            "..############..",
            "....########....",
            "...##.####.##...",
            "..#+..####..+#..",
            ".#.....##.....#.",
            ".......##.......",
            "................"
        ],
        [QudGlyph.SummonAlly] =
        [
            "....#......#....",
            "....##....##....",
            "...###++++###...",
            "...##########...",
            "..##+##++##+##..",
            "..############..",
            "...+########+...",
            "....########....",
            "...+##+##+##+...",
            "..+##.####.##+..",
            "..##..####..##..",
            ".....+##+##+....",
            "....+#....#+....",
            "....-......-....",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSpider] =
        [
            "................",
            "..#..........#..",
            ".#+#........#+#.",
            "..#..++++++..#..",
            ".#..+######+..#.",
            "#..+##-##-##+..#",
            "..+##++##++##+..",
            ".#.+########+.#.",
            "#...########...#",
            "..#.+######+.#..",
            ".#...++++++...#.",
            "#..#........#..#",
            "..#..........#..",
            ".-............-.",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSkeleton] =
        [
            ".....++++++.....",
            "....+######+....",
            "...###-##-###...",
            "...###-##-###...",
            "....###--###....",
            ".....#+#+#......",
            "...++######++.#.",
            "..+#.+####+.+##.",
            "..#..#.##.#..#..",
            ".....######.....",
            "....+#.##.#+....",
            ".....#....#.....",
            "....+#....#+....",
            "....##....##....",
            "................",
            "................"
        ],
        [QudGlyph.MonsterDragon] =
        [
            ".#............#.",
            "##+...++++...+##",
            "###+.+####+.+###",
            ".####+####+####.",
            "..###+##+##+###.",
            "...###########..",
            "....+#######+...",
            "...+#########...",
            "..+#.#######.#..",
            ".+#...#####...#.",
            ".....+##.##+....",
            "....+##...##+...",
            "...+##.....##+..",
            "...--.......--..",
            "................",
            "................"
        ],
        [QudGlyph.MonsterDemon] =
        [
            "..##........##..",
            "...##.++++.##...",
            "....#+####+#....",
            ".##.+##--##+.##.",
            "###.########.###",
            "###.+######+.###",
            ".##.########.##.",
            "..#+########+#..",
            "....########....",
            "...+##.##.##+...",
            "...##..##..##...",
            "....#..##..#....",
            "...##......##...",
            "...--......--...",
            "................",
            "................"
        ],
        [QudGlyph.MonsterElemental] =
        [
            ".......##.......",
            "......####......",
            "..#..+####+..#..",
            ".+#.+##++##+.+#.",
            "..#.###--###.#..",
            "....###++###....",
            ".#..+######+..#.",
            "##...######...##",
            ".#....####....#.",
            "......+###+.....",
            "...#...##...#...",
            "..+#...++...+#..",
            ".......##.......",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterGargoyle] =
        [
            ".##...#..#...##.",
            "###+.+####+.+###",
            "####.##--##.####",
            ".###.######.###.",
            "..##+######+##..",
            "...##########...",
            "...+##+##+##+...",
            "....########....",
            "...+#.####.#+...",
            "...#..####..#...",
            ".....##..##.....",
            "....###..###....",
            "...----..----...",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.MonsterSerpent] =
        [
            "......++++......",
            ".....+####+.....",
            "....##-##-##....",
            "....########....",
            ".....++###+.....",
            ".......####+....",
            "......+#####+...",
            "....++#####++...",
            "...+#####++.....",
            "..+#####+.......",
            "..+######++.....",
            "...+########+...",
            "....++######+...",
            "......------....",
            "................",
            "................"
        ],
        [QudGlyph.MonsterBat] =
        [
            "................",
            "....#......#....",
            ".#..##++++##..#.",
            "###.+######+.###",
            "#####+#--#+#####",
            "################",
            ".####+####+####.",
            "..###.####.###..",
            "...#..+##+..#...",
            "......+##+......",
            ".....+#..#+.....",
            ".....-....-.....",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.StairsUp] =
        [
            "................",
            "..........++++++",
            "..........######",
            "........++++++++",
            "........########",
            "......++++++++++",
            "......##########",
            "....++++++++++++",
            "....############",
            "..++++++++++++++",
            "..##############",
            "++++++++++++++++",
            "################",
            "----------------",
            "................",
            "................"
        ],
        [QudGlyph.StairsDown] =
        [
            "################",
            "#--------------#",
            "#++++++++++++++#",
            "#..............#",
            "#..----------..#",
            "#..++++++++++..#",
            "#..#........#..#",
            "#..#..----..#..#",
            "#..#..++++..#..#",
            "#..#..#..#..#..#",
            "#..#..#..#..#..#",
            "#..#........#..#",
            "#..##########..#",
            "#..............#",
            "################",
            "................"
        ],
        [QudGlyph.Waystone] =
        [
            "................",
            "......++++......",
            ".....++##++.....",
            ".....+####+.....",
            ".....------.....",
            "......++++......",
            "......+##+......",
            "......+##+......",
            "......+##+......",
            "......+##+......",
            "....+++##+++....",
            "...+##+##+##+...",
            "...+##+##+##+...",
            "...+########+...",
            "....---..---....",
            "................"
        ],
        [QudGlyph.DeepWater] =
        [
            "................",
            "..--........--..",
            ".----......----.",
            "....--....--....",
            "................",
            "......--........",
            ".....----.......",
            ".......--.......",
            "................",
            ".--........--...",
            "----......----..",
            "..--........--..",
            "................",
            ".....--.........",
            "....----........",
            "................"
        ],
        [QudGlyph.WoodWall] =
        [
            "################",
            "++++++++++++++++",
            "----#------#----",
            "################",
            "++++++++++++++++",
            "#------#------#-",
            "################",
            "++++++++++++++++",
            "----#------#----",
            "################",
            "++++++++++++++++",
            "#------#------#-",
            "################",
            "++++++++++++++++",
            "----#------#----",
            "----------------"
        ],
        [QudGlyph.HouseFloor] =
        [
            "................",
            "................",
            "----........----",
            "................",
            "......----......",
            "................",
            "................",
            "----........----",
            "................",
            "................",
            "......----......",
            "................",
            "................",
            "----........----",
            "................",
            "................"
        ],
        [QudGlyph.Fountain] =
        [
            ".......++.......",
            ".....++..++.....",
            "....+..++..+....",
            ".......##.......",
            ".....+####+.....",
            "...++######++...",
            "..+###++++###+..",
            "..###++++++###..",
            "..###++++++###..",
            "..+##########+..",
            "...##########...",
            "..############..",
            "..------------..",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Campfire] =
        [
            ".......++.......",
            "......++++......",
            ".....++++++.....",
            "....++#++#++....",
            "....++####++....",
            "...+++####+++...",
            "...++######++...",
            "....########....",
            ".....######.....",
            "..###.----.###..",
            ".####.####.####.",
            "..---######---..",
            "....########....",
            "....--------....",
            "................",
            "................"
        ],
        [QudGlyph.Monument] =
        [
            ".......++.......",
            "......+##+......",
            "......+##+......",
            "......+##+......",
            "......+##+......",
            "......+##+......",
            "...++++++++++...",
            "...##########...",
            "......+##+......",
            ".....+####+.....",
            "....########....",
            "...##########...",
            "..############..",
            "..------------..",
            "................",
            "................"
        ],
        [QudGlyph.Palisade] =
        [
            ".+....+..+....+.",
            ".#....#..#....#.",
            "###..######..###",
            "###++######++###",
            "################",
            "###--######--###",
            "###..######..###",
            "###..######..###",
            "################",
            "###++######++###",
            "###..######..###",
            "###..######..###",
            "###--######--###",
            "###..######..###",
            "---..------..---",
            "................"
        ],
        [QudGlyph.EnemyBanner] =
        [
            "....++..........",
            "....##++++++++..",
            "....###########.",
            "....##++###++##.",
            "....###########.",
            "....###+++++###.",
            "....###########.",
            "....#####.#####.",
            "....###.....###.",
            "....##..........",
            "....##..........",
            "....##..........",
            "....##..........",
            "...####.........",
            "...----.........",
            "................"
        ],
        [QudGlyph.CaveFloor] =
        [
            "................",
            "....--..........",
            "................",
            "..........--....",
            "................",
            "..-.............",
            "................",
            ".......--.......",
            "................",
            "............-...",
            "................",
            "....-...........",
            "................",
            ".........--.....",
            "................",
            "................"
        ],
        [QudGlyph.CaveWall] =
        [
            "####--####--####",
            "###+##--##+##--#",
            "##--######--####",
            "#-##########-###",
            "####--####--####",
            "###+##--##+##--#",
            "##--######--####",
            "#-##########-###",
            "####--####--####",
            "###+##--##+##--#",
            "##--######--####",
            "#-##########-###",
            "####--####--####",
            "###+##--##+##--#",
            "##--######--####",
            "----------------"
        ],
        [QudGlyph.Cliff] =
        [
            "++++++++++++++++",
            "################",
            "##-####--####-##",
            "################",
            "----########----",
            "..##--####--##..",
            "..############..",
            "....--####--....",
            "....########....",
            "....--####--....",
            "......####......",
            "......----......",
            "................",
            "................",
            "................",
            "................"
        ],
        [QudGlyph.Altar] =
        [
            ".......++.......",
            ".....++..++.....",
            "....+..++..+....",
            "...++++++++++...",
            "..############..",
            "..##++++++++##..",
            "..############..",
            "....########....",
            "....##++++##....",
            "....########....",
            "...##########...",
            "..############..",
            ".##############.",
            ".--------------.",
            "................",
            "................"
        ],
        [QudGlyph.FlowerBed] =
        [
            "................",
            "...++......++...",
            "..+##+....+##+..",
            "...++......++...",
            "................",
            ".......++.......",
            "......+##+......",
            ".......++.......",
            "................",
            "..++........++..",
            ".+##+......+##+.",
            "..++........++..",
            "................",
            "......--........",
            "................",
            "................"
        ],
        [QudGlyph.Door] =
        [
            "...++++++++++...",
            "..############..",
            "..##++++++++##..",
            "..##+######+##..",
            "..##+######+##..",
            "..##+######+##..",
            "..##+####++###..",
            "..##+####++###..",
            "..##+######+##..",
            "..##+######+##..",
            "..##+######+##..",
            "..##+######+##..",
            "..##++++++++##..",
            "..############..",
            "..------------..",
            "................"
        ],
        [QudGlyph.MineRail] =
        [
            "....#......#....",
            "..--#------#--..",
            "....#......#....",
            "....#......#....",
            "..--#------#--..",
            "....#......#....",
            "....#......#....",
            "..--#------#--..",
            "....#......#....",
            "....#......#....",
            "..--#------#--..",
            "....#......#....",
            "....#......#....",
            "..--#------#--..",
            "....#......#....",
            "................"
        ],
        [QudGlyph.Dock] =
        [
            "++++++++++++++++",
            "################",
            "----------------",
            "++++++++++++++++",
            "################",
            "----------------",
            "++++++++++++++++",
            "################",
            "----------------",
            "++++++++++++++++",
            "################",
            "----------------",
            "++++++++++++++++",
            "################",
            "----------------",
            "................"
        ],
        [QudGlyph.VoidAir] =
        [
            "................",
            "................",
            "....--..........",
            "................",
            "................",
            "..........-.....",
            "................",
            "................",
            "................",
            "..-.............",
            "................",
            "................",
            "........--......",
            "................",
            "................",
            "................"
        ]
    };
}
