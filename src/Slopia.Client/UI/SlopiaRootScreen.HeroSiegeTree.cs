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
    private int _heroTreeTab;       // 0 = Árvore 1 (Nascença, 100 nós), 1 = Árvore 2 (Especializada, 100 nós)
    private int _heroTreeBranch = 2; // Começa focado na Raiz Central (Col 2)
    private int _heroTreeRow;       // 0..19 (20 patamares ordenados por força)
    private int _heroTreeScrollRow; // primeira linha visível (mostra 4 patamares por vez = 20 cartões na tela)

    // Paleta temática dos 5 caminhos originais de Slopia
    private static readonly Color[] HeroBranchColors =
    [
        new(236, 94, 98),   // 0: Fúria & Lâmina (Carmesim)
        new(244, 206, 92),  // 1: Luz & Cura (Dourado Sagrado)
        new(112, 178, 252), // 2: Domínio & Tempo (Azul Arcano)
        new(86, 224, 186),  // 3: Invocação & Forma (Esmeralda Etérea)
        new(196, 114, 244)  // 4: Devorador & Sombra (Violeta Abissal)
    ];

    private bool HandleHeroSiegeTreeKeyboard(Keyboard keyboard, CharacterSheetMessage sheet)
    {
        if (keyboard.IsKeyPressed(Keys.Tab))
        {
            _heroTreeTab = (_heroTreeTab + 1) % 2;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.A))
        {
            _heroTreeBranch = (_heroTreeBranch + MassiveSkillTreeBuilder.BranchesPerTree - 1) % MassiveSkillTreeBuilder.BranchesPerTree;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.D))
        {
            _heroTreeBranch = (_heroTreeBranch + 1) % MassiveSkillTreeBuilder.BranchesPerTree;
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
            _heroTreeRow = Math.Min(MassiveSkillTreeBuilder.RowsPerTree - 1, _heroTreeRow + 1);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.PageUp))
        {
            _heroTreeRow = Math.Max(0, _heroTreeRow - 4);
            EnsureHeroTreeScrollVisible();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.PageDown))
        {
            _heroTreeRow = Math.Min(MassiveSkillTreeBuilder.RowsPerTree - 1, _heroTreeRow + 4);
            EnsureHeroTreeScrollVisible();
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

        return true;
    }

    private void ScrollHeroSiegeTree(int delta)
    {
        _heroTreeScrollRow = Math.Clamp(_heroTreeScrollRow + delta, 0, MassiveSkillTreeBuilder.RowsPerTree - 4);
        _heroTreeRow = Math.Clamp(_heroTreeRow, _heroTreeScrollRow, _heroTreeScrollRow + 3);
    }

    private void EnsureHeroTreeScrollVisible()
    {
        if (_heroTreeRow < _heroTreeScrollRow)
            _heroTreeScrollRow = _heroTreeRow;
        else if (_heroTreeRow > _heroTreeScrollRow + 3)
            _heroTreeScrollRow = _heroTreeRow - 3;
        _heroTreeScrollRow = Math.Clamp(_heroTreeScrollRow, 0, MassiveSkillTreeBuilder.RowsPerTree - 4);
    }

    private static int GetNodeRank(CharacterSheetMessage sheet, string nodeId)
    {
        if (sheet.SkillNodeRanks is not null && sheet.SkillNodeRanks.TryGetValue(nodeId, out var rank))
            return rank;
        return sheet.UnlockedNodeIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
    }

    private static bool IsNodeParentSatisfied(CharacterSheetMessage sheet, SkillTreeNode node)
    {
        var parents = node.GetEffectiveParentIds().ToList();
        if (parents.Count == 0)
            return true;
        return parents.Any(pid => GetNodeRank(sheet, pid) > 0);
    }

    private static SkillTreeNode? FindHeroTreeNode(CharacterSheetMessage sheet, int treeSlot, int branch, int row) =>
        sheet.AvailableTreeNodes.FirstOrDefault(n =>
            n.TreeSlot == treeSlot && n.BranchIndex == branch && n.RowIndex == row);

    private void RenderHeroSiegeSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        var canvasBg = new Color(11, 16, 24);
        AsciiUiHelpers.DrawBox(this, 0, 0, 68, 36, "ARVORE DE HABILIDADES RAMIFICADA (200 NOS | POR FORCA)", QudTheme.BorderGold, canvasBg);

        // Barra superior de Abas das 2 Árvores (100 nós cada = 200 nós totais!)
        var tab0Title = $"[1] {AsciiUiHelpers.Truncate(sheet.BirthClassName, 12)} (100)";
        var tab1Title = sheet.IsPureblood
            ? $"[2] Maestria {AsciiUiHelpers.Truncate(sheet.SpecializedClassName, 8)} (100)"
            : $"[2] {AsciiUiHelpers.Truncate(sheet.SpecializedClassName, 12)} (100)";

        AddButton(2, 2, tab0Title, _heroTreeTab == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, () => _heroTreeTab = 0, isActive: _heroTreeTab == 0, fixedWidth: 23);
        AddButton(26, 2, tab1Title, _heroTreeTab == 1 ? QudTheme.AccentGold : QudTheme.TextMuted, () => _heroTreeTab = 1, isActive: _heroTreeTab == 1, fixedWidth: 24);

        var ptsCol = sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted;
        this.Print(52, 2, $"PONTOS: {sheet.UnspentSkillPoints,2}", ptsCol, QudTheme.HeaderBg);

        // Cabeçalhos coloridos dos 5 Caminhos (Colunas de 12 chars cada: x = 2, 15, 28, 41, 54)
        for (var b = 0; b < MassiveSkillTreeBuilder.BranchesPerTree; b++)
        {
            var bx = 2 + (b * 13);
            var bName = AsciiUiHelpers.Truncate(MassiveSkillTreeBuilder.BranchNames[b], 12).PadRight(12);
            var isCurBranch = b == _heroTreeBranch;
            this.Print(bx, 4, bName, isCurBranch ? Color.White : HeroBranchColors[b], isCurBranch ? QudTheme.SelectedBg : QudTheme.HeaderBg);
        }

        const int visibleRows = 4;
        EnsureHeroTreeScrollVisible();

        // Índice rápido dos nós da aba atual para desenhar pontes/bifurcações exatas entre nós conectados
        var tabNodesById = sheet.AvailableTreeNodes
            .Where(n => n.TreeSlot == _heroTreeTab)
            .ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);

        // 1. Primeiro desenha as conexões ramificadas (verticais + bifurcações diagonais + pontes horizontais)
        for (var vr = 0; vr < visibleRows; vr++)
        {
            var rowIdx = _heroTreeScrollRow + vr;
            var cardY = 6 + (vr * 7);

            for (var b = 0; b < MassiveSkillTreeBuilder.BranchesPerTree; b++)
            {
                var node = FindHeroTreeNode(sheet, _heroTreeTab, b, rowIdx);
                if (node is null) continue;

                var childCenterX = 2 + (b * 13) + 5;

                foreach (var pid in node.GetEffectiveParentIds())
                {
                    if (!tabNodesById.TryGetValue(pid, out var parentNode))
                        continue;

                    var parentRank = GetNodeRank(sheet, parentNode.NodeId);
                    var childRank = GetNodeRank(sheet, node.NodeId);
                    var linkColor = (parentRank > 0 && childRank > 0)
                        ? QudTheme.AccentGold
                        : (parentRank > 0 ? HeroBranchColors[b] : new Color(46, 58, 72));

                    var parentCenterX = 2 + (parentNode.BranchIndex * 13) + 5;

                    // Ponte horizontal na mesma linha (ex: Linha 0 ramificando da Raiz Central para os lados!)
                    if (parentNode.RowIndex == rowIdx && Math.Abs(parentNode.BranchIndex - b) == 1)
                    {
                        var bridgeX = parentNode.BranchIndex < b
                            ? 2 + (parentNode.BranchIndex * 13) + 12
                            : 2 + (b * 13) + 12;
                        this.SetGlyph(bridgeX, cardY + 2, 205, linkColor, canvasBg); // ═
                    }
                    // Conexões entre patamar anterior e o patamar atual (nas 2 linhas de conector logo acima do cartão)
                    else if (parentNode.RowIndex == rowIdx - 1 && vr > 0)
                    {
                        var connTopY = cardY - 2;
                        var connBotY = cardY - 1;

                        if (parentNode.BranchIndex == b)
                        {
                            this.SetGlyph(childCenterX, connTopY, 186, linkColor, canvasBg); // ║
                            this.SetGlyph(childCenterX, connBotY, 'v', linkColor, canvasBg);
                        }
                        else
                        {
                            // Bifurcação / Ponte diagonal ligando coluna vizinha (╔══╩ ou ╩══╗)!
                            var minX = Math.Min(parentCenterX, childCenterX);
                            var maxX = Math.Max(parentCenterX, childCenterX);
                            for (var hx = minX + 1; hx < maxX; hx++)
                            {
                                this.SetGlyph(hx, connTopY, 196, linkColor, canvasBg); // ─
                            }
                            this.SetGlyph(parentCenterX, connTopY, 193, linkColor, canvasBg); // ┴
                            this.SetGlyph(childCenterX, connTopY, parentCenterX < childCenterX ? 191 : 218, linkColor, canvasBg); // ┐ ou ┌
                            this.SetGlyph(childCenterX, connBotY, 'v', linkColor, canvasBg);
                        }
                    }
                }
            }
        }

        // 2. Desenha os 20 cartões visíveis da grade ramificada (com selo de Força e destaque para Anomalias Raras!)
        for (var vr = 0; vr < visibleRows; vr++)
        {
            var rowIdx = _heroTreeScrollRow + vr;
            var cardY = 6 + (vr * 7);

            for (var b = 0; b < MassiveSkillTreeBuilder.BranchesPerTree; b++)
            {
                var node = FindHeroTreeNode(sheet, _heroTreeTab, b, rowIdx);
                if (node is null) continue;

                var cardX = 2 + (b * 13);
                var rank = GetNodeRank(sheet, node.NodeId);
                var parentOk = IsNodeParentSatisfied(sheet, node);
                var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
                var isMax = rank >= node.MaxRank;
                var isSelected = b == _heroTreeBranch && rowIdx == _heroTreeRow;

                var capturedB = b;
                var capturedR = rowIdx;
                var capturedNodeId = node.NodeId;

                var hovered = IsMouseInRect(cardX, cardY, 12, 5);
                var anomalyHint = node.IsRareAnomaly ? " [ANOMALIA RARA!]" : "";
                _hotspots.Add(new UiHotspot(cardX, cardY, 12, 5, () =>
                {
                    if (_heroTreeBranch == capturedB && _heroTreeRow == capturedR)
                    {
                        _network.EnqueueSend(new UnlockSkillNodeIntent(capturedNodeId));
                    }
                    else
                    {
                        _heroTreeBranch = capturedB;
                        _heroTreeRow = capturedR;
                    }
                }, $"{node.Skill.Name} [{rank}/{node.MaxRank}] Poder:{node.PowerRating}{anomalyHint}"));

                Color borderFg;
                Color cardBg;
                if (isSelected)
                {
                    borderFg = QudTheme.AccentGold;
                    cardBg = QudTheme.SelectedBg;
                }
                else if (hovered)
                {
                    borderFg = QudTheme.BorderBright;
                    cardBg = QudTheme.HoverBg;
                }
                else if (node.IsRareAnomaly)
                {
                    borderFg = ((int)(_elapsedSeconds * 4) % 2 == 0) ? QudTheme.AccentCrimson : QudTheme.AccentGold;
                    cardBg = new Color(46, 14, 24);
                }
                else if (isMax)
                {
                    borderFg = QudTheme.AccentGold;
                    cardBg = new Color(36, 30, 14);
                }
                else if (rank > 0)
                {
                    borderFg = QudTheme.AccentEmerald;
                    cardBg = new Color(14, 34, 24);
                }
                else if (canUpgrade)
                {
                    borderFg = HeroBranchColors[b];
                    cardBg = new Color(18, 28, 40);
                }
                else
                {
                    borderFg = QudTheme.TextDim;
                    cardBg = QudTheme.VoidBg;
                }

                DrawHeroSiegeCard(cardX, cardY, node, rank, borderFg, cardBg, HeroBranchColors[b], isSelected);
            }
        }

        // Barra de rolagem vertical + botões clicáveis
        AddButton(2, 34, "^ Subir", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(-2));
        AddButton(13, 34, "v Descer", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(2));
        this.Print(25, 34, $"Patamares {_heroTreeScrollRow + 1}-{_heroTreeScrollRow + visibleRows}/20 (Mais fraco -> Mais forte)", QudTheme.TextMuted, canvasBg);

        var trackH = 26;
        var thumbPos = (int)Math.Round((_heroTreeScrollRow / (double)(MassiveSkillTreeBuilder.RowsPerTree - visibleRows)) * (trackH - 3));
        for (var sy = 0; sy < trackH; sy++)
        {
            var isThumb = sy >= thumbPos && sy < thumbPos + 3;
            this.SetGlyph(66, 6 + sy, isThumb ? AsciiUiHelpers.GlyphBlockFull : AsciiUiHelpers.GlyphBlockLight,
                isThumb ? QudTheme.AccentGold : QudTheme.BorderTeal, QudTheme.VoidBg);
        }

        RenderHeroSiegeInspector(sheet);
    }

    private void DrawHeroSiegeCard(int x, int y, SkillTreeNode node, int rank, Color borderFg, Color bg, Color branchCol, bool isSelected)
    {
        var topL = isSelected || node.IsRareAnomaly ? 201 : 218; // ╔ ou ┌
        var topR = isSelected || node.IsRareAnomaly ? 187 : 191; // ╗ ou ┐
        var botL = isSelected || node.IsRareAnomaly ? 200 : 192; // ╚ ou └
        var botR = isSelected || node.IsRareAnomaly ? 188 : 217; // ╝ ou ┘
        var hor = isSelected || node.IsRareAnomaly ? 205 : 196;  // ═ ou ─
        var ver = isSelected || node.IsRareAnomaly ? 186 : 179;  // ║ ou │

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

        var icon = AsciiUiHelpers.ToSafeAscii(node.IconSymbol);
        var kindBadge = node.Skill.Kind == SkillKind.Passive ? "P" : "A";
        var lvlText = node.IsRareAnomaly
            ? "ANOM!"
            : (node.MaxRank == 1 ? "APICE" : $"Nv.{node.RequiredLevel,2}");
        var headerFg = node.IsRareAnomaly ? QudTheme.AccentGold : (rank > 0 ? QudTheme.AccentGold : branchCol);
        this.Print(x + 1, y + 1, $"{(icon.Length > 0 ? icon[0] : '*')} {lvlText} {kindBadge}", headerFg, bg);

        this.Print(x + 1, y + 2, AsciiUiHelpers.Truncate(node.Skill.Name, 10), rank > 0 ? Color.White : QudTheme.TextPrimary, bg);

        var rankText = rank >= node.MaxRank ? "  [MAX!]  " : $"  [{rank}/{node.MaxRank}]   ";
        var rankFg = rank >= node.MaxRank ? QudTheme.AccentGold : (rank > 0 ? QudTheme.AccentEmerald : QudTheme.TextMuted);
        this.Print(x + 1, y + 3, rankText, rankFg, bg);
    }

    private void RenderHeroSiegeInspector(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 68, 0, 32, 36, "DETALHES DA HABILIDADE", QudTheme.BorderBright, QudTheme.PanelBg);

        var totalNodes = sheet.AvailableTreeNodes.Count;
        var totalRanksSpent = sheet.SkillNodeRanks?.Values.Sum() ?? sheet.UnlockedNodeIds.Count;
        var totalAnomalies = sheet.AvailableTreeNodes.Count(n => n.IsRareAnomaly);
        this.Print(70, 2, $"Arvore: {totalNodes} nos | Anomalias: {totalAnomalies}", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(70, 3, $"Nivel: {sheet.Level} | Pts: {sheet.UnspentSkillPoints} | Gastos: {totalRanksSpent}", sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextPrimary, QudTheme.PanelBg);
        AsciiUiHelpers.DrawDivider(this, 70, 4, 28);

        var node = FindHeroTreeNode(sheet, _heroTreeTab, _heroTreeBranch, _heroTreeRow);
        if (node is null)
        {
            this.Print(70, 6, "Selecione um no na arvore.", QudTheme.TextDim, QudTheme.PanelBg);
            return;
        }

        var rank = GetNodeRank(sheet, node.NodeId);
        var parentOk = IsNodeParentSatisfied(sheet, node);
        var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
        var branchCol = node.IsRareAnomaly ? QudTheme.AccentCrimson : HeroBranchColors[Math.Clamp(node.BranchIndex, 0, HeroBranchColors.Length - 1)];

        this.Print(70, 5, AsciiUiHelpers.Truncate(node.Skill.Name, 28), node.IsRareAnomaly ? QudTheme.AccentCrimson : QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(70, 6, AsciiUiHelpers.Truncate($"[{node.InspirationTag}] Poder:{node.PowerRating}", 28), branchCol, QudTheme.PanelBg);

        var kindLabel = node.Skill.Kind == SkillKind.Passive ? "PASSIVA" : $"ATIVA (Mana:{node.Skill.MpCost})";
        var elemPt = PtBrLabels.FormatElement(node.Skill.Element);
        this.Print(70, 7, AsciiUiHelpers.Truncate($"{kindLabel} | {elemPt}", 28), QudTheme.AccentCyan, QudTheme.PanelBg);

        // Barra visual de Evolução do Nó
        this.Print(70, 9, $"NIVEL DA HABILIDADE: {rank} / {node.MaxRank}", rank >= node.MaxRank ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 70, 10, 26, rank, node.MaxRank, rank >= node.MaxRank ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.VoidBg);

        var desc = AsciiUiHelpers.ToSafeAscii(node.Skill.Description);
        var dy = 12;
        for (var off = 0; off < desc.Length && dy <= 16; off += 28)
        {
            this.Print(70, dy++, desc.Substring(off, Math.Min(28, desc.Length - off)), QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, 70, 17, 28);

        var currentScaled = SkillRankScaler.ScaleForRank(node.Skill, Math.Max(1, rank));
        var nextScaled = rank < node.MaxRank ? SkillRankScaler.ScaleForRank(node.Skill, rank + 1) : null;

        this.Print(70, 18, rank == 0 ? "EFEITOS NO NIVEL 1:" : $"NIVEL {rank} -> {(nextScaled is not null ? $"NIVEL {rank + 1}" : "MAXIMO")}:", QudTheme.AccentGold, QudTheme.PanelBg);
        var ey = 19;
        for (var i = 0; i < Math.Min(3, currentScaled.Effects.Count) && ey <= 24; i++)
        {
            var curOp = currentScaled.Effects[i];
            var nxtOp = (nextScaled is not null && i < nextScaled.Effects.Count) ? nextScaled.Effects[i] : null;
            var summary = FormatEffectUpgradeLine(curOp, nxtOp, rank > 0);
            this.Print(70, ey++, AsciiUiHelpers.Truncate(summary, 28), QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        // Destaque especial em 100% Português
        if (node.IsRareAnomaly)
        {
            this.Print(70, 25, "[!] ANOMALIA PROIBIDA RARA!", QudTheme.AccentGold, QudTheme.DangerBg);
        }
        else if (node.Skill.Effects.Any(e => e.Op == EffectOp.StealSkill))
        {
            this.Print(70, 25, "[!] ROUBA TECNICA INIMIGA!", QudTheme.AccentEmerald, QudTheme.HeaderBg);
        }
        else if (node.Skill.Effects.Any(e => e.Op == EffectOp.Summon))
        {
            this.Print(70, 25, "[!] INVOCA ALIADO NA ARENA!", QudTheme.AccentCyan, QudTheme.HeaderBg);
        }
        else if (node.Skill.Effects.Any(e => e.Op == EffectOp.Transform))
        {
            this.Print(70, 25, "[!] TRANSFORMACAO DE COMBATE!", QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (node.MaxRank == 1)
        {
            this.Print(70, 25, "[!] PEDRA ANGULAR NV.95!", QudTheme.AccentGold, QudTheme.HeaderBg);
        }

        var lvlOk = sheet.Level >= node.RequiredLevel;
        var parentCount = node.GetEffectiveParentIds().Count();
        var connLabel = parentCount > 1 ? "Conexao (qualquer 1):" : "Caminho anterior:";
        this.Print(70, 27, $"Nivel necessario: {node.RequiredLevel} {(lvlOk ? "[OK]" : "[FALTA]")}", lvlOk ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);
        this.Print(70, 28, $"{connLabel} {(parentOk ? "[OK]" : "[BLOQ]")}", parentOk ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);

        var btnLabel = rank >= node.MaxRank
            ? "NIVEL MAXIMO ATINGIDO"
            : (rank == 0 ? "[ENTER] DESBLOQUEAR (1 PT)" : $"[ENTER] EVOLUIR -> {rank + 1}/{node.MaxRank}");
        AddButton(70, 30, btnLabel, canUpgrade ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
        {
            _network.EnqueueSend(new UnlockSkillNodeIntent(node.NodeId));
        }, isActive: canUpgrade, fixedWidth: 28, tooltip: "Gastar 1 Ponto de Habilidade para desbloquear ou evoluir");

        AddButton(70, 32, "[TAB] Trocar Arvore (1/2)", QudTheme.AccentCyan, () => _heroTreeTab = (_heroTreeTab + 1) % 2, fixedWidth: 28);
        AddButton(70, 34, "[ESC] Fechar Arvore", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 28);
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
            return hasCurrent && next is not null ? $"Forma: +{(int)(cur.Percent * 100)}%->+{(int)(next.Percent * 100)}%" : $"Forma +{((int)(cur.Percent * 100))}% ({cur.DurationTurns}t)";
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
        return "Efeito Especial";
    }
}
