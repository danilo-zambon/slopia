using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Contracts;

namespace Slopia.Client.UI;

/// <summary>
/// Modal Clássico Estilo Tibia de Waystones (WorldGen v3):
/// - Filtra por Todas / Cidades / Dungeons;
/// - Exibe nome, bioma, faixa de nível e coordenadas de todas as Waystones desbloqueadas;
/// - Permite viajar para qualquer Waystone desbloqueada ao interagir com uma Waystone física (<= 4 SQMs)
///   e oferece o botão dedicado "Retornar à Capital" com cooldown quando longe de uma Waystone!
/// </summary>
public sealed class WaystoneModalController
{
    public bool IsOpen { get; private set; }
    private byte _filterTab; // 0 = Todas, 1 = Cidades, 2 = Dungeons
    private int _scrollOffset;
    private int _prevWheel;

    private Rectangle _panelRect;
    private Rectangle _closeBtnRect;
    private Rectangle _tabAllRect;
    private Rectangle _tabCitiesRect;
    private Rectangle _tabDungeonsRect;
    private Rectangle _returnCapitalBtnRect;
    private Rectangle _listViewportRect;
    private readonly List<(Rectangle TeleportBtnRect, string WaystoneId)> _teleportHits = [];

    public void Open()
    {
        IsOpen = true;
        _scrollOffset = 0;
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Close() => IsOpen = false;

    public static bool IsPlayerNearAnyWaystone(TibiaClientHudState hud)
    {
        if (!hud.Entities.TryGetValue(hud.SelfEntityId, out var self))
            return false;

        foreach (var b in hud.WorldBanners)
        {
            if (b.Kind is 0 or 1 &&
                b.Position.Z == self.LogicalPos.Z &&
                b.Position.ChebyshevDistance2D(self.LogicalPos) <= 4)
            {
                return true;
            }
        }

        foreach (var ws in hud.UnlockedWaystones)
        {
            if (ws.Position.Z == self.LogicalPos.Z &&
                ws.Position.ChebyshevDistance2D(self.LogicalPos) <= 4)
            {
                return true;
            }
        }

        return false;
    }

    public IWirePacket? HandleInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        MouseState prevMouse,
        TibiaClientHudState hud,
        double nowSec)
    {
        if (!IsOpen)
            return null;

        if ((kb.IsKeyDown(Keys.Escape) && !prevKb.IsKeyDown(Keys.Escape)) ||
            (kb.IsKeyDown(Keys.G) && !prevKb.IsKeyDown(Keys.G)))
        {
            Close();
            return null;
        }

        var wheelDelta = mouse.ScrollWheelValue - _prevWheel;
        _prevWheel = mouse.ScrollWheelValue;
        if (wheelDelta != 0 && _listViewportRect.Contains(mouse.X, mouse.Y))
            _scrollOffset = Math.Max(0, _scrollOffset - Math.Sign(wheelDelta));

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        if (!leftClick)
            return null;

        if (!_panelRect.Contains(mouse.X, mouse.Y) || _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            Close();
            return null;
        }

        if (_tabAllRect.Contains(mouse.X, mouse.Y)) { _filterTab = 0; _scrollOffset = 0; return null; }
        if (_tabCitiesRect.Contains(mouse.X, mouse.Y)) { _filterTab = 1; _scrollOffset = 0; return null; }
        if (_tabDungeonsRect.Contains(mouse.X, mouse.Y)) { _filterTab = 2; _scrollOffset = 0; return null; }

        if (_returnCapitalBtnRect.Contains(mouse.X, mouse.Y))
        {
            if (nowSec >= hud.ReturnCapitalCooldownUntilSec)
            {
                Close();
                return new TeleportToWaystoneIntentPacket("ws_city_0_0", SourceWaystoneTile: null, IsReturnToCapitalShortcut: true);
            }
            return null;
        }

        var nearPhysical = IsPlayerNearAnyWaystone(hud);
        for (var i = 0; i < _teleportHits.Count; i++)
        {
            if (_teleportHits[i].TeleportBtnRect.Contains(mouse.X, mouse.Y))
            {
                if (!nearPhysical)
                    return null;
                var targetId = _teleportHits[i].WaystoneId;
                Close();
                return new TeleportToWaystoneIntentPacket(targetId, SourceWaystoneTile: null, IsReturnToCapitalShortcut: false);
            }
        }

        return null;
    }

    public void Draw(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int viewportW,
        int viewportH,
        double nowSec)
    {
        if (!IsOpen)
            return;

        // Fundo escurecido
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 155));

        var panelW = Math.Min(640, viewportW - 40);
        var panelH = Math.Min(500, viewportH - 50);
        var px = (viewportW - panelW) / 2;
        var py = (viewportH - panelH) / 2;
        _panelRect = new Rectangle(px, py, panelW, panelH);

        TibiaUiTheme.DrawDialogWindow(sb, font, sprites, _panelRect,
            $"WAYSTONES - {hud.ActiveRegionName} (Nv.{hud.ActiveRegionLevelMin}-{hud.ActiveRegionLevelMax})",
            titleScale: 1);

        _closeBtnRect = new Rectangle(px + panelW - 28, py + 4, 20, 18);
        var mouse = Mouse.GetState();
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, _closeBtnRect, "X",
            active: false, hovered: _closeBtnRect.Contains(mouse.X, mouse.Y), textColor: new Color(255, 130, 130));

        // Sub-cabeçalho com Seed do Mundo + Status da Waystone física
        var nearPhysical = IsPlayerNearAnyWaystone(hud);
        var infoY = py + 36;
        var seedText = hud.WorldSeed != 0 ? $"Seed: {hud.WorldSeed}" : "Seed: Padrao";
        font.DrawOutlined(sb, seedText, px + 14, infoY, TibiaUiTheme.TextMuted, scale: 1);

        var modeHint = nearPhysical
            ? "Perto de uma Waystone: clique em TELEPORTAR para viajar!"
            : "Aproxime-se de qualquer Waystone fisica (<=4 SQMs) para viajar livremente.";
        font.DrawOutlined(sb, modeHint, px + 14, infoY + 14,
            nearPhysical ? new Color(110, 245, 165) : new Color(255, 210, 110), scale: 1);

        // Abas de filtro (Todas / Cidades / Dungeons)
        var tabY = infoY + 34;
        var tabW = 112;
        _tabAllRect = new Rectangle(px + 12, tabY, tabW, 24);
        _tabCitiesRect = new Rectangle(px + 12 + tabW + 6, tabY, tabW, 24);
        _tabDungeonsRect = new Rectangle(px + 12 + ((tabW + 6) * 2), tabY, tabW, 24);

        var totalCount = hud.UnlockedWaystones.Count;
        var cityCount = hud.UnlockedWaystones.Count(w => w.Kind == 0);
        var dngCount = hud.UnlockedWaystones.Count(w => w.Kind == 1);

        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, _tabAllRect, $"TODAS ({totalCount})",
            active: _filterTab == 0, hovered: _tabAllRect.Contains(mouse.X, mouse.Y));
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, _tabCitiesRect, $"CIDADES ({cityCount})",
            active: _filterTab == 1, hovered: _tabCitiesRect.Contains(mouse.X, mouse.Y), textColor: TibiaUiTheme.TextGold);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, _tabDungeonsRect, $"DUNGEONS ({dngCount})",
            active: _filterTab == 2, hovered: _tabDungeonsRect.Contains(mouse.X, mouse.Y), textColor: new Color(215, 155, 255));

        // Botão "Retornar à Capital" (atalho opcional com cooldown — Opção 2.A!)
        var remCapSec = Math.Max(0, (int)Math.Ceiling(hud.ReturnCapitalCooldownUntilSec - nowSec));
        var retW = Math.Max(148, panelW - (12 + ((tabW + 6) * 3) + 18));
        _returnCapitalBtnRect = new Rectangle(px + panelW - retW - 12, tabY, retW, 24);
        var retLabel = remCapSec > 0 ? $"CAPITAL ({remCapSec / 60}m{remCapSec % 60:D2}s)" : "RETORNAR CAPITAL";
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, _returnCapitalBtnRect, retLabel,
            active: remCapSec == 0, hovered: remCapSec == 0 && _returnCapitalBtnRect.Contains(mouse.X, mouse.Y),
            activeFill: new Color(36, 74, 88),
            textColor: remCapSec == 0 ? new Color(130, 240, 255) : TibiaUiTheme.TextMuted);

        // Lista rolável de Waystones desbloqueadas
        var listTop = tabY + 32;
        var listH = panelH - (listTop - py) - 16;
        _listViewportRect = new Rectangle(px + 12, listTop, panelW - 24, listH);
        TibiaUiTheme.DrawSunkenBox(sb, sprites, _listViewportRect, new Color(24, 26, 32));

        var filtered = hud.UnlockedWaystones
            .Where(w => _filterTab == 0 || (_filterTab == 1 && w.Kind == 0) || (_filterTab == 2 && w.Kind == 1))
            .ToList();

        _teleportHits.Clear();
        const int rowH = 46;
        var maxVisible = Math.Max(1, (listH - 8) / rowH);
        var maxScroll = Math.Max(0, filtered.Count - maxVisible);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScroll);

        if (filtered.Count == 0)
        {
            font.DrawOutlined(sb, "Nenhuma Waystone descoberta nesta categoria ainda.", _listViewportRect.X + 16, _listViewportRect.Y + 18, TibiaUiTheme.TextMuted, scale: 1);
            font.DrawOutlined(sb, "Explore novas cidades e entradas de dungeons: desbloqueia ao chegar perto!", _listViewportRect.X + 16, _listViewportRect.Y + 36, TibiaUiTheme.TextMuted, scale: 1);
            return;
        }

        for (var i = 0; i < maxVisible && (i + _scrollOffset) < filtered.Count; i++)
        {
            var ws = filtered[i + _scrollOffset];
            var ry = _listViewportRect.Y + 4 + (i * rowH);
            var rowRect = new Rectangle(_listViewportRect.X + 6, ry, _listViewportRect.Width - 12, rowH - 4);
            var rowFill = (i % 2 == 0) ? new Color(34, 36, 44) : new Color(29, 31, 38);
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rowRect, rowFill);

            var isCity = ws.Kind == 0;
            var badgeText = isCity ? "[CIDADE]" : "[DUNGEON]";
            var badgeColor = isCity ? TibiaUiTheme.TextGold : new Color(215, 145, 255);
            font.DrawOutlined(sb, badgeText, rowRect.X + 8, rowRect.Y + 6, badgeColor, scale: 1);
            var badgeW = font.MeasureWidth(badgeText, 1);
            font.DrawOutlined(sb, ws.DisplayName, rowRect.X + 14 + badgeW, rowRect.Y + 6, Color.White, scale: 1);

            var biomeName = ((BiomeKind)ws.Biome).ToString();
            var sub = $"Nv. recomendado: {ws.RecommendedLevel}  |  Bioma: {biomeName}  |  Pos: ({ws.Position.X}, {ws.Position.Y})";
            font.DrawOutlined(sb, sub, rowRect.X + 8, rowRect.Y + 23, TibiaUiTheme.TextMuted, scale: 1);

            var tpRect = new Rectangle(rowRect.Right - 114, rowRect.Y + 8, 104, 26);
            _teleportHits.Add((tpRect, ws.WaystoneId));
            TibiaUiTheme.DrawTibiaButton(sb, font, sprites, tpRect,
                nearPhysical ? "TELEPORTAR" : "BLOQUEADO",
                active: nearPhysical,
                hovered: nearPhysical && tpRect.Contains(mouse.X, mouse.Y),
                activeFill: new Color(36, 80, 62),
                textColor: nearPhysical ? new Color(165, 255, 200) : TibiaUiTheme.TextMuted);
        }
    }
}
