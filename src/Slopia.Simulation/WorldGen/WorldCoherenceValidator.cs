using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

public sealed record WorldCoherenceViolation(
    string RuleCode,
    TileCoord Location,
    string Description);

public sealed record WorldCoherenceReport(
    ulong Seed,
    int TotalWalkableTiles,
    int ForwardReachableTiles,
    int RoundTripReachableTiles,
    int CheckedAutotileTransitions,
    IReadOnlyList<WorldCoherenceViolation> Violations)
{
    public bool IsValid => Violations.Count == 0 && TotalWalkableTiles > 0 && RoundTripReachableTiles == TotalWalkableTiles;
}

/// <summary>
/// Validador determinístico de Coerência Estrutural, Geográfica e Topológica do Mundo v2 (Z = -6..+6):
/// Meta obrigatória: ZERO violações em 100% dos andares e seeds antes de salvar qualquer mapa.
/// </summary>
public static class WorldCoherenceValidator
{
    private static readonly (int Dx, int Dy)[] Cardinal4 = [(0, -1), (1, 0), (0, 1), (-1, 0)];
    private static readonly (int Dx, int Dy)[] Neighbor8 = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    public static WorldCoherenceReport ValidateWorld(
        WorldGrid3D grid,
        BakedWorldDocument doc,
        ImmutableWorldContent content)
    {
        var violations = new List<WorldCoherenceViolation>();
        var rules = content.WorldGenV2.Rules;
        var biomeSpecs = content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);

        // Coleta todos os tiles inicializados no documento/grid
        var initializedTiles = new Dictionary<TileCoord, RichTileCell>();
        foreach (var (_, coord, cell) in grid.EnumerateInitializedRichCells())
            initializedTiles[coord] = cell;

        // Mapa rápido de atalhos, portais de saída pós-boss, segredos de pá/corda e rotas de barco para o grafo de alcançabilidade
        var directedExtraEdges = BuildSemanticTraversalEdges(doc, initializedTiles, grid);

        var walkableSet = new HashSet<TileCoord>();
        foreach (var (coord, _) in initializedTiles)
        {
            if (IsTraversableOrUnlockable(grid, coord, initializedTiles))
                walkableSet.Add(coord);
        }

        // 1. Acessibilidade IDA E VOLTA (fortemente conexo com StarterTempleSpawn!)
        if (!walkableSet.Contains(doc.StarterTempleSpawn))
        {
            violations.Add(new("SPAWN_BLOCKED", doc.StarterTempleSpawn, "StarterTempleSpawn não é caminhável."));
        }

        var forwardVisited = RunDirectedBfs(doc.StarterTempleSpawn, walkableSet, initializedTiles, directedExtraEdges, reverse: false);
        var reverseAdjacency = BuildReverseGraph(walkableSet, initializedTiles, directedExtraEdges);
        var roundTripVisited = RunReverseBfs(doc.StarterTempleSpawn, walkableSet, reverseAdjacency);

        if (forwardVisited.Count < walkableSet.Count)
        {
            foreach (var unreachable in walkableSet.Except(forwardVisited).Take(12))
                violations.Add(new("UNREACHABLE_WALKABLE_TILE", unreachable, $"Tile caminhável inacessível a partir do respawn inicial ({walkableSet.Count - forwardVisited.Count} no total)."));
        }

        if (roundTripVisited.Count < forwardVisited.Count)
        {
            foreach (var trapped in forwardVisited.Except(roundTripVisited).Take(12))
                violations.Add(new("ONE_WAY_TRAP_NO_RETURN", trapped, $"Tile alcançável na ida mas SEM rota de volta ao respawn ({forwardVisited.Count - roundTripVisited.Count} presos)."));
        }

        var checkedAutotiles = 0;
        Span<AutotileOverlayLayer> overlayBuf = stackalloc AutotileOverlayLayer[4];

        // 2. Verificação tile-a-tile de TODAS as regras obrigatórias de coerência física, autotiling e biomas
        foreach (var (coord, cell) in initializedTiles)
        {
            var g = cell.Ground;

            // 2.A — Escadas, rampas, buracos e cordas NUNCA soltos nem no meio de estradas!
            if (IsVerticalConnector(g, cell.Prop))
            {
                if ((cell.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0)
                {
                    violations.Add(new("VERTICAL_ON_ROAD", coord, $"Transição vertical ({g}/{cell.Prop}) marcada como estrada."));
                }

                var roadNorth = IsRoadGround(GetGroundOrDefault(initializedTiles, coord.X, coord.Y - 1, coord.Z));
                var roadSouth = IsRoadGround(GetGroundOrDefault(initializedTiles, coord.X, coord.Y + 1, coord.Z));
                var roadWest = IsRoadGround(GetGroundOrDefault(initializedTiles, coord.X - 1, coord.Y, coord.Z));
                var roadEast = IsRoadGround(GetGroundOrDefault(initializedTiles, coord.X + 1, coord.Y, coord.Z));

                if ((roadNorth && roadSouth) || (roadWest && roadEast))
                {
                    violations.Add(new("LOOSE_STAIRS_IN_ROAD", coord, $"Transição vertical ({g}) solta cortando o meio de uma estrada!"));
                }

                if (g is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown)
                {
                    if (!HasStructuralOrReliefContext(coord, cell, initializedTiles))
                    {
                        violations.Add(new("LOOSE_STAIRS_NO_STRUCTURE", coord, $"Escada ({g}) solta sem estrutura, parede, caverna ou relevo de suporte."));
                    }

                    var targetZ = (sbyte)(g == TerrainTileKind.StairsUp ? coord.Z + 1 : coord.Z - 1);
                    var dest = new TileCoord(coord.X, coord.Y, targetZ);
                    if (targetZ < rules.MinFloorZ || targetZ > rules.MaxFloorZ || !walkableSet.Contains(dest))
                    {
                        violations.Add(new("STAIRS_TO_VOID", coord, $"Escada ({g}) leva a destino inválido ou bloqueado em Z={targetZ}."));
                    }
                }
                else if (g == TerrainTileKind.CaveHoleDown)
                {
                    var below = new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z - 1));
                    if (!walkableSet.Contains(below))
                    {
                        violations.Add(new("HOLE_WITHOUT_CAVE", coord, "Buraco de caverna sem piso de caverna real caminhável embaixo."));
                    }
                    if (!HasCaveMouthEnvironmentalSigns(coord, initializedTiles))
                    {
                        violations.Add(new("HOLE_WITHOUT_CLUES", coord, "Buraco na superfície sem sinais naturais ao redor (terra, pedras ou raízes)."));
                    }
                }
                else if (g == TerrainTileKind.RopeSpotUp)
                {
                    var above = new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z + 1));
                    if (!walkableSet.Contains(above))
                    {
                        violations.Add(new("ROPE_SPOT_BLOCKED_ABOVE", coord, "Ponto de corda não chega a piso caminhável acima."));
                    }
                }
                else if (IsRamp(g))
                {
                    var (rdx, rdy) = RampDirectionDelta(g);
                    var upper = new TileCoord(coord.X + rdx, coord.Y + rdy, (sbyte)(coord.Z + 1));
                    if (!walkableSet.Contains(upper))
                    {
                        violations.Add(new("RAMP_TO_VOID", coord, $"Rampa ({g}) não conecta a patamar caminhável real em Z={coord.Z + 1}."));
                    }
                }
            }

            // 2.B — Toda subida (Z > 0) deve ser fisicamente sustentada pela estrutura ou montanha abaixo (Z - 1)!
            if (coord.Z > 0 && walkableSet.Contains(coord))
            {
                var below = new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z - 1));
                if (!initializedTiles.TryGetValue(below, out var belowCell) || !ProvidesVerticalSupport(belowCell))
                {
                    violations.Add(new("UNSUPPORTED_UPPER_FLOOR", coord, $"Piso caminhável em Z={coord.Z} flutuando sobre o vazio/água sem estrutura ou montanha em Z={coord.Z - 1}."));
                }
            }

            // 2.C — Portas sempre em paredes separando espaços caminháveis; móveis nunca soltos na natureza!
            if (g is TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor)
            {
                var wN = IsWallCell(initializedTiles, coord.X, coord.Y - 1, coord.Z);
                var wS = IsWallCell(initializedTiles, coord.X, coord.Y + 1, coord.Z);
                var wW = IsWallCell(initializedTiles, coord.X - 1, coord.Y, coord.Z);
                var wE = IsWallCell(initializedTiles, coord.X + 1, coord.Y, coord.Z);
                var framedHoriz = wW && wE && walkableSet.Contains(new TileCoord(coord.X, coord.Y - 1, coord.Z)) && walkableSet.Contains(new TileCoord(coord.X, coord.Y + 1, coord.Z));
                var framedVert = wN && wS && walkableSet.Contains(new TileCoord(coord.X - 1, coord.Y, coord.Z)) && walkableSet.Contains(new TileCoord(coord.X + 1, coord.Y, coord.Z));
                if (!framedHoriz && !framedVert)
                {
                    violations.Add(new("FLOATING_OR_DEAD_DOOR", coord, "Porta fora de parede ou não conectando dois lados caminháveis."));
                }
            }

            if (IsIndoorFurniture(g, cell.Prop) && !cell.IsInsideStructure)
            {
                violations.Add(new("FURNITURE_IN_WILDERNESS", coord, $"Móvel/equipamento interno ({g}/{cell.Prop}) solto fora de estrutura!"));
            }

            // 2.D — Pontes atravessam água/lava/abismo conectando margem a margem (JAMAIS tábua seca no meio de estrada!)
            if (g is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
            {
                var hasNeighborBridgeOrLand = false;
                foreach (var (dx, dy) in Cardinal4)
                {
                    var nc = new TileCoord(coord.X + dx, coord.Y + dy, coord.Z);
                    if (walkableSet.Contains(nc))
                    {
                        hasNeighborBridgeOrLand = true;
                        break;
                    }
                }
                if (!hasNeighborBridgeOrLand)
                    violations.Add(new("ISOLATED_BRIDGE", coord, "Peça de ponte isolada sem conexão com margem."));

                if (coord.Z == 0 && !cell.IsInsideStructure)
                {
                    var hasLiquidOrBoatNear = false;
                    for (var dy = -2; dy <= 2 && !hasLiquidOrBoatNear; dy++)
                    {
                        for (var dx = -2; dx <= 2; dx++)
                        {
                            if (!initializedTiles.TryGetValue(new TileCoord(coord.X + dx, coord.Y + dy, 0), out var nb))
                                continue;
                            if (IsLiquidGround(nb.Ground) || nb.Prop == TilePropKind.BoatHull)
                            {
                                hasLiquidOrBoatNear = true;
                                break;
                            }
                        }
                    }
                    if (!hasLiquidOrBoatNear)
                        violations.Add(new("DRY_BRIDGE_WITHOUT_LIQUID", coord, $"Ponte ({g}) seca sem água/lava real em até 2 SQMs (tábua avulsa fora de lugar)."));
                }
            }

            // 2.D2 — Piso interno (WoodFloor / TownStone) JAMAIS solto na natureza fora de estruturas ou cidades!
            if (coord.Z == 0 && !cell.IsInsideStructure && g is TerrainTileKind.WoodFloor or TerrainTileKind.TownStone)
            {
                var insideCity = doc.Cities.Any(c => coord.X >= c.Bounds.MinX && coord.X <= c.Bounds.MaxX && coord.Y >= c.Bounds.MinY && coord.Y <= c.Bounds.MaxY);
                if (!insideCity)
                    violations.Add(new("INDOOR_FLOOR_IN_WILDERNESS", coord, $"Piso interno ({g}) solto fora de estrutura/cidade."));
            }

            // 2.D3 — Zero manchas secas de 1 SQM de Dirt cravadas em rodovia pavimentada (CobbleRoad)
            if (coord.Z == 0 && !cell.IsInsideStructure && g == TerrainTileKind.Dirt && cell.Prop == TilePropKind.None)
            {
                var n0 = GetGroundOrDefault(initializedTiles, coord.X, coord.Y - 1, 0);
                var n1 = GetGroundOrDefault(initializedTiles, coord.X + 1, coord.Y, 0);
                var n2 = GetGroundOrDefault(initializedTiles, coord.X, coord.Y + 1, 0);
                var n3 = GetGroundOrDefault(initializedTiles, coord.X - 1, coord.Y, 0);
                if (n0 == TerrainTileKind.CobbleRoad && n1 == TerrainTileKind.CobbleRoad &&
                    n2 == TerrainTileKind.CobbleRoad && n3 == TerrainTileKind.CobbleRoad)
                {
                    violations.Add(new("ISOLATED_ROAD_SPECKLE", coord, "Mancha isolada de Dirt no meio de uma rodovia CobbleRoad."));
                }
            }

            // 2.E — Geografia plausível de biomas (proibido Neve encostada em Deserto, etc.) na superfície
            if (coord.Z >= 0 && biomeSpecs.TryGetValue(cell.Biome, out var bSpec) && bSpec.ForbiddenAdjacentBiomes.Count > 0)
            {
                foreach (var (dx, dy) in Cardinal4)
                {
                    if (initializedTiles.TryGetValue(new TileCoord(coord.X + dx, coord.Y + dy, coord.Z), out var nbCell) &&
                        nbCell.Biome != cell.Biome &&
                        bSpec.ForbiddenAdjacentBiomes.Contains(nbCell.Biome))
                    {
                        violations.Add(new("FORBIDDEN_BIOME_ADJACENCY", coord, $"Bioma '{cell.Biome}' encostado diretamente em bioma incompatível '{nbCell.Biome}'."));
                        break;
                    }
                }
            }

            // 2.F — Zero encontros de terrenos orgânicos distintos sem borda de autotile válida!
            if (!AutotileBorderResolver.IsArchitecturalSurface(g))
            {
                var centerBase = AutotileBorderResolver.NormalizeToBaseGround(g, coord.Z);
                var centerZ = AutotileBorderResolver.GetTerrainZOrder(centerBase);
                var expectsOverlay = false;
                foreach (var (dx, dy) in Neighbor8)
                {
                    if (!initializedTiles.TryGetValue(new TileCoord(coord.X + dx, coord.Y + dy, coord.Z), out var nCell))
                        continue;
                    if (AutotileBorderResolver.IsArchitecturalSurface(nCell.Ground))
                        continue;
                    var nBase = AutotileBorderResolver.NormalizeToBaseGround(nCell.Ground, coord.Z);
                    if (nBase != centerBase && AutotileBorderResolver.GetTerrainZOrder(nBase) > centerZ)
                    {
                        expectsOverlay = true;
                        break;
                    }
                }

                if (expectsOverlay)
                {
                    checkedAutotiles++;
                    var count = AutotileBorderResolver.ComputeOverlays(
                        coord.Z,
                        (qx, qy) => GetGroundOrDefault(initializedTiles, qx, qy, coord.Z, centerBase),
                        coord.X,
                        coord.Y,
                        overlayBuf);
                    if (count <= 0 || overlayBuf[0].Pieces == BorderPieceFlags.None)
                    {
                        violations.Add(new("MISSING_AUTOTILE_BORDER", coord, $"Encontro de terreno '{centerBase}' sem máscara de autotile válida."));
                    }
                }
            }
        }

        // 2.G — Todo componente conectado de BridgeWood/BridgeStone em Z=0 fora de estruturas precisa tocar água/lava real e formar retângulo reto de 3 SQMs
        ValidateBridgeComponentsTouchRealLiquid(initializedTiles, violations);

        // 2.H — Fronteira externa do continente selada (nenhum tile caminhável na borda extrema |x|==h ou |y|==h vazando para grama vazia!)
        var hBound = doc.HalfExtentSqm;
        for (var i = -hBound; i <= hBound; i++)
        {
            TileCoord[] edgeCoords =
            [
                new(i, -hBound, 0),
                new(i, hBound, 0),
                new(-hBound, i, 0),
                new(hBound, i, 0)
            ];
            foreach (var ec in edgeCoords)
            {
                if (initializedTiles.TryGetValue(ec, out var eCell) &&
                    (WorldGrid3D.FlagsForCell(eCell) & TileCollisionFlags.Walkable) != 0)
                {
                    violations.Add(new(
                        "OPEN_WORLD_EDGE_LEAK",
                        ec,
                        $"Borda externa do continente ({ec}) está caminhável ({eCell.Ground}), permitindo vazar para fora do mapa gerado."));
                    break;
                }
            }
        }

        // 3. Regras obrigatórias de Hunts Loopáveis e Dungeons
        if (doc.Hunts.Count > 0)
        {
            var dualCount = 0;
            foreach (var hunt in doc.Hunts)
            {
                if (hunt.MainLoopWaypoints.Count < 8)
                    violations.Add(new("HUNT_NOT_LOOPABLE", hunt.EntranceTile, $"Hunt '{hunt.HuntId}' possui menos de 8 waypoints no circuito principal."));
                else
                {
                    var first = hunt.MainLoopWaypoints[0];
                    var last = hunt.MainLoopWaypoints[^1];
                    if (!first.IsSameFloor(last) || first.ChebyshevDistance2D(last) > 12)
                        violations.Add(new("HUNT_LOOP_OPEN", hunt.EntranceTile, $"Circuito da hunt '{hunt.HuntId}' não fecha volta contínua."));
                }

                if (!walkableSet.Contains(hunt.SafeRestPocketTile))
                    violations.Add(new("HUNT_INVALID_SAFE_POCKET", hunt.SafeRestPocketTile, $"Ponto de fuga/descanso da hunt '{hunt.HuntId}' não é caminhável."));

                if (hunt.EstimatedLapSeconds < rules.TargetHuntLapMinSeconds || hunt.EstimatedLapSeconds > rules.TargetHuntLapMaxSeconds)
                    violations.Add(new("HUNT_LAP_OUT_OF_RANGE", hunt.EntranceTile, $"Tempo de volta da hunt '{hunt.HuntId}' ({hunt.EstimatedLapSeconds:F0}s) fora de [{rules.TargetHuntLapMinSeconds}..{rules.TargetHuntLapMaxSeconds}s]."));

                var minResp = hunt.EstimatedLapSeconds * rules.RespawnLapFractionMin;
                var maxResp = hunt.EstimatedLapSeconds * rules.RespawnLapFractionMax;
                if (hunt.ConfiguredRespawnSeconds < minResp - 1.0 || hunt.ConfiguredRespawnSeconds > maxResp + 1.0)
                    violations.Add(new("HUNT_RESPAWN_OUT_OF_WINDOW", hunt.EntranceTile, $"Respawn da hunt '{hunt.HuntId}' ({hunt.ConfiguredRespawnSeconds:F0}s) fora de 60%-90% da volta."));

                if (hunt.Focus is HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.XpAndLoot or HuntRewardFocusKind.GoldAndLoot)
                    dualCount++;
            }

            var maxAllowedDual = (int)Math.Floor(doc.Hunts.Count * rules.MaxDualFocusHuntFraction + 0.0001);
            if (dualCount > maxAllowedDual)
                violations.Add(new("HUNT_FOCUS_RATIO_EXCEEDED", doc.StarterTempleSpawn, $"Hunts com 2 focos ({dualCount}/{doc.Hunts.Count}) excedem limite de {rules.MaxDualFocusHuntFraction:P0}."));
        }

        foreach (var dng in doc.Dungeons)
        {
            if (string.IsNullOrWhiteSpace(dng.FinalBossTemplateId) || !content.Monsters.TryGetValue(dng.FinalBossTemplateId, out var boss) || !boss.IsBoss)
                violations.Add(new("DUNGEON_MISSING_BOSS", dng.BossArenaCenter, $"Dungeon '{dng.DungeonId}' sem boss final válido."));
            if (!walkableSet.Contains(dng.BossArenaCenter))
                violations.Add(new("DUNGEON_BOSS_UNWALKABLE", dng.BossArenaCenter, $"Arena do boss da dungeon '{dng.DungeonId}' bloqueada."));
            if (!walkableSet.Contains(dng.PostBossExitShortcutTile))
                violations.Add(new("DUNGEON_MISSING_EXIT_SHORTCUT", dng.PostBossExitShortcutTile, $"Dungeon '{dng.DungeonId}' sem atalho de saída pós-boss."));
        }

        return new WorldCoherenceReport(
            doc.Seed,
            walkableSet.Count,
            forwardVisited.Count,
            roundTripVisited.Count,
            checkedAutotiles,
            violations);
    }

    private static bool IsTraversableOrUnlockable(WorldGrid3D grid, TileCoord coord, Dictionary<TileCoord, RichTileCell> cells)
    {
        if (grid.IsWalkableTerrain(coord))
            return true;
        if (!cells.TryGetValue(coord, out var cell))
            return false;
        // Portas trancadas por chave e atalhos desbloqueáveis por alavanca fazem parte do espaço caminhável conectável
        if (cell.Ground == TerrainTileKind.ClosedDoor)
            return true;
        if ((cell.SemanticFlags & TileSemanticFlags.ShortcutLocked) != 0 &&
            WorldGrid3D.FlagsForTerrain(cell.Ground).HasFlag(TileCollisionFlags.Walkable))
            return true;
        return false;
    }

    private static Dictionary<TileCoord, List<TileCoord>> BuildSemanticTraversalEdges(
        BakedWorldDocument doc,
        Dictionary<TileCoord, RichTileCell> cells,
        WorldGrid3D grid)
    {
        var extra = new Dictionary<TileCoord, List<TileCoord>>();
        void AddEdge(TileCoord a, TileCoord b)
        {
            if (!extra.TryGetValue(a, out var list))
            {
                list = [];
                extra[a] = list;
            }
            list.Add(b);
        }

        foreach (var (coord, cell) in cells)
        {
            if (cell.Ground == TerrainTileKind.StairsDown)
                AddEdge(coord, new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z - 1)));
            else if (cell.Ground == TerrainTileKind.StairsUp)
                AddEdge(coord, new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z + 1)));
            else if (cell.Ground == TerrainTileKind.CaveHoleDown)
                AddEdge(coord, new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z - 1)));
            else if (cell.Ground == TerrainTileKind.RopeSpotUp)
                AddEdge(coord, new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z + 1)));
            else if (IsRamp(cell.Ground))
            {
                var (dx, dy) = RampDirectionDelta(cell.Ground);
                var up = new TileCoord(coord.X + dx, coord.Y + dy, (sbyte)(coord.Z + 1));
                AddEdge(coord, up);
                AddEdge(up, coord); // Rampa funciona nos dois sentidos (subir e descer)!
            }
            else if (cell.Ground == TerrainTileKind.TeleportPortal && WorldZonesAndTradeLayout.TryGetTeleportAt(coord, out var tp))
            {
                AddEdge(coord, tp.Destination);
            }
        }

        foreach (var dng in doc.Dungeons)
            AddEdge(dng.PostBossExitShortcutTile, dng.PostBossSurfaceReturnTile);

        foreach (var sec in doc.Secrets)
            AddEdge(sec.TriggerTile, sec.DestinationOrUnlockedTile);

        foreach (var boat in doc.BoatRoutes)
        {
            foreach (var (dx, dy) in Neighbor8)
            {
                var dockTile = new TileCoord(boat.FromBoatTile.X + dx, boat.FromBoatTile.Y + dy, boat.FromBoatTile.Z);
                if (grid.IsWalkableTerrain(dockTile))
                    AddEdge(dockTile, boat.ToArrivalTile);
            }
        }

        return extra;
    }

    private static HashSet<TileCoord> RunDirectedBfs(
        TileCoord start,
        HashSet<TileCoord> walkableSet,
        Dictionary<TileCoord, RichTileCell> cells,
        Dictionary<TileCoord, List<TileCoord>> extraEdges,
        bool reverse)
    {
        var visited = new HashSet<TileCoord>();
        if (!walkableSet.Contains(start))
            return visited;

        var q = new Queue<TileCoord>();
        visited.Add(start);
        q.Enqueue(start);

        while (q.Count > 0)
        {
            var cur = q.Dequeue();
            foreach (var (dx, dy) in Cardinal4)
            {
                var next = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
                if (walkableSet.Contains(next) && visited.Add(next))
                    q.Enqueue(next);
            }

            if (!reverse && extraEdges.TryGetValue(cur, out var targets))
            {
                foreach (var t in targets)
                {
                    if (walkableSet.Contains(t) && visited.Add(t))
                        q.Enqueue(t);
                }
            }
        }

        return visited;
    }

    private static Dictionary<TileCoord, List<TileCoord>> BuildReverseGraph(
        HashSet<TileCoord> walkableSet,
        Dictionary<TileCoord, RichTileCell> cells,
        Dictionary<TileCoord, List<TileCoord>> extraEdges)
    {
        var rev = new Dictionary<TileCoord, List<TileCoord>>(walkableSet.Count);
        void AddRev(TileCoord from, TileCoord to)
        {
            if (!walkableSet.Contains(from) || !walkableSet.Contains(to))
                return;
            if (!rev.TryGetValue(to, out var list))
            {
                list = [];
                rev[to] = list;
            }
            list.Add(from);
        }

        foreach (var u in walkableSet)
        {
            foreach (var (dx, dy) in Cardinal4)
            {
                var v = new TileCoord(u.X + dx, u.Y + dy, u.Z);
                if (walkableSet.Contains(v))
                    AddRev(u, v);
            }
            if (extraEdges.TryGetValue(u, out var extras))
            {
                foreach (var v in extras)
                    AddRev(u, v);
            }
        }

        return rev;
    }

    private static HashSet<TileCoord> RunReverseBfs(
        TileCoord target,
        HashSet<TileCoord> walkableSet,
        Dictionary<TileCoord, List<TileCoord>> reverseAdjacency)
    {
        var visited = new HashSet<TileCoord>();
        if (!walkableSet.Contains(target))
            return visited;

        var q = new Queue<TileCoord>();
        visited.Add(target);
        q.Enqueue(target);
        while (q.Count > 0)
        {
            var cur = q.Dequeue();
            if (!reverseAdjacency.TryGetValue(cur, out var incoming))
                continue;
            foreach (var prev in incoming)
            {
                if (visited.Add(prev))
                    q.Enqueue(prev);
            }
        }
        return visited;
    }

    private static TerrainTileKind GetGroundOrDefault(
        Dictionary<TileCoord, RichTileCell> cells,
        int x,
        int y,
        sbyte z,
        TerrainTileKind fallback = TerrainTileKind.Grass) =>
        cells.TryGetValue(new TileCoord(x, y, z), out var c) ? c.Ground : fallback;

    private static bool IsVerticalConnector(TerrainTileKind g, TilePropKind p) =>
        g is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp
        || IsRamp(g)
        || p is TilePropKind.SewerGrateDown or TilePropKind.LadderUp;

    public static bool IsRamp(TerrainTileKind g) =>
        g is TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest;

    public static (int Dx, int Dy) RampDirectionDelta(TerrainTileKind g) => g switch
    {
        TerrainTileKind.RampNorth => (0, -1),
        TerrainTileKind.RampEast => (1, 0),
        TerrainTileKind.RampSouth => (0, 1),
        TerrainTileKind.RampWest => (-1, 0),
        _ => (0, -1)
    };

    private static bool IsRoadGround(TerrainTileKind g) =>
        g is TerrainTileKind.Road or TerrainTileKind.CobbleRoad;

    private static bool IsLiquidGround(TerrainTileKind g) =>
        g is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;

    private static void ValidateBridgeComponentsTouchRealLiquid(
        Dictionary<TileCoord, RichTileCell> initializedTiles,
        List<WorldCoherenceViolation> violations)
    {
        var visited = new HashSet<TileCoord>();
        foreach (var (coord, cell) in initializedTiles)
        {
            if (cell.Ground is not (TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone) ||
                !visited.Add(coord))
            {
                continue;
            }

            var comp = new List<TileCoord>();
            var q = new Queue<TileCoord>();
            q.Enqueue(coord);
            var liquidNeighbors = new HashSet<TileCoord>();
            var touchesBoat = false;
            var minX = coord.X; var maxX = coord.X;
            var minY = coord.Y; var maxY = coord.Y;

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                comp.Add(cur);
                if (cur.X < minX) minX = cur.X;
                if (cur.X > maxX) maxX = cur.X;
                if (cur.Y < minY) minY = cur.Y;
                if (cur.Y > maxY) maxY = cur.Y;
                foreach (var (dx, dy) in Cardinal4)
                {
                    var nc = new TileCoord(cur.X + dx, cur.Y + dy, coord.Z);
                    if (!initializedTiles.TryGetValue(nc, out var nb))
                        continue;
                    if (nb.Prop == TilePropKind.BoatHull)
                        touchesBoat = true;
                    if (IsLiquidGround(nb.Ground))
                        liquidNeighbors.Add(nc);
                    else if (nb.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone &&
                             visited.Add(nc))
                    {
                        q.Enqueue(nc);
                    }
                }
            }

            if (coord.Z == 0 && !cell.IsInsideStructure &&
                liquidNeighbors.Count < 2 && !(touchesBoat && liquidNeighbors.Count >= 1))
            {
                violations.Add(new(
                    "DRY_BRIDGE_WITHOUT_LIQUID",
                    comp[0],
                    $"Componente de ponte ({comp.Count} tiles) sem corpo d'água/lava real adjacente (líquidos={liquidNeighbors.Count})."));
            }

            var width = maxX - minX + 1;
            var height = maxY - minY + 1;
            var isStraight3SqmRect = (width == 3 || height == 3) && comp.Count == width * height;
            if (!isStraight3SqmRect)
            {
                violations.Add(new(
                    "MALFORMED_BRIDGE_GEOMETRY",
                    comp[0],
                    $"Ponte torta ou fora do padrão de 3 SQMs de largura (bbox={width}x{height}, tiles={comp.Count}, esperado retângulo sólido com largura ou altura == 3)."));
            }
        }
    }

    private static bool IsWallCell(Dictionary<TileCoord, RichTileCell> cells, int x, int y, sbyte z)
    {
        if (!cells.TryGetValue(new TileCoord(x, y, z), out var c))
            return false;
        return c.Ground == TerrainTileKind.StoneWall ||
               c.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;
    }

    private static bool HasStructuralOrReliefContext(TileCoord coord, RichTileCell cell, Dictionary<TileCoord, RichTileCell> cells)
    {
        if (cell.IsInsideStructure || (cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 || coord.Z < 0)
            return true;

        var structuralNeighbors = 0;
        foreach (var (dx, dy) in Neighbor8)
        {
            if (!cells.TryGetValue(new TileCoord(coord.X + dx, coord.Y + dy, coord.Z), out var nb))
                continue;
            if (nb.IsInsideStructure ||
                nb.Ground is TerrainTileKind.StoneWall or TerrainTileKind.MountainRock or TerrainTileKind.VolcanicRock ||
                nb.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall or TilePropKind.Boulder)
            {
                structuralNeighbors++;
            }
        }
        return structuralNeighbors >= 2;
    }

    private static bool HasCaveMouthEnvironmentalSigns(TileCoord coord, Dictionary<TileCoord, RichTileCell> cells)
    {
        var signs = 0;
        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (!cells.TryGetValue(new TileCoord(coord.X + dx, coord.Y + dy, coord.Z), out var nb))
                    continue;
                if (nb.Ground is TerrainTileKind.Dirt or TerrainTileKind.MountainRock or TerrainTileKind.CaveFloor ||
                    nb.Prop is TilePropKind.Boulder or TilePropKind.TalusRocks or TilePropKind.TemperateTree or TilePropKind.SwampTree or TilePropKind.Signpost)
                {
                    signs++;
                }
            }
        }
        return signs >= 3;
    }

    private static bool ProvidesVerticalSupport(RichTileCell below)
    {
        if (below.IsInsideStructure || (below.SemanticFlags & TileSemanticFlags.MountainMassif) != 0)
            return true;
        if (below.Ground is TerrainTileKind.StoneWall or TerrainTileKind.MountainRock or TerrainTileKind.VolcanicRock
            or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.TownStone or TerrainTileKind.WoodFloor
            or TerrainTileKind.DungeonFloor or TerrainTileKind.CaveFloor || IsRamp(below.Ground))
            return true;
        if (below.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall or TilePropKind.RuinedPillar)
            return true;
        return false;
    }

    private static bool IsIndoorFurniture(TerrainTileKind g, TilePropKind p) =>
        g == TerrainTileKind.ShopCounter ||
        p is TilePropKind.IndoorTable or TilePropKind.IndoorBed or TilePropKind.DepotLocker;
}
