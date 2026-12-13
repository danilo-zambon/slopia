using Slopia.Core.Models;

namespace Slopia.Server.World;

public enum MacroPoiKind : byte
{
    None = 0,
    DeepDungeon = 1,   // Z = 0 -> -1 -> -2 -> -3 (4 níveis subterrâneos!)
    WatchTower = 2,    // Z = 0 -> +1 -> +2 (3 níveis elevados!)
    FortifiedCamp = 3  // Z = 0 -> -1 (acampamento fortificado com cripta!)
}

public enum MicroPoiKind : byte
{
    None = 0,
    HunterCamp = 1,      // Pequeno acampamento com fogueira e baú
    RoadsideShrine = 2,  // Santuário antigo de pedra / altar
    ShallowDen = 3,      // Pequena toca/gruta Z=0 -> Z=-1
    AncientRuin = 4      // Ruína de pedra com monumento
}

/// <summary>
/// Área de Farm (Hunt) determinística estilo Tibia, gerada sob demanda conforme o jogador explora o mundo infinito:
/// cada Hunt e cada andar vertical Z (-3..+2) possui identidade própria e 1 a 3 espécies específicas de monstros!
/// </summary>
public sealed record HuntZoneInfo(
    string HuntId,
    string Name,
    BiomeType Biome,
    int Z,
    int CellX,
    int CellY,
    int CenterX,
    int CenterY,
    int Radius,
    IReadOnlyList<string> SpeciesNames,
    MacroPoiKind MacroPoi = MacroPoiKind.None,
    MicroPoiKind MicroPoi = MicroPoiKind.None);

/// <summary>
/// Catálogo e resolvedor determinístico de Hunts (Áreas de Farm) e Pontos de Interesse (Macro 96×96 + Micro 48×48)
/// para o mundo infinito Minecraft × Tibia em 6 níveis verticais (Z = -3..+2).
/// </summary>
public static class WorldHuntRegistry
{
    /// <summary>
    /// Macro-região espaçada (3×3 chunks = 96×96 tiles) que hospeda Grandes Dungeons (Z=0..-3) ou Torres (Z=0..+2).
    /// </summary>
    public const int MacroCellSize = 96;

    /// <summary>
    /// Célula de Hunt de superfície/intermediária (48×48 tiles), garantindo áreas de farm bem delimitadas com
    /// monstros específicos e estruturas menores entre as grandes dungeons.
    /// </summary>
    public const int HuntCellSize = 48;

    private readonly record struct HuntTemplate(string Name, string[] Species);

    private static readonly Dictionary<BiomeType, HuntTemplate[]> SurfaceHuntsByBiome = new()
    {
        [BiomeType.Plains] =
        [
            new("Acampamento Goblin", ["Goblin Errante", "Bandido das Estradas"]),
            new("Clareira Acida", ["Slime Acido", "Cervo Luminoso"]),
            new("Colinas dos Javalis", ["Javali das Planicies", "Goblin Errante", "Morcego das Colinas"])
        ],
        [BiomeType.CherryBlossom] =
        [
            new("Bosque das Kitsunes", ["Kitsune das Flores", "Slime de Petalas"]),
            new("Claustro Sakura", ["Samurai Espectral", "Serpente Rosada"]),
            new("Alameda Florida", ["Cervo Sakura", "Coruja das Cerejeiras", "Slime de Petalas"])
        ],
        [BiomeType.Forest] =
        [
            new("Alcateia do Bosque", ["Lobo da Floresta", "Urso Pardo Alfa"]),
            new("Ninho das Aranhas", ["Aranha das Copas", "Serpente Esmeralda"]),
            new("Bosque dos Ents", ["Ent Jovem", "Coruja Espectral", "Lobo da Floresta"])
        ],
        [BiomeType.MushroomGrove] =
        [
            new("Clarea dos Esporos", ["Slime Fungico", "Sapo de Esporos"]),
            new("Mata dos Miconides", ["Miconide Guardiao", "Ent Fungico"]),
            new("Teia Bioluminescente", ["Aranha Luminescente", "Vaga-Lume Gigante", "Slime Fungico"])
        ],
        [BiomeType.Swamp] =
        [
            new("Brejo das Hidras", ["Hidra do Lodo", "Sapo Gigante Venenoso"]),
            new("Pantano Espectral", ["Espectro do Pantano", "Esqueleto Afogado"]),
            new("Lagoa Sanguessuga", ["Sanguessuga Abissal", "Tartaruga de Musgo", "Sapo Gigante Venenoso"])
        ],
        [BiomeType.Savanna] =
        [
            new("Territorio dos Leoes", ["Leao Dourado Alfa", "Hiena Cacadora"]),
            new("Estepes dos Bandidos", ["Bandido Nomade", "Lobo das Estepes"]),
            new("Trilha dos Elefantes", ["Elefante Ancestral", "Cobra Real da Savana", "Hiena Cacadora"])
        ],
        [BiomeType.Jungle] =
        [
            new("Caca dos Jaguares", ["Jaguar Sombrio", "Naja Esmeralda"]),
            new("Mata Carnivora", ["Planta Carnivora Gigante", "Ent da Selva"]),
            new("Copas Peconhentas", ["Aranha da Selva", "Slime Tropical", "Naja Esmeralda"])
        ],
        [BiomeType.Desert] =
        [
            new("Dunas dos Escorpioes", ["Escorpiao Escarlate", "Basilisco das Dunas"]),
            new("Ruinas do Farao", ["Mumia do Farao", "Golem de Areia"]),
            new("Oeste das Miragens", ["Serpe da Tempestade", "Espirito da Miragem", "Escorpiao Escarlate"])
        ],
        [BiomeType.CursedGraveyard] =
        [
            new("Tumulos Antigos", ["Esqueleto da Cripta", "Morcego Sanguinario"]),
            new("Jardim das Gargulas", ["Gargula da Tumba", "Espectro da Lapide"]),
            new("Dominio Vampiro", ["Vampiro Aristocrata", "Lich Errante", "Morcego Sanguinario"])
        ],
        [BiomeType.Tundra] =
        [
            new("Matilha Glacial", ["Lobo Glacial", "Raposa das Neves"]),
            new("Planicie dos Yetis", ["Yeti Glacial", "Slime da Neve"]),
            new("Passo das Valquirias", ["Valquiria da Nevasca", "Elemental de Geada", "Lobo Glacial"])
        ],
        [BiomeType.FrozenPeaks] =
        [
            new("Cume dos Dragoes", ["Dragao de Gelo", "Aranha de Geada"]),
            new("Geleira dos Golems", ["Golem de Gelo", "Slime da Nevasca"]),
            new("Encosta Polar", ["Urso Polar Alfa", "Mamute Congelado", "Aranha de Geada"])
        ],
        [BiomeType.CrystalCavern] =
        [
            new("Salao de Quartzo", ["Golem de Quartzo", "Aranha de Cristal"]),
            new("Galeria Prismatica", ["Elemental de Cristal", "Slime Prismatico"]),
            new("Santuario de Ametista", ["Sentinela de Ametista", "Serpe Cristalina", "Aranha de Cristal"])
        ],
        [BiomeType.Volcano] =
        [
            new("Caldeira de Magma", ["Salamandra de Magma", "Slime de Magma"]),
            new("Ninho Igneo", ["Dragao Jovem Igneo", "Aranha de Magma"]),
            new("Trono de Obsidiana", ["Colosso de Obsidiana", "Gargula Vulcanica", "Salamandra de Magma"])
        ],
        [BiomeType.Ashlands] =
        [
            new("Planicie das Cinzas", ["Lobo das Cinzas", "Esqueleto Carbonizado"]),
            new("Bastiao da Fenix", ["Fenix das Cinzas", "Elemental de Fogo"]),
            new("Fenda Demoniaca", ["Demonio das Cinzas", "Cavaleiro das Cinzas", "Lobo das Cinzas"])
        ],
        [BiomeType.ArcaneRuins] =
        [
            new("Patio das Sentinelas", ["Sentinela Runica", "Gargula Arcana"]),
            new("Biblioteca Esquecida", ["Arquimago Esquecido", "Slime Arcano"]),
            new("Torre dos Automatos", ["Automato Estelar", "Lich das Reliquias", "Sentinela Runica"])
        ],
        [BiomeType.CorruptedAbyss] =
        [
            new("Trincheira Abissal", ["Cavaleiro do Abismo", "Aranha do Vazio"]),
            new("Abismo do Eclipse", ["Dragao do Eclipse", "Vampiro Abissal"]),
            new("Fosso dos Devoradores", ["Devorador do Vazio", "Lorde Demonio Menor", "Cavaleiro do Abismo"])
        ],
        [BiomeType.PvpFrontier] =
        [
            new("Acampamento Corsario", ["Corsario da Fronteira", "Mercenario das Cinzas"]),
            new("Emboscada dos Renegados", ["Cacador Renegado", "Lobo Sombrio de Guerra"]),
            new("Guarnicao da Fronteira", ["Cavaleiro Renegado", "Samurai Renegado", "Corsario da Fronteira"])
        ]
    };

    private static readonly Dictionary<BiomeType, HuntTemplate[]> UndergroundHuntsByBiome = new()
    {
        // Índice 0 => Z=-1 (Subsolo Raso), 1 => Z=-2 (Subsolo Intermediário), 2 => Z=-3 (Profundezas / Elite)
        [BiomeType.Plains] =
        [
            new("Toca dos Morcegos e Slimes", ["Morcego das Colinas", "Slime Acido"]),
            new("Caverna dos Salteadores", ["Goblin Errante", "Bandido das Estradas"]),
            new("Covil Profundo das Planicies", ["Bandido das Estradas", "Javali das Planicies", "Morcego das Colinas"])
        ],
        [BiomeType.CherryBlossom] =
        [
            new("Gruta das Petalas", ["Slime de Petalas", "Serpente Rosada"]),
            new("Camara das Kitsunes", ["Kitsune das Flores", "Serpente Rosada"]),
            new("Santuario Subterraneo Sakura", ["Samurai Espectral", "Kitsune das Flores"])
        ],
        [BiomeType.Forest] =
        [
            new("Gruta das Aranhas", ["Aranha das Copas", "Serpente Esmeralda"]),
            new("Raizes Sombrias", ["Ent Jovem", "Aranha das Copas", "Coruja Espectral"]),
            new("Covil do Urso Ancestral", ["Urso Pardo Alfa", "Lobo da Floresta", "Aranha das Copas"])
        ],
        [BiomeType.MushroomGrove] =
        [
            new("Caverna de Esporos", ["Slime Fungico", "Sapo de Esporos"]),
            new("Salao Micelial", ["Aranha Luminescente", "Miconide Guardiao"]),
            new("Nucleo Fungico Profundo", ["Ent Fungico", "Miconide Guardiao", "Sapo de Esporos"])
        ],
        [BiomeType.Swamp] =
        [
            new("Tuneis do Lodo", ["Sapo Gigante Venenoso", "Sanguessuga Abissal"]),
            new("Cripta Afogada", ["Esqueleto Afogado", "Espectro do Pantano"]),
            new("Abismo das Hidras", ["Hidra do Lodo", "Espectro do Pantano", "Esqueleto Afogado"])
        ],
        [BiomeType.Savanna] =
        [
            new("Toca das Cobras", ["Cobra Real da Savana", "Hiena Cacadora"]),
            new("Esconderijo Nomade", ["Bandido Nomade", "Lobo das Estepes"]),
            new("Covil dos Reis da Savana", ["Leao Dourado Alfa", "Bandido Nomade"])
        ],
        [BiomeType.Jungle] =
        [
            new("Gruta Peconhenta", ["Aranha da Selva", "Naja Esmeralda"]),
            new("Raizes Carnivoras", ["Planta Carnivora Gigante", "Slime Tropical"]),
            new("Templo dos Jaguares", ["Jaguar Sombrio", "Ent da Selva", "Naja Esmeralda"])
        ],
        [BiomeType.Desert] =
        [
            new("Ninho dos Escorpioes", ["Escorpiao Escarlate", "Golem de Areia"]),
            new("Catacumbas do Farao", ["Mumia do Farao", "Basilisco das Dunas"]),
            new("Camara da Tempestade", ["Serpe da Tempestade", "Mumia do Farao", "Golem de Areia"])
        ],
        [BiomeType.CursedGraveyard] =
        [
            new("Ossuario Profanado", ["Esqueleto da Cripta", "Morcego Sanguinario"]),
            new("Catacumbas dos Espectros", ["Espectro da Lapide", "Gargula da Tumba"]),
            new("Cripta do Vampiro e Lich", ["Vampiro Aristocrata", "Lich Errante"])
        ],
        [BiomeType.Tundra] =
        [
            new("Gruta de Geada", ["Slime da Neve", "Lobo Glacial"]),
            new("Caverna dos Yetis", ["Yeti Glacial", "Elemental de Geada"]),
            new("Santuario da Nevasca", ["Valquiria da Nevasca", "Yeti Glacial", "Elemental de Geada"])
        ],
        [BiomeType.FrozenPeaks] =
        [
            new("Caverna de Gelo", ["Aranha de Geada", "Slime da Nevasca"]),
            new("Salao Permafrost", ["Golem de Gelo", "Urso Polar Alfa"]),
            new("Covil dos Dragoes de Gelo", ["Dragao de Gelo", "Golem de Gelo"])
        ],
        [BiomeType.CrystalCavern] =
        [
            new("Veio de Quartzo", ["Aranha de Cristal", "Slime Prismatico"]),
            new("Camara de Ametista", ["Golem de Quartzo", "Elemental de Cristal"]),
            new("Coracao Cristalino", ["Serpe Cristalina", "Sentinela de Ametista"])
        ],
        [BiomeType.Volcano] =
        [
            new("Tuneis de Brasa", ["Slime de Magma", "Aranha de Magma"]),
            new("Forja Subterranea", ["Salamandra de Magma", "Gargula Vulcanica"]),
            new("Caldeira dos Dragoes Igneos", ["Dragao Jovem Igneo", "Colosso de Obsidiana"])
        ],
        [BiomeType.Ashlands] =
        [
            new("Furna Carbonizada", ["Esqueleto Carbonizado", "Lobo das Cinzas"]),
            new("Salao de Brasa", ["Elemental de Fogo", "Cavaleiro das Cinzas"]),
            new("Abismo das Cinzas", ["Demonio das Cinzas", "Fenix das Cinzas"])
        ],
        [BiomeType.ArcaneRuins] =
        [
            new("Cofre Runico", ["Slime Arcano", "Sentinela Runica"]),
            new("Arquivo Proibido", ["Arquimago Esquecido", "Gargula Arcana"]),
            new("Nucleo Estelar Profundo", ["Lich das Reliquias", "Automato Estelar"])
        ],
        [BiomeType.CorruptedAbyss] =
        [
            new("Fenda do Vazio", ["Aranha do Vazio", "Cavaleiro do Abismo"]),
            new("Salao Carmesim", ["Vampiro Abissal", "Devorador do Vazio"]),
            new("Trono do Eclipse", ["Dragao do Eclipse", "Lorde Demonio Menor"])
        ],
        [BiomeType.PvpFrontier] =
        [
            new("Tuneis dos Corsarios", ["Corsario da Fronteira", "Lobo Sombrio de Guerra"]),
            new("Bunker Mercenario", ["Mercenario das Cinzas", "Cacador Renegado"]),
            new("Fortaleza Subterranea", ["Cavaleiro Renegado", "Samurai Renegado"])
        ]
    };

    private static readonly Dictionary<BiomeType, HuntTemplate> ElevatedHuntsByBiome = new()
    {
        [BiomeType.Plains] = new("Atalaia das Planicies", ["Bandido das Estradas", "Morcego das Colinas"]),
        [BiomeType.CherryBlossom] = new("Pagode das Cerejeiras", ["Samurai Espectral", "Coruja das Cerejeiras"]),
        [BiomeType.Forest] = new("Copa das Sentinelas", ["Coruja Espectral", "Aranha das Copas"]),
        [BiomeType.MushroomGrove] = new("Cume Bioluminescente", ["Vaga-Lume Gigante", "Miconide Guardiao"]),
        [BiomeType.Swamp] = new("Torre do Pantano", ["Espectro do Pantano", "Hidra do Lodo"]),
        [BiomeType.Savanna] = new("Mirante da Savana", ["Bandido Nomade", "Leao Dourado Alfa"]),
        [BiomeType.Jungle] = new("Zigurrate da Selva", ["Jaguar Sombrio", "Naja Esmeralda"]),
        [BiomeType.Desert] = new("Pinaculo das Dunas", ["Serpe da Tempestade", "Espirito da Miragem"]),
        [BiomeType.CursedGraveyard] = new("Campanario Sombrio", ["Gargula da Tumba", "Vampiro Aristocrata"]),
        [BiomeType.Tundra] = new("Bastiao da Nevasca", ["Valquiria da Nevasca", "Elemental de Geada"]),
        [BiomeType.FrozenPeaks] = new("Ninho Boreal", ["Dragao de Gelo", "Golem de Gelo"]),
        [BiomeType.CrystalCavern] = new("Pinaculo de Cristal", ["Sentinela de Ametista", "Serpe Cristalina"]),
        [BiomeType.Volcano] = new("Cratera das Gargulas", ["Gargula Vulcanica", "Dragao Jovem Igneo"]),
        [BiomeType.Ashlands] = new("Torre da Fenix", ["Fenix das Cinzas", "Cavaleiro das Cinzas"]),
        [BiomeType.ArcaneRuins] = new("Observatorio Runico", ["Arquimago Esquecido", "Automato Estelar"]),
        [BiomeType.CorruptedAbyss] = new("Bastiao do Eclipse", ["Dragao do Eclipse", "Cavaleiro do Abismo"]),
        [BiomeType.PvpFrontier] = new("Torre dos Renegados", ["Cacador Renegado", "Samurai Renegado"])
    };

    public static (MacroPoiKind Kind, int AnchorX, int AnchorY) EvaluateMacroPoi(int macroX, int macroY, int seed)
    {
        // Macro-regiões de 96×96 tiles: ~58% geram um grande Polo (Masmorra Profunda 4 andares, Torre 3 andares ou Forte)
        var h = Hash01(macroX * 73 + 11, macroY * 139 + 29, seed ^ 0x4A2B7C11);
        if (h < 0.42)
            return (MacroPoiKind.None, 0, 0);

        var offX = 24 + (int)(Hash01(macroX * 19, macroY * 37, seed ^ 0x112233) * 48);
        var offY = 24 + (int)(Hash01(macroX * 41, macroY * 23, seed ^ 0x445566) * 48);
        var ax = (macroX * MacroCellSize) + offX;
        var ay = (macroY * MacroCellSize) + offY;

        if (h >= 0.72)
            return (MacroPoiKind.DeepDungeon, ax, ay);
        if (h >= 0.56)
            return (MacroPoiKind.WatchTower, ax, ay);
        return (MacroPoiKind.FortifiedCamp, ax, ay);
    }

    public static (MicroPoiKind Kind, int AnchorX, int AnchorY) EvaluateMicroPoi(int cellX, int cellY, int seed)
    {
        // Entre grandes dungeons, ~48% das células intermediárias de 48×48 tiles recebem uma estrutura menor!
        var h = Hash01(cellX * 59 + 17, cellY * 97 + 31, seed ^ 0x6C8E19A3);
        if (h < 0.52)
            return (MicroPoiKind.None, 0, 0);

        var offX = 12 + (int)(Hash01(cellX * 31, cellY * 13, seed ^ 0x778899) * 24);
        var offY = 12 + (int)(Hash01(cellX * 17, cellY * 43, seed ^ 0xAABBCC) * 24);
        var ax = (cellX * HuntCellSize) + offX;
        var ay = (cellY * HuntCellSize) + offY;

        if (h >= 0.86) return (MicroPoiKind.ShallowDen, ax, ay);
        if (h >= 0.74) return (MicroPoiKind.HunterCamp, ax, ay);
        if (h >= 0.63) return (MicroPoiKind.RoadsideShrine, ax, ay);
        return (MicroPoiKind.AncientRuin, ax, ay);
    }

    public static HuntZoneInfo ResolveHuntAt(int x, int y, int z, BiomeType biome, int seed)
    {
        var effectiveBiome = biome == BiomeType.Town ? BiomeType.Plains : biome;
        var cellX = FloorDiv(x, HuntCellSize);
        var cellY = FloorDiv(y, HuntCellSize);
        var centerX = (cellX * HuntCellSize) + (HuntCellSize / 2);
        var centerY = (cellY * HuntCellSize) + (HuntCellSize / 2);

        var macroX = FloorDiv(x, MacroCellSize);
        var macroY = FloorDiv(y, MacroCellSize);
        var (macroKind, _, _) = EvaluateMacroPoi(macroX, macroY, seed);
        var (microKind, _, _) = EvaluateMicroPoi(cellX, cellY, seed);

        HuntTemplate picked;
        if (z < 0)
        {
            var tiers = UndergroundHuntsByBiome.TryGetValue(effectiveBiome, out var uFound)
                ? uFound
                : UndergroundHuntsByBiome[BiomeType.Plains];
            var depthIdx = Math.Clamp(Math.Abs(z) - 1, 0, tiers.Length - 1);
            picked = tiers[depthIdx];
        }
        else if (z > 0)
        {
            picked = ElevatedHuntsByBiome.TryGetValue(effectiveBiome, out var eFound)
                ? eFound
                : ElevatedHuntsByBiome[BiomeType.Plains];
        }
        else
        {
            var list = SurfaceHuntsByBiome.TryGetValue(effectiveBiome, out var sFound)
                ? sFound
                : SurfaceHuntsByBiome[BiomeType.Plains];
            var idx = Math.Abs(HashInt(cellX, cellY, seed ^ ((int)effectiveBiome * 397))) % list.Length;
            picked = list[idx];
        }

        var huntId = $"hunt_{effectiveBiome}_{cellX}_{cellY}_z{z}".ToLowerInvariant();
        return new HuntZoneInfo(
            huntId,
            picked.Name,
            effectiveBiome,
            z,
            cellX,
            cellY,
            centerX,
            centerY,
            HuntCellSize / 2,
            picked.Species,
            macroKind,
            microKind);
    }

    private static int FloorDiv(int value, int divisor)
    {
        var q = value / divisor;
        var r = value % divisor;
        if (r != 0 && ((r < 0) != (divisor < 0))) q--;
        return q;
    }

    private static int HashInt(int x, int y, int seed)
    {
        unchecked
        {
            var h = (x * 374761393) ^ (y * 668265263) ^ (seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    private static double Hash01(int x, int y, int seed) =>
        (HashInt(x, y, seed) & 0x7FFFFFFF) / (double)0x7FFFFFFF;
}
