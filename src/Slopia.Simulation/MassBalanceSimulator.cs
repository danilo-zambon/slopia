using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record BalanceOutlierFinding(
    string Dimension, // "Skill" | "Combo" | "Tree" | "Item" | "Grade"
    string SubjectId,
    string Severity,  // "OutOfBand" | "GameBreaking"
    string Reason);

public sealed record MassBalanceReport(
    int SkillsAudited,
    int CombosAudited,
    int TreesAudited,
    int ItemsAudited,
    int GradesAudited,
    IReadOnlyList<BalanceOutlierFinding> Outliers)
{
    public bool Passed => Outliers.Count == 0;
}

/// <summary>
/// Simulador em massa determinístico por Skill, Combo, Árvore, Item e Grau.
/// NÃO nivela poderes: aponta exclusivamente o que foge das faixas previstas em dados ou quebra o jogo.
/// </summary>
public static class MassBalanceSimulator
{
    public static MassBalanceReport RunFullAudit(
        ImmutableWorldContent content,
        int comboSampleCharacters = 24,
        ulong seed = 0xB41A4CEUL)
    {
        var outliers = new List<BalanceOutlierFinding>();
        var rng = new DeterministicRng(seed);

        // 1. Auditoria em massa de SKILLS (PowerIndex vs faixa do Grau + CC + Simulador 20 Hz)
        foreach (var skill in content.Skills.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            if (!content.GradeBands.TryGetValue(skill.Grade, out var band))
            {
                outliers.Add(new("Skill", skill.Id, "GameBreaking", $"Grau '{skill.Grade}' ausente em grade_bands."));
                continue;
            }

            var mask = skill.TileMaskId is not null && content.TileMasks.TryGetValue(skill.TileMaskId, out var m) ? m : null;
            var eval = PowerIndexCalculator.Evaluate(skill, band, mask);
            if (!eval.IsApproved)
            {
                foreach (var v in eval.Violations)
                    outliers.Add(new("Skill", skill.Id, "OutOfBand", v));
            }

            var sim = HeadlessCombatSimulator.SimulateSkill(skill, content.TileMasks, seed ^ (ulong)skill.Id.GetHashCode(StringComparison.Ordinal));
            if (!sim.Passed)
                outliers.Add(new("Skill", skill.Id, "GameBreaking", sim.FailureReason ?? "Falha no simulador 20 Hz."));
        }

        // 2. Auditoria em massa de ÁRVORES (variantes aprovadas de 75 nós + integridade de escopo)
        var approvedVariants = content.TreeVariants.Values.Where(v => v.IsApproved).OrderBy(v => v.VariantId, StringComparer.Ordinal).ToList();
        foreach (var variant in approvedVariants)
        {
            if (content.TreeRules.ExpectedNodesPerVariant > 0 && variant.Nodes.Count != content.TreeRules.ExpectedNodesPerVariant)
                outliers.Add(new("Tree", variant.VariantId, "GameBreaking", $"Variante tem {variant.Nodes.Count} nós; esperado {content.TreeRules.ExpectedNodesPerVariant}."));

            foreach (var node in variant.Nodes)
            {
                if (node.GrantedSkillId is not null &&
                    content.Skills.TryGetValue(node.GrantedSkillId, out var sk) &&
                    sk.Scope == SkillScope.Item)
                {
                    outliers.Add(new("Tree", variant.VariantId, "GameBreaking", $"Nó '{node.NodeId}' referencia skill exclusiva de item '{sk.Id}'."));
                }
            }
        }

        // 3. Auditoria em massa de COMBOS (montagem real de árvores de 6 caminhos + SimulateBridgeCombos)
        var combosAudited = 0;
        var vocations = content.Vocations.Values.OrderBy(v => v.Id, StringComparer.Ordinal).ToList();
        var indIds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (vocations.Count > 0 && indIds.Count >= content.TreeRules.MinIndividualities)
        {
            for (var i = 0; i < comboSampleCharacters; i++)
            {
                var voc = vocations[i % vocations.Count];
                var count = rng.NextInt(content.TreeRules.MinIndividualities, Math.Min(content.TreeRules.MaxIndividualities, indIds.Count) + 1);
                var chosen = indIds.OrderBy(_ => rng.NextDouble01()).Take(count).ToList();
                var treeSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed($"mass_sim_{i}", voc.Id, chosen);
                var assembled = SixPathTreeEngine.AssembleCharacterTree(voc.Id, chosen, treeSeed, content);
                combosAudited++;

                if (!assembled.IsValid)
                {
                    outliers.Add(new("Combo", $"tree_{i}_{voc.Id}", "GameBreaking", string.Join("; ", assembled.ValidationErrors)));
                    continue;
                }

                var bridgeSim = HeadlessCombatSimulator.SimulateBridgeCombos(assembled, content);
                if (!bridgeSim.Passed)
                {
                    outliers.Add(new("Combo", $"bridges_{i}_{voc.Id}", "GameBreaking", bridgeSim.FailureReason ?? "Falha ou ciclo detectado em combo de pontes."));
                }
            }
        }

        // 4. Auditoria em massa de ITENS (exclusividade, raridade/sorteio e SpecialGrade de Boss)
        var bossLootIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mon in content.Monsters.Values.Where(m => m.IsBoss))
            if (mon.LootTable is not null)
                foreach (var e in mon.LootTable) bossLootIds.Add(e.ItemTemplateId);
        foreach (var raid in content.InstancedRaids.Values)
            foreach (var r in raid.RewardItemTemplateIds) bossLootIds.Add(r);

        var hasItemExclusiveSkills = content.Skills.Values.Any(s => s.Scope == SkillScope.Item);

        foreach (var item in content.Items.Values.OrderBy(it => it.Id, StringComparer.Ordinal))
        {
            var pool = item.ItemSkillPoolIds ?? [];
            foreach (var sid in pool)
            {
                if (!content.Skills.TryGetValue(sid, out var sk) || sk.Scope != SkillScope.Item)
                    outliers.Add(new("Item", item.Id, "GameBreaking", $"Item referencia skill inválida ou de árvore '{sid}'."));
            }

            if (item.Slot != EquipmentSlotKind.Consumable && hasItemExclusiveSkills)
            {
                var (minSkills, maxSkills) = EconomyPvpAndWorldRules.ResolveRarityRollBounds(item.Rarity, content.ItemSkillRules);
                if (maxSkills == 0 && pool.Count > 0)
                    outliers.Add(new("Item", item.Id, "OutOfBand", $"Item {item.Rarity} não pode ter skills no pool."));
                else if (maxSkills > 0 && pool.Count < maxSkills)
                    outliers.Add(new("Item", item.Id, "OutOfBand", $"Item {item.Rarity} exige pool >= {maxSkills} (possui {pool.Count})."));

                var rolled = EconomyPvpAndWorldRules.RollItemInstanceSkills(item, content.ItemSkillRules, rng);
                if (rolled.Count < minSkills || rolled.Count > maxSkills)
                    outliers.Add(new("Item", item.Id, "GameBreaking", $"Sorteio de skills de item fora da faixa [{minSkills}..{maxSkills}]."));
            }

            if (item.Grade == PowerGrade.SpecialGrade && (!item.BossExclusive || !bossLootIds.Contains(item.Id)))
                outliers.Add(new("Item", item.Id, "OutOfBand", "Item SpecialGrade deve ser BossExclusive e estar em loot de Boss/Raid."));
        }

        // 5. Auditoria em massa de GRAUS (progressão monotônica das faixas e tetos de CC)
        var orderedBands = content.GradeBands.Values.OrderBy(b => (byte)b.Grade).ToList();
        for (var i = 1; i < orderedBands.Count; i++)
        {
            var prev = orderedBands[i - 1];
            var curr = orderedBands[i];
            if (curr.MaxPowerIndex <= prev.MaxPowerIndex)
                outliers.Add(new("Grade", curr.Grade.ToString(), "OutOfBand", $"Teto do grau {curr.Grade} ({curr.MaxPowerIndex}) não supera {prev.Grade} ({prev.MaxPowerIndex})."));
            if (curr.MaxCrowdControlDutyCycle > 0.85)
                outliers.Add(new("Grade", curr.Grade.ToString(), "GameBreaking", $"MaxCrowdControlDutyCycle de {curr.Grade} excede 85%."));
        }

        return new MassBalanceReport(
            content.Skills.Count,
            combosAudited,
            approvedVariants.Count,
            content.Items.Count,
            orderedBands.Count,
            outliers);
    }
}
