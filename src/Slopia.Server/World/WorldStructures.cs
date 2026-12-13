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
/// Registro determinístico de TODAS as estruturas fixas e orgânicas do Mundo de Slopia:
/// - 3 Cidades elaboradas multi-andar (Z=-1..+2)
/// - 10 Masmorras físicas integradas ao mapa (Z=0 entrada + Z=-1 salões/baús + Z=-2 câmara do chefe)
/// - 4 Raides físicas Endgame espalhadas pelo mapa (Z=0 portão/salão + Z=-2/0 arena do chefe)
/// - Ruínas de cidades antigas com subsolos (Z=-1)
/// - 12 Estruturas de homenagem aos animes e jogos de inspiração
/// - Estruturas extras de ambientação (Estalagens, Minas Abandonadas, Farol, Círculos Megalíticos, Oásis, Santuários)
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

        // 1. Três Cidades Seguras distribuídas naturalmente (vales férteis, bastilha no altiplano central e cidadela arcana a leste)
        var townSpawn = new GridPos(18, midY);
        var centralSpawn = new GridPos(106, midY - 14);
        var easternSpawn = new GridPos(198, midY + 12);

        Cities =
        [
            new("vila_slopia", "Vila de Slopia", townSpawn, townSpawn.X - 13, townSpawn.X + 13, townSpawn.Y - 10, townSpawn.Y + 10),
            new("bastilha_sol", "Bastilha do Sol", centralSpawn, centralSpawn.X - 11, centralSpawn.X + 11, centralSpawn.Y - 9, centralSpawn.Y + 9),
            new("cidadela_astral", "Cidadela Astral", easternSpawn, easternSpawn.X - 11, easternSpawn.X + 11, easternSpawn.Y - 9, easternSpawn.Y + 9)
        ];

        var structures = new List<WorldStructureInfo>();
        var waystones = new List<WorldWaystoneInfo>();
        var chests = new List<WorldChestSpawn>();
        var bosses = new List<WorldBossSpawn>();
        var enemyVillages = new List<EnemyVillageTemplate>();

        // --- CIDADES ELABORADAS ---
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
                MinZ: -1,
                MaxZ: 2,
                ThemeBiome: BiomeType.Town,
                RecommendedLevel: city.Id == "vila_slopia" ? 1 : (city.Id == "bastilha_sol" ? 20 : 50),
                LorePlaque: city.Id switch
                {
                    "vila_slopia" => "Vila de Slopia — Berco dos aventureiros! Explore as torres de vigia (Z:+1/+2), a Taverna, a Forja e os Esgotos (Z:-1).",
                    "bastilha_sol" => "Bastilha do Sol — Fortaleza dourada das caravanas que cruzam o Deserto e a Savana. Seu Templo Solar ergue-se ao andar superior (Z:+1).",
                    _ => "Cidadela Astral — Bastiao dos arquivistas arcanos na fronteira leste. Suba a Espiral Astral (Z:+1/+2) para contemplar o continente!"
                },
                GrantsHealingRest: true,
                WaystoneId: wsId);
            structures.Add(sInfo);
            StampElaborateCity(city, sInfo, wsX, wsY, chests);
        }

        // --- 10 MASMORRAS FÍSICAS INTEGRADAS AO MAPA (Sem portal instanciado!) ---
        // Distribuídas organicamente em anéis de exploração natural pelo mundo (norte, sul, leste, oeste)
        (int X, int Y)[] dungeonAnchors =
        [
            (54, midY - 26),    // Lv 1-10: Cripta da Floresta Musgosa (perto da floresta norte)
            (68, midY + 34),    // Lv 11-20: Fosso do Pantano Putrido (sul pantanoso)
            (136, midY - 46),   // Lv 21-30: Templo das Dunas Calcinadas (nordeste deserto)
            (-48, midY - 38),   // Lv 31-40: Cidadela da Geada Eterna (noroeste congelado)
            (152, midY + 52),   // Lv 41-50: Forja dos Ecos Vulcanicos (sudeste vulcanico)
            (-76, midY + 46),   // Lv 51-60: Observatorio do Tempo Fraturado (sudoeste arcano)
            (242, midY - 58),   // Lv 61-70: Cavernas do Abismo Carmesim (extremo nordeste)
            (-112, midY - 12),  // Lv 71-80: Catedral do Eclipse Silencioso (extremo oeste sombrio)
            (256, midY + 56),   // Lv 81-90: Pinaculo da Tempestade Arcana (extremo sudeste)
            (296, midY + 4)     // Lv 91-100: Camara do Genesis de Slopia (coracao endgame leste)
        ];

        for (var i = 0; i < EndgameCatalog.DungeonTiers.Count; i++)
        {
            var tier = EndgameCatalog.DungeonTiers[i];
            var (ax, ay) = dungeonAnchors[i];
            // Pequeno deslocamento orgânico determinístico baseado na seed
            ax += rng.Next(-4, 5);
            ay += rng.Next(-4, 5);

            var wsId = $"ws_{tier.Id}";
            var wsX = ax;
            var wsY = ay + 6;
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
                RadiusX: 20,
                RadiusY: 14,
                MinZ: -2,
                MaxZ: 0,
                ThemeBiome: tier.ThemeBiome,
                RecommendedLevel: tier.BracketMin,
                LorePlaque: $"[MASMORRA Nv.{tier.BracketMin}-{tier.BracketMax}] {tier.Name}: {tier.Lore} Desca as escadas (>) para explorar as camaras subterraneas (Z:-1) e o covil de {tier.BossName} (Z:-2)!",
                WaystoneId: wsId,
                DungeonTierId: tier.Id);
            structures.Add(sInfo);

            StampPhysicalDungeon(tier, sInfo, ax, ay, wsX, wsY, chests, bosses);
        }

        // --- 4 RAIDES ENDGAME FÍSICAS ESPALHADAS PELO MAPA ---
        (int X, int Y, BiomeType Biome)[] raidAnchors =
        [
            (172, midY - 78, BiomeType.Volcano),          // Raid Lv.40: Cidadela das Cinzas
            (-128, midY + 72, BiomeType.ArcaneRuins),     // Raid Lv.60: Abismo do Crono-Arquivista
            (-156, midY - 78, BiomeType.CorruptedAbyss),  // Raid Lv.80: Santuario do Eclipse Eterno
            (338, midY - 22, BiomeType.CorruptedAbyss)    // Raid Lv.100: Trono do Devorador de Mundos
        ];

        for (var i = 0; i < EndgameCatalog.Raids.Count; i++)
        {
            var raid = EndgameCatalog.Raids[i];
            var (rx, ry, rBiome) = raidAnchors[i];
            rx += rng.Next(-3, 4);
            ry += rng.Next(-3, 4);

            var wsId = $"ws_{raid.Id}";
            var wsX = rx;
            var wsY = ry + 8;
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
                RadiusX: 18,
                RadiusY: 14,
                MinZ: -2,
                MaxZ: 1,
                ThemeBiome: rBiome,
                RecommendedLevel: raid.RecommendedLevel,
                LorePlaque: $"[RAIDE ENDGAME Nv.{raid.RecommendedLevel}] {raid.Name} ({raid.MinPlayersRecommended}-{raid.MaxPlayersRecommended} jogadores): {raid.Lore} Desca as grandes escadarias (>) rumo a Arena de {raid.BossName}!",
                WaystoneId: wsId,
                RaidId: raid.Id);
            structures.Add(sInfo);

            StampPhysicalRaid(raid, sInfo, rx, ry, wsX, wsY, chests, bosses);
        }

        // --- RUÍNAS DE CIDADES ANTIGAS (com subsolo Z=-1 e tesouros) ---
        var ruinSpecs = new (string Id, string Name, int X, int Y, BiomeType Biome, int Lv, string Lore)[]
        {
            ("ruin_valoria", "Ruinas de Valoria", 64, midY - 4, BiomeType.Plains, 8, "Antiga capital comercial abandonada apos o Cataclismo. Seus poroes (Z:-1) ainda guardam cofres esquecidos."),
            ("ruin_eld", "Cidade Submersa de Eld", 92, midY + 46, BiomeType.Swamp, 18, "Muralhas musgosas de uma cidade tomada pelo pantano. Os alicerces afundados (Z:-1) ecoam passos espectrais."),
            ("ruin_solaris", "Metropole Calcinada das Dunas", 148, midY - 22, BiomeType.Desert, 28, "Colunas de arenito e aquedutos partidos de um imperio solar soterrado pelas dunas."),
            ("ruin_boreal", "Bastiao Congelado de Nord", -34, midY - 66, BiomeType.Tundra, 38, "Quartel-general soterrado pela neve eterna. Sua cripta subterranea abriga reliquias antigas.")
        };

        foreach (var r in ruinSpecs)
        {
            var sInfo = new WorldStructureInfo(
                r.Id, r.Name, StructureKind.CityRuins, r.X, r.Y, 11, 9, -1, 0, r.Biome, r.Lv, r.Lore);
            structures.Add(sInfo);
            StampCityRuins(sInfo, chests);
        }

        // --- 12 ESTRUTURAS DE HOMENAGEM AOS ANIMES E JOGOS DE INSPIRACAO ---
        StampAnimeAndGameLandmarks(midY, structures, waystones, chests);

        // --- ESTRUTURAS EXTRAS DE AMBIENTAÇÃO (Estalagens, Minas, Oásis, Círculos Megalíticos, Fontes Sagradas) ---
        StampAtmosphericStructures(midY, structures, chests);

        // --- 6 ALDEIAS DE INIMIGOS QUE SE EXPANDEM COM O TEMPO ---
        enemyVillages.AddRange(
        [
            new("vil_goblin_leste", "Aldeia Goblin do Bosque", 44, midY + 14, BiomeType.Forest, 5, "Guerreiro Goblin", 'g', "#FF7755", "Chefe Goblin Presa-de-Ferro", 'G'),
            new("vil_bandidos_savana", "Fortim dos Bandidos da Savana", 84, midY - 30, BiomeType.Savanna, 16, "Corsario da Savana", 'B', "#E59844", "Capitao Bandido Varek", 'K'),
            new("vil_orc_pantano", "Acampamento dos Guerreiros do Lodo", 122, midY + 26, BiomeType.Swamp, 22, "Bruto do Pantano", 'O', "#66DD77", "Senhor de Guerra Grash", 'H'),
            new("vil_culto_cemiterio", "Vila dos Cultistas da Lapide", -26, midY + 28, BiomeType.CursedGraveyard, 32, "Acolito Sombrio", 'S', "#AA66FF", "Sumo-Cultista Malakor", 'M'),
            new("vil_geada_norte", "Cla dos Invasores da Nevasca", -66, midY - 54, BiomeType.Tundra, 40, "Invasor Glacial", 'Y', "#88CCFF", "Jarl do Gelo Skarn", 'D'),
            new("vil_cinzas_sul", "Bastiao da Legiao das Cinzas", 174, midY + 34, BiomeType.Ashlands, 56, "Soldado das Cinzas", 'D', "#FF5533", "Comandante Igneo Kaelen", 'M')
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
                LorePlaque: $"[ALDEIA INIMIGA] {ev.Name} — Esta aldeia hostil tenta expandir suas palicadas e postos conforme o tempo passa! Derrote seus defensores e o Chefe ({ev.ChieftainName}) para conter o avanco!"));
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

    // ===================== CONSTRUTORES DE ESTRUTURAS =====================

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

    private void LinkStairs(int x, int y, int lowZ, int highZ, int landingDx = 0, int landingDy = 1)
    {
        // No andar inferior: '<' (StairsUp) leva para (x + landingDx, y + landingDy, highZ)
        // No andar superior: '>' (StairsDown) retorna para (x + landingDx, y + landingDy, lowZ) (mesmo lado livre!)
        SetTile(x, y, lowZ, TileType.StairsUp);
        SetTile(x, y, highZ, TileType.StairsDown);
        _stairLinks[(x, y, lowZ)] = new GridPos3D(x + landingDx, y + landingDy, highZ);
        _stairLinks[(x, y, highZ)] = new GridPos3D(x + landingDx, y + landingDy, lowZ);
    }

    private void LinkHoleDown(int x, int y, int topZ, int bottomZ, int landingDx = 0, int landingDy = 1)
    {
        // No andar superior: '>' (StairsDown) desce para (x + landingDx, y + landingDy, bottomZ)
        // No andar inferior: '<' (StairsUp) sobe para (x + landingDx, y + landingDy, topZ)
        SetTile(x, y, topZ, TileType.StairsDown);
        SetTile(x, y, bottomZ, TileType.StairsUp);
        _stairLinks[(x, y, topZ)] = new GridPos3D(x + landingDx, y + landingDy, bottomZ);
        _stairLinks[(x, y, bottomZ)] = new GridPos3D(x + landingDx, y + landingDy, topZ);
    }

    private void StampElaborateCity(CityHubInfo city, WorldStructureInfo info, int wsX, int wsY, List<WorldChestSpawn> chests)
    {
        var cx = city.Spawn.X;
        var cy = city.Spawn.Y;
        var minX = city.MinX;
        var maxX = city.MaxX;
        var minY = city.MinY;
        var maxY = city.MaxY;

        // 1. Piso principal da cidade + muralhas de pedra com 4 portões largos e guaritas
        DrawHollowRect(minX, minY, maxX, maxY, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);

        // 4 Portões largos (3 tiles de largura)
        for (var d = -1; d <= 1; d++)
        {
            SetTile(cx + d, minY, 0, TileType.Road, BiomeType.Town);
            SetTile(cx + d, maxY, 0, TileType.Road, BiomeType.Town);
            SetTile(minX, cy + d, 0, TileType.Road, BiomeType.Town);
            SetTile(maxX, cy + d, 0, TileType.Road, BiomeType.Town);
        }

        // Avenidas cruzadas pavimentadas
        for (var x = minX + 1; x < maxX; x++) SetTile(x, cy, 0, TileType.Road, BiomeType.Town);
        for (var y = minY + 1; y < maxY; y++) SetTile(cx, y, 0, TileType.Road, BiomeType.Town);

        // 2. Praça Central com Fonte, Jardins, Monumento de Lore e Pedra de Teleporte (Waystone)
        FillRect(cx - 3, cy - 3, cx + 3, cy + 3, 0, TileType.TownFloor, BiomeType.Town);
        SetTile(cx, cy - 1, 0, TileType.Fountain, BiomeType.Town);
        _plaqueTiles[(cx, cy - 1, 0)] = info;
        SetTile(wsX, wsY, 0, TileType.Waystone, BiomeType.Town); // Pedra de Teleporte na Praça!
        SetTile(cx - 2, cy + 2, 0, TileType.FlowerBed, BiomeType.Town);
        SetTile(cx + 2, cy + 2, 0, TileType.FlowerBed, BiomeType.Town);
        SetTile(cx - 2, cy - 3, 0, TileType.FlowerBed, BiomeType.Town);
        SetTile(cx + 2, cy - 3, 0, TileType.FlowerBed, BiomeType.Town);

        // Garante spawn 100% livre
        SetTile(cx, cy, 0, TileType.TownFloor, BiomeType.Town);

        // 3. Quarteirões elaborados (Mercado NW, Forja NE, Taverna SW, Quartel/Templo SE)
        // Mercado (Noroeste) — preserva posição de NPC mercador (cx-2/-3, cy-2)
        DrawHollowRect(minX + 2, minY + 2, cx - 2, cy - 2, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 2, cy - 3, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 4, cy - 2, 0, TileType.Door, BiomeType.Town);
        SetTile(cx - 2, cy - 2, 0, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 3, cy - 2, 0, TileType.HouseFloor, BiomeType.Town);

        // Forja / Ferreiro (Nordeste) — preserva posição de NPC ferreiro (cx+3, cy-2)
        DrawHollowRect(cx + 2, minY + 2, maxX - 2, cy - 2, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx + 2, cy - 3, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 4, cy - 2, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 3, cy - 2, 0, TileType.HouseFloor, BiomeType.Town);
        SetTile(maxX - 3, minY + 3, 0, TileType.Campfire, BiomeType.Town); // Fornalha acesa!

        // Taverna / Estalagem (Sudoeste) com lareira e escada para o 2º andar (Z=+1)
        DrawHollowRect(minX + 2, cy + 2, cx - 2, maxY - 2, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx - 4, cy + 2, 0, TileType.Door, BiomeType.Town);
        SetTile(minX + 4, maxY - 3, 0, TileType.Campfire, BiomeType.Town);
        _plaqueTiles[(minX + 4, maxY - 3, 0)] = info;

        // Salão da Guarda / Biblioteca (Sudeste)
        DrawHollowRect(cx + 2, cy + 2, maxX - 2, maxY - 2, 0, TileType.StoneWall, TileType.HouseFloor, BiomeType.Town);
        SetTile(cx + 4, cy + 2, 0, TileType.Door, BiomeType.Town);
        SetTile(cx + 5, cy, 0, TileType.Road, BiomeType.Town); // Capitã Valéria no portão leste!
        SetTile(cx, cy - 4, 0, TileType.Road, BiomeType.Town); // Sábia Lyra no norte!
        SetTile(cx, cy + 3, 0, TileType.Road, BiomeType.Town); // Cronista Mira / Comandante Riven no sul!

        // 4. Níveis de Elevação (Tipo Tibia!) — 4 Torres de Vigia nos cantos (Z=+1 e Z=+2) + Muralha caminhável (Z=+1)!
        (int Tx, int Ty)[] towers =
        [
            (minX + 1, minY + 1),
            (maxX - 1, minY + 1),
            (minX + 1, maxY - 1),
            (maxX - 1, maxY - 1)
        ];

        // Passarela da muralha no andar Z = +1 ligando as 4 torres!
        for (var x = minX; x <= maxX; x++)
        {
            SetTile(x, minY, 1, TileType.TownFloor, BiomeType.Town);
            SetTile(x, maxY, 1, TileType.TownFloor, BiomeType.Town);
        }
        for (var y = minY; y <= maxY; y++)
        {
            SetTile(minX, y, 1, TileType.TownFloor, BiomeType.Town);
            SetTile(maxX, y, 1, TileType.TownFloor, BiomeType.Town);
        }

        // Segundo andar da Taverna (Z=+1) com vista panorâmica
        DrawHollowRect(minX + 2, cy + 2, cx - 2, maxY - 2, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Town);
        LinkStairs(minX + 3, cy + 3, 0, 1, landingDx: 1, landingDy: 0);

        // Torres de vigia: Z=0 -> Z=+1 (e Torre NW sobe até Z=+2 Mirante!)
        for (var i = 0; i < towers.Length; i++)
        {
            var (tx, ty) = towers[i];
            FillRect(tx - 1, ty - 1, tx + 1, ty + 1, 1, TileType.TownFloor, BiomeType.Town);
            var ldx = tx < cx ? 1 : -1;
            LinkStairs(tx, ty, 0, 1, landingDx: ldx, landingDy: 0);

            if (i == 0)
            {
                // Torre Principal sobe até Z = +2 (Mirante da Cidade!)
                DrawHollowRect(tx - 1, ty - 1, tx + 2, ty + 2, 2, TileType.StoneWall, TileType.TownFloor, BiomeType.Town);
                SetTile(tx + 1, ty + 1, 2, TileType.Monument, BiomeType.Town);
                _plaqueTiles[(tx + 1, ty + 1, 2)] = info;
                LinkStairs(tx + 1, ty, 1, 2, landingDx: 0, landingDy: 1);
            }
        }

        // 5. Subsolo / Esgotos / Catacumbas da Cidade (Z = -1) acessíveis pela escada no sul da cidade!
        var sewerX = cx + 3;
        var sewerY = maxY - 3;
        DrawHollowRect(cx - 6, cy + 1, cx + 6, maxY - 1, -1, TileType.CaveWall, TileType.DungeonFloor, BiomeType.Town);
        // Canal de água subterrâneo com ponte
        for (var x = cx - 5; x <= cx + 5; x++)
        {
            SetTile(x, cy + 5, -1, x == cx ? TileType.Bridge : TileType.Water, BiomeType.Town);
        }
        SetTile(cx - 4, cy + 3, -1, TileType.TreasureChest, BiomeType.Town);
        chests.Add(new WorldChestSpawn(
            $"chest_city_{city.Id}", cx - 4, cy + 3, -1,
            Math.Max(2, info.RecommendedLevel), BiomeType.Plains, RequiresGuards: false, GuardCount: 0, $"{city.Name} (Subsolo)"));
        LinkHoleDown(sewerX, sewerY, 0, -1, landingDx: -1, landingDy: 0);
    }

    private void StampPhysicalDungeon(
        DungeonTierDefinition tier,
        WorldStructureInfo info,
        int cx,
        int cy,
        int wsX,
        int wsY,
        List<WorldChestSpawn> chests,
        List<WorldBossSpawn> bosses)
    {
        var b = tier.ThemeBiome;

        // 1. SUPERFÍCIE (Z = 0): Fachada monumental da Masmorra integrada diretamente ao mapa (sem portal!)
        DrawHollowRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        // Portão Sul aberto com pilares e estrada até a Waystone
        for (var dx = -1; dx <= 1; dx++)
            SetTile(cx + dx, cy + 4, 0, TileType.Door, b);
        for (var y = cy + 5; y <= wsY + 2; y++)
            SetTile(cx, y, 0, TileType.Road, b);
        SetTile(cx - 2, cy + 5, 0, TileType.Monument, b);
        SetTile(cx + 2, cy + 5, 0, TileType.Monument, b);
        _plaqueTiles[(cx - 2, cy + 5, 0)] = info;
        _plaqueTiles[(cx + 2, cy + 5, 0)] = info;

        // Waystone na entrada da Masmorra + entorno caminhável garantido
        FillRect(wsX - 1, wsY - 1, wsX + 1, wsY + 1, 0, TileType.Road, b);
        SetTile(wsX, wsY, 0, TileType.Waystone, b);

        // Escadaria no interior da estrutura descendo diretamente para o 1º Subsolo (Z = -1)
        LinkHoleDown(cx, cy - 1, 0, -1, landingDx: 0, landingDy: 1);

        // 2. 1º SUBSOLO (Z = -1): Complexo de salas, corredores, armadilhas e 2–3 Baús com Guardiões!
        FillRect(cx - 18, cy - 12, cx + 18, cy + 12, -1, TileType.CaveWall, b);

        // Sala de Entrada Z=-1
        FillRect(cx - 3, cy - 3, cx + 3, cy + 3, -1, TileType.DungeonFloor, b);
        // Restaura escada de subida para Z=0
        SetTile(cx, cy - 1, -1, TileType.StairsUp, b);

        // Corredor Oeste -> Câmara do Tesouro Oeste
        FillRect(cx - 14, cy - 1, cx - 3, cy + 1, -1, TileType.DungeonFloor, b);
        SetTile(cx - 7, cy, -1, TileType.TrapTile, b);
        FillRect(cx - 16, cy - 5, cx - 10, cy + 5, -1, TileType.DungeonFloor, b);
        SetTile(cx - 13, cy, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_w", cx - 13, cy, -1, tier.BracketMax, b, RequiresGuards: true, GuardCount: tier.BracketMin >= 31 ? 2 : 1, tier.Name));

        // Corredor Leste -> Câmara do Tesouro Leste
        FillRect(cx + 3, cy - 1, cx + 14, cy + 1, -1, TileType.DungeonFloor, b);
        SetTile(cx + 7, cy, -1, TileType.TrapTile, b);
        FillRect(cx + 10, cy - 5, cx + 16, cy + 5, -1, TileType.DungeonFloor, b);
        SetTile(cx + 13, cy, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_e", cx + 13, cy, -1, tier.BracketMax, b, RequiresGuards: true, GuardCount: tier.BracketMin >= 31 ? 2 : 1, tier.Name));

        // Corredor Norte -> Antecâmara Profunda com escada para Z = -2 (Câmara do Chefe!)
        FillRect(cx - 1, cy - 10, cx + 1, cy - 3, -1, TileType.DungeonFloor, b);
        SetTile(cx, cy - 6, -1, TileType.TrapTile, b);
        FillRect(cx - 4, cy - 11, cx + 4, cy - 8, -1, TileType.DungeonFloor, b);

        // 3. 2º SUBSOLO (Z = -2): Câmara Monumental do Chefe da Masmorra!
        FillRect(cx - 12, cy - 16, cx + 12, cy - 2, -2, TileType.CaveWall, b);
        FillRect(cx - 9, cy - 14, cx + 9, cy - 4, -2, TileType.DungeonFloor, b);
        // Pilares na sala do Boss
        SetTile(cx - 5, cy - 11, -2, TileType.StoneWall, b);
        SetTile(cx + 5, cy - 11, -2, TileType.StoneWall, b);
        SetTile(cx - 5, cy - 7, -2, TileType.StoneWall, b);
        SetTile(cx + 5, cy - 7, -2, TileType.StoneWall, b);
        SetTile(cx, cy - 13, -2, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{tier.Id}_boss", cx, cy - 13, -2, tier.BracketMax, b, RequiresGuards: false, GuardCount: 0, $"{tier.Name} (Tesouro do Chefe)"));

        LinkHoleDown(cx, cy - 9, -1, -2, landingDx: 0, landingDy: 2);

        bosses.Add(new WorldBossSpawn(
            BossKey: $"boss_{tier.Id}",
            Name: tier.BossName,
            Glyph: tier.BossGlyph,
            ColorHex: "#FF2255",
            X: cx,
            Y: cy - 10,
            Z: -2,
            Level: tier.BracketMax,
            ThemeBiome: b,
            IsRaidBoss: false,
            RaidId: null,
            DungeonTierId: tier.Id,
            StructureName: tier.Name));
    }

    private void StampPhysicalRaid(
        RaidDefinition raid,
        WorldStructureInfo info,
        int cx,
        int cy,
        int wsX,
        int wsY,
        List<WorldChestSpawn> chests,
        List<WorldBossSpawn> bosses)
    {
        var b = info.ThemeBiome;

        // 1. SUPERFÍCIE (Z = 0): Grande Fortaleza / Portal de Pedra da Raide com Waystone e Salão de Preparação!
        DrawHollowRect(cx - 8, cy - 6, cx + 8, cy + 6, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        // Portão Sul monumental
        for (var dx = -2; dx <= 2; dx++)
            SetTile(cx + dx, cy + 6, 0, TileType.Road, b);
        for (var y = cy + 6; y <= wsY + 2; y++)
        {
            SetTile(cx - 1, y, 0, TileType.Road, b);
            SetTile(cx, y, 0, TileType.Road, b);
            SetTile(cx + 1, y, 0, TileType.Road, b);
        }

        SetTile(cx - 3, cy + 6, 0, TileType.Monument, b);
        SetTile(cx + 3, cy + 6, 0, TileType.Monument, b);
        SetTile(cx - 4, cy + 2, 0, TileType.Campfire, b);
        SetTile(cx + 4, cy + 2, 0, TileType.Campfire, b);
        _plaqueTiles[(cx - 3, cy + 6, 0)] = info;
        _plaqueTiles[(cx + 3, cy + 6, 0)] = info;

        // Waystone da Raide
        FillRect(wsX - 1, wsY - 1, wsX + 1, wsY + 1, 0, TileType.Road, b);
        SetTile(wsX, wsY, 0, TileType.Waystone, b);

        // Escadaria grandiosa descendo para a Arena Subterrânea da Raide (Z = -2, via antecâmara Z = -1)
        LinkHoleDown(cx, cy - 2, 0, -1, landingDx: 0, landingDy: 2);

        // 2. ANTECÂMARA DE PREPARAÇÃO (Z = -1) com altares de preparo e descida final
        FillRect(cx - 10, cy - 8, cx + 10, cy + 8, -1, TileType.CaveWall, b);
        FillRect(cx - 7, cy - 5, cx + 7, cy + 5, -1, TileType.RuinsFloor, b);
        SetTile(cx, cy - 2, -1, TileType.StairsUp, b);
        SetTile(cx - 4, cy, -1, TileType.Altar, b);
        SetTile(cx + 4, cy, -1, TileType.Altar, b);
        _plaqueTiles[(cx - 4, cy, -1)] = info;

        // 3. GRANDE ARENA DO CHEFE DE RAIDE (Z = -2) — comporta 4 a 8+ jogadores simultaneamente!
        FillRect(cx - 16, cy - 13, cx + 16, cy + 13, -2, TileType.CaveWall, b);
        FillRect(cx - 14, cy - 11, cx + 14, cy + 11, -2, TileType.DungeonFloor, b);
        // Pilares simétricos + anel de lava/cristal decorativo nos cantos
        SetTile(cx - 8, cy - 6, -2, TileType.Crystal, b);
        SetTile(cx + 8, cy - 6, -2, TileType.Crystal, b);
        SetTile(cx - 8, cy + 6, -2, TileType.Crystal, b);
        SetTile(cx + 8, cy + 6, -2, TileType.Crystal, b);
        SetTile(cx, cy - 9, -2, TileType.Altar, b);

        // Cofre Mítico de Recompensa ao fundo da Arena
        SetTile(cx, cy - 10, -2, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{raid.Id}", cx, cy - 10, -2, raid.RecommendedLevel, b, RequiresGuards: false, GuardCount: 0, raid.Name));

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

    private void StampCityRuins(WorldStructureInfo info, List<WorldChestSpawn> chests)
    {
        var cx = info.CenterX;
        var cy = info.CenterY;
        var b = info.ThemeBiome;

        FillRect(cx - 9, cy - 7, cx + 9, cy + 7, 0, TileType.RuinsFloor, b);
        // Muralhas parcialmente desmoronadas (com aberturas orgânicas)
        for (var x = cx - 9; x <= cx + 9; x++)
        {
            if (Math.Abs(x - cx) is > 2 and not 5)
            {
                SetTile(x, cy - 7, 0, TileType.StoneWall, b);
                SetTile(x, cy + 7, 0, TileType.StoneWall, b);
            }
        }
        for (var y = cy - 7; y <= cy + 7; y++)
        {
            if (Math.Abs(y - cy) is > 1 and not 4)
            {
                SetTile(cx - 9, y, 0, TileType.StoneWall, b);
                SetTile(cx + 9, y, 0, TileType.StoneWall, b);
            }
        }

        // Ruínas de casas e praça partida
        DrawHollowRect(cx - 7, cy - 5, cx - 3, cy - 2, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        SetTile(cx - 5, cy - 2, 0, TileType.RuinsFloor, b);
        DrawHollowRect(cx + 3, cy + 2, cx + 7, cy + 5, 0, TileType.StoneWall, TileType.RuinsFloor, b);
        SetTile(cx + 3, cy + 3, 0, TileType.RuinsFloor, b);

        SetTile(cx, cy, 0, TileType.Monument, b);
        _plaqueTiles[(cx, cy, 0)] = info;

        // Porão soterrado (Z = -1) com baú e armadilha!
        FillRect(cx - 6, cy - 5, cx + 6, cy + 5, -1, TileType.CaveWall, b);
        FillRect(cx - 4, cy - 3, cx + 4, cy + 3, -1, TileType.DungeonFloor, b);
        SetTile(cx - 2, cy, -1, TileType.TrapTile, b);
        SetTile(cx + 3, cy - 2, -1, TileType.TreasureChest, b);
        chests.Add(new WorldChestSpawn($"chest_{info.Id}", cx + 3, cy - 2, -1, info.RecommendedLevel + 4, b, RequiresGuards: true, GuardCount: 1, info.Name));
        LinkHoleDown(cx + 2, cy - 2, 0, -1, landingDx: -1, landingDy: 0);
    }

    private void StampAnimeAndGameLandmarks(
        int midY,
        List<WorldStructureInfo> structures,
        List<WorldWaystoneInfo> waystones,
        List<WorldChestSpawn> chests)
    {
        // 1. Reator de Mako & Cratera da Lifestream (Final Fantasy VII)
        {
            var cx = 74; var cy = midY + 14;
            var info = new WorldStructureInfo(
                "lm_mako_reactor", "Reator de Mako No. 1", StructureKind.AnimeGameLandmark, cx, cy, 8, 8, -1, 0, BiomeType.ArcaneRuins, 18,
                "[HOMENAGEM: Final Fantasy VII] Reator de Mako abandonado pulsando energia esmeralda da Corrente Vital. Desca ao nucleo subterraneo (Z:-1)!",
                GrantsHealingRest: true);
            structures.Add(info);
            DrawHollowRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            SetTile(cx, cy + 5, 0, TileType.Door, BiomeType.ArcaneRuins);
            SetTile(cx - 2, cy - 2, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 2, cy - 2, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.ArcaneRuins);
            _plaqueTiles[(cx, cy, 0)] = info;
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, -1, TileType.CaveWall, BiomeType.CrystalCavern);
            FillRect(cx - 4, cy - 3, cx + 4, cy + 3, -1, TileType.DungeonFloor, BiomeType.CrystalCavern);
            SetTile(cx, cy - 2, -1, TileType.Altar, BiomeType.CrystalCavern);
            SetTile(cx - 3, cy - 2, -1, TileType.TreasureChest, BiomeType.CrystalCavern);
            chests.Add(new WorldChestSpawn("chest_mako", cx - 3, cy - 2, -1, 22, BiomeType.CrystalCavern, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx + 3, cy + 2, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 2. Santuário da Fogueira de Cinzas (Dark Souls / Elden Ring)
        {
            var cx = 42; var cy = midY - 12;
            var wsId = "ws_fogueira_cinzas";
            waystones.Add(new WorldWaystoneInfo(wsId, "Santuario da Fogueira", WaystoneKind.Landmark, cx + 4, cy + 3, 0, "Santuario da Fogueira", 5));
            var info = new WorldStructureInfo(
                "lm_bonfire_shrine", "Santuario da Fogueira de Cinzas", StructureKind.AnimeGameLandmark, cx, cy, 6, 6, 0, 0, BiomeType.Plains, 5,
                "[HOMENAGEM: Dark Souls / Elden Ring] Uma Espada Espiral arde eternamente na Fogueira. Interagir [E] restaura toda sua Vida e Mana!",
                GrantsHealingRest: true, WaystoneId: wsId);
            structures.Add(info);
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.RuinsFloor, BiomeType.Plains);
            SetTile(cx - 4, cy - 3, 0, TileType.StoneWall, BiomeType.Plains);
            SetTile(cx + 4, cy - 3, 0, TileType.StoneWall, BiomeType.Plains);
            SetTile(cx - 4, cy + 3, 0, TileType.StoneWall, BiomeType.Plains);
            SetTile(cx, cy, 0, TileType.Campfire, BiomeType.Plains);
            SetTile(cx, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            SetTile(cx + 4, cy + 3, 0, TileType.Waystone, BiomeType.Plains);
            _plaqueTiles[(cx, cy, 0)] = info;
            _plaqueTiles[(cx, cy - 1, 0)] = info;
        }

        // 3. Templo Duplo do Monarca das Sombras (Solo Leveling)
        {
            var cx = -18; var cy = midY - 18;
            var info = new WorldStructureInfo(
                "lm_double_dungeon", "Templo Duplo do Arquiteto", StructureKind.AnimeGameLandmark, cx, cy, 9, 9, -1, 0, BiomeType.CursedGraveyard, 30,
                "[HOMENAGEM: Solo Leveling] 'Adore o Soberano. Louve o Soberano. Prove sua fe.' Desca ao salao das estatuas colossais (Z:-1)!");
            structures.Add(info);
            DrawHollowRect(cx - 4, cy - 3, cx + 4, cy + 3, 0, TileType.StoneWall, TileType.RuinsFloor, BiomeType.CursedGraveyard);
            SetTile(cx, cy + 3, 0, TileType.Door, BiomeType.CursedGraveyard);
            SetTile(cx - 2, cy - 1, 0, TileType.Monument, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx - 2, cy - 1, 0)] = info;
            // Salão subterrâneo das estátuas + altar central
            FillRect(cx - 8, cy - 7, cx + 8, cy + 7, -1, TileType.CaveWall, BiomeType.CursedGraveyard);
            FillRect(cx - 7, cy - 6, cx + 7, cy + 6, -1, TileType.DungeonFloor, BiomeType.CursedGraveyard);
            for (var sx = cx - 5; sx <= cx + 5; sx += 2)
            {
                SetTile(sx, cy - 5, -1, TileType.Monument, BiomeType.CursedGraveyard);
                SetTile(sx, cy + 5, -1, TileType.Monument, BiomeType.CursedGraveyard);
            }
            SetTile(cx, cy, -1, TileType.Altar, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx, cy, -1)] = info;
            SetTile(cx, cy - 3, -1, TileType.TreasureChest, BiomeType.CursedGraveyard);
            chests.Add(new WorldChestSpawn("chest_solo_leveling", cx, cy - 3, -1, 34, BiomeType.CursedGraveyard, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx, cy, 0, -1, landingDx: 0, landingDy: 3);
        }

        // 4. Santuário das Chamas Malevolentes (Jujutsu Kaisen)
        {
            var cx = 136; var cy = midY + 18;
            var info = new WorldStructureInfo(
                "lm_malevolent_shrine", "Santuario do Selo Amaldicoado", StructureKind.AnimeGameLandmark, cx, cy, 7, 6, 0, 0, BiomeType.Ashlands, 42,
                "[HOMENAGEM: Jujutsu Kaisen] Um santuario carmesim cercado por brasas e runas de Expansao de Dominio. Sente-se uma pressao amaldicoada esmagadora!");
            structures.Add(info);
            FillRect(cx - 6, cy - 5, cx + 6, cy + 5, 0, TileType.AshGround, BiomeType.Ashlands);
            DrawHollowRect(cx - 4, cy - 3, cx + 4, cy + 3, 0, TileType.Lava, TileType.RuinsFloor, BiomeType.Ashlands);
            SetTile(cx, cy + 3, 0, TileType.Bridge, BiomeType.Ashlands);
            SetTile(cx, cy - 1, 0, TileType.Altar, BiomeType.Ashlands);
            SetTile(cx - 2, cy - 1, 0, TileType.Monument, BiomeType.Ashlands);
            SetTile(cx + 2, cy - 1, 0, TileType.Monument, BiomeType.Ashlands);
            _plaqueTiles[(cx, cy - 1, 0)] = info;
            SetTile(cx, cy - 2, 0, TileType.TreasureChest, BiomeType.Ashlands);
            chests.Add(new WorldChestSpawn("chest_jjk", cx, cy - 2, 0, 44, BiomeType.Ashlands, RequiresGuards: true, GuardCount: 1, info.Name));
        }

        // 5. Colina das Espadas Infinitas (Fate / Unlimited Blade Works)
        {
            var cx = 96; var cy = midY - 42;
            var info = new WorldStructureInfo(
                "lm_blade_hill", "Colina das Espadas Infinitas", StructureKind.AnimeGameLandmark, cx, cy, 8, 6, 0, 0, BiomeType.Savanna, 24,
                "[HOMENAGEM: Fate / Unlimited Blade Works] Dezenas de laminas antigas cravadas sob o crepusculo dourado. 'Eu sou o osso da minha espada.'");
            structures.Add(info);
            FillRect(cx - 7, cy - 5, cx + 7, cy + 5, 0, TileType.SavannaGrass, BiomeType.Savanna);
            for (var sx = cx - 5; sx <= cx + 5; sx += 2)
            {
                SetTile(sx, cy - 3, 0, TileType.Monument, BiomeType.Savanna);
                SetTile(sx, cy + 3, 0, TileType.Monument, BiomeType.Savanna);
            }
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.Savanna);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 6. Torre Celeste do Vigia (Dragon Ball — Torre de Karin & Templo de Kami Z=0 -> +1 -> +2!)
        {
            var cx = 56; var cy = midY - 50;
            var info = new WorldStructureInfo(
                "lm_kami_lookout", "Torre Celeste do Vigia", StructureKind.AnimeGameLandmark, cx, cy, 7, 7, 0, 2, BiomeType.Plains, 15,
                "[HOMENAGEM: Dragon Ball] Uma torre colossal que toca as nuvens! Suba as escadas (<) ate o Templo Celeste (Z:+2) para descansar e contemplar o ceu!",
                GrantsHealingRest: true);
            structures.Add(info);
            // Base Z=0
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy + 3, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx, cy - 1, 0)] = info;
            // Andar Z=+1 (Torre de Karin)
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 1, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            LinkStairs(cx - 1, cy, 0, 1, landingDx: 1, landingDy: 0);
            // Andar Z=+2 (Plataforma Celeste cercada por VoidAir!)
            FillRect(cx - 6, cy - 6, cx + 6, cy + 6, 2, TileType.TownFloor, BiomeType.Town);
            SetTile(cx, cy - 3, 2, TileType.Fountain, BiomeType.Town);
            SetTile(cx - 3, cy - 3, 2, TileType.FlowerBed, BiomeType.Town);
            SetTile(cx + 3, cy - 3, 2, TileType.FlowerBed, BiomeType.Town);
            SetTile(cx, cy - 4, 2, TileType.Altar, BiomeType.Town);
            _plaqueTiles[(cx, cy - 3, 2)] = info;
            LinkStairs(cx + 1, cy, 1, 2, landingDx: 0, landingDy: 1);
        }

        // 7. Navio Encalhado dos Mares Eternos (One Piece)
        {
            var cx = -42; var cy = midY + 12;
            var info = new WorldStructureInfo(
                "lm_grand_ship", "Galeao Encalhado dos Mares", StructureKind.AnimeGameLandmark, cx, cy, 9, 6, 0, 1, BiomeType.Jungle, 20,
                "[HOMENAGEM: One Piece] Um navio pirata de madeira lendaria encalhado na enseada! Suba ao conves superior (Z:+1) em busca do tesouro!");
            structures.Add(info);
            FillRect(cx - 7, cy - 3, cx + 7, cy + 3, 0, TileType.Water, BiomeType.Jungle);
            DrawHollowRect(cx - 5, cy - 2, cx + 5, cy + 2, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx, cy + 2, 0, TileType.Dock, BiomeType.Jungle);
            SetTile(cx, cy + 3, 0, TileType.Dock, BiomeType.Jungle);
            SetTile(cx, cy + 4, 0, TileType.Dock, BiomeType.Jungle);
            SetTile(cx - 3, cy, 0, TileType.Monument, BiomeType.Jungle);
            _plaqueTiles[(cx - 3, cy, 0)] = info;
            // Convés superior Z=+1 com baú pirata!
            DrawHollowRect(cx - 4, cy - 2, cx + 4, cy + 2, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Jungle);
            SetTile(cx + 2, cy, 1, TileType.TreasureChest, BiomeType.Jungle);
            chests.Add(new WorldChestSpawn("chest_onepiece", cx + 2, cy, 1, 25, BiomeType.Jungle, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkStairs(cx - 2, cy, 0, 1, landingDx: 1, landingDy: 0);
        }

        // 8. Círculo da Pedra Filosofal (Fullmetal Alchemist)
        {
            var cx = 166; var cy = midY - 12;
            var info = new WorldStructureInfo(
                "lm_alchemy_circle", "Circulo de Transmutacao Antigo", StructureKind.AnimeGameLandmark, cx, cy, 7, 7, 0, 0, BiomeType.ArcaneRuins, 46,
                "[HOMENAGEM: Fullmetal Alchemist] Um circulo de transmutacao geometrico esculpido em cristal arcano. 'Para obter algo, algo de igual valor deve ser entregue.'");
            structures.Add(info);
            FillRect(cx - 6, cy - 6, cx + 6, cy + 6, 0, TileType.RuinsFloor, BiomeType.ArcaneRuins);
            for (var a = -5; a <= 5; a++)
            {
                if (Math.Abs(a) == 5)
                {
                    SetTile(cx + a, cy, 0, TileType.Crystal, BiomeType.ArcaneRuins);
                    SetTile(cx, cy + a, 0, TileType.Crystal, BiomeType.ArcaneRuins);
                }
            }
            SetTile(cx - 3, cy - 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 3, cy - 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx - 3, cy + 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx + 3, cy + 3, 0, TileType.Crystal, BiomeType.ArcaneRuins);
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.ArcaneRuins);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 9. Farol Antigo de Thais (Tibia — Z=-1 até Z=+2!)
        {
            var cx = -12; var cy = midY + 42;
            var info = new WorldStructureInfo(
                "lm_thais_lighthouse", "Farol Antigo do Cabo", StructureKind.Lighthouse, cx, cy, 6, 6, -1, 2, BiomeType.Plains, 12,
                "[HOMENAGEM: Tibia] Classico farol costeiro de quatro niveis (Z:-1 ate Z:+2)! Explore a escada espiral ate a lanterna e o porao secreto!");
            structures.Add(info);
            DrawHollowRect(cx - 3, cy - 3, cx + 3, cy + 3, 0, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy + 3, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx + 4, cy, 0, TileType.Dock, BiomeType.Plains);
            SetTile(cx + 5, cy, 0, TileType.Dock, BiomeType.Plains);
            SetTile(cx - 1, cy - 1, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx - 1, cy - 1, 0)] = info;

            // Z=+1 e Z=+2
            DrawHollowRect(cx - 2, cy - 2, cx + 2, cy + 2, 1, TileType.StoneWall, TileType.HouseFloor, BiomeType.Plains);
            LinkStairs(cx + 1, cy - 1, 0, 1, landingDx: -1, landingDy: 0);
            DrawHollowRect(cx - 2, cy - 2, cx + 2, cy + 2, 2, TileType.StoneWall, TileType.TownFloor, BiomeType.Plains);
            SetTile(cx, cy, 2, TileType.Campfire, BiomeType.Plains); // Chama do Farol!
            LinkStairs(cx - 1, cy + 1, 1, 2, landingDx: 1, landingDy: 0);

            // Porão secreto Z=-1
            FillRect(cx - 4, cy - 4, cx + 4, cy + 4, -1, TileType.CaveWall, BiomeType.Plains);
            FillRect(cx - 3, cy - 3, cx + 3, cy + 3, -1, TileType.DungeonFloor, BiomeType.Plains);
            SetTile(cx - 2, cy - 2, -1, TileType.TreasureChest, BiomeType.Plains);
            chests.Add(new WorldChestSpawn("chest_lighthouse", cx - 2, cy - 2, -1, 14, BiomeType.Plains, RequiresGuards: false, GuardCount: 0, info.Name));
            LinkHoleDown(cx + 1, cy + 1, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 10. Santuário das Glicínias (Demon Slayer)
        {
            var cx = 28; var cy = midY - 30;
            var info = new WorldStructureInfo(
                "lm_wisteria_sanctuary", "Santuario das Glicinias", StructureKind.AnimeGameLandmark, cx, cy, 6, 6, 0, 0, BiomeType.CherryBlossom, 6,
                "[HOMENAGEM: Demon Slayer] Um refugio perfumado por flores de glicinia e cerejeiras que afasta criaturas sombrias. Descanse aqui [E] para recuperar Vida e Mana!",
                GrantsHealingRest: true);
            structures.Add(info);
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.CherryGround, BiomeType.CherryBlossom);
            SetTile(cx - 3, cy - 2, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            SetTile(cx + 3, cy - 2, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            SetTile(cx - 3, cy + 2, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            SetTile(cx + 3, cy + 2, 0, TileType.FlowerBed, BiomeType.CherryBlossom);
            SetTile(cx, cy, 0, TileType.Fountain, BiomeType.CherryBlossom);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 11. Colina da Lâmina Negra (Berserk)
        {
            var cx = -58; var cy = midY + 4;
            var info = new WorldStructureInfo(
                "lm_black_blade_hill", "Colina da Lamina Negra", StructureKind.AnimeGameLandmark, cx, cy, 5, 5, 0, 0, BiomeType.CursedGraveyard, 34,
                "[HOMENAGEM: Berserk] Uma espada colossal de ferro negro cravada no alto de uma colina solitaria, cercada por marcas do Eclipse e uma fogueira.");
            structures.Add(info);
            FillRect(cx - 4, cy - 4, cx + 4, cy + 4, 0, TileType.GraveyardSoil, BiomeType.CursedGraveyard);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.CursedGraveyard);
            SetTile(cx + 2, cy + 1, 0, TileType.Campfire, BiomeType.CursedGraveyard);
            _plaqueTiles[(cx, cy, 0)] = info;
        }

        // 12. Arena do Duelo dos Faraós (Yu-Gi-Oh!)
        {
            var cx = 128; var cy = midY - 62;
            var info = new WorldStructureInfo(
                "lm_pharaoh_arena", "Coliseu dos Duelos Arcanos", StructureKind.AnimeGameLandmark, cx, cy, 8, 6, 0, 0, BiomeType.Desert, 28,
                "[HOMENAGEM: Yu-Gi-Oh!] Arena de arenito com dois pedestais opostos e um altar milenar — lugar perfeito para Duelos Consensuais!");
            structures.Add(info);
            DrawHollowRect(cx - 7, cy - 5, cx + 7, cy + 5, 0, TileType.StoneWall, TileType.Sand, BiomeType.Desert);
            SetTile(cx, cy + 5, 0, TileType.Door, BiomeType.Desert);
            SetTile(cx, cy - 5, 0, TileType.Door, BiomeType.Desert);
            FillRect(cx - 5, cy - 3, cx + 5, cy + 3, 0, TileType.RuinsFloor, BiomeType.Desert);
            SetTile(cx - 4, cy, 0, TileType.Altar, BiomeType.Desert);
            SetTile(cx + 4, cy, 0, TileType.Altar, BiomeType.Desert);
            SetTile(cx, cy, 0, TileType.Monument, BiomeType.Desert);
            _plaqueTiles[(cx, cy, 0)] = info;
        }
    }

    private void StampAtmosphericStructures(int midY, List<WorldStructureInfo> structures, List<WorldChestSpawn> chests)
    {
        // 1. Estalagem da Estrada Real (entre Vila de Slopia e Bastilha do Sol)
        {
            var cx = 62; var cy = midY - 8;
            var info = new WorldStructureInfo(
                "atm_inn_central", "Estalagem do Viajante", StructureKind.RoadsideInn, cx, cy, 6, 5, 0, 1, BiomeType.Plains, 5,
                "Estalagem aconchegante a beira da Estrada Real. Aqueça-se na lareira [E] para restaurar Vida e Mana ou suba ao mirante (Z:+1)!",
                GrantsHealingRest: true);
            structures.Add(info);
            DrawHollowRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            SetTile(cx, cy + 4, 0, TileType.Door, BiomeType.Plains);
            SetTile(cx - 2, cy - 2, 0, TileType.Campfire, BiomeType.Plains);
            _plaqueTiles[(cx - 2, cy - 2, 0)] = info;
            DrawHollowRect(cx - 4, cy - 3, cx + 4, cy + 3, 1, TileType.WoodWall, TileType.HouseFloor, BiomeType.Plains);
            LinkStairs(cx + 3, cy - 2, 0, 1, landingDx: -1, landingDy: 0);
        }

        // 2. Mina Abandonada da Cordilheira (Z=0 entrada com trilhos -> Z=-1 galeria com cristais e baú!)
        {
            var cx = 86; var cy = midY + 18;
            var info = new WorldStructureInfo(
                "atm_mine_south", "Mina Abandonada de Ferro-Estelar", StructureKind.AbandonedMine, cx, cy, 8, 7, -1, 0, BiomeType.CrystalCavern, 16,
                "Trilhos enferrujados adentram a montanha. Desca (>) para explorar as galerias de cristal (Z:-1)!");
            structures.Add(info);
            FillRect(cx - 4, cy - 3, cx + 4, cy + 3, 0, TileType.CaveFloor, BiomeType.Plains);
            for (var x = cx - 4; x <= cx + 2; x++) SetTile(x, cy, 0, TileType.MineRail, BiomeType.Plains);
            SetTile(cx - 2, cy - 2, 0, TileType.Monument, BiomeType.Plains);
            _plaqueTiles[(cx - 2, cy - 2, 0)] = info;
            // Subsolo Z=-1
            FillRect(cx - 8, cy - 6, cx + 8, cy + 6, -1, TileType.CaveWall, BiomeType.CrystalCavern);
            FillRect(cx - 6, cy - 2, cx + 6, cy + 2, -1, TileType.CaveFloor, BiomeType.CrystalCavern);
            for (var x = cx - 5; x <= cx + 5; x++) SetTile(x, cy, -1, TileType.MineRail, BiomeType.CrystalCavern);
            SetTile(cx - 5, cy - 1, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx + 4, cy + 1, -1, TileType.Crystal, BiomeType.CrystalCavern);
            SetTile(cx - 5, cy + 1, -1, TileType.TreasureChest, BiomeType.CrystalCavern);
            chests.Add(new WorldChestSpawn("chest_mine_south", cx - 5, cy + 1, -1, 20, BiomeType.CrystalCavern, RequiresGuards: true, GuardCount: 1, info.Name));
            LinkHoleDown(cx + 2, cy, 0, -1, landingDx: -1, landingDy: 0);
        }

        // 3. Oásis Esmeralda do Deserto
        {
            var cx = 142; var cy = midY - 4;
            var info = new WorldStructureInfo(
                "atm_desert_oasis", "Oasis das Aguas Claras", StructureKind.DesertOasis, cx, cy, 6, 5, 0, 0, BiomeType.Desert, 22,
                "Um raro oasis cercado por palmeiras e areias douradas. Beba da fonte [E] para recuperar forcas!",
                GrantsHealingRest: true);
            structures.Add(info);
            FillRect(cx - 5, cy - 4, cx + 5, cy + 4, 0, TileType.Sand, BiomeType.Desert);
            FillRect(cx - 2, cy - 1, cx + 2, cy + 1, 0, TileType.Water, BiomeType.Desert);
            SetTile(cx, cy - 2, 0, TileType.Fountain, BiomeType.Desert);
            _plaqueTiles[(cx, cy - 2, 0)] = info;
            SetTile(cx - 3, cy - 2, 0, TileType.Tree, BiomeType.Desert);
            SetTile(cx + 3, cy - 2, 0, TileType.Tree, BiomeType.Desert);
            SetTile(cx - 3, cy + 2, 0, TileType.Tree, BiomeType.Desert);
            SetTile(cx + 3, cy + 2, 0, TileType.Tree, BiomeType.Desert);
        }

        // 4. Círculo Megalítico dos Antigos (Stonehenge)
        {
            var cx = -8; var cy = midY - 42;
            var info = new WorldStructureInfo(
                "atm_megalith", "Circulo Megalitico dos Antigos", StructureKind.MegalithCircle, cx, cy, 6, 6, 0, 0, BiomeType.Forest, 14,
                "Monolitos de pedra alinhados as constelacoes de Slopia. Dizem que os primeiros arquimagos sintonizaram as Waystones aqui.");
            structures.Add(info);
            FillRect(cx - 5, cy - 5, cx + 5, cy + 5, 0, TileType.Grass, BiomeType.Forest);
            SetTile(cx, cy - 4, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx, cy + 4, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx - 4, cy, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx + 4, cy, 0, TileType.Monument, BiomeType.Forest);
            SetTile(cx - 3, cy - 3, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx + 3, cy - 3, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx - 3, cy + 3, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx + 3, cy + 3, 0, TileType.StoneWall, BiomeType.Forest);
            SetTile(cx, cy, 0, TileType.Altar, BiomeType.Forest);
            _plaqueTiles[(cx, cy, 0)] = info;
        }
    }
}
