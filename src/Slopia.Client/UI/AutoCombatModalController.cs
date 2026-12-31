using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Contracts;

namespace Slopia.Client.UI;

/// <summary>
/// Central única de automações do personagem (atalho [O]):
/// - Combate Automático (fila de prioridade de skills ativas);
/// - Auto-Loot (saque automático de monstros abatidos e corpos próximos);
/// - Auto-Poção de Vida com limiar ajustável (10%..99%) e barra visual;
/// - Auto-Poção de Mana/Fluxo com limiar ajustável (10%..99%) e barra visual.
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
    private Rectangle _toggleAutoEquipRect;
    private Rectangle _toggleAutoNextTargetRect;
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

    public static int CountEnabledAutomations(AutoCombatConfigWireData cfg) =>
        (cfg.AutoCombatEnabled ? 1 : 0) +
        (cfg.AutoLootEnabled ? 1 : 0) +
        (cfg.AutoEquipBestItemsEnabled ? 1 : 0) +
        (cfg.AutoTargetNextEnemyEnabled ? 1 : 0) +
        (cfg.AutoHpPotionEnabled ? 1 : 0) +
        (cfg.AutoMpPotionEnabled ? 1 : 0);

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
        if (_toggleAutoEquipRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoEquipBestItems();
        if (_toggleAutoNextTargetRect.Contains(mouse.X, mouse.Y))
            return hud.ToggleAutoTargetNextEnemy();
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
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 180));

        var pw = Math.Min(980, Math.Max(780, viewportW - 50));
        var ph = Math.Min(720, Math.Max(580, viewportH - 36));
        var px = (viewportW - pw) / 2;
        var py = (viewportH - ph) / 2;
        _panelRect = new Rectangle(px, py, pw, ph);

        DrawPanel(sb, sprites, px, py, pw, ph, new Color(18, 21, 30), new Color(228, 188, 98));

        var mouse = Mouse.GetState();
        var cfg = hud.AutoCombatConfig;
        var activeCount = CountEnabledAutomations(cfg);

        // Cabeçalho com contador de automações ligadas
        font.DrawOutlined(sb, "CENTRAL DE AUTOMATICO [O]", px + 16, py + 12, new Color(255, 224, 140), scale: 2);

        var badgeText = activeCount > 0 ? $"{activeCount}/6 ATIVOS" : "TUDO DESLIGADO";
        var badgeW = Math.Max(120, font.MeasureWidth(badgeText, 1) + 20);
        var badgeRect = new Rectangle(px + pw - 140 - badgeW - 10, py + 12, badgeW, 28);
        DrawPanel(sb, sprites, badgeRect.X, badgeRect.Y, badgeRect.Width, badgeRect.Height,
            activeCount > 0 ? new Color(34, 86, 52) : new Color(42, 46, 58),
            activeCount > 0 ? new Color(130, 245, 165) : new Color(110, 118, 138));
        font.DrawOutlined(sb, badgeText, badgeRect.X + ((badgeRect.Width - font.MeasureWidth(badgeText, 1)) / 2), badgeRect.Y + 8,
            activeCount > 0 ? new Color(170, 255, 195) : new Color(195, 205, 225), scale: 1);

        _closeBtnRect = new Rectangle(px + pw - 134, py + 12, 118, 28);
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(118, 40, 46) : new Color(74, 28, 34), new Color(228, 108, 108));
        font.DrawOutlined(sb, "FECHAR [O]", _closeBtnRect.X + 14, _closeBtnRect.Y + 8, Color.White, scale: 1);

        font.DrawOutlined(sb, "Todas as 6 funcoes automaticas reunidas aqui: clique nos botoes para ligar/desligar.", px + 16, py + 42, new Color(175, 192, 218), scale: 1);

        // Grade 3x2 de Cards Explicativos para os 6 sistemas automáticos
        var cardsTop = py + 60;
        var halfW = (pw - 44) / 2;
        var col1X = px + 16;
        var col2X = col1X + halfW + 12;
        const int row1H = 66;
        const int row2H = 66;
        const int row3H = 88;

        // Card 1: Combate Automático Inteligente
        var combatCard = new Rectangle(col1X, cardsTop, halfW, row1H);
        DrawFeatureCard(sb, font, sprites, combatCard,
            title: "COMBATE AUTOMATICO",
            description: "Lanca skills prontas da fila de forma inteligente no alvo.",
            active: cfg.AutoCombatEnabled,
            accent: new Color(115, 240, 155),
            fillActive: new Color(24, 52, 36),
            mouse: mouse,
            out _toggleCombatRect);

        // Card 2: Auto-Loot
        var lootCard = new Rectangle(col2X, cardsTop, halfW, row1H);
        DrawFeatureCard(sb, font, sprites, lootCard,
            title: "AUTO-LOOT (SAQUE)",
            description: "Recolhe ouro e itens de monstros abatidos e corpos proximos.",
            active: cfg.AutoLootEnabled,
            accent: new Color(255, 216, 100),
            fillActive: new Color(58, 46, 18),
            mouse: mouse,
            out _toggleLootRect);

        var row2Y = cardsTop + row1H + 8;

        // Card 3: Auto-Equipar Melhores Itens
        var equipCard = new Rectangle(col1X, row2Y, halfW, row2H);
        DrawFeatureCard(sb, font, sprites, equipCard,
            title: "AUTO-EQUIPAR MELHORES ITENS",
            description: "Equipa automaticamente equipamentos mais fortes ao obtê-los.",
            active: cfg.AutoEquipBestItemsEnabled,
            accent: new Color(210, 145, 255),
            fillActive: new Color(46, 26, 66),
            mouse: mouse,
            out _toggleAutoEquipRect);

        // Card 4: Auto-Mirar Próximo Inimigo
        var nextTargetCard = new Rectangle(col2X, row2Y, halfW, row2H);
        DrawFeatureCard(sb, font, sprites, nextTargetCard,
            title: "AUTO-MIRAR PROXIMO INIMIGO",
            description: "Quando o alvo atual morre, mira automaticamente no proximo.",
            active: cfg.AutoTargetNextEnemyEnabled,
            accent: new Color(255, 165, 95),
            fillActive: new Color(64, 38, 18),
            mouse: mouse,
            out _toggleAutoNextTargetRect);

        var row3Y = row2Y + row2H + 8;

        // Card 5: Auto-Poção de Vida
        var hpCard = new Rectangle(col1X, row3Y, halfW, row3H);
        DrawPotionFeatureCard(sb, font, sprites, hpCard,
            title: "AUTO-POCAO DE VIDA",
            description: $"Usa a maior pocao de Vida quando HP ficar abaixo de {cfg.HpPotionThresholdPercent}%.",
            active: cfg.AutoHpPotionEnabled,
            thresholdPercent: cfg.HpPotionThresholdPercent,
            accent: new Color(255, 125, 125),
            barFill: new Color(210, 56, 58),
            fillActive: new Color(64, 24, 28),
            mouse: mouse,
            out _toggleHpRect, out _hpMinusRect, out _hpPlusRect);

        // Card 6: Auto-Poção de Mana/Fluxo
        var mpCard = new Rectangle(col2X, row3Y, halfW, row3H);
        DrawPotionFeatureCard(sb, font, sprites, mpCard,
            title: "AUTO-POCAO DE MANA",
            description: $"Usa a maior pocao de Mana quando Fluxo ficar abaixo de {cfg.MpPotionThresholdPercent}%.",
            active: cfg.AutoMpPotionEnabled,
            thresholdPercent: cfg.MpPotionThresholdPercent,
            accent: new Color(125, 205, 255),
            barFill: new Color(56, 128, 224),
            fillActive: new Color(24, 42, 74),
            mouse: mouse,
            out _toggleMpRect, out _mpMinusRect, out _mpPlusRect);

        // Seção Inferior: Fila de Prioridade vs Skills Ativas Disponíveis
        var listHeaderY = row3Y + row3H + 10;
        var listTop = listHeaderY + 32;
        var listH = ph - (listTop - py) - 30;
        _leftListRect = new Rectangle(col1X, listTop, halfW, listH);
        _rightListRect = new Rectangle(col2X, listTop, halfW, listH);

        font.DrawOutlined(sb, $"1. FILA DE PRIORIDADE ({cfg.SkillPriorityOrder.Count})", _leftListRect.X, listHeaderY, new Color(255, 224, 140), scale: 1);
        font.DrawOutlined(sb, "Tenta lancar na ordem #1, #2, #3... usando ^ e v para ordenar.", _leftListRect.X, listHeaderY + 15, new Color(155, 170, 195), scale: 1);

        font.DrawOutlined(sb, "2. SKILLS ATIVAS DISPONIVEIS (+ADD)", _rightListRect.X, listHeaderY, new Color(145, 232, 255), scale: 1);
        font.DrawOutlined(sb, "Skills passivas disparam sozinhas e nao precisam entrar na fila.", _rightListRect.X, listHeaderY + 15, new Color(155, 170, 195), scale: 1);

        DrawPanel(sb, sprites, _leftListRect.X, _leftListRect.Y, _leftListRect.Width, _leftListRect.Height, new Color(13, 15, 22), new Color(150, 124, 68));
        DrawPanel(sb, sprites, _rightListRect.X, _rightListRect.Y, _rightListRect.Width, _rightListRect.Height, new Color(13, 15, 22), new Color(85, 122, 168));

        const int rowH = 44;
        var maxRows = Math.Max(1, (listH - 12) / rowH);

        // Esquerda: Fila ordenada de skills
        var queue = cfg.SkillPriorityOrder;
        _leftScroll = Math.Clamp(_leftScroll, 0, Math.Max(0, queue.Count - maxRows));
        if (queue.Count == 0)
        {
            font.DrawOutlined(sb, "Nenhuma skill na fila automatica ainda.", _leftListRect.X + 12, _leftListRect.Y + 18, new Color(175, 185, 205), scale: 1);
            font.DrawOutlined(sb, "Clique em [+ADD] na lista a direita para montar sua rotacao.", _leftListRect.X + 12, _leftListRect.Y + 38, new Color(140, 160, 188), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxRows && (_leftScroll + i) < queue.Count; i++)
            {
                var qIdx = _leftScroll + i;
                var sid = queue[qIdx];
                var ry = _leftListRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(_leftListRect.X + 6, ry, _leftListRect.Width - 12, rowH - 4);
                var rowHover = rowRect.Contains(mouse.X, mouse.Y);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height,
                    rowHover ? new Color(34, 40, 56) : new Color(24, 28, 40),
                    rowHover ? new Color(230, 195, 110) : new Color(76, 84, 106));

                var name = hud.Content.Skills.TryGetValue(sid, out var sk) ? hud.Content.Glossary.Resolve(sk.NameKey) : sid;
                if (sk is not null)
                {
                    var (sTex, sSrc, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(sk.Visual);
                    sb.Draw(sTex, new Rectangle(rowRect.X + 5, rowRect.Y + 5, 30, 30), sSrc, Color.White);
                }

                var remRect = new Rectangle(rowRect.Right - 30, rowRect.Y + 6, 26, 28);
                var downRect = new Rectangle(remRect.X - 30, rowRect.Y + 6, 26, 28);
                var upRect = new Rectangle(downRect.X - 30, rowRect.Y + 6, 26, 28);
                _queueRowHits.Add((upRect, downRect, remRect, qIdx, sid));
                _skillHoverHits.Add((rowRect, sid));

                var textMaxW = Math.Max(80, upRect.X - (rowRect.X + 44));
                var label = SkillTreePresentationHelper.WrapLines(font, $"#{qIdx + 1} {name}", textMaxW, scale: 1).FirstOrDefault() ?? $"#{qIdx + 1} {name}";
                font.DrawOutlined(sb, label, rowRect.X + 40, rowRect.Y + 13, Color.White, scale: 1);

                DrawSmallButton(sb, font, sprites, upRect, "^", mouse);
                DrawSmallButton(sb, font, sprites, downRect, "v", mouse);
                DrawSmallButton(sb, font, sprites, remRect, "X", mouse, danger: true);
            }
        }

        // Direita: Skills ativas disponíveis (desbloqueadas na árvore + itens equipados) fora da fila
        var inQueue = new HashSet<string>(queue, StringComparer.Ordinal);
        var available = hud.GetAllAvailableCastableSkillIds().Where(id => !inQueue.Contains(id)).ToList();
        _rightScroll = Math.Clamp(_rightScroll, 0, Math.Max(0, available.Count - maxRows));
        if (available.Count == 0)
        {
            font.DrawOutlined(sb, "Todas as skills ativas ja estao na fila", _rightListRect.X + 12, _rightListRect.Y + 18, new Color(175, 185, 205), scale: 1);
            font.DrawOutlined(sb, "(desbloqueie novas skills na Arvore [K]).", _rightListRect.X + 12, _rightListRect.Y + 38, new Color(140, 160, 188), scale: 1);
        }
        else
        {
            for (var i = 0; i < maxRows && (_rightScroll + i) < available.Count; i++)
            {
                var sid = available[_rightScroll + i];
                var ry = _rightListRect.Y + 6 + (i * rowH);
                var rowRect = new Rectangle(_rightListRect.X + 6, ry, _rightListRect.Width - 12, rowH - 4);
                var rowHover = rowRect.Contains(mouse.X, mouse.Y);
                DrawPanel(sb, sprites, rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height,
                    rowHover ? new Color(34, 42, 58) : new Color(22, 26, 36),
                    rowHover ? new Color(135, 225, 255) : new Color(68, 80, 102));

                var name = hud.Content.Skills.TryGetValue(sid, out var sk) ? hud.Content.Glossary.Resolve(sk.NameKey) : sid;
                if (sk is not null)
                {
                    var (sTex, sSrc, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(sk.Visual);
                    sb.Draw(sTex, new Rectangle(rowRect.X + 5, rowRect.Y + 5, 30, 30), sSrc, Color.White);
                }

                var addRect = new Rectangle(rowRect.Right - 60, rowRect.Y + 6, 54, 28);
                _availRowHits.Add((addRect, sid));
                _skillHoverHits.Add((rowRect, sid));

                var textMaxW = Math.Max(80, addRect.X - (rowRect.X + 44));
                var fittedName = SkillTreePresentationHelper.WrapLines(font, name, textMaxW, scale: 1).FirstOrDefault() ?? name;
                font.DrawOutlined(sb, fittedName, rowRect.X + 40, rowRect.Y + 6, new Color(220, 232, 248), scale: 1);
                if (sk is not null)
                {
                    var sub = $"Fluxo: {sk.ResourceCost} | CD: {sk.CooldownMs / 1000.0:F1}s | {Math.Max(1, sk.RangeSqm)} SQM";
                    var fittedSub = SkillTreePresentationHelper.WrapLines(font, sub, textMaxW, scale: 1).FirstOrDefault() ?? sub;
                    font.DrawOutlined(sb, fittedSub, rowRect.X + 40, rowRect.Y + 23, new Color(150, 170, 200), scale: 1);
                }

                DrawSmallButton(sb, font, sprites, addRect, "+ADD", mouse, positive: true);
            }
        }

        font.DrawOutlined(sb, "Dica: Aperte [TAB] para travar no inimigo mais proximo | Passe o mouse sobre qualquer skill para ver os detalhes.", px + 16, py + ph - 20, new Color(165, 180, 205), scale: 1);
    }

    private static void DrawFeatureCard(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle card,
        string title,
        string description,
        bool active,
        Color accent,
        Color fillActive,
        MouseState mouse,
        out Rectangle toggleBtnRect)
    {
        var bg = active ? fillActive : new Color(24, 27, 37);
        var border = active ? accent : new Color(78, 86, 108);
        DrawPanel(sb, sprites, card.X, card.Y, card.Width, card.Height, bg, border);
        sb.Draw(sprites.WhitePixel, new Rectangle(card.X + 2, card.Y + 2, 4, card.Height - 4), active ? accent : new Color(70, 76, 94));

        toggleBtnRect = new Rectangle(card.Right - 118, card.Y + 10, 108, 28);
        var toggleHover = toggleBtnRect.Contains(mouse.X, mouse.Y);
        var btnBg = active
            ? (toggleHover ? Color.Lerp(fillActive, accent, 0.35f) : Color.Lerp(fillActive, accent, 0.22f))
            : (toggleHover ? new Color(56, 62, 78) : new Color(38, 42, 54));
        DrawPanel(sb, sprites, toggleBtnRect.X, toggleBtnRect.Y, toggleBtnRect.Width, toggleBtnRect.Height, btnBg, active ? accent : new Color(115, 124, 145));
        var stateTxt = active ? "LIGADO" : "DESLIGADO";
        font.DrawOutlined(sb, stateTxt, toggleBtnRect.X + ((toggleBtnRect.Width - font.MeasureWidth(stateTxt, 1)) / 2), toggleBtnRect.Y + 8, active ? Color.White : new Color(185, 195, 215), scale: 1);

        font.DrawOutlined(sb, title, card.X + 14, card.Y + 10, active ? accent : Color.White, scale: 1);

        var descMaxW = card.Width - 26;
        var lines = SkillTreePresentationHelper.WrapLines(font, description, descMaxW, scale: 1);
        var dy = card.Y + 34;
        foreach (var line in lines.Take(2))
        {
            font.DrawOutlined(sb, line, card.X + 14, dy, new Color(185, 198, 220), scale: 1);
            dy += 15;
        }
    }

    private static void DrawPotionFeatureCard(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle card,
        string title,
        string description,
        bool active,
        byte thresholdPercent,
        Color accent,
        Color barFill,
        Color fillActive,
        MouseState mouse,
        out Rectangle toggleBtnRect,
        out Rectangle minusRect,
        out Rectangle plusRect)
    {
        var bg = active ? fillActive : new Color(24, 27, 37);
        var border = active ? accent : new Color(78, 86, 108);
        DrawPanel(sb, sprites, card.X, card.Y, card.Width, card.Height, bg, border);
        sb.Draw(sprites.WhitePixel, new Rectangle(card.X + 2, card.Y + 2, 4, card.Height - 4), active ? accent : new Color(70, 76, 94));

        toggleBtnRect = new Rectangle(card.Right - 118, card.Y + 8, 108, 26);
        var toggleHover = toggleBtnRect.Contains(mouse.X, mouse.Y);
        var btnBg = active
            ? (toggleHover ? Color.Lerp(fillActive, accent, 0.35f) : Color.Lerp(fillActive, accent, 0.22f))
            : (toggleHover ? new Color(56, 62, 78) : new Color(38, 42, 54));
        DrawPanel(sb, sprites, toggleBtnRect.X, toggleBtnRect.Y, toggleBtnRect.Width, toggleBtnRect.Height, btnBg, active ? accent : new Color(115, 124, 145));
        var stateTxt = active ? "LIGADO" : "DESLIGADO";
        font.DrawOutlined(sb, stateTxt, toggleBtnRect.X + ((toggleBtnRect.Width - font.MeasureWidth(stateTxt, 1)) / 2), toggleBtnRect.Y + 7, active ? Color.White : new Color(185, 195, 215), scale: 1);

        font.DrawOutlined(sb, title, card.X + 14, card.Y + 10, active ? accent : Color.White, scale: 1);

        // Explicação concisa
        var descLines = SkillTreePresentationHelper.WrapLines(font, description, card.Width - 26, scale: 1);
        font.DrawOutlined(sb, descLines.FirstOrDefault() ?? description, card.X + 14, card.Y + 34, new Color(185, 198, 220), scale: 1);

        // Linha de controle do limiar: [-5%]  [==== Barra 65% ====]  [+5%]
        var ctrlY = card.Y + 58;
        minusRect = new Rectangle(card.X + 14, ctrlY, 50, 28);
        plusRect = new Rectangle(card.Right - 62, ctrlY, 50, 28);
        DrawSmallButton(sb, font, sprites, minusRect, "-5%", mouse);
        DrawSmallButton(sb, font, sprites, plusRect, "+5%", mouse);

        var barX = minusRect.Right + 8;
        var barW = Math.Max(60, plusRect.X - barX - 8);
        var barRect = new Rectangle(barX, ctrlY + 2, barW, 24);
        sb.Draw(sprites.WhitePixel, barRect, new Color(14, 16, 22));
        var fillW = (int)MathF.Round((barRect.Width - 4) * (Math.Clamp((int)thresholdPercent, 10, 99) / 100f));
        sb.Draw(sprites.WhitePixel, new Rectangle(barRect.X + 2, barRect.Y + 2, fillW, barRect.Height - 4), active ? barFill : new Color(75, 82, 98));
        DrawPanelBorder(sb, sprites, barRect, active ? accent : new Color(92, 98, 114));

        var pctLbl = $"LIMIAR: {thresholdPercent}%";
        font.DrawOutlined(sb, pctLbl, barRect.X + ((barRect.Width - font.MeasureWidth(pctLbl, 1)) / 2), barRect.Y + 6, Color.White, scale: 1);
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
        var rect = new Rectangle(x, y, w, h);
        if (rect == _staticEmptySentinel) return;
        // Moldura cinza-pedra com chanfro 3D clássico do Tibia
        var lum = (fill.R + fill.G + fill.B) / 3;
        var tibiaFill = lum < 25 ? new Color(34, 34, 34) : (lum < 45 ? new Color(56, 56, 56) : fill);
        if (lum < 25)
            TibiaUiTheme.DrawSunkenBox(sb, sprites, rect, tibiaFill);
        else
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, tibiaFill);
        if (border.R > 150 || border.G > 180 || border.B > 180)
            TibiaUiTheme.DrawInnerOutline(sb, sprites, new Rectangle(x + 1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2)), border * 0.75f);
    }

    private static readonly Rectangle _staticEmptySentinel = new(-9999, -9999, 0, 0);

    private static void DrawPanelBorder(SpriteBatch sb, GpuSpriteCache sprites, Rectangle r, Color border)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, r.Width, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Bottom - 2, r.Width, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, 2, r.Height), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.Right - 2, r.Y, 2, r.Height), border);
    }
}
