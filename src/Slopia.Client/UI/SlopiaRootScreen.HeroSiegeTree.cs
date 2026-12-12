using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private int _heroTreeTab;                                      // 0 = Classe de Nascença (100), 1 = Classe Especializada (100)
    private int _heroTreeBranch = MassiveSkillTreeBuilder.OriginCol; // Coluna X (0..9), começa no centro (4)
    private int _heroTreeRow = MassiveSkillTreeBuilder.OriginRow;    // Linha Y (0..9), começa no centro (4)
    private int _heroTreeScrollCol = 2;                            // Janela horizontal visível: 5 colunas (2..6)
    private int _heroTreeScrollRow = 2;                            // Janela vertical visível: 4 linhas (2..5)

    private const int VisibleWebCols = 5;
    private const int VisibleWebRows = 4;

    private static Color GetSkillRarityColor(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Comum => new Color(188, 196, 204),
        SkillRarity.Incomum => QudTheme.AccentEmerald,
        SkillRarity.Rara => QudTheme.AccentCobalt,
        SkillRarity.Epica => QudTheme.AccentMagenta,
        SkillRarity.Lendaria => QudTheme.AccentGold,
        SkillRarity.Mitica => new Color(255, 118, 56),
        SkillRarity.Anomalia => QudTheme.AccentCrimson,
        _ => QudTheme.TextPrimary
    };

    private static Color GetSkillRarityCardBg(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Comum => new Color(14, 18, 24),
        SkillRarity.Incomum => new Color(12, 28, 22),
        SkillRarity.Rara => new Color(14, 24, 42),
        SkillRarity.Epica => new Color(30, 14, 42),
        SkillRarity.Lendaria => new Color(40, 30, 12),
        SkillRarity.Mitica => new Color(46, 20, 12),
        SkillRarity.Anomalia => new Color(52, 12, 24),
        _ => QudTheme.VoidBg
    };

    private bool HandleHeroSiegeTreeKeyboard(Keyboard keyboard, CharacterSheetMessage sheet)
    {
        if (keyboard.IsKeyPressed(Keys.Tab))
        {
            _heroTreeTab = (_heroTreeTab + 1) % 2;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.A))
        {
            _heroTreeBranch = Math.Max(0, _heroTreeBranch - 1);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.D))
        {
            _heroTreeBranch = Math.Min(MassiveSkillTreeBuilder.GridCols - 1, _heroTreeBranch + 1);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
        {
            _heroTreeRow = Math.Max(0, _heroTreeRow - 1);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
        {
            _heroTreeRow = Math.Min(MassiveSkillTreeBuilder.GridRows - 1, _heroTreeRow + 1);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Home) || keyboard.IsKeyPressed(Keys.D0))
        {
            _heroTreeBranch = MassiveSkillTreeBuilder.OriginCol;
            _heroTreeRow = MassiveSkillTreeBuilder.OriginRow;
            _heroTreeScrollCol = 2;
            _heroTreeScrollRow = 2;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.N))
        {
            JumpToNextAvailableSkillNode(sheet);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.X))
        {
            var selected = FindHeroTreeNode(sheet, _heroTreeTab, _heroTreeBranch, _heroTreeRow);
            if (selected is not null && selected.Skill.Kind == SkillKind.Active && GetNodeRank(sheet, selected.NodeId) > 0)
            {
                _network.EnqueueSend(new ToggleEquipSkillIntent(selected.Skill.Id));
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
        {
            var selected = FindHeroTreeNode(sheet, _heroTreeTab, _heroTreeBranch, _heroTreeRow);
            if (selected is not null)
            {
                _network.EnqueueSend(new UnlockSkillNodeIntent(selected.NodeId));
            }
            return true;
        }

        return false;
    }

    private void JumpToNextAvailableSkillNode(CharacterSheetMessage sheet)
    {
        var tabNodes = sheet.AvailableTreeNodes
            .Where(n => n.TreeSlot == _heroTreeTab)
            .OrderBy(n => n.RowIndex * 10 + n.BranchIndex)
            .ToList();

        var unlockable = tabNodes.Where(n =>
        {
            var r = GetNodeRank(sheet, n.NodeId);
            return r < n.MaxRank && IsNodeParentSatisfied(sheet, n) && sheet.Level >= n.RequiredLevel;
        }).ToList();

        if (unlockable.Count == 0)
            return;

        var curKey = _heroTreeRow * 10 + _heroTreeBranch;
        var next = unlockable.FirstOrDefault(n => (n.RowIndex * 10 + n.BranchIndex) > curKey) ?? unlockable[0];
        _heroTreeBranch = next.BranchIndex;
        _heroTreeRow = next.RowIndex;
        EnsureHeroTreeScrollVisible();
    }

    private void ScrollHeroSiegeTree(int deltaRow)
    {
        _heroTreeScrollRow = Math.Clamp(_heroTreeScrollRow + deltaRow, 0, MassiveSkillTreeBuilder.GridRows - VisibleWebRows);
        _heroTreeRow = Math.Clamp(_heroTreeRow, _heroTreeScrollRow, _heroTreeScrollRow + VisibleWebRows - 1);
    }

    private void ScrollHeroSiegeTreeHorizontal(int deltaCol)
    {
        _heroTreeScrollCol = Math.Clamp(_heroTreeScrollCol + deltaCol, 0, MassiveSkillTreeBuilder.GridCols - VisibleWebCols);
        _heroTreeBranch = Math.Clamp(_heroTreeBranch, _heroTreeScrollCol, _heroTreeScrollCol + VisibleWebCols - 1);
    }

    private void EnsureHeroTreeScrollVisible()
    {
        if (_heroTreeBranch < _heroTreeScrollCol)
            _heroTreeScrollCol = _heroTreeBranch;
        else if (_heroTreeBranch >= _heroTreeScrollCol + VisibleWebCols)
            _heroTreeScrollCol = _heroTreeBranch - VisibleWebCols + 1;
        _heroTreeScrollCol = Math.Clamp(_heroTreeScrollCol, 0, MassiveSkillTreeBuilder.GridCols - VisibleWebCols);

        if (_heroTreeRow < _heroTreeScrollRow)
            _heroTreeScrollRow = _heroTreeRow;
        else if (_heroTreeRow >= _heroTreeScrollRow + VisibleWebRows)
            _heroTreeScrollRow = _heroTreeRow - VisibleWebRows + 1;
        _heroTreeScrollRow = Math.Clamp(_heroTreeScrollRow, 0, MassiveSkillTreeBuilder.GridRows - VisibleWebRows);
    }

    private static int GetNodeRank(CharacterSheetMessage sheet, string nodeId)
    {
        if (sheet.SkillNodeRanks is not null && sheet.SkillNodeRanks.TryGetValue(nodeId, out var rank))
            return rank;
        return sheet.UnlockedNodeIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
    }

    private static bool IsSkillEquipped(CharacterSheetMessage sheet, string skillId) =>
        sheet.EquippedActiveSkillIds is not null &&
        sheet.EquippedActiveSkillIds.Contains(skillId, StringComparer.OrdinalIgnoreCase);

    private static bool IsNodeParentSatisfied(CharacterSheetMessage sheet, SkillTreeNode node)
    {
        var parents = node.GetEffectiveParentIds().ToList();
        if (parents.Count == 0)
            return true;
        return parents.Any(pid => GetNodeRank(sheet, pid) > 0);
    }

    private static SkillTreeNode? FindHeroTreeNode(CharacterSheetMessage sheet, int treeSlot, int col, int row) =>
        sheet.AvailableTreeNodes.FirstOrDefault(n =>
            n.TreeSlot == treeSlot && n.BranchIndex == col && n.RowIndex == row);

    /// <summary>
    /// Efeito letreiro ("marquee") suave dentro do quadradinho da skill para permitir ler o nome inteiro!
    /// </summary>
    private string GetMarqueeSlice(string rawText, int maxWidth, int phaseSeed)
    {
        var text = AsciiUiHelpers.ToSafeAscii(rawText).Trim();
        if (text.Length <= maxWidth)
            return text.PadRight(maxWidth);

        var loopText = text + "   *   ";
        // Pausa confortável de ~1,2s no início antes de rolar suavemente a ~4,5 chars/seg
        var cycleSeconds = 1.2 + (loopText.Length / 4.5);
        var localTime = (_elapsedSeconds + (phaseSeed * 0.25)) % cycleSeconds;
        var offset = localTime < 1.2 ? 0 : (int)((localTime - 1.2) * 4.5) % loopText.Length;

        Span<char> buf = stackalloc char[maxWidth];
        for (var i = 0; i < maxWidth; i++)
        {
            buf[i] = loopText[(offset + i) % loopText.Length];
        }
        return new string(buf);
    }

    private void RenderHeroSiegeSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        const int ox = MainPanelX;
        var canvasBg = new Color(10, 14, 22);
        AsciiUiHelpers.DrawBox(this, ox, 0, 68, 36, "TEIA DE HABILIDADES (200 NOS | 10x10 RAMIFICADA)", QudTheme.BorderGold, canvasBg);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.SkillTree);

        // Barra superior: Abas das 2 Classes + Pontos + Ativas Equipadas (X/10)
        var tab0Title = $"[1] {AsciiUiHelpers.Truncate(sheet.BirthClassName, 11)}";
        var tab1Title = $"[2] {AsciiUiHelpers.Truncate(sheet.SpecializedClassName, 11)}";

        AddButton(ox + 2, 2, tab0Title, _heroTreeTab == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, () => _heroTreeTab = 0, isActive: _heroTreeTab == 0, fixedWidth: 19, tooltip: $"Arvore da Classe de Nascenca: {sheet.BirthClassName}");
        AddButton(ox + 22, 2, tab1Title, _heroTreeTab == 1 ? QudTheme.AccentGold : QudTheme.TextMuted, () => _heroTreeTab = 1, isActive: _heroTreeTab == 1, fixedWidth: 19, tooltip: $"Arvore da Classe Especializada: {sheet.SpecializedClassName}");

        var equippedCount = sheet.EquippedActiveSkillIds?.Count ?? 0;
        var ptsCol = sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted;
        this.Print(ox + 42, 2, $"Pts:{sheet.UnspentSkillPoints,2} Ativ:{equippedCount,2}/10", ptsCol, QudTheme.HeaderBg);

        EnsureHeroTreeScrollVisible();

        var tabNodesById = sheet.AvailableTreeNodes
            .Where(n => n.TreeSlot == _heroTreeTab)
            .ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);

        // 1. Primeiro desenha a teia de conexões em TODAS as direções (horizontal, vertical e diagonal!)
        for (var vr = 0; vr < VisibleWebRows; vr++)
        {
            var rowIdx = _heroTreeScrollRow + vr;
            var cardY = 4 + (vr * 7);

            for (var vc = 0; vc < VisibleWebCols; vc++)
            {
                var colIdx = _heroTreeScrollCol + vc;
                var node = FindHeroTreeNode(sheet, _heroTreeTab, colIdx, rowIdx);
                if (node is null) continue;

                var cardX = ox + 2 + (vc * 13);
                var nodeCenterX = cardX + 5;
                var nodeRank = GetNodeRank(sheet, node.NodeId);

                foreach (var pid in node.GetEffectiveParentIds())
                {
                    if (!tabNodesById.TryGetValue(pid, out var parentNode))
                        continue;

                    var pVc = parentNode.BranchIndex - _heroTreeScrollCol;
                    var pVr = parentNode.RowIndex - _heroTreeScrollRow;
                    if (pVc < 0 || pVc >= VisibleWebCols || pVr < 0 || pVr >= VisibleWebRows)
                        continue;

                    var pCardX = ox + 2 + (pVc * 13);
                    var pCardY = 4 + (pVr * 7);
                    var pCenterX = pCardX + 5;
                    var pRank = GetNodeRank(sheet, parentNode.NodeId);

                    var linkColor = (pRank > 0 && nodeRank > 0)
                        ? QudTheme.AccentGold
                        : (pRank > 0 ? GetSkillRarityColor(node.Rarity) : new Color(44, 56, 70));

                    var dCol = colIdx - parentNode.BranchIndex;
                    var dRow = rowIdx - parentNode.RowIndex;

                    if (dRow == 0 && Math.Abs(dCol) == 1)
                    {
                        var bridgeX = dCol > 0 ? pCardX + 12 : cardX + 12;
                        this.SetGlyph(bridgeX, cardY + 2, 205, linkColor, canvasBg);
                    }
                    else if (dCol == 0 && Math.Abs(dRow) == 1)
                    {
                        var topCardY = Math.Min(cardY, pCardY);
                        this.SetGlyph(nodeCenterX, topCardY + 5, 186, linkColor, canvasBg);
                        this.SetGlyph(nodeCenterX, topCardY + 6, 186, linkColor, canvasBg);
                    }
                    else if (Math.Abs(dCol) == 1 && Math.Abs(dRow) == 1)
                    {
                        var topCardY = Math.Min(cardY, pCardY);
                        var midY = topCardY + 5;
                        var minX = Math.Min(nodeCenterX, pCenterX);
                        var maxX = Math.Max(nodeCenterX, pCenterX);
                        for (var hx = minX + 1; hx < maxX; hx++)
                        {
                            this.SetGlyph(hx, midY, 196, linkColor, canvasBg);
                        }
                        this.SetGlyph(minX, midY, 197, linkColor, canvasBg);
                        this.SetGlyph(maxX, midY, 197, linkColor, canvasBg);
                        this.SetGlyph(nodeCenterX, topCardY + 6, 179, linkColor, canvasBg);
                    }
                }
            }
        }

        // 2. Desenha os 20 cartões visíveis da teia 10×10 com cor de Raridade, Marquee no nome e selo [EQ]
        for (var vr = 0; vr < VisibleWebRows; vr++)
        {
            var rowIdx = _heroTreeScrollRow + vr;
            var cardY = 4 + (vr * 7);

            for (var vc = 0; vc < VisibleWebCols; vc++)
            {
                var colIdx = _heroTreeScrollCol + vc;
                var node = FindHeroTreeNode(sheet, _heroTreeTab, colIdx, rowIdx);
                if (node is null) continue;

                var cardX = ox + 2 + (vc * 13);
                var rank = GetNodeRank(sheet, node.NodeId);
                var parentOk = IsNodeParentSatisfied(sheet, node);
                var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
                var isMax = rank >= node.MaxRank;
                var isSelected = colIdx == _heroTreeBranch && rowIdx == _heroTreeRow;
                var isEquipped = node.Skill.Kind == SkillKind.Active && IsSkillEquipped(sheet, node.Skill.Id);

                var capturedC = colIdx;
                var capturedR = rowIdx;
                var capturedNodeId = node.NodeId;

                var hovered = IsMouseInRect(cardX, cardY, 12, 5);
                var rarityLabel = PtBrLabels.FormatSkillRarity(node.Rarity);
                _hotspots.Add(new UiHotspot(cardX, cardY, 12, 5, () =>
                {
                    if (_heroTreeBranch == capturedC && _heroTreeRow == capturedR)
                    {
                        _network.EnqueueSend(new UnlockSkillNodeIntent(capturedNodeId));
                    }
                    else
                    {
                        _heroTreeBranch = capturedC;
                        _heroTreeRow = capturedR;
                    }
                }, $"[{rarityLabel}] {node.Skill.Name} ({rank}/{node.MaxRank} | Nv.{node.RequiredLevel} | {(node.Skill.Kind == SkillKind.Passive ? "Passiva" : $"Ativa {node.Skill.MpCost}M")}): {node.Skill.Description}"));

                var rarityCol = GetSkillRarityColor(node.Rarity);
                Color borderFg;
                Color cardBg;
                if (isSelected)
                {
                    borderFg = Color.White;
                    cardBg = QudTheme.SelectedBg;
                }
                else if (hovered)
                {
                    borderFg = QudTheme.BorderBright;
                    cardBg = QudTheme.HoverBg;
                }
                else if (node.IsRareAnomaly)
                {
                    borderFg = ((int)(_elapsedSeconds * 5) % 2 == 0) ? QudTheme.AccentCrimson : QudTheme.AccentGold;
                    cardBg = GetSkillRarityCardBg(SkillRarity.Anomalia);
                }
                else if (isMax)
                {
                    borderFg = QudTheme.AccentGold;
                    cardBg = GetSkillRarityCardBg(node.Rarity);
                }
                else if (rank > 0)
                {
                    borderFg = rarityCol;
                    cardBg = GetSkillRarityCardBg(node.Rarity);
                }
                else if (canUpgrade)
                {
                    borderFg = rarityCol;
                    cardBg = new Color(18, 26, 38);
                }
                else
                {
                    borderFg = new Color(72, 82, 94);
                    cardBg = QudTheme.VoidBg;
                }

                var isOrigin = colIdx == MassiveSkillTreeBuilder.OriginCol && rowIdx == MassiveSkillTreeBuilder.OriginRow;
                DrawHeroSiegeCard(cardX, cardY, node, rank, borderFg, cardBg, rarityCol, isSelected, isEquipped, isOrigin, colIdx + rowIdx * 10);
            }
        }

        // Navegação 2D intuitiva (Horizontal + Vertical + Centro [Home] + Próximo Livre [N]!)
        AddButton(ox + 2, 32, "<", QudTheme.AccentCyan, () => ScrollHeroSiegeTreeHorizontal(-2), fixedWidth: 3, tooltip: "Rolar esquerda");
        AddButton(ox + 6, 32, ">", QudTheme.AccentCyan, () => ScrollHeroSiegeTreeHorizontal(2), fixedWidth: 3, tooltip: "Rolar direita");
        AddButton(ox + 10, 32, "^", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(-2), fixedWidth: 3, tooltip: "Rolar cima");
        AddButton(ox + 14, 32, "v", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(2), fixedWidth: 3, tooltip: "Rolar baixo");
        AddButton(ox + 18, 32, "[Home] Centro", QudTheme.AccentGold, () =>
        {
            _heroTreeBranch = MassiveSkillTreeBuilder.OriginCol;
            _heroTreeRow = MassiveSkillTreeBuilder.OriginRow;
            _heroTreeScrollCol = 2;
            _heroTreeScrollRow = 2;
        }, fixedWidth: 15, tooltip: "Centralizar na raiz (5,5) da teia [Home ou 0]");
        AddButton(ox + 34, 32, "[N] Prox.Livre", QudTheme.AccentEmerald, () => JumpToNextAvailableSkillNode(sheet), fixedWidth: 16, tooltip: "Pular para a proxima habilidade disponivel para desbloquear [N]");
        this.Print(ox + 52, 32, $"Pos:({_heroTreeBranch + 1},{_heroTreeRow + 1})/10", QudTheme.TextMuted, canvasBg);

        // Barra horizontal inferior de scroll (colunas 1..10)
        var hTrackW = 60;
        var hThumb = (int)Math.Round((_heroTreeScrollCol / (double)(MassiveSkillTreeBuilder.GridCols - VisibleWebCols)) * (hTrackW - 10));
        for (var sx = 0; sx < hTrackW; sx++)
        {
            var isThumb = sx >= hThumb && sx < hThumb + 10;
            this.SetGlyph(ox + 3 + sx, 34, isThumb ? AsciiUiHelpers.GlyphBlockFull : AsciiUiHelpers.GlyphBlockLight,
                isThumb ? QudTheme.AccentGold : QudTheme.BorderTeal, QudTheme.VoidBg);
        }

        // Barra vertical lateral direita de scroll (linhas 1..10)
        var vTrackH = 26;
        var vThumb = (int)Math.Round((_heroTreeScrollRow / (double)(MassiveSkillTreeBuilder.GridRows - VisibleWebRows)) * (vTrackH - 5));
        for (var sy = 0; sy < vTrackH; sy++)
        {
            var isThumb = sy >= vThumb && sy < vThumb + 5;
            this.SetGlyph(ox + 66, 4 + sy, isThumb ? AsciiUiHelpers.GlyphBlockFull : AsciiUiHelpers.GlyphBlockLight,
                isThumb ? QudTheme.AccentGold : QudTheme.BorderTeal, QudTheme.VoidBg);
        }

        RenderHeroSiegeInspector(sheet);
    }

    private void DrawHeroSiegeCard(
        int x,
        int y,
        SkillTreeNode node,
        int rank,
        Color borderFg,
        Color bg,
        Color rarityCol,
        bool isSelected,
        bool isEquipped,
        bool isOrigin,
        int marqueeSeed)
    {
        var heavy = isSelected || node.IsRareAnomaly || node.Rarity >= SkillRarity.Lendaria || isOrigin;
        var topL = heavy ? 201 : 218;
        var topR = heavy ? 187 : 191;
        var botL = heavy ? 200 : 192;
        var botR = heavy ? 188 : 217;
        var hor = heavy ? 205 : 196;
        var ver = heavy ? 186 : 179;

        for (var r = 0; r < 5; r++)
        {
            for (var c = 0; c < 12; c++)
            {
                if (r == 0 && c == 0) this.SetGlyph(x + c, y + r, topL, borderFg, bg);
                else if (r == 0 && c == 11) this.SetGlyph(x + c, y + r, topR, borderFg, bg);
                else if (r == 4 && c == 0) this.SetGlyph(x + c, y + r, botL, borderFg, bg);
                else if (r == 4 && c == 11) this.SetGlyph(x + c, y + r, botR, borderFg, bg);
                else if (r == 0 || r == 4) this.SetGlyph(x + c, y + r, hor, borderFg, bg);
                else if (c == 0 || c == 11) this.SetGlyph(x + c, y + r, ver, borderFg, bg);
                else this.SetGlyph(x + c, y + r, ' ', QudTheme.TextPrimary, bg);
            }
        }

        // Linha 1: Ícone + Nível / Raridade + A/P
        var icon = AsciiUiHelpers.ToSafeAscii(node.IconSymbol);
        var kindBadge = node.Skill.Kind == SkillKind.Passive ? "P" : "A";
        var topTag = node.IsRareAnomaly
            ? "ANOM!"
            : (isOrigin ? "RAIZ " : (node.Rarity == SkillRarity.Mitica ? "MITIC" : $"Nv.{node.RequiredLevel,2}"));
        this.Print(x + 1, y + 1, $"{(icon.Length > 0 ? icon[0] : '*')} {topTag} {kindBadge}", rarityCol, bg);

        // Linha 2: Nome da skill ROLANDO (marquee) para ver o nome inteiro dentro do quadradinho!
        var rollingName = GetMarqueeSlice(node.Skill.Name, 10, marqueeSeed);
        this.Print(x + 1, y + 2, rollingName, rank > 0 ? Color.White : QudTheme.TextPrimary, bg);

        // Linha 3: Nível de evolução + Selo [EQ] se equipada!
        var rankText = isEquipped
            ? $"[{rank}/{node.MaxRank}] EQ"
            : (rank >= node.MaxRank ? "  [MAX!]  " : $"  [{rank}/{node.MaxRank}]   ");
        var rankFg = isEquipped ? QudTheme.AccentGold : (rank >= node.MaxRank ? QudTheme.AccentGold : (rank > 0 ? QudTheme.AccentEmerald : QudTheme.TextMuted));
        this.Print(x + 1, y + 3, AsciiUiHelpers.Truncate(rankText, 10).PadRight(10), rankFg, bg);
    }

    private void RenderHeroSiegeInspector(CharacterSheetMessage sheet)
    {
        const int ix = MainPanelX + 68; // x = 96..127 (w = 32)
        const int cx = ix + 2;          // x = 98..125 (w = 28)
        AsciiUiHelpers.DrawBox(this, ix, 0, 32, 36, "DETALHES & MINIMAPA", QudTheme.BorderBright, QudTheme.PanelBg);

        var totalRanksSpent = sheet.SkillNodeRanks?.Values.Sum() ?? sheet.UnlockedNodeIds.Count;
        var eqCount = sheet.EquippedActiveSkillIds?.Count ?? 0;

        // Resumo à esquerda (cx..cx+14) + MINIMAPA 10×10 INTERATIVO CLICÁVEL à direita (ix+19..ix+28, y=2..11)!
        this.Print(cx, 2, $"Nivel:  {sheet.Level,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(cx, 3, $"Pontos: {sheet.UnspentSkillPoints,3}", sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(cx, 4, $"Ativas:{eqCount,2}/10", eqCount >= 10 ? QudTheme.AccentAmber : QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(cx, 5, $"Gastos: {totalRanksSpent,3}", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(cx, 7, "MINIMAPA ->", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(cx, 8, "# Obtida", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(cx, 9, "+ Livre", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(cx, 10, "* Mit/Anom", QudTheme.AccentCrimson, QudTheme.PanelBg);
        this.Print(cx, 11, "Clique p/ ir", QudTheme.TextDim, QudTheme.PanelBg);

        // Desenha Minimapa 10×10 clicável (cada célula pula imediatamente para aquele nó!)
        const int mapX = ix + 19;
        const int mapY = 2;
        for (var mr = 0; mr < MassiveSkillTreeBuilder.GridRows; mr++)
        {
            for (var mc = 0; mc < MassiveSkillTreeBuilder.GridCols; mc++)
            {
                var n = FindHeroTreeNode(sheet, _heroTreeTab, mc, mr);
                var cCol = mc;
                var cRow = mr;
                var isCur = mc == _heroTreeBranch && mr == _heroTreeRow;
                var inView = mc >= _heroTreeScrollCol && mc < _heroTreeScrollCol + VisibleWebCols &&
                             mr >= _heroTreeScrollRow && mr < _heroTreeScrollRow + VisibleWebRows;
                var bg = isCur ? QudTheme.SelectedBg : (inView ? QudTheme.HeaderBg : QudTheme.VoidBg);

                char sym = '.';
                var fg = QudTheme.TextDim;
                var tip = $"Pular para ({mc + 1},{mr + 1})";
                if (n is not null)
                {
                    var nr = GetNodeRank(sheet, n.NodeId);
                    var nParentOk = IsNodeParentSatisfied(sheet, n);
                    var nUnlockable = nr < n.MaxRank && nParentOk && sheet.Level >= n.RequiredLevel;
                    tip = $"({mc + 1},{mr + 1}) [{PtBrLabels.FormatSkillRarity(n.Rarity)}] {n.Skill.Name} ({nr}/{n.MaxRank})";

                    if (isCur) { sym = '@'; fg = Color.White; }
                    else if (nr > 0) { sym = '#'; fg = QudTheme.AccentGold; }
                    else if (n.IsRareAnomaly || n.Rarity == SkillRarity.Mitica) { sym = '*'; fg = n.IsRareAnomaly ? QudTheme.AccentCrimson : new Color(255, 118, 56); }
                    else if (nUnlockable) { sym = '+'; fg = QudTheme.AccentEmerald; }
                    else { sym = '.'; fg = new Color(64, 78, 92); }
                }

                var mHov = IsMouseInRect(mapX + mc, mapY + mr, 1, 1);
                if (mHov)
                {
                    bg = QudTheme.HoverBg;
                    _hoverInfoText = tip;
                }
                this.SetGlyph(mapX + mc, mapY + mr, sym, fg, bg);
                _hotspots.Add(new UiHotspot(mapX + mc, mapY + mr, 1, 1, () =>
                {
                    _heroTreeBranch = cCol;
                    _heroTreeRow = cRow;
                    EnsureHeroTreeScrollVisible();
                }, tip));
            }
        }

        AsciiUiHelpers.DrawDivider(this, cx, 12, 28);

        var node = FindHeroTreeNode(sheet, _heroTreeTab, _heroTreeBranch, _heroTreeRow);
        if (node is null)
        {
            this.Print(cx, 14, "Selecione um no na teia.", QudTheme.TextDim, QudTheme.PanelBg);
            return;
        }

        var rank = GetNodeRank(sheet, node.NodeId);
        var parentOk = IsNodeParentSatisfied(sheet, node);
        var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
        var rarityCol = GetSkillRarityColor(node.Rarity);
        var rarityText = PtBrLabels.FormatSkillRarity(node.Rarity).ToUpperInvariant();
        var isEquipped = node.Skill.Kind == SkillKind.Active && IsSkillEquipped(sheet, node.Skill.Id);

        // Nome completo com Word-Wrap (ZERO "...")
        var y = 13;
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, y, 28, 2, node.Skill.Name, rarityCol, QudTheme.PanelBg));

        var kindLabel = node.Skill.Kind == SkillKind.Passive ? "PASSIVA" : $"ATIVA ({node.Skill.MpCost}M)";
        var elemPt = PtBrLabels.FormatElement(node.Skill.Element);
        var sigBadge = node.IsSignatureSkill ? " [SIG]" : "";
        this.Print(cx, y++, AsciiUiHelpers.Truncate($"[{rarityText}]{sigBadge} {kindLabel} {elemPt}", 28), QudTheme.AccentCyan, QudTheme.PanelBg);

        // Barra de nível do nó + Poder Bruto (define Nível) / Complexidade (define Raridade)
        this.Print(cx, y, $"Nv {rank}/{node.MaxRank}", isEquipped ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.PanelBg);
        AsciiUiHelpers.DrawCompactBar(this, cx + 9, y, 8, rank, node.MaxRank, rarityCol, QudTheme.BorderTeal, QudTheme.PanelBg);
        this.Print(cx + 18, y, $"P:{node.PowerRating,3} C:{node.ComplexityRating,2}", QudTheme.TextMuted, QudTheme.PanelBg);
        y++;

        // Descrição completa com Word-Wrap (sem cortar!)
        var descMaxLines = Math.Max(2, 21 - y);
        y += AsciiUiHelpers.PrintWrapped(this, cx, y, 28, descMaxLines, node.Skill.Description, QudTheme.TextPrimary, QudTheme.PanelBg);

        var currentScaled = SkillRankScaler.ScaleForRank(node.Skill, Math.Max(1, rank));
        var nextScaled = rank < node.MaxRank ? SkillRankScaler.ScaleForRank(node.Skill, rank + 1) : null;

        if (y < 24)
        {
            this.Print(cx, y++, rank == 0 ? "EFEITOS (NV.1):" : $"EFEITOS ({rank}->{(nextScaled is not null ? rank + 1 : rank)}):", QudTheme.AccentGold, QudTheme.PanelBg);
            for (var i = 0; i < currentScaled.Effects.Count && y <= 24; i++)
            {
                var curOp = currentScaled.Effects[i];
                var nxtOp = (nextScaled is not null && i < nextScaled.Effects.Count) ? nextScaled.Effects[i] : null;
                var summary = FormatEffectUpgradeLine(curOp, nxtOp, rank > 0);
                y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, y, 28, Math.Max(1, 25 - y), summary, QudTheme.AccentCyan, QudTheme.PanelBg));
            }
        }

        // Requisitos compactos
        var lvlOk = sheet.Level >= node.RequiredLevel;
        this.Print(cx, 26, $"Nv.{node.RequiredLevel} {(lvlOk ? "[OK]" : "[FALTA]")} | Teia:{(parentOk ? "[OK]" : "[BLOQ]")}", (lvlOk && parentOk) ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);

        // Botão de Desbloquear / Evoluir
        var btnLabel = rank >= node.MaxRank
            ? "NIVEL MAXIMO ATINGIDO"
            : (rank == 0 ? "[ENTER] DESBLOQUEAR (1 PT)" : $"[ENTER] EVOLUIR -> {rank + 1}/{node.MaxRank}");
        AddButton(cx, 28, btnLabel, canUpgrade ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
        {
            _network.EnqueueSend(new UnlockSkillNodeIntent(node.NodeId));
        }, isActive: canUpgrade, fixedWidth: 28, tooltip: "Gastar 1 Ponto para desbloquear ou evoluir (ou clique 2x no card!)");

        // Botão de Equipar / Desequipar Habilidade Ativa (máx. 10!)
        if (node.Skill.Kind == SkillKind.Active && rank > 0)
        {
            var eqBtnLabel = isEquipped
                ? $"[X] DESEQUIPAR ({eqCount}/10)"
                : $"[X] EQUIPAR ATIVA ({eqCount}/10)";
            var canEquip = isEquipped || eqCount < 10;
            AddButton(cx, 30, eqBtnLabel, isEquipped ? QudTheme.AccentAmber : (canEquip ? QudTheme.AccentGold : QudTheme.AccentCrimson), () =>
            {
                _network.EnqueueSend(new ToggleEquipSkillIntent(node.Skill.Id));
            }, isActive: isEquipped, fixedWidth: 28, tooltip: "Equipar ou remover esta habilidade da barra de combate (max 10)");
        }
        else if (node.Skill.Kind == SkillKind.Passive && rank > 0)
        {
            this.Print(cx, 30, "Passiva sempre ativa!".PadRight(28), QudTheme.AccentEmerald, QudTheme.HeaderBg);
        }

        AddButton(cx, 32, "[TAB] Trocar Arvore (1/2)", QudTheme.AccentCyan, () => _heroTreeTab = (_heroTreeTab + 1) % 2, fixedWidth: 28);
        AddButton(cx, 34, "[ESC] Voltar ao Mapa", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 28);
    }

    private static string FormatEffectUpgradeLine(EffectOperation cur, EffectOperation? next, bool hasCurrent)
    {
        var statPt = PtBrLabels.FormatStat(cur.ScalingStat);
        if (cur.Op == EffectOp.Damage)
            return hasCurrent && next is not null ? $"Dano {statPt}: {cur.Multiplier:F2}x->{next.Multiplier:F2}x" : $"Dano {statPt}: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Execute)
            return hasCurrent && next is not null ? $"Execucao: {cur.Multiplier:F2}x->{next.Multiplier:F2}x" : $"Execucao (<{(int)(cur.Percent * 100)}%): {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Heal)
            return hasCurrent && next is not null ? $"Cura: {cur.Multiplier:F2}x -> {next.Multiplier:F2}x" : $"Cura {statPt}: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Shield)
            return hasCurrent && next is not null ? $"Escudo: {cur.Multiplier:F2}x -> {next.Multiplier:F2}x" : $"Escudo: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Summon)
            return hasCurrent && next is not null ? $"Invocar: {cur.Multiplier:F2}x->{next.Multiplier:F2}x" : $"Invocar {cur.SummonName ?? "Aliado"} ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.Transform)
            return hasCurrent && next is not null ? $"Forma: +{(int)(cur.Percent * 100)}%->+{(int)(next.Percent * 100)}%" : $"Forma +{(int)(cur.Percent * 100)}% ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.StealSkill)
            return hasCurrent && next is not null ? $"Roubar Tec: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"Roubar Tecnica: {(int)(cur.Chance * 100)}%";
        if (cur.Op == EffectOp.Lifesteal)
            return hasCurrent && next is not null ? $"Dreno: {(int)(cur.Percent * 100)}% -> {(int)(next.Percent * 100)}%" : $"Roubo de Vida: {(int)(cur.Percent * 100)}%";
        if (cur.Op == EffectOp.AtbShift)
            return hasCurrent && next is not null ? $"Ritmo BTA: {cur.Delta:+#;-#}->{next.Delta:+#;-#}" : $"Ritmo BTA: {cur.Delta:+#;-#}";
        if (cur.Op == EffectOp.ApplyStatus)
        {
            var stPt = PtBrLabels.FormatStatus(cur.Status);
            return hasCurrent && next is not null ? $"{stPt}: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"{stPt} ({(int)(cur.Chance * 100)}%)";
        }
        if (cur.Op == EffectOp.PassiveTrigger)
        {
            var trigPt = PtBrLabels.FormatTrigger(cur.TriggerEvent);
            return hasCurrent && next is not null ? $"{trigPt}: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"{trigPt} ({(int)(cur.Chance * 100)}%)";
        }
        if (cur.Op == EffectOp.StatMod)
            return hasCurrent && next is not null ? $"{statPt}: +{(int)(cur.Percent * 100)}%->+{(int)(next.Percent * 100)}%" : $"Bonus {statPt}: +{(int)(cur.Percent * 100)}%";
        if (cur.Op == EffectOp.Dispel)
            return $"Dissipar {cur.Count} {PtBrLabels.FormatDispelKind(cur.DispelKind)}";
        if (cur.Op == EffectOp.RestoreMp)
            return hasCurrent && next is not null ? $"Mana: +{cur.Amount} -> +{next.Amount}" : $"Restaura +{cur.Amount} Mana";
        if (cur.Op == EffectOp.ThreatMod)
            return "Provocar Ameaca";
        if (cur.Op == EffectOp.GainCharge)
            return $"Acumula +{cur.Amount} Carga(s) Classe";
        if (cur.Op == EffectOp.ConsumeCharge)
            return hasCurrent && next is not null ? $"Consome Cargas: {cur.Multiplier:F2}x->{next.Multiplier:F2}x" : $"Consome Cargas ({cur.Multiplier:F2}x+)";
        if (cur.Op == EffectOp.DomainExpand)
            return $"Dominio: {cur.DomainName ?? "Arena"} ({PtBrLabels.FormatDomainRule(cur.DomainRule)})";
        if (cur.Op == EffectOp.DomainBreak)
            return $"Quebra Dominio ({cur.Multiplier:F2}x+)";
        if (cur.Op == EffectOp.DivineIntervention)
            return $"Deus: {cur.DeityName ?? "Panteao"} ({PtBrLabels.FormatDeityAspect(cur.DeityAspect)})";
        if (cur.Op == EffectOp.CaptureMonster)
            return cur.CaptureMode == CaptureMode.Shadow ? $"Extrair Sombra (<{(int)(cur.Percent * 100)}% HP)" : $"Capturar Monstro (<{(int)(cur.Percent * 100)}% HP)";
        if (cur.Op == EffectOp.SummonCaptured)
            return cur.CaptureMode == CaptureMode.Shadow ? $"Chamar Sombra ({cur.DurationTurns}t)" : $"Chamar Equipe ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.SetTrap)
            return $"Armadilha: {cur.TrapName ?? PtBrLabels.FormatTrapKind(cur.TrapKind)}";
        if (cur.Op == EffectOp.DelayedJudgment)
            return $"Sentenca ({cur.DurationTurns}t): grava {(int)(cur.Percent * 100)}% dano aliado (1.5x se Marcado) e detona ignorando escudo!";
        if (cur.Op == EffectOp.BindingVow)
            return $"Voto ({cur.DurationTurns}t): {PtBrLabels.FormatBindingVow(cur.VowKind)}";
        if (cur.Op == EffectOp.AdaptiveWheel)
            return $"Roda ({cur.DurationTurns}t): adapta a cada elemento (-{(int)(cur.Percent * 100)}% dano futuro, +12% HP, +30% revide)";
        if (cur.Op == EffectOp.FateSwap)
            return "Inversao Causal: transfere debuffs, rouba buffs, equaliza % HP e inverte BTA!";
        if (cur.Op == EffectOp.EchoLoop)
            return $"Eco Recursivo x{cur.DurationTurns}: repete proximas skills com {(int)(cur.Percent * 100)}% poder e 0 MP!";
        if (cur.Op == EffectOp.PhaseShiftRule)
            return "Paradoxo 3 Ramos: Rouba Dominio inimigo | OU +1.65x em aliado | OU Escudo+Gravidade!";
        if (cur.Op == EffectOp.CounterStance)
            return $"Contra-Postura {cur.Multiplier:F2}x ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.MarkTarget)
            return $"Marca Alvo +{(int)(cur.Potency * 100)}% ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.CloneStrike)
            return $"Golpes Multiplos ({cur.Count}x {cur.Multiplier:F2}x)";
        if (cur.Op == EffectOp.BloodPact)
            return $"Pacto Sangue: {cur.Multiplier:F2}x (-{(int)(cur.Percent * 100)}% HP)";
        if (cur.Op == EffectOp.EquivalentExchange)
            return $"Troca Equivalente: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.ChainBounce)
            return $"Cadeia ({cur.Count} saltos x {cur.Multiplier:F2}x)";
        if (cur.Op == EffectOp.ManaBurn)
            return $"Queima -{cur.Amount} Mana ({cur.Multiplier:F2}x)";
        if (cur.Op == EffectOp.ReflectShield)
            return $"Espelho {(int)(cur.Percent * 100)}% ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.ArmorBreak)
            return $"Quebra -{(int)(cur.Percent * 100)}% DEF ({cur.DurationTurns}t)";
        if (cur.Op == EffectOp.StatusDetonate)
            return $"Detona Burn/Veneno ({cur.Multiplier:F2}x)";
        if (cur.Op == EffectOp.TimeRewind)
            return $"Rebobinar +{(int)(cur.Percent * 100)}% HP";
        if (cur.Op == EffectOp.SoulLink)
            return $"Elo Espiritual ({cur.Multiplier:F2}x)";
        if (cur.Op == EffectOp.GravityCrush)
            return $"Gravidade -{(int)(cur.Percent * 100)}% HP";
        if (cur.Op == EffectOp.Overdrive)
            return $"Sobrecarga +{(int)(cur.Percent * 100)}% +BTA";
        return "Efeito Especial";
    }
}
