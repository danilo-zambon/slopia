using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador GPU 60 FPS do Minimapa ao vivo no HUD e do Mapa do Mundo Interativo ([Tab])
/// com Névoa de Guerra (Fog of War) por andar vertical Z (-3..+2), zoom/pan, ícones de Cidades/Hunts/Waystones/Morte
/// e marcador de destino/rota clicável.
/// </summary>
public sealed class TibiaMinimapRenderer
{
    private readonly TibiaGraphicsEngine _gfx;
    private WorldSnapshotMessage? _world;
    private WorldMapStateMessage? _worldMap;
    private float _animTime;

    // Zoom ao vivo do Minimapa no HUD direito (+ / - estilo Tibia)
    private int _hudRadiusTiles = 20;

    // Câmera do Mapa do Mundo [Tab]
    private float _mapZoom = 1.0f;
    private float _targetZoom = 1.0f;
    private Vector2 _mapPan = Vector2.Zero;
    private Vector2 _targetPan = Vector2.Zero;
    private int _lastMapPxW = 1;
    private int _lastMapPxH = 1;

    public (int X, int Y, int Z)? MarkedDestination { get; set; }
    public WorldMapPoiDto? HoveredPoi { get; private set; }
    public float WorldMapZoom => _mapZoom;

    public TibiaMinimapRenderer(TibiaGraphicsEngine gfx)
    {
        _gfx = gfx;
    }

    public void Update(double deltaSeconds, WorldSnapshotMessage? world, WorldMapStateMessage? worldMap)
    {
        _world = world;
        _worldMap = worldMap;
        var dt = (float)Math.Clamp(deltaSeconds, 0.001, 0.05);
        _animTime += dt;
        var lerp = 1f - MathF.Exp(-dt * 12f);
        _mapZoom += (_targetZoom - _mapZoom) * lerp;
        _mapPan += (_targetPan - _mapPan) * lerp;
    }

    public void AdjustHudZoom(int deltaRadius) => _hudRadiusTiles = Math.Clamp(_hudRadiusTiles + deltaRadius, 10, 26);
    public void AdjustZoom(float delta) => _targetZoom = Math.Clamp(_targetZoom + delta, 0.40f, 3.0f);
    public void PanByPixels(float dx, float dy) => _targetPan += new Vector2(dx, dy);
    public void Recenter() { _targetZoom = 1.0f; _targetPan = Vector2.Zero; }

    public (int WorldX, int WorldY) ScreenPixelToWorldCoord(int localPxX, int localPxY)
    {
        var selfX = _world?.Self.X ?? 0;
        var selfY = _world?.Self.Y ?? 0;
        var centerPx = new Vector2(_lastMapPxW * 0.5f, _lastMapPxH * 0.5f) + _mapPan;
        var pxPerTile = 1.6f * _mapZoom;
        var wx = selfX + (int)MathF.Round((localPxX - centerPx.X) / Math.Max(0.2f, pxPerTile));
        var wy = selfY + (int)MathF.Round((localPxY - centerPx.Y) / Math.Max(0.2f, pxPerTile));
        return (wx, wy);
    }

    public WorldMapPoiDto? PickPoiAtPixel(int localPxX, int localPxY)
    {
        if (_worldMap is null || _world is null)
        {
            HoveredPoi = null;
            return null;
        }

        WorldMapPoiDto? best = null;
        var bestD2 = float.MaxValue;
        foreach (var poi in _worldMap.Pois)
        {
            var pos = WorldCoordToMapPixel(poi.X, poi.Y, _lastMapPxW, _lastMapPxH);
            var dx = localPxX - pos.X;
            var dy = localPxY - pos.Y;
            var d2 = dx * dx + dy * dy;
            if (d2 <= 144f && d2 < bestD2)
            {
                bestD2 = d2;
                best = poi;
            }
        }
        HoveredPoi = best;
        return best;
    }

    /// <summary>
    /// Minimapa ao vivo 60 FPS integrado ao HUD direito (terreno real, estradas, água, muros,
    /// posição própria, aliados de Party, NPCs, monstros próximos, Waystones e seta de rota marcada).
    /// </summary>
    public void DrawHudMinimap(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        var white = _gfx.Terrain.WhitePixelTexture;
        sb.Draw(white, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(10, 14, 22));

        if (_world is null || _world.ViewportTileRows is not { Length: > 0 } rows)
        {
            DrawBorder(sb, white, pixelWidth, pixelHeight, new Color(64, 110, 140));
            return;
        }

        var selfX = _world.Self.X;
        var selfY = _world.Self.Y;
        var radiusTiles = _hudRadiusTiles;
        var span = radiusTiles * 2 + 1;
        var tileW = Math.Max(1f, (float)pixelWidth / span);
        var tileH = Math.Max(1f, (float)pixelHeight / span);

        for (var dy = -radiusTiles; dy <= radiusTiles; dy++)
        {
            var wy = selfY + dy;
            var ly = wy - _world.ViewportOriginY;
            if (ly < 0 || ly >= rows.Length) continue;
            var row = rows[ly];

            for (var dx = -radiusTiles; dx <= radiusTiles; dx++)
            {
                var wx = selfX + dx;
                var lx = wx - _world.ViewportOriginX;
                if (lx < 0 || lx >= row.Length) continue;
                var tile = TileGlyphs.FromChar(row[lx]);
                var col = GetMinimapTileColor(tile);
                var px = (int)((dx + radiusTiles) * tileW);
                var py = (int)((dy + radiusTiles) * tileH);
                sb.Draw(white, new Rectangle(px, py, (int)MathF.Ceiling(tileW), (int)MathF.Ceiling(tileH)), col);
            }
        }

        Vector2 ToHudPx(int wx, int wy) => new(
            (wx - selfX + radiusTiles + 0.5f) * tileW,
            (wy - selfY + radiusTiles + 0.5f) * tileH);

        // Waystones no andar Z atual
        if (_world.DiscoveredWaystones is not null)
        {
            foreach (var ws in _world.DiscoveredWaystones)
            {
                if (ws.Z != _world.CurrentZ) continue;
                if (Math.Abs(ws.X - selfX) > radiusTiles || Math.Abs(ws.Y - selfY) > radiusTiles) continue;
                var p = ToHudPx(ws.X, ws.Y);
                sb.Draw(white, new Rectangle((int)p.X - 2, (int)p.Y - 2, 5, 5), new Color(90, 235, 255));
            }
        }

        // Monstros próximos
        foreach (var m in _world.Monsters)
        {
            if (m.InBattleId is not null || m.Hp <= 0) continue;
            if (Math.Abs(m.X - selfX) > radiusTiles || Math.Abs(m.Y - selfY) > radiusTiles) continue;
            var p = ToHudPx(m.X, m.Y);
            var mCol = m.TileFootprint >= 2 ? new Color(255, 64, 180) : (m.IsAggressive ? new Color(255, 76, 76) : new Color(255, 196, 86));
            sb.Draw(white, new Rectangle((int)p.X - 1, (int)p.Y - 1, 3, 3), mCol);
        }

        // NPCs
        if (_world.Npcs is not null)
        {
            foreach (var n in _world.Npcs)
            {
                if (Math.Abs(n.X - selfX) > radiusTiles || Math.Abs(n.Y - selfY) > radiusTiles) continue;
                var p = ToHudPx(n.X, n.Y);
                sb.Draw(white, new Rectangle((int)p.X - 1, (int)p.Y - 1, 3, 3), new Color(110, 240, 255));
            }
        }

        // Outros jogadores / Aliados de Party
        foreach (var pl in _world.Players)
        {
            if (pl.Id == _world.Self.Id) continue;
            if (Math.Abs(pl.X - selfX) > radiusTiles || Math.Abs(pl.Y - selfY) > radiusTiles) continue;
            var p = ToHudPx(pl.X, pl.Y);
            var isParty = pl.PartyId is not null && pl.PartyId == _world.Self.PartyId;
            sb.Draw(white, new Rectangle((int)p.X - 2, (int)p.Y - 2, 4, 4), isParty ? new Color(76, 255, 140) : new Color(120, 180, 255));
        }

        // Destino marcado (pino ou seta na borda!)
        if (MarkedDestination is { } dest && dest.Z == _world.CurrentZ)
        {
            var dp = ToHudPx(dest.X, dest.Y);
            dp.X = Math.Clamp(dp.X, 4, pixelWidth - 5);
            dp.Y = Math.Clamp(dp.Y, 4, pixelHeight - 5);
            var pulse = ((int)(_animTime * 6) % 2) == 0;
            sb.Draw(white, new Rectangle((int)dp.X - 3, (int)dp.Y - 3, 6, 6), pulse ? Color.Yellow : new Color(255, 100, 240));
        }

        // Posição do próprio jogador (cruz dourada pulsante no centro)
        var cx = pixelWidth / 2;
        var cy = pixelHeight / 2;
        var selfPulse = ((int)(_animTime * 4) % 2) == 0;
        sb.Draw(white, new Rectangle(cx - 3, cy - 1, 7, 3), selfPulse ? Color.White : Color.Gold);
        sb.Draw(white, new Rectangle(cx - 1, cy - 3, 3, 7), selfPulse ? Color.White : Color.Gold);

        // Bordinha fina e estilosa estilo Tibia (filete escuro externo + aro dourado fino + cantoneiras metálicas)
        DrawBorder(sb, white, pixelWidth, pixelHeight, new Color(20, 18, 16));
        sb.Draw(white, new Rectangle(1, 1, pixelWidth - 2, 1), new Color(214, 178, 92));
        sb.Draw(white, new Rectangle(1, pixelHeight - 2, pixelWidth - 2, 1), new Color(142, 114, 58));
        sb.Draw(white, new Rectangle(1, 1, 1, pixelHeight - 2), new Color(214, 178, 92));
        sb.Draw(white, new Rectangle(pixelWidth - 2, 1, 1, pixelHeight - 2), new Color(142, 114, 58));
        // Cantoneiras finas ornamentadas
        var cornerCol = new Color(246, 218, 128);
        sb.Draw(white, new Rectangle(1, 1, 5, 2), cornerCol);
        sb.Draw(white, new Rectangle(1, 1, 2, 5), cornerCol);
        sb.Draw(white, new Rectangle(pixelWidth - 6, 1, 5, 2), cornerCol);
        sb.Draw(white, new Rectangle(pixelWidth - 3, 1, 2, 5), cornerCol);
        sb.Draw(white, new Rectangle(1, pixelHeight - 3, 5, 2), cornerCol);
        sb.Draw(white, new Rectangle(1, pixelHeight - 6, 2, 5), cornerCol);
        sb.Draw(white, new Rectangle(pixelWidth - 6, pixelHeight - 3, 5, 2), cornerCol);
        sb.Draw(white, new Rectangle(pixelWidth - 3, pixelHeight - 6, 2, 5), cornerCol);
    }

    /// <summary>
    /// Mapa do Mundo Interativo em tela cheia ([Tab]) com Névoa de Guerra, 6 andares Z,
    /// Cidades, Waystones, Hunts descobertas, Masmorras/Raides, Última Morte e Rota Marcada.
    /// </summary>
    public void DrawWorldMap(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        _lastMapPxW = Math.Max(1, pixelWidth);
        _lastMapPxH = Math.Max(1, pixelHeight);

        var white = _gfx.Terrain.WhitePixelTexture;
        var halo = _gfx.Terrain.LightHaloTexture;

        // Névoa de Guerra (fundo escuro profundo sobre setores não explorados)
        sb.Draw(white, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(7, 10, 18));

        if (_world is null || _worldMap is null)
        {
            DrawBorder(sb, white, pixelWidth, pixelHeight, new Color(90, 130, 160));
            return;
        }

        var pxPerTile = 1.6f * _mapZoom;
        var sectorPx = Math.Max(4, (int)MathF.Ceiling(16f * pxPerTile));

        // 1. Setores explorados (revelam o bioma sobre a Névoa de Guerra!)
        foreach (var sec in _worldMap.ExploredSectors)
        {
            var topLeft = WorldCoordToMapPixel(sec.SectorX * 16, sec.SectorY * 16, pixelWidth, pixelHeight);
            var rect = new Rectangle((int)topLeft.X, (int)topLeft.Y, sectorPx + 1, sectorPx + 1);
            if (rect.Right < 0 || rect.Bottom < 0 || rect.X > pixelWidth || rect.Y > pixelHeight)
                continue;

            var col = GetBiomeMapColor(sec.DominantBiome);
            sb.Draw(white, rect, col);
            // Grade suave de setor
            sb.Draw(white, new Rectangle(rect.X, rect.Y, rect.Width, 1), new Color(0, 0, 0, 35));
            sb.Draw(white, new Rectangle(rect.X, rect.Y, 1, rect.Height), new Color(0, 0, 0, 35));
        }

        // 2. Pontos de Interesse (Cidades, Waystones, Hunts, Masmorras, Raides, Última Morte)
        foreach (var poi in _worldMap.Pois)
        {
            var p = WorldCoordToMapPixel(poi.X, poi.Y, pixelWidth, pixelHeight);
            if (p.X < -16 || p.Y < -16 || p.X > pixelWidth + 16 || p.Y > pixelHeight + 16)
                continue;

            var (col, sz) = poi.Kind switch
            {
                "city" => (new Color(255, 224, 96), 10),
                "waystone" => (new Color(80, 240, 255), 8),
                "raid" => (new Color(255, 68, 92), 10),
                "dungeon" => (new Color(210, 110, 255), 8),
                "death" => (new Color(255, 48, 64), 9),
                _ => (new Color(120, 236, 150), 7) // hunt
            };

            var isHovered = HoveredPoi is not null && string.Equals(HoveredPoi.Id, poi.Id, StringComparison.OrdinalIgnoreCase);
            var hr = isHovered ? sz * 3 : sz * 2;
            sb.Draw(halo, new Rectangle((int)p.X - hr, (int)p.Y - hr, hr * 2, hr * 2), new Color(col.R, col.G, col.B, (byte)(isHovered ? 190 : 105)));
            sb.Draw(white, new Rectangle((int)p.X - sz / 2, (int)p.Y - sz / 2, sz, sz), col);
            if (isHovered)
            {
                DrawRectBorder(sb, white, new Rectangle((int)p.X - sz / 2 - 2, (int)p.Y - sz / 2 - 2, sz + 4, sz + 4), Color.White, 2);
            }
        }

        // 3. Rota Marcada pelo jogador (linha tracejada brilhante do herói até o destino!)
        if (MarkedDestination is { } dest && dest.Z == _worldMap.FloorZ)
        {
            var pSelf = WorldCoordToMapPixel(_world.Self.X, _world.Self.Y, pixelWidth, pixelHeight);
            var pDest = WorldCoordToMapPixel(dest.X, dest.Y, pixelWidth, pixelHeight);
            var diff = pDest - pSelf;
            var len = diff.Length();
            if (len > 4f)
            {
                var angle = MathF.Atan2(diff.Y, diff.X);
                sb.Draw(white, pSelf, null, new Color(255, 240, 110, 210), angle, new Vector2(0f, 0.5f), new Vector2(len, 2.2f), SpriteEffects.None, 0f);
            }
            var pulse = 1.0f + 0.25f * MathF.Sin(_animTime * 6f);
            var r = (int)(12 * pulse);
            sb.Draw(halo, new Rectangle((int)pDest.X - r, (int)pDest.Y - r, r * 2, r * 2), new Color(255, 230, 80, 190));
            sb.Draw(white, new Rectangle((int)pDest.X - 4, (int)pDest.Y - 4, 8, 8), Color.Yellow);
        }

        // 4. Posição do Jogador (se estiver no andar visualizado)
        if (_world.CurrentZ == _worldMap.FloorZ)
        {
            var sp = WorldCoordToMapPixel(_world.Self.X, _world.Self.Y, pixelWidth, pixelHeight);
            var pr = 12 + (int)(MathF.Sin(_animTime * 5f) * 3f);
            sb.Draw(halo, new Rectangle((int)sp.X - pr, (int)sp.Y - pr, pr * 2, pr * 2), new Color(255, 255, 255, 160));
            sb.Draw(white, new Rectangle((int)sp.X - 4, (int)sp.Y - 4, 9, 9), Color.White);
            sb.Draw(white, new Rectangle((int)sp.X - 2, (int)sp.Y - 2, 5, 5), Color.Gold);
        }

        DrawBorder(sb, white, pixelWidth, pixelHeight, new Color(110, 178, 210));
    }

    private Vector2 WorldCoordToMapPixel(int wx, int wy, int pw, int ph)
    {
        var selfX = _world?.Self.X ?? 0;
        var selfY = _world?.Self.Y ?? 0;
        var centerPx = new Vector2(pw * 0.5f, ph * 0.5f) + _mapPan;
        var pxPerTile = 1.6f * _mapZoom;
        return new Vector2(centerPx.X + (wx - selfX) * pxPerTile, centerPx.Y + (wy - selfY) * pxPerTile);
    }

    private static Color GetMinimapTileColor(TileType t) => t switch
    {
        TileType.Water => new(42, 118, 198),
        TileType.DeepWater => new(22, 68, 146),
        TileType.Lava => new(236, 92, 34),
        TileType.Road or TileType.Bridge => new(196, 172, 126),
        TileType.TownFloor or TileType.HouseFloor => new(162, 152, 138),
        TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade => new(94, 98, 108),
        TileType.Tree => new(34, 112, 48),
        TileType.Grass => new(64, 150, 68),
        TileType.Sand or TileType.SavannaGrass => new(212, 188, 110),
        TileType.Snow => new(222, 236, 248),
        TileType.Swamp => new(64, 108, 66),
        TileType.Mountain or TileType.Cliff => new(124, 116, 110),
        TileType.PvpGround => new(146, 56, 62),
        TileType.Waystone => new(80, 235, 255),
        TileType.TreasureChest => new(255, 216, 72),
        TileType.StairsUp or TileType.StairsDown => new(255, 168, 255),
        TileType.DungeonFloor or TileType.CaveFloor or TileType.RuinsFloor => new(76, 78, 92),
        TileType.Crystal => new(118, 242, 255),
        TileType.VoidAir => new(12, 14, 22),
        _ => new(88, 118, 88)
    };

    private static Color GetBiomeMapColor(BiomeType b) => b switch
    {
        BiomeType.Town => new(156, 146, 118),
        BiomeType.Plains => new(66, 146, 72),
        BiomeType.Forest => new(40, 108, 52),
        BiomeType.Swamp => new(56, 94, 62),
        BiomeType.Desert => new(202, 174, 102),
        BiomeType.Savanna => new(168, 156, 76),
        BiomeType.Jungle => new(34, 128, 70),
        BiomeType.Tundra or BiomeType.FrozenPeaks => new(194, 216, 232),
        BiomeType.Volcano or BiomeType.Ashlands => new(128, 64, 52),
        BiomeType.CherryBlossom => new(186, 116, 156),
        BiomeType.MushroomGrove => new(124, 78, 156),
        BiomeType.CrystalCavern => new(68, 146, 178),
        BiomeType.CursedGraveyard => new(78, 76, 98),
        BiomeType.ArcaneRuins => new(94, 82, 148),
        BiomeType.CorruptedAbyss => new(86, 42, 92),
        BiomeType.PvpFrontier => new(148, 54, 64),
        _ => new(72, 102, 82)
    };

    private static void DrawBorder(SpriteBatch sb, Texture2D pixel, int w, int h, Color c) =>
        DrawRectBorder(sb, pixel, new Rectangle(0, 0, w, h), c, 2);

    private static void DrawRectBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, Color c, int t)
    {
        sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), c);
        sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), c);
        sb.Draw(pixel, new Rectangle(r.X, r.Y, t, r.Height), c);
        sb.Draw(pixel, new Rectangle(r.Right - t, r.Y, t, r.Height), c);
    }
}
