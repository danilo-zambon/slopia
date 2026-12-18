using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Sprites;

/// <summary>
/// Família biológica/visual canônica usada para impedir que um monstro receba uma sprite
/// incompatível com seu nome/espécie (ex.: "Lobo da Floresta" jamais pode usar sprite de gato,
/// "Slime" jamais pode usar lagarta, "Aranha" jamais pode usar besouro, "Serpente" jamais pode usar centopeia).
/// </summary>
public enum CreatureVisualFamily
{
    Goblinoid,
    Slime,
    Canine,
    Feline,
    HumanoidRogue,
    HumanoidWarrior,
    Undead,
    Vampire,
    Arachnid,
    Bat,
    Dragon,
    AvianFire,
    Avian,
    Demon,
    Gargoyle,
    Hydra,
    Serpent,
    PlantEnt,
    Mushroom,
    CarnivorousPlant,
    GolemConstruct,
    GiantBeast,
    FireBeast,
    Elemental,
    Specter,
    Cosmic,
    PeacefulMammal,
    SpiritAlly,
    ColossalBoss,
    Insect
}

public sealed record MonsterSpriteValidationIssue(
    string MonsterName,
    string Archetype,
    string Reason);

/// <summary>
/// Validador determinístico de coerência entre nome/espécie de monstros, arquétipo visual
/// e catálogo verificado de outfits do OpenTibia Sprite Pack (otsp.dat).
/// </summary>
public static class MonsterSpriteValidator
{
    /// <summary>
    /// Catálogo visual verificado manualmente em otsp.dat (outfits #1..#46):
    /// cada ID declara exatamente o que a sprite realmente representa para bloquear atribuições incoerentes.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, (string VisualLabel, CreatureVisualFamily Family)> VerifiedOtspOutfitCatalog =
        new Dictionary<int, (string, CreatureVisualFamily)>
        {
            [1] = ("BlackCat", CreatureVisualFamily.Feline),
            [2] = ("SuccubusDemon", CreatureVisualFamily.Demon),
            [3] = ("SkeletonWarrior", CreatureVisualFamily.Undead),
            [4] = ("SkeletonMage", CreatureVisualFamily.Undead),
            [5] = ("WhiteGhost", CreatureVisualFamily.Specter),
            [6] = ("SheepMammal", CreatureVisualFamily.PeacefulMammal),
            [7] = ("Goblin", CreatureVisualFamily.Goblinoid),
            [8] = ("GreenBeetle", CreatureVisualFamily.Insect),
            [9] = ("GreyBird", CreatureVisualFamily.Avian),
            [10] = ("BlueCultist", CreatureVisualFamily.Specter),
            [11] = ("GoldenLion", CreatureVisualFamily.Feline),
            [12] = ("GiantFurryBeast", CreatureVisualFamily.GiantBeast),
            [13] = ("OrangeCentipede", CreatureVisualFamily.Insect),
            [14] = ("GiantWasp", CreatureVisualFamily.Insect),
            [15] = ("RedWizard", CreatureVisualFamily.HumanoidWarrior),
            [19] = ("BrownBandit", CreatureVisualFamily.HumanoidRogue),
            [21] = ("BlackRobeSamurai", CreatureVisualFamily.HumanoidWarrior),
            [22] = ("GoldPaladin", CreatureVisualFamily.HumanoidWarrior),
            [23] = ("GoldValkyrieKnight", CreatureVisualFamily.HumanoidWarrior),
            [24] = ("BrownCaterpillar", CreatureVisualFamily.Insect),
            [25] = ("GreenDragon", CreatureVisualFamily.Dragon),
            [27] = ("FloatingCrystal", CreatureVisualFamily.Elemental),
            [28] = ("FloatingFlameOrb", CreatureVisualFamily.Cosmic),
            [29] = ("GreenCaterpillar", CreatureVisualFamily.Insect),
            [30] = ("BlueCaterpillar", CreatureVisualFamily.Insect),
            [31] = ("RedCaterpillar", CreatureVisualFamily.Insect),
            [34] = ("PurpleNecromancer", CreatureVisualFamily.Undead),
            [36] = ("CrimsonVampire", CreatureVisualFamily.Vampire),
            [37] = ("GreenImp", CreatureVisualFamily.Gargoyle),
            [38] = ("BlueArcaneSpirit", CreatureVisualFamily.SpiritAlly),
            [39] = ("BlackGargoyle", CreatureVisualFamily.Gargoyle),
            [40] = ("PaleGhost", CreatureVisualFamily.Specter),
            [41] = ("CyanSpecter", CreatureVisualFamily.Specter),
            [42] = ("GreenSpecter", CreatureVisualFamily.Specter),
            [43] = ("RedSpecter", CreatureVisualFamily.Specter),
            [46] = ("RedMinotaurDemonBoss", CreatureVisualFamily.Demon)
        };

    public static CreatureVisualFamily GetExpectedFamilyForArchetype(EnemySpriteArchetype archetype) => archetype switch
    {
        EnemySpriteArchetype.Goblin => CreatureVisualFamily.Goblinoid,
        EnemySpriteArchetype.SlimeGreen or EnemySpriteArchetype.SlimeSnow or EnemySpriteArchetype.SlimeMagma or
        EnemySpriteArchetype.SlimeMushroom or EnemySpriteArchetype.SlimeCrystal or EnemySpriteArchetype.SlimeSakura => CreatureVisualFamily.Slime,
        EnemySpriteArchetype.Wolf or EnemySpriteArchetype.WolfFrost or EnemySpriteArchetype.Kitsune => CreatureVisualFamily.Canine,
        EnemySpriteArchetype.Lion => CreatureVisualFamily.Feline,
        EnemySpriteArchetype.Bandit => CreatureVisualFamily.HumanoidRogue,
        EnemySpriteArchetype.Samurai or EnemySpriteArchetype.Knight => CreatureVisualFamily.HumanoidWarrior,
        EnemySpriteArchetype.Skeleton => CreatureVisualFamily.Undead,
        EnemySpriteArchetype.Vampire => CreatureVisualFamily.Vampire,
        EnemySpriteArchetype.Spider or EnemySpriteArchetype.SpiderLava or EnemySpriteArchetype.SpiderIce => CreatureVisualFamily.Arachnid,
        EnemySpriteArchetype.Bat => CreatureVisualFamily.Bat,
        EnemySpriteArchetype.Dragon => CreatureVisualFamily.Dragon,
        EnemySpriteArchetype.Phoenix => CreatureVisualFamily.AvianFire,
        EnemySpriteArchetype.Demon => CreatureVisualFamily.Demon,
        EnemySpriteArchetype.Gargoyle => CreatureVisualFamily.Gargoyle,
        EnemySpriteArchetype.Hydra => CreatureVisualFamily.Hydra,
        EnemySpriteArchetype.Serpent => CreatureVisualFamily.Serpent,
        EnemySpriteArchetype.Ent => CreatureVisualFamily.PlantEnt,
        EnemySpriteArchetype.Mushroom => CreatureVisualFamily.Mushroom,
        EnemySpriteArchetype.Plant => CreatureVisualFamily.CarnivorousPlant,
        EnemySpriteArchetype.Golem => CreatureVisualFamily.GolemConstruct,
        EnemySpriteArchetype.Yeti => CreatureVisualFamily.GiantBeast,
        EnemySpriteArchetype.FireBeast => CreatureVisualFamily.FireBeast,
        EnemySpriteArchetype.Elemental => CreatureVisualFamily.Elemental,
        EnemySpriteArchetype.Specter => CreatureVisualFamily.Specter,
        EnemySpriteArchetype.Cosmic => CreatureVisualFamily.Cosmic,
        EnemySpriteArchetype.Peaceful => CreatureVisualFamily.PeacefulMammal,
        EnemySpriteArchetype.SummonAlly => CreatureVisualFamily.SpiritAlly,
        EnemySpriteArchetype.DungeonBoss or EnemySpriteArchetype.RaidBoss => CreatureVisualFamily.ColossalBoss,
        _ => CreatureVisualFamily.Goblinoid
    };

    /// <summary>
    /// Retorna true somente se o outfitId do OTSP pertencer exatamente à família biológica do arquétipo
    /// (ou se for um chefe colossal usando o Demônio Colossal #46).
    /// Bloqueia automaticamente casos como Gato (#1) em Lobo ou Lagarta (#29) em Slime!
    /// </summary>
    public static bool IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype archetype, int outfitId)
    {
        if (!VerifiedOtspOutfitCatalog.TryGetValue(outfitId, out var entry))
            return false;

        var expected = GetExpectedFamilyForArchetype(archetype);
        if (entry.Family == expected)
            return true;

        if (expected == CreatureVisualFamily.ColossalBoss && entry.Family == CreatureVisualFamily.Demon)
            return true;

        return false;
    }

    /// <summary>
    /// Audita se o arquétipo resolvido para um nome de monstro respeita as regras semânticas de espécie
    /// (ex.: "Lobo" precisa ser Canine, "Aranha" Arachnid, "Slime" Slime, "Vampiro" Vampire, "Urso" GiantBeast).
    /// </summary>
    public static List<MonsterSpriteValidationIssue> ValidateSpecies(
        IEnumerable<(string Name, char Glyph, BiomeType Biome)> speciesList)
    {
        var issues = new List<MonsterSpriteValidationIssue>();
        foreach (var (name, glyph, biome) in speciesList)
        {
            var resolved = GameSpriteGenerator.ResolveExpectedEnemyArchetype(name, glyph, biome);
            var n = SkillVisualBlueprintGenerator.NormalizeText(name);
            var fam = GetExpectedFamilyForArchetype(resolved);

            void Check(bool condition, string expectedDesc)
            {
                if (!condition)
                    issues.Add(new MonsterSpriteValidationIssue(name, resolved.ToString(), $"Esperado {expectedDesc}, mas recebeu {resolved} ({fam})."));
            }

            if (n.Contains("lobo") || n.Contains("warg") || n.Contains("raposa") || n.Contains("kitsune"))
                Check(fam == CreatureVisualFamily.Canine, "Canine (Wolf/WolfFrost/Kitsune)");
            else if (n.Contains("slime"))
                Check(fam == CreatureVisualFamily.Slime, "Slime");
            else if (n.Contains("aranha") || n.Contains("tarantula"))
                Check(fam == CreatureVisualFamily.Arachnid, "Arachnid (Spider)");
            else if (n.Contains("serpente") || n.Contains("cobra") || n.Contains("naja") || n.Contains("basilisco"))
                Check(fam == CreatureVisualFamily.Serpent, "Serpent");
            else if (n.Contains("dragao") || n.Contains("wyvern") || n.Contains("serpe"))
                Check(fam == CreatureVisualFamily.Dragon, "Dragon");
            else if (n.Contains("hidra"))
                Check(fam == CreatureVisualFamily.Hydra, "Hydra");
            else if (n.Contains("vampiro") || n.Contains("nosferatu"))
                Check(fam == CreatureVisualFamily.Vampire, "Vampire");
            else if (n.Contains("esqueleto") || n.Contains("lich") || n.Contains("mumia"))
                Check(fam == CreatureVisualFamily.Undead, "Undead (Skeleton)");
            else if (n.Contains("gargula"))
                Check(fam == CreatureVisualFamily.Gargoyle, "Gargoyle");
            else if (n.Contains("fenix"))
                Check(fam == CreatureVisualFamily.AvianFire, "AvianFire (Phoenix)");
            else if (n.Contains("leao") || n.Contains("jaguar") || n.Contains("tigre") || n.Contains("pantera"))
                Check(fam == CreatureVisualFamily.Feline, "Feline (Lion)");
            else if (n.Contains("urso") || n.Contains("yeti") || n.Contains("mamute") || n.Contains("elefante"))
                Check(fam == CreatureVisualFamily.GiantBeast, "GiantBeast (Yeti/Bear/Mammoth)");
            else if (n.Contains("golem") || n.Contains("colosso"))
                Check(fam == CreatureVisualFamily.GolemConstruct, "GolemConstruct");
            else if (n.Contains("planta carnivora") || n.Contains("planta "))
                Check(fam == CreatureVisualFamily.CarnivorousPlant, "CarnivorousPlant");
            else if (n.Contains("miconide") || n.Contains("cogumelo"))
                Check(fam == CreatureVisualFamily.Mushroom, "Mushroom");
            else if (n.StartsWith("ent ", StringComparison.Ordinal) || n == "ent")
                Check(fam == CreatureVisualFamily.PlantEnt, "PlantEnt");
            else if (n.Contains("demonio") || n.Contains("lorde demonio"))
                Check(fam == CreatureVisualFamily.Demon, "Demon");
            else if (n.Contains("samurai") || n.Contains("ronin"))
                Check(resolved == EnemySpriteArchetype.Samurai, "Samurai");
            else if (n.Contains("cavaleiro") || n.Contains("valquiria"))
                Check(resolved == EnemySpriteArchetype.Knight, "Knight");
            else if (n.Contains("goblin"))
                Check(resolved == EnemySpriteArchetype.Goblin, "Goblin");
            else if (resolved == EnemySpriteArchetype.Goblin)
                issues.Add(new MonsterSpriteValidationIssue(name, resolved.ToString(), "Caiu no fallback generico Goblin sem ser goblin."));
        }

        return issues;
    }
}
