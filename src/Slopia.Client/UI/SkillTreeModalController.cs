using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.UI;

public readonly record struct RadialTreeNodePlacement(
    string Id,
    Vector2 WorldPosition,
    float BaseRadius,
    bool IsBridge,
    int PathIndex,
    SkillTreeNodeKind Kind,
    SkillVisualSpec VisualSpec,
    SkillFocusCategory Category = SkillFocusCategory.MagicEnergyDamage,
    bool IsSubUpgrade = false);

/// <summary>
/// Controlador e renderizador da janela modal interativa da Skill Tree Radial Unificada (estilo Path of Exile 2):
/// - Aba única radial: todos os caminhos partem do centro para fora em setores angulares;
/// - Zoom suave com Ctrl + Scroll (ancorado no cursor);
/// - Arrasto livre (cima/baixo/esquerda/direita) segurando o clique do scroll (botão do meio do mouse);
/// - Nós em formato de pequena bolinha exibindo apenas a imagem do efeito da skill;
/// - Painel lateral com fonte ampliada (escala 2x) para leitura confortável das descrições.
/// </summary>
public sealed class SkillTreeModalController
{
    public const float MinZoom = 0.16f;
    public const float MaxZoom = 2.50f;
    public const float DefaultZoom = 0.75f;

    public bool IsOpen { get; set; }
    public int ActiveTab { get; set; } // 0 = Arvore de Skills, 1 = Atributos
    public float Zoom { get; private set; } = DefaultZoom;
    public Vector2 PanOffset { get; private set; } = Vector2.Zero;

    private string? _selectedId;
    private int _prevScrollWheelValue;
    private bool _isMiddleDragging;

    private readonly List<(string Id, Vector2 ScreenCenter, float ScreenRadius, bool IsBridge)> _renderedNodes = [];
    private Rectangle _modalRect;
    private Rectangle _closeBtnRect;
    private Rectangle _respecBtnRect;
    private Rectangle _recenterBtnRect;
    private Rectangle _allocateBtnRect;
    private Rectangle _canvasRect;
    private Rectangle _tabTreeRect;
    private Rectangle _tabAttrRect;
    private Rectangle _attrRespecBtnRect;
    private Rectangle _attrListRect;
    private Rectangle _attrScrollbarRect;
    private int _attrScrollRow;
    private int _attrMaxVisibleRows = 7;
    private readonly Rectangle[] _attrPlusBtnRects = new Rectangle[CharacterAttributeAllocation.AttributeCount];
    private readonly Rectangle[] _attrPlus5BtnRects = new Rectangle[CharacterAttributeAllocation.AttributeCount];
    private readonly Rectangle[] _equipHotbarBtnRects = new Rectangle[8];

    private static readonly (StatAttribute Attr, string Name, Color Col)[] AttributeUiLayout =
    [
        (StatAttribute.Might, "ATAQUE", new Color(255, 155, 115)),
        (StatAttribute.Fortitude, "VIDA MAXIMA", new Color(130, 240, 155)),
        (StatAttribute.VitalRegen, "REGENERACAO DE VIDA", new Color(115, 245, 195)),
        (StatAttribute.MaxEnergy, "ENERGIA MAXIMA", new Color(110, 195, 255)),
        (StatAttribute.Willpower, "REGENERACAO DE ENERGIA", new Color(155, 240, 225)),
        (StatAttribute.Focus, "PODER DE SKILL", new Color(125, 205, 255)),
        (StatAttribute.AttackSpeed, "VELOCIDADE DE ATAQUE", new Color(255, 205, 110)),
        (StatAttribute.Defense, "ARMADURA (DEF. FISICA)", new Color(175, 210, 255)),
        (StatAttribute.MagicResist, "RESISTENCIA MAGICA", new Color(180, 160, 255)),
        (StatAttribute.Precision, "CHANCE CRITICA", new Color(255, 130, 170)),
        (StatAttribute.CritDamage, "DANO CRITICO", new Color(255, 95, 125)),
        (StatAttribute.CooldownHaste, "ACELERACAO DE RECARGA", new Color(145, 225, 255)),
        (StatAttribute.Agility, "VELOCIDADE DE MOVIMENTO", new Color(255, 235, 125)),
        (StatAttribute.Lifesteal, "ROUBO DE VIDA", new Color(245, 115, 140)),
        (StatAttribute.Tenacity, "TENACIDADE (RES. CC/DEBUFF)", new Color(210, 185, 255)),
        (StatAttribute.DefensePenetration, "PENETRACAO DE DEFESA", new Color(255, 175, 95)),
        (StatAttribute.SummonPower, "PODER DE INVOCACAO", new Color(135, 235, 245)),
        (StatAttribute.SummonDuration, "TEMPO DE INVOCACAO", new Color(120, 220, 255)),
        (StatAttribute.Evasion, "ESQUIVA", new Color(245, 235, 145)),
        (StatAttribute.StatusDuration, "TEMPO DE BUFF/DEBUFF", new Color(175, 245, 210)),
        (StatAttribute.StatusPotency, "EFEITO DE BUFF/DEBUFF", new Color(255, 195, 155)),
        (StatAttribute.AreaSize, "AREA DE EFEITO (AOE/DOMINIO)", new Color(255, 190, 110)),
        (StatAttribute.SkillResetChance, "CHANCE DE RESET DE SKILL", new Color(130, 245, 255)),
        (StatAttribute.Luck, "SORTE (DROPS & RNG)", new Color(255, 235, 110))
    ];
    private string? _equipHotbarSkillId;

    // Painel exclusivo da conta admin (Darkaivos) para trocar os 6 caminhos em tempo real
    private bool _adminPathsOpen;
    private Rectangle _adminPathsBtnRect;
    private Rectangle _adminOverlayRect;
    private Rectangle _adminWave1BtnRect;
    private Rectangle _adminWave2BtnRect;
    private Rectangle _adminApplyBtnRect;
    private Rectangle _adminCloseBtnRect;
    private readonly List<string> _adminSelectedIndIds = [];
    private readonly List<(string IndividualityId, Rectangle Rect)> _adminIndItemRects = [];

    public void Toggle(int? targetTab = null)
    {
        if (targetTab.HasValue && IsOpen && ActiveTab != targetTab.Value)
        {
            ActiveTab = targetTab.Value;
            return;
        }
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            if (targetTab.HasValue)
                ActiveTab = targetTab.Value;
            _isMiddleDragging = false;
            _prevScrollWheelValue = Mouse.GetState().ScrollWheelValue;
        }
    }

    public void Close()
    {
        IsOpen = false;
        _isMiddleDragging = false;
        _adminPathsOpen = false;
    }

    public void ResetCamera()
    {
        Zoom = DefaultZoom;
        PanOffset = Vector2.Zero;
    }

    /// <summary>
    /// Aplica zoom mantendo o ponto sob o cursor fixo na tela (Ctrl + Scroll).
    /// </summary>
    public void ApplyZoomAtScreenPoint(int wheelDelta, Vector2 mouseScreenPos, Vector2 canvasCenter)
    {
        if (wheelDelta == 0)
            return;

        var steps = wheelDelta / 120f;
        var factor = MathF.Pow(1.14f, steps);
        var oldZoom = Zoom;
        var newZoom = Math.Clamp(oldZoom * factor, MinZoom, MaxZoom);
        if (MathF.Abs(newZoom - oldZoom) < 0.0001f)
            return;

        // Mantém o ponto do mundo sob o cursor no mesmo pixel da tela
        var relToCenter = mouseScreenPos - canvasCenter;
        var worldUnderCursor = (relToCenter - PanOffset) / oldZoom;
        Zoom = newZoom;
        PanOffset = relToCenter - (worldUnderCursor * newZoom);
    }

    /// <summary>
    /// Aplica deslocamento de câmera ao arrastar com o botão do meio (clique do scroll).
    /// </summary>
    public void ApplyPanDelta(Vector2 screenDelta)
    {
        PanOffset += screenDelta;
        var limit = 3400f * Zoom;
        PanOffset = new Vector2(
            Math.Clamp(PanOffset.X, -limit, limit),
            Math.Clamp(PanOffset.Y, -limit, limit));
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

        if (IsNewKeyPress(kb, prevKb, Keys.Escape) || IsNewKeyPress(kb, prevKb, Keys.K))
        {
            Close();
            return null;
        }

        if (IsNewKeyPress(kb, prevKb, Keys.P))
        {
            ActiveTab = ActiveTab == 1 ? 0 : 1;
            return null;
        }

        if (ActiveTab == 0 && (IsNewKeyPress(kb, prevKb, Keys.Home) || IsNewKeyPress(kb, prevKb, Keys.R)))
            ResetCamera();

        // 1. Zoom com Ctrl + Scroll e rolagem vertical com Scroll simples (apenas na aba da Arvore)
        var wheelDelta = mouse.ScrollWheelValue - _prevScrollWheelValue;
        _prevScrollWheelValue = mouse.ScrollWheelValue;
        var ctrlDown = kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl);

        if (ActiveTab == 0 && wheelDelta != 0 && _canvasRect.Contains(mouse.X, mouse.Y))
        {
            if (ctrlDown)
            {
                var canvasCenter = new Vector2(_canvasRect.Center.X, _canvasRect.Center.Y);
                ApplyZoomAtScreenPoint(wheelDelta, new Vector2(mouse.X, mouse.Y), canvasCenter);
            }
            else
            {
                ApplyPanDelta(new Vector2(0f, wheelDelta * 0.45f));
            }
        }
        else if (ActiveTab == 1 && wheelDelta != 0 && _attrListRect.Contains(mouse.X, mouse.Y))
        {
            var maxScroll = Math.Max(0, AttributeUiLayout.Length - Math.Max(1, _attrMaxVisibleRows));
            _attrScrollRow = Math.Clamp(_attrScrollRow - Math.Sign(wheelDelta), 0, maxScroll);
        }

        // 2. Arrasto livre da tela com o clique do scroll (botão do meio do mouse)
        if (ActiveTab == 0 && mouse.MiddleButton == ButtonState.Pressed)
        {
            if (prevMouse.MiddleButton == ButtonState.Released && _canvasRect.Contains(mouse.X, mouse.Y))
                _isMiddleDragging = true;

            if (_isMiddleDragging)
            {
                var dx = mouse.X - prevMouse.X;
                var dy = mouse.Y - prevMouse.Y;
                if (dx != 0 || dy != 0)
                    ApplyPanDelta(new Vector2(dx, dy));
            }
        }
        else
        {
            _isMiddleDragging = false;
        }

        // Pan auxiliar por teclado (WASD / Setas) na aba da Arvore
        if (ActiveTab == 0)
        {
            const float keyPanSpeed = 12f;
            var panDx = 0f;
            var panDy = 0f;
            if (kb.IsKeyDown(Keys.Up) || kb.IsKeyDown(Keys.W)) panDy += keyPanSpeed;
            if (kb.IsKeyDown(Keys.Down) || kb.IsKeyDown(Keys.S)) panDy -= keyPanSpeed;
            if (kb.IsKeyDown(Keys.Left) || kb.IsKeyDown(Keys.A)) panDx += keyPanSpeed;
            if (kb.IsKeyDown(Keys.Right) || kb.IsKeyDown(Keys.D)) panDx -= keyPanSpeed;
            if (panDx != 0f || panDy != 0f)
                ApplyPanDelta(new Vector2(panDx, panDy));
        }

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        var rightClick = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;
        if (!leftClick && !rightClick)
            return null;

        if (leftClick && !_modalRect.Contains(mouse.X, mouse.Y))
        {
            Close();
            return null;
        }

        if (leftClick && _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            Close();
            return null;
        }

        // Alternância entre abas: Arvore de Skills vs Atributos
        if (leftClick && _tabTreeRect.Contains(mouse.X, mouse.Y))
        {
            ActiveTab = 0;
            return null;
        }
        if (leftClick && _tabAttrRect.Contains(mouse.X, mouse.Y))
        {
            ActiveTab = 1;
            return null;
        }

        // Cliques na aba de Atributos (18 atributos 1-para-1 em linhas com scroll + botões +1 / +5 e Shift = +10 / +25)
        if (ActiveTab == 1)
        {
            if (leftClick)
            {
                if (_attrScrollbarRect.Width > 0 && _attrScrollbarRect.Contains(mouse.X, mouse.Y))
                {
                    var maxScroll = Math.Max(0, AttributeUiLayout.Length - Math.Max(1, _attrMaxVisibleRows));
                    if (maxScroll > 0)
                    {
                        var ratio = Math.Clamp((mouse.Y - _attrScrollbarRect.Y) / (float)Math.Max(1, _attrScrollbarRect.Height), 0f, 1f);
                        _attrScrollRow = Math.Clamp((int)Math.Round(ratio * maxScroll), 0, maxScroll);
                    }
                    return null;
                }

                var shiftDown = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
                for (var i = 0; i < AttributeUiLayout.Length; i++)
                {
                    var code = (byte)AttributeUiLayout[i].Attr;
                    if (_attrPlusBtnRects[i].Width > 0 && _attrPlusBtnRects[i].Contains(mouse.X, mouse.Y))
                        return new AllocateAttributePointIntentPacket(code, (ushort)(shiftDown ? 10 : 1));
                    if (_attrPlus5BtnRects[i].Width > 0 && _attrPlus5BtnRects[i].Contains(mouse.X, mouse.Y))
                        return new AllocateAttributePointIntentPacket(code, (ushort)(shiftDown ? 25 : 5));
                }
                if (_attrRespecBtnRect.Contains(mouse.X, mouse.Y) && (hud.AttributesState?.SpentPoints ?? 0) > 0)
                    return new RespecAttributesIntentPacket();
            }
            return null;
        }

        if (leftClick && _recenterBtnRect.Contains(mouse.X, mouse.Y))
        {
            ResetCamera();
            return null;
        }

        var tree = hud.TreeState;
        if (tree is null)
            return null;

        if (leftClick && _respecBtnRect.Contains(mouse.X, mouse.Y) && tree.AllocatedNodeOrBridgeIds.Count > 0)
            return new RespecTreeIntentPacket();

        // Controle exclusivo do seletor de 6 caminhos da conta admin (Darkaivos)
        if (tree.IsAdminAccount)
        {
            if (leftClick && _adminPathsBtnRect.Contains(mouse.X, mouse.Y))
            {
                _adminPathsOpen = !_adminPathsOpen;
                if (_adminPathsOpen)
                    SyncAdminSelectionFromTree(tree, hud.Content);
                return null;
            }

            if (_adminPathsOpen && leftClick)
            {
                if (_adminCloseBtnRect.Contains(mouse.X, mouse.Y) || !_adminOverlayRect.Contains(mouse.X, mouse.Y))
                {
                    _adminPathsOpen = false;
                    return null;
                }
                if (_adminWave1BtnRect.Contains(mouse.X, mouse.Y))
                {
                    _adminSelectedIndIds.Clear();
                    foreach (var id in new[] { "ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_triade_punho", "ind_relampago_veloz", "ind_elastico_adesivo" })
                        if (hud.Content.Individualities.ContainsKey(id)) _adminSelectedIndIds.Add(id);
                    return null;
                }
                if (_adminWave2BtnRect.Contains(mouse.X, mouse.Y))
                {
                    _adminSelectedIndIds.Clear();
                    foreach (var id in new[] { "ind_acervo_espirito", "ind_dez_sombras", "ind_rainha_espelho", "ind_correntes_escarlate", "ind_cem_palmas", "ind_verbo_abissal" })
                        if (hud.Content.Individualities.ContainsKey(id)) _adminSelectedIndIds.Add(id);
                    return null;
                }
                if (_adminApplyBtnRect.Contains(mouse.X, mouse.Y) && _adminSelectedIndIds.Count >= hud.Content.TreeRules.MinIndividualities)
                {
                    _adminPathsOpen = false;
                    _selectedId = null;
                    return new AdminSetIndividualitiesIntentPacket(_adminSelectedIndIds.ToList());
                }
                foreach (var (indId, rect) in _adminIndItemRects)
                {
                    if (!rect.Contains(mouse.X, mouse.Y)) continue;
                    if (_adminSelectedIndIds.Contains(indId))
                        _adminSelectedIndIds.Remove(indId);
                    else if (_adminSelectedIndIds.Count < hud.Content.TreeRules.MaxIndividualities)
                        _adminSelectedIndIds.Add(indId);
                    return null;
                }
                return null;
            }
        }
        else
        {
            _adminPathsOpen = false;
        }

        // Botões rápidos de equipar skill ativa já alocada na Hotbar [1..8]
        if (leftClick && !string.IsNullOrEmpty(_equipHotbarSkillId))
        {
            for (var s = 0; s < 8; s++)
            {
                if (_equipHotbarBtnRects[s].Contains(mouse.X, mouse.Y))
                    return hud.SetHotbarSlotBinding(s, HotbarSlotKind.Skill, _equipHotbarSkillId);
            }
        }

        if (leftClick && _selectedId is not null && _allocateBtnRect.Contains(mouse.X, mouse.Y))
        {
            if (CanAllocate(hud, _selectedId, out _))
                return new AllocateTreeNodeIntentPacket(_selectedId);
            return null;
        }

        // Clique nas bolinhas (hit-test circular preciso)
        if (_canvasRect.Contains(mouse.X, mouse.Y))
        {
            var clickPt = new Vector2(mouse.X, mouse.Y);
            for (var i = _renderedNodes.Count - 1; i >= 0; i--)
            {
                var (id, center, radius, _) = _renderedNodes[i];
                var hitR = MathF.Max(10f, radius + 3f);
                if (Vector2.DistanceSquared(clickPt, center) > hitR * hitR)
                    continue;

                if (rightClick)
                {
                    _selectedId = id;
                    if (CanAllocate(hud, id, out _))
                        return new AllocateTreeNodeIntentPacket(id);
                    return null;
                }

                // Clique esquerdo: seleciona; segundo clique no mesmo nó aloca se disponível
                if (string.Equals(_selectedId, id, StringComparison.Ordinal))
                {
                    if (CanAllocate(hud, id, out _))
                        return new AllocateTreeNodeIntentPacket(id);
                }
                else
                {
                    _selectedId = id;
                }
                return null;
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
        double nowSec = 0.0)
    {
        if (!IsOpen)
            return;

        _renderedNodes.Clear();
        _allocateBtnRect = Rectangle.Empty;
        _attrRespecBtnRect = Rectangle.Empty;
        _adminPathsBtnRect = Rectangle.Empty;
        _adminOverlayRect = Rectangle.Empty;
        _adminWave1BtnRect = Rectangle.Empty;
        _adminWave2BtnRect = Rectangle.Empty;
        _adminApplyBtnRect = Rectangle.Empty;
        _adminCloseBtnRect = Rectangle.Empty;
        _adminIndItemRects.Clear();
        _equipHotbarSkillId = null;
        Array.Clear(_attrPlusBtnRects);
        Array.Clear(_equipHotbarBtnRects);

        // Fundo escurecido
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 195));

        var marginX = Math.Max(16, viewportW / 24);
        var marginY = Math.Max(14, viewportH / 24);
        var mw = Math.Max(820, viewportW - (marginX * 2));
        var mh = Math.Max(540, viewportH - (marginY * 2));
        var mx = (viewportW - mw) / 2;
        var my = (viewportH - mh) / 2;
        _modalRect = new Rectangle(mx, my, mw, mh);

        DrawPanel(sb, sprites, mx, my, mw, mh, new Color(18, 20, 28), new Color(214, 176, 94));

        var mouse = Mouse.GetState();

        // Abas superiores: [ARVORE DE SKILLS] vs [ATRIBUTOS]
        var treePtsAvail = hud.TreeState is { } ts ? Math.Max(0, ts.MaxSkillPoints - ts.SpentPoints) : 0;
        var attrPtsAvail = hud.AttributesState is { } ats ? Math.Max(0, ats.MaxAttributePoints - ats.SpentPoints) : 0;

        _tabTreeRect = new Rectangle(mx + 16, my + 10, 268, 34);
        var tabTreeHover = _tabTreeRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _tabTreeRect.X, _tabTreeRect.Y, _tabTreeRect.Width, _tabTreeRect.Height,
            ActiveTab == 0 ? new Color(62, 54, 32) : (tabTreeHover ? new Color(46, 50, 66) : new Color(28, 31, 42)),
            ActiveTab == 0 ? new Color(245, 208, 105) : new Color(95, 105, 128));
        var treeTabText = treePtsAvail > 0 ? $"ARVORE DE SKILLS (+{treePtsAvail})" : "ARVORE DE SKILLS";
        font.DrawOutlined(sb, treeTabText, _tabTreeRect.X + 12, _tabTreeRect.Y + 11,
            ActiveTab == 0 ? new Color(255, 232, 145) : new Color(195, 205, 225), scale: 1);

        _tabAttrRect = new Rectangle(_tabTreeRect.Right + 8, my + 10, 218, 34);
        var tabAttrHover = _tabAttrRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _tabAttrRect.X, _tabAttrRect.Y, _tabAttrRect.Width, _tabAttrRect.Height,
            ActiveTab == 1 ? new Color(36, 64, 78) : (tabAttrHover ? new Color(46, 50, 66) : new Color(28, 31, 42)),
            ActiveTab == 1 ? new Color(110, 230, 255) : new Color(95, 105, 128));
        var attrTabText = attrPtsAvail > 0 ? $"ATRIBUTOS (+{attrPtsAvail})" : "ATRIBUTOS [P]";
        font.DrawOutlined(sb, attrTabText, _tabAttrRect.X + 12, _tabAttrRect.Y + 11,
            ActiveTab == 1 ? new Color(150, 242, 255) : new Color(195, 205, 225), scale: 1);

        _closeBtnRect = new Rectangle(mx + mw - 134, my + 10, 120, 34);
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(115, 38, 44) : new Color(70, 28, 34), new Color(225, 105, 105));
        font.DrawOutlined(sb, "FECHAR [K]", _closeBtnRect.X + 14, _closeBtnRect.Y + 11, Color.White, scale: 1);

        if (ActiveTab == 1)
        {
            _recenterBtnRect = Rectangle.Empty;
            _respecBtnRect = Rectangle.Empty;
            DrawAttributesTab(sb, font, sprites, hud, mx, my, mw, mh, mouse);
            return;
        }

        _recenterBtnRect = new Rectangle(_closeBtnRect.X - 156, my + 10, 148, 34);
        var recenterHover = _recenterBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _recenterBtnRect.X, _recenterBtnRect.Y, _recenterBtnRect.Width, _recenterBtnRect.Height,
            recenterHover ? new Color(56, 64, 86) : new Color(36, 40, 54), new Color(130, 175, 225));
        font.DrawOutlined(sb, $"CENTRO ({(int)MathF.Round(Zoom * 100f)}%)", _recenterBtnRect.X + 12, _recenterBtnRect.Y + 11, new Color(205, 228, 255), scale: 1);

        var tree = hud.TreeState;
        if (tree is null)
        {
            var msg = "Sincronizando arvore de habilidades com o servidor...";
            var msgW = font.MeasureWidth(msg, 2);
            font.DrawOutlined(sb, msg, mx + ((mw - msgW) / 2), my + (mh / 2) - 10, new Color(190, 205, 225), scale: 2);
            return;
        }

        var vocName = hud.Content.Vocations.TryGetValue(tree.VocationId, out var vocDef)
            ? hud.Content.Glossary.Resolve(vocDef.NameKey)
            : tree.VocationId;
        var availPts = Math.Max(0, tree.MaxSkillPoints - tree.SpentPoints);
        var subLine = $"Vocacao: {vocName}  |  Pontos da Arvore (ate Nv.100): {tree.SpentPoints}/{tree.MaxSkillPoints} (Livres: {availPts})";
        font.DrawOutlined(sb, subLine, mx + 16, my + 48, availPts > 0 ? new Color(130, 245, 165) : new Color(195, 210, 230), scale: 1);

        // Botão de Respec
        _respecBtnRect = new Rectangle(_recenterBtnRect.X - 182, my + 10, 174, 34);
        var canRespec = tree.AllocatedNodeOrBridgeIds.Count > 0 && hud.Gold >= tree.NextRespecGoldCost;
        var respecHover = _respecBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _respecBtnRect.X, _respecBtnRect.Y, _respecBtnRect.Width, _respecBtnRect.Height,
            canRespec ? (respecHover ? new Color(115, 86, 30) : new Color(78, 58, 24)) : new Color(36, 38, 46),
            canRespec ? new Color(245, 205, 95) : new Color(85, 90, 105));
        font.DrawOutlined(sb, $"RESPEC ({tree.NextRespecGoldCost}g)", _respecBtnRect.X + 12, _respecBtnRect.Y + 11,
            canRespec ? new Color(255, 232, 150) : new Color(130, 136, 150), scale: 1);

        // Botão exclusivo da conta admin (Darkaivos) para trocar os 6 caminhos em tempo real
        if (tree.IsAdminAccount)
        {
            _adminPathsBtnRect = new Rectangle(_respecBtnRect.X - 186, my + 10, 178, 34);
            var adminHover = _adminPathsBtnRect.Contains(mouse.X, mouse.Y);
            DrawPanel(sb, sprites, _adminPathsBtnRect.X, _adminPathsBtnRect.Y, _adminPathsBtnRect.Width, _adminPathsBtnRect.Height,
                _adminPathsOpen ? new Color(95, 36, 128) : (adminHover ? new Color(76, 36, 104) : new Color(52, 26, 74)),
                new Color(220, 150, 255));
            font.DrawOutlined(sb, "ADMIN: 6 CAMINHOS", _adminPathsBtnRect.X + 12, _adminPathsBtnRect.Y + 11, new Color(245, 210, 255), scale: 1);
        }

        // Área principal da Árvore Radial
        var contentTop = my + 68;
        var contentH = mh - (contentTop - my) - 34;
        var detailW = Math.Clamp((int)(mw * 0.34f), 340, 440);
        var canvasW = mw - detailW - 42;
        _canvasRect = new Rectangle(mx + 16, contentTop, canvasW, contentH);
        var detailRect = new Rectangle(_canvasRect.Right + 10, contentTop, detailW, contentH);

        DrawPanel(sb, sprites, _canvasRect.X, _canvasRect.Y, _canvasRect.Width, _canvasRect.Height, new Color(11, 13, 20), new Color(92, 100, 122));
        DrawPanel(sb, sprites, detailRect.X, detailRect.Y, detailRect.Width, detailRect.Height, new Color(22, 25, 34), new Color(165, 136, 78));

        var variantLookup = BuildVariantLookup(tree, hud.Content);
        var allocatedSet = new HashSet<string>(tree.AllocatedNodeOrBridgeIds, StringComparer.Ordinal);

        DrawUnifiedRadialCanvas(sb, font, sprites, hud, tree, variantLookup, allocatedSet, mouse);
        DrawCategoryLegend(sb, font, sprites, _canvasRect);
        DrawDetailsPanel(sb, font, sprites, hud, detailRect, allocatedSet, mouse, nowSec);

        // Rodapé com controles
        var footer = "Ctrl+Scroll: Zoom | Clique do Scroll + Arrastar: Mover tela | Clique: Ver skill | Duplo clique/Dir.: Alocar | [R]: Centro";
        font.DrawOutlined(sb, footer, mx + 16, my + mh - 22, new Color(165, 178, 200), scale: 1);

        if (tree.IsAdminAccount && _adminPathsOpen)
            DrawAdminPathsOverlay(sb, font, sprites, hud, mx, my, mw, mh, mouse);
    }

    private void SyncAdminSelectionFromTree(CharacterTreeSyncPacket tree, ImmutableWorldContent content)
    {
        _adminSelectedIndIds.Clear();
        foreach (var vid in tree.AssignedVariantIds)
        {
            if (content.TreeVariants.TryGetValue(vid, out var tv) && !_adminSelectedIndIds.Contains(tv.IndividualityId))
                _adminSelectedIndIds.Add(tv.IndividualityId);
        }
    }

    private void DrawAdminPathsOverlay(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int mx, int my, int mw, int mh,
        MouseState mouse)
    {
        var ow = Math.Min(760, mw - 60);
        var oh = Math.Min(480, mh - 80);
        var ox = mx + ((mw - ow) / 2);
        var oy = my + ((mh - oh) / 2);
        _adminOverlayRect = new Rectangle(ox, oy, ow, oh);

        sb.Draw(sprites.WhitePixel, new Rectangle(mx, my, mw, mh), new Color(0, 0, 0, 155));
        DrawPanel(sb, sprites, ox, oy, ow, oh, new Color(22, 18, 34), new Color(215, 145, 255));

        var maxInds = hud.Content.TreeRules.MaxIndividualities;
        font.DrawOutlined(sb, $"ADMIN [Darkaivos] — ESCOLHER 6 CAMINHOS ({_adminSelectedIndIds.Count}/{maxInds})", ox + 16, oy + 14, new Color(245, 205, 255), scale: 1);

        _adminCloseBtnRect = new Rectangle(ox + ow - 96, oy + 10, 82, 28);
        DrawPanel(sb, sprites, _adminCloseBtnRect.X, _adminCloseBtnRect.Y, _adminCloseBtnRect.Width, _adminCloseBtnRect.Height,
            _adminCloseBtnRect.Contains(mouse.X, mouse.Y) ? new Color(115, 38, 44) : new Color(72, 28, 36), new Color(225, 110, 110));
        font.DrawOutlined(sb, "FECHAR", _adminCloseBtnRect.X + 12, _adminCloseBtnRect.Y + 8, Color.White, scale: 1);

        _adminWave1BtnRect = new Rectangle(ox + 16, oy + 44, 155, 28);
        DrawPanel(sb, sprites, _adminWave1BtnRect.X, _adminWave1BtnRect.Y, _adminWave1BtnRect.Width, _adminWave1BtnRect.Height,
            _adminWave1BtnRect.Contains(mouse.X, mouse.Y) ? new Color(56, 78, 120) : new Color(36, 48, 76), new Color(125, 185, 255));
        font.DrawOutlined(sb, "PRESET ONDA 1", _adminWave1BtnRect.X + 14, _adminWave1BtnRect.Y + 8, new Color(210, 235, 255), scale: 1);

        _adminWave2BtnRect = new Rectangle(_adminWave1BtnRect.Right + 10, oy + 44, 155, 28);
        DrawPanel(sb, sprites, _adminWave2BtnRect.X, _adminWave2BtnRect.Y, _adminWave2BtnRect.Width, _adminWave2BtnRect.Height,
            _adminWave2BtnRect.Contains(mouse.X, mouse.Y) ? new Color(96, 52, 130) : new Color(64, 34, 88), new Color(215, 150, 255));
        font.DrawOutlined(sb, "PRESET ONDA 2", _adminWave2BtnRect.X + 14, _adminWave2BtnRect.Y + 8, new Color(245, 215, 255), scale: 1);

        var canApply = _adminSelectedIndIds.Count >= hud.Content.TreeRules.MinIndividualities;
        _adminApplyBtnRect = new Rectangle(ox + ow - 220, oy + 44, 204, 28);
        DrawPanel(sb, sprites, _adminApplyBtnRect.X, _adminApplyBtnRect.Y, _adminApplyBtnRect.Width, _adminApplyBtnRect.Height,
            canApply ? (_adminApplyBtnRect.Contains(mouse.X, mouse.Y) ? new Color(46, 125, 72) : new Color(32, 92, 54)) : new Color(40, 42, 48),
            canApply ? new Color(130, 245, 165) : new Color(95, 100, 112));
        font.DrawOutlined(sb, $"APLICAR ({_adminSelectedIndIds.Count}/{maxInds})", _adminApplyBtnRect.X + 26, _adminApplyBtnRect.Y + 8,
            canApply ? new Color(210, 255, 220) : new Color(145, 150, 160), scale: 1);

        var allInds = hud.Content.Individualities.Values
            .OrderByDescending(i => (int)i.Grade)
            .ThenBy(i => i.Id, StringComparer.Ordinal)
            .ToList();
        var colW = (ow - 44) / 2;
        var rowH = 44;
        var startY = oy + 84;
        for (var i = 0; i < allInds.Count; i++)
        {
            var ind = allInds[i];
            var col = i % 2;
            var row = i / 2;
            var rx = ox + 16 + (col * (colW + 12));
            var ry = startY + (row * (rowH + 8));
            if (ry + rowH > oy + oh - 16)
                break;

            var rect = new Rectangle(rx, ry, colW, rowH);
            _adminIndItemRects.Add((ind.Id, rect));
            var selected = _adminSelectedIndIds.Contains(ind.Id);
            var hover = rect.Contains(mouse.X, mouse.Y);

            var gradeCol = GetIndividualityGradeColor(ind.Grade, hud.Content);
            var gradeLabel = FormatIndividualityGradeTag(ind, hud.Content);

            DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height,
                selected ? new Color(56, 92, 68) : (hover ? new Color(46, 42, 68) : new Color(30, 28, 44)),
                selected ? new Color(135, 245, 165) : gradeCol * 0.85f);

            var dispName = hud.Content.Glossary.Resolve(ind.NameKey);
            if (dispName.Length > 34) dispName = dispName[..34] + "...";
            var prefix = selected ? "[ON] " : "[  ] ";
            font.DrawOutlined(sb, prefix + dispName, rect.X + 10, rect.Y + 6, selected ? new Color(190, 255, 205) : Color.White, scale: 1);
            font.DrawOutlined(sb, $"{gradeLabel}  |  {ind.Id}", rect.X + 10, rect.Y + 24, gradeCol, scale: 1);
        }
    }

    private static Color GetIndividualityGradeColor(PowerGrade grade, ImmutableWorldContent content)
    {
        if (content.IndividualityGradeRarities.TryGetValue(grade, out var rule))
            return NpcShopModalController.ParseHexColor(rule.ColorHex, new Color(203, 213, 225));
        return grade switch
        {
            PowerGrade.Anomaly => new Color(250, 204, 21),
            PowerGrade.SpecialGrade => new Color(244, 63, 94),
            PowerGrade.SemiSpecial => new Color(251, 146, 60),
            PowerGrade.Grade1 => new Color(192, 132, 252),
            PowerGrade.Grade2 => new Color(96, 165, 250),
            PowerGrade.Grade3 => new Color(74, 222, 128),
            _ => new Color(203, 213, 225)
        };
    }

    private static string FormatIndividualityGradeTag(IndividualityDefinition ind, ImmutableWorldContent content)
    {
        var baseName = content.GradeBands.TryGetValue(ind.Grade, out var band)
            ? content.Glossary.Resolve(band.NameKey)
            : ind.Grade.ToString();
        var fixedChance = SixPathTreeEngine.ResolveFixedRollChance(ind, content);
        if (fixedChance.HasValue)
            return $"[{baseName} | {fixedChance.Value * 100.0:0.##}%]";
        return $"[{baseName}]";
    }

    private sealed class LayoutTreeItem
    {
        public required string Id { get; init; }
        public required bool IsBridge { get; init; }
        public required SkillTreeNodeKind Kind { get; init; }
        public required float Radius { get; init; }
        public required SkillVisualSpec Visual { get; init; }
        public required SkillFocusCategory Category { get; init; }
        public required bool IsSubUpgrade { get; init; }
        public string? ParentId { get; set; }
        public int Depth { get; set; }
        public float X { get; set; }
        public List<LayoutTreeItem> Children { get; } = [];
    }

    private sealed class SubtreeContours
    {
        public required Dictionary<int, float> Left { get; init; }
        public required Dictionary<int, float> Right { get; init; }
    }

    /// <summary>
    /// Calcula o layout radial unificado 100% planar (Reingold–Tilford por contornos em setores angulares):
    /// - Cada caminho (incluindo suas pontes visíveis ancoradas) é montado como árvore enraizada limpa;
    /// - Subárvores irmãs têm contornos rigorosamente disjuntos em todas as profundidades (0 cruzamentos de arestas);
    /// - Os raios de cada camada garantem: (1) permanência estrita dentro do setor angular sem invadir vizinhos,
    ///   (2) fluxo estritamente radial para fora (||filho|| > ||pai||), e (3) fórmula exata de folga entre toda aresta
    ///   e qualquer outro nó da árvore (nenhuma linha jamais corta outra skill ou melhoria).
    /// </summary>
    public static Dictionary<string, RadialTreeNodePlacement> ComputeRadialLayout(
        CharacterTreeSyncPacket tree,
        ImmutableWorldContent content)
    {
        var result = new Dictionary<string, RadialTreeNodePlacement>(StringComparer.Ordinal);
        var variantLookup = BuildVariantLookup(tree, content);
        var pathCount = Math.Max(1, tree.AssignedVariantIds.Count);
        var sectorAngle = (MathF.PI * 2f) / pathCount;

        const float rootRadius = 145f;
        const float firstDepthStep = 74f;
        const float normalDepthStep = 64f;
        const float minNodeSpacing = 54f;
        const float sectorBoundaryMargin = 22f;
        const float edgeNodeClearance = 14f;

        var bridgeLookup = variantLookup.Values
            .SelectMany(v => v.Variant.Bridges)
            .GroupBy(b => b.BridgeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var placedBridges = new HashSet<string>(StringComparer.Ordinal);
        var bridgesByAnchor = new Dictionary<string, List<BridgeNodeDefinition>>(StringComparer.Ordinal);
        foreach (var bid in tree.VisibleBridgeIds)
        {
            if (!bridgeLookup.TryGetValue(bid, out var bDef))
                continue;
            if (!bridgesByAnchor.TryGetValue(bDef.AnchorNodeId, out var list))
            {
                list = [];
                bridgesByAnchor[bDef.AnchorNodeId] = list;
            }
            list.Add(bDef);
        }

        for (var pathIdx = 0; pathIdx < tree.AssignedVariantIds.Count; pathIdx++)
        {
            var vid = tree.AssignedVariantIds[pathIdx];
            if (!variantLookup.TryGetValue(vid, out var entry))
                continue;

            var centerAngle = (pathIdx * sectorAngle) - (MathF.PI * 0.5f);
            var dir = new Vector2(MathF.Cos(centerAngle), MathF.Sin(centerAngle));
            var perp = new Vector2(-dir.Y, dir.X);

            var itemsById = new Dictionary<string, LayoutTreeItem>(StringComparer.Ordinal);
            foreach (var node in entry.Variant.Nodes)
            {
                var binding = SkillTreePresentationHelper.ParseUpgradeBinding(node.TargetModifierTag);
                itemsById[node.NodeId] = new LayoutTreeItem
                {
                    Id = node.NodeId,
                    IsBridge = false,
                    Kind = node.Kind,
                    Radius = GetNodeBaseRadius(node.Kind, binding.IsSubUpgrade),
                    Visual = ResolveNodeVisual(node, entry.Individuality.Id, pathIdx, content),
                    Category = SkillTreePresentationHelper.ClassifyNode(node, content),
                    IsSubUpgrade = binding.IsSubUpgrade
                };
            }

            // Conecta cada nó ao seu pai primário dentro da variante
            var roots = new List<LayoutTreeItem>();
            foreach (var node in entry.Variant.Nodes)
            {
                var item = itemsById[node.NodeId];
                var primaryParentId = node.ParentNodeIds.FirstOrDefault(itemsById.ContainsKey);
                if (primaryParentId is not null)
                {
                    item.ParentId = primaryParentId;
                    itemsById[primaryParentId].Children.Add(item);
                }
                else
                {
                    roots.Add(item);
                }
            }

            // Incorpora pontes visíveis diretamente como folhas filhas de seu AnchorNodeId
            // para evitar linhas longas atravessando a árvore
            foreach (var node in entry.Variant.Nodes)
            {
                if (!bridgesByAnchor.TryGetValue(node.NodeId, out var anchorBridges))
                    continue;

                var anchorItem = itemsById[node.NodeId];
                foreach (var bDef in anchorBridges.OrderBy(b => b.BridgeId, StringComparer.Ordinal))
                {
                    if (!placedBridges.Add(bDef.BridgeId))
                        continue;

                    var bridgeItem = new LayoutTreeItem
                    {
                        Id = bDef.BridgeId,
                        IsBridge = true,
                        Kind = SkillTreeNodeKind.Keystone,
                        Radius = 17f,
                        Visual = ResolveBridgeVisual(bDef),
                        Category = SkillFocusCategory.SummonDomainUtility,
                        IsSubUpgrade = false,
                        ParentId = anchorItem.Id
                    };
                    itemsById[bDef.BridgeId] = bridgeItem;
                    anchorItem.Children.Add(bridgeItem);
                }
            }

            if (roots.Count == 0)
                continue;

            // Ordena os filhos de cada nó com simetria visual:
            // - Raiz com 2 braços de skill + melhorias: [BraçoEsq, Melhorias..., BraçoDir]
            // - Skill de braço com próxima skill + melhorias: [MelhoriaEsq, ProxSkill, MelhoriaDir]
            static void OrderChildrenAndSetDepth(LayoutTreeItem u, int depth)
            {
                u.Depth = depth;
                if (u.Children.Count > 1)
                {
                    var skillKids = u.Children
                        .Where(c => !c.IsBridge && c.Kind is SkillTreeNodeKind.Active or SkillTreeNodeKind.Supreme)
                        .OrderBy(c => c.Id, StringComparer.Ordinal)
                        .ToList();
                    var otherKids = u.Children
                        .Where(c => c.IsBridge || c.Kind is not (SkillTreeNodeKind.Active or SkillTreeNodeKind.Supreme))
                        .OrderBy(c => c.IsBridge ? 1 : 0)
                        .ThenBy(c => c.Id, StringComparer.Ordinal)
                        .ToList();

                    u.Children.Clear();
                    if (skillKids.Count >= 2)
                    {
                        var leftHalf = skillKids.Count / 2;
                        for (var i = 0; i < leftHalf; i++) u.Children.Add(skillKids[i]);
                        u.Children.AddRange(otherKids);
                        for (var i = leftHalf; i < skillKids.Count; i++) u.Children.Add(skillKids[i]);
                    }
                    else if (skillKids.Count == 1)
                    {
                        var leftOther = otherKids.Count / 2;
                        for (var i = 0; i < leftOther; i++) u.Children.Add(otherKids[i]);
                        u.Children.Add(skillKids[0]);
                        for (var i = leftOther; i < otherKids.Count; i++) u.Children.Add(otherKids[i]);
                    }
                    else
                    {
                        u.Children.AddRange(otherKids);
                    }
                }

                foreach (var child in u.Children)
                    OrderChildrenAndSetDepth(child, depth + 1);
            }

            // Reingold–Tilford por contornos exatos (sem sobreposição horizontal em nenhuma profundidade)
            static SubtreeContours LayoutSubtree(LayoutTreeItem u, float spacing)
            {
                if (u.Children.Count == 0)
                {
                    u.X = 0f;
                    return new SubtreeContours
                    {
                        Left = new Dictionary<int, float> { [u.Depth] = 0f },
                        Right = new Dictionary<int, float> { [u.Depth] = 0f }
                    };
                }

                var childContours = new SubtreeContours[u.Children.Count];
                for (var i = 0; i < u.Children.Count; i++)
                    childContours[i] = LayoutSubtree(u.Children[i], spacing);

                var offsets = new float[u.Children.Count];
                var mergedLeft = new Dictionary<int, float>(childContours[0].Left);
                var mergedRight = new Dictionary<int, float>(childContours[0].Right);

                for (var i = 1; i < u.Children.Count; i++)
                {
                    var shift = 0f;
                    foreach (var (d, childLeftX) in childContours[i].Left)
                    {
                        if (mergedRight.TryGetValue(d, out var prevRightX))
                        {
                            var needed = (prevRightX + spacing) - childLeftX;
                            if (needed > shift)
                                shift = needed;
                        }
                    }

                    offsets[i] = shift;

                    foreach (var (d, childLeftX) in childContours[i].Left)
                    {
                        var shifted = childLeftX + shift;
                        if (!mergedLeft.TryGetValue(d, out var cur) || shifted < cur)
                            mergedLeft[d] = shifted;
                    }
                    foreach (var (d, childRightX) in childContours[i].Right)
                    {
                        var shifted = childRightX + shift;
                        if (!mergedRight.TryGetValue(d, out var cur) || shifted > cur)
                            mergedRight[d] = shifted;
                    }
                }

                var mid = 0.5f * (offsets[0] + offsets[u.Children.Count - 1]);
                for (var i = 0; i < u.Children.Count; i++)
                {
                    var delta = offsets[i] - mid;
                    ShiftSubtreeX(u.Children[i], delta);
                }

                var shiftedLeft = new Dictionary<int, float>(mergedLeft.Count + 1) { [u.Depth] = 0f };
                var shiftedRight = new Dictionary<int, float>(mergedRight.Count + 1) { [u.Depth] = 0f };
                foreach (var (d, lx) in mergedLeft)
                    shiftedLeft[d] = lx - mid;
                foreach (var (d, rx) in mergedRight)
                    shiftedRight[d] = rx - mid;

                u.X = 0f;
                return new SubtreeContours { Left = shiftedLeft, Right = shiftedRight };
            }

            static void ShiftSubtreeX(LayoutTreeItem u, float delta)
            {
                if (MathF.Abs(delta) < 0.0001f)
                    return;
                u.X += delta;
                foreach (var c in u.Children)
                    ShiftSubtreeX(c, delta);
            }

            if (roots.Count == 1)
            {
                OrderChildrenAndSetDepth(roots[0], 0);
                _ = LayoutSubtree(roots[0], minNodeSpacing);
            }
            else
            {
                var virtualRoot = new LayoutTreeItem
                {
                    Id = "__virtual_root__",
                    IsBridge = false,
                    Kind = SkillTreeNodeKind.Active,
                    Radius = 17f,
                    Visual = roots[0].Visual,
                    Category = roots[0].Category,
                    IsSubUpgrade = false
                };
                virtualRoot.Children.AddRange(roots.OrderBy(r => r.Id, StringComparer.Ordinal));
                OrderChildrenAndSetDepth(virtualRoot, -1);
                _ = LayoutSubtree(virtualRoot, minNodeSpacing);
            }

            // Calcula o raio exato de cada camada d = 0..maxDepth garantindo:
            // 1. Permanência estrita dentro do setor angular (sem encostar nas divisórias ou setores vizinhos)
            // 2. Fluxo estritamente para fora (||filho|| > ||pai||)
            // 3. Folga geométrica exata entre TODA aresta (u -> v) e QUALQUER outro nó w das camadas d-1 e d
            var allItems = itemsById.Values.ToList();
            var maxDepth = allItems.Max(i => i.Depth);
            var byDepth = new List<LayoutTreeItem>[maxDepth + 1];
            for (var d = 0; d <= maxDepth; d++)
                byDepth[d] = [];
            foreach (var item in allItems)
                byDepth[item.Depth].Add(item);

            var layerR = new float[maxDepth + 1];
            layerR[0] = rootRadius;

            var enforceSectorCone = pathCount >= 3;
            var halfSector = sectorAngle * 0.5f;
            var sinHalf = MathF.Sin(halfSector);
            var cosHalf = MathF.Cos(halfSector);

            for (var d = 1; d <= maxDepth; d++)
            {
                var prevR = layerR[d - 1];
                var r = prevR + (d == 1 ? firstDepthStep : normalDepthStep);

                // 1. Contenção estrita no cone do setor
                if (enforceSectorCone)
                {
                    foreach (var v in byDepth[d])
                    {
                        var neededR = ((MathF.Abs(v.X) * cosHalf) + v.Radius + sectorBoundaryMargin) / sinHalf;
                        if (neededR > r)
                            r = neededR;
                    }
                }

                // 2. Fluxo radial estritamente crescente (||v|| > ||u||)
                foreach (var v in byDepth[d])
                {
                    if (v.ParentId is null || !itemsById.TryGetValue(v.ParentId, out var u))
                        continue;

                    var diffSq = (u.X * u.X) - (v.X * v.X);
                    if (diffSq > 0f)
                    {
                        var neededOutward = MathF.Sqrt((prevR * prevR) + diffSq) + 10f;
                        if (neededOutward > r)
                            r = neededOutward;
                    }
                }

                // 3. Garantia exata: nenhuma aresta (u -> v) passa perto de qualquer outro nó w em d-1 ou d
                foreach (var v in byDepth[d])
                {
                    if (v.ParentId is null || !itemsById.TryGetValue(v.ParentId, out var u))
                        continue;

                    var dxEdge = v.X - u.X;
                    var absEdge = MathF.Abs(dxEdge);
                    if (absEdge < 0.001f)
                        continue;

                    foreach (var w in byDepth[d - 1])
                    {
                        if (ReferenceEquals(w, u))
                            continue;
                        var dxW = w.X - u.X;
                        if (dxW * dxEdge <= 0f)
                            continue;

                        var clearance = w.Radius + edgeNodeClearance;
                        var absW = MathF.Abs(dxW);
                        if (absW > clearance + 0.5f)
                        {
                            var minDeltaR = (clearance * absEdge) / MathF.Sqrt((absW * absW) - (clearance * clearance));
                            var neededR = prevR + minDeltaR + 2f;
                            if (neededR > r)
                                r = neededR;
                        }
                    }

                    foreach (var w in byDepth[d])
                    {
                        if (ReferenceEquals(w, v))
                            continue;
                        var dxW = w.X - v.X;
                        if (dxW * (-dxEdge) <= 0f)
                            continue;

                        var clearance = w.Radius + edgeNodeClearance;
                        var absW = MathF.Abs(dxW);
                        if (absW > clearance + 0.5f)
                        {
                            var minDeltaR = (clearance * absEdge) / MathF.Sqrt((absW * absW) - (clearance * clearance));
                            var neededR = prevR + minDeltaR + 2f;
                            if (neededR > r)
                                r = neededR;
                        }
                    }
                }

                layerR[d] = r;
            }

            foreach (var item in allItems)
            {
                var pos = (dir * layerR[item.Depth]) + (perp * item.X);
                result[item.Id] = new RadialTreeNodePlacement(
                    item.Id,
                    pos,
                    item.Radius,
                    item.IsBridge,
                    pathIdx,
                    item.Kind,
                    item.Visual,
                    item.Category,
                    item.IsSubUpgrade);
            }
        }

        // Fallback defensivo para pontes cuja âncora não pertença às variantes atribuídas
        var maxPlacedRadius = result.Count > 0 ? result.Values.Max(p => p.WorldPosition.Length()) : 240f;
        var orphanIdx = 0;
        foreach (var bid in tree.VisibleBridgeIds)
        {
            if (placedBridges.Contains(bid) || !bridgeLookup.TryGetValue(bid, out var bridge))
                continue;

            var ang = orphanIdx * 0.55f;
            orphanIdx++;
            var bridgePos = new Vector2(MathF.Cos(ang) * (maxPlacedRadius + 90f), MathF.Sin(ang) * (maxPlacedRadius + 90f));
            result[bid] = new RadialTreeNodePlacement(
                bid, bridgePos, BaseRadius: 17f, IsBridge: true, 0, SkillTreeNodeKind.Keystone, ResolveBridgeVisual(bridge), SkillFocusCategory.SummonDomainUtility, IsSubUpgrade: false);
        }

        return result;
    }

    private void DrawUnifiedRadialCanvas(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        CharacterTreeSyncPacket tree,
        Dictionary<string, (IndividualityDefinition Individuality, TreeVariantDefinition Variant)> variantLookup,
        HashSet<string> allocatedSet,
        MouseState mouse)
    {
        var canvasCenter = new Vector2(_canvasRect.Center.X, _canvasRect.Center.Y);
        Vector2 ToScreen(Vector2 worldPos) => canvasCenter + PanOffset + (worldPos * Zoom);

        var placements = ComputeRadialLayout(tree, hud.Content);
        var hubScreen = ToScreen(Vector2.Zero);

        // 1. Divisórias sutis de fundo entre setores (apenas quando há 2+ caminhos)
        var pathCount = Math.Max(1, tree.AssignedVariantIds.Count);
        var sectorAngle = (MathF.PI * 2f) / pathCount;
        if (pathCount >= 2)
        {
            var maxWorldR = placements.Count > 0
                ? placements.Values.Max(p => p.WorldPosition.Length()) + 160f
                : 1800f;
            for (var i = 0; i < pathCount; i++)
            {
                var dividerAngle = ((i + 0.5f) * sectorAngle) - (MathF.PI * 0.5f);
                var endWorld = new Vector2(MathF.Cos(dividerAngle) * maxWorldR, MathF.Sin(dividerAngle) * maxWorldR);
                DrawClippedLine(sb, sprites, hubScreen, ToScreen(endWorld), new Color(26, 30, 44), 1, _canvasRect);
            }
        }

        // 2. Conexões (arestas) entre Centro -> Raízes e Pai -> Filho
        foreach (var vid in tree.AssignedVariantIds)
        {
            if (!variantLookup.TryGetValue(vid, out var entry))
                continue;

            foreach (var node in entry.Variant.Nodes)
            {
                if (!placements.TryGetValue(node.NodeId, out var childPl))
                    continue;

                var childScreen = ToScreen(childPl.WorldPosition);
                if (node.ParentNodeIds.Count == 0)
                {
                    var isAlloc = allocatedSet.Contains(node.NodeId);
                    var col = isAlloc ? new Color(245, 208, 96) : new Color(75, 165, 210);
                    DrawClippedLine(sb, sprites, hubScreen, childScreen, col, isAlloc ? 3 : 2, _canvasRect);
                    continue;
                }

                foreach (var parentId in node.ParentNodeIds)
                {
                    if (!placements.TryGetValue(parentId, out var parentPl))
                        continue;

                    var bothAllocated = allocatedSet.Contains(node.NodeId) && allocatedSet.Contains(parentId);
                    var parentAllocated = allocatedSet.Contains(parentId);
                    var isSkillBackbone = (node.Kind is SkillTreeNodeKind.Active or SkillTreeNodeKind.Supreme) &&
                        (parentPl.Kind is SkillTreeNodeKind.Active or SkillTreeNodeKind.Supreme);
                    var catCol = SkillTreePresentationHelper.GetCategoryColor(childPl.Category);

                    var lineCol = bothAllocated
                        ? new Color(250, 218, 102)
                        : parentAllocated
                            ? Color.Lerp(catCol, Color.White, 0.25f)
                            : isSkillBackbone
                                ? new Color(82, 92, 118)
                                : catCol * 0.42f;

                    var thickness = bothAllocated ? 3 : (isSkillBackbone ? 3 : 2);
                    DrawClippedLine(
                        sb,
                        sprites,
                        ToScreen(parentPl.WorldPosition),
                        childScreen,
                        lineCol,
                        thickness,
                        _canvasRect);
                }
            }
        }

        // Conexões das Pontes com seus nós âncora
        var bridgeLookup = variantLookup.Values
            .SelectMany(v => v.Variant.Bridges)
            .GroupBy(b => b.BridgeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var bid in tree.VisibleBridgeIds)
        {
            if (!placements.TryGetValue(bid, out var bridgePl) || !bridgeLookup.TryGetValue(bid, out var bDef))
                continue;
            if (!placements.TryGetValue(bDef.AnchorNodeId, out var anchorPl))
                continue;

            var bothAlloc = allocatedSet.Contains(bid) && allocatedSet.Contains(bDef.AnchorNodeId);
            var col = bothAlloc ? new Color(255, 215, 95) : new Color(155, 110, 235);
            DrawClippedLine(sb, sprites, ToScreen(anchorPl.WorldPosition), ToScreen(bridgePl.WorldPosition), col, bothAlloc ? 3 : 2, _canvasRect);
        }

        // 3. Medalhão Central (Origem da Árvore)
        var hubR = Math.Clamp(34f * Zoom, 14f, 64f);
        if (IsCircleInsideCanvas(hubScreen, hubR, _canvasRect))
        {
            DrawCircleOrb(sb, sprites, hubScreen, hubR, new Color(46, 38, 22), new Color(245, 205, 95), ringThicknessScale: 1.0f);
            var hubText = "ORIGEM";
            var hw = font.MeasureWidth(hubText, 1);
            font.DrawOutlined(sb, hubText, (int)(hubScreen.X - (hw * 0.5f)), (int)(hubScreen.Y - 4), new Color(255, 230, 140), scale: 1);
        }

        // 4. Rótulos discretos de cada setor (nome da Individualidade perto do centro)
        for (var i = 0; i < tree.AssignedVariantIds.Count; i++)
        {
            var vid = tree.AssignedVariantIds[i];
            if (!variantLookup.TryGetValue(vid, out var entry))
                continue;

            var centerAngle = (i * sectorAngle) - (MathF.PI * 0.5f);
            var labelPos = ToScreen(new Vector2(MathF.Cos(centerAngle) * 84f, MathF.Sin(centerAngle) * 84f));
            var indName = hud.Content.Glossary.Resolve(entry.Individuality.NameKey);
            if (indName.Length > 14) indName = indName[..14];
            var lw = font.MeasureWidth(indName, 1);
            var lx = (int)(labelPos.X - (lw * 0.5f));
            var ly = (int)(labelPos.Y - 4);
            if (lx >= _canvasRect.X + 4 && lx + lw <= _canvasRect.Right - 4 && ly >= _canvasRect.Y + 4 && ly <= _canvasRect.Bottom - 14)
                font.DrawOutlined(sb, indName, lx, ly, new Color(220, 200, 145, 220), scale: 1);
        }

        // 5. Nós em formato de pequena bolinha exibindo APENAS a imagem do efeito da skill
        foreach (var pl in placements.Values)
        {
            var screenPos = ToScreen(pl.WorldPosition);
            var screenR = Math.Clamp(pl.BaseRadius * Zoom, 6f, 44f);
            if (!IsCircleInsideCanvas(screenPos, screenR, _canvasRect))
                continue;

            _renderedNodes.Add((pl.Id, screenPos, screenR, pl.IsBridge));

            var isAllocated = allocatedSet.Contains(pl.Id);
            var isAvailable = !isAllocated && CanAllocate(hud, pl.Id, out _);
            var isSelected = string.Equals(_selectedId, pl.Id, StringComparison.Ordinal);
            var isHovered = Vector2.DistanceSquared(new Vector2(mouse.X, mouse.Y), screenPos) <= (screenR + 3f) * (screenR + 3f);

            var catColor = SkillTreePresentationHelper.GetCategoryColor(pl.Category);
            var fill = isAllocated
                ? Color.Lerp(new Color(26, 32, 38), catColor, 0.36f)
                : isAvailable
                    ? Color.Lerp(new Color(22, 26, 38), catColor, isHovered ? 0.38f : 0.24f)
                    : Color.Lerp(new Color(16, 18, 26), catColor, isHovered ? 0.22f : 0.10f);

            var ringColor = isSelected
                ? Color.White
                : isAllocated
                    ? catColor
                    : isAvailable
                        ? Color.Lerp(catColor, Color.White, 0.32f)
                        : catColor * 0.62f;

            // Halo externo dourado para nós alocados e branco/âmbar para selecionado/hover
            if (isAllocated)
                DrawCircleOrb(sb, sprites, screenPos, screenR + 2.5f, Color.Transparent, new Color(255, 218, 92), 1.0f);
            if (isSelected || isHovered)
                DrawCircleOrb(sb, sprites, screenPos, screenR + (isAllocated ? 4.5f : 3f), Color.Transparent, isSelected ? Color.White : new Color(255, 234, 150), 1.0f);

            DrawCircleOrb(sb, sprites, screenPos, screenR, fill, ringColor, 1.0f);

            // Apenas a imagem do efeito da skill dentro da bolinha (usando sprite sheet HD 2D do Nano Banana!)
            var (vfxSheet, vfxSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(pl.VisualSpec);
            var iconSize = Math.Max(8, (int)MathF.Round(screenR * 1.48f));
            var iconRect = new Rectangle(
                (int)MathF.Round(screenPos.X - (iconSize * 0.5f)),
                (int)MathF.Round(screenPos.Y - (iconSize * 0.5f)),
                iconSize,
                iconSize);
            var iconTint = isAllocated || isAvailable || isSelected || isHovered
                ? Color.White
                : new Color(155, 162, 180, 215);
            sb.Draw(vfxSheet, iconRect, vfxSrc0, iconTint);
        }
    }

    /// <summary>
    /// Desenha a legenda de cores por foco/categoria no canto inferior esquerdo da Skill Tree,
    /// dimensionada dinamicamente conforme o tamanho de fonte escolhido (Pequeno / Médio / Grande).
    /// </summary>
    private static void DrawCategoryLegend(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle canvasRect)
    {
        var items = SkillTreePresentationHelper.LegendItems;
        var rowH = Math.Max(16, font.LineHeight(1) + 4);
        var footer1 = "Grande: Skill | Media: Melhoria";
        var footer2 = "Pequena: Sub-melhoria | Ouro: Aloc.";

        var maxLineW = Math.Max(font.MeasureWidth("LEGENDA DA ARVORE", 1), Math.Max(font.MeasureWidth(footer1, 1), font.MeasureWidth(footer2, 1)));
        foreach (var item in items)
            maxLineW = Math.Max(maxLineW, font.MeasureWidth($"{item.ColorName}: {item.ShortLabel}", 1) + 18);

        var boxW = Math.Min(canvasRect.Width - 20, Math.Max(236, maxLineW + 24));
        var boxH = 12 + rowH + (items.Length * rowH) + 8 + (rowH * 2) + 8;
        var lx = canvasRect.X + 10;
        var ly = canvasRect.Bottom - boxH - 10;
        if (ly < canvasRect.Y + 8 || boxW < 120)
            return;

        DrawPanel(sb, sprites, lx, ly, boxW, boxH, new Color(14, 16, 24, 232), new Color(165, 140, 82));
        font.DrawOutlined(sb, "LEGENDA DA ARVORE", lx + 10, ly + 7, new Color(255, 226, 140), scale: 1);

        var y = ly + 8 + rowH;
        var innerMaxW = boxW - 36;
        foreach (var item in items)
        {
            sb.Draw(sprites.CircleFilled, new Rectangle(lx + 10, y + 1, 11, 11), item.Color);
            sb.Draw(sprites.CircleRing, new Rectangle(lx + 10, y + 1, 11, 11), Color.White);
            var lbl = $"{item.ColorName}: {item.ShortLabel}";
            var fitted = SkillTreePresentationHelper.WrapLines(font, lbl, innerMaxW, scale: 1).FirstOrDefault() ?? lbl;
            font.DrawOutlined(sb, fitted, lx + 27, y, item.Color, scale: 1);
            y += rowH;
        }

        sb.Draw(sprites.WhitePixel, new Rectangle(lx + 8, y + 2, boxW - 16, 1), new Color(75, 82, 102));
        y += 6;
        var f1 = SkillTreePresentationHelper.WrapLines(font, footer1, boxW - 20, scale: 1).FirstOrDefault() ?? footer1;
        var f2 = SkillTreePresentationHelper.WrapLines(font, footer2, boxW - 20, scale: 1).FirstOrDefault() ?? footer2;
        font.DrawOutlined(sb, f1, lx + 10, y, new Color(195, 205, 225), scale: 1);
        y += rowH;
        font.DrawOutlined(sb, f2, lx + 10, y, new Color(255, 222, 110), scale: 1);
    }

    private void DrawDetailsPanel(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        Rectangle rect,
        HashSet<string> allocatedSet,
        MouseState mouse,
        double nowSec)
    {
        var x = rect.X + 14;
        var y = rect.Y + 12;
        var maxTextW = rect.Width - 28;
        var contentBottomLimit = rect.Bottom - 58;

        font.DrawOutlined(sb, "DETALHES & PREVIEW", x, y, new Color(255, 224, 140), scale: 2);
        y += font.LineHeight(2) + 6;

        // Se nenhum nó estiver clicado, mostra o nó sob o mouse em tempo real
        var inspectedId = _selectedId;
        if (inspectedId is null && _canvasRect.Contains(mouse.X, mouse.Y))
        {
            var pt = new Vector2(mouse.X, mouse.Y);
            for (var i = _renderedNodes.Count - 1; i >= 0; i--)
            {
                var (nid, c, r, _) = _renderedNodes[i];
                var hr = MathF.Max(10f, r + 3f);
                if (Vector2.DistanceSquared(pt, c) <= hr * hr)
                {
                    inspectedId = nid;
                    break;
                }
            }
        }

        if (inspectedId is null)
        {
            DrawWrappedText(sb, font, "Clique ou passe o mouse em qualquer no da arvore para assistir o preview animado da skill e ver todos os detalhes.", x, ref y, maxTextW, new Color(200, 212, 232), scale: 1, maxY: contentBottomLimit);
            y += 10;
            font.DrawOutlined(sb, "ORGANIZACAO DA ARVORE:", x, y, new Color(245, 210, 115), scale: 1);
            y += 18;
            DrawWrappedText(sb, font, "- Skills se conectam apenas a outras Skills.", x, ref y, maxTextW, new Color(175, 225, 255), scale: 1, maxY: contentBottomLimit);
            DrawWrappedText(sb, font, "- Melhorias ficam ligadas SOMENTE a skill que aprimoram.", x, ref y, maxTextW, new Color(160, 245, 195), scale: 1, maxY: contentBottomLimit);
            DrawWrappedText(sb, font, "- Sub-melhorias ficam ligadas SOMENTE a melhoria pai.", x, ref y, maxTextW, new Color(255, 225, 140), scale: 1, maxY: contentBottomLimit);
            y += 10;
            font.DrawOutlined(sb, "CONTROLES:", x, y, new Color(245, 210, 115), scale: 1);
            y += 18;
            DrawWrappedText(sb, font, "Ctrl + Scroll: Zoom | Scroll + Arrastar: Mover | [R]: Centro", x, ref y, maxTextW, new Color(150, 235, 255), scale: 1, maxY: contentBottomLimit);
            return;
        }

        var nodeDef = FindNode(hud, inspectedId);
        var bridgeDef = nodeDef is null ? FindBridge(hud, inspectedId) : null;
        var selfOutfit = hud.Entities.GetValueOrDefault(hud.SelfEntityId)?.OutfitId ?? (ushort)128;

        if (nodeDef is not null)
        {
            var category = SkillTreePresentationHelper.ClassifyNode(nodeDef, hud.Content);
            var catColor = SkillTreePresentationHelper.GetCategoryColor(category);
            var binding = SkillTreePresentationHelper.ParseUpgradeBinding(nodeDef.TargetModifierTag);

            SpatialSkillDefinition? previewSkill = null;
            if (!string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId))
                hud.Content.Skills.TryGetValue(nodeDef.GrantedSkillId, out previewSkill);
            else if (binding.HasOwnerSkill)
                hud.Content.Skills.TryGetValue(binding.OwnerSkillId!, out previewSkill);

            // Título + Categoria (com quebra de linha estrita dentro de maxTextW)
            var ownerInd = hud.Content.TreeVariants.Values
                .Where(v => v.Nodes.Any(n => n.NodeId == nodeDef.NodeId))
                .Select(v => hud.Content.Individualities.GetValueOrDefault(v.IndividualityId))
                .FirstOrDefault(i => i is not null);
            if (ownerInd is not null)
            {
                var gCol = GetIndividualityGradeColor(ownerInd.Grade, hud.Content);
                var gTag = $"{hud.Content.Glossary.Resolve(ownerInd.NameKey)} {FormatIndividualityGradeTag(ownerInd, hud.Content)}";
                DrawWrappedText(sb, font, gTag, x, ref y, maxTextW, gCol, scale: 1, maxY: contentBottomLimit);
            }
            var isGrantedSkillNode = previewSkill is not null && !string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId);
            var title = isGrantedSkillNode
                ? hud.Content.Glossary.Resolve(previewSkill!.NameKey)
                : hud.Content.Glossary.Resolve(nodeDef.NameKey);
            DrawWrappedText(sb, font, title, x, ref y, maxTextW, Color.White, scale: 2, maxY: contentBottomLimit);
            y += 2;

            var roleTag = isGrantedSkillNode && previewSkill!.IsPassiveActivation
                ? "Skill Passiva (Ativacao Automatica)"
                : nodeDef.Kind is SkillTreeNodeKind.Active or SkillTreeNodeKind.Supreme
                    ? TranslateKind(nodeDef.Kind)
                    : binding.IsSubUpgrade
                        ? "Melhoria de Melhoria"
                        : "Melhoria de Skill";
            DrawWrappedText(sb, font, $"{roleTag} | {SkillTreePresentationHelper.GetCategoryLabel(category)}", x, ref y, maxTextW, catColor, scale: 1, maxY: contentBottomLimit);
            DrawWrappedText(sb, font, $"Custo: {nodeDef.PointCost}pt | Nv.{nodeDef.RequiredLevel} | Tier {nodeDef.Tier}", x, ref y, maxTextW, new Color(205, 218, 236), scale: 1, maxY: contentBottomLimit);
            y += 4;

            // Pequeno Vídeo / Preview Animado em Tempo Real da Skill (e do efeito da melhoria!)
            if (previewSkill is not null && y + 114 < contentBottomLimit)
            {
                var previewH = Math.Clamp((rect.Height / 5), 104, 128);
                var previewRect = new Rectangle(x, y, maxTextW, previewH);
                SkillTreePresentationHelper.DrawAnimatedSkillPreview(
                    sb, font, sprites, hud.Content, previewRect, previewSkill, binding.EffectTag, selfOutfit, nowSec);
                y = previewRect.Bottom + 8;
            }

            // Vínculo hierárquico explícito (qual skill ou melhoria pai este nó aprimora)
            if (binding.IsSubUpgrade && !string.IsNullOrWhiteSpace(binding.ParentUpgradeNodeId) && y < contentBottomLimit - 16)
            {
                var pNode = FindNode(hud, binding.ParentUpgradeNodeId);
                var pName = pNode is not null ? hud.Content.Glossary.Resolve(pNode.NameKey) : binding.ParentUpgradeNodeId;
                DrawWrappedText(sb, font, $"Aprimora melhoria: {pName}", x, ref y, maxTextW, new Color(255, 224, 130), scale: 1, maxY: contentBottomLimit);
                y += 3;
            }
            if (previewSkill is not null && string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId) && y < contentBottomLimit - 16)
            {
                var ownerName = hud.Content.Glossary.Resolve(previewSkill.NameKey);
                DrawWrappedText(sb, font, $"Exclusivo da skill: {ownerName}", x, ref y, maxTextW, new Color(135, 235, 255), scale: 1, maxY: contentBottomLimit);
                y += 3;
            }

            // Explicação rica em português do que a skill / melhoria faz!
            if (previewSkill is not null && !string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId))
            {
                var stats = SkillTreePresentationHelper.BuildSkillTacticalStatsLine(previewSkill);
                DrawWrappedText(sb, font, stats, x, ref y, maxTextW, new Color(255, 218, 125), scale: 1, maxY: contentBottomLimit);
                y += 4;
                var richExplain = SkillTreePresentationHelper.BuildRichSkillExplanation(previewSkill, hud.Content);
                DrawWrappedText(sb, font, richExplain, x, ref y, maxTextW, new Color(220, 230, 245), scale: 1, maxY: contentBottomLimit);
            }
            else
            {
                var desc = hud.Content.Glossary.Resolve(nodeDef.DescriptionKey);
                DrawWrappedText(sb, font, desc, x, ref y, maxTextW, new Color(220, 230, 245), scale: 1, maxY: contentBottomLimit);
                var effectLabel = DescribeMechanicalEffectTag(nodeDef.TargetModifierTag);
                if (!string.IsNullOrEmpty(effectLabel) && y < contentBottomLimit - 16)
                {
                    y += 4;
                    DrawWrappedText(sb, font, $"Efeito: {effectLabel}", x, ref y, maxTextW, new Color(130, 245, 195), scale: 1, maxY: contentBottomLimit);
                }
            }

            if (nodeDef.DamageMultiplierBonus > 0.0001 && y < contentBottomLimit - 16)
            {
                y += 3;
                DrawWrappedText(sb, font, $"+{nodeDef.DamageMultiplierBonus * 100.0:F1}% Potencia", x, ref y, maxTextW, new Color(255, 210, 110), scale: 1, maxY: contentBottomLimit);
            }
            if (nodeDef.CooldownReductionMs > 0 && y < contentBottomLimit - 16)
            {
                DrawWrappedText(sb, font, $"-{nodeDef.CooldownReductionMs}ms Recarga", x, ref y, maxTextW, new Color(165, 235, 255), scale: 1, maxY: contentBottomLimit);
            }

            // Botões rápidos de equipar na Hotbar quando a skill ativa (não-passiva) já está alocada
            if (allocatedSet.Contains(nodeDef.NodeId) &&
                !string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId) &&
                previewSkill is not null &&
                previewSkill.IsPassiveActivation &&
                y < contentBottomLimit - 24)
            {
                y += 6;
                DrawWrappedText(sb, font, "PASSIVA ATIVA: dispara automaticamente em combate (nao precisa equipar na Hotbar).", x, ref y, maxTextW, new Color(130, 245, 170), scale: 1, maxY: contentBottomLimit);
            }
            else if (allocatedSet.Contains(nodeDef.NodeId) && !string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId) && y < contentBottomLimit - 58)
            {
                _equipHotbarSkillId = nodeDef.GrantedSkillId;
                y += 6;
                font.DrawOutlined(sb, "EQUIPAR NA HOTBAR:", x, y, new Color(255, 224, 140), scale: 1);
                y += 16;
                var slotBtnW = Math.Max(32, (maxTextW - 21) / 4);
                for (var s = 0; s < 8; s++)
                {
                    var col = s % 4;
                    var row = s / 4;
                    var bx = x + (col * (slotBtnW + 7));
                    var by = y + (row * 26);
                    var bRect = new Rectangle(bx, by, slotBtnW, 22);
                    _equipHotbarBtnRects[s] = bRect;
                    var isBoundHere = s < hud.Hotbar.Count &&
                        hud.Hotbar[s].Kind == HotbarSlotKind.Skill &&
                        string.Equals(hud.Hotbar[s].TargetId, nodeDef.GrantedSkillId, StringComparison.Ordinal);
                    var bHover = bRect.Contains(mouse.X, mouse.Y);
                    DrawPanel(sb, sprites, bRect.X, bRect.Y, bRect.Width, bRect.Height,
                        isBoundHere ? new Color(46, 98, 56) : (bHover ? new Color(56, 66, 88) : new Color(32, 36, 48)),
                        isBoundHere ? new Color(130, 245, 160) : (bHover ? new Color(235, 200, 115) : new Color(95, 104, 125)));
                    var keyLbl = s < hud.Hotbar.Count
                        ? TibiaClientHudState.FormatKeyLabel(hud.Hotbar[s].BoundKey == Keys.None ? TibiaClientHudState.GetDefaultHotbarKey(s) : hud.Hotbar[s].BoundKey)
                        : $"F{s + 1}";
                    var lblW = font.MeasureWidth(keyLbl, 1);
                    font.DrawOutlined(sb, keyLbl, bRect.X + ((bRect.Width - lblW) / 2), bRect.Y + 6,
                        isBoundHere ? new Color(165, 255, 185) : Color.White, scale: 1);
                }
            }
        }
        else if (bridgeDef is not null)
        {
            var title = hud.Content.Glossary.Resolve(bridgeDef.NameKey);
            DrawWrappedText(sb, font, $"[PONTE] {title}", x, ref y, maxTextW, new Color(150, 240, 255), scale: 2, maxY: contentBottomLimit);
            y += 6;
            font.DrawOutlined(sb, $"Custo: {bridgeDef.PointCost}pt | Nv.{bridgeDef.RequiredLevel}", x, y, new Color(215, 225, 240), scale: 1);
            y += 18;
            var desc = hud.Content.Glossary.Resolve(bridgeDef.DescriptionKey);
            DrawWrappedText(sb, font, desc, x, ref y, maxTextW, new Color(210, 220, 236), scale: 1, maxY: contentBottomLimit);
            y += 8;
            if (y < contentBottomLimit - 18) { font.DrawOutlined(sb, $"Combo: +{bridgeDef.ComboBonusMultiplier * 100.0:F0}% | CD: {bridgeDef.InternalCooldownMs}ms", x, y, new Color(255, 215, 110), scale: 1); }
        }

        // Status / Botão de alocação na base do painel de detalhes (quando um nó está selecionado)
        var actionTargetId = _selectedId ?? inspectedId;
        var btnY = rect.Bottom - 48;
        if (allocatedSet.Contains(actionTargetId))
        {
            DrawPanel(sb, sprites, x, btnY, maxTextW, 36, new Color(36, 84, 48), new Color(130, 240, 155));
            var txt = "NO JA ALOCADO";
            var tw = font.MeasureWidth(txt, 2);
            font.DrawOutlined(sb, txt, x + ((maxTextW - tw) / 2), btnY + 11, new Color(165, 255, 185), scale: 2);
        }
        else if (_selectedId is not null && CanAllocate(hud, _selectedId, out _))
        {
            _allocateBtnRect = new Rectangle(x, btnY, maxTextW, 36);
            var hover = _allocateBtnRect.Contains(mouse.X, mouse.Y);
            DrawPanel(sb, sprites, _allocateBtnRect.X, _allocateBtnRect.Y, _allocateBtnRect.Width, _allocateBtnRect.Height,
                hover ? new Color(52, 118, 175) : new Color(36, 86, 136), new Color(110, 235, 255));
            var txt = "ALOCAR PONTO";
            var tw = font.MeasureWidth(txt, 2);
            font.DrawOutlined(sb, txt, _allocateBtnRect.X + ((maxTextW - tw) / 2), _allocateBtnRect.Y + 11, Color.White, scale: 2);
        }
        else if (CanAllocate(hud, actionTargetId, out var reason))
        {
            DrawPanel(sb, sprites, x, btnY, maxTextW, 36, new Color(30, 62, 92), new Color(100, 220, 255));
            var txt = "CLIQUE PARA SELECIONAR";
            var tw = font.MeasureWidth(txt, 1);
            font.DrawOutlined(sb, txt, x + ((maxTextW - tw) / 2), btnY + 13, new Color(185, 240, 255), scale: 1);
        }
        else
        {
            DrawPanel(sb, sprites, x, btnY, maxTextW, 36, new Color(46, 30, 34), new Color(180, 90, 95));
            var err = reason ?? "Bloqueado";
            if (err.Length > 32) err = err[..32];
            var tw = font.MeasureWidth(err, 1);
            font.DrawOutlined(sb, err, x + Math.Max(6, (maxTextW - tw) / 2), btnY + 13, new Color(255, 165, 165), scale: 1);
        }
    }

    private void DrawAttributesTab(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int mx,
        int my,
        int mw,
        int mh,
        MouseState mouse)
    {
        var attrs = hud.AttributesState;
        var level = attrs?.Level ?? hud.SelfLevel;
        var spent = attrs?.SpentPoints ?? 0;
        var maxPts = attrs?.MaxAttributePoints ?? SixPathTreeEngine.ComputeMaxAttributePointsForLevel(level, hud.Content.TreeRules);
        var avail = Math.Max(0, maxPts - spent);
        var attrRules = hud.Content.AttributeRules;

        var subLine = $"Nivel {level}  |  Pontos de Atributo: {spent}/{maxPts} (Livres: {avail})  |  +2/nv ate Nv.100, +1/nv apos Nv.100";
        font.DrawOutlined(sb, subLine, mx + 16, my + 48, avail > 0 ? new Color(130, 245, 165) : new Color(195, 210, 230), scale: 1);

        var contentTop = my + 68;
        var contentH = mh - (contentTop - my) - 30;
        var rightW = Math.Clamp((int)(mw * 0.34f), 310, 400);
        var leftW = mw - rightW - 42;
        var leftRect = new Rectangle(mx + 16, contentTop, leftW, contentH);
        var rightRect = new Rectangle(leftRect.Right + 10, contentTop, rightW, contentH);
        _attrListRect = leftRect;

        DrawPanel(sb, sprites, leftRect.X, leftRect.Y, leftRect.Width, leftRect.Height, new Color(16, 19, 27), new Color(100, 145, 195));
        DrawPanel(sb, sprites, rightRect.X, rightRect.Y, rightRect.Width, rightRect.Height, new Color(22, 25, 34), new Color(165, 136, 78));

        font.DrawOutlined(sb, "ATRIBUTOS DO PERSONAGEM (1-PARA-1)", leftRect.X + 16, leftRect.Y + 12, new Color(255, 224, 140), scale: 2);

        const int listTopOffset = 44;
        const int listBottomPad = 12;
        const int rowH = 62;
        var listAvailH = Math.Max(rowH, leftRect.Height - listTopOffset - listBottomPad);
        _attrMaxVisibleRows = Math.Max(1, listAvailH / rowH);
        var maxScroll = Math.Max(0, AttributeUiLayout.Length - _attrMaxVisibleRows);
        _attrScrollRow = Math.Clamp(_attrScrollRow, 0, maxScroll);

        var showScroll = maxScroll > 0;
        var scrollW = showScroll ? 14 : 0;
        var rowW = leftRect.Width - 28 - (showScroll ? scrollW + 8 : 0);

        // Limpa hitboxes de linhas fora da janela visível para evitar cliques acidentais
        for (var k = 0; k < AttributeUiLayout.Length; k++)
        {
            _attrPlusBtnRects[k] = Rectangle.Empty;
            _attrPlus5BtnRects[k] = Rectangle.Empty;
        }

        var visibleCount = Math.Min(_attrMaxVisibleRows, AttributeUiLayout.Length - _attrScrollRow);
        if (showScroll)
        {
            var rangeTxt = $"Exibindo {_attrScrollRow + 1}-{_attrScrollRow + visibleCount} de {AttributeUiLayout.Length} (Role com o scroll)";
            var rangeW = font.MeasureWidth(rangeTxt, 1);
            font.DrawOutlined(sb, rangeTxt, leftRect.Right - rangeW - 16, leftRect.Y + 18, new Color(155, 195, 230), scale: 1);
        }

        var isInfiniteArchon = hud.ArchonState?.SelfHasInfiniteStats == true;
        for (var v = 0; v < visibleCount; v++)
        {
            var i = _attrScrollRow + v;
            var item = AttributeUiLayout[i];
            var pts = attrs?.GetAllocatedPoints((byte)item.Attr) ?? 0;
            var (curTxt, nxtTxt) = AttributeScalingEngine.FormatCardSummary(item.Attr, pts, attrRules);

            var ry = leftRect.Y + listTopOffset + (v * rowH);
            var card = new Rectangle(leftRect.X + 14, ry, rowW, rowH - 6);
            DrawPanel(sb, sprites, card.X, card.Y, card.Width, card.Height, new Color(26, 30, 42), new Color(75, 86, 110));

            if (isInfiniteArchon)
            {
                font.DrawOutlined(sb, $"{item.Name}: INF (MAX)", card.X + 14, card.Y + 7, new Color(250, 204, 21), scale: 2);
                font.DrawOutlined(sb, "Fonte Inesgotavel ATIVA: valor travado no cap maximo do jogo!", card.X + 14, card.Y + 32, new Color(254, 240, 138), scale: 1);
            }
            else
            {
                font.DrawOutlined(sb, $"{item.Name}: {pts}", card.X + 14, card.Y + 7, item.Col, scale: 2);
                font.DrawOutlined(sb, $"{curTxt}   |   Prox. ponto: {nxtTxt}", card.X + 14, card.Y + 32, new Color(205, 220, 238), scale: 1);
            }

            var btnY = card.Y + ((card.Height - 32) / 2);
            var btn5 = new Rectangle(card.Right - 60, btnY, 50, 32);
            var btn1 = new Rectangle(btn5.X - 78, btnY, 72, 32);
            _attrPlusBtnRects[i] = btn1;
            _attrPlus5BtnRects[i] = btn5;

            var canAdd = avail > 0;
            var hover1 = btn1.Contains(mouse.X, mouse.Y);
            DrawPanel(sb, sprites, btn1.X, btn1.Y, btn1.Width, btn1.Height,
                canAdd ? (hover1 ? new Color(50, 138, 84) : new Color(34, 96, 58)) : new Color(34, 36, 44),
                canAdd ? new Color(135, 250, 170) : new Color(80, 85, 98));
            font.DrawOutlined(sb, "+1 PT", btn1.X + 12, btn1.Y + 9, canAdd ? Color.White : new Color(120, 125, 138), scale: 2);

            var hover5 = btn5.Contains(mouse.X, mouse.Y);
            DrawPanel(sb, sprites, btn5.X, btn5.Y, btn5.Width, btn5.Height,
                canAdd ? (hover5 ? new Color(58, 126, 170) : new Color(36, 82, 118)) : new Color(34, 36, 44),
                canAdd ? new Color(140, 215, 255) : new Color(80, 85, 98));
            font.DrawOutlined(sb, "+5", btn5.X + 12, btn5.Y + 9, canAdd ? Color.White : new Color(120, 125, 138), scale: 2);
        }

        // Barra de rolagem vertical visível quando há mais atributos do que cabem na tela
        if (showScroll)
        {
            var track = new Rectangle(leftRect.Right - scrollW - 10, leftRect.Y + listTopOffset, scrollW, (visibleCount * rowH) - 6);
            _attrScrollbarRect = track;
            DrawPanel(sb, sprites, track.X, track.Y, track.Width, track.Height, new Color(18, 22, 32), new Color(65, 76, 98));
            var thumbH = Math.Max(26, (int)Math.Round(track.Height * (visibleCount / (float)AttributeUiLayout.Length)));
            var thumbRange = Math.Max(1, track.Height - thumbH);
            var thumbY = track.Y + (int)Math.Round(thumbRange * (_attrScrollRow / (float)maxScroll));
            DrawPanel(sb, sprites, track.X + 2, thumbY, track.Width - 4, thumbH, new Color(125, 155, 205), new Color(185, 215, 255));
        }
        else
        {
            _attrScrollbarRect = Rectangle.Empty;
        }

        // Resumo completo de todos os 18 status derivados no painel direito
        var rx = rightRect.X + 12;
        var ry2 = rightRect.Y + 10;
        font.DrawOutlined(sb, "STATUS DE COMBATE", rx, ry2, new Color(255, 224, 140), scale: 2);
        ry2 += 28;

        var self = hud.Entities.GetValueOrDefault(hud.SelfEntityId);
        var physMitPct = (attrs?.PhysicalMitigationPermille ?? 0) / 10.0;
        var magMitPct = (attrs?.MagicMitigationPermille ?? 0) / 10.0;
        var critPct = (attrs?.CritChancePermille ?? 100) / 10.0;
        var critDmgPct = attrs?.CritDamagePercent ?? 150;
        var cdrPct = (attrs?.CooldownReductionPermille ?? 0) / 10.0;
        var asPct = (attrs?.AttackSpeedBonusPermille ?? 0) / 10.0;
        var autoMs = Math.Max(300, attrs?.EffectiveAutoAttackMs ?? 1600);
        var hitsPerSec = 1000.0 / autoMs;
        var movePct = (attrs?.MoveSpeedBonusPermille ?? 0) / 10.0;
        var skillPct = (attrs?.SkillPowerBonusPermille ?? 0) / 10.0;
        var lsPct = (attrs?.LifestealPermille ?? 0) / 10.0;
        var tenPct = (attrs?.TenacityPermille ?? 0) / 10.0;
        var penPct = (attrs?.DefensePenetrationPermille ?? 0) / 10.0;
        var sumPct = (attrs?.SummonPowerBonusPermille ?? 0) / 10.0;
        var sumDurPct = (attrs?.SummonDurationBonusPermille ?? 0) / 10.0;
        var evaPct = (attrs?.EvasionPermille ?? 0) / 10.0;
        var statusDurPct = (attrs?.StatusDurationBonusPermille ?? 0) / 10.0;
        var statusPotPct = (attrs?.StatusPotencyBonusPermille ?? 0) / 10.0;
        var areaPct = (attrs?.AreaSizeBonusPermille ?? 0) / 10.0;
        var resetPct = (attrs?.SkillResetChancePermille ?? 0) / 10.0;
        var luckPct = (attrs?.LuckBonusPermille ?? 0) / 10.0;

        const int lineStep = 16;
        font.DrawOutlined(sb, $"Vida Max: {self?.MaxHp ?? 0}  |  Regen: +{attrs?.HpRegenPerSec ?? 2}/s", rx, ry2, new Color(130, 240, 155), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Energia: {hud.SelfMaxResource}  |  Regen: +{attrs?.EnergyRegenPerSec ?? 5}/s", rx, ry2, new Color(120, 210, 255), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Ataque Base: {attrs?.AttackPower ?? 0}  |  Skill: +{skillPct:F1}%", rx, ry2, new Color(255, 175, 130), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Armadura: {attrs?.Defense ?? 0} (-{physMitPct:F1}% Fis.)", rx, ry2, new Color(185, 215, 255), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Resist. Mag.: {attrs?.MagicDefense ?? 0} (-{magMitPct:F1}% Mag.)", rx, ry2, new Color(190, 170, 255), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Vel. Ataque: {hitsPerSec:F2}/s (+{asPct:F1}%)", rx, ry2, new Color(255, 215, 125), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Critico: {critPct:F1}%  |  Dano: {critDmgPct}%", rx, ry2, new Color(255, 145, 175), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Reducao CD: -{cdrPct:F1}% (-{attrs?.CooldownReductionMs ?? 0}ms)", rx, ry2, new Color(155, 230, 255), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Vel. Movim.: +{movePct:F1}%  |  Esquiva: {evaPct:F1}%", rx, ry2, new Color(255, 235, 130), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Roubo Vida: {lsPct:F1}%  |  Penet.: {penPct:F1}%", rx, ry2, new Color(245, 125, 145), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Tenacidade (CC/Debuff): -{tenPct:F1}%", rx, ry2, new Color(210, 185, 255), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Buff/Debuff: +{statusDurPct:F1}% Tempo | +{statusPotPct:F1}% Efeito", rx, ry2, new Color(175, 245, 210), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Invocacoes: +{sumPct:F1}% Poder | +{sumDurPct:F1}% Tempo", rx, ry2, new Color(135, 235, 245), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Area AoE/Dom: +{areaPct:F1}%  |  Reset: {resetPct:F1}%", rx, ry2, new Color(255, 195, 120), scale: 1); ry2 += lineStep;
        font.DrawOutlined(sb, $"Sorte (Drops/Crit/Esq/Reset): +{luckPct:F1}%", rx, ry2, new Color(255, 238, 125), scale: 1); ry2 += lineStep + 4;

        var note = "Cada ponto upa 1 unico status com retorno decrescente estilo LoL (nunca chega a 100%). Shift+Clique: +10 / +25.";
        DrawWrappedText(sb, font, note, rx, ref ry2, rightRect.Width - 24, new Color(180, 195, 218), scale: 1, maxY: rightRect.Bottom - 56);

        // Botão de Reset de Atributos
        _attrRespecBtnRect = new Rectangle(rx, rightRect.Bottom - 46, rightRect.Width - 24, 36);
        var canResetAttr = spent > 0 && hud.Gold >= 100;
        var resetHover = _attrRespecBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _attrRespecBtnRect.X, _attrRespecBtnRect.Y, _attrRespecBtnRect.Width, _attrRespecBtnRect.Height,
            canResetAttr ? (resetHover ? new Color(115, 86, 30) : new Color(78, 58, 24)) : new Color(36, 38, 46),
            canResetAttr ? new Color(245, 205, 95) : new Color(85, 90, 105));
        var resetTxt = "RESETAR ATRIBUTOS (100g)";
        var resetW = font.MeasureWidth(resetTxt, 1);
        font.DrawOutlined(sb, resetTxt, _attrRespecBtnRect.X + ((_attrRespecBtnRect.Width - resetW) / 2), _attrRespecBtnRect.Y + 13,
            canResetAttr ? new Color(255, 232, 150) : new Color(130, 136, 150), scale: 1);

        font.DrawOutlined(sb, "Clique em [+1] ou [+5] (Shift: +10/+25) | [K] Fecha | [P] Alterna aba", mx + 16, my + mh - 20, new Color(165, 178, 200), scale: 1);
    }

    private static string DescribeMechanicalEffectTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return string.Empty;
        if (tag.Contains("effect_lifesteal", StringComparison.OrdinalIgnoreCase)) return "Sifao Vital (Roubo de Vida em skills)";
        if (tag.Contains("effect_energy_leech", StringComparison.OrdinalIgnoreCase)) return "Fluxo Vampiro (Recupera Energia ao acertar)";
        if (tag.Contains("effect_crit_surge", StringComparison.OrdinalIgnoreCase)) return "Foco Letal (+Chance de Critico)";
        if (tag.Contains("effect_dot_burn", StringComparison.OrdinalIgnoreCase)) return "Queimadura Residual (Dano periodico)";
        if (tag.Contains("effect_slow_chill", StringComparison.OrdinalIgnoreCase)) return "Pressao Paralisante (Desacelera alvo)";
        if (tag.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase)) return "Egide de Conjuracao (Escudo ao lancar skill)";
        if (tag.Contains("effect_execute_low_hp", StringComparison.OrdinalIgnoreCase)) return "Sentenca Final (+Dano abaixo de 35% HP)";
        if (tag.Contains("effect_cd_haste", StringComparison.OrdinalIgnoreCase)) return "Cadencia Acelerada (Reducao de Recarga)";
        if (tag.Contains("effect_aoe_amplification", StringComparison.OrdinalIgnoreCase)) return "Ressonancia de Area (+Potencia em area)";
        if (tag.Contains("effect_thorns_reflect", StringComparison.OrdinalIgnoreCase)) return "Contra-Fluxo Reativo (Reflete dano sofrido)";
        if (tag.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase)) return "Impulso Tatico (Velocidade apos conjurar)";
        if (tag.Contains("effect_mark_detonator", StringComparison.OrdinalIgnoreCase)) return "Catalisador de Selos (+Dano em alvos marcados)";
        return string.Empty;
    }

    private static float GetNodeBaseRadius(SkillTreeNodeKind kind, bool isSubUpgrade = false) => kind switch
    {
        SkillTreeNodeKind.Supreme => 20f,
        SkillTreeNodeKind.Active => 17f,
        SkillTreeNodeKind.Keystone => 14f,
        SkillTreeNodeKind.Modifier => 13f,
        _ => isSubUpgrade ? 11f : 13f
    };

    private static readonly (string Primary, string Secondary, string Accent)[] PathPalettes =
    [
        ("#FF8A3D", "#FFD166", "#FFF3D6"), // Caminho 0: Chama / Ambar
        ("#29B6F6", "#81D4FA", "#E1F5FE"), // Caminho 1: Gelo / Ciano
        ("#AB47BC", "#CE93D8", "#F3E5F5"), // Caminho 2: Astral / Violeta
        ("#26A69A", "#80CBC4", "#E0F2F1"), // Caminho 3: Vital / Esmeralda
        ("#EF5350", "#FF8A80", "#FFEBEE"), // Caminho 4: Carmesim / Sangue
        ("#5C6BC0", "#9FA8DA", "#E8EAF6")  // Caminho 5: Tempestade / Cobalto
    ];

    private static SkillVisualSpec ResolveNodeVisual(
        VariantTreeNodeDefinition node,
        string individualityId,
        int pathIndex,
        ImmutableWorldContent content)
    {
        if (!string.IsNullOrWhiteSpace(node.GrantedSkillId) && content.Skills.TryGetValue(node.GrantedSkillId, out var sk))
            return sk.Visual;

        var hash = ComputeStableHash($"{individualityId}:{node.NodeId}");
        var hasVitalFocus = node.BonusMaxHp > 0 || node.BonusDefense > 0;
        var hasOffenseFocus = node.BonusAttackPower > 0 || node.DamageMultiplierBonus > 0.0001;
        var hasFlowFocus = node.BonusMaxResource > 0 || node.CooldownReductionMs > 0;

        // Seleciona o arquétipo visual conforme o papel mecânico real do nó (Bastiao / Furia / Fluxo / Keystone / Suprema)
        ProceduralVfxArchetype arch;
        if (node.Kind == SkillTreeNodeKind.Supreme)
        {
            arch = (hash & 1) == 0 ? ProceduralVfxArchetype.GravityVortex : ProceduralVfxArchetype.ExpandingWave;
        }
        else if (node.Kind == SkillTreeNodeKind.Keystone)
        {
            arch = hasVitalFocus && !hasOffenseFocus
                ? ProceduralVfxArchetype.DomainBarrier
                : hasOffenseFocus && !hasFlowFocus
                    ? ProceduralVfxArchetype.FlameBurst
                    : ProceduralVfxArchetype.LightningChain;
        }
        else if (node.Kind == SkillTreeNodeKind.Modifier)
        {
            ProceduralVfxArchetype[] modPool = hasVitalFocus && !hasOffenseFocus
                ? [ProceduralVfxArchetype.DomainBarrier, ProceduralVfxArchetype.RunicSeal]
                : hasOffenseFocus && !hasFlowFocus
                    ? [ProceduralVfxArchetype.CrystalShards, ProceduralVfxArchetype.FlameBurst]
                    : [ProceduralVfxArchetype.LightningChain, ProceduralVfxArchetype.ShadowTendrils];
            arch = modPool[hash % (uint)modPool.Length];
        }
        else
        {
            // Passivas variam visualmente entre as 3 trilhas (Bastiao, Furia, Fluxo)
            ProceduralVfxArchetype[] passivePool = hasVitalFocus && !hasOffenseFocus
                ? [ProceduralVfxArchetype.AuraPulse, ProceduralVfxArchetype.DomainBarrier]
                : hasOffenseFocus && !hasFlowFocus
                    ? [ProceduralVfxArchetype.SlashArc, ProceduralVfxArchetype.PiercingLance, ProceduralVfxArchetype.CrystalShards]
                    : [ProceduralVfxArchetype.EnergyBeam, ProceduralVfxArchetype.ExpandingWave, ProceduralVfxArchetype.LightningChain];
            arch = passivePool[hash % (uint)passivePool.Length];
        }

        // Paleta própria por caminho + destaque semântico por especialização de trilha
        string c1, c2, c3;
        if (pathIndex >= 0)
        {
            var pal = PathPalettes[pathIndex % PathPalettes.Length];
            (c1, c2, c3) = (pal.Primary, pal.Secondary, pal.Accent);

            // Diferencia sutilmente o tom secundário entre as 3 trilhas do mesmo caminho
            if (hasVitalFocus && !hasOffenseFocus)
                c2 = "#66BB6A";
            else if (hasOffenseFocus && !hasFlowFocus)
                c2 = "#FF7043";
            else if (hasFlowFocus && !hasOffenseFocus)
                c2 = "#4FC3F7";
        }
        else
        {
            (c1, c2, c3) = hasVitalFocus && !hasOffenseFocus
                ? ("#43A047", "#A5D6A7", "#FFFFFF")
                : hasOffenseFocus && !hasFlowFocus
                    ? ("#E53935", "#FFB74D", "#FFFFFF")
                    : ("#039BE5", "#81D4FA", "#FFFFFF");
        }

        return new SkillVisualSpec(arch, c1, c2, c3, (int)(hash & 0x7FFFFFFF), 4, 1.0f);
    }

    private static SkillVisualSpec ResolveBridgeVisual(BridgeNodeDefinition bridge)
    {
        var hash = ComputeStableHash(bridge.BridgeId);
        return new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#26C6DA", "#AB47BC", "#FFFFFF", (int)(hash & 0x7FFFFFFF), 4, 1.0f);
    }

    private static uint ComputeStableHash(string s)
    {
        var h = 2166136261u;
        foreach (var ch in s)
        {
            h ^= ch;
            h *= 16777619u;
        }
        return h;
    }

    private static void DrawCircleOrb(
        SpriteBatch sb, GpuSpriteCache sprites, Vector2 center, float radius, Color fill, Color ring, float ringThicknessScale)
    {
        var dia = Math.Max(4, (int)MathF.Round(radius * 2f));
        var rect = new Rectangle((int)MathF.Round(center.X - radius), (int)MathF.Round(center.Y - radius), dia, dia);
        if (fill.A > 0)
            sb.Draw(sprites.CircleFilled, rect, fill);
        if (ring.A > 0 && ringThicknessScale > 0f)
            sb.Draw(sprites.CircleRing, rect, ring);
    }

    private static bool IsCircleInsideCanvas(Vector2 center, float radius, Rectangle canvas) =>
        center.X + radius >= canvas.Left + 2 &&
        center.X - radius <= canvas.Right - 2 &&
        center.Y + radius >= canvas.Top + 2 &&
        center.Y - radius <= canvas.Bottom - 2;

    /// <summary>
    /// Recorte Liang-Barsky de segmento 2D dentro do retângulo do canvas para evitar que linhas vazem sobre bordas/painéis.
    /// </summary>
    private static void DrawClippedLine(
        SpriteBatch sb, GpuSpriteCache sprites, Vector2 p0, Vector2 p1, Color color, int thickness, Rectangle clip)
    {
        var dx = p1.X - p0.X;
        var dy = p1.Y - p0.Y;
        var t0 = 0f;
        var t1 = 1f;

        if (!ClipTest(-dx, p0.X - (clip.Left + 2), ref t0, ref t1)) return;
        if (!ClipTest(dx, (clip.Right - 2) - p0.X, ref t0, ref t1)) return;
        if (!ClipTest(-dy, p0.Y - (clip.Top + 2), ref t0, ref t1)) return;
        if (!ClipTest(dy, (clip.Bottom - 2) - p0.Y, ref t0, ref t1)) return;

        var c0 = new Vector2(p0.X + (t0 * dx), p0.Y + (t0 * dy));
        var c1 = new Vector2(p0.X + (t1 * dx), p0.Y + (t1 * dy));
        DrawLine(sb, sprites, c0, c1, color, thickness);
    }

    private static bool ClipTest(float p, float q, ref float t0, ref float t1)
    {
        if (MathF.Abs(p) < 0.0001f)
            return q >= 0f;

        var r = q / p;
        if (p < 0f)
        {
            if (r > t1) return false;
            if (r > t0) t0 = r;
        }
        else
        {
            if (r < t0) return false;
            if (r < t1) t1 = r;
        }
        return true;
    }

    private static bool CanAllocate(TibiaClientHudState hud, string targetId, out string? reason)
    {
        reason = null;
        var tree = hud.TreeState;
        if (tree is null)
        {
            reason = "Arvore nao sincronizada";
            return false;
        }

        var allocated = new HashSet<string>(tree.AllocatedNodeOrBridgeIds, StringComparer.Ordinal);
        if (allocated.Contains(targetId))
        {
            reason = "Ja alocado";
            return false;
        }

        var node = FindNode(hud, targetId);
        if (node is not null)
        {
            if (hud.SelfLevel < node.RequiredLevel)
            {
                reason = $"Requer nivel {node.RequiredLevel}";
                return false;
            }
            if (node.ParentNodeIds.Count > 0 && !node.ParentNodeIds.Any(allocated.Contains))
            {
                reason = "Aloque um no pai primeiro";
                return false;
            }
            if (tree.SpentPoints + node.PointCost > tree.MaxSkillPoints)
            {
                reason = $"Sem pontos ({tree.SpentPoints}/{tree.MaxSkillPoints})";
                return false;
            }
            return true;
        }

        var bridge = FindBridge(hud, targetId);
        if (bridge is not null)
        {
            if (hud.SelfLevel < bridge.RequiredLevel)
            {
                reason = $"Requer nivel {bridge.RequiredLevel}";
                return false;
            }
            if (!allocated.Contains(bridge.AnchorNodeId))
            {
                reason = "Aloque o no ancora antes";
                return false;
            }
            if (tree.SpentPoints + bridge.PointCost > tree.MaxSkillPoints)
            {
                reason = $"Sem pontos ({tree.SpentPoints}/{tree.MaxSkillPoints})";
                return false;
            }
            return true;
        }

        reason = "No desconhecido";
        return false;
    }

    private static VariantTreeNodeDefinition? FindNode(TibiaClientHudState hud, string nodeId)
    {
        if (hud.TreeState is not null)
        {
            foreach (var v in hud.GetResolvedTreeVariants())
                foreach (var n in v.Nodes)
                    if (n.NodeId.Equals(nodeId, StringComparison.Ordinal))
                        return n;
        }
        foreach (var v in hud.Content.TreeVariants.Values)
            foreach (var n in v.Nodes)
                if (n.NodeId.Equals(nodeId, StringComparison.Ordinal))
                    return n;
        return null;
    }

    private static BridgeNodeDefinition? FindBridge(TibiaClientHudState hud, string bridgeId)
    {
        foreach (var v in hud.Content.TreeVariants.Values)
            foreach (var b in v.Bridges)
                if (b.BridgeId.Equals(bridgeId, StringComparison.Ordinal))
                    return b;
        return null;
    }

    private static Dictionary<string, (IndividualityDefinition Individuality, TreeVariantDefinition Variant)> BuildVariantLookup(
        CharacterTreeSyncPacket tree,
        ImmutableWorldContent content)
    {
        var map = new Dictionary<string, (IndividualityDefinition, TreeVariantDefinition)>(StringComparer.Ordinal);
        foreach (var v in SixPathTreeEngine.ResolveDeduplicatedVariantsForSync(tree.AssignedVariantIds, tree.TreeSeed, content))
        {
            if (content.Individualities.TryGetValue(v.IndividualityId, out var ind))
                map[v.VariantId] = (ind, v);
        }
        foreach (var v in content.TreeVariants.Values)
        {
            if (!map.ContainsKey(v.VariantId) && content.Individualities.TryGetValue(v.IndividualityId, out var ind))
                map[v.VariantId] = (ind, v);
        }
        return map;
    }

    private static Color GetKindColor(SkillTreeNodeKind kind) => kind switch
    {
        SkillTreeNodeKind.Active => new Color(255, 145, 95),
        SkillTreeNodeKind.Modifier => new Color(195, 140, 255),
        SkillTreeNodeKind.Passive => new Color(170, 195, 225),
        SkillTreeNodeKind.Keystone => new Color(255, 220, 95),
        SkillTreeNodeKind.Supreme => new Color(255, 110, 225),
        _ => Color.White
    };

    private static string TranslateKind(SkillTreeNodeKind kind) => kind switch
    {
        SkillTreeNodeKind.Active => "Ativa",
        SkillTreeNodeKind.Modifier => "Modificador",
        SkillTreeNodeKind.Passive => "Passiva",
        SkillTreeNodeKind.Keystone => "Keystone",
        SkillTreeNodeKind.Supreme => "Suprema",
        _ => kind.ToString()
    };

    private static void DrawWrappedText(
        SpriteBatch sb, TibiaMiniFont font, string text, int x, ref int y, int maxW, Color color, int scale = 2, int maxY = int.MaxValue)
    {
        var lineStep = font.LineHeight(scale) + 2;
        var lines = SkillTreePresentationHelper.WrapLines(font, text, maxW, scale);
        foreach (var line in lines)
        {
            if (y + lineStep > maxY)
                return;
            font.DrawOutlined(sb, line, x, y, color, scale: scale);
            y += lineStep;
        }
    }

    private static void DrawLine(SpriteBatch sb, GpuSpriteCache sprites, Vector2 from, Vector2 to, Color color, int thickness)
    {
        var edge = to - from;
        var len = edge.Length();
        if (len < 1f)
            return;
        var angle = MathF.Atan2(edge.Y, edge.X);
        sb.Draw(
            sprites.WhitePixel,
            new Rectangle((int)from.X, (int)from.Y, (int)len, thickness),
            null,
            color,
            angle,
            Vector2.Zero,
            SpriteEffects.None,
            0f);
    }

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        var rect = new Rectangle(x, y, w, h);
        var lum = (fill.R + fill.G + fill.B) / 3;
        if (lum < 20)
            TibiaUiTheme.DrawSunkenBox(sb, sprites, rect, fill);
        else
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, lum < 32 ? TibiaUiTheme.PanelBg : fill);
        if (border.R > 180 || border.G > 195 || border.B > 195)
            TibiaUiTheme.DrawInnerOutline(sb, sprites, new Rectangle(x + 1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2)), border * 0.65f);
    }

    private static bool IsNewKeyPress(KeyboardState kb, KeyboardState prevKb, Keys key) =>
        kb.IsKeyDown(key) && !prevKb.IsKeyDown(key);
}
