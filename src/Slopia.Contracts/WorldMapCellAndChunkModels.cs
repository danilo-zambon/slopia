namespace Slopia.Contracts;

/// <summary>
/// Célula multi-camada compacta (6 bytes) de cada SQM nos 13 andares (Z = -6..+6):
/// - Ground + GroundVariant (0..15, eliminando repetição lado a lado);
/// - Biome (identidade ecológica e tonalidade local);
/// - Prop (decoração causal, estruturas modulares, tochas, armadilhas com pista, segredos);
/// - LightRadius (0..15 SQMs para iluminação suave em cavernas e à noite);
/// - SemanticFlags (preservação HandLocked, interior de construções, estradas, pontes, loops de hunt, teto).
/// </summary>
public readonly record struct RichTileCell(
    TerrainTileKind Ground,
    BiomeKind Biome = BiomeKind.Fields,
    TilePropKind Prop = TilePropKind.None,
    byte VariantAndLight = 0,
    TileSemanticFlags SemanticFlags = TileSemanticFlags.None)
{
    public byte GroundVariant => (byte)(VariantAndLight & 0x0F);
    public byte LightRadius => (byte)((VariantAndLight >> 4) & 0x0F);
    public bool IsHandLocked => (SemanticFlags & TileSemanticFlags.HandLocked) != 0;
    public bool IsInsideStructure => (SemanticFlags & TileSemanticFlags.InsideStructure) != 0;
    public bool IsRoofCovered => (SemanticFlags & TileSemanticFlags.RoofCovered) != 0;

    public static byte PackVariantAndLight(int variant0To15, int lightRadius0To15) =>
        (byte)((variant0To15 & 0x0F) | ((Math.Clamp(lightRadius0To15, 0, 15) & 0x0F) << 4));

    public RichTileCell WithFlag(TileSemanticFlags flag) =>
        this with { SemanticFlags = SemanticFlags | flag };

    public RichTileCell WithoutFlag(TileSemanticFlags flag) =>
        this with { SemanticFlags = SemanticFlags & ~flag };
}

/// <summary>
/// Coordenada de chunk 32×32 em um andar Z específico (para streaming, persistência compacta e regeneração parcial).
/// </summary>
public readonly record struct WorldChunkCoord(int ChunkX, int ChunkY, sbyte Z)
{
    public const int ChunkSize = 32;

    public static WorldChunkCoord FromTile(TileCoord tile) =>
        new(FloorDiv(tile.X, ChunkSize), FloorDiv(tile.Y, ChunkSize), tile.Z);

    public static (int LocalX, int LocalY) ToLocal(int worldX, int worldY)
    {
        var cx = FloorDiv(worldX, ChunkSize);
        var cy = FloorDiv(worldY, ChunkSize);
        return (worldX - (cx * ChunkSize), worldY - (cy * ChunkSize));
    }

    private static int FloorDiv(int a, int b) =>
        a >= 0 ? a / b : ((a - b + 1) / b);
}

/// <summary>
/// As 12 peças direcionais clássicas de autotiling (estilo RME borders.xml), cuja composição aditiva
/// cobre 100% das 256 vizinhanças de 8 direções (47 máscaras blob: lados, curvas côncavas, pontas convexas e passagens de 1 SQM).
/// </summary>
[Flags]
public enum BorderPieceFlags : ushort
{
    None = 0,
    North = 1 << 0,
    East = 1 << 1,
    South = 1 << 2,
    West = 1 << 3,
    ConvexNW = 1 << 4,  // cnw: apenas diagonal NW possui o terreno invasor
    ConvexNE = 1 << 5,  // cne: apenas diagonal NE possui o terreno invasor
    ConvexSE = 1 << 6,  // cse: apenas diagonal SE possui o terreno invasor
    ConvexSW = 1 << 7,  // csw: apenas diagonal SW possui o terreno invasor
    ConcaveNW = 1 << 8, // dnw: N e W possuem o terreno invasor (curva interna NW)
    ConcaveNE = 1 << 9, // dne: N e E possuem o terreno invasor (curva interna NE)
    ConcaveSE = 1 << 10,// dse: S e E possuem o terreno invasor (curva interna SE)
    ConcaveSW = 1 << 11 // dsw: S e W possuem o terreno invasor (curva interna SW)
}

public readonly record struct AutotileOverlayLayer(
    TerrainTileKind InvaderTerrain,
    BorderPieceFlags Pieces);

/// <summary>
/// Motor determinístico O(1) de autotiling e prioridade z-order compartilhado entre
/// Servidor/Validador (verificação de 0 encontros sem borda), Cliente MonoGame e Renderizador Headless 2×.
/// </summary>
public static class AutotileBorderResolver
{
    /// <summary>
    /// Retorna o z-order do terreno base para transição de bordas (0 = estrutural/objeto que usa piso base próprio).
    /// </summary>
    public static int GetTerrainZOrder(TerrainTileKind terrain) => NormalizeToBaseGround(terrain) switch
    {
        TerrainTileKind.Water or TerrainTileKind.Waterfall => 100,
        TerrainTileKind.SwampWater => 200,
        TerrainTileKind.Lava => 300,
        TerrainTileKind.Ice => 450,
        TerrainTileKind.SwampMud => 1000,
        TerrainTileKind.Sand => 1500,
        TerrainTileKind.Dirt or TerrainTileKind.CaveFloor => 2000,
        TerrainTileKind.DeadEarth => 2400,
        TerrainTileKind.AshGround => 2600,
        TerrainTileKind.Grass => 3000,
        TerrainTileKind.JungleGrass => 3300,
        TerrainTileKind.DarkGrass => 3500,
        TerrainTileKind.Road or TerrainTileKind.CobbleRoad => 4000,
        TerrainTileKind.DungeonFloor => 4250,
        TerrainTileKind.MountainRock or TerrainTileKind.VolcanicRock => 4500,
        TerrainTileKind.Snow => 5000,
        TerrainTileKind.TownStone => 5400,
        TerrainTileKind.WoodFloor or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone => 5600,
        _ => 3000
    };

    /// <summary>
    /// Normaliza tiles estruturais legados (paredes, escadas, portais) para seu piso subjacente
    /// para que o autotiling nas bordas externas de estruturas nunca crie costuras falsas.
    /// </summary>
    public static TerrainTileKind NormalizeToBaseGround(TerrainTileKind raw, sbyte z = 0) => raw switch
    {
        TerrainTileKind.TreeBlocked or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass => TerrainTileKind.Grass,
        TerrainTileKind.ShopCounter or TerrainTileKind.TeleportPortal => TerrainTileKind.TownStone,
        TerrainTileKind.StoneWall or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor =>
            z < 0 ? TerrainTileKind.CaveFloor : (z > 0 ? TerrainTileKind.MountainRock : TerrainTileKind.Dirt),
        TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp =>
            z < 0 ? TerrainTileKind.CaveFloor : TerrainTileKind.Dirt,
        TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest =>
            TerrainTileKind.MountainRock,
        _ => raw
    };

    public static bool IsArchitecturalSurface(TerrainTileKind t) => t is
        TerrainTileKind.TownStone or TerrainTileKind.WoodFloor or TerrainTileKind.DungeonFloor or
        TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone or
        TerrainTileKind.StoneWall or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor or
        TerrainTileKind.ShopCounter or TerrainTileKind.TeleportPortal or
        TerrainTileKind.StairsUp or TerrainTileKind.StairsDown;

    /// <summary>
    /// Calcula até 4 camadas ordenadas de borda autotile sobre o tile (x, y) a partir de seus 8 vizinhos.
    /// Superfícies arquitetônicas (pisos internos, pontes, portas, paredes) mantêm bordas retas limpas sem "saia de lama".
    /// </summary>
    public static int ComputeOverlays(
        sbyte z,
        Func<int, int, TerrainTileKind> getGroundAt,
        int x,
        int y,
        Span<AutotileOverlayLayer> destination)
    {
        var rawCenter = getGroundAt(x, y);
        if (IsArchitecturalSurface(rawCenter))
            return 0;

        var centerBase = NormalizeToBaseGround(rawCenter, z);
        var centerZOrder = GetTerrainZOrder(centerBase);

        Span<TerrainTileKind> nb = stackalloc TerrainTileKind[8];
        Span<bool> nbArch = stackalloc bool[8];
        Span<TerrainTileKind> rawNb = stackalloc TerrainTileKind[8];
        rawNb[0] = getGroundAt(x, y - 1);     // N
        rawNb[1] = getGroundAt(x + 1, y);     // E
        rawNb[2] = getGroundAt(x, y + 1);     // S
        rawNb[3] = getGroundAt(x - 1, y);     // W
        rawNb[4] = getGroundAt(x - 1, y - 1); // NW
        rawNb[5] = getGroundAt(x + 1, y - 1); // NE
        rawNb[6] = getGroundAt(x + 1, y + 1); // SE
        rawNb[7] = getGroundAt(x - 1, y + 1); // SW
        for (var i = 0; i < 8; i++)
        {
            nbArch[i] = IsArchitecturalSurface(rawNb[i]);
            nb[i] = NormalizeToBaseGround(rawNb[i], z);
        }

        // Coleta terrenos orgânicos invasores distintos com z-order superior
        Span<TerrainTileKind> invaders = stackalloc TerrainTileKind[8];
        var invaderCount = 0;
        for (var i = 0; i < 8; i++)
        {
            // Permite que pisos de masmorra/pedra formem bordas de canal limpas sobre água subterrânea (ex: esgotos)!
            var allowSewerCurb = z < 0 && centerBase is TerrainTileKind.Water or TerrainTileKind.SwampWater && rawNb[i] == TerrainTileKind.DungeonFloor;
            if (nbArch[i] && !allowSewerCurb)
                continue;
            var cand = nb[i];
            if (cand == centerBase || GetTerrainZOrder(cand) <= centerZOrder)
                continue;

            var exists = false;
            for (var k = 0; k < invaderCount; k++)
            {
                if (invaders[k] == cand)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
                invaders[invaderCount++] = cand;
        }

        if (invaderCount == 0)
            return 0;

        // Ordena invasores por z-order crescente (o mais alto desenha por cima)
        for (var i = 1; i < invaderCount; i++)
        {
            var key = invaders[i];
            var keyZ = GetTerrainZOrder(key);
            var j = i - 1;
            while (j >= 0 && GetTerrainZOrder(invaders[j]) > keyZ)
            {
                invaders[j + 1] = invaders[j];
                j--;
            }
            invaders[j + 1] = key;
        }

        var written = 0;
        var cap = Math.Min(destination.Length, invaderCount);
        for (var i = 0; i < cap; i++)
        {
            var inv = invaders[i];
            var allowArchInv = z < 0 && centerBase is TerrainTileKind.Water or TerrainTileKind.SwampWater && inv == TerrainTileKind.DungeonFloor;
            var n = (!nbArch[0] || allowArchInv) && nb[0] == inv;
            var e = (!nbArch[1] || allowArchInv) && nb[1] == inv;
            var s = (!nbArch[2] || allowArchInv) && nb[2] == inv;
            var w = (!nbArch[3] || allowArchInv) && nb[3] == inv;
            var nw = (!nbArch[4] || allowArchInv) && nb[4] == inv;
            var ne = (!nbArch[5] || allowArchInv) && nb[5] == inv;
            var se = (!nbArch[6] || allowArchInv) && nb[6] == inv;
            var sw = (!nbArch[7] || allowArchInv) && nb[7] == inv;

            var pieces = ComputePieceMask(n, e, s, w, nw, ne, se, sw);
            if (pieces != BorderPieceFlags.None)
                destination[written++] = new AutotileOverlayLayer(inv, pieces);
        }

        return written;
    }

    public static BorderPieceFlags ComputePieceMask(
        bool n, bool e, bool s, bool w,
        bool nw, bool ne, bool se, bool sw)
    {
        var flags = BorderPieceFlags.None;
        if (n) flags |= BorderPieceFlags.North;
        if (e) flags |= BorderPieceFlags.East;
        if (s) flags |= BorderPieceFlags.South;
        if (w) flags |= BorderPieceFlags.West;

        if (n && w) flags |= BorderPieceFlags.ConcaveNW;
        else if (!n && !w && nw) flags |= BorderPieceFlags.ConvexNW;

        if (n && e) flags |= BorderPieceFlags.ConcaveNE;
        else if (!n && !e && ne) flags |= BorderPieceFlags.ConvexNE;

        if (s && e) flags |= BorderPieceFlags.ConcaveSE;
        else if (!s && !e && se) flags |= BorderPieceFlags.ConvexSE;

        if (s && w) flags |= BorderPieceFlags.ConcaveSW;
        else if (!s && !w && sw) flags |= BorderPieceFlags.ConvexSW;

        return flags;
    }

    /// <summary>
    /// Hash determinístico blue-noise 0..15 que escolhe variações de piso garantindo
    /// que nenhum par de tiles ortogonalmente adjacentes repita exatamente o mesmo índice!
    /// </summary>
    public static byte PickNonRepeatingGroundVariant(int x, int y, ulong seed = 0)
    {
        // Coloração de tabuleiro 2×2 nos 2 bits baixos (4 classes disjuntas entre vizinhos ortogonais!)
        // combinada com hash espacial nos 2 bits altos (4 sub-variações por classe = 16 variações 0..15!)
        var parityClass = ((x & 1) | ((y & 1) << 1)) & 3; // Vizinhos ortogonais NUNCA têm o mesmo parityClass!
        var h = (uint)(x * 374761393 + y * 668265263 + (int)(seed & 0x7FFFFFFF));
        h = (h ^ (h >> 13)) * 1274126177u;
        var sub = (int)((h >> 24) & 3);
        return (byte)((sub << 2) | parityClass);
    }
}
