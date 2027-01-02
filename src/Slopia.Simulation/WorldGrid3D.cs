using Slopia.Contracts;

namespace Slopia.Simulation;

[Flags]
public enum TileCollisionFlags : byte
{
    None = 0,
    Walkable = 1 << 0,
    BlocksSight = 1 << 1,
    BlocksProjectiles = 1 << 2,
    SolidWall = 1 << 3,
    ProtectionZone = 1 << 4
}

public sealed class SpatialEntityBody
{
    public required ulong EntityId { get; init; }
    public TileCoord Position { get; set; }
    public GridDirection Facing { get; set; } = GridDirection.South;
    public byte FootprintW { get; set; } = 1;
    public byte FootprintH { get; set; } = 1;
    public ushort BaseOrthogonalStepTicks { get; set; } = 4; // 200ms a 20 Hz
    public double SpeedMultiplier { get; set; } = 1.0; // Modificador combinado de atributos + efeitos (Haste/Slow)
    public ulong NextStepAllowedTick { get; set; }
    public bool BlocksMovement { get; set; } = true;
    public ulong OwnerEntityId { get; set; }
    public bool AllowWaterWalk { get; set; }
    public bool AllowSolidPermeation { get; set; }
    public bool IgnoreTerrainStepPenalty { get; set; }
}

/// <summary>
/// Grid 3D autoritativo estilo Tibia em 13 andares (Z = -6..+6: térreo 0, 6 acima, 6 abaixo):
/// - Armazenamento em chunks 32×32 de RichTileCell com preservação de áreas editadas/travadas à mão (HandLocked);
/// - Colisão física entre entidades (body-blocking em corredores e portas);
/// - Passo diagonal exigindo 2× o tempo ortogonal e proibido cortar quina fechada entre duas paredes sólidas;
/// - Line of Sight (Bresenham 2D inteiro determinístico) para ataques à distância, projéteis e ondas.
/// </summary>
public sealed class WorldGrid3D
{
    public const sbyte MinZ = -6;
    public const sbyte MaxZ = 6;

    private sealed class RichChunk32
    {
        public readonly RichTileCell[] Cells = new RichTileCell[WorldChunkCoord.ChunkSize * WorldChunkCoord.ChunkSize];
        public readonly bool[] Initialized = new bool[WorldChunkCoord.ChunkSize * WorldChunkCoord.ChunkSize];
    }

    private readonly Dictionary<TileCoord, TileCollisionFlags> _tiles = [];
    private readonly Dictionary<TileCoord, TerrainTileKind> _terrains = [];
    private readonly Dictionary<WorldChunkCoord, RichChunk32> _richChunks = [];
    private readonly Dictionary<TerrainTileKind, double> _terrainStepCostMultipliers = [];
    private readonly Dictionary<ulong, SpatialEntityBody> _entities = [];
    private readonly Dictionary<TileCoord, List<ulong>> _occupiedTiles = [];
    private readonly Dictionary<sbyte, HashSet<TileCoord>> _floorTransitionTiles = [];

    private static bool IsFloorTransitionTerrain(TerrainTileKind terrain) => terrain is
        TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or
        TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or
        TerrainTileKind.RampNorth or TerrainTileKind.RampEast or
        TerrainTileKind.RampSouth or TerrainTileKind.RampWest;

    private void UpdateFloorTransitionIndex(TileCoord coord, TerrainTileKind terrain)
    {
        if (IsFloorTransitionTerrain(terrain))
        {
            if (!_floorTransitionTiles.TryGetValue(coord.Z, out var set))
            {
                set = [];
                _floorTransitionTiles[coord.Z] = set;
            }
            set.Add(coord);
        }
        else if (_floorTransitionTiles.TryGetValue(coord.Z, out var existing))
        {
            existing.Remove(coord);
        }
    }

    public IReadOnlyCollection<TileCoord> GetFloorTransitionTiles(sbyte z) =>
        _floorTransitionTiles.TryGetValue(z, out var set) ? set : Array.Empty<TileCoord>();

    public TileCollisionFlags DefaultFlags { get; }
    public TerrainTileKind DefaultTerrain { get; }

    /// <summary>
    /// Limite físico do continente gerado ([-HalfExtent..+HalfExtent]).
    /// Quando definido, qualquer coordenada além da fronteira retorna Water (oceano intransponível),
    /// impedindo que o jogador caminhe para fora do mapa gerado rumo a uma área infinita de grama vazia.
    /// </summary>
    public int? WorldBoundaryHalfExtent { get; set; }

    public WorldGrid3D(
        TileCollisionFlags defaultFlags = TileCollisionFlags.Walkable,
        TerrainTileKind defaultTerrain = TerrainTileKind.Grass)
    {
        DefaultFlags = defaultFlags;
        DefaultTerrain = defaultTerrain;
    }

    public int EntityCount => _entities.Count;
    public int AllocatedChunkCount => _richChunks.Count;

    public void SetTerrain(TileCoord coord, TerrainTileKind terrain)
    {
        ValidateFloor(coord.Z);
        _terrains[coord] = terrain;
        UpdateFloorTransitionIndex(coord, terrain);
        var existing = TryGetRichCell(coord, out var cur) ? cur : new RichTileCell(terrain);
        var updated = existing with
        {
            Ground = terrain,
            VariantAndLight = RichTileCell.PackVariantAndLight(
                AutotileBorderResolver.PickNonRepeatingGroundVariant(coord.X, coord.Y),
                existing.LightRadius)
        };
        StoreRichCellRaw(coord, updated);
        _tiles[coord] = FlagsForCell(updated);
    }

    public void SetRichCell(TileCoord coord, RichTileCell cell, bool respectHandLock = false)
    {
        ValidateFloor(coord.Z);
        if (respectHandLock && IsHandLocked(coord))
            return;

        _terrains[coord] = cell.Ground;
        UpdateFloorTransitionIndex(coord, cell.Ground);
        StoreRichCellRaw(coord, cell);
        _tiles[coord] = FlagsForCell(cell);
    }

    public void ClearRichCell(TileCoord coord, bool respectHandLock = false)
    {
        ValidateFloor(coord.Z);
        if (respectHandLock && IsHandLocked(coord))
            return;

        _terrains.Remove(coord);
        _tiles.Remove(coord);
        if (_floorTransitionTiles.TryGetValue(coord.Z, out var trSet))
            trSet.Remove(coord);
        var ck = WorldChunkCoord.FromTile(coord);
        if (_richChunks.TryGetValue(ck, out var chunk))
        {
            var (lx, ly) = WorldChunkCoord.ToLocal(coord.X, coord.Y);
            var idx = (ly * WorldChunkCoord.ChunkSize) + lx;
            chunk.Initialized[idx] = false;
            chunk.Cells[idx] = default;
        }
    }

    /// <summary>
    /// Descarrega todos os tiles não-travados de um retângulo regional (ex.: Macro-Região 256×256)
    /// em todos os andares Z, liberando chunks vazios para manter a memória estável no mundo infinito.
    /// </summary>
    public int UnloadRegionRect(int minX, int minY, int maxX, int maxY)
    {
        var minCkX = WorldGen.GlobalWorldNoiseField.FloorDiv(minX, WorldChunkCoord.ChunkSize);
        var maxCkX = WorldGen.GlobalWorldNoiseField.FloorDiv(maxX, WorldChunkCoord.ChunkSize);
        var minCkY = WorldGen.GlobalWorldNoiseField.FloorDiv(minY, WorldChunkCoord.ChunkSize);
        var maxCkY = WorldGen.GlobalWorldNoiseField.FloorDiv(maxY, WorldChunkCoord.ChunkSize);
        var unloadedCells = 0;

        for (sbyte z = MinZ; z <= MaxZ; z++)
        {
            for (var cky = minCkY; cky <= maxCkY; cky++)
            {
                for (var ckx = minCkX; ckx <= maxCkX; ckx++)
                {
                    var ck = new WorldChunkCoord(ckx, cky, z);
                    if (!_richChunks.TryGetValue(ck, out var chunk))
                        continue;

                    var baseX = ckx * WorldChunkCoord.ChunkSize;
                    var baseY = cky * WorldChunkCoord.ChunkSize;
                    var anyRemaining = false;

                    for (var ly = 0; ly < WorldChunkCoord.ChunkSize; ly++)
                    {
                        var wy = baseY + ly;
                        for (var lx = 0; lx < WorldChunkCoord.ChunkSize; lx++)
                        {
                            var idx = (ly * WorldChunkCoord.ChunkSize) + lx;
                            if (!chunk.Initialized[idx])
                                continue;

                            var wx = baseX + lx;
                            var inRect = wx >= minX && wx <= maxX && wy >= minY && wy <= maxY;
                            if (inRect && !chunk.Cells[idx].IsHandLocked)
                            {
                                var coord = new TileCoord(wx, wy, z);
                                _terrains.Remove(coord);
                                _tiles.Remove(coord);
                                if (_floorTransitionTiles.TryGetValue(z, out var trSet))
                                    trSet.Remove(coord);
                                chunk.Initialized[idx] = false;
                                chunk.Cells[idx] = default;
                                unloadedCells++;
                            }
                            else
                            {
                                anyRemaining = true;
                            }
                        }
                    }

                    if (!anyRemaining)
                        _richChunks.Remove(ck);
                }
            }
        }

        return unloadedCells;
    }

    public RichTileCell GetRichCell(TileCoord coord)
    {
        if (TryGetRichCell(coord, out var cell))
            return cell;

        var g = GetTerrain(coord);
        return new RichTileCell(
            g,
            BiomeKind.Fields,
            TilePropKind.None,
            RichTileCell.PackVariantAndLight(AutotileBorderResolver.PickNonRepeatingGroundVariant(coord.X, coord.Y), 0),
            TileSemanticFlags.None);
    }

    public bool TryGetRichCell(TileCoord coord, out RichTileCell cell)
    {
        var ck = WorldChunkCoord.FromTile(coord);
        if (_richChunks.TryGetValue(ck, out var chunk))
        {
            var (lx, ly) = WorldChunkCoord.ToLocal(coord.X, coord.Y);
            var idx = (ly * WorldChunkCoord.ChunkSize) + lx;
            if (chunk.Initialized[idx])
            {
                cell = chunk.Cells[idx];
                return true;
            }
        }
        cell = default;
        return false;
    }

    public bool IsHandLocked(TileCoord coord) =>
        TryGetRichCell(coord, out var cell) && cell.IsHandLocked;

    public void SetRegionHandLock(int minX, int minY, int maxX, int maxY, sbyte z, bool locked)
    {
        ValidateFloor(z);
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var c = new TileCoord(x, y, z);
                var cur = GetRichCell(c);
                var next = locked
                    ? cur.WithFlag(TileSemanticFlags.HandLocked)
                    : cur.WithoutFlag(TileSemanticFlags.HandLocked);
                SetRichCell(c, next, respectHandLock: false);
            }
        }
    }

    public IEnumerable<(WorldChunkCoord ChunkCoord, TileCoord WorldTile, RichTileCell Cell)> EnumerateInitializedRichCells()
    {
        foreach (var (ck, chunk) in _richChunks)
        {
            var baseX = ck.ChunkX * WorldChunkCoord.ChunkSize;
            var baseY = ck.ChunkY * WorldChunkCoord.ChunkSize;
            for (var ly = 0; ly < WorldChunkCoord.ChunkSize; ly++)
            {
                for (var lx = 0; lx < WorldChunkCoord.ChunkSize; lx++)
                {
                    var idx = (ly * WorldChunkCoord.ChunkSize) + lx;
                    if (chunk.Initialized[idx])
                        yield return (ck, new TileCoord(baseX + lx, baseY + ly, ck.Z), chunk.Cells[idx]);
                }
            }
        }
    }

    private void StoreRichCellRaw(TileCoord coord, RichTileCell cell)
    {
        var ck = WorldChunkCoord.FromTile(coord);
        if (!_richChunks.TryGetValue(ck, out var chunk))
        {
            chunk = new RichChunk32();
            _richChunks[ck] = chunk;
        }
        var (lx, ly) = WorldChunkCoord.ToLocal(coord.X, coord.Y);
        var idx = (ly * WorldChunkCoord.ChunkSize) + lx;
        chunk.Cells[idx] = cell;
        chunk.Initialized[idx] = true;
    }

    public TerrainTileKind GetTerrain(TileCoord coord)
    {
        if (_terrains.TryGetValue(coord, out var t))
            return t;
        if (WorldBoundaryHalfExtent is { } bound && coord.Z == 0 && (Math.Abs(coord.X) > bound || Math.Abs(coord.Y) > bound))
            return TerrainTileKind.Water;
        return DefaultTerrain;
    }

    public void SetTerrainStepCostMultiplier(TerrainTileKind terrain, double stepCostMultiplier) =>
        _terrainStepCostMultipliers[terrain] = Math.Clamp(stepCostMultiplier, 0.25, 4.0);

    public double GetTerrainStepCostMultiplier(TerrainTileKind terrain) =>
        _terrainStepCostMultipliers.TryGetValue(terrain, out var mult) ? mult : 1.0;

    public static TileCollisionFlags FlagsForTerrain(TerrainTileKind terrain) => terrain switch
    {
        TerrainTileKind.TownStone => TileCollisionFlags.Walkable | TileCollisionFlags.ProtectionZone,
        TerrainTileKind.Grass or TerrainTileKind.Road or TerrainTileKind.CobbleRoad or TerrainTileKind.Sand
            or TerrainTileKind.WoodFloor or TerrainTileKind.DungeonFloor or TerrainTileKind.CaveFloor
            or TerrainTileKind.Dirt or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass
            or TerrainTileKind.SwampMud or TerrainTileKind.Snow or TerrainTileKind.Ice
            or TerrainTileKind.MountainRock or TerrainTileKind.VolcanicRock or TerrainTileKind.AshGround
            or TerrainTileKind.DeadEarth or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone
            or TerrainTileKind.StairsDown or TerrainTileKind.StairsUp
            or TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest
            or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or TerrainTileKind.OpenDoor
            or TerrainTileKind.TeleportPortal => TileCollisionFlags.Walkable,
        TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall => TileCollisionFlags.None,
        TerrainTileKind.TreeBlocked or TerrainTileKind.ShopCounter => TileCollisionFlags.None,
        TerrainTileKind.StoneWall or TerrainTileKind.ClosedDoor or TerrainTileKind.MagicWall =>
            TileCollisionFlags.SolidWall | TileCollisionFlags.BlocksSight | TileCollisionFlags.BlocksProjectiles,
        _ => TileCollisionFlags.Walkable
    };

    public static TileCollisionFlags FlagsForCell(RichTileCell cell)
    {
        var flags = FlagsForTerrain(cell.Ground);

        // Núcleo rochoso de montanha abaixo de um patamar superior (Z+1) é parede rochosa sólida, não caverna oca!
        if ((cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 &&
            !cell.IsInsideStructure &&
            cell.Ground is not (TerrainTileKind.CaveFloor or TerrainTileKind.DungeonFloor or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                or TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest))
        {
            return TileCollisionFlags.SolidWall | TileCollisionFlags.BlocksSight | TileCollisionFlags.BlocksProjectiles;
        }

        switch (cell.Prop)
        {
            case TilePropKind.WoodWall:
            case TilePropKind.SandstoneWall:
            case TilePropKind.SnowStoneWall:
                flags = TileCollisionFlags.SolidWall | TileCollisionFlags.BlocksSight | TileCollisionFlags.BlocksProjectiles;
                break;

            case TilePropKind.TemperateTree:
            case TilePropKind.PineTree:
            case TilePropKind.SnowPineTree:
            case TilePropKind.JungleTree:
            case TilePropKind.PalmTree:
            case TilePropKind.DeadTree:
            case TilePropKind.SwampTree:
            case TilePropKind.Cactus:
            case TilePropKind.Boulder:
            case TilePropKind.SkullTotem:
            case TilePropKind.CampfireLit:
            case TilePropKind.FlameLamppost:
            case TilePropKind.WoodFence:
            case TilePropKind.RuinedPillar:
            case TilePropKind.TreasureChest:
            case TilePropKind.BoatHull:
            case TilePropKind.LandmarkMonument:
            case TilePropKind.Crate:
            case TilePropKind.Barrel:
            case TilePropKind.IndoorTable:
            case TilePropKind.IndoorBed:
            case TilePropKind.DepotLocker:
            case TilePropKind.Waystone:
                flags &= ~TileCollisionFlags.Walkable;
                break;
        }

        if ((cell.SemanticFlags & TileSemanticFlags.ShortcutLocked) != 0)
            flags &= ~TileCollisionFlags.Walkable;

        return flags;
    }

    public bool IsProtectionZone(TileCoord coord) =>
        (GetTileFlags(coord) & TileCollisionFlags.ProtectionZone) != 0;

    public bool BlocksProjectiles(TileCoord coord) =>
        (GetTileFlags(coord) & TileCollisionFlags.BlocksProjectiles) != 0;

    public bool TryTeleportEntity(ulong entityId, TileCoord destination)
    {
        if (!_entities.TryGetValue(entityId, out var body))
            return false;

        if (!CanOccupyFootprintForBody(body, destination))
            return false;

        if (body.BlocksMovement && !body.AllowSolidPermeation)
        {
            ClearOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);
            StampOccupancy(body.EntityId, destination, body.FootprintW, body.FootprintH);
        }

        body.Position = destination;
        return true;
    }

    /// <summary>
    /// Troca atomicamente a posição de duas entidades no grid (P05 AtomicSwapPositions).
    /// </summary>
    public bool TryAtomicSwapEntities(ulong entityIdA, ulong entityIdB)
    {
        if (entityIdA == entityIdB ||
            !_entities.TryGetValue(entityIdA, out var bodyA) ||
            !_entities.TryGetValue(entityIdB, out var bodyB))
        {
            return false;
        }

        var posA = bodyA.Position;
        var posB = bodyB.Position;
        if (posA == posB)
            return false;

        if (bodyA.BlocksMovement)
            ClearOccupancy(bodyA.EntityId, posA, bodyA.FootprintW, bodyA.FootprintH);
        if (bodyB.BlocksMovement)
            ClearOccupancy(bodyB.EntityId, posB, bodyB.FootprintW, bodyB.FootprintH);

        var okA = CanOccupyFootprint(bodyA.EntityId, posB, bodyA.FootprintW, bodyA.FootprintH, bodyA.BlocksMovement);
        var okB = okA && CanOccupyFootprint(bodyB.EntityId, posA, bodyB.FootprintW, bodyB.FootprintH, bodyB.BlocksMovement);

        if (!okA || !okB)
        {
            if (bodyA.BlocksMovement && !bodyA.AllowSolidPermeation)
                StampOccupancy(bodyA.EntityId, posA, bodyA.FootprintW, bodyA.FootprintH);
            if (bodyB.BlocksMovement && !bodyB.AllowSolidPermeation)
                StampOccupancy(bodyB.EntityId, posB, bodyB.FootprintW, bodyB.FootprintH);
            return false;
        }

        bodyA.Position = posB;
        bodyB.Position = posA;

        if (bodyA.BlocksMovement && !bodyA.AllowSolidPermeation)
            StampOccupancy(bodyA.EntityId, posB, bodyA.FootprintW, bodyA.FootprintH);
        if (bodyB.BlocksMovement && !bodyB.AllowSolidPermeation)
            StampOccupancy(bodyB.EntityId, posA, bodyB.FootprintW, bodyB.FootprintH);

        return true;
    }

    public bool TryResizeEntityFootprint(ulong entityId, byte newW, byte newH)
    {
        newW = Math.Clamp(newW, (byte)1, (byte)3);
        newH = Math.Clamp(newH, (byte)1, (byte)3);
        if (!_entities.TryGetValue(entityId, out var body))
            return false;
        if (body.FootprintW == newW && body.FootprintH == newH)
            return true;

        if (body.BlocksMovement)
            ClearOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);

        if (!CanOccupyFootprint(body.EntityId, body.Position, newW, newH, body.BlocksMovement))
        {
            if (body.BlocksMovement && !body.AllowSolidPermeation)
                StampOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);
            return false;
        }

        // Reflection-free update via helper
        SetBodyFootprint(body, newW, newH);
        if (body.BlocksMovement && !body.AllowSolidPermeation)
            StampOccupancy(body.EntityId, body.Position, newW, newH);
        return true;
    }

    /// <summary>
    /// Encontra deterministicamente o tile caminhável livre mais próximo para ejeção elástica ao encerrar Permeação Sólida dentro de parede.
    /// </summary>
    public bool FindNearestFreeEjectionTile(
        ulong entityId,
        GridDirection preferredDir,
        int impulseSqm,
        out TileCoord destination,
        out bool wasEmbeddedInObstacle)
    {
        destination = default;
        wasEmbeddedInObstacle = false;
        if (!_entities.TryGetValue(entityId, out var body))
            return false;

        var origin = body.Position;
        var currentlyValid = CanOccupyFootprint(entityId, origin, body.FootprintW, body.FootprintH, checksEntityCollision: true);
        wasEmbeddedInObstacle = !currentlyValid;
        if (currentlyValid)
        {
            destination = origin;
            return true;
        }

        var (pdx, pdy) = preferredDir.ToDelta();
        // 1) Tenta primeiro ao longo do vetor de ejeção preferencial (impulso elástico)
        for (var dist = Math.Max(1, impulseSqm); dist <= 8; dist++)
        {
            var probe = new TileCoord(origin.X + (pdx * dist), origin.Y + (pdy * dist), origin.Z);
            if (!IsProtectionZone(probe) && CanOccupyFootprint(entityId, probe, body.FootprintW, body.FootprintH, checksEntityCollision: true))
            {
                destination = probe;
                return true;
            }
        }

        // 2) Busca em anéis concêntricos determinísticos
        for (var r = 1; r <= 8; r++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        continue;
                    var cand = new TileCoord(origin.X + dx, origin.Y + dy, origin.Z);
                    if (CanOccupyFootprint(entityId, cand, body.FootprintW, body.FootprintH, checksEntityCollision: true))
                    {
                        destination = cand;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public void SetPermeationMode(ulong entityId, bool enabled)
    {
        if (!_entities.TryGetValue(entityId, out var body))
            return;

        if (enabled && !body.AllowSolidPermeation)
        {
            if (body.BlocksMovement)
                ClearOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);
            body.AllowSolidPermeation = true;
        }
        else if (!enabled && body.AllowSolidPermeation)
        {
            body.AllowSolidPermeation = false;
            if (body.BlocksMovement && CanOccupyFootprint(body.EntityId, body.Position, body.FootprintW, body.FootprintH, true))
                StampOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);
        }
    }

    public byte[] ExtractViewportTerrainBytes(TileCoord topLeft, byte width, byte height)
    {
        var bytes = new byte[width * height];
        var idx = 0;
        for (var dy = 0; dy < height; dy++)
        {
            for (var dx = 0; dx < width; dx++)
            {
                bytes[idx++] = (byte)GetTerrain(new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z));
            }
        }
        return bytes;
    }

    /// <summary>
    /// Extrai células multi-camada (4 bytes por tile: Ground, Prop, VariantAndLight, PackedBiomeAndFlags)
    /// para renderização com autotiling, animações e iluminação no cliente.
    /// </summary>
    public byte[] ExtractRichViewportBytes(TileCoord topLeft, byte width, byte height, out bool anyInitialized)
    {
        var bytes = new byte[width * height * RichViewportTilesPacket.BytesPerCell];
        anyInitialized = false;
        var idx = 0;
        for (var dy = 0; dy < height; dy++)
        {
            for (var dx = 0; dx < width; dx++)
            {
                var c = new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z);
                var hasExplicit = TryGetRichCell(c, out var cell);
                if (hasExplicit)
                    anyInitialized = true;
                else
                    cell = GetRichCell(c);

                var packedBiomeAndRoof = (byte)(((int)cell.Biome & 0x0F)
                    | (cell.IsRoofCovered ? 0x10 : 0)
                    | (cell.IsInsideStructure ? 0x20 : 0)
                    | ((cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 ? 0x40 : 0)
                    | (hasExplicit ? 0x80 : 0));

                bytes[idx++] = (byte)cell.Ground;
                bytes[idx++] = (byte)cell.Prop;
                bytes[idx++] = cell.VariantAndLight;
                bytes[idx++] = packedBiomeAndRoof;
            }
        }
        return bytes;
    }

    public void SetTileFlags(TileCoord coord, TileCollisionFlags flags)
    {
        ValidateFloor(coord.Z);
        _tiles[coord] = flags;
    }

    public TileCollisionFlags GetTileFlags(TileCoord coord)
    {
        if (coord.Z is < MinZ or > MaxZ)
            return TileCollisionFlags.SolidWall | TileCollisionFlags.BlocksSight | TileCollisionFlags.BlocksProjectiles;

        return _tiles.TryGetValue(coord, out var flags) ? flags : DefaultFlags;
    }

    public bool IsWalkableTerrain(TileCoord coord) =>
        (GetTileFlags(coord) & TileCollisionFlags.Walkable) != 0;

    public bool IsSolidWall(TileCoord coord) =>
        (GetTileFlags(coord) & TileCollisionFlags.SolidWall) != 0;

    public bool BlocksSight(TileCoord coord) =>
        (GetTileFlags(coord) & TileCollisionFlags.BlocksSight) != 0;

    public bool TrySpawnEntity(SpatialEntityBody body)
    {
        if (_entities.ContainsKey(body.EntityId))
            return false;

        if (!CanOccupyFootprint(body.EntityId, body.Position, body.FootprintW, body.FootprintH, body.BlocksMovement))
            return false;

        _entities[body.EntityId] = body;
        if (body.BlocksMovement)
            StampOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);

        return true;
    }

    public bool RemoveEntity(ulong entityId)
    {
        if (!_entities.Remove(entityId, out var body))
            return false;

        if (body.BlocksMovement)
            ClearOccupancy(body.EntityId, body.Position, body.FootprintW, body.FootprintH);

        return true;
    }

    public SpatialEntityBody? GetEntity(ulong entityId) =>
        _entities.GetValueOrDefault(entityId);

    public ulong? GetOccupyingEntityId(TileCoord coord) =>
        _occupiedTiles.TryGetValue(coord, out var ids) && ids.Count > 0 ? ids[0] : null;

    /// <summary>
    /// Executa 1 passo discreto autoritativo no grid estilo Tibia.
    /// </summary>
    public bool TryStepEntity(
        ulong entityId,
        GridDirection direction,
        ulong currentTick,
        out TileCoord from,
        out TileCoord to,
        out ushort stepDurationTicks)
    {
        from = default;
        to = default;
        stepDurationTicks = 0;

        if (!_entities.TryGetValue(entityId, out var body))
            return false;

        if (currentTick < body.NextStepAllowedTick)
            return false;

        var (dx, dy) = direction.ToDelta();
        from = body.Position;
        to = new TileCoord(from.X + dx, from.Y + dy, from.Z);

        // Bloqueia corte de quina fechada entre duas paredes estruturais ortogonais (salvo durante Permeação Sólida)
        if (direction.IsDiagonal() && !body.AllowSolidPermeation)
        {
            var sideA = new TileCoord(from.X + dx, from.Y, from.Z);
            var sideB = new TileCoord(from.X, from.Y + dy, from.Z);
            if (IsSolidWall(sideA) && IsSolidWall(sideB))
                return false;
        }

        if (!CanOccupyFootprintForBody(body, to))
            return false;

        if (body.BlocksMovement && !body.AllowSolidPermeation)
        {
            ClearOccupancy(body.EntityId, from, body.FootprintW, body.FootprintH);
            StampOccupancy(body.EntityId, to, body.FootprintW, body.FootprintH);
        }

        var baseTicks = Math.Max((ushort)1, body.BaseOrthogonalStepTicks);
        var terrainCost = body.IgnoreTerrainStepPenalty || body.AllowSolidPermeation
            ? 1.0
            : GetTerrainStepCostMultiplier(GetTerrain(to));
        var speedMult = Math.Clamp(body.SpeedMultiplier, 0.25, 4.0);
        var orthoTicks = (ushort)Math.Clamp((int)Math.Round((baseTicks * terrainCost) / speedMult), 1, ushort.MaxValue);

        stepDurationTicks = direction.IsDiagonal()
            ? (ushort)Math.Min(ushort.MaxValue, orthoTicks * SimClock.DiagonalStepMultiplier)
            : orthoTicks;

        body.Position = to;
        body.Facing = direction.ToCardinalFacing(body.Facing);
        body.NextStepAllowedTick = currentTick + stepDurationTicks;
        return true;
    }

    /// <summary>
    /// Valida de forma pura (sem mutar estado) se um corpo pode executar um passo de <paramref name="from"/>
    /// na direção <paramref name="direction"/>, respeitando quinas sólidas diagonais, limites, terreno e passagem livre dono↔invocação.
    /// </summary>
    public bool CanStepBetween(SpatialEntityBody body, TileCoord from, GridDirection direction, out TileCoord to)
    {
        var (dx, dy) = direction.ToDelta();
        to = new TileCoord(from.X + dx, from.Y + dy, from.Z);

        if (direction.IsDiagonal() && !body.AllowSolidPermeation)
        {
            var sideA = new TileCoord(from.X + dx, from.Y, from.Z);
            var sideB = new TileCoord(from.X, from.Y + dy, from.Z);
            if (IsSolidWall(sideA) && IsSolidWall(sideB))
                return false;
        }

        return CanOccupyFootprintForBody(body, to);
    }

    /// <summary>
    /// Raycast Bresenham 2D determinístico verificando linha de visão no mesmo andar Z.
    /// O tile inicial e o tile alvo final não bloqueiam a si mesmos (permite acertar parede/alvo visível),
    /// mas qualquer tile intermediário com BlocksSight corta a linha de visão.
    /// </summary>
    public bool HasLineOfSight(TileCoord from, TileCoord to)
    {
        if (from.Z != to.Z)
            return false;

        var x0 = from.X;
        var y0 = from.Y;
        var x1 = to.X;
        var y1 = to.Y;

        var dx = Math.Abs(x1 - x0);
        var dy = Math.Abs(y1 - y0);
        var sx = x0 < x1 ? 1 : -1;
        var sy = y0 < y1 ? 1 : -1;
        var err = dx - dy;

        while (true)
        {
            if ((x0 != from.X || y0 != from.Y) && (x0 != x1 || y0 != y1))
            {
                if (BlocksSight(new TileCoord(x0, y0, from.Z)))
                    return false;
            }

            if (x0 == x1 && y0 == y1)
                return true;

            var e2 = 2 * err;
            if (e2 > -dy)
            {
                err -= dy;
                x0 += sx;
            }
            if (e2 < dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }

    private static void SetBodyFootprint(SpatialEntityBody body, byte w, byte h)
    {
        body.FootprintW = w;
        body.FootprintH = h;
    }

    private bool AreEntitiesPassThrough(ulong moverId, ulong moverOwnerId, ulong otherEntityId)
    {
        if (otherEntityId == moverId)
            return true;
        if (!_entities.TryGetValue(otherEntityId, out var other))
            return true;
        // Dono atravessa livremente suas próprias invocações; invocações não bloqueiam seu dono nem irmãs do mesmo dono
        if (other.OwnerEntityId != 0 && other.OwnerEntityId == moverId)
            return true;
        if (moverOwnerId != 0 && moverOwnerId == other.EntityId)
            return true;
        if (moverOwnerId != 0 && moverOwnerId == other.OwnerEntityId)
            return true;
        return false;
    }

    private bool CanOccupyFootprintForBody(SpatialEntityBody body, TileCoord topLeft)
    {
        if (topLeft.Z is < MinZ or > MaxZ)
            return false;

        if (WorldBoundaryHalfExtent is { } bound && (Math.Abs(topLeft.X) > bound || Math.Abs(topLeft.Y) > bound))
            return false;

        if (body.AllowSolidPermeation)
        {
            // Durante Permeação Sólida pode atravessar paredes e criaturas, exceto violar Protection Zone se bloqueado a montante
            return true;
        }

        for (var dy = 0; dy < body.FootprintH; dy++)
        {
            for (var dx = 0; dx < body.FootprintW; dx++)
            {
                var cell = new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z);
                var walkable = IsWalkableTerrain(cell) || (body.AllowWaterWalk && GetTerrain(cell) == TerrainTileKind.Water);
                if (!walkable)
                    return false;

                if (body.BlocksMovement && _occupiedTiles.TryGetValue(cell, out var occupants))
                {
                    for (var i = 0; i < occupants.Count; i++)
                    {
                        if (!AreEntitiesPassThrough(body.EntityId, body.OwnerEntityId, occupants[i]))
                            return false;
                    }
                }
            }
        }

        return true;
    }

    private bool CanOccupyFootprint(ulong selfId, TileCoord topLeft, byte w, byte h, bool checksEntityCollision)
    {
        if (topLeft.Z is < MinZ or > MaxZ)
            return false;

        if (WorldBoundaryHalfExtent is { } bound && (Math.Abs(topLeft.X) > bound || Math.Abs(topLeft.Y) > bound))
            return false;

        var selfOwnerId = _entities.TryGetValue(selfId, out var sb) ? sb.OwnerEntityId : 0UL;

        for (var dy = 0; dy < h; dy++)
        {
            for (var dx = 0; dx < w; dx++)
            {
                var cell = new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z);
                if (!IsWalkableTerrain(cell))
                    return false;

                if (checksEntityCollision && _occupiedTiles.TryGetValue(cell, out var occupants))
                {
                    for (var i = 0; i < occupants.Count; i++)
                    {
                        if (!AreEntitiesPassThrough(selfId, selfOwnerId, occupants[i]))
                            return false;
                    }
                }
            }
        }

        return true;
    }

    private void StampOccupancy(ulong entityId, TileCoord topLeft, byte w, byte h)
    {
        for (var dy = 0; dy < h; dy++)
        {
            for (var dx = 0; dx < w; dx++)
            {
                var cell = new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z);
                if (!_occupiedTiles.TryGetValue(cell, out var list))
                {
                    list = new List<ulong>(1);
                    _occupiedTiles[cell] = list;
                }
                if (!list.Contains(entityId))
                    list.Add(entityId);
            }
        }
    }

    private void ClearOccupancy(ulong entityId, TileCoord topLeft, byte w, byte h)
    {
        for (var dy = 0; dy < h; dy++)
        {
            for (var dx = 0; dx < w; dx++)
            {
                var cell = new TileCoord(topLeft.X + dx, topLeft.Y + dy, topLeft.Z);
                if (_occupiedTiles.TryGetValue(cell, out var list))
                {
                    list.Remove(entityId);
                    if (list.Count == 0)
                        _occupiedTiles.Remove(cell);
                }
            }
        }
    }

    private static void ValidateFloor(sbyte z)
    {
        if (z is < MinZ or > MaxZ)
            throw new ArgumentOutOfRangeException(nameof(z), $"Andar Z ({z}) fora da faixa [{MinZ}..{MaxZ}].");
    }
}
