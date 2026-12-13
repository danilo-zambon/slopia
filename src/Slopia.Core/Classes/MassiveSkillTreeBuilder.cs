using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor determinístico da Teia de Habilidades (10×10 por classe × 2 = 200 nós).
/// - Carrega o script dedicado de cada uma das 36 classes (data/classes/scripts/{classId}.json)
/// - Mistura habilidades IGUAIS/canônicas (SignatureSkills do script) com habilidades BASEADAS 100% únicas
/// - Regra de Ouro de Raridade vs. Nível:
///     * RARIDADE (Comum → Anomalia) = determinada pela UNICIDADE E COMPLEXIDADE MECÂNICA do efeito (SkillComplexityEvaluator),
///       independentemente de a skill ser forte ou fraca em dano bruto!
///     * NÍVEL DE DESBLOQUEIO (RequiredLevel 1..98) = determinado pela FORÇA BRUTA (SkillPowerEvaluator — capacidade real de vencer combates)!
/// - Garante 200 nomes 100% únicos por personagem (zero duplicatas!).
/// </summary>
public static class MassiveSkillTreeBuilder
{
    public const int TreesPerCharacter = 2;
    public const int GridCols = 10;
    public const int GridRows = 10;
    public const int OriginCol = 4;
    public const int OriginRow = 4;
    public const int NodesPerTree = GridCols * GridRows; // 100
    public const int TotalNodesPerCharacter = TreesPerCharacter * NodesPerTree; // 200

    public const int BranchesPerTree = GridCols;
    public const int RowsPerTree = GridRows;
    public const int TargetPassivesPerTree = 60;
    public const int TargetActivesPerTree = 40;

    public const double AnomalyChancePerEligibleNode = 0.0007;

    private sealed record CandidateNodeSkill(
        SkillDefinition Skill,
        string SchoolTag,
        string IconSymbol,
        int PowerRating,
        int ComplexityRating,
        SkillRarity Rarity,
        int RequiredLevel,
        bool IsSignature,
        bool IsAnomaly);

    public static List<SkillTreeNode> BuildCharacter200NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int treeSeed = 1337)
    {
        var nodes = new List<SkillTreeNode>(TotalNodesPerCharacter);
        var isPureblood = birthClass.Id.Equals(specializedClass.Id, StringComparison.OrdinalIgnoreCase);

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var characterAnomalyAwarded = false;

        nodes.AddRange(BuildClass100NodeWeb(
            birthClass, treeSlot: 0, isPurebloodMastery: false,
            treeSeed: unchecked(treeSeed * 31 + 17),
            usedNames, ref characterAnomalyAwarded));

        nodes.AddRange(BuildClass100NodeWeb(
            specializedClass, treeSlot: 1, isPurebloodMastery: isPureblood,
            treeSeed: unchecked(treeSeed * 97 + 53),
            usedNames, ref characterAnomalyAwarded));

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

    public static int RingDistance(int col, int row) =>
        Math.Max(Math.Abs(col - OriginCol), Math.Abs(row - OriginRow));

    private static List<SkillTreeNode> BuildClass100NodeWeb(
        BaseClassDefinition cls,
        int treeSlot,
        bool isPurebloodMastery,
        int treeSeed,
        HashSet<string> usedNames,
        ref bool characterAnomalyAwarded)
    {
        var primaryStat = cls.PrimaryStats.Count > 0 ? cls.PrimaryStats[0] : StatKind.Str;
        var secondaryStat = cls.PrimaryStats.Count > 1 ? cls.PrimaryStats[1] : primaryStat;
        var prefix = isPurebloodMastery ? $"{cls.Id}_m" : cls.Id;
        var script = ResolveClassScript(cls);

        var starterRoot = !isPurebloodMastery ? cls.StarterTree.FirstOrDefault(n => n.ParentNodeId is null) : null;
        var starterChildren = !isPurebloodMastery
            ? cls.StarterTree.Where(n => n.ParentNodeId is not null).ToList()
            : [];

        if (starterRoot is not null) usedNames.Add(starterRoot.Skill.Name);
        foreach (var sc in starterChildren.Take(2)) usedNames.Add(sc.Skill.Name);

        var gridIds = new string[GridCols, GridRows];
        for (var y = 0; y < GridRows; y++)
        {
            for (var x = 0; x < GridCols; x++)
            {
                if (x == OriginCol && y == OriginRow && starterRoot is not null)
                    gridIds[x, y] = starterRoot.NodeId;
                else if (x == OriginCol + 1 && y == OriginRow && starterChildren.Count >= 1)
                    gridIds[x, y] = starterChildren[0].NodeId;
                else if (x == OriginCol && y == OriginRow + 1 && starterChildren.Count >= 2)
                    gridIds[x, y] = starterChildren[1].NodeId;
                else
                    gridIds[x, y] = $"{prefix}_x{x}_y{y}";
            }
        }

        // Lista de células da teia excluindo os 3 slots iniciais, ordenadas do centro (anel 0..5) para fora!
        var nonStarterCells = new List<(int X, int Y, int Ring, int Manhattan)>(NodesPerTree);
        for (var y = 0; y < GridRows; y++)
        {
            for (var x = 0; x < GridCols; x++)
            {
                if (x == OriginCol && y == OriginRow && starterRoot is not null) continue;
                if (x == OriginCol + 1 && y == OriginRow && starterChildren.Count >= 1) continue;
                if (x == OriginCol && y == OriginRow + 1 && starterChildren.Count >= 2) continue;

                var ring = RingDistance(x, y);
                var manhattan = Math.Abs(x - OriginCol) + Math.Abs(y - OriginRow);
                nonStarterCells.Add((x, y, ring, manhattan));
            }
        }

        var rng = new Random(treeSeed ^ ComputeDeterministicSeed(prefix));
        nonStarterCells.Sort((a, b) =>
        {
            var rCmp = a.Ring.CompareTo(b.Ring);
            if (rCmp != 0) return rCmp;
            var mCmp = a.Manhattan.CompareTo(b.Manhattan);
            if (mCmp != 0) return mCmp;
            return ((a.X * 17 + a.Y * 31) ^ treeSeed).CompareTo((b.X * 17 + b.Y * 31) ^ treeSeed);
        });

        // Gera permutação determinística de 144 pares (Ação × Epíteto) do script da classe
        var actions = script.Actions.Count > 0 ? script.Actions : ["Golpe", "Corte", "Técnica", "Pulso", "Foco", "Lâmina", "Impulso", "Postura", "Onda", "Selo", "Choque", "Ruptura"];
        var epithets = script.Epithets.Count > 0 ? script.Epithets : ["Marcial", "Arcano", "Veloz", "Soberano", "Feroz", "Supremo", "Ancestral", "Eterno", "Mortal", "Divino", "Sombrio", "Celeste"];
        var namePairs = new List<(int A, int E)>(actions.Count * epithets.Count);
        for (var a = 0; a < actions.Count; a++)
            for (var e = 0; e < epithets.Count; e++)
                namePairs.Add((a, e));
        for (var i = namePairs.Count - 1; i > 0; i--)
        {
            var swap = rng.Next(i + 1);
            (namePairs[i], namePairs[swap]) = (namePairs[swap], namePairs[i]);
        }
        var pairCursor = 0;

        // 1. Coleta primeiro TODAS as SignatureSkills (IGUAIS ao anime/jogo) do script da classe!
        var candidates = new List<CandidateNodeSkill>(nonStarterCells.Count);
        foreach (var sig in script.SignatureSkills)
        {
            if (candidates.Count >= nonStarterCells.Count)
                break;

            var uniqueName = ReserveUniqueName(sig.Name, cls.Name, usedNames, isPurebloodMastery);
            var clonedTags = new List<string>(sig.Tags);
            if (!clonedTags.Contains(cls.Id, StringComparer.OrdinalIgnoreCase)) clonedTags.Add(cls.Id);
            if (!clonedTags.Contains("assinatura", StringComparer.OrdinalIgnoreCase)) clonedTags.Add("assinatura");

            var cloned = new SkillDefinition
            {
                Id = $"sk_{prefix}_{sig.Id}",
                Name = uniqueName,
                Description = sig.Description,
                Kind = sig.Kind,
                Target = sig.Target,
                Element = sig.Element,
                MpCost = sig.MpCost,
                AtbCost = sig.Kind == SkillKind.Passive ? 0 : 1000,
                VisualFx = sig.VisualFx,
                Effects = [.. sig.Effects],
                Tags = clonedTags
            };

            var pwr = SkillPowerEvaluator.CalculatePower(cloned);
            var cmplx = SkillComplexityEvaluator.CalculateComplexity(cloned);
            var rarity = SkillComplexityEvaluator.DetermineRarity(cloned);
            var reqLvl = SkillPowerEvaluator.DetermineRequiredLevel(pwr);

            candidates.Add(new CandidateNodeSkill(
                cloned,
                script.SchoolLabel,
                PickIconForSkill(cloned, rarity, isSignature: true),
                pwr,
                cmplx,
                rarity,
                reqLvl,
                IsSignature: true,
                IsAnomaly: false));
        }

        // 1.5. Injeta 2 Obras-Primas de ALTÍSSIMA COMPLEXIDADE (Lendária & Mítica) exclusivas do perfil da classe,
        //      usando as mecânicas avançadas (Sentença Retardada, Voto Vinculativo, Roda da Adaptação, Inversão Causal,
        //      Eco Recursivo e Paradoxo de Domínio)!
        foreach (var complexSk in BuildComplexMasterpieceSkills(cls, script, primaryStat, secondaryStat, isPurebloodMastery, usedNames))
        {
            if (candidates.Count >= nonStarterCells.Count)
                break;

            var pwr = SkillPowerEvaluator.CalculatePower(complexSk);
            var cmplx = SkillComplexityEvaluator.CalculateComplexity(complexSk);
            var rarity = SkillComplexityEvaluator.DetermineRarity(complexSk);
            var reqLvl = SkillPowerEvaluator.DetermineRequiredLevel(pwr);

            candidates.Add(new CandidateNodeSkill(
                complexSk,
                script.SchoolLabel,
                PickIconForSkill(complexSk, rarity, isSignature: true),
                pwr,
                cmplx,
                rarity,
                reqLvl,
                IsSignature: true,
                IsAnomaly: false));
        }

        // 2. Preenche o restante da teia com habilidades BASEADAS no script da classe
        //    mantendo a proporção EXATA de 60% PASSIVAS / 40% ATIVAS por árvore (60 Passivas + 40 Ativas = 100 nós),
        //    intercaladas uniformemente do nível 1 ao nível 98 e espalhadas por TODAS as raridades!
        var starterPassiveCount = (starterRoot?.Skill.Kind == SkillKind.Passive ? 1 : 0)
                                  + starterChildren.Take(2).Count(sc => sc.Skill.Kind == SkillKind.Passive);
        var starterActiveCount = (starterRoot?.Skill.Kind == SkillKind.Active ? 1 : 0)
                                 + starterChildren.Take(2).Count(sc => sc.Skill.Kind == SkillKind.Active);

        var fixedPassives = starterPassiveCount + candidates.Count(c => c.Skill.Kind == SkillKind.Passive);
        var fixedActives = starterActiveCount + candidates.Count(c => c.Skill.Kind == SkillKind.Active);

        var remaining = nonStarterCells.Count - candidates.Count;
        var neededPassives = Math.Clamp(TargetPassivesPerTree - fixedPassives, 0, remaining);
        var neededActives = Math.Max(0, remaining - neededPassives);

        var passivesBuilt = 0;
        var activesBuilt = 0;

        for (var i = 0; i < remaining; i++)
        {
            var progress = remaining <= 1 ? 0.5 : (double)i / (remaining - 1); // 0.0 -> 1.0 (escala de força bruta!)
            var isAnomaly = false;
            if (!characterAnomalyAwarded && progress >= 0.72 && activesBuilt < neededActives && rng.NextDouble() < AnomalyChancePerEligibleNode * 2.5)
            {
                isAnomaly = true;
                characterAnomalyAwarded = true;
            }

            // Intercalação proporcional (Bresenham): distribui Ativas e Passivas igualmente em TODOS os níveis!
            bool shouldBePassive;
            if (isAnomaly)
            {
                shouldBePassive = false;
            }
            else if (passivesBuilt >= neededPassives)
            {
                shouldBePassive = false;
            }
            else if (activesBuilt >= neededActives)
            {
                shouldBePassive = true;
            }
            else
            {
                var targetPassivesSoFar = (int)Math.Round(((double)(i + 1) * neededPassives) / remaining);
                shouldBePassive = passivesBuilt < targetPassivesSoFar;
            }

            var stat = i % 3 == 0 ? secondaryStat : primaryStat;
            var seq = shouldBePassive ? passivesBuilt : activesBuilt;
            var cand = SynthesizeBasedSkill(
                cls, script, stat, secondaryStat, progress, seq, shouldBePassive, isAnomaly,
                isPurebloodMastery, actions, epithets, namePairs, ref pairCursor, usedNames, rng);
            candidates.Add(cand);

            if (cand.Skill.Kind == SkillKind.Passive) passivesBuilt++;
            else activesBuilt++;
        }

        // 3. Ordena TODOS os candidatos pela FORÇA BRUTA (PowerRating / RequiredLevel)
        //    para posicionar os mais fracos perto do centro (4,4) e os mais poderosos nas bordas!
        //    (Raridade continua livre em todas as camadas, guiada pela complexidade do efeito!)
        candidates.Sort((a, b) =>
        {
            var pCmp = a.PowerRating.CompareTo(b.PowerRating);
            if (pCmp != 0) return pCmp;
            return a.ComplexityRating.CompareTo(b.ComplexityRating);
        });

        var result = new List<SkillTreeNode>(NodesPerTree);

        // Adiciona os 3 nós iniciais (se não for árvore Maestria)
        if (starterRoot is not null)
        {
            var pwr = SkillPowerEvaluator.CalculatePower(starterRoot.Skill);
            var cmplx = SkillComplexityEvaluator.CalculateComplexity(starterRoot.Skill);
            var rarity = SkillComplexityEvaluator.DetermineRarity(starterRoot.Skill);
            var rootVisual = starterRoot.Skill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkillOrNull(
                starterRoot.Skill, extraSeed: treeSeed ^ (treeSlot * 911), rarity: rarity, isSignature: true);
            var rootSkillWithVisual = new SkillDefinition
            {
                Id = starterRoot.Skill.Id,
                Name = starterRoot.Skill.Name,
                Description = starterRoot.Skill.Description,
                Kind = starterRoot.Skill.Kind,
                Target = starterRoot.Skill.Target,
                Element = starterRoot.Skill.Element,
                MpCost = starterRoot.Skill.MpCost,
                AtbCost = starterRoot.Skill.AtbCost,
                VisualFx = starterRoot.Skill.VisualFx,
                Visual = rootVisual,
                Effects = starterRoot.Skill.Effects,
                Tags = starterRoot.Skill.Tags
            };
            result.Add(new SkillTreeNode
            {
                NodeId = starterRoot.NodeId,
                ClassId = cls.Id,
                Tier = 1,
                RequiredLevel = 1,
                ParentNodeId = null,
                ParentNodeIds = [],
                Skill = rootSkillWithVisual,
                Rarity = rarity,
                MaxRank = MaxRankForRarity(rarity),
                TreeSlot = treeSlot,
                BranchIndex = OriginCol,
                RowIndex = OriginRow,
                BranchName = string.Empty,
                InspirationTag = $"{cls.Name} | Assinatura",
                IconSymbol = "+",
                PowerRating = pwr,
                ComplexityRating = cmplx,
                IsRareAnomaly = false,
                IsSignatureSkill = true
            });
        }

        if (starterChildren.Count >= 1)
        {
            var pIds = ResolveWebParents(gridIds, OriginCol + 1, OriginRow);
            result.Add(CreateStarterChildNode(starterChildren[0], cls, treeSlot, OriginCol + 1, OriginRow, pIds));
        }

        if (starterChildren.Count >= 2)
        {
            var pIds = ResolveWebParents(gridIds, OriginCol, OriginRow + 1);
            result.Add(CreateStarterChildNode(starterChildren[1], cls, treeSlot, OriginCol, OriginRow + 1, pIds));
        }

        // Mapeia os candidatos ordenados por força para as células ordenadas por distância do centro!
        for (var idx = 0; idx < nonStarterCells.Count && idx < candidates.Count; idx++)
        {
            var (x, y, ring, _) = nonStarterCells[idx];
            var cand = candidates[idx];
            var nodeId = gridIds[x, y];
            var parentIds = ResolveWebParents(gridIds, x, y);
            var primaryParent = parentIds.Count > 0 ? parentIds[0] : null;

            // Garante Id único e planta de sprite/efeito ÚNICA gerada no momento da criação da habilidade!
            var baseFinalSkill = new SkillDefinition
            {
                Id = $"sk_{nodeId}",
                Name = cand.Skill.Name,
                Description = cand.Skill.Description,
                Kind = cand.Skill.Kind,
                Target = cand.Skill.Target,
                Element = cand.Skill.Element,
                MpCost = cand.Skill.MpCost,
                AtbCost = cand.Skill.AtbCost,
                VisualFx = cand.Skill.VisualFx,
                Effects = cand.Skill.Effects,
                Tags = cand.Skill.Tags
            };
            var uniqueVisual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(
                baseFinalSkill,
                extraSeed: treeSeed ^ (idx * 7919) ^ (treeSlot * 104729),
                rarity: cand.Rarity,
                isSignature: cand.IsSignature,
                isAnomaly: cand.IsAnomaly);
            var finalSkill = new SkillDefinition
            {
                Id = baseFinalSkill.Id,
                Name = baseFinalSkill.Name,
                Description = baseFinalSkill.Description,
                Kind = baseFinalSkill.Kind,
                Target = baseFinalSkill.Target,
                Element = baseFinalSkill.Element,
                MpCost = baseFinalSkill.MpCost,
                AtbCost = baseFinalSkill.AtbCost,
                VisualFx = baseFinalSkill.VisualFx,
                Visual = uniqueVisual,
                Effects = baseFinalSkill.Effects,
                Tags = baseFinalSkill.Tags
            };

            var tier = Math.Clamp((cand.RequiredLevel / 20) + 1, 1, 5);
            var tagLabel = cand.IsAnomaly
                ? "Anomalia Proibida"
                : (cand.IsSignature ? $"{cls.Name} | Assinatura" : $"{cls.Name} | {cand.SchoolTag}");

            result.Add(new SkillTreeNode
            {
                NodeId = nodeId,
                ClassId = cls.Id,
                Tier = tier,
                RequiredLevel = cand.RequiredLevel,
                ParentNodeId = primaryParent,
                ParentNodeIds = parentIds,
                Skill = finalSkill,
                Rarity = cand.Rarity,
                MaxRank = MaxRankForRarity(cand.Rarity),
                TreeSlot = treeSlot,
                BranchIndex = x,
                RowIndex = y,
                BranchName = string.Empty,
                InspirationTag = tagLabel,
                IconSymbol = cand.IconSymbol,
                PowerRating = cand.PowerRating,
                ComplexityRating = cand.ComplexityRating,
                IsRareAnomaly = cand.IsAnomaly,
                IsSignatureSkill = cand.IsSignature
            });
        }

        return result;
    }

    private static CandidateNodeSkill SynthesizeBasedSkill(
        BaseClassDefinition cls,
        ClassScriptDefinition script,
        StatKind stat,
        StatKind secStat,
        double powerProgress, // 0.0 (nível 1) .. 1.0 (nível 98)
        int seq,
        bool buildPassive,
        bool isAnomaly,
        bool isPurebloodMastery,
        IReadOnlyList<string> actions,
        IReadOnlyList<string> epithets,
        List<(int A, int E)> namePairs,
        ref int pairCursor,
        HashSet<string> usedNames,
        Random rng)
    {
        var elems = script.Elements.Count > 0 ? script.Elements : (cls.PreferredElements.Count > 0 ? cls.PreferredElements : [ElementType.Physical]);
        var elem = elems[(seq + (int)(powerProgress * 10)) % elems.Count];
        var dmgType = script.PrimaryDamageType;

        if (isAnomaly)
        {
            var anomIdx = rng.Next(4);
            var (aName, aDesc, aFx, aTarget, aElem, aEffects) = anomIdx switch
            {
                0 => ("Paradoxo da Usurpação Proibida", "ANOMALIA: Inverte a posse de Domínios inimigos (ou estende aliado +2t com 1.65x dano), rouba técnica e gira Roda da Adaptação!",
                    "anomaly", SkillTarget.AllEnemies, ElementType.Arcane,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.PhaseShiftRule, ScalingStat = stat, Multiplier = 1.90, Percent = 0.22, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                        new() { Op = EffectOp.AdaptiveWheel, DurationTurns = 5, Percent = 0.50, Element = ElementType.Arcane },
                        new() { Op = EffectOp.StealSkill, Chance = 0.95 }
                    }),
                1 => ("Roda da Quimera Adaptativa", "ANOMALIA: Ativa Roda da Adaptação (-50% dano elemental + cura 12%/giro), Eco Recursivo x2 e invoca Dragão Astral!",
                    "transform", SkillTarget.Self, ElementType.Holy,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.AdaptiveWheel, DurationTurns = 5, Percent = 0.50, Element = ElementType.Holy },
                        new() { Op = EffectOp.EchoLoop, DurationTurns = 2, Percent = 0.75, Element = ElementType.Holy },
                        new() { Op = EffectOp.Summon, SummonName = "Dragão Astral", ScalingStat = stat, Multiplier = 1.65, DurationTurns = 5, Element = ElementType.Arcane, DamageType = DamageType.Magical }
                    }),
                2 => ("Sentença Causal do Fim dos Tempos", "ANOMALIA: Inverte debuffs/buffs/HP/BTA com o alvo, imprime Sentença Retardada (90% dano acumulado) e congela o tempo!",
                    "anomaly", SkillTarget.SingleEnemy, ElementType.Shadow,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.FateSwap, Percent = 0.55, Element = ElementType.Shadow },
                        new() { Op = EffectOp.DelayedJudgment, SealName = "Sentença do Fim", ScalingStat = stat, Multiplier = 1.65, Percent = 0.90, DurationTurns = 2, Element = ElementType.Shadow },
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.75, DurationTurns = 2 }
                    }),
                _ => ("Voto do Soberano de Duas Faces", "ANOMALIA: Voto Vinculativo extremo (+55% dano/+25% Crit/sem cura), Eco Recursivo x2 e Ruptura de Domínio!",
                    "anomaly", SkillTarget.AllEnemies, ElementType.Holy,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.NoHealDoublePower, DurationTurns = 4, Potency = 0.55, Element = ElementType.Holy },
                        new() { Op = EffectOp.EchoLoop, DurationTurns = 2, Percent = 0.75, Element = ElementType.Holy },
                        new() { Op = EffectOp.DomainBreak, ScalingStat = stat, Multiplier = 1.95, DamageType = dmgType, Element = ElementType.Holy }
                    })
            };

            var finalAnomName = ReserveUniqueName(aName, cls.Name, usedNames, isPurebloodMastery);
            var skill = new SkillDefinition
            {
                Id = $"anom_{seq}",
                Name = finalAnomName,
                Description = aDesc,
                Kind = SkillKind.Active,
                Target = aTarget,
                Element = aElem,
                MpCost = 30,
                AtbCost = 1000,
                VisualFx = aFx,
                Effects = aEffects,
                Tags = [cls.Id, "anomalia", script.SchoolLabel.ToLowerInvariant()]
            };
            var anomPwr = Math.Max(140, SkillPowerEvaluator.CalculatePower(skill));
            var anomCmplx = SkillComplexityEvaluator.CalculateComplexity(skill);
            return new CandidateNodeSkill(skill, "Anomalia", "!", anomPwr, anomCmplx, SkillRarity.Anomalia, SkillPowerEvaluator.DetermineRequiredLevel(anomPwr), false, true);
        }

        // Escolhe nome 100% único do vocabulário temático da classe
        var name = PickUniqueThematicName(actions, epithets, isPurebloodMastery, namePairs, ref pairCursor, usedNames, cls.Name);

        // Escala de FORÇA BRUTA baseada exclusivamente na progressão de nível (0.75 -> 4.45!)
        // Note que a COMPLEXIDADE (que define a raridade!) é independente de powerProgress!
        var rawMult = Math.Round(0.75 + (powerProgress * 3.70), 2);
        var midMult = Math.Round(0.65 + (powerProgress * 2.50), 2);
        var lowMult = Math.Round(0.55 + (powerProgress * 1.55), 2);

        var summonName = script.Summons.Count > 0 ? script.Summons[seq % script.Summons.Count] : $"Espírito de {cls.Name}";
        var formName = script.Transforms.Count > 0 ? script.Transforms[seq % script.Transforms.Count] : $"Despertar de {cls.Name}";
        var domName = script.Domains.Count > 0 ? script.Domains[seq % script.Domains.Count] : $"Domínio de {cls.Name}";

        // Variedade rica de famílias mecânicas (separadas em Passivas e Ativas para garantir exatamente 60% Passivas / 40% Ativas
        // bem distribuídas por TODAS as raridades e TODOS os níveis!):
        SkillDefinition built;
        if (buildPassive)
        {
            built = BuildBasedPassive(name, cls, script, stat, secStat, elem, dmgType, summonName, powerProgress, seq);
        }
        else
        {
            var pattern = seq % 21;
            built = pattern switch
            {
            // [SIMPLES — Poder bruto puro: Comum/Incomum mesmo no Lv 80+!]
            0 => MakeSkill(name, $"Golpe direto de {cls.Name} escalado em {PtBrLabels.FormatStat(stat)} com puro poder bruto de {PtBrLabels.FormatElement(elem)}.",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 6 + (int)(powerProgress * 22), "slash",
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = rawMult, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            1 => MakeSkill(name, $"Onda ampla de {cls.Name} que atinge todos os inimigos com força direta de {PtBrLabels.FormatElement(elem)}.",
                SkillKind.Active, SkillTarget.AllEnemies, elem, 10 + (int)(powerProgress * 24), "fire",
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(rawMult * 0.72, 2), DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            2 => MakeSkill(name, $"Restauração direta de {cls.Name} focada em recuperar alta quantidade de Vida.",
                SkillKind.Active, powerProgress > 0.55 ? SkillTarget.AllAllies : SkillTarget.SingleAlly, ElementType.Holy, 8 + (int)(powerProgress * 18), "heal",
                [new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Clamp(Math.Round(rawMult * 0.85, 2), 0.70, 3.60), Element = ElementType.Holy }], cls.Id, script.SchoolLabel),

            3 => MakeSkill(name, $"Barreira sólida de {cls.Name} que ergue um escudo protetor resistente.",
                SkillKind.Active, powerProgress > 0.65 ? SkillTarget.AllAllies : SkillTarget.Self, elem, 8 + (int)(powerProgress * 18), "shield",
                [new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Clamp(Math.Round(rawMult * 0.92, 2), 0.75, 3.45), DurationTurns = 3, Element = elem }], cls.Id, script.SchoolLabel),

            4 => MakeSkill(name, $"Golpe elemental de {cls.Name} que causa dano direto e aplica {(elem == ElementType.Ice ? "Lentidão" : "Queimadura")}.",
                SkillKind.Active, powerProgress >= 0.64 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 9 + (int)(powerProgress * 20), elem == ElementType.Ice ? "ice" : "fire",
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = midMult, DamageType = dmgType, Element = elem },
                 new() { Op = EffectOp.ApplyStatus, Status = elem == ElementType.Ice ? StatusEffectKind.Slow : StatusEffectKind.Burn, Chance = 0.70, DurationTurns = 3, Potency = 0.12 }], cls.Id, script.SchoolLabel),

            5 => MakeSkill(name, $"Toque drenante de {cls.Name}: converte 32% do dano causado em cura própria.",
                SkillKind.Active, powerProgress >= 0.64 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 9 + (int)(powerProgress * 20), "devour",
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = midMult, DamageType = dmgType, Element = elem },
                 new() { Op = EffectOp.Lifesteal, Percent = 0.32 }], cls.Id, script.SchoolLabel),

            // [TÁTICAS — Complexidade Rara]
            6 => MakeSkill(name, $"Quebra-guarda de {cls.Name}: estilhaça DEF/MDEF inimiga (-30%) e gera +1 {cls.ResourceName}.",
                SkillKind.Active, powerProgress >= 0.64 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 10 + (int)(powerProgress * 18), "slash",
                [new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = midMult, Percent = 0.30, DurationTurns = 3, DamageType = dmgType, Element = elem },
                 new() { Op = EffectOp.GainCharge, Amount = 1, Element = elem }], cls.Id, script.SchoolLabel),

            7 => MakeSkill(name, $"Marca tática de {cls.Name}: expõe ponto vital (+34% dano recebido) e recua BTA inimigo.",
                SkillKind.Active, powerProgress >= 0.65 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 9 + (int)(powerProgress * 16), "mark",
                [new() { Op = EffectOp.MarkTarget, Potency = 0.34, DurationTurns = 3 },
                 new() { Op = EffectOp.AtbShift, Delta = -160 - (int)(powerProgress * 220) }], cls.Id, script.SchoolLabel),

            8 => MakeSkill(name, $"Combo múltiplo de {cls.Name}: desfere {(powerProgress > 0.55 ? 4 : 3)} impactos rápidos de {PtBrLabels.FormatElement(elem)}.",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 11 + (int)(powerProgress * 18), "slash",
                [new() { Op = EffectOp.CloneStrike, ScalingStat = stat, Multiplier = Math.Round(lowMult * 0.75, 2), Count = powerProgress > 0.55 ? 4 : 3, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            9 => MakeSkill(name, $"Descarga em cadeia de {cls.Name} ricocheteando entre {(powerProgress > 0.55 ? 4 : 3)} inimigos.",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 11 + (int)(powerProgress * 18), "lightning",
                [new() { Op = EffectOp.ChainBounce, ScalingStat = stat, Multiplier = Math.Round(lowMult * 0.78, 2), Count = powerProgress > 0.55 ? 4 : 3, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            10 => MakeSkill(name, $"Postura reativa de {cls.Name}: apara o próximo ataque, contra-ataca e gera +1 {cls.ResourceName}.",
                SkillKind.Active, SkillTarget.Self, elem, 10 + (int)(powerProgress * 16), "counter",
                [new() { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = midMult, DurationTurns = 2, Element = elem },
                 new() { Op = EffectOp.GainCharge, Amount = powerProgress >= 0.70 ? 2 : 1, Element = elem }], cls.Id, script.SchoolLabel),

            11 => MakeSkill(name, $"Escudo espelhado de {cls.Name}: devolve {26 + (int)(powerProgress * 26)}% do dano ao agressor.",
                SkillKind.Active, powerProgress >= 0.68 ? SkillTarget.AllAllies : SkillTarget.Self, elem, 10 + (int)(powerProgress * 16), "shield",
                [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = Math.Round(0.26 + powerProgress * 0.26, 2), DurationTurns = 3, Element = elem }], cls.Id, script.SchoolLabel),

            12 => MakeSkill(name, $"Liberação de {cls.ResourceName}: consome cargas acumuladas para explosão concentrada de {cls.Name}!",
                SkillKind.Active, powerProgress > 0.65 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 12 + (int)(powerProgress * 18), "anomaly",
                [new() { Op = EffectOp.ConsumeCharge, ScalingStat = stat, Multiplier = Math.Round(midMult * 0.96, 2), DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            13 => MakeSkill(name, $"Detonação de estados de {cls.Name}: explode penalidades e marcas ativas no alvo!",
                SkillKind.Active, powerProgress >= 0.70 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 11 + (int)(powerProgress * 18), "meteor",
                [new() { Op = EffectOp.StatusDetonate, ScalingStat = stat, Multiplier = midMult, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            14 => MakeSkill(name, $"Execução letal de {cls.Name}: DOBRO de dano em inimigos abaixo de 40% Vida!",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 12 + (int)(powerProgress * 18), "slash",
                [new() { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = Math.Round(midMult * 1.05, 2), Percent = 0.40, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            15 => MakeSkill(name, $"Queima de Mana de {cls.Name}: drena Mana inimiga convertendo em dano.",
                SkillKind.Active, powerProgress >= 0.70 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 10 + (int)(powerProgress * 16), "devour",
                [new() { Op = EffectOp.ManaBurn, ScalingStat = stat, Multiplier = midMult, Amount = 16 + (int)(powerProgress * 30), Element = elem }], cls.Id, script.SchoolLabel),

            // [ÚNICAS / COMPLEXAS — Épica em QUALQUER faixa de poder!]
            16 => BuildClassSignatureFlavorSkill(name, cls, script, stat, secStat, elem, dmgType, lowMult, midMult, summonName, powerProgress, seq),

            17 => MakeSkill(name, $"Pacto de risco de {cls.Name}: sacrifica 13% HP por impacto amplificado!",
                SkillKind.Active, powerProgress >= 0.72 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 11 + (int)(powerProgress * 16), "meteor",
                [new() { Op = EffectOp.BloodPact, ScalingStat = stat, Multiplier = Math.Round(midMult * 1.05, 2), Percent = 0.13, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            18 => MakeSkill(name, $"Troca tática de {cls.Name}: purifica penalidades, converte energia em dano e recupera Vida!",
                SkillKind.Active, powerProgress >= 0.72 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy, elem, 12 + (int)(powerProgress * 16), "domain",
                [new() { Op = EffectOp.EquivalentExchange, ScalingStat = stat, Multiplier = midMult, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel),

            19 => MakeSkill(name, $"Foco acelerado de {cls.Name}: adianta +{160 + (int)(powerProgress * 220)} BTA e amplifica {PtBrLabels.FormatStat(stat)}!",
                SkillKind.Active, powerProgress >= 0.68 ? SkillTarget.AllAllies : SkillTarget.Self, elem, 9 + (int)(powerProgress * 14), "chrono",
                [new() { Op = EffectOp.AtbShift, Delta = 160 + (int)(powerProgress * 220) },
                 new() { Op = EffectOp.StatMod, ScalingStat = stat, Percent = Math.Round(0.16 + powerProgress * 0.24, 2), DurationTurns = 3 }], cls.Id, script.SchoolLabel),

            _ => powerProgress >= 0.82
                ? MakeSkill(name, $"Expansão de Domínio de {cls.Name}: transforma a arena em [{domName}] aplicando [{PtBrLabels.FormatDomainRule(script.DefaultDomainRule)}]!",
                    SkillKind.Active, SkillTarget.AllEnemies, elem, 24, "domain",
                    [new() { Op = EffectOp.DomainExpand, DomainName = domName, DurationTurns = 5, Potency = Math.Round(0.24 + powerProgress * 0.12, 2), Element = elem, DomainRule = script.DefaultDomainRule, ArenaTheme = script.DefaultArenaTheme }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Despertar de {cls.Name}: assume [{formName}] (+{24 + (int)(powerProgress * 34)}% poder, Escudo e Aceleração)!",
                    SkillKind.Active, SkillTarget.Self, elem, 14 + (int)(powerProgress * 12), "transform",
                    [new() { Op = EffectOp.Transform, TransformName = formName, Percent = Math.Round(0.24 + powerProgress * 0.34, 2), DurationTurns = 4, Element = elem }], cls.Id, script.SchoolLabel)
            };
        }

        var pwr = SkillPowerEvaluator.CalculatePower(built);
        var cmplx = SkillComplexityEvaluator.CalculateComplexity(built);
        var rarity = SkillComplexityEvaluator.DetermineRarity(built);
        var reqLvl = SkillPowerEvaluator.DetermineRequiredLevel(pwr);

        return new CandidateNodeSkill(
            built,
            script.SchoolLabel,
            PickIconForSkill(built, rarity, isSignature: false),
            pwr,
            cmplx,
            rarity,
            reqLvl,
            IsSignature: false,
            IsAnomaly: false);
    }

    /// <summary>
    /// Gera habilidades BASEADAS diretamente na mecânica imersiva exclusiva da classe (Captura, Panteão, Armadilha, Antimagia, Invocação, Roubo, Tempo).
    /// </summary>
    private static SkillDefinition BuildClassSignatureFlavorSkill(
        string name, BaseClassDefinition cls, ClassScriptDefinition script, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, double lowMult, double midMult, string summonName, double progress, int seq)
    {
        if (script.CaptureMode != CaptureMode.None)
        {
            if (seq % 2 == 0)
            {
                var label = script.CaptureMode == CaptureMode.Beast ? "captura monstros enfraquecidos ou ao vencer" : "extrai a sombra de monstros derrotados";
                return MakeSkill(name, $"Técnica de {cls.Name}: {label} para lutar na sua equipe nas próximas batalhas!",
                    SkillKind.Active, SkillTarget.SingleEnemy, elem, 10 + (int)(progress * 10), "summon",
                    [new() { Op = EffectOp.CaptureMonster, CaptureMode = script.CaptureMode, Chance = Math.Round(0.65 + progress * 0.35, 2), Percent = Math.Round(0.28 + progress * 0.20, 2), Element = elem },
                     new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = lowMult, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel);
            }

            return MakeSkill(name, $"Comando de {cls.Name}: invoca um companheiro capturado/extraído (ou [{summonName}]) para a arena!",
                SkillKind.Active, SkillTarget.Self, elem, 11 + (int)(progress * 12), "summon",
                [new() { Op = EffectOp.SummonCaptured, CaptureMode = script.CaptureMode, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(lowMult, 0.75, 1.80), DurationTurns = progress > 0.55 ? 5 : 4, Element = elem, DamageType = dmgType }], cls.Id, script.SchoolLabel);
        }

        if (script.SignatureOps.Contains(EffectOp.DivineIntervention))
        {
            var aspect = (DeityAspect)(seq % 6);
            var deityName = aspect switch
            {
                DeityAspect.Sun => "Sol Invicto",
                DeityAspect.Mercy => "Deusa da Misericórdia",
                DeityAspect.Storm => "Senhor da Tempestade",
                DeityAspect.Aegis => "Titã da Égide",
                DeityAspect.Eclipse => "Juiz do Eclipse",
                _ => "Deus da Guerra"
            };
            var tgt = aspect is DeityAspect.Mercy or DeityAspect.Aegis or DeityAspect.War ? SkillTarget.AllAllies : SkillTarget.AllEnemies;
            return MakeSkill(name, $"Prece de {cls.Name}: invoca [{deityName}] ({PtBrLabels.FormatDeityAspect(aspect)})!",
                SkillKind.Active, tgt, elem, 13 + (int)(progress * 15), "heal",
                [new() { Op = EffectOp.DivineIntervention, DeityName = deityName, DeityAspect = aspect, ScalingStat = secStat, Multiplier = midMult, Element = elem }], cls.Id, script.SchoolLabel);
        }

        if (script.SignatureOps.Contains(EffectOp.SetTrap))
        {
            var trapKind = (TrapKind)(seq % 4);
            return MakeSkill(name, $"Armadilha de {cls.Name}: planta [{PtBrLabels.FormatTrapKind(trapKind)}] disparada quando o inimigo agir!",
                SkillKind.Active, SkillTarget.Self, elem, 10 + (int)(progress * 14), "shield",
                [new() { Op = EffectOp.SetTrap, TrapName = name, TrapKind = trapKind, ScalingStat = stat, Multiplier = midMult, DurationTurns = 3, Element = elem }], cls.Id, script.SchoolLabel);
        }

        if (script.SignatureOps.Contains(EffectOp.DomainBreak))
        {
            return MakeSkill(name, $"Ruptura de {cls.Name}: estilhaça qualquer Domínio ativo na arena e golpeia com força ampliada!",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 11 + (int)(progress * 14), "anomaly",
                [new() { Op = EffectOp.DomainBreak, ScalingStat = stat, Multiplier = midMult, DamageType = dmgType, Element = elem }], cls.Id, script.SchoolLabel);
        }

        if (script.SignatureOps.Contains(EffectOp.StealSkill))
        {
            return MakeSkill(name, $"Mimetismo de {cls.Name}: golpeia e tenta ROUBAR uma técnica ativa do inimigo!",
                SkillKind.Active, SkillTarget.SingleEnemy, elem, 10 + (int)(progress * 12), "devour",
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = lowMult, DamageType = dmgType, Element = elem },
                 new() { Op = EffectOp.StealSkill, Chance = Math.Round(0.55 + progress * 0.40, 2) }], cls.Id, script.SchoolLabel);
        }

        if (script.SignatureOps.Contains(EffectOp.TimeRewind))
        {
            return MakeSkill(name, $"Reversão temporal de {cls.Name}: rebobina ferimentos, purifica penalidades e adianta BTA!",
                SkillKind.Active, SkillTarget.Self, ElementType.Arcane, 12 + (int)(progress * 12), "chrono",
                [new() { Op = EffectOp.TimeRewind, Percent = Math.Round(0.22 + progress * 0.24, 2) },
                 new() { Op = EffectOp.AtbShift, Delta = 140 + (int)(progress * 160) }], cls.Id, script.SchoolLabel);
        }

        return MakeSkill(name, $"Invocação de {cls.Name}: conjura [{summonName}] na arena para lutar por {(progress > 0.55 ? 5 : 4)} turnos!",
            SkillKind.Active, SkillTarget.Self, elem, 12 + (int)(progress * 14), "summon",
            [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(lowMult, 0.75, 1.85), DurationTurns = progress > 0.55 ? 5 : 4, Element = elem, DamageType = dmgType }], cls.Id, script.SchoolLabel);
    }

    private static SkillDefinition BuildBasedPassive(
        string name, BaseClassDefinition cls, ClassScriptDefinition script, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, string summonName, double progress, int seq)
    {
        var pMult = Math.Round(0.75 + (progress * 3.60), 2);
        var pMid = Math.Round(0.65 + (progress * 2.55), 2);
        var pChance = Math.Round(0.34 + (progress * 0.64), 2);
        var pHighChance = Math.Round(0.46 + (progress * 0.54), 2);

        // 16 famílias de passivas tematicamente variadas cobrindo TODAS as raridades (Comum, Incomum, Rara, Épica)
        // e escalando suavemente de Nível 1 até Nível 98!
        return (seq % 16) switch
        {
            // [COMUNS — efeito simples e direto, podendo ser fortíssimas em níveis altos!]
            0 => MakeSkill(name, $"Passiva de {cls.Name}: ao acertar, {Math.Round(pChance * 100)}% de chance de golpe bônus direto de {PtBrLabels.FormatElement(elem)}.",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "slash",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = pChance,
                    TriggeredEffects = [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = pMult, DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel),

            1 => progress >= 0.36
                ? MakeSkill(name, $"Passiva de {cls.Name}: no início do turno, restaura +{12 + (int)(progress * 48)} Mana e ergue escudo protetor.",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "heal",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.RestoreMp, Amount = 12 + (int)(progress * 48) },
                                            new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(0.55 + (progress * 1.95), 2), DurationTurns = 3, Element = elem }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: no início do turno, restaura +{8 + (int)(progress * 38)} de Mana.",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "heal",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.RestoreMp, Amount = 8 + (int)(progress * 38) }] }], cls.Id, script.SchoolLabel),

            2 => MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, ergue escudo protetor escalado em {PtBrLabels.FormatStat(secStat)}.",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "shield",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = pChance,
                    TriggeredEffects = [new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Clamp(Math.Round(pMult * 0.95, 2), 0.70, 3.45), DurationTurns = 3, Element = elem }] }], cls.Id, script.SchoolLabel),

            3 => MakeSkill(name, $"Passiva de {cls.Name}: ao acertar crítico, recupera Vida instantaneamente.",
                SkillKind.Passive, SkillTarget.Self, ElementType.Holy, 0, "heal",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = pHighChance,
                    TriggeredEffects = [new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Clamp(Math.Round(pMult * 0.95, 2), 0.70, 3.65), Element = ElementType.Holy }] }], cls.Id, script.SchoolLabel),

            // [INCOMUNS — utilidade tática de ritmo, atributo, cargas e status!]
            4 => progress >= 0.36
                ? MakeSkill(name, $"Passiva de {cls.Name}: no início do turno, acumula +{(progress >= 0.70 ? 2 : 1)} {cls.ResourceName} e cura parte da Vida.",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "charge",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.GainCharge, Amount = progress >= 0.70 ? 2 : 1, Element = elem },
                                            new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Round(0.55 + (progress * 1.95), 2), Element = ElementType.Holy }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: no início do turno, chance de acumular +1 {cls.ResourceName}.",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "charge",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.GainCharge, Amount = 1, Element = elem }] }], cls.Id, script.SchoolLabel),

            5 => progress >= 0.36
                ? MakeSkill(name, $"Passiva de {cls.Name}: ao crítico, adianta +{160 + (int)(progress * 260)} BTA e desfere golpe adicional!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "chrono",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.AtbShift, Delta = 160 + (int)(progress * 260) },
                                            new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(0.55 + (progress * 1.90), 2), DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: ao crítico, adianta +{140 + (int)(progress * 220)} na barra BTA!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "chrono",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = pHighChance,
                        TriggeredEffects = [new() { Op = EffectOp.AtbShift, Delta = 140 + (int)(progress * 220) }] }], cls.Id, script.SchoolLabel),

            6 => progress >= 0.36
                ? MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, amplifica +{16 + (int)(progress * 24)}% {PtBrLabels.FormatStat(stat)} e ergue escudo!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "transform",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = pChance,
                        TriggeredEffects = [new() { Op = EffectOp.StatMod, ScalingStat = stat, Percent = Math.Round(0.16 + progress * 0.24, 2), DurationTurns = 3 },
                                            new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(0.55 + (progress * 1.95), 2), DurationTurns = 3, Element = elem }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, amplifica +{14 + (int)(progress * 24)}% {PtBrLabels.FormatStat(stat)} por 3 turnos!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "transform",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = pChance,
                        TriggeredEffects = [new() { Op = EffectOp.StatMod, ScalingStat = stat, Percent = Math.Round(0.14 + progress * 0.24, 2), DurationTurns = 3 }] }], cls.Id, script.SchoolLabel),

            7 => progress >= 0.36
                ? MakeSkill(name, $"Passiva de {cls.Name}: ao acertar, aplica {(elem == ElementType.Ice ? "Lentidão" : "Queimadura")} e causa dano elemental bônus!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, elem == ElementType.Ice ? "ice" : "fire",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = pChance,
                        TriggeredEffects = [new() { Op = EffectOp.ApplyStatus, Status = elem == ElementType.Ice ? StatusEffectKind.Slow : StatusEffectKind.Burn, Chance = 0.80, DurationTurns = 3, Potency = Math.Round(0.10 + progress * 0.10, 2) },
                                            new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(0.55 + (progress * 1.90), 2), DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: ao acertar, aplica {(elem == ElementType.Ice ? "Lentidão" : "Queimadura")} contínua no alvo.",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, elem == ElementType.Ice ? "ice" : "fire",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = pChance,
                        TriggeredEffects = [new() { Op = EffectOp.ApplyStatus, Status = elem == ElementType.Ice ? StatusEffectKind.Slow : StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 3, Potency = Math.Round(0.08 + progress * 0.10, 2) }] }], cls.Id, script.SchoolLabel),

            // [RARAS — efeitos interativos táticos de classe!]
            8 => MakeSkill(name, $"Passiva de {cls.Name}: ao acertar, estilhaça -{22 + (int)(progress * 20)}% da armadura inimiga!",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "slash",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = pChance,
                    TriggeredEffects = progress >= 0.45
                        ? [new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = pMid, Percent = Math.Round(0.24 + progress * 0.20, 2), DurationTurns = 3, DamageType = dmgType, Element = elem },
                           new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(0.45 + (progress * 1.35), 2), DamageType = dmgType, Element = elem }]
                        : [new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = pMid, Percent = Math.Round(0.22 + progress * 0.18, 2), DurationTurns = 3, DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel),

            9 => MakeSkill(name, $"Passiva de {cls.Name}: ao crítico, marca fraqueza no alvo (+{24 + (int)(progress * 20)}% dano de toda a equipe)!",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "mark",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = pHighChance,
                    TriggeredEffects = progress >= 0.40
                        ? [new() { Op = EffectOp.MarkTarget, Potency = Math.Round(0.24 + progress * 0.20, 2), DurationTurns = 3 },
                           new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(0.55 + (progress * 1.80), 2), DamageType = dmgType, Element = elem }]
                        : [new() { Op = EffectOp.MarkTarget, Potency = Math.Round(0.24 + progress * 0.18, 2), DurationTurns = 3 }] }], cls.Id, script.SchoolLabel),

            10 => MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, entra em Contra-Postura revidando automaticamente!",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "counter",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = pChance,
                    TriggeredEffects = progress >= 0.45
                        ? [new() { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = pMid, DurationTurns = 2, Element = elem },
                           new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(0.50 + (progress * 1.65), 2), DurationTurns = 3, Element = elem }]
                        : [new() { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = pMid, DurationTurns = 2, Element = elem }] }], cls.Id, script.SchoolLabel),

            11 => MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, ergue Escudo Refletor devolvendo {24 + (int)(progress * 26)}% ao agressor!",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "shield",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = pChance,
                    TriggeredEffects = progress >= 0.45
                        ? [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = Math.Round(0.24 + progress * 0.26, 2), DurationTurns = 3, Element = elem },
                           new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Round(0.50 + (progress * 1.65), 2), Element = ElementType.Holy }]
                        : [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = Math.Round(0.24 + progress * 0.24, 2), DurationTurns = 2, Element = elem }] }], cls.Id, script.SchoolLabel),

            12 => MakeSkill(name, $"Passiva de {cls.Name}: ao abater um inimigo, dispara cadeia elemental saltando entre inimigos restantes!",
                SkillKind.Passive, SkillTarget.Self, elem, 0, "lightning",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = pHighChance,
                    TriggeredEffects = [new() { Op = EffectOp.ChainBounce, ScalingStat = stat, Multiplier = Math.Round(pMid * 0.72, 2), Count = progress > 0.55 ? 4 : 3, DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel),

            // [ÉPICAS — gatilhos exclusivos e profundos da identidade da classe!]
            13 => script.CaptureMode != CaptureMode.None
                ? MakeSkill(name, $"Passiva de {cls.Name}: ao abater um inimigo, convoca automaticamente um companheiro capturado (ou [{summonName}])!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "summon",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = pHighChance,
                        TriggeredEffects = progress >= 0.65
                            ? [new() { Op = EffectOp.SummonCaptured, CaptureMode = script.CaptureMode, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(pMid * 0.85, 0.75, 2.20), DurationTurns = 5, Element = elem, DamageType = dmgType },
                               new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Round(pMid * 0.65, 2), Element = ElementType.Holy }]
                            : [new() { Op = EffectOp.SummonCaptured, CaptureMode = script.CaptureMode, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(pMid * 0.85, 0.75, 1.85), DurationTurns = 4, Element = elem, DamageType = dmgType }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: ao abater um inimigo, invoca [{summonName}] na arena por 4 turnos!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "summon",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = pHighChance,
                        TriggeredEffects = progress >= 0.65
                            ? [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(pMid * 0.85, 0.75, 2.20), DurationTurns = 5, Element = elem, DamageType = dmgType },
                               new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Round(pMid * 0.65, 2), Element = ElementType.Holy }]
                            : [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(pMid * 0.85, 0.75, 1.85), DurationTurns = 4, Element = elem, DamageType = dmgType }] }], cls.Id, script.SchoolLabel),

            14 => MakeSkill(name, $"Passiva de {cls.Name}: ao sofrer dano, rebobina {18 + (int)(progress * 26)}% da Vida perdida e purifica penalidades!",
                SkillKind.Passive, SkillTarget.Self, ElementType.Arcane, 0, "chrono",
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = Math.Round(0.30 + progress * 0.52, 2),
                    TriggeredEffects = progress >= 0.65
                        ? [new() { Op = EffectOp.TimeRewind, Percent = Math.Round(0.22 + progress * 0.24, 2) },
                           new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(pMid * 0.90, 2), DurationTurns = 3, Element = ElementType.Arcane }]
                        : [new() { Op = EffectOp.TimeRewind, Percent = Math.Round(0.18 + progress * 0.24, 2) }] }], cls.Id, script.SchoolLabel),

            _ => script.SignatureOps.Contains(EffectOp.SetTrap)
                ? MakeSkill(name, $"Passiva de {cls.Name}: no início do turno, posiciona Armadilha Oculta automática contra o próximo atacante!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "trap",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = Math.Round(0.30 + progress * 0.52, 2),
                        TriggeredEffects = progress >= 0.65
                            ? [new() { Op = EffectOp.SetTrap, TrapName = name, TrapKind = (TrapKind)(seq % 4), ScalingStat = stat, Multiplier = pMid, DurationTurns = 3, Element = elem },
                               new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(pMid * 0.70, 2), DurationTurns = 3, Element = elem }]
                            : [new() { Op = EffectOp.SetTrap, TrapName = name, TrapKind = (TrapKind)(seq % 4), ScalingStat = stat, Multiplier = pMid, DurationTurns = 3, Element = elem }] }], cls.Id, script.SchoolLabel)
                : MakeSkill(name, $"Passiva de {cls.Name}: ao crítico, executa Troca Equivalente purificando debuffs, causando dano e curando-se!",
                    SkillKind.Passive, SkillTarget.Self, elem, 0, "domain",
                    [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = pChance,
                        TriggeredEffects = progress >= 0.65
                            ? [new() { Op = EffectOp.EquivalentExchange, ScalingStat = stat, Multiplier = pMid, DamageType = dmgType, Element = elem },
                               new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(pMid * 0.65, 2), DamageType = dmgType, Element = elem }]
                            : [new() { Op = EffectOp.EquivalentExchange, ScalingStat = stat, Multiplier = pMid, DamageType = dmgType, Element = elem }] }], cls.Id, script.SchoolLabel)
        };
    }

    /// <summary>
    /// Gera 2 habilidades de altíssima complexidade exclusivas da classe (1 PASSIVA Lendária + 1 ATIVA Lendária/Mítica),
    /// garantindo que tanto Passivas quanto Ativas alcancem as raridades mais altas com mecânicas exclusivas e profundas!
    /// </summary>
    private static List<SkillDefinition> BuildComplexMasterpieceSkills(
        BaseClassDefinition cls,
        ClassScriptDefinition script,
        StatKind stat,
        StatKind secStat,
        bool isMastery,
        HashSet<string> usedNames)
    {
        var elem = script.Elements.Count > 0 ? script.Elements[0] : ElementType.Arcane;
        var dmgType = script.PrimaryDamageType;
        var list = new List<SkillDefinition>(2);

        // 1 PASSIVA Lendária/Mítica + 1 ATIVA Lendária/Mítica exclusivas do perfil da classe!
        var (legendaryPassive, mythicActive) = cls.Id.ToLowerInvariant() switch
        {
            "feiticeiro" => (
                MakeComplexPassive(ReserveUniqueName("Roda da Adaptação Contínua", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao sofrer dano, 65% de chance de ativar a Roda da Adaptação (5t): reduz -48% dano futuro daquele elemento, cura 12% HP e amplia +30% seu revide!",
                    ElementType.Holy, "domain", PassiveTriggerEvent.OnDamaged, 0.65,
                    [new() { Op = EffectOp.AdaptiveWheel, DurationTurns = 5, Percent = 0.48, Element = ElementType.Holy }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Paradoxo do Domínio Invertido", cls.Name, usedNames, isMastery),
                    "PARADOXO (3 RAMOS): Se houver Domínio inimigo, ROUBA sua posse (+2t)! Se aliado, 1.65x dano + Paralisia! Sem domínio, converte cargas em Escudo + Gravidade!",
                    SkillTarget.AllEnemies, ElementType.Arcane, 26, "anomaly",
                    [new() { Op = EffectOp.PhaseShiftRule, ScalingStat = stat, Multiplier = 1.65, Percent = 0.20, DamageType = dmgType, Element = ElementType.Arcane },
                     new() { Op = EffectOp.GainCharge, Amount = 2, Element = ElementType.Arcane }], cls.Id)
            ),

            "monge" or "guerreiro" or "barbaro" or "ceifador_serra" or "campeao_olimpo" => (
                MakeComplexPassive(ReserveUniqueName("Voto Instintivo do Poder", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao acertar crítico, 65% de chance de firmar Voto Vinculativo (3t): bloqueia curas em troca de +55% Dano, +25% Crítico e +2 Cargas/turno!",
                    elem, "transform", PassiveTriggerEvent.OnCrit, 0.65,
                    [new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.NoHealDoublePower, DurationTurns = 3, Potency = 0.55, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Pacto do Ceifador Absoluto", cls.Name, usedNames, isMastery),
                    "CONTRATO MÍTICO (4t): Sacrifica 22% HP -> Crítico Garantido ignorando Barreiras abaixo de 50% HP + Eco Recursivo repetindo sua próxima técnica sem gastar Mana!",
                    SkillTarget.Self, elem, 24, "anomaly",
                    [new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.AbsoluteExecution, DurationTurns = 4, Potency = 0.50, Element = elem },
                     new() { Op = EffectOp.EchoLoop, DurationTurns = 1, Percent = 0.70, Element = elem }], cls.Id)
            ),

            "guardiao" or "paladino" or "cacador_cinzas" => (
                MakeComplexPassive(ReserveUniqueName("Voto Reativo do Mártir", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao sofrer dano, 60% de chance de ativar Voto do Mártir (3t): absorve 40% do dano da equipe com Escudo Refletor 45% e Contra-Postura!",
                    elem, "shield", PassiveTriggerEvent.OnDamaged, 0.60,
                    [new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.MartyrShield, DurationTurns = 3, Potency = 0.45, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Roda da Égide Adaptativa", cls.Name, usedNames, isMastery),
                    "MÍTICA (5t): Adapta-se a cada elemento sofrido (-50% dano futuro + cura 12%/giro) e ativa Voto do Mártir protegendo a equipe inteira!",
                    SkillTarget.Self, ElementType.Holy, 26, "anomaly",
                    [new() { Op = EffectOp.AdaptiveWheel, DurationTurns = 5, Percent = 0.50, Element = ElementType.Holy },
                     new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.MartyrShield, DurationTurns = 3, Potency = 0.45, Element = ElementType.Holy }], cls.Id)
            ),

            "assassino" or "duelista_arcanos" or "necromante" or "cacador" or "lanca_aerea" => (
                MakeComplexPassive(ReserveUniqueName("Selo Automático da Sentença", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao acertar crítico, 70% de chance de imprimir Sentença Retardada (2t): grava 75% do dano aliado e detona ignorando Escudos!",
                    elem, "mark", PassiveTriggerEvent.OnCrit, 0.70,
                    [new() { Op = EffectOp.DelayedJudgment, SealName = "Sentença Crítica", ScalingStat = stat, Multiplier = 1.05, Percent = 0.75, DurationTurns = 2, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Sentença Inescapável do Abismo", cls.Name, usedNames, isMastery),
                    "MÍTICA: Planta Sentença Retardada (85% dano gravado, 1.5x se Marcado) e prepara Eco Recursivo para duplicar seu próximo combo sem gastar Mana!",
                    SkillTarget.SingleEnemy, elem, 24, "anomaly",
                    [new() { Op = EffectOp.DelayedJudgment, SealName = "Sentença do Abismo", ScalingStat = stat, Multiplier = 1.40, Percent = 0.85, DurationTurns = 2, Element = elem },
                     new() { Op = EffectOp.EchoLoop, DurationTurns = 1, Percent = 0.65, Element = elem }], cls.Id)
            ),

            "cronomante" or "ilusionista" or "alquimista" or "invocador_espiritos" or "ladino" => (
                MakeComplexPassive(ReserveUniqueName("Reflexo de Inversão Causal", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao sofrer dano, 55% de chance de disparar Inversão Causal: transfere debuffs para o atacante, rouba até 2 buffs dele e inverte BTA!",
                    elem, "chrono", PassiveTriggerEvent.OnDamaged, 0.55,
                    [new() { Op = EffectOp.FateSwap, Percent = 0.45, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Paradoxo do Destino Invertido", cls.Name, usedNames, isMastery),
                    "MÍTICA: Executa Inversão Causal completa (debuffs/buffs/HP/BTA) e ativa Eco Recursivo para repetir sua próxima magia sem custo de Mana!",
                    SkillTarget.SingleEnemy, elem, 24, "anomaly",
                    [new() { Op = EffectOp.FateSwap, Percent = 0.55, Element = elem },
                     new() { Op = EffectOp.EchoLoop, DurationTurns = 1, Percent = 0.70, Element = elem }], cls.Id)
            ),

            "mago" or "bardo" or "ninja" or "guerreiro_ki" or "espadachim_espiritual" or "xama" or "engenheiro_arcano" => (
                MakeComplexPassive(ReserveUniqueName("Eco Espiral do Abate", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao abater um inimigo, 85% de chance de armar Eco Recursivo: sua próxima habilidade ativa repete automaticamente com 70% poder e 0 MP!",
                    elem, "chrono", PassiveTriggerEvent.OnKill, 0.85,
                    [new() { Op = EffectOp.EchoLoop, DurationTurns = 1, Percent = 0.70, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Sobrecarga do Voto Relâmpago", cls.Name, usedNames, isMastery),
                    "CONTRATO MÍTICO (4t): Sofre +30% dano recebido em troca de +60% velocidade BTA, -50% custo de Mana em todas as skills e Eco Recursivo x2 pronto!",
                    SkillTarget.Self, elem, 22, "anomaly",
                    [new() { Op = EffectOp.BindingVow, VowKind = BindingVowKind.GlassCannonOverclock, DurationTurns = 4, Potency = 0.60, Element = elem },
                     new() { Op = EffectOp.EchoLoop, DurationTurns = 2, Percent = 0.65, Element = elem }], cls.Id)
            ),

            _ => (
                MakeComplexPassive(ReserveUniqueName("Roda da Convergência Passiva", cls.Name, usedNames, isMastery),
                    "PASSIVA LENDÁRIA: Ao sofrer dano, 60% de chance de girar a Roda da Adaptação (4t): reduz -48% dano futuro daquele elemento e cura +12% HP!",
                    elem, "domain", PassiveTriggerEvent.OnDamaged, 0.60,
                    [new() { Op = EffectOp.AdaptiveWheel, DurationTurns = 4, Percent = 0.48, Element = elem }], cls.Id),
                MakeComplexSkill(ReserveUniqueName("Paradoxo das Três Regras", cls.Name, usedNames, isMastery),
                    "MÍTICA (3 RAMOS): Rouba Domínio inimigo (+2t); OU amplifica Domínio aliado (1.65x + Paralisia); OU converte Cargas em Escudo Coletivo + Gravidade!",
                    SkillTarget.AllEnemies, elem, 24, "anomaly",
                    [new() { Op = EffectOp.PhaseShiftRule, ScalingStat = stat, Multiplier = 1.55, Percent = 0.20, DamageType = dmgType, Element = elem },
                     new() { Op = EffectOp.GainCharge, Amount = 2, Element = elem }], cls.Id)
            )
        };

        list.Add(legendaryPassive);
        list.Add(mythicActive);
        return list;
    }

    private static SkillDefinition MakeComplexPassive(
        string name, string desc, ElementType elem, string vfx, PassiveTriggerEvent triggerEvent, double chance,
        List<EffectOperation> triggered, string classId) => new()
        {
            Id = "tmp_complex_p",
            Name = name,
            Description = desc,
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = elem,
            MpCost = 0,
            AtbCost = 0,
            VisualFx = vfx,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = triggerEvent,
                    Chance = chance,
                    TriggeredEffects = triggered
                }
            ],
            Tags = [classId, "assinatura", "complexa"]
        };

    private static SkillDefinition MakeComplexSkill(
        string name, string desc, SkillTarget target, ElementType elem, int mp, string vfx,
        List<EffectOperation> effects, string classId) => new()
        {
            Id = "tmp_complex",
            Name = name,
            Description = desc,
            Kind = SkillKind.Active,
            Target = target,
            Element = elem,
            MpCost = mp,
            AtbCost = 1000,
            VisualFx = vfx,
            Effects = effects,
            Tags = [classId, "assinatura", "complexa"]
        };

    private static SkillDefinition MakeSkill(
        string name, string desc, SkillKind kind, SkillTarget target, ElementType elem, int mp, string vfx,
        List<EffectOperation> effects, string classId, string school) => new()
        {
            Id = "tmp",
            Name = name,
            Description = desc,
            Kind = kind,
            Target = kind == SkillKind.Passive ? SkillTarget.Self : target,
            Element = elem,
            MpCost = kind == SkillKind.Passive ? 0 : Math.Clamp(mp, 4, 82),
            AtbCost = kind == SkillKind.Passive ? 0 : 1000,
            VisualFx = vfx,
            Effects = effects,
            Tags = [classId, school.ToLowerInvariant()]
        };

    private static int MaxRankForRarity(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Mitica => 2,
        SkillRarity.Anomalia => 3,
        SkillRarity.Lendaria => 3,
        _ => 5
    };

    private static string PickIconForSkill(SkillDefinition skill, SkillRarity rarity, bool isSignature)
    {
        if (rarity == SkillRarity.Anomalia) return "!";
        if (rarity == SkillRarity.Mitica) return "#";
        if (skill.Effects.Any(e => e.Op is EffectOp.PhaseShiftRule or EffectOp.FateSwap)) return "?";
        if (skill.Effects.Any(e => e.Op is EffectOp.BindingVow or EffectOp.AdaptiveWheel or EffectOp.DelayedJudgment or EffectOp.EchoLoop)) return "%";
        if (skill.Effects.Any(e => e.Op == EffectOp.DomainExpand)) return "O";
        if (skill.Effects.Any(e => e.Op == EffectOp.DivineIntervention)) return "+";
        if (skill.Effects.Any(e => e.Op is EffectOp.CaptureMonster or EffectOp.SummonCaptured or EffectOp.Summon)) return "&";
        if (skill.Effects.Any(e => e.Op == EffectOp.Transform)) return "@";
        if (skill.Effects.Any(e => e.Op == EffectOp.SetTrap)) return "^";
        if (skill.Effects.Any(e => e.Op is EffectOp.CounterStance or EffectOp.ReflectShield)) return "#";
        if (skill.Kind == SkillKind.Passive) return ".";
        return isSignature ? "*" : "/";
    }

    private static string PickUniqueThematicName(
        IReadOnlyList<string> actions,
        IReadOnlyList<string> epithets,
        bool isPurebloodMastery,
        List<(int A, int E)> namePairs,
        ref int pairCursor,
        HashSet<string> usedNames,
        string className)
    {
        for (var tries = 0; tries < namePairs.Count; tries++)
        {
            var (aIdx, eIdx) = namePairs[pairCursor % namePairs.Count];
            pairCursor++;
            var candidate = $"{actions[aIdx]} {epithets[eIdx]}";
            if (isPurebloodMastery)
                candidate += " +";

            if (usedNames.Add(candidate))
                return candidate;
        }

        return ReserveUniqueName($"{actions[0]} {epithets[0]}", className, usedNames, isPurebloodMastery);
    }

    private static string ReserveUniqueName(string baseName, string className, HashSet<string> usedNames, bool isMastery)
    {
        var candidate = isMastery ? $"{baseName} +" : baseName;
        if (usedNames.Add(candidate))
            return candidate;

        string[] suffixes = ["II", "III", "IV", "Alfa", "Solar", "Astral", "Ancestral", "Soberano", "Eterno", "Supremo"];
        foreach (var s in suffixes)
        {
            var c = $"{baseName} {s}";
            if (usedNames.Add(c))
                return c;
        }

        var n = 2;
        while (true)
        {
            var c = $"{baseName} ({className[..Math.Min(3, className.Length)]} {n++})";
            if (usedNames.Add(c))
                return c;
        }
    }

    private static SkillTreeNode CreateStarterChildNode(
        SkillTreeNode st, BaseClassDefinition cls, int treeSlot, int x, int y, List<string> webParents)
    {
        var parents = new List<string>(webParents);
        if (!string.IsNullOrWhiteSpace(st.ParentNodeId) &&
            !parents.Contains(st.ParentNodeId, StringComparer.OrdinalIgnoreCase))
        {
            parents.Insert(0, st.ParentNodeId);
        }

        var pwr = SkillPowerEvaluator.CalculatePower(st.Skill);
        var cmplx = SkillComplexityEvaluator.CalculateComplexity(st.Skill);
        var rarity = SkillComplexityEvaluator.DetermineRarity(st.Skill);

        var childVisual = st.Skill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkillOrNull(
            st.Skill, extraSeed: (treeSlot * 911) ^ (x * 31) ^ (y * 97), rarity: rarity, isSignature: true);
        var childSkillWithVisual = new SkillDefinition
        {
            Id = st.Skill.Id,
            Name = st.Skill.Name,
            Description = st.Skill.Description,
            Kind = st.Skill.Kind,
            Target = st.Skill.Target,
            Element = st.Skill.Element,
            MpCost = st.Skill.MpCost,
            AtbCost = st.Skill.AtbCost,
            VisualFx = st.Skill.VisualFx,
            Visual = childVisual,
            Effects = st.Skill.Effects,
            Tags = st.Skill.Tags
        };

        return new SkillTreeNode
        {
            NodeId = st.NodeId,
            ClassId = cls.Id,
            Tier = 1,
            RequiredLevel = Math.Min(st.RequiredLevel, Math.Max(1, SkillPowerEvaluator.DetermineRequiredLevel(pwr))),
            ParentNodeId = parents.Count > 0 ? parents[0] : st.ParentNodeId,
            ParentNodeIds = parents,
            Skill = childSkillWithVisual,
            Rarity = rarity,
            MaxRank = MaxRankForRarity(rarity),
            TreeSlot = treeSlot,
            BranchIndex = x,
            RowIndex = y,
            BranchName = string.Empty,
            InspirationTag = $"{cls.Name} | Assinatura",
            IconSymbol = "*",
            PowerRating = pwr,
            ComplexityRating = cmplx,
            IsRareAnomaly = false,
            IsSignatureSkill = true
        };
    }

    private static List<string> ResolveWebParents(string[,] gridIds, int x, int y)
    {
        if (x == OriginCol && y == OriginRow)
            return [];

        var parents = new List<string>();
        var curRing = RingDistance(x, y);
        var dx = Math.Sign(OriginCol - x);
        var dy = Math.Sign(OriginRow - y);

        void AddIfValid(int px, int py)
        {
            if (px < 0 || px >= GridCols || py < 0 || py >= GridRows) return;
            var id = gridIds[px, py];
            if (!parents.Contains(id, StringComparer.OrdinalIgnoreCase))
                parents.Add(id);
        }

        if (dx != 0 && RingDistance(x + dx, y) < curRing) AddIfValid(x + dx, y);
        if (dy != 0 && RingDistance(x, y + dy) < curRing) AddIfValid(x, y + dy);
        if (dx != 0 && dy != 0 && RingDistance(x + dx, y + dy) < curRing) AddIfValid(x + dx, y + dy);

        if (curRing >= 2 && (x + y) % 2 == 0)
        {
            if (x > 0 && RingDistance(x - 1, y) == curRing && Math.Abs(x - 1 - OriginCol) < Math.Abs(x - OriginCol)) AddIfValid(x - 1, y);
            else if (x < GridCols - 1 && RingDistance(x + 1, y) == curRing && Math.Abs(x + 1 - OriginCol) < Math.Abs(x - OriginCol)) AddIfValid(x + 1, y);
            if (y > 0 && RingDistance(x, y - 1) == curRing && Math.Abs(y - 1 - OriginRow) < Math.Abs(y - OriginRow)) AddIfValid(x, y - 1);
            else if (y < GridRows - 1 && RingDistance(x, y + 1) == curRing && Math.Abs(y + 1 - OriginRow) < Math.Abs(y - OriginRow)) AddIfValid(x, y + 1);
        }

        if (parents.Count == 0) AddIfValid(x + dx, y + dy);
        return parents;
    }

    private static ClassScriptDefinition ResolveClassScript(BaseClassDefinition cls)
    {
        var loaded = ClassScriptRegistry.Default.GetOrNull(cls.Id);
        if (loaded is not null)
            return loaded;

        return new ClassScriptDefinition
        {
            ClassId = cls.Id,
            RoleSummary = cls.Lore,
            SchoolLabel = cls.Name,
            PrimaryDamageType = cls.PrimaryStats.Contains(StatKind.Mag) || cls.PrimaryStats.Contains(StatKind.Spr) ? DamageType.Magical : DamageType.Physical,
            Elements = cls.PreferredElements.Count > 0 ? [.. cls.PreferredElements] : [ElementType.Physical]
        };
    }
}
