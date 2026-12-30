using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.UI;

/// <summary>
/// Modal aberto ao clicar com o botão direito sobre qualquer slot da Hotbar:
/// permite escolher a Skill (Árvore ou Item Equipado) / Item Consumível do slot
/// e personalizar livremente o atalho de teclado associado a esse slot.
/// </summary>
public sealed class HotbarSlotConfigModalController
{
    public bool IsOpen { get; private set; }
    public int EditingSlotIndex { get; private set; }
    public bool IsCapturingKey { get; private set; }
    private int _activeCategory; // 0 = Skills, 1 = Itens
    private int _scrollOffset;
    private int _prevWheel;

    private Rectangle _panelRect;
    private Rectangle _closeBtnRect;
    private Rectangle _keybindBtnRect;
    private Rectangle _clearBtnRect;
    private Rectangle _tabSkillsRect;
    private Rectangle _tabItemsRect;
    private readonly List<(Rectangle Rect, HotbarSlotKind Kind, string TargetId)> _optionHits = [];

    public void Open(int slotIndex)
    {
        if (slotIndex is < 0 or >= 8)
            return;
        EditingSlotIndex = slotIndex;
        IsOpen = true;
        IsCapturingKey = false;
        _scrollOffset = 0;
        _prevWheel = Mouse.GetState().ScrollWheelValue;
    }

    public void Close()
    {
        IsOpen = false;
        IsCapturingKey = false;
    }

    public string? GetHoveredSkillId(MouseState mouse)
    {
        if (!IsOpen)
            return null;
        for (var i = 0; i < _optionHits.Count; i++)
        {
            var opt = _optionHits[i];
            if (opt.Kind == HotbarSlotKind.Skill && opt.Rect.Contains(mouse.X, mouse.Y))
                return opt.TargetId;
        }
        return null;
    }

    public HoveredItemTooltipTarget? GetHoveredItem(MouseState mouse)
    {
        if (!IsOpen)
            return null;
        for (var i = 0; i < _optionHits.Count; i++)
        {
            var opt = _optionHits[i];
            if (opt.Kind == HotbarSlotKind.ItemTemplate && opt.Rect.Contains(mouse.X, mouse.Y))
                return new HoveredItemTooltipTarget(opt.TargetId, RolledSkillIds: null, Quantity: 1, IsEquipped: false, IsShopOffer: false);
        }
        return null;
    }

    public IWirePacket? HandleInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        MouseState prevMouse,
        TibiaClientHudState hud)
    {
        if (!IsOpen)
            return null;

        // Modo de captura de nova tecla para o atalho da Hotbar
        if (IsCapturingKey)
        {
            if (IsNewKeyPress(kb, prevKb, Keys.Escape))
            {
                IsCapturingKey = false;
                return null;
            }

            foreach (var key in kb.GetPressedKeys())
            {
                if (prevKb.IsKeyDown(key))
                    continue;
                if (TibiaClientHudState.IsAllowedHotbarKey(key))
                {
                    IsCapturingKey = false;
                    return hud.SetHotbarSlotKey(EditingSlotIndex, key);
                }
            }
            return null;
        }

        if (IsNewKeyPress(kb, prevKb, Keys.Escape))
        {
            Close();
            return null;
        }

        var wheelDelta = mouse.ScrollWheelValue - _prevWheel;
        _prevWheel = mouse.ScrollWheelValue;
        if (wheelDelta != 0 && _panelRect.Contains(mouse.X, mouse.Y))
            _scrollOffset = Math.Max(0, _scrollOffset - Math.Sign(wheelDelta));

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        if (!leftClick)
            return null;

        if (!_panelRect.Contains(mouse.X, mouse.Y) || _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            Close();
            return null;
        }

        if (_keybindBtnRect.Contains(mouse.X, mouse.Y))
        {
            IsCapturingKey = true;
            return null;
        }

        if (_clearBtnRect.Contains(mouse.X, mouse.Y))
        {
            var pkt = hud.SetHotbarSlotBinding(EditingSlotIndex, HotbarSlotKind.Empty, string.Empty);
            Close();
            return pkt;
        }

        if (_tabSkillsRect.Contains(mouse.X, mouse.Y))
        {
            _activeCategory = 0;
            _scrollOffset = 0;
            return null;
        }

        if (_tabItemsRect.Contains(mouse.X, mouse.Y))
        {
            _activeCategory = 1;
            _scrollOffset = 0;
            return null;
        }

        for (var i = 0; i < _optionHits.Count; i++)
        {
            var opt = _optionHits[i];
            if (opt.Rect.Contains(mouse.X, mouse.Y))
            {
                var pkt = hud.SetHotbarSlotBinding(EditingSlotIndex, opt.Kind, opt.TargetId);
                Close();
                return pkt;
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
        int viewportH)
    {
        if (!IsOpen)
            return;

        _optionHits.Clear();
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 170));

        var pw = Math.Min(700, Math.Max(600, viewportW - 80));
        var ph = Math.Min(540, Math.Max(460, viewportH - 80));
        var px = (viewportW - pw) / 2;
        var py = (viewportH - ph) / 2;
        _panelRect = new Rectangle(px, py, pw, ph);

        DrawPanel(sb, sprites, px, py, pw, ph, new Color(20, 23, 32), new Color(224, 184, 96));

        var mouse = Mouse.GetState();
        font.DrawOutlined(sb, $"CONFIGURAR HOTBAR - SLOT {EditingSlotIndex + 1}", px + 16, py + 14, new Color(255, 224, 140), scale: 2);

        _closeBtnRect = new Rectangle(px + pw - 114, py + 10, 98, 30);
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(115, 38, 44) : new Color(72, 28, 34), new Color(225, 105, 105));
        font.DrawOutlined(sb, "FECHAR", _closeBtnRect.X + 20, _closeBtnRect.Y + 9, Color.White, scale: 1);

        // Seção de Atalho de Teclado
        var slot = EditingSlotIndex < hud.Hotbar.Count
            ? hud.Hotbar[EditingSlotIndex]
            : new HotbarSlotBinding((byte)EditingSlotIndex, HotbarSlotKind.Empty, string.Empty, TibiaClientHudState.GetDefaultHotbarKey(EditingSlotIndex));
        var effectiveKey = slot.BoundKey == Keys.None ? TibiaClientHudState.GetDefaultHotbarKey(EditingSlotIndex) : slot.BoundKey;
        var keyLbl = TibiaClientHudState.FormatKeyLabel(effectiveKey);

        _keybindBtnRect = new Rectangle(px + 16, py + 50, pw - 196, 38);
        var keyHover = _keybindBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _keybindBtnRect.X, _keybindBtnRect.Y, _keybindBtnRect.Width, _keybindBtnRect.Height,
            IsCapturingKey ? new Color(92, 74, 24) : (keyHover ? new Color(52, 62, 84) : new Color(34, 39, 52)),
            IsCapturingKey ? new Color(255, 224, 110) : new Color(135, 175, 225));
        var keyBtnText = IsCapturingKey
            ? "PRESSIONE A NOVA TECLA... [ESC CANCELA]"
            : $"ATALHO: [{keyLbl}] (CLIQUE P/ ALTERAR)";
        font.DrawOutlined(sb, keyBtnText, _keybindBtnRect.X + 12, _keybindBtnRect.Y + 13,
            IsCapturingKey ? new Color(255, 238, 150) : Color.White, scale: 1);

        _clearBtnRect = new Rectangle(_keybindBtnRect.Right + 10, py + 50, 154, 38);
        var clearHover = _clearBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _clearBtnRect.X, _clearBtnRect.Y, _clearBtnRect.Width, _clearBtnRect.Height,
            clearHover ? new Color(96, 42, 46) : new Color(58, 30, 34), new Color(210, 110, 110));
        font.DrawOutlined(sb, "LIMPAR SLOT", _clearBtnRect.X + 26, _clearBtnRect.Y + 13, new Color(255, 200, 200), scale: 1);

        // Abas: Skills Disponiveis vs Itens Consumiveis
        var tabW = (pw - 40) / 2;
        _tabSkillsRect = new Rectangle(px + 16, py + 98, tabW, 30);
        _tabItemsRect = new Rectangle(_tabSkillsRect.Right + 8, py + 98, tabW, 30);
        DrawPanel(sb, sprites, _tabSkillsRect.X, _tabSkillsRect.Y, _tabSkillsRect.Width, _tabSkillsRect.Height,
            _activeCategory == 0 ? new Color(56, 52, 34) : new Color(30, 33, 44),
            _activeCategory == 0 ? new Color(240, 200, 105) : new Color(90, 96, 114));
        font.DrawOutlined(sb, "SKILLS DESBLOQUEADAS", _tabSkillsRect.X + 24, _tabSkillsRect.Y + 9,
            _activeCategory == 0 ? new Color(255, 230, 145) : new Color(185, 195, 215), scale: 1);

        DrawPanel(sb, sprites, _tabItemsRect.X, _tabItemsRect.Y, _tabItemsRect.Width, _tabItemsRect.Height,
            _activeCategory == 1 ? new Color(36, 62, 48) : new Color(30, 33, 44),
            _activeCategory == 1 ? new Color(125, 240, 160) : new Color(90, 96, 114));
        font.DrawOutlined(sb, "POCOES E RUNAS", _tabItemsRect.X + 46, _tabItemsRect.Y + 9,
            _activeCategory == 1 ? new Color(155, 252, 180) : new Color(185, 195, 215), scale: 1);

        // Lista rolável de opções
        var listRect = new Rectangle(px + 16, py + 136, pw - 32, ph - 174);
        DrawPanel(sb, sprites, listRect.X, listRect.Y, listRect.Width, listRect.Height, new Color(14, 16, 22), new Color(80, 88, 108));

        var entries = BuildEntries(hud);
        const int rowH = 48;
        var maxVisible = Math.Max(1, (listRect.Height - 12) / rowH);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, Math.Max(0, entries.Count - maxVisible));

        if (entries.Count == 0)
        {
            var emptyMsg = _activeCategory == 0
                ? "Nenhuma skill ativa desbloqueada ainda. Aloque nos na Arvore [K]!"
                : "Nenhum item consumivel encontrado na mochila.";
            font.DrawOutlined(sb, emptyMsg, listRect.X + 14, listRect.Y + 20, new Color(185, 195, 215), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxVisible && (_scrollOffset + i) < entries.Count; i++)
            {
                var entry = entries[_scrollOffset + i];
                var ry = listRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(listRect.X + 6, ry, listRect.Width - 12, rowH - 4);
                _optionHits.Add((rowRect, entry.Kind, entry.TargetId));

                var isCurrent = slot.Kind == entry.Kind && string.Equals(slot.TargetId, entry.TargetId, StringComparison.Ordinal);
                var hovered = rowRect.Contains(mouse.X, mouse.Y);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height,
                    isCurrent ? new Color(42, 74, 52) : (hovered ? new Color(48, 56, 76) : new Color(26, 30, 40)),
                    isCurrent ? new Color(130, 245, 160) : (hovered ? new Color(235, 200, 115) : new Color(74, 80, 98)));

                if (entry.Kind == HotbarSlotKind.Skill && hud.Content.Skills.TryGetValue(entry.TargetId, out var sk))
                {
                    var (vfxSheet, vfxSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(sk.Visual);
                    sb.Draw(vfxSheet, new Rectangle(rowRect.X + 4, rowRect.Y + 3, 32, 32), vfxSrc0, Color.White);
                }
                else if (entry.Kind == HotbarSlotKind.ItemTemplate && hud.Content.Items.TryGetValue(entry.TargetId, out var it))
                {
                    sb.Draw(sprites.GetItemTexture(it.SpriteItemId), new Rectangle(rowRect.X + 4, rowRect.Y + 3, 32, 32), Color.White);
                }

                font.DrawOutlined(sb, entry.Label, rowRect.X + 46, rowRect.Y + 6, isCurrent ? new Color(160, 255, 185) : Color.White, scale: 1);
                font.DrawOutlined(sb, entry.SubLabel, rowRect.X + 46, rowRect.Y + 24, new Color(170, 185, 210), scale: 1);
            }
        }

        font.DrawOutlined(sb, "Scroll: Rolar lista | Clique: Equipar no slot | Teclas aceitas: F1-F12, 0-9, R,T,Y,G,H,V,B,N,X...", px + 16, py + ph - 22, new Color(155, 168, 192), scale: 1);
    }

    private List<(HotbarSlotKind Kind, string TargetId, string Label, string SubLabel)> BuildEntries(TibiaClientHudState hud)
    {
        var list = new List<(HotbarSlotKind, string, string, string)>();
        if (_activeCategory == 0)
        {
            foreach (var sid in hud.GetAllAvailableCastableSkillIds())
            {
                if (!hud.Content.Skills.TryGetValue(sid, out var sk))
                    continue;
                var originTag = sk.Scope == SkillScope.Item ? "[ITEM EQUIPADO]" : "[ARVORE]";
                var name = hud.Content.Glossary.Resolve(sk.NameKey);
                var sub = $"{originTag}  Custo: {sk.ResourceCost}  |  CD: {sk.CooldownMs / 1000.0:F1}s  |  Alcance: {sk.RangeSqm} sqm";
                list.Add((HotbarSlotKind.Skill, sid, name, sub));
            }
        }
        else
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var it in hud.BackpackItems)
            {
                if (!seen.Add(it.TemplateId))
                    continue;
                if (!hud.Content.Items.TryGetValue(it.TemplateId, out var tmpl) || tmpl.Slot != EquipmentSlotKind.Consumable)
                    continue;
                var qty = hud.BackpackItems.Where(b => b.TemplateId == tmpl.Id).Sum(b => b.Quantity);
                var name = $"{hud.Content.Glossary.Resolve(tmpl.NameKey)} (x{qty})";
                var eff = tmpl.RestoreHpAmount > 0
                    ? $"Cura +{tmpl.RestoreHpAmount} Vida"
                    : (tmpl.RestoreResourceAmount > 0 ? $"Restaura +{tmpl.RestoreResourceAmount} Energia" : "Runa Tatica");
                list.Add((HotbarSlotKind.ItemTemplate, tmpl.Id, name, eff));
            }
        }
        return list;
    }

    private static bool IsNewKeyPress(KeyboardState kb, KeyboardState prevKb, Keys key) =>
        kb.IsKeyDown(key) && !prevKb.IsKeyDown(key);

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        var rect = new Rectangle(x, y, w, h);
        var lum = (fill.R + fill.G + fill.B) / 3;
        if (lum < 24)
            TibiaUiTheme.DrawSunkenBox(sb, sprites, rect, new Color(32, 32, 32));
        else
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, lum < 36 ? TibiaUiTheme.PanelBg : fill);
        if (border.R > 170 || border.G > 190)
            TibiaUiTheme.DrawInnerOutline(sb, sprites, new Rectangle(x + 1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2)), border * 0.65f);
    }
}
