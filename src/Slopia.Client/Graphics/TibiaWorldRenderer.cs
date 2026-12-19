using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador 60 FPS do Mundo Aberto com proporções, tamanho de tile e câmera 100% fiéis ao Tibia:
/// - Tiles quadrados no tamanho exato do Tibia (15×11 em modo expandido / 11×11 com chat aberto)
/// - Câmera travada instantaneamente na posição contínua sub-pixel do personagem (ZERO delay!):
///   quando o herói está na metade entre dois tiles, os tiles das bordas ficam exatamente na metade!
/// - Suporte completo a criaturas e chefes multi-tile (1×1 padrão, 2×2 gigantes/dragões/chefes 64×64, 3×3 raides!)
/// - Ordenação oblíqua 3/4 (Y-sort), margens de água, sombras, halos de luz e partículas ambientes 60 FPS!
/// </summary>
public sealed class TibiaWorldRenderer
{
    private sealed class EntityMotionState
    {
        public float RenderX;
        public float RenderY;
        public int LastTargetX;
        public int LastTargetY;
        public int LastZ;
        public FacingDirection Facing = FacingDirection.South;
        public float WalkCycle;
        public float MoveBlendTimer;
        public bool IsDiagonalStep;
        public double LastSeenTime;
    }

    private sealed class AmbientParticle
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Size;
        public float Phase;
    }

    private sealed class DoorAnimState
    {
        public float OpenProgress; // 0 = fechada, 1 = totalmente aberta
        public bool TargetOpen;
        public double LastSeenTime;
    }

    private sealed class ChestAnimState
    {
        public float OpenProgress; // 0 = fechado, 1 = totalmente aberto
        public bool Opened;
        public double OpenedAtTime;
        public double LastSeenTime;
    }

    private sealed class WorldSparkle
    {
        public float Wx;
        public float Wy;
        public float OffsetY;
        public float Vx;
        public float Vy;
        public float Life;
        public float MaxLife;
        public float Size;
        public Color Color;
    }

    private readonly TibiaGraphicsEngine _gfx;
    private readonly Dictionary<string, EntityMotionState> _motion = new(StringComparer.Ordinal);
    private readonly Dictionary<(int X, int Y, int Z), DoorAnimState> _doorStates = new();
    private readonly Dictionary<(int X, int Y, int Z), ChestAnimState> _chestStates = new();
    private readonly Dictionary<(int MinX, int MinY), float> _roofAlphaByBuilding = new();
    private readonly List<AmbientParticle> _particles = [];
    private readonly List<WorldSparkle> _sparkles = [];
    private readonly Random _fxRng = new(2026);
    private double _nextSparkleSpawnTime;

    public Action<bool>? OnDoorToggled { get; set; }
    public Action? OnChestOpened { get; set; }

    private WorldSnapshotMessage? _latestWorld;
    private string[]? _latestTileRows;
    private int _originX;
    private int _originY;
    private int _viewCols = 15;
    private int _viewRows = 15;
    private bool _isFiniteMap;
    private int _finiteMapWidth;
    private int _finiteMapHeight;
    private bool _hasHover;
    private int _hoverWx;
    private int _hoverWy;
    private double _elapsed;

    // Posição contínua exata da câmera (idêntica à posição interpolada do jogador no mesmo frame!)
    public float CameraCenterX { get; private set; }
    public float CameraCenterY { get; private set; }
    public int ViewCols => _viewCols;
    public int ViewRows => _viewRows;

    public TibiaWorldRenderer(TibiaGraphicsEngine gfx)
    {
        _gfx = gfx;
        var rng = new Random(1337);
        for (var i = 0; i < 48; i++)
        {
            _particles.Add(new AmbientParticle
            {
                X = (float)rng.NextDouble(),
                Y = (float)rng.NextDouble(),
                Vx = (float)(0.012 + rng.NextDouble() * 0.024),
                Vy = (float)(0.008 + rng.NextDouble() * 0.022),
                Size = 2f + (i % 3),
                Phase = (float)(rng.NextDouble() * Math.PI * 2.0)
            });
        }
    }

    public void Update(double deltaSeconds, WorldSnapshotMessage? world)
    {
        _elapsed += deltaSeconds;
        var dt = (float)Math.Clamp(deltaSeconds, 0.001, 0.1);

        // Partículas ambientes contínuas 60 FPS
        foreach (var p in _particles)
        {
            p.X += (p.Vx + MathF.Sin((float)_elapsed * 1.4f + p.Phase) * 0.006f) * dt;
            p.Y += p.Vy * dt;
            if (p.X > 1.02f) p.X -= 1.04f;
            if (p.X < -0.02f) p.X += 1.04f;
            if (p.Y > 1.02f) p.Y -= 1.04f;
            if (p.Y < -0.02f) p.Y += 1.04f;
        }

        if (world is null)
            return;

        // Atualiza posição contínua de todas as entidades
        foreach (var pl in world.Players)
            TrackEntityMotion($"pl:{pl.Id}", pl.X, pl.Y, pl.Z, dt, isSelf: pl.Id == world.Self.Id);

        if (world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
                TrackEntityMotion($"npc:{npc.Id}", npc.X, npc.Y, npc.Z, dt, isSelf: false);
        }

        foreach (var m in world.Monsters)
        {
            if (m.InBattleId is null && m.Hp > 0)
                TrackEntityMotion($"mon:{m.Id}", m.X, m.Y, m.Z, dt, isSelf: false);
        }

        // Trava a câmera INSTANTANEAMENTE na posição contínua exata do jogador!
        UpdateLockedCamera(world);

        // Atualiza animações de portas (abrir/fechar suave) e baús (abrir + partículas douradas)
        foreach (var door in _doorStates.Values)
        {
            var target = door.TargetOpen ? 1f : 0f;
            if (MathF.Abs(door.OpenProgress - target) > 0.001f)
            {
                var step = dt * 4.6f;
                door.OpenProgress = door.OpenProgress < target
                    ? MathF.Min(target, door.OpenProgress + step)
                    : MathF.Max(target, door.OpenProgress - step);
            }
        }

        foreach (var chest in _chestStates.Values)
        {
            if (chest.Opened && chest.OpenProgress < 1f)
                chest.OpenProgress = MathF.Min(1f, chest.OpenProgress + dt * 3.8f);
        }

        // Atualiza partículas 60 FPS do mundo (brasas, água, runas, tesouro de baú, poeira de passos)
        for (var i = _sparkles.Count - 1; i >= 0; i--)
        {
            var sp = _sparkles[i];
            sp.Life += dt;
            if (sp.Life >= sp.MaxLife)
            {
                _sparkles.RemoveAt(i);
                continue;
            }
            sp.Wx += sp.Vx * dt;
            sp.OffsetY += sp.Vy * dt;
        }

        if (_motion.Count > 240)
        {
            var stale = _motion.Where(kv => _elapsed - kv.Value.LastSeenTime > 8.0).Select(kv => kv.Key).ToList();
            foreach (var k in stale) _motion.Remove(k);
        }
        if (_doorStates.Count > 120)
        {
            var staleDoors = _doorStates.Where(kv => _elapsed - kv.Value.LastSeenTime > 12.0).Select(kv => kv.Key).ToList();
            foreach (var k in staleDoors) _doorStates.Remove(k);
        }
        if (_chestStates.Count > 80)
        {
            var staleChests = _chestStates.Where(kv => _elapsed - kv.Value.LastSeenTime > 20.0).Select(kv => kv.Key).ToList();
            foreach (var k in staleChests) _chestStates.Remove(k);
        }
    }

    public void TriggerChestOpen(int wx, int wy, int z)
    {
        var key = (wx, wy, z);
        if (!_chestStates.TryGetValue(key, out var st))
            _chestStates[key] = st = new ChestAnimState();
        if (!st.Opened)
        {
            st.Opened = true;
            st.OpenedAtTime = _elapsed;
            st.LastSeenTime = _elapsed;
            OnChestOpened?.Invoke();
            SpawnWorldBurst(wx + 0.5f, wy + 0.65f, 14, new Color(255, 224, 92), new Color(255, 250, 192));
        }
    }

    private void SpawnWorldBurst(float wx, float wy, int count, Color primary, Color accent)
    {
        for (var i = 0; i < count && _sparkles.Count < 160; i++)
        {
            var vx = (float)(_fxRng.NextDouble() * 1.4 - 0.7);
            var vy = (float)(-0.9 - _fxRng.NextDouble() * 1.4);
            _sparkles.Add(new WorldSparkle
            {
                Wx = wx + (float)(_fxRng.NextDouble() * 0.4 - 0.2),
                Wy = wy,
                OffsetY = (float)(-_fxRng.NextDouble() * 0.25),
                Vx = vx,
                Vy = vy,
                Life = 0f,
                MaxLife = 0.55f + (float)_fxRng.NextDouble() * 0.45f,
                Size = 2.5f + (float)_fxRng.NextDouble() * 2.0f,
                Color = (i & 1) == 0 ? primary : accent
            });
        }
    }

    public void SetViewportFrame(
        WorldSnapshotMessage world,
        string[] tileRows,
        int originX,
        int originY,
        int viewCols,
        int viewRows,
        bool isFiniteMap,
        int finiteMapWidth,
        int finiteMapHeight,
        bool hasHover,
        int hoverWx,
        int hoverWy)
    {
        _latestWorld = world;
        _latestTileRows = tileRows;
        _originX = originX;
        _originY = originY;
        _viewCols = Math.Max(1, viewCols);
        _viewRows = Math.Max(1, viewRows);
        _isFiniteMap = isFiniteMap;
        _finiteMapWidth = finiteMapWidth;
        _finiteMapHeight = finiteMapHeight;
        _hasHover = hasHover;
        _hoverWx = hoverWx;
        _hoverWy = hoverWy;

        UpdateLockedCamera(world);
    }

    public bool TryGetEntityRenderPosition(string entityKey, out float rx, out float ry)
    {
        if (_motion.TryGetValue(entityKey, out var st))
        {
            rx = st.RenderX;
            ry = st.RenderY;
            return true;
        }
        rx = 0f;
        ry = 0f;
        return false;
    }

    private void UpdateLockedCamera(WorldSnapshotMessage world)
    {
        float cx = world.Self.X;
        float cy = world.Self.Y;
        if (_motion.TryGetValue($"pl:{world.Self.Id}", out var selfMotion))
        {
            cx = selfMotion.RenderX;
            cy = selfMotion.RenderY;
        }

        if (_isFiniteMap && _finiteMapWidth > 0 && _finiteMapHeight > 0)
        {
            var halfW = (_viewCols - 1) * 0.5f;
            var halfH = (_viewRows - 1) * 0.5f;
            if (_finiteMapWidth > _viewCols)
                cx = Math.Clamp(cx, halfW, _finiteMapWidth - 1 - halfW);
            if (_finiteMapHeight > _viewRows)
                cy = Math.Clamp(cy, halfH, _finiteMapHeight - 1 - halfH);
        }

        CameraCenterX = cx;
        CameraCenterY = cy;
    }

    public void Draw(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        if (_latestWorld is null || _latestTileRows is null || _viewCols <= 0 || _viewRows <= 0)
            return;

        var world = _latestWorld;
        var tileRows = _latestTileRows;

        // Tiles quadrados no tamanho exato do Tibia!
        var tilePx = MathF.Min(pixelWidth / (float)_viewCols, pixelHeight / (float)_viewRows);
        var centerPx = pixelWidth * 0.5f;
        var centerPy = pixelHeight * 0.5f;

        float WorldToScreenX(float wx) => centerPx + (wx - CameraCenterX - 0.5f) * tilePx;
        float WorldToScreenY(float wy) => centerPy + (wy - CameraCenterY - 0.5f) * tilePx;

        var halfCols = _viewCols * 0.5f;
        var halfRows = _viewRows * 0.5f;
        var minMx = (int)MathF.Floor(CameraCenterX - halfCols) - 2;
        var maxMx = (int)MathF.Ceiling(CameraCenterX + halfCols) + 2;
        var minMy = (int)MathF.Floor(CameraCenterY - halfRows) - 2;
        var maxMy = (int)MathF.Ceiling(CameraCenterY + halfRows) + 2;

        var gridW = maxMx - minMx + 1;
        var gridH = maxMy - minMy + 1;
        var grid = new TileType[gridW, gridH];
        var biomeGrid = new BiomeType[gridW, gridH];
        var biomeRows = world.ViewportBiomeRows;

        // Pré-preenche a grade completa de tiles e biomas por tile (evita que árvores de um bioma mudem ao pisar em outro!)
        for (var my = minMy; my <= maxMy; my++)
        {
            var gy = my - minMy;
            var ly = my - _originY;
            var rowStr = (ly >= 0 && ly < tileRows.Length) ? tileRows[ly] : null;
            var biomeRowStr = (biomeRows is not null && ly >= 0 && ly < biomeRows.Length) ? biomeRows[ly] : null;

            for (var mx = minMx; mx <= maxMx; mx++)
            {
                var gx = mx - minMx;
                var lx = mx - _originX;
                var tile = (rowStr is not null && lx >= 0 && lx < rowStr.Length)
                    ? TileGlyphs.FromChar(rowStr[lx])
                    : TileType.VoidAir;
                grid[gx, gy] = tile;

                if (biomeRowStr is not null && lx >= 0 && lx < biomeRowStr.Length)
                {
                    var idx = biomeRowStr[lx] - 'a';
                    biomeGrid[gx, gy] = idx is >= 0 and <= 17 ? (BiomeType)idx : world.CurrentBiome;
                }
                else
                {
                    biomeGrid[gx, gy] = InferBiomeFromTileOrFallback(tile, world.CurrentBiome);
                }
            }
        }

        // Detecta clusters naturais 2×2 determinísticos (alinhados a coordenadas pares do mundo para ZERO piscar!)
        // para renderizar Árvores Ancestrais Gigantes e Montanhas Colossais multi-tile 2×2!
        var giantClaimed = new bool[gridW, gridH];
        var giantAnchors = new Dictionary<(int Gx, int Gy), TibiaTerrainAtlas.GiantPropKind>();
        for (var gy = 0; gy < gridH - 1; gy++)
        {
            var my = minMy + gy;
            if ((my & 1) != 0) continue;
            for (var gx = 0; gx < gridW - 1; gx++)
            {
                var mx = minMx + gx;
                if ((mx & 1) != 0) continue;

                var t = grid[gx, gy];
                if (t is not (TileType.Tree or TileType.Mountain))
                    continue;
                if (grid[gx + 1, gy] != t || grid[gx, gy + 1] != t || grid[gx + 1, gy + 1] != t)
                    continue;

                var b = biomeGrid[gx, gy];
                if (t == TileType.Tree && (biomeGrid[gx + 1, gy] != b || biomeGrid[gx, gy + 1] != b || biomeGrid[gx + 1, gy + 1] != b))
                    continue;
                if (t == TileType.Tree && b is BiomeType.Desert or BiomeType.Savanna or BiomeType.CursedGraveyard or BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss)
                    continue;

                // ~65% dos blocos 2×2 elegíveis viram Árvores/Montanhas Gigantes, preservando variedade natural!
                if ((TibiaPixelCanvas.PixelHash(mx, my, 913) % 100) >= 65)
                    continue;

                giantClaimed[gx, gy] = true;
                giantClaimed[gx + 1, gy] = true;
                giantClaimed[gx, gy + 1] = true;
                giantClaimed[gx + 1, gy + 1] = true;
                giantAnchors[(gx + 1, gy + 1)] = t == TileType.Tree
                    ? TibiaTerrainAtlas.PickGiantTreeForBiome(b)
                    : TibiaTerrainAtlas.PickGiantMountainForBiome(b);
            }
        }

        var waterFrame = (int)(_elapsed * 4.5);
        var propFrame = (int)(_elapsed * 6.5);
        var windFrame = (int)(_elapsed * 2.4);
        var idleEntityFrame = (int)(_elapsed * 4.2);
        var spawnAmbientFx = _elapsed >= _nextSparkleSpawnTime;
        if (spawnAmbientFx) _nextSparkleSpawnTime = _elapsed + 0.14;
        var lightSources = new List<(float Px, float Py, Color Tint, float Radius)>(48);
        var groundGrid = new TileType[gridW, gridH];

        // ===================== PASSO 0: VISIBILIDADE MULTI-ANDAR ESTILO TIBIA (Z - 1 EM CASCATA (+1,+1) QUANDO Z > 0!) =====================
        // Quando o jogador está em muralhas, torres de vigia, platôs ou 2º andar de tavernas (Z > 0),
        // o andar imediatamente abaixo aparece deslocado em (+1, +1) tile igual ao Tibia clássico!
        var showBelowFloor = world.CurrentZ > 0 && world.ViewportBelowTileRows is { Length: > 0 };
        if (showBelowFloor)
        {
            DrawTibiaBelowFloorCascade(sb, world.ViewportBelowTileRows!, minMx, maxMx, minMy, maxMy, tilePx, pixelWidth, pixelHeight, waterFrame, world.CurrentBiome, WorldToScreenX, WorldToScreenY);
        }

        // ===================== PASSO 1: CAMADA DE PISO CONTÍNUA (AUTO-TILING DE ESTRADAS/PONTES/TRILHOS + MEIO-TILES!) =====================
        for (var my = minMy; my <= maxMy; my++)
        {
            var gy = my - minMy;
            var dstY = (int)MathF.Floor(WorldToScreenY(my));
            var dstH = (int)MathF.Floor(WorldToScreenY(my + 1)) - dstY;

            for (var mx = minMx; mx <= maxMx; mx++)
            {
                var gx = mx - minMx;
                var tile = grid[gx, gy];
                var tileBiome = biomeGrid[gx, gy];

                var isTransparentOverlay = TibiaTerrainAtlas.HasTransparentGroundOverlay(tile);
                var groundTile = (TibiaTerrainAtlas.HasOverhangingProp(tile) || isTransparentOverlay)
                    ? ResolveUnderlyingGroundForProp(grid, gx, gy, gridW, gridH, tile, tileBiome)
                    : tile;
                groundGrid[gx, gy] = groundTile;

                // Em andares elevados (Z > 0), VoidAir é AR ABERTO transparente revelando o andar inferior abaixo!
                if (showBelowFloor && tile == TileType.VoidAir)
                    continue;

                var dstX = (int)MathF.Floor(WorldToScreenX(mx));
                var dstW = (int)MathF.Floor(WorldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth || dstY + dstH < 0 || dstY > pixelHeight)
                    continue;

                var dst = new Rectangle(dstX, dstY, dstW, dstH);

                if (TibiaTerrainAtlas.TryGetConnectedGroundKind(groundTile, out var connGroundKind))
                {
                    if (connGroundKind == TibiaTerrainAtlas.ConnectedGroundKind.MineRail)
                    {
                        var underTile = ResolveUnderlyingGroundForProp(grid, gx, gy, gridW, gridH, groundTile, tileBiome);
                        groundGrid[gx, gy] = underTile;
                        var underVar = (mx & 1) | ((my & 1) << 1);
                        sb.Draw(_gfx.Terrain.GroundTexture, dst, _gfx.Terrain.GetGroundSourceRect(underTile, underVar), Color.White);
                    }
                    else
                    {
                        var gMask = ComputeGroundMask(grid, gx, gy, gridW, gridH, groundTile);
                        var src = _gfx.Terrain.GetConnectedGroundSourceRect(connGroundKind, gMask);
                        sb.Draw(_gfx.Terrain.ConnectedGroundTexture, dst, src, Color.White);
                    }
                }
                else
                {
                    // Apenas líquidos (Água e Lava) animam com waterFrame;
                    // demais pisos usam tiling espacial periódico 2×2 ((mx&1)|((my&1)<<1)) para manter padrões de
                    // masmorras, pisos de pedra, tábuas de madeira e grama perfeitamente orientados e sem divisórias!
                    var isFluid = groundTile is TileType.Water or TileType.DeepWater or TileType.Lava;
                    var variant = isFluid
                        ? waterFrame
                        : ((mx & 1) | ((my & 1) << 1));

                    var src = _gfx.Terrain.GetGroundSourceRect(groundTile, variant);
                    sb.Draw(_gfx.Terrain.GroundTexture, dst, src, Color.White);
                }

                if (tile == TileType.Lava)
                    lightSources.Add((dst.Center.X, dst.Center.Y, new Color(255, 118, 34, 95), tilePx * 2.1f));
            }
        }

        // ===================== PASSO 1b: TILES INTERMEDIÁRIOS & QUINAS NO MESMO TILE (ESTILO TIBIA!) =====================
        // Bordas orgânicas e quinas arredondadas (4 bordas + 4 quinas externas + 4 quinas internas) fundem
        // suavemente biomas vizinhos, praias e costas dentro do mesmo tile!
        var neighborOverlayTypes = new List<TileType>(4);
        for (var gy = 1; gy < gridH - 1; gy++)
        {
            var my = minMy + gy;
            var dstY = (int)MathF.Floor(WorldToScreenY(my));
            var dstH = (int)MathF.Floor(WorldToScreenY(my + 1)) - dstY;
            if (dstY + dstH < 0 || dstY > pixelHeight) continue;

            for (var gx = 1; gx < gridW - 1; gx++)
            {
                var myGround = groundGrid[gx, gy];
                var myPrio = TibiaTerrainAtlas.GetTerrainTransitionPriority(myGround);
                if (myPrio <= 0) continue;

                var mx = minMx + gx;
                var dstX = (int)MathF.Floor(WorldToScreenX(mx));
                var dstW = (int)MathF.Floor(WorldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth) continue;

                var n = groundGrid[gx, gy - 1];
                var s = groundGrid[gx, gy + 1];
                var w = groundGrid[gx - 1, gy];
                var e = groundGrid[gx + 1, gy];
                var nw = groundGrid[gx - 1, gy - 1];
                var ne = groundGrid[gx + 1, gy - 1];
                var sw = groundGrid[gx - 1, gy + 1];
                var se = groundGrid[gx + 1, gy + 1];

                neighborOverlayTypes.Clear();
                void Consider(TileType cand)
                {
                    if (cand == myGround) return;
                    if (TibiaTerrainAtlas.GetTerrainTransitionPriority(cand) <= myPrio) return;
                    if (!neighborOverlayTypes.Contains(cand))
                        neighborOverlayTypes.Add(cand);
                }

                Consider(n); Consider(e); Consider(s); Consider(w);
                Consider(nw); Consider(ne); Consider(sw); Consider(se);
                if (neighborOverlayTypes.Count == 0) continue;

                if (neighborOverlayTypes.Count > 1)
                    neighborOverlayTypes.Sort((a, b) => TibiaTerrainAtlas.GetTerrainTransitionPriority(a).CompareTo(TibiaTerrainAtlas.GetTerrainTransitionPriority(b)));

                var dst = new Rectangle(dstX, dstY, dstW, dstH);
                var pN = TibiaTerrainAtlas.GetTerrainTransitionPriority(n);
                var pE = TibiaTerrainAtlas.GetTerrainTransitionPriority(e);
                var pS = TibiaTerrainAtlas.GetTerrainTransitionPriority(s);
                var pW = TibiaTerrainAtlas.GetTerrainTransitionPriority(w);

                foreach (var ov in neighborOverlayTypes)
                {
                    var ovPrio = TibiaTerrainAtlas.GetTerrainTransitionPriority(ov);
                    var hasN = n == ov;
                    var hasE = e == ov;
                    var hasS = s == ov;
                    var hasW = w == ov;

                    // Em junções de 3 biomas/terrenos (ex.: Grama ao Norte + Areia ao Oeste de um Rio),
                    // a camada de maior prioridade completa a quina externa arredondada (OuterNW/NE/SW/SE)
                    // mantendo 100% dos blocos e curvas conectados sem quinas quadradas!
                    var covN = pN > myPrio && pN <= ovPrio;
                    var covE = pE > myPrio && pE <= ovPrio;
                    var covS = pS > myPrio && pS <= ovPrio;
                    var covW = pW > myPrio && pW <= ovPrio;

                    void DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece piece)
                    {
                        if (_gfx.Terrain.TryGetTransitionSourceRect(ov, piece, out var src))
                            sb.Draw(_gfx.Terrain.TerrainTransitionsTexture, dst, src, Color.White);
                    }

                    if (hasN) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeN);
                    if (hasE) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeE);
                    if (hasS) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeS);
                    if (hasW) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeW);

                    // Quinas externas côncavas arredondadas (tanto para mesmo terreno quanto junções de 2 terrenos!)
                    if ((hasN && covW) || (hasW && covN)) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNW);
                    if ((hasN && covE) || (hasE && covN)) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNE);
                    if ((hasS && covW) || (hasW && covS)) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSW);
                    if ((hasS && covE) || (hasE && covS)) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSE);

                    // Quinas internas convexas diagonais suaves (quando apenas o diagonal muda)
                    if (!hasN && !hasW && nw == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNW);
                    if (!hasN && !hasE && ne == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNE);
                    if (!hasS && !hasW && sw == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSW);
                    if (!hasS && !hasE && se == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSE);
                }
            }
        }

        // ===================== PASSO 1b2: OVERLAYS TRANSPARENTES (FLORES, ESCADAS, ARMADILHAS & TRILHOS) SOBRE AS TRANSIÇÕES =====================
        // Desenhados DEPOIS do Passo 1b para que transições de calçada/terreno NUNCA cortem plantas, flores ou escadas!
        for (var gy = 0; gy < gridH; gy++)
        {
            var my = minMy + gy;
            var dstY = (int)MathF.Floor(WorldToScreenY(my));
            var dstH = (int)MathF.Floor(WorldToScreenY(my + 1)) - dstY;
            if (dstY + dstH < 0 || dstY > pixelHeight) continue;

            for (var gx = 0; gx < gridW; gx++)
            {
                var rawTile = grid[gx, gy];
                var mx = minMx + gx;
                var dstX = (int)MathF.Floor(WorldToScreenX(mx));
                var dstW = (int)MathF.Floor(WorldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth) continue;

                var dst = new Rectangle(dstX, dstY, dstW, dstH);
                if (rawTile == TileType.MineRail && TibiaTerrainAtlas.TryGetConnectedGroundKind(rawTile, out var railKind))
                {
                    var gMask = ComputeGroundMask(grid, gx, gy, gridW, gridH, rawTile);
                    var src = _gfx.Terrain.GetConnectedGroundSourceRect(railKind, gMask);
                    sb.Draw(_gfx.Terrain.ConnectedGroundTexture, dst, src, Color.White);
                }
                else if (TibiaTerrainAtlas.HasTransparentGroundOverlay(rawTile))
                {
                    var ovFrame = rawTile == TileType.FlowerBed ? (TibiaPixelCanvas.PixelHash(mx, my, 41) & 3) : 0;
                    var ovDst = dst;
                    if (rawTile == TileType.FlowerBed)
                    {
                        var swayStep = (windFrame + ((mx * 3 + my * 5) & 3)) & 3;
                        var swayPx = swayStep == 1 ? 1 : (swayStep == 3 ? -1 : 0);
                        ovDst = new Rectangle(dst.X + swayPx, dst.Y, dst.Width, dst.Height);
                    }
                    sb.Draw(_gfx.Terrain.GroundTexture, ovDst, _gfx.Terrain.GetGroundSourceRect(rawTile, ovFrame), Color.White);
                }
            }
        }

        // ===================== PASSO 1c: BORDAS DE RIO & LAVA NA TERRA ADJACENTE (MARGEM MOLHADA 12-PEÇAS!) =====================
        // Quando um tile de terra (grama, areia, estrada, cidade, neve, caverna, etc.) encosta num rio/lago/mar ou lava,
        // desenha a bordinha de água/espuma/margem molhada diretamente na extremidade do tile de terra!
        for (var gy = 1; gy < gridH - 1; gy++)
        {
            var my = minMy + gy;
            var dstY = (int)MathF.Floor(WorldToScreenY(my));
            var dstH = (int)MathF.Floor(WorldToScreenY(my + 1)) - dstY;
            if (dstY + dstH < 0 || dstY > pixelHeight) continue;

            for (var gx = 1; gx < gridW - 1; gx++)
            {
                var myGround = groundGrid[gx, gy];
                if (myGround is TileType.Water or TileType.DeepWater or TileType.Lava or TileType.Bridge or TileType.Dock or TileType.VoidAir)
                    continue;

                var mx = minMx + gx;
                var dstX = (int)MathF.Floor(WorldToScreenX(mx));
                var dstW = (int)MathF.Floor(WorldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth) continue;

                static bool IsWater(TileType t) => t is TileType.Water or TileType.DeepWater;
                var n = groundGrid[gx, gy - 1];
                var s = groundGrid[gx, gy + 1];
                var w = groundGrid[gx - 1, gy];
                var e = groundGrid[gx + 1, gy];
                var nw = groundGrid[gx - 1, gy - 1];
                var ne = groundGrid[gx + 1, gy - 1];
                var sw = groundGrid[gx - 1, gy + 1];
                var se = groundGrid[gx + 1, gy + 1];

                var dst = new Rectangle(dstX, dstY, dstW, dstH);

                void DrawLiquidBank(bool isLava)
                {
                    bool Match(TileType t) => isLava ? t == TileType.Lava : IsWater(t);
                    var hasN = Match(n);
                    var hasE = Match(e);
                    var hasS = Match(s);
                    var hasW = Match(w);
                    var hasNw = Match(nw);
                    var hasNe = Match(ne);
                    var hasSw = Match(sw);
                    var hasSe = Match(se);
                    if (!(hasN || hasE || hasS || hasW || hasNw || hasNe || hasSw || hasSe))
                        return;

                    void DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece p)
                    {
                        var src = _gfx.Terrain.GetShoreEdgeSourceRect(isLava, p);
                        sb.Draw(_gfx.Terrain.ShoreEdgeTransitionsTexture, dst, src, Color.White);
                    }

                    if (hasN) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeN);
                    if (hasE) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeE);
                    if (hasS) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeS);
                    if (hasW) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeW);
                    if (hasN && hasW) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNW);
                    if (hasN && hasE) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNE);
                    if (hasS && hasW) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSW);
                    if (hasS && hasE) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSE);
                    if (!hasN && !hasW && hasNw) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNW);
                    if (!hasN && !hasE && hasNe) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNE);
                    if (!hasS && !hasW && hasSw) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSW);
                    if (!hasS && !hasE && hasSe) DrawShore(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSE);
                }

                // Apenas lava recebe o leve brilho alaranjado na margem (rios/água usam a transição suave pura do Passo 1b, sem listra!)
                DrawLiquidBank(isLava: true);
            }
        }

        // ===================== PASSO 1d: CAMADA DE "MAPPING" ESTILO TIBIA (RACHADURAS, TUFOS DE GRAMA, TAPETES INTERNOS & BORDA DE PRECIPÍCIO Z>0) =====================
        DrawTibiaGroundMappingDetails(sb, grid, groundGrid, gridW, gridH, minMx, minMy, world, tilePx, pixelWidth, pixelHeight, showBelowFloor, WorldToScreenX, WorldToScreenY);

        // Retículo suave no tile (ou footprint multi-tile!) sob o ponteiro do mouse
        if (_hasHover)
        {
            var hoveredLarge = world.Monsters.FirstOrDefault(m =>
                m.InBattleId is null && m.Hp > 0 && m.IsMultiTile &&
                WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, _hoverWx, _hoverWy));

            if (hoveredLarge is not null)
            {
                var (rx, ry, _, _) = GetEntityDrawTransform($"mon:{hoveredLarge.Id}", hoveredLarge.X, hoveredLarge.Y, 0);
                var (bMinX, bMinY, bMaxX, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, hoveredLarge.EffectiveFootprintW, hoveredLarge.EffectiveFootprintH);
                var hx = (int)MathF.Floor(WorldToScreenX(rx + bMinX));
                var hy = (int)MathF.Floor(WorldToScreenY(ry + bMinY));
                var hw = (int)MathF.Ceiling((bMaxX - bMinX + 1) * tilePx);
                var hh = (int)MathF.Ceiling((bMaxY - bMinY + 1) * tilePx);
                var hRect = new Rectangle(hx, hy, hw, hh);
                sb.Draw(_gfx.Terrain.WhitePixelTexture, hRect, new Color(255, 112, 92, 42));
                DrawRectOutline(sb, hRect, new Color(255, 128, 92, 225), 3);
            }
            else
            {
                var hx = (int)MathF.Floor(WorldToScreenX(_hoverWx));
                var hy = (int)MathF.Floor(WorldToScreenY(_hoverWy));
                var hw = (int)MathF.Floor(WorldToScreenX(_hoverWx + 1)) - hx;
                var hh = (int)MathF.Floor(WorldToScreenY(_hoverWy + 1)) - hy;
                var hRect = new Rectangle(hx, hy, hw, hh);
                sb.Draw(_gfx.Terrain.WhitePixelTexture, hRect, new Color(255, 244, 150, 36));
                DrawRectOutline(sb, hRect, new Color(255, 228, 96, 210), 2);
            }
        }

        // Agrupa entidades visíveis pela linha Y inferior (bottom-most tile) para ordenação 3/4 back-to-front!
        var monstersByRow = new Dictionary<int, List<MonsterSummaryDto>>();
        var npcsByRow = new Dictionary<int, List<NpcSummaryDto>>();
        var playersByRow = new Dictionary<int, List<PlayerSummaryDto>>();

        foreach (var m in world.Monsters)
        {
            if (m.InBattleId is not null || m.Hp <= 0) continue;
            var ry = _motion.TryGetValue($"mon:{m.Id}", out var mst) ? mst.RenderY : m.Y;
            var (_, _, _, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, m.EffectiveFootprintW, m.EffectiveFootprintH);
            var sortRow = (int)MathF.Round(ry + bMaxY);
            if (sortRow >= minMy - 2 && sortRow <= maxMy + 2)
            {
                if (!monstersByRow.TryGetValue(sortRow, out var list))
                    monstersByRow[sortRow] = list = [];
                list.Add(m);
            }
        }

        if (world.Npcs is not null)
        {
            foreach (var n in world.Npcs)
            {
                var ny = _motion.TryGetValue($"npc:{n.Id}", out var nst) ? (int)MathF.Round(nst.RenderY) : n.Y;
                if (ny >= minMy - 1 && ny <= maxMy + 1)
                {
                    if (!npcsByRow.TryGetValue(ny, out var list))
                        npcsByRow[ny] = list = [];
                    list.Add(n);
                }
            }
        }

        foreach (var pl in world.Players)
        {
            var py = _motion.TryGetValue($"pl:{pl.Id}", out var pst) ? (int)MathF.Round(pst.RenderY) : pl.Y;
            if (py >= minMy - 1 && py <= maxMy + 1)
            {
                if (!playersByRow.TryGetValue(py, out var list))
                    playersByRow[py] = list = [];
                list.Add(pl);
            }
        }

        // ===================== PASSO 2: OBJETOS 3/4 + ENTIDADES EM ORDEM Y (BACK-TO-FRONT) =====================
        for (var my = minMy; my <= maxMy; my++)
        {
            var gy = my - minMy;
            var rowBottomY = WorldToScreenY(my + 1);

            // 2a. Objetos arquitetônicos conectados, vegetação por bioma local & sprites gigantes 2×2!
            for (var mx = minMx; mx <= maxMx; mx++)
            {
                var gx = mx - minMx;
                var tile = grid[gx, gy];
                var tileBiome = biomeGrid[gx, gy];

                // Sprites naturais gigantes 2×2 (Árvores Ancestrais & Montanhas Colossais!)
                if (giantAnchors.TryGetValue((gx, gy), out var giantKind))
                {
                    var isGiantTree = giantKind is not (TibiaTerrainAtlas.GiantPropKind.GiantMountain or TibiaTerrainAtlas.GiantPropKind.GiantVolcanicMountain);
                    var gCenterX = WorldToScreenX(mx - 1) + tilePx;
                    var gDrawW = tilePx * (isGiantTree ? 2.75f : 2.45f);
                    var gDrawH = gDrawW * 1.5f;
                    var gLeft = gCenterX - gDrawW * 0.5f;
                    if (gLeft + gDrawW >= -tilePx && gLeft <= pixelWidth + tilePx && rowBottomY >= -tilePx && rowBottomY - gDrawH <= pixelHeight + tilePx)
                    {
                        var shRect = new Rectangle((int)(gCenterX - gDrawW * 0.42f), (int)(rowBottomY - tilePx * 0.72f), (int)(gDrawW * 0.84f), (int)(tilePx * 0.72f));
                        sb.Draw(_gfx.Terrain.ShadowEllipseTexture, shRect, Color.White);
                        var giantFrame = isGiantTree
                            ? ((windFrame + ((mx * 3 + my * 5) & 3)) & 3)
                            : (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantVolcanicMountain
                                ? ((propFrame + ((mx + my) & 3)) & 3)
                                : 0);
                        var gSrc = _gfx.Terrain.GetGiantPropSourceRect(giantKind, giantFrame);
                        var gDst = new Rectangle((int)MathF.Round(gLeft), (int)MathF.Round(rowBottomY - gDrawH), (int)MathF.Ceiling(gDrawW), (int)MathF.Ceiling(gDrawH));
                        sb.Draw(_gfx.Terrain.GiantPropsTexture, gDst, gSrc, Color.White);
                        if (spawnAmbientFx && isGiantTree && _sparkles.Count < 140 && _fxRng.Next(12) == 0)
                        {
                            var leafCol = giantKind == TibiaTerrainAtlas.GiantPropKind.GiantTreeCherry
                                ? new Color(255, 186, 224)
                                : (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantTreeMushroom
                                    ? new Color(164, 248, 236)
                                    : new Color(118, 206, 84));
                            SpawnWorldBurst(mx - 0.5f, my - 0.35f, 1, leafCol, new Color(238, 246, 178));
                        }
                        if (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantVolcanicMountain)
                            lightSources.Add((gCenterX, rowBottomY - gDrawH * 0.72f, new Color(255, 118, 34, 110), tilePx * 2.8f));
                        else if (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantTreeMushroom)
                            lightSources.Add((gCenterX, rowBottomY - gDrawH * 0.52f, new Color(156, 244, 232, 85), tilePx * 2.4f));
                    }
                    continue;
                }

                if (giantClaimed[gx, gy])
                    continue;

                if (!TibiaTerrainAtlas.HasOverhangingProp(tile))
                {
                    // Decorações vivas determinísticas com tamanhos variados (incluindo objetos >1 tile!) e cadeiras viradas para a mesa!
                    if (TryPickAmbientDecor(grid, gx, gy, gridW, gridH, mx, my, world.CurrentZ, out var decorKind, out var decorFlipX, out var decorOffsetX))
                    {
                        var dLeft = WorldToScreenX(mx);
                        var dBottom = WorldToScreenY(my + 1);
                        var sizeVar = 0.94f + ((TibiaPixelCanvas.PixelHash(mx, my, 9029) % 28) / 100f); // 0.94..1.21 variação orgânica!
                        var (dScaleW, dScaleH) = decorKind switch
                        {
                            TibiaTerrainAtlas.DecorKind.FallenLog => (1.78f, 1.18f),               // Tronco caído comprido (>1 tile!)
                            TibiaTerrainAtlas.DecorKind.StreetLamp => (1.36f, 1.52f),              // Poste alto de rua
                            TibiaTerrainAtlas.DecorKind.CactusTall => (1.38f * sizeVar, 1.54f * sizeVar),
                            TibiaTerrainAtlas.DecorKind.Bookshelf => (1.42f, 1.48f),               // Estante grande encostada na parede
                            TibiaTerrainAtlas.DecorKind.BenchWood => (1.44f, 1.12f),               // Banco comprido (>1 tile!)
                            TibiaTerrainAtlas.DecorKind.WoodTable => (1.32f, 1.24f),               // Mesa robusta
                            TibiaTerrainAtlas.DecorKind.WoodChair or TibiaTerrainAtlas.DecorKind.VelvetChair => (1.04f, 1.04f),
                            TibiaTerrainAtlas.DecorKind.BerryBush or TibiaTerrainAtlas.DecorKind.LeafyBush => (1.28f * sizeVar, 1.26f * sizeVar),
                            TibiaTerrainAtlas.DecorKind.CrystalRock => (1.26f * sizeVar, 1.34f * sizeVar),
                            TibiaTerrainAtlas.DecorKind.BarrelLarge or TibiaTerrainAtlas.DecorKind.CrateStacked or TibiaTerrainAtlas.DecorKind.LogPile => (1.28f, 1.28f),
                            TibiaTerrainAtlas.DecorKind.BarrelWood or TibiaTerrainAtlas.DecorKind.CrateWood => (1.14f, 1.14f),
                            TibiaTerrainAtlas.DecorKind.PottedPlantFlower or TibiaTerrainAtlas.DecorKind.PottedPlantSprout or TibiaTerrainAtlas.DecorKind.CeramicVase => (1.14f, 1.18f),
                            TibiaTerrainAtlas.DecorKind.FernPlant or TibiaTerrainAtlas.DecorKind.MushroomRed or TibiaTerrainAtlas.DecorKind.MushroomGold => (1.10f * sizeVar, 1.10f * sizeVar),
                            _ => (1.04f, 1.04f)
                        };
                        var dW = tilePx * dScaleW;
                        var dH = tilePx * dScaleH;
                        var dDrawX = dLeft + (tilePx - dW) * 0.5f + (decorOffsetX * tilePx);
                        var dDrawY = dBottom - dH;
                        if (dDrawX + dW >= -tilePx && dDrawX <= pixelWidth + tilePx)
                        {
                            var decorDst = new Rectangle((int)MathF.Round(dDrawX), (int)MathF.Round(dDrawY), (int)MathF.Ceiling(dW), (int)MathF.Ceiling(dH));
                            var fx = decorFlipX ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                            var decorFrame = TibiaTerrainAtlas.IsAnimatedDecor(decorKind)
                                ? (((TibiaTerrainAtlas.IsFastAnimatedDecor(decorKind) ? propFrame : windFrame) + ((mx * 5 + my * 3) & 3)) & 3)
                                : 0;
                            sb.Draw(_gfx.Terrain.DecorTexture, decorDst, _gfx.Terrain.GetDecorSourceRect(decorKind, decorFrame), Color.White, 0f, Vector2.Zero, fx, 0f);
                            // Camada sobre a mesa (Mapping estilo Tibia: vela acesa + caneca de madeira sobre mesas internas!)
                            if (decorKind == TibiaTerrainAtlas.DecorKind.WoodTable && (TibiaPixelCanvas.PixelHash(mx, my, 2741) % 100) < 68)
                            {
                                var candleFrame = (propFrame + ((mx + my) & 3)) & 3;
                                var candleDst = new Rectangle(decorDst.X + (int)(decorDst.Width * 0.08f), decorDst.Y - (int)(decorDst.Height * 0.14f), (int)(decorDst.Width * 0.84f), (int)(decorDst.Height * 0.84f));
                                sb.Draw(_gfx.Terrain.WallArchTexture, candleDst, _gfx.Terrain.GetWallArchSourceRect(TibiaTerrainAtlas.WallArchKind.TableCandle, candleFrame), Color.White);
                                lightSources.Add((candleDst.Center.X, candleDst.Center.Y, new Color(255, 198, 96, 92), tilePx * 1.85f));
                            }
                            if (TibiaTerrainAtlas.IsLightEmittingDecor(decorKind))
                            {
                                var lampFlicker = 1f + MathF.Sin((float)_elapsed * 11f + mx * 1.7f + my) * 0.08f;
                                lightSources.Add((dDrawX + dW * 0.5f, dBottom - dH * 0.76f, new Color(255, 198, 96, 118), tilePx * 2.5f * lampFlicker));
                            }
                        }
                    }
                    continue;
                }

                var baseLeft = WorldToScreenX(mx);
                var naturalVar = 0.92f + ((TibiaPixelCanvas.PixelHash(mx, my, 6133) % 24) / 100f); // 0.92..1.15 variação orgânica de porte!
                var propScale = tile switch
                {
                    TileType.Tree => 2.10f * naturalVar,       // Árvores com porte variado (1.93× .. 2.42× tiles — florestas vivas!)
                    TileType.Mountain => 1.95f * naturalVar,
                    TileType.Fountain => 2.48f,                // Fonte monumental da praça com ampla bacia d'água na base!
                    TileType.Monument => 1.72f,
                    TileType.Waystone => 1.60f,
                    TileType.DungeonPortal => 1.58f,
                    TileType.Altar => 1.52f,
                    TileType.Forge => 1.50f,
                    TileType.EnemyBanner => 1.44f,
                    TileType.Crystal => 1.34f * naturalVar,
                    TileType.Campfire => 1.22f,
                    TileType.TreasureChest => 1.22f,
                    _ => 1.0f                                  // Muros e Portas mantêm 1.0× exato para encaixe contínuo!
                };
                var drawW = tilePx * propScale;
                var drawH = drawW * 1.5f;
                var drawLeft = baseLeft + (tilePx - drawW) * 0.5f;
                if (drawLeft + drawW < -tilePx || drawLeft > pixelWidth + tilePx || rowBottomY < -tilePx || rowBottomY - drawH > pixelHeight + tilePx)
                    continue;

                var dst = new Rectangle(
                    (int)MathF.Round(drawLeft),
                    (int)MathF.Round(rowBottomY - drawH),
                    (int)MathF.Ceiling(drawW),
                    (int)MathF.Ceiling(drawH));

                if (TibiaTerrainAtlas.TryGetConnectedWallKind(tile, out var wallKind))
                {
                    var wMask = ComputeWallMask(grid, gx, gy, gridW, gridH, tile);
                    // Sombra projetada no chão a Sul e Leste (iluminação NW estilo Tibia!) para destacar paredes do piso!
                    if ((wMask & TibiaTerrainAtlas.MaskS) == 0)
                    {
                        var shS = new Rectangle(dst.X, (int)MathF.Floor(rowBottomY), dst.Width, Math.Max(6, (int)(tilePx * 0.24f)));
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, shS, new Color(10, 12, 20, 92));
                    }
                    if ((wMask & TibiaTerrainAtlas.MaskE) == 0)
                    {
                        var shE = new Rectangle(dst.Right, (int)MathF.Floor(rowBottomY - tilePx * 0.88f), Math.Max(6, (int)(tilePx * 0.20f)), (int)MathF.Ceiling(tilePx * 0.96f));
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, shE, new Color(10, 12, 20, 78));
                    }
                    var wSrc = _gfx.Terrain.GetConnectedWallSourceRect(wallKind, wMask);
                    sb.Draw(_gfx.Terrain.ConnectedWallsTexture, dst, wSrc, Color.White);

                    // Acessórios arquitetônicos Tibia na face Sul de muros expostos: Janelas medievais, Tochas de parede e Musgo!
                    if ((wMask & TibiaTerrainAtlas.MaskS) == 0 && gy + 1 < gridH)
                    {
                        var southTile = grid[gx, gy + 1];
                        var northGround = gy > 0 ? groundGrid[gx, gy - 1] : TileType.VoidAir;
                        var adjDoor =
                            (gx > 0 && grid[gx - 1, gy] == TileType.Door) ||
                            (gx + 1 < gridW && grid[gx + 1, gy] == TileType.Door);
                        var isHorizontalWall = (wMask & TibiaTerrainAtlas.MaskW) != 0 && (wMask & TibiaTerrainAtlas.MaskE) != 0;
                        var faceDst = new Rectangle(dst.X, (int)MathF.Round(rowBottomY - tilePx * 0.96f), dst.Width, (int)MathF.Ceiling(tilePx * 0.96f));

                        if (!adjDoor && isHorizontalWall &&
                            wallKind is TibiaTerrainAtlas.ConnectedWallKind.StoneWall or TibiaTerrainAtlas.ConnectedWallKind.WoodWall &&
                            northGround == TileType.HouseFloor &&
                            southTile is TileType.TownFloor or TileType.Road or TileType.Grass or TileType.Sand or TileType.Snow &&
                            ((mx + my * 3) & 3) == 1)
                        {
                            // Janela medieval com venezianas (acende luz âmbar acolhedora ao Entardecer e à Noite!)
                            var litNight = world.CurrentZ < 0 || world.TimePhase is WorldTimePhase.Dusk or WorldTimePhase.Night;
                            var winKind = litNight ? TibiaTerrainAtlas.WallArchKind.WindowNight : TibiaTerrainAtlas.WallArchKind.WindowDay;
                            sb.Draw(_gfx.Terrain.WallArchTexture, faceDst, _gfx.Terrain.GetWallArchSourceRect(winKind, propFrame), Color.White);
                            if (litNight)
                                lightSources.Add((faceDst.Center.X, faceDst.Center.Y, new Color(255, 198, 102, 82), tilePx * 1.9f));
                        }
                        else if (!adjDoor &&
                                 wallKind is TibiaTerrainAtlas.ConnectedWallKind.StoneWall or TibiaTerrainAtlas.ConnectedWallKind.CaveWall or TibiaTerrainAtlas.ConnectedWallKind.WoodWall &&
                                 southTile is TileType.TownFloor or TileType.Road or TileType.DungeonFloor or TileType.CaveFloor or TileType.HouseFloor or TileType.RuinsFloor &&
                                 (TibiaPixelCanvas.PixelHash(mx, my, 4919) % 100) < 22)
                        {
                            // Tocha medieval de ferro presa na parede (chama animada 4 quadros + luz quente dinâmica!)
                            var torchFrame = (propFrame + ((mx + my) & 3)) & 3;
                            sb.Draw(_gfx.Terrain.WallArchTexture, faceDst, _gfx.Terrain.GetWallArchSourceRect(TibiaTerrainAtlas.WallArchKind.WallTorch, torchFrame), Color.White);
                            var flicker = 1f + MathF.Sin((float)_elapsed * 12f + mx * 1.3f + my) * 0.08f;
                            lightSources.Add((faceDst.Center.X, faceDst.Y + faceDst.Height * 0.36f, new Color(255, 174, 68, 128), tilePx * 2.75f * flicker));
                        }
                        else if (wallKind is TibiaTerrainAtlas.ConnectedWallKind.StoneWall or TibiaTerrainAtlas.ConnectedWallKind.CaveWall &&
                                 (TibiaPixelCanvas.PixelHash(mx, my, 7127) % 100) < 34)
                        {
                            // Musgo / umidade orgânica na base do muro de pedra
                            var mossVar = TibiaPixelCanvas.PixelHash(mx, my, 317) & 3;
                            sb.Draw(_gfx.Terrain.WallArchTexture, faceDst, _gfx.Terrain.GetWallArchSourceRect(TibiaTerrainAtlas.WallArchKind.WallMossBase, mossVar), Color.White);
                        }
                    }
                }
                else if (tile == TileType.Door)
                {
                    var doorFrame = UpdateAndGetDoorAnimFrame(world, mx, my);
                    var (doorProp, doorEffects) = PickDoorPropAndFlip(grid, gx, gy, gridW, gridH);
                    var src = _gfx.Terrain.GetPropSourceRect(doorProp, doorFrame);
                    sb.Draw(_gfx.Terrain.PropsTexture, dst, src, Color.White, 0f, Vector2.Zero, doorEffects, 0f);
                }
                else
                {
                    var propKind = TibiaTerrainAtlas.PickPropForTile(tile, tileBiome);
                    int pf;
                    if (tile == TileType.TreasureChest)
                    {
                        pf = UpdateAndGetChestAnimFrame(world, mx, my, propFrame);
                    }
                    else if (tile is TileType.Tree or TileType.EnemyBanner)
                    {
                        // Ondas de vento orgânicas percorrendo a floresta e bandeiras!
                        pf = (windFrame + ((mx * 3 + my * 5) & 3)) & 3;
                    }
                    else
                    {
                        var isAnimatedProp = tile is TileType.Campfire or TileType.Forge or TileType.Fountain or TileType.Waystone or TileType.Crystal or TileType.DungeonPortal or TileType.Altar or TileType.Monument;
                        pf = isAnimatedProp ? ((propFrame + ((mx * 3 + my) & 3)) & 3) : 0;
                    }
                    var src = _gfx.Terrain.GetPropSourceRect(propKind, pf);

                    if (tile is TileType.Tree or TileType.Fountain or TileType.Waystone or TileType.Monument or TileType.TreasureChest or TileType.Crystal or TileType.Altar or TileType.Forge)
                    {
                        var shW = drawW * (tile == TileType.Tree ? 0.72f : 0.84f);
                        var shH = tilePx * (tile == TileType.Tree ? 0.54f : 0.44f);
                        var shRect = new Rectangle((int)(baseLeft + tilePx * 0.5f - shW * 0.5f), (int)(rowBottomY - shH * 0.85f), (int)shW, (int)shH);
                        sb.Draw(_gfx.Terrain.ShadowEllipseTexture, shRect, Color.White);
                    }

                    sb.Draw(_gfx.Terrain.PropsTexture, dst, src, Color.White);

                    if (spawnAmbientFx && _sparkles.Count < 140)
                    {
                        if (tile is TileType.Campfire or TileType.Forge && _fxRng.Next(3) == 0)
                            SpawnWorldBurst(mx + 0.5f, my + 0.55f, 1, new Color(255, 168, 52), new Color(255, 224, 112));
                        else if (tile == TileType.Fountain && _fxRng.Next(3) == 0)
                            SpawnWorldBurst(mx + 0.5f, my + 0.45f, 1, new Color(164, 232, 255), Color.White);
                        else if (tile is TileType.Waystone or TileType.DungeonPortal && _fxRng.Next(4) == 0)
                            SpawnWorldBurst(mx + 0.5f, my + 0.5f, 1, tile == TileType.Waystone ? new Color(96, 232, 255) : new Color(196, 108, 255), Color.White);
                        else if (tile == TileType.Tree && _fxRng.Next(18) == 0)
                        {
                            var leafCol = tileBiome == BiomeType.CherryBlossom
                                ? new Color(255, 186, 224)
                                : (tileBiome == BiomeType.MushroomGrove
                                    ? new Color(164, 248, 236)
                                    : new Color(116, 204, 82));
                            SpawnWorldBurst(mx + 0.5f, my + 0.1f, 1, leafCol, new Color(236, 244, 178));
                        }
                    }
                }

                if (tile is TileType.Campfire or TileType.Forge or TileType.Altar)
                {
                    var flicker = 1f + MathF.Sin((float)_elapsed * 14f + mx) * 0.09f;
                    var lCol = tile == TileType.Altar ? new Color(255, 218, 112, 92) : new Color(255, 168, 62, tile == TileType.Forge ? 135 : 125);
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.55f, lCol, tilePx * (tile == TileType.Altar ? 2.1f : 2.8f) * flicker));
                }
                else if (tile == TileType.Waystone)
                {
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.7f, new Color(86, 232, 255, 110), tilePx * 2.5f));
                }
                else if (tile == TileType.Crystal)
                {
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.55f, new Color(112, 212, 255, 95), tilePx * 2.0f));
                }
                else if (tile == TileType.DungeonPortal)
                {
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.6f, new Color(188, 92, 255, 120), tilePx * 2.4f));
                }
                else if (tile == TileType.Altar)
                {
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.6f, new Color(255, 206, 98, 85), tilePx * 2.0f));
                }
            }

            // 2b. Corpos PvP & Batalhas em andamento nesta linha
            if (world.Corpses is not null)
            {
                foreach (var corpse in world.Corpses)
                {
                    if (corpse.Y != my) continue;
                    var sx = WorldToScreenX(corpse.X);
                    if (sx < -tilePx || sx > pixelWidth + tilePx) continue;
                    var dst = new Rectangle((int)sx, (int)(rowBottomY - tilePx * 1.5f), (int)MathF.Ceiling(tilePx), (int)MathF.Ceiling(tilePx * 1.5f));
                    sb.Draw(_gfx.Terrain.PropsTexture, dst, _gfx.Terrain.GetPropSourceRect(TibiaTerrainAtlas.PropKind.CorpseRibcage, 0), Color.White);
                }
            }

            foreach (var battle in world.Battles)
            {
                if (battle.Y != my) continue;
                var sx = WorldToScreenX(battle.X);
                if (sx < -tilePx || sx > pixelWidth + tilePx) continue;
                var dst = new Rectangle((int)sx, (int)(rowBottomY - tilePx * 1.5f), (int)MathF.Ceiling(tilePx), (int)MathF.Ceiling(tilePx * 1.5f));
                sb.Draw(_gfx.Terrain.PropsTexture, dst, _gfx.Terrain.GetPropSourceRect(TibiaTerrainAtlas.PropKind.BattleSwords, propFrame), Color.White);
            }

            // 2c. Monstros 1×1 e Chefes/Criaturas Fortes Multi-Tile (2×2 = 64×64 Tibia | 3×3 Raides!)
            if (monstersByRow.TryGetValue(my, out var rowMonsters))
            {
                foreach (var m in rowMonsters)
                {
                    var (rx, ry, facing, walkFrame) = GetEntityDrawTransform($"mon:{m.Id}", m.X, m.Y, idleEntityFrame + m.X);
                    var fpW = m.EffectiveFootprintW;
                    var fpH = m.EffectiveFootprintH;
                    var fp = Math.Max(fpW, fpH);
                    var (bMinX, bMinY, bMaxX, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, fpW, fpH);

                    var fpLeft = WorldToScreenX(rx + bMinX);
                    var fpTop = WorldToScreenY(ry + bMinY);
                    var fpWidth = (bMaxX - bMinX + 1) * tilePx;
                    var fpHeight = (bMaxY - bMinY + 1) * tilePx;
                    var fpCenterX = fpLeft + fpWidth * 0.5f;
                    var fpBottomY = fpTop + fpHeight;

                    if (fpLeft + fpWidth < -tilePx || fpLeft > pixelWidth + tilePx || fpBottomY < -tilePx || fpTop > pixelHeight + tilePx)
                        continue;

                    var drawW = fpW == 1 ? tilePx * 1.26f : tilePx * (fpW * 1.06f);
                    var drawH = fpH == 1 ? tilePx * 1.26f : tilePx * (fpH * 1.06f);

                    if (fp >= 2)
                    {
                        var auraTint = fp >= 3 ? new Color(216, 62, 255, 58) : new Color(255, 92, 68, 44);
                        var auraRect = new Rectangle((int)(fpLeft + 4), (int)(fpTop + 4), (int)(fpWidth - 8), (int)(fpHeight - 8));
                        DrawRectOutline(sb, auraRect, auraTint, 2);
                        if (fp >= 3)
                            lightSources.Add((fpCenterX, fpBottomY - fpHeight * 0.45f, new Color(212, 64, 255, 96), tilePx * 3.4f));
                    }

                    // Sombra de contato compacta centrada EXATAMENTE sob os pés do monstro (sem vão que faz parecer flutuando!)
                    var feetY = fpBottomY - (tilePx * 0.06f);
                    var shadowW = fpW == 1 ? tilePx * 0.78f : fpWidth * 0.82f;
                    var shadowH = MathF.Min(fpHeight * 0.20f, tilePx * 0.28f);
                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle(
                            (int)MathF.Round(fpCenterX - shadowW * 0.5f),
                            (int)MathF.Round(feetY - shadowH * 0.52f),
                            (int)MathF.Round(shadowW),
                            (int)MathF.Round(shadowH)),
                        Color.White);

                    var kind = TibiaCreatureAtlas.ResolveMonsterSprite(m);
                    var (tex, src, fx) = _gfx.Creatures.GetMonsterDirectionalSprite(kind, facing, walkFrame, fp);
                    if (m.Sprite?.HasAura == true && fp < 3)
                    {
                        var auraCol = TibiaPixelCanvas.FromHex(m.Sprite.PrimaryColorHex, new Color(180, 120, 255));
                        lightSources.Add((fpCenterX, fpBottomY - fpHeight * 0.45f, new Color(auraCol.R, auraCol.G, auraCol.B, (byte)64), tilePx * 1.9f));
                    }
                    var tint = m.IsChestGuard && ((propFrame & 1) == 0) ? new Color(255, 240, 178) : Color.White;

                    var dst = new Rectangle(
                        (int)MathF.Round(fpCenterX - drawW * 0.5f),
                        (int)MathF.Round(feetY + (tilePx * 0.03f) - drawH),
                        (int)MathF.Round(drawW),
                        (int)MathF.Round(drawH));
                    sb.Draw(tex, dst, src, tint, 0f, Vector2.Zero, fx, 0f);

                    // Barra de vida nítida estilo Tibia acima do monstro/chefe (sempre visível para chefes multi-tile ou feridos!)
                    if ((m.Hp < m.MaxHp || fp >= 2) && m.MaxHp > 0)
                    {
                        var barW = (int)(Math.Clamp(fpWidth * 0.72f, tilePx * 0.68f, tilePx * 2.2f));
                        var bx = (int)(fpCenterX - barW * 0.5f);
                        var by = (int)(dst.Y + (fp >= 2 ? 4 : 0));
                        var ratio = Math.Clamp(m.Hp / (float)m.MaxHp, 0f, 1f);
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx - 1, by - 1, barW + 2, 7), new Color(10, 10, 14, 235));
                        var hpCol = ratio > 0.5f ? new Color(64, 214, 88) : (ratio > 0.25f ? new Color(248, 198, 56) : new Color(238, 56, 56));
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by, Math.Max(1, (int)(barW * ratio)), 5), hpCol);
                    }
                }
            }

            // 2d. NPCs detalhados 4-direcionais caminhando pela cidade e arredores!
            if (npcsByRow.TryGetValue(my, out var rowNpcs))
            {
                foreach (var npc in rowNpcs)
                {
                    var (rx, ry, facing, walkFrame) = GetEntityDrawTransform($"npc:{npc.Id}", npc.X, npc.Y, idleEntityFrame);
                    var tileLeft = WorldToScreenX(rx);
                    var tileBottom = WorldToScreenY(ry + 1);
                    if (tileLeft < -tilePx || tileLeft > pixelWidth + tilePx) continue;

                    var cx = tileLeft + tilePx * 0.5f;
                    var drawW = tilePx * 1.30f;
                    var drawH = drawW;

                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle((int)(cx - tilePx * 0.40f), (int)(tileBottom - tilePx * 0.30f), (int)(tilePx * 0.80f), (int)(tilePx * 0.30f)),
                        Color.White);

                    var resolvedNpcRole = TibiaCreatureAtlas.ResolveNpcRole(npc);
                    var (npcTex, npcSrc, npcFx) = _gfx.Creatures.GetNpcDirectionalSprite(resolvedNpcRole, facing, walkFrame);
                    var dst = new Rectangle((int)MathF.Round(cx - drawW * 0.5f), (int)MathF.Round(tileBottom - drawH - tilePx * 0.04f), (int)MathF.Round(drawW), (int)MathF.Round(drawH));
                    sb.Draw(npcTex, dst, npcSrc, Color.White, 0f, Vector2.Zero, npcFx, 0f);
                }
            }

            // 2e. Jogadores 4-direcionais (herói local travado no centro exato da câmera + demais jogadores!)
            if (playersByRow.TryGetValue(my, out var rowPlayers))
            {
                foreach (var pl in rowPlayers)
                {
                    var (rx, ry, facing, walkFrame) = GetEntityDrawTransform($"pl:{pl.Id}", pl.X, pl.Y, idleEntityFrame);
                    var tileLeft = WorldToScreenX(rx);
                    var tileBottom = WorldToScreenY(ry + 1);
                    if (tileLeft < -tilePx || tileLeft > pixelWidth + tilePx) continue;

                    var isSelf = pl.Id == world.Self.Id;
                    var outfit = TibiaCreatureAtlas.PickHeroOutfit(pl.SpecializedClassName);
                    var cx = tileLeft + tilePx * 0.5f;
                    var drawW = tilePx * 1.32f;
                    var drawH = drawW;

                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle((int)(cx - tilePx * 0.42f), (int)(tileBottom - tilePx * 0.30f), (int)(tilePx * 0.84f), (int)(tilePx * 0.31f)),
                        Color.White);

                    if (isSelf)
                    {
                        lightSources.Add((cx, tileBottom - tilePx * 0.45f, new Color(255, 236, 172, 52), tilePx * 2.1f));
                    }

                    if (pl.VisualSignature is { MaxEquippedRarity: >= ItemRarity.Lendario } raritySig)
                    {
                        var auraCol = raritySig.MaxEquippedRarity >= ItemRarity.Mitico
                            ? new Color(255, 78, 128, 96)
                            : new Color(255, 214, 72, 84);
                        lightSources.Add((cx, tileBottom - tilePx * 0.45f, auraCol, tilePx * 1.45f));
                    }

                    var (heroTex, heroSrc, heroFx) = pl.VisualSignature is not null
                        ? _gfx.Paperdoll.GetPaperdollSprite(pl.VisualSignature, facing, walkFrame)
                        : _gfx.Creatures.GetHeroDirectionalSprite(outfit, facing, walkFrame);
                    var dst = new Rectangle((int)MathF.Round(cx - drawW * 0.5f), (int)MathF.Round(tileBottom - drawH - tilePx * 0.05f), (int)MathF.Round(drawW), (int)MathF.Round(drawH));
                    sb.Draw(heroTex, dst, heroSrc, Color.White, 0f, Vector2.Zero, heroFx, 0f);

                    // Barra de vida clássica do Tibia sobre jogadores feridos
                    if (pl.Hp < pl.MaxHp && pl.MaxHp > 0)
                    {
                        var barW = (int)(tilePx * 0.76f);
                        var bx = (int)(cx - barW * 0.5f);
                        var by = dst.Y - 4;
                        var ratio = Math.Clamp(pl.Hp / (float)pl.MaxHp, 0f, 1f);
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx - 1, by - 1, barW + 2, 6), new Color(10, 10, 14, 235));
                        var hpCol = ratio > 0.5f ? new Color(64, 214, 88) : (ratio > 0.25f ? new Color(248, 198, 56) : new Color(238, 56, 56));
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by, Math.Max(1, (int)(barW * ratio)), 4), hpCol);
                    }
                }
            }

            // 2f. Farol de Evento Mundial
            if (world.ActiveEvent is not null && world.ActiveEvent.CenterY == my)
            {
                var ex = WorldToScreenX(world.ActiveEvent.CenterX);
                if (ex >= -tilePx && ex <= pixelWidth + tilePx)
                {
                    var dst = new Rectangle((int)ex, (int)(rowBottomY - tilePx * 1.75f), (int)MathF.Ceiling(tilePx), (int)MathF.Ceiling(tilePx * 1.75f));
                    sb.Draw(_gfx.Terrain.PropsTexture, dst, _gfx.Terrain.GetPropSourceRect(TibiaTerrainAtlas.PropKind.EventBeacon, propFrame), Color.White);
                    lightSources.Add((dst.Center.X, dst.Bottom - tilePx * 0.5f, new Color(255, 192, 92, 120), tilePx * 3.0f));
                }
            }
        }

        // ===================== PASSO 2b: TELHADOS DINÂMICOS OBLÍQUOS ESTILO TIBIA (SOMEM AO ENTRAR NA CASA!) =====================
        if (world.CurrentZ == 0)
        {
            DrawDynamicTibiaHouseRoofs(sb, grid, groundGrid, gridW, gridH, minMx, minMy, world, tilePx, pixelWidth, pixelHeight, WorldToScreenX, WorldToScreenY);
        }

        // ===================== PASSO 3: CICLO DIA/NOITE, ILUMINAÇÃO DINÂMICA TIBIA & CLIMA 60 FPS =====================
        // Escuridão ambiente SUAVE (Noite / Entardecer / Amanhecer / Subsolo Z < 0) sem lavar ou saturar demais as cores!
        var isDark = false;
        if (world.CurrentZ < 0)
        {
            var depthAlpha = world.ClearSubsoilVignette
                ? (world.CurrentZ <= -3 ? 16 : 10)
                : (world.CurrentZ <= -3 ? 44 : (world.CurrentZ == -2 ? 30 : 18));
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(8, 10, 24, depthAlpha));
            isDark = true;
        }
        else
        {
            var ambientTint = world.TimePhase switch
            {
                WorldTimePhase.Dawn => new Color(255, 196, 132, 10),
                WorldTimePhase.Dusk => new Color(210, 118, 76, 14),
                WorldTimePhase.Night => new Color(12, 20, 48, 42),
                _ => Color.Transparent
            };
            if (ambientTint.A > 0)
            {
                sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pixelWidth, pixelHeight), ambientTint);
                isDark = world.TimePhase is WorldTimePhase.Night or WorldTimePhase.Dusk;
            }
        }

        // Halos luminosos quentes (fogueiras, forjas, cristais, lava, waystones, lanterna do herói) cortam a escuridão!
        var lightBoost = isDark ? 1.48f : 1.0f;
        var radiusBoost = isDark ? 1.32f : 1.0f;
        foreach (var (lx, ly, tint, radius) in lightSources)
        {
            var r = (int)(radius * radiusBoost);
            var boostedCol = new Color(tint.R, tint.G, tint.B, (byte)Math.Clamp((int)(tint.A * lightBoost), 0, 255));
            sb.Draw(_gfx.Terrain.LightHaloTexture, new Rectangle((int)(lx - r), (int)(ly - r), r * 2, r * 2), boostedCol);
        }

        // Clima Dinâmico 60 FPS (Chuva, Tempestade com relâmpagos sutis, Nevasca, Névoa, Cinzas)
        DrawWeatherOverlay(sb, pixelWidth, pixelHeight, world.Weather);

        // Partículas vivas em coordenadas do mundo (brasas de fogueiras/forjas, faíscas de baús, gotículas de fontes, runas, passos!)
        foreach (var sp in _sparkles)
        {
            var sx = (int)MathF.Round(WorldToScreenX(sp.Wx));
            var sy = (int)MathF.Round(WorldToScreenY(sp.Wy + sp.OffsetY));
            if (sx < -8 || sx > pixelWidth + 8 || sy < -8 || sy > pixelHeight + 8)
                continue;
            var alpha = 1f - Math.Clamp(sp.Life / MathF.Max(0.05f, sp.MaxLife), 0f, 1f);
            var sz = Math.Max(2, (int)MathF.Round(sp.Size * (0.55f + alpha * 0.55f)));
            var col = new Color(sp.Color.R, sp.Color.G, sp.Color.B, (int)(235 * alpha));
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(sx, sy, sz, sz), col);
        }

        var pColor = GetBiomeParticleColor(world.CurrentBiome);
        foreach (var p in _particles)
        {
            var px = (int)(p.X * pixelWidth);
            var py = (int)(p.Y * pixelHeight);
            var pulse = 0.55f + (MathF.Sin((float)_elapsed * 3.5f + p.Phase) * 0.45f);
            var col = new Color(pColor.R, pColor.G, pColor.B, (byte)Math.Clamp((int)(pColor.A * pulse), 0, 255));
            var sz = (int)p.Size;
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(px, py, sz, sz), col);
        }

        // ===================== PASSO 4: NOMES COMPACTOS GPU 60 FPS ESTILO TIBIA (NUNCA DESAPARECEM!) =====================
        DrawEntityNameplates(sb, world, pixelWidth, pixelHeight, tilePx, WorldToScreenX, WorldToScreenY);
    }

    private void DrawEntityNameplates(
        SpriteBatch sb,
        WorldSnapshotMessage world,
        int pixelWidth,
        int pixelHeight,
        float tilePx,
        Func<float, float> worldToScreenX,
        Func<float, float> worldToScreenY)
    {
        var font = _gfx.MiniFont;
        const int fontScale = 2; // 10×14 px nítido com contorno preto (menor e muito mais limpo que a fonte do console!)
        var lineH = font.LineHeight(fontScale);
        var placed = new List<Rectangle>(32);

        void DrawNameGuaranteed(string label, float centerX, float anchorTopY, Color color)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            var w = font.MeasureWidth(label, fontScale);
            var lx = Math.Clamp((int)MathF.Round(centerX - w * 0.5f), 4, Math.Max(4, pixelWidth - w - 4));
            var ly = Math.Clamp((int)MathF.Round(anchorTopY - lineH), 4, Math.Max(4, pixelHeight - lineH - 4));

            // Se houver sobreposição com outro nome, empilha verticalmente — JAMAIS oculta ou apaga o nome!
            var rect = new Rectangle(lx - 2, ly - 1, w + 4, lineH + 2);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                var hits = false;
                for (var i = 0; i < placed.Count; i++)
                {
                    if (placed[i].Intersects(rect))
                    {
                        hits = true;
                        break;
                    }
                }
                if (!hits) break;

                if (ly - (lineH + 1) >= 4)
                    ly -= (lineH + 1);
                else
                    ly = Math.Min(pixelHeight - lineH - 4, ly + lineH + 1);
                rect = new Rectangle(lx - 2, ly - 1, w + 4, lineH + 2);
            }

            placed.Add(rect);
            font.DrawOutlined(sb, label, lx, ly, color, fontScale);
        }

        // 1. Jogadores (prioridade máxima: herói local sempre perfeitamente legível!)
        foreach (var pl in world.Players)
        {
            var (rx, ry, _, _) = GetEntityDrawTransform($"pl:{pl.Id}", pl.X, pl.Y, 0);
            var cx = worldToScreenX(rx) + tilePx * 0.5f;
            var bottomY = worldToScreenY(ry + 1);
            if (cx < -tilePx || cx > pixelWidth + tilePx || bottomY < -tilePx || bottomY > pixelHeight + tilePx * 2f)
                continue;

            var topY = bottomY - (tilePx * 1.32f) - (pl.Hp < pl.MaxHp ? 10f : 3f);
            var tagPre = !string.IsNullOrWhiteSpace(pl.GuildTag) ? $"[{pl.GuildTag}] " : "";
            var label = $"{tagPre}{pl.Name}";
            if (label.Length > 24) label = label[..24];
            var col = pl.Id == world.Self.Id ? new Color(102, 255, 118) : new Color(138, 226, 255);
            DrawNameGuaranteed(label, cx, topY, col);
        }

        // 2. NPCs
        if (world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
            {
                var (rx, ry, _, _) = GetEntityDrawTransform($"npc:{npc.Id}", npc.X, npc.Y, 0);
                var cx = worldToScreenX(rx) + tilePx * 0.5f;
                var bottomY = worldToScreenY(ry + 1);
                if (cx < -tilePx || cx > pixelWidth + tilePx || bottomY < -tilePx || bottomY > pixelHeight + tilePx * 2f)
                    continue;

                var topY = bottomY - (tilePx * 1.30f) - 3f;
                var nLabel = npc.Name.Split(',')[0].Trim();
                if (nLabel.Length > 22) nLabel = nLabel[..22];
                DrawNameGuaranteed(nLabel, cx, topY, new Color(118, 240, 255));
            }
        }

        // 3. Monstros & Chefes visíveis (sem [2x2], sempre visíveis sem desaparecer!)
        var selfLevel = Math.Max(1, world.Self.Level);
        foreach (var m in world.Monsters)
        {
            if (m.InBattleId is not null || m.Hp <= 0) continue;
            var (rx, ry, _, _) = GetEntityDrawTransform($"mon:{m.Id}", m.X, m.Y, 0);
            var fpW = m.EffectiveFootprintW;
            var fpH = m.EffectiveFootprintH;
            var (bMinX, bMinY, bMaxX, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, fpW, fpH);
            var fpLeft = worldToScreenX(rx + bMinX);
            var fpTop = worldToScreenY(ry + bMinY);
            var fpWidth = (bMaxX - bMinX + 1) * tilePx;
            var fpHeight = (bMaxY - bMinY + 1) * tilePx;
            var cx = fpLeft + fpWidth * 0.5f;
            var fpBottomY = fpTop + fpHeight;

            if (fpLeft + fpWidth < 0 || fpLeft > pixelWidth || fpBottomY < 0 || fpTop > pixelHeight)
                continue;

            var drawH = fpH == 1 ? tilePx * 1.26f : tilePx * (fpH * 1.06f);
            var hasHpBar = m.Hp < m.MaxHp || Math.Max(fpW, fpH) >= 2;
            var topY = fpBottomY - drawH - (hasHpBar ? 10f : 3f);

            var shortName = m.Name.Length > 20 ? m.Name[..20] : m.Name;
            var label = $"{shortName} Nv.{m.Level}";
            var levelDiff = m.Level - selfLevel;
            var fg = levelDiff >= 5
                ? new Color(255, 86, 86)
                : (levelDiff >= 2
                    ? new Color(255, 206, 92)
                    : (!m.IsAggressive ? new Color(122, 246, 144) : new Color(244, 248, 252)));
            DrawNameGuaranteed(label, cx, topY, fg);
        }
    }

    private void DrawWeatherOverlay(SpriteBatch sb, int pw, int ph, WorldWeatherKind weather)
    {
        if (weather == WorldWeatherKind.Clear)
            return;

        var white = _gfx.Terrain.WhitePixelTexture;
        var t = (float)_elapsed;

        switch (weather)
        {
            case WorldWeatherKind.Rain:
            case WorldWeatherKind.Storm:
            {
                var count = weather == WorldWeatherKind.Storm ? 64 : 38;
                var speed = weather == WorldWeatherKind.Storm ? 420f : 290f;
                var dropCol = weather == WorldWeatherKind.Storm ? new Color(176, 212, 255, 102) : new Color(156, 204, 248, 78);
                for (var i = 0; i < count; i++)
                {
                    var sx = ((i * 97.3f - t * (speed * 0.28f)) % pw + pw) % pw;
                    var sy = ((i * 53.7f + t * speed) % ph + ph) % ph;
                    var len = 6 + (i % 3);
                    sb.Draw(white, new Rectangle((int)sx, (int)sy, 2, len), dropCol);
                }

                // Relâmpago sutil periódico durante Tempestade
                if (weather == WorldWeatherKind.Storm)
                {
                    var flashWave = MathF.Sin(t * 0.7f) * MathF.Sin(t * 5.3f);
                    if (flashWave > 0.965f)
                        sb.Draw(white, new Rectangle(0, 0, pw, ph), new Color(220, 236, 255, 56));
                }
                break;
            }

            case WorldWeatherKind.Blizzard:
            {
                sb.Draw(white, new Rectangle(0, 0, pw, ph), new Color(210, 232, 255, 10));
                for (var i = 0; i < 64; i++)
                {
                    var sx = ((i * 83.1f - t * 140f + MathF.Sin(t * 2f + i) * 14f) % pw + pw) % pw;
                    var sy = ((i * 61.9f + t * 115f) % ph + ph) % ph;
                    var sz = (i % 3) + 2;
                    sb.Draw(white, new Rectangle((int)sx, (int)sy, sz, sz), new Color(240, 248, 255, 155));
                }
                break;
            }

            case WorldWeatherKind.Fog:
            {
                // Névoa orgânica com nuvens radiais suaves (sem faixas retangulares nem listras horizontais!)
                sb.Draw(white, new Rectangle(0, 0, pw, ph), new Color(176, 194, 210, 12));
                var halo = _gfx.Terrain.LightHaloTexture;
                for (var c = 0; c < 6; c++)
                {
                    var rw = Math.Max(220, (int)(pw * (0.36f + (c % 3) * 0.10f)));
                    var rh = Math.Max(160, (int)(ph * (0.34f + (c % 2) * 0.12f)));
                    var cx = ((c * 247.3f + t * (14f + c * 3.5f)) % (pw + rw)) - (rw * 0.5f);
                    var cy = ((c * 179.7f + MathF.Sin(t * 0.35f + c * 1.4f) * 36f) % ph + ph) % ph;
                    sb.Draw(halo, new Rectangle((int)(cx - rw * 0.5f), (int)(cy - rh * 0.5f), rw, rh), new Color(196, 212, 226, 20));
                }
                break;
            }

            case WorldWeatherKind.Ashfall:
            {
                sb.Draw(white, new Rectangle(0, 0, pw, ph), new Color(56, 28, 18, 12));
                for (var i = 0; i < 48; i++)
                {
                    var sx = ((i * 71.9f + t * 38f) % pw + pw) % pw;
                    var sy = ((i * 49.3f + t * 52f) % ph + ph) % ph;
                    var isEmber = (i % 4) == 0;
                    var col = isEmber ? new Color(255, 140, 48, 185) : new Color(165, 152, 146, 130);
                    sb.Draw(white, new Rectangle((int)sx, (int)sy, isEmber ? 3 : 2, isEmber ? 3 : 2), col);
                }
                break;
            }
        }
    }

    private void TrackEntityMotion(string key, int x, int y, int z, float dt, bool isSelf)
    {
        if (!_motion.TryGetValue(key, out var st))
        {
            _motion[key] = new EntityMotionState
            {
                RenderX = x,
                RenderY = y,
                LastTargetX = x,
                LastTargetY = y,
                LastZ = z,
                LastSeenTime = _elapsed
            };
            return;
        }

        st.LastSeenTime = _elapsed;
        if (st.LastZ != z || Math.Abs(x - st.LastTargetX) > 4 || Math.Abs(y - st.LastTargetY) > 4)
        {
            st.RenderX = x;
            st.RenderY = y;
            st.LastTargetX = x;
            st.LastTargetY = y;
            st.LastZ = z;
            st.MoveBlendTimer = 0f;
            st.IsDiagonalStep = false;
            return;
        }

        if (x != st.LastTargetX || y != st.LastTargetY)
        {
            var mdx = x - st.LastTargetX;
            var mdy = y - st.LastTargetY;
            if (Math.Abs(mdx) >= Math.Abs(mdy))
                st.Facing = mdx < 0 ? FacingDirection.West : FacingDirection.East;
            else
                st.Facing = mdy < 0 ? FacingDirection.North : FacingDirection.South;
            st.IsDiagonalStep = mdx != 0 && mdy != 0;
            st.LastTargetX = x;
            st.LastTargetY = y;
            var isCreature = key.StartsWith("mon:", StringComparison.Ordinal) || key.StartsWith("npc:", StringComparison.Ordinal);
            st.MoveBlendTimer = isSelf
                ? (st.IsDiagonalStep ? 0.36f : 0.20f)
                : (isCreature ? (st.IsDiagonalStep ? 0.56f : 0.38f) : 0.22f);
            if (isSelf && _sparkles.Count < 140)
            {
                _sparkles.Add(new WorldSparkle
                {
                    Wx = st.RenderX + 0.5f,
                    Wy = st.RenderY + 0.85f,
                    OffsetY = 0f,
                    Vx = -mdx * 0.35f,
                    Vy = -0.35f,
                    Life = 0f,
                    MaxLife = 0.28f,
                    Size = 2.5f,
                    Color = new Color(214, 204, 184)
                });
            }
        }

        var dx = x - st.RenderX;
        var dy = y - st.RenderY;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        var isMonOrNpc = key.StartsWith("mon:", StringComparison.Ordinal) || key.StartsWith("npc:", StringComparison.Ordinal);
        if (dist > 0.004f)
        {
            // Passo normal (dist=1) leva 1/baseSpeed; passo diagonal (dist=√2) leva o DOBRO; monstros deslizam suavemente exibindo a passada!
            var baseSpeed = isSelf ? 7.4f : (isMonOrNpc ? 4.4f : 6.8f);
            var speed = dist > 1.65f
                ? dist * 9.5f
                : (st.IsDiagonalStep ? baseSpeed * 0.70710678f : baseSpeed);
            var step = MathF.Min(dist, speed * dt);
            st.RenderX += (dx / dist) * step;
            st.RenderY += (dy / dist) * step;
            st.WalkCycle += dt * (st.IsDiagonalStep ? 9.5f : (isMonOrNpc ? 13.5f : 12.5f));
        }
        else
        {
            st.RenderX = x;
            st.RenderY = y;
            st.IsDiagonalStep = false;
            if (st.MoveBlendTimer > 0.01f)
                st.WalkCycle += dt * (isMonOrNpc ? 11.5f : 10.0f);
        }

        if (st.MoveBlendTimer > 0f)
            st.MoveBlendTimer = MathF.Max(0f, st.MoveBlendTimer - dt);
    }

    private (float Rx, float Ry, FacingDirection Facing, int Frame) GetEntityDrawTransform(string key, int targetX, int targetY, int idleSeed)
    {
        if (_motion.TryGetValue(key, out var st))
        {
            var isWalking = st.MoveBlendTimer > 0.01f || MathF.Abs(st.RenderX - targetX) > 0.03f || MathF.Abs(st.RenderY - targetY) > 0.03f;
            var frame = isWalking ? ((int)st.WalkCycle & 3) : 0;
            return (st.RenderX, st.RenderY, st.Facing, frame);
        }
        return (targetX, targetY, FacingDirection.South, 0);
    }

    private static (TibiaTerrainAtlas.PropKind Kind, SpriteEffects Effects) PickDoorPropAndFlip(
        TileType[,] grid,
        int gx,
        int gy,
        int gridW,
        int gridH)
    {
        static bool IsWall(TileType t) =>
            t is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade;

        static bool IsWoodWall(TileType t) =>
            t is TileType.WoodWall or TileType.Palisade;

        static bool IsIndoorFloor(TileType t) =>
            t is TileType.HouseFloor or TileType.DungeonFloor or TileType.CaveFloor or TileType.RuinsFloor;

        var n = gy > 0 ? grid[gx, gy - 1] : TileType.VoidAir;
        var s = gy + 1 < gridH ? grid[gx, gy + 1] : TileType.VoidAir;
        var w = gx > 0 ? grid[gx - 1, gy] : TileType.VoidAir;
        var e = gx + 1 < gridW ? grid[gx + 1, gy] : TileType.VoidAir;

        var hasVertWall = IsWall(n) || IsWall(s);
        var hasHorizWall = IsWall(w) || IsWall(e);

        // Parede vertical (Norte-Sul) => porta em perfil lateral (passagem Oeste <-> Leste)
        if (hasVertWall && !hasHorizWall)
        {
            var isWood = IsWoodWall(n) || IsWoodWall(s);
            var prop = isWood ? TibiaTerrainAtlas.PropKind.DoorVerticalWood : TibiaTerrainAtlas.PropKind.DoorVertical;
            // Se o interior está à direita (Leste) e o exterior à esquerda (Oeste), espelha a porta para abrir para Oeste!
            var flipWest = IsIndoorFloor(e) && !IsIndoorFloor(w);
            return (prop, flipWest ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        // Parede horizontal (Oeste-Leste) => porta frontal (passagem Norte <-> Sul)
        var horizWood = IsWoodWall(w) || IsWoodWall(e);
        var horizProp = horizWood ? TibiaTerrainAtlas.PropKind.DoorWood : TibiaTerrainAtlas.PropKind.Door;
        // Se for porta na parede Norte (interior ao Sul), espelha a posição da maçaneta para variar naturalmente
        var flipNorth = IsIndoorFloor(s) && !IsIndoorFloor(n);
        return (horizProp, flipNorth ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
    }

    private static TileType ResolveUnderlyingGroundForProp(
        TileType[,] grid,
        int gx,
        int gy,
        int gridW,
        int gridH,
        TileType propTile,
        BiomeType tileBiome)
    {
        // Infere o piso real logo abaixo do objeto/overlay a partir dos pisos caminháveis adjacentes em raio 2
        // (resolve inclusive objetos encostados em cantos, árvores em parques/bosques, escadas e armadilhas!)
        var counts = new Dictionary<TileType, int>();

        static bool IsFertileFloraSoil(TileType t) => t is
            TileType.Grass or TileType.CherryGround or TileType.JungleFloor or
            TileType.SavannaGrass or TileType.Swamp or TileType.MushroomFloor;

        static bool IsNaturalTreeSoil(TileType t) =>
            IsFertileFloraSoil(t) || t is
            TileType.Sand or TileType.Snow or TileType.GraveyardSoil or
            TileType.AshGround or TileType.AbyssGround;

        void SampleNeighbor(int nx, int ny, int weight)
        {
            if (nx < 0 || nx >= gridW || ny < 0 || ny >= gridH)
                return;
            var nt = grid[nx, ny];
            if (TibiaTerrainAtlas.HasOverhangingProp(nt) || TibiaTerrainAtlas.HasTransparentGroundOverlay(nt))
                return;
            if (nt is TileType.Water or TileType.DeepWater or TileType.Lava or TileType.VoidAir or TileType.MineRail)
                return;

            // Estradas não se amostram como piso subjacente de si mesmas
            if (propTile == TileType.Road && nt == TileType.Road)
                return;

            // Flores só crescem em solo fértil natural (NUNCA sobre pedra/laje/madeira/estrada!)
            if (propTile == TileType.FlowerBed && !IsFertileFloraSoil(nt))
                return;

            // Árvores só crescem em solo natural (NUNCA sobre lajes de pedra ou tábuas!)
            if (propTile == TileType.Tree && !IsNaturalTreeSoil(nt))
                return;

            counts[nt] = counts.TryGetValue(nt, out var c) ? c + weight : weight;
        }

        // Anel 1: vizinhos cardinais (peso 6) e diagonais (peso 3)
        SampleNeighbor(gx - 1, gy, 6);
        SampleNeighbor(gx + 1, gy, 6);
        SampleNeighbor(gx, gy - 1, 6);
        SampleNeighbor(gx, gy + 1, 6);
        SampleNeighbor(gx - 1, gy - 1, 3);
        SampleNeighbor(gx + 1, gy - 1, 3);
        SampleNeighbor(gx - 1, gy + 1, 3);
        SampleNeighbor(gx + 1, gy + 1, 3);

        // Anel 2 (caso o objeto esteja no canto de uma sala ou cercado por outros objetos/árvores!)
        if (counts.Count == 0)
        {
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    if (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1) continue;
                    SampleNeighbor(gx + dx, gy + dy, 1);
                }
            }
        }

        if (counts.Count > 0)
        {
            // Objetos/overlays internos priorizam o piso do cômodo (HouseFloor/DungeonFloor/CaveFloor/RuinsFloor) quando adjacentes!
            if (propTile is TileType.Campfire or TileType.Door or TileType.TreasureChest or TileType.Monument or TileType.Altar or TileType.StairsUp or TileType.StairsDown or TileType.TrapTile &&
                counts.TryGetValue(TileType.HouseFloor, out var houseScore) && houseScore >= 3)
            {
                return TileType.HouseFloor;
            }

            var bestTile = TileType.Grass;
            var bestScore = -1;
            foreach (var kv in counts)
            {
                if (kv.Value > bestScore)
                {
                    bestScore = kv.Value;
                    bestTile = kv.Key;
                }
            }
            return bestTile;
        }

        return TibiaTerrainAtlas.GetUnderlyingGroundForProp(propTile, tileBiome);
    }

    private static int ComputeWallMask(TileType[,] grid, int gx, int gy, int w, int h, TileType self)
    {
        var mask = 0;
        if (gy > 0 && TibiaTerrainAtlas.DoWallsConnect(self, grid[gx, gy - 1])) mask |= TibiaTerrainAtlas.MaskN;
        if (gx + 1 < w && TibiaTerrainAtlas.DoWallsConnect(self, grid[gx + 1, gy])) mask |= TibiaTerrainAtlas.MaskE;
        if (gy + 1 < h && TibiaTerrainAtlas.DoWallsConnect(self, grid[gx, gy + 1])) mask |= TibiaTerrainAtlas.MaskS;
        if (gx > 0 && TibiaTerrainAtlas.DoWallsConnect(self, grid[gx - 1, gy])) mask |= TibiaTerrainAtlas.MaskW;
        return mask;
    }

    private static int ComputeGroundMask(TileType[,] grid, int gx, int gy, int w, int h, TileType self)
    {
        var mask = 0;
        if (gy > 0 && TibiaTerrainAtlas.DoGroundsConnect(self, grid[gx, gy - 1])) mask |= TibiaTerrainAtlas.MaskN;
        if (gx + 1 < w && TibiaTerrainAtlas.DoGroundsConnect(self, grid[gx + 1, gy])) mask |= TibiaTerrainAtlas.MaskE;
        if (gy + 1 < h && TibiaTerrainAtlas.DoGroundsConnect(self, grid[gx, gy + 1])) mask |= TibiaTerrainAtlas.MaskS;
        if (gx > 0 && TibiaTerrainAtlas.DoGroundsConnect(self, grid[gx - 1, gy])) mask |= TibiaTerrainAtlas.MaskW;
        return mask;
    }

    private static BiomeType InferBiomeFromTileOrFallback(TileType tile, BiomeType fallback) => tile switch
    {
        TileType.CherryGround => BiomeType.CherryBlossom,
        TileType.Swamp => BiomeType.Swamp,
        TileType.MushroomFloor => BiomeType.MushroomGrove,
        TileType.Snow => BiomeType.Tundra,
        TileType.Sand => BiomeType.Desert,
        TileType.SavannaGrass => BiomeType.Savanna,
        TileType.JungleFloor => BiomeType.Jungle,
        TileType.GraveyardSoil => BiomeType.CursedGraveyard,
        TileType.AshGround or TileType.Lava => BiomeType.Volcano,
        TileType.AbyssGround => BiomeType.CorruptedAbyss,
        TileType.TownFloor or TileType.HouseFloor => BiomeType.Town,
        _ => fallback
    };

    private static Color GetBiomeParticleColor(BiomeType biome) => biome switch
    {
        BiomeType.CherryBlossom => new Color(255, 184, 218, 210),
        BiomeType.Tundra or BiomeType.FrozenPeaks => new Color(240, 250, 255, 220),
        BiomeType.Volcano or BiomeType.Ashlands => new Color(255, 134, 46, 220),
        BiomeType.Desert or BiomeType.Savanna => new Color(246, 216, 138, 150),
        BiomeType.Swamp or BiomeType.Jungle or BiomeType.Forest => new Color(214, 255, 118, 195),
        BiomeType.MushroomGrove or BiomeType.ArcaneRuins or BiomeType.CorruptedAbyss => new Color(216, 128, 255, 200),
        BiomeType.CrystalCavern => new Color(132, 246, 255, 210),
        BiomeType.CursedGraveyard => new Color(176, 168, 214, 175),
        _ => new Color(255, 248, 196, 165)
    };

    private int UpdateAndGetDoorAnimFrame(WorldSnapshotMessage world, int mx, int my)
    {
        var key = (mx, my, world.CurrentZ);
        if (!_doorStates.TryGetValue(key, out var st))
            _doorStates[key] = st = new DoorAnimState();
        st.LastSeenTime = _elapsed;

        var someoneNear = false;
        foreach (var pl in world.Players)
        {
            if (Math.Abs(pl.X - mx) <= 1 && Math.Abs(pl.Y - my) <= 1)
            {
                someoneNear = true;
                break;
            }
        }
        if (!someoneNear && world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
            {
                if (Math.Abs(npc.X - mx) <= 1 && Math.Abs(npc.Y - my) <= 1)
                {
                    someoneNear = true;
                    break;
                }
            }
        }

        if (someoneNear != st.TargetOpen)
        {
            st.TargetOpen = someoneNear;
            var nearSelf = Math.Abs(world.Self.X - mx) <= 6 && Math.Abs(world.Self.Y - my) <= 6;
            if (nearSelf)
                OnDoorToggled?.Invoke(someoneNear);
        }

        return Math.Clamp((int)MathF.Round(st.OpenProgress * 3f), 0, 3);
    }

    private int UpdateAndGetChestAnimFrame(WorldSnapshotMessage world, int mx, int my, int propFrame)
    {
        var key = (mx, my, world.CurrentZ);
        if (!_chestStates.TryGetValue(key, out var st))
            _chestStates[key] = st = new ChestAnimState();
        st.LastSeenTime = _elapsed;

        // Ao encostar em um baú de tesouro, abre suavemente com brilho dourado e som!
        if (!st.Opened && Math.Abs(world.Self.X - mx) <= 1 && Math.Abs(world.Self.Y - my) <= 1)
        {
            TriggerChestOpen(mx, my, world.CurrentZ);
        }

        if (!st.Opened)
            return 0;

        if (st.OpenProgress < 0.99f)
            return Math.Clamp((int)MathF.Round(st.OpenProgress * 2f), 1, 2);

        // Totalmente aberto: alterna suavemente brilho 2 <-> 3
        return (propFrame & 1) == 0 ? 2 : 3;
    }

    /// <summary>
    /// Povoa o mundo com objetos vivos determinísticos do OTSP (vasos, plantas, flores, cactos,
    /// cogumelos, arbustos, barris, caixotes, bancos, mesas, estantes, postes de luz, teias, pedras)
    /// respeitando sempre passagens, portas, escadas e coerência arquitetônica!
    /// </summary>
    private static bool TryPickAmbientDecor(
        TileType[,] grid,
        int gx,
        int gy,
        int gridW,
        int gridH,
        int mx,
        int my,
        int z,
        out TibiaTerrainAtlas.DecorKind kind,
        out bool flipX,
        out float offsetX)
    {
        var originX = mx - gx;
        var originY = my - gy;
        TileType Sample(int tx, int ty)
        {
            var lx = tx - originX;
            var ly = ty - originY;
            if (lx < 0 || lx >= gridW || ly < 0 || ly >= gridH)
                return TileType.VoidAir;
            return grid[lx, ly];
        }

        if (WorldDecorCatalog.TryPickDecor(Sample, mx, my, z, out var coreKind, out flipX, out offsetX))
        {
            kind = (TibiaTerrainAtlas.DecorKind)(byte)coreKind;
            return true;
        }

        kind = default;
        return false;
    }

    /// <summary>
    /// Desenha telhados inclinados oblíquos 45° estilo Tibia sobre casas fechadas no térreo (Z == 0):
    /// - Casas em que o jogador NÃO está dentro ficam cobertas por telhas (Terracotta/SlateBlue/Thatch)
    ///   com cumeeira Norte, beiral Sul com caibros e face lateral Leste 45°;
    /// - Assim que o jogador entra na casa (pisa em HouseFloor ou atravessa a porta dela), o telhado
    ///   daquela construção específica desvanece suavemente revelando todo o interior!
    /// </summary>
    private void DrawDynamicTibiaHouseRoofs(
        SpriteBatch sb,
        TileType[,] grid,
        TileType[,] groundGrid,
        int gridW,
        int gridH,
        int minMx,
        int minMy,
        WorldSnapshotMessage world,
        float tilePx,
        int pixelWidth,
        int pixelHeight,
        Func<float, float> worldToScreenX,
        Func<float, float> worldToScreenY)
    {
        var compId = new int[gridW, gridH];
        var nextComp = 1;
        var queue = new Queue<(int Gx, int Gy)>();
        var selfGx = world.Self.X - minMx;
        var selfGy = world.Self.Y - minMy;

        static bool IsHouseWall(TileType t) => t is TileType.StoneWall or TileType.WoodWall or TileType.Palisade or TileType.Door;

        // 1. Identifica componentes conexos de interior (HouseFloor) na tela visível
        var buildings = new List<(int Id, List<(int Gx, int Gy)> Cells, int MinWx, int MinWy, bool PlayerInside, int WoodWalls, int StoneWalls, int WallSides)>();

        for (var gy = 1; gy < gridH - 1; gy++)
        {
            for (var gx = 1; gx < gridW - 1; gx++)
            {
                if (compId[gx, gy] != 0 || groundGrid[gx, gy] != TileType.HouseFloor)
                    continue;

                var id = nextComp++;
                var cells = new List<(int Gx, int Gy)>(32);
                var minWx = int.MaxValue;
                var minWy = int.MaxValue;
                var woodWalls = 0;
                var stoneWalls = 0;
                var hasWallN = false;
                var hasWallS = false;
                var hasWallW = false;
                var hasWallE = false;
                var playerInside = false;

                compId[gx, gy] = id;
                queue.Enqueue((gx, gy));

                while (queue.Count > 0)
                {
                    var (cx, cy) = queue.Dequeue();
                    cells.Add((cx, cy));
                    var wx = minMx + cx;
                    var wy = minMy + cy;
                    if (wx < minWx) minWx = wx;
                    if (wy < minWy) minWy = wy;

                    if (cx == selfGx && cy == selfGy)
                        playerInside = true;

                    // Checa os 4 vizinhos cardinais
                    var dirs = (ReadOnlySpan<(int Dx, int Dy)>)[(0, -1), (0, 1), (-1, 0), (1, 0)];
                    for (var d = 0; d < 4; d++)
                    {
                        var nx = cx + dirs[d].Dx;
                        var ny = cy + dirs[d].Dy;
                        if (nx < 0 || nx >= gridW || ny < 0 || ny >= gridH)
                            continue;

                        var nt = grid[nx, ny];
                        if (nt == TileType.Door && nx == selfGx && ny == selfGy)
                            playerInside = true;

                        if (IsHouseWall(nt))
                        {
                            if (d == 0) hasWallN = true;
                            else if (d == 1) hasWallS = true;
                            else if (d == 2) hasWallW = true;
                            else hasWallE = true;

                            if (nt == TileType.WoodWall || nt == TileType.Palisade) woodWalls++;
                            else if (nt == TileType.StoneWall) stoneWalls++;
                        }
                        else if (compId[nx, ny] == 0 && groundGrid[nx, ny] == TileType.HouseFloor)
                        {
                            compId[nx, ny] = id;
                            queue.Enqueue((nx, ny));
                        }
                    }
                }

                var wallSides = (hasWallN ? 1 : 0) + (hasWallS ? 1 : 0) + (hasWallW ? 1 : 0) + (hasWallE ? 1 : 0);
                // Exige pelo menos 3 tiles internos e muros em 2+ lados para evitar telhado em varandas/decks abertos
                if (cells.Count >= 3 && wallSides >= 2)
                {
                    buildings.Add((id, cells, minWx, minWy, playerInside, woodWalls, stoneWalls, wallSides));
                }
            }
        }

        if (buildings.Count == 0)
            return;

        // 2. Renderiza cada telhado oblíquo 45° com fade suave ao entrar/sair
        var isAstralZone = world.ZoneName.Contains("Astral", StringComparison.OrdinalIgnoreCase);
        var obliqueShiftX = -tilePx * 0.16f;
        var obliqueShiftY = -tilePx * 0.56f;

        foreach (var b in buildings)
        {
            var key = (b.MinWx, b.MinWy);
            var targetAlpha = b.PlayerInside ? 0f : 1f;
            if (!_roofAlphaByBuilding.TryGetValue(key, out var curAlpha))
                curAlpha = targetAlpha;

            // Fade suave 60 FPS (~0.14s) igual transição de telhado do Tibia!
            if (curAlpha < targetAlpha) curAlpha = MathF.Min(targetAlpha, curAlpha + 0.14f);
            else if (curAlpha > targetAlpha) curAlpha = MathF.Max(targetAlpha, curAlpha - 0.16f);
            _roofAlphaByBuilding[key] = curAlpha;

            if (curAlpha <= 0.02f)
                continue;

            var style = isAstralZone
                ? TibiaTerrainAtlas.RoofStyle.SlateBlue
                : (b.WoodWalls > b.StoneWalls * 1.4f
                    ? TibiaTerrainAtlas.RoofStyle.Thatch
                    : TibiaTerrainAtlas.RoofStyle.Terracotta);

            var roofTint = new Color((byte)255, (byte)255, (byte)255, (byte)(curAlpha * 255f));
            var shadowCol = new Color((byte)10, (byte)12, (byte)20, (byte)(curAlpha * 74f));

            // Primeiro sombra projetada do telhado, depois telhas em ordem Y
            foreach (var (gx, gy) in b.Cells)
            {
                var mx = minMx + gx;
                var my = minMy + gy;
                var rx = (int)MathF.Floor(worldToScreenX(mx) + obliqueShiftX);
                var ry = (int)MathF.Floor(worldToScreenY(my) + obliqueShiftY);
                var rw = (int)MathF.Ceiling(tilePx) + 1;
                var rh = (int)MathF.Ceiling(tilePx) + 1;
                if (rx + rw < -tilePx || rx > pixelWidth + tilePx || ry + rh < -tilePx || ry > pixelHeight + tilePx)
                    continue;

                var hasRoofN = gy > 0 && compId[gx, gy - 1] == b.Id;
                var hasRoofS = gy + 1 < gridH && compId[gx, gy + 1] == b.Id;
                var hasRoofE = gx + 1 < gridW && compId[gx + 1, gy] == b.Id;

                // Sombra suave sob o beiral Sul e lateral Leste do telhado
                if (!hasRoofS)
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(rx, ry + rh - 2, rw, Math.Max(4, (int)(tilePx * 0.14f))), shadowCol);
                if (!hasRoofE)
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(rx + rw - 2, ry + 3, Math.Max(4, (int)(tilePx * 0.14f)), rh), shadowCol);

                var piece = !hasRoofN
                    ? TibiaTerrainAtlas.RoofPiece.NorthRidge
                    : (!hasRoofS
                        ? TibiaTerrainAtlas.RoofPiece.SouthEave
                        : (!hasRoofE ? TibiaTerrainAtlas.RoofPiece.EastSide : TibiaTerrainAtlas.RoofPiece.Body));

                var dst = new Rectangle(rx, ry, rw, rh);
                sb.Draw(_gfx.Terrain.RoofsTexture, dst, _gfx.Terrain.GetRoofSourceRect(style, piece), roofTint);

                // Se for quina NE ou SE (borda Leste + Norte/Sul simultâneos), sobrepõe também o sombreado Leste 45°
                if (!hasRoofE && piece is TibiaTerrainAtlas.RoofPiece.NorthRidge or TibiaTerrainAtlas.RoofPiece.SouthEave)
                {
                    var eastClipW = Math.Max(4, rw / 4);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(dst.Right - eastClipW, dst.Y, eastClipW, dst.Height), new Color((byte)14, (byte)12, (byte)22, (byte)(curAlpha * 78f)));
                }
            }
        }

        // Mantém dicionário compacto sem crescer indefinidamente ao explorar o mundo infinito
        if (_roofAlphaByBuilding.Count > 96)
            _roofAlphaByBuilding.Clear();
    }

    /// <summary>
    /// Renderiza o andar imediatamente abaixo (Z - 1) em perspectiva diagonal estilo Tibia (+1 tile X, +1 tile Y)
    /// quando o jogador está em um andar elevado (Z > 0: torres, muralhas, platôs, 2º andar de tavernas).
    /// </summary>
    private void DrawTibiaBelowFloorCascade(
        SpriteBatch sb,
        string[] belowRows,
        int minMx,
        int maxMx,
        int minMy,
        int maxMy,
        float tilePx,
        int pixelWidth,
        int pixelHeight,
        int waterFrame,
        BiomeType fallbackBiome,
        Func<float, float> worldToScreenX,
        Func<float, float> worldToScreenY)
    {
        // Escurecimento frio sutil de profundidade para destacar visualmente que o piso está 1 andar abaixo!
        var depthTint = new Color(168, 174, 194, 255);
        var propDepthTint = new Color(156, 164, 186, 255);

        // Passo A: pisos do andar inferior deslocados em (+1, +1) tile igual ao Tibia
        for (var my = minMy - 1; my <= maxMy; my++)
        {
            var ly = my - _originY;
            if (ly < 0 || ly >= belowRows.Length) continue;
            var rowStr = belowRows[ly];
            var dstY = (int)MathF.Floor(worldToScreenY(my + 1));
            var dstH = (int)MathF.Floor(worldToScreenY(my + 2)) - dstY;
            if (dstY + dstH < 0 || dstY > pixelHeight) continue;

            for (var mx = minMx - 1; mx <= maxMx; mx++)
            {
                var lx = mx - _originX;
                if (lx < 0 || lx >= rowStr.Length) continue;
                var raw = TileGlyphs.FromChar(rowStr[lx]);
                if (raw == TileType.VoidAir) continue;

                var dstX = (int)MathF.Floor(worldToScreenX(mx + 1));
                var dstW = (int)MathF.Floor(worldToScreenX(mx + 2)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth) continue;

                var ground = TibiaTerrainAtlas.HasOverhangingProp(raw) || TibiaTerrainAtlas.HasTransparentGroundOverlay(raw)
                    ? (raw is TileType.Tree ? TileType.Grass : TileType.TownFloor)
                    : raw;
                var isFluid = ground is TileType.Water or TileType.DeepWater or TileType.Lava;
                var variant = isFluid ? waterFrame : ((mx & 1) | ((my & 1) << 1));
                var dst = new Rectangle(dstX, dstY, dstW, dstH);
                sb.Draw(_gfx.Terrain.GroundTexture, dst, _gfx.Terrain.GetGroundSourceRect(ground, variant), depthTint);
            }
        }

        // Passo B: props principais (árvores, fontes, muros, montanhas) do andar inferior para dar vida ao panorama abaixo!
        for (var my = minMy - 1; my <= maxMy; my++)
        {
            var ly = my - _originY;
            if (ly < 0 || ly >= belowRows.Length) continue;
            var rowStr = belowRows[ly];
            var rowBottomY = worldToScreenY(my + 2);
            if (rowBottomY < -tilePx || rowBottomY - tilePx * 2.5f > pixelHeight) continue;

            for (var mx = minMx - 1; mx <= maxMx; mx++)
            {
                var lx = mx - _originX;
                if (lx < 0 || lx >= rowStr.Length) continue;
                var raw = TileGlyphs.FromChar(rowStr[lx]);
                if (!TibiaTerrainAtlas.HasOverhangingProp(raw)) continue;

                var drawW = raw == TileType.Tree ? tilePx * 1.85f : (raw == TileType.Fountain ? tilePx * 2.1f : tilePx);
                var drawH = drawW * 1.5f;
                var left = worldToScreenX(mx + 1) + (tilePx - drawW) * 0.5f;
                if (left + drawW < -tilePx || left > pixelWidth + tilePx) continue;

                var dst = new Rectangle((int)MathF.Round(left), (int)MathF.Round(rowBottomY - drawH), (int)MathF.Ceiling(drawW), (int)MathF.Ceiling(drawH));
                var pk = TibiaTerrainAtlas.PickPropForTile(raw, fallbackBiome);
                sb.Draw(_gfx.Terrain.PropsTexture, dst, _gfx.Terrain.GetPropSourceRect(pk, 0), propDepthTint);
            }
        }
    }

    /// <summary>
    /// Camada de "Mapping" estilo Tibia (PASSO 1d):
    /// - Rachaduras sutis em lajes de pedra, masmorras, estradas e ruínas;
    /// - Tufos finos de grama e pedrinhas em campos naturais;
    /// - Tapetes medievais vermelhos/azuis no centro de interiores de casas (HouseFloor);
    /// - Sombra de borda de precipício/muralha quando em andares elevados (Z > 0) sobre o andar inferior.
    /// </summary>
    private void DrawTibiaGroundMappingDetails(
        SpriteBatch sb,
        TileType[,] grid,
        TileType[,] groundGrid,
        int gridW,
        int gridH,
        int minMx,
        int minMy,
        WorldSnapshotMessage world,
        float tilePx,
        int pixelWidth,
        int pixelHeight,
        bool showBelowFloor,
        Func<float, float> worldToScreenX,
        Func<float, float> worldToScreenY)
    {
        var isAstralZone = world.ZoneName.Contains("Astral", StringComparison.OrdinalIgnoreCase);

        for (var gy = 1; gy < gridH - 1; gy++)
        {
            var my = minMy + gy;
            var dstY = (int)MathF.Floor(worldToScreenY(my));
            var dstH = (int)MathF.Floor(worldToScreenY(my + 1)) - dstY;
            if (dstY + dstH < 0 || dstY > pixelHeight) continue;

            for (var gx = 1; gx < gridW - 1; gx++)
            {
                var mx = minMx + gx;
                var raw = grid[gx, gy];
                var ground = groundGrid[gx, gy];
                if (raw == TileType.VoidAir)
                    continue;

                var dstX = (int)MathF.Floor(worldToScreenX(mx));
                var dstW = (int)MathF.Floor(worldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth) continue;

                var dst = new Rectangle(dstX, dstY, dstW, dstH);

                // Sombra profunda de borda de sacada/muralha sobre o andar abaixo (Z > 0)!
                if (showBelowFloor)
                {
                    if (grid[gx, gy + 1] == TileType.VoidAir)
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(dst.X, dst.Bottom, dst.Width, Math.Max(6, (int)(tilePx * 0.24f))), new Color(8, 10, 18, 118));
                    if (grid[gx + 1, gy] == TileType.VoidAir)
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(dst.Right, dst.Y + 2, Math.Max(6, (int)(tilePx * 0.22f)), dst.Height), new Color(8, 10, 18, 104));
                }

                if (TibiaTerrainAtlas.HasOverhangingProp(raw) || TibiaTerrainAtlas.HasTransparentGroundOverlay(raw))
                    continue;

                var h = TibiaPixelCanvas.PixelHash(mx, my, 3691) % 100;
                var variant = TibiaPixelCanvas.PixelHash(mx, my, 821) & 3;

                if (ground is TileType.TownFloor or TileType.DungeonFloor or TileType.RuinsFloor or TileType.CaveFloor or TileType.Road)
                {
                    if (h < 15)
                        sb.Draw(_gfx.Terrain.WallArchTexture, dst, _gfx.Terrain.GetWallArchSourceRect(TibiaTerrainAtlas.WallArchKind.StoneCrack, variant), Color.White);
                }
                else if (ground is TileType.Grass or TileType.SavannaGrass or TileType.JungleFloor)
                {
                    if (h < 22)
                        sb.Draw(_gfx.Terrain.WallArchTexture, dst, _gfx.Terrain.GetWallArchSourceRect(TibiaTerrainAtlas.WallArchKind.GrassTuft, variant), Color.White);
                }
                else if (ground == TileType.HouseFloor)
                {
                    // Tapete medieval central em interiores amplos (onde os 4 vizinhos cardinais também são HouseFloor!)
                    if (grid[gx - 1, gy] == TileType.HouseFloor &&
                        grid[gx + 1, gy] == TileType.HouseFloor &&
                        grid[gx, gy - 1] == TileType.HouseFloor &&
                        grid[gx, gy + 1] == TileType.HouseFloor &&
                        ((mx + my * 2) % 7 == 0))
                    {
                        var rugKind = isAstralZone ? TibiaTerrainAtlas.WallArchKind.IndoorRugBlue : TibiaTerrainAtlas.WallArchKind.IndoorRugRed;
                        sb.Draw(_gfx.Terrain.WallArchTexture, dst, _gfx.Terrain.GetWallArchSourceRect(rugKind, 0), Color.White);
                    }
                }
            }
        }
    }

    private void DrawRectOutline(SpriteBatch sb, Rectangle r, Color col, int t)
    {
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, t, r.Height), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
    }
}
