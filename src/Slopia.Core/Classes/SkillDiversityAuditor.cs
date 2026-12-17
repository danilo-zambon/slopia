using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

public sealed record DiversityAuditReport(
    bool Passed,
    int TotalNodes,
    int UniqueNameCount,
    int UniqueSignatureCount,
    int WorldGameplayNodesCount,
    int BridgeNodesCount,
    int AnomalyCount,
    Dictionary<SkillRarity, int> RarityCounts,
    List<string> Violations);

/// <summary>
/// Pilar 6 de Verificação (v6.0): Auditoria Estrutural de Diversidade, Monotonicidade de Nível,
/// Cotas das 7 Raridades, Combos Intra-Rota/Pontes e Presença de Nós de Gameplay Fora de Combate.
/// </summary>
public static class SkillDiversityAuditor
{
    public static string ComputeStructuralSignature(SkillDefinition skill, ComboRole role, int ring)
    {
        var opParts = new List<string>(skill.Effects.Count);
        foreach (var e in skill.Effects)
        {
            var sub = e.TriggeredEffects is { Count: > 0 }
                ? string.Join("+", e.TriggeredEffects.Select(t => $"{t.Op}:{t.Status}:{t.WorldModKind}").OrderBy(x => x, StringComparer.Ordinal))
                : string.Empty;
            opParts.Add($"{e.Op}|{e.Element}|{e.Status}|{e.Condition}|{e.Mutator}|{e.WorldModKind}|{e.KeystoneRule}|{e.ClassResourceAction}|{e.ConvertKind}|{e.Phenomenon}|{sub}");
        }
        opParts.Sort(StringComparer.Ordinal);
        return $"{skill.Kind}::{skill.Target}::{role}::R{ring}::{string.Join(";", opParts)}";
    }

    public static string ComputeCompactFingerprint(SkillDefinition skill)
    {
        var ops = string.Join("+", skill.Effects.Select(e =>
            e.Op == EffectOp.PassiveTrigger && e.TriggeredEffects is { Count: > 0 }
                ? $"PT({e.TriggerEvent}:{string.Join(",", e.TriggeredEffects.Select(t => t.Op))})"
                : $"{e.Op}({e.Condition}/{e.Mutator}/{e.WorldModKind}/{e.KeystoneRule})"));
        return $"{skill.Kind}|{skill.Target}|{skill.Element}|{ops}";
    }

    public static DiversityAuditReport AuditUnifiedTree(IReadOnlyList<SkillTreeNode> nodes)
    {
        var violations = new List<string>();
        var byId = new Dictionary<string, SkillTreeNode>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var globalSigs = new HashSet<string>(StringComparer.Ordinal);
        var perRouteSigs = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var rarityCounts = Enum.GetValues<SkillRarity>().ToDictionary(r => r, _ => 0);

        var worldCount = 0;
        var bridgeCount = 0;

        foreach (var node in nodes)
        {
            if (!byId.TryAdd(node.NodeId, node))
                violations.Add($"NodeId duplicado: {node.NodeId}");

            if (!names.Add(node.Skill.Name))
                violations.Add($"Nome de habilidade duplicado: {node.Skill.Name}");

            var sig = string.IsNullOrWhiteSpace(node.StructuralSignature)
                ? ComputeStructuralSignature(node.Skill, node.ComboRole, node.Ring)
                : node.StructuralSignature;
            globalSigs.Add(sig);

            if (!perRouteSigs.TryGetValue(node.RouteId, out var rSet))
            {
                rSet = new HashSet<string>(StringComparer.Ordinal);
                perRouteSigs[node.RouteId] = rSet;
            }
            if (!rSet.Add(sig))
                violations.Add($"Assinatura estrutural duplicada na rota {node.RouteId}: {node.NodeId} ({node.Skill.Name})");

            rarityCounts[node.Rarity] = rarityCounts.GetValueOrDefault(node.Rarity) + 1;
            if (node.IsWorldGameplayNode) worldCount++;
            if (node.IsBridgeNode) bridgeCount++;

            // Validação de custo 0/1/2 pontos
            if (node.Ring == 0 && node.PointCost != 0)
                violations.Add($"Nó central {node.NodeId} deve custar 0 pontos.");
            if (node.Ring > 0 && node.PointCost is not (1 or 2))
                violations.Add($"Nó {node.NodeId} possui PointCost inválido: {node.PointCost}.");
        }

        // Validação de monotonicidade de nível por distância do centro (Anel 0 -> Anel 6)
        foreach (var node in nodes)
        {
            if (node.Ring == 0) continue;
            var parents = node.GetEffectiveParentIds().ToList();
            if (parents.Count == 0)
            {
                violations.Add($"Nó {node.NodeId} (Anel {node.Ring}) está desconectado do centro.");
                continue;
            }

            foreach (var pid in parents)
            {
                if (!byId.TryGetValue(pid, out var pNode))
                {
                    violations.Add($"Pai '{pid}' do nó '{node.NodeId}' não existe.");
                    continue;
                }
                if (pNode.Ring < node.Ring && pNode.RequiredLevel > node.RequiredLevel)
                {
                    violations.Add($"Monotonicidade violada: pai {pNode.NodeId} (R{pNode.Ring}, Lv.{pNode.RequiredLevel}) > filho {node.NodeId} (R{node.Ring}, Lv.{node.RequiredLevel}).");
                }
            }
        }

        // Todas as 7 raridades garantidas + 1..2 Anomalias
        foreach (var r in Enum.GetValues<SkillRarity>())
        {
            if (rarityCounts[r] <= 0)
                violations.Add($"Raridade ausente na árvore: {r}.");
        }
        var anomalies = rarityCounts[SkillRarity.Anomalia];
        if (anomalies < 1 || anomalies > 2)
            violations.Add($"Cota de Anomalias fora de 1..2: {anomalies}.");

        if (worldCount < 12)
            violations.Add($"Poucos nós de gameplay de mundo na árvore: {worldCount} (mínimo 12).");

        if (bridgeCount < 12)
            violations.Add($"Poucas pontes laterais de sinergia: {bridgeCount} (esperado 12).");

        return new DiversityAuditReport(
            violations.Count == 0,
            nodes.Count,
            names.Count,
            globalSigs.Count,
            worldCount,
            bridgeCount,
            anomalies,
            rarityCounts,
            violations);
    }
}
