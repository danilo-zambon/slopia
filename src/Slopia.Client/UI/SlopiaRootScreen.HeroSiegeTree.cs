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
    private int _heroTreeBranch;    // 0..4 (5 caminhos)
    private int _heroTreeRow;       // 0..19 (20 patamares)
    private int _heroTreeScrollRow; // primeira linha visível (mostra 4 patamares por vez = 20 cards na tela)

    // Paleta temática estilo Hero Siege para os 5 caminhos da árvore
    private static readonly Color[] HeroBranchColors =
    [
        new(196, 114, 244), // 0: Dominio JJK (Roxo Amaldiçoado)
        new(236, 94, 98),   // 1: Supremo/Tibia (Carmesim Nazarick)
        new(244, 178, 74),  // 2: Ninja/Pokemon (Âmbar Relâmpago)
        new(86, 224, 186),  // 3: Predador Slime (Ciano Rimuru)
        new(112, 178, 252)  // 4: PoE Keystones (Azul Safira ARPG)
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

    private static SkillTreeNode? FindHeroTreeNode(CharacterSheetMessage sheet, int treeSlot, int branch, int row) =>
        sheet.AvailableTreeNodes.FirstOrDefault(n =>
            n.TreeSlot == treeSlot && n.BranchIndex == branch && n.RowIndex == row);

    private void RenderHeroSiegeSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        // Painel principal esquerdo (Hero Siege Visual Tree Grid: 68×36)
        AsciiUiHelpers.DrawBox(this, 0, 0, 68, 36, "ARVORE DE HABILIDADES HERO SIEGE (200 NOS | 5 CAMINHOS)", QudTheme.BorderGold, new Color(11, 16, 24));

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

        // Renderiza 4 linhas (patamares) visíveis × 5 caminhos = 20 cards estilo Hero Siege com conectores!
        const int visibleRows = 4;
        EnsureHeroTreeScrollVisible();

        for (var vr = 0; vr < visibleRows; vr++)
        {
            var rowIdx = _heroTreeScrollRow + vr;
            var cardY = 6 + (vr * 7); // Cada card ocupa 5 linhas + 2 linhas de conector vertical!

            for (var b = 0; b < MassiveSkillTreeBuilder.BranchesPerTree; b++)
            {
                var node = FindHeroTreeNode(sheet, _heroTreeTab, b, rowIdx);
                if (node is null) continue;

                var cardX = 2 + (b * 13);
                var rank = GetNodeRank(sheet, node.NodeId);
                var parentOk = string.IsNullOrWhiteSpace(node.ParentNodeId) || GetNodeRank(sheet, node.ParentNodeId) > 0;
                var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
                var isMax = rank >= node.MaxRank;
                var isSelected = b == _heroTreeBranch && rowIdx == _heroTreeRow;

                var capturedB = b;
                var capturedR = rowIdx;
                var capturedNodeId = node.NodeId;

                var hovered = IsMouseInRect(cardX, cardY, 12, 5);
                _hotspots.Add(new UiHotspot(cardX, cardY, 12, 5, () =>
                {
                    if (_heroTreeBranch == capturedB && _heroTreeRow == capturedR)
                    {
                        // Segundo clique no mesmo card já selecionado faz upgrade direto!
                        _network.EnqueueSend(new UnlockSkillNodeIntent(capturedNodeId));
                    }
                    else
                    {
                        _heroTreeBranch = capturedB;
                        _heroTreeRow = capturedR;
                    }
                }, $"{node.Skill.Name} [{rank}/{node.MaxRank}] ({node.InspirationTag})"));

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

                // Desenha o Card estilo Hero Siege (12×5)
                DrawHeroSiegeCard(cardX, cardY, node, rank, borderFg, cardBg, HeroBranchColors[b], isSelected);

                // Conector vertical brilhante ligando ao próximo patamar (exceto última linha)
                if (vr < visibleRows - 1 && rowIdx < MassiveSkillTreeBuilder.RowsPerTree - 1)
                {
                    var pipeCol = rank > 0 ? QudTheme.AccentGold : (canUpgrade ? HeroBranchColors[b] : QudTheme.TextDim);
                    this.SetGlyph(cardX + 5, cardY + 5, 186, pipeCol, new Color(11, 16, 24)); // ║
                    this.SetGlyph(cardX + 5, cardY + 6, 'v', pipeCol, new Color(11, 16, 24));
                }
            }
        }

        // Barra de rolagem vertical + botões clicáveis [▲] [▼]
        AddButton(2, 34, "^ Subir", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(-2));
        AddButton(13, 34, "v Descer", QudTheme.AccentCyan, () => ScrollHeroSiegeTree(2));
        this.Print(26, 34, $"Patamares {_heroTreeScrollRow + 1}-{_heroTreeScrollRow + visibleRows} / 20  (Roda Mouse ou Setas)", QudTheme.TextMuted, new Color(11, 16, 24));

        // Indicador visual de scrollbar na coluna x = 66
        var trackH = 26;
        var thumbPos = (int)Math.Round((_heroTreeScrollRow / (double)(MassiveSkillTreeBuilder.RowsPerTree - visibleRows)) * (trackH - 3));
        for (var sy = 0; sy < trackH; sy++)
        {
            var isThumb = sy >= thumbPos && sy < thumbPos + 3;
            this.SetGlyph(66, 6 + sy, isThumb ? AsciiUiHelpers.GlyphBlockFull : AsciiUiHelpers.GlyphBlockLight,
                isThumb ? QudTheme.AccentGold : QudTheme.BorderTeal, QudTheme.VoidBg);
        }

        // ===== PAINEL DIREITO DE INSPEÇÃO HERO SIEGE (32×36) =====
        RenderHeroSiegeInspector(sheet);
    }

    private void DrawHeroSiegeCard(int x, int y, SkillTreeNode node, int rank, Color borderFg, Color bg, Color branchCol, bool isSelected)
    {
        var topL = isSelected ? 201 : 218; // ╔ ou ┌
        var topR = isSelected ? 187 : 191; // ╗ ou ┐
        var botL = isSelected ? 200 : 192; // ╚ ou └
        var botR = isSelected ? 188 : 217; // ╝ ou ┘
        var hor = isSelected ? 205 : 196;  // ═ ou ─
        var ver = isSelected ? 186 : 179;  // ║ ou │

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

        // Linha 1: Ícone + Nível mínimo (ou KEYSTONE)
        var icon = AsciiUiHelpers.ToSafeAscii(node.IconSymbol);
        var kindBadge = node.Skill.Kind == SkillKind.Passive ? "PAS" : "ATV";
        var lvlText = node.MaxRank == 1 ? "KEYST" : $"Lv.{node.RequiredLevel,2}";
        this.Print(x + 1, y + 1, $"{(icon.Length > 0 ? icon[0] : '*')} {lvlText} {kindBadge[0]}", rank > 0 ? QudTheme.AccentGold : branchCol, bg);

        // Linha 2: Nome curto da skill
        this.Print(x + 1, y + 2, AsciiUiHelpers.Truncate(node.Skill.Name, 10), rank > 0 ? Color.White : QudTheme.TextPrimary, bg);

        // Linha 3: Barra/Badge de Nível de Upgrade ([2/5] ou [MAX!])
        var rankText = rank >= node.MaxRank ? "  [MAX!]  " : $"  [{rank}/{node.MaxRank}]   ";
        var rankFg = rank >= node.MaxRank ? QudTheme.AccentGold : (rank > 0 ? QudTheme.AccentEmerald : QudTheme.TextMuted);
        this.Print(x + 1, y + 3, rankText, rankFg, bg);
    }

    private void RenderHeroSiegeInspector(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 68, 0, 32, 36, "DETALHES DA SKILL", QudTheme.BorderBright, QudTheme.PanelBg);

        var totalNodes = sheet.AvailableTreeNodes.Count;
        var totalRanksSpent = sheet.SkillNodeRanks?.Values.Sum() ?? sheet.UnlockedNodeIds.Count;
        this.Print(70, 2, $"Arvore: {totalNodes} nos | Gastos: {totalRanksSpent}", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(70, 3, $"Seu Nivel: {sheet.Level} | Pts: {sheet.UnspentSkillPoints}", sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextPrimary, QudTheme.PanelBg);
        AsciiUiHelpers.DrawDivider(this, 70, 4, 28);

        var node = FindHeroTreeNode(sheet, _heroTreeTab, _heroTreeBranch, _heroTreeRow);
        if (node is null)
        {
            this.Print(70, 6, "Selecione um no na arvore.", QudTheme.TextDim, QudTheme.PanelBg);
            return;
        }

        var rank = GetNodeRank(sheet, node.NodeId);
        var parentOk = string.IsNullOrWhiteSpace(node.ParentNodeId) || GetNodeRank(sheet, node.ParentNodeId) > 0;
        var canUpgrade = rank < node.MaxRank && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;
        var branchCol = HeroBranchColors[Math.Clamp(node.BranchIndex, 0, HeroBranchColors.Length - 1)];

        this.Print(70, 5, AsciiUiHelpers.Truncate(node.Skill.Name, 28), QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(70, 6, AsciiUiHelpers.Truncate($"[{node.InspirationTag}] {node.BranchName}", 28), branchCol, QudTheme.PanelBg);
        this.Print(70, 7, $"{(node.Skill.Kind == SkillKind.Passive ? "PASSIVA" : $"ATIVA (MP:{node.Skill.MpCost})")} | {node.Skill.Element}", QudTheme.AccentCyan, QudTheme.PanelBg);

        // Barra visual de Rank de Upgrade (Hero Siege!)
        this.Print(70, 9, $"NIVEL DE UPGRADE: {rank} / {node.MaxRank}", rank >= node.MaxRank ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 70, 10, 26, rank, node.MaxRank, rank >= node.MaxRank ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.VoidBg);

        // Quebra descrição em 4 linhas limpas
        var desc = AsciiUiHelpers.ToSafeAscii(node.Skill.Description);
        var dy = 12;
        for (var off = 0; off < desc.Length && dy <= 16; off += 28)
        {
            this.Print(70, dy++, desc.Substring(off, Math.Min(28, desc.Length - off)), QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, 70, 17, 28);

        // Preview de Escalonamento (Rank Atual vs Próximo Rank!)
        var currentScaled = SkillRankScaler.ScaleForRank(node.Skill, Math.Max(1, rank));
        var nextScaled = rank < node.MaxRank ? SkillRankScaler.ScaleForRank(node.Skill, rank + 1) : null;

        this.Print(70, 18, rank == 0 ? "EFEITOS NO RANK 1:" : $"RANK {rank} -> {(nextScaled is not null ? $"RANK {rank + 1}" : "MAXIMO")}:", QudTheme.AccentGold, QudTheme.PanelBg);
        var ey = 19;
        for (var i = 0; i < Math.Min(3, currentScaled.Effects.Count) && ey <= 24; i++)
        {
            var curOp = currentScaled.Effects[i];
            var nxtOp = (nextScaled is not null && i < nextScaled.Effects.Count) ? nextScaled.Effects[i] : null;
            var summary = FormatEffectUpgradeLine(curOp, nxtOp, rank > 0);
            this.Print(70, ey++, AsciiUiHelpers.Truncate(summary, 28), QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        // Destaque especial para habilidades únicas (Slime StealSkill, Keystone, etc.)
        if (node.Skill.Effects.Any(e => e.Op == EffectOp.StealSkill))
        {
            this.Print(70, 25, "[!] ROUBA SKILL DO MONSTRO!", QudTheme.AccentEmerald, QudTheme.HeaderBg);
        }
        else if (node.MaxRank == 1)
        {
            this.Print(70, 25, "[!] KEYSTONE SUPREMA LV.95!", QudTheme.AccentGold, QudTheme.HeaderBg);
        }

        // Requisitos claros
        var lvlOk = sheet.Level >= node.RequiredLevel;
        this.Print(70, 27, $"Req Nivel: {node.RequiredLevel} {(lvlOk ? "[OK]" : "[FALTA]")}", lvlOk ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);
        this.Print(70, 28, $"Caminho anterior: {(parentOk ? "[OK]" : "[BLOQ]")}", parentOk ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);

        // Botões de ação Hero Siege clicáveis!
        var btnLabel = rank >= node.MaxRank
            ? "NIVEL MAXIMO ATINGIDO"
            : (rank == 0 ? "[ENTER] DESBLOQUEAR (1 PT)" : $"[ENTER] UPGRADE -> {rank + 1}/{node.MaxRank}");
        AddButton(70, 30, btnLabel, canUpgrade ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
        {
            _network.EnqueueSend(new UnlockSkillNodeIntent(node.NodeId));
        }, isActive: canUpgrade, fixedWidth: 28, tooltip: "Gastar 1 Ponto de Skill para desbloquear/evoluir");

        AddButton(70, 32, "[TAB] Trocar Arvore (1/2)", QudTheme.AccentCyan, () => _heroTreeTab = (_heroTreeTab + 1) % 2, fixedWidth: 28);
        AddButton(70, 34, "[ESC] Fechar Arvore", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 28);
    }

    private static string FormatEffectUpgradeLine(EffectOperation cur, EffectOperation? next, bool hasCurrent)
    {
        if (cur.Op == EffectOp.Damage)
            return hasCurrent && next is not null ? $"Dano: {cur.Multiplier:F2}x -> {next.Multiplier:F2}x" : $"Dano {cur.ScalingStat}: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Heal)
            return hasCurrent && next is not null ? $"Cura: {cur.Multiplier:F2}x -> {next.Multiplier:F2}x" : $"Cura: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.Shield)
            return hasCurrent && next is not null ? $"Escudo: {cur.Multiplier:F2}x -> {next.Multiplier:F2}x" : $"Escudo: {cur.Multiplier:F2}x";
        if (cur.Op == EffectOp.StealSkill)
            return hasCurrent && next is not null ? $"Roubar Skill: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"Roubar Skill: {(int)(cur.Chance * 100)}%";
        if (cur.Op == EffectOp.Lifesteal)
            return hasCurrent && next is not null ? $"Dreno: {(int)(cur.Percent * 100)}% -> {(int)(next.Percent * 100)}%" : $"Lifesteal: {(int)(cur.Percent * 100)}%";
        if (cur.Op == EffectOp.AtbShift)
            return hasCurrent && next is not null ? $"BTA: {cur.Delta:+#;-#} -> {next.Delta:+#;-#}" : $"BTA Shift: {cur.Delta:+#;-#}";
        if (cur.Op == EffectOp.ApplyStatus)
            return hasCurrent && next is not null ? $"{cur.Status}: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"Status: {cur.Status} ({(int)(cur.Chance * 100)}%)";
        if (cur.Op == EffectOp.PassiveTrigger)
            return hasCurrent && next is not null ? $"{cur.TriggerEvent}: {(int)(cur.Chance * 100)}%->{(int)(next.Chance * 100)}%" : $"Passiva {cur.TriggerEvent} ({(int)(cur.Chance * 100)}%)";
        if (cur.Op == EffectOp.StatMod)
            return hasCurrent && next is not null ? $"{cur.ScalingStat}: +{(int)(cur.Percent * 100)}%->+{(int)(next.Percent * 100)}%" : $"Buff {cur.ScalingStat}: +{(int)(cur.Percent * 100)}%";
        if (cur.Op == EffectOp.Dispel)
            return $"Dissipar {cur.Count} {cur.DispelKind}";
        if (cur.Op == EffectOp.RestoreMp)
            return hasCurrent && next is not null ? $"MP: +{cur.Amount} -> +{next.Amount}" : $"Restaura +{cur.Amount} MP";
        return cur.Op.ToString();
    }
}
