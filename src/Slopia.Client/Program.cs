using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Client.Network;
using Slopia.Client.Services;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client;

internal sealed class ClientEntityView
{
    public required ulong EntityId { get; init; }
    public required string RawNameOrKey { get; set; }
    public bool IsMonster { get; init; }
    public TileCoord LogicalPos { get; set; }
    public Vector2 RenderPos { get; set; }
    public TileCoord StepFrom { get; set; }
    public double StepElapsedSec { get; set; }
    public double StepTotalSec { get; set; }
    public GridDirection Facing { get; set; } = GridDirection.South;
    public ushort OutfitId { get; set; }
    public byte FootprintW { get; set; } = 1;
    public byte FootprintH { get; set; } = 1;
    public int Hp { get; set; } = 100;
    public int MaxHp { get; set; } = 100;
}

internal sealed record ActiveVfxInstance(
    SkillVisualSpec Visual,
    IReadOnlyList<TileCoord> Tiles,
    double SpawnTimeSec,
    double DurationSec);

internal sealed record ActiveProjectileView(
    TileCoord From,
    TileCoord To,
    SkillVisualSpec Visual,
    double SpawnTimeSec,
    double DurationSec);

internal sealed record FloatingSplatView(
    TileCoord Tile,
    string Text,
    Color Color,
    double SpawnTimeSec);

public sealed class SlopiaRealtimeGame : Game
{
    private const int TilePx = 56;
    private const int ViewCols = 17;
    private const int ViewRows = 13;
    private const int SidebarWidth = 310;

    private readonly GraphicsDeviceManager _graphics;
    private readonly TcpGameClient _net = new();
    private ImmutableWorldContent _content;
    private SpriteBatch? _sb;
    private TibiaMiniFont? _font;
    private GpuSpriteCache? _sprites;

    private bool _inWorld;
    private bool _connecting;
    private string _statusMessage = "Pressione [ENTER] para conectar em 127.0.0.1:7171";
    private ulong _selfEntityId;
    private ulong _lockedTargetId;
    private int _selfResource = 100;
    private int _selfMaxResource = 100;
    private int _selfLevel = 1;
    private long _selfXp;
    private long _selfNextXp = 70;
    private uint _moveSeq;
    private double _nextInputStepSec;
    private double _nowSec;

    private TileCoord _viewportTopLeft;
    private byte _viewportW;
    private byte _viewportH;
    private byte[] _viewportTiles = [];

    private readonly Dictionary<ulong, ClientEntityView> _entities = [];
    private readonly Dictionary<string, double> _skillCooldownUntilSec = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _exhaustUntilSec = new(StringComparer.Ordinal);
    private readonly List<ActiveVfxInstance> _activeVfx = [];
    private readonly List<ActiveProjectileView> _projectiles = [];
    private readonly List<FloatingSplatView> _splats = [];

    private KeyboardState _prevKb;
    private MouseState _prevMouse;

    public SlopiaRealtimeGame()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = (ViewCols * TilePx) + SidebarWidth,
            PreferredBackBufferHeight = (ViewRows * TilePx) + 74,
            SynchronizeWithVerticalRetrace = true
        };
        IsMouseVisible = true;
        Window.Title = "Slopia — MMORPG 2D Tempo Real (Estilo Tibia)";
        _content = LoadLocalContentOrEmpty();
    }

    protected override void LoadContent()
    {
        _sb = new SpriteBatch(GraphicsDevice);
        _font = new TibiaMiniFont(GraphicsDevice);
        _sprites = new GpuSpriteCache(GraphicsDevice);
    }

    protected override void Update(GameTime gameTime)
    {
        _nowSec = gameTime.TotalGameTime.TotalSeconds;
        var dt = gameTime.ElapsedGameTime.TotalSeconds;

        DrainNetworkPackets();
        UpdateInterpolatedEntities(dt);

        _activeVfx.RemoveAll(v => _nowSec - v.SpawnTimeSec >= v.DurationSec);
        _projectiles.RemoveAll(p => _nowSec - p.SpawnTimeSec >= p.DurationSec);
        _splats.RemoveAll(s => _nowSec - s.SpawnTimeSec >= 1.15);

        var kb = Keyboard.GetState();
        var mouse = Mouse.GetState();

        if (!_inWorld)
        {
            if (!_connecting && IsNewKeyPress(kb, Keys.Enter))
            {
                _connecting = true;
                _statusMessage = "Conectando ao servidor 20 Hz...";
                _ = ConnectAndAutoEnterAsync();
            }
        }
        else
        {
            HandleRealtimeGameplayInput(kb, mouse);
        }

        _prevKb = kb;
        _prevMouse = mouse;
        base.Update(gameTime);
    }

    private async Task ConnectAndAutoEnterAsync()
    {
        try
        {
            var host = Environment.GetEnvironmentVariable("SLOPIA_HOST") ?? "127.0.0.1";
            var port = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_PORT"), out var p) ? p : 7171;
            var login = Environment.GetEnvironmentVariable("SLOPIA_USER") ?? $"hero_{Environment.ProcessId % 1000}";

            await _net.ConnectAsync(host, port);
            await _net.SendAsync(new AuthenticateAccountPacket(login, "Slopia#2026", _content.ContentHash, RegisterIfMissing: true));
        }
        catch (Exception ex)
        {
            _statusMessage = $"Falha de conexao: {ex.Message} ([ENTER] tentar novamente)";
            _connecting = false;
        }
    }

    private void DrainNetworkPackets()
    {
        while (_net.TryDequeuePacket(out var pkt) && pkt is not null)
        {
            switch (pkt)
            {
                case AuthResultPacket auth:
                    if (!auth.Success)
                    {
                        _statusMessage = $"Erro de autenticacao: {auth.ErrorCodeI18nKey}";
                        _connecting = false;
                        break;
                    }
                    if (auth.Characters.Count == 0)
                    {
                        var charName = $"Vanguard_{Environment.ProcessId % 1000}";
                        _ = _net.SendAsync(new CreateCharacterIntentPacket(charName, "breath_cadence", "umbral_vessel"));
                    }
                    else
                    {
                        _ = _net.SendAsync(new SelectCharacterPacket(auth.Characters[0].CharacterId));
                    }
                    break;

                case EnterWorldPacket enter:
                    _selfEntityId = enter.SelfEntityId;
                    _inWorld = true;
                    _connecting = false;
                    break;

                case ViewportTilesPacket vp:
                    _viewportTopLeft = vp.TopLeft;
                    _viewportW = vp.Width;
                    _viewportH = vp.Height;
                    _viewportTiles = vp.Tiles;
                    break;

                case EntitySpawnPacket sp:
                    _entities[sp.EntityId] = new ClientEntityView
                    {
                        EntityId = sp.EntityId,
                        RawNameOrKey = sp.NameOrI18nKey,
                        IsMonster = sp.IsMonster,
                        LogicalPos = sp.Position,
                        StepFrom = sp.Position,
                        RenderPos = new Vector2(sp.Position.X, sp.Position.Y),
                        Facing = sp.Facing,
                        OutfitId = sp.OutfitIdOrDefault(),
                        FootprintW = sp.FootprintW,
                        FootprintH = sp.FootprintH,
                        Hp = sp.Hp,
                        MaxHp = sp.MaxHp
                    };
                    break;

                case EntityDespawnPacket dsp:
                    _entities.Remove(dsp.EntityId);
                    if (_lockedTargetId == dsp.EntityId)
                        _lockedTargetId = 0;
                    break;

                case EntityStepPacket step:
                    if (_entities.TryGetValue(step.EntityId, out var mover))
                    {
                        mover.StepFrom = step.From;
                        mover.LogicalPos = step.To;
                        mover.Facing = step.Facing;
                        mover.StepElapsedSec = 0;
                        mover.StepTotalSec = Math.Max(0.05, step.StepDurationTicks * 0.05);
                    }
                    break;

                case VitalsAndCooldownDeltaPacket vit:
                    if (_entities.TryGetValue(vit.EntityId, out var vEnt))
                    {
                        vEnt.Hp = vit.Hp;
                        vEnt.MaxHp = vit.MaxHp;
                    }
                    if (vit.EntityId == _selfEntityId)
                    {
                        _selfResource = vit.PrimaryResource;
                        _selfMaxResource = vit.MaxPrimaryResource;
                        if (!string.IsNullOrEmpty(vit.TriggeredExhaustGroupId) && vit.ExhaustTicks > 0)
                            _exhaustUntilSec[vit.TriggeredExhaustGroupId] = _nowSec + (vit.ExhaustTicks * 0.05);
                        if (!string.IsNullOrEmpty(vit.TriggeredSkillId) && vit.SkillCooldownTicks > 0)
                            _skillCooldownUntilSec[vit.TriggeredSkillId] = _nowSec + (vit.SkillCooldownTicks * 0.05);
                    }
                    break;

                case CombatHitEventPacket hit:
                    if (_entities.TryGetValue(hit.TargetEntityId, out var victim))
                    {
                        victim.Hp = hit.TargetHpAfter;
                        victim.MaxHp = hit.TargetMaxHp;
                    }
                    var splatText = hit.IsHeal ? $"+{hit.Amount}" : (hit.IsCritical ? $"{hit.Amount}!" : $"{hit.Amount}");
                    var splatColor = hit.IsHeal ? new Color(90, 245, 120) : (hit.IsCritical ? new Color(255, 215, 64) : new Color(255, 76, 76));
                    _splats.Add(new FloatingSplatView(hit.TargetPos, splatText, splatColor, _nowSec));
                    break;

                case ProjectileSpawnPacket proj:
                    _projectiles.Add(new ActiveProjectileView(proj.From, proj.To, proj.Visual, _nowSec, Math.Max(0.10, proj.TravelTicks * 0.05)));
                    break;

                case TileEffectVfxPacket vfx:
                    _activeVfx.Add(new ActiveVfxInstance(vfx.Visual, vfx.AffectedTiles, _nowSec, Math.Max(0.25, vfx.DurationTicks * 0.05)));
                    break;

                case ActorDiedPacket died:
                    if (_entities.TryGetValue(died.EntityId, out var deadEnt))
                    {
                        deadEnt.LogicalPos = died.RespawnPosition;
                        deadEnt.RenderPos = new Vector2(died.RespawnPosition.X, died.RespawnPosition.Y);
                        deadEnt.StepTotalSec = 0;
                    }
                    if (died.EntityId == _selfEntityId)
                        _lockedTargetId = 0;
                    break;

                case ProgressDeltaPacket prog when prog.EntityId == _selfEntityId:
                    _selfLevel = prog.Level;
                    _selfXp = prog.Xp;
                    _selfNextXp = prog.NextLevelXp;
                    break;

                case ContentVersionChangedPacket _:
                    _content = LoadLocalContentOrEmpty();
                    break;
            }
        }
    }

    private void UpdateInterpolatedEntities(double dt)
    {
        foreach (var e in _entities.Values)
        {
            if (e.StepTotalSec > 0)
            {
                e.StepElapsedSec = Math.Min(e.StepTotalSec, e.StepElapsedSec + dt);
                var t = (float)(e.StepElapsedSec / e.StepTotalSec);
                e.RenderPos = Vector2.Lerp(new Vector2(e.StepFrom.X, e.StepFrom.Y), new Vector2(e.LogicalPos.X, e.LogicalPos.Y), t);
                if (e.StepElapsedSec >= e.StepTotalSec)
                    e.StepTotalSec = 0;
            }
            else
            {
                e.RenderPos = new Vector2(e.LogicalPos.X, e.LogicalPos.Y);
            }
        }
    }

    private void HandleRealtimeGameplayInput(KeyboardState kb, MouseState mouse)
    {
        // 1. Movimento 8-direcional estilo Tibia (WASD / Setas / QEZC diagonais)
        if (_nowSec >= _nextInputStepSec)
        {
            var dx = 0;
            var dy = 0;
            if (kb.IsKeyDown(Keys.W) || kb.IsKeyDown(Keys.Up)) dy--;
            if (kb.IsKeyDown(Keys.S) || kb.IsKeyDown(Keys.Down)) dy++;
            if (kb.IsKeyDown(Keys.A) || kb.IsKeyDown(Keys.Left)) dx--;
            if (kb.IsKeyDown(Keys.D) || kb.IsKeyDown(Keys.Right)) dx++;
            if (kb.IsKeyDown(Keys.Q)) { dx = -1; dy = -1; }
            if (kb.IsKeyDown(Keys.E)) { dx = 1; dy = -1; }
            if (kb.IsKeyDown(Keys.Z)) { dx = -1; dy = 1; }
            if (kb.IsKeyDown(Keys.C)) { dx = 1; dy = 1; }

            if (dx != 0 || dy != 0)
            {
                var dir = (dx, dy) switch
                {
                    (0, -1) => GridDirection.North,
                    (1, 0) => GridDirection.East,
                    (0, 1) => GridDirection.South,
                    (-1, 0) => GridDirection.West,
                    (1, -1) => GridDirection.NorthEast,
                    (1, 1) => GridDirection.SouthEast,
                    (-1, 1) => GridDirection.SouthWest,
                    _ => GridDirection.NorthWest
                };
                _ = _net.SendAsync(new MoveStepIntentPacket(dir, ++_moveSeq));
                _nextInputStepSec = _nowSec + (dir.IsDiagonal() ? 0.36 : 0.18);
            }
        }

        // 2. ESC limpa Target Lock
        if (IsNewKeyPress(kb, Keys.Escape))
        {
            _lockedTargetId = 0;
            _ = _net.SendAsync(new SetTargetIntentPacket(0));
        }

        // 3. Clique Direito no mapa ou Clique Esquerdo na Battle List -> Target Lock!
        var self = _entities.GetValueOrDefault(_selfEntityId);
        var rightClick = mouse.RightButton == ButtonState.Pressed && _prevMouse.RightButton == ButtonState.Released;
        var leftClick = mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;

        if (self is not null && rightClick && mouse.X < ViewCols * TilePx && mouse.Y < ViewRows * TilePx)
        {
            var camX = self.RenderPos.X - (ViewCols * 0.5f) + 0.5f;
            var camY = self.RenderPos.Y - (ViewRows * 0.5f) + 0.5f;
            var clickedTileX = (int)MathF.Floor(camX + ((float)mouse.X / TilePx));
            var clickedTileY = (int)MathF.Floor(camY + ((float)mouse.Y / TilePx));

            var hit = _entities.Values.FirstOrDefault(e =>
                e.EntityId != _selfEntityId &&
                e.LogicalPos.Z == self.LogicalPos.Z &&
                clickedTileX >= e.LogicalPos.X && clickedTileX < e.LogicalPos.X + e.FootprintW &&
                clickedTileY >= e.LogicalPos.Y && clickedTileY < e.LogicalPos.Y + e.FootprintH);

            var nextTarget = hit is not null && hit.EntityId != _lockedTargetId ? hit.EntityId : 0UL;
            _lockedTargetId = nextTarget;
            _ = _net.SendAsync(new SetTargetIntentPacket(nextTarget));
        }

        // Clique na Battle List lateral
        var sidebarX = ViewCols * TilePx;
        if (leftClick && mouse.X >= sidebarX + 12 && mouse.X <= sidebarX + SidebarWidth - 12 && mouse.Y >= 190)
        {
            var battleList = GetBattleListEntities();
            var idx = (mouse.Y - 190) / 28;
            if (idx >= 0 && idx < battleList.Count)
            {
                var chosen = battleList[idx];
                _lockedTargetId = _lockedTargetId == chosen.EntityId ? 0UL : chosen.EntityId;
                _ = _net.SendAsync(new SetTargetIntentPacket(_lockedTargetId));
            }
        }

        // 4. Hotkeys 1..3 / F1..F3 disparam skills espaciais do catálogo de dados!
        var skills = _content.Skills.Values.ToList();
        Keys[] keysA = [Keys.D1, Keys.D2, Keys.D3];
        Keys[] keysB = [Keys.F1, Keys.F2, Keys.F3];
        for (var i = 0; i < Math.Min(3, skills.Count); i++)
        {
            if (IsNewKeyPress(kb, keysA[i]) || IsNewKeyPress(kb, keysB[i]))
            {
                var sk = skills[i];
                var facing = self?.Facing ?? GridDirection.South;
                TileCoord? aimTile = self?.LogicalPos;
                if (_lockedTargetId != 0 && _entities.TryGetValue(_lockedTargetId, out var tEnt))
                    aimTile = tEnt.LogicalPos;

                _ = _net.SendAsync(new UseSkillIntentPacket(sk.Id, facing, _lockedTargetId, aimTile));
            }
        }
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(18, 20, 26));
        if (_sb is null || _font is null || _sprites is null)
            return;

        _sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        if (!_inWorld)
        {
            DrawLoginScreen(_sb, _font, _sprites);
        }
        else
        {
            DrawWorldViewport(_sb, _font, _sprites);
            DrawTibiaSidebarAndHotbar(_sb, _font, _sprites);
        }

        _sb.End();
        base.Draw(gameTime);
    }

    private void DrawLoginScreen(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var cx = GraphicsDevice.Viewport.Width / 2;
        var cy = GraphicsDevice.Viewport.Height / 2;
        DrawPanel(sb, sprites, cx - 290, cy - 110, 580, 220, new Color(30, 33, 42), new Color(184, 148, 76));
        font.DrawOutlined(sb, "SLOPIA - MMORPG 2D TEMPO REAL", cx - 220, cy - 72, new Color(255, 220, 128), scale: 3);
        font.DrawOutlined(sb, "Grid Discreto Estilo Tibia + Poderes Assimétricos", cx - 210, cy - 26, new Color(210, 218, 230), scale: 2);
        font.DrawOutlined(sb, _statusMessage, cx - 250, cy + 28, new Color(130, 240, 160), scale: 2);
    }

    private void DrawWorldViewport(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var self = _entities.GetValueOrDefault(_selfEntityId);
        if (self is null)
            return;

        var camLeft = self.RenderPos.X - (ViewCols * 0.5f) + 0.5f;
        var camTop = self.RenderPos.Y - (ViewRows * 0.5f) + 0.5f;
        var animPhase = (int)(_nowSec * 5.0) & 3;

        // 1. Terrenos de PixelArt/
        var minTileX = (int)MathF.Floor(camLeft) - 1;
        var maxTileX = minTileX + ViewCols + 2;
        var minTileY = (int)MathF.Floor(camTop) - 1;
        var maxTileY = minTileY + ViewRows + 2;

        for (var ty = minTileY; ty <= maxTileY; ty++)
        {
            for (var tx = minTileX; tx <= maxTileX; tx++)
            {
                var terrain = LookupClientTerrain(tx, ty);
                var tex = sprites.GetTerrainTexture(terrain, animPhase);
                var sx = (int)MathF.Round((tx - camLeft) * TilePx);
                var sy = (int)MathF.Round((ty - camTop) * TilePx);

                if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= ViewCols * TilePx || sy >= ViewRows * TilePx)
                    continue;

                // Se for parede/árvore 64x64, desenha piso base sob ela e ancora no canto inferior-direito estilo Tibia 3/4
                if (terrain is TerrainTileKind.StoneWall or TerrainTileKind.TreeBlocked)
                {
                    var baseGround = sprites.GetTerrainTexture(TerrainTileKind.Grass, 0);
                    sb.Draw(baseGround, new Rectangle(sx, sy, TilePx, TilePx), Color.White);
                    var scaleW = (tex.Width / 32) * TilePx;
                    var scaleH = (tex.Height / 32) * TilePx;
                    sb.Draw(tex, new Rectangle(sx + TilePx - scaleW, sy + TilePx - scaleH, scaleW, scaleH), Color.White);
                }
                else
                {
                    sb.Draw(tex, new Rectangle(sx, sy, TilePx, TilePx), Color.White);
                }
            }
        }

        // 2. VFX Procedurais de Skills nos tiles atingidos (100% ProceduralSkillVfxSynthesizer!)
        foreach (var vfx in _activeVfx)
        {
            var sheet = sprites.GetProceduralSkillVfxSheet(vfx.Visual);
            var frames = Math.Max(1, sheet.Width / 64);
            var progress = Math.Clamp((_nowSec - vfx.SpawnTimeSec) / vfx.DurationSec, 0.0, 0.999);
            var frameIdx = (int)(progress * frames);
            var srcRect = new Rectangle(frameIdx * 64, 0, 64, 64);

            foreach (var tile in vfx.Tiles)
            {
                if (tile.Z != self.LogicalPos.Z)
                    continue;
                var sx = (int)MathF.Round((tile.X - camLeft) * TilePx);
                var sy = (int)MathF.Round((tile.Y - camTop) * TilePx);
                sb.Draw(sheet, new Rectangle(sx - 6, sy - 6, TilePx + 12, TilePx + 12), srcRect, Color.White);
            }
        }

        // 3. Entidades ordenadas por Y (caminhada 4-direcional + quadrado vermelho Target Lock + barra HP + nameplate)
        foreach (var ent in _entities.Values.Where(e => e.LogicalPos.Z == self.LogicalPos.Z).OrderBy(e => e.RenderPos.Y).ThenBy(e => e.RenderPos.X))
        {
            var sx = (int)MathF.Round((ent.RenderPos.X - camLeft) * TilePx);
            var sy = (int)MathF.Round((ent.RenderPos.Y - camTop) * TilePx);
            var footW = ent.FootprintW * TilePx;
            var footH = ent.FootprintH * TilePx;

            if (ent.EntityId == _lockedTargetId)
                DrawBorder(sb, sprites, sx, sy, footW, footH, 3, new Color(245, 45, 45));

            var walkPhase = ent.StepTotalSec > 0 ? (((int)(_nowSec * 9.0) & 3) | 1) : 0;
            var outfitTex = sprites.GetOutfitTexture(ent.OutfitId, ent.Facing, walkPhase);
            var drawW = Math.Max(TilePx, (outfitTex.Width / 32) * TilePx);
            var drawH = Math.Max(TilePx, (outfitTex.Height / 32) * TilePx);
            sb.Draw(outfitTex, new Rectangle(sx + footW - drawW, sy + footH - drawH, drawW, drawH), Color.White);

            // Barra de Vida e Nome estilo Tibia
            var hpPct = ent.MaxHp > 0 ? Math.Clamp((float)ent.Hp / ent.MaxHp, 0f, 1f) : 0f;
            var hpColor = hpPct > 0.6f ? new Color(60, 220, 80) : (hpPct > 0.28f ? new Color(240, 200, 50) : new Color(235, 50, 50));
            var barW = 40;
            var barX = sx + (footW / 2) - (barW / 2);
            var barY = sy - 10;

            sb.Draw(sprites.WhitePixel, new Rectangle(barX - 1, barY - 1, barW + 2, 6), Color.Black);
            sb.Draw(sprites.WhitePixel, new Rectangle(barX, barY, (int)(barW * hpPct), 4), hpColor);

            var displayName = ResolveDisplayName(ent.RawNameOrKey);
            var nameW = font.MeasureWidth(displayName, 1);
            font.DrawOutlined(sb, displayName, sx + (footW / 2) - (nameW / 2), barY - 12, hpColor, scale: 1);
        }

        // 4. Projéteis Procedurais Voando no Grid
        foreach (var proj in _projectiles)
        {
            if (proj.From.Z != self.LogicalPos.Z)
                continue;
            var t = (float)Math.Clamp((_nowSec - proj.SpawnTimeSec) / proj.DurationSec, 0.0, 1.0);
            var wx = MathHelper.Lerp(proj.From.X, proj.To.X, t);
            var wy = MathHelper.Lerp(proj.From.Y, proj.To.Y, t);
            var sx = (int)MathF.Round((wx - camLeft) * TilePx);
            var sy = (int)MathF.Round((wy - camTop) * TilePx);

            var sheet = sprites.GetProceduralSkillVfxSheet(proj.Visual);
            sb.Draw(sheet, new Rectangle(sx + 6, sy + 6, TilePx - 12, TilePx - 12), new Rectangle(0, 0, 64, 64), Color.White);
        }

        // 5. Números Flutuantes de Dano/Cura (Splats estilo Tibia)
        foreach (var sp in _splats)
        {
            if (sp.Tile.Z != self.LogicalPos.Z)
                continue;
            var age = (float)(_nowSec - sp.SpawnTimeSec);
            var sx = (int)MathF.Round((sp.Tile.X - camLeft) * TilePx) + 12;
            var sy = (int)MathF.Round((sp.Tile.Y - camTop) * TilePx) - (int)(age * 28f);
            font.DrawOutlined(sb, sp.Text, sx, sy, sp.Color, scale: 2);
        }
    }

    private void DrawTibiaSidebarAndHotbar(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var mapW = ViewCols * TilePx;
        var mapH = ViewRows * TilePx;
        var self = _entities.GetValueOrDefault(_selfEntityId);

        // Painel Lateral Direito Estilo Tibia (Pedra Escura + Moldura Bronze)
        DrawPanel(sb, sprites, mapW, 0, SidebarWidth, GraphicsDevice.Viewport.Height, new Color(28, 30, 36), new Color(150, 122, 68));

        font.DrawOutlined(sb, self?.RawNameOrKey ?? "Heroi", mapW + 14, 14, new Color(255, 224, 140), scale: 2);
        font.DrawOutlined(sb, $"Nv.{_selfLevel}  XP:{_selfXp}/{_selfNextXp}  Z:{self?.LogicalPos.Z ?? 0}", mapW + 14, 38, new Color(200, 210, 225), scale: 1);

        // Barras de Vida e Recurso Primário
        var hp = self?.Hp ?? 0;
        var maxHp = Math.Max(1, self?.MaxHp ?? 1);
        DrawBar(sb, font, sprites, mapW + 14, 64, SidebarWidth - 28, 20, (float)hp / maxHp, new Color(205, 45, 45), $"VIDA {hp}/{maxHp}");
        DrawBar(sb, font, sprites, mapW + 14, 92, SidebarWidth - 28, 20, (float)_selfResource / Math.Max(1, _selfMaxResource), new Color(65, 130, 235), $"FLUXO {_selfResource}/{_selfMaxResource}");

        // Battle List Clicável
        font.DrawOutlined(sb, "BATTLE LIST (Clique p/ Alvo)", mapW + 14, 162, new Color(235, 198, 112), scale: 1);
        var battleList = GetBattleListEntities();
        for (var i = 0; i < Math.Min(14, battleList.Count); i++)
        {
            var ent = battleList[i];
            var ey = 190 + (i * 28);
            var isLocked = ent.EntityId == _lockedTargetId;
            DrawPanel(sb, sprites, mapW + 12, ey, SidebarWidth - 24, 24, isLocked ? new Color(75, 28, 28) : new Color(38, 41, 50), isLocked ? new Color(245, 65, 65) : new Color(80, 86, 100));
            var label = $"{ResolveDisplayName(ent.RawNameOrKey)} ({ent.Hp}/{ent.MaxHp})";
            font.DrawOutlined(sb, label, mapW + 18, ey + 7, ent.IsMonster ? new Color(255, 185, 160) : new Color(160, 230, 255), scale: 1);
        }

        // Hotbar Inferior de Habilidades (1..3 / F1..F3) com VFX procedural miniatura e cooldown ao vivo
        DrawPanel(sb, sprites, 0, mapH, mapW, 74, new Color(24, 26, 32), new Color(150, 122, 68));
        var skills = _content.Skills.Values.Take(3).ToList();
        for (var i = 0; i < skills.Count; i++)
        {
            var sk = skills[i];
            var bx = 14 + (i * 305);
            var by = mapH + 10;
            var cdRem = Math.Max(0.0, _skillCooldownUntilSec.GetValueOrDefault(sk.Id) - _nowSec);
            var exRem = Math.Max(0.0, _exhaustUntilSec.GetValueOrDefault(sk.ExhaustGroupId) - _nowSec);
            var waitSec = Math.Max(cdRem, exRem);

            DrawPanel(sb, sprites, bx, by, 292, 54, waitSec > 0 ? new Color(34, 30, 34) : new Color(40, 45, 58), new Color(175, 145, 84));
            var vfxSheet = sprites.GetProceduralSkillVfxSheet(sk.Visual);
            sb.Draw(vfxSheet, new Rectangle(bx + 6, by + 5, 44, 44), new Rectangle(0, 0, 64, 64), Color.White);

            var skName = _content.Glossary.Resolve(sk.NameKey);
            if (skName.Length > 26) skName = skName[..26];
            font.DrawOutlined(sb, $"[{i + 1}/F{i + 1}] {skName}", bx + 56, by + 10, Color.White, scale: 1);
            var sub = waitSec > 0 ? $"RECARGA: {waitSec:F1}s" : $"Custo: {sk.ResourceCost} | Alcance: {sk.RangeSqm} sqm";
            font.DrawOutlined(sb, sub, bx + 56, by + 30, waitSec > 0 ? new Color(255, 120, 120) : new Color(165, 225, 180), scale: 1);
        }
    }

    private List<ClientEntityView> GetBattleListEntities()
    {
        var self = _entities.GetValueOrDefault(_selfEntityId);
        if (self is null)
            return [];

        return _entities.Values
            .Where(e => e.EntityId != _selfEntityId && e.LogicalPos.Z == self.LogicalPos.Z)
            .OrderBy(e => e.LogicalPos.ChebyshevDistance2D(self.LogicalPos))
            .ThenBy(e => e.EntityId)
            .ToList();
    }

    private TerrainTileKind LookupClientTerrain(int worldX, int worldY)
    {
        var rx = worldX - _viewportTopLeft.X;
        var ry = worldY - _viewportTopLeft.Y;
        if (rx < 0 || ry < 0 || rx >= _viewportW || ry >= _viewportH)
            return TerrainTileKind.Grass;

        var idx = (ry * _viewportW) + rx;
        return idx >= 0 && idx < _viewportTiles.Length ? (TerrainTileKind)_viewportTiles[idx] : TerrainTileKind.Grass;
    }

    private string ResolveDisplayName(string rawOrKey) =>
        _content.Glossary.ContainsKey(rawOrKey) ? _content.Glossary.Resolve(rawOrKey) : rawOrKey;

    private bool IsNewKeyPress(KeyboardState kb, Keys key) => kb.IsKeyDown(key) && !_prevKb.IsKeyDown(key);

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, h), fill);
        DrawBorder(sb, sprites, x, y, w, h, 2, border);
    }

    private static void DrawBorder(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, int t, Color color)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, t), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y + h - t, w, t), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, t, h), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x + w - t, y, t, h), color);
    }

    private static void DrawBar(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, int x, int y, int w, int h, float pct, Color fill, string label)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, h), new Color(16, 18, 22));
        sb.Draw(sprites.WhitePixel, new Rectangle(x + 2, y + 2, (int)((w - 4) * Math.Clamp(pct, 0f, 1f)), h - 4), fill);
        DrawBorder(sb, sprites, x, y, w, h, 1, new Color(110, 115, 130));
        font.DrawOutlined(sb, label, x + 8, y + 5, Color.White, scale: 1);
    }

    private static ImmutableWorldContent LoadLocalContentOrEmpty()
    {
        try
        {
            string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
            foreach (var root in roots)
            {
                var dir = new DirectoryInfo(root);
                for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
                {
                    var candidate = Path.Combine(dir.FullName, "data");
                    if (File.Exists(Path.Combine(candidate, "i18n", "pt-BR.json")))
                        return ContentBundleCompiler.LoadFromDirectory(candidate);
                }
            }
        }
        catch
        {
        }

        return new ImmutableWorldContent("empty", 0, new GlossaryCatalog("pt-BR", new Dictionary<string, string>()), [], [], [], [], [], []);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _font?.Dispose();
            _sprites?.Dispose();
            _sb?.Dispose();
            _net.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        base.Dispose(disposing);
    }
}

internal static class EntitySpawnPacketExtensions
{
    public static ushort OutfitIdOrDefault(this EntitySpawnPacket p) => p.OutfitOrSpriteId == 0 ? (ushort)128 : p.OutfitOrSpriteId;
}

public static class Program
{
    public static int Main(string[] args)
    {
        NativeLibraryBootstrap.Initialize();

        if (args.Contains("--verify-assets", StringComparer.OrdinalIgnoreCase))
        {
            var pack = SpritePackLoader.Preferred;
            if (pack is null)
            {
                Console.Error.WriteLine("[Slopia.Client] Nenhum pacote de sprites encontrado em PixelArt/ ou data/sprites/otsp/.");
                return 1;
            }

            var vfx = ProceduralSkillVfxSynthesizer.SynthesizeSheet(
                new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#FF5722", "#FFC107", "#FFFFFF", 1337));

            Console.WriteLine($"[Slopia.Client] Assets OK | Items={pack.ItemCount} | Outfits={pack.OutfitCount} | Sprites={pack.SpriteCount} | ProceduralVfx={vfx.Width}x{vfx.Height}");
            return 0;
        }

        using var game = new SlopiaRealtimeGame();
        game.Run();
        return 0;
    }
}
