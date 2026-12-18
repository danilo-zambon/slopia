using System.Text;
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
    private string? _selectedConstellationNodeId;
    private string? _hoveredConstellationNodeId;
    private bool _constellationSearchActive;
    private readonly StringBuilder _constellationSearchBuffer = new();
    private int _constellationFilterIndex;
    private bool _constellationDragging;
    private Point _constellationDragLastScreenPos;

    private static readonly (string Mode, string Label)[] ConstellationQuickFilters =
    [
        ("all", "Todos"),
        ("rarity", "Epica+"),
        ("innate", "Indiv."),
        ("bridges", "Pontes"),
        ("world", "Explor."),
        ("setup", "Prepar."),
        ("finisher", "Finaliz.")
    ];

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

    private SkillTreeNode? ResolveSelectedConstellationNode(CharacterSheetMessage sheet)
    {
        if (sheet.AvailableTreeNodes.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(_selectedConstellationNodeId))
        {
            var found = sheet.AvailableTreeNodes.FirstOrDefault(n =>
                n.NodeId.Equals(_selectedConstellationNodeId, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
                return found;
        }

        var center = sheet.AvailableTreeNodes.FirstOrDefault(n => n.Ring == 0) ?? sheet.AvailableTreeNodes[0];
        _selectedConstellationNodeId = center.NodeId;
        return center;
    }

    private bool HandleHeroSiegeTreeKeyboard(Keyboard keyboard, CharacterSheetMessage sheet)
    {
        if (_constellationSearchActive)
        {
            if (keyboard.IsKeyPressed(Keys.Escape))
            {
                _constellationSearchActive = false;
                _constellationSearchBuffer.Clear();
                SyncConstellationFilter();
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.Enter))
            {
                _constellationSearchActive = false;
                SyncConstellationFilter();
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.Back) && _constellationSearchBuffer.Length > 0)
            {
                _constellationSearchBuffer.Length--;
                SyncConstellationFilter();
                return true;
            }
            foreach (var key in keyboard.KeysPressed)
            {
                if (key.Character >= 32 && key.Character <= 126 && _constellationSearchBuffer.Length < 24)
                {
                    _constellationSearchBuffer.Append(key.Character);
                    SyncConstellationFilter();
                }
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.F))
        {
            _constellationSearchActive = true;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Tab))
        {
            _constellationFilterIndex = (_constellationFilterIndex + 1) % ConstellationQuickFilters.Length;
            SyncConstellationFilter();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.OemPlus) || keyboard.IsKeyPressed(Keys.Add))
        {
            _constellationRenderer.AdjustZoom(0.20f);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.OemMinus) || keyboard.IsKeyPressed(Keys.Subtract))
        {
            _constellationRenderer.AdjustZoom(-0.20f);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Home) || keyboard.IsKeyPressed(Keys.D0))
        {
            _constellationRenderer.Recenter();
            _constellationRenderer.ClearPlannedPath();
            var center = sheet.AvailableTreeNodes.FirstOrDefault(n => n.Ring == 0);
            if (center is not null)
                _selectedConstellationNodeId = center.NodeId;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.A))
        {
            StepConstellationSelection(sheet, -1, 0);
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.D))
        {
            StepConstellationSelection(sheet, 1, 0);
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
        {
            StepConstellationSelection(sheet, 0, -1);
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
        {
            StepConstellationSelection(sheet, 0, 1);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.N))
        {
            JumpToNextAvailableConstellationNode(sheet);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.R))
        {
            var cur = ResolveSelectedConstellationNode(sheet);
            if (cur is not null)
                _constellationRenderer.PlanPathToNode(sheet, cur.NodeId);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.X))
        {
            var selected = ResolveSelectedConstellationNode(sheet);
            if (selected is not null && selected.Skill.Kind == SkillKind.Active && GetNodeRank(sheet, selected.NodeId) > 0)
            {
                _network.EnqueueSend(new ToggleEquipSkillIntent(selected.Skill.Id));
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
        {
            var selected = ResolveSelectedConstellationNode(sheet);
            if (selected is not null)
            {
                _network.EnqueueSend(new UnlockSkillNodeIntent(selected.NodeId));
            }
            return true;
        }

        return false;
    }

    private void SyncConstellationFilter()
    {
        var mode = ConstellationQuickFilters[_constellationFilterIndex].Mode;
        _constellationRenderer.SetSearchAndFilter(_constellationSearchBuffer.ToString(), mode);
    }

    private void StepConstellationSelection(CharacterSheetMessage sheet, int dirX, int dirY)
    {
        var cur = ResolveSelectedConstellationNode(sheet);
        if (cur is null) return;

        SkillTreeNode? best = null;
        var bestScore = double.MaxValue;
        foreach (var cand in sheet.AvailableTreeNodes)
        {
            if (cand.NodeId.Equals(cur.NodeId, StringComparison.OrdinalIgnoreCase))
                continue;
            var dx = cand.PosX - cur.PosX;
            var dy = cand.PosY - cur.PosY;
            var dot = dx * dirX + dy * dirY;
            if (dot <= 0.02)
                continue;
            var perp = Math.Abs(dx * (-dirY) + dy * dirX);
            var score = dot + perp * 2.2;
            if (score < bestScore)
            {
                bestScore = score;
                best = cand;
            }
        }

        if (best is not null)
            _selectedConstellationNodeId = best.NodeId;
        else
            _constellationRenderer.PanByPixels(-dirX * 38f, -dirY * 38f);
    }

    private void JumpToNextAvailableConstellationNode(CharacterSheetMessage sheet)
    {
        var unlockable = sheet.AvailableTreeNodes
            .Where(n =>
            {
                var r = GetNodeRank(sheet, n.NodeId);
                return r < n.MaxRank && IsNodeParentSatisfied(sheet, n) && sheet.Level >= n.RequiredLevel;
            })
            .OrderBy(n => n.Ring)
            .ThenBy(n => n.RouteIndex)
            .ThenBy(n => n.NodeId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (unlockable.Count == 0)
            return;

        var curIdx = unlockable.FindIndex(n =>
            string.Equals(n.NodeId, _selectedConstellationNodeId, StringComparison.OrdinalIgnoreCase));
        var next = unlockable[(curIdx + 1) % unlockable.Count];
        _selectedConstellationNodeId = next.NodeId;
    }

    private void RenderHeroSiegeSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        var ox = OverlayOriginX; // 4 quando chat minimizado (padrão!) | 28 quando chat aberto
        var treeBoxW = _chatMinimized ? 76 : 58;
        var inspectorX = ox + treeBoxW;
        var inspectorW = ScreenWidth - inspectorX; // 48 colunas (wide!) | 42 colunas (chat aberto)
        var canvasBg = new Color(12, 15, 24);

        AsciiUiHelpers.DrawBox(this, ox, 0, treeBoxW, 36, "ARVORE DE HABILIDADES - CONSTELACAO UNIFICADA", QudTheme.BorderGold, canvasBg);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.SkillTree);

        // Linha 2: Individualidade + Pontos + Ativas + Respec
        var innate = sheet.Individuality;
        var innateName = innate is not null ? AsciiUiHelpers.Truncate(innate.Name, 22) : "Sem Individualidade";
        var stageTag = innate is not null ? $"D{innate.AwakeningStage}" : "D1";
        var maxDeck = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(sheet.ActiveBuildVows);
        var equippedCount = sheet.EquippedActiveSkillIds?.Count ?? 0;

        var innateTip = innate is not null
            ? $"{innate.Name} ({innate.Title})\nEstagio de Despertar: Nv.{innate.AwakeningStage}\nRecurso: {innate.ResourceName} (Max {innate.MaxStacks})\nCondicao: {innate.BindingConditionText}\nFenomenos: {string.Join(", ", innate.PhenomenonTags.Select(SkillMechanicsDescriber.FormatPhenomenon))}"
            : "Individualidade do personagem.";
        var nameColW = _chatMinimized ? 31 : 22;
        AddRowHotspot(ox + 2, 2, nameColW, () =>
        {
            var center = sheet.AvailableTreeNodes.FirstOrDefault(n => n.Ring == 0);
            if (center is not null) _selectedConstellationNodeId = center.NodeId;
        }, innateTip);
        this.Print(ox + 2, 2, AsciiUiHelpers.Truncate($"*{innateName} [{stageTag}]", nameColW).PadRight(nameColW), QudTheme.AccentMagenta, QudTheme.HeaderBg);

        var ptsCol = sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted;
        this.Print(ox + 3 + nameColW, 2, $"Pts:{sheet.UnspentSkillPoints,2} Ativas:{equippedCount,2}/{maxDeck,-2}", ptsCol, QudTheme.HeaderBg);

        var respecCost = Math.Max(50, sheet.NextRespecGoldCost);
        AddButton(ox + treeBoxW - 17, 2, $"Respec {respecCost}g", sheet.Gold >= respecCost ? QudTheme.AccentAmber : QudTheme.TextDim, () =>
        {
            _network.EnqueueSend(new RespecSkillTreeIntent(string.Empty));
        }, fixedWidth: 15, tooltip: $"Reiniciar 100% dos pontos da Arvore e limpar Votos Vinculativos (custa {respecCost}g na vila).");

        // Linha 3: Filtro [F] + Votos Vinculativos (até 2 ativos)
        var curFilterLabel = ConstellationQuickFilters[_constellationFilterIndex].Label;
        AddButton(ox + 2, 3, $"[F]{curFilterLabel}", _constellationFilterIndex > 0 || _constellationSearchBuffer.Length > 0 ? QudTheme.AccentGold : QudTheme.AccentCyan, () =>
        {
            _constellationFilterIndex = (_constellationFilterIndex + 1) % ConstellationQuickFilters.Length;
            SyncConstellationFilter();
        }, isActive: _constellationFilterIndex > 0, fixedWidth: 12, tooltip: "Alternar filtro rapido [TAB] ou buscar por palavra-chave [F]");

        var activeVows = sheet.ActiveBuildVows ?? [];
        var vowX = ox + 15;
        var vowDefs = BuildBindingVowCatalog.All;
        var maxVowsShown = _chatMinimized ? 4 : 3;
        for (var v = 0; v < Math.Min(maxVowsShown, vowDefs.Count); v++)
        {
            var def = vowDefs[v];
            var isVowOn = activeVows.Contains(def.Id);
            var shortLbl = def.Id switch
            {
                BuildBindingVowId.DeckFiveOverclock => "V1:Deck5",
                BuildBindingVowId.NoDirectSelfHealPower => "V2:S/Cur",
                BuildBindingVowId.TurnOneRevealMastery => "V3:Revel",
                BuildBindingVowId.DualClassFocus => "V4:Dupla",
                _ => $"V{v + 1}"
            };
            var capturedVowId = def.Id;
            var capturedEnable = !isVowOn;
            var vowTip = $"{def.Name} ({(isVowOn ? "ATIVO" : "INATIVO")})\nRestricao: {def.RestrictionSummary}\nBonus: {def.RewardSummary}\n(Ate 2 votos ativos simultaneos; trocavel no Respec)";
            AddButton(vowX, 3, shortLbl, isVowOn ? QudTheme.AccentCrimson : QudTheme.TextMuted, () =>
            {
                _network.EnqueueSend(new ToggleBindingVowIntent(capturedVowId, capturedEnable));
            }, isActive: isVowOn, fixedWidth: 10, tooltip: vowTip);
            vowX += 11;
        }
        this.Print(ox + treeBoxW - 7, 3, $"V:{activeVows.Count}/2", activeVows.Count > 0 ? QudTheme.AccentCrimson : QudTheme.TextDim, canvasBg);

        // GPU Canvas da Constelação (expande para 74×29 quando chat minimizado!)
        _constellationSurface.IsVisible = !_chatMinimized;
        _constellationSurfaceWide.IsVisible = _chatMinimized;

        // Linha 33: Controles de Zoom/Centro/Planejamento
        AddButton(ox + 2, 33, "-", QudTheme.AccentCyan, () => _constellationRenderer.AdjustZoom(-0.20f), fixedWidth: 3, tooltip: "Afastar zoom [-]");
        AddButton(ox + 6, 33, "+", QudTheme.AccentCyan, () => _constellationRenderer.AdjustZoom(0.20f), fixedWidth: 3, tooltip: "Aproximar zoom [+]");
        AddButton(ox + 10, 33, "[Home]Centro", QudTheme.AccentGold, () =>
        {
            _constellationRenderer.Recenter();
            var center = sheet.AvailableTreeNodes.FirstOrDefault(n => n.Ring == 0);
            if (center is not null) _selectedConstellationNodeId = center.NodeId;
        }, fixedWidth: 13, tooltip: "Centralizar na Individualidade (Anel 0) [Home]");
        AddButton(ox + 24, 33, "[N]Prox.Livre", QudTheme.AccentEmerald, () => JumpToNextAvailableConstellationNode(sheet), fixedWidth: 14, tooltip: "Saltar para a proxima habilidade desbloqueavel [N]");
        AddButton(ox + 39, 33, "Busca", _constellationSearchActive ? QudTheme.AccentGold : QudTheme.AccentCyan, () => _constellationSearchActive = !_constellationSearchActive, isActive: _constellationSearchActive, fixedWidth: 7, tooltip: "Buscar habilidade por nome ou efeito [F]");
        this.Print(ox + 47, 33, $"Zoom:{(int)MathF.Round(_constellationRenderer.Zoom * 100),3}%", QudTheme.TextMuted, canvasBg);

        // Linha 34: Campo de busca ativo OU legenda limpa
        var footerW = treeBoxW - 4;
        if (_constellationSearchActive || _constellationSearchBuffer.Length > 0)
        {
            var cursor = _constellationSearchActive ? "_" : "";
            this.Print(ox + 2, 34, AsciiUiHelpers.Truncate($"Buscar [F]: {_constellationSearchBuffer}{cursor}  (ENTER confirma | ESC limpa)", footerW).PadRight(footerW), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else
        {
            this.Print(ox + 2, 34, AsciiUiHelpers.Truncate("Botao Meio/Esq+Arrastar:Mover | Roda:Zoom | Dir:Rota | Verde:Livre | Diamante:Ponte", footerW), QudTheme.TextDim, canvasBg);
        }

        RenderConstellationInspector(sheet, inspectorX, inspectorW);
    }

    private void RenderConstellationInspector(CharacterSheetMessage sheet, int ix, int iw)
    {
        var cx = ix + 2;
        var cw = iw - 4; // 44 colunas em wide (muito mais legível e organizado!)
        AsciiUiHelpers.DrawBox(this, ix, 0, iw, 36, "DETALHES DA HABILIDADE", QudTheme.BorderGold, QudTheme.PanelBg);

        var node = ResolveSelectedConstellationNode(sheet);
        if (node is null)
        {
            _skillPreviewSurface.IsVisible = false;
            _previewSkillBlueprint = null;
            this.Print(cx, 3, "Clique em um medalhao para inspecionar.", QudTheme.TextDim, QudTheme.PanelBg);
            return;
        }

        // Posiciona o Mini-Preview Animado 64x64 no canto superior direito do painel inspetor
        _skillPreviewSurface.Position = new Point(FontSize.X * (ix + iw - 10), FontSize.Y * 2);
        _previewSkillBlueprint = node.Skill.Visual;
        _skillPreviewSurface.IsVisible = true;

        var rank = GetNodeRank(sheet, node.NodeId);
        var pointCost = Math.Max(1, node.PointCost);
        var parentOk = IsNodeParentSatisfied(sheet, node);
        var lvlOk = sheet.Level >= node.RequiredLevel;
        var canUpgrade = rank < node.MaxRank && parentOk && lvlOk && sheet.UnspentSkillPoints >= pointCost;
        var rarityCol = GetSkillRarityColor(node.Rarity);
        var rarityText = PtBrLabels.FormatSkillRarity(node.Rarity).ToUpperInvariant();
        var isEquipped = node.Skill.Kind == SkillKind.Active && IsSkillEquipped(sheet, node.Skill.Id);
        var maxDeck = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(sheet.ActiveBuildVows);
        var eqCount = sheet.EquippedActiveSkillIds?.Count ?? 0;
        var treeResource = GetTreeResourceName(sheet, node.TreeSlot);

        var currentScaled = SkillRankScaler.ScaleForRank(node.Skill, Math.Max(1, rank));
        var nextScaled = rank < node.MaxRank ? SkillRankScaler.ScaleForRank(node.Skill, rank + 1) : null;
        var fullDetailTip = SkillMechanicsDescriber.BuildFullSkillTooltip(
            currentScaled,
            treeResource,
            node.Rarity,
            rank,
            node.MaxRank,
            node.RequiredLevel,
            nextScaled);

        if (IsMouseInRect(cx, 2, cw, 24))
            _hoverInfoText = fullDetailTip;

        // Cabeçalho à esquerda do Preview 64x64 (largura cw - 10)
        var headW = Math.Max(18, cw - 10);
        var y = 2;
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, y, headW, 2, node.Skill.Name, rarityCol, QudTheme.PanelBg));
        var rolePt = SkillMechanicsDescriber.FormatComboRole(node.ComboRole);
        this.Print(cx, Math.Min(4, y), AsciiUiHelpers.Truncate($"[{rarityText}] {rolePt}", headW), QudTheme.AccentCyan, QudTheme.PanelBg);

        var statusTag = rank >= node.MaxRank ? "MAXIMO" : (rank > 0 ? $"DESBLOQ. {rank}/{node.MaxRank}" : (canUpgrade ? "DISPONIVEL!" : "BLOQUEADA"));
        var statusCol = rank > 0 ? QudTheme.AccentEmerald : (canUpgrade ? QudTheme.AccentGold : QudTheme.AccentCrimson);
        this.Print(cx, 5, AsciiUiHelpers.Truncate($"{statusTag} | Custo:{pointCost}pt | Nv.{node.RequiredLevel}", headW), statusCol, QudTheme.PanelBg);

        // Linha 6: Tipo / Custo de Mana / Alvo / Elemento
        var kindLabel = node.Skill.Kind == SkillKind.Passive
            ? "PASSIVA (sempre ativa)"
            : $"ATIVA | {node.Skill.MpCost} Mana | {PtBrLabels.FormatTarget(node.Skill.Target)}";
        var elemPt = PtBrLabels.FormatElement(node.Skill.Element);
        this.Print(cx, 6, AsciiUiHelpers.Truncate($"{kindLabel} | {elemPt}", cw), QudTheme.TextMuted, QudTheme.PanelBg);

        // Linha 7: Destaque de Rota / Exploração / Ponte / Planejador (100% em PT-BR!)
        if (_constellationRenderer.PlannedPath is { } plan)
        {
            this.Print(cx, 7, AsciiUiHelpers.Truncate($"ROTA PLANEJADA: {plan.TotalPointCost} pts | Req Nv.{plan.MaxRequiredLevel} | {plan.CombosActivated} combo(s)", cw), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (node.IsWorldGameplayNode)
        {
            var worldOp = node.Skill.Effects.FirstOrDefault(e => e.Op == EffectOp.OverworldSkillMod);
            var worldPt = worldOp is not null ? SkillMechanicsDescriber.FormatWorldMod(worldOp.WorldModKind, worldOp.WorldModValue) : "Bonus de Exploracao no Mapa";
            this.Print(cx, 7, AsciiUiHelpers.Truncate($"[EXPLORACAO] {worldPt}", cw), QudTheme.AccentCyan, QudTheme.HeaderBg);
        }
        else if (node.IsAdaptiveApex)
        {
            this.Print(cx, 7, AsciiUiHelpers.Truncate("[APICE DE FUSAO ADAPTATIVO - SINTONIZADO]", cw), QudTheme.AccentMagenta, QudTheme.HeaderBg);
        }
        else
        {
            this.Print(cx, 7, AsciiUiHelpers.Truncate($"Rota: {node.BranchName} (Anel {node.Ring})", cw), QudTheme.TextMuted, QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, cx, 8, cw);

        // Seção 1: Descrição clara em PT-BR (sanitizada contra termos técnicos de saves antigos!)
        var dy = 9;
        var cleanDesc = SkillMechanicsDescriber.SanitizeLegacyEnglishTerms(node.Skill.Description);
        dy += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, dy, cw, 3, cleanDesc, QudTheme.TextPrimary, QudTheme.PanelBg));

        if (node.ComboWithNodeIds is { Count: > 0 } && dy <= 13)
        {
            this.Print(cx, dy++, $"Sinergia de Combo: conecta com {node.ComboWithNodeIds.Count} habilidade(s) da arvore.", QudTheme.AccentGold, QudTheme.PanelBg);
        }

        // Seção 2: TODOS os efeitos detalhados em Português
        var mechanics = SkillMechanicsDescriber.GetMechanicExplanations(currentScaled, treeResource);
        var effectsLimitY = mechanics.Count > 0 ? 19 : 25;
        if (dy <= effectsLimitY)
        {
            this.Print(cx, dy++, rank == 0 ? "EFEITOS (NIVEL 1):" : $"EFEITOS (NV.{rank} -> {(nextScaled is not null ? rank + 1 : rank)}):", QudTheme.AccentGold, QudTheme.PanelBg);
            for (var i = 0; i < currentScaled.Effects.Count && dy <= effectsLimitY; i++)
            {
                var curOp = currentScaled.Effects[i];
                var nxtOp = (nextScaled is not null && i < nextScaled.Effects.Count) ? nextScaled.Effects[i] : null;
                var summary = "- " + SkillMechanicsDescriber.FormatEffectLine(curOp, treeResource, nxtOp, rank > 0);
                dy += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, dy, cw, Math.Max(1, effectsLimitY + 1 - dy), summary, QudTheme.AccentCyan, QudTheme.PanelBg));
            }
        }

        // Seção 3: COMO FUNCIONA (explicação completa de CADA mecânica, condição e mutador!)
        if (mechanics.Count > 0 && dy <= 25)
        {
            if (dy < 24)
                this.Print(cx, dy++, "COMO FUNCIONA:", QudTheme.AccentEmerald, QudTheme.PanelBg);
            for (var i = 0; i < mechanics.Count && dy <= 25; i++)
            {
                dy += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, cx, dy, cw, Math.Max(1, 26 - dy), "* " + mechanics[i], QudTheme.TextMuted, QudTheme.PanelBg));
            }
        }

        // Requisitos claros
        AsciiUiHelpers.DrawDivider(this, cx, 26, cw);
        var reqLine = $"Req: Nivel {node.RequiredLevel} {(lvlOk ? "[OK]" : "[FALTA]")} | {pointCost} pt(s) | Conexao {(parentOk ? "[OK]" : "[BLOQ]")}";
        this.Print(cx, 27, AsciiUiHelpers.Truncate(reqLine, cw), (lvlOk && parentOk) ? QudTheme.AccentEmerald : QudTheme.AccentCrimson, QudTheme.PanelBg);

        // Botões organizados no rodapé do painel
        var btnLabel = rank >= node.MaxRank
            ? "NIVEL MAXIMO ATINGIDO"
            : (rank == 0 ? $"[ENTER] DESBLOQUEAR ({pointCost} PT)" : $"[ENTER] EVOLUIR ({pointCost} PT)");
        AddButton(cx, 29, btnLabel, canUpgrade ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
        {
            _network.EnqueueSend(new UnlockSkillNodeIntent(node.NodeId));
        }, isActive: canUpgrade, fixedWidth: cw, tooltip: $"Gastar {pointCost} ponto(s) para desbloquear ou evoluir (ou clique duplo no medalhao!)");

        if (node.Skill.Kind == SkillKind.Active && rank > 0)
        {
            var eqBtnLabel = isEquipped
                ? $"[X] DESEQUIPAR ATIVA ({eqCount}/{maxDeck})"
                : $"[X] EQUIPAR NA BARRA ({eqCount}/{maxDeck})";
            var canEquip = isEquipped || eqCount < maxDeck;
            AddButton(cx, 31, eqBtnLabel, isEquipped ? QudTheme.AccentAmber : (canEquip ? QudTheme.AccentGold : QudTheme.AccentCrimson), () =>
            {
                _network.EnqueueSend(new ToggleEquipSkillIntent(node.Skill.Id));
            }, isActive: isEquipped, fixedWidth: cw, tooltip: $"Equipar ou remover da barra de combate (maximo {maxDeck})");
        }
        else if (node.Skill.Kind == SkillKind.Passive && rank > 0)
        {
            this.Print(cx, 31, "Habilidade Passiva: sempre ativa automaticamente!".PadRight(cw)[..cw], QudTheme.AccentEmerald, QudTheme.HeaderBg);
        }

        var halfBtn = (cw - 2) / 2;
        AddButton(cx, 33, "[R] Planejar Rota", QudTheme.AccentGold, () =>
        {
            _constellationRenderer.PlanPathToNode(sheet, node.NodeId);
        }, fixedWidth: halfBtn, tooltip: "Traca o caminho de menor custo ate esta habilidade (ou clique direito!)");
        AddButton(cx + halfBtn + 2, 33, "[ESC] Voltar", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: cw - halfBtn - 2);
    }

    private string GetTreeResourceName(CharacterSheetMessage sheet, int treeSlot)
    {
        var classId = treeSlot == 0 ? sheet.BirthClassId : sheet.SpecializedClassId;
        return GetClassResourceName(classId);
    }
}
