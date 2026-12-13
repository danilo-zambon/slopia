using Slopia.Core.Models;

namespace Slopia.Server.World;

/// <summary>
/// Relatório determinístico da verificação prévia de acessibilidade de todas as estruturas do mapa.
/// </summary>
public sealed record WorldAccessibilityReport(
    int TotalStructuresChecked,
    int TotalTargetsChecked,
    int InitiallyInaccessibleStructures,
    int CarvedSurfaceTiles,
    int FixedStairLandings,
    bool AllStructuresAccessible,
    IReadOnlyList<string> RepairedStructureNames);

/// <summary>
/// Sistema executado ANTES da geração procedural de chunks do mapa:
/// 1. Verifica cada estrutura do mundo (cidades, masmorras, raides, ruínas, marcos de anime/jogos,
///    estruturas de ambientação e aldeias inimigas), suas Waystones e suas escadas multi-andar (Z=-2..+2).
/// 2. Executa busca em largura (BFS 4-direcional) a partir do Spawn inicial (Vila de Slopia) sobre o terreno
///    base determinístico para identificar qualquer estrutura ou entrada isolada por oceanos, rios,
///    cadeias montanhosas, lava, florestas fechadas ou muralhas.
/// 3. Para toda estrutura inacessível, executa Dijkstra ponderado reverso até o continente alcançável mais
///    próximo e esculpe modificações contextuais mínimas (pontes estreitas sobre água/lava, passagens
///    rochosas estreitas em montanhas, trilhas em florestas ou portas em muros) — garantindo 100% de
///    acessibilidade mesmo que o acesso continue desafiador!
/// </summary>
internal static class WorldAccessibilityValidator
{
    private readonly record struct AccessibilityTarget(
        string StructureId,
        string StructureName,
        int X,
        int Y);

    private static readonly (int Dx, int Dy)[] CardinalDirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    public static WorldAccessibilityReport VerifyAndEnsureAllAccessible(
        WorldStructureRegistry structures,
        GridPos spawnPos,
        GridPos pvpSamplePos,
        Func<int, int, TileType> computeBaseSurfaceTile,
        Func<int, int, int, TileType> computeBaseNonSurfaceTile,
        Dictionary<(int X, int Y, int Z), TileType> outOverrides)
    {
        // 1. Verifica e garante que TODOS os desembarques de escadas multi-andar (Z = -2..+2) sejam caminháveis
        var fixedStairLandings = EnsureStairLandingsWalkable(
            structures, computeBaseSurfaceTile, computeBaseNonSurfaceTile, outOverrides);

        // 2. Calcula bounding box cobrindo Spawn, Fronteira PvP e TODAS as estruturas + margem de contorno
        var minX = Math.Min(spawnPos.X, pvpSamplePos.X);
        var maxX = Math.Max(spawnPos.X, pvpSamplePos.X);
        var minY = Math.Min(spawnPos.Y, pvpSamplePos.Y);
        var maxY = Math.Max(spawnPos.Y, pvpSamplePos.Y);

        foreach (var s in structures.Structures)
        {
            minX = Math.Min(minX, s.CenterX - s.RadiusX);
            maxX = Math.Max(maxX, s.CenterX + s.RadiusX);
            minY = Math.Min(minY, s.CenterY - s.RadiusY);
            maxY = Math.Max(maxY, s.CenterY + s.RadiusY);
        }

        const int margin = 36;
        minX -= margin;
        maxX += margin;
        minY -= margin;
        maxY += margin;

        var gridW = (maxX - minX) + 1;
        var gridH = (maxY - minY) + 1;
        var totalCells = gridW * gridH;

        // Cache preguiçoso de tiles Z=0 (evita computar regiões que o BFS/Dijkstra não precisam visitar)
        var cached = new bool[totalCells];
        var gridTiles = new TileType[totalCells];

        int ToIndex(int wx, int wy) => ((wy - minY) * gridW) + (wx - minX);
        bool InBounds(int wx, int wy) => wx >= minX && wx <= maxX && wy >= minY && wy <= maxY;

        TileType GetSurfaceTile(int wx, int wy)
        {
            var idx = ToIndex(wx, wy);
            if (!cached[idx])
            {
                gridTiles[idx] = outOverrides.TryGetValue((wx, wy, 0), out var ov)
                    ? ov
                    : computeBaseSurfaceTile(wx, wy);
                cached[idx] = true;
            }
            return gridTiles[idx];
        }

        void SetCarvedSurfaceTile(int wx, int wy, TileType newTile)
        {
            outOverrides[(wx, wy, 0)] = newTile;
            var idx = ToIndex(wx, wy);
            gridTiles[idx] = newTile;
            cached[idx] = true;
        }

        static bool IsTransitWalkable(TileType tile) =>
            TileGlyphs.IsWalkable(tile) && tile is not (TileType.StairsUp or TileType.StairsDown);

        // Garante que o próprio spawn esteja caminhável
        if (!IsTransitWalkable(GetSurfaceTile(spawnPos.X, spawnPos.Y)))
            SetCarvedSurfaceTile(spawnPos.X, spawnPos.Y, TileType.TownFloor);

        // 3. Coleta os alvos críticos de acessibilidade de CADA estrutura (entrada interna, Waystone e escadas Z=0)
        var targets = new List<AccessibilityTarget>(structures.Structures.Count * 2 + 4);
        var seenTargetKeys = new HashSet<(string StructureId, int X, int Y)>();

        void AddTarget(string structureId, string structureName, int tx, int ty)
        {
            if (!InBounds(tx, ty))
                return;
            if (seenTargetKeys.Add((structureId, tx, ty)))
                targets.Add(new AccessibilityTarget(structureId, structureName, tx, ty));
        }

        foreach (var s in structures.Structures)
        {
            // 3a. Ponto caminhável mais próximo do centro/interior da estrutura
            var interiorPos = FindNearestTransitWalkable(
                s.CenterX, s.CenterY, Math.Max(s.RadiusX, s.RadiusY),
                InBounds, GetSurfaceTile, IsTransitWalkable);

            if (interiorPos.HasValue)
            {
                AddTarget(s.Id, s.Name, interiorPos.Value.X, interiorPos.Value.Y);
            }
            else
            {
                // Se toda a área central estiver obstruída, abre uma clareira mínima no centro
                SetCarvedSurfaceTile(s.CenterX, s.CenterY, TileType.RuinsFloor);
                AddTarget(s.Id, s.Name, s.CenterX, s.CenterY);
            }

            // 3b. Se a estrutura tem Waystone na superfície, garante acesso adjacente a ela
            if (!string.IsNullOrWhiteSpace(s.WaystoneId))
            {
                var ws = structures.GetWaystoneById(s.WaystoneId);
                if (ws is { Z: 0 } && InBounds(ws.X, ws.Y))
                {
                    var wsApproach = FindAdjacentOrCarveApproach(
                        ws.X, ws.Y, InBounds, GetSurfaceTile, SetCarvedSurfaceTile, IsTransitWalkable, TileType.Road);
                    AddTarget(s.Id, s.Name, wsApproach.X, wsApproach.Y);
                }
            }

            // 3c. Para TODAS as escadas de superfície (Z=0) da estrutura, garante acesso adjacente caminhável!
            var stairCount = 0;
            foreach (var (sx, sy, tile) in structures.EnumerateStaticTilesInBounds(
                s.CenterX - s.RadiusX, s.CenterY - s.RadiusY,
                s.CenterX + s.RadiusX, s.CenterY + s.RadiusY, z: 0))
            {
                if (tile is not (TileType.StairsDown or TileType.StairsUp))
                    continue;
                var stairApproach = FindAdjacentOrCarveApproach(
                    sx, sy, InBounds, GetSurfaceTile, SetCarvedSurfaceTile, IsTransitWalkable, TileType.RuinsFloor);
                AddTarget(s.Id, s.Name, stairApproach.X, stairApproach.Y);
                stairCount++;
                if (stairCount >= 6)
                    break;
            }
        }

        // Também garante acessibilidade à amostra da Fronteira PvP
        AddTarget("pvp_frontier", "Fronteira PvP", pvpSamplePos.X, pvpSamplePos.Y);

        // 4. BFS 4-direcional inicial a partir do Spawn (Vila de Slopia)
        var visited = new bool[totalCells];
        var bfsQueue = new Queue<int>(16384);

        void FloodFromSeed(int seedIdx)
        {
            if (visited[seedIdx])
                return;
            visited[seedIdx] = true;
            bfsQueue.Enqueue(seedIdx);

            while (bfsQueue.Count > 0)
            {
                var cur = bfsQueue.Dequeue();
                var cx = minX + (cur % gridW);
                var cy = minY + (cur / gridW);

                for (var d = 0; d < 4; d++)
                {
                    var nx = cx + CardinalDirs[d].Dx;
                    var ny = cy + CardinalDirs[d].Dy;
                    if (!InBounds(nx, ny))
                        continue;

                    var nIdx = ToIndex(nx, ny);
                    if (visited[nIdx])
                        continue;

                    if (!IsTransitWalkable(GetSurfaceTile(nx, ny)))
                        continue;

                    visited[nIdx] = true;
                    bfsQueue.Enqueue(nIdx);
                }
            }
        }

        FloodFromSeed(ToIndex(spawnPos.X, spawnPos.Y));

        // 5. Ordena alvos do mais próximo ao mais distante do Spawn e repara qualquer estrutura inacessível!
        targets.Sort((a, b) =>
        {
            var da = Math.Abs(a.X - spawnPos.X) + Math.Abs(a.Y - spawnPos.Y);
            var db = Math.Abs(b.X - spawnPos.X) + Math.Abs(b.Y - spawnPos.Y);
            return da.CompareTo(db);
        });

        var repairedStructureIds = new HashSet<string>(StringComparer.Ordinal);
        var repairedStructureNames = new List<string>();
        var carvedSurfaceTiles = 0;

        // Buffers reutilizados entre chamadas do Dijkstra (alocação única, zero pressão no GC!)
        var dist = new int[totalCells];
        var parent = new int[totalCells];
        var stamp = new int[totalCells];
        var currentRunStamp = 0;
        var pq = new PriorityQueue<int, int>(4096);

        foreach (var target in targets)
        {
            var targetIdx = ToIndex(target.X, target.Y);
            if (visited[targetIdx])
                continue;

            // Estrutura/entrada detectada como INACESSÍVEL!
            if (repairedStructureIds.Add(target.StructureId))
                repairedStructureNames.Add(target.StructureName);

            // Executa Dijkstra ponderado reverso do alvo isolado até tocar QUALQUER tile já alcançável (visited == true)
            currentRunStamp++;
            pq.Clear();

            stamp[targetIdx] = currentRunStamp;
            dist[targetIdx] = 0;
            parent[targetIdx] = -1;
            pq.Enqueue(targetIdx, 0);

            var reachedMainlandIdx = -1;

            while (pq.TryDequeue(out var cur, out var curDist))
            {
                if (curDist != dist[cur])
                    continue;

                if (visited[cur])
                {
                    reachedMainlandIdx = cur;
                    break;
                }

                var cx = minX + (cur % gridW);
                var cy = minY + (cur / gridW);

                for (var d = 0; d < 4; d++)
                {
                    var nx = cx + CardinalDirs[d].Dx;
                    var ny = cy + CardinalDirs[d].Dy;
                    if (!InBounds(nx, ny))
                        continue;

                    var nIdx = ToIndex(nx, ny);
                    var nTile = GetSurfaceTile(nx, ny);
                    var stepCost = GetCarveStepCost(nTile);
                    var nextDist = curDist + stepCost;

                    if (stamp[nIdx] != currentRunStamp || nextDist < dist[nIdx])
                    {
                        stamp[nIdx] = currentRunStamp;
                        dist[nIdx] = nextDist;
                        parent[nIdx] = cur;
                        pq.Enqueue(nIdx, nextDist);
                    }
                }
            }

            if (reachedMainlandIdx < 0)
                continue;

            // Reconstrói o menor caminho de travessia e esculpe APENAS os tiles bloqueadores com terreno contextual!
            var carvedSeeds = new List<int>();
            var walk = reachedMainlandIdx;
            while (walk != -1)
            {
                var wx = minX + (walk % gridW);
                var wy = minY + (walk / gridW);
                var curTile = GetSurfaceTile(wx, wy);

                if (!IsTransitWalkable(curTile))
                {
                    var replacement = ChooseContextualCarvedTile(curTile);
                    SetCarvedSurfaceTile(wx, wy, replacement);
                    carvedSurfaceTiles++;
                    carvedSeeds.Add(walk);
                }

                walk = parent[walk];
            }

            // Expande o BFS incrementalmente a partir da ponte/passagem recém-aberta!
            foreach (var seed in carvedSeeds)
                FloodFromSeed(seed);
            FloodFromSeed(targetIdx);
        }

        // 6. Verificação final absoluta: TODOS os alvos precisam estar em visited[]!
        var allAccessible = true;
        foreach (var target in targets)
        {
            if (!visited[ToIndex(target.X, target.Y)])
            {
                allAccessible = false;
                break;
            }
        }

        return new WorldAccessibilityReport(
            TotalStructuresChecked: structures.Structures.Count,
            TotalTargetsChecked: targets.Count,
            InitiallyInaccessibleStructures: repairedStructureIds.Count,
            CarvedSurfaceTiles: carvedSurfaceTiles,
            FixedStairLandings: fixedStairLandings,
            AllStructuresAccessible: allAccessible,
            RepairedStructureNames: repairedStructureNames);
    }

    private static int EnsureStairLandingsWalkable(
        WorldStructureRegistry structures,
        Func<int, int, TileType> computeBaseSurfaceTile,
        Func<int, int, int, TileType> computeBaseNonSurfaceTile,
        Dictionary<(int X, int Y, int Z), TileType> outOverrides)
    {
        var fixedCount = 0;
        foreach (var kv in structures.GetAllStairLinks())
        {
            var dest = kv.Value;
            var tile = outOverrides.TryGetValue((dest.X, dest.Y, dest.Z), out var ov)
                ? ov
                : (dest.Z == 0
                    ? computeBaseSurfaceTile(dest.X, dest.Y)
                    : computeBaseNonSurfaceTile(dest.X, dest.Y, dest.Z));

            if (!TileGlyphs.IsWalkable(tile))
            {
                var safeFloor = dest.Z < 0
                    ? TileType.DungeonFloor
                    : (dest.Z > 0 ? TileType.TownFloor : TileType.RuinsFloor);
                outOverrides[(dest.X, dest.Y, dest.Z)] = safeFloor;
                fixedCount++;
            }
        }
        return fixedCount;
    }

    private static GridPos? FindNearestTransitWalkable(
        int cx,
        int cy,
        int maxRadius,
        Func<int, int, bool> inBounds,
        Func<int, int, TileType> getTile,
        Func<TileType, bool> isTransitWalkable)
    {
        if (inBounds(cx, cy) && isTransitWalkable(getTile(cx, cy)))
            return new GridPos(cx, cy);

        for (var r = 1; r <= maxRadius; r++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                        continue;
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (inBounds(wx, wy) && isTransitWalkable(getTile(wx, wy)))
                        return new GridPos(wx, wy);
                }
            }
        }

        return null;
    }

    private static GridPos FindAdjacentOrCarveApproach(
        int cx,
        int cy,
        Func<int, int, bool> inBounds,
        Func<int, int, TileType> getTile,
        Action<int, int, TileType> carveTile,
        Func<TileType, bool> isTransitWalkable,
        TileType fallbackFloor)
    {
        // Prefere sul (cy+1), depois leste, oeste, norte
        (int Dx, int Dy)[] preferred = [(0, 1), (1, 0), (-1, 0), (0, -1)];
        foreach (var (dx, dy) in preferred)
        {
            var nx = cx + dx;
            var ny = cy + dy;
            if (inBounds(nx, ny) && isTransitWalkable(getTile(nx, ny)))
                return new GridPos(nx, ny);
        }

        // Nenhum vizinho caminhável: abre o vizinho mais barato (evitando sobrescrever escadas/waystones/monumentos)
        var bestX = cx;
        var bestY = cy + 1;
        var bestCost = int.MaxValue;
        foreach (var (dx, dy) in preferred)
        {
            var nx = cx + dx;
            var ny = cy + dy;
            if (!inBounds(nx, ny))
                continue;
            var c = GetCarveStepCost(getTile(nx, ny));
            if (c < bestCost)
            {
                bestCost = c;
                bestX = nx;
                bestY = ny;
            }
        }

        var existing = getTile(bestX, bestY);
        var replacement = existing is TileType.Water or TileType.DeepWater or TileType.Lava
            ? TileType.Bridge
            : fallbackFloor;
        carveTile(bestX, bestY, replacement);
        return new GridPos(bestX, bestY);
    }

    /// <summary>
    /// Pesos de travessia para o Dijkstra reverso:
    /// prefere SEMPRE contornar obstáculos usando terreno caminhável existente (custo 1),
    /// e só esculpe a passagem mais curta/natural possível (ponte estreita, desfiladeiro ou trilha).
    /// </summary>
    private static int GetCarveStepCost(TileType tile)
    {
        if (TileGlyphs.IsWalkable(tile))
            return tile is TileType.StairsUp or TileType.StairsDown ? 85 : 1;

        return tile switch
        {
            TileType.Tree => 7,
            TileType.Water => 18,
            TileType.DeepWater => 28,
            TileType.Mountain => 32,
            TileType.Cliff => 34,
            TileType.Lava => 42,
            TileType.WoodWall or TileType.Palisade => 55,
            TileType.StoneWall or TileType.CaveWall => 70,
            TileType.Crystal => 180,
            TileType.Waystone or TileType.Fountain or TileType.Campfire or TileType.Monument or TileType.Altar => 900,
            _ => 90
        };
    }

    private static TileType ChooseContextualCarvedTile(TileType blockedTile) => blockedTile switch
    {
        TileType.Water or TileType.DeepWater or TileType.Lava => TileType.Bridge,
        TileType.Mountain or TileType.Cliff or TileType.CaveWall => TileType.CaveFloor,
        TileType.Tree => TileType.Grass,
        TileType.StoneWall or TileType.WoodWall or TileType.Palisade => TileType.Door,
        _ => TileType.Road
    };
}
