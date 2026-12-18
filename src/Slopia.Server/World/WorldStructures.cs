using Slopia.Core.Models;

namespace Slopia.Server.World;

public enum StructureKind : byte
{
    City = 0,
    Dungeon = 1,
    Raid = 2,
    CityRuins = 3,
    EnemyVillage = 4,
    AnimeGameLandmark = 5,
    RoadsideInn = 6,
    AbandonedMine = 7,
    SacredShrine = 8,
    Lighthouse = 9,
    MegalithCircle = 10,
    DesertOasis = 11
}

public sealed record WorldWaystoneInfo(
    string Id,
    string Name,
    WaystoneKind Kind,
    int X,
    int Y,
    int Z,
    string RegionLabel,
    int RecommendedLevel)
{
    public WaystoneDto ToDto(bool discovered) =>
        new(Id, Name, Kind, X, Y, Z, RegionLabel, RecommendedLevel, discovered);
}

public sealed record WorldStructureInfo(
    string Id,
    string Name,
    StructureKind Kind,
    int CenterX,
    int CenterY,
    int RadiusX,
    int RadiusY,
    int MinZ,
    int MaxZ,
    BiomeType ThemeBiome,
    int RecommendedLevel,
    string LorePlaque,
    bool GrantsHealingRest = false,
    string? WaystoneId = null,
    string? DungeonTierId = null,
    string? RaidId = null);

public sealed record WorldChestSpawn(
    string ChestId,
    int X,
    int Y,
    int Z,
    int RewardLevel,
    BiomeType ThemeBiome,
    bool RequiresGuards,
    int GuardCount,
    string StructureName);

public sealed record WorldBossSpawn(
    string BossKey,
    string Name,
    char Glyph,
    string ColorHex,
    int X,
    int Y,
    int Z,
    int Level,
    BiomeType ThemeBiome,
    bool IsRaidBoss,
    string? RaidId,
    string? DungeonTierId,
    string StructureName);

public sealed record EnemyVillageTemplate(
    string Id,
    string Name,
    int CenterX,
    int CenterY,
    BiomeType ThemeBiome,
    int BaseLevel,
    string RaiderName,
    char RaiderGlyph,
    string RaiderColor,
    string ChieftainName,
    char ChieftainGlyph);

/// <summary>
/// Registro determinístico de TODAS as estruturas arquitetonicamente únicas do Mundo de Slopia:
/// - 3 Cidades com identidade própria (Vila de Slopia medieval, Bastilha do Sol em terraços solares, Cidadela Astral concêntrica)
/// - 10 Masmorras físicas integradas ao mapa com 5 arquiteturas temáticas distintas (Labirinto Orgânico, Pirâmide, Fortaleza Glacial, Forja de Lava e Catedral/Observatório)
/// - 4 Raides Endgame monumentais com arenas exclusivas (Caldeira de Magma, Relógio Temporal, Catedral do Eclipse e Trono Cósmico)
/// - 4 Ruínas de Cidades complexas com quarteirões desmoronados e catacumbas multi-sala (Z=-1)
/// - 12 Estruturas de homenagem aos animes e jogos de inspiração com layouts detalhados e multi-andar
/// - Estruturas extras de ambientação (Estalagem de 3 níveis, Mina ramificada, Oásis em meia-lua com tendas, Círculo Megalítico duplo)
/// - 6 Aldeias de Inimigos dinâmicas que se expandem com o tempo (Estágios 1..5)
/// - Pedras de Teleporte (Waystones) em todas as cidades, masmorras e raides!
/// </summary>
public sealed class WorldStructureRegistry
{
    public IReadOnlyList<CityHubInfo> Cities { get; }
    public IReadOnlyList<WorldStructureInfo> Structures { get; }
    public IReadOnlyList<WorldWaystoneInfo> Waystones { get; }
    public IReadOnlyList<WorldChestSpawn> ChestSpawns { get; }
    public IReadOnlyList<WorldBossSpawn> BossSpawns { get; }
    public IReadOnlyList<EnemyVillageTemplate> EnemyVillages { get; }

    private readonly Dictionary<string, WorldWaystoneInfo> _waystonesById;
    private readonly Dictionary<(int X, int Y, int Z), TileType> _staticBlueprintTiles = new();
    private readonly Dictionary<(int X, int Y, int Z), GridPos3D> _stairLinks = new();
    private readonly Dictionary<(int X, int Y, int Z), WorldStructureInfo> _plaqueTiles = new();
    private readonly Dictionary<(int X, int Y, int Z), BiomeType> _overrideBiomes = new();

    public WorldStructureRegistry(int seed, int baseWidth, int baseHeight)
    {
        var rng = new Random(seed ^ 0x4F1BBCDC);
        var midY = baseHeight / 2;

        // 1. Três Cidades Seguras com plantas únicas e amplo espaçamento natural entre regiões
        var townSpawn = new GridPos(18, midY);
        var centralSpawn = new GridPos(128, midY - 16);
        var easternSpawn = new GridPos(238, midY + 14);

        Cities =
        [
            new("vila_slopia", "Vila de Slopia", townSpawn, townSpawn.X - 21, townSpawn.X + 21, townSpawn.Y - 17, townSpawn.Y + 17),
            new("bastilha_sol", "Bastilha do Sol", centralSpawn, centralSpawn.X - 19, centralSpawn.X + 19, centralSpawn.Y - 15, centralSpawn.Y + 15),
            new("cidadela_astral", "Cidadela Astral", easternSpawn, easternSpawn.X - 19, easternSpawn.X + 19, easternSpawn.Y - 15, easternSpawn.Y + 15)
        ];

        var structures = new List<WorldStructureInfo>();
        var waystones = new List<WorldWaystoneInfo>();
        var chests = new List<WorldChestSpawn>();
        var bosses = new List<WorldBossSpawn>();
        var enemyVillages = new List<EnemyVillageTemplate>();

        // --- 3 CIDADES COM ARQUITETURA EXCLUSIVA ---
        foreach (var city in Cities)
        {
            var wsId = $"ws_{city.Id}";
            var wsX = city.Spawn.X;
            var wsY = city.Spawn.Y + 2;
            waystones.Add(new WorldWaystoneInfo(wsId, city.Name, WaystoneKind.City, wsX, wsY, 0, city.Name, city.Id == "vila_slopia" ? 1 : (city.Id == "bastilha_sol" ? 20 : 50)));
            var sInfo = new WorldStructureInfo(
                city.Id,
                city.Name,
                StructureKind.City,
                city.Spawn.X,
                city.Spawn.Y,
                (city.MaxX - city.MinX) / 2,
                (city.MaxY - city.MinY) / 2,
                MinZ: city.Id == "vila_slopia" ? -2 : -1,
                MaxZ: 2,
                ThemeBiome: BiomeType.Town,
                RecommendedLevel: city.Id == "vila_slopia" ? 1 : (city.Id == "bastilha_sol" ? 20 : 50),
                LorePlaque: city.Id switch
                {
                    "vila_slopia" => "Vila de Slopia — Capital medieval arborizada! Explore a Taverna (Z:+1), a Biblioteca, as 4 Torres de Vigia ligadas pela muralha (Z:+1/+2) e os Esgotos (Z:-1).",
                    "bastilha_sol" => "Bastilha do Sol — Fortaleza dourada em terracos com canal de oasis interno, Templo Solar elevado (Z:+1), Forja de Kael e Cripta Solar (Z:-1).",
                    _ => "Cidadela Astral — Bastiao concentrico de cristal arcano! Suba a Espiral Astral (Z:+1 Biblioteca -> Z:+2 Observatorio Estelar) ou explore a Camara Subterranea (Z:-1)."
                },
                GrantsHealingRest: true,
                WaystoneId: wsId);
            structures.Add(sInfo);

            if (city.Id == "vila_slopia")
                StampVilaDeSlopia(city, sInfo, wsX, wsY, chests);
            else if (city.Id == "bastilha_sol")
                StampBastilhaDoSol(city, sInfo, wsX, wsY, chests);
            else
                StampCidadelaAstral(city, sInfo, wsX, wsY, chests);

            ValidateCityCoherence(city);
        }

        // --- 10 MASMORRAS FÍSICAS INTEGRADAS AO MAPA (ESPAÇADAS NATURALMENTE PELO CONTINENTE!) ---
        (int X, int Y)[] dungeonAnchors =
        [
            (74, midY - 46),    // Lv 1-10: Cripta da Floresta Musgosa
            (88, midY + 58),    // Lv 11-20: Fosso do Pantano Putrido
            (168, midY - 66),   // Lv 21-30: Templo das Dunas Calcinadas (Piramide!)
            (-68, midY - 54),   // Lv 31-40: Cidadela da Geada Eterna (Fortaleza Glacial!)
            (188, midY + 74),   // Lv 41-50: Forja dos Ecos Vulcanicos (Forja sobre Lava!)
            (-104, midY + 64),  // Lv 51-60: Observatorio do Tempo Fraturado (Observatorio Estelar!)
            (284, midY - 76),   // Lv 61-70: Cavernas do Abismo Carmesim (Forja/Caldeira!)
            (-144, midY - 18),  // Lv 71-80: Catedral do Eclipse Silencioso (Catedral Gotica!)
            (296, midY + 74),   // Lv 81-90: Pinaculo da Tempestade Arcana (Pinaculo!)
            (342, midY + 8)     // Lv 91-100: Camara do Genesis de Slopia (Santuario Primordial!)
        ];

        for (var i = 0; i < EndgameCatalog.DungeonTiers.Count; i++)
        {
            var tier = EndgameCatalog.DungeonTiers[i];
            var (ax, ay) = dungeonAnchors[i];
            ax += rng.Next(-4, 5);
            ay += rng.Next(-4, 5);

            var wsId = $"ws_{tier.Id}";
            var wsX = ax;
            var wsY = ay + 8;
            waystones.Add(new WorldWaystoneInfo(
                wsId,
                $"{tier.Name} (Nv.{tier.BracketMin}-{tier.BracketMax})",
                WaystoneKind.Dungeon,
                wsX,
                wsY,
                0,
                tier.Name,
                tier.BracketMin));

            var sInfo = new WorldStructureInfo(
                tier.Id,
                $"{tier.Name} (Nv.{tier.BracketMin}-{tier.BracketMax})",
                StructureKind.Dungeon,
                ax,
                ay,
                RadiusX: 22,
                RadiusY: 16,
                MinZ: -2,
                MaxZ: 1,
                ThemeBiome: tier.ThemeBiome,
                RecommendedLevel: tier.BracketMin,
                LorePlaque: $"[MASMORRA Nv.{tier.BracketMin}-{tier.BracketMax}] {tier.Name}: {tier.Lore} Explore o complexo subterraneo (Z:-1) e desafie {tier.BossName} na camara profunda (Z:-2)!",
                WaystoneId: wsId,
                DungeonTierId: tier.Id);
            structures.Add(sInfo);

            StampUniquePhysicalDungeon(tier, i, sInfo, ax, ay, wsX, wsY, chests, bosses);
        }

        // --- 4 RAIDES ENDGAME FÍSICAS COM ARENAS EXCLUSIVAS ---
        (int X, int Y, BiomeType Biome)[] raidAnchors =
        [
            (212, midY - 96, BiomeType.Volcano),          // Raid Lv.40: Cidadela das Cinzas
            (-156, midY + 88, BiomeType.ArcaneRuins),     // Raid Lv.60: Abismo do Crono-Arquivista
            (-184, midY - 92, BiomeType.CorruptedAbyss),  // Raid Lv.80: Santuario do Eclipse Eterno
            (378, midY - 26, BiomeType.CorruptedAbyss)    // Raid Lv.100: Trono do Devorador de Mundos
        ];

        for (var i = 0; i < EndgameCatalog.Raids.Count; i++)
        {
            var raid = EndgameCatalog.Raids[i];
            var (rx, ry, rBiome) = raidAnchors[i];
            rx += rng.Next(-3, 4);
            ry += rng.Next(-3, 4);

            var wsId = $"ws_{raid.Id}";
            var wsX = rx;
            var wsY = ry + 10;
            waystones.Add(new WorldWaystoneInfo(
                wsId,
                $"[RAIDE Nv.{raid.RecommendedLevel}] {raid.Name}",
                WaystoneKind.Raid,
                wsX,
                wsY,
                0,
                raid.Name,
                raid.RecommendedLevel));

            var sInfo = new WorldStructureInfo(
                raid.Id,
                $"[RAIDE Nv.{raid.RecommendedLevel}] {raid.Name}",
                StructureKind.Raid,
                rx,
                ry,
                RadiusX: 20,
                RadiusY: 16,
                MinZ: -2,
                MaxZ: 1,
                ThemeBiome: rBiome,
                RecommendedLevel: raid.RecommendedLevel,
                LorePlaque: $"[RAIDE ENDGAME Nv.{raid.RecommendedLevel}] {raid.Name} ({raid.MinPlayersRecommended}-{raid.MaxPlayersRecommended} jogadores): {raid.Lore} Desca as escadarias monumentais (>) ate a Arena de {raid.BossName}!",
                WaystoneId: wsId,
                RaidId: raid.Id);
            structures.Add(sInfo);

            StampUniquePhysicalRaid(raid, i, sInfo, rx, ry, wsX, wsY, chests, bosses);
        }

        // --- 4 RUÍNAS DE CIDADES ANTIGAS COMPLEXAS (ESPALHADAS COM FOLGA!) ---
        var ruinSpecs = new (string Id, string Name, int X, int Y, BiomeType Biome, int Lv, string Lore)[]
        {
            ("ruin_valoria", "Ruinas de Valoria", 90, midY - 24, BiomeType.Plains, 8, "Antiga capital comercial tomada pelo mato. Quarteiroes partidos e catacumbas de duas alas (Z:-1) escondem tesouros antigos."),
            ("ruin_eld", "Cidade Submersa de Eld", 122, midY + 64, BiomeType.Swamp, 18, "Avenidas inundadas, pontes partidas e criptas submersas (Z:-1) de um porto engolido pelo pantano."),
            ("ruin_solaris", "Metropole Calcinada das Dunas", 184, midY - 34, BiomeType.Desert, 28, "Aquedutos partidos, templos soterrados e cofres de arenito de um imperio esquecido no deserto."),
            ("ruin_boreal", "Bastiao Congelado de Nord", -52, midY - 84, BiomeType.Tundra, 38, "Quartel-general arruinado sob nevascas eternas, com calabouco subterraneo intacto (Z:-1).")
        };

        for (var i = 0; i < ruinSpecs.Length; i++)
        {
            var r = ruinSpecs[i];
            var sInfo = new WorldStructureInfo(
                r.Id, r.Name, StructureKind.CityRuins, r.X, r.Y, 14, 11, -1, 0, r.Biome, r.Lv, r.Lore);
            structures.Add(sInfo);
            StampComplexCityRuins(sInfo, i, chests);
        }

        // --- 12 ESTRUTURAS COMPLEXAS DE HOMENAGEM AOS ANIMES E JOGOS DE INSPIRACAO ---
        StampAnimeAndGameLandmarks(midY, structures, waystones, chests);

        // --- ESTRUTURAS EXTRAS DE AMBIENTAÇÃO DETALHADAS ---
        StampAtmosphericStructures(midY, structures, chests);

        // Valida todas as portas estáticas (cidades, masmorras, marcos e estruturas) para nenhuma abrir em parede ou obstáculo!
        ValidateAllStaticDoors();

        // --- 6 ALDEIAS DE INIMIGOS QUE SE EXPANDEM COM O TEMPO (DISTRIBUÍDAS ORGANICAMENTE!) ---
        enemyVillages.AddRange(
        [
            new("vil_goblin_leste", "Aldeia Goblin do Bosque", 72, midY + 26, BiomeType.Forest, 3, "Guerreiro Goblin", 'g', "#FF7755", "Chefe Goblin Presa-de-Ferro", 'G'),
            new("vil_bandidos_savana", "Fortim dos Bandidos da Savana", 112, midY - 48, BiomeType.Savanna, 16, "Corsario da Savana", 'B', "#E59844", "Capitao Bandido Varek", 'K'),
            new("vil_orc_pantano", "Acampamento dos Guerreiros do Lodo", 156, midY + 38, BiomeType.Swamp, 22, "Bruto do Pantano", 'O', "#66DD77", "Senhor de Guerra Grash", 'H'),
            new("vil_culto_cemiterio", "Vila dos Cultistas da Lapide", -46, midY + 42, BiomeType.CursedGraveyard, 32, "Acolito Sombrio", 'S', "#AA66FF", "Sumo-Cultista Malakor", 'M'),
            new("vil_geada_norte", "Cla dos Invasores da Nevasca", -92, midY - 68, BiomeType.Tundra, 40, "Invasor Glacial", 'Y', "#88CCFF", "Jarl do Gelo Skarn", 'D'),
            new("vil_cinzas_sul", "Bastiao da Legiao das Cinzas", 218, midY + 48, BiomeType.Ashlands, 56, "Soldado das Cinzas", 'D', "#FF5533", "Comandante Igneo Kaelen", 'M')
        ]);

        foreach (var ev in enemyVillages)
        {
            structures.Add(new WorldStructureInfo(
                ev.Id,
                ev.Name,
                StructureKind.EnemyVillage,
                ev.CenterX,
                ev.CenterY,
                RadiusX: 11,
                RadiusY: 11,
                MinZ: 0,
                MaxZ: 1,
                ThemeBiome: ev.ThemeBiome,
                RecommendedLevel: ev.BaseLevel,
                LorePlaque: $"[ALDEIA INIMIGA] {ev.Name} — Esta aldeia hostil tenta expandir suas palicadas e postos conforme o tempo passa! Derrote seus guerreiros e o Chefe ({ev.ChieftainName}) para conter o avanco!"));
        }

        Structures = structures;
        Waystones = waystones;
        ChestSpawns = chests;
        BossSpawns = bosses;
        EnemyVillages = enemyVillages;
        _waystonesById = waystones.ToDictionary(w => w.Id, StringComparer.OrdinalIgnoreCase);
    }

    public bool TryGetStaticTile(int x, int y, int z, out TileType tile) =>
        _staticBlueprintTiles.TryGetValue((x, y, z), out tile);

    public bool TryGetBiomeOverride(int x, int y, int z, out BiomeType biome) =>
        _overrideBiomes.TryGetValue((x, y, z), out biome);

    public bool TryGetStairLink(int x, int y, int z, out GridPos3D destination) =>
        _stairLinks.TryGetValue((x, y, z), out destination);

    public IReadOnlyDictionary<(int X, int Y, int Z), GridPos3D> GetAllStairLinks() => _stairLinks;

    public IEnumerable<(int X, int Y, TileType Tile)> EnumerateStaticTilesInBounds(int minX, int minY, int maxX, int maxY, int z)
    {
        foreach (var kv in _staticBlueprintTiles)
        {
            if (kv.Key.Z == z && kv.Key.X >= minX && kv.Key.X <= maxX && kv.Key.Y >= minY && kv.Key.Y <= maxY)
                yield return (kv.Key.X, kv.Key.Y, kv.Value);
        }
    }

    public WorldWaystoneInfo? GetWaystoneById(string id) =>
        _waystonesById.TryGetValue(id, out var ws) ? ws : null;

    public WorldWaystoneInfo? FindNearestWaystone(int x, int y, int z, int maxManhattanDist)
    {
        WorldWaystoneInfo? best = null;
        var bestDist = int.MaxValue;
        foreach (var ws in Waystones)
        {
            if (ws.Z != z) continue;
            var d = Math.Abs(ws.X - x) + Math.Abs(ws.Y - y);
            if (d <= maxManhattanDist && d < bestDist)
            {
                bestDist = d;
                best = ws;
            }
        }
        return best;
    }

    public WorldStructureInfo? FindStructureAt(int x, int y, int z)
    {
        foreach (var s in Structures)
        {
            if (z < s.MinZ || z > s.MaxZ) continue;
            if (Math.Abs(x - s.CenterX) <= s.RadiusX && Math.Abs(y - s.CenterY) <= s.RadiusY)
                return s;
        }
        return null;
    }

    public WorldStructureInfo? FindNearbyPlaqueOrRest(int x, int y, int z, int maxDist = 2)
    {
        for (var dy = -maxDist; dy <= maxDist; dy++)
        {
            for (var dx = -maxDist; dx <= maxDist; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > maxDist) continue;
                if (_plaqueTiles.TryGetValue((x + dx, y + dy, z), out var s))
                    return s;
            }
        }
        return null;
    }

    // ===================== HELPERS DE CONSTRUÇÃO =====================

    private void SetTile(int x, int y, int z, TileType tile, BiomeType? biome = null)
    {
        _staticBlueprintTiles[(x, y, z)] = tile;
        if (biome.HasValue)
            _overrideBiomes[(x, y, z)] = biome.Value;
    }

    private void FillRect(int x1, int y1, int x2, int y2, int z, TileType tile, BiomeType? biome = null)
    {
        for (var y = y1; y <= y2; y++)
            for (var x = x1; x <= x2; x++)
                SetTile(x, y, z, tile, biome);
    }

    private void DrawHollowRect(int x1, int y1, int x2, int y2, int z, TileType wallTile, TileType floorTile, BiomeType? biome = null)
    {
        for (var y = y1; y <= y2; y++)
        {
            for (var x = x1; x <= x2; x++)
            {
                var border = x == x1 || x == x2 || y == y1 || y == y2;
                SetTile(x, y, z, border ? wallTile : floorTile, biome);
            }
        }
    }

    private void FillCircle(int cx, int cy, int radius, int z, TileType tile, BiomeType? biome = null)
    {
        var r2 = radius * radius;
        for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius; dx <= radius; dx++)
                if ((dx * dx) + (dy * dy) <= r2)
                    SetTile(cx + dx, cy + dy, z, tile, biome);
    }

    private void DrawRing(int cx, int cy, int radius, int z, TileType tile, BiomeType? biome = null)
    {
        var rOut = (radius + 0.45) * (radius + 0.45);
        var rIn = Math.Max(0, radius - 0.85) * Math.Max(0, radius - 0.85);
        for (var dy = -radius - 1; dy <= radius + 1; dy++)
        {
            for (var dx = -radius - 1; dx <= radius + 1; dx++)
            {
                var d2 = (dx * dx) + (dy * dy);
                if (d2 <= rOut && d2 >= rIn)
                    SetTile(cx + dx, cy + dy, z, tile, biome);
            }
        }
    }

    private void LinkStairs(int x, int y, int lowZ, int highZ, int landingDx = 0, int landingDy = 1)
    {
        SetTile(x, y, lowZ, TileType.StairsUp);
        SetTile(x, y, highZ, TileType.StairsDown);
        _stairLinks[(x, y, lowZ)] = new GridPos3D(x + landingDx, y + landingDy, highZ);
        _stairLinks[(x, y, highZ)] = new GridPos3D(x + landingDx, y + landingDy, lowZ);
    }

    private void LinkHoleDown(int x, int y, int topZ, int bottomZ, int landingDx = 0, int landingDy = 1)
    {
        SetTile(x, y, topZ, TileType.StairsDown);
        SetTile(x, y, bottomZ, TileType.StairsUp);
        _stairLinks[(x, y, topZ)] = new GridPos3D(x + landingDx, y + landingDy, bottomZ);
        _stairLinks[(x, y, bottomZ)] = new GridPos3D(x + landingDx, y + landingDy, topZ);
    }

    // ===================== 3 CIDADES COM IDENTIDADE PRÓPRIA =====================

    private void StampVilaDeSlopia(CityHubInfo city, WorldStructureInfo info, int wsX, int wsY, List<WorldChestSpawn> chests)
    {
        var cx = city.Spawn.X; var cy = city.Spawn.Y;
        var minX = city.MinX; var maxX = city.MaxX;
        var minY = city.MinY; var maxY = city.MaxY;

        // Grande muralha fortificada (43×35) + 4 portões largos de 3 tiles + avenidas amplas de 3 tiles!
        DrawHollowRect(minX, minY, maxX, maxY, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
        for (var d = -1; d <= 1; d++)
        {
            for (var x = minX; x <= maxX; x++) SetTile(x, cy + d, 0, TileType.Road, BiomeType.Town);
            for (var y = minY; y <= maxY; y++) SetTile(cx + d, y, 0, TileType.Road, BiomeType.Town);
        }

        // Guaritas laterais simétricas nos 4 portões
        SetTile(minX + 1, cy - 2, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(minX + 1, cy + 2, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(maxX - 1, cy - 2, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(maxX - 1, cy + 2, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(cx - 2, minY + 1, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(cx + 2, minY + 1, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(cx - 2, maxY - 1, 0, TileType.StoneWall, BiomeType.Town);
        SetTile(cx + 2, maxY - 1, 0, TileType.StoneWall, BiomeType.Town);

        // Praça Central Monumental (cx-6..cx+6, cy-5..cy+5) com Fonte, Waystone e 4 Canteiros Planejados 2×2!
        FillRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx, cy - 1, 0, TileType.Fountain, BiomeType.Town);
        _plaqueTiles[(cx, cy - 1, 0)] = info;
        SetTile(wsX, wsY, 0, TileType.Waystone, BiomeType.Town);
        SetTile(cx, cy, 0, TileType.TownFloor, BiomeType.Town);

        // 4 Jardins ornamentais 2×2 coerentes (grama + flores nos cantos da praça, nunca flor solta em piso!)
        (int Jx, int Jy)[] plazaGardens = [(cx - 5, cy - 4), (cx + 4, cy - 4), (cx - 5, cy + 3), (cx + 4, cy + 3)];
        foreach (var (jx, jy) in plazaGardens)
        {
            FillRect(jx, jy, jx + 1, jy + 1, 0, TileType.Grass, BiomeType.Town);
            SetTile(jx, jy, 0, TileType.FlowerBed, BiomeType.Town);
            SetTile(jx + 1, jy + 1, 0, TileType.FlowerBed, BiomeType.Town);
        }

        // Quarteirão NW: Grande Mercado de Aldo + Galeria Comercial (amplo, limpo, sem plantas soltas!)
        DrawHollowRect(minX + 3, minY + 3, cx - 5, cy - 6, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 5, cy - 9, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 9, cy - 6, 0, TileType.Door, BiomeType.Town);
        // Depósito / Galeria anexa ao Mercado (com corredor livre de 2 tiles até a porta do Mercado!)
        DrawHollowRect(minX + 3, cy - 5, minX + 9, cy - 2, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(minX + 9, cy - 3, 0, TileType.Door, BiomeType.Town);

        // Quarteirão NE: Grande Forja Arcana de Bram (piso de PEDRA + 2 Fornalhas/Bigornas reais — ZERO lava solta!)
        DrawHollowRect(cx + 5, minY + 3, maxX - 3, cy - 6, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
        SetTile(cx + 5, cy - 9, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 9, cy - 6, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 8, minY + 4, 0, TileType.Forge, BiomeType.Town);
        SetTile(cx + 12, minY + 4, 0, TileType.Forge, BiomeType.Town);
        SetTile(maxX - 5, minY + 4, 0, TileType.Campfire, BiomeType.Town);
        // Capela menor a leste (com corredor livre até a porta da Forja!)
        DrawHollowRect(maxX - 9, cy - 5, maxX - 3, cy - 2, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Town);
        SetTile(maxX - 9, cy - 3, 0, TileType.Door, BiomeType.Town);
        SetTile(maxX - 6, cy - 4, 0, TileType.Altar, BiomeType.Town);

        // Quarteirão SW: Taverna do Dragão Adormecido (2 andares limpos) + Bosque/Parque Interno cercado!
        DrawHollowRect(minX + 3, cy + 5, cx - 5, maxY - 3, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 8, cy + 5, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 5, cy + 9, 0, TileType.Door, BiomeType.Town);
        // Lareira da taverna sobre o próprio piso de madeira (renderizador infere HouseFloor sob a fogueira!)
        SetTile(minX + 5, maxY - 5, 0, TileType.Campfire, BiomeType.Town);
        _plaqueTiles[(minX + 5, maxY - 5, 0)] = info;

        // Parque Arborizado do Bairro SW (afastado da porta norte da Taverna, com faixa limpa de grama, flores e árvores!)
        FillRect(minX + 3, cy + 2, minX + 9, cy + 4, 0, TileType.Grass, BiomeType.Town);
        SetTile(minX + 4, cy + 3, 0, TileType.Tree, BiomeType.Town);
        SetTile(minX + 6, cy + 3, 0, TileType.FlowerBed, BiomeType.Town);
        SetTile(minX + 8, cy + 3, 0, TileType.Tree, BiomeType.Town);

        // Quarteirão SE: Quartel da Guarda, Biblioteca Real & Acesso aos Esgotos!
        DrawHollowRect(cx + 5, cy + 5, maxX - 3, maxY - 3, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx + 10, cy + 5, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 5, cy + 9, 0, TileType.Door, BiomeType.Town);
        // Atril de livros interno (Altar #1181) no lugar de estátua externa musgosa dentro da Biblioteca!
        SetTile(maxX - 6, maxY - 6, 0, TileType.Altar, BiomeType.Town);
        _plaqueTiles[(maxX - 6, maxY - 6, 0)] = info;

        // Preserva posições exatas dos 4 NPCs da Vila (Aldo, Bram, Guarda, Erudita)
        SetTile(cx - 2, cy - 2, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx + 3, cy - 2, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx + 5, cy, 0, TileType.Road, BiomeType.Town);
        SetTile(cx, cy - 4, 0, TileType.Road, BiomeType.Town);

        // Z=+1: Passarela completa da muralha + 4 Torres + 2º Andar amplo da Taverna (limpo!) + Z=+2 Mirante!
        for (var x = minX; x <= maxX; x++) { SetTile(x, minY, 1, TileType.TownFloor, BiomeType.Town); SetTile(x, maxY, 1, TileType.TownFloor, BiomeType.Town); }
        for (var y = minY; y <= maxY; y++) { SetTile(minX, y, 1, TileType.TownFloor, BiomeType.Town); SetTile(maxX, y, 1, TileType.TownFloor, BiomeType.Town); }

        DrawHollowRect(minX + 3, cy + 5, cx - 5, maxY - 3, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        LinkStairs(minX + 4, cy + 6, 0, 1, landingDx: 1, landingDy: 0);

        (int Tx, int Ty)[] towers = [(minX + 1, minY + 1), (maxX - 1, minY + 1), (minX + 1, maxY - 1), (maxX - 1, maxY - 1)];
        for (var i = 0; i < towers.Length; i++)
        {
            var (tx, ty) = towers[i];
            FillRect(tx - 1, ty - 1, tx + 1, ty + 1, 1, TileType.TownFloor, BiomeType.Town);
            LinkStairs(tx, ty, 0, 1, landingDx: tx < cx ? 1 : -1, landingDy: 0);
            if (i == 0)
            {
                DrawHollowRect(tx - 1, ty - 1, tx + 2, ty + 2, 2, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
                SetTile(tx + 1, ty + 1, 2, TileType.Monument, BiomeType.Town);
                _plaqueTiles[(tx + 1, ty + 1, 2)] = info;
                LinkStairs(tx + 1, ty, 1, 2, landingDx: 0, landingDy: 1);
            }
        }

        // Z=-1: Esgotos de Slopia (ampliados, com canais cruzados, pontes e descida para Z=-2 Catacumbas!)
        var sewerX = cx + 3;
        var sewerY = maxY - 3;
        SetTile(sewerX - 1, sewerY, 0, TileType.TownFloor, BiomeType.Town);
        DrawHollowRect(cx - 12, cy + 2, cx + 12, maxY - 1, -1, TileType.CaveWall, TileType.DungeonFloor, BiomeType.Town);
        for (var x = cx - 11; x <= cx + 11; x++) SetTile(x, cy + 8, -1, (x == cx || x == cx - 6 || x == cx + 6) ? TileType.Bridge : TileType.Water, BiomeType.Town);
        for (var y = cy + 3; y <= maxY - 2; y++) SetTile(cx - 3, y, -1, (y == cy + 5 || y == cy + 11) ? TileType.Bridge : TileType.Water, BiomeType.Town);
        SetTile(cx - 9, cy + 4, -1, TileType.TreasureChest, BiomeType.Town);
        chests.Add(new WorldChestSpawn($"chest_city_{city.Id}", cx - 9, cy + 4, -1, 3, BiomeType.Plains, RequiresGuards: false, GuardCount: 0, $"{city.Name} (Esgotos)"));
        LinkHoleDown(sewerX, sewerY, 0, -1, landingDx: -1, landingDy: 0);

        // Z=-2: Galerias Profundas dos Esgotos de Slopia (1ª Hunt subterrânea de iniciantes!)
        DrawHollowRect(cx - 10, cy + 4, cx + 10, maxY - 2, -2, TileType.CaveWall, TileType.CaveFloor, BiomeType.Plains);
        SetTile(cx + 7, cy + 12, -2, TileType.TreasureChest, BiomeType.Plains);
        chests.Add(new WorldChestSpawn($"chest_city_deep_{city.Id}", cx + 7, cy + 12, -2, 5, BiomeType.Plains, RequiresGuards: true, GuardCount: 1, $"{city.Name} (Catacumbas Z:-2)"));
        LinkHoleDown(cx - 7, cy + 12, -1, -2, landingDx: 1, landingDy: 0);
    }

    private void StampBastilhaDoSol(CityHubInfo city, WorldStructureInfo info, int wsX, int wsY, List<WorldChestSpawn> chests)
    {
        var cx = city.Spawn.X; var cy = city.Spawn.Y;
        var minX = city.MinX; var maxX = city.MaxX;
        var minY = city.MinY; var maxY = city.MaxY;

        // Grande Fortaleza Solar (39×31) com canal de oásis interno, jardins de palmeiras, Forja Solar e Templo de 3 andares!
        DrawHollowRect(minX, minY, maxX, maxY, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
        for (var d = -1; d <= 1; d++)
        {
            for (var x = minX; x <= maxX; x++) SetTile(x, cy + d, 0, TileType.Road, BiomeType.Town);
            for (var y = minY; y <= maxY; y++) SetTile(cx + d, y, 0, TileType.Road, BiomeType.Town);
        }

        // Canal de água refrescante cruzando os bairros norte com pontes de pedra!
        for (var x = minX + 3; x <= maxX - 3; x++)
            if (Math.Abs(x - cx) >= 5)
                SetTile(x, cy - 6, 0, (Math.Abs(x - cx) == 9 || Math.Abs(x - cx) == 10) ? TileType.Bridge : TileType.Water, BiomeType.Town);

        // Praça Solar Central (cx-5..cx+5, cy-4..cy+4) com Fonte, Braseiros simétricos e Waystone
        FillRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx, cy - 1, 0, TileType.Fountain, BiomeType.Town);
        _plaqueTiles[(cx, cy - 1, 0)] = info;
        SetTile(wsX, wsY, 0, TileType.Waystone, BiomeType.Town);
        SetTile(cx - 4, cy - 3, 0, TileType.Campfire, BiomeType.Town);
        SetTile(cx + 4, cy - 3, 0, TileType.Campfire, BiomeType.Town);
        SetTile(cx - 4, cy + 3, 0, TileType.Campfire, BiomeType.Town);
        SetTile(cx + 4, cy + 3, 0, TileType.Campfire, BiomeType.Town);
        SetTile(cx, cy, 0, TileType.TownFloor, BiomeType.Town);

        // Bazar de Selena (NW) e Grande Forja Solar de Kael (NE — piso de pedra + TileType.Forge!)
        DrawHollowRect(minX + 3, minY + 3, cx - 6, cy - 8, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 6, cy - 10, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 10, cy - 8, 0, TileType.Door, BiomeType.Town);

        DrawHollowRect(cx + 6, minY + 3, maxX - 3, cy - 8, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
        SetTile(cx + 6, cy - 10, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 10, cy - 8, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 10, minY + 4, 0, TileType.Forge, BiomeType.Town);
        SetTile(cx + 14, minY + 4, 0, TileType.Forge, BiomeType.Town);

        // Caravançarai (SW) & Grande Templo Solar (SE)
        DrawHollowRect(minX + 3, cy + 5, cx - 4, maxY - 3, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 8, cy + 5, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 4, cy + 9, 0, TileType.Door, BiomeType.Town);

        DrawHollowRect(cx + 4, cy + 5, maxX - 3, maxY - 3, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx + 8, cy + 5, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 4, cy + 9, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 10, cy + 9, 0, TileType.Altar, BiomeType.Town);
        _plaqueTiles[(cx + 10, cy + 9, 0)] = info;

        // Z=+1: Templo Solar Elevado + Passarela + Z=+2 Pináculo do Sol!
        DrawHollowRect(cx + 3, cy + 4, maxX - 2, maxY - 2, 1, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx + 10, cy + 9, 1, TileType.Altar, BiomeType.Town);
        SetTile(cx + 7, cy + 7, 1, TileType.Campfire, BiomeType.Town);
        SetTile(cx + 13, cy + 7, 1, TileType.Campfire, BiomeType.Town);
        LinkStairs(cx + 6, cy + 7, 0, 1, landingDx: 1, landingDy: 0);

        FillRect(cx + 7, cy + 6, cx + 13, cy + 11, 2, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx + 10, cy + 9, 2, TileType.Monument, BiomeType.Town);
        _plaqueTiles[(cx + 10, cy + 9, 2)] = info;
        LinkStairs(cx + 8, cy + 10, 1, 2, landingDx: 1, landingDy: 0);

        // Z=-1: Cripta Solar Subterrânea Ampliada
        DrawHollowRect(cx - 10, cy + 3, cx + 10, maxY - 2, -1, TileType.CaveWall, TileType.DungeonFloor, BiomeType.Town);
        SetTile(cx - 7, cy + 8, -1, TileType.TreasureChest, BiomeType.Town);
        chests.Add(new WorldChestSpawn($"chest_city_{city.Id}", cx - 7, cy + 8, -1, 22, BiomeType.Desert, RequiresGuards: false, GuardCount: 0, $"{city.Name} (Cripta Solar)"));
        LinkHoleDown(cx - 6, cy + 7, 0, -1, landingDx: 1, landingDy: 0);
    }

    private void StampCidadelaAstral(CityHubInfo city, WorldStructureInfo info, int wsX, int wsY, List<WorldChestSpawn> chests)
    {
        var cx = city.Spawn.X; var cy = city.Spawn.Y;
        var minX = city.MinX; var maxX = city.MaxX;
        var minY = city.MinY; var maxY = city.MaxY;

        // Grande Cidadela Concêntrica Arcana (39×31) com anel de cristais, 4 salões amplos e Espiral Astral de 3 andares!
        DrawHollowRect(minX, minY, maxX, maxY, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Town);
        for (var d = -1; d <= 1; d++)
        {
            for (var x = minX; x <= maxX; x++) SetTile(x, cy + d, 0, TileType.Road, BiomeType.Town);
            for (var y = minY; y <= maxY; y++) SetTile(cx + d, y, 0, TileType.Road, BiomeType.Town);
        }

        // Anel de Cristais Arcanos ao redor da Praça Central (raio 5: 2+ tiles de corredor livre até os salões!)
        DrawRing(cx, cy, 5, 0, TileType.Crystal, BiomeType.Town);
        for (var d = -1; d <= 1; d++)
        {
            for (var x = cx - 6; x <= cx + 6; x++) SetTile(x, cy + d, 0, TileType.Road, BiomeType.Town);
            for (var y = cy - 6; y <= cy + 6; y++) SetTile(cx + d, y, 0, TileType.Road, BiomeType.Town);
        }

        FillRect(cx - 4, cy - 3, cx + 4, cy + 3, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx, cy - 1, 0, TileType.Fountain, BiomeType.Town);
        _plaqueTiles[(cx, cy - 1, 0)] = info;
        SetTile(wsX, wsY, 0, TileType.Waystone, BiomeType.Town);
        SetTile(cx, cy, 0, TileType.TownFloor, BiomeType.Town);

        // 4 Salões amplos nos cantos (Cofre Orin, Grande Forja Draven em pedra + Forge, Espiral Astral, Quartel Riven)
        DrawHollowRect(minX + 3, minY + 3, cx - 8, cy - 5, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 8, cy - 8, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 12, cy - 5, 0, TileType.Door, BiomeType.Town);

        DrawHollowRect(cx + 8, minY + 3, maxX - 3, cy - 5, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
        SetTile(cx + 8, cy - 8, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 12, cy - 5, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 11, minY + 4, 0, TileType.Forge, BiomeType.Town);
        SetTile(cx + 15, minY + 4, 0, TileType.Forge, BiomeType.Town);

        DrawHollowRect(minX + 3, cy + 5, cx - 7, maxY - 3, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx - 7, cy + 8, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 11, cy + 5, 0, TileType.Door, BiomeType.Town);

        DrawHollowRect(cx + 7, cy + 5, maxX - 3, maxY - 3, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx + 7, cy + 8, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 11, cy + 5, 0, TileType.Door, BiomeType.Town);

        // Z=+1 Biblioteca Arcana Circular -> Z=+2 Observatório das Estrelas!
        FillCircle(cx, cy, 7, 1, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx - 5, cy, 1, TileType.Crystal, BiomeType.Town);
        SetTile(cx + 5, cy, 1, TileType.Crystal, BiomeType.Town);
        SetTile(cx, cy - 5, 1, TileType.Altar, BiomeType.Town);
        LinkStairs(cx - 9, cy + 8, 0, 1, landingDx: 1, landingDy: 0);
        FillRect(cx - 10, cy + 4, cx - 3, cy + 9, 1, TileType.RuinsFloor, BiomeType.Town);

        FillCircle(cx, cy, 4, 2, TileType.RuinsFloor, BiomeType.Town);
        SetTile(cx, cy, 2, TileType.Altar, BiomeType.Town);
        SetTile(cx - 2, cy - 2, 2, TileType.Crystal, BiomeType.Town);
        SetTile(cx + 2, cy - 2, 2, TileType.Crystal, BiomeType.Town);
        SetTile(cx - 2, cy + 2, 2, TileType.Crystal, BiomeType.Town);
        SetTile(cx + 2, cy + 2, 2, TileType.Crystal, BiomeType.Town);
        _plaqueTiles[(cx, cy, 2)] = info;
        LinkStairs(cx, cy + 3, 1, 2, landingDx: 1, landingDy: 0);

        // Z=-1: Câmara de Contenção Arcana Ampliada
        FillCircle(cx, cy, 9, -1, TileType.DungeonFloor, BiomeType.Town);
        SetTile(cx + 5, cy - 4, -1, TileType.TreasureChest, BiomeType.Town);
        chests.Add(new WorldChestSpawn($"chest_city_{city.Id}", cx + 5, cy - 4, -1, 52, BiomeType.ArcaneRuins, RequiresGuards: false, GuardCount: 0, $"{city.Name} (Cofre Arcano)"));
        LinkHoleDown(cx + 9, cy + 8, 0, -1, landingDx: -1, landingDy: 0);
        FillRect(cx + 3, cy + 4, cx + 10, cy + 9, -1, TileType.DungeonFloor, BiomeType.Town);
    }

    /// <summary>
    /// Garante coerência arquitetural nas cidades: nenhum tile selvagem/perigoso (Lava, Pântano,
    /// Canteiro ou Árvore) pode existir isolado sobre piso interno de madeira (HouseFloor) ou sem contexto!
    /// </summary>
    private void ValidateCityCoherence(CityHubInfo city)
    {
        for (var z = 0; z <= 2; z++)
        {
            for (var y = city.MinY + 1; y < city.MaxY; y++)
            {
                for (var x = city.MinX + 1; x < city.MaxX; x++)
                {
                    if (!_staticBlueprintTiles.TryGetValue((x, y, z), out var tile))
                        continue;

                    if (tile is TileType.Lava or TileType.Swamp)
                    {
                        _staticBlueprintTiles[(x, y, z)] = TileType.Forge;
                        continue;
                    }

                    if (tile is TileType.FlowerBed or TileType.Tree)
                    {
                        // Verifica se está cercado por piso interno de madeira ou sem outro tile natural adjacente
                        var hasHouseNeighbor =
                            (_staticBlueprintTiles.TryGetValue((x - 1, y, z), out var l) && l == TileType.HouseFloor) ||
                            (_staticBlueprintTiles.TryGetValue((x + 1, y, z), out var r) && r == TileType.HouseFloor) ||
                            (_staticBlueprintTiles.TryGetValue((x, y - 1, z), out var u) && u == TileType.HouseFloor) ||
                            (_staticBlueprintTiles.TryGetValue((x, y + 1, z), out var d) && d == TileType.HouseFloor);
                        var hasNaturalNeighbor =
                            (_staticBlueprintTiles.TryGetValue((x - 1, y, z), out l) && l is TileType.Grass or TileType.FlowerBed or TileType.Tree) ||
                            (_staticBlueprintTiles.TryGetValue((x + 1, y, z), out r) && r is TileType.Grass or TileType.FlowerBed or TileType.Tree) ||
                            (_staticBlueprintTiles.TryGetValue((x, y - 1, z), out u) && u is TileType.Grass or TileType.FlowerBed or TileType.Tree) ||
                            (_staticBlueprintTiles.TryGetValue((x, y + 1, z), out d) && d is TileType.Grass or TileType.FlowerBed or TileType.Tree);

                        if (hasHouseNeighbor || !hasNaturalNeighbor)
                        {
                            _staticBlueprintTiles[(x, y, z)] = hasHouseNeighbor ? TileType.HouseFloor : TileType.TownFloor;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Valida TODAS as portas (TileType.Door) registradas em estruturas estáticas:
    /// nenhuma porta pode abrir contra uma parede, cristal, água/mar, lava ou outro obstáculo!
    /// </summary>
    private void ValidateAllStaticDoors()
    {
        static bool IsWallLike(TileType t) =>
            t is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade or TileType.Door;

        var doorKeys = _staticBlueprintTiles
            .Where(kv => kv.Value == TileType.Door)
            .Select(kv => kv.Key)
            .ToList();

        foreach (var (x, y, z) in doorKeys)
        {
            var hasN = _staticBlueprintTiles.TryGetValue((x, y - 1, z), out var n);
            var hasS = _staticBlueprintTiles.TryGetValue((x, y + 1, z), out var s);
            var hasW = _staticBlueprintTiles.TryGetValue((x - 1, y, z), out var w);
            var hasE = _staticBlueprintTiles.TryGetValue((x + 1, y, z), out var e);

            var horizWall = (hasW && IsWallLike(w)) || (hasE && IsWallLike(e));
            var vertWall = (hasN && IsWallLike(n)) || (hasS && IsWallLike(s));
            var biome = _overrideBiomes.TryGetValue((x, y, z), out var b) ? b : BiomeType.Town;
            var clearFloor = biome == BiomeType.Town ? TileType.TownFloor : TileType.Road;

            void EnsurePassable(int px, int py, bool hasTile, TileType cur)
            {
                if (!hasTile)
                {
                    SetTile(px, py, z, clearFloor, biome);
                    return;
                }
                if (!TileGlyphs.IsWalkable(cur) && !IsWallLike(cur))
                {
                    SetTile(px, py, z, cur is TileType.Water or TileType.DeepWater or TileType.Lava ? TileType.Bridge : clearFloor, biome);
                }
            }

            if (horizWall && !vertWall)
            {
                if ((hasN && IsWallLike(n)) || (hasS && IsWallLike(s)))
                {
                    _staticBlueprintTiles[(x, y, z)] = (hasW && w == TileType.WoodWall) || (hasE && e == TileType.WoodWall)
                        ? TileType.WoodWall
                        : TileType.StoneWall;
                }
                else
                {
                    EnsurePassable(x, y - 1, hasN, n);
                    EnsurePassable(x, y + 1, hasS, s);
                }
            }
            else if (vertWall && !horizWall)
            {
                if ((hasW && IsWallLike(w)) || (hasE && IsWallLike(e)))
                {
                    _staticBlueprintTiles[(x, y, z)] = (hasN && n == TileType.WoodWall) || (hasS && s == TileType.WoodWall)
                        ? TileType.WoodWall
                        : TileType.StoneWall;
                }
                else
                {
                    EnsurePassable(x - 1, y, hasW, w);
                    EnsurePassable(x + 1, y, hasE, e);
                }
            }
        }
    }

    // ===================== 10 MASMORRAS COM 5 ARQUITETURAS TEMÁTICAS ÚNICAS =====================

    private void StampUniquePhysicalDungeon(
        DungeonTierDefinition tier,
        int index,
        WorldStructureInfo info,
        int cx,
        int cy,
        int wsX,
        int wsY,
        List<WorldChestSpawn> chests,
        List<WorldBossSpawn> bosses)
    {
        var b = tier.ThemeBiome;
        var style = b switch
        {
            BiomeType.Desert => 1,          // Pirâmide Escalonada!
            BiomeType.Tundra => 2,          // Fortaleza Glacial com torres!
            BiomeType.Volcano => 3,         // Forja Vulcânica sobre rios de Lava!
            BiomeType.ArcaneRuins or BiomeType.CorruptedAbyss => 4, // Catedral Gótica / Observatório Estelar!
            _ => 0                          // Cripta Orgânica com canais subterrâneos (Forest / Swamp)
        };

        // 1. SUPERFÍCIE ÚNICA (Z = 0) — Estrada de 3 tiles até a Waystone!
        for (var y = cy + 5; y <= wsY + 2; y++)
        {
            SetTile(cx - 1, y, 0, TileType.Road, b);
            SetTile(cx, y, 0, TileType.Road, b);
            SetTile(cx + 1, y, 0, TileType.Road, b);
        }

        switch (style)
        {
            case 1: // PIRÂMIDE ESCALONADA DO DESERTO
                DrawHollowRect(cx - 7, cy - 6, cx + 7, cy + 6, 0, TileType.StoneWall, TileType.Sand, b);
                DrawHollowRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.StoneWall, TileType.RuinsFloor, b);
                for (var dx = -1; dx <= 1; dx++)
                {
                    SetTile(cx + dx, cy + 6, 0, TileType.Road, b);
                    SetTile(cx + dx, cy + 4, 0, TileType.Door, b);
                }
                SetTile(cx - 3, cy + 7, 0, TileType.Monument, b);
                SetTile(cx + 3, cy + 7, 0, TileType.Monument, b);
                SetTile(cx - 3, cy - 2, 0, TileType.Altar, b);
                SetTile(cx + 3, cy - 2, 0, TileType.Altar, b);
                break;

            case 2: // FORTALEZA GLACIAL COM TORRES DE CRISTAL
                DrawHollowRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.StoneWall, TileType.Snow, b);
                FillRect(cx - 4, cy - 3, cx + 4, cy + 3, 0, TileType.RuinsFloor, b);
                SetTile(cx - 6, cy - 5, 0, TileType.Crystal, b);
                SetTile(cx + 6, cy - 5, 0, TileType.Crystal, b);
                SetTile(cx - 6, cy + 5, 0, TileType.Crystal, b);
                SetTile(cx + 6, cy + 5, 0, TileType.Crystal, b);
                for (var dx = -1; dx <= 1; dx++) SetTile(cx + dx, cy + 5, 0, TileType.Door, b);
                SetTile(cx - 2, cy + 6, 0, TileType.Monument, b);
                SetTile(cx + 2, cy + 6, 0, TileType.Monument, b);
                break;

            case 3: // FORJA VULCÂNICA CERCADA POR FOSSO DE LAVA
                DrawHollowRect(cx - 7, cy - 5, cx + 7, cy + 5, 0, TileType.Lava, TileType.AshGround, b);
                DrawHollowRect(cx - 5, cy - 3, cx + 5, cy + 3, 0, TileType.StoneWall, TileType.RuinsFloor, b);
                for (var dx = -1; dx <= 1; dx++)
                {
                    SetTile(cx + dx, cy + 5, 0, TileType.Bridge, b);
                    SetTile(cx + dx, cy + 3, 0, TileType.Door, b);
                }
                SetTile(cx - 3, cy, 0, TileType.Campfire, b);
                SetTile(cx + 3, cy, 0, TileType.Campfire, b);
                SetTile(cx - 2, cy + 6, 0, TileType.Monument, b);
                SetTile(cx + 2, cy + 6, 0, TileType.Monument, b);
                break;

            case 4: // CATEDRAL GÓTICA / OBSERVATÓRIO ESTELAR
                DrawHollowRect(cx - 6, cy - 6, cx + 6, cy + 5, 0, TileType.StoneWall, TileType.RuinsFloor, b);
                for (var y = cy - 4; y <= cy + 3; y += 2)
                {
                    SetTile(cx - 4, y, 0, TileType.Crystal, b);
                    SetTile(cx + 4, y, 0, TileType.Crystal, b);
                }
                for (var dx = -1; dx <= 1; dx++) SetTile(cx + dx, cy + 5, 0, TileType.Door, b);
                SetTile(cx, cy - 4, 0, TileType.Altar, b);
                SetTile(cx - 2, cy + 6, 0, TileType.Monument, b);
                SetTile(cx + 2, cy + 6, 0, TileType.Monument, b);
                break;

            default: // CRIPTA ORGÂNICA (FLORESTA / PÂNTANO)
                FillCircle(cx, cy, 6, 0, TileType.RuinsFloor, b);
                DrawRing(cx, cy, 6, 0, TileType.StoneWall, b);
                for (var dx = -1; dx <= 1; dx++)
                {
                    SetTile(cx + dx, cy + 5, 0, TileType.Door, b);
                    SetTile(cx + dx, cy + 6, 0, TileType.Road, b);
                }
                SetTile(cx - 4, cy - 2, 0, TileType.Tree, b);
                SetTile(cx + 4, cy - 2, 0, TileType.FlowerBed, b);
                SetTile(cx - 2, cy + 6, 0, TileType.Monument, b);
                SetTile(cx + 2, cy + 6, 0, TileType.Monument, b);
                break;
        }

        // Garante plataforma da Waystone preservada após o carimbo arquitetônico
        FillRect(wsX - 1, wsY - 1, wsX + 1, wsY + 1, 0, TileType.Road, b);
        SetTile(wsX, wsY, 0, TileType.Waystone, b);

        _plaqueTiles[(cx - 2, cy + 6, 0)] = info;
        _plaqueTiles[(cx + 2, cy + 6, 0)] = info;
        LinkHoleDown(cx, cy - 1, 0, -1, landingDx: 0, landingDy: 1);

        // 2. 1º SUBSOLO (Z = -1): Complexo de salas com características exclusivas de cada tema!
        FillRect(cx - 19, cy - 13, cx + 19, cy + 13, -1, TileType.CaveWall, b);

        // Salão Central de Chegada
        FillRect(cx - 4, cy - 3, cx + 4, cy + 3, -1, TileType.DungeonFloor, b);
        SetTile(cx, cy - 1, -1, TileType.StairsUp, b);

        // Alas Oeste e Leste + Passagens Extras (Norte e Sul para criar loop tático!)
        FillRect(cx - 16, cy - 1, cx - 4, cy + 1, -1, TileType.DungeonFloor, b);
        FillRect(cx + 4, cy - 1, cx + 16, cy + 1, -1, TileType.DungeonFloor, b);
        FillRect(cx - 17, cy - 6, cx - 10, cy + 6, -1, TileType.DungeonFloor, b);
        FillRect(cx + 10, cy - 6, cx + 17, cy + 6, -1, TileType.DungeonFloor, b);

        // Corredor Sul em arco conectando as duas alas de tesouro!
        FillRect(cx - 13, cy + 6, cx - 12, cy + 10, -1, TileType.DungeonFloor, b);
        FillRect(cx + 12, cy + 6, cx + 13, cy + 10, -1, TileType.DungeonFloor, b);
        FillRect(cx - 13, cy + 9, cx + 13, cy + 10, -1, TileType.DungeonFloor, b);

        // Detalhes temáticos exclusivos no 1º subsolo!
        if (style == 0) // Riachos subterrâneos com pontes!
        {
            for (var dy = -5; dy <= 5; dy++)
            {
                SetTile(cx - 11, cy + dy, -1, dy == 0 ? TileType.Bridge : TileType.Water, b);
                SetTile(cx + 11, cy + dy, -1, dy == 0 ? TileType.Bridge : TileType.Water, b);
            }
        }
        else if (style == 3) // Canais de lava com pontes na forja!
        {
            for (var dy = -5; dy <= 5; dy++)
            {
                SetTile(cx - 11, cy + dy, -1, dy == 0 ? TileType.Bridge : TileType.Lava, b);
                SetTile(cx + 11, cy + dy, -1, dy == 0 ? TileType.Bridge : TileType.Lava, b);
            }
            SetTile(cx, cy + 9, -1, TileType.Campfire, b);
        }
        else if (style == 2 || style == 4) // Colunas de cristal e altares arcanos!
        {
            SetTile(cx - 15, cy - 4, -1, TileType.Crystal, b);
            SetTile(cx + 15, cy - 4, -1, TileType.Crystal, b);
            SetTile(cx, cy + 9, -1, TileType.Altar, b);
        }
        else if (style == 1) // Sarcófagos/monumentos da pirâmide!
        {
            SetTile(cx - 15, cy - 4, -1, TileType.Monument, b);
            SetTile(cx + 15, cy - 4, -1, TileType.Monument, b);
            SetTile(cx, cy + 9, -1, TileType.Monument, b);
        }

        SetTile(cx - 7, cy, -1, TileType.TrapTile, b);
        SetTile(cx + 7, cy, -1, TileType.TrapTile, b);
        SetTile(cx, cy + 10, -1, TileType.TrapTile, b);

        SetTile(cx - 14, cy, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_w", cx - 14, cy, -1, tier.BracketMax, b, RequiresGuards: true, GuardCount: tier.BracketMin >= 31 ? 2 : 1, tier.Name));
        SetTile(cx + 14, cy, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_e", cx + 14, cy, -1, tier.BracketMax, b, RequiresGuards: true, GuardCount: tier.BracketMin >= 31 ? 2 : 1, tier.Name));

        // Corredor Norte largo -> Antecâmara Profunda
        FillRect(cx - 1, cy - 10, cx + 1, cy - 3, -1, TileType.DungeonFloor, b);
        SetTile(cx, cy - 6, -1, TileType.TrapTile, b);
        FillRect(cx - 5, cy - 12, cx + 5, cy - 8, -1, TileType.DungeonFloor, b);

        // 3. 2º SUBSOLO (Z = -2): Câmara do Chefe com geometria única por estilo!
        FillRect(cx - 14, cy - 18, cx + 14, cy - 2, -2, TileType.CaveWall, b);
        if (style == 0 || style == 4)
            FillCircle(cx, cy - 10, 9, -2, TileType.DungeonFloor, b);
        else
            FillRect(cx - 10, cy - 16, cx + 10, cy - 4, -2, TileType.DungeonFloor, b);

        var decorTile = style switch
        {
            3 => TileType.Lava,
            2 or 4 => TileType.Crystal,
            1 => TileType.Monument,
            _ => TileType.Water
        };
        SetTile(cx - 6, cy - 13, -2, decorTile, b);
        SetTile(cx + 6, cy - 13, -2, decorTile, b);
        SetTile(cx - 6, cy - 7, -2, decorTile, b);
        SetTile(cx + 6, cy - 7, -2, decorTile, b);

        SetTile(cx, cy - 15, -2, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_boss", cx, cy - 15, -2, tier.BracketMax, b, RequiresGuards: false, GuardCount: 0, $"{tier.Name} (Tesouro do Chefe)"));

        LinkHoleDown(cx, cy - 9, -1, -2, landingDx: 0, landingDy: 2);

        bosses.Add(new WorldBossSpawn(
            BossKey: $"boss_{tier.Id}",
            Name: tier.BossName,
            Glyph: tier.BossGlyph,
            ColorHex: "#FF2255",
            X: cx,
            Y: cy - 11,
            Z: -2,
            Level: tier.BracketMax,
            ThemeBiome: b,
            IsRaidBoss: false,
            RaidId: null,
            DungeonTierId: tier.Id,
            StructureName: tier.Name));
    }

    // ===================== 4 RAIDES ENDGAME COM ARENAS EXCLUSIVAS =====================

    private void StampUniquePhysicalRaid(
        RaidDefinition raid,
        int index,
        WorldStructureInfo info,
        int cx,
        int cy,
        int wsX,
        int wsY,
        List<WorldChestSpawn> chests,
        List<WorldBossSpawn> bosses)
    {
        var b = info.ThemeBiome;

        // Avenida monumental de 3 tiles até a Waystone
        for (var y = cy + 6; y <= wsY + 2; y++)
        {
            SetTile(cx - 1, y, 0, TileType.Road, b);
            SetTile(cx, y, 0, TileType.Road, b);
            SetTile(cx + 1, y, 0, TileType.Road, b);
        }

        // 1. SUPERFÍCIE ÚNICA (Z = 0) para cada uma das 4 Raides!
        if (index == 0) // Cidadela das Cinzas: Fortaleza rodeada por fosso de lava com ponte larga!
        {
            DrawHollowRect(cx - 10, cy - 8, cx + 10, cy + 7, 0, TileType.Lava, TileType.AshGround, b);
            DrawHollowRect(cx - 8, cy - 6, cx + 8, cy + 5, 0, TileType.StoneWall, TileType.RuinsFloor, b);
            for (var dx = -2; dx <= 2; dx++)
            {
                SetTile(cx + dx, cy + 7, 0, TileType.Bridge, b);
                SetTile(cx + dx, cy + 5, 0, TileType.Road, b);
            }
            SetTile(cx - 5, cy, 0, TileType.Campfire, b);
            SetTile(cx + 5, cy, 0, TileType.Campfire, b);
        }
        else if (index == 1) // Abismo do Crono-Arquivista: Grande Relógio Circular na superfície!
        {
            FillCircle(cx, cy, 9, 0, TileType.RuinsFloor, b);
            DrawRing(cx, cy, 9, 0, TileType.StoneWall, b);
            DrawRing(cx, cy, 6, 0, TileType.Crystal, b);
            for (var dx = -1; dx <= 1; dx++)
                for (var y = cy; y <= cy + 9; y++)
                    SetTile(cx + dx, y, 0, TileType.Road, b);
            SetTile(cx, cy - 7, 0, TileType.Altar, b);
        }
        else if (index == 2) // Santuário do Eclipse Eterno: Catedral Gótica com colunas e capelas!
        {
            DrawHollowRect(cx - 9, cy - 7, cx + 9, cy + 7, 0, TileType.StoneWall, TileType.AbyssGround, b);
            FillRect(cx - 5, cy - 5, cx + 5, cy + 5, 0, TileType.RuinsFloor, b);
            for (var y = cy - 4; y <= cy + 4; y += 2)
            {
                SetTile(cx - 5, y, 0, TileType.Monument, b);
                SetTile(cx + 5, y, 0, TileType.Monument, b);
            }
            for (var dx = -2; dx <= 2; dx++) SetTile(cx + dx, cy + 7, 0, TileType.Road, b);
        }
        else // Trono do Devorador de Mundos: Cidadela Primordial em Cruz Estelar!
        {
            FillCircle(cx, cy, 10, 0, TileType.AbyssGround, b);
            DrawHollowRect(cx - 9, cy - 7, cx + 9, cy + 7, 0, TileType.Crystal, TileType.RuinsFloor, b);
            for (var dx = -2; dx <= 2; dx++) SetTile(cx + dx, cy + 7, 0, TileType.Road, b);
            SetTile(cx - 6, cy - 4, 0, TileType.Lava, b);
            SetTile(cx + 6, cy - 4, 0, TileType.Lava, b);
            SetTile(cx - 6, cy + 4, 0, TileType.Lava, b);
            SetTile(cx + 6, cy + 4, 0, TileType.Lava, b);
        }

        SetTile(cx - 3, cy + 7, 0, TileType.Monument, b);
        SetTile(cx + 3, cy + 7, 0, TileType.Monument, b);
        _plaqueTiles[(cx - 3, cy + 7, 0)] = info;
        _plaqueTiles[(cx + 3, cy + 7, 0)] = info;

        // Garante plataforma e acesso da Waystone preservados após qualquer formato de Raide
        for (var y = cy + 8; y <= wsY + 1; y++)
        {
            SetTile(cx - 1, y, 0, TileType.Road, b);
            SetTile(cx, y, 0, TileType.Road, b);
            SetTile(cx + 1, y, 0, TileType.Road, b);
        }
        FillRect(wsX - 1, wsY - 1, wsX + 1, wsY + 1, 0, TileType.Road, b);
        SetTile(wsX, wsY, 0, TileType.Waystone, b);

        LinkHoleDown(cx, cy - 2, 0, -1, landingDx: 0, landingDy: 2);

        // 2. ANTECÂMARA DE PREPARAÇÃO (Z = -1)
        FillRect(cx - 12, cy - 9, cx + 12, cy + 9, -1, TileType.CaveWall, b);
        FillRect(cx - 9, cy - 6, cx + 9, cy + 6, -1, TileType.RuinsFloor, b);
        SetTile(cx, cy - 2, -1, TileType.StairsUp, b);
        SetTile(cx - 5, cy - 2, -1, TileType.Altar, b);
        SetTile(cx + 5, cy - 2, -1, TileType.Altar, b);
        SetTile(cx - 5, cy + 2, -1, TileType.Campfire, b);
        SetTile(cx + 5, cy + 2, -1, TileType.Campfire, b);
        _plaqueTiles[(cx - 5, cy - 2, -1)] = info;

        // 3. GRANDE ARENA DO CHEFE DE RAIDE (Z = -2)
        FillRect(cx - 17, cy - 14, cx + 17, cy + 14, -2, TileType.CaveWall, b);
        if (index is 1 or 3)
            FillCircle(cx, cy, 13, -2, TileType.DungeonFloor, b);
        else
            FillRect(cx - 14, cy - 11, cx + 14, cy + 11, -2, TileType.DungeonFloor, b);

        var arenaPillar = index == 0 ? TileType.Lava : (index == 2 ? TileType.Monument : TileType.Crystal);
        SetTile(cx - 8, cy - 6, -2, arenaPillar, b);
        SetTile(cx + 8, cy - 6, -2, arenaPillar, b);
        SetTile(cx - 8, cy + 6, -2, arenaPillar, b);
        SetTile(cx + 8, cy + 6, -2, arenaPillar, b);
        SetTile(cx, cy - 9, -2, TileType.Altar, b);

        SetTile(cx, cy - 11, -2, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{raid.Id}", cx, cy - 11, -2, raid.RecommendedLevel, b, RequiresGuards: false, GuardCount: 0, raid.Name));

        LinkHoleDown(cx, cy + 3, -1, -2, landingDx: 0, landingDy: 2);

        bosses.Add(new WorldBossSpawn(
            BossKey: $"raidboss_{raid.Id}",
            Name: raid.BossName,
            Glyph: raid.BossGlyph,
            ColorHex: "#FF0055",
            X: cx,
            Y: cy - 3,
            Z: -2,
            Level: raid.RecommendedLevel,
            ThemeBiome: b,
            IsRaidBoss: true,
            RaidId: raid.Id,
            DungeonTierId: null,
            StructureName: raid.Name));
    }

    // ===================== RUÍNAS DE CIDADES COMPLEXAS =====================

    private void StampComplexCityRuins(WorldStructureInfo info, int variant, List<WorldChestSpawn> chests)
    {
        var cx = info.CenterX;
        var cy = info.CenterY;
        var b = info.ThemeBiome;

        FillRect(cx - 12, cy - 9, cx + 12, cy + 9, 0, TileType.RuinsFloor, b);
        // Avenidas em ruínas de 2 tiles
        for (var x = cx - 12; x <= cx + 12; x++) { SetTile(x, cy, 0, TileType.Road, b); SetTile(x, cy + 1, 0, TileType.Road, b); }
        for (var y = cy - 9; y <= cy + 9; y++) { SetTile(cx, y, 0, TileType.Road, b); SetTile(cx + 1, y, 0, TileType.Road, b); }

        // Muralhas desmoronadas em trechos irregulares
        for (var x = cx - 12; x <= cx + 12; x++)
        {
            if (Math.Abs(x - cx) is > 2 and not 6 and not 9)
            {
                SetTile(x, cy - 9, 0, TileType.StoneWall, b);
                SetTile(x, cy + 9, 0, TileType.StoneWall, b);
            }
        }
        for (var y = cy - 9; y <= cy + 9; y++)
        {
            if (Math.Abs(y - cy) is > 2 and not 5)
            {
                SetTile(cx - 12, y, 0, TileType.StoneWall, b);
                SetTile(cx + 12, y, 0, TileType.StoneWall, b);
            }
        }

        // 4 quarteirões arruinados (templo, mercado, torre partida e praça invadida)
        DrawHollowRect(cx - 10, cy - 7, cx - 3, cy - 2, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        SetTile(cx - 6, cy - 2, 0, TileType.RuinsFloor, b);
        SetTile(cx - 7, cy - 5, 0, TileType.Altar, b);

        DrawHollowRect(cx + 3, cy - 7, cx + 10, cy - 2, 0, TileType.WoodWall, TileType.RuinsFloor, b);
        SetTile(cx + 3, cy - 4, 0, TileType.RuinsFloor, b);
        SetTile(cx + 7, cy - 5, 0, variant == 1 ? TileType.Water : TileType.Tree, b);

        DrawHollowRect(cx - 10, cy + 3, cx - 3, cy + 7, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        SetTile(cx - 3, cy + 5, 0, TileType.RuinsFloor, b);

        DrawHollowRect(cx + 3, cy + 3, cx + 10, cy + 7, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        SetTile(cx + 6, cy + 3, 0, TileType.RuinsFloor, b);

        // Praça central arruinada com monumento e detalhe do bioma
        SetTile(cx, cy - 1, 0, TileType.Monument, b);
        _plaqueTiles[(cx, cy - 1, 0)] = info;

        // Catacumba subterrânea multi-sala (Z = -1): 2 câmaras ligadas por corredor com armadilha!
        FillRect(cx - 10, cy - 6, cx + 10, cy + 6, -1, TileType.CaveWall, b);
        FillRect(cx - 8, cy - 4, cx - 2, cy + 4, -1, TileType.DungeonFloor, b);
        FillRect(cx + 2, cy - 4, cx + 8, cy + 4, -1, TileType.DungeonFloor, b);
        FillRect(cx - 2, cy - 1, cx + 2, cy + 1, -1, TileType.DungeonFloor, b);
        SetTile(cx, cy, -1, TileType.TrapTile, b);
        SetTile(cx - 6, cy, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{info.Id}", cx - 6, cy, -1, info.RecommendedLevel + 4, b, RequiresGuards: true, GuardCount: 1, info.Name));
        LinkHoleDown(cx + 5, cy - 2, 0, -1, landingDx: -1, landingDy: 0);
    }

    // ===================== 12 HOMENAGENS A ANIMES E JOGOS (COMPLEXAS & ÚNICAS) =====================

    private void StampAnimeAndGameLandmarks(
        int midY,
        List<WorldStructureInfo> structures,
        List<WorldWaystoneInfo> waystones,
        List<WorldChestSpawn> chests)
    {
        // 1. Reator de Mako No. 1 (Final Fantasy VII) — Fosso de energia esmeralda, passarela Z=+1 e núcleo Z=-1!
        {
            var cx = 104; var cy = midY + 24;
            var info = new WorldStructureInfo(
                "lm_mako_reactor", "Reator de Mako No. 1", StructureKind.AnimeGameLandmark, cx, cy, 10, 9, -1, 1, BiomeType.ArcaneRuins, 18,
                "[HOMENAGEM: Final Fantasy VII] Complexo do Reator de Mako pulsando energia da Corrente Vital! Suba a passarela (Z:+1) ou desca ao nucleo subterraneo (Z:-1)!",
                GrantsHealingRest: true);
            structures.Add(info);
            DrawHollowRect(cx - 8, cy - 7, cx + 8, cy + 7, 0, TileType.Water, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            DrawHollowRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            for (var dx = -1; dx <= 1; dx++)
            {
                SetTile(cx + dx, cy + 7, 0, TileType.Bridge, BiomeType.ArcaneRuins);
                SetTile(cx + dx, cy + 6, 0, TileType.Bridge, BiomeType.ArcaneRuins);
                SetTile(cx + dx, cy + 5, 0, TileType.Door, BiomeType.ArcaneRuins);
            }
            SetTile(cx - 3, cy - 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 3, cy - 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx - 3, cy + 2, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 3, cy + 2, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.ArcaneRuins);
            _plaqueTiles[(cx, cy, 0)] = info;

            // Passarela metálica superior Z=+1
            DrawHollowRect(cx - 5, cy - 4, cx + 5, cy + 4, 1, TileType.StoneWall, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            FillRect(cx - 2, cy - 1, cx + 2, cy + 1, 1, TileType.VoidAir, BiomeType.ArcaneRuins);
            LinkStairs(cx - 4, cy + 3, 0, 1, landingDx: 1, landingDy: 0);

            // Núcleo Mako Subterrâneo Z=-1 (com lago de energia + cofre!)
            FillRect(cx - 8, cy - 6, cx + 8, cy + 6, -1, TileType.CaveWall, BiomeType.CrystalCavern);
            FillCircle(cx, cy, 6, -1, TileType.DungeonFloor, BiomeType.CrystalCavern);
            FillCircle(cx, cy, 2, -1, TileType.Water, BiomeType.CrystalCavern);
            SetTile(cx, cy, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx, cy - 4, -1, TileType.Altar, BiomeType.CrystalCavern);
            SetTile(cx - 4, cy - 2, -1, TileType.TreasureChest, BiomeType.CrystalCavern);
            chests.Add(new WorldChestSpawn("chest_mako", cx - 4, cy - 2, -1, 22, BiomeType.CrystalCavern, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx + 4, cy + 3, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 2. Santuário da Fogueira de Cinzas (Dark Souls / Elden Ring) — Firelink Shrine circular + Catacumba!
        {
            var cx = 58; var cy = midY - 18;
            var wsId = "ws_fogueira_cinzas";
            waystones.Add(new WorldWaystoneInfo(wsId, "Santuario da Fogueira", WaystoneKind.Landmark, cx + 6, cy + 4, 0, "Santuario da Fogueira", 5));
            var info = new WorldStructureInfo(
                "lm_bonfire_shrine", "Santuario da Fogueira de Cinzas", StructureKind.AnimeGameLandmark, cx, cy, 8, 8, -1, 0, BiomeType.Plains, 5,
                "[HOMENAGEM: Dark Souls / Elden Ring] Circulo de arcos em ruinas onde a Espada Espiral arde na Fogueira eterna. Interagir [E] restaura toda sua Vida e Mana!",
                GrantsHealingRest: true, WaystoneId: wsId);
            structures.Add(info);
            FillCircle(cx, cy, 7, 0, TileType.RuinsFloor, BiomeType.Plains);
            DrawRing(cx, cy, 7, 0, TileType.StoneWall, BiomeType.Plains);
            // 4 arcos abertos
            for (var d = -1; d <= 1; d++)
            {
                SetTile(cx + d, cy + 7, 0, TileType.Road, BiomeType.Plains);
                SetTile(cx + d, cy - 7, 0, TileType.Road, BiomeType.Plains);
                SetTile(cx + 7, cy + d, 0, TileType.Road, BiomeType.Plains);
                SetTile(cx - 7, cy + d, 0, TileType.Road, BiomeType.Plains);
            }
            SetTile(cx, cy, 0, TileType.Campfire, BiomeType.Plains);
            SetTile(cx, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            SetTile(cx - 3, cy - 3, 0, TileType.Monument, BiomeType.Plains);
            SetTile(cx + 3, cy - 3, 0, TileType.Monument, BiomeType.Plains);
            SetTile(cx + 6, cy + 4, 0, TileType.Waystone, BiomeType.Plains);
            _plaqueTiles[(cx, cy, 0)] = info;
            _plaqueTiles[(cx, cy - 1, 0)] = info;
            // Catacumba oculta abaixo do santuário (Z=-1)
            FillRect(cx - 5, cy - 5, cx + 5, cy + 5, -1, TileType.CaveWall, BiomeType.CursedGraveyard);
            FillRect(cx - 4, cy - 4, cx + 4, cy + 4, -1, TileType.DungeonFloor, BiomeType.CursedGraveyard);
            SetTile(cx, cy - 2, -1, TileType.Altar, BiomeType.CursedGraveyard);
            LinkHoleDown(cx - 4, cy + 3, 0, -1, landingDx: 1, landingDy: 0);
        }

        // 3. Templo Duplo do Arquiteto (Solo Leveling) — Nave monumental com 12 estátuas e trono!
        {
            var cx = -32; var cy = midY - 26;
            var info = new WorldStructureInfo(
                "lm_double_dungeon", "Templo Duplo do Arquiteto", StructureKind.AnimeGameLandmark, cx, cy, 11, 11, -1, 0, BiomeType.CursedGraveyard, 30,
                "[HOMENAGEM: Solo Leveling] 'Adore o Soberano. Louve o Soberano. Prove sua fe.' Desca ao salao das 12 estatuas colossais e do Trono do Arquiteto (Z:-1)!");
            structures.Add(info);
            DrawHollowRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.CursedGraveyard);
            for (var dx = -1; dx <= 1; dx++) SetTile(cx + dx, cy + 4, 0, TileType.Door, BiomeType.CursedGraveyard);
            SetTile(cx - 3, cy - 2, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx + 3, cy - 2, 0, TileType.Monument, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx - 3, cy - 2, 0)] = info;

            // Salão Colossal Z=-1
            FillRect(cx - 10, cy - 9, cx + 10, cy + 9, -1, TileType.CaveWall, BiomeType.CursedGraveyard);
            FillRect(cx - 9, cy - 8, cx + 9, cy + 8, -1, TileType.DungeonFloor, BiomeType.CursedGraveyard);
            for (var sx = cx - 7; sx <= cx + 7; sx += 3)
            {
                SetTile(sx, cy - 6, -1, TileType.Monument, BiomeType.CursedGraveyard);
                SetTile(sx, cy + 6, -1, TileType.Monument, BiomeType.CursedGraveyard);
            }
            SetTile(cx, cy - 7, -1, TileType.Altar, BiomeType.CursedGraveyard); // Trono do Arquiteto!
            SetTile(cx, cy, -1, TileType.Altar, BiomeType.CursedGraveyard);     // Círculo do Julgamento!
            SetTile(cx - 3, cy, -1, TileType.Campfire, BiomeType.CursedGraveyard);
            SetTile(cx + 3, cy, -1, TileType.Campfire, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx, cy, -1)] = info;
            SetTile(cx, cy - 4, -1, TileType.TreasureChest, BiomeType.CursedGraveyard);
            chests.Add(new WorldChestSpawn("chest_solo_leveling", cx, cy - 4, -1, 34, BiomeType.CursedGraveyard, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx, cy + 1, 0, -1, landingDx: 0, landingDy: 2);
        }

        // 4. Santuário do Selo Amaldiçoado (Jujutsu Kaisen) — Templo pagode em camadas com ponte sobre magma e andar superior!
        {
            var cx = 176; var cy = midY + 26;
            var info = new WorldStructureInfo(
                "lm_malevolent_shrine", "Santuario do Selo Amaldicoado", StructureKind.AnimeGameLandmark, cx, cy, 9, 8, 0, 1, BiomeType.Ashlands, 42,
                "[HOMENAGEM: Jujutsu Kaisen] Templo carmesim de dois andares sobre um lago de brasas, ressoando energia de Expansao de Dominio!");
            structures.Add(info);
            FillRect(cx - 8, cy - 7, cx + 8, cy + 7, 0, TileType.AshGround, BiomeType.Ashlands);
            DrawHollowRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.Lava, TileType.RuinsFloor, BiomeType.Ashlands);
            for (var dx = -1; dx <= 1; dx++) SetTile(cx + dx, cy + 5, 0, TileType.Bridge, BiomeType.Ashlands);
            SetTile(cx - 3, cy + 6, 0, TileType.Monument, BiomeType.Ashlands);
            SetTile(cx + 3, cy + 6, 0, TileType.Monument, BiomeType.Ashlands);
            SetTile(cx - 4, cy - 3, 0, TileType.Campfire, BiomeType.Ashlands);
            SetTile(cx + 4, cy - 3, 0, TileType.Campfire, BiomeType.Ashlands);
            SetTile(cx, cy - 1, 0, TileType.Altar, BiomeType.Ashlands);
            _plaqueTiles[(cx, cy - 1, 0)] = info;
            // Andar superior do Santuário Z=+1 com cofre!
            DrawHollowRect(cx - 4, cy - 3, cx + 4, cy + 2, 1, TileType.StoneWall, TileType.RuinsFloor, BiomeType.Ashlands);
            SetTile(cx, cy - 2, 1, TileType.TreasureChest, BiomeType.Ashlands);
            chests.Add(new WorldChestSpawn("chest_jjk", cx, cy - 2, 1, 44, BiomeType.Ashlands, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkStairs(cx - 3, cy + 1, 0, 1, landingDx: 1, landingDy: 0);
        }

        // 5. Colina das Espadas Infinitas (Fate / Unlimited Blade Works) — Anfiteatro concêntrico de espadas e engrenagens!
        {
            var cx = 132; var cy = midY - 62;
            var info = new WorldStructureInfo(
                "lm_blade_hill", "Colina das Espadas Infinitas", StructureKind.AnimeGameLandmark, cx, cy, 10, 8, 0, 0, BiomeType.Savanna, 24,
                "[HOMENAGEM: Fate / Unlimited Blade Works] Um campo crepuscular cravado com dezenas de espadas lendarias ao redor da forja infinita.");
            structures.Add(info);
            FillCircle(cx, cy, 8, 0, TileType.SavannaGrass, BiomeType.Savanna);
            DrawRing(cx, cy, 7, 0, TileType.RuinsFloor, BiomeType.Savanna);
            for (var sx = cx - 6; sx <= cx + 6; sx += 2)
            {
                SetTile(sx, cy - 4, 0, TileType.Monument, BiomeType.Savanna);
                SetTile(sx, cy + 4, 0, TileType.Monument, BiomeType.Savanna);
            }
            SetTile(cx - 5, cy, 0, TileType.Monument, BiomeType.Savanna);
            SetTile(cx + 5, cy, 0, TileType.Monument, BiomeType.Savanna);
            SetTile(cx - 2, cy - 2, 0, TileType.Campfire, BiomeType.Savanna);
            SetTile(cx + 2, cy + 2, 0, TileType.Campfire, BiomeType.Savanna);
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.Savanna);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 6. Torre Celeste do Vigia (Dragon Ball — Torre de Karin Z=+1 & Templo de Kami colossal Z=+2!)
        {
            var cx = 72; var cy = midY - 76;
            var info = new WorldStructureInfo(
                "lm_kami_lookout", "Torre Celeste do Vigia", StructureKind.AnimeGameLandmark, cx, cy, 9, 9, 0, 2, BiomeType.Plains, 15,
                "[HOMENAGEM: Dragon Ball] Pilar colossal que alcanca os ceus! Suba a Torre de Treino (Z:+1) ate o Templo Celeste e a Sala do Tempo (Z:+2)!",
                GrantsHealingRest: true);
            structures.Add(info);
            // Base Z=0: Santuário da Base com jardins
            FillCircle(cx, cy, 6, 0, TileType.Grass, BiomeType.Plains);
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy + 3, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx, cy - 1, 0)] = info;
            // Z=+1: Plataforma da Torre de Karin
            FillCircle(cx, cy, 4, 1, TileType.TownFloor, BiomeType.Town);
            SetTile(cx, cy - 2, 1, TileType.Fountain, BiomeType.Town);
            LinkStairs(cx - 1, cy, 0, 1, landingDx: 1, landingDy: 0);
            // Z=+2: Templo Celeste Colossal com jardins, palácio e Sala do Tempo!
            FillCircle(cx, cy, 8, 2, TileType.TownFloor, BiomeType.Town);
            DrawHollowRect(cx - 5, cy - 6, cx + 5, cy - 2, 2, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
            SetTile(cx, cy - 2, 2, TileType.Door, BiomeType.Town);
            SetTile(cx + 3, cy - 4, 2, TileType.Altar, BiomeType.Town); // Porta da Sala do Tempo!
            SetTile(cx, cy + 2, 2, TileType.Fountain, BiomeType.Town);
            SetTile(cx - 4, cy + 2, 2, TileType.FlowerBed, BiomeType.Town);
            SetTile(cx + 4, cy + 2, 2, TileType.FlowerBed, BiomeType.Town);
            SetTile(cx - 6, cy, 2, TileType.Tree, BiomeType.Town);
            SetTile(cx + 6, cy, 2, TileType.Tree, BiomeType.Town);
            _plaqueTiles[(cx, cy + 2, 2)] = info;
            LinkStairs(cx + 1, cy, 1, 2, landingDx: 0, landingDy: 1);
        }

        // 7. Galeão Encalhado dos Mares Eternos (One Piece) — Casco em formato de navio, porão Z=-1 e convés Z=+1!
        {
            var cx = -64; var cy = midY + 18;
            var info = new WorldStructureInfo(
                "lm_grand_ship", "Galeao Encalhado dos Mares", StructureKind.AnimeGameLandmark, cx, cy, 11, 7, -1, 1, BiomeType.Jungle, 20,
                "[HOMENAGEM: One Piece] Grande galeao pirata com conves de capitao (Z:+1) e porao de carga secreto (Z:-1) encalhado na enseada!");
            structures.Add(info);
            FillRect(cx - 10, cy - 5, cx + 10, cy + 5, 0, TileType.Water, BiomeType.Jungle);
            // Casco alongado com proa afunilada a leste
            DrawHollowRect(cx - 7, cy - 3, cx + 5, cy + 3, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            DrawHollowRect(cx + 5, cy - 2, cx + 8, cy + 2, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx + 5, cy, 0, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx + 9, cy, 0, TileType.WoodWall, BiomeType.Jungle); // Bico de proa!
            // Cais de acesso de 2 tiles
            for (var y = cy + 3; y <= cy + 6; y++) { SetTile(cx - 1, y, 0, TileType.Dock, BiomeType.Jungle); SetTile(cx, y, 0, TileType.Dock, BiomeType.Jungle); }
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.Jungle); // Mastro central!
            _plaqueTiles[(cx, cy, 0)] = info;

            // Convés Superior + Cabine do Capitão (Z=+1)
            DrawHollowRect(cx - 6, cy - 2, cx + 5, cy + 2, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx + 3, cy, 1, TileType.TreasureChest, BiomeType.Jungle);
            chests.Add(new WorldChestSpawn("chest_onepiece", cx + 3, cy, 1, 25, BiomeType.Jungle, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkStairs(cx - 4, cy, 0, 1, landingDx: 1, landingDy: 0);

            // Porão de Carga do Navio (Z=-1)
            DrawHollowRect(cx - 6, cy - 2, cx + 4, cy + 2, -1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx + 2, cy, -1, TileType.Campfire, BiomeType.Jungle);
            LinkHoleDown(cx - 2, cy - 1, 0, -1, landingDx: 1, landingDy: 0);
        }

        // 8. Círculo de Transmutação Antigo (Fullmetal Alchemist) — Estrela geométrica + Laboratório Subterrâneo Z=-1!
        {
            var cx = 204; var cy = midY - 18;
            var info = new WorldStructureInfo(
                "lm_alchemy_circle", "Circulo de Transmutacao Antigo", StructureKind.AnimeGameLandmark, cx, cy, 9, 9, -1, 0, BiomeType.ArcaneRuins, 46,
                "[HOMENAGEM: Fullmetal Alchemist] Circulo duplo de transmutacao gravado em cristal com laboratorio alquimico oculto no subsolo (Z:-1)!");
            structures.Add(info);
            FillCircle(cx, cy, 8, 0, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            DrawRing(cx, cy, 8, 0, TileType.StoneWall, BiomeType.ArcaneRuins);
            for (var d = -1; d <= 1; d++) SetTile(cx + d, cy + 8, 0, TileType.Road, BiomeType.ArcaneRuins);
            DrawRing(cx, cy, 5, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx, cy + 5, 0, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            SetTile(cx, cy - 5, 0, TileType.Campfire, BiomeType.ArcaneRuins);
            SetTile(cx - 5, cy, 0, TileType.Campfire, BiomeType.ArcaneRuins);
            SetTile(cx + 5, cy, 0, TileType.Campfire, BiomeType.ArcaneRuins);
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.ArcaneRuins);
            _plaqueTiles[(cx, cy, 0)] = info;

            // Laboratório subterrâneo da Pedra Filosofal (Z=-1)
            FillRect(cx - 6, cy - 5, cx + 6, cy + 5, -1, TileType.CaveWall, BiomeType.ArcaneRuins);
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, -1, TileType.DungeonFloor, BiomeType.ArcaneRuins);
            SetTile(cx, cy - 2, -1, TileType.Altar, BiomeType.ArcaneRuins);
            SetTile(cx - 3, cy - 2, -1, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 3, cy - 2, -1, TileType.Crystal, BiomeType.ArcaneRuins);
            LinkHoleDown(cx + 3, cy + 2, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 9. Farol Antigo do Cabo (Tibia — 4 andares completos + casa do faroleiro + cais!)
        {
            var cx = -22; var cy = midY + 62;
            var info = new WorldStructureInfo(
                "lm_thais_lighthouse", "Farol Antigo do Cabo", StructureKind.Lighthouse, cx, cy, 9, 7, -1, 2, BiomeType.Plains, 12,
                "[HOMENAGEM: Tibia] Classico farol costeiro com casa do faroleiro, cais de pesca, porao secreto (Z:-1) e torre espiral ate a lanterna (Z:+2)!");
            structures.Add(info);
            // Torre circular + Casa anexa a oeste + Cais a leste
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy + 3, 0, TileType.Door, BiomeType.Plains);
            DrawHollowRect(cx - 8, cy - 2, cx - 3, cy + 3, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            SetTile(cx - 3, cy + 1, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx - 6, cy - 1, 0, TileType.Campfire, BiomeType.Plains);
            for (var x = cx + 4; x <= cx + 8; x++) { SetTile(x, cy, 0, TileType.Dock, BiomeType.Plains); SetTile(x, cy + 1, 0, TileType.Dock, BiomeType.Plains); }
            SetTile(cx - 1, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx - 1, cy - 1, 0)] = info;

            // Z=+1 e Z=+2
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 1, TileType.StoneWall, TileType.HouseFloor, BiomeType.Plains);
            LinkStairs(cx + 1, cy - 1, 0, 1, landingDx: -1, landingDy: 0);
            DrawHollowRect(cx - 2, cy - 2, cx + 2, cy + 2, 2, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy, 2, TileType.Campfire, BiomeType.Plains);
            LinkStairs(cx - 1, cy + 1, 1, 2, landingDx: 1, landingDy: 0);

            // Z=-1 Porão dos contrabandistas
            FillRect(cx - 6, cy - 4, cx + 4, cy + 4, -1, TileType.CaveWall, BiomeType.Plains);
            FillRect(cx - 5, cy - 3, cx + 3, cy + 3, -1, TileType.DungeonFloor, BiomeType.Plains);
            SetTile(cx - 4, cy - 2, -1, TileType.TreasureChest, BiomeType.Plains);
            chests.Add(new WorldChestSpawn("chest_lighthouse", cx - 4, cy - 2, -1, 14, BiomeType.Plains, RequiresGuards: false, GuardCount: 0, info.Name));
            LinkHoleDown(cx + 1, cy + 1, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 10. Santuário das Glicínias (Demon Slayer) — Jardim zen com lago, ponte e pavilhão de descanso!
        {
            var cx = 34; var cy = midY - 46;
            var info = new WorldStructureInfo(
                "lm_wisteria_sanctuary", "Santuario das Glicinias", StructureKind.AnimeGameLandmark, cx, cy, 8, 7, 0, 0, BiomeType.CherryBlossom, 6,
                "[HOMENAGEM: Demon Slayer] Jardim zen de glicinias e cerejeiras com lago ornamental e pavilhao sagrado. Descanse aqui [E] para recuperar Vida e Mana!",
                GrantsHealingRest: true);
            structures.Add(info);
            FillRect(cx - 7, cy - 6, cx + 7, cy + 6, 0, TileType.CherryGround, BiomeType.CherryBlossom);
            // Lago ornamental ao sul com ponte
            FillRect(cx - 5, cy + 2, cx + 5, cy + 4, 0, TileType.Water, BiomeType.CherryBlossom);
            SetTile(cx - 1, cy + 2, 0, TileType.Bridge, BiomeType.CherryBlossom);
            SetTile(cx, cy + 2, 0, TileType.Bridge, BiomeType.CherryBlossom);
            SetTile(cx - 1, cy + 3, 0, TileType.Bridge, BiomeType.CherryBlossom);
            SetTile(cx, cy + 3, 0, TileType.Bridge, BiomeType.CherryBlossom);
            SetTile(cx - 1, cy + 4, 0, TileType.Bridge, BiomeType.CherryBlossom);
            SetTile(cx, cy + 4, 0, TileType.Bridge, BiomeType.CherryBlossom);
            // Pavilhão de descanso ao norte
            DrawHollowRect(cx - 4, cy - 5, cx + 4, cy - 1, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.CherryBlossom);
            SetTile(cx, cy - 1, 0, TileType.Door, BiomeType.CherryBlossom);
            SetTile(cx, cy - 3, 0, TileType.Fountain, BiomeType.CherryBlossom);
            SetTile(cx - 6, cy - 3, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            SetTile(cx + 6, cy - 3, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            _plaqueTiles[(cx, cy - 3, 0)] = info;
        }

        // 11. Colina da Lâmina Negra (Berserk) — Colina de batalha cercada por espadas/monumentos e muralha quebrada!
        {
            var cx = -86; var cy = midY + 6;
            var info = new WorldStructureInfo(
                "lm_black_blade_hill", "Colina da Lamina Negra", StructureKind.AnimeGameLandmark, cx, cy, 7, 7, 0, 0, BiomeType.CursedGraveyard, 34,
                "[HOMENAGEM: Berserk] Topo de uma colina sombria onde repousa uma lamina colossal de ferro negro cercada pelas marcas do Eclipse.");
            structures.Add(info);
            FillCircle(cx, cy, 6, 0, TileType.GraveyardSoil, BiomeType.CursedGraveyard);
            SetTile(cx - 4, cy - 3, 0, TileType.StoneWall, BiomeType.CursedGraveyard);
            SetTile(cx - 3, cy - 4, 0, TileType.StoneWall, BiomeType.CursedGraveyard);
            SetTile(cx + 4, cy - 3, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx - 4, cy + 3, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx + 3, cy + 3, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx + 2, cy, 0, TileType.Campfire, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 12. Coliseu dos Duelos Arcanos (Yu-Gi-Oh!) — Arena monumental com arquibancadas elevadas Z=+1!
        {
            var cx = 162; var cy = midY - 88;
            var info = new WorldStructureInfo(
                "lm_pharaoh_arena", "Coliseu dos Duelos Arcanos", StructureKind.AnimeGameLandmark, cx, cy, 10, 8, 0, 1, BiomeType.Desert, 28,
                "[HOMENAGEM: Yu-Gi-Oh!] Grande coliseu de arenito com arquibancadas elevadas (Z:+1), dois pedestais de duelistas e obelisco milenar!");
            structures.Add(info);
            DrawHollowRect(cx - 9, cy - 7, cx + 9, cy + 7, 0, TileType.StoneWall, TileType.Sand, BiomeType.Desert);
            for (var dx = -1; dx <= 1; dx++)
            {
                SetTile(cx + dx, cy + 7, 0, TileType.Door, BiomeType.Desert);
                SetTile(cx + dx, cy - 7, 0, TileType.Door, BiomeType.Desert);
            }
            FillRect(cx - 6, cy - 4, cx + 6, cy + 4, 0, TileType.RuinsFloor, BiomeType.Desert);
            SetTile(cx - 5, cy, 0, TileType.Altar, BiomeType.Desert);
            SetTile(cx + 5, cy, 0, TileType.Altar, BiomeType.Desert);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.Desert);
            _plaqueTiles[(cx, cy, 0)] = info;
            // Arquibancada elevada em anel Z=+1!
            DrawHollowRect(cx - 9, cy - 7, cx + 9, cy + 7, 1, TileType.StoneWall, TileType.TownFloor, BiomeType.Desert);
            FillRect(cx - 6, cy - 4, cx + 6, cy + 4, 1, TileType.VoidAir, BiomeType.Desert);
            LinkStairs(cx - 7, cy + 5, 0, 1, landingDx: 1, landingDy: 0);
        }
    }

    // ===================== ESTRUTURAS EXTRAS DE AMBIENTAÇÃO =====================

    private void StampAtmosphericStructures(int midY, List<WorldStructureInfo> structures, List<WorldChestSpawn> chests)
    {
        // 1. Estalagem do Viajante (3 andares: Adega Z=-1, Salão/Estábulo Z=0, Quartos Z=+1!)
        {
            var cx = 74; var cy = midY - 2;
            var info = new WorldStructureInfo(
                "atm_inn_central", "Estalagem do Viajante", StructureKind.RoadsideInn, cx, cy, 9, 6, -1, 1, BiomeType.Plains, 5,
                "Estalagem tradicional da Estrada Real com salao principal, estabulo lateral, quartos no 2o andar (Z:+1) e adega no porao (Z:-1). Descanse na lareira [E]!",
                GrantsHealingRest: true);
            structures.Add(info);
            DrawHollowRect(cx - 6, cy - 4, cx + 4, cy + 4, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            SetTile(cx - 1, cy + 4, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx - 4, cy - 2, 0, TileType.Campfire, BiomeType.Plains);
            _plaqueTiles[(cx - 4, cy - 2, 0)] = info;
            // Estábulo lateral a leste
            DrawHollowRect(cx + 4, cy - 2, cx + 8, cy + 3, 0, TileType.Palisade, TileType.Grass, BiomeType.Plains);
            SetTile(cx + 6, cy + 3, 0, TileType.Road, BiomeType.Plains);
            // 2º andar Z=+1
            DrawHollowRect(cx - 5, cy - 3, cx + 3, cy + 3, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            LinkStairs(cx + 2, cy - 2, 0, 1, landingDx: -1, landingDy: 0);
            // Adega Z=-1
            DrawHollowRect(cx - 5, cy - 3, cx + 2, cy + 2, -1, TileType.CaveWall, TileType.DungeonFloor, BiomeType.Plains);
            LinkHoleDown(cx + 1, cy + 1, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 2. Mina Abandonada de Ferro-Estelar (3 galerias ramificadas com trilhos Z=-1!)
        {
            var cx = 116; var cy = midY + 34;
            var info = new WorldStructureInfo(
                "atm_mine_south", "Mina Abandonada de Ferro-Estelar", StructureKind.AbandonedMine, cx, cy, 11, 9, -1, 0, BiomeType.CrystalCavern, 16,
                "Antigo complexo minerador com acampamento na entrada e tres galerias de trilhos subterraneos repletas de cristais (Z:-1)!");
            structures.Add(info);
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.CaveFloor, BiomeType.Plains);
            DrawHollowRect(cx - 5, cy - 4, cx - 2, cy - 1, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            SetTile(cx - 2, cy - 2, 0, TileType.Door, BiomeType.Plains);
            for (var x = cx - 4; x <= cx + 3; x++) SetTile(x, cy + 1, 0, TileType.MineRail, BiomeType.Plains);
            SetTile(cx - 1, cy - 2, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx - 1, cy - 2, 0)] = info;

            // 3 Galerias ramificadas em Z=-1!
            FillRect(cx - 10, cy - 8, cx + 10, cy + 8, -1, TileType.CaveWall, BiomeType.CrystalCavern);
            FillRect(cx - 8, cy - 2, cx + 8, cy + 2, -1, TileType.CaveFloor, BiomeType.CrystalCavern);
            FillRect(cx - 2, cy - 7, cx + 2, cy + 7, -1, TileType.CaveFloor, BiomeType.CrystalCavern);
            for (var x = cx - 7; x <= cx + 7; x++) SetTile(x, cy, -1, TileType.MineRail, BiomeType.CrystalCavern);
            for (var y = cy - 6; y <= cy + 6; y++) SetTile(cx, y, -1, TileType.MineRail, BiomeType.CrystalCavern);
            SetTile(cx - 7, cy - 1, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx + 7, cy + 1, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx + 1, cy - 6, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx - 7, cy + 1, -1, TileType.TreasureChest, BiomeType.CrystalCavern);
            chests.Add(new WorldChestSpawn("chest_mine_south", cx - 7, cy + 1, -1, 20, BiomeType.CrystalCavern, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx + 3, cy + 1, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 3. Oásis das Águas Claras (Lago em meia-lua com ponte, tendas e palmeiras!)
        {
            var cx = 182; var cy = midY - 4;
            var info = new WorldStructureInfo(
                "atm_desert_oasis", "Oasis das Aguas Claras", StructureKind.DesertOasis, cx, cy, 8, 7, 0, 0, BiomeType.Desert, 22,
                "Um oasis luxuriante com tendas de caravana, ponte de madeira e fonte revigorante. Descanse [E] para recuperar forcas!",
                GrantsHealingRest: true);
            structures.Add(info);
            FillCircle(cx, cy, 7, 0, TileType.Sand, BiomeType.Desert);
            FillCircle(cx, cy, 3, 0, TileType.Water, BiomeType.Desert);
            for (var by = cy - 3; by <= cy + 3; by++)
                SetTile(cx, by, 0, TileType.Bridge, BiomeType.Desert);
            SetTile(cx, cy - 4, 0, TileType.Fountain, BiomeType.Desert);
            _plaqueTiles[(cx, cy - 4, 0)] = info;
            // Tenda de caravana ao oeste
            DrawHollowRect(cx - 6, cy - 2, cx - 4, cy + 1, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Desert);
            SetTile(cx - 4, cy, 0, TileType.Door, BiomeType.Desert);
            SetTile(cx - 5, cy + 3, 0, TileType.Campfire, BiomeType.Desert);
            SetTile(cx + 4, cy - 3, 0, TileType.Tree, BiomeType.Desert);
            SetTile(cx + 5, cy + 2, 0, TileType.Tree, BiomeType.Desert);
            SetTile(cx - 4, cy - 4, 0, TileType.Tree, BiomeType.Desert);
        }

        // 4. Círculo Megalítico dos Antigos (Duplo anel de monólitos + câmara rúnica Z=-1!)
        {
            var cx = -14; var cy = midY - 58;
            var info = new WorldStructureInfo(
                "atm_megalith", "Circulo Megalitico dos Antigos", StructureKind.MegalithCircle, cx, cy, 8, 8, -1, 0, BiomeType.Forest, 14,
                "Duplo anel de monolitos alinhados as estrelas de Slopia, com camara runica secreta no subsolo (Z:-1).");
            structures.Add(info);
            FillCircle(cx, cy, 7, 0, TileType.Grass, BiomeType.Forest);
            DrawRing(cx, cy, 6, 0, TileType.RuinsFloor, BiomeType.Forest);
            SetTile(cx, cy - 6, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx, cy + 6, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx - 6, cy, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx + 6, cy, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx - 4, cy - 4, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx + 4, cy - 4, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx - 4, cy + 4, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx + 4, cy + 4, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.Forest);
            _plaqueTiles[(cx, cy, 0)] = info;

            // Câmara rúnica Z=-1
            FillCircle(cx, cy, 5, -1, TileType.DungeonFloor, BiomeType.ArcaneRuins);
            SetTile(cx, cy - 2, -1, TileType.Crystal, BiomeType.ArcaneRuins);
            LinkHoleDown(cx + 2, cy + 2, 0, -1, landingDx: -1, landingDy: 0);
        }
    }
}
