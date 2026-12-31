using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.UI;

/// <summary>
/// Modal interativo de Loja de NPC (Compra e Venda por categoria de itens na Área de Comércio).
/// </summary>
public sealed class NpcShopModalController
{
    private int _buyScroll;
    private int _sellScroll;
    private int _prevWheel;

    private Rectangle _panelRect;
    private Rectangle _closeBtnRect;
    private Rectangle _buyListRect;
    private Rectangle _sellListRect;

    private readonly List<(Rectangle Buy1Rect, Rectangle Buy5Rect, Rectangle Buy20Rect, string TemplateId)> _buyHits = [];
    private readonly List<(Rectangle SellRect, string InstanceId, int Qty)> _sellHits = [];
    private readonly List<(Rectangle RowRect, HoveredItemTooltipTarget Target)> _itemHoverHits = [];

    public HoveredItemTooltipTarget? GetHoveredItem(MouseState mouse)
    {
        for (var i = 0; i < _itemHoverHits.Count; i++)
        {
            if (_itemHoverHits[i].RowRect.Contains(mouse.X, mouse.Y))
                return _itemHoverHits[i].Target;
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
        var shop = hud.ActiveNpcShop;
        if (shop is null)
            return null;

        if (kb.IsKeyDown(Keys.Escape) && !prevKb.IsKeyDown(Keys.Escape))
        {
            hud.CloseNpcShop();
            return null;
        }

        var wheelDelta = mouse.ScrollWheelValue - _prevWheel;
        _prevWheel = mouse.ScrollWheelValue;
        if (wheelDelta != 0)
        {
            if (_buyListRect.Contains(mouse.X, mouse.Y))
                _buyScroll = Math.Max(0, _buyScroll - Math.Sign(wheelDelta));
            else if (_sellListRect.Contains(mouse.X, mouse.Y))
                _sellScroll = Math.Max(0, _sellScroll - Math.Sign(wheelDelta));
        }

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        if (!leftClick)
            return null;

        if (!_panelRect.Contains(mouse.X, mouse.Y) || _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            hud.CloseNpcShop();
            return null;
        }

        for (var i = 0; i < _buyHits.Count; i++)
        {
            var h = _buyHits[i];
            if (h.Buy1Rect.Contains(mouse.X, mouse.Y))
                return new NpcShopActionIntentPacket(shop.NpcId, ActionKind: 1, h.TemplateId, Quantity: 1);
            if (!h.Buy5Rect.IsEmpty && h.Buy5Rect.Contains(mouse.X, mouse.Y))
                return new NpcShopActionIntentPacket(shop.NpcId, ActionKind: 1, h.TemplateId, Quantity: 5);
            if (!h.Buy20Rect.IsEmpty && h.Buy20Rect.Contains(mouse.X, mouse.Y))
                return new NpcShopActionIntentPacket(shop.NpcId, ActionKind: 1, h.TemplateId, Quantity: 20);
        }

        for (var i = 0; i < _sellHits.Count; i++)
        {
            var h = _sellHits[i];
            if (h.SellRect.Contains(mouse.X, mouse.Y))
                return new NpcShopActionIntentPacket(shop.NpcId, ActionKind: 2, h.InstanceId, Quantity: (ushort)Math.Clamp(h.Qty, 1, 100));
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
        var shop = hud.ActiveNpcShop;
        if (shop is null)
            return;

        _buyHits.Clear();
        _sellHits.Clear();
        _itemHoverHits.Clear();

        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 170));

        var pw = Math.Clamp(viewportW - 120, 740, 960);
        var ph = Math.Clamp(viewportH - 110, 480, 660);
        var px = (viewportW - pw) / 2;
        var py = (viewportH - ph) / 2;
        _panelRect = new Rectangle(px, py, pw, ph);

        var stall = WorldZonesAndTradeLayout.FindStallByNpcId(shop.NpcId);
        var accent = stall is not null ? ParseHexColor(stall.CategoryColorHex, new Color(240, 200, 105)) : new Color(240, 200, 105);
        DrawPanel(sb, sprites, px, py, pw, ph, new Color(20, 22, 30), accent);

        var mouse = Mouse.GetState();
        font.DrawOutlined(sb, shop.ShopTitle, px + 16, py + 12, accent, scale: 2);

        var freeCap = Math.Max(0, hud.MaxCapacityOz - hud.CurrentWeightOz);
        font.DrawOutlined(sb, $"Seu Ouro: {hud.Gold}g  |  Cap Livre: {freeCap}/{hud.MaxCapacityOz}oz  |  Mochila: {hud.BackpackItems.Count}/{EconomyPvpAndWorldRules.MaxBackpackSlots}", px + 16, py + 40, new Color(255, 226, 130), scale: 1);

        _closeBtnRect = new Rectangle(px + pw - 118, py + 12, 102, 30);
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(115, 38, 44) : new Color(72, 28, 34), new Color(225, 105, 105));
        font.DrawOutlined(sb, "FECHAR", _closeBtnRect.X + 20, _closeBtnRect.Y + 9, Color.White, scale: 1);

        var listTop = py + 66;
        var listH = ph - 102;
        var colW = (pw - 44) / 2;
        _buyListRect = new Rectangle(px + 16, listTop + 20, colW, listH - 20);
        _sellListRect = new Rectangle(_buyListRect.Right + 12, listTop + 20, colW, listH - 20);

        font.DrawOutlined(sb, "COMPRAR DO VENDEDOR", _buyListRect.X, listTop, new Color(135, 245, 175), scale: 1);
        font.DrawOutlined(sb, "VENDER DA SUA MOCHILA", _sellListRect.X, listTop, new Color(255, 210, 130), scale: 1);

        DrawPanel(sb, sprites, _buyListRect.X, _buyListRect.Y, _buyListRect.Width, _buyListRect.Height, new Color(14, 16, 22), new Color(85, 118, 95));
        DrawPanel(sb, sprites, _sellListRect.X, _sellListRect.Y, _sellListRect.Width, _sellListRect.Height, new Color(14, 16, 22), new Color(128, 105, 72));

        const int rowH = 50;
        var maxRows = Math.Max(1, (_buyListRect.Height - 12) / rowH);

        // Coluna Esquerda: Comprar
        _buyScroll = Math.Clamp(_buyScroll, 0, Math.Max(0, shop.Offers.Count - maxRows));
        for (var i = 0; i < maxRows && (_buyScroll + i) < shop.Offers.Count; i++)
        {
            var offer = shop.Offers[_buyScroll + i];
            var ry = _buyListRect.Y + 6 + (i * rowH);
            var rowRect = new Rectangle(_buyListRect.X + 6, ry, _buyListRect.Width - 12, rowH - 4);
            DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, new Color(24, 28, 38), new Color(72, 82, 102));

            hud.Content.Items.TryGetValue(offer.ItemTemplateId, out var tmpl);
            var itemName = tmpl is not null ? hud.Content.Glossary.Resolve(tmpl.NameKey) : offer.ItemTemplateId;
            if (tmpl is not null)
            {
                var iconRect = new Rectangle(rowRect.X + 5, rowRect.Y + 6, 34, 34);
                DrawPanel(sb, sprites, iconRect.X, iconRect.Y, iconRect.Width, iconRect.Height, new Color(18, 20, 28), ItemTooltipHelper.GetRarityColor(tmpl.Rarity));
                sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(iconRect.X + 2, iconRect.Y + 2, 30, 30), Color.White);
            }

            var shortName = itemName.Length > 26 ? itemName[..26] : itemName;
            font.DrawOutlined(sb, shortName, rowRect.X + 44, rowRect.Y + 6, Color.White, scale: 1);
            var effectSuffix = tmpl is null
                ? ""
                : tmpl.RestoreHpAmount > 0 && tmpl.RestoreResourceAmount > 0
                    ? $" | +{tmpl.RestoreHpAmount}HP +{tmpl.RestoreResourceAmount}MP"
                    : tmpl.RestoreHpAmount > 0
                        ? $" | +{tmpl.RestoreHpAmount} HP"
                        : tmpl.RestoreResourceAmount > 0
                            ? $" | +{tmpl.RestoreResourceAmount} MP"
                            : "";
            var statsTxt = tmpl is not null
                ? $"{offer.BuyPriceGold}g | {tmpl.WeightOz}oz{effectSuffix}"
                : $"{offer.BuyPriceGold}g";
            font.DrawOutlined(sb, statsTxt, rowRect.X + 44, rowRect.Y + 24, hud.Gold >= offer.BuyPriceGold ? new Color(255, 224, 120) : new Color(255, 115, 115), scale: 1);

            var isConsumable = tmpl is not null && tmpl.Slot == EquipmentSlotKind.Consumable;
            var buy1Rect = new Rectangle(rowRect.Right - 64, rowRect.Y + 8, 58, 28);
            var buy5Rect = isConsumable ? new Rectangle(buy1Rect.X - 36, rowRect.Y + 8, 32, 28) : Rectangle.Empty;
            var buy20Rect = isConsumable ? new Rectangle(buy5Rect.X - 40, rowRect.Y + 8, 36, 28) : Rectangle.Empty;
            _buyHits.Add((buy1Rect, buy5Rect, buy20Rect, offer.ItemTemplateId));
            _itemHoverHits.Add((rowRect, new HoveredItemTooltipTarget(offer.ItemTemplateId, RolledSkillIds: null, Quantity: 1, IsEquipped: false, IsShopOffer: true)));

            var canBuy1 = hud.Gold >= offer.BuyPriceGold;
            DrawBtn(sb, font, sprites, buy1Rect, "x1", canBuy1, positive: true, mouse);
            if (isConsumable)
            {
                DrawBtn(sb, font, sprites, buy5Rect, "x5", hud.Gold >= offer.BuyPriceGold * 5, positive: true, mouse);
                DrawBtn(sb, font, sprites, buy20Rect, "x20", hud.Gold >= offer.BuyPriceGold * 20, positive: true, mouse);
            }
        }

        // Coluna Direita: Vender itens compatíveis da mochila
        var sellable = hud.BackpackItems
            .Where(it => hud.Content.Items.TryGetValue(it.TemplateId, out var t) && (stall is null || stall.AcceptedSlots.Contains(t.Slot)))
            .ToList();

        _sellScroll = Math.Clamp(_sellScroll, 0, Math.Max(0, sellable.Count - maxRows));
        if (sellable.Count == 0)
        {
            font.DrawOutlined(sb, "Nenhum item desta categoria na mochila.", _sellListRect.X + 12, _sellListRect.Y + 18, new Color(165, 175, 195), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxRows && (_sellScroll + i) < sellable.Count; i++)
            {
                var item = sellable[_sellScroll + i];
                var ry = _sellListRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(_sellListRect.X + 6, ry, _sellListRect.Width - 12, rowH - 4);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, new Color(26, 28, 36), new Color(82, 78, 96));

                var tmpl = hud.Content.Items[item.TemplateId];
                var (_, sellUnit) = EconomyPvpAndWorldRules.QuoteNpcItemPrices(tmpl.BaseGoldValue, 10, 10, 0);
                var itemName = hud.Content.Glossary.Resolve(tmpl.NameKey);
                var sellIconRect = new Rectangle(rowRect.X + 5, rowRect.Y + 6, 34, 34);
                DrawPanel(sb, sprites, sellIconRect.X, sellIconRect.Y, sellIconRect.Width, sellIconRect.Height, new Color(18, 20, 28), ItemTooltipHelper.GetRarityColor(tmpl.Rarity));
                sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(sellIconRect.X + 2, sellIconRect.Y + 2, 30, 30), Color.White);

                var label = item.Quantity > 1 ? $"{itemName} (x{item.Quantity})" : itemName;
                if (label.Length > 26) label = label[..26];
                font.DrawOutlined(sb, label, rowRect.X + 44, rowRect.Y + 6, Color.White, scale: 1);
                font.DrawOutlined(sb, $"Venda: +{sellUnit}g un.", rowRect.X + 44, rowRect.Y + 24, new Color(145, 245, 170), scale: 1);

                var sellRect = new Rectangle(rowRect.Right - 72, rowRect.Y + 8, 66, 28);
                _sellHits.Add((sellRect, item.InstanceId, 1));
                _itemHoverHits.Add((rowRect, new HoveredItemTooltipTarget(item.TemplateId, item.RolledSkillIds, item.Quantity, IsEquipped: false, IsShopOffer: false)));
                DrawBtn(sb, font, sprites, sellRect, "VENDER", enabled: true, positive: false, mouse);
            }
        }

        font.DrawOutlined(sb, "Scroll: Rolar | Clique em [COMPRAR] ou [VENDER] | [ESC] Fechar loja", px + 16, py + ph - 22, new Color(165, 180, 205), scale: 1);
    }

    public static Color ParseHexColor(string hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        var s = hex.TrimStart('#');
        if (s.Length == 6 &&
            byte.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return new Color(r, g, b);
        }
        return fallback;
    }

    private static void DrawBtn(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, bool enabled, bool positive, MouseState mouse)
    {
        var hover = enabled && rect.Contains(mouse.X, mouse.Y);
        var bg = !enabled
            ? new Color(34, 36, 44)
            : positive
                ? (hover ? new Color(46, 128, 72) : new Color(32, 90, 52))
                : (hover ? new Color(132, 98, 36) : new Color(92, 68, 26));
        var border = !enabled
            ? new Color(75, 80, 92)
            : positive ? new Color(130, 245, 165) : new Color(245, 205, 105);
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        var tw = font.MeasureWidth(label, 1);
        font.DrawOutlined(sb, label, rect.X + ((rect.Width - tw) / 2), rect.Y + 9, enabled ? Color.White : new Color(120, 125, 138), scale: 1);
    }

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
