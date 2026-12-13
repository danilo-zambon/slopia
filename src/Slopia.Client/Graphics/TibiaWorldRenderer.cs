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

    private readonly TibiaGraphicsEngine _gfx;
    private readonly Dictionary<string, EntityMotionState> _motion = new(StringComparer.Ordinal);
    private readonly List<AmbientParticle> _particles = [];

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

        if (_motion.Count > 240)
        {
            var stale = _motion.Where(kv => _elapsed - kv.Value.LastSeenTime > 8.0).Select(kv => kv.Key).ToList();
            foreach (var k in stale) _motion.Remove(k);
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
        var idleEntityFrame = (int)(_elapsed * 4.2);
        var lightSources = new List<(float Px, float Py, Color Tint, float Radius)>(32);
        var groundGrid = new TileType[gridW, gridH];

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

                var dstX = (int)MathF.Floor(WorldToScreenX(mx));
                var dstW = (int)MathF.Floor(WorldToScreenX(mx + 1)) - dstX;
                if (dstX + dstW < 0 || dstX > pixelWidth || dstY + dstH < 0 || dstY > pixelHeight)
                    continue;

                var dst = new Rectangle(dstX, dstY, dstW, dstH);

                if (TibiaTerrainAtlas.TryGetConnectedGroundKind(groundTile, out var connGroundKind))
                {
                    // Para estradas com cantos arredondados e trilhos transparentes, desenha o piso real ao redor por baixo!
                    if (connGroundKind is TibiaTerrainAtlas.ConnectedGroundKind.Road or TibiaTerrainAtlas.ConnectedGroundKind.MineRail)
                    {
                        var underTile = ResolveUnderlyingGroundForProp(grid, gx, gy, gridW, gridH, groundTile, tileBiome);
                        var underVar = TibiaPixelCanvas.PixelHash(mx, my, 17) & 3;
                        sb.Draw(_gfx.Terrain.GroundTexture, dst, _gfx.Terrain.GetGroundSourceRect(underTile, underVar), Color.White);
                    }
                    var gMask = ComputeGroundMask(grid, gx, gy, gridW, gridH, groundTile);
                    var src = _gfx.Terrain.GetConnectedGroundSourceRect(connGroundKind, gMask);
                    sb.Draw(_gfx.Terrain.ConnectedGroundTexture, dst, src, Color.White);
                }
                else
                {
                    // Água, Lava e Pântano usam frame sincronizado (zero xadrez/divisória entre tiles vizinhos!)
                    var isFluid = groundTile is TileType.Water or TileType.DeepWater or TileType.Lava;
                    var isAnimatedGround = isFluid || groundTile is TileType.Swamp or TileType.Dock;
                    var variant = isFluid
                        ? waterFrame
                        : (isAnimatedGround ? (waterFrame + ((mx + my) & 1)) : (TibiaPixelCanvas.PixelHash(mx, my, 17) & 3));

                    var src = _gfx.Terrain.GetGroundSourceRect(groundTile, variant);
                    sb.Draw(_gfx.Terrain.GroundTexture, dst, src, Color.White);

                    // Overlays transparentes (FlowerBed, TrapTile, StairsUp, StairsDown) assentam sobre o piso real!
                    if (isTransparentOverlay)
                    {
                        var ovFrame = tile == TileType.FlowerBed ? (waterFrame + ((mx + my) & 3)) : 0;
                        sb.Draw(_gfx.Terrain.GroundTexture, dst, _gfx.Terrain.GetGroundSourceRect(tile, ovFrame), Color.White);
                    }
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
                foreach (var ov in neighborOverlayTypes)
                {
                    var hasN = n == ov;
                    var hasE = e == ov;
                    var hasS = s == ov;
                    var hasW = w == ov;

                    void DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece piece)
                    {
                        if (_gfx.Terrain.TryGetTransitionSourceRect(ov, piece, out var src))
                            sb.Draw(_gfx.Terrain.TerrainTransitionsTexture, dst, src, Color.White);
                    }

                    if (hasN) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeN);
                    if (hasE) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeE);
                    if (hasS) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeS);
                    if (hasW) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.EdgeW);

                    // Quinas externas arredondadas (quando 2 lados adjacentes são do outro ambiente!)
                    if (hasN && hasW) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNW);
                    if (hasN && hasE) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterNE);
                    if (hasS && hasW) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSW);
                    if (hasS && hasE) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.OuterSE);

                    // Quinas internas diagonais suaves (quando apenas o diagonal muda)
                    if (!hasN && !hasW && nw == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNW);
                    if (!hasN && !hasE && ne == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerNE);
                    if (!hasS && !hasW && sw == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSW);
                    if (!hasS && !hasE && se == ov) DrawPiece(TibiaTerrainAtlas.TerrainTransitionPiece.InnerSE);
                }
            }
        }

        // Retículo suave no tile (ou footprint multi-tile!) sob o ponteiro do mouse
        if (_hasHover)
        {
            var hoveredLarge = world.Monsters.FirstOrDefault(m =>
                m.InBattleId is null && m.Hp > 0 && m.TileFootprint > 1 &&
                WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.TileFootprint, _hoverWx, _hoverWy));

            if (hoveredLarge is not null)
            {
                var (rx, ry, _, _) = GetEntityDrawTransform($"mon:{hoveredLarge.Id}", hoveredLarge.X, hoveredLarge.Y, 0);
                var (bMinX, bMinY, bMaxX, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, hoveredLarge.TileFootprint);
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
            var (_, _, _, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, m.TileFootprint);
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
                    var gLeft = WorldToScreenX(mx - 1);
                    var gDrawW = tilePx * 2.0f;
                    var gDrawH = tilePx * 3.0f;
                    if (gLeft + gDrawW >= -tilePx && gLeft <= pixelWidth + tilePx && rowBottomY >= -tilePx && rowBottomY - gDrawH <= pixelHeight + tilePx)
                    {
                        var shRect = new Rectangle((int)(gLeft + tilePx * 0.10f), (int)(rowBottomY - tilePx * 0.65f), (int)(gDrawW * 0.90f), (int)(tilePx * 0.65f));
                        sb.Draw(_gfx.Terrain.ShadowEllipseTexture, shRect, Color.White);
                        var gf = (propFrame + ((mx + my) & 3)) & 3;
                        var gSrc = _gfx.Terrain.GetGiantPropSourceRect(giantKind, gf);
                        var gDst = new Rectangle((int)MathF.Round(gLeft), (int)MathF.Round(rowBottomY - gDrawH), (int)MathF.Ceiling(gDrawW), (int)MathF.Ceiling(gDrawH));
                        sb.Draw(_gfx.Terrain.GiantPropsTexture, gDst, gSrc, Color.White);
                        if (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantVolcanicMountain)
                            lightSources.Add((gLeft + gDrawW * 0.5f, rowBottomY - gDrawH * 0.78f, new Color(255, 118, 34, 110), tilePx * 2.8f));
                        else if (giantKind == TibiaTerrainAtlas.GiantPropKind.GiantTreeMushroom)
                            lightSources.Add((gLeft + gDrawW * 0.5f, rowBottomY - gDrawH * 0.58f, new Color(156, 244, 232, 85), tilePx * 2.4f));
                    }
                    continue;
                }

                if (giantClaimed[gx, gy] || !TibiaTerrainAtlas.HasOverhangingProp(tile))
                    continue;

                var baseLeft = WorldToScreenX(mx);
                var drawW = tilePx;
                var drawH = tilePx * 1.5f;
                if (baseLeft + drawW < -tilePx || baseLeft > pixelWidth + tilePx || rowBottomY < -tilePx || rowBottomY - drawH > pixelHeight + tilePx)
                    continue;

                var dst = new Rectangle(
                    (int)MathF.Round(baseLeft),
                    (int)MathF.Round(rowBottomY - drawH),
                    (int)MathF.Ceiling(drawW),
                    (int)MathF.Ceiling(drawH));

                if (TibiaTerrainAtlas.TryGetConnectedWallKind(tile, out var wallKind))
                {
                    var wMask = ComputeWallMask(grid, gx, gy, gridW, gridH, tile);
                    var wSrc = _gfx.Terrain.GetConnectedWallSourceRect(wallKind, wMask);
                    sb.Draw(_gfx.Terrain.ConnectedWallsTexture, dst, wSrc, Color.White);
                }
                else if (tile == TileType.Door)
                {
                    var (doorProp, doorEffects) = PickDoorPropAndFlip(grid, gx, gy, gridW, gridH);
                    var src = _gfx.Terrain.GetPropSourceRect(doorProp, 0);
                    sb.Draw(_gfx.Terrain.PropsTexture, dst, src, Color.White, 0f, Vector2.Zero, doorEffects, 0f);
                }
                else
                {
                    var propKind = TibiaTerrainAtlas.PickPropForTile(tile, tileBiome);
                    var pf = (propFrame + ((mx * 3 + my) & 3)) & 3;
                    var src = _gfx.Terrain.GetPropSourceRect(propKind, pf);

                    if (tile is TileType.Tree or TileType.Fountain or TileType.Waystone or TileType.Monument or TileType.TreasureChest or TileType.Crystal or TileType.Altar or TileType.Forge)
                    {
                        var shRect = new Rectangle((int)(baseLeft + tilePx * 0.06f), (int)(rowBottomY - tilePx * 0.40f), (int)(tilePx * 0.88f), (int)(tilePx * 0.42f));
                        sb.Draw(_gfx.Terrain.ShadowEllipseTexture, shRect, Color.White);
                    }

                    sb.Draw(_gfx.Terrain.PropsTexture, dst, src, Color.White);
                }

                if (tile is TileType.Campfire or TileType.Forge)
                {
                    var flicker = 1f + MathF.Sin((float)_elapsed * 14f + mx) * 0.09f;
                    lightSources.Add((baseLeft + tilePx * 0.5f, rowBottomY - tilePx * 0.55f, new Color(255, 168, 62, tile == TileType.Forge ? 135 : 125), tilePx * 2.8f * flicker));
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
                    var fp = Math.Max(1, m.TileFootprint);
                    var (bMinX, bMinY, bMaxX, bMaxY) = WorldMonsterFootprint.GetBounds(0, 0, fp);

                    var fpLeft = WorldToScreenX(rx + bMinX);
                    var fpTop = WorldToScreenY(ry + bMinY);
                    var fpWidth = (bMaxX - bMinX + 1) * tilePx;
                    var fpHeight = (bMaxY - bMinY + 1) * tilePx;
                    var fpCenterX = fpLeft + fpWidth * 0.5f;
                    var fpBottomY = fpTop + fpHeight;

                    if (fpLeft + fpWidth < -tilePx || fpLeft > pixelWidth + tilePx || fpBottomY < -tilePx || fpTop > pixelHeight + tilePx)
                        continue;

                    var drawW = fp == 1 ? tilePx * 1.16f : (fp == 2 ? tilePx * 2.08f : tilePx * 3.04f);
                    var drawH = drawW;

                    if (fp >= 2)
                    {
                        var auraTint = fp >= 3 ? new Color(216, 62, 255, 58) : new Color(255, 92, 68, 44);
                        var auraRect = new Rectangle((int)(fpLeft + 4), (int)(fpTop + 4), (int)(fpWidth - 8), (int)(fpHeight - 8));
                        DrawRectOutline(sb, auraRect, auraTint, 2);
                        if (fp >= 3)
                            lightSources.Add((fpCenterX, fpBottomY - fpHeight * 0.45f, new Color(212, 64, 255, 96), tilePx * 3.4f));
                    }

                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle(
                            (int)(fpCenterX - fpWidth * 0.44f),
                            (int)(fpBottomY - fpHeight * 0.30f),
                            (int)(fpWidth * 0.88f),
                            (int)(fpHeight * 0.32f)),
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
                        (int)MathF.Round(fpBottomY - drawH - (tilePx * 0.04f)),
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
                    var drawW = tilePx * 1.14f;
                    var drawH = drawW;

                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle((int)(cx - tilePx * 0.36f), (int)(tileBottom - tilePx * 0.30f), (int)(tilePx * 0.72f), (int)(tilePx * 0.30f)),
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
                    var drawW = tilePx * 1.16f;
                    var drawH = drawW;

                    sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                        new Rectangle((int)(cx - tilePx * 0.38f), (int)(tileBottom - tilePx * 0.30f), (int)(tilePx * 0.76f), (int)(tilePx * 0.30f)),
                        Color.White);

                    if (isSelf)
                    {
                        lightSources.Add((cx, tileBottom - tilePx * 0.45f, new Color(255, 236, 172, 52), tilePx * 2.1f));
                    }

                    var (heroTex, heroSrc, heroFx) = _gfx.Creatures.GetHeroDirectionalSprite(outfit, facing, walkFrame);
                    var dst = new Rectangle((int)MathF.Round(cx - drawW * 0.5f), (int)MathF.Round(tileBottom - drawH - tilePx * 0.05f), (int)MathF.Round(drawW), (int)MathF.Round(drawH));
                    sb.Draw(heroTex, dst, heroSrc, Color.White, 0f, Vector2.Zero, heroFx, 0f);

                    // Barra de vida clássica do Tibia sobre jogadores feridos
                    if (pl.Hp < pl.MaxHp && pl.MaxHp > 0)
                    {
                        var barW = (int)(tilePx * 0.66f);
                        var bx = (int)(cx - barW * 0.5f);
                        var by = dst.Y - 2;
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

        // ===================== PASSO 3: ILUMINAÇÃO DINÂMICA & PARTÍCULAS AMBIENTES 60 FPS =====================
        foreach (var (lx, ly, tint, radius) in lightSources)
        {
            var r = (int)radius;
            sb.Draw(_gfx.Terrain.LightHaloTexture, new Rectangle((int)(lx - r), (int)(ly - r), r * 2, r * 2), tint);
        }

        if (world.CurrentZ < 0)
        {
            var depthAlpha = world.CurrentZ <= -3 ? 62 : (world.CurrentZ == -2 ? 44 : 24);
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(8, 10, 24, depthAlpha));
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
            st.MoveBlendTimer = st.IsDiagonalStep ? 0.36f : 0.20f;
        }

        var dx = x - st.RenderX;
        var dy = y - st.RenderY;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist > 0.004f)
        {
            // Passo normal (dist=1) leva 1/baseSpeed; passo diagonal (dist=√2) leva exatamente o DOBRO (2/baseSpeed -> speed = baseSpeed * √2/2)!
            var baseSpeed = isSelf ? 7.4f : 6.8f;
            var speed = dist > 1.65f
                ? dist * 9.5f
                : (st.IsDiagonalStep ? baseSpeed * 0.70710678f : baseSpeed);
            var step = MathF.Min(dist, speed * dt);
            st.RenderX += (dx / dist) * step;
            st.RenderY += (dy / dist) * step;
            st.WalkCycle += dt * (st.IsDiagonalStep ? 9.0f : 12.5f);
        }
        else
        {
            st.RenderX = x;
            st.RenderY = y;
            st.IsDiagonalStep = false;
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

    private void DrawRectOutline(SpriteBatch sb, Rectangle r, Color col, int t)
    {
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, t, r.Height), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
    }
}
