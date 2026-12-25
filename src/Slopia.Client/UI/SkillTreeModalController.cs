using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.UI;

/// <summary>
/// Controlador e renderizador da janela modal interativa da Skill Tree (6 Caminhos + Pontes).
/// Abre com a tecla [K] ou pelo botão na barra lateral; envia apenas intenções autoritativas
/// (AllocateTreeNodeIntentPacket / RespecTreeIntentPacket) para o servidor.
/// </summary>
public sealed class SkillTreeModalController
{
    public bool IsOpen { get; set; }

    private int _activeTab; // 0..5 = Caminhos, 6 = Pontes
    private string? _selectedId;
    private int _scrollY;
    private int _prevScrollWheelValue;

    private readonly List<(string Id, Rectangle Rect, bool IsBridge)> _renderedNodeRects = [];
    private readonly List<Rectangle> _tabRects = [];
    private Rectangle _modalRect;
    private Rectangle _closeBtnRect;
    private Rectangle _respecBtnRect;
    private Rectangle _allocateBtnRect;
    private Rectangle _canvasRect;

    public void Toggle()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            _scrollY = 0;
            _prevScrollWheelValue = Mouse.GetState().ScrollWheelValue;
        }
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

        if (IsNewKeyPress(kb, prevKb, Keys.Escape) || IsNewKeyPress(kb, prevKb, Keys.K))
        {
            IsOpen = false;
            return null;
        }

        // Scroll com roda do mouse ou setas cima/baixo
        var wheelDelta = mouse.ScrollWheelValue - _prevScrollWheelValue;
        _prevScrollWheelValue = mouse.ScrollWheelValue;
        if (wheelDelta != 0 && _canvasRect.Contains(mouse.X, mouse.Y))
            _scrollY = Math.Max(0, _scrollY - (wheelDelta / 3));

        if (kb.IsKeyDown(Keys.Up) || kb.IsKeyDown(Keys.W))
            _scrollY = Math.Max(0, _scrollY - 8);
        if (kb.IsKeyDown(Keys.Down) || kb.IsKeyDown(Keys.S))
            _scrollY += 8;

        // Troca rápida de abas pelas teclas 1..7
        Keys[] tabKeys = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7];
        for (var i = 0; i < tabKeys.Length; i++)
        {
            if (IsNewKeyPress(kb, prevKb, tabKeys[i]))
            {
                _activeTab = i;
                _scrollY = 0;
                _selectedId = null;
            }
        }

        var leftClick = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        var rightClick = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;
        if (!leftClick && !rightClick)
            return null;

        if (leftClick && !_modalRect.Contains(mouse.X, mouse.Y))
        {
            IsOpen = false;
            return null;
        }

        if (leftClick && _closeBtnRect.Contains(mouse.X, mouse.Y))
        {
            IsOpen = false;
            return null;
        }

        var tree = hud.TreeState;
        if (tree is null)
            return null;

        if (leftClick && _respecBtnRect.Contains(mouse.X, mouse.Y) && tree.AllocatedNodeOrBridgeIds.Count > 0)
            return new RespecTreeIntentPacket();

        if (leftClick)
        {
            for (var i = 0; i < _tabRects.Count; i++)
            {
                if (_tabRects[i].Contains(mouse.X, mouse.Y))
                {
                    _activeTab = i;
                    _scrollY = 0;
                    _selectedId = null;
                    return null;
                }
            }
        }

        if (leftClick && _selectedId is not null && _allocateBtnRect.Contains(mouse.X, mouse.Y))
        {
            if (CanAllocate(hud, _selectedId, out _))
                return new AllocateTreeNodeIntentPacket(_selectedId);
            return null;
        }

        // Clique nos nós / pontes desenhados
        if (_canvasRect.Contains(mouse.X, mouse.Y))
        {
            foreach (var (id, rect, _) in _renderedNodeRects)
            {
                if (!rect.Contains(mouse.X, mouse.Y))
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
        int viewportH)
    {
        if (!IsOpen)
            return;

        _renderedNodeRects.Clear();
        _tabRects.Clear();
        _allocateBtnRect = Rectangle.Empty;

        // Fundo escurecido
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, viewportW, viewportH), new Color(0, 0, 0, 185));

        var marginX = Math.Max(20, viewportW / 18);
        var marginY = Math.Max(18, viewportH / 18);
        var mw = Math.Max(760, viewportW - (marginX * 2));
        var mh = Math.Max(500, viewportH - (marginY * 2));
        var mx = (viewportW - mw) / 2;
        var my = (viewportH - mh) / 2;
        _modalRect = new Rectangle(mx, my, mw, mh);

        DrawPanel(sb, sprites, mx, my, mw, mh, new Color(20, 23, 31), new Color(214, 176, 94));

        // Cabeçalho
        font.DrawOutlined(sb, "ARVORE DE HABILIDADES - 6 CAMINHOS", mx + 16, my + 14, new Color(255, 224, 140), scale: 2);

        _closeBtnRect = new Rectangle(mx + mw - 110, my + 10, 96, 28);
        var mouse = Mouse.GetState();
        var closeHover = _closeBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _closeBtnRect.X, _closeBtnRect.Y, _closeBtnRect.Width, _closeBtnRect.Height,
            closeHover ? new Color(110, 38, 44) : new Color(68, 28, 34), new Color(220, 105, 105));
        font.DrawOutlined(sb, "FECHAR [K]", _closeBtnRect.X + 12, _closeBtnRect.Y + 8, Color.White, scale: 1);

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
        var subLine = $"Vocacao: {vocName}  |  Pontos: {tree.SpentPoints}/{tree.MaxSkillPoints} (Disponiveis: {availPts})  |  Respecs: {tree.RespecCount}";
        font.DrawOutlined(sb, subLine, mx + 16, my + 42, availPts > 0 ? new Color(130, 245, 165) : new Color(190, 205, 225), scale: 1);

        // Botão de Respec
        _respecBtnRect = new Rectangle(mx + mw - 270, my + 10, 150, 28);
        var canRespec = tree.AllocatedNodeOrBridgeIds.Count > 0 && hud.Gold >= tree.NextRespecGoldCost;
        var respecHover = _respecBtnRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, _respecBtnRect.X, _respecBtnRect.Y, _respecBtnRect.Width, _respecBtnRect.Height,
            canRespec ? (respecHover ? new Color(115, 86, 30) : new Color(78, 58, 24)) : new Color(36, 38, 46),
            canRespec ? new Color(245, 205, 95) : new Color(85, 90, 105));
        font.DrawOutlined(sb, $"RESPEC ({tree.NextRespecGoldCost}g)", _respecBtnRect.X + 12, _respecBtnRect.Y + 8,
            canRespec ? new Color(255, 232, 150) : new Color(130, 136, 150), scale: 1);

        // Lookup de variantes
        var variantLookup = BuildVariantLookup(hud.Content);
        var allocatedSet = new HashSet<string>(tree.AllocatedNodeOrBridgeIds, StringComparer.Ordinal);

        // Barra de Abas (6 Caminhos + Pontes)
        var tabY = my + 64;
        var tabCount = tree.AssignedVariantIds.Count + 1;
        var totalTabW = mw - 32;
        var tabW = Math.Max(92, (totalTabW - ((tabCount - 1) * 6)) / Math.Max(1, tabCount));
        for (var i = 0; i < tabCount; i++)
        {
            var tx = mx + 16 + (i * (tabW + 6));
            var rect = new Rectangle(tx, tabY, tabW, 28);
            _tabRects.Add(rect);

            var active = _activeTab == i;
            var hovered = rect.Contains(mouse.X, mouse.Y);
            string label;
            if (i < tree.AssignedVariantIds.Count)
            {
                var vid = tree.AssignedVariantIds[i];
                if (variantLookup.TryGetValue(vid, out var entry))
                {
                    var allocInPath = entry.Variant.Nodes.Count(n => allocatedSet.Contains(n.NodeId));
                    var shortName = hud.Content.Glossary.Resolve(entry.Individuality.NameKey);
                    if (shortName.Length > 10) shortName = shortName[..10];
                    label = $"{i + 1}.{shortName} ({allocInPath})";
                }
                else
                {
                    label = $"Caminho {i + 1}";
                }
            }
            else
            {
                var allocBridges = tree.VisibleBridgeIds.Count(allocatedSet.Contains);
                label = $"PONTES ({allocBridges}/{tree.VisibleBridgeIds.Count})";
            }

            DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height,
                active ? new Color(56, 52, 34) : (hovered ? new Color(42, 46, 58) : new Color(30, 33, 42)),
                active ? new Color(245, 205, 95) : new Color(90, 96, 112));
            font.DrawOutlined(sb, label, rect.X + 6, rect.Y + 9, active ? new Color(255, 232, 150) : new Color(205, 212, 225), scale: 1);
        }

        // Área principal: Esquerda = Grafo/Grade de Nós | Direita = Detalhes do Nó
        var contentTop = tabY + 36;
        var contentH = mh - (contentTop - my) - 34;
        var detailW = Math.Clamp(mw / 3, 270, 340);
        var canvasW = mw - detailW - 42;
        _canvasRect = new Rectangle(mx + 16, contentTop, canvasW, contentH);
        var detailRect = new Rectangle(_canvasRect.Right + 10, contentTop, detailW, contentH);

        DrawPanel(sb, sprites, _canvasRect.X, _canvasRect.Y, _canvasRect.Width, _canvasRect.Height, new Color(15, 17, 24), new Color(85, 92, 110));
        DrawPanel(sb, sprites, detailRect.X, detailRect.Y, detailRect.Width, detailRect.Height, new Color(24, 27, 36), new Color(130, 112, 68));

        if (_activeTab < tree.AssignedVariantIds.Count)
        {
            var vid = tree.AssignedVariantIds[_activeTab];
            if (variantLookup.TryGetValue(vid, out var entry))
                DrawVariantGraph(sb, font, sprites, hud, entry.Individuality, entry.Variant, allocatedSet, mouse);
        }
        else
        {
            DrawBridgesList(sb, font, sprites, hud, tree, variantLookup, allocatedSet, mouse);
        }

        DrawDetailsPanel(sb, font, sprites, hud, detailRect, variantLookup, allocatedSet, mouse);

        // Rodapé com legenda e atalhos
        var footer = "Clique: selecionar | Duplo clique ou Botao Direito: alocar | Roda do mouse: rolar | [1-7]: abas | [K/ESC]: fechar";
        font.DrawOutlined(sb, footer, mx + 16, my + mh - 22, new Color(150, 162, 182), scale: 1);
    }

    private void DrawVariantGraph(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        IndividualityDefinition individuality,
        TreeVariantDefinition variant,
        HashSet<string> allocatedSet,
        MouseState mouse)
    {
        var pathHeader = $"{hud.Content.Glossary.Resolve(individuality.NameKey)} — {hud.Content.Glossary.Resolve(variant.NameKey)} ({variant.Nodes.Count} nos)";
        font.DrawOutlined(sb, pathHeader, _canvasRect.X + 10, _canvasRect.Y + 8, new Color(240, 210, 130), scale: 1);

        var tiers = variant.Nodes
            .GroupBy(n => n.Tier)
            .OrderBy(g => g.Key)
            .ToList();

        const int nodeW = 54;
        const int nodeH = 38;
        const int gapX = 10;
        const int rowH = 66;
        var startY = _canvasRect.Y + 32;
        var maxContentH = Math.Max(0, (tiers.Count * rowH) + 40 - _canvasRect.Height);
        _scrollY = Math.Clamp(_scrollY, 0, maxContentH);

        // 1. Calcula posições de todos os nós
        var posById = new Dictionary<string, Rectangle>(StringComparer.Ordinal);
        for (var rowIdx = 0; rowIdx < tiers.Count; rowIdx++)
        {
            var nodesInTier = tiers[rowIdx]
                .OrderBy(n => n.Kind)
                .ThenBy(n => n.NodeId, StringComparer.Ordinal)
                .ToList();

            var y = startY + (rowIdx * rowH) - _scrollY;
            var totalW = (nodesInTier.Count * nodeW) + ((nodesInTier.Count - 1) * gapX);
            var startX = _canvasRect.X + Math.Max(56, (_canvasRect.Width - totalW) / 2);

            for (var colIdx = 0; colIdx < nodesInTier.Count; colIdx++)
            {
                var n = nodesInTier[colIdx];
                var x = startX + (colIdx * (nodeW + gapX));
                posById[n.NodeId] = new Rectangle(x, y, nodeW, nodeH);
            }
        }

        // 2. Desenha rótulos de Tier e linhas de conexão pai -> filho dentro da área visível
        for (var rowIdx = 0; rowIdx < tiers.Count; rowIdx++)
        {
            var y = startY + (rowIdx * rowH) - _scrollY;
            if (y + nodeH < _canvasRect.Y + 24 || y > _canvasRect.Bottom - 8)
                continue;
            font.DrawOutlined(sb, $"T{tiers[rowIdx].Key}", _canvasRect.X + 10, y + 12, new Color(135, 145, 165), scale: 1);
        }

        foreach (var node in variant.Nodes)
        {
            if (!posById.TryGetValue(node.NodeId, out var childRect))
                continue;
            foreach (var parentId in node.ParentNodeIds)
            {
                if (!posById.TryGetValue(parentId, out var parentRect))
                    continue;
                if (Math.Max(childRect.Bottom, parentRect.Bottom) < _canvasRect.Y + 24 ||
                    Math.Min(childRect.Y, parentRect.Y) > _canvasRect.Bottom)
                    continue;

                var bothAllocated = allocatedSet.Contains(node.NodeId) && allocatedSet.Contains(parentId);
                var parentAllocated = allocatedSet.Contains(parentId);
                var lineCol = bothAllocated
                    ? new Color(245, 205, 95)
                    : parentAllocated
                        ? new Color(75, 185, 225)
                        : new Color(62, 68, 82);

                DrawLine(
                    sb,
                    sprites,
                    new Vector2(parentRect.Center.X, parentRect.Bottom),
                    new Vector2(childRect.Center.X, childRect.Y),
                    lineCol,
                    bothAllocated ? 2 : 1);
            }
        }

        // 3. Desenha os cartões dos nós
        foreach (var node in variant.Nodes)
        {
            if (!posById.TryGetValue(node.NodeId, out var rect))
                continue;
            if (rect.Bottom < _canvasRect.Y + 24 || rect.Y > _canvasRect.Bottom - 4)
                continue;

            _renderedNodeRects.Add((node.NodeId, rect, false));

            var isAllocated = allocatedSet.Contains(node.NodeId);
            var isAvailable = !isAllocated && CanAllocate(hud, node.NodeId, out _);
            var isSelected = string.Equals(_selectedId, node.NodeId, StringComparison.Ordinal);
            var isHovered = rect.Contains(mouse.X, mouse.Y);

            var fill = isAllocated
                ? new Color(40, 96, 56)
                : isAvailable
                    ? (isHovered ? new Color(50, 95, 150) : new Color(34, 68, 114))
                    : (isHovered ? new Color(46, 50, 64) : new Color(28, 31, 40));

            var border = isSelected
                ? Color.White
                : isAllocated
                    ? new Color(245, 210, 95)
                    : isAvailable
                        ? new Color(90, 225, 255)
                        : GetKindColor(node.Kind) * 0.65f;

            DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, fill, border);

            var (badge, badgeCol) = GetKindBadge(node.Kind);
            font.DrawOutlined(sb, badge, rect.X + 5, rect.Y + 4, badgeCol, scale: 1);
            font.DrawOutlined(sb, $"{node.PointCost}p", rect.Right - 20, rect.Y + 4, new Color(220, 225, 235), scale: 1);

            var shortTitle = hud.Content.Glossary.Resolve(node.NameKey);
            if (shortTitle.Length > 7) shortTitle = shortTitle[..7];
            font.DrawOutlined(sb, shortTitle, rect.X + 5, rect.Y + 20, isAllocated ? new Color(255, 240, 170) : Color.White, scale: 1);
        }
    }

    private void DrawBridgesList(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        CharacterTreeSyncPacket tree,
        Dictionary<string, (IndividualityDefinition Individuality, TreeVariantDefinition Variant)> variantLookup,
        HashSet<string> allocatedSet,
        MouseState mouse)
    {
        font.DrawOutlined(sb, $"PONTES DE SINERGIA VISIVEIS ({tree.VisibleBridgeIds.Count})", _canvasRect.X + 10, _canvasRect.Y + 8, new Color(110, 235, 255), scale: 1);

        if (tree.VisibleBridgeIds.Count == 0)
        {
            font.DrawOutlined(sb, "Nenhuma ponte ativa entre os seus 6 caminhos.", _canvasRect.X + 16, _canvasRect.Y + 44, new Color(165, 175, 195), scale: 1);
            return;
        }

        var bridgeLookup = variantLookup.Values
            .SelectMany(v => v.Variant.Bridges)
            .GroupBy(b => b.BridgeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        const int itemH = 44;
        var startY = _canvasRect.Y + 32;
        var maxScroll = Math.Max(0, (tree.VisibleBridgeIds.Count * (itemH + 6)) + 20 - _canvasRect.Height);
        _scrollY = Math.Clamp(_scrollY, 0, maxScroll);

        for (var i = 0; i < tree.VisibleBridgeIds.Count; i++)
        {
            var bid = tree.VisibleBridgeIds[i];
            var y = startY + (i * (itemH + 6)) - _scrollY;
            var rect = new Rectangle(_canvasRect.X + 12, y, _canvasRect.Width - 24, itemH);
            if (rect.Bottom < _canvasRect.Y + 24 || rect.Y > _canvasRect.Bottom - 4)
                continue;

            _renderedNodeRects.Add((bid, rect, true));
            var isAllocated = allocatedSet.Contains(bid);
            var isAvailable = !isAllocated && CanAllocate(hud, bid, out _);
            var isSelected = string.Equals(_selectedId, bid, StringComparison.Ordinal);
            var isHovered = rect.Contains(mouse.X, mouse.Y);

            var fill = isAllocated
                ? new Color(40, 96, 56)
                : isAvailable
                    ? (isHovered ? new Color(42, 94, 128) : new Color(28, 68, 96))
                    : (isHovered ? new Color(44, 48, 60) : new Color(28, 31, 40));
            var border = isSelected ? Color.White : (isAllocated ? new Color(245, 210, 95) : (isAvailable ? new Color(90, 235, 255) : new Color(85, 92, 110)));
            DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, fill, border);

            var name = bridgeLookup.TryGetValue(bid, out var bDef) ? hud.Content.Glossary.Resolve(bDef.NameKey) : bid;
            var cost = bDef?.PointCost ?? 1;
            var reqLv = bDef?.RequiredLevel ?? 1;
            font.DrawOutlined(sb, $"[PONTE] {name}", rect.X + 10, rect.Y + 7, new Color(130, 240, 255), scale: 1);
            font.DrawOutlined(sb, $"Custo: {cost}pt | Nv.{reqLv} | {(isAllocated ? "ALOCADA" : (isAvailable ? "DISPONIVEL" : "BLOQUEADA"))}", rect.X + 10, rect.Y + 24, Color.White, scale: 1);
        }
    }

    private void DrawDetailsPanel(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        Rectangle rect,
        Dictionary<string, (IndividualityDefinition Individuality, TreeVariantDefinition Variant)> variantLookup,
        HashSet<string> allocatedSet,
        MouseState mouse)
    {
        var x = rect.X + 12;
        var y = rect.Y + 12;
        var maxTextW = rect.Width - 24;

        font.DrawOutlined(sb, "DETALHES DO NO", x, y, new Color(255, 224, 140), scale: 1);
        y += 22;

        if (_selectedId is null)
        {
            DrawWrappedText(sb, font, "Selecione um no ou ponte para ver atributos, requisitos e alocar pontos.", x, ref y, maxTextW, new Color(175, 185, 205));
            y += 14;
            font.DrawOutlined(sb, "LEGENDA:", x, y, new Color(235, 200, 115), scale: 1);
            y += 18;
            font.DrawOutlined(sb, "Verde/Ouro: Alocado", x, y, new Color(130, 245, 160), scale: 1); y += 16;
            font.DrawOutlined(sb, "Azul/Ciano: Disponivel", x, y, new Color(100, 225, 255), scale: 1); y += 16;
            font.DrawOutlined(sb, "Cinza: Bloqueado", x, y, new Color(150, 158, 175), scale: 1); y += 20;
            font.DrawOutlined(sb, "A=Ativa  M=Modif.  P=Passiva", x, y, new Color(205, 212, 225), scale: 1); y += 16;
            font.DrawOutlined(sb, "K=Keystone  S=Suprema", x, y, new Color(255, 215, 110), scale: 1);
            return;
        }

        var nodeDef = FindNode(hud, _selectedId);
        var bridgeDef = nodeDef is null ? FindBridge(hud, _selectedId) : null;

        if (nodeDef is not null)
        {
            var title = hud.Content.Glossary.Resolve(nodeDef.NameKey);
            DrawWrappedText(sb, font, title, x, ref y, maxTextW, Color.White);
            y += 4;
            font.DrawOutlined(sb, $"Tipo: {TranslateKind(nodeDef.Kind)} | Tier {nodeDef.Tier}", x, y, GetKindColor(nodeDef.Kind), scale: 1);
            y += 16;
            font.DrawOutlined(sb, $"Custo: {nodeDef.PointCost} pt | Nivel Min: {nodeDef.RequiredLevel}", x, y, new Color(210, 220, 235), scale: 1);
            y += 20;

            var desc = hud.Content.Glossary.Resolve(nodeDef.DescriptionKey);
            DrawWrappedText(sb, font, desc, x, ref y, maxTextW, new Color(190, 200, 218));
            y += 10;

            if (!string.IsNullOrWhiteSpace(nodeDef.GrantedSkillId))
            {
                var skName = hud.Content.Skills.TryGetValue(nodeDef.GrantedSkillId, out var sk)
                    ? hud.Content.Glossary.Resolve(sk.NameKey)
                    : nodeDef.GrantedSkillId;
                DrawWrappedText(sb, font, $"Concede Skill: {skName}", x, ref y, maxTextW, new Color(255, 195, 115));
                y += 4;
            }

            if (nodeDef.BonusMaxHp != 0) { font.DrawOutlined(sb, $"+{nodeDef.BonusMaxHp} Vida Maxima", x, y, new Color(130, 240, 155), scale: 1); y += 15; }
            if (nodeDef.BonusMaxResource != 0) { font.DrawOutlined(sb, $"+{nodeDef.BonusMaxResource} Energia Maxima", x, y, new Color(120, 205, 255), scale: 1); y += 15; }
            if (nodeDef.BonusAttackPower != 0) { font.DrawOutlined(sb, $"+{nodeDef.BonusAttackPower} Poder de Ataque", x, y, new Color(255, 175, 130), scale: 1); y += 15; }
            if (nodeDef.BonusDefense != 0) { font.DrawOutlined(sb, $"+{nodeDef.BonusDefense} Defesa", x, y, new Color(185, 215, 255), scale: 1); y += 15; }
            if (nodeDef.DamageMultiplierBonus > 0.0001) { font.DrawOutlined(sb, $"+{nodeDef.DamageMultiplierBonus * 100.0:F0}% Dano", x, y, new Color(255, 210, 110), scale: 1); y += 15; }
            if (nodeDef.CooldownReductionMs > 0) { font.DrawOutlined(sb, $"-{nodeDef.CooldownReductionMs}ms Recarga", x, y, new Color(165, 235, 255), scale: 1); y += 15; }
        }
        else if (bridgeDef is not null)
        {
            var title = hud.Content.Glossary.Resolve(bridgeDef.NameKey);
            DrawWrappedText(sb, font, $"[PONTE] {title}", x, ref y, maxTextW, new Color(130, 240, 255));
            y += 4;
            font.DrawOutlined(sb, $"Custo: {bridgeDef.PointCost} pt | Nivel Min: {bridgeDef.RequiredLevel}", x, y, new Color(210, 220, 235), scale: 1);
            y += 20;
            var desc = hud.Content.Glossary.Resolve(bridgeDef.DescriptionKey);
            DrawWrappedText(sb, font, desc, x, ref y, maxTextW, new Color(190, 200, 218));
            y += 10;
            font.DrawOutlined(sb, $"Bonus Combo: +{bridgeDef.ComboBonusMultiplier * 100.0:F0}%", x, y, new Color(255, 215, 110), scale: 1);
            y += 16;
            font.DrawOutlined(sb, $"Recarga Interna: {bridgeDef.InternalCooldownMs}ms", x, y, new Color(165, 235, 255), scale: 1);
            y += 16;
        }

        // Status / Botão de alocação na base do painel de detalhes
        var btnY = rect.Bottom - 44;
        if (allocatedSet.Contains(_selectedId))
        {
            DrawPanel(sb, sprites, x, btnY, maxTextW, 32, new Color(36, 84, 48), new Color(130, 240, 155));
            font.DrawOutlined(sb, "NO JA ALOCADO", x + 16, btnY + 10, new Color(165, 255, 185), scale: 1);
        }
        else if (CanAllocate(hud, _selectedId, out var reason))
        {
            _allocateBtnRect = new Rectangle(x, btnY, maxTextW, 32);
            var hover = _allocateBtnRect.Contains(mouse.X, mouse.Y);
            DrawPanel(sb, sprites, _allocateBtnRect.X, _allocateBtnRect.Y, _allocateBtnRect.Width, _allocateBtnRect.Height,
                hover ? new Color(52, 118, 175) : new Color(36, 86, 136), new Color(110, 235, 255));
            font.DrawOutlined(sb, "ALOCAR PONTO", _allocateBtnRect.X + 16, _allocateBtnRect.Y + 10, Color.White, scale: 1);
        }
        else
        {
            DrawPanel(sb, sprites, x, btnY, maxTextW, 32, new Color(46, 30, 34), new Color(180, 90, 95));
            var err = reason ?? "Bloqueado";
            if (err.Length > 34) err = err[..34];
            font.DrawOutlined(sb, err, x + 8, btnY + 10, new Color(255, 165, 165), scale: 1);
        }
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

    private static Dictionary<string, (IndividualityDefinition Individuality, TreeVariantDefinition Variant)> BuildVariantLookup(ImmutableWorldContent content)
    {
        var map = new Dictionary<string, (IndividualityDefinition, TreeVariantDefinition)>(StringComparer.Ordinal);
        foreach (var v in content.TreeVariants.Values)
        {
            if (content.Individualities.TryGetValue(v.IndividualityId, out var ind))
                map[v.VariantId] = (ind, v);
        }
        return map;
    }

    private static (string Badge, Color Color) GetKindBadge(SkillTreeNodeKind kind) => kind switch
    {
        SkillTreeNodeKind.Active => ("A", new Color(255, 145, 95)),
        SkillTreeNodeKind.Modifier => ("M", new Color(195, 140, 255)),
        SkillTreeNodeKind.Passive => ("P", new Color(170, 195, 225)),
        SkillTreeNodeKind.Keystone => ("K", new Color(255, 220, 95)),
        SkillTreeNodeKind.Supreme => ("S", new Color(255, 110, 225)),
        _ => ("?", Color.White)
    };

    private static Color GetKindColor(SkillTreeNodeKind kind) => GetKindBadge(kind).Color;

    private static string TranslateKind(SkillTreeNodeKind kind) => kind switch
    {
        SkillTreeNodeKind.Active => "Ativa",
        SkillTreeNodeKind.Modifier => "Modificador",
        SkillTreeNodeKind.Passive => "Passiva",
        SkillTreeNodeKind.Keystone => "Keystone",
        SkillTreeNodeKind.Supreme => "Suprema",
        _ => kind.ToString()
    };

    private static void DrawWrappedText(SpriteBatch sb, TibiaMiniFont font, string text, int x, ref int y, int maxW, Color color)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = string.Empty;
        foreach (var word in words)
        {
            var candidate = string.IsNullOrEmpty(line) ? word : $"{line} {word}";
            if (font.MeasureWidth(candidate, 1) > maxW && !string.IsNullOrEmpty(line))
            {
                font.DrawOutlined(sb, line, x, y, color, scale: 1);
                y += 14;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }
        if (!string.IsNullOrEmpty(line))
        {
            font.DrawOutlined(sb, line, x, y, color, scale: 1);
            y += 14;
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
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, h), fill);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y + h - 2, w, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, 2, h), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(x + w - 2, y, 2, h), border);
    }

    private static bool IsNewKeyPress(KeyboardState kb, KeyboardState prevKb, Keys key) =>
        kb.IsKeyDown(key) && !prevKb.IsKeyDown(key);
}
