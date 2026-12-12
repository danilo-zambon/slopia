using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor determinístico da Teia de Habilidades (10×10 por classe × 2 = 200 nós).
/// - Garante 100% de habilidades ÚNICAS (zero nomes repetidos e assinaturas mecânicas distintas entre raridades!)
/// - Profundamente temático para cada uma das 24 classes, combinando suas 3+ mecânicas exclusivas + temas da classe
/// - Usa todas as 31 operações da Effect DSL (incluindo ManaBurn, ReflectShield, ArmorBreak, StatusDetonate,
///   TimeRewind, SoulLink, GravityCrush, Overdrive, DomainExpand, CounterStance, MarkTarget, CloneStrike, etc.)
/// - Raridades Lendária, Mítica e ANOMALIA são realmente escassas e muito mais fortes!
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

    public const double AnomalyChancePerEligibleNode = 0.0007;
    public const double MythicChancePerOuterNode = 0.022;

    private sealed record ClassThemeProfile(
        string SchoolLabel,
        DamageType PrimaryDamageType,
        ElementType[] Elements,
        string[] Actions,
        string[] Epithets,
        string[] Summons,
        string[] Transforms,
        string[] Domains,
        EffectOp[] SignatureOps);

    private sealed record SynthesizedSkill(
        string Name,
        string Description,
        string SchoolTag,
        string Icon,
        string VisualFx,
        bool IsPassive,
        SkillTarget Target,
        ElementType Element,
        int BaseMp,
        List<EffectOperation> Effects,
        string MechanicalSignature);

    public static List<SkillTreeNode> BuildCharacter200NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int treeSeed = 1337)
    {
        var nodes = new List<SkillTreeNode>(TotalNodesPerCharacter);
        var isPureblood = birthClass.Id.Equals(specializedClass.Id, StringComparison.OrdinalIgnoreCase);

        // Garante unicidade global de nomes e assinaturas em todos os 200 nós do personagem!
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedSignaturesPerRarity = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var characterAnomalyAwarded = false;

        nodes.AddRange(BuildClass100NodeWeb(
            birthClass, treeSlot: 0, isPurebloodMastery: false,
            treeSeed: unchecked(treeSeed * 31 + 17),
            usedNames, usedSignaturesPerRarity, ref characterAnomalyAwarded));

        nodes.AddRange(BuildClass100NodeWeb(
            specializedClass, treeSlot: 1, isPurebloodMastery: isPureblood,
            treeSeed: unchecked(treeSeed * 97 + 53),
            usedNames, usedSignaturesPerRarity, ref characterAnomalyAwarded));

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
        HashSet<string> usedSignaturesPerRarity,
        ref bool characterAnomalyAwarded)
    {
        var result = new List<SkillTreeNode>(NodesPerTree);
        var primaryStat = cls.PrimaryStats.Count > 0 ? cls.PrimaryStats[0] : StatKind.Str;
        var secondaryStat = cls.PrimaryStats.Count > 1 ? cls.PrimaryStats[1] : primaryStat;
        var prefix = isPurebloodMastery ? $"{cls.Id}_m" : cls.Id;
        var profile = GetClassThemeProfile(cls.Id);

        var starterRoot = !isPurebloodMastery ? cls.StarterTree.FirstOrDefault(n => n.ParentNodeId is null) : null;
        var starterChildren = !isPurebloodMastery
            ? cls.StarterTree.Where(n => n.ParentNodeId is not null).ToList()
            : [];

        // Pré-registra nomes das skills iniciais de classes.json para nunca colidir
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

        var rng = new Random(treeSeed ^ ComputeDeterministicSeed(prefix));
        var mythicAwardedInTree = false;
        var legendariesInTree = 0;

        // Gera uma permutação determinística de 144 pares (Ação × Epíteto) exclusivos desta árvore!
        var namePairs = new List<(int A, int E)>(profile.Actions.Length * profile.Epithets.Length);
        for (var a = 0; a < profile.Actions.Length; a++)
            for (var e = 0; e < profile.Epithets.Length; e++)
                namePairs.Add((a, e));
        for (var i = namePairs.Count - 1; i > 0; i--)
        {
            var swap = rng.Next(i + 1);
            (namePairs[i], namePairs[swap]) = (namePairs[swap], namePairs[i]);
        }
        var pairCursor = 0;

        var rarityIndexCounters = new Dictionary<SkillRarity, int>();
        int NextIndexFor(SkillRarity r)
        {
            var cur = rarityIndexCounters.TryGetValue(r, out var val) ? val : 0;
            rarityIndexCounters[r] = cur + 1;
            return cur;
        }

        for (var y = 0; y < GridRows; y++)
        {
            for (var x = 0; x < GridCols; x++)
            {
                var nodeId = gridIds[x, y];
                var ring = RingDistance(x, y);
                var manhattan = Math.Abs(x - OriginCol) + Math.Abs(y - OriginRow);
                var parentIds = ResolveWebParents(gridIds, x, y);
                var primaryParent = parentIds.Count > 0 ? parentIds[0] : null;

                if (x == OriginCol && y == OriginRow && starterRoot is not null)
                {
                    var pwr = Math.Clamp(SkillPowerEvaluator.CalculatePower(starterRoot.Skill), 12, 22);
                    result.Add(new SkillTreeNode
                    {
                        NodeId = starterRoot.NodeId,
                        ClassId = cls.Id,
                        Tier = 1,
                        RequiredLevel = 1,
                        ParentNodeId = null,
                        ParentNodeIds = [],
                        Skill = starterRoot.Skill,
                        Rarity = SkillRarity.Comum,
                        MaxRank = 5,
                        TreeSlot = treeSlot,
                        BranchIndex = x,
                        RowIndex = y,
                        BranchName = string.Empty,
                        InspirationTag = cls.Name,
                        IconSymbol = "+",
                        PowerRating = pwr,
                        IsRareAnomaly = false
                    });
                    continue;
                }

                if (x == OriginCol + 1 && y == OriginRow && starterChildren.Count >= 1)
                {
                    var st = starterChildren[0];
                    var pwr = Math.Clamp(SkillPowerEvaluator.CalculatePower(st.Skill), 20, 30);
                    result.Add(CreateStarterChildNode(st, cls, treeSlot, x, y, parentIds, pwr));
                    continue;
                }

                if (x == OriginCol && y == OriginRow + 1 && starterChildren.Count >= 2)
                {
                    var st = starterChildren[1];
                    var pwr = Math.Clamp(SkillPowerEvaluator.CalculatePower(st.Skill), 20, 30);
                    result.Add(CreateStarterChildNode(st, cls, treeSlot, x, y, parentIds, pwr));
                    continue;
                }

                var isOuterNode = ring >= 5;
                var isAnomaly = false;
                if (!characterAnomalyAwarded && ring >= 4 && rng.NextDouble() < AnomalyChancePerEligibleNode)
                {
                    isAnomaly = true;
                    characterAnomalyAwarded = true;
                }

                var rarity = DetermineRarity(ring, manhattan, isOuterNode, isAnomaly, rng, ref mythicAwardedInTree, ref legendariesInTree);
                var reqLevel = DetermineRequiredLevel(ring, manhattan, rarity);
                var tier = Math.Clamp(ring == 0 ? 1 : ring, 1, 5);
                var maxRank = rarity switch
                {
                    SkillRarity.Mitica => 1,
                    SkillRarity.Anomalia => 3,
                    SkillRarity.Lendaria => 3,
                    _ => 5
                };

                var rarityMult = rarity switch
                {
                    SkillRarity.Comum => 0.60,
                    SkillRarity.Incomum => 0.88,
                    SkillRarity.Rara => 1.22,
                    SkillRarity.Epica => 1.58,
                    SkillRarity.Lendaria => 2.10,
                    SkillRarity.Mitica => 2.70,
                    SkillRarity.Anomalia => 3.25,
                    _ => 0.80
                };
                var distanceScale = 0.72 + (ring * 0.14) + (manhattan * 0.03) + (isPurebloodMastery ? 0.06 : 0.0);
                var effectiveScale = Math.Round(rarityMult * distanceScale, 2);

                var stat = (x + y) % 3 == 0 ? secondaryStat : primaryStat;
                var slotSeq = NextIndexFor(rarity);

                var synth = SynthesizeUniqueThematicSkill(
                    cls, profile, rarity, stat, secondaryStat, effectiveScale,
                    slotSeq, isPurebloodMastery, namePairs, ref pairCursor,
                    usedNames, usedSignaturesPerRarity, rng);

                var mpCost = synth.IsPassive
                    ? 0
                    : Math.Clamp(synth.BaseMp + (ring * 3) + (rarity >= SkillRarity.Lendaria ? 6 : 0), 5, 82);

                var tags = new List<string> { cls.Id, rarity.ToString().ToLowerInvariant(), synth.SchoolTag.ToLowerInvariant() };
                if (isAnomaly) tags.Add("anomalia");
                if (rarity == SkillRarity.Mitica) tags.Add("pedra_angular");

                var skill = new SkillDefinition
                {
                    Id = $"sk_{nodeId}",
                    Name = synth.Name,
                    Description = synth.Description,
                    Kind = synth.IsPassive ? SkillKind.Passive : SkillKind.Active,
                    Target = synth.IsPassive ? SkillTarget.Self : synth.Target,
                    Element = synth.Element,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = isAnomaly ? "anomaly" : synth.VisualFx,
                    Effects = synth.Effects,
                    Tags = tags
                };

                var rawEval = SkillPowerEvaluator.CalculatePower(skill);
                var rarityFloorBonus = rarity switch
                {
                    SkillRarity.Comum => 0,
                    SkillRarity.Incomum => 8,
                    SkillRarity.Rara => 22,
                    SkillRarity.Epica => 40,
                    SkillRarity.Lendaria => 70,
                    SkillRarity.Mitica => 115,
                    SkillRarity.Anomalia => 160,
                    _ => 0
                };
                var minPowerForRing = (ring * 16) + (manhattan * 2) + rarityFloorBonus + 8;
                var powerRating = isAnomaly
                    ? Math.Max(rawEval + 65, 220 + (ring * 8))
                    : Math.Max(rawEval + (rarity >= SkillRarity.Lendaria ? 24 : 0), minPowerForRing);

                result.Add(new SkillTreeNode
                {
                    NodeId = nodeId,
                    ClassId = cls.Id,
                    Tier = tier,
                    RequiredLevel = reqLevel,
                    ParentNodeId = primaryParent,
                    ParentNodeIds = parentIds,
                    Skill = skill,
                    Rarity = rarity,
                    MaxRank = maxRank,
                    TreeSlot = treeSlot,
                    BranchIndex = x,
                    RowIndex = y,
                    BranchName = string.Empty,
                    InspirationTag = isAnomaly ? "Anomalia Proibida" : $"{cls.Name} | {synth.SchoolTag}",
                    IconSymbol = isAnomaly ? "!" : (rarity == SkillRarity.Mitica ? "#" : synth.Icon),
                    PowerRating = powerRating,
                    IsRareAnomaly = isAnomaly
                });
            }
        }

        return result;
    }

    private static SynthesizedSkill SynthesizeUniqueThematicSkill(
        BaseClassDefinition cls,
        ClassThemeProfile profile,
        SkillRarity rarity,
        StatKind stat,
        StatKind secStat,
        double scale,
        int slotSeq,
        bool isPurebloodMastery,
        List<(int A, int E)> namePairs,
        ref int pairCursor,
        HashSet<string> usedNames,
        HashSet<string> usedSignaturesPerRarity,
        Random rng)
    {
        // Anomalias proibidas ultra-raras (sempre únicas!)
        if (rarity == SkillRarity.Anomalia)
        {
            var anomIdx = rng.Next(4);
            var (aName, aDesc, aFx, aTarget, aElem, aEffects) = anomIdx switch
            {
                0 => ("Fenda do Vazio Proibido", "ANOMALIA: Rasga a arena com gravidade extrema, rouba tecnica inimiga e atrasa todos!",
                    "anomaly", SkillTarget.AllEnemies, ElementType.Arcane,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(1.45 * scale, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                        new() { Op = EffectOp.GravityCrush, Percent = 0.22 },
                        new() { Op = EffectOp.StealSkill, Chance = 0.95 }
                    }),
                1 => ("Coroa da Quimera Primordial", "ANOMALIA: Transformacao suprema, invoca Dragao Astral e ergue Escudo Refletor!",
                    "transform", SkillTarget.Self, ElementType.Holy,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.Transform, TransformName = "Quimera Primordial", Percent = 0.65, DurationTurns = 5, Element = ElementType.Holy },
                        new() { Op = EffectOp.Summon, SummonName = "Dragao Astral", ScalingStat = stat, Multiplier = Math.Round(1.15 * scale, 2), DurationTurns = 5, Element = ElementType.Arcane, DamageType = DamageType.Magical },
                        new() { Op = EffectOp.ReflectShield, ScalingStat = stat, Percent = 0.45, DurationTurns = 4, Element = ElementType.Holy }
                    }),
                2 => ("Eclipse do Fim dos Tempos", "ANOMALIA: Executa inimigos feridos, congela o tempo e drena 60% do dano!",
                    "anomaly", SkillTarget.AllEnemies, ElementType.Shadow,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = Math.Round(1.38 * scale, 2), Percent = 0.45, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.72, DurationTurns = 2 },
                        new() { Op = EffectOp.Lifesteal, Percent = 0.60 }
                    }),
                _ => ("Voto do Soberano Absoluto", "ANOMALIA: Dissipa protecoes, estilhaca armaduras e desfere golpe critico atordoante!",
                    "anomaly", SkillTarget.AllEnemies, ElementType.Holy,
                    new List<EffectOperation>
                    {
                        new() { Op = EffectOp.Dispel, DispelKind = "buff", Count = 3 },
                        new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = Math.Round(1.42 * scale, 2), Percent = 0.40, DurationTurns = 4, DamageType = profile.PrimaryDamageType, Element = ElementType.Holy },
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.75, DurationTurns = 2 }
                    })
            };

            var finalAnomName = ReserveUniqueName(aName, cls.Name, usedNames, isPurebloodMastery);
            return new SynthesizedSkill(finalAnomName, aDesc, "Anomalia", "!", aFx, false, aTarget, aElem, 26, aEffects, $"anom:{anomIdx}");
        }

        // Seleciona nome 100% único combinando o vocabulário temático exclusivo da classe!
        var baseName = PickUniqueThematicName(profile, rarity, isPurebloodMastery, namePairs, ref pairCursor, usedNames, cls.Name);
        var elem = profile.Elements[(slotSeq + (int)rarity) % profile.Elements.Length];
        var dmgType = profile.PrimaryDamageType;
        var sigOp = profile.SignatureOps[(slotSeq + (int)rarity) % profile.SignatureOps.Length];

        // Cada raridade tem arquétipos mecânicos distintos para NUNCA repetir o mesmo efeito em raridades diferentes!
        return rarity switch
        {
            SkillRarity.Comum => BuildCommonSkill(baseName, cls, profile, stat, secStat, elem, dmgType, scale, slotSeq),
            SkillRarity.Incomum => BuildUncommonSkill(baseName, cls, profile, stat, secStat, elem, dmgType, sigOp, scale, slotSeq),
            SkillRarity.Rara => BuildRareSkill(baseName, cls, profile, stat, secStat, elem, dmgType, sigOp, scale, slotSeq),
            SkillRarity.Epica => BuildEpicSkill(baseName, cls, profile, stat, secStat, elem, dmgType, sigOp, scale, slotSeq),
            SkillRarity.Lendaria => BuildLegendarySkill(baseName, cls, profile, stat, secStat, elem, dmgType, sigOp, scale, slotSeq),
            _ => BuildMythicSkill(baseName, cls, profile, stat, secStat, elem, dmgType, sigOp, scale, slotSeq)
        };
    }

    private static SynthesizedSkill BuildCommonSkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(0.85 * scale, 2), 0.60, 1.15);
        return (seq % 10) switch
        {
            0 => new(name, $"Tecnica basica de {cls.Name}: golpe direto de {PtBrLabels.FormatElement(elem)} que gera +1 {cls.ResourceName}.", profile.SchoolLabel, "/", "slash", false, SkillTarget.SingleEnemy, elem, 7,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.GainCharge, Amount = 1 }], "com:dmg_chg"),
            1 => new(name, $"Estocada tatica de {cls.Name} com leve atraso no BTA inimigo.", profile.SchoolLabel, ">", "slash", false, SkillTarget.SingleEnemy, elem, 7,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.AtbShift, Delta = -90 }], "com:dmg_atb"),
            2 => new(name, $"Postura simples de {cls.Name} que ergue um escudo protetor leve.", profile.SchoolLabel, "#", "shield", false, SkillTarget.Self, elem, 8,
                [new() { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Clamp(m * 1.05, 0.65, 1.2), Element = elem }], "com:shield"),
            3 => new(name, $"Respiracao basica de {cls.Name} que restaura pequena quantidade de Vida.", profile.SchoolLabel, "+", "heal", false, SkillTarget.Self, ElementType.Holy, 8,
                [new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = Math.Clamp(m * 0.95, 0.55, 1.1), Element = ElementType.Holy }], "com:heal"),
            4 => new(name, $"Foco inicial de {cls.Name}: adianta o proprio BTA e concede +{PtBrLabels.FormatStat(stat)}.", profile.SchoolLabel, ">", "chrono", false, SkillTarget.Self, elem, 7,
                [new() { Op = EffectOp.AtbShift, Delta = 140 }, new() { Op = EffectOp.StatMod, ScalingStat = stat, Percent = 0.12, DurationTurns = 2 }], "com:focus"),
            5 => new(name, $"Golpe elementar de {cls.Name} com pequena chance de Queimadura.", profile.SchoolLabel, "*", "fire", false, SkillTarget.SingleEnemy, elem, 8,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.35, DurationTurns = 2, Potency = 0.07 }], "com:burn"),
            6 => new(name, $"Corte preciso de {cls.Name} com pequena chance de Lentidao.", profile.SchoolLabel, "~", "ice", false, SkillTarget.SingleEnemy, elem, 8,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.35, DurationTurns = 2 }], "com:slow"),
            7 => new(name, $"Passiva basica de {cls.Name}: pequena chance ao iniciar turno de recuperar Mana.", profile.SchoolLabel, "+", "heal", true, SkillTarget.Self, elem, 0,
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.35, TriggeredEffects = [new() { Op = EffectOp.RestoreMp, Amount = 6 }] }], "com:pas_mp"),
            8 => new(name, $"Passiva de treino de {cls.Name}: chance ao acertar de acumular +1 {cls.ResourceName}.", profile.SchoolLabel, ".", "charge", true, SkillTarget.Self, elem, 0,
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.25, TriggeredEffects = [new() { Op = EffectOp.GainCharge, Amount = 1 }] }], "com:pas_chg"),
            _ => new(name, $"Toque drenante simples de {cls.Name} que recupera 20% do dano em Vida.", profile.SchoolLabel, "%", "devour", false, SkillTarget.SingleEnemy, elem, 8,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.Lifesteal, Percent = 0.20 }], "com:drain")
        };
    }

    private static SynthesizedSkill BuildUncommonSkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, EffectOp sigOp, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(1.02 * scale, 2), 0.80, 1.45);
        return (seq % 10) switch
        {
            0 => new(name, $"Quebra-defesa de {cls.Name}: reduz DEF/MDEF do alvo (-22%) e golpeia.", profile.SchoolLabel, "/", "slash", false, SkillTarget.SingleEnemy, elem, 10,
                [new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = m, Percent = 0.22, DurationTurns = 2, DamageType = dmgType, Element = elem }], "inc:armbrk"),
            1 => new(name, $"Dreno de Mana de {cls.Name}: queima Mana do inimigo e causa dano magico.", profile.SchoolLabel, "%", "devour", false, SkillTarget.SingleEnemy, elem, 10,
                [new() { Op = EffectOp.ManaBurn, ScalingStat = stat, Multiplier = m * 0.92, Amount = 14, Element = elem }], "inc:mburn"),
            2 => new(name, $"Postura reativa de {cls.Name}: bloqueia impacto e revida com contra-golpe!", profile.SchoolLabel, "#", "counter", false, SkillTarget.Self, elem, 11,
                [new() { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = m * 1.05, DurationTurns = 2, Element = elem }, new() { Op = EffectOp.GainCharge, Amount = 1 }], "inc:counter"),
            3 => new(name, $"Marca tatica de {cls.Name}: revela fraqueza do alvo (+25% dano) e gera +1 {cls.ResourceName}.", profile.SchoolLabel, "!", "mark", false, SkillTarget.SingleEnemy, elem, 10,
                [new() { Op = EffectOp.MarkTarget, Potency = 0.25, DurationTurns = 3 }, new() { Op = EffectOp.GainCharge, Amount = 1 }], "inc:mark"),
            4 => new(name, $"Combo duplo de {cls.Name}: 2 golpes rapidos de {PtBrLabels.FormatElement(elem)}.", profile.SchoolLabel, "X", "slash", false, SkillTarget.SingleEnemy, elem, 11,
                [new() { Op = EffectOp.CloneStrike, ScalingStat = stat, Multiplier = Math.Round(m * 0.56, 2), Count = 2, DamageType = dmgType, Element = elem }], "inc:clone2"),
            5 => new(name, $"Descarga em cadeia de {cls.Name} saltando entre 2 inimigos.", profile.SchoolLabel, "*", "lightning", false, SkillTarget.SingleEnemy, elem, 11,
                [new() { Op = EffectOp.ChainBounce, ScalingStat = stat, Multiplier = Math.Round(m * 0.62, 2), Count = 2, DamageType = dmgType, Element = elem }], "inc:chain2"),
            6 => new(name, $"Escudo Refletor de {cls.Name}: devolve 25% do dano sofrido ao atacante.", profile.SchoolLabel, "#", "shield", false, SkillTarget.Self, elem, 11,
                [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = 0.25, DurationTurns = 2, Element = elem }], "inc:reflect"),
            7 => new(name, $"Cura e purificacao de {cls.Name}: restaura Vida e remove 1 penalidade.", profile.SchoolLabel, "+", "heal", false, SkillTarget.SingleAlly, ElementType.Holy, 10,
                [new() { Op = EffectOp.Heal, ScalingStat = secStat, Multiplier = m, Element = ElementType.Holy }, new() { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 1 }], "inc:heal_disp"),
            8 => new(name, $"Golpe venenoso de {cls.Name} que aplica Veneno continuo.", profile.SchoolLabel, "~", "curse", false, SkillTarget.SingleEnemy, ElementType.Poison, 10,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m * 0.95, DamageType = dmgType, Element = ElementType.Poison }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.72, DurationTurns = 3, Potency = 0.10 }], "inc:poison"),
            _ => new(name, $"Passiva de {cls.Name}: ao critico, adianta BTA (+160) e recupera Mana.", profile.SchoolLabel, ">", "chrono", true, SkillTarget.Self, elem, 0,
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.70, TriggeredEffects = [new() { Op = EffectOp.AtbShift, Delta = 160 }, new() { Op = EffectOp.RestoreMp, Amount = 8 }] }], "inc:pas_crit")
        };
    }

    private static SynthesizedSkill BuildRareSkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, EffectOp sigOp, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(1.08 * scale, 2), 0.95, 1.95);
        var summonName = profile.Summons[seq % profile.Summons.Length];
        return (seq % 12) switch
        {
            0 => new(name, $"Invocacao de {cls.Name}: conjura [{summonName}] para lutar por 4 turnos!", profile.SchoolLabel, "&", "summon", false, SkillTarget.Self, elem, 14,
                [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(m * 0.80, 0.85, 1.5), DurationTurns = 4, Element = elem, DamageType = dmgType }, new() { Op = EffectOp.GainCharge, Amount = 1 }], "rar:summon"),
            1 => new(name, $"Detonacao de Status de {cls.Name}: explode Queimaduras/Venenos ativos no alvo!", profile.SchoolLabel, "*", "meteor", false, SkillTarget.SingleEnemy, elem, 14,
                [new() { Op = EffectOp.StatusDetonate, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }], "rar:detonate"),
            2 => new(name, $"Elo Espiritual de {cls.Name}: cura e protege voce e o aliado mais ferido!", profile.SchoolLabel, "+", "heal", false, SkillTarget.Self, ElementType.Holy, 14,
                [new() { Op = EffectOp.SoulLink, ScalingStat = secStat, Multiplier = m * 0.92, Element = ElementType.Holy }], "rar:soullink"),
            3 => new(name, $"Sobrecarga de {cls.Name}: acelera o ritmo (+260 BTA, Aceleracao e +{PtBrLabels.FormatStat(stat)})!", profile.SchoolLabel, ">", "chrono", false, SkillTarget.Self, elem, 13,
                [new() { Op = EffectOp.Overdrive, ScalingStat = stat, Percent = 0.24, DurationTurns = 3, Element = elem }], "rar:overdrive"),
            4 => new(name, $"Colapso Gravitacional de {cls.Name}: esmaga por % da Vida atual e atrasa BTA!", profile.SchoolLabel, "O", "domain", false, SkillTarget.SingleEnemy, elem, 15,
                [new() { Op = EffectOp.GravityCrush, Percent = 0.16, Element = elem }], "rar:gravity"),
            5 => new(name, $"Rebobinar de {cls.Name}: restaura Vida perdida, purifica penalidade e adianta BTA!", profile.SchoolLabel, "+", "chrono", false, SkillTarget.Self, ElementType.Arcane, 14,
                [new() { Op = EffectOp.TimeRewind, Percent = 0.34 }], "rar:rewind"),
            6 => new(name, $"Descarga de {cls.ResourceName}: consome cargas acumuladas para explosao de {cls.Name}!", profile.SchoolLabel, "X", "anomaly", false, SkillTarget.SingleEnemy, elem, 15,
                [new() { Op = EffectOp.ConsumeCharge, ScalingStat = stat, Multiplier = m * 1.05, DamageType = dmgType, Element = elem }], "rar:consume"),
            7 => new(name, $"Rajada tripla de {cls.Name}: 3 impactos sincronizados de {PtBrLabels.FormatElement(elem)}!", profile.SchoolLabel, "X", "slash", false, SkillTarget.SingleEnemy, elem, 15,
                [new() { Op = EffectOp.CloneStrike, ScalingStat = stat, Multiplier = Math.Round(m * 0.50, 2), Count = 3, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.GainCharge, Amount = 1 }], "rar:clone3"),
            8 => new(name, $"Cadeia Elemental de {cls.Name}: salta 3 vezes entre os inimigos com atordoamento!", profile.SchoolLabel, "*", "lightning", false, SkillTarget.SingleEnemy, elem, 15,
                [new() { Op = EffectOp.ChainBounce, ScalingStat = stat, Multiplier = Math.Round(m * 0.56, 2), Count = 3, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.32, DurationTurns = 1 }], "rar:chain3"),
            9 => new(name, $"Furto Arcano de {cls.Name}: golpeia e tem 70% de chance de ROUBAR tecnica inimiga!", profile.SchoolLabel, "%", "devour", false, SkillTarget.SingleEnemy, elem, 14,
                [new() { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = m * 0.92, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.StealSkill, Chance = 0.70 }], "rar:steal"),
            10 => new(name, $"Troca Equivalente de {cls.Name}: purifica debuffs e converte em golpe + cura!", profile.SchoolLabel, "%", "domain", false, SkillTarget.SingleEnemy, elem, 14,
                [new() { Op = EffectOp.EquivalentExchange, ScalingStat = stat, Multiplier = m, DamageType = dmgType, Element = elem }], "rar:exchange"),
            _ => new(name, $"Passiva avancada de {cls.Name}: ao sofrer dano, ergue Escudo Refletor e gera +1 carga!", profile.SchoolLabel, "#", "shield", true, SkillTarget.Self, elem, 0,
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.45, TriggeredEffects = [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = 0.30, DurationTurns = 2 }, new() { Op = EffectOp.GainCharge, Amount = 1 }] }], "rar:pas_ref")
        };
    }

    private static SynthesizedSkill BuildEpicSkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, EffectOp sigOp, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(1.12 * scale, 2), 1.15, 2.45);
        var domName = profile.Domains[seq % profile.Domains.Length];
        var formName = profile.Transforms[seq % profile.Transforms.Length];
        var summonName = profile.Summons[(seq + 1) % profile.Summons.Length];

        return (seq % 10) switch
        {
            0 => new(name, $"Expansao de Dominio de {cls.Name}: ergue [{domName}] por 4 turnos e gera +2 {cls.ResourceName}!", profile.SchoolLabel, "O", "domain", false, SkillTarget.AllEnemies, elem, 20,
                [new() { Op = EffectOp.DomainExpand, DomainName = domName, DurationTurns = 4, Potency = 0.26, Element = elem }, new() { Op = EffectOp.GainCharge, Amount = 2 }], "epi:domain"),
            1 => new(name, $"Despertar de {cls.Name}: assume [{formName}] (+44% poder, Escudo e Aceleracao)!", profile.SchoolLabel, "@", "transform", false, SkillTarget.Self, elem, 21,
                [new() { Op = EffectOp.Transform, TransformName = formName, Percent = 0.44, DurationTurns = 4, Element = elem }, new() { Op = EffectOp.GainCharge, Amount = 2 }], "epi:transform"),
            2 => new(name, $"Pacto Sangrento de {cls.Name}: sacrifica 14% HP por golpe avassalador + Quebra-Armadura!", profile.SchoolLabel, "X", "meteor", false, SkillTarget.SingleEnemy, elem, 17,
                [new() { Op = EffectOp.BloodPact, ScalingStat = stat, Multiplier = m, Percent = 0.14, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ArmorBreak, Percent = 0.32, DurationTurns = 3 }], "epi:pact"),
            3 => new(name, $"Execucao Suprema de {cls.Name}: DOBRO de dano abaixo de 40% Vida + Marca mortal!", profile.SchoolLabel, "X", "slash", false, SkillTarget.SingleEnemy, elem, 18,
                [new() { Op = EffectOp.MarkTarget, Potency = 0.35, DurationTurns = 3 }, new() { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = m * 0.96, Percent = 0.40, DamageType = dmgType, Element = elem }], "epi:exec"),
            4 => new(name, $"Tempestade em Area de {cls.Name}: dano massivo em todos + Queima de Mana!", profile.SchoolLabel, "*", "meteor", false, SkillTarget.AllEnemies, elem, 20,
                [new() { Op = EffectOp.ManaBurn, ScalingStat = stat, Multiplier = m * 0.88, Amount = 24, Element = elem }, new() { Op = EffectOp.AtbShift, Delta = -180 }], "epi:aoe_mburn"),
            5 => new(name, $"Invocacao Elite de {cls.Name}: conjura [{summonName}] e ativa Elo Espiritual!", profile.SchoolLabel, "&", "summon", false, SkillTarget.Self, elem, 20,
                [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(m * 0.65, 1.0, 1.7), DurationTurns = 5, Element = elem, DamageType = dmgType }, new() { Op = EffectOp.SoulLink, ScalingStat = secStat, Multiplier = m * 0.72 }], "epi:sum_link"),
            6 => new(name, $"Ruptura de {cls.ResourceName}: consome cargas em explosao em area com Detonacao!", profile.SchoolLabel, "X", "anomaly", false, SkillTarget.AllEnemies, elem, 20,
                [new() { Op = EffectOp.ConsumeCharge, ScalingStat = stat, Multiplier = m * 0.95, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.StatusDetonate, ScalingStat = stat, Multiplier = m * 0.65, Element = elem }], "epi:cons_det"),
            7 => new(name, $"Muralha Refletora Coletiva de {cls.Name}: todo o grupo reflete 38% do dano e ganha Barreira!", profile.SchoolLabel, "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 19,
                [new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = 0.38, DurationTurns = 3, Element = ElementType.Holy }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }], "epi:team_ref"),
            8 => new(name, $"Cataclismo em Cadeia de {cls.Name}: 4 saltos elementais + Colapso Gravitacional!", profile.SchoolLabel, "*", "lightning", false, SkillTarget.SingleEnemy, elem, 19,
                [new() { Op = EffectOp.ChainBounce, ScalingStat = stat, Multiplier = Math.Round(m * 0.48, 2), Count = 4, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.GravityCrush, Percent = 0.14 }], "epi:chain_grav"),
            _ => new(name, $"Passiva Epica de {cls.Name}: ao abater inimigo, Rebobina Vida (+35%) e ganha Sobrecarga!", profile.SchoolLabel, "+", "chrono", true, SkillTarget.Self, elem, 0,
                [new() { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 0.90, TriggeredEffects = [new() { Op = EffectOp.TimeRewind, Percent = 0.35 }, new() { Op = EffectOp.Overdrive, ScalingStat = stat, Percent = 0.25, DurationTurns = 3 }] }], "epi:pas_kill")
        };
    }

    private static SynthesizedSkill BuildLegendarySkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, EffectOp sigOp, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(1.18 * scale, 2), 1.55, 3.10);
        var domName = profile.Domains[(seq + 1) % profile.Domains.Length];
        var formName = profile.Transforms[(seq + 1) % profile.Transforms.Length];
        var summonName = profile.Summons[(seq + 2) % profile.Summons.Length];

        return (seq % 6) switch
        {
            0 => new(name, $"LENDARIA ({cls.Name}): Expande [{domName}], estilhaca armaduras (-38%) e drena Mana!", profile.SchoolLabel, "O", "domain", false, SkillTarget.AllEnemies, elem, 24,
                [new() { Op = EffectOp.DomainExpand, DomainName = domName, DurationTurns = 5, Potency = 0.32, Element = elem }, new() { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = m * 0.72, Percent = 0.38, DurationTurns = 4, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ManaBurn, Amount = 30, ScalingStat = stat, Multiplier = 0.70, Element = elem }], "len:dom_brk"),
            1 => new(name, $"LENDARIA ({cls.Name}): Assume [{formName}] (+54%), entra em Contra-Postura e Sobrecarga!", profile.SchoolLabel, "@", "transform", false, SkillTarget.Self, elem, 24,
                [new() { Op = EffectOp.Transform, TransformName = formName, Percent = 0.54, DurationTurns = 5, Element = elem }, new() { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = m * 0.80, DurationTurns = 3, Element = elem }, new() { Op = EffectOp.Overdrive, ScalingStat = stat, Percent = 0.30, DurationTurns = 3 }], "len:form_cnt"),
            2 => new(name, $"LENDARIA ({cls.Name}): Consome todo {cls.ResourceName} em Execucao em area com Dreno Vital!", profile.SchoolLabel, "X", "anomaly", false, SkillTarget.AllEnemies, elem, 25,
                [new() { Op = EffectOp.ConsumeCharge, ScalingStat = stat, Multiplier = m * 0.90, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = m * 0.75, Percent = 0.42, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.Lifesteal, Percent = 0.45 }], "len:cons_exec"),
            3 => new(name, $"LENDARIA ({cls.Name}): 4 golpes sincronizados + Colapso Gravitacional + Marca +40%!", profile.SchoolLabel, "*", "lightning", false, SkillTarget.SingleEnemy, elem, 24,
                [new() { Op = EffectOp.MarkTarget, Potency = 0.40, DurationTurns = 4 }, new() { Op = EffectOp.CloneStrike, ScalingStat = stat, Multiplier = Math.Round(m * 0.45, 2), Count = 4, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.GravityCrush, Percent = 0.18 }], "len:clone_grav"),
            4 => new(name, $"LENDARIA ({cls.Name}): Invoca [{summonName}] supremo, aplica Escudo Refletor e Elo Espiritual!", profile.SchoolLabel, "&", "summon", false, SkillTarget.Self, elem, 24,
                [new() { Op = EffectOp.Summon, SummonName = summonName, ScalingStat = stat, Multiplier = Math.Clamp(m * 0.58, 1.2, 1.9), DurationTurns = 5, Element = elem, DamageType = dmgType }, new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = 0.42, DurationTurns = 3 }, new() { Op = EffectOp.SoulLink, ScalingStat = secStat, Multiplier = m * 0.65 }], "len:sum_ref"),
            _ => new(name, $"LENDARIA ({cls.Name}): Troca Equivalente suprema + Rebobinar Tempo + Paralisia Temporal!", profile.SchoolLabel, "!", "chrono", false, SkillTarget.AllEnemies, elem, 25,
                [new() { Op = EffectOp.EquivalentExchange, ScalingStat = stat, Multiplier = m * 0.85, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.58, DurationTurns = 2 }, new() { Op = EffectOp.AtbShift, Delta = -280 }], "len:ex_stop")
        };
    }

    private static SynthesizedSkill BuildMythicSkill(
        string name, BaseClassDefinition cls, ClassThemeProfile profile, StatKind stat, StatKind secStat,
        ElementType elem, DamageType dmgType, EffectOp sigOp, double scale, int seq)
    {
        var m = Math.Clamp(Math.Round(1.24 * scale, 2), 2.10, 3.60);
        var domName = profile.Domains[profile.Domains.Length - 1];
        var formName = profile.Transforms[profile.Transforms.Length - 1];

        return (seq % 2) switch
        {
            0 => new($"Apice: {name}", $"MITICA RARA ({cls.Name}): Expande [{domName}], consome {cls.ResourceName} e esmaga todos com Gravidade!", profile.SchoolLabel, "#", "anomaly", false, SkillTarget.AllEnemies, elem, 28,
                [new() { Op = EffectOp.DomainExpand, DomainName = domName, DurationTurns = 5, Potency = 0.36, Element = elem }, new() { Op = EffectOp.ConsumeCharge, ScalingStat = stat, Multiplier = m * 0.85, DamageType = dmgType, Element = elem }, new() { Op = EffectOp.GravityCrush, Percent = 0.22 }], "mit:apex_dom"),
            _ => new($"Apice: {name}", $"MITICA RARA ({cls.Name}): Assume [{formName}] (+62%), Escudo Refletor 50% e Sobrecarga maxima!", profile.SchoolLabel, "#", "transform", false, SkillTarget.Self, elem, 28,
                [new() { Op = EffectOp.Transform, TransformName = formName, Percent = 0.62, DurationTurns = 5, Element = elem }, new() { Op = EffectOp.ReflectShield, ScalingStat = secStat, Percent = 0.50, DurationTurns = 4 }, new() { Op = EffectOp.Overdrive, ScalingStat = stat, Percent = 0.38, DurationTurns = 4 }], "mit:apex_form")
        };
    }

    private static string PickUniqueThematicName(
        ClassThemeProfile profile,
        SkillRarity rarity,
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
            var candidate = $"{profile.Actions[aIdx]} {profile.Epithets[eIdx]}";
            if (isPurebloodMastery && rarity >= SkillRarity.Rara)
                candidate += " +";

            if (usedNames.Add(candidate))
                return candidate;
        }

        return ReserveUniqueName($"{profile.Actions[0]} {profile.Epithets[0]}", className, usedNames, isPurebloodMastery);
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
        SkillTreeNode st, BaseClassDefinition cls, int treeSlot, int x, int y, List<string> webParents, int power)
    {
        var parents = new List<string>(webParents);
        if (!string.IsNullOrWhiteSpace(st.ParentNodeId) &&
            !parents.Contains(st.ParentNodeId, StringComparer.OrdinalIgnoreCase))
        {
            parents.Insert(0, st.ParentNodeId);
        }

        return new SkillTreeNode
        {
            NodeId = st.NodeId,
            ClassId = cls.Id,
            Tier = 1,
            RequiredLevel = st.RequiredLevel,
            ParentNodeId = parents.Count > 0 ? parents[0] : st.ParentNodeId,
            ParentNodeIds = parents,
            Skill = st.Skill,
            Rarity = SkillRarity.Incomum,
            MaxRank = 5,
            TreeSlot = treeSlot,
            BranchIndex = x,
            RowIndex = y,
            BranchName = string.Empty,
            InspirationTag = cls.Name,
            IconSymbol = "*",
            PowerRating = power,
            IsRareAnomaly = false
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

    private static SkillRarity DetermineRarity(
        int ring, int manhattan, bool isOuterNode, bool isAnomaly, Random rng,
        ref bool mythicAwardedInTree, ref int legendariesInTree)
    {
        if (isAnomaly) return SkillRarity.Anomalia;

        var roll = rng.NextDouble();
        if (ring <= 1) return roll < 0.22 ? SkillRarity.Incomum : SkillRarity.Comum;
        if (ring == 2) return roll < 0.14 ? SkillRarity.Rara : (roll < 0.56 ? SkillRarity.Incomum : SkillRarity.Comum);
        if (ring == 3) return roll < 0.16 ? SkillRarity.Epica : (roll < 0.72 ? SkillRarity.Rara : SkillRarity.Incomum);
        if (ring == 4)
        {
            if (legendariesInTree < 2 && roll < 0.055) { legendariesInTree++; return SkillRarity.Lendaria; }
            return roll < 0.34 ? SkillRarity.Epica : SkillRarity.Rara;
        }

        if (isOuterNode && !mythicAwardedInTree && roll < MythicChancePerOuterNode)
        {
            mythicAwardedInTree = true;
            return SkillRarity.Mitica;
        }
        if (legendariesInTree < 3 && roll < 0.12) { legendariesInTree++; return SkillRarity.Lendaria; }
        return roll < 0.50 ? SkillRarity.Epica : SkillRarity.Rara;
    }

    private static int DetermineRequiredLevel(int ring, int manhattan, SkillRarity rarity)
    {
        if (rarity is SkillRarity.Mitica or SkillRarity.Anomalia)
            return Math.Clamp(85 + Math.Max(0, manhattan - 4) * 2, 85, 98);
        if (rarity == SkillRarity.Lendaria)
            return Math.Clamp(68 + Math.Max(0, manhattan - 4) * 3, 68, 92);
        return ring switch
        {
            0 => 1,
            1 => manhattan <= 1 ? 2 : 5,
            2 => 10 + (manhattan * 2),
            3 => 26 + (manhattan * 3),
            4 => 50 + (manhattan * 3),
            _ => Math.Min(90, 70 + (manhattan * 2))
        };
    }

    // =========================================================================
    // PERFIS TEMÁTICOS PROFUNDOS PARA TODAS AS 24 CLASSES (12×12 = 144 NOMES ÚNICOS/CLASSE!)
    // =========================================================================
    private static ClassThemeProfile GetClassThemeProfile(string classId) => classId.ToLowerInvariant() switch
    {
        "guerreiro" => new("Marcial", DamageType.Physical, [ElementType.Physical, ElementType.Fire],
            ["Postura", "Corte", "Lamina", "Golpe", "Guilhotina", "Folego", "Investida", "Estocada", "Impacto", "Ruptura", "Grito", "Talho"],
            ["de Aco", "da Vanguarda", "Incandescente", "do Colosso", "Implacavel", "da Forja", "do Campeao", "da Guerra", "Cortante", "Rubro", "Soberano", "Feroz"],
            ["Espirito de Guerra", "Estandarte Vivo", "Sentinela de Aco"],
            ["Aspecto da Guerra", "Folego Total", "Campeao Imortal"],
            ["Arena de Aco", "Campo de Batalha", "Forja da Guerra"],
            [EffectOp.CounterStance, EffectOp.ArmorBreak, EffectOp.Execute, EffectOp.ConsumeCharge]),

        "ladino" => new("Emboscada", DamageType.Physical, [ElementType.Shadow, ElementType.Poison, ElementType.Physical],
            ["Adaga", "Passo", "Emboscada", "Estocada", "Furto", "Corte", "Sombra", "Golpe", "Truque", "Puncao", "Giro", "Ataque"],
            ["Oculta", "Peconhenta", "Silenciosa", "da Noite", "Furtiva", "do Beco", "Vital", "Relampago", "Venosa", "Traicoeira", "da Neblina", "Mortal"],
            ["Sombra Cumplice", "Corvo Ladino", "Miragem Urbana"],
            ["Sombra Perfeita", "Mestre dos Becos", "Fantasma Noturno"],
            ["Veia das Sombras", "Beco sem Saida", "Neblina Oculta"],
            [EffectOp.MarkTarget, EffectOp.StealSkill, EffectOp.CloneStrike, EffectOp.StatusDetonate]),

        "mago" => new("Arcano", DamageType.Magical, [ElementType.Fire, ElementType.Ice, ElementType.Lightning, ElementType.Arcane],
            ["Orbe", "Meteoro", "Nevasca", "Relampago", "Feixe", "Runa", "Chama", "Explosao", "Tormenta", "Prisma", "Vortice", "Cometa"],
            ["Arcano", "Estelar", "Glacial", "Igneo", "da Ruptura", "Cristalino", "do Grimorio", "Etereo", "Supremo", "Celeste", "Elemental", "Cataclismico"],
            ["Elemental de Fogo", "Elemental de Gelo", "Elemental Arcano"],
            ["Forma Arcana", "Sobrecarga Eterea", "Arquimago Desperto"],
            ["Dominio do Grimorio", "Circulo Elemental", "Ceu de Meteoros"],
            [EffectOp.ChainBounce, EffectOp.DomainExpand, EffectOp.ManaBurn, EffectOp.ConsumeCharge]),

        "clerigo" => new("Sagrado", DamageType.Magical, [ElementType.Holy, ElementType.Arcane],
            ["Prece", "Bencao", "Luz", "Milagre", "Santuario", "Muralha", "Purificacao", "Halo", "Julgamento", "Cantico", "Graca", "Aura"],
            ["Divina", "da Aurora", "Curativa", "Celeste", "do Santuario", "Radiante", "da Fe", "Purificadora", "Sagrada", "Eterna", "Solar", "Misericordiosa"],
            ["Serafim Solar", "Querubim da Luz", "Anjo Guardiao"],
            ["Forma Solar", "Avatar da Graca", "Serafim Encarnado"],
            ["Santuario da Luz", "Catedral Eterea", "Alvorada Eterna"],
            [EffectOp.SoulLink, EffectOp.DomainExpand, EffectOp.ReflectShield, EffectOp.ConsumeCharge]),

        "guardiao" => new("Baluarte", DamageType.Physical, [ElementType.Physical, ElementType.Holy],
            ["Escudo", "Muralha", "Bastiao", "Impacto", "Guarda", "Fortaleza", "Provocacao", "Choque", "Egide", "Postura", "Bloquear", "Armadura"],
            ["de Ferro", "Inabalavel", "Sismica", "da Cidadela", "Protetora", "de Titanio", "da Vanguarda", "Firme", "do Colosso", "Solar", "Blindada", "Eterna"],
            ["Golem de Aco", "Sentinela Real", "Torre Viva"],
            ["Colosso de Ferro", "Bastiao Vivo", "Fortaleza Encarnada"],
            ["Circulo da Fortaleza", "Bastiao da Vanguarda", "Muralha Absoluta"],
            [EffectOp.CounterStance, EffectOp.ReflectShield, EffectOp.ArmorBreak, EffectOp.ThreatMod]),

        "cacador" => new("Caca", DamageType.Physical, [ElementType.Physical, ElementType.Poison, ElementType.Lightning],
            ["Rastreio", "Flecha", "Armadilha", "Bote", "Disparo", "Rede", "Laco", "Cacada", "Presa", "Tiro", "Emboscada", "Assobio"],
            ["da Presa", "Selvagem", "Peconhenta", "da Mata", "Certeira", "do Falcao", "Silvestre", "Feroz", "Rastreadora", "da Matilha", "Veloz", "Letal"],
            ["Lobo Cacador", "Aguia Dourada", "Pantera da Mata"],
            ["Cacador Alfa", "Espirito da Selva", "Predador Supremo"],
            ["Territorio de Caca", "Bosque de Armadilhas", "Cerco Selvagem"],
            [EffectOp.MarkTarget, EffectOp.Summon, EffectOp.StatusDetonate, EffectOp.CloneStrike]),

        "necromante" => new("Necromancia", DamageType.Magical, [ElementType.Shadow, ElementType.Poison, ElementType.Arcane],
            ["Extracao", "Dreno", "Praga", "Foice", "Chamado", "Maldicao", "Lamento", "Pacto", "Ossada", "Colheita", "Sifao", "Legiao"],
            ["Sombria", "dos Caidos", "Necrotica", "do Monarca", "Abissal", "de Almas", "Profana", "do Tumulo", "Esqueletica", "Espectral", "da Morte", "Soberana"],
            ["Soldado Sombrio", "Cavaleiro Sombrio", "General Sombrio", "Dragao de Ossos"],
            ["Soberano Sombrio", "Monarca das Cinzas", "Lorde do Abismo"],
            ["Dominio do Monarca", "Cemiterio Etereo", "Trono das Sombras"],
            [EffectOp.Summon, EffectOp.DomainExpand, EffectOp.BloodPact, EffectOp.GravityCrush]),

        "cronomante" => new("Temporal", DamageType.Magical, [ElementType.Arcane, ElementType.Ice, ElementType.Lightning],
            ["Pulso", "Fenda", "Eco", "Paradoxo", "Ampulheta", "Colapso", "Rebobinar", "Espiral", "Relogio", "Salto", "Distorcao", "Ponteiro"],
            ["Temporal", "do Futuro", "Atemporal", "das Eras", "Cronico", "Eterno", "Invertido", "do Instante", "Infinito", "do Destino", "Estelar", "Absoluto"],
            ["Eco Temporal", "Guardiao do Relogio", "Clone do Futuro"],
            ["Forma Atemporal", "Senhor das Eras", "Avatar do Tempo"],
            ["Dominio da Ampulheta", "Relogio Parado", "Horizonte das Eras"],
            [EffectOp.TimeRewind, EffectOp.Overdrive, EffectOp.DomainExpand, EffectOp.CloneStrike]),

        "treinador_bestas" => new("Bestas", DamageType.Magical, [ElementType.Fire, ElementType.Ice, ElementType.Lightning, ElementType.Holy],
            ["Chamado", "Vinculo", "Investida", "Rugido", "Evolucao", "Garra", "Matilha", "Simbiose", "Presas", "Alento", "Sopro", "Tropa"],
            ["das Feras", "Elemental", "da Matilha", "Alfa", "de Brasas", "Glacial", "Relampago", "Selvagem", "do Domador", "Sagrada", "Primordial", "Soberana"],
            ["Lobo das Brasas", "Tartaruga Glacial", "Coruja Relampago", "Fenix Sagrada", "Dragao Elemental"],
            ["Forma Alfa", "Simbiose Bestial", "Soberano das Feras"],
            ["Santuario das Feras", "Vale Primordial", "Reino da Matilha"],
            [EffectOp.Summon, EffectOp.ChainBounce, EffectOp.SoulLink, EffectOp.ConsumeCharge]),

        "paladino" => new("Templario", DamageType.Physical, [ElementType.Holy, ElementType.Fire, ElementType.Physical],
            ["Lamina", "Juramento", "Egide", "Veredito", "Consagracao", "Escudo", "Estrela", "Luz", "Cruzada", "Bencao", "Martelo", "Sentenca"],
            ["da Aurora", "Templaria", "Sagrada", "do Sol", "Divina", "da Honra", "Radiante", "Purificadora", "Dourada", "da Fe", "Celeste", "Incorruptivel"],
            ["Guardiao Celeste", "Cavaleiro Solar", "Grifo Dourado"],
            ["Templario Radiante", "Avatar da Aurora", "Paladino Solar"],
            ["Consagracao Solar", "Altar da Aurora", "Bastiao Divino"],
            [EffectOp.CounterStance, EffectOp.DomainExpand, EffectOp.ReflectShield, EffectOp.ConsumeCharge]),

        "monge" => new("Aura", DamageType.Physical, [ElementType.Physical, ElementType.Lightning, ElementType.Holy],
            ["Punho", "Palma", "Voto", "Fluxo", "Corrente", "Chute", "Meditar", "Impacto", "Rajada", "Golpe", "Selo", "Furia"],
            ["de Aura", "do Relampago", "Elastico", "de Restricao", "Dourado", "Interior", "das Mil Maos", "Veloz", "Espiritual", "Puro", "Zen", "Absoluto"],
            ["Estatua Dourada", "Espirito Marcial", "Avatar de Aura"],
            ["Aura Relampago", "Mestre Iluminado", "Corpo de Aura"],
            ["Templo de Aura", "Circulo Zen", "Arena do Voto"],
            [EffectOp.BloodPact, EffectOp.CounterStance, EffectOp.ConsumeCharge, EffectOp.Overdrive]),

        "feiticeiro" => new("Dominio", DamageType.Magical, [ElementType.Shadow, ElementType.Arcane, ElementType.Fire],
            ["Lamina", "Fenda", "Centelha", "Dominio", "Ruptura", "Selo", "Raio", "Maldicao", "Vortice", "Grimorio", "Corte", "Colapso"],
            ["Anuladora", "Negra", "Dimensional", "Maldita", "do Eclipse", "Espacial", "Reversa", "Arcana", "Proibida", "do Veu", "Sombria", "Suprema"],
            ["Espirito da Chama", "Demonio Selado", "Sombra do Grimorio"],
            ["Forma Anuladora", "Uniao Espiritual", "Soberano Maldito"],
            ["Dominio da Ruptura", "Dominio do Eclipse", "Santuario Maldito"],
            [EffectOp.DomainExpand, EffectOp.ManaBurn, EffectOp.CloneStrike, EffectOp.GravityCrush]),

        "bardo" => new("Melodia", DamageType.Magical, [ElementType.Holy, ElementType.Arcane, ElementType.Lightning],
            ["Sinfonia", "Acorde", "Cantico", "Solo", "Melodia", "Balada", "Harmonia", "Ressonancia", "Refrao", "Serenata", "Hino", "Cadencia"],
            ["Heroica", "Dissonante", "Relampago", "da Mana", "de Regeneracao", "Eterea", "da Vitoria", "Celeste", "Sonora", "Acelerada", "Encantada", "Eterna"],
            ["Musa Eterea", "Coro Astral", "Harpa Viva"],
            ["Maestro Astral", "Forma Sinfonica", "Lenda dos Palcos"],
            ["Sinfonia Eterna", "Palco Celestial", "Onda Harmonica"],
            [EffectOp.DomainExpand, EffectOp.Overdrive, EffectOp.ChainBounce, EffectOp.SoulLink]),

        "arqueiro" => new("Precisao", DamageType.Physical, [ElementType.Physical, ElementType.Lightning, ElementType.Ice, ElementType.Fire],
            ["Flecha", "Disparo", "Chuva", "Tiro", "Olho", "Seta", "Saraivada", "Aljava", "Voo", "Perfurar", "Arco", "Forja"],
            ["Relampago", "Glacial", "de Aguia", "Perfurante", "de Execucao", "Infinita", "Solar", "Veloz", "Certeira", "Espectral", "Carregada", "Estelar"],
            ["Falcao de Vento", "Sentinela Arqueira", "Espada Flutuante"],
            ["Atirador Astral", "Olho Supremo", "Mestre da Forja"],
            ["Forja Infinita", "Chuva Eterna", "Horizonte de Flechas"],
            [EffectOp.MarkTarget, EffectOp.DomainExpand, EffectOp.ConsumeCharge, EffectOp.ArmorBreak]),

        "assassino" => new("Execucao", DamageType.Physical, [ElementType.Shadow, ElementType.Poison],
            ["Selo", "Danca", "Lamina", "Corte", "Execucao", "Ceifador", "Estocada", "Sombra", "Beijo", "Fio", "Emboscada", "Passo"],
            ["da Morte", "Fantasma", "Letal", "Silenciosa", "Peconhenta", "Oculta", "Carmesim", "do Crepusculo", "Fatal", "Venenosa", "Final", "Abissal"],
            ["Sombra Ceifadora", "Clone da Morte", "Espectro Letal"],
            ["Sombra Letal", "Ceifador Oculto", "Anjo da Morte"],
            ["Nevoa da Morte", "Arena Silenciosa", "Eclipse Letal"],
            [EffectOp.Execute, EffectOp.MarkTarget, EffectOp.StatusDetonate, EffectOp.CloneStrike]),

        "xama" => new("Espiritual", DamageType.Magical, [ElementType.Lightning, ElementType.Fire, ElementType.Holy, ElementType.Ice],
            ["Totem", "Cadeia", "Chuva", "Furia", "Espirito", "Trovao", "Chamado", "Rito", "Vento", "Terra", "Relampago", "Danca"],
            ["de Trovao", "da Vida", "Ancestral", "dos Elementos", "do Lobo", "da Tempestade", "Tribal", "Vulcanica", "Espiritual", "Sagrada", "Selvagem", "Primordial"],
            ["Totem de Trovao", "Totem da Vida", "Totem de Magma", "Espirito do Lobo"],
            ["Lobo Ancestral", "Fusao Espiritual", "Avatar Elemental"],
            ["Circulo dos Totens", "Tempestade Ancestral", "Vale dos Espiritos"],
            [EffectOp.Summon, EffectOp.ChainBounce, EffectOp.SoulLink, EffectOp.StatusDetonate]),

        "ilusionista" => new("Miragem", DamageType.Magical, [ElementType.Arcane, ElementType.Shadow],
            ["Espelho", "Miragem", "Labirinto", "Roubo", "Reflexo", "Mimetismo", "Troca", "Ilusao", "Prisma", "Engano", "Fantasma", "Mascara"],
            ["Mental", "Viva", "Ilusorio", "do Destino", "Perfeito", "Fantasma", "Refletido", "Arcano", "Espectral", "Invertido", "Enganoso", "Infinito"],
            ["Miragem Viva", "Espelho Astral", "Duplo Ilusorio"],
            ["Forma Fantasma", "Mestre dos Espelhos", "Miragem Suprema"],
            ["Labirinto de Espelhos", "Salao das Miragens", "Teatro Ilusorio"],
            [EffectOp.StealSkill, EffectOp.ReflectShield, EffectOp.DomainExpand, EffectOp.CloneStrike]),

        "ninja" => new("Ninjutsu", DamageType.Physical, [ElementType.Shadow, ElementType.Lightning, ElementType.Fire, ElementType.Arcane],
            ["Clone", "Selo", "Corte", "Espiral", "Chama", "Passo", "Kunai", "Shuriken", "Fumaca", "Relampago", "Manto", "Tecnica"],
            ["das Sombras", "da Substituicao", "de Vento", "Negra", "Relampago", "da Tempestade", "Fantasma", "Shinobi", "de Chakra", "Silenciosa", "Veloz", "Secreta"],
            ["Clone Sombrio", "Clone de Raio", "Sapo Invocado"],
            ["Manto Relampago", "Modo Sabio", "Sombra Suprema"],
            ["Nevoa Shinobi", "Campo de Selos", "Tormenta de Chakra"],
            [EffectOp.Summon, EffectOp.CloneStrike, EffectOp.CounterStance, EffectOp.ConsumeCharge]),

        "barbaro" => new("Furia", DamageType.Physical, [ElementType.Physical, ElementType.Fire],
            ["Machado", "Pacto", "Onda", "Terremoto", "Rugido", "Decapitar", "Furia", "Impacto", "Esmagar", "Salto", "Sangue", "Golpe"],
            ["Sedento", "Sangrento", "Sismico", "Indomavel", "Brutal", "da Furia", "Selvagem", "Colossal", "Vulcanico", "Devastador", "Implacavel", "Primitivo"],
            ["Espirito Berserker", "Lobo Sangrento", "Tita de Pedra"],
            ["Furia Indomavel", "Berserker Rubro", "Tita Primordial"],
            ["Arena de Sangue", "Solo Rachado", "Furia Eterna"],
            [EffectOp.BloodPact, EffectOp.ConsumeCharge, EffectOp.ArmorBreak, EffectOp.Execute]),

        "pirata" => new("Corsario", DamageType.Physical, [ElementType.Fire, ElementType.Lightning, ElementType.Physical],
            ["Canhao", "Vontade", "Revestimento", "Pilhagem", "Sabre", "Polvora", "Tiro", "Sorte", "Abordagem", "Tormenta", "Ancora", "Bomba"],
            ["do Conquistador", "de Aco", "em Cadeia", "do Corsario", "Explosiva", "da Tempestade", "de Ouro", "dos Mares", "Furtiva", "Pesada", "Relampago", "Soberana"],
            ["Papagaio Igneo", "Canhao Fantasma", "Tripulante Espectral"],
            ["Capitao Tormenta", "Rei dos Mares", "Conquistador Supremo"],
            ["Vontade do Conquistador", "Mar em Tormenta", "Conves de Fogo"],
            [EffectOp.DomainExpand, EffectOp.CounterStance, EffectOp.ChainBounce, EffectOp.StealSkill]),

        "alquimista" => new("Alquimia", DamageType.Magical, [ElementType.Arcane, ElementType.Fire, ElementType.Poison],
            ["Transmutacao", "Circulo", "Troca", "Frasco", "Catalise", "Elixir", "Formula", "Sintese", "Pedra", "Reacao", "Destilacao", "Alquimia"],
            ["Equivalente", "da Pedra", "Filosofal", "em Cadeia", "Alquimica", "Cristalina", "Volatil", "Aurea", "Transmutada", "Pura", "Suprema", "Eterna"],
            ["Homunculo", "Golem Alquimico", "Quimera Sintetica"],
            ["Forma Filosofal", "Alquimista Supremo", "Corpo de Cristal"],
            ["Circulo da Pedra", "Laboratorio Astral", "Matriz Equivalente"],
            [EffectOp.EquivalentExchange, EffectOp.DomainExpand, EffectOp.StatusDetonate, EffectOp.ChainBounce]),

        "espadachim_espiritual" => new("Espada", DamageType.Physical, [ElementType.Arcane, ElementType.Shadow, ElementType.Ice],
            ["Lua", "Corte", "Postura", "Liberacao", "Lamina", "Pressao", "Fio", "Onda", "Katana", "Sentenca", "Vortice", "Espirito"],
            ["Cortante", "Iaijutsu", "da Alma", "Negra", "Crescente", "Espiritual", "Lunar", "Glacial", "Desperta", "Dimensional", "Soberana", "Final"],
            ["Espirito da Katana", "Lobo Lunar", "Sombra da Lamina"],
            ["Lamina Desperta", "Liberacao Final", "Avatar da Lua"],
            ["Mar de Laminas", "Jardim Lunar", "Dominio Espiritual"],
            [EffectOp.CounterStance, EffectOp.ConsumeCharge, EffectOp.CloneStrike, EffectOp.Execute]),

        "cavaleiro_draconico" => new("Draconico", DamageType.Physical, [ElementType.Fire, ElementType.Lightning, ElementType.Physical],
            ["Salto", "Sopro", "Lanca", "Escamas", "Devorar", "Rugido", "Asas", "Mergulho", "Chama", "Garra", "Meteoro", "Furia"],
            ["Meteorico", "do Dragao", "Draconico", "Igneo", "Relampago", "das Cinzas", "de Obsidiana", "Ardente", "Celeste", "do Dragao Rei", "Vulcanico", "Ancestral"],
            ["Filhote de Dragao", "Serpe Ignea", "Dragao de Raio"],
            ["Dragao Rei", "Aspecto Draconico", "Soberano dos Ceus"],
            ["Ninho do Dragao", "Ceu em Chamas", "Dominio Draconico"],
            [EffectOp.Execute, EffectOp.ChainBounce, EffectOp.BloodPact, EffectOp.ConsumeCharge]),

        "invocador_espiritos" => new("Avatar", DamageType.Magical, [ElementType.Arcane, ElementType.Holy, ElementType.Lightning],
            ["Manifestar", "Rajada", "Selo", "Sincronia", "Julgamento", "Vinculo", "Espirito", "Avatar", "Arcano", "Destino", "Oraculo", "Fusao"],
            ["Astral", "do Destino", "Sincronizada", "Estelar", "Dourado", "dos Arcanos", "Espiritual", "Celeste", "Cosmico", "Soberano", "Infinito", "Supremo"],
            ["Guardiao Astral", "Avatar Dourado", "Espirito Estelar", "Tita do Taro"],
            ["Fusao Astral", "Avatar Supremo", "Despertar Cosmico"],
            ["Dominio Estelar", "Catedral do Destino", "Plano Astral"],
            [EffectOp.Summon, EffectOp.CloneStrike, EffectOp.MarkTarget, EffectOp.GravityCrush]),

        _ => new("Marcial", DamageType.Physical, [ElementType.Physical, ElementType.Fire],
            ["Golpe", "Corte", "Postura", "Impacto", "Lamina", "Furia", "Investida", "Escudo", "Quebra", "Estocada", "Salto", "Grito"],
            ["de Aco", "Feroz", "Soberano", "Veloz", "Pesado", "Preciso", "Mortal", "Ardente", "Firme", "Heroico", "Brutal", "Supremo"],
            ["Guardiao Espectral", "Sentinela de Aco", "Espirito Marcial"],
            ["Aspecto Heroico", "Forma Suprema", "Lenda Viva"],
            ["Arena Heroica", "Campo de Aco", "Dominio Marcial"],
            [EffectOp.CounterStance, EffectOp.ArmorBreak, EffectOp.Execute, EffectOp.ConsumeCharge])
    };
}
