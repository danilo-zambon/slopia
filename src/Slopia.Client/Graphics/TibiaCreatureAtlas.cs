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
    public Texture2D NpcsTexture { get; }
    public Texture2D NpcsNorthTexture { get; }
    public Texture2D NpcsSideTexture { get; }
    public Texture2D MonstersTexture { get; }
    public Texture2D MonstersNorthTexture { get; }
    public Texture2D MonstersSideTexture { get; }
    public Texture2D LargeMonstersTexture { get; }
    public Texture2D LargeMonstersNorthTexture { get; }
    public Texture2D LargeMonstersSideTexture { get; }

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
        HeroesTexture = BuildHeroesAtlas().ToTexture2D(device);
        HeroesNorthTexture = BuildHeroesDirectionalAtlas(FacingDirection.North).ToTexture2D(device);
        HeroesSideTexture = BuildHeroesDirectionalAtlas(FacingDirection.East).ToTexture2D(device);
        NpcsTexture = BuildNpcsAtlas().ToTexture2D(device);
        NpcsNorthTexture = BuildNpcsDirectionalAtlas(FacingDirection.North).ToTexture2D(device);
        NpcsSideTexture = BuildNpcsDirectionalAtlas(FacingDirection.East).ToTexture2D(device);
        MonstersTexture = BuildMonstersAtlas().ToTexture2D(device);
        MonstersNorthTexture = BuildMonstersDirectionalAtlas(FacingDirection.North).ToTexture2D(device);
        MonstersSideTexture = BuildMonstersDirectionalAtlas(FacingDirection.East).ToTexture2D(device);
        LargeMonstersTexture = BuildLargeMonstersAtlas().ToTexture2D(device);
        LargeMonstersNorthTexture = BuildLargeMonstersDirectionalAtlas(FacingDirection.North).ToTexture2D(device);
        LargeMonstersSideTexture = BuildLargeMonstersDirectionalAtlas(FacingDirection.East).ToTexture2D(device);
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
        if (n.Contains("dragao") || n.Contains("dragão") || n.Contains("wyvern") || n.Contains("serpe") || glyph == 'Q') return MonsterSpriteKind.Dragon;
        if (n.Contains("fenix") || n.Contains("fênix")) return MonsterSpriteKind.Phoenix;
        if (n.Contains("demonio") || n.Contains("demônio") || n.Contains("diabo") || n.Contains("lorde") || glyph == 'M') return MonsterSpriteKind.Demon;
        if (n.Contains("hidra") || glyph == 'H') return MonsterSpriteKind.Hydra;
        if (n.Contains("serpente") || n.Contains("cobra") || n.Contains("basilisco") || n.Contains("naja") || n.Contains("sanguessuga")) return MonsterSpriteKind.Serpent;
        if (n.Contains("aranha") || n.Contains("tarantula") || glyph == 'a')
        {
            if (n.Contains("lava") || n.Contains("fogo") || n.Contains("magma")) return MonsterSpriteKind.SpiderLava;
            if (n.Contains("gelo") || n.Contains("geada")) return MonsterSpriteKind.SpiderIce;
            return MonsterSpriteKind.Spider;
        }
        if (n.Contains("lobo") || n.Contains("cão") || n.Contains("warg") || glyph == 'w')
            return n.Contains("gelo") || n.Contains("geada") || n.Contains("neve") ? MonsterSpriteKind.WolfFrost : MonsterSpriteKind.Wolf;
        if (n.Contains("leao") || n.Contains("leão") || n.Contains("tigre") || n.Contains("pantera") || n.Contains("jaguar") || n.Contains("hiena") || n.Contains("urso")) return MonsterSpriteKind.Lion;
        if (n.Contains("kitsune") || n.Contains("raposa")) return MonsterSpriteKind.Kitsune;
        if (n.Contains("vampiro") || n.Contains("nosferatu")) return MonsterSpriteKind.Vampire;
        if (n.Contains("morcego") || n.Contains("coruja") || n.Contains("vaga-lume")) return MonsterSpriteKind.Bat;
        if (n.Contains("esqueleto") || n.Contains("lich") || n.Contains("ceifador") || n.Contains("zumbi") || n.Contains("mumia") || glyph == 'k') return MonsterSpriteKind.Skeleton;
        if (n.Contains("gargula") || n.Contains("gárgula")) return MonsterSpriteKind.Gargoyle;
        if (n.Contains("samurai") || n.Contains("ronin")) return MonsterSpriteKind.Samurai;
        if (n.Contains("cavaleiro") || n.Contains("guarda") || n.Contains("soldado") || n.Contains("jarl") || n.Contains("comandante") || n.Contains("valquiria") || glyph == 'D') return MonsterSpriteKind.Knight;
        if (n.Contains("saqueador") || n.Contains("bandido") || n.Contains("corsario") || n.Contains("mercenario") || n.Contains("renegado") || glyph == 'B' || glyph == 'r') return MonsterSpriteKind.Bandit;
        if (n.Contains("yeti") || n.Contains("wendigo") || n.Contains("mamute") || glyph == 'Y') return MonsterSpriteKind.Yeti;
        if (n.Contains("golem") || n.Contains("troll") || n.Contains("colosso") || n.Contains("bruto") || n.Contains("elefante") || glyph == 'O') return MonsterSpriteKind.Golem;
        if (n.Contains("cogumelo") || n.Contains("esporo") || n.Contains("micelio") || n.Contains("miconide")) return MonsterSpriteKind.Mushroom;
        if (n.Contains("planta") || n.Contains("flor") || n.Contains("cipo") || n.Contains("carnivora")) return MonsterSpriteKind.Plant;
        if (n.Contains("ent") || n.Contains("arvore") || n.Contains("árvore") || n.Contains("tronco") || glyph == 'E') return MonsterSpriteKind.Ent;
        if (n.Contains("elemental") || n.Contains("automato") || n.Contains("sentinela") || n.Contains("arquimago") || glyph == 'L' || glyph == 'R' || glyph == 'W') return MonsterSpriteKind.Elemental;
        if (n.Contains("espectro") || n.Contains("fantasma") || n.Contains("alma") || n.Contains("sombra") || n.Contains("cultista") || n.Contains("espirito") || glyph == 'S') return MonsterSpriteKind.Specter;
        if (n.Contains("vazio") || n.Contains("abismo") || n.Contains("cosmico") || n.Contains("devorador") || glyph == 'Z') return MonsterSpriteKind.Cosmic;
        if (n.Contains("fogo") || n.Contains("magma") || n.Contains("salamandra") || n.Contains("cinzas") || n.Contains("escorpiao")) return MonsterSpriteKind.FireBeast;
        if (n.Contains("coelho") || n.Contains("cervo") || n.Contains("ovelha") || n.Contains("javali") || n.Contains("tatu") || n.Contains("esquilo") || n.Contains("tartaruga") || n.Contains("sapo")) return MonsterSpriteKind.Peaceful;
        if (n.Contains("chefe") || n.Contains("rei ") || n.Contains("soberano") || n.Contains("arquivista") || n.Contains("titã") || glyph == 'G' || glyph == 'K')
            return MonsterSpriteKind.DungeonBoss;

        return MonsterSpriteKind.Goblin;
    }

    // =========================================================================
    // 1. HEROIS (64×64 × 4 QUADROS — DETALHAMENTO COMPLETO ESTILO TIBIA)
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

    private static void PaintDetailedHero64(TibiaPixelCanvas c, HeroOutfitKind outfit, int f)
    {
        var bob = (f == 1 || f == 3) ? -2 : 0;
        var lLeg = f == 1 ? -4 : (f == 3 ? 2 : 0);
        var rLeg = f == 3 ? -4 : (f == 1 ? 2 : 0);
        var armSwing = f == 1 ? -3 : (f == 3 ? 3 : 0);
        var capeSway = f == 1 ? -2 : (f == 3 ? 2 : 0);

        var (aLit, aMid, aDark, cape, accent, trim, hair) = outfit switch
        {
            HeroOutfitKind.Paladin => (new Color(255, 232, 134), new Color(216, 174, 62), new Color(132, 96, 26), new Color(240, 246, 255), new Color(98, 224, 255), new Color(252, 212, 82), new Color(242, 212, 118)),
            HeroOutfitKind.Mage => (new Color(108, 148, 244), new Color(56, 84, 186), new Color(28, 44, 116), new Color(152, 52, 212), new Color(254, 218, 86), new Color(128, 236, 255), new Color(224, 230, 242)),
            HeroOutfitKind.Ranger => (new Color(112, 184, 86), new Color(62, 124, 52), new Color(34, 72, 28), new Color(124, 82, 44), new Color(230, 188, 92), new Color(168, 122, 68), new Color(96, 62, 34)),
            HeroOutfitKind.Rogue => (new Color(104, 108, 128), new Color(58, 62, 78), new Color(30, 32, 44), new Color(188, 34, 48), new Color(228, 236, 248), new Color(236, 182, 68), new Color(38, 38, 48)),
            HeroOutfitKind.Samurai => (new Color(226, 58, 66), new Color(162, 30, 40), new Color(94, 14, 24), new Color(34, 38, 54), new Color(254, 212, 82), new Color(238, 244, 255), new Color(28, 28, 36)),
            HeroOutfitKind.Necromancer => (new Color(92, 64, 132), new Color(52, 32, 84), new Color(26, 14, 48), new Color(36, 22, 52), new Color(196, 98, 255), new Color(128, 252, 198), new Color(186, 178, 206)),
            HeroOutfitKind.Bard => (new Color(72, 208, 192), new Color(38, 148, 142), new Color(20, 88, 88), new Color(208, 54, 124), new Color(254, 222, 92), new Color(255, 134, 192), new Color(172, 104, 46)),
            HeroOutfitKind.Druid => (new Color(102, 192, 96), new Color(56, 132, 60), new Color(30, 78, 34), new Color(138, 92, 48), new Color(164, 252, 132), new Color(228, 194, 104), new Color(84, 132, 54)),
            HeroOutfitKind.Monk => (new Color(248, 146, 52), new Color(204, 92, 24), new Color(132, 50, 14), new Color(248, 212, 74), new Color(255, 242, 152), new Color(226, 46, 46), new Color(34, 26, 22)),
            _ => (new Color(208, 222, 240), new Color(138, 156, 182), new Color(76, 88, 112), new Color(196, 38, 48), new Color(250, 210, 76), new Color(242, 248, 255), new Color(102, 68, 38))
        };

        var skinLit = new Color(252, 216, 182);
        var skinMid = new Color(234, 186, 148);
        var skinDark = new Color(184, 132, 98);
        var leatherLit = new Color(134, 88, 52);
        var leatherMid = new Color(96, 62, 34);
        var leatherDark = new Color(58, 36, 18);
        var outline = new Color(18, 14, 20);

        // 1. Capa esvoaçante com dobras e barra dourada atrás do corpo
        var capeLit = TibiaPixelCanvas.AdjustBrightness(cape, 28);
        var capeDark = TibiaPixelCanvas.AdjustBrightness(cape, -34);
        c.FillTriangle(21, 25 + bob, 43, 25 + bob, 48 + capeSway, 55 + bob, capeDark);
        c.FillTriangle(21, 25 + bob, 43, 25 + bob, 16 + capeSway, 55 + bob, cape);
        c.FillRectShaded(19 + capeSway / 2, 26 + bob, 26, 26, capeLit, cape, capeDark, ditherSeed: 7);
        // Dobras verticais na capa
        c.DrawLine(25 + capeSway / 2, 29 + bob, 23 + capeSway, 52 + bob, capeDark, 2);
        c.DrawLine(37 + capeSway / 2, 29 + bob, 39 + capeSway, 52 + bob, capeDark, 2);
        // Barra decorativa na base da capa
        c.DrawLine(17 + capeSway, 53 + bob, 47 + capeSway, 53 + bob, accent, 2);

        // Aljava nas costas (Arqueiro)
        if (outfit == HeroOutfitKind.Ranger)
        {
            c.FillCapsuleShaded(17, 22 + bob, 24, 34 + bob, 3.2f, leatherLit, leatherMid, leatherDark);
            c.DrawLine(15, 16 + bob, 19, 22 + bob, new Color(242, 242, 230), 1);
            c.DrawLine(18, 15 + bob, 21, 22 + bob, new Color(230, 82, 72), 1);
        }

        // 2. Pernas articuladas, joelheiras e botas com sola e cano alto
        // Perna esquerda
        c.FillRectShaded(22, 43 + lLeg, 8, 12, aMid, aDark, TibiaPixelCanvas.AdjustBrightness(aDark, -18));
        c.FillRect(22, 46 + lLeg, 8, 3, aLit); // Joelheira
        c.FillRectShaded(20, 53 + lLeg, 10, 7, leatherLit, leatherMid, leatherDark);
        c.FillRect(19, 58 + lLeg, 11, 2, new Color(38, 24, 16)); // Sola
        c.FillRect(21, 53 + lLeg, 8, 2, accent); // Detalhe no cano da bota
        // Perna direita
        c.FillRectShaded(34, 43 + rLeg, 8, 12, aMid, aDark, TibiaPixelCanvas.AdjustBrightness(aDark, -18));
        c.FillRect(34, 46 + rLeg, 8, 3, aLit);
        c.FillRectShaded(34, 53 + rLeg, 10, 7, leatherLit, leatherMid, leatherDark);
        c.FillRect(34, 58 + rLeg, 11, 2, new Color(38, 24, 16));
        c.FillRect(35, 53 + rLeg, 8, 2, accent);

        // 3. Túnica / Couraça 3/4 com camadas, fivela dourada e ombreiras esculpidas
        var isRobe = outfit is HeroOutfitKind.Mage or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid;
        if (isRobe)
        {
            // Manto comprido com faixa central
            c.FillRectShaded(20, 27 + bob, 24, 24, aLit, aMid, aDark, ditherSeed: 19);
            c.FillRect(29, 28 + bob, 6, 23, accent);
            c.FillRect(30, 28 + bob, 4, 23, TibiaPixelCanvas.AdjustBrightness(aDark, -8));
            c.DrawLine(20, 50 + bob, 43, 50 + bob, accent, 2);
        }
        else
        {
            // Peitoral metálico / couro esculpido + saia de malha (tassets)
            c.FillRectShaded(21, 27 + bob, 22, 18, aLit, aMid, aDark, ditherSeed: 11);
            // Realce diagonal de armadura (estilo Tibia!)
            c.DrawLine(23, 29 + bob, 32, 34 + bob, TibiaPixelCanvas.AdjustBrightness(aLit, 26), 2);
            c.FillRect(22, 41 + bob, 9, 6, aDark);
            c.FillRect(33, 41 + bob, 9, 6, aDark);
            c.FillRect(23, 42 + bob, 7, 4, aMid);
            c.FillRect(34, 42 + bob, 7, 4, aMid);
            // Emblema no peito
            c.FillCircle(32, 34 + bob, 3.2f, accent);
            c.SetPixel(31, 33 + bob, Color.White);
        }

        // Cinto de couro com fivela dourada e bolsa lateral
        c.FillRectShaded(20, 40 + bob, 24, 4, leatherLit, leatherMid, leatherDark);
        c.FillRect(29, 39 + bob, 6, 5, accent);
        c.FillRect(31, 41 + bob, 2, 2, leatherDark);
        c.FillRect(21, 41 + bob, 4, 5, leatherLit); // Bolsa de poção

        // Braços & Manoplas
        c.FillCapsuleShaded(19, 30 + bob, 14, 39 + bob - armSwing / 2, 3.6f, aLit, aMid, aDark);
        c.FillCapsuleShaded(45, 30 + bob, 50, 39 + bob + armSwing / 2, 3.6f, aLit, aMid, aDark);
        c.FillCircleShaded(14, 40 + bob - armSwing / 2, 3.2f, skinLit, skinMid, skinDark);
        c.FillCircleShaded(50, 40 + bob + armSwing / 2, 3.2f, skinLit, skinMid, skinDark);

        // Ombreiras volumosas com rebites
        c.FillEllipseShaded(20, 29 + bob, 6.2f, 4.8f, aLit, aMid, aDark);
        c.FillEllipseShaded(44, 29 + bob, 6.2f, 4.8f, aLit, aMid, aDark);
        c.SetPixel(18, 28 + bob, trim);
        c.SetPixel(46, 28 + bob, trim);
        c.DrawLine(16, 32 + bob, 24, 32 + bob, accent, 1);
        c.DrawLine(40, 32 + bob, 48, 32 + bob, accent, 1);

        // 4. Pescoço, Cabeça & Expressão facial detalhada
        c.FillRect(29, 23 + bob, 6, 5, skinDark);
        c.FillCircleShaded(32, 18 + bob, 8.8f, skinLit, skinMid, skinDark);
        // Olhos expressivos com branco + pupila + sobrancelha
        var eyeCol = outfit == HeroOutfitKind.Necromancer ? new Color(204, 112, 255)
            : (outfit == HeroOutfitKind.Paladin ? new Color(68, 178, 248) : new Color(28, 34, 48));
        c.FillRect(27, 17 + bob, 3, 3, Color.White);
        c.FillRect(34, 17 + bob, 3, 3, Color.White);
        c.FillRect(28, 18 + bob, 2, 2, eyeCol);
        c.FillRect(35, 18 + bob, 2, 2, eyeCol);
        c.DrawLine(26, 15 + bob, 30, 16 + bob, TibiaPixelCanvas.AdjustBrightness(hair, -20));
        c.DrawLine(34, 16 + bob, 38, 15 + bob, TibiaPixelCanvas.AdjustBrightness(hair, -20));
        // Nariz e boca sutis
        c.SetPixel(32, 20 + bob, skinDark);
        c.DrawLine(30, 23 + bob, 34, 23 + bob, new Color(162, 102, 82));

        // Elmo / Chapéu / Capuz exclusivo da classe
        switch (outfit)
        {
            case HeroOutfitKind.Mage:
                // Chapéu pontudo curvo com aba larga, faixa estrelada e ponta dobrada!
                c.FillEllipseShaded(32, 13 + bob, 14.5f, 4.2f, aLit, aMid, aDark);
                c.FillTriangle(21, 12 + bob, 43, 12 + bob, 34, 1 + bob, aMid);
                c.FillTriangle(22, 12 + bob, 32, 12 + bob, 33, 2 + bob, aLit);
                c.FillTriangle(34, 1 + bob, 42, 6 + bob, 36, 7 + bob, aDark);
                c.FillRect(23, 11 + bob, 18, 2, accent);
                c.SetPixel(32, 11 + bob, Color.White);
                break;

            case HeroOutfitKind.Samurai:
                // Elmo Kabuto laqueado com protetores laterais e meia-lua dourada!
                c.FillEllipseShaded(32, 12 + bob, 10.5f, 6.2f, aLit, aMid, aDark);
                c.FillRect(21, 14 + bob, 4, 9, aDark);
                c.FillRect(39, 14 + bob, 4, 9, aDark);
                c.DrawLine(22, 6 + bob, 32, 11 + bob, accent, 3);
                c.DrawLine(42, 6 + bob, 32, 11 + bob, accent, 3);
                c.FillCircle(32, 10 + bob, 2.2f, Color.White);
                break;

            case HeroOutfitKind.Ranger or HeroOutfitKind.Rogue or HeroOutfitKind.Necromancer or HeroOutfitKind.Druid:
                // Capuz profundo sombreado com borda e máscara/chifres
                c.FillEllipseShaded(32, 14 + bob, 11f, 9.5f, aLit, aMid, aDark);
                c.FillEllipse(32, 18 + bob, 7.2f, 6.2f, outfit == HeroOutfitKind.Necromancer ? new Color(28, 16, 42) : skinMid);
                if (outfit == HeroOutfitKind.Rogue)
                {
                    // Máscara ninja/ladino cobrindo metade inferior do rosto!
                    c.FillRect(25, 20 + bob, 14, 5, aDark);
                    c.DrawLine(25, 20 + bob, 39, 20 + bob, accent);
                }
                c.FillRect(27, 17 + bob, 3, 2, outfit == HeroOutfitKind.Necromancer ? eyeCol : Color.White);
                c.FillRect(34, 17 + bob, 3, 2, outfit == HeroOutfitKind.Necromancer ? eyeCol : Color.White);
                c.SetPixel(28, 18 + bob, eyeCol);
                c.SetPixel(35, 18 + bob, eyeCol);
                if (outfit == HeroOutfitKind.Druid)
                {
                    // Galhada druídica com folhas verdes!
                    c.DrawLine(24, 9 + bob, 17, 2 + bob, leatherLit, 2);
                    c.DrawLine(20, 6 + bob, 15, 7 + bob, leatherMid, 2);
                    c.DrawLine(40, 9 + bob, 47, 2 + bob, leatherLit, 2);
                    c.DrawLine(44, 6 + bob, 49, 7 + bob, leatherMid, 2);
                    c.FillCircle(17, 2 + bob, 2.2f, accent);
                    c.FillCircle(47, 2 + bob, 2.2f, accent);
                }
                break;

            case HeroOutfitKind.Bard:
                c.FillEllipseShaded(32, 11 + bob, 11f, 5f, aLit, aMid, aDark);
                c.FillRect(23, 13 + bob, 18, 2, accent);
                // Pluma longa vibrante
                c.DrawLine(39, 10 + bob, 50, 2 + bob, trim, 3);
                c.DrawLine(42, 8 + bob, 51, 3 + bob, Color.White, 1);
                break;

            case HeroOutfitKind.Monk:
                // Cabelo espetado dinâmico + faixa vermelha com pontas voando!
                c.FillTriangle(23, 14 + bob, 31, 12 + bob, 26, 4 + bob, hair);
                c.FillTriangle(28, 12 + bob, 36, 12 + bob, 32, 2 + bob, hair);
                c.FillTriangle(33, 12 + bob, 41, 14 + bob, 38, 4 + bob, hair);
                c.FillRect(23, 13 + bob, 18, 3, trim);
                c.DrawLine(41, 14 + bob, 49 + capeSway, 17 + bob, trim, 2);
                c.DrawLine(41, 15 + bob, 47 + capeSway, 21 + bob, trim, 2);
                break;

            default:
                // Elmo de Cavaleiro / Paladino com viseira, fenda metálica e grande penacho!
                c.FillEllipseShaded(32, 15 + bob, 10.2f, 8.8f, aLit, aMid, aDark);
                c.FillRect(25, 16 + bob, 14, 4, new Color(28, 32, 44)); // Fenda da viseira
                c.FillRect(27, 17 + bob, 3, 2, outfit == HeroOutfitKind.Paladin ? accent : new Color(210, 232, 255));
                c.FillRect(34, 17 + bob, 3, 2, outfit == HeroOutfitKind.Paladin ? accent : new Color(210, 232, 255));
                c.DrawLine(32, 12 + bob, 32, 23 + bob, aLit, 2); // Nasal central
                // Penacho volumoso ou asas de elmo
                c.FillEllipseShaded(32, 6 + bob, 5f, 4.5f, TibiaPixelCanvas.AdjustBrightness(cape, 30), cape, capeDark);
                if (outfit == HeroOutfitKind.Paladin)
                {
                    c.FillTriangle(21, 12 + bob, 15, 4 + bob, 24, 8 + bob, Color.White);
                    c.FillTriangle(43, 12 + bob, 49, 4 + bob, 40, 8 + bob, Color.White);
                }
                break;
        }

        // 5. Armas e Escudos altamente detalhados
        switch (outfit)
        {
            case HeroOutfitKind.Knight or HeroOutfitKind.Paladin:
                // Escudo heráldico à esquerda com borda metálica e cruz/brasão
                c.FillRectShaded(6, 30 + bob - armSwing / 2, 13, 18, aLit, aMid, aDark);
                c.FillTriangle(6, 48 + bob - armSwing / 2, 19, 48 + bob - armSwing / 2, 12, 54 + bob - armSwing / 2, aDark);
                c.FillRect(8, 32 + bob - armSwing / 2, 9, 14, outfit == HeroOutfitKind.Paladin ? accent : cape);
                c.DrawLine(12, 33 + bob - armSwing / 2, 12, 45 + bob - armSwing / 2, trim, 2);
                c.DrawLine(9, 38 + bob - armSwing / 2, 16, 38 + bob - armSwing / 2, trim, 2);
                // Espada longa com sulco central, guarda dourada e pomo
                c.DrawLine(50, 41 + bob + armSwing, 58, 12 + bob + armSwing, new Color(212, 226, 244), 4);
                c.DrawLine(50, 40 + bob + armSwing, 57, 13 + bob + armSwing, Color.White, 1);
                c.DrawLine(45, 39 + bob + armSwing, 55, 41 + bob + armSwing, accent, 3);
                c.FillCircle(48, 45 + bob + armSwing, 2.2f, accent);
                break;

            case HeroOutfitKind.Mage or HeroOutfitKind.Druid:
                // Grimório flutuante na mão esquerda + Cajado entalhado com orbe luminoso à direita!
                c.FillRectShaded(7, 36 + bob - armSwing / 2, 9, 11, leatherLit, leatherMid, leatherDark);
                c.FillRect(9, 37 + bob - armSwing / 2, 6, 9, new Color(246, 238, 212));
                c.DrawLine(51, 56 + bob, 53, 14 + bob + armSwing, leatherMid, 3);
                c.DrawLine(50, 56 + bob, 52, 14 + bob + armSwing, leatherLit, 1);
                var orbMain = outfit == HeroOutfitKind.Druid ? new Color(116, 252, 112) : new Color(92, 224, 255);
                c.FillCircle(53, 11 + bob + armSwing, 6.2f, new Color(orbMain.R, orbMain.G, orbMain.B, (byte)95));
                c.FillCircleShaded(53, 11 + bob + armSwing, 4.5f, Color.White, orbMain, TibiaPixelCanvas.AdjustBrightness(orbMain, -60));
                break;

            case HeroOutfitKind.Ranger:
                // Arco recurvo longo + flecha engatilhada
                c.DrawLine(49, 16 + bob + armSwing, 57, 34 + bob + armSwing, leatherLit, 3);
                c.DrawLine(57, 34 + bob + armSwing, 49, 52 + bob + armSwing, leatherMid, 3);
                c.DrawLine(48, 17 + bob + armSwing, 48, 51 + bob + armSwing, new Color(236, 230, 212), 1);
                c.DrawLine(44, 34 + bob + armSwing, 60, 34 + bob + armSwing, new Color(228, 220, 200), 2);
                c.FillTriangle(59, 32 + bob + armSwing, 62, 34 + bob + armSwing, 59, 36 + bob + armSwing, new Color(224, 234, 248));
                break;

            case HeroOutfitKind.Rogue:
                // Adagas gêmeas curvas reluzentes
                c.DrawLine(13, 41 + bob - armSwing, 4, 26 + bob - armSwing, new Color(228, 238, 252), 3);
                c.DrawLine(12, 40 + bob - armSwing, 5, 27 + bob - armSwing, Color.White, 1);
                c.DrawLine(50, 41 + bob + armSwing, 59, 26 + bob + armSwing, new Color(228, 238, 252), 3);
                c.DrawLine(51, 40 + bob + armSwing, 58, 27 + bob + armSwing, Color.White, 1);
                break;

            case HeroOutfitKind.Samurai:
                // Katana longa curva com tsuba dourada
                c.DrawLine(47, 42 + bob + armSwing, 60, 10 + bob + armSwing, new Color(238, 246, 255), 3);
                c.DrawLine(48, 41 + bob + armSwing, 60, 11 + bob + armSwing, Color.White, 1);
                c.FillRect(44, 41 + bob + armSwing, 6, 3, accent);
                break;

            case HeroOutfitKind.Necromancer:
                // Foice sombria de lâmina curva espectral
                c.DrawLine(50, 57 + bob, 53, 12 + bob + armSwing, new Color(68, 52, 86), 3);
                c.FillTriangle(53, 11 + bob + armSwing, 34, 15 + bob + armSwing, 45, 22 + bob + armSwing, new Color(196, 112, 255));
                c.DrawLine(53, 11 + bob + armSwing, 34, 15 + bob + armSwing, Color.White, 1);
                break;

            case HeroOutfitKind.Bard:
                // Alaúde ornamentado com cordas douradas
                c.FillEllipseShaded(49, 41 + bob + armSwing, 7f, 8.5f, new Color(220, 154, 82), new Color(176, 112, 48), new Color(112, 64, 24));
                c.FillCircle(49, 42 + bob + armSwing, 2.4f, new Color(46, 26, 14));
                c.DrawLine(49, 32 + bob + armSwing, 56, 17 + bob + armSwing, leatherDark, 3);
                c.DrawLine(49, 44 + bob + armSwing, 55, 19 + bob + armSwing, accent, 1);
                break;

            case HeroOutfitKind.Monk:
                // Manoplas envoltas em aura flamejante de Ki!
                c.FillCircle(13, 40 + bob - armSwing, 6.2f, new Color(255, 212, 68, 120));
                c.FillCircleShaded(13, 40 + bob - armSwing, 4.2f, Color.White, accent, aMid);
                c.FillCircle(51, 40 + bob + armSwing, 6.2f, new Color(255, 212, 68, 120));
                c.FillCircleShaded(51, 40 + bob + armSwing, 4.2f, Color.White, accent, aMid);
                break;
        }

        c.AddOutlineInRect(1, 1, HeroW - 2, HeroH - 2, outline);
    }

    // =========================================================================
    // 2. NPCS DEDICADOS (64×64 × 4 QUADROS)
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
                var outfit = role switch
                {
                    NpcRole.Merchant => HeroOutfitKind.Bard,
                    NpcRole.Blacksmith => HeroOutfitKind.Monk,
                    NpcRole.GuardCaptain => HeroOutfitKind.Paladin,
                    NpcRole.QuestGuide => HeroOutfitKind.Mage,
                    _ => HeroOutfitKind.Ranger
                };
                PaintDetailedHero64(cell, outfit, f);

                // Insígnia flutuante discreta e elegante acima do NPC (estilo Tibia/RPG)
                var markY = 2 + (f % 2);
                if (role == NpcRole.Merchant)
                {
                    cell.FillCircleShaded(32, markY + 4, 4.2f, new Color(255, 246, 152), new Color(246, 198, 48), new Color(164, 118, 22));
                    cell.AddOutlineInRect(26, markY - 1, 12, 11, new Color(26, 18, 14));
                }
                else if (role == NpcRole.QuestGuide)
                {
                    cell.FillRect(30, markY, 4, 7, new Color(255, 232, 76));
                    cell.FillRect(30, markY + 9, 4, 3, new Color(255, 232, 76));
                    cell.AddOutlineInRect(28, markY - 1, 8, 14, new Color(26, 18, 14));
                }
                else if (role == NpcRole.Blacksmith)
                {
                    cell.FillRect(27, markY + 2, 10, 4, new Color(168, 178, 196));
                    cell.FillRect(29, markY + 6, 6, 3, new Color(112, 120, 136));
                    cell.AddOutlineInRect(25, markY, 14, 11, new Color(22, 18, 24));
                }

                atlas.BlitFrom(cell, f * HeroW, row * HeroH);
            }
        }
        return atlas;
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

    private static void PaintDetailedMonster(TibiaPixelCanvas c, MonsterSpriteKind kind, int f)
    {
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
                c.FillCircleShaded(F(32), F(18) + bob, F(7.5f), Color.White, new Color(128, 232, 255), new Color(48, 128, 224));
                c.FillEllipseShaded(F(32), F(37) + bob, F(11), F(14), new Color(204, 250, 255), new Color(86, 202, 252), new Color(38, 96, 192));
                c.DrawRing(F(32), F(53), F(15 + (f % 2)), F(12 + (f % 2)), new Color(255, 228, 98));
                c.DrawLine(S(43), S(32) + bob, S(55), S(12) + bob, Color.White, S(3));
                c.AddOutlineInRect(1, 1, c.Width - 2, c.Height - 2, new Color(20, 48, 96));
                return;

            case MonsterSpriteKind.DungeonBoss or MonsterSpriteKind.RaidBoss:
                PaintDetailedBoss(c, kind == MonsterSpriteKind.RaidBoss, f, wingY, s);
                return;
        }

        c.AddOutlineInRect(1, 1, c.Width - 2, c.Height - 2, outline);
    }

    private static void PaintDetailedSlime(TibiaPixelCanvas c, Color hi, Color mid, Color dark, Color core, int f, float s)
    {
        float F(float v) => v * s;
        var rx = F(f switch { 0 => 20f, 1 => 23f, 2 => 18.5f, _ => 17.5f });
        var ry = F(f switch { 0 => 15f, 1 => 12.5f, 2 => 17f, _ => 18.5f });
        var cy = F(f switch { 0 => 43f, 1 => 46f, 2 => 41f, _ => 39.5f });

        // Poça gelatinosa na base
        c.FillEllipse(F(32), F(54), rx * 1.05f, F(4.5f), new Color(dark.R, dark.G, dark.B, (byte)160));
        // Corpo gelatinoso multicamadas
        c.FillEllipseShaded(F(32), cy, rx, ry, hi, mid, dark);
        // Núcleo orgânico brilhante interno
        c.FillEllipse(F(32), cy + F(2), rx * 0.42f, ry * 0.38f, new Color(core.R, core.G, core.B, (byte)145));
        // Bolhas internas
        c.FillCircle(F(24), cy - F(2), F(2.4f), new Color(hi.R, hi.G, hi.B, (byte)210));
        c.FillCircle(F(40), cy + F(4), F(1.8f), new Color(hi.R, hi.G, hi.B, (byte)185));
        // Brilho molhado especular no topo esquerdo
        c.FillEllipse(F(25), cy - ry * 0.46f, F(5.2f), F(2.6f), new Color(255, 255, 255, 215));
        c.FillCircle(F(21), cy - ry * 0.25f, F(1.6f), Color.White);
        // Olhos expressivos com pupila
        c.FillCircle(F(26), cy - F(1), F(3.0f), new Color(20, 22, 28));
        c.FillCircle(F(38), cy - F(1), F(3.0f), new Color(20, 22, 28));
        c.FillCircle(F(25), cy - F(2), F(1.1f), Color.White);
        c.FillCircle(F(37), cy - F(2), F(1.1f), Color.White);
        // Gotículas saltando no quadro de impulso
        if (f is 2 or 3)
        {
            c.FillCircle(F(14), cy - F(8), F(2.0f), hi);
            c.FillCircle(F(50), cy - F(6), F(1.8f), mid);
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

        var hi = TibiaPixelCanvas.AdjustBrightness(skinOrArmor, 32);
        var dk = TibiaPixelCanvas.AdjustBrightness(skinOrArmor, -42);
        var tHi = TibiaPixelCanvas.AdjustBrightness(tunic, 28);
        var tDk = TibiaPixelCanvas.AdjustBrightness(tunic, -36);

        var yOff = isGoblin ? S(8f) : 0;

        // Capa ou manto atrás (para armadurados/bandidos)
        if (!isGoblin)
        {
            c.FillRectShaded(S(20), S(28) + bob, S(24), S(22), TibiaPixelCanvas.AdjustBrightness(gear, 20), gear, TibiaPixelCanvas.AdjustBrightness(gear, -28));
        }

        // Pernas & Botas
        c.FillRectShaded(S(23), S(43) + yOff / 2 + lLeg, S(7), S(13), tHi, tunic, tDk);
        c.FillRectShaded(S(34), S(43) + yOff / 2 + rLeg, S(7), S(13), tHi, tunic, tDk);
        c.FillRect(S(21), S(54) + lLeg, S(9), S(5), gear);
        c.FillRect(S(34), S(54) + rLeg, S(9), S(5), gear);

        // Torso & Armadura
        c.FillRectShaded(S(21), S(26) + yOff + bob, S(22), S(18), isArmored ? hi : tHi, isArmored ? skinOrArmor : tunic, isArmored ? dk : tDk, ditherSeed: 23);
        c.FillRect(S(21), S(38) + yOff + bob, S(22), S(3), gear);
        c.FillRect(S(30), S(37) + yOff + bob, S(4), S(4), new Color(246, 210, 74));

        // Ombreiras com espinhos para inimigos armadurados
        c.FillEllipseShaded(F(20), F(28) + yOff + bob, F(5.8f), F(4.4f), hi, skinOrArmor, dk);
        c.FillEllipseShaded(F(44), F(28) + yOff + bob, F(5.8f), F(4.4f), hi, skinOrArmor, dk);

        // Cabeça
        c.FillCircleShaded(F(32), F(18) + yOff + bob, F(isGoblin ? 8.2f : 8.5f), hi, skinOrArmor, dk);
        if (isGoblin)
        {
            // Orelhas pontudas enormes + nariz adunco + presas!
            c.FillTriangle(F(24), F(16) + yOff + bob, F(11), F(13) + yOff + bob, F(22), F(22) + yOff + bob, skinOrArmor);
            c.FillTriangle(F(40), F(16) + yOff + bob, F(53), F(13) + yOff + bob, F(42), F(22) + yOff + bob, dk);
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
            c.FillRect(S(25), S(16) + bob, S(14), S(4), new Color(24, 20, 30));
            c.FillRect(S(27), S(17) + bob, S(3), S(2), new Color(255, 86, 62));
            c.FillRect(S(34), S(17) + bob, S(3), S(2), new Color(255, 86, 62));
            // Chifres/crista do elmo inimigo
            c.DrawLine(S(24), S(11) + bob, S(18), S(4) + bob, weaponCol, S(3));
            c.DrawLine(S(40), S(11) + bob, S(46), S(4) + bob, weaponCol, S(3));
        }
        else
        {
            // Bandido com bandana/lenço no rosto
            c.FillRect(S(23), S(11) + bob, S(18), S(4), tunic);
            c.FillRect(S(25), S(20) + bob, S(14), S(4), tDk);
            c.FillRect(S(28), S(17) + bob, S(2), S(2), new Color(32, 24, 24));
            c.FillRect(S(34), S(17) + bob, S(2), S(2), new Color(32, 24, 24));
        }

        // Arma detalhada (clava com pregos ou espada/machado)
        if (isGoblin)
        {
            c.FillCapsuleShaded(F(47), F(38) + yOff + bob + swing, F(56), F(21) + yOff + bob + swing, F(3.8f), TibiaPixelCanvas.AdjustBrightness(gear, 24), gear, TibiaPixelCanvas.AdjustBrightness(gear, -34));
            c.FillCircle(F(54), F(22) + yOff + bob + swing, F(1.5f), new Color(224, 232, 244));
            c.FillCircle(F(57), F(26) + yOff + bob + swing, F(1.5f), new Color(224, 232, 244));
        }
        else
        {
            // Escudo na esquerda + Lâmina reluzente na direita
            c.FillRectShaded(S(9), S(30) + bob - swing / 2, S(10), S(15), tHi, tunic, tDk);
            c.DrawLine(S(48), S(40) + bob + swing, S(59), S(13) + bob + swing, weaponCol, S(4));
            c.DrawLine(S(49), S(39) + bob + swing, S(59), S(14) + bob + swing, Color.White, S(1));
            c.DrawLine(S(44), S(38) + bob + swing, S(53), S(41) + bob + swing, new Color(246, 206, 72), S(3));
        }
    }

    private static void PaintDetailedSkeleton(TibiaPixelCanvas c, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var leg = S(f == 1 ? -3f : (f == 3 ? 3f : 0f));

        var bLit = new Color(250, 246, 232);
        var bMid = new Color(214, 206, 188);
        var bDk = new Color(148, 140, 124);

        // Crânio com mandíbula e órbitas brilhantes
        c.FillCircleShaded(F(32), F(16) + bob, F(8.5f), bLit, bMid, bDk);
        c.FillRectShaded(S(27), S(22) + bob, S(10), S(4), bLit, bMid, bDk);
        c.FillCircle(F(28), F(16) + bob, F(2.4f), new Color(24, 16, 28));
        c.FillCircle(F(36), F(16) + bob, F(2.4f), new Color(24, 16, 28));
        c.SetPixel(S(28), S(16) + bob, new Color(146, 255, 118)); // Brilho necromântico
        c.SetPixel(S(36), S(16) + bob, new Color(146, 255, 118));
        c.FillTriangle(F(32), F(18) + bob, F(30), F(21) + bob, F(34), F(21) + bob, new Color(36, 28, 36));
        for (var tx = 28; tx <= 35; tx += 2) c.SetPixel(S(tx), S(24) + bob, new Color(56, 48, 48));

        // Coluna vertebral + costelas curvas + pelve
        c.FillRectShaded(S(30), S(26) + bob, S(4), S(18), bLit, bMid, bDk);
        for (var ry = 29; ry <= 38; ry += 3)
        {
            c.DrawLine(S(22), S(ry) + bob, S(42), S(ry) + bob, bLit, S(2));
            c.DrawLine(S(23), S(ry + 1) + bob, S(41), S(ry + 1) + bob, bDk, S(1));
        }
        c.FillEllipseShaded(F(32), F(44) + bob, F(8f), F(3.5f), bLit, bMid, bDk);

        // Ossos das pernas & braços
        c.FillCapsuleShaded(F(27), F(45), F(25) + leg, F(58), F(2.2f), bLit, bMid, bDk);
        c.FillCapsuleShaded(F(37), F(45), F(39) - leg, F(58), F(2.2f), bLit, bMid, bDk);
        c.FillCapsuleShaded(F(22), F(29) + bob, F(13), F(40) + bob, F(2.0f), bLit, bMid, bDk);
        c.FillCapsuleShaded(F(42), F(29) + bob, F(49), F(38) + bob, F(2.0f), bLit, bMid, bDk);

        // Escudo velho + cimitarra enferrujada
        c.FillCircleShaded(F(13), F(40) + bob, F(6.5f), new Color(148, 108, 66), new Color(102, 72, 42), new Color(62, 42, 24));
        c.DrawLine(S(49), S(38) + bob, S(59), S(16) + bob + (f % 2) * S(2), new Color(196, 204, 214), S(3));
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

        // Cauda(s) animadas atrás
        if (kind == MonsterSpriteKind.Kitsune)
        {
            for (var t = -2; t <= 2; t++)
            {
                c.FillCapsuleShaded(F(18), F(36) + bob, F(7 + Math.Abs(t) * 2), F(18 + t * 5 + (f % 2) * 2), F(3.4f), Color.White, hi, mid);
            }
        }
        else
        {
            c.FillCapsuleShaded(F(16), F(34) + bob, F(6), F(24 + (f % 2) * 3) + bob, F(3.2f), hi, mid, dark);
        }

        // Patas traseiras (mais escuras para profundidade 3/4)
        c.FillCapsuleShaded(F(22), F(40) + bob, F(18) - stride, F(56), F(3.2f), mid, dark, TibiaPixelCanvas.AdjustBrightness(dark, -20));
        c.FillCapsuleShaded(F(40), F(40) + bob, F(43) + stride, F(56), F(3.2f), mid, dark, TibiaPixelCanvas.AdjustBrightness(dark, -20));

        // Corpo musculoso com textura de pelagem
        c.FillEllipseShaded(F(31), F(36) + bob, F(16.5f), F(10.5f), hi, mid, dark);
        // Patas dianteiras iluminadas com garras
        c.FillCapsuleShaded(F(20), F(41) + bob, F(16) + stride, F(57), F(3.4f), hi, mid, dark);
        c.FillCapsuleShaded(F(42), F(40) + bob, F(46) - stride, F(57), F(3.4f), hi, mid, dark);

        // Juba espessa (Leão / Lobo Alfa)
        if (kind is MonsterSpriteKind.Lion or MonsterSpriteKind.Wolf or MonsterSpriteKind.WolfFrost)
        {
            c.FillCircleShaded(F(42), F(29) + bob, F(kind == MonsterSpriteKind.Lion ? 12.5f : 9.5f), TibiaPixelCanvas.AdjustBrightness(mane, 22), mane, TibiaPixelCanvas.AdjustBrightness(mane, -34));
        }

        // Cabeça feroz + orelhas + focinho + presas!
        c.FillCircleShaded(F(46), F(26) + bob, F(8.5f), hi, mid, dark);
        c.FillEllipseShaded(F(53), F(29) + bob, F(5.5f), F(4.0f), hi, mid, dark);
        // Orelhas pontudas
        c.FillTriangle(F(41), F(20) + bob, F(38), F(11) + bob, F(46), F(18) + bob, mid);
        c.FillTriangle(F(47), F(19) + bob, F(49), F(11) + bob, F(52), F(20) + bob, hi);
        // Olhos brilhantes e focinho com presas
        c.FillCircle(F(48), F(24) + bob, F(2.0f), eye);
        c.SetPixel(S(49), S(24) + bob, new Color(20, 12, 16));
        c.FillCircle(F(57), F(28) + bob, F(1.8f), new Color(34, 24, 28));
        c.SetPixel(S(54), S(32) + bob, Color.White);
        c.SetPixel(S(56), S(32) + bob, Color.White);
    }

    private static void PaintDetailedSpider(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, mark) = kind switch
        {
            MonsterSpriteKind.SpiderLava => (new Color(255, 138, 52), new Color(172, 46, 22), new Color(84, 20, 14), new Color(255, 228, 76)),
            MonsterSpriteKind.SpiderIce => (new Color(216, 248, 255), new Color(96, 178, 224), new Color(42, 86, 134), new Color(156, 252, 255)),
            _ => (new Color(128, 96, 152), new Color(68, 46, 86), new Color(32, 20, 44), new Color(236, 48, 72))
        };

        // 8 patas articuladas com movimento alternado fluido!
        for (var leg = 0; leg < 4; leg++)
        {
            var sway = ((f + leg) % 2 == 0) ? -3f : 3f;
            var ky = 22f + leg * 8f;
            var footY = 16f + leg * 11f + sway;
            // Esquerda (coxa + tíbia articuladas)
            c.FillCapsuleShaded(F(26), F(ky), F(14), F(ky - 4 + sway * 0.5f), F(2.0f), hi, mid, dark);
            c.FillCapsuleShaded(F(14), F(ky - 4 + sway * 0.5f), F(5), F(footY), F(1.7f), mid, dark, new Color(20, 14, 24));
            // Direita
            c.FillCapsuleShaded(F(38), F(ky), F(50), F(ky - 4 - sway * 0.5f), F(2.0f), hi, mid, dark);
            c.FillCapsuleShaded(F(50), F(ky - 4 - sway * 0.5f), F(59), F(footY), F(1.7f), mid, dark, new Color(20, 14, 24));
        }

        // Abdômen volumoso com padrão de ampulheta / runa venenosa
        c.FillEllipseShaded(F(32), F(24), F(13f), F(12.5f), hi, mid, dark);
        c.FillTriangle(F(28), F(19), F(36), F(19), F(32), F(25), mark);
        c.FillTriangle(F(28), F(30), F(36), F(30), F(32), F(24), mark);

        // Cefalotórax + 6 olhos brilhantes + quelíceras pingando veneno!
        c.FillCircleShaded(F(32), F(40), F(8.5f), hi, mid, dark);
        c.FillCircle(F(28), F(43), F(1.8f), mark);
        c.FillCircle(F(32), F(44), F(2.1f), mark);
        c.FillCircle(F(36), F(43), F(1.8f), mark);
        c.FillCircle(F(26), F(40), F(1.3f), Color.White);
        c.FillCircle(F(38), F(40), F(1.3f), Color.White);
        c.DrawLine(S(28), S(47), S(26), S(53), new Color(238, 244, 224), S(2));
        c.DrawLine(S(36), S(47), S(38), S(53), new Color(238, 244, 224), S(2));
    }

    private static void PaintDetailedWinged(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, int wingY, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, wingCol, glow) = kind switch
        {
            MonsterSpriteKind.Dragon => (new Color(246, 102, 58), new Color(188, 42, 30), new Color(102, 16, 18), new Color(216, 86, 38), new Color(255, 226, 78)),
            MonsterSpriteKind.Phoenix => (new Color(255, 242, 128), new Color(252, 134, 34), new Color(182, 38, 18), new Color(255, 198, 56), Color.White),
            MonsterSpriteKind.Demon => (new Color(234, 62, 74), new Color(158, 22, 36), new Color(76, 10, 20), new Color(98, 20, 34), new Color(255, 228, 72)),
            MonsterSpriteKind.Gargoyle => (new Color(184, 186, 204), new Color(122, 126, 146), new Color(68, 70, 88), new Color(96, 100, 118), new Color(166, 112, 255)),
            _ => (new Color(138, 96, 152), new Color(82, 50, 98), new Color(42, 22, 56), new Color(104, 62, 126), new Color(255, 78, 98))
        };

        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var wingDk = TibiaPixelCanvas.AdjustBrightness(wingCol, -36);

        // Cauda serrilhada do dragão/demônio atrás
        if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Demon)
        {
            c.FillCapsuleShaded(F(34), F(48) + bob, F(53), F(55) + bob, F(3.0f), hi, mid, dark);
            c.FillTriangle(F(53), F(51) + bob, F(60), F(55) + bob, F(53), F(59) + bob, glow);
        }

        // Asas enormes detalhadas com nervuras e membranas batendo em 4 quadros!
        c.FillTriangle(F(28), F(30) + bob, F(3), F(16) + wingY, F(9), F(40) + bob, wingCol);
        c.FillTriangle(F(28), F(30) + bob, F(9), F(40) + bob, F(21), F(38) + bob, wingDk);
        c.DrawLine(S(28), S(29) + bob, S(4), S(16) + wingY, hi, S(3)); // Osso superior da asa
        c.DrawLine(S(24), S(31) + bob, S(8), S(33) + wingY / 2, dark, S(2));

        c.FillTriangle(F(36), F(30) + bob, F(61), F(16) + wingY, F(55), F(40) + bob, wingCol);
        c.FillTriangle(F(36), F(30) + bob, F(55), F(40) + bob, F(43), F(38) + bob, wingDk);
        c.DrawLine(S(36), S(29) + bob, S(60), S(16) + wingY, hi, S(3));
        c.DrawLine(S(40), S(31) + bob, S(56), S(33) + wingY / 2, dark, S(2));

        // Corpo musculoso com placas ventrais douradas / escamas
        c.FillEllipseShaded(F(32), F(38) + bob, F(12.5f), F(15.5f), hi, mid, dark);
        for (var py = 32; py <= 46; py += 4)
        {
            c.FillRect(S(27), S(py) + bob, S(10), S(2), kind == MonsterSpriteKind.Dragon ? new Color(246, 206, 112) : dark);
        }

        // Pernas & Garras poderosas
        c.FillCapsuleShaded(F(24), F(46) + bob, F(20), F(58), F(3.5f), hi, mid, dark);
        c.FillCapsuleShaded(F(40), F(46) + bob, F(44), F(58), F(3.5f), hi, mid, dark);

        // Pescoço & Cabeça imponente com chifres curvados e mandíbula!
        c.FillCapsuleShaded(F(32), F(26) + bob, F(32), F(17) + bob, F(6.5f), hi, mid, dark);
        c.FillCircleShaded(F(32), F(17) + bob, F(8.8f), hi, mid, dark);

        // Chifres curvos (Dragão / Demônio / Gárgula)
        if (kind is MonsterSpriteKind.Dragon or MonsterSpriteKind.Demon or MonsterSpriteKind.Gargoyle)
        {
            c.FillCapsuleShaded(F(26), F(12) + bob, F(17), F(3) + bob, F(2.2f), new Color(246, 232, 186), new Color(188, 168, 124), new Color(108, 92, 66));
            c.FillCapsuleShaded(F(38), F(12) + bob, F(47), F(3) + bob, F(2.2f), new Color(246, 232, 186), new Color(188, 168, 124), new Color(108, 92, 66));
        }

        // Olhos ferozes e sopro de fogo/aura
        c.FillCircle(F(28), F(16) + bob, F(2.2f), glow);
        c.FillCircle(F(36), F(16) + bob, F(2.2f), glow);
        c.FillRect(S(27), S(21) + bob, S(10), S(3), new Color(48, 10, 14));
        c.SetPixel(S(28), S(22) + bob, Color.White);
        c.SetPixel(S(35), S(22) + bob, Color.White);

        // Demônio empunha grande espada infernal!
        if (kind == MonsterSpriteKind.Demon)
        {
            c.DrawLine(S(46), S(40) + bob, S(59), S(11) + bob, new Color(255, 134, 42), S(4));
            c.DrawLine(S(47), S(39) + bob, S(59), S(12) + bob, glow, S(1));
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

        // Corpo enroscado em espiral espessa com escamas
        c.FillEllipseShaded(F(32), F(47), F(21), F(11), hi, mid, dark);
        c.FillEllipseShaded(F(32), F(42), F(15), F(8), hi, mid, dark);
        c.FillEllipse(F(32), F(49), F(14), F(4.5f), belly);

        var heads = isHydra ? 3 : 1;
        for (var h = 0; h < heads; h++)
        {
            var sway = MathF.Sin((f * MathF.PI * 0.5f) + h * 1.4f) * 3.5f;
            var hx = isHydra ? (16f + h * 16f + sway) : (32f + sway);
            var hy = isHydra ? (15f + (h == 1 ? -4f : 3f)) : 16f;
            c.FillCapsuleShaded(F(32 + (h - 1) * 5), F(40), F(hx), F(hy + 4), F(4.5f), hi, mid, dark);
            c.FillCircleShaded(F(hx), F(hy), F(6.8f), hi, mid, dark);
            // Crista dorsal + olhos amarelos + língua bífida!
            c.FillTriangle(F(hx), F(hy - 9), F(hx - 3), F(hy - 5), F(hx + 3), F(hy - 5), new Color(246, 198, 62));
            c.FillCircle(F(hx - 2.5f), F(hy - 1), F(1.8f), new Color(255, 226, 52));
            c.FillCircle(F(hx + 2.5f), F(hy - 1), F(1.8f), new Color(255, 226, 52));
            c.DrawLine(S(hx), S(hy + 5), S(hx), S(hy + 10), new Color(248, 52, 72), S(2));
        }
    }

    private static void PaintDetailedGiant(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        int S(float v) => (int)MathF.Round(v * s);
        float F(float v) => v * s;
        var (hi, mid, dark, accent) = kind switch
        {
            MonsterSpriteKind.Yeti => (new Color(244, 250, 255), new Color(176, 206, 232), new Color(96, 128, 166), new Color(92, 232, 255)),
            MonsterSpriteKind.Ent => (new Color(148, 108, 66), new Color(96, 66, 38), new Color(54, 34, 20), new Color(78, 196, 72)),
            _ => (new Color(184, 178, 168), new Color(122, 116, 108), new Color(66, 62, 58), new Color(255, 194, 62))
        };

        var bob = S((f == 1 || f == 3) ? -2f : 0f);
        var arm = S(f == 1 ? -4f : (f == 3 ? 4f : 0f));

        // Pernas colossais
        c.FillRectShaded(S(18), S(44) + bob / 2, S(12), S(16), hi, mid, dark, ditherSeed: 5);
        c.FillRectShaded(S(34), S(44) - bob / 2, S(12), S(16), hi, mid, dark, ditherSeed: 6);

        // Torso massivo estilo Behemoth / Stone Golem / Ancient Treant
        c.FillEllipseShaded(F(32), F(33) + bob, F(18.5f), F(16.5f), hi, mid, dark);
        // Núcleo rúnico brilhante no peito (Golem) ou musgo/folhagem (Ent)
        if (kind == MonsterSpriteKind.Golem)
        {
            c.FillCircle(F(32), F(33) + bob, F(5.5f), new Color(accent.R, accent.G, accent.B, (byte)110));
            c.FillCircle(F(32), F(33) + bob, F(3.2f), accent);
            c.DrawLine(S(24), S(28) + bob, S(30), S(32) + bob, accent, S(2));
            c.DrawLine(S(40), S(36) + bob, S(34), S(34) + bob, accent, S(2));
        }

        // Braços gigantes pesados
        c.FillCapsuleShaded(F(14), F(26) + bob, F(9), F(45) + arm, F(6.2f), hi, mid, dark);
        c.FillCapsuleShaded(F(50), F(26) + bob, F(55), F(45) - arm, F(6.2f), hi, mid, dark);

        // Cabeça + Copa frondosa (Ent) ou Chifres/Presas (Yeti)
        c.FillCircleShaded(F(32), F(17) + bob, F(9.2f), hi, mid, dark);
        if (kind == MonsterSpriteKind.Ent)
        {
            c.FillEllipseShaded(F(32), F(10) + bob, F(18f), F(8.5f), TibiaPixelCanvas.AdjustBrightness(accent, 34), accent, TibiaPixelCanvas.AdjustBrightness(accent, -34));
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
        var (hi, mid, dark, eye) = kind switch
        {
            MonsterSpriteKind.Vampire => (new Color(142, 42, 68), new Color(78, 22, 42), new Color(34, 12, 24), new Color(255, 52, 72)),
            MonsterSpriteKind.Elemental => (new Color(188, 250, 255), new Color(76, 204, 248), new Color(34, 102, 186), Color.White),
            MonsterSpriteKind.Cosmic => (new Color(224, 128, 255), new Color(118, 36, 198), new Color(46, 12, 92), new Color(118, 252, 255)),
            MonsterSpriteKind.FireBeast => (new Color(255, 236, 112), new Color(248, 104, 28), new Color(152, 28, 14), Color.White),
            _ => (new Color(204, 188, 255), new Color(122, 96, 196), new Color(56, 38, 108), new Color(148, 255, 198))
        };

        var hover = S(MathF.Sin(f * MathF.PI * 0.5f) * 3.5f);

        // Aura etérea ao redor
        c.FillCircle(F(32), F(32) + hover, F(22f), new Color(mid.R, mid.G, mid.B, (byte)55));

        // Manto / Cauda flutuante espectral
        c.FillTriangle(F(32), F(12) + hover, F(12), F(56) + hover, F(52), F(56) + hover, dark);
        c.FillEllipseShaded(F(32), F(34) + hover, F(13.5f), F(18.5f), hi, mid, dark);

        // Gola alta de Vampiro ou anel cósmico orbitando
        if (kind == MonsterSpriteKind.Vampire)
        {
            c.FillTriangle(F(22), F(24) + hover, F(14), F(12) + hover, F(28), F(18) + hover, new Color(196, 28, 48));
            c.FillTriangle(F(42), F(24) + hover, F(50), F(12) + hover, F(36), F(18) + hover, new Color(196, 28, 48));
            c.FillCircleShaded(F(32), F(18) + hover, F(8.2f), new Color(238, 232, 242), new Color(206, 198, 214), new Color(156, 148, 168));
        }
        else
        {
            c.FillCircleShaded(F(32), F(18) + hover, F(8.8f), hi, mid, dark);
        }

        c.FillCircle(F(28), F(18) + hover, F(2.4f), eye);
        c.FillCircle(F(36), F(18) + hover, F(2.4f), eye);

        // Orbes mágicos orbitando em 4 quadros
        var orbAngle = f * MathF.PI * 0.5f;
        var ox1 = 32f + MathF.Cos(orbAngle) * 20f;
        var oy1 = 30f + MathF.Sin(orbAngle) * 10f;
        var ox2 = 32f - MathF.Cos(orbAngle) * 20f;
        var oy2 = 30f - MathF.Sin(orbAngle) * 10f;
        c.FillCircle(F(ox1), F(oy1), F(3.5f), eye);
        c.FillCircle(F(ox2), F(oy2), F(3.5f), hi);
    }

    private static void PaintDetailedNature(TibiaPixelCanvas c, MonsterSpriteKind kind, int f, float s)
    {
        float F(float v) => v * s;
        var bob = F((f == 1 || f == 3) ? -2f : 0f);
        if (kind == MonsterSpriteKind.Mushroom)
        {
            c.FillEllipseShaded(F(32), F(45) + bob / 2, F(8.5f), F(12.5f), new Color(248, 236, 208), new Color(214, 194, 158), new Color(156, 134, 102));
            c.FillEllipseShaded(F(32), F(26) + bob, F(20f), F(12.5f), new Color(232, 118, 252), new Color(162, 56, 204), new Color(92, 24, 128));
            c.FillCircle(F(22), F(22) + bob, F(3.5f), new Color(252, 240, 255));
            c.FillCircle(F(38), F(20) + bob, F(3.0f), new Color(252, 240, 255));
            c.FillCircle(F(32), F(27) + bob, F(2.5f), new Color(252, 240, 255));
            c.FillCircle(F(28), F(42), F(2.0f), new Color(26, 22, 28));
            c.FillCircle(F(36), F(42), F(2.0f), new Color(26, 22, 28));
        }
        else if (kind == MonsterSpriteKind.Plant)
        {
            c.FillCapsuleShaded(F(32), F(58), F(32), F(30) + bob, F(4.5f), new Color(96, 212, 82), new Color(48, 148, 48), new Color(24, 84, 28));
            c.FillEllipseShaded(F(17), F(44), F(11f), F(4.5f), new Color(108, 224, 88), new Color(54, 158, 52), new Color(26, 86, 28));
            c.FillEllipseShaded(F(47), F(44), F(11f), F(4.5f), new Color(108, 224, 88), new Color(54, 158, 52), new Color(26, 86, 28));
            c.FillCircleShaded(F(32), F(22) + bob, F(13.5f), new Color(252, 92, 122), new Color(196, 36, 66), new Color(112, 16, 36));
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
            // Criatura pacífica (Cervo / Coelho / Javali detalhado)
            var hop = F(f == 1 ? -4f : (f == 3 ? -2f : 0f));
            c.FillEllipseShaded(F(30), F(40) + hop, F(14f), F(10f), new Color(236, 206, 166), new Color(188, 148, 106), new Color(128, 92, 58));
            c.FillCircleShaded(F(44), F(30) + hop, F(8f), new Color(244, 218, 182), new Color(196, 158, 118), new Color(134, 98, 64));
            c.FillEllipse(F(42), F(19) + hop, F(2.5f), F(6.5f), new Color(224, 186, 144));
            c.FillEllipse(F(47), F(19) + hop, F(2.5f), F(6.5f), new Color(224, 186, 144));
            c.FillCircle(F(47), F(29) + hop, F(1.8f), new Color(24, 20, 22));
            c.FillCircle(F(16), F(38) + hop, F(4f), Color.White); // Rabinho branco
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

        // Círculo rúnico pulsante no chão sob o Chefe
        c.DrawRing(F(32), F(55), F(27 + (f % 2)), F(24 + (f % 2)), new Color(aura.R, aura.G, aura.B, (byte)165));
        c.FillCircle(F(32), F(34) + bob, F(25f), new Color(aura.R, aura.G, aura.B, (byte)48));

        // Asas / Manto colossal
        c.FillTriangle(F(28), F(28) + bob, F(2), F(8) + wingY, F(7), F(45) + bob, dark);
        c.FillTriangle(F(28), F(28) + bob, F(4), F(12) + wingY, F(14), F(36) + bob, mid);
        c.FillTriangle(F(36), F(28) + bob, F(62), F(8) + wingY, F(57), F(45) + bob, dark);
        c.FillTriangle(F(36), F(28) + bob, F(60), F(12) + wingY, F(50), F(36) + bob, mid);
        c.DrawLine(S(28), S(28) + bob, S(3), S(9) + wingY, hi, S(3));
        c.DrawLine(S(36), S(28) + bob, S(61), S(9) + wingY, hi, S(3));

        // Armadura soberana + ombreiras com espinhos
        c.FillRectShaded(S(20), S(26) + bob, S(24), S(25), hi, mid, dark, ditherSeed: 31);
        c.FillEllipseShaded(F(18), F(28) + bob, F(8f), F(6f), hi, mid, dark);
        c.FillEllipseShaded(F(46), F(28) + bob, F(8f), F(6f), hi, mid, dark);
        c.FillCircle(F(32), F(37) + bob, F(5.5f), new Color(aura.R, aura.G, aura.B, (byte)120));
        c.FillCircleShaded(F(32), F(37) + bob, F(3.8f), Color.White, aura, dark);

        // Cabeça coroada com chifres soberanos e halo
        c.FillCircleShaded(F(32), F(16) + bob, F(9.2f), hi, mid, dark);
        c.DrawLine(S(23), S(10) + bob, S(16), S(2) + bob, aura, S(3));
        c.DrawLine(S(41), S(10) + bob, S(48), S(2) + bob, aura, S(3));
        c.FillTriangle(F(28), F(9) + bob, F(32), F(2) + bob, F(36), F(9) + bob, aura);
        c.FillCircle(F(28), F(16) + bob, F(2.4f), Color.White);
        c.FillCircle(F(36), F(16) + bob, F(2.4f), Color.White);

        // Grande Espada / Cetro colosal flamejante
        c.DrawLine(S(49), S(42) + bob, S(61), S(7) + bob, aura, S(5));
        c.DrawLine(S(50), S(41) + bob, S(61), S(8) + bob, Color.White, S(2));
        c.DrawLine(S(44), S(39) + bob, S(55), S(42) + bob, hi, S(3));

        c.AddOutlineInRect(1, 1, c.Width - 2, c.Height - 2, new Color(16, 8, 22));
    }

    public void Dispose()
    {
        HeroesTexture.Dispose();
        HeroesNorthTexture.Dispose();
        HeroesSideTexture.Dispose();
        NpcsTexture.Dispose();
        NpcsNorthTexture.Dispose();
        NpcsSideTexture.Dispose();
        MonstersTexture.Dispose();
        MonstersNorthTexture.Dispose();
        MonstersSideTexture.Dispose();
        LargeMonstersTexture.Dispose();
        LargeMonstersNorthTexture.Dispose();
        LargeMonstersSideTexture.Dispose();
    }
}
