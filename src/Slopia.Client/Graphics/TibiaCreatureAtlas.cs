using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Atlas RGBA 32-bit de alta definição em estilo e proporções autênticas do Tibia:
/// - 10 Outfits de Classe altamente detalhados (64×64 × 4 quadros fluidos: armaduras, capas com dobras,
///   ombreiras, cintos com fivela, visores/chapéus/elmos, armas, escudos, brilho especular e contorno)
/// - 5 NPCs exclusivos (64×64 × 4 quadros: Mercador, Ferreiro, Capitã da Guarda, Guia de Missões e Estalajadeiro)
/// - 39 Espécies de Monstros (64×64 × 4 quadros) + Atlas Gigante dedicado (96×96 × 4 quadros)
///   para Dragões, Hidras, Demônios, Golems, Ents, Yetis, Fênix, Chefes de Masmorra e Raides 2×2 / 3×3!
/// </summary>
public enum FacingDirection : byte
{
    South = 0,
    North = 1,
    East = 2,
    West = 3
}

public sealed partial class TibiaCreatureAtlas : IDisposable
{
    public const int HeroW = 64;
    public const int HeroH = 64;
    public const int MonsterSize = 64;
    public const int LargeMonsterSize = 96;
    public const int Frames = 4;

    public Texture2D HeroesTexture { get; }
    public Texture2D HeroesNorthTexture { get; }
    public Texture2D HeroesSideTexture { get; }
    public Texture2D HeroesWestTexture { get; }
    public Texture2D NpcsTexture { get; }
    public Texture2D NpcsNorthTexture { get; }
    public Texture2D NpcsSideTexture { get; }
    public Texture2D NpcsWestTexture { get; }
    public Texture2D MonstersTexture { get; }
    public Texture2D MonstersNorthTexture { get; }
    public Texture2D MonstersSideTexture { get; }
    public Texture2D MonstersWestTexture { get; }
    public Texture2D LargeMonstersTexture { get; }
    public Texture2D LargeMonstersNorthTexture { get; }
    public Texture2D LargeMonstersSideTexture { get; }
    public Texture2D LargeMonstersWestTexture { get; }

    public enum HeroOutfitKind
    {
        Knight,
        Paladin,
        Mage,
        Ranger,
        Rogue,
        Samurai,
        Necromancer,
        Bard,
        Druid,
        Monk
    }

    public enum MonsterSpriteKind
    {
        Goblin,
        SlimeGreen,
        SlimeSnow,
        SlimeMagma,
        SlimeMushroom,
        SlimeCrystal,
        SlimeSakura,
        Wolf,
        WolfFrost,
        Lion,
        Kitsune,
        Bandit,
        Samurai,
        Knight,
        Skeleton,
        Vampire,
        Spider,
        SpiderLava,
        SpiderIce,
        Bat,
        Dragon,
        Phoenix,
        Demon,
        Gargoyle,
        Hydra,
        Serpent,
        Ent,
        Mushroom,
        Plant,
        Golem,
        Yeti,
        FireBeast,
        Elemental,
        Specter,
        Cosmic,
        Peaceful,
        SummonAlly,
        DungeonBoss,
        RaidBoss
    }

    private readonly Dictionary<HeroOutfitKind, int> _heroRows = new();
    private readonly Dictionary<NpcRole, int> _npcRows = new();
    private readonly Dictionary<MonsterSpriteKind, int> _monsterRows = new();
    private readonly Dictionary<MonsterSpriteKind, int> _largeMonsterRows = new();

    private static readonly MonsterSpriteKind[] LargeKinds =
    [
        MonsterSpriteKind.Dragon,
        MonsterSpriteKind.Phoenix,
        MonsterSpriteKind.Demon,
        MonsterSpriteKind.Hydra,
        MonsterSpriteKind.Golem,
        MonsterSpriteKind.Yeti,
        MonsterSpriteKind.Ent,
        MonsterSpriteKind.Plant,
        MonsterSpriteKind.Lion,
        MonsterSpriteKind.Cosmic,
        MonsterSpriteKind.DungeonBoss,
        MonsterSpriteKind.RaidBoss
    ];

    public TibiaCreatureAtlas(GraphicsDevice device)
    {
        LoadCustomMonsterPngs(device);

        static Texture2D BakeHd(TibiaPixelCanvas canvas, int cellW, int cellH, GraphicsDevice dev)
        {
            _ = cellW;
            _ = cellH;
            canvas.ApplyTibiaMasterPaletteGrade(isGround: false);
            return canvas.ToTexture2D(dev);
        }

        HeroesTexture = BakeHd(BuildHeroesAtlas(), HeroW, HeroH, device);
        HeroesNorthTexture = BakeHd(BuildHeroesDirectionalAtlas(FacingDirection.North), HeroW, HeroH, device);
        HeroesSideTexture = BakeHd(BuildHeroesDirectionalAtlas(FacingDirection.East), HeroW, HeroH, device);
        HeroesWestTexture = BakeHd(BuildHeroesDirectionalAtlas(FacingDirection.West), HeroW, HeroH, device);
        NpcsTexture = BakeHd(BuildNpcsAtlas(), HeroW, HeroH, device);
        NpcsNorthTexture = BakeHd(BuildNpcsDirectionalAtlas(FacingDirection.North), HeroW, HeroH, device);
        NpcsSideTexture = BakeHd(BuildNpcsDirectionalAtlas(FacingDirection.East), HeroW, HeroH, device);
        NpcsWestTexture = BakeHd(BuildNpcsDirectionalAtlas(FacingDirection.West), HeroW, HeroH, device);
        MonstersTexture = BakeHd(BuildMonstersAtlas(), MonsterSize, MonsterSize, device);
        MonstersNorthTexture = BakeHd(BuildMonstersDirectionalAtlas(FacingDirection.North), MonsterSize, MonsterSize, device);
        MonstersSideTexture = BakeHd(BuildMonstersDirectionalAtlas(FacingDirection.East), MonsterSize, MonsterSize, device);
        MonstersWestTexture = BakeHd(BuildMonstersDirectionalAtlas(FacingDirection.West), MonsterSize, MonsterSize, device);
        LargeMonstersTexture = BakeHd(BuildLargeMonstersAtlas(), LargeMonsterSize, LargeMonsterSize, device);
        LargeMonstersNorthTexture = BakeHd(BuildLargeMonstersDirectionalAtlas(FacingDirection.North), LargeMonsterSize, LargeMonsterSize, device);
        LargeMonstersSideTexture = BakeHd(BuildLargeMonstersDirectionalAtlas(FacingDirection.East), LargeMonsterSize, LargeMonsterSize, device);
        LargeMonstersWestTexture = BakeHd(BuildLargeMonstersDirectionalAtlas(FacingDirection.West), LargeMonsterSize, LargeMonsterSize, device);
    }

    public Rectangle GetHeroRect(HeroOutfitKind outfit, int frame)
    {
        var row = _heroRows.TryGetValue(outfit, out var r) ? r : 0;
        var col = ((frame % Frames) + Frames) % Frames;
        return new Rectangle(col * HeroW, row * HeroH, HeroW, HeroH);
    }

    public Rectangle GetNpcRect(NpcRole role, int frame)
    {
        var row = _npcRows.TryGetValue(role, out var r) ? r : 0;
        var col = ((frame % Frames) + Frames) % Frames;
        return new Rectangle(col * HeroW, row * HeroH, HeroW, HeroH);
    }

    public Rectangle GetMonsterRect(MonsterSpriteKind kind, int frame)
    {
        var row = _monsterRows.TryGetValue(kind, out var r) ? r : 0;
        var col = ((frame % Frames) + Frames) % Frames;
        return new Rectangle(col * MonsterSize, row * MonsterSize, MonsterSize, MonsterSize);
    }

    public (Texture2D Texture, Rectangle SourceRect) GetMonsterSprite(MonsterSpriteKind kind, int frame, int tileFootprint = 1)
    {
        var col = ((frame % Frames) + Frames) % Frames;
        if ((tileFootprint > 1 || kind is MonsterSpriteKind.DungeonBoss or MonsterSpriteKind.RaidBoss) &&
            _largeMonsterRows.TryGetValue(kind, out var largeRow))
        {
            return (LargeMonstersTexture, new Rectangle(col * LargeMonsterSize, largeRow * LargeMonsterSize, LargeMonsterSize, LargeMonsterSize));
        }

        return (MonstersTexture, GetMonsterRect(kind, frame));
    }

    public static HeroOutfitKind PickHeroOutfit(string? classIdOrName)
    {
        if (string.IsNullOrWhiteSpace(classIdOrName))
            return HeroOutfitKind.Knight;
        var s = classIdOrName.ToLowerInvariant();
        if (s.Contains("paladin") || s.Contains("clerig") || s.Contains("templ") || s.Contains("sacerd") || s.Contains("cavaleiro_sagrado"))
            return HeroOutfitKind.Paladin;
        if (s.Contains("samurai") || s.Contains("espadach") || s.Contains("ronin") || s.Contains("shinigami"))
            return HeroOutfitKind.Samurai;
        if (s.Contains("necro") || s.Contains("sombr") || s.Contains("monarca") || s.Contains("brux") || s.Contains("ceif") || s.Contains("maldic"))
            return HeroOutfitKind.Necromancer;
        if (s.Contains("mago") || s.Contains("arcan") || s.Contains("feitic") || s.Contains("crono") || s.Contains("alquim") || s.Contains("psiqu") || s.Contains("element"))
            return HeroOutfitKind.Mage;
        if (s.Contains("arqueir") || s.Contains("cacad") || s.Contains("atirad") || s.Contains("patrulh"))
            return HeroOutfitKind.Ranger;
        if (s.Contains("ladin") || s.Contains("assass") || s.Contains("ninja") || s.Contains("pirat") || s.Contains("duelist"))
            return HeroOutfitKind.Rogue;
        if (s.Contains("bard") || s.Contains("menest") || s.Contains("ilusion"))
            return HeroOutfitKind.Bard;
        if (s.Contains("druid") || s.Contains("besta") || s.Contains("treinad") || s.Contains("xama") || s.Contains("nature"))
            return HeroOutfitKind.Druid;
        if (s.Contains("monge") || s.Contains("lutad") || s.Contains("berserk") || s.Contains("pugil") || s.Contains("sayajin") || s.Contains("ki"))
            return HeroOutfitKind.Monk;
        return HeroOutfitKind.Knight;
    }

    public static MonsterSpriteKind ResolveMonsterSprite(MonsterSummaryDto monster)
    {
        if (monster.Sprite is not null &&
            Enum.TryParse<MonsterSpriteKind>(monster.Sprite.Archetype, ignoreCase: true, out var audited))
        {
            return audited;
        }
        return PickMonsterSprite(monster.Name, monster.Glyph, isRaidBoss: monster.TileFootprint >= 3 || monster.Glyph == 'Ω');
    }

    /// <summary>
    /// Resolve a sprite do inimigo em combate usando EXATAMENTE a mesma fonte/arquétipo do mapa aberto
    /// (garantindo 100% de identidade visual dentro e fora da Arena BTA!).
    /// </summary>
    public static MonsterSpriteKind ResolveCombatantMonsterSprite(CombatantSnapshotDto combatant)
    {
        if (combatant.IsSummon)
            return MonsterSpriteKind.SummonAlly;

        if (combatant.MonsterSprite is not null &&
            Enum.TryParse<MonsterSpriteKind>(combatant.MonsterSprite.Archetype, ignoreCase: true, out var audited))
        {
            return audited;
        }

        return PickMonsterSprite(
            combatant.Name,
            combatant.Glyph,
            isSummon: combatant.IsSummon,
            isRaidBoss: combatant.IsRaidBoss || combatant.Glyph == 'Ω');
    }

    public static NpcRole ResolveNpcRole(NpcSummaryDto npc)
    {
        if (npc.Sprite is not null &&
            Enum.TryParse<NpcRole>(npc.Sprite.Archetype, ignoreCase: true, out var audited))
        {
            return audited;
        }
        return npc.Role;
    }

    public static MonsterSpriteKind PickMonsterSprite(string name, char glyph, bool isSummon = false, bool isRaidBoss = false)
    {
        if (isSummon) return MonsterSpriteKind.SummonAlly;
        if (isRaidBoss || glyph == 'Ω') return MonsterSpriteKind.RaidBoss;
        if (glyph == 'B' && name.Contains("Chefe", StringComparison.OrdinalIgnoreCase)) return MonsterSpriteKind.DungeonBoss;

        var n = name.ToLowerInvariant();
        if (n.Contains("slime"))
        {
            if (n.Contains("neve") || n.Contains("gelo") || n.Contains("nevasca")) return MonsterSpriteKind.SlimeSnow;
            if (n.Contains("magma") || n.Contains("lava") || n.Contains("fogo")) return MonsterSpriteKind.SlimeMagma;
            if (n.Contains("cogumelo") || n.Contains("esporo") || n.Contains("fungic")) return MonsterSpriteKind.SlimeMushroom;
            if (n.Contains("cristal") || n.Contains("arcano") || n.Contains("prismat")) return MonsterSpriteKind.SlimeCrystal;
            if (n.Contains("sakura") || n.Contains("cerejeira") || n.Contains("petala")) return MonsterSpriteKind.SlimeSakura;
            return MonsterSpriteKind.SlimeGreen;
        }
        if (n.Contains("serpente") || n.Contains("cobra") || n.Contains("basilisco") || n.Contains("naja") || n.Contains("sanguessuga")) return MonsterSpriteKind.Serpent;
        if (n.Contains("dragao") || n.Contains("dragão") || n.Contains("wyvern") || n.Contains("serpe") || glyph == 'Q') return MonsterSpriteKind.Dragon;
        if (n.Contains("fenix") || n.Contains("fênix")) return MonsterSpriteKind.Phoenix;
        if (n.Contains("vampiro") || n.Contains("nosferatu")) return MonsterSpriteKind.Vampire;
        if (n.Contains("demonio") || n.Contains("demônio") || n.Contains("diabo") || n.Contains("lorde") || glyph == 'M') return MonsterSpriteKind.Demon;
        if (n.Contains("hidra") || glyph == 'H') return MonsterSpriteKind.Hydra;
        if (n.Contains("aranha") || n.Contains("tarantula") || glyph == 'a')
        {
            if (n.Contains("lava") || n.Contains("fogo") || n.Contains("magma")) return MonsterSpriteKind.SpiderLava;
            if (n.Contains("gelo") || n.Contains("geada")) return MonsterSpriteKind.SpiderIce;
            return MonsterSpriteKind.Spider;
        }
        if (n.Contains("lobo") || n.Contains("cão") || n.Contains("warg") || glyph == 'w')
            return n.Contains("gelo") || n.Contains("geada") || n.Contains("neve") || n.Contains("glacial") ? MonsterSpriteKind.WolfFrost : MonsterSpriteKind.Wolf;
        if (n.Contains("kitsune") || n.Contains("raposa")) return MonsterSpriteKind.Kitsune;
        if (n.Contains("leao") || n.Contains("leão") || n.Contains("tigre") || n.Contains("pantera") || n.Contains("jaguar") || n.Contains("hiena")) return MonsterSpriteKind.Lion;
        if (n.Contains("urso") || n.Contains("yeti") || n.Contains("wendigo") || n.Contains("mamute") || n.Contains("elefante") || glyph == 'Y') return MonsterSpriteKind.Yeti;
        if (n.Contains("morcego") || n.Contains("coruja") || n.Contains("vaga-lume")) return MonsterSpriteKind.Bat;
        if (n.Contains("esqueleto") || n.Contains("lich") || n.Contains("ceifador") || n.Contains("zumbi") || n.Contains("mumia") || glyph == 'k') return MonsterSpriteKind.Skeleton;
        if (n.Contains("gargula") || n.Contains("gárgula")) return MonsterSpriteKind.Gargoyle;
        if (n.Contains("samurai") || n.Contains("ronin")) return MonsterSpriteKind.Samurai;
        if (n.Contains("cavaleiro") || n.Contains("guarda") || n.Contains("soldado") || n.Contains("jarl") || n.Contains("comandante") || n.Contains("valquiria") || glyph == 'D') return MonsterSpriteKind.Knight;
        if (n.Contains("saqueador") || n.Contains("bandido") || n.Contains("corsario") || n.Contains("mercenario") || n.Contains("renegado") || glyph == 'B' || glyph == 'r') return MonsterSpriteKind.Bandit;
        if (n.Contains("golem") || n.Contains("troll") || n.Contains("colosso") || n.Contains("bruto") || glyph == 'O') return MonsterSpriteKind.Golem;
        if (n.Contains("coelho") || n.Contains("cervo") || n.Contains("ovelha") || n.Contains("javali") || n.Contains("tatu") || n.Contains("esquilo") || n.Contains("tartaruga") || n.Contains("sapo")) return MonsterSpriteKind.Peaceful;
        if (n.Contains("cogumelo") || n.Contains("esporo") || n.Contains("micelio") || n.Contains("miconide")) return MonsterSpriteKind.Mushroom;
        if (n.Contains("planta") || n.Contains("flor") || n.Contains("cipo") || n.Contains("carnivora")) return MonsterSpriteKind.Plant;
        if (n.Contains("ent") || n.Contains("arvore") || n.Contains("árvore") || n.Contains("tronco") || glyph == 'E') return MonsterSpriteKind.Ent;
        if (n.Contains("elemental") || n.Contains("automato") || n.Contains("sentinela") || n.Contains("arquimago") || glyph == 'L' || glyph == 'R' || glyph == 'W') return MonsterSpriteKind.Elemental;
        if (n.Contains("espectro") || n.Contains("fantasma") || n.Contains("alma") || n.Contains("sombra") || n.Contains("cultista") || n.Contains("espirito") || glyph == 'S') return MonsterSpriteKind.Specter;
        if (n.Contains("vazio") || n.Contains("abismo") || n.Contains("cosmico") || n.Contains("devorador") || glyph == 'Z') return MonsterSpriteKind.Cosmic;
        if (n.Contains("fogo") || n.Contains("magma") || n.Contains("salamandra") || n.Contains("cinzas") || n.Contains("escorpiao")) return MonsterSpriteKind.FireBeast;
        if (n.Contains("chefe") || n.Contains("rei ") || n.Contains("soberano") || n.Contains("arquivista") || n.Contains("titã") || glyph == 'G' || glyph == 'K')
            return MonsterSpriteKind.DungeonBoss;

        return MonsterSpriteKind.Goblin;
    }

    // =========================================================================
    // 1. HEROIS (64×64 × 4 QUADROS — PIXEL ART AVANÇADA ESTILO TIBIA 3/4)
    // =========================================================================
    private TibiaPixelCanvas BuildHeroesAtlas()
    {
        var outfits = Enum.GetValues<HeroOutfitKind>();
        var atlas = new TibiaPixelCanvas(Frames * HeroW, outfits.Length * HeroH);
        for (var row = 0; row < outfits.Length; row++)
        {
            var outfit = outfits[row];
            _heroRows[outfit] = row;
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(HeroW, HeroH);
                PaintDetailedHero64(cell, outfit, f);
                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
    }

    private static PixelMaterial GetHeroArmorMaterial(HeroOutfitKind outfit) => outfit switch
    {
        HeroOutfitKind.Paladin => PixelMaterial.Gold,
        HeroOutfitKind.Knight or HeroOutfitKind.Samurai => PixelMaterial.Metal,
        HeroOutfitKind.Ranger or HeroOutfitKind.Rogue => PixelMaterial.Leather,
        _ => PixelMaterial.Cloth
    };

    private static void PaintDetailedHero64(TibiaPixelCanvas c, HeroOutfitKind outfit, int f)
    {
        if (TryPaintOtspHero(c, outfit, FacingDirection.South, f))
            return;

        // Ciclo de caminhada de 4 quadros (Contact -> Passing -> Contact -> Passing) com física e peso real
        var bob = (f == 1 || f == 3) ? -2 : 0;
        var lLeg = f == 1 ? -4 : (f == 3 ? 2 : 0);
        var rLeg = f == 3 ? -4 : (f == 1 ? 2 : 0);
        var armSwing = f == 1 ? -3 : (f == 3 ? 3 : 0);
        var capeSway = f == 1 ? -3 : (f == 3 ? 3 : 0);

        var (aLit, aMid, aDark, cape, accent, trim, hair) = GetHeroPalette(outfit);
        var armorMat = GetHeroArmorMaterial(outfit);

        var skinLit = new Color(252, 218, 184);
        var skinMid = new Color(232, 182, 144);
        var skinDark = new Color(176, 122, 92);
        var leatherLit = new Color(144, 94, 54);
        var leatherMid = new Color(98, 60, 34);
        var leatherDark = new Color(56, 32, 20);
        var outline = new Color(20, 14, 24);

        // 1. Capa drapeada realista com dobras de tecido, sombra interna e barra dourada
        var hasLongCape = outfit is not HeroOutfitKind.Monk;
        if (hasLongCape)
        {
            c.FillDrapedCape(32, 25 + bob, topHalfW: 11, botHalfW: 16, height: 30, swayX: capeSway, capeBase: cape, trimColor: accent, foldCount: 3);
            c.ApplyCastShadowRect(18, 25 + bob, 28, 5, 0.28f);
        }

        // Aljava nas costas (Arqueiro) com penas detalhadas
        if (outfit == HeroOutfitKind.Ranger)
        {
            c.FillTaperedCapsule(16, 20 + bob, 23, 34 + bob, 3.4f, 2.6f, leatherLit, leatherMid, leatherDark, PixelMaterial.Leather);
            c.DrawLine(14, 14 + bob, 18, 21 + bob, new Color(246, 242, 228), 1);
            c.DrawLine(17, 13 + bob, 20, 21 + bob, new Color(224, 72, 64), 1);
            c.DrawLine(20, 14 + bob, 22, 21 + bob, new Color(246, 242, 228), 1);
        }

        // 2. Pernas articuladas com grevas, joelheiras chanfradas e botas em perspectiva oblíqua 3/4
        var legDark = TibiaPixelCanvas.HueShiftShadow(aDark, 0.22f);
        // Perna esquerda
        c.FillTaperedCapsule(26, 43 + lLeg, 25, 53 + lLeg, 4.2f, 3.6f, aMid, aDark, legDark, armorMat);
        c.FillEllipseShaded(26, 47 + lLeg, 4.2f, 2.6f, aLit, aMid, aDark, armorMat); // Joelheira esculpida
        c.FillRectShaded(20, 52 + lLeg, 10, 7, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRect(19, 57 + lLeg, 11, 2, new Color(34, 20, 18)); // Sola
        c.DrawLine(20, 52 + lLeg, 29, 52 + lLeg, accent, 1);    // Dobra dourada da bota
        // Perna direita
        c.FillTaperedCapsule(38, 43 + rLeg, 39, 53 + rLeg, 4.2f, 3.6f, aMid, aDark, legDark, armorMat);
        c.FillEllipseShaded(38, 47 + rLeg, 4.2f, 2.6f, aLit, aMid, aDark, armorMat);
        c.FillRectShaded(34, 52 + rLeg, 10, 7, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRect(34, 57 + rLeg, 11, 2, new Color(34, 20, 18));
        c.DrawLine(34, 52 + rLeg, 43, 52 + rLeg, accent, 1);

        // 3. Torso anatomicamente afunilado (Túnica / Manto / Couraça metálica)
        var isRobe = outfit is HeroOutfitKind.Mage or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid;
        if (isRobe)
        {
            // Manto comprido com drapeado, estola central bordada e sombra sob o cinto
            c.FillTaperedTorso(32, 26 + bob, topHalfW: 11, botHalfW: 13, height: 25, aLit, aMid, aDark, PixelMaterial.Cloth);
            c.FillRectShaded(29, 27 + bob, 6, 24, TibiaPixelCanvas.HueShiftHighlight(accent, 0.25f), accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
            c.FillRectShaded(30, 28 + bob, 4, 22, aMid, aDark, legDark, material: PixelMaterial.Cloth);
            c.DrawLine(20, 49 + bob, 44, 49 + bob, accent, 2);
            c.DrawCreaseLine(25, 34 + bob, 23, 49 + bob, 0.28f);
            c.DrawCreaseLine(39, 34 + bob, 41, 49 + bob, 0.28f);
        }
        else
        {
            // Couraça / Gibão esculpido com cintura marcada + tassets articulados
            c.FillTaperedTorso(32, 26 + bob, topHalfW: 12, botHalfW: 9, height: 16, aLit, aMid, aDark, armorMat);
            // Saia de placas (tassets) com sombreamento próprio e oclusão
            c.FillRectShaded(22, 41 + bob, 9, 6, aMid, aDark, legDark, material: armorMat);
            c.FillRectShaded(33, 41 + bob, 9, 6, aMid, aDark, legDark, material: armorMat);
            c.DrawLine(22, 46 + bob, 30, 46 + bob, accent, 1);
            c.DrawLine(33, 46 + bob, 41, 46 + bob, accent, 1);
            c.DrawCreaseLine(32, 29 + bob, 32, 40 + bob, 0.32f); // Linha central do peitoral
            // Emblema metálico no peito
            c.FillCircleShaded(32, 33 + bob, 3.0f, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.4f), PixelMaterial.Gold);
        }

        // Cinto de couro com sombra projetada abaixo, fivela dourada e bolsa de poção
        c.ApplyCastShadowRect(21, 42 + bob, 22, 3, 0.34f);
        c.FillRectShaded(21, 39 + bob, 22, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
        c.FillRectShaded(29, 38 + bob, 6, 5, TibiaPixelCanvas.HueShiftHighlight(accent, 0.35f), accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.40f), material: PixelMaterial.Gold);
        c.FillRect(31, 40 + bob, 2, 2, leatherDark);
        c.FillRectShaded(21, 40 + bob, 4, 5, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

        // Braços afunilados + Manoplas/Mãos
        c.FillTaperedCapsule(20, 30 + bob, 14, 39 + bob - armSwing / 2, 3.8f, 3.0f, aLit, aMid, aDark, armorMat);
        c.FillTaperedCapsule(44, 30 + bob, 50, 39 + bob + armSwing / 2, 3.8f, 3.0f, aLit, aMid, aDark, armorMat);
        c.FillCircleShaded(14, 40 + bob - armSwing / 2, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
        c.FillCircleShaded(50, 40 + bob + armSwing / 2, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);

        // Sombra projetada das ombreiras sobre os braços e torso + Ombreiras esculpidas
        c.ApplyCastShadowEllipse(20, 33 + bob, 6.2f, 3.2f, 0.30f);
        c.ApplyCastShadowEllipse(44, 33 + bob, 6.2f, 3.2f, 0.30f);
        c.FillEllipseShaded(20, 29 + bob, 6.4f, 4.6f, aLit, aMid, aDark, armorMat);
        c.FillEllipseShaded(44, 29 + bob, 6.4f, 4.6f, aLit, aMid, aDark, armorMat);
        c.DrawLine(15, 31 + bob, 25, 31 + bob, accent, 1);
        c.DrawLine(39, 31 + bob, 49, 31 + bob, accent, 1);
        c.SetPixel(18, 27 + bob, trim);
        c.SetPixel(46, 27 + bob, trim);

        // 4. Sombra projetada da cabeça sobre o colarinho + Pescoço & Cabeça expressiva
        c.ApplyCastShadowEllipse(32, 27 + bob, 7.5f, 3.2f, 0.36f);
        c.FillRectShaded(29, 23 + bob, 6, 5, skinMid, skinDark, TibiaPixelCanvas.HueShiftShadow(skinDark, 0.25f), material: PixelMaterial.Skin);
        c.FillCircleShaded(32, 18 + bob, 8.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);

        // Olhos expressivos com sombra da sobrancelha, íris e ponto de luz
        var eyeCol = outfit == HeroOutfitKind.Necromancer ? new Color(212, 118, 255)
            : (outfit == HeroOutfitKind.Paladin ? new Color(68, 184, 252) : new Color(30, 38, 56));
        c.FillRect(27, 17 + bob, 3, 3, Color.White);
        c.FillRect(34, 17 + bob, 3, 3, Color.White);
        c.FillRect(28, 18 + bob, 2, 2, eyeCol);
        c.FillRect(35, 18 + bob, 2, 2, eyeCol);
        c.SetPixel(27, 17 + bob, Color.White);
        c.SetPixel(34, 17 + bob, Color.White);
        var browCol = TibiaPixelCanvas.HueShiftShadow(hair, 0.30f);
        c.DrawLine(26, 15 + bob, 30, 16 + bob, browCol);
        c.DrawLine(34, 16 + bob, 38, 15 + bob, browCol);
        c.SetPixel(32, 20 + bob, skinDark);
        c.DrawLine(30, 23 + bob, 34, 23 + bob, new Color(164, 98, 82));

        // Elmo / Chapéu / Capuz com silhueta única por classe + sombra projetada na testa!
        var hairLit = TibiaPixelCanvas.HueShiftHighlight(hair, 0.26f);
        var hairDark = TibiaPixelCanvas.HueShiftShadow(hair, 0.32f);
        switch (outfit)
        {
            case HeroOutfitKind.Mage:
                c.ApplyCastShadowRect(24, 14 + bob, 16, 3, 0.36f);
                c.FillEllipseShaded(32, 13 + bob, 15.0f, 4.2f, aLit, aMid, aDark, PixelMaterial.Cloth);
                c.FillTriangleShaded(21, 12 + bob, 43, 12 + bob, 34, 1 + bob, aLit, aMid, aDark, PixelMaterial.Cloth);
                c.FillTriangleShaded(34, 1 + bob, 43, 6 + bob, 36, 8 + bob, aMid, aDark, legDark, PixelMaterial.Cloth);
                c.FillRectShaded(23, 11 + bob, 18, 2, TibiaPixelCanvas.HueShiftHighlight(accent, 0.3f), accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
                c.SetPixel(32, 11 + bob, Color.White);
                break;

            case HeroOutfitKind.Samurai:
                c.ApplyCastShadowRect(24, 14 + bob, 16, 3, 0.32f);
                c.FillEllipseShaded(32, 12 + bob, 10.6f, 6.2f, aLit, aMid, aDark, PixelMaterial.Metal);
                c.FillRectShaded(20, 14 + bob, 4, 10, aMid, aDark, legDark, material: PixelMaterial.Metal);
                c.FillRectShaded(40, 14 + bob, 4, 10, aMid, aDark, legDark, material: PixelMaterial.Metal);
                c.DrawLine(21, 5 + bob, 32, 11 + bob, accent, 3);
                c.DrawLine(43, 5 + bob, 32, 11 + bob, accent, 3);
                c.DrawLine(22, 5 + bob, 32, 10 + bob, Color.White, 1);
                c.FillCircleShaded(32, 10 + bob, 2.2f, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), PixelMaterial.Gold);
                break;

            case HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid:
                c.FillEllipseShaded(32, 14 + bob, 11.2f, 9.8f, aLit, aMid, aDark, armorMat);
                c.FillEllipse(32, 18 + bob, 7.2f, 6.0f, outfit == HeroOutfitKind.Necromancer ? new Color(24, 14, 40) : skinMid);
                c.ApplyCastShadowRect(25, 14 + bob, 14, 3, 0.42f); // Sombra profunda do capuz sobre os olhos
                if (outfit == HeroOutfitKind.Rogue)
                {
                    c.FillRectShaded(25, 20 + bob, 14, 5, aMid, aDark, legDark, material: PixelMaterial.Cloth);
                    c.DrawLine(25, 20 + bob, 39, 20 + bob, accent);
                }
                c.FillRect(27, 17 + bob, 3, 2, outfit == HeroOutfitKind.Necromancer ? eyeCol : Color.White);
                c.FillRect(34, 17 + bob, 3, 2, outfit == HeroOutfitKind.Necromancer ? eyeCol : Color.White);
                c.SetPixel(28, 18 + bob, eyeCol);
                c.SetPixel(35, 18 + bob, eyeCol);
                if (outfit == HeroOutfitKind.Druid)
                {
                    // Galhada druídica esculpida com brotos luminosos
                    c.FillTaperedCapsule(24, 10 + bob, 16, 2 + bob, 2.0f, 1.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                    c.FillTaperedCapsule(20, 6 + bob, 14, 7 + bob, 1.6f, 0.9f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                    c.FillTaperedCapsule(40, 10 + bob, 48, 2 + bob, 2.0f, 1.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                    c.FillTaperedCapsule(44, 6 + bob, 50, 7 + bob, 1.6f, 0.9f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                    c.FillCircle(16, 2 + bob, 2.2f, accent);
                    c.FillCircle(48, 2 + bob, 2.2f, accent);
                }
                break;

            case HeroOutfitKind.Bard:
                c.ApplyCastShadowRect(24, 14 + bob, 16, 2, 0.28f);
                c.FillEllipseShaded(32, 11 + bob, 11.5f, 5.0f, aLit, aMid, aDark, PixelMaterial.Cloth);
                c.FillRectShaded(23, 13 + bob, 18, 2, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
                c.FillTaperedCapsule(39, 10 + bob, 51, 2 + bob, 2.4f, 1.1f, Color.White, trim, TibiaPixelCanvas.HueShiftShadow(trim, 0.35f), PixelMaterial.Fur);
                break;

            case HeroOutfitKind.Monk:
                c.FillTriangleShaded(22, 15 + bob, 31, 12 + bob, 25, 4 + bob, hairLit, hair, hairDark, PixelMaterial.Fur);
                c.FillTriangleShaded(28, 12 + bob, 36, 12 + bob, 32, 2 + bob, hairLit, hair, hairDark, PixelMaterial.Fur);
                c.FillTriangleShaded(33, 12 + bob, 42, 15 + bob, 39, 4 + bob, hairLit, hair, hairDark, PixelMaterial.Fur);
                c.FillRectShaded(23, 13 + bob, 18, 3, TibiaPixelCanvas.HueShiftHighlight(trim, 0.25f), trim, TibiaPixelCanvas.HueShiftShadow(trim, 0.35f), material: PixelMaterial.Cloth);
                c.DrawLine(41, 14 + bob, 50 + capeSway, 17 + bob, trim, 2);
                c.DrawLine(41, 15 + bob, 48 + capeSway, 21 + bob, TibiaPixelCanvas.HueShiftShadow(trim, 0.25f), 2);
                break;

            default:
                // Elmo de Cavaleiro / Paladino com viseira metálica, nasal e penacho real
                c.FillEllipseShaded(32, 15 + bob, 10.4f, 8.8f, aLit, aMid, aDark, armorMat);
                c.FillRect(25, 16 + bob, 14, 4, new Color(22, 24, 36));
                c.FillRect(27, 17 + bob, 3, 2, outfit == HeroOutfitKind.Paladin ? accent : new Color(208, 232, 255));
                c.FillRect(34, 17 + bob, 3, 2, outfit == HeroOutfitKind.Paladin ? accent : new Color(208, 232, 255));
                c.DrawLine(32, 11 + bob, 32, 23 + bob, aLit, 2);
                c.FillEllipseShaded(32, 6 + bob, 5.2f, 4.4f, TibiaPixelCanvas.HueShiftHighlight(cape, 0.30f), cape, TibiaPixelCanvas.HueShiftShadow(cape, 0.35f), PixelMaterial.Fur);
                if (outfit == HeroOutfitKind.Paladin)
                {
                    c.FillTriangleShaded(21, 12 + bob, 14, 3 + bob, 24, 8 + bob, Color.White, new Color(228, 238, 252), new Color(156, 172, 202), PixelMaterial.Metal);
                    c.FillTriangleShaded(43, 12 + bob, 50, 3 + bob, 40, 8 + bob, Color.White, new Color(228, 238, 252), new Color(156, 172, 202), PixelMaterial.Metal);
                }
                break;
        }

        // 5. Armas e Escudos esculpidos em Pixel Art de alto contraste (lâminas com sulco + fio especular!)
        switch (outfit)
        {
            case HeroOutfitKind.Knight or HeroOutfitKind.Paladin:
                // Escudo heráldico chanfrado com borda metálica e cruz em relevo
                c.FillRectShaded(6, 30 + bob - armSwing / 2, 13, 18, aLit, aMid, aDark, material: armorMat);
                c.FillTriangleShaded(6, 48 + bob - armSwing / 2, 19, 48 + bob - armSwing / 2, 12, 55 + bob - armSwing / 2, aLit, aMid, aDark, armorMat);
                var shieldField = outfit == HeroOutfitKind.Paladin ? accent : cape;
                c.FillRectShaded(8, 32 + bob - armSwing / 2, 9, 14, TibiaPixelCanvas.HueShiftHighlight(shieldField, 0.22f), shieldField, TibiaPixelCanvas.HueShiftShadow(shieldField, 0.32f), material: PixelMaterial.Metal);
                c.DrawLine(12, 33 + bob - armSwing / 2, 12, 46 + bob - armSwing / 2, trim, 2);
                c.DrawLine(9, 38 + bob - armSwing / 2, 16, 38 + bob - armSwing / 2, trim, 2);
                c.SetPixel(11, 37 + bob - armSwing / 2, Color.White);
                // Espada longa metálica esculpida
                c.DrawMetallicBlade(50, 41 + bob + armSwing, 58, 11 + bob + armSwing, 2.4f, new Color(176, 196, 224), Color.White);
                c.DrawLine(45, 39 + bob + armSwing, 55, 41 + bob + armSwing, accent, 3);
                c.FillCircleShaded(48, 45 + bob + armSwing, 2.4f, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.4f), PixelMaterial.Gold);
                break;

            case HeroOutfitKind.Mage or HeroOutfitKind.Druid:
                // Grimório com páginas iluminadas + Cajado entalhado com orbe cristalino
                c.FillRectShaded(6, 36 + bob - armSwing / 2, 10, 11, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRect(8, 37 + bob - armSwing / 2, 6, 9, new Color(248, 240, 214));
                c.DrawLine(9, 40 + bob - armSwing / 2, 13, 40 + bob - armSwing / 2, accent, 1);
                c.FillTaperedCapsule(51, 56 + bob, 53, 14 + bob + armSwing, 1.8f, 2.1f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                var orbMain = outfit == HeroOutfitKind.Druid ? new Color(116, 252, 112) : new Color(92, 224, 255);
                c.FillCircle(53, 11 + bob + armSwing, 6.4f, new Color(orbMain.R, orbMain.G, orbMain.B, (byte)85));
                c.FillCircleShaded(53, 11 + bob + armSwing, 4.6f, Color.White, orbMain, TibiaPixelCanvas.HueShiftShadow(orbMain, 0.48f), PixelMaterial.Crystal);
                c.SetPixel(51, 9 + bob + armSwing, Color.White);
                break;

            case HeroOutfitKind.Ranger:
                c.FillTaperedCapsule(49, 15 + bob + armSwing, 57, 34 + bob + armSwing, 1.8f, 2.2f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.FillTaperedCapsule(57, 34 + bob + armSwing, 49, 53 + bob + armSwing, 2.2f, 1.8f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.DrawLine(48, 16 + bob + armSwing, 48, 52 + bob + armSwing, new Color(238, 232, 214), 1);
                c.DrawLine(44, 34 + bob + armSwing, 60, 34 + bob + armSwing, new Color(216, 186, 138), 2);
                c.FillTriangle(59, 32 + bob + armSwing, 62, 34 + bob + armSwing, 59, 36 + bob + armSwing, new Color(232, 242, 255));
                break;

            case HeroOutfitKind.Rogue:
                c.DrawMetallicBlade(13, 41 + bob - armSwing, 4, 25 + bob - armSwing, 1.8f, new Color(188, 204, 228), Color.White);
                c.DrawMetallicBlade(50, 41 + bob + armSwing, 59, 25 + bob + armSwing, 1.8f, new Color(188, 204, 228), Color.White);
                break;

            case HeroOutfitKind.Samurai:
                c.DrawMetallicBlade(47, 42 + bob + armSwing, 60, 9 + bob + armSwing, 1.9f, new Color(204, 220, 242), Color.White);
                c.FillRectShaded(44, 41 + bob + armSwing, 6, 3, Color.White, accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.35f), material: PixelMaterial.Gold);
                break;

            case HeroOutfitKind.Necromancer:
                c.FillTaperedCapsule(50, 57 + bob, 53, 12 + bob + armSwing, 1.8f, 2.0f, new Color(96, 78, 122), new Color(64, 48, 84), new Color(36, 24, 52), PixelMaterial.Bone);
                c.FillTriangleShaded(53, 10 + bob + armSwing, 33, 15 + bob + armSwing, 45, 22 + bob + armSwing, Color.White, new Color(196, 112, 255), new Color(96, 32, 156), PixelMaterial.Crystal);
                c.DrawLine(53, 10 + bob + armSwing, 33, 15 + bob + armSwing, Color.White, 1);
                break;

            case HeroOutfitKind.Bard:
                c.FillEllipseShaded(49, 41 + bob + armSwing, 7.2f, 8.6f, new Color(226, 162, 88), new Color(176, 112, 48), new Color(108, 62, 26), PixelMaterial.Wood);
                c.FillCircle(49, 42 + bob + armSwing, 2.4f, new Color(42, 22, 14));
                c.FillTaperedCapsule(49, 32 + bob + armSwing, 56, 17 + bob + armSwing, 1.8f, 1.4f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.DrawLine(49, 44 + bob + armSwing, 55, 19 + bob + armSwing, accent, 1);
                break;

            case HeroOutfitKind.Monk:
                c.FillCircle(13, 40 + bob - armSwing, 6.4f, new Color(255, 212, 68, 115));
                c.FillCircleShaded(13, 40 + bob - armSwing, 4.2f, Color.White, accent, aMid, PixelMaterial.Energy);
                c.FillCircle(51, 40 + bob + armSwing, 6.4f, new Color(255, 212, 68, 115));
                c.FillCircleShaded(51, 40 + bob + armSwing, 4.2f, Color.White, accent, aMid, PixelMaterial.Energy);
                break;
        }

        // Acabamento profissional: Pixel Art Cleanup + Anti-Aliasing interno + Contorno Seletivo (Sel-Out NW/SE)!
        c.RefinePixelArtInRect(1, 1, HeroW - 2, HeroH - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 2. NPCS EXCLUSIVOS E MEMORÁVEIS (64×64 × 4 QUADROS — DESIGN SOB MEDIDA!)
    //    Cada papel tem silhueta, traje, acessórios e ferramentas próprios!
    // =========================================================================
    private TibiaPixelCanvas BuildNpcsAtlas()
    {
        var roles = Enum.GetValues<NpcRole>();
        var atlas = new TibiaPixelCanvas(Frames * HeroW, roles.Length * HeroH);
        for (var row = 0; row < roles.Length; row++)
        {
            var role = roles[row];
            _npcRows[role] = row;
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(HeroW, HeroH);
                PaintDedicatedNpc64(cell, role, f);
                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
    }

    private static void PaintDedicatedNpc64(TibiaPixelCanvas c, NpcRole role, int f)
    {
        if (TryPaintOtspNpc(c, role, FacingDirection.South, f))
            return;

        var bob = (f == 1 || f == 3) ? -2 : 0;
        var lLeg = f == 1 ? -3 : (f == 3 ? 2 : 0);
        var rLeg = f == 3 ? -3 : (f == 1 ? 2 : 0);
        var sway = f == 1 ? -2 : (f == 3 ? 2 : 0);

        var skinLit = new Color(252, 218, 184);
        var skinMid = new Color(232, 182, 144);
        var skinDark = new Color(176, 122, 92);
        var leatherLit = new Color(148, 96, 56);
        var leatherMid = new Color(100, 62, 34);
        var leatherDark = new Color(56, 32, 20);
        var goldLit = new Color(255, 236, 138);
        var goldMid = new Color(224, 174, 52);
        var goldDark = new Color(138, 94, 24);
        var outline = new Color(20, 14, 24);

        switch (role)
        {
            case NpcRole.Merchant:
            {
                // Mercador próspero: mochila de viagem atrás, gibão de veludo bordô com brocado dourado,
                // boina emplumada, barba cuidada e balança/bolsa de moedas douradas!
                var coatLit = new Color(196, 64, 92);
                var coatMid = new Color(142, 34, 62);
                var coatDark = new Color(82, 18, 38);

                // Mochila cheia de mercadorias visível atrás dos ombros
                c.FillRectShaded(16, 22 + bob, 32, 18, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(18, 20 + bob, 8, 5, new Color(242, 228, 184), new Color(214, 192, 142), new Color(152, 128, 86), material: PixelMaterial.Cloth); // Pergaminho enrolado
                c.FillCircleShaded(44, 22 + bob, 4.0f, goldLit, goldMid, goldDark, PixelMaterial.Gold);

                // Pernas & Botas de mercador
                c.FillRectShaded(23, 45 + lLeg, 7, 10, new Color(84, 72, 64), new Color(56, 46, 42), new Color(34, 26, 26), material: PixelMaterial.Cloth);
                c.FillRectShaded(34, 45 + rLeg, 7, 10, new Color(84, 72, 64), new Color(56, 46, 42), new Color(34, 26, 26), material: PixelMaterial.Cloth);
                c.FillRectShaded(21, 53 + lLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(34, 53 + rLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

                // Casaco farto de veludo + colete creme + cinto com fivela dourada
                c.FillTaperedTorso(32, 26 + bob, 12, 13, 21, coatLit, coatMid, coatDark, PixelMaterial.Cloth);
                c.FillRectShaded(29, 27 + bob, 6, 19, new Color(246, 236, 206), new Color(218, 202, 166), new Color(158, 140, 108), material: PixelMaterial.Cloth);
                c.DrawLine(28, 27 + bob, 28, 46 + bob, goldMid, 1);
                c.DrawLine(35, 27 + bob, 35, 46 + bob, goldMid, 1);
                c.FillRectShaded(20, 40 + bob, 24, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(29, 39 + bob, 6, 5, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);

                // Braços + Bolsa de moedas estufada na mão direita!
                c.FillTaperedCapsule(20, 30 + bob, 14, 39 + bob, 3.8f, 3.2f, coatLit, coatMid, coatDark, PixelMaterial.Cloth);
                c.FillTaperedCapsule(44, 30 + bob, 50, 38 + bob, 3.8f, 3.2f, coatLit, coatMid, coatDark, PixelMaterial.Cloth);
                c.FillCircleShaded(14, 40 + bob, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillCircleShaded(50, 39 + bob, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillCircleShaded(52, 44 + bob + (f % 2), 5.2f, goldLit, goldMid, goldDark, PixelMaterial.Gold);
                c.DrawLine(50, 39 + bob, 54, 39 + bob, leatherDark, 2);

                // Cabeça + Bigode/Barba aparada + Boina de Veludo com Pluma
                c.ApplyCastShadowEllipse(32, 27 + bob, 7.5f, 3.0f, 0.34f);
                c.FillCircleShaded(32, 18 + bob, 8.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillRect(27, 17 + bob, 3, 2, Color.White);
                c.FillRect(34, 17 + bob, 3, 2, Color.White);
                c.SetPixel(28, 18 + bob, new Color(36, 28, 42));
                c.SetPixel(35, 18 + bob, new Color(36, 28, 42));
                c.FillEllipseShaded(32, 23 + bob, 5.2f, 2.2f, new Color(138, 92, 56), new Color(96, 60, 34), new Color(56, 32, 18), PixelMaterial.Fur);
                c.FillEllipseShaded(32, 11 + bob, 12.2f, 4.8f, coatLit, coatMid, coatDark, PixelMaterial.Cloth);
                c.FillRect(23, 13 + bob, 18, 2, goldMid);
                c.FillTaperedCapsule(41, 10 + bob, 51 + sway, 3 + bob, 2.2f, 1.0f, Color.White, goldLit, goldMid, PixelMaterial.Fur);
                break;
            }

            case NpcRole.Blacksmith:
            {
                // Ferreiro robusto: braços musculosos à mostra com braçadeiras, avental grosso de couro com
                // fuligem, barba espessa ruiva/castanha, bandana e martelo de forja incandescente!
                var ironLit = new Color(198, 208, 224);
                var ironMid = new Color(128, 138, 156);
                var ironDark = new Color(68, 74, 92);
                var beardLit = new Color(186, 106, 52);
                var beardMid = new Color(134, 68, 32);
                var beardDark = new Color(78, 38, 18);

                // Pernas & Botas pesadas
                c.FillRectShaded(22, 45 + lLeg, 8, 10, ironMid, ironDark, new Color(36, 38, 48), material: PixelMaterial.Cloth);
                c.FillRectShaded(34, 45 + rLeg, 8, 10, ironMid, ironDark, new Color(36, 38, 48), material: PixelMaterial.Cloth);
                c.FillRectShaded(20, 53 + lLeg, 10, 6, leatherMid, leatherDark, new Color(30, 18, 14), material: PixelMaterial.Leather);
                c.FillRectShaded(34, 53 + rLeg, 10, 6, leatherMid, leatherDark, new Color(30, 18, 14), material: PixelMaterial.Leather);

                // Torso largo + Camisa de linho + Avental de couro grosso com alças cruzadas
                c.FillTaperedTorso(32, 26 + bob, 13, 11, 20, new Color(224, 212, 192), new Color(176, 162, 142), new Color(118, 104, 88), PixelMaterial.Cloth);
                c.FillTaperedTorso(32, 29 + bob, 9, 11, 22, leatherLit, leatherMid, leatherDark, PixelMaterial.Leather);
                c.DrawLine(25, 26 + bob, 25, 32 + bob, leatherDark, 2);
                c.DrawLine(39, 26 + bob, 39, 32 + bob, leatherDark, 2);
                c.FillRectShaded(22, 40 + bob, 20, 3, ironMid, ironDark, new Color(34, 32, 42), material: PixelMaterial.Metal);

                // Braços musculosos expostos + braçadeiras de couro
                c.FillTaperedCapsule(19, 30 + bob, 13, 40 + bob, 4.4f, 3.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillTaperedCapsule(45, 30 + bob, 51, 39 + bob, 4.4f, 3.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillRectShaded(11, 36 + bob, 6, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(47, 35 + bob, 6, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

                // Martelo de Forja pesado na mão direita + Tenaz na mão esquerda
                c.FillTaperedCapsule(51, 46 + bob, 54, 18 + bob + sway, 1.8f, 2.0f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.FillRectShaded(46, 12 + bob + sway, 15, 8, ironLit, ironMid, ironDark, material: PixelMaterial.Metal);
                c.FillRect(47, 13 + bob + sway, 4, 3, new Color(255, 168, 56)); // Brilho quente da forja no martelo!
                c.DrawLine(12, 40 + bob, 7, 29 + bob, ironMid, 2);
                c.DrawLine(14, 40 + bob, 10, 29 + bob, ironDark, 2);

                // Cabeça + Barba cheia de ferreiro + Bandana vermelha
                c.ApplyCastShadowEllipse(32, 27 + bob, 8.0f, 3.0f, 0.34f);
                c.FillCircleShaded(32, 18 + bob, 8.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillEllipseShaded(32, 23 + bob, 7.6f, 5.2f, beardLit, beardMid, beardDark, PixelMaterial.Fur);
                c.FillRect(27, 16 + bob, 3, 2, Color.White);
                c.FillRect(34, 16 + bob, 3, 2, Color.White);
                c.SetPixel(28, 17 + bob, new Color(28, 22, 24));
                c.SetPixel(35, 17 + bob, new Color(28, 22, 24));
                c.FillRectShaded(23, 10 + bob, 18, 5, new Color(224, 68, 62), new Color(168, 36, 36), new Color(98, 18, 24), material: PixelMaterial.Cloth);
                c.DrawLine(41, 13 + bob, 47 + sway, 17 + bob, new Color(168, 36, 36), 2);
                break;
            }

            case NpcRole.GuardCaptain:
            {
                // Capitã da Guarda Real: armadura de aço polido + tabardo azul/ouro, capa real,
                // elmo com grande penacho carmesim, escudo da cidade e alabarda alta!
                var steelLit = new Color(222, 234, 250);
                var steelMid = new Color(148, 164, 192);
                var steelDark = new Color(78, 90, 118);
                var royalBlue = new Color(46, 94, 194);
                var crimson = new Color(204, 38, 52);

                c.FillDrapedCape(32, 25 + bob, 11, 15, 29, sway, crimson, goldMid, 3);
                c.FillTaperedCapsule(26, 43 + lLeg, 25, 55 + lLeg, 4.2f, 3.6f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillTaperedCapsule(38, 43 + rLeg, 39, 55 + rLeg, 4.2f, 3.6f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillRectShaded(20, 53 + lLeg, 10, 6, steelMid, steelDark, new Color(36, 40, 56), material: PixelMaterial.Metal);
                c.FillRectShaded(34, 53 + rLeg, 10, 6, steelMid, steelDark, new Color(36, 40, 56), material: PixelMaterial.Metal);

                // Couraça + Tabardo Real
                c.FillTaperedTorso(32, 26 + bob, 12, 10, 21, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillRectShaded(27, 28 + bob, 10, 19, TibiaPixelCanvas.HueShiftHighlight(royalBlue, 0.25f), royalBlue, TibiaPixelCanvas.HueShiftShadow(royalBlue, 0.35f), material: PixelMaterial.Cloth);
                c.FillCircleShaded(32, 35 + bob, 3.2f, goldLit, goldMid, goldDark, PixelMaterial.Gold);
                c.FillRectShaded(21, 39 + bob, 22, 4, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(29, 38 + bob, 6, 5, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);

                // Ombreiras de aço + Braços
                c.FillTaperedCapsule(20, 30 + bob, 14, 40 + bob, 3.8f, 3.2f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillTaperedCapsule(44, 30 + bob, 50, 39 + bob, 3.8f, 3.2f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillEllipseShaded(20, 29 + bob, 6.6f, 4.6f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillEllipseShaded(44, 29 + bob, 6.6f, 4.6f, steelLit, steelMid, steelDark, PixelMaterial.Metal);

                // Elmo real com penacho carmesim
                c.ApplyCastShadowEllipse(32, 27 + bob, 7.5f, 3.0f, 0.34f);
                c.FillCircleShaded(32, 17 + bob, 9.2f, steelLit, steelMid, steelDark, PixelMaterial.Metal);
                c.FillRect(26, 17 + bob, 12, 4, skinMid);
                c.SetPixel(29, 18 + bob, new Color(28, 36, 56));
                c.SetPixel(35, 18 + bob, new Color(28, 36, 56));
                c.FillEllipseShaded(32, 6 + bob, 4.6f, 5.2f, TibiaPixelCanvas.HueShiftHighlight(crimson, 0.28f), crimson, TibiaPixelCanvas.HueShiftShadow(crimson, 0.35f), PixelMaterial.Fur);

                // Escudo Torre + Alabarda Real
                c.FillRectShaded(6, 30 + bob, 12, 20, steelLit, steelMid, steelDark, material: PixelMaterial.Metal);
                c.FillRectShaded(8, 32 + bob, 8, 16, TibiaPixelCanvas.HueShiftHighlight(royalBlue, 0.2f), royalBlue, TibiaPixelCanvas.HueShiftShadow(royalBlue, 0.35f), material: PixelMaterial.Metal);
                c.DrawLine(12, 34 + bob, 12, 46 + bob, goldLit, 2);
                c.FillTaperedCapsule(51, 58 + bob, 53, 8 + bob, 1.6f, 1.6f, leatherLit, leatherMid, leatherDark, PixelMaterial.Wood);
                c.FillTriangleShaded(53, 12 + bob, 62, 17 + bob, 53, 25 + bob, Color.White, steelLit, steelDark, PixelMaterial.Metal);
                c.DrawMetallicBlade(53, 12 + bob, 53, 3 + bob, 1.6f, steelMid, Color.White);
                break;
            }

            case NpcRole.QuestGuide:
            {
                // Sábio Guia de Missões: manto índigo bordado a ouro, longa barba prateada,
                // capuz arcano, pergaminho na esquerda e lanterna dourada brilhante na direita!
                var robeLit = new Color(96, 134, 224);
                var robeMid = new Color(52, 76, 164);
                var robeDark = new Color(26, 38, 96);

                c.FillDrapedCape(32, 25 + bob, 11, 15, 31, sway, robeDark, goldMid, 3);
                c.FillTaperedTorso(32, 26 + bob, 11, 14, 30, robeLit, robeMid, robeDark, PixelMaterial.Cloth);
                c.FillRectShaded(29, 27 + bob, 6, 28, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);
                c.FillRectShaded(30, 28 + bob, 4, 26, robeMid, robeDark, new Color(18, 24, 62), material: PixelMaterial.Cloth);
                c.DrawLine(19, 53 + bob, 45, 53 + bob, goldMid, 2);

                // Braços de manga larga + Pergaminho + Lanterna Dourada
                c.FillTaperedCapsule(20, 30 + bob, 13, 39 + bob, 4.2f, 3.8f, robeLit, robeMid, robeDark, PixelMaterial.Cloth);
                c.FillTaperedCapsule(44, 30 + bob, 51, 39 + bob, 4.2f, 3.8f, robeLit, robeMid, robeDark, PixelMaterial.Cloth);
                c.FillRectShaded(7, 36 + bob, 8, 10, new Color(252, 244, 214), new Color(228, 210, 166), new Color(164, 142, 98), material: PixelMaterial.Cloth);
                // Lanterna brilhante pendurada na mão direita
                var lanternY = 44 + bob + (f % 2);
                c.FillCircle(53, lanternY, 7.0f, new Color(255, 226, 98, 90));
                c.FillRectShaded(50, lanternY - 4, 6, 8, goldLit, goldMid, goldDark, material: PixelMaterial.Gold);
                c.FillCircle(53, lanternY, 2.4f, new Color(255, 250, 200));

                // Cabeça + Capuz + Barba prateada longa
                c.FillEllipseShaded(32, 15 + bob, 11.4f, 9.8f, robeLit, robeMid, robeDark, PixelMaterial.Cloth);
                c.FillCircleShaded(32, 18 + bob, 7.2f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.ApplyCastShadowRect(25, 13 + bob, 14, 3, 0.40f);
                c.FillRect(28, 17 + bob, 2, 2, new Color(128, 226, 255));
                c.FillRect(34, 17 + bob, 2, 2, new Color(128, 226, 255));
                c.FillTriangleShaded(26, 22 + bob, 38, 22 + bob, 32, 34 + bob, Color.White, new Color(216, 222, 236), new Color(148, 156, 176), PixelMaterial.Fur);
                break;
            }

            default:
            {
                // Estalajadeiro / Guia da Estrada: camisa creme de mangas bufantes, colete verde-oliva,
                // avental branco amarrado na cintura, sorriso acolhedor e caneca espumante de hidromel!
                var vestLit = new Color(116, 168, 86);
                var vestMid = new Color(68, 114, 52);
                var vestDark = new Color(36, 66, 30);
                var shirtLit = new Color(250, 244, 226);
                var shirtMid = new Color(224, 212, 186);
                var shirtDark = new Color(168, 154, 128);

                c.FillRectShaded(23, 45 + lLeg, 7, 10, leatherMid, leatherDark, new Color(32, 20, 14), material: PixelMaterial.Cloth);
                c.FillRectShaded(34, 45 + rLeg, 7, 10, leatherMid, leatherDark, new Color(32, 20, 14), material: PixelMaterial.Cloth);
                c.FillRectShaded(21, 53 + lLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);
                c.FillRectShaded(34, 53 + rLeg, 9, 6, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

                // Torso com colete + avental claro de estalajadeiro
                c.FillTaperedTorso(32, 26 + bob, 12, 11, 18, vestLit, vestMid, vestDark, PixelMaterial.Cloth);
                c.FillRectShaded(23, 41 + bob, 18, 12, shirtLit, shirtMid, shirtDark, material: PixelMaterial.Cloth);
                c.FillRectShaded(21, 39 + bob, 22, 3, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Leather);

                // Braços com mangas bufantes + Caneca de madeira com espuma!
                c.FillTaperedCapsule(20, 30 + bob, 14, 39 + bob, 4.0f, 3.2f, shirtLit, shirtMid, shirtDark, PixelMaterial.Cloth);
                c.FillTaperedCapsule(44, 30 + bob, 50, 38 + bob, 4.0f, 3.2f, shirtLit, shirtMid, shirtDark, PixelMaterial.Cloth);
                c.FillCircleShaded(14, 40 + bob, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillCircleShaded(50, 39 + bob, 3.0f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillRectShaded(49, 32 + bob - (f % 2), 8, 9, leatherLit, leatherMid, leatherDark, material: PixelMaterial.Wood);
                c.FillEllipseShaded(53, 31 + bob - (f % 2), 4.6f, 2.6f, Color.White, new Color(252, 242, 212), new Color(214, 198, 164), PixelMaterial.Cloth);

                // Cabeça alegre + Cabelo castanho + Bigode
                c.ApplyCastShadowEllipse(32, 27 + bob, 7.5f, 3.0f, 0.30f);
                c.FillCircleShaded(32, 18 + bob, 8.6f, skinLit, skinMid, skinDark, PixelMaterial.Skin);
                c.FillEllipseShaded(32, 12 + bob, 9.4f, 5.0f, new Color(156, 102, 58), new Color(108, 66, 36), new Color(62, 36, 20), PixelMaterial.Fur);
                c.FillRect(27, 17 + bob, 3, 2, Color.White);
                c.FillRect(34, 17 + bob, 3, 2, Color.White);
                c.SetPixel(28, 18 + bob, new Color(38, 32, 42));
                c.SetPixel(35, 18 + bob, new Color(38, 32, 42));
                c.DrawLine(29, 22 + bob, 35, 22 + bob, new Color(108, 66, 36), 2);
                break;
            }
        }

        c.RefinePixelArtInRect(1, 1, HeroW - 2, HeroH - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 3. MONSTROS 1×1 (64×64) & TITÃS/CHEFES MULTI-TILE (96×96)
    // =========================================================================
    private TibiaPixelCanvas BuildMonstersAtlas()
    {
        var kinds = Enum.GetValues<MonsterSpriteKind>();
        var atlas = new TibiaPixelCanvas(Frames * MonsterSize, kinds.Length * MonsterSize);
        for (var row = 0; row < kinds.Length; row++)
        {
            var kind = kinds[row];
            _monsterRows[kind] = row;
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(MonsterSize, MonsterSize);
                PaintDetailedMonster(cell, kind, f);
                atlas.BlitFrom(cell, f * MonsterSize, row * MonsterSize);
            }
        }
        return atlas;
    }

    private TibiaPixelCanvas BuildLargeMonstersAtlas()
    {
        var atlas = new TibiaPixelCanvas(Frames * LargeMonsterSize, LargeKinds.Length * LargeMonsterSize);
        for (var row = 0; row < LargeKinds.Length; row++)
        {
            var kind = LargeKinds[row];
            _largeMonsterRows[kind] = row;
            for (var f = 0; f < Frames; f++)
            {
                var cell = new TibiaPixelCanvas(LargeMonsterSize, LargeMonsterSize);
                PaintDetailedMonster(cell, kind, f);
                atlas.BlitFrom(cell, f * LargeMonsterSize, row * LargeMonsterSize);
            }
        }
        return atlas;
    }

    private void PaintDetailedMonster(TibiaPixelCanvas c, MonsterSpriteKind kind, int f)
    {
        if (TryPaintOtspMonster(c, kind, FacingDirection.South, f))
            return;
        if (TryPaintPngMonster(c, kind, FacingDirection.South, f))
            return;
        if (TryPaintTibiaPixelMonster(c, kind, FacingDirection.South, f))
            return;

        var s = c.Width / 64f; // 1.0f para 64×64, 1.5f para 96×96!
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;

        var outline = new Color(18, 14, 20);
        var bob = S((f == 1 || f == 3) ? -1.8f : 0f);
        var wingY = S(f switch { 0 => -5f, 1 => -11f, 2 => -2f, _ => 4f });

        switch (kind)
        {
            case MonsterSpriteKind.SlimeGreen: PaintDetailedSlime(c, new Color(162, 255, 134), new Color(58, 204, 72), new Color(24, 114, 40), new Color(230, 255, 160), f, s); break;
            case MonsterSpriteKind.SlimeSnow: PaintDetailedSlime(c, new Color(236, 252, 255), new Color(132, 214, 248), new Color(62, 128, 186), Color.White, f, s); break;
            case MonsterSpriteKind.SlimeMagma: PaintDetailedSlime(c, new Color(255, 232, 102), new Color(248, 98, 26), new Color(146, 28, 12), new Color(255, 252, 186), f, s); break;
            case MonsterSpriteKind.SlimeMushroom: PaintDetailedSlime(c, new Color(238, 158, 255), new Color(162, 66, 218), new Color(82, 24, 136), new Color(152, 255, 198), f, s); break;
            case MonsterSpriteKind.SlimeCrystal: PaintDetailedSlime(c, new Color(208, 255, 255), new Color(66, 220, 252), new Color(26, 112, 174), Color.White, f, s); break;
            case MonsterSpriteKind.SlimeSakura: PaintDetailedSlime(c, new Color(255, 224, 242), new Color(246, 124, 188), new Color(164, 52, 118), new Color(255, 248, 252), f, s); break;

            case MonsterSpriteKind.Goblin:
                PaintDetailedHumanoid(c, new Color(124, 194, 76), new Color(72, 132, 42), new Color(136, 86, 44), new Color(246, 216, 78), isGoblin: true, isArmored: false, f, s);
                break;

            case MonsterSpriteKind.Bandit:
                PaintDetailedHumanoid(c, new Color(234, 186, 148), new Color(156, 38, 46), new Color(72, 54, 44), new Color(224, 234, 248), isGoblin: false, isArmored: false, f, s);
                break;

            case MonsterSpriteKind.Knight:
                PaintDetailedHumanoid(c, new Color(158, 170, 194), new Color(84, 94, 118), new Color(176, 34, 46), new Color(242, 248, 255), isGoblin: false, isArmored: true, f, s);
                break;

            case MonsterSpriteKind.Samurai:
                PaintDetailedHumanoid(c, new Color(226, 48, 58), new Color(136, 20, 32), new Color(36, 36, 52), new Color(254, 218, 88), isGoblin: false, isArmored: true, f, s);
                break;

            case MonsterSpriteKind.Skeleton:
                PaintDetailedSkeleton(c, f, s);
                break;

            case MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost or MonsterSpriteKind.Lion or MonsterSpriteKind.Kitsune:
                PaintDetailedQuadruped(c, kind, f, s);
                break;

            case MonsterSpriteKind.Spider or MonsterSpriteKind.SpiderLava or MonsterSpriteKind.SpiderIce:
                PaintDetailedSpider(c, kind, f, s);
                break;

            case MonsterSpriteKind.Dragon or MonsterSpriteKind.Phoenix or MonsterSpriteKind.Demon or MonsterSpriteKind.Gargoyle or MonsterSpriteKind.Bat:
                PaintDetailedWinged(c, kind, f, wingY, s);
                break;

            case MonsterSpriteKind.Hydra or MonsterSpriteKind.Serpent:
                PaintDetailedHydraOrSerpent(c, kind == MonsterSpriteKind.Hydra, f, s);
                break;

            case MonsterSpriteKind.Golem or MonsterSpriteKind.Yeti or MonsterSpriteKind.Ent:
                PaintDetailedGiant(c, kind, f, s);
                break;

            case MonsterSpriteKind.Specter or MonsterSpriteKind.Vampire or MonsterSpriteKind.Elemental or MonsterSpriteKind.Cosmic or MonsterSpriteKind.FireBeast:
                PaintDetailedMystic(c, kind, f, s);
                break;

            case MonsterSpriteKind.Mushroom or MonsterSpriteKind.Plant or MonsterSpriteKind.Peaceful:
                PaintDetailedNature(c, kind, f, s);
                break;

            case MonsterSpriteKind.SummonAlly:
                c.FillCircle(F(32), F(32), F(22), new Color(92, 216, 255, 55));
                c.FillCircleShaded(F(32), F(18) + bob, F(7.5f), Color.White, new Color(128, 232, 255), new Color(48, 128, 224), PixelMaterial.Crystal);
                c.FillEllipseShaded(F(32), F(37) + bob, F(11), F(14), new Color(204, 250, 255), new Color(86, 202, 252), new Color(38, 96, 192), PixelMaterial.Energy);
                c.DrawRing(F(32), F(53), F(15 + (f % 2)), F(12 + (f % 2)), new Color(255, 228, 98));
                c.DrawMetallicBlade(S(43), S(34) + bob, S(56), S(11) + bob, F(2.0f), new Color(180, 236, 255), Color.White);
                c.RefinePixelArtInRect(1, 1, c.Width - 2, c.Height - 2, applyInternalAA: true);
                c.AddSelectiveOutlineInRect(1, 1, c.Width - 2, c.Height - 2, new Color(20, 48, 96));
                return;

            case MonsterSpriteKind.DungeonBoss or MonsterSpriteKind.RaidBoss:
                PaintDetailedBoss(c, kind == MonsterSpriteKind.RaidBoss, f, wingY, s);
                return;
        }

        c.RefinePixelArtInRect(1, 1, c.Width - 2, c.Height - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);
    }

    private static void PaintDetailedSlime(TibiaPixelCanvas c, Color hi, Color mid, Color dark, Color core, int f, float s)
    {
        float F(float v) => v * s;
        // Squash-and-stretch conservando volume (princípio clássico de animação pixel-art!)
        var rx = F(f switch { 0 => 20.5f, 1 => 23.5f, 2 => 18.2f, _ => 17.4f });
        var ry = F(f switch { 0 => 15.0f, 1 => 12.2f, 2 => 17.2f, _ => 18.8f });
        var cy = F(f switch { 0 => 43.0f, 1 => 46.2f, 2 => 40.8f, _ => 39.2f });

        // Poça gelatinosa translúcida com sombra de contato na base
        c.FillEllipse(F(32), F(54.5f), rx * 1.08f, F(4.5f), new Color(dark.R, dark.G, dark.B, (byte)155));
        // Corpo gelatinoso com material Slime (sem ruído Bayer, brilho vítreo limpo)
        c.FillEllipseShaded(F(32), cy, rx, ry, hi, mid, dark, PixelMaterial.Slime);
        // Núcleo cáustico interno translúcido
        c.FillEllipse(F(32), cy + F(2.5f), rx * 0.44f, ry * 0.40f, new Color(core.R, core.G, core.B, (byte)155));
        // Bolhas internas em clusters
        c.FillCircleShaded(F(23), cy - F(1), F(2.5f), Color.White, hi, mid, PixelMaterial.Slime);
        c.FillCircleShaded(F(41), cy + F(4), F(1.9f), Color.White, hi, mid, PixelMaterial.Slime);
        // Meia-lua especular molhada no quadrante NW
        c.FillEllipse(F(24.5f), cy - ry * 0.46f, F(5.4f), F(2.4f), new Color(255, 255, 255, 225));
        c.FillCircle(F(20.5f), cy - ry * 0.24f, F(1.6f), Color.White);
        // Olhos expressivos com brilho
        c.FillCircle(F(26), cy - F(1), F(3.0f), new Color(20, 18, 28));
        c.FillCircle(F(38), cy - F(1), F(3.0f), new Color(20, 18, 28));
        c.FillCircle(F(25), cy - F(2), F(1.2f), Color.White);
        c.FillCircle(F(37), cy - F(2), F(1.2f), Color.White);
        // Gotículas saltando no pico do salto
        if (f is 2 or 3)
        {
            c.FillCircleShaded(F(13.5f), cy - F(8.5f), F(2.1f), Color.White, hi, mid, PixelMaterial.Slime);
            c.FillCircleShaded(F(50.5f), cy - F(6.5f), F(1.8f), Color.White, hi, mid, PixelMaterial.Slime);
        }
    }

    private static void PaintDetailedHumanoid(TibiaPixelCanvas c, Color skinOrArmor, Color tunic, Color gear, Color weaponCol, bool isGoblin, bool isArmored, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var lLeg = S(f == 1 ? -3.5f : (f == 3 ? 2f : 0f));
        var rLeg = S(f == 3 ? -3.5f : (f == 1 ? 2f : 0f));
        var swing = S(f == 1 ? -3f : (f == 3 ? 3f : 0f));

        var hi = TibiaPixelCanvas.HueShiftHighlight(skinOrArmor, 0.28f);
        var dk = TibiaPixelCanvas.HueShiftShadow(skinOrArmor, 0.34f);
        var tHi = TibiaPixelCanvas.HueShiftHighlight(tunic, 0.26f);
        var tDk = TibiaPixelCanvas.HueShiftShadow(tunic, 0.34f);
        var gearHi = TibiaPixelCanvas.HueShiftHighlight(gear, 0.24f);
        var gearDk = TibiaPixelCanvas.HueShiftShadow(gear, 0.36f);
        var bodyMat = isArmored ? PixelMaterial.Metal : PixelMaterial.Leather;

        var yOff = isGoblin ? S(8f) : 0;

        // Capa drapeada atrás (para armadurados/bandidos)
        if (!isGoblin)
        {
            c.FillDrapedCape(S(32), S(26) + bob, S(11), S(14), S(24), S(f == 1 ? -2 : (f == 3 ? 2 : 0)), gear, new Color(238, 198, 72), 3);
        }

        // Pernas afuniladas & Botas
        c.FillTaperedCapsule(F(26), F(43) + yOff / 2f + lLeg, F(25), F(54) + lLeg, F(3.8f), F(3.2f), tHi, tunic, tDk, bodyMat);
        c.FillTaperedCapsule(F(38), F(43) + yOff / 2f + rLeg, F(39), F(54) + rLeg, F(3.8f), F(3.2f), tHi, tunic, tDk, bodyMat);
        c.FillRectShaded(S(21), S(54) + lLeg, S(9), S(5), gearHi, gear, gearDk, material: PixelMaterial.Leather);
        c.FillRectShaded(S(34), S(54) + rLeg, S(9), S(5), gearHi, gear, gearDk, material: PixelMaterial.Leather);

        // Torso anatomicamente afunilado + cinto com sombra projetada
        c.FillTaperedTorso(S(32), S(26) + yOff + bob, S(11), S(9), S(17), isArmored ? hi : tHi, isArmored ? skinOrArmor : tunic, isArmored ? dk : tDk, bodyMat);
        c.ApplyCastShadowRect(S(22), S(41) + yOff + bob, S(20), S(3), 0.32f);
        c.FillRectShaded(S(21), S(38) + yOff + bob, S(22), S(3), gearHi, gear, gearDk, material: PixelMaterial.Leather);
        c.FillRectShaded(S(30), S(37) + yOff + bob, S(4), S(4), Color.White, new Color(246, 206, 72), new Color(142, 96, 24), material: PixelMaterial.Gold);

        // Ombreiras esculpidas com oclusão
        c.ApplyCastShadowEllipse(F(20), F(31) + yOff + bob, F(5.5f), F(2.8f), 0.28f);
        c.ApplyCastShadowEllipse(F(44), F(31) + yOff + bob, F(5.5f), F(2.8f), 0.28f);
        c.FillEllipseShaded(F(20), F(28) + yOff + bob, F(5.8f), F(4.4f), hi, skinOrArmor, dk, bodyMat);
        c.FillEllipseShaded(F(44), F(28) + yOff + bob, F(5.8f), F(4.4f), hi, skinOrArmor, dk, bodyMat);

        // Cabeça + sombra de pescoço
        c.ApplyCastShadowEllipse(F(32), F(26) + yOff + bob, F(7.2f), F(2.8f), 0.34f);
        c.FillCircleShaded(F(32), F(18) + yOff + bob, F(isGoblin ? 8.2f : 8.5f), hi, skinOrArmor, dk, isArmored ? PixelMaterial.Metal : PixelMaterial.Skin);
        if (isGoblin)
        {
            c.FillTriangleShaded(F(24), F(16) + yOff + bob, F(10), F(12) + yOff + bob, F(22), F(22) + yOff + bob, hi, skinOrArmor, dk, PixelMaterial.Skin);
            c.FillTriangleShaded(F(40), F(16) + yOff + bob, F(54), F(12) + yOff + bob, F(42), F(22) + yOff + bob, skinOrArmor, dk, TibiaPixelCanvas.HueShiftShadow(dk, 0.25f), PixelMaterial.Skin);
            c.FillCircle(F(28), F(17) + yOff + bob, F(2.0f), new Color(255, 224, 52));
            c.FillCircle(F(36), F(17) + yOff + bob, F(2.0f), new Color(255, 224, 52));
            c.SetPixel(S(28), S(17) + yOff + bob, new Color(180, 22, 22));
            c.SetPixel(S(36), S(17) + yOff + bob, new Color(180, 22, 22));
            c.FillRect(S(29), S(22) + yOff + bob, S(6), S(2), new Color(56, 20, 22));
            c.SetPixel(S(30), S(22) + yOff + bob, Color.White);
            c.SetPixel(S(34), S(22) + yOff + bob, Color.White);
        }
        else if (isArmored)
        {
            c.FillRect(S(25), S(16) + bob, S(14), S(4), new Color(20, 18, 28));
            c.FillRect(S(27), S(17) + bob, S(3), S(2), new Color(255, 86, 62));
            c.FillRect(S(34), S(17) + bob, S(3), S(2), new Color(255, 86, 62));
            c.FillTaperedCapsule(F(24), F(11) + bob, F(17), F(3) + bob, F(2.0f), F(0.9f), Color.White, weaponCol, dk, PixelMaterial.Bone);
            c.FillTaperedCapsule(F(40), F(11) + bob, F(47), F(3) + bob, F(2.0f), F(0.9f), Color.White, weaponCol, dk, PixelMaterial.Bone);
        }
        else
        {
            c.FillRectShaded(S(23), S(11) + bob, S(18), S(4), tHi, tunic, tDk, material: PixelMaterial.Cloth);
            c.FillRectShaded(S(25), S(20) + bob, S(14), S(4), tunic, tDk, TibiaPixelCanvas.HueShiftShadow(tDk, 0.25f), material: PixelMaterial.Cloth);
            c.FillRect(S(28), S(17) + bob, S(2), S(2), new Color(32, 24, 24));
            c.FillRect(S(34), S(17) + bob, S(2), S(2), new Color(32, 24, 24));
        }

        // Arma detalhada (clava de madeira com pregos ou espada metálica esculpida + escudo)
        if (isGoblin)
        {
            c.FillTaperedCapsule(F(47), F(39) + yOff + bob + swing, F(56), F(20) + yOff + bob + swing, F(2.4f), F(4.2f), gearHi, gear, gearDk, PixelMaterial.Wood);
            c.FillCircle(F(54), F(22) + yOff + bob + swing, F(1.5f), new Color(234, 242, 255));
            c.FillCircle(F(57), F(26) + yOff + bob + swing, F(1.5f), new Color(234, 242, 255));
        }
        else
        {
            c.FillRectShaded(S(8), S(30) + bob - swing / 2, S(11), S(16), tHi, tunic, tDk, material: PixelMaterial.Metal);
            c.DrawMetallicBlade(F(48), F(40) + bob + swing, F(59), F(12) + bob + swing, F(2.4f), weaponCol, Color.White);
            c.DrawLine(S(44), S(38) + bob + swing, S(53), S(41) + bob + swing, new Color(246, 206, 72), S(3));
        }
    }

    private static void PaintDetailedSkeleton(TibiaPixelCanvas c, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var leg = S(f == 1 ? -3f : (f == 3 ? 3f : 0f));

        var bLit = new Color(252, 248, 232);
        var bMid = new Color(214, 204, 182);
        var bDk = new Color(138, 128, 112);

        // Crânio esculpido com mandíbula, cavidade nasal e órbitas necromânticas
        c.FillCircleShaded(F(32), F(16) + bob, F(8.6f), bLit, bMid, bDk, PixelMaterial.Bone);
        c.FillRectShaded(S(27), S(22) + bob, S(10), S(4), bLit, bMid, bDk, material: PixelMaterial.Bone);
        c.FillCircle(F(28), F(16) + bob, F(2.5f), new Color(22, 14, 28));
        c.FillCircle(F(36), F(16) + bob, F(2.5f), new Color(22, 14, 28));
        c.SetPixel(S(28), S(16) + bob, new Color(146, 255, 118));
        c.SetPixel(S(36), S(16) + bob, new Color(146, 255, 118));
        c.FillTriangle(F(32), F(18) + bob, F(30), F(21) + bob, F(34), F(21) + bob, new Color(34, 26, 36));
        for (var tx = 28; tx <= 35; tx += 2) c.SetPixel(S(tx), S(24) + bob, new Color(56, 48, 48));

        // Coluna vertebral + caixa torácica sombreada + pelve
        c.FillRectShaded(S(30), S(26) + bob, S(4), S(18), bLit, bMid, bDk, material: PixelMaterial.Bone);
        for (var ry = 29; ry <= 38; ry += 3)
        {
            c.DrawLine(S(22), S(ry) + bob, S(42), S(ry) + bob, bLit, S(2));
            c.DrawLine(S(23), S(ry + 1) + bob, S(41), S(ry + 1) + bob, bDk, S(1));
        }
        c.FillEllipseShaded(F(32), F(44) + bob, F(8.2f), F(3.6f), bLit, bMid, bDk, PixelMaterial.Bone);

        // Ossos das pernas & braços articulados
        c.FillTaperedCapsule(F(27), F(45), F(25) + leg, F(58), F(2.4f), F(2.0f), bLit, bMid, bDk, PixelMaterial.Bone);
        c.FillTaperedCapsule(F(37), F(45), F(39) - leg, F(58), F(2.4f), F(2.0f), bLit, bMid, bDk, PixelMaterial.Bone);
        c.FillTaperedCapsule(F(22), F(29) + bob, F(13), F(40) + bob, F(2.2f), F(1.8f), bLit, bMid, bDk, PixelMaterial.Bone);
        c.FillTaperedCapsule(F(42), F(29) + bob, F(49), F(38) + bob, F(2.2f), F(1.8f), bLit, bMid, bDk, PixelMaterial.Bone);

        // Escudo redondo de madeira reforçada + cimitarra metálica
        c.FillCircleShaded(F(13), F(40) + bob, F(6.8f), new Color(156, 112, 68), new Color(102, 70, 40), new Color(58, 38, 22), PixelMaterial.Wood);
        c.DrawRing(F(13), F(40) + bob, F(6.8f), F(5.5f), new Color(128, 134, 148));
        c.DrawMetallicBlade(F(49), F(38) + bob, F(59), F(15) + bob + (f % 2) * S(2), F(2.0f), new Color(172, 182, 198), Color.White);
        c.DrawLine(S(46), S(37) + bob, S(53), S(39) + bob, new Color(188, 128, 54), S(2));
    }

    private static void PaintDetailedQuadruped(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, mane, eye) = kind switch
        {
            MonsterSpriteKind.WolfFrost => (new Color(238, 248, 255), new Color(156, 198, 232), new Color(84, 120, 166), new Color(214, 242, 255), new Color(82, 242, 255)),
            MonsterSpriteKind.Lion => (new Color(252, 212, 112), new Color(214, 152, 54), new Color(138, 86, 26), new Color(164, 78, 24), new Color(255, 224, 52)),
            MonsterSpriteKind.Kitsune => (new Color(255, 224, 242), new Color(246, 146, 196), new Color(172, 68, 128), Color.White, new Color(255, 238, 92)),
            _ => (new Color(178, 172, 166), new Color(118, 112, 108), new Color(64, 60, 62), new Color(84, 78, 78), new Color(255, 212, 52))
        };

        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var stride = S(f == 1 ? -4f : (f == 3 ? 4f : 0f));
        var deeperDark = TibiaPixelCanvas.HueShiftShadow(dark, 0.30f);

        // Cauda(s) com textura de pelagem (Fur) e afinamento na ponta
        if (kind == MonsterSpriteKind.Kitsune)
        {
            for (var t = -2; t <= 2; t++)
            {
                c.FillTaperedCapsule(F(18), F(36) + bob, F(6 + Math.Abs(t) * 2), F(17 + t * 5 + (f % 2) * 2), F(2.6f), F(3.8f), Color.White, hi, mid, PixelMaterial.Fur);
            }
        }
        else
        {
            c.FillTaperedCapsule(F(16), F(34) + bob, F(5), F(23 + (f % 2) * 3) + bob, F(3.4f), F(1.8f), hi, mid, dark, PixelMaterial.Fur);
        }

        // Patas traseiras mais escuras para profundidade 3/4
        c.FillTaperedCapsule(F(22), F(40) + bob, F(18) - stride, F(56), F(3.6f), F(2.4f), mid, dark, deeperDark, PixelMaterial.Fur);
        c.FillTaperedCapsule(F(40), F(40) + bob, F(43) + stride, F(56), F(3.6f), F(2.4f), mid, dark, deeperDark, PixelMaterial.Fur);

        // Corpo musculoso com pelagem agrupada
        c.FillEllipseShaded(F(31), F(36) + bob, F(16.5f), F(10.5f), hi, mid, dark, PixelMaterial.Fur);
        c.ApplyCastShadowEllipse(F(31), F(42) + bob, F(13f), F(4f), 0.25f);
        // Patas dianteiras iluminadas com garras
        c.FillTaperedCapsule(F(20), F(41) + bob, F(16) + stride, F(57), F(3.8f), F(2.6f), hi, mid, dark, PixelMaterial.Fur);
        c.FillTaperedCapsule(F(42), F(40) + bob, F(46) - stride, F(57), F(3.8f), F(2.6f), hi, mid, dark, PixelMaterial.Fur);

        // Juba espessa com tufos (Leão / Lobo Alfa)
        if (kind is MonsterSpriteKind.Lion or MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost)
        {
            c.ApplyCastShadowEllipse(F(38), F(33) + bob, F(11f), F(7f), 0.28f);
            c.FillCircleShaded(F(42), F(29) + bob, F(kind == MonsterSpriteKind.Lion ? 12.5f : 9.5f), TibiaPixelCanvas.HueShiftHighlight(mane, 0.24f), mane, TibiaPixelCanvas.HueShiftShadow(mane, 0.34f), PixelMaterial.Fur);
        }

        // Cabeça feroz + orelhas pontudas + focinho + presas
        c.FillCircleShaded(F(46), F(26) + bob, F(8.5f), hi, mid, dark, PixelMaterial.Fur);
        c.FillEllipseShaded(F(53), F(29) + bob, F(5.5f), F(4.0f), hi, mid, dark, PixelMaterial.Fur);
        c.FillTriangleShaded(F(41), F(20) + bob, F(38), F(11) + bob, F(46), F(18) + bob, hi, mid, dark, PixelMaterial.Fur);
        c.FillTriangleShaded(F(47), F(19) + bob, F(49), F(11) + bob, F(52), F(20) + bob, Color.White, hi, mid, PixelMaterial.Fur);
        c.FillCircle(F(48), F(24) + bob, F(2.0f), eye);
        c.SetPixel(S(49), S(24) + bob, new Color(20, 12, 16));
        c.FillCircle(F(57), F(28) + bob, F(1.8f), new Color(30, 20, 26));
        c.SetPixel(S(54), S(32) + bob, Color.White);
        c.SetPixel(S(56), S(32) + bob, Color.White);
    }

    private static void PaintDetailedSpider(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        float F(float v) => v * s;
        var (hi, mid, dark, mark) = kind switch
        {
            MonsterSpriteKind.SpiderLava => (new Color(255, 138, 52), new Color(172, 46, 22), new Color(84, 20, 14), new Color(255, 228, 76)),
            MonsterSpriteKind.SpiderIce => (new Color(216, 248, 255), new Color(96, 178, 224), new Color(42, 86, 134), new Color(156, 252, 255)),
            _ => (new Color(128, 96, 152), new Color(68, 46, 86), new Color(32, 20, 44), new Color(236, 48, 72))
        };

        // 8 patas quitinosas afuniladas com articulação em 2 segmentos
        for (var leg = 0; leg < 4; leg++)
        {
            var sway = ((f + leg) % 2 == 0) ? -3f : 3f;
            var ky = 22f + leg * 8f;
            var footY = 16f + leg * 11f + sway;
            c.FillTaperedCapsule(F(26), F(ky), F(14), F(ky - 4 + sway * 0.5f), F(2.2f), F(1.6f), hi, mid, dark, PixelMaterial.Scale);
            c.FillTaperedCapsule(F(14), F(ky - 4 + sway * 0.5f), F(5), F(footY), F(1.7f), F(1.0f), mid, dark, new Color(20, 14, 24), PixelMaterial.Scale);
            c.FillTaperedCapsule(F(38), F(ky), F(50), F(ky - 4 - sway * 0.5f), F(2.2f), F(1.6f), hi, mid, dark, PixelMaterial.Scale);
            c.FillTaperedCapsule(F(50), F(ky - 4 - sway * 0.5f), F(59), F(footY), F(1.7f), F(1.0f), mid, dark, new Color(20, 14, 24), PixelMaterial.Scale);
        }

        // Abdômen quitinoso com padrão de ampulheta
        c.FillEllipseShaded(F(32), F(24), F(13f), F(12.5f), hi, mid, dark, PixelMaterial.Scale);
        c.FillTriangle(F(28), F(19), F(36), F(19), F(32), F(25), mark);
        c.FillTriangle(F(28), F(30), F(36), F(30), F(32), F(24), mark);

        // Cefalotórax + 6 olhos brilhantes + quelíceras
        c.ApplyCastShadowEllipse(F(32), F(35), F(8.5f), F(3.5f), 0.34f);
        c.FillCircleShaded(F(32), F(40), F(8.5f), hi, mid, dark, PixelMaterial.Scale);
        c.FillCircle(F(28), F(43), F(1.8f), mark);
        c.FillCircle(F(32), F(44), F(2.1f), mark);
        c.FillCircle(F(36), F(43), F(1.8f), mark);
        c.FillCircle(F(26), F(40), F(1.3f), Color.White);
        c.FillCircle(F(38), F(40), F(1.3f), Color.White);
        c.FillTaperedCapsule(F(28), F(47), F(26), F(54), F(1.6f), F(0.8f), Color.White, new Color(224, 232, 206), dark, PixelMaterial.Bone);
        c.FillTaperedCapsule(F(36), F(47), F(38), F(54), F(1.6f), F(0.8f), Color.White, new Color(224, 232, 206), dark, PixelMaterial.Bone);
    }

    private static void PaintDetailedWinged(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, int wingY, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, wingCol, glow, mat) = kind switch
        {
            MonsterSpriteKind.Dragon => (new Color(246, 102, 58), new Color(188, 42, 30), new Color(102, 16, 18), new Color(216, 86, 38), new Color(255, 226, 78), PixelMaterial.Scale),
            MonsterSpriteKind.Phoenix => (new Color(255, 242, 128), new Color(252, 134, 34), new Color(182, 38, 18), new Color(255, 198, 56), Color.White, PixelMaterial.Fur),
            MonsterSpriteKind.Demon => (new Color(234, 62, 74), new Color(158, 22, 36), new Color(76, 10, 20), new Color(98, 20, 34), new Color(255, 228, 72), PixelMaterial.Leather),
            MonsterSpriteKind.Gargoyle => (new Color(184, 186, 204), new Color(122, 126, 146), new Color(68, 70, 88), new Color(96, 100, 118), new Color(166, 112, 255), PixelMaterial.Stone),
            _ => (new Color(138, 96, 152), new Color(82, 50, 98), new Color(42, 22, 56), new Color(104, 62, 126), new Color(255, 78, 98), PixelMaterial.Fur)
        };

        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var wingHi = TibiaPixelCanvas.HueShiftHighlight(wingCol, 0.24f);
        var wingDk = TibiaPixelCanvas.HueShiftShadow(wingCol, 0.36f);

        // Cauda serrilhada do dragão/demônio atrás
        if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Demon)
        {
            c.FillTaperedCapsule(F(34), F(48) + bob, F(54), F(55) + bob, F(3.6f), F(1.8f), hi, mid, dark, mat);
            c.FillTriangleShaded(F(53), F(51) + bob, F(61), F(55) + bob, F(53), F(59) + bob, Color.White, glow, dark, PixelMaterial.Gold);
        }

        // Asas enormes detalhadas com membranas sombreadas e nervuras
        c.FillTriangleShaded(F(28), F(30) + bob, F(3), F(15) + wingY, F(9), F(41) + bob, wingHi, wingCol, wingDk, PixelMaterial.Leather);
        c.FillTriangleShaded(F(28), F(30) + bob, F(9), F(41) + bob, F(21), F(38) + bob, wingCol, wingDk, dark, PixelMaterial.Leather);
        c.FillTaperedCapsule(F(28), F(29) + bob, F(4), F(16) + wingY, F(2.4f), F(1.2f), hi, mid, dark, mat);
        c.DrawLine(S(24), S(31) + bob, S(8), S(33) + wingY / 2, dark, S(2));

        c.FillTriangleShaded(F(36), F(30) + bob, F(61), F(15) + wingY, F(55), F(41) + bob, wingHi, wingCol, wingDk, PixelMaterial.Leather);
        c.FillTriangleShaded(F(36), F(30) + bob, F(55), F(41) + bob, F(43), F(38) + bob, wingCol, wingDk, dark, PixelMaterial.Leather);
        c.FillTaperedCapsule(F(36), F(29) + bob, F(60), F(16) + wingY, F(2.4f), F(1.2f), hi, mid, dark, mat);
        c.DrawLine(S(40), S(31) + bob, S(56), S(33) + wingY / 2, dark, S(2));

        // Corpo musculoso com escamas/placas ventrais
        c.FillEllipseShaded(F(32), F(38) + bob, F(12.5f), F(15.5f), hi, mid, dark, mat);
        for (var py = 32; py <= 46; py += 4)
        {
            c.FillRect(S(27), S(py) + bob, S(10), S(2), kind == MonsterSpriteKind.Dragon ? new Color(246, 206, 112) : dark);
        }

        // Pernas & Garras poderosas
        c.FillTaperedCapsule(F(24), F(46) + bob, F(20), F(58), F(4.0f), F(2.8f), hi, mid, dark, mat);
        c.FillTaperedCapsule(F(40), F(46) + bob, F(44), F(58), F(4.0f), F(2.8f), hi, mid, dark, mat);

        // Pescoço & Cabeça imponente com sombra projetada e chifres curvos
        c.ApplyCastShadowEllipse(F(32), F(26) + bob, F(8.5f), F(3.2f), 0.34f);
        c.FillTaperedCapsule(F(32), F(27) + bob, F(32), F(17) + bob, F(6.8f), F(5.6f), hi, mid, dark, mat);
        c.FillCircleShaded(F(32), F(17) + bob, F(8.8f), hi, mid, dark, mat);

        if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Demon or MonsterSpriteKind.Gargoyle)
        {
            c.FillTaperedCapsule(F(26), F(12) + bob, F(16), F(3) + bob, F(2.6f), F(1.0f), new Color(248, 236, 192), new Color(188, 166, 122), new Color(102, 86, 62), PixelMaterial.Bone);
            c.FillTaperedCapsule(F(38), F(12) + bob, F(48), F(3) + bob, F(2.6f), F(1.0f), new Color(248, 236, 192), new Color(188, 166, 122), new Color(102, 86, 62), PixelMaterial.Bone);
        }

        c.FillCircle(F(28), F(16) + bob, F(2.2f), glow);
        c.FillCircle(F(36), F(16) + bob, F(2.2f), glow);
        c.FillRect(S(27), S(21) + bob, S(10), S(3), new Color(46, 10, 14));
        c.SetPixel(S(28), S(22) + bob, Color.White);
        c.SetPixel(S(35), S(22) + bob, Color.White);

        // Grande Espada Infernal do Demônio
        if (kind == MonsterSpriteKind.Demon)
        {
            c.DrawMetallicBlade(F(46), F(40) + bob, F(60), F(10) + bob, F(2.8f), new Color(255, 134, 42), glow);
        }
    }

    private static void PaintDetailedHydraOrSerpent(TibiaPixelCanvas c, bool isHydra, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var hi = isHydra ? new Color(112, 236, 128) : new Color(148, 246, 98);
        var mid = isHydra ? new Color(44, 152, 66) : new Color(62, 172, 52);
        var dark = isHydra ? new Color(20, 82, 36) : new Color(28, 96, 28);
        var belly = new Color(228, 224, 136);

        // Corpo enroscado com textura de escamas (Scale)
        c.FillEllipseShaded(F(32), F(47), F(21), F(11), hi, mid, dark, PixelMaterial.Scale);
        c.ApplyCastShadowEllipse(F(32), F(44), F(16), F(5), 0.30f);
        c.FillEllipseShaded(F(32), F(42), F(15), F(8), hi, mid, dark, PixelMaterial.Scale);
        c.FillEllipse(F(32), F(49), F(14), F(4.5f), belly);

        var heads = isHydra ? 3 : 1;
        for (var h = 0; h < heads; h++)
        {
            var sway = MathF.Sin((f * MathF.PI * 0.5f) + h * 1.4f) * 3.5f;
            var hx = isHydra ? (16f + h * 16f + sway) : (32f + sway);
            var hy = isHydra ? (15f + (h == 1 ? -4f : 3f)) : 16f;
            c.FillTaperedCapsule(F(32 + (h - 1) * 5), F(40), F(hx), F(hy + 4), F(4.8f), F(3.8f), hi, mid, dark, PixelMaterial.Scale);
            c.FillCircleShaded(F(hx), F(hy), F(6.8f), hi, mid, dark, PixelMaterial.Scale);
            c.FillTriangleShaded(F(hx), F(hy - 9), F(hx - 3), F(hy - 5), F(hx + 3), F(hy - 5), Color.White, new Color(246, 198, 62), dark, PixelMaterial.Gold);
            c.FillCircle(F(hx - 2.5f), F(hy - 1), F(1.8f), new Color(255, 226, 52));
            c.FillCircle(F(hx + 2.5f), F(hy - 1), F(1.8f), new Color(255, 226, 52));
            c.DrawLine(S(hx), S(hy + 5), S(hx), S(hy + 10), new Color(248, 52, 72), S(2));
        }
    }

    private static void PaintDetailedGiant(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, accent, mat) = kind switch
        {
            MonsterSpriteKind.Yeti => (new Color(244, 250, 255), new Color(176, 206, 232), new Color(96, 128, 166), new Color(92, 232, 255), PixelMaterial.Fur),
            MonsterSpriteKind.Ent => (new Color(148, 108, 66), new Color(96, 66, 38), new Color(54, 34, 20), new Color(78, 196, 72), PixelMaterial.Wood),
            _ => (new Color(184, 178, 168), new Color(122, 116, 108), new Color(66, 62, 58), new Color(255, 194, 62), PixelMaterial.Stone)
        };

        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var arm = S(f == 1 ? -4f : (f == 3 ? 4f : 0f));

        c.FillRectShaded(S(18), S(44) + bob / 2, S(12), S(16), hi, mid, dark, ditherSeed: 5, material: mat);
        c.FillRectShaded(S(34), S(44) - bob / 2, S(12), S(16), hi, mid, dark, ditherSeed: 6, material: mat);

        c.FillEllipseShaded(F(32), F(33) + bob, F(18.5f), F(16.5f), hi, mid, dark, mat);
        if (kind == MonsterSpriteKind.Golem)
        {
            c.FillCircle(F(32), F(33) + bob, F(5.8f), new Color(accent.R, accent.G, accent.B, (byte)110));
            c.FillCircleShaded(F(32), F(33) + bob, F(3.4f), Color.White, accent, dark, PixelMaterial.Crystal);
            c.DrawLine(S(24), S(28) + bob, S(30), S(32) + bob, accent, S(2));
            c.DrawLine(S(40), S(36) + bob, S(34), S(34) + bob, accent, S(2));
        }

        c.FillTaperedCapsule(F(14), F(26) + bob, F(9), F(45) + arm, F(6.4f), F(5.6f), hi, mid, dark, mat);
        c.FillTaperedCapsule(F(50), F(26) + bob, F(55), F(45) - arm, F(6.4f), F(5.6f), hi, mid, dark, mat);

        c.ApplyCastShadowEllipse(F(32), F(24) + bob, F(9.5f), F(3.5f), 0.34f);
        c.FillCircleShaded(F(32), F(17) + bob, F(9.2f), hi, mid, dark, mat);
        if (kind == MonsterSpriteKind.Ent)
        {
            c.FillLeafCluster(F(32), F(9) + bob, F(18.5f), F(9.0f), TibiaPixelCanvas.HueShiftHighlight(accent, 0.30f), accent, TibiaPixelCanvas.HueShiftShadow(accent, 0.34f), seed: 407 + f);
        }
        else if (kind == MonsterSpriteKind.Yeti)
        {
            c.FillTriangle(F(25), F(22) + bob, F(22), F(16) + bob, F(28), F(20) + bob, Color.White);
            c.FillTriangle(F(39), F(22) + bob, F(42), F(16) + bob, F(36), F(20) + bob, Color.White);
        }

        c.FillCircle(F(28), F(16) + bob, F(2.2f), accent);
        c.FillCircle(F(36), F(16) + bob, F(2.2f), accent);
    }

    private static void PaintDetailedMystic(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, eye, mat) = kind switch
        {
            MonsterSpriteKind.Vampire => (new Color(142, 42, 68), new Color(78, 22, 42), new Color(34, 12, 24), new Color(255, 52, 72), PixelMaterial.Cloth),
            MonsterSpriteKind.Elemental => (new Color(188, 250, 255), new Color(76, 204, 248), new Color(34, 102, 186), Color.White, PixelMaterial.Crystal),
            MonsterSpriteKind.Cosmic => (new Color(224, 128, 255), new Color(118, 36, 198), new Color(46, 12, 92), new Color(118, 252, 255), PixelMaterial.Crystal),
            MonsterSpriteKind.FireBeast => (new Color(255, 236, 112), new Color(248, 104, 28), new Color(152, 28, 14), Color.White, PixelMaterial.Energy),
            _ => (new Color(204, 188, 255), new Color(122, 96, 196), new Color(56, 38, 108), new Color(148, 255, 198), PixelMaterial.Cloth)
        };

        var hover = S(MathF.Sin(f * MathF.PI * 0.5f) * 3.5f);

        c.FillCircle(F(32), F(32) + hover, F(22f), new Color(mid.R, mid.G, mid.B, (byte)52));
        c.FillTriangleShaded(F(32), F(12) + hover, F(12), F(56) + hover, F(52), F(56) + hover, mid, dark, TibiaPixelCanvas.HueShiftShadow(dark, 0.35f), mat);
        c.FillEllipseShaded(F(32), F(34) + hover, F(13.5f), F(18.5f), hi, mid, dark, mat);

        if (kind == MonsterSpriteKind.Vampire)
        {
            c.FillTriangleShaded(F(22), F(24) + hover, F(14), F(11) + hover, F(28), F(18) + hover, new Color(236, 68, 86), new Color(196, 28, 48), dark, PixelMaterial.Cloth);
            c.FillTriangleShaded(F(42), F(24) + hover, F(50), F(11) + hover, F(36), F(18) + hover, new Color(236, 68, 86), new Color(196, 28, 48), dark, PixelMaterial.Cloth);
            c.FillCircleShaded(F(32), F(18) + hover, F(8.2f), new Color(238, 232, 242), new Color(206, 198, 214), new Color(156, 148, 168), PixelMaterial.Skin);
        }
        else
        {
            c.FillCircleShaded(F(32), F(18) + hover, F(8.8f), hi, mid, dark, mat);
        }

        c.FillCircle(F(28), F(18) + hover, F(2.4f), eye);
        c.FillCircle(F(36), F(18) + hover, F(2.4f), eye);

        var orbAngle = f * MathF.PI * 0.5f;
        var ox1 = 32f + MathF.Cos(orbAngle) * 20f;
        var oy1 = 30f + MathF.Sin(orbAngle) * 10f;
        var ox2 = 32f - MathF.Cos(orbAngle) * 20f;
        var oy2 = 30f - MathF.Sin(orbAngle) * 10f;
        c.FillCircleShaded(F(ox1), F(oy1), F(3.5f), Color.White, eye, mid, PixelMaterial.Crystal);
        c.FillCircleShaded(F(ox2), F(oy2), F(3.5f), Color.White, hi, mid, PixelMaterial.Crystal);
    }

    private static void PaintDetailedNature(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        float F(float v) => v * s;
        var bob = F((f == 1 || f == 3) ? -2f : 0f);
        if (kind == MonsterSpriteKind.Mushroom)
        {
            c.FillEllipseShaded(F(32), F(45) + bob / 2, F(8.5f), F(12.5f), new Color(248, 236, 208), new Color(214, 194, 158), new Color(156, 134, 102), PixelMaterial.Skin);
            c.ApplyCastShadowEllipse(F(32), F(36) + bob / 2, F(9.0f), F(3.5f), 0.38f);
            c.FillEllipseShaded(F(32), F(26) + bob, F(20.5f), F(12.5f), new Color(232, 118, 252), new Color(162, 56, 204), new Color(92, 24, 128), PixelMaterial.Cloth);
            c.FillCircleShaded(F(22), F(22) + bob, F(3.5f), Color.White, new Color(252, 240, 255), new Color(212, 194, 224), PixelMaterial.Cloth);
            c.FillCircleShaded(F(38), F(20) + bob, F(3.0f), Color.White, new Color(252, 240, 255), new Color(212, 194, 224), PixelMaterial.Cloth);
            c.FillCircleShaded(F(32), F(27) + bob, F(2.5f), Color.White, new Color(252, 240, 255), new Color(212, 194, 224), PixelMaterial.Cloth);
            c.FillCircle(F(28), F(42), F(2.0f), new Color(26, 22, 28));
            c.FillCircle(F(36), F(42), F(2.0f), new Color(26, 22, 28));
        }
        else if (kind == MonsterSpriteKind.Plant)
        {
            c.FillTaperedCapsule(F(32), F(58), F(32), F(30) + bob, F(5.2f), F(4.0f), new Color(96, 212, 82), new Color(48, 148, 48), new Color(24, 84, 28), PixelMaterial.Cloth);
            c.FillEllipseShaded(F(17), F(44), F(11f), F(4.5f), new Color(108, 224, 88), new Color(54, 158, 52), new Color(26, 86, 28), PixelMaterial.Cloth);
            c.FillEllipseShaded(F(47), F(44), F(11f), F(4.5f), new Color(108, 224, 88), new Color(54, 158, 52), new Color(26, 86, 28), PixelMaterial.Cloth);
            c.FillCircleShaded(F(32), F(22) + bob, F(13.5f), new Color(252, 92, 122), new Color(196, 36, 66), new Color(112, 16, 36), PixelMaterial.Cloth);
            var jawOpen = (f % 2 == 0) ? 4.5f : 7.5f;
            c.FillEllipse(F(32), F(22) + bob, F(10f), F(jawOpen), new Color(56, 12, 22));
            for (var tx = 25; tx <= 39; tx += 3)
            {
                c.FillCircle(F(tx), F(22 - jawOpen + 1.5f) + bob, F(1.4f), Color.White);
                c.FillCircle(F(tx), F(22 + jawOpen - 1.5f) + bob, F(1.4f), Color.White);
            }
        }
        else
        {
            var hop = F(f == 1 ? -4f : (f == 3 ? -2f : 0f));
            c.FillEllipseShaded(F(30), F(40) + hop, F(14f), F(10f), new Color(236, 206, 166), new Color(188, 148, 106), new Color(128, 92, 58), PixelMaterial.Fur);
            c.FillCircleShaded(F(44), F(30) + hop, F(8f), new Color(244, 218, 182), new Color(196, 158, 118), new Color(134, 98, 64), PixelMaterial.Fur);
            c.FillEllipseShaded(F(42), F(19) + hop, F(2.5f), F(6.5f), new Color(244, 218, 182), new Color(224, 186, 144), new Color(134, 98, 64), PixelMaterial.Fur);
            c.FillEllipseShaded(F(47), F(19) + hop, F(2.5f), F(6.5f), new Color(244, 218, 182), new Color(224, 186, 144), new Color(134, 98, 64), PixelMaterial.Fur);
            c.FillCircle(F(47), F(29) + hop, F(1.8f), new Color(24, 20, 22));
            c.FillCircleShaded(F(16), F(38) + hop, F(4f), Color.White, new Color(236, 232, 226), new Color(176, 170, 164), PixelMaterial.Fur);
        }
    }

    private static void PaintDetailedBoss(TibiaPixelCanvas c, bool isRaidBoss, int f, int wingY, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var hi = isRaidBoss ? new Color(255, 86, 138) : new Color(255, 198, 76);
        var mid = isRaidBoss ? new Color(158, 22, 68) : new Color(172, 64, 34);
        var dark = isRaidBoss ? new Color(68, 8, 36) : new Color(82, 22, 16);
        var aura = isRaidBoss ? new Color(216, 78, 255) : new Color(255, 228, 82);
        var bob = S((f == 1 || f == 3) ? -2f : 0f);

        c.DrawRing(F(32), F(55), F(27 + (f % 2)), F(24 + (f % 2)), new Color(aura.R, aura.G, aura.B, (byte)165));
        c.FillCircle(F(32), F(34) + bob, F(25f), new Color(aura.R, aura.G, aura.B, (byte)45));

        // Asas / Manto colossal com sombreamento direcional
        c.FillTriangleShaded(F(28), F(28) + bob, F(2), F(8) + wingY, F(7), F(45) + bob, hi, mid, dark, PixelMaterial.Leather);
        c.FillTriangleShaded(F(36), F(28) + bob, F(62), F(8) + wingY, F(57), F(45) + bob, hi, mid, dark, PixelMaterial.Leather);
        c.FillTaperedCapsule(F(28), F(28) + bob, F(3), F(9) + wingY, F(2.8f), F(1.4f), Color.White, hi, dark, PixelMaterial.Metal);
        c.FillTaperedCapsule(F(36), F(28) + bob, F(61), F(9) + wingY, F(2.8f), F(1.4f), Color.White, hi, dark, PixelMaterial.Metal);

        // Armadura soberana metálica + ombreiras com espinhos + núcleo cristalino
        c.FillTaperedTorso(S(32), S(25) + bob, S(13), S(10), S(26), hi, mid, dark, PixelMaterial.Metal);
        c.ApplyCastShadowEllipse(F(18), F(31) + bob, F(8f), F(3.5f), 0.34f);
        c.ApplyCastShadowEllipse(F(46), F(31) + bob, F(8f), F(3.5f), 0.34f);
        c.FillEllipseShaded(F(18), F(28) + bob, F(8.2f), F(6.0f), hi, mid, dark, PixelMaterial.Metal);
        c.FillEllipseShaded(F(46), F(28) + bob, F(8.2f), F(6.0f), hi, mid, dark, PixelMaterial.Metal);
        c.FillCircle(F(32), F(37) + bob, F(5.8f), new Color(aura.R, aura.G, aura.B, (byte)115));
        c.FillCircleShaded(F(32), F(37) + bob, F(3.8f), Color.White, aura, dark, PixelMaterial.Crystal);

        // Cabeça coroada com chifres soberanos
        c.ApplyCastShadowEllipse(F(32), F(24) + bob, F(8.5f), F(3.0f), 0.36f);
        c.FillCircleShaded(F(32), F(16) + bob, F(9.2f), hi, mid, dark, PixelMaterial.Metal);
        c.FillTaperedCapsule(F(23), F(10) + bob, F(15), F(2) + bob, F(2.4f), F(1.0f), Color.White, aura, dark, PixelMaterial.Gold);
        c.FillTaperedCapsule(F(41), F(10) + bob, F(49), F(2) + bob, F(2.4f), F(1.0f), Color.White, aura, dark, PixelMaterial.Gold);
        c.FillTriangleShaded(F(28), F(9) + bob, F(32), F(2) + bob, F(36), F(9) + bob, Color.White, aura, dark, PixelMaterial.Gold);
        c.FillCircle(F(28), F(16) + bob, F(2.4f), Color.White);
        c.FillCircle(F(36), F(16) + bob, F(2.4f), Color.White);

        // Grande Espada / Cetro colossal flamejante esculpido
        c.DrawMetallicBlade(F(49), F(42) + bob, F(61), F(6) + bob, F(3.2f), aura, Color.White);
        c.DrawLine(S(44), S(39) + bob, S(55), S(42) + bob, hi, S(3));

        c.RefinePixelArtInRect(1, 1, c.Width - 2, c.Height - 2, applyInternalAA: true);
        c.AddSelectiveOutlineInRect(1, 1, c.Width - 2, c.Height - 2, new Color(16, 8, 22));
    }

    public void Dispose()
    {
        HeroesTexture.Dispose();
        HeroesNorthTexture.Dispose();
        HeroesSideTexture.Dispose();
        HeroesWestTexture.Dispose();
        NpcsTexture.Dispose();
        NpcsNorthTexture.Dispose();
        NpcsSideTexture.Dispose();
        NpcsWestTexture.Dispose();
        MonstersTexture.Dispose();
        MonstersNorthTexture.Dispose();
        MonstersSideTexture.Dispose();
        MonstersWestTexture.Dispose();
        LargeMonstersTexture.Dispose();
        LargeMonstersNorthTexture.Dispose();
        LargeMonstersSideTexture.Dispose();
        LargeMonstersWestTexture.Dispose();
    }
}
