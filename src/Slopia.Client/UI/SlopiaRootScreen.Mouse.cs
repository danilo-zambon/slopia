using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Audio;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

internal readonly record struct UiHotspot(int X, int Y, int W, int H, Action OnClick, string? Tooltip = null, Action? OnRightClick = null);

public sealed partial class SlopiaRootScreen
{
    private readonly List<UiHotspot> _hotspots = [];
    private Point _mouseCell = new(-1, -1);
    private Point _mouseScreenPos = new(-1, -1);
    private bool _mouseOnScreen;
    private bool _constellationMiddleDragging;
    private bool _worldMapMiddleDragging;
    private string? _hoverInfoText;
    private const double NormalMouseMoveIntervalSeconds = 0.14;
    private const double DiagonalMouseMoveIntervalSeconds = NormalMouseMoveIntervalSeconds * 2.0;
    private double _nextHoldMoveAllowedTime;

    private int _lastMapCamX;
    private int _lastMapCamY;
    private int _lastMapOriginX;
    private int _lastMapOriginY;
    private bool _lastMapIsInfinite;
    private int _lastMapWidth;
    private int _lastMapHeight;

    private bool IsMouseInRect(int x, int y, int w, int h) =>
        _mouseOnScreen &&
        _mouseCell.X >= x && _mouseCell.X < x + w &&
        _mouseCell.Y >= y && _mouseCell.Y < y + h;

    private void AddButton(
        int x,
        int y,
        string label,
        Color fg,
        Action onClick,
        bool isActive = false,
        int? fixedWidth = null,
        string? tooltip = null)
    {
        var textLen = AsciiUiHelpers.ToSafeAscii(label).Length + 2;
        var w = fixedWidth ?? textLen;
        var hovered = IsMouseInRect(x, y, w, 1);
        AsciiUiHelpers.DrawButton(this, x, y, label, fg, hovered, isActive, fixedWidth);
        _hotspots.Add(new UiHotspot(x, y, w, 1, onClick, tooltip));
        if (hovered && !string.IsNullOrWhiteSpace(tooltip))
        {
            _hoverInfoText = tooltip;
        }
    }

    private bool AddRowHotspot(int x, int y, int w, Action onClick, string? tooltip = null, Action? onRightClick = null)
    {
        var hovered = IsMouseInRect(x, y, w, 1);
        _hotspots.Add(new UiHotspot(x, y, w, 1, onClick, tooltip, onRightClick));
        if (hovered && !string.IsNullOrWhiteSpace(tooltip))
        {
            _hoverInfoText = tooltip;
        }
        return hovered;
    }

    public override bool ProcessMouse(MouseScreenObjectState state)
    {
        _mouseOnScreen = state.IsOnScreenObject;
        _mouseCell = state.SurfaceCellPosition;
        _mouseScreenPos = state.Mouse.ScreenPosition;

        var snap = _network.GetFullStateSnapshot();

        // Scroll da roda do mouse no chat lateral vertical esquerdo ou nos painéis com listas
        if (state.Mouse.ScrollWheelValueChange != 0)
        {
            var delta = state.Mouse.ScrollWheelValueChange > 0 ? 1 : -1;
            if (!_chatMinimized && _mouseOnScreen && _mouseCell.X >= 0 && _mouseCell.X < MainPanelX)
            {
                // No chat lateral esquerdo: rolar para cima aumenta o offset (volta no histórico), para baixo volta ao mais recente
                _chatScrollOffset = Math.Max(0, _chatScrollOffset - (delta * 3));
            }
            else if (_overlay != ActiveOverlay.None)
            {
                HandleMouseWheelScroll(delta, snap);
            }
        }

        // Interação completa com a Constelação Radial GPU 60 FPS (Hover, Pan Esq/Botão do Meio, Clique Esq selecionar/desbloquear, Clique Dir Planejar Rota)
        var middleDown = Microsoft.Xna.Framework.Input.Mouse.GetState().MiddleButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
        var activeConstSurf = _constellationSurfaceWide.IsVisible ? _constellationSurfaceWide : _constellationSurface;
        if (_network.IsConnected && _overlay == ActiveOverlay.SkillTree && snap.Sheet is not null && activeConstSurf.IsVisible)
        {
            var relX = _mouseScreenPos.X - activeConstSurf.Position.X;
            var relY = _mouseScreenPos.Y - activeConstSurf.Position.Y;
            var surfPxW = activeConstSurf.Surface.Width * activeConstSurf.FontSize.X;
            var surfPxH = activeConstSurf.Surface.Height * activeConstSurf.FontSize.Y;
            var insideCanvas = relX >= 0 && relX < surfPxW && relY >= 0 && relY < surfPxH;

            // Continua arrastando suavemente na horizontal e vertical com o botão do meio (ou esquerdo) mesmo se o cursor encostar na borda
            if (_constellationMiddleDragging)
            {
                if (middleDown)
                {
                    var dpx = _mouseScreenPos.X - _constellationDragLastScreenPos.X;
                    var dpy = _mouseScreenPos.Y - _constellationDragLastScreenPos.Y;
                    if (dpx != 0 || dpy != 0)
                    {
                        _constellationRenderer.PanByPixels(dpx, dpy);
                        _constellationDragLastScreenPos = _mouseScreenPos;
                    }
                    return true;
                }
                _constellationMiddleDragging = false;
            }
            else if (middleDown && insideCanvas)
            {
                // Clique do meio em qualquer lugar do canvas (mesmo sobre um nó) move a Skill Tree livremente em X e Y!
                _constellationMiddleDragging = true;
                _constellationDragLastScreenPos = _mouseScreenPos;
                return true;
            }

            if (_constellationDragging)
            {
                if (state.Mouse.LeftButtonDown)
                {
                    var dpx = _mouseScreenPos.X - _constellationDragLastScreenPos.X;
                    var dpy = _mouseScreenPos.Y - _constellationDragLastScreenPos.Y;
                    if (dpx != 0 || dpy != 0)
                    {
                        _constellationRenderer.PanByPixels(dpx, dpy);
                        _constellationDragLastScreenPos = _mouseScreenPos;
                    }
                    return true;
                }
                _constellationDragging = false;
            }

            if (insideCanvas)
            {
                var picked = _constellationRenderer.PickNodeAtPixel(relX, relY);
                _hoveredConstellationNodeId = picked?.NodeId;

                if (state.Mouse.RightClicked)
                {
                    if (picked is not null)
                    {
                        _selectedConstellationNodeId = picked.NodeId;
                        _constellationRenderer.PlanPathToNode(snap.Sheet, picked.NodeId);
                        _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.72f);
                    }
                    else
                    {
                        _constellationRenderer.ClearPlannedPath();
                    }
                    return true;
                }

                if (state.Mouse.LeftClicked)
                {
                    if (picked is not null)
                    {
                        if (string.Equals(_selectedConstellationNodeId, picked.NodeId, StringComparison.OrdinalIgnoreCase))
                        {
                            _network.EnqueueSend(new UnlockSkillNodeIntent(picked.NodeId));
                        }
                        else
                        {
                            _selectedConstellationNodeId = picked.NodeId;
                        }
                        _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.60f);
                        return true;
                    }

                    _constellationDragging = true;
                    _constellationDragLastScreenPos = _mouseScreenPos;
                    return true;
                }
            }
            else
            {
                _hoveredConstellationNodeId = null;
            }
        }
        else
        {
            _hoveredConstellationNodeId = null;
            _constellationDragging = false;
            _constellationMiddleDragging = false;
        }

        // Interação completa com o Mapa do Mundo GPU 60 FPS ([Tab]: Hover POI, Pan Esq/Meio, Clique Esq Marcar Rota, Clique Dir Limpar)
        var activeMapSurf = _worldMapSurfaceWide.IsVisible ? _worldMapSurfaceWide : _worldMapSurface;
        if (_network.IsConnected && _overlay == ActiveOverlay.WorldMap && activeMapSurf.IsVisible)
        {
            var relX = _mouseScreenPos.X - activeMapSurf.Position.X;
            var relY = _mouseScreenPos.Y - activeMapSurf.Position.Y;
            var surfPxW = activeMapSurf.Surface.Width * activeMapSurf.FontSize.X;
            var surfPxH = activeMapSurf.Surface.Height * activeMapSurf.FontSize.Y;
            var insideMap = relX >= 0 && relX < surfPxW && relY >= 0 && relY < surfPxH;

            if (_worldMapMiddleDragging)
            {
                if (middleDown)
                {
                    var dpx = _mouseScreenPos.X - _worldMapDragLastScreenPos.X;
                    var dpy = _mouseScreenPos.Y - _worldMapDragLastScreenPos.Y;
                    if (dpx != 0 || dpy != 0)
                    {
                        _minimapRenderer.PanByPixels(dpx, dpy);
                        _worldMapDragLastScreenPos = _mouseScreenPos;
                    }
                    return true;
                }
                _worldMapMiddleDragging = false;
            }
            else if (middleDown && insideMap)
            {
                _worldMapMiddleDragging = true;
                _worldMapDragLastScreenPos = _mouseScreenPos;
                return true;
            }

            if (insideMap)
            {
                _minimapRenderer.PickPoiAtPixel(relX, relY);

                if (state.Mouse.RightClicked)
                {
                    _minimapRenderer.MarkedDestination = null;
                    return true;
                }

                if (state.Mouse.LeftClicked)
                {
                    var poi = _minimapRenderer.HoveredPoi;
                    if (poi is not null)
                    {
                        _minimapRenderer.MarkedDestination = (poi.X, poi.Y, poi.Z);
                    }
                    else
                    {
                        var (wx, wy) = _minimapRenderer.ScreenPixelToWorldCoord(relX, relY);
                        _minimapRenderer.MarkedDestination = (wx, wy, _worldMapFloorZ);
                    }
                    _worldMapDragging = true;
                    _worldMapDragLastScreenPos = _mouseScreenPos;
                    _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.65f);
                    return true;
                }

                if (state.Mouse.LeftButtonDown && _worldMapDragging)
                {
                    var dpx = _mouseScreenPos.X - _worldMapDragLastScreenPos.X;
                    var dpy = _mouseScreenPos.Y - _worldMapDragLastScreenPos.Y;
                    if (dpx != 0 || dpy != 0)
                    {
                        _minimapRenderer.PanByPixels(dpx, dpy);
                        _worldMapDragLastScreenPos = _mouseScreenPos;
                    }
                    return true;
                }
            }

            if (!state.Mouse.LeftButtonDown)
                _worldMapDragging = false;
        }
        else
        {
            _worldMapDragging = false;
            _worldMapMiddleDragging = false;
        }

        if (state.Mouse.LeftClicked)
        {
            _hoverTrackStartSeconds = _elapsedSeconds;

            // Se o menu de contexto estilo Tibia estiver aberto, clique fora dele fecha sem disparar movimento acidental!
            if (_playerContextMenu is not null)
            {
                var insideMenu = _mouseCell.X >= _playerContextMenuBounds.X &&
                                 _mouseCell.X < _playerContextMenuBounds.X + _playerContextMenuBounds.Width &&
                                 _mouseCell.Y >= _playerContextMenuBounds.Y &&
                                 _mouseCell.Y < _playerContextMenuBounds.Y + _playerContextMenuBounds.Height;
                if (!insideMenu)
                {
                    _playerContextMenu = null;
                    return true;
                }
            }

            // Verifica botões/linhas clicáveis registrados na última renderização (do topo para baixo)
            for (var i = _hotspots.Count - 1; i >= 0; i--)
            {
                var h = _hotspots[i];
                if (_mouseCell.X >= h.X && _mouseCell.X < h.X + h.W &&
                    _mouseCell.Y >= h.Y && _mouseCell.Y < h.Y + h.H)
                {
                    _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.55f);
                    h.OnClick();
                    return true;
                }
            }

            // Clique direto em um inimigo na Arena de Combate seleciona o alvo!
            if (_network.IsConnected && snap.Battle is not null &&
                snap.Battle.Battle.Outcome == BattleOutcome.Ongoing &&
                !string.IsNullOrWhiteSpace(_hoveredStageEnemyId))
            {
                var self = snap.Battle.Battle.Combatants.FirstOrDefault(c => c.Id == snap.Welcome?.PlayerId);
                var selfSide = self?.Side ?? CombatantSide.Allies;
                var livingEnemies = snap.Battle.Battle.Combatants.Where(c => c.Side != selfSide && c.IsAlive).ToList();
                var idx = livingEnemies.FindIndex(e => e.Id == _hoveredStageEnemyId);
                if (idx >= 0)
                {
                    _selectedEnemyIndex = idx;
                    return true;
                }
            }

            // Clique direto no mapa de exploração (mover ou interagir com entidade clicada)
            if (_network.IsConnected && snap.World is not null &&
                _overlay == ActiveOverlay.None &&
                (snap.Battle is null || snap.Battle.Battle.Outcome != BattleOutcome.Ongoing) &&
                TryGetHoveredMapWorldCoord(out var wx, out var wy))
            {
                HandleMapClick(wx, wy, snap);
                return true;
            }
        }
        else if (state.Mouse.LeftButtonDown &&
                 _elapsedSeconds >= _nextHoldMoveAllowedTime &&
                 _network.IsConnected && snap.World is not null &&
                 _overlay == ActiveOverlay.None &&
                 (snap.Battle is null || snap.Battle.Battle.Outcome != BattleOutcome.Ongoing) &&
                 TryGetHoveredMapWorldCoord(out var holdX, out var holdY))
        {
            // Segurar botão esquerdo no mapa caminha continuamente em direção ao cursor (diagonal leva o dobro do tempo)!
            var dx = Math.Sign(holdX - snap.World.Self.X);
            var dy = Math.Sign(holdY - snap.World.Self.Y);
            if (dx != 0 || dy != 0)
            {
                _network.EnqueueSend(new MoveIntent(dx, dy));
                _nextHoldMoveAllowedTime = _elapsedSeconds + ((dx != 0 && dy != 0) ? DiagonalMouseMoveIntervalSeconds : NormalMouseMoveIntervalSeconds);
                return true;
            }
        }
        else if (state.Mouse.RightClicked)
        {
            // 1. Verifica hotspots com ação de botão direito (ex.: Battle List de jogadores no HUD!)
            for (var i = _hotspots.Count - 1; i >= 0; i--)
            {
                var h = _hotspots[i];
                if (h.OnRightClick is not null &&
                    _mouseCell.X >= h.X && _mouseCell.X < h.X + h.W &&
                    _mouseCell.Y >= h.Y && _mouseCell.Y < h.Y + h.H)
                {
                    _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.60f);
                    h.OnRightClick();
                    return true;
                }
            }

            // 2. Clique direito no mapa: se clicou sobre outro jogador, abre o Menu de Contexto estilo Tibia (Party, Duelo, PvP, Troca, Grimório, Guilda, /w)!
            if (_network.IsConnected && snap.World is not null &&
                _overlay == ActiveOverlay.None &&
                (snap.Battle is null || snap.Battle.Battle.Outcome != BattleOutcome.Ongoing) &&
                TryGetHoveredMapWorldCoordFloat(out var wxFloat, out var wyFloat))
            {
                var clickedPlayer = FindOtherPlayerAtMapPoint(snap.World, wxFloat, wyFloat);
                if (clickedPlayer is not null)
                {
                    _playerContextMenu = new PlayerContextMenuState(
                        clickedPlayer.Id,
                        clickedPlayer.Name,
                        clickedPlayer.Level,
                        _mouseCell.X,
                        _mouseCell.Y);
                    _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.62f);
                    return true;
                }

                // Caso contrário, fecha menu (se aberto) e interage rapidamente (mesmo que [E])
                _playerContextMenu = null;
                _network.EnqueueSend(new InteractIntent());
                return true;
            }

            _playerContextMenu = null;
        }

        return base.ProcessMouse(state);
    }

    private void HandleMouseWheelScroll(int delta, ClientStateSnapshot snap)
    {
        switch (_overlay)
        {
            case ActiveOverlay.Inventory when snap.Sheet is not null:
                if (_inventoryTab == 1)
                {
                    var unlockedActives = CollectUnlockedActiveSkills(snap.Sheet);
                    if (_invSkillFocusEquipped && snap.Sheet.EquippedActiveSkillIds is { Count: > 0 } eqIds)
                        _invEquippedSkillCursor = (_invEquippedSkillCursor + delta + eqIds.Count) % eqIds.Count;
                    else if (unlockedActives.Count > 0)
                    {
                        _invSkillFocusEquipped = false;
                        _invLibrarySkillCursor = (_invLibrarySkillCursor + delta + unlockedActives.Count) % unlockedActives.Count;
                    }
                }
                else if (snap.Sheet.Inventory.Count > 0)
                {
                    _inventoryFocusSlots = false;
                    _inventoryCursor = (_inventoryCursor + delta + snap.Sheet.Inventory.Count) % snap.Sheet.Inventory.Count;
                }
                break;
            case ActiveOverlay.SkillTree:
                _constellationRenderer.AdjustZoom(delta > 0 ? -0.16f : 0.16f);
                break;
            case ActiveOverlay.WorldMap:
                _minimapRenderer.AdjustZoom(delta > 0 ? -0.20f : 0.20f);
                break;
            case ActiveOverlay.NpcDialog when snap.ActiveNpcDialog is { ShopOffers.Count: > 0 }:
                _shopCursor = (_shopCursor + delta + snap.ActiveNpcDialog.ShopOffers.Count) % snap.ActiveNpcDialog.ShopOffers.Count;
                break;
            case ActiveOverlay.Trade when snap.Sheet is { Inventory.Count: > 0 }:
                _tradeInvCursor = (_tradeInvCursor + delta + snap.Sheet.Inventory.Count) % snap.Sheet.Inventory.Count;
                break;
            case ActiveOverlay.Waystones when snap.DiscoveredWaystones.Count > 0:
                _waystoneCursor = (_waystoneCursor + delta + snap.DiscoveredWaystones.Count) % snap.DiscoveredWaystones.Count;
                break;
            case ActiveOverlay.DeathScreen when snap.PendingDeath is { RespawnOptions.Count: > 0 } death:
                _deathRespawnCursor = (_deathRespawnCursor + delta + death.RespawnOptions.Count) % death.RespawnOptions.Count;
                break;
        }
    }

    private bool TryGetHoveredMapWorldCoordFloat(out float wxFloat, out float wyFloat)
    {
        wxFloat = 0f;
        wyFloat = 0f;
        if (!_mouseOnScreen)
            return false;

        var wide = _mapSurfaceWide.IsVisible;
        var activeSurface = wide ? _mapSurfaceWide : _mapSurface;
        var viewCols = wide ? TibiaWideCols : TibiaNormalCols;
        var surfW = viewCols * _tibiaTilePx;
        var surfH = TibiaViewportRows * _tibiaTilePx;
        if (surfW <= 0 || surfH <= 0 || _tibiaTilePx <= 0)
            return false;

        var relX = _mouseScreenPos.X - activeSurface.Position.X;
        var relY = _mouseScreenPos.Y - activeSurface.Position.Y;
        if (relX < 0 || relX >= surfW || relY < 0 || relY >= surfH)
            return false;

        wxFloat = _tibiaWorldRenderer.CameraCenterX + ((relX - (surfW * 0.5f)) / _tibiaTilePx) + 0.5f;
        wyFloat = _tibiaWorldRenderer.CameraCenterY + ((relY - (surfH * 0.5f)) / _tibiaTilePx) + 0.5f;
        return true;
    }

    private PlayerSummaryDto? FindOtherPlayerAtMapPoint(WorldSnapshotMessage world, float wxFloat, float wyFloat)
    {
        var tileX = (int)MathF.Floor(wxFloat);
        var tileY = (int)MathF.Floor(wyFloat);

        // Primeiro tenta acerto exato no tile, depois tolerância sobre o corpo/cabeça do sprite 3/4!
        PlayerSummaryDto? best = null;
        var bestDist = float.MaxValue;
        foreach (var pl in world.Players)
        {
            if (pl.Id == world.Self.Id) continue;
            var px = (float)pl.X;
            var py = (float)pl.Y;
            if (_tibiaWorldRenderer.TryGetEntityRenderPosition($"pl:{pl.Id}", out var rx, out var ry))
            {
                px = rx;
                py = ry;
            }

            if (pl.X == tileX && pl.Y == tileY)
                return pl;

            var dx = MathF.Abs((px + 0.5f) - wxFloat);
            var dy = (py + 0.5f) - wyFloat; // positivo acima do centro do tile (corpo/cabeça do personagem)
            if (dx <= 0.65f && dy >= -0.55f && dy <= 0.95f)
            {
                var d = dx + MathF.Abs(dy);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = pl;
                }
            }
        }
        return best;
    }

    private bool TryGetHoveredMapWorldCoord(out int worldX, out int worldY)
    {
        worldX = 0;
        worldY = 0;
        if (!TryGetHoveredMapWorldCoordFloat(out var wxFloat, out var wyFloat))
            return false;
        worldX = (int)MathF.Floor(wxFloat);
        worldY = (int)MathF.Floor(wyFloat);
        if (_lastMapIsInfinite)
            return true;
        return worldX >= 0 && worldY >= 0 && worldX < _lastMapWidth && worldY < _lastMapHeight;
    }

    private void HandleMapClick(int worldX, int worldY, ClientStateSnapshot state)
    {
        var world = state.World!;
        var selfPos = new GridPos(world.Self.X, world.Self.Y);
        var clickPos = new GridPos(worldX, worldY);
        var dist = selfPos.ManhattanDistance(clickPos);

        // 1. Clicou em Corpse Container (%)
        var corpse = world.Corpses?.FirstOrDefault(c => c.X == worldX && c.Y == worldY);
        if (corpse is not null && dist <= 2)
        {
            _network.EnqueueSend(new LootCorpseIntent(corpse.CorpseId));
            return;
        }

        // 2. Clicou em NPC (abre diálogo/loja)
        var npc = world.Npcs?.FirstOrDefault(n => n.X == worldX && n.Y == worldY);
        if (npc is not null && dist <= 4)
        {
            _network.EnqueueSend(new NpcChatIntent(npc.Id, string.Empty));
            return;
        }

        // 3. Clicou em Batalha ativa (entra para ajudar!)
        var battle = world.Battles.FirstOrDefault(b => b.X == worldX && b.Y == worldY);
        if (battle is not null && dist <= 12)
        {
            _network.EnqueueSend(new JoinBattleIntent(battle.BattleId));
            return;
        }

        // 4. Clicou em Monstro ou Chefe Multi-Tile próximo (qualquer tile do footprint inicia combate!)
        var monster = world.Monsters.FirstOrDefault(m =>
            m.InBattleId is null && m.Hp > 0 &&
            WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, worldX, worldY));
        if (monster is not null && WorldMonsterFootprint.DistanceToTile(monster.X, monster.Y, monster.EffectiveFootprintW, monster.EffectiveFootprintH, selfPos.X, selfPos.Y) <= 2)
        {
            _network.EnqueueSend(new InteractIntent());
            return;
        }

        // 5. Clicou em rival em Zona PvP Aberta
        if (world.CurrentZoneType == ZoneType.OpenPvp)
        {
            var rival = world.Players.FirstOrDefault(p => p.Id != world.Self.Id && p.X == worldX && p.Y == worldY);
            if (rival is not null && dist <= 6)
            {
                _network.EnqueueSend(new PvpAttackIntent(rival.Id));
                return;
            }
        }

        // 6. Clicou no próprio tile ou tile adjacente especial (Baú/Portal/Descanso)
        if (dist <= 1)
        {
            var usingInstance = state.InstanceState?.Instance is not null && state.InstanceState.TileRows is not null;
            var usingInf = !usingInstance && world.ViewportTileRows is { Length: > 0 };
            var tileRows = usingInstance
                ? state.InstanceState!.TileRows!
                : (usingInf ? world.ViewportTileRows! : state.Welcome?.TileRows);
            var localX = usingInf ? worldX - world.ViewportOriginX : worldX;
            var localY = usingInf ? worldY - world.ViewportOriginY : worldY;
            if (tileRows is not null && localY >= 0 && localY < tileRows.Length && localX >= 0 && localX < tileRows[localY].Length)
            {
                var ch = tileRows[localY][localX];
                if (ch is '$' or 'O' or 'W' or '<' or '>' or 'K' or 'f' or 'F' or 'A' || dist == 0)
                {
                    _network.EnqueueSend(new InteractIntent());
                    return;
                }
            }
        }

        // 7. Caminha 1 passo na direção clicada (diagonal leva o dobro do tempo)
        var dx = Math.Sign(worldX - world.Self.X);
        var dy = Math.Sign(worldY - world.Self.Y);
        if (dx != 0 || dy != 0)
        {
            if (_elapsedSeconds >= _nextHoldMoveAllowedTime)
            {
                _network.EnqueueSend(new MoveIntent(dx, dy));
                _nextHoldMoveAllowedTime = _elapsedSeconds + ((dx != 0 && dy != 0) ? DiagonalMouseMoveIntervalSeconds : NormalMouseMoveIntervalSeconds);
            }
        }
    }

    private string? InspectMapTileTooltip(int worldX, int worldY, WorldSnapshotMessage world, string[] tileRows, int originX = 0, int originY = 0)
    {
        var npc = world.Npcs?.FirstOrDefault(n => n.X == worldX && n.Y == worldY);
        if (npc is not null)
            return $"[NPC] {npc.Name} ({npc.RoleLabel}) - Clique para falar/loja";

        var corpse = world.Corpses?.FirstOrDefault(c => c.X == worldX && c.Y == worldY);
        if (corpse is not null)
            return $"[CORPO PVP] {corpse.OwnerName}: {corpse.Gold}g, {corpse.ItemCount} item(ns) - Clique p/ saquear";

        var battle = world.Battles.FirstOrDefault(b => b.X == worldX && b.Y == worldY);
        if (battle is not null)
            return $"[BATALHA {(battle.IsPvp ? "PVP" : "CO-OP")}] {battle.AllyCount}v{battle.EnemyCount} - Clique p/ entrar";

        var monster = world.Monsters.FirstOrDefault(m =>
            m.InBattleId is null && m.Hp > 0 &&
            WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.EffectiveFootprintW, m.EffectiveFootprintH, worldX, worldY));
        if (monster is not null)
        {
            var tag = monster.Glyph == 'Ω' ? "CHEFE DE RAIDE"
                : (monster.IsChestGuard ? "GUARDIAO DE BAU" : (monster.IsAggressive ? "AGRESSIVO" : "PACIFICO"));
            return $"[{tag}] {monster.Name} Nv.{monster.Level} (Vida {monster.Hp}/{monster.MaxHp}) - Clique p/ lutar";
        }

        var player = world.Players.FirstOrDefault(p => p.Id != world.Self.Id && p.X == worldX && p.Y == worldY);
        if (player is not null)
            return $"[JOGADOR] {player.Name} Nv.{player.Level} ({player.SpecializedClassName})";

        var localX = worldX - originX;
        var localY = worldY - originY;
        if (localY >= 0 && localY < tileRows.Length && localX >= 0 && localX < tileRows[localY].Length)
        {
            var tile = TileGlyphs.FromChar(tileRows[localY][localX]);
            var label = tile switch
            {
                TileType.TreasureChest => "Bau do Tesouro ($) - Clique para abrir",
                TileType.DungeonPortal => "Portal de Masmorra (O) - Clique para entrar/sair",
                TileType.TrapTile => "Armadilha Oculta (!) - Cuidado!",
                TileType.TownFloor => "Vila Segura de Slopia - Clique para andar",
                TileType.PvpGround => "Fronteira PvP Aberta (Perda Parcial!)",
                TileType.Water => "Agua Profunda (Intransponivel)",
                TileType.StoneWall => "Muralha de Pedra",
                TileType.Tree => "Arvore Ancestral",
                TileType.Mountain => "Montanha Rochosa",
                TileType.Swamp => "Pantano Sombrio",
                TileType.Sand => "Dunas do Deserto",
                TileType.Road => "Estrada Real",
                TileType.DungeonFloor => "Piso de Masmorra",
                TileType.Snow => "Tundra Glacial",
                TileType.Lava => "Rio de Lava Ardente (Intransponivel)",
                TileType.RuinsFloor => "Ruinas Arcanas Antigas",
                TileType.AbyssGround => "Solo do Abismo Corrompido",
                TileType.Crystal => "Monolito de Cristal Arcano",
                TileType.Bridge => "Ponte Reforcada",
                TileType.CherryGround => "Bosque de Cerejeiras",
                TileType.MushroomFloor => "Bosque dos Cogumelos",
                TileType.SavannaGrass => "Savana Dourada",
                TileType.GraveyardSoil => "Cemiterio Amaldicoado",
                TileType.JungleFloor => "Selva Tropical",
                TileType.AshGround => "Terras de Cinzas",
                TileType.StairsUp => "Escada Subindo (<) - Pise ou clique para subir de andar (Z+1)",
                TileType.StairsDown => "Escada Descendo (>) - Pise ou clique para descer ao subsolo (Z-1)",
                TileType.Waystone => "Pedra de Teleporte / Waystone (W) - Clique ou [E] para sintonizar e viajar!",
                TileType.DeepWater => "Mar Profundo (Intransponivel)",
                TileType.WoodWall => "Parede de Madeira",
                TileType.HouseFloor => "Piso Interior de Madeira",
                TileType.Fountain => "Fonte / Chafariz Sagrado - [E] Descansar e inspecionar",
                TileType.Campfire => "Fogueira Acesa - [E] Descansar / Inspecionar",
                TileType.Forge => "Fornalha & Bigorna de Ferreiro - Calor da Forja",
                TileType.Monument => "Monumento / Estatua Antiga - [E] Ler inscricao e lore!",
                TileType.Palisade => "Palicada de Aldeia Inimiga",
                TileType.EnemyBanner => "Estandarte de Aldeia Inimiga em Expansao!",
                TileType.CaveFloor => "Chao de Caverna / Trilha de Montanha",
                TileType.CaveWall => "Rocha Subterranea Macica",
                TileType.Cliff => "Penhasco de Cadeia Montanhosa",
                TileType.Altar => "Altar Arcano / Ritual - [E] Inspecionar",
                TileType.FlowerBed => "Jardim de Flores / Glicinias",
                TileType.Door => "Porta / Entrada de Estrutura",
                TileType.MineRail => "Trilhos de Mina Abandonada",
                TileType.Dock => "Cais de Madeira Costeiro",
                TileType.VoidAir => "Ceu Aberto (Andar Elevado)",
                _ => "Planicies de Slopia"
            };
            return $"({worldX},{worldY},Z:{world.CurrentZ}) {label}";
        }

        return null;
    }
}
