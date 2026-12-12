using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor determinístico da Árvore Ramificada de 200 Nós (100 nós por classe × 2 classes).
/// - 5 Caminhos temáticos 100% originais de Slopia (zero nomes externos de animes ou jogos)
/// - Topologia verdadeiramente ramificada: bifurcações, pontes laterais e convergências multi-pais
/// - Variedade completa: Cura, Invocação, Transformação, Roubo de Técnica, Execução, Buffs, Debuffs, Domínios
/// - Organizada estritamente por força (PowerRating crescente da Linha 0 até a Linha 19)
/// - Chance rara (~2,5%) por personagem de despertar habilidades "Anomalia Proibida" extremamente fortes e únicas!
/// </summary>
public static class MassiveSkillTreeBuilder
{
    public const int TreesPerCharacter = 2;
    public const int BranchesPerTree = 5;
    public const int RowsPerTree = 20;
    public const int NodesPerTree = BranchesPerTree * RowsPerTree; // 100
    public const int TotalNodesPerCharacter = TreesPerCharacter * NodesPerTree; // 200

    public static readonly string[] BranchNames =
    [
        "Furia & Lamina",
        "Luz & Cura",
        "Dominio & Tempo",
        "Invocacao & Forma",
        "Devorador & Sombra"
    ];

    public static readonly string[] BranchSchools =
    [
        "Combate & Execucao",
        "Cura & Protecao",
        "Dominio & Crono",
        "Invocacao & Forma",
        "Devorador & Maldicao"
    ];

    // 20 patamares de nível (Lv.1 até Lv.95)
    private static readonly int[] RowLevels =
    [
        1, 2, 6, 10, 15, 20, 25, 30, 35, 40,
        45, 50, 55, 60, 65, 70, 75, 82, 88, 95
    ];

    private sealed record Blueprint(
        string Name,
        string Desc,
        string SchoolTag,
        string Icon,
        string VisualFx,
        bool IsPassive,
        SkillTarget Target,
        ElementType Element,
        int BaseMp,
        Func<StatKind, double, int, List<EffectOperation>> BuildEffects);

    /// <summary>
    /// Gera exatamente 200 nós únicos (100 da Classe de Nascença + 100 da Classe Especializada/Maestria).
    /// O treeSeed determinístico (derivado do ID do jogador) controla o surgimento raro (~2,5%) de Anomalias Proibidas.
    /// </summary>
    public static List<SkillTreeNode> BuildCharacter200NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int treeSeed = 1337)
    {
        var nodes = new List<SkillTreeNode>(TotalNodesPerCharacter);
        var isPureblood = birthClass.Id.Equals(specializedClass.Id, StringComparison.OrdinalIgnoreCase);

        nodes.AddRange(BuildClass100NodeTree(birthClass, treeSlot: 0, isPurebloodMastery: false, treeSeed: unchecked(treeSeed * 31 + 17)));
        nodes.AddRange(BuildClass100NodeTree(specializedClass, treeSlot: 1, isPurebloodMastery: isPureblood, treeSeed: unchecked(treeSeed * 97 + 53)));

        return nodes;
    }

    public static int ComputeDeterministicSeed(string key)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var ch in key)
            {
                hash ^= ch;
                hash *= 16777619u;
            }
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    private static List<SkillTreeNode> BuildClass100NodeTree(
        BaseClassDefinition cls,
        int treeSlot,
        bool isPurebloodMastery,
        int treeSeed)
    {
        var result = new List<SkillTreeNode>(NodesPerTree);
        var primaryStat = cls.PrimaryStats.Count > 0 ? cls.PrimaryStats[0] : StatKind.Str;
        var secondaryStat = cls.PrimaryStats.Count > 1 ? cls.PrimaryStats[1] : primaryStat;
        var primaryElem = cls.PreferredElements.Count > 0 ? cls.PreferredElements[0] : ElementType.Physical;
        var prefix = isPurebloodMastery ? $"{cls.Id}_m" : cls.Id;

        var starterRoot = !isPurebloodMastery ? cls.StarterTree.FirstOrDefault(n => n.ParentNodeId is null) : null;
        var starterChildren = !isPurebloodMastery
            ? cls.StarterTree.Where(n => n.ParentNodeId is not null).ToList()
            : [];

        // Pré-calcula os NodeIds da grade [5 × 20] para montar o grafo ramificado com múltiplos pais!
        var gridIds = new string[BranchesPerTree, RowsPerTree];
        for (var r = 0; r < RowsPerTree; r++)
        {
            for (var b = 0; b < BranchesPerTree; b++)
            {
                if (r == 0 && b == 0 && starterRoot is not null)
                    gridIds[b, r] = starterRoot.NodeId;
                else if (r == 1 && b < starterChildren.Count)
                    gridIds[b, r] = starterChildren[b].NodeId;
                else
                    gridIds[b, r] = $"{prefix}_b{b}_r{r:D2}";
            }
        }

        // Sorteio raro (~2,5% nas linhas 6..18, máx. 2 anomalias por árvore = até 4 por personagem!)
        var rng = new Random(treeSeed ^ ComputeDeterministicSeed(prefix));
        var anomalySlots = new Dictionary<(int B, int R), int>();
        var anomaliesAdded = 0;
        for (var r = 6; r <= 18 && anomaliesAdded < 2; r++)
        {
            for (var b = 0; b < BranchesPerTree && anomaliesAdded < 2; b++)
            {
                if (rng.NextDouble() < 0.025)
                {
                    anomalySlots[(b, r)] = rng.Next(AnomalyBlueprints.Length);
                    anomaliesAdded++;
                }
            }
        }

        // Mantém poder mínimo crescente por coluna para garantir ordenação estrita por força!
        var lastPowerByBranch = new int[BranchesPerTree];

        for (var r = 0; r < RowsPerTree; r++)
        {
            var reqLevel = RowLevels[r];
            var tier = r switch
            {
                <= 2 => 1,
                <= 7 => 2,
                <= 12 => 3,
                <= 17 => 4,
                _ => 5
            };
            var maxRank = r == RowsPerTree - 1 ? 1 : (r >= 17 ? 3 : 5);
            // Escala de multiplicador estritamente crescente da linha 0 até a linha 19!
            var powerScale = 0.78 + (r * 0.115) + (isPurebloodMastery ? 0.06 : 0.0);

            for (var b = 0; b < BranchesPerTree; b++)
            {
                var nodeId = gridIds[b, r];
                var parentIds = ResolveBranchingParents(gridIds, b, r, starterRoot is not null);
                var primaryParent = parentIds.Count > 0 ? parentIds[0] : null;

                // Preserva nós iniciais de classes.json para compatibilidade total com saves e testes existentes
                if (r == 0 && b == 0 && starterRoot is not null)
                {
                    var pwr = Math.Max(16, SkillPowerEvaluator.CalculatePower(starterRoot.Skill));
                    lastPowerByBranch[b] = pwr;
                    result.Add(new SkillTreeNode
                    {
                        NodeId = starterRoot.NodeId,
                        ClassId = cls.Id,
                        Tier = 1,
                        RequiredLevel = 1,
                        ParentNodeId = null,
                        ParentNodeIds = [],
                        Skill = starterRoot.Skill,
                        MaxRank = 5,
                        TreeSlot = treeSlot,
                        BranchIndex = b,
                        RowIndex = r,
                        BranchName = BranchNames[b],
                        InspirationTag = BranchSchools[b],
                        IconSymbol = "+",
                        PowerRating = pwr,
                        IsRareAnomaly = false
                    });
                    continue;
                }

                if (r == 1 && b < starterChildren.Count)
                {
                    var stChild = starterChildren[b];
                    var childParents = new List<string>(parentIds);
                    if (!string.IsNullOrWhiteSpace(stChild.ParentNodeId) &&
                        !childParents.Contains(stChild.ParentNodeId, StringComparer.OrdinalIgnoreCase))
                    {
                        childParents.Insert(0, stChild.ParentNodeId);
                    }
                    var pwr = Math.Max(lastPowerByBranch[b] + 2, SkillPowerEvaluator.CalculatePower(stChild.Skill));
                    lastPowerByBranch[b] = pwr;
                    result.Add(new SkillTreeNode
                    {
                        NodeId = stChild.NodeId,
                        ClassId = cls.Id,
                        Tier = 1,
                        RequiredLevel = stChild.RequiredLevel,
                        ParentNodeId = childParents[0],
                        ParentNodeIds = childParents,
                        Skill = stChild.Skill,
                        MaxRank = 5,
                        TreeSlot = treeSlot,
                        BranchIndex = b,
                        RowIndex = r,
                        BranchName = BranchNames[b],
                        InspirationTag = BranchSchools[b],
                        IconSymbol = "*",
                        PowerRating = pwr,
                        IsRareAnomaly = false
                    });
                    continue;
                }

                var isAnomaly = anomalySlots.TryGetValue((b, r), out var anomalyIdx);
                var bp = isAnomaly
                    ? AnomalyBlueprints[anomalyIdx]
                    : GetBlueprint(b, r);

                var stat = b switch
                {
                    0 => StatKind.Str,
                    1 => StatKind.Spr,
                    2 => StatKind.Mag,
                    3 => (r % 2 == 0 ? secondaryStat : primaryStat),
                    _ => (r % 2 == 0 ? StatKind.Mag : StatKind.Dex)
                };

                var effectiveScale = isAnomaly ? powerScale * 1.45 : powerScale;
                var elem = bp.Element == ElementType.Physical && primaryElem != ElementType.Physical && r % 3 == 1
                    ? primaryElem
                    : bp.Element;

                var effects = bp.BuildEffects(stat, effectiveScale, reqLevel);
                var mpCost = bp.IsPassive
                    ? 0
                    : Math.Clamp(bp.BaseMp + (r * 2) + (isAnomaly ? 8 : 0), 6, 75);

                var skillTitle = isPurebloodMastery && !isAnomaly
                    ? $"{bp.Name} +"
                    : bp.Name;

                var tags = new List<string> { BranchSchools[b].ToLowerInvariant() };
                if (isAnomaly) tags.Add("anomalia");
                if (r == RowsPerTree - 1) tags.Add("pedra_angular");

                var skill = new SkillDefinition
                {
                    Id = $"sk_{nodeId}",
                    Name = skillTitle,
                    Description = bp.Desc,
                    Kind = bp.IsPassive ? SkillKind.Passive : SkillKind.Active,
                    Target = bp.IsPassive ? SkillTarget.Self : bp.Target,
                    Element = elem,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = bp.VisualFx,
                    Effects = effects,
                    Tags = tags
                };

                // Calcula Poder e garante progressão ordenada por força da Linha 0 até a Linha 19
                var rawPower = SkillPowerEvaluator.CalculatePower(skill);
                var orderedPower = isAnomaly
                    ? Math.Max(rawPower + 28, lastPowerByBranch[b] + 24)
                    : Math.Max(rawPower, lastPowerByBranch[b] + 3);
                if (!isAnomaly)
                    lastPowerByBranch[b] = orderedPower;

                result.Add(new SkillTreeNode
                {
                    NodeId = nodeId,
                    ClassId = cls.Id,
                    Tier = tier,
                    RequiredLevel = reqLevel,
                    ParentNodeId = primaryParent,
                    ParentNodeIds = parentIds,
                    Skill = skill,
                    MaxRank = isAnomaly ? 3 : maxRank,
                    TreeSlot = treeSlot,
                    BranchIndex = b,
                    RowIndex = r,
                    BranchName = BranchNames[b],
                    InspirationTag = isAnomaly ? "Anomalia Proibida" : bp.SchoolTag,
                    IconSymbol = isAnomaly ? "!" : bp.Icon,
                    PowerRating = orderedPower,
                    IsRareAnomaly = isAnomaly
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Topologia verdadeiramente ramificada (não linear!):
    /// - Raízes centrais/laterais se bifurcam para os lados
    /// - Pontes diagonais permitem cruzar entre caminhos vizinhos (ex: Cura -> Invocação, Lâmina -> Domínio)
    /// - Portais de convergência aceitam QUALQUER um de 2 ou 3 pais desbloqueados!
    /// </summary>
    private static List<string> ResolveBranchingParents(string[,] gridIds, int b, int r, bool hasStarterRoot)
    {
        if (r == 0)
        {
            // Linha 0: Raiz Principal no centro (Col 2) e Raiz Inicial (Col 0) são abertas;
            // Col 1 e Col 3 ramificam a partir da Raiz Central (Col 2)! Col 4 ramifica da Col 3!
            return b switch
            {
                0 => [],
                2 => [],
                1 => hasStarterRoot ? [gridIds[2, 0], gridIds[0, 0]] : [gridIds[2, 0]],
                3 => [gridIds[2, 0]],
                4 => [gridIds[3, 0]],
                _ => []
            };
        }

        var parents = new List<string>();
        void AddUnique(int pb, int pr)
        {
            if (pb < 0 || pb >= BranchesPerTree || pr < 0 || pr >= RowsPerTree) return;
            var id = gridIds[pb, pr];
            if (!parents.Contains(id, StringComparer.OrdinalIgnoreCase))
                parents.Add(id);
        }

        // Padrão cíclico de ramificação (4 linhas por bloco de árvore):
        // r % 4 == 1: Expansão (pai direto + bifurcação a partir do centro)
        // r % 4 == 2: Bifurcação diagonal (colunas externas herdam das internas)
        // r % 4 == 3: Pontes Laterais (cruzamento entre caminhos vizinhos!)
        // r % 4 == 0: Convergência (nós de marco unem 2 ou 3 caminhos!)
        switch (r % 4)
        {
            case 1:
                AddUnique(b, r - 1);
                if (b == 1 || b == 3) AddUnique(2, r - 1);
                break;

            case 2:
                if (b == 0) { AddUnique(1, r - 1); AddUnique(0, r - 1); }
                else if (b == 4) { AddUnique(3, r - 1); AddUnique(4, r - 1); }
                else if (b == 1) { AddUnique(2, r - 1); AddUnique(1, r - 1); }
                else if (b == 3) { AddUnique(2, r - 1); AddUnique(3, r - 1); }
                else { AddUnique(2, r - 1); }
                break;

            case 3:
                AddUnique(b, r - 1);
                // Pontes cruzadas entre colunas adjacentes!
                if (b == 0) AddUnique(1, r - 1);
                else if (b == 1) { AddUnique(0, r - 1); AddUnique(2, r - 1); }
                else if (b == 2) { AddUnique(1, r - 1); AddUnique(3, r - 1); }
                else if (b == 3) { AddUnique(2, r - 1); AddUnique(4, r - 1); }
                else if (b == 4) AddUnique(3, r - 1);
                break;

            case 0:
                // Convergência de patamar!
                AddUnique(b, r - 1);
                if (b == 2) { AddUnique(1, r - 1); AddUnique(3, r - 1); }
                else if (b == 1) AddUnique(0, r - 1);
                else if (b == 3) AddUnique(4, r - 1);
                else if (b == 0) AddUnique(1, r - 1);
                else if (b == 4) AddUnique(3, r - 1);
                break;
        }

        return parents;
    }

    // =========================================================================
    // 6 ANOMALIAS PROIBIDAS RARAS (~2,5% DE CHANCE — ÚNICAS E QUASE DESBALANCEADAS)
    // =========================================================================
    private static readonly Blueprint[] AnomalyBlueprints =
    [
        new("Fenda do Vazio", "ANOMALIA RARA: Rasga o campo causando dano brutal em area, rouba tecnica inimiga e acelera seu turno.",
            "Anomalia Proibida", "!", "anomaly", false, SkillTarget.AllEnemies, ElementType.Arcane, 24,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.85 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.90 },
                new EffectOperation { Op = EffectOp.AtbShift, Delta = -320 }
            ]),
        new("Ascensao Primordial", "ANOMALIA RARA: Assume a Forma Primordial (+60% poder), invoca um Colosso Astral e ergue escudo divino.",
            "Anomalia Proibida", "!", "transform", false, SkillTarget.Self, ElementType.Holy, 26,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Primordial", Percent = 0.60, DurationTurns = 5, Element = ElementType.Holy },
                new EffectOperation { Op = EffectOp.Summon, SummonName = "Colosso Astral", ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), DurationTurns = 4, Element = ElementType.Arcane, DamageType = DamageType.Magical },
                new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.40 * m, 2), Element = ElementType.Holy }
            ]),
        new("Eclipse dos Tempos", "ANOMALIA RARA: Paralisa o tempo de todos os inimigos, executa alvos abaixo de 45% Vida e drena vida.",
            "Anomalia Proibida", "!", "anomaly", false, SkillTarget.AllEnemies, ElementType.Shadow, 28,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.65 * m, 2), Percent = 0.45, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.65, DurationTurns = 2 },
                new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.55 }
            ]),
        new("Juizo das Estrelas", "ANOMALIA RARA: Chuva de meteoros ancestrais com queimadura severa e restauracao completa de Mana.",
            "Anomalia Proibida", "!", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 25,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(2.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.95, DurationTurns = 4, Potency = 0.14 },
                new EffectOperation { Op = EffectOp.RestoreMp, Amount = 30 }
            ]),
        new("Soberania da Luz", "ANOMALIA RARA: Cura massiva em todos os aliados, purifica penalidades, da Aceleracao e invoca Serafim.",
            "Anomalia Proibida", "!", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 26,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = Math.Round(1.90 * m, 2), Element = ElementType.Holy },
                new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 3 },
                new EffectOperation { Op = EffectOp.Summon, SummonName = "Serafim Solar", ScalingStat = StatKind.Spr, Multiplier = Math.Round(1.15 * m, 2), DurationTurns = 4, Element = ElementType.Holy }
            ]),
        new("Lamina do Infinito", "ANOMALIA RARA: Golpe fisico de execucao abaixo de 50% Vida com atordoamento garantido e dreno total.",
            "Anomalia Proibida", "!", "anomaly", false, SkillTarget.SingleEnemy, ElementType.Physical, 22,
            (s, m, _) => [
                new EffectOperation { Op = EffectOp.Execute, ScalingStat = StatKind.Str, Multiplier = Math.Round(2.10 * m, 2), Percent = 0.50, DamageType = DamageType.Physical, Element = ElementType.Physical },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.85, DurationTurns = 2 },
                new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.60 }
            ])
    ];

    private static Blueprint GetBlueprint(int branch, int row) => branch switch
    {
        0 => BladeBlueprints[row],
        1 => HealBlueprints[row],
        2 => DomainChronoBlueprints[row],
        3 => SummonTransformBlueprints[row],
        _ => DevourShadowBlueprints[row]
    };

    // =========================================================================
    // CAMINHO 0: FÚRIA & LÂMINA (Cortes, Execuções, Quebra-Defesa, Contra-Ataque)
    // =========================================================================
    private static readonly Blueprint[] BladeBlueprints =
    [
        new("Talho Firme", "Corte rapido e preciso que abre a guarda do adversario.", "Lamina", "/", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 6,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Physical }]),
        new("Impulso Marcial", "Passiva: ao acertar golpes, chance de acelerar o proprio ritmo BTA.", "Lamina", ">", "slash", true, SkillTarget.Self, ElementType.Physical, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.25, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 140 }] }]),
        new("Corte Sangrento", "Ferida profunda que deixa o inimigo queimando em sangramento.", "Lamina", "/", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 9,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.60, DurationTurns = 2, Potency = 0.08 }]),
        new("Quebra-Escudo", "Golpe pesado que dissipa 1 protecao do inimigo e causa dano.", "Lamina", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 10,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 1 }]),
        new("Postura do Bastião", "Aumenta FOR em +20% e ergue um escudo de combate.", "Combate", "#", "shield", false, SkillTarget.Self, ElementType.Physical, 11,
            (s, m, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.20, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.85 * m, 2) }]),
        new("Giro Cortante", "Varredura em arco que atinge todos os inimigos na arena.", "Lamina", "X", "slash", false, SkillTarget.AllEnemies, ElementType.Physical, 14,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DamageType = DamageType.Physical }]),
        new("Sede de Combate", "Passiva: ao abater um inimigo, recupera Vida e avanca o ritmo BTA.", "Furia", "+", "devour", true, SkillTarget.Self, ElementType.Physical, 0,
            (_, m, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 0.85, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Vit, Multiplier = Math.Round(0.75 * m, 2) }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 260 }] }]),
        new("Golpe Atordoante", "Pancada certeira com chance de atordoar e interromper conjuracoes.", "Combate", "!", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 14,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.45, DurationTurns = 1 }]),
        new("Lamina Vampira", "Corte feroz que converte parte do dano causado em cura imediata.", "Furia", "/", "devour", false, SkillTarget.SingleEnemy, ElementType.Physical, 15,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.32 }]),
        new("Grito de Guerra", "Inspira todos os aliados com +22% FOR e Aceleracao.", "Combate", "!", "shield", false, SkillTarget.AllAllies, ElementType.Physical, 16,
            (_, _, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.22, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 0.85, DurationTurns = 2 }]),
        new("Guilhotina", "Execucao brutal: causa DOBRO de dano em inimigos abaixo de 30% Vida!", "Execucao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 18,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), Percent = 0.30, DamageType = DamageType.Physical }]),
        new("Contra-Golpe", "Passiva: ao sofrer dano, chance de erguer Barreira e acelerar seu turno.", "Combate", "#", "shield", true, SkillTarget.Self, ElementType.Physical, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.40, TriggeredEffects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 180 }] }]),
        new("Tempestade de Aco", "Chuva de cortes em todos os inimigos com atraso no BTA deles.", "Lamina", "X", "slash", false, SkillTarget.AllEnemies, ElementType.Physical, 20,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -160 }]),
        new("Impacto Trovejante", "Golpe eletrificado que desce dos ceus em um inimigo e o atordoa.", "Lamina", "*", "lightning", false, SkillTarget.SingleEnemy, ElementType.Lightning, 22,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.38 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.50, DurationTurns = 1 }]),
        new("Frenesi Critico", "Passiva: golpes criticos restauram Mana e aceleram o proximo turno.", "Furia", "!", "slash", true, SkillTarget.Self, ElementType.Physical, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.75, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 12 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 260 }] }]),
        new("Fenda Flamejante", "Lamina incandescente que rasga todos os inimigos e incendeia a arena.", "Furia", "*", "fire", false, SkillTarget.AllEnemies, ElementType.Fire, 24,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.80, DurationTurns = 3, Potency = 0.11 }]),
        new("Sentenca de Ferro", "Execucao implacavel abaixo de 35% de Vida com roubo de vida.", "Execucao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 26,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.42 * m, 2), Percent = 0.35, DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }]),
        new("Avatar da Guerra", "Transformacao marcial: assume o Aspecto da Guerra (+40% poder e Escudo).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Fire, 28,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Aspecto da Guerra", Percent = 0.40, DurationTurns = 4, Element = ElementType.Fire }]),
        new("Cataclismo Marcial", "Onda sismica de laminas em todos os inimigos com atordoamento.", "Lamina", "X", "meteor", false, SkillTarget.AllEnemies, ElementType.Physical, 32,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.42 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.45, DurationTurns = 1 }]),
        new("Apice: Lamina Eterna", "PEDRA ANGULAR LV.95: Execucao em area (<40% Vida) + Dreno Vital + Atordoamento.", "Pedra Angular", "#", "anomaly", false, SkillTarget.AllEnemies, ElementType.Physical, 38,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.60 * m, 2), Percent = 0.40, DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.40 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.55, DurationTurns = 1 }])
    ];

    // =========================================================================
    // CAMINHO 1: LUZ & CURA (Curas, Regeneração, Purificação, Barreiras, Mana)
    // =========================================================================
    private static readonly Blueprint[] HealBlueprints =
    [
        new("Toque Curativo", "Restaura a Vida de um aliado com energia luminosa.", "Cura", "+", "heal", false, SkillTarget.SingleAlly, ElementType.Holy, 7,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), Element = ElementType.Holy }]),
        new("Voto de Vitalidade", "Passiva: no inicio do turno, recupera Mana automaticamente.", "Cura", "+", "heal", true, SkillTarget.Self, ElementType.Holy, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 1.0, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 6 }] }]),
        new("Brisa Restauradora", "Aplica Regeneracao continua em um aliado por 3 turnos.", "Cura", "+", "heal", false, SkillTarget.SingleAlly, ElementType.Holy, 9,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.85 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.09 }]),
        new("Purificacao", "Remove ate 2 penalidades de um aliado e restaura Vida.", "Protecao", "+", "heal", false, SkillTarget.SingleAlly, ElementType.Holy, 10,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }, new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), Element = ElementType.Holy }]),
        new("Egide de Luz", "Cria um escudo protetor e Barreira Fisica em um aliado.", "Protecao", "#", "shield", false, SkillTarget.SingleAlly, ElementType.Holy, 12,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }]),
        new("Prece Coletiva", "Cura todos os aliados simultaneamente com luz serena.", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 15,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), Element = ElementType.Holy }]),
        new("Manto Arcano", "Envolve todos os aliados com Barreira Magica por 3 turnos.", "Protecao", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 15,
            (s, m, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.80 * m, 2), Element = ElementType.Holy }]),
        new("Raio Purificador", "Dano sagrado em um inimigo que tambem cura o conjurador.", "Luz", "*", "magic", false, SkillTarget.SingleEnemy, ElementType.Holy, 14,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.45 }]),
        new("Fonte de Mana", "Restaura Mana de todos os aliados e concede +18% ESP.", "Suporte", "+", "heal", false, SkillTarget.AllAllies, ElementType.Arcane, 10,
            (_, _, _) => [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 16 }, new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Spr, Percent = 0.18, DurationTurns = 3 }]),
        new("Santuario Vivo", "Cura todos os aliados e aplica Regeneracao por 3 turnos.", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 18,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.10 }]),
        new("Anjo Guardiao", "Invoca um Guardiao de Luz que cura todo o grupo a cada turno!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 20,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Guardiao de Luz", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Escudo Reativo", "Passiva: ao sofrer dano, chance de curar-se e ativar Barreira.", "Protecao", "#", "shield", true, SkillTarget.Self, ElementType.Holy, 0,
            (s, m, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.45, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.70 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 2 }] }]),
        new("Bencao Acelerada", "Concede Aceleracao e +240 BTA para todos os aliados.", "Suporte", ">", "chrono", false, SkillTarget.AllAllies, ElementType.Holy, 20,
            (_, _, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 240 }]),
        new("Julgamento Solar", "Claridade sagrada que fere todos os inimigos e os cega.", "Luz", "*", "domain", false, SkillTarget.AllEnemies, ElementType.Holy, 22,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.70, DurationTurns = 2 }]),
        new("Muralha Celestial", "Escudo massivo e purificacao completa para todo o grupo.", "Protecao", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 24,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }]),
        new("Milagre da Aurora", "Cura profunda em grupo + restauracao de Mana.", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 26,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.38 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 16 }]),
        new("Encarnacao Solar", "Transformacao: assume a Forma Solar (+42% poder de cura/dano e Aceleracao).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Holy, 28,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Solar", Percent = 0.42, DurationTurns = 4, Element = ElementType.Holy }]),
        new("Hino da Imortalidade", "Concede Barreira Fisica, Barreira Magica e Regeneracao ao grupo.", "Protecao", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 30,
            (_, _, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.12 }]),
        new("Sol Nascente", "Explosao solar que cura todos os aliados e avanca o ritmo BTA.", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 32,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.55 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 280 }]),
        new("Apice: Luz Eterna", "PEDRA ANGULAR LV.95: Cura total em grupo + Escudo + Purificacao + Aceleracao.", "Pedra Angular", "#", "anomaly", false, SkillTarget.AllAllies, ElementType.Holy, 38,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.85 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.40 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 3 }])
    ];

    // =========================================================================
    // CAMINHO 2: DOMÍNIO & TEMPO (Raiz Central — Magias, Raios, Meteoros, Crono)
    // =========================================================================
    private static readonly Blueprint[] DomainChronoBlueprints =
    [
        new("Pulso Arcano", "Raiz central: projetil de energia pura que abre os 5 caminhos da arvore.", "Arcano", "*", "magic", false, SkillTarget.SingleEnemy, ElementType.Arcane, 6,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.08 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }]),
        new("Sopro Gelido", "Lanca de gelo que fere e atrasa a barra BTA do inimigo.", "Elemental", "*", "ice", false, SkillTarget.SingleEnemy, ElementType.Ice, 9,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -140 }]),
        new("Fagulha Relampago", "Raio descendo do ceu com alta precisao em um inimigo.", "Tempestade", "*", "lightning", false, SkillTarget.SingleEnemy, ElementType.Lightning, 10,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }]),
        new("Brasa Ardente", "Bola de fogo que causa dano magico e deixa Queimadura.", "Elemental", "*", "fire", false, SkillTarget.SingleEnemy, ElementType.Fire, 11,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.70, DurationTurns = 2, Potency = 0.09 }]),
        new("Acelerar Ritmo", "Aumenta a velocidade temporal do aliado com Aceleracao.", "Cronomancia", ">", "chrono", false, SkillTarget.SingleAlly, ElementType.Arcane, 12,
            (_, _, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 }]),
        new("Campo de Lentidao", "Retarda todos os inimigos e reduz o ritmo BTA deles.", "Cronomancia", "~", "chrono", false, SkillTarget.AllEnemies, ElementType.Arcane, 14,
            (_, _, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.85, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -180 }]),
        new("Mente Cristalina", "Passiva: ao acertar ataques, chance de recuperar Mana e +120 BTA.", "Arcano", "+", "chrono", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.35, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 120 }] }]),
        new("Trovao em Cadeia", "Raios caem sobre todos os inimigos na arena simultaneamente!", "Tempestade", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 17,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.06 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }]),
        new("Amplificar Magia", "Concede +28% MAG e restaura Mana para o conjurador.", "Arcano", "+", "shield", false, SkillTarget.Self, ElementType.Arcane, 12,
            (_, _, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Mag, Percent = 0.28, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 18 }]),
        new("Selo de Silencio", "Dano arcano que silencia o inimigo e interrompe conjuracoes.", "Dominio", "!", "domain", false, SkillTarget.SingleEnemy, ElementType.Arcane, 17,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.75, DurationTurns = 2 }]),
        new("Prisao do Tempo", "Congela o fluxo temporal de um inimigo (Paralisia Temporal)!", "Cronomancia", "~", "chrono", false, SkillTarget.SingleEnemy, ElementType.Ice, 20,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.55, DurationTurns = 2 }]),
        new("Chuva de Meteoros", "Invoca meteoros flamejantes do ceu sobre todos os inimigos!", "Elemental", "*", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 23,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.70, DurationTurns = 2, Potency = 0.10 }]),
        new("Dominio do Vacuo", "Expande um dominio arcano que fere e silencia todos os inimigos.", "Dominio", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 25,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.50, DurationTurns = 2 }]),
        new("Eco Temporal", "Passiva: no inicio do turno, chance de ganhar Aceleracao e +200 BTA.", "Cronomancia", ">", "chrono", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.55, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 200 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 12 }] }]),
        new("Nevasca Absoluta", "Tempestade glacial em area que atrasa drasticamente todos os inimigos.", "Elemental", "*", "ice", false, SkillTarget.AllEnemies, ElementType.Ice, 26,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.28 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -260 }]),
        new("Tormenta Divina", "Relampagos em area com chance de atordoamento em todos os alvos.", "Tempestade", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 28,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.34 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.40, DurationTurns = 1 }]),
        new("Colapso Estelar", "Meteoro colossal que esmaga todos os inimigos e dissipa seus bonus.", "Elemental", "*", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 31,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.45 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }]),
        new("Dominio da Eternidade", "Expansao temporal em area: dano arcano pesado e Paralisia Temporal.", "Dominio", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 34,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.44 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.45, DurationTurns = 1 }]),
        new("Singularidade", "Ruptura espacial que reduz BTA inimigo ao minimo e causa dano devastador.", "Dominio", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 36,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.56 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -350 }]),
        new("Apice: Dominio Total", "PEDRA ANGULAR LV.95: Expande o Dominio Absoluto — dano supremo em area + Paralisia + Silencio.", "Pedra Angular", "#", "anomaly", false, SkillTarget.AllEnemies, ElementType.Arcane, 42,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.75 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.55, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.70, DurationTurns = 2 }])
    ];

    // =========================================================================
    // CAMINHO 3: INVOCAÇÃO & FORMA (Invocações reais + Transformações reais!)
    // =========================================================================
    private static readonly Blueprint[] SummonTransformBlueprints =
    [
        new("Chamar Familiar", "Invoca um Lobo Espiritual aliado para lutar ao seu lado por 3 turnos!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Arcane, 10,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Lobo Espiritual", ScalingStat = s, Multiplier = Math.Round(0.75 * m, 2), DurationTurns = 3, Element = ElementType.Physical }]),
        new("Pele de Pedra", "Transformacao leve: endurece o corpo com Escudo e +18% VIT.", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Physical, 9,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2) }, new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Vit, Percent = 0.18, DurationTurns = 3 }]),
        new("Corvo de Raios", "Invoca um Corvo Eletrico que dispara raios nos inimigos por 3 turnos.", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Lightning, 12,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Corvo de Raios", ScalingStat = s, Multiplier = Math.Round(0.82 * m, 2), DurationTurns = 3, Element = ElementType.Lightning, DamageType = DamageType.Magical }]),
        new("Forma de Fera", "Transforma-se em Fera Selvagem (+24% poder, Aceleracao e Escudo).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Physical, 14,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma de Fera", Percent = 0.24, DurationTurns = 3, Element = ElementType.Physical }]),
        new("Laco Espiritual", "Passiva: no inicio do turno, recupera Vida e Mana por vinculo etereo.", "Invocacao", "+", "summon", true, SkillTarget.Self, ElementType.Arcane, 0,
            (s, m, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.70, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.45 * m, 2) }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 8 }] }]),
        new("Golem Runico", "Invoca um Golem Runico resistente para esmagar os inimigos por 4 turnos!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Physical, 16,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Golem Runico", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Physical }]),
        new("Espelho Etereo", "Cria clones ilusorios que concedem Escudo e +25% DES.", "Transformacao", "@", "shield", false, SkillTarget.Self, ElementType.Arcane, 15,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Dex, Percent = 0.25, DurationTurns = 3 }]),
        new("Espectro das Chamas", "Invoca um Espectro Igneo que queima os inimigos por 4 turnos.", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Fire, 18,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Espectro Igneo", ScalingStat = s, Multiplier = Math.Round(1.02 * m, 2), DurationTurns = 4, Element = ElementType.Fire, DamageType = DamageType.Magical }]),
        new("Aspecto Glacial", "Transforma-se em Aspecto Glacial (+30% poder e congelamento).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Ice, 20,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Aspecto Glacial", Percent = 0.30, DurationTurns = 4, Element = ElementType.Ice }]),
        new("Comando da Matilha", "Acelera todo o grupo e todas as invocacoes ativas (+250 BTA)!", "Invocacao", ">", "chrono", false, SkillTarget.AllAllies, ElementType.Arcane, 18,
            (_, _, _) => [new EffectOperation { Op = EffectOp.AtbShift, Delta = 250 }, new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.20, DurationTurns = 3 }]),
        new("Fenix de Cinzas", "Invoca uma Fenix de Cinzas que ataca e cura aliados com fogo sagrado!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 22,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Fenix de Cinzas", ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Avatar da Tempestade", "Transforma-se no Avatar da Tempestade (+36% poder, Aceleracao e Escudo).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Lightning, 24,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Avatar da Tempestade", Percent = 0.36, DurationTurns = 4, Element = ElementType.Lightning }]),
        new("Legiao Espectral", "Dano em area combinado com invocacao imediata de um Cavaleiro Astral.", "Invocacao", "&", "summon", false, SkillTarget.AllEnemies, ElementType.Arcane, 26,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.Summon, SummonName = "Cavaleiro Astral", ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DurationTurns = 4, Element = ElementType.Arcane, DamageType = DamageType.Magical }]),
        new("Sangue de Dragao", "Passiva: ao sofrer dano, chance de erguer Escudo draconico e +160 BTA.", "Transformacao", "@", "transform", true, SkillTarget.Self, ElementType.Fire, 0,
            (s, m, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.50, TriggeredEffects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 160 }] }]),
        new("Aspecto Draconico", "Transformacao superior: assume a Forma Draconica (+44% poder por 4 turnos)!", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Fire, 28,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Draconica", Percent = 0.44, DurationTurns = 4, Element = ElementType.Fire }]),
        new("Tita de Cristal", "Invoca um Tita de Cristal de alto poder por 5 turnos!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Ice, 30,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Tita de Cristal", ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), DurationTurns = 5, Element = ElementType.Ice, DamageType = DamageType.Magical }]),
        new("Forma do Ceifador", "Transforma-se no Ceifador Espectral (+48% poder) e causa dano em area.", "Transformacao", "@", "transform", false, SkillTarget.AllEnemies, ElementType.Shadow, 32,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma do Ceifador", Percent = 0.48, DurationTurns = 4, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }]),
        new("Serafim do Abismo", "Invoca um Serafim Arcano devastador + Escudo coletivo.", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Arcane, 34,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Serafim Arcano", ScalingStat = s, Multiplier = Math.Round(1.35 * m, 2), DurationTurns = 5, Element = ElementType.Arcane, DamageType = DamageType.Magical }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2) }]),
        new("Ascensao Celestial", "Transformacao maxima (+54% poder) + cura propria + Aceleracao.", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Holy, 36,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Celestial", Percent = 0.54, DurationTurns = 5, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), Element = ElementType.Holy }]),
        new("Apice: Soberano Astral", "PEDRA ANGULAR LV.95: Transformacao Suprema (+60% poder) + Invoca Dragao Astral por 5 turnos!", "Pedra Angular", "#", "anomaly", false, SkillTarget.Self, ElementType.Arcane, 42,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Soberano Astral", Percent = 0.60, DurationTurns = 5, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.Summon, SummonName = "Dragao Astral", ScalingStat = s, Multiplier = Math.Round(1.45 * m, 2), DurationTurns = 5, Element = ElementType.Arcane, DamageType = DamageType.Magical }])
    ];

    // =========================================================================
    // CAMINHO 4: DEVORADOR & SOMBRA (Roubo de Técnica, Dreno, Veneno, Maldições)
    // =========================================================================
    private static readonly Blueprint[] DevourShadowBlueprints =
    [
        new("Devorar Essencia", "Dano sombrio com 45% de chance de ROUBAR uma tecnica ativa do monstro!", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 9,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.45 }]),
        new("Agulha Venenosa", "Perfura o inimigo com veneno corrosivo por 3 turnos.", "Maldicao", "~", "curse", false, SkillTarget.SingleEnemy, ElementType.Poison, 8,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.02 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.75, DurationTurns = 3, Potency = 0.09 }]),
        new("Sifao Sombrio", "Dano magico sombrio que drena 35% do dano como cura.", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 11,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }]),
        new("Maldicao da Nevoa", "Aplica Cegueira e Lentidao em um inimigo, quebrando sua ofensiva.", "Maldicao", "~", "curse", false, SkillTarget.SingleEnemy, ElementType.Shadow, 11,
            (_, _, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.85, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.85, DurationTurns = 2 }]),
        new("Assimilacao", "Passiva: ao abater inimigos, drena Mana e acelera o proximo turno.", "Devorador", "%", "devour", true, SkillTarget.Self, ElementType.Shadow, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 0.85, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 16 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 260 }] }]),
        new("Mimetismo Sombrio", "Golpe arcano com 60% de chance de ROUBAR a tecnica ativa do alvo!", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Arcane, 14,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.60 }]),
        new("Nuvem Pestilenta", "Envenena todos os inimigos na arena com veneno duradouro.", "Maldicao", "~", "curse", false, SkillTarget.AllEnemies, ElementType.Poison, 16,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.80, DurationTurns = 3, Potency = 0.11 }]),
        new("Mordaca Abissal", "Silencia o alvo e dissipa ate 2 bonus de protecao dele.", "Maldicao", "~", "curse", false, SkillTarget.SingleEnemy, ElementType.Shadow, 15,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.75, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }]),
        new("Fome Insaciavel", "Dano pesado em um inimigo + 45% de dreno vital + restauracao de Mana.", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 17,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.24 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.45 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }]),
        new("Lamina da Execucao", "Execucao sombria: dobra o dano em alvos abaixo de 32% de Vida.", "Execucao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Shadow, 19,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.26 * m, 2), Percent = 0.32, DamageType = DamageType.Magical, Element = ElementType.Shadow }]),
        new("Voracidade", "Ataque voraz com 75% de chance de ROUBAR tecnica inimiga e drenar Vida!", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 21,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.28 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.75 }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }]),
        new("Pacto Sombrio", "Passiva: ao acertar ataques, chance de drenar Vida e envenenar o alvo.", "Maldicao", "~", "curse", true, SkillTarget.Self, ElementType.Poison, 0,
            (_, _, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.40, TriggeredEffects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.85, DurationTurns = 2, Potency = 0.10 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 8 }] }]),
        new("Praga do Eclipse", "Maldicao em area que causa dano sombrio, Queimadura e Veneno.", "Maldicao", "~", "curse", false, SkillTarget.AllEnemies, ElementType.Shadow, 24,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.75, DurationTurns = 3, Potency = 0.11 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.65, DurationTurns = 2, Potency = 0.10 }]),
        new("Sombra Viva", "Invoca um Espectro Devorador que luta ao seu lado por 4 turnos!", "Invocacao", "&", "summon", false, SkillTarget.Self, ElementType.Shadow, 25,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Espectro Devorador", ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DurationTurns = 4, Element = ElementType.Shadow, DamageType = DamageType.Magical }]),
        new("Banquete de Almas", "Dano sombrio em todos os inimigos drenando 42% do dano total em Vida!", "Devorador", "%", "devour", false, SkillTarget.AllEnemies, ElementType.Shadow, 27,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.26 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.42 }]),
        new("Rei Devorador", "85% de chance de ROUBAR tecnica inimiga + dano massivo + atraso BTA!", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 29,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.42 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.85 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -240 }]),
        new("Forma do Abismo", "Transforma-se na Forma do Abismo (+46% poder sombrio e Escudo).", "Transformacao", "@", "transform", false, SkillTarget.Self, ElementType.Shadow, 31,
            (_, _, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma do Abismo", Percent = 0.46, DurationTurns = 4, Element = ElementType.Shadow }]),
        new("Colheita Macabra", "Execucao em area abaixo de 35% de Vida com Veneno letal.", "Execucao", "X", "curse", false, SkillTarget.AllEnemies, ElementType.Shadow, 33,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.36 * m, 2), Percent = 0.35, DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.85, DurationTurns = 3, Potency = 0.13 }]),
        new("Abismo Silencioso", "Dominio sombrio em area com Silencio, Cegueira e dreno vital.", "Maldicao", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Shadow, 36,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.48 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.70, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.40 }]),
        new("Apice: Devorador Supremo", "PEDRA ANGULAR LV.95: Dano abissal em area + 100% ROUBO DE TECNICA + Dreno Vital 50%!", "Pedra Angular", "#", "anomaly", false, SkillTarget.AllEnemies, ElementType.Shadow, 42,
            (s, m, _) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.68 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 1.0 }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.50 }])
    ];
}
