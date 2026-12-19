using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using SadColor = SadRogue.Primitives.Color;

namespace Slopia.Client.Graphics;

/// <summary>
/// Motor de Interface GPU 60 FPS no estilo Clássico do Tibia (inspirado em Tibia.pic / Tibia 8.6–11):
/// - Papel de parede granito/pedra texturizado em toda a interface (ZERO visual terminal Caves of Qud!)
/// - Molduras 3D chanfradas reais (luz superior/esquerda + sombra profunda inferior/direita + barra de título rebaixada)
/// - Botões 3D metálicos/pedra em relevo (elevados no normal, iluminados no hover, pressionados quando ativos)
/// - Barras GPU suaves de HP (vermelho Tibia), MP (azul Tibia), EXP (dourado) e BTA com brilho superior
/// - Grade Paperdoll de Equipamentos 3×3 clássica do Tibia na barra lateral direita com sprites reais 32×32 OTSP!
/// </summary>
public sealed class TibiaUiChromeRenderer : IDisposable
{
    public static TibiaUiChromeRenderer? Active { get; private set; }

    public enum TibiaUiIcon : byte
    {
        Heart = 0,
        ManaDrop = 1,
        GoldCoin = 2,
        Backpack = 3,
        CompassRose = 4
    }

    private readonly record struct BoxCmd(int X, int Y, int W, int H, Color Accent, bool HasTitle, bool Recessed);
    private readonly record struct ButtonCmd(int X, int Y, int W, int H, bool IsHovered, bool IsActive, Color Accent);
    private readonly record struct BarCmd(int X, int Y, int W, float Ratio, Color FillColor);
    private readonly record struct DividerCmd(int X, int Y, int W);
    private readonly record struct IconCmd(int X, int Y, int W, int H, TibiaUiIcon Icon);

    private readonly TibiaGraphicsEngine _gfx;
    private readonly Texture2D _stoneTex;
    private readonly Texture2D _heartTex;
    private readonly Texture2D _manaDropTex;
    private readonly Texture2D _goldCoinTex;
    private readonly Texture2D _backpackTex;
    private readonly Texture2D _compassRoseTex;
    private readonly List<BoxCmd> _boxes = new(32);
    private readonly List<ButtonCmd> _buttons = new(96);
    private readonly List<BarCmd> _bars = new(32);
    private readonly List<DividerCmd> _dividers = new(32);
    private readonly List<IconCmd> _icons = new(16);

    private int _cellW = 16;
    private int _cellH = 16;

    // Estado vivo do Paperdoll de Equipamentos 3×3 da barra lateral direita
    private CharacterSheetMessage? _latestSheet;
    private EquipmentSlot? _hoveredEquipSlot;

    public TibiaUiChromeRenderer(GraphicsDevice device, TibiaGraphicsEngine gfx)
    {
        _gfx = gfx;
        _stoneTex = BuildClassicTibiaStoneTexture().ToTexture2D(device);
        _heartTex = BuildHeartIcon().ToTexture2D(device);
        _manaDropTex = BuildManaDropIcon().ToTexture2D(device);
        _goldCoinTex = BuildGoldCoinIcon().ToTexture2D(device);
        _backpackTex = BuildBackpackIcon().ToTexture2D(device);
        _compassRoseTex = BuildCompassRoseIcon().ToTexture2D(device);
        Active = this;
    }

    public void BeginFrame(int cellPixelWidth, int cellPixelHeight, CharacterSheetMessage? sheet)
    {
        _cellW = Math.Max(8, cellPixelWidth);
        _cellH = Math.Max(8, cellPixelHeight);
        _latestSheet = sheet;
        _boxes.Clear();
        _buttons.Clear();
        _bars.Clear();
        _dividers.Clear();
        _icons.Clear();
    }

    public void SetHoveredEquipSlot(EquipmentSlot? slot) => _hoveredEquipSlot = slot;

    public void AddIcon(int x, int y, TibiaUiIcon icon, int spanW = 1, int spanH = 1) =>
        _icons.Add(new IconCmd(x, y, Math.Max(1, spanW), Math.Max(1, spanH), icon));

    public void AddBox(int x, int y, int w, int h, SadColor accent, bool hasTitle, bool recessed = false) =>
        _boxes.Add(new BoxCmd(x, y, w, h, ToXna(accent), hasTitle, recessed));

    public void AddButton(int x, int y, int w, int h, bool isHovered, bool isActive, SadColor accent) =>
        _buttons.Add(new ButtonCmd(x, y, w, h, isHovered, isActive, ToXna(accent)));

    public void AddBar(int x, int y, int w, float ratio, SadColor fillColor) =>
        _bars.Add(new BarCmd(x, y, w, Math.Clamp(ratio, 0f, 1f), ToXna(fillColor)));

    public void AddDivider(int x, int y, int w) =>
        _dividers.Add(new DividerCmd(x, y, w));

    public void DrawChrome(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        var px = _gfx.Terrain.WhitePixelTexture;

        // 1. Papel de parede clássico de pedra/ardósia do Tibia preenchendo todo o quadro da interface
        DrawTiledStone(sb, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(214, 214, 220));

        // 2. Janelas e Painéis 3D chanfrados estilo Tibia
        foreach (var b in _boxes)
        {
            var r = new Rectangle(b.X * _cellW, b.Y * _cellH, b.W * _cellW, b.H * _cellH);
            if (r.Width <= 2 || r.Height <= 2) continue;

            if (b.Recessed)
            {
                sb.Draw(px, r, new Color(22, 24, 28, 245));
                DrawBevelInset(sb, px, r);
                continue;
            }

            // Interior texturizado de pedra clássica do Tibia
            DrawTiledStone(sb, r, Color.White);

            // Barra de título rebaixada estilo Tibia (quando há título)
            if (b.HasTitle && r.Height > _cellH + 4)
            {
                var headerRect = new Rectangle(r.X + 2, r.Y + 2, Math.Max(1, r.Width - 4), Math.Max(4, _cellH - 2));
                sb.Draw(px, headerRect, new Color(34, 36, 42, 228));
                sb.Draw(px, new Rectangle(headerRect.X, headerRect.Y, headerRect.Width, 1), new Color(96, 98, 106, 160));
                sb.Draw(px, new Rectangle(headerRect.X, headerRect.Bottom - 1, headerRect.Width, 1), new Color(16, 16, 20, 235));
                sb.Draw(px, new Rectangle(headerRect.X, headerRect.Bottom, headerRect.Width, 1), new Color(102, 104, 112, 120));
            }

            // Moldura 3D chanfrada clássica (contorno externo escuro + luz NW + sombra SE + acento sutil)
            var topLit = BlendAccent(new Color(128, 128, 134), b.Accent, 0.22f);
            var innerLit = BlendAccent(new Color(98, 98, 104), b.Accent, 0.16f);
            var botShad = new Color(34, 34, 38);
            var deepOut = new Color(14, 14, 18);

            // Contorno externo 1px preto
            DrawRectOutline(sb, px, r, deepOut, 1);
            // Chanfro superior/esquerdo iluminado (2px)
            sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, Math.Max(1, r.Width - 2), 1), topLit);
            sb.Draw(px, new Rectangle(r.X + 1, r.Y + 2, Math.Max(1, r.Width - 3), 1), innerLit);
            sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, 1, Math.Max(1, r.Height - 2)), topLit);
            sb.Draw(px, new Rectangle(r.X + 2, r.Y + 2, 1, Math.Max(1, r.Height - 3)), innerLit);
            // Chanfro inferior/direito sombreado (2px)
            sb.Draw(px, new Rectangle(r.X + 2, r.Bottom - 2, Math.Max(1, r.Width - 3), 1), botShad);
            sb.Draw(px, new Rectangle(r.Right - 2, r.Y + 2, 1, Math.Max(1, r.Height - 3)), botShad);
            // Rebites metálicos discretos nos 4 cantos (acabamento clássico Tibia.pic!)
            var rivetHi = new Color(164, 166, 174, 210);
            var rivetLo = new Color(24, 24, 30, 220);
            sb.Draw(px, new Rectangle(r.X + 3, r.Y + 3, 2, 2), rivetHi);
            sb.Draw(px, new Rectangle(r.Right - 5, r.Y + 3, 2, 2), rivetHi);
            sb.Draw(px, new Rectangle(r.X + 3, r.Bottom - 5, 2, 2), rivetLo);
            sb.Draw(px, new Rectangle(r.Right - 5, r.Bottom - 5, 2, 2), rivetLo);
        }

        // 3. Divisórias gravadas em baixo-relevo (sulco de pedra 2px)
        foreach (var d in _dividers)
        {
            var x0 = d.X * _cellW;
            var y0 = d.Y * _cellH + (_cellH / 2);
            var w = d.W * _cellW;
            sb.Draw(px, new Rectangle(x0, y0 - 1, w, 1), new Color(22, 22, 26, 235));
            sb.Draw(px, new Rectangle(x0, y0, w, 1), new Color(114, 114, 122, 175));
        }

        // 4. Botões 3D metálicos/pedra estilo Tibia (elevados no normal, dourados no hover, rebaixados quando ativos!)
        foreach (var btn in _buttons)
        {
            var r = new Rectangle(btn.X * _cellW + 1, btn.Y * _cellH + 1, Math.Max(4, btn.W * _cellW - 2), Math.Max(4, btn.H * _cellH - 2));
            var face = btn.IsHovered
                ? new Color(92, 90, 82)
                : (btn.IsActive ? new Color(56, 58, 66) : new Color(72, 74, 80));

            sb.Draw(px, r, face);
            // Sutil gradiente vertical no botão
            sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, Math.Max(1, r.Width - 2), Math.Max(1, r.Height / 3)),
                new Color(255, 255, 255, btn.IsActive ? 10 : 24));
            sb.Draw(px, new Rectangle(r.X + 1, r.Bottom - Math.Max(1, r.Height / 3) - 1, Math.Max(1, r.Width - 2), Math.Max(1, r.Height / 3)),
                new Color(0, 0, 0, 32));

            DrawRectOutline(sb, px, r, new Color(18, 18, 22), 1);
            var hi = btn.IsHovered ? new Color(214, 190, 122) : new Color(138, 140, 148);
            var lo = new Color(30, 32, 38);

            if (btn.IsActive)
            {
                // Botão pressionado (chanfro invertido!)
                sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, Math.Max(1, r.Width - 2), 1), lo);
                sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, 1, Math.Max(1, r.Height - 2)), lo);
                sb.Draw(px, new Rectangle(r.X + 1, r.Bottom - 2, Math.Max(1, r.Width - 2), 1), hi);
                sb.Draw(px, new Rectangle(r.Right - 2, r.Y + 1, 1, Math.Max(1, r.Height - 2)), hi);
            }
            else
            {
                // Botão elevado estilo Tibia
                sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, Math.Max(1, r.Width - 2), 1), hi);
                sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, 1, Math.Max(1, r.Height - 2)), hi);
                sb.Draw(px, new Rectangle(r.X + 1, r.Bottom - 2, Math.Max(1, r.Width - 2), 1), lo);
                sb.Draw(px, new Rectangle(r.Right - 2, r.Y + 1, 1, Math.Max(1, r.Height - 2)), lo);
            }
        }

        // 5. Barras GPU suaves estilo Tibia (HP vermelho, MP azul, EXP ouro, BTA)
        foreach (var bar in _bars)
        {
            var r = new Rectangle(bar.X * _cellW + 2, bar.Y * _cellH + 3, Math.Max(8, bar.W * _cellW - 4), Math.Max(6, _cellH - 6));
            sb.Draw(px, r, new Color(20, 22, 26));
            DrawBevelInset(sb, px, r);

            var innerW = Math.Max(0, r.Width - 4);
            var innerH = Math.Max(2, r.Height - 4);
            var fillW = bar.Ratio > 0f ? Math.Max(2, (int)MathF.Round(innerW * bar.Ratio)) : 0;
            if (fillW > 0)
            {
                var fillRect = new Rectangle(r.X + 2, r.Y + 2, fillW, innerH);
                sb.Draw(px, fillRect, bar.FillColor);
                sb.Draw(px, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, Math.Max(1, innerH / 3)),
                    new Color(255, 255, 255, 76));
                sb.Draw(px, new Rectangle(fillRect.X, fillRect.Bottom - Math.Max(1, innerH / 3), fillRect.Width, Math.Max(1, innerH / 3)),
                    new Color(0, 0, 0, 72));
            }
        }

        // 6. Ícones GPU nítidos estilo Tibia (Coração HP, Gota MP, Moedas, Mochila e Rosa dos Ventos!)
        foreach (var ic in _icons)
        {
            var tex = ic.Icon switch
            {
                TibiaUiIcon.Heart => _heartTex,
                TibiaUiIcon.ManaDrop => _manaDropTex,
                TibiaUiIcon.GoldCoin => _goldCoinTex,
                TibiaUiIcon.Backpack => _backpackTex,
                _ => _compassRoseTex
            };
            var boxW = ic.W * _cellW;
            var boxH = ic.H * _cellH;
            var sz = Math.Max(12, Math.Min(boxW, boxH) - (ic.Icon == TibiaUiIcon.CompassRose ? 2 : 4));
            var dx = ic.X * _cellW + (boxW - sz) / 2;
            var dy = ic.Y * _cellH + (boxH - sz) / 2;
            sb.Draw(tex, new Rectangle(dx, dy, sz, sz), Color.White);
        }
    }

    /// <summary>
    /// Desenha o Paperdoll Clássico de Equipamentos 3×3 do Tibia na barra lateral direita em 60 FPS GPU:
    /// slots rebaixados com sprites reais 32×32 OTSP de Elmo, Amuleto, Relíquia, Arma, Armadura, Escudo, Anel, Calças e Botas!
    /// </summary>
    public void DrawRightSidebarEquipmentGrid(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        var px = _gfx.Terrain.WhitePixelTexture;
        var cols = 3;
        var rows = 3;
        var pad = 4;
        var slotSize = Math.Min((pixelWidth - pad * (cols + 1)) / cols, (pixelHeight - pad * (rows + 1)) / rows);
        if (slotSize < 16) return;

        var startX = (pixelWidth - (slotSize * cols + pad * (cols - 1))) / 2;
        var startY = (pixelHeight - (slotSize * rows + pad * (rows - 1))) / 2;

        EquipmentSlot[,] layout =
        {
            { EquipmentSlot.Amulet, EquipmentSlot.Helmet, EquipmentSlot.Ring2 },
            { EquipmentSlot.MainHand, EquipmentSlot.Armor, EquipmentSlot.OffHand },
            { EquipmentSlot.Ring1, EquipmentSlot.Pants, EquipmentSlot.Boots }
        };

        var equipped = _latestSheet?.Equipped;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var slot = layout[r, c];
                var sx = startX + c * (slotSize + pad);
                var sy = startY + r * (slotSize + pad);
                var rect = new Rectangle(sx, sy, slotSize, slotSize);

                // Poço rebaixado clássico do Tibia (#24262B) com borda 3D invertida
                var isHov = _hoveredEquipSlot == slot;
                sb.Draw(px, rect, isHov ? new Color(54, 56, 64) : new Color(28, 30, 36));
                DrawBevelInset(sb, px, rect);

                ItemInstance? item = null;
                if (equipped is not null)
                    equipped.TryGetValue(slot, out item);

                if (item is not null)
                {
                    // Brilho sutil de raridade no fundo do slot
                    var rarityTint = item.Rarity switch
                    {
                        ItemRarity.Mitico => new Color(240, 72, 128, 52),
                        ItemRarity.Lendario => new Color(246, 198, 62, 48),
                        ItemRarity.Epico => new Color(186, 98, 242, 40),
                        ItemRarity.Raro => new Color(76, 168, 244, 34),
                        ItemRarity.Incomum => new Color(78, 206, 108, 28),
                        _ => Color.Transparent
                    };
                    if (rarityTint.A > 0)
                        sb.Draw(px, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), rarityTint);

                    var itemBp = item.Sprite ??= Slopia.Core.Sprites.GameSpriteGenerator.GenerateAndVerifyItemSprite(item);
                    var itemTex = _gfx.ItemSprites.GetOrSynthesize(itemBp);
                    var iconPad = Math.Max(2, slotSize / 10);
                    var iconDst = new Rectangle(rect.X + iconPad, rect.Y + iconPad, rect.Width - iconPad * 2, rect.Height - iconPad * 2);
                    sb.Draw(itemTex, iconDst, Color.White);
                }
                else
                {
                    // Silhueta discreta do slot vazio estilo Tibia
                    DrawEmptySlotSilhouette(sb, px, rect, slot);
                }

                if (isHov)
                    DrawRectOutline(sb, px, rect, new Color(238, 202, 92), 1);
            }
        }
    }

    public Texture2D HeartTexture => _heartTex;
    public Texture2D ManaDropTexture => _manaDropTex;

    public static EquipmentSlot? PickEquipSlotAtNormalized(float normX, float normY)
    {
        if (normX < 0f || normX >= 1f || normY < 0f || normY >= 1f)
            return null;
        var col = Math.Clamp((int)(normX * 3f), 0, 2);
        var row = Math.Clamp((int)(normY * 3f), 0, 2);
        return (row, col) switch
        {
            (0, 0) => EquipmentSlot.Amulet,
            (0, 1) => EquipmentSlot.Helmet,
            (0, 2) => EquipmentSlot.Ring2,
            (1, 0) => EquipmentSlot.MainHand,
            (1, 1) => EquipmentSlot.Armor,
            (1, 2) => EquipmentSlot.OffHand,
            (2, 0) => EquipmentSlot.Ring1,
            (2, 1) => EquipmentSlot.Pants,
            _ => EquipmentSlot.Boots
        };
    }

    private void DrawTiledStone(SpriteBatch sb, Rectangle area, Color tint)
    {
        const int tile = 64;
        for (var y = area.Y; y < area.Bottom; y += tile)
        {
            var h = Math.Min(tile, area.Bottom - y);
            for (var x = area.X; x < area.Right; x += tile)
            {
                var w = Math.Min(tile, area.Right - x);
                sb.Draw(_stoneTex, new Rectangle(x, y, w, h), new Rectangle(0, 0, w, h), tint);
            }
        }
    }

    private static void DrawBevelInset(SpriteBatch sb, Texture2D px, Rectangle r)
    {
        sb.Draw(px, new Rectangle(r.X, r.Y, r.Width, 1), new Color(14, 14, 18));
        sb.Draw(px, new Rectangle(r.X, r.Y, 1, r.Height), new Color(14, 14, 18));
        sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, Math.Max(1, r.Width - 2), 1), new Color(24, 24, 30));
        sb.Draw(px, new Rectangle(r.X + 1, r.Y + 1, 1, Math.Max(1, r.Height - 2)), new Color(24, 24, 30));
        sb.Draw(px, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), new Color(110, 112, 120));
        sb.Draw(px, new Rectangle(r.Right - 1, r.Y, 1, r.Height), new Color(110, 112, 120));
    }

    private static void DrawRectOutline(SpriteBatch sb, Texture2D px, Rectangle r, Color col, int t)
    {
        sb.Draw(px, new Rectangle(r.X, r.Y, r.Width, t), col);
        sb.Draw(px, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
        sb.Draw(px, new Rectangle(r.X, r.Y, t, r.Height), col);
        sb.Draw(px, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
    }

    private static void DrawEmptySlotSilhouette(SpriteBatch sb, Texture2D px, Rectangle r, EquipmentSlot slot)
    {
        var col = new Color(64, 68, 78, 175);
        var cx = r.Center.X;
        var cy = r.Center.Y;
        var u = Math.Max(2, r.Width / 8);

        switch (slot)
        {
            case EquipmentSlot.Helmet:
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u * 2, u * 4, u * 3), col);
                sb.Draw(px, new Rectangle(cx - u, cy + u, u * 2, u), col);
                break;
            case EquipmentSlot.Armor:
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u * 2, u * 4, u * 4), col);
                sb.Draw(px, new Rectangle(cx - u * 3, cy - u * 2, u, u * 2), col);
                sb.Draw(px, new Rectangle(cx + u * 2, cy - u * 2, u, u * 2), col);
                break;
            case EquipmentSlot.MainHand:
                for (var i = -2; i <= 2; i++)
                    sb.Draw(px, new Rectangle(cx + i * u - u / 2, cy - i * u - u / 2, u, u), col);
                sb.Draw(px, new Rectangle(cx - u * 2, cy + u, u * 2, u), col);
                break;
            case EquipmentSlot.OffHand:
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u * 2, u * 4, u * 3), col);
                sb.Draw(px, new Rectangle(cx - u, cy + u, u * 2, u), col);
                break;
            case EquipmentSlot.Pants:
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u * 2, u * 4, u), col);
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u, u + 1, u * 3), col);
                sb.Draw(px, new Rectangle(cx + u - 1, cy - u, u + 1, u * 3), col);
                break;
            case EquipmentSlot.Boots:
                sb.Draw(px, new Rectangle(cx - u * 2, cy - u, u + 1, u * 2), col);
                sb.Draw(px, new Rectangle(cx + u - 1, cy - u, u + 1, u * 2), col);
                sb.Draw(px, new Rectangle(cx - u * 2, cy + u, u * 2, u), col);
                sb.Draw(px, new Rectangle(cx, cy + u, u * 2, u), col);
                break;
            case EquipmentSlot.Amulet:
                sb.Draw(px, new Rectangle(cx - u, cy - u * 2, u * 2, u), col);
                sb.Draw(px, new Rectangle(cx - u, cy, u * 2, u * 2), col);
                break;
            case EquipmentSlot.Ring1:
            case EquipmentSlot.Ring2:
            default:
                DrawRectOutline(sb, px, new Rectangle(cx - u * 2, cy - u * 2, u * 4, u * 4), col, Math.Max(2, u / 2));
                break;
        }
    }

    private static TibiaPixelCanvas BuildClassicTibiaStoneTexture()
    {
        // Textura clássica de pedra/granito cinza-ardósia do Tibia (64×64 seamless!)
        var c = new TibiaPixelCanvas(64, 64);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var h1 = TibiaPixelCanvas.PixelHash(x / 2, y / 2, 1337) % 15;
                var h2 = TibiaPixelCanvas.PixelHash(x, y, 7331) % 7;
                var baseVal = 62 + (h1 - 7) + (h2 - 3);
                // Sutil granulado de blocos de pedra clássicos do Tibia
                var mortar = ((y % 16) == 0 || ((x + (y / 16) * 8) % 32) == 0) ? -5 : 0;
                var v = Math.Clamp(baseVal + mortar, 44, 82);
                c.SetPixel(x, y, new Color(v, v + 1, v + 4, 255));
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildHeartIcon()
    {
        var c = new TibiaPixelCanvas(12, 12);
        string[] mask =
        [
            "............",
            "..###..###..",
            ".####..####.",
            ".##########.",
            ".##########.",
            "..########..",
            "...######...",
            "....####....",
            ".....##.....",
            "............",
            "............",
            "............"
        ];
        for (var y = 0; y < 12; y++)
            for (var x = 0; x < 12; x++)
                if (mask[y][x] == '#')
                    c.SetPixel(x, y, y <= 3 ? new Color(255, 118, 118) : (y <= 6 ? new Color(220, 42, 42) : new Color(148, 20, 20)));
        c.AddOutlineInRect(0, 0, 12, 12, new Color(24, 10, 12));
        return c;
    }

    private static TibiaPixelCanvas BuildManaDropIcon()
    {
        var c = new TibiaPixelCanvas(12, 12);
        string[] mask =
        [
            ".....##.....",
            "....####....",
            "...######...",
            "..########..",
            "..########..",
            ".##########.",
            ".##########.",
            "..########..",
            "...######...",
            "............",
            "............",
            "............"
        ];
        for (var y = 0; y < 12; y++)
            for (var x = 0; x < 12; x++)
                if (mask[y][x] == '#')
                    c.SetPixel(x, y, x <= 5 && y <= 5 ? new Color(132, 198, 255) : (y <= 6 ? new Color(56, 122, 242) : new Color(28, 66, 168)));
        c.AddOutlineInRect(0, 0, 12, 12, new Color(12, 16, 32));
        return c;
    }

    private static TibiaPixelCanvas BuildGoldCoinIcon()
    {
        var c = new TibiaPixelCanvas(12, 12);
        c.FillCircle(6, 6, 4.3f, new Color(214, 164, 34));
        c.FillCircle(5, 5, 3.0f, new Color(252, 222, 88));
        c.FillRect(5, 4, 2, 4, new Color(182, 126, 22));
        c.SetPixel(4, 4, Color.White);
        c.AddOutlineInRect(0, 0, 12, 12, new Color(34, 24, 12));
        return c;
    }

    private static TibiaPixelCanvas BuildBackpackIcon()
    {
        var c = new TibiaPixelCanvas(12, 12);
        c.FillRect(3, 3, 6, 7, new Color(138, 86, 44));
        c.FillRect(4, 2, 4, 2, new Color(102, 62, 30));
        c.FillRect(3, 4, 6, 2, new Color(172, 114, 62));
        c.FillRect(5, 6, 2, 2, new Color(238, 198, 72)); // Fivela dourada
        c.AddOutlineInRect(1, 1, 10, 10, new Color(26, 18, 14));
        return c;
    }

    private static TibiaPixelCanvas BuildCompassRoseIcon()
    {
        var c = new TibiaPixelCanvas(32, 32);
        var bronzeDark = new Color(76, 56, 32);
        var bronzeMid = new Color(148, 114, 58);
        var goldHi = new Color(234, 198, 106);
        var bg = new Color(34, 36, 44);
        var outline = new Color(16, 16, 22);

        // Anel externo metálico clássico da bússola do Tibia
        c.FillCircle(16, 16, 14.5f, bronzeDark);
        c.FillCircle(16, 16, 13.0f, bronzeMid);
        c.FillCircle(16, 16, 11.2f, bg);

        // Pontas diagonais menores (NE/NW/SE/SW)
        for (var i = 1; i <= 7; i++)
        {
            c.SetPixel(16 - i, 16 - i, bronzeMid);
            c.SetPixel(16 + i, 16 - i, bronzeMid);
            c.SetPixel(16 - i, 16 + i, bronzeDark);
            c.SetPixel(16 + i, 16 + i, bronzeDark);
        }

        // Pontas cardinais N/S/E/W (ponta Norte vermelha/dourada destacada!)
        for (var d = 0; d < 10; d++)
        {
            var halfW = Math.Max(0, (10 - d) / 4);
            // Norte (vermelho rubi + brilho)
            for (var x = -halfW; x <= halfW; x++)
                c.SetPixel(16 + x, 15 - d, x <= 0 ? new Color(232, 64, 58) : new Color(156, 32, 32));
            // Sul
            for (var x = -halfW; x <= halfW; x++)
                c.SetPixel(16 + x, 16 + d, x <= 0 ? goldHi : bronzeDark);
            // Oeste
            for (var y = -halfW; y <= halfW; y++)
                c.SetPixel(15 - d, 16 + y, y <= 0 ? goldHi : bronzeDark);
            // Leste
            for (var y = -halfW; y <= halfW; y++)
                c.SetPixel(16 + d, 16 + y, y <= 0 ? goldHi : bronzeDark);
        }

        // Pino central dourado
        c.FillCircle(16, 16, 2.3f, goldHi);
        c.SetPixel(15, 15, Color.White);
        c.AddOutlineInRect(0, 0, 32, 32, outline);
        return c;
    }

    private static Color ToXna(SadColor c) => new(c.R, c.G, c.B, c.A);

    private static Color BlendAccent(Color a, Color b, float t) => new(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t),
        (byte)255);

    public void Dispose()
    {
        if (Active == this) Active = null;
        _stoneTex.Dispose();
        _heartTex.Dispose();
        _manaDropTex.Dispose();
        _goldCoinTex.Dispose();
        _backpackTex.Dispose();
        _compassRoseTex.Dispose();
    }
}
