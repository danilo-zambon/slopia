using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record GeneratedCityLayout(
    string CityId,
    string Name,
    RegionEmotionKind DominantEmotion,
    TileCoord TempleCenter,
    TileCoord DepotTile,
    IReadOnlyList<(string NpcId, TileCoord Position)> Npcs,
    int RadiusSqm);

public sealed record GeneratedHuntRegion(
    string HuntId,
    RegionEmotionKind DominantEmotion,
    int DifficultyTier,
    TileCoord Center,
    int RadiusSqm,
    IReadOnlyList<string> MonsterTemplateIds,
    int TargetPopulation);

public sealed record GeneratedDungeonLayout(
    string DungeonId,
    RegionEmotionKind DominantEmotion,
    TileCoord SurfaceEntrance,
    int FloorCount,
    TileCoord BossRoomCenter,
    string BossTemplateId,
    IReadOnlyList<DungeonKeyDoorSpec> KeyDoors,
    IReadOnlyList<DungeonPuzzleSpec> Puzzles);

public sealed record GeneratedRaidPortal(
    string RaidId,
    RegionEmotionKind DominantEmotion,
    TileCoord PortalTile,
    int RequiredLevel,
    int MinPartySize,
    int LockoutMinutes);

public sealed record WorldReachabilityReport(
    bool AllReachable,
    int ReachableTileCount,
    int CheckedPointsOfInterest,
    IReadOnlyList<string> UnreachablePoints);

public sealed record GeneratedWorldMap(
    ulong Seed,
    TileCoord StarterTemple,
    IReadOnlyList<GeneratedCityLayout> Cities,
    IReadOnlyList<GeneratedHuntRegion> Hunts,
    IReadOnlyList<GeneratedDungeonLayout> Dungeons,
    IReadOnlyList<GeneratedRaidPortal> RaidPortals,
    IReadOnlyDictionary<string, RegionEmotionKind> SectorEmotions,
    WorldReachabilityReport Reachability);

/// <summary>
/// Gerador Procedural determinístico de mundo estilo Tibia com semente persistida:
/// - Produz cidades com Templo (PZ), Depósito e NPCs; estradas conectadas; biomas; múltiplos andares (Z = -3..+2);
/// - Atribui uma emoção dominante (Medo, Ressentimento, Arrependimento, Desespero, Desejo) por região;
/// - Gera zonas de hunt com dificuldade crescente, entradas físicas de dungeons abertas (chaves/puzzles/bosses)
///   e portais físicos de raids instanciadas;
/// - Executa WorldReachabilityValidator (BFS 3D) comprovando que 100% dos pontos de interesse são alcançáveis.
/// </summary>
public static class ProceduralWorldGenerator
{
    public static ulong LoadOrCreatePersistedSeed(string seedFilePath, ulong defaultSeed)
    {
        var full = Path.GetFullPath(seedFilePath);
        if (File.Exists(full))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(full));
            if (doc.RootElement.TryGetProperty("seed", out var prop) && prop.TryGetUInt64(out var existing))
                return existing;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var json = JsonSerializer.Serialize(new { seed = defaultSeed, createdAtUtc = DateTimeOffset.UtcNow }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(full, json);
        return defaultSeed;
    }

    public static GeneratedWorldMap GenerateWorld(WorldGrid3D grid, ImmutableWorldContent content, ulong seed)
    {
        var cfg = content.WorldGenConfig;
        var rng = new DeterministicRng(seed);
        var half = Math.Clamp(cfg.HalfExtentSqm, 32, 120);

        // 1. Pinta biomas base por quadrante/setor com emoção dominante
        var emotions = Enum.GetValues<RegionEmotionKind>();
        var sectorEmotions = new Dictionary<string, RegionEmotionKind>(StringComparer.Ordinal);
        for (var sy = -1; sy <= 1; sy++)
        {
            for (var sx = -1; sx <= 1; sx++)
            {
                var emo = emotions[(int)(rng.NextDouble01() * emotions.Length) % emotions.Length];
                sectorEmotions[$"{sx},{sy}"] = emo;
            }
        }
        // Garante presença de todas as 5 emoções no mundo
        sectorEmotions["0,0"] = RegionEmotionKind.Fear;
        sectorEmotions["1,0"] = RegionEmotionKind.Resentment;
        sectorEmotions["-1,0"] = RegionEmotionKind.Regret;
        sectorEmotions["0,1"] = RegionEmotionKind.Despair;
        sectorEmotions["0,-1"] = RegionEmotionKind.Desire;

        for (var y = -half; y <= half; y++)
        {
            for (var x = -half; x <= half; x++)
            {
                var emo = ResolveEmotionAt(x, y, half, sectorEmotions);
                var terrain = content.RegionEmotions.TryGetValue(emo, out var def)
                    ? def.PrimaryBiomeTerrain
                    : TerrainTileKind.Grass;

                // Pequena variação natural sem bloquear grandes áreas
                var roll = rng.NextDouble01();
                if (roll < 0.04 && Math.Abs(x) > 8 && Math.Abs(y) > 8)
                    terrain = TerrainTileKind.TreeBlocked;

                grid.SetTerrain(new TileCoord(x, y, 0), terrain);
            }
        }

        // 2. Cidades com Templo (PZ), Depósito e NPCs
        var cities = new List<GeneratedCityLayout>();
        var starterTemple = new TileCoord(0, 0, 0);
        var cityCenters = new List<TileCoord> { starterTemple };
        var cityCount = Math.Clamp(cfg.CityCount, 1, 5);
        int[,] candidateOffsets = { { 0, 0 }, { -26, -22 }, { 26, -20 }, { -24, 24 }, { 26, 22 } };
        for (var c = 1; c < cityCount; c++)
        {
            var jitterX = ((int)(rng.NextDouble01() * 5) % 5) - 2;
            var jitterY = ((int)(rng.NextDouble01() * 5) % 5) - 2;
            cityCenters.Add(new TileCoord(
                Math.Clamp(candidateOffsets[c, 0] + jitterX, -half + 10, half - 10),
                Math.Clamp(candidateOffsets[c, 1] + jitterY, -half + 10, half - 10),
                0));
        }

        for (var c = 0; c < cityCenters.Count; c++)
        {
            var center = cityCenters[c];
            var emo = ResolveEmotionAt(center.X, center.Y, half, sectorEmotions);
            var city = CarveCity(grid, $"city_{c + 1}", c == 0 ? "Bastião da Alvorada" : $"Vila de {emo} #{c + 1}", emo, center);
            cities.Add(city);
            if (c > 0)
                CarveRoad(grid, starterTemple, center);
        }

        // 3. Zonas de Hunt com dificuldade crescente conforme distância do templo inicial
        var hunts = new List<GeneratedHuntRegion>();
        var huntCount = Math.Clamp(cfg.HuntZoneCount, 4, 16);
        for (var h = 0; h < huntCount; h++)
        {
            var angle = (Math.PI * 2.0 * h / huntCount) + (rng.NextDouble01() * 0.25);
            var dist = 12 + (int)((half - 18) * ((h + 1.0) / huntCount));
            var hx = Math.Clamp((int)Math.Round(Math.Cos(angle) * dist), -half + 6, half - 6);
            var hy = Math.Clamp((int)Math.Round(Math.Sin(angle) * dist), -half + 6, half - 6);
            var hPos = new TileCoord(hx, hy, 0);
            var emo = ResolveEmotionAt(hx, hy, half, sectorEmotions);
            var tier = Math.Clamp(1 + (dist / 10), 1, 5);

            // Limpa clareira caminhável e liga com estrada
            for (var dy = -3; dy <= 3; dy++)
            {
                for (var dx = -3; dx <= 3; dx++)
                {
                    var p = new TileCoord(hx + dx, hy + dy, 0);
                    if (!grid.IsWalkableTerrain(p))
                        grid.SetTerrain(p, TerrainTileKind.Grass);
                }
            }
            CarveRoad(grid, starterTemple, hPos);

            var monsters = content.RegionEmotions.TryGetValue(emo, out var emoDef) && emoDef.MonsterTemplateIds.Count > 0
                ? emoDef.MonsterTemplateIds
                : ["feral_stalker"];

            hunts.Add(new GeneratedHuntRegion($"proc_hunt_{h + 1}", emo, tier, hPos, 4, monsters, 2 + (tier / 2)));
        }

        // 4. Dungeons no Mundo Aberto (entradas físicas, múltiplos andares Z = -1..-3, chaves, puzzles e bosses sem instância)
        var dungeons = new List<GeneratedDungeonLayout>();
        var dungeonDefs = content.OpenWorldDungeons.Values.ToList();
        if (dungeonDefs.Count > 0)
        {
            foreach (var d in dungeonDefs)
            {
                var built = CarveOpenWorldDungeon(grid, starterTemple, d);
                dungeons.Add(built);
            }
        }
        else
        {
            var count = Math.Clamp(cfg.OpenWorldDungeonCount, 1, 4);
            TileCoord[] defaultEntrances = [new(18, 8, 0), new(-18, 12, 0), new(12, -18, 0), new(-16, -16, 0)];
            for (var i = 0; i < count; i++)
            {
                var ent = defaultEntrances[i];
                var emo = ResolveEmotionAt(ent.X, ent.Y, half, sectorEmotions);
                var synth = new OpenWorldDungeonDefinition(
                    Id: $"open_dungeon_{i + 1}",
                    NameKey: $"dungeon.open_{i + 1}.name",
                    Emotion: emo,
                    SurfaceEntrance: ent,
                    FloorCount: 3,
                    MinLevel: 10 + (i * 15),
                    BossTemplateId: "abyssal_archon_boss",
                    KeyDoors: [new DungeonKeyDoorSpec($"door_{i + 1}", new TileCoord(ent.X + 4, ent.Y, -1), "iron_crypt_key")],
                    Puzzles: [new DungeonPuzzleSpec($"puzzle_{i + 1}", [new TileCoord(ent.X + 2, ent.Y - 2, -2), new TileCoord(ent.X + 2, ent.Y + 2, -2)], new TileCoord(ent.X + 5, ent.Y, -2), false)]);
                dungeons.Add(CarveOpenWorldDungeon(grid, starterTemple, synth));
            }
        }

        // 5. Portais físicos de Raids Instanciadas
        var raidPortals = new List<GeneratedRaidPortal>();
        if (content.InstancedRaids.Count > 0)
        {
            foreach (var raid in content.InstancedRaids.Values)
            {
                grid.SetTerrain(raid.PortalPosition, TerrainTileKind.Road);
                CarveRoad(grid, starterTemple, raid.PortalPosition);
                raidPortals.Add(new GeneratedRaidPortal(raid.Id, raid.Emotion, raid.PortalPosition, raid.RequiredLevel, raid.MinPartySize, raid.LockoutMinutes));
            }
        }
        else
        {
            TileCoord[] defaultPortals = [new(0, 22, 0), new(22, 0, 0)];
            for (var i = 0; i < Math.Min(cfg.RaidPortalCount, defaultPortals.Length); i++)
            {
                var pos = defaultPortals[i];
                var emo = ResolveEmotionAt(pos.X, pos.Y, half, sectorEmotions);
                grid.SetTerrain(pos, TerrainTileKind.Road);
                CarveRoad(grid, starterTemple, pos);
                raidPortals.Add(new GeneratedRaidPortal($"raid_portal_{i + 1}", emo, pos, 25 + (i * 15), 2, 1440));
            }
        }

        // 6. Validação automática de alcançabilidade (BFS 3D completo!)
        var pois = new List<(string Label, TileCoord Coord)>();
        foreach (var c in cities)
        {
            pois.Add(($"Cidade:{c.CityId}:Templo", c.TempleCenter));
            pois.Add(($"Cidade:{c.CityId}:Deposito", c.DepotTile));
            foreach (var (npcId, pos) in c.Npcs)
                pois.Add(($"Cidade:{c.CityId}:NPC:{npcId}", pos));
        }
        foreach (var h in hunts)
            pois.Add(($"Hunt:{h.HuntId}", h.Center));
        foreach (var d in dungeons)
        {
            pois.Add(($"Dungeon:{d.DungeonId}:Entrada", d.SurfaceEntrance));
            pois.Add(($"Dungeon:{d.DungeonId}:Boss", d.BossRoomCenter));
        }
        foreach (var r in raidPortals)
            pois.Add(($"RaidPortal:{r.RaidId}", r.PortalTile));

        var reachability = WorldReachabilityValidator.ValidateReachability(grid, starterTemple, pois);

        return new GeneratedWorldMap(seed, starterTemple, cities, hunts, dungeons, raidPortals, sectorEmotions, reachability);
    }

    public static RegionEmotionKind ResolveEmotionAt(
        int x,
        int y,
        int halfExtent,
        IReadOnlyDictionary<string, RegionEmotionKind> sectorEmotions)
    {
        var band = Math.Max(8, halfExtent / 3);
        var sx = x < -band ? -1 : (x > band ? 1 : 0);
        var sy = y < -band ? -1 : (y > band ? 1 : 0);
        return sectorEmotions.GetValueOrDefault($"{sx},{sy}", RegionEmotionKind.Fear);
    }

    private static GeneratedCityLayout CarveCity(
        WorldGrid3D grid,
        string cityId,
        string name,
        RegionEmotionKind emotion,
        TileCoord center)
    {
        const int r = 5;
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                var isWall = Math.Abs(dx) == r || Math.Abs(dy) == r;
                var isGate = (dx == 0 && Math.Abs(dy) == r) || (dy == 0 && Math.Abs(dx) == r);
                var tile = new TileCoord(center.X + dx, center.Y + dy, center.Z);
                grid.SetTerrain(tile, isWall && !isGate ? TerrainTileKind.StoneWall : TerrainTileKind.TownStone);
            }
        }

        var depot = new TileCoord(center.X - 3, center.Y - 2, center.Z);
        var npcs = new List<(string, TileCoord)>
        {
            ("npc_temple_warden", new TileCoord(center.X, center.Y - 2, center.Z)),
            ("npc_depot_steward", new TileCoord(center.X - 2, center.Y - 2, center.Z)),
            ("npc_supply_quartermaster", new TileCoord(center.X + 3, center.Y - 2, center.Z)),
            ("npc_frontier_scout", new TileCoord(center.X + 2, center.Y + 2, center.Z))
        };

        return new GeneratedCityLayout(cityId, name, emotion, center, depot, npcs, r);
    }

    private static GeneratedDungeonLayout CarveOpenWorldDungeon(
        WorldGrid3D grid,
        TileCoord starterTemple,
        OpenWorldDungeonDefinition def)
    {
        var ent = def.SurfaceEntrance;
        CarveRoad(grid, starterTemple, ent);

        var floors = Math.Clamp(def.FloorCount, 1, 3);
        var cur = ent;
        for (var f = 1; f <= floors; f++)
        {
            var z = (sbyte)(-f);
            // Sala ampla no andar z
            for (var dy = -4; dy <= 4; dy++)
            {
                for (var dx = -2; dx <= 8; dx++)
                {
                    var isWall = dy == -4 || dy == 4 || dx == -2 || dx == 8;
                    grid.SetTerrain(new TileCoord(cur.X + dx, cur.Y + dy, z), isWall ? TerrainTileKind.StoneWall : TerrainTileKind.DungeonFloor);
                }
            }

            // Escadas conectando o andar acima com este andar
            grid.SetTerrain(cur, TerrainTileKind.StairsDown);
            grid.SetTerrain(new TileCoord(cur.X, cur.Y, z), TerrainTileKind.StairsUp);

            if (f < floors)
                cur = new TileCoord(cur.X + 4, cur.Y, z);
        }

        var bossCenter = new TileCoord(cur.X + 5, cur.Y, (sbyte)(-floors));
        return new GeneratedDungeonLayout(
            def.Id,
            def.Emotion,
            ent,
            floors,
            bossCenter,
            def.BossTemplateId,
            def.KeyDoors,
            def.Puzzles);
    }

    private static void CarveRoad(WorldGrid3D grid, TileCoord from, TileCoord to)
    {
        var x = from.X;
        var y = from.Y;
        while (x != to.X)
        {
            x += x < to.X ? 1 : -1;
            var p = new TileCoord(x, y, from.Z);
            if (grid.GetTerrain(p) != TerrainTileKind.TownStone && grid.GetTerrain(p) != TerrainTileKind.StairsDown && grid.GetTerrain(p) != TerrainTileKind.StairsUp)
                grid.SetTerrain(p, TerrainTileKind.Road);
        }
        while (y != to.Y)
        {
            y += y < to.Y ? 1 : -1;
            var p = new TileCoord(x, y, from.Z);
            if (grid.GetTerrain(p) != TerrainTileKind.TownStone && grid.GetTerrain(p) != TerrainTileKind.StairsDown && grid.GetTerrain(p) != TerrainTileKind.StairsUp)
                grid.SetTerrain(p, TerrainTileKind.Road);
        }
    }
}

/// <summary>
/// Validador BFS 3D que verifica automaticamente se todos os pontos de interesse do mundo
/// (cidades, templos, depósitos, NPCs, hunts, dungeons multi-andar e portais de raid) são alcançáveis.
/// </summary>
public static class WorldReachabilityValidator
{
    private static readonly (int Dx, int Dy)[] CardinalDirs = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    public static WorldReachabilityReport ValidateReachability(
        WorldGrid3D grid,
        TileCoord start,
        IReadOnlyList<(string Label, TileCoord Coord)> targets,
        int maxVisitedTiles = 250_000)
    {
        var visited = new HashSet<TileCoord>();
        var queue = new Queue<TileCoord>();

        if (grid.IsWalkableTerrain(start))
        {
            visited.Add(start);
            queue.Enqueue(start);
        }

        while (queue.Count > 0 && visited.Count < maxVisitedTiles)
        {
            var cur = queue.Dequeue();
            var terrain = grid.GetTerrain(cur);

            foreach (var (dx, dy) in CardinalDirs)
            {
                var next = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
                if (Math.Abs(next.X) > 160 || Math.Abs(next.Y) > 160)
                    continue;
                if (!visited.Contains(next) && grid.IsWalkableTerrain(next))
                {
                    visited.Add(next);
                    queue.Enqueue(next);
                }
            }

            if (terrain == TerrainTileKind.StairsDown && cur.Z > WorldGrid3D.MinZ)
            {
                var below = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z - 1));
                if (!visited.Contains(below) && grid.IsWalkableTerrain(below))
                {
                    visited.Add(below);
                    queue.Enqueue(below);
                }
            }
            else if (terrain == TerrainTileKind.StairsUp && cur.Z < WorldGrid3D.MaxZ)
            {
                var above = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z + 1));
                if (!visited.Contains(above) && grid.IsWalkableTerrain(above))
                {
                    visited.Add(above);
                    queue.Enqueue(above);
                }
            }
        }

        var unreachable = new List<string>();
        foreach (var (label, coord) in targets)
        {
            if (!visited.Contains(coord))
                unreachable.Add($"{label} @ ({coord.X},{coord.Y},Z={coord.Z})");
        }

        return new WorldReachabilityReport(
            AllReachable: unreachable.Count == 0,
            ReachableTileCount: visited.Count,
            CheckedPointsOfInterest: targets.Count,
            UnreachablePoints: unreachable);
    }
}
