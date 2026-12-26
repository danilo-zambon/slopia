using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Contracts;

namespace Slopia.Client.UI;

/// <summary>
/// Modal de configuração do Combate Automático e Auto-Poções:
/// - Ligar/Desligar Combate Automático (lança skills na ordem configurada sempre que possível);
/// - Organizar a ordem de prioridade das skills (Subir / Descer / Remover / Adicionar);
/// - Ligar/Desligar separadamente Auto-Poção de Vida e Auto-Poção de Mana/Energia + limiar em %.
/// </summary>
public sealed class AutoCombatModalController
{
    public bool IsOpen { get; private set; }
    private int _leftScroll;
    private int _rightScroll;
    private int _prevWheel;

    private Rectangle _panelRect;
    private Rectangle _closeBtnRect;
    private Rectangle _toggleCombatRect;
    private Rectangle _toggleLootRect;
    private Rectangle _toggleHpRect;
    private Rectangle _hpMinusRect;
    private Rectangle _hpPlusRect;
    private Rectangle _toggleMpRect;
    private Rectangle _mpMinusRect;
    private Rectangle _mpPlusRect;
    private Rectangle _leftListRect;
    private Rectangle _rightListRect;

    private readonly List<(Rectangle UpRect, Rectangle DownRect, Rectangle RemoveRect, int Index, string SkillId)> _queueRowHits = [];
    private readonly List<(Rectangle AddRect, string SkillId)> _availRowHits = [];
    private readonly List<(Rectangle RowRect, string SkillId)> _skillHoverHits = [];

    public string? GetHoveredSkillId(MouseState mouse)
    {
        if (!IsOpen)
            return null;
        for (var i = 0; i < _skillHoverHits.Count; i++)
        {
            if (_skillHoverHits[i].RowRect.Contains(mouse.X, mouse.Y))
                return _skillHoverHits[i].SkillId;
        }
        return null;
    }

    public void Toggle()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
            _prevWheel = Mouse.GetState().ScrollWheelValue;
    }

    public void Close() => IsOpen = false;

    public IWirePacket? HandleInput(
        KeyboardState kb,
        KeyboardState prevKb,
        MouseState mouse,
        MouseState prevMouse,
        TibiaClientHudState hud)
    {
        if (!IsOpen)
            return null;

        if (IsNewKeyPress(kb, prevKb, Keys.Escape) || IsNewKeyPress(kb, prevKb, Keys.O))
        {
            Close();
            return null;
        }

        var wheelDelta = mouse.ScrollWheelValue - _prevWheel;
        _prevWheel = mouse.ScrollWheelValue;
        if (wheelDelta != 0)
        {
            if (_leftListRect.Contains(mouse.X, mouse.Y))
                _leftScroll = Math.Max(0, _leftScroll - Math.Sign(wheelDelta));
            else if (_rightListRect.Contains(mouse.X, mouse.Y))
                _rightScroll = Math.Max(0, _rightScroll - Math.Sign(wheelDelta));
        }

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        if (!leftClick)
            return null;

        if (!_panelRect.Contains(mouse.X, mouse.Y) || _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            Close();
            return null;
        }

        if (_toggleCombatRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoCombat();
        if (_toggleLootRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoLoot();
        if (_toggleHpRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoHpPotion();
        if (_hpMinusRect.Contains(mouse.X, mouse.Y))
            return hud.AdjustHpPotionThreshold(-5);
        if (_hpPlusRect.Contains(mouse.X, mouse.Y))
            return hud.AdjustHpPotionThreshold(5);
        if (_toggleMpRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoMpPotion();
        if (_mpMinusRect.Contains(mouse.X, mouse.Y))
            return hud.AdjustMpPotionThreshold(-5);
        if (_mpPlusRect.Contains(mouse.X, mouse.Y))
            return hud.AdjustMpPotionThreshold(5);

        for (var i = 0; i < _queueRowHits.Count; i++)
        {
            var r = _queueRowHits[i];
            if (r.UpRect.Contains(mouse.X, mouse.Y))
                return hud.MoveAutoCombatSkill(r.Index, -1);
            if (r.DownRect.Contains(mouse.X, mouse.Y))
                return hud.MoveAutoCombatSkill(r.Index, 1);
            if (r.RemoveRect.Contains(mouse.X, mouse.Y))
                return hud.RemoveAutoCombatSkill(r.SkillId);
        }

        for (var i = 0; i < _availRowHits.Count; i++)
        {
            var r = _availRowHits[i];
            if (r.AddRect.Contains(mouse.X, mouse.Y))
                return hud.AddAutoCombatSkill(r.SkillId);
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

        _queueRowHits.Clear();
        _availRowHits.Clear();
        _skillHoverHits.Clear();
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 175));

        var pw = Math.Min(940, Math.Max(760, viewportW - 60));
        var ph = Math.Min(610, Math.Max(500, viewportH - 60));
        var px = (viewportW - pw) / 2;
        var py = (viewportH - ph) / 2;
        _panelRect = new Rectangle(px, py, pw, ph);

        DrawPanel(sb, sprites, px, py, pw, ph, new Color(20, 23, 32), new Color(224, 184, 96));

        var mouse = Mouse.GetState();
        var cfg = hud.AutoCombatConfig;

        font.DrawOutlined(sb, "COMBATE, POCOES E LOOT AUTOMATICO", px + 16, py + 14, new Color(255, 224, 140), scale: 2);

        _closeBtnRect = new Rectangle(px + pw - 134, py + 10, 118, 30);
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(115, 38, 44) : new Color(72, 28, 34), new Color(225, 105, 105));
        font.DrawOutlined(sb, "FECHAR [O]", _closeBtnRect.X + 14, _closeBtnRect.Y + 9, Color.White, scale: 1);

        // Linha 1: Switches independentes (Combate Auto + Auto-Loot)
        var topY = py + 52;
        var halfW = (pw - 42) / 2;
        var mpStartX = px + 16 + halfW + 10;

        _toggleCombatRect = new Rectangle(px + 16, topY, halfW, 38);
        DrawToggleButton(sb, font, sprites, _toggleCombatRect,
            cfg.AutoCombatEnabled ? "COMBATE AUTO: LIGADO" : "COMBATE AUTO: DESLIGADO",
            cfg.AutoCombatEnabled, new Color(36, 98, 56), new Color(130, 245, 160), mouse);

        _toggleLootRect = new Rectangle(mpStartX, topY, halfW, 38);
        DrawToggleButton(sb, font, sprites, _toggleLootRect,
            cfg.AutoLootEnabled ? "AUTO-LOOT: LIGADO (Saque auto)" : "AUTO-LOOT: DESLIGADO (Clique p/ ligar)",
            cfg.AutoLootEnabled, new Color(108, 82, 24), new Color(255, 220, 105), mouse);

        var potY = topY + 46;

        // Bloco Auto-Poção de Vida
        _toggleHpRect = new Rectangle(px + 16, potY, halfW - 116, 36);
        DrawToggleButton(sb, font, sprites, _toggleHpRect,
            cfg.AutoHpPotionEnabled ? $"AUTO VIDA: ON ({cfg.HpPotionThresholdPercent}%)" : $"AUTO VIDA: OFF ({cfg.HpPotionThresholdPercent}%)",
            cfg.AutoHpPotionEnabled, new Color(118, 38, 42), new Color(255, 130, 130), mouse);

        _hpMinusRect = new Rectangle(_toggleHpRect.Right + 6, potY, 52, 36);
        _hpPlusRect = new Rectangle(_hpMinusRect.Right + 6, potY, 52, 36);
        DrawSmallButton(sb, font, sprites, _hpMinusRect, "-5%", mouse);
        DrawSmallButton(sb, font, sprites, _hpPlusRect, "+5%", mouse);

        // Bloco Auto-Poção de Mana/Energia
        _toggleMpRect = new Rectangle(mpStartX, potY, halfW - 116, 36);
        DrawToggleButton(sb, font, sprites, _toggleMpRect,
            cfg.AutoMpPotionEnabled ? $"AUTO MANA: ON ({cfg.MpPotionThresholdPercent}%)" : $"AUTO MANA: OFF ({cfg.MpPotionThresholdPercent}%)",
            cfg.AutoMpPotionEnabled, new Color(38, 72, 128), new Color(130, 205, 255), mouse);

        _mpMinusRect = new Rectangle(_toggleMpRect.Right + 6, potY, 52, 36);
        _mpPlusRect = new Rectangle(_mpMinusRect.Right + 6, potY, 52, 36);
        DrawSmallButton(sb, font, sprites, _mpMinusRect, "-5%", mouse);
        DrawSmallButton(sb, font, sprites, _mpPlusRect, "+5%", mouse);

        // Colunas de Fila de Prioridade vs Skills Disponíveis
        var listTop = potY + 58;
        var listH = ph - (listTop - py) - 34;
        _leftListRect = new Rectangle(px + 16, listTop, halfW, listH);
        _rightListRect = new Rectangle(mpStartX, listTop, halfW, listH);

        font.DrawOutlined(sb, "ORDEM DE LANCAMENTO (PRIORIDADE)", _leftListRect.X, listTop - 18, new Color(255, 224, 140), scale: 1);
        font.DrawOutlined(sb, "SKILLS DISPONIVEIS (+ADD)", _rightListRect.X, listTop - 18, new Color(150, 230, 255), scale: 1);

        DrawPanel(sb, sprites, _leftListRect.X, _leftListRect.Y, _leftListRect.Width, _leftListRect.Height, new Color(14, 16, 22), new Color(145, 120, 68));
        DrawPanel(sb, sprites, _rightListRect.X, _rightListRect.Y, _rightListRect.Width, _rightListRect.Height, new Color(14, 16, 22), new Color(85, 118, 165));

        const int rowH = 44;
        var maxRows = Math.Max(1, (listH - 12) / rowH);

        // Esquerda: Fila ordenada de skills
        var queue = cfg.SkillPriorityOrder;
        _leftScroll = Math.Clamp(_leftScroll, 0, Math.Max(0, queue.Count - maxRows));
        if (queue.Count == 0)
        {
            font.DrawOutlined(sb, "Nenhuma skill na fila automatica.", _leftListRect.X + 12, _leftListRect.Y + 18, new Color(165, 175, 195), scale: 1);
            font.DrawOutlined(sb, "Adicione skills na lista ao lado ->", _leftListRect.X + 12, _leftListRect.Y + 36, new Color(140, 155, 180), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxRows && (_leftScroll + i) < queue.Count; i++)
            {
                var qIdx = _leftScroll + i;
                var sid = queue[qIdx];
                var ry = _leftListRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(_leftListRect.X + 6, ry, _leftListRect.Width - 12, rowH - 4);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, new Color(26, 30, 42), new Color(80, 88, 108));

                var name = hud.Content.Skills.TryGetValue(sid, out var sk) ? hud.Content.Glossary.Resolve(sk.NameKey) : sid;
                if (sk is not null)
                    sb.Draw(sprites.GetProceduralSkillVfxSheet(sk.Visual), new Rectangle(rowRect.X + 4, rowRect.Y + 3, 28, 28), new Rectangle(0, 0, 64, 64), Color.White);

                var label = $"#{qIdx + 1} {name}";
                if (label.Length > 24) label = label[..24];
                font.DrawOutlined(sb, label, rowRect.X + 38, rowRect.Y + 11, Color.White, scale: 1);

                var remRect = new Rectangle(rowRect.Right - 30, rowRect.Y + 4, 26, 26);
                var downRect = new Rectangle(remRect.X - 30, rowRect.Y + 4, 26, 26);
                var upRect = new Rectangle(downRect.X - 30, rowRect.Y + 4, 26, 26);
                _queueRowHits.Add((upRect, downRect, remRect, qIdx, sid));
                _skillHoverHits.Add((rowRect, sid));

                DrawSmallButton(sb, font, sprites, upRect, "^", mouse);
                DrawSmallButton(sb, font, sprites, downRect, "v", mouse);
                DrawSmallButton(sb, font, sprites, remRect, "X", mouse, danger: true);
            }
        }

        // Direita: Skills disponíveis (desbloqueadas na árvore + itens equipados) fora da fila
        var inQueue = new HashSet<string>(queue, StringComparer.Ordinal);
        var available = hud.GetAllAvailableCastableSkillIds().Where(id => !inQueue.Contains(id)).ToList();
        _rightScroll = Math.Clamp(_rightScroll, 0, Math.Max(0, available.Count - maxRows));
        if (available.Count == 0)
        {
            font.DrawOutlined(sb, "Todas as skills desbloqueadas ja estao na fila", _rightListRect.X + 12, _rightListRect.Y + 18, new Color(165, 175, 195), scale: 1);
            font.DrawOutlined(sb, "(ou aloque skills ativas na Arvore [K]).", _rightListRect.X + 12, _rightListRect.Y + 36, new Color(140, 155, 180), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxRows && (_rightScroll + i) < available.Count; i++)
            {
                var sid = available[_rightScroll + i];
                var ry = _rightListRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(_rightListRect.X + 6, ry, _rightListRect.Width - 12, rowH - 4);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, new Color(24, 28, 38), new Color(70, 82, 104));

                var name = hud.Content.Skills.TryGetValue(sid, out var sk) ? hud.Content.Glossary.Resolve(sk.NameKey) : sid;
                if (sk is not null)
                    sb.Draw(sprites.GetProceduralSkillVfxSheet(sk.Visual), new Rectangle(rowRect.X + 4, rowRect.Y + 3, 28, 28), new Rectangle(0, 0, 64, 64), Color.White);

                if (name.Length > 26) name = name[..26];
                font.DrawOutlined(sb, name, rowRect.X + 38, rowRect.Y + 11, new Color(210, 225, 245), scale: 1);

                var addRect = new Rectangle(rowRect.Right - 58, rowRect.Y + 6, 52, 28);
                _availRowHits.Add((addRect, sid));
                _skillHoverHits.Add((rowRect, sid));
                DrawSmallButton(sb, font, sprites, addRect, "+ADD", mouse, positive: true);
            }
        }

        font.DrawOutlined(sb, "Dica: Aperte [TAB] para travar alvo no inimigo mais proximo e o Combate Automatico dispara na ordem #1, #2, #3...", px + 16, py + ph - 20, new Color(165, 180, 205), scale: 1);
    }

    private static void DrawToggleButton(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, bool active, Color activeFill, Color activeBorder, MouseState mouse)
    {
        var hover = rect.Contains(mouse.X, mouse.Y);
        var bg = active ? activeFill : (hover ? new Color(50, 56, 72) : new Color(34, 38, 50));
        var border = active ? activeBorder : (hover ? new Color(215, 185, 110) : new Color(90, 96, 114));
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        font.DrawOutlined(sb, label, rect.X + 12, rect.Y + 11, Color.White, scale: 1);
    }

    private static void DrawSmallButton(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, MouseState mouse, bool danger = false, bool positive = false)
    {
        var hover = rect.Contains(mouse.X, mouse.Y);
        var bg = danger
            ? (hover ? new Color(125, 42, 46) : new Color(78, 30, 34))
            : positive
                ? (hover ? new Color(46, 116, 68) : new Color(32, 82, 48))
                : (hover ? new Color(58, 66, 88) : new Color(36, 40, 54));
        var border = danger ? new Color(230, 110, 110) : (positive ? new Color(130, 245, 160) : new Color(120, 132, 158));
        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        var tw = font.MeasureWidth(label, 1);
        font.DrawOutlined(sb, label, rect.X + ((rect.Width - tw) / 2), rect.Y + ((rect.Height - 10) / 2), Color.White, scale: 1);
    }

    private static bool IsNewKeyPress(KeyboardState kb, KeyboardState prevKb, Keys key) =>
        kb.IsKeyDown(key) && !prevKb.IsKeyDown(key);

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, h), fill);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y + h - 2, w, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, 2, h), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x + w - 2, y, 2, h), border);
    }
}
