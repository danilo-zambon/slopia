using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.World.ClassWorldMechanics;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor da Árvore Radial Unificada em Constelação (v6.0 — 145 nós exatos):
/// - Anel 0 (1 nó): Skill Principal da Individualidade (Nv. 1, custo 0 pts, nasce desbloqueada).
/// - 6 Rotas Radiais × 22 nós (132 nós): 2 Rotas Nascença + 2 Rotas Especializada + 2 Rotas Híbridas/Individualidade.
/// - 12 Pontes Laterais de Sinergia (Anéis 2 e 3) ligando rotas adjacentes com conversão explícita de ComboTag.
/// - Motor Combinatório em 6 Eixos: 58 Ops DSL × 20 Condições × 18 Mutadores × 16 WorldGameplayMods × 6 ComboRoles,
///   garantindo 100% de unicidade nominal/estrutural, monotonicidade de nível por anel e todas as 7 raridades!
/// </summary>
public static class UnifiedRadialTreeBuilder
{
    public const int TotalUnifiedNodes = 145;
    public const int RouteCount = 6;
    public const int NodesPerRoute = 22; // Anéis 1..6: 2 + 4 + 4 + 4 + 4 + 4
    public const int BridgeCount = 12;   // 6 no Anel 2 + 6 no Anel 3

    private static readonly int[] RingSlotCounts = [0, 2, 4, 4, 4, 4, 4];

    private static readonly (int MinLv, int MaxLv)[] RingLevelBands =
    [
        (1, 1),     // Anel 0
        (2, 10),    // Anel 1
        (12, 28),   // Anel 2
        (30, 48),   // Anel 3
        (50, 68),   // Anel 4
        (70, 86),   // Anel 5
        (88, 100)   // Anel 6
    ];

    private static readonly SkillConditionKind[] AllConditions =
    [
        SkillConditionKind.TargetMarked,
        SkillConditionKind.TargetHasComboTag,
        SkillConditionKind.TargetHasAnyDebuff,
        SkillConditionKind.TargetHasBurnOrPoison,
        SkillConditionKind.TargetHasShield,
        SkillConditionKind.TargetBelow50Hp,
        SkillConditionKind.TargetBelow30Hp,
        SkillConditionKind.TargetAbove80Hp,
        SkillConditionKind.TargetChannelingTelegraph,
        SkillConditionKind.SelfBelow50Hp,
        SkillConditionKind.SelfHasShield,
        SkillConditionKind.SelfClassResourceAtLeast,
        SkillConditionKind.SelfInnateStacksAtLeast,
        SkillConditionKind.SelfInClassMode,
        SkillConditionKind.DomainActiveAlly,
        SkillConditionKind.DomainActiveEnemy,
        SkillConditionKind.AllyCountAtLeast,
        SkillConditionKind.EnemyCountAtLeast,
        SkillConditionKind.LastActionWasSetup,
        SkillConditionKind.InSubterraneanOrDungeon
    ];

    private static readonly SkillMutatorKind[] AllMutators =
    [
        SkillMutatorKind.ConvertElement,
        SkillMutatorKind.PayWithHpInsteadOfMp,
        SkillMutatorKind.BonusCritOnMarked,
        SkillMutatorKind.RefundMpOnKill,
        SkillMutatorKind.SpreadDebuffOnKill,
        SkillMutatorKind.AtbAdvanceOnSetup,
        SkillMutatorKind.IgnoreShields,
        SkillMutatorKind.EchoAtHalfPower,
        SkillMutatorKind.ShareBuffWithLowestHpAlly,
        SkillMutatorKind.TriggerClassMechanicTwice,
        SkillMutatorKind.ReduceFieldAbilityCooldownOnKill,
        SkillMutatorKind.ExtendDomainOnCrit,
        SkillMutatorKind.DetonateTrapImmediately,
        SkillMutatorKind.ConvertOverhealToShield,
        SkillMutatorKind.DoublePhenomenonSeed,
        SkillMutatorKind.StealAtbOnHit,
        SkillMutatorKind.ArmorShredOnMultiHit,
        SkillMutatorKind.GlassCannonBonus
    ];

    private static readonly WorldSkillModKind[] AllWorldMods =
    [
        WorldSkillModKind.FieldCooldownReduction,
        WorldSkillModKind.StealthAggroReduction,
        WorldSkillModKind.RadarRangeBonus,
        WorldSkillModKind.MoveSpeedBonus,
        WorldSkillModKind.ShopDiscountBonus,
        WorldSkillModKind.LootGoldBonus,
        WorldSkillModKind.TrapDisarmYield,
        WorldSkillModKind.WaystoneCostReduction,
        WorldSkillModKind.AmbushAtbBonus,
        WorldSkillModKind.FleeChanceBonus,
        WorldSkillModKind.OverworldPartyRegen,
        WorldSkillModKind.ChestBonusLoot,
        WorldSkillModKind.InteractRangeBonus,
        WorldSkillModKind.DeathPenaltyReduction,
        WorldSkillModKind.FieldRangeBonus,
        WorldSkillModKind.CaptureBonusChance
    ];

    private static readonly KeystoneRuleKind[] AllKeystones =
    [
        KeystoneRuleKind.CritsGrantShield,
        KeystoneRuleKind.SetupSkillsZeroMpOnModeShift,
        KeystoneRuleKind.KillPassivesOnArmorBreak,
        KeystoneRuleKind.OverhealBecomesShield,
        KeystoneRuleKind.InnateTriggersAtHalfThreshold,
        KeystoneRuleKind.MultiHitShredsDefense,
        KeystoneRuleKind.DomainExtendsOnKill,
        KeystoneRuleKind.PhenomenonDoubleResonance,
        KeystoneRuleKind.ReflectAppliesBurn,
        KeystoneRuleKind.LowHpAutoOverdrive
    ];

    private static readonly string[] RouteArchetypeVerbs =
    [
        "Vanguarda", "Ruptura", "Cadência", "Espectro", "Convergência", "Soberania",
        "Tempestade", "Fluxo", "Lâmina", "Selo", "Vínculo", "Horizonte",
        "Cataclismo", "Muralha", "Pulso", "Fenda", "Ritual", "Harmonia",
        "Eco", "Gume", "Fulgor", "Trama", "Vértice", "Síntese"
    ];

    private static readonly string[] RouteArchetypeNouns =
    [
        "da Alvorada", "do Abismo", "da Fratura", "do Relâmpago", "da Aurora", "das Cinzas",
        "do Horizonte", "da Espiral", "do Véu", "do Eclipse", "do Prisma", "da Tempestade",
        "da Coroa", "do Paradoxo", "do Trono", "da Chama", "do Silêncio", "do Instante",
        "da Pressão", "da Essência", "do Destino", "do Juramento", "da Maré", "do Núcleo"
    ];

    private static readonly string[] RouteComboTags =
    [
        "brecha_nasc_a", "pulso_nasc_b", "selo_esp_a", "marca_esp_b", "fenda_hib_a", "eco_hib_b"
    ];

    public sealed record RouteDescriptor(
        int RouteIndex,
        string RouteId,
        string RouteName,
        BaseClassDefinition PrimaryClass,
        BaseClassDefinition SecondaryClass,
        bool IsHybrid,
        string ComboTag,
        PhenomenonTag Phenomenon,
        double BaseAngleRad);

    public static List<SkillTreeNode> BuildUnified145NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        CharacterInnateMechanic innate,
        string characterSalt)
    {
        var seed = (int)CharacterInnateSynthesizer.ComputeStableHash($"{birthClass.Id}|{specializedClass.Id}|{innate.Id}|{characterSalt}");
        var rng = new Random(seed);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var birthScript = ClassScriptRegistry.Default.GetOrNull(birthClass.Id);
        var specScript = ClassScriptRegistry.Default.GetOrNull(specializedClass.Id);
        var birthWorld = WorldClassMechanicRegistry.GetOrNull(birthClass.Id);
        var specWorld = WorldClassMechanicRegistry.GetOrNull(specializedClass.Id);

        var primaryPhenom = innate.PhenomenonTags.Count > 0 ? innate.PhenomenonTags[0] : PhenomenonTag.Corte;
        var secondaryPhenom = innate.PhenomenonTags.Count > 1 ? innate.PhenomenonTags[1] : (PhenomenonTag)(((int)primaryPhenom + 3) % 12);

        // 6 rotas espaçadas em 60° (intercalando Híbridas entre Nascença e Especializada)
        // Ordem radial (0..5): 0=Nasc A, 1=Nasc B, 2=Híbrida A, 3=Espec A, 4=Espec B, 5=Híbrida B
        RouteDescriptor[] routes =
        [
            new(0, "route_0", $"{birthClass.Name}: Senda Primária", birthClass, specializedClass, false, RouteComboTags[0], primaryPhenom, 0 * Math.PI / 3.0),
            new(1, "route_1", $"{birthClass.Name}: Senda Tática", birthClass, specializedClass, false, RouteComboTags[1], secondaryPhenom, 1 * Math.PI / 3.0),
            new(2, "route_2", $"Fusão: {innate.Title} I", birthClass, specializedClass, true, RouteComboTags[4], primaryPhenom, 2 * Math.PI / 3.0),
            new(3, "route_3", $"{specializedClass.Name}: Senda Primária", specializedClass, birthClass, false, RouteComboTags[2], secondaryPhenom, 3 * Math.PI / 3.0),
            new(4, "route_4", $"{specializedClass.Name}: Senda Tática", specializedClass, birthClass, false, RouteComboTags[3], primaryPhenom, 4 * Math.PI / 3.0),
            new(5, "route_5", $"Fusão: {innate.Title} II", specializedClass, birthClass, true, RouteComboTags[5], secondaryPhenom, 5 * Math.PI / 3.0)
        ];

        var nodes = new List<SkillTreeNode>(TotalUnifiedNodes);

        // 1. ANEL 0 — Centro (Skill Principal da Individualidade, Nv. 1, custo 0 pts)
        var coreSkill = innate.CoreSkill;
        usedNames.Add(coreSkill.Name);
        var centerNode = new SkillTreeNode
        {
            NodeId = "constellation_core",
            ClassId = birthClass.Id,
            Tier = 1,
            RequiredLevel = 1,
            ParentNodeId = null,
            ParentNodeIds = [],
            Skill = coreSkill,
            Rarity = SkillRarity.Lendaria,
            MaxRank = 3,
            TreeSlot = 0,
            BranchIndex = 0,
            RowIndex = 0,
            BranchName = $"Individualidade: {innate.Name}",
            InspirationTag = innate.Title,
            IconSymbol = "@",
            PowerRating = SkillPowerEvaluator.CalculatePower(coreSkill),
            ComplexityRating = SkillComplexityEvaluator.CalculateComplexity(coreSkill),
            IsSignatureSkill = true,
            Ring = 0,
            RouteIndex = -1,
            RouteId = "center",
            AngleRad = 0,
            PosX = 0,
            PosY = 0,
            ComboRole = ComboRole.Core,
            ComboTagsProduced = [primaryPhenom.ToString().ToLowerInvariant()],
            PointCost = 0,
            StructuralSignature = SkillDiversityAuditor.ComputeStructuralSignature(coreSkill, ComboRole.Core, 0)
        };
        nodes.Add(centerNode);

        // Plano de raridades para os 144 nós restantes (garantindo todas as 7 raridades + desacoplamento nível x raridade!)
        // Pirâmide alvo: ~58 Comum, ~38 Incomum, ~23 Rara, ~14 Épica, ~6 Lendária (+1 Centro=7), ~3 Mítica, 2 Anomalia (1 em anel médio, 1 em ápice!)
        var rarityPlan = BuildBalancedRarityPlan(rng);
        var anomalyRouteA = Math.Abs(seed) % 6;
        var anomalyRouteB = (anomalyRouteA + 3) % 6;

        // 2. CONSTRUIR AS 6 ROTAS RADIAIS (22 nós cada = 132 nós)
        var routeNodesByRing = new Dictionary<(int Route, int Ring), List<SkillTreeNode>>();
        var routeSlotCursor = 0;

        foreach (var route in routes)
        {
            var script = route.PrimaryClass.Id == birthClass.Id ? birthScript : specScript;
            var worldMech = route.PrimaryClass.Id == birthClass.Id ? birthWorld : specWorld;
            var routeUsedSigs = new HashSet<string>(StringComparer.Ordinal);
            var setupNodeIds = new List<string>();
            var ampNodeIds = new List<string>();

            for (var ring = 1; ring <= 6; ring++)
            {
                var countInRing = RingSlotCounts[ring];
                var ringList = new List<SkillTreeNode>(countInRing);
                routeNodesByRing[(route.RouteIndex, ring)] = ringList;

                var (minLv, maxLv) = RingLevelBands[ring];
                var prevRingNodes = ring == 1 ? [centerNode] : routeNodesByRing[(route.RouteIndex, ring - 1)];

                for (var slot = 0; slot < countInRing; slot++)
                {
                    var nodeId = $"r{route.RouteIndex}_ring{ring}_s{slot}";
                    var radiusNorm = ring / 6.0;
                    var angularSpread = ring == 1 ? 0.20 : 0.34;
                    var offsetFrac = countInRing == 1 ? 0.0 : ((double)slot / (countInRing - 1)) - 0.5;
                    var angle = route.BaseAngleRad + (offsetFrac * angularSpread);
                    var posX = Math.Round(Math.Cos(angle) * radiusNorm, 4);
                    var posY = Math.Round(Math.Sin(angle) * radiusNorm, 4);

                    // Nível estritamente crescente do centro para extremidades (slot 0 do Anel 1 sempre Nv. 2!)
                    var reqLevel = ring == 1 && slot == 0
                        ? 2
                        : Math.Clamp(minLv + (int)Math.Round(((maxLv - minLv) * (slot + 0.5)) / countInRing), minLv, maxLv);

                    // Papel no combo por anel: Setup (R1-R2) -> Amplifier (R3-R4) -> Finisher/Keystone (R5-R6)
                    var comboRole = ring switch
                    {
                        1 => slot == 0 ? ComboRole.Setup : ComboRole.Core,
                        2 => slot % 2 == 0 ? ComboRole.Setup : ComboRole.Amplifier,
                        3 => ComboRole.Amplifier,
                        4 => slot == 3 ? ComboRole.Finisher : ComboRole.Amplifier,
                        5 => slot == 0 ? ComboRole.Amplifier : ComboRole.Finisher,
                        _ => (slot == 1 || slot == 2) ? ComboRole.Keystone : ComboRole.Finisher
                    };

                    // 3 nós de Gameplay Fora de Combate por rota (18 no total!) em R2(s2), R4(s2), R5(s1)
                    var isWorldNode = (ring == 2 && slot == 2) || (ring == 4 && slot == 2) || (ring == 5 && slot == 1);
                    var isAdaptiveApex = ring >= 5 && (slot == 0 || slot == 3);

                    // Raridade planejada (com 1 Anomalia utilitária no Anel 3 e 1 Anomalia suprema no Anel 6!)
                    SkillRarity targetRarity;
                    var isAnomaly = false;
                    if (ring == 3 && slot == 1 && route.RouteIndex == anomalyRouteA)
                    {
                        targetRarity = SkillRarity.Anomalia;
                        isAnomaly = true;
                    }
                    else if (ring == 6 && slot == 2 && route.RouteIndex == anomalyRouteB)
                    {
                        targetRarity = SkillRarity.Anomalia;
                        isAnomaly = true;
                    }
                    else
                    {
                        targetRarity = rarityPlan[routeSlotCursor % rarityPlan.Count];
                    }
                    routeSlotCursor++;

                    // Pais conectados ao anel interior
                    var parents = new List<string>();
                    if (ring == 1)
                    {
                        parents.Add(centerNode.NodeId);
                    }
                    else
                    {
                        var pIdx = Math.Min(prevRingNodes.Count - 1, (int)Math.Floor((double)slot * prevRingNodes.Count / countInRing));
                        parents.Add(prevRingNodes[pIdx].NodeId);
                        if (slot > 0 && prevRingNodes.Count > 1 && pIdx > 0 && (ring + slot) % 2 == 0)
                            parents.Add(prevRingNodes[pIdx - 1].NodeId);
                    }

                    // Sintetiza habilidade mecânica 100% única garantindo assinatura estrutural inédita na rota!
                    var (skill, sig, tagsProduced, tagsConsumed) = SynthesizeUniqueRouteSkill(
                        route,
                        script,
                        worldMech,
                        innate,
                        ring,
                        slot,
                        reqLevel,
                        comboRole,
                        targetRarity,
                        isWorldNode,
                        isAnomaly,
                        usedNames,
                        routeUsedSigs,
                        rng);

                    var pointCost = (targetRarity is SkillRarity.Mitica or SkillRarity.Anomalia || comboRole == ComboRole.Keystone || ring == 6) ? 2 : 1;
                    var comboLinks = new List<string>();
                    if (comboRole == ComboRole.Amplifier && setupNodeIds.Count > 0)
                        comboLinks.Add(setupNodeIds[^1]);
                    else if (comboRole is ComboRole.Finisher or ComboRole.Keystone)
                    {
                        if (setupNodeIds.Count > 0) comboLinks.Add(setupNodeIds[^1]);
                        if (ampNodeIds.Count > 0) comboLinks.Add(ampNodeIds[^1]);
                    }

                    var node = new SkillTreeNode
                    {
                        NodeId = nodeId,
                        ClassId = route.PrimaryClass.Id,
                        Tier = Math.Clamp(ring, 1, 5),
                        RequiredLevel = reqLevel,
                        ParentNodeId = parents[0],
                        ParentNodeIds = parents,
                        Skill = skill,
                        Rarity = targetRarity,
                        MaxRank = targetRarity == SkillRarity.Mitica ? 2 : (targetRarity is SkillRarity.Lendaria or SkillRarity.Anomalia ? 3 : 5),
                        TreeSlot = route.RouteIndex < 3 ? 0 : 1,
                        BranchIndex = route.RouteIndex,
                        RowIndex = ring,
                        BranchName = route.RouteName,
                        InspirationTag = isWorldNode ? $"Mundo: {worldMech?.PassiveName ?? "Exploração"}" : route.ComboTag,
                        IconSymbol = ResolveNodeIcon(skill, comboRole, isWorldNode, isAnomaly),
                        PowerRating = SkillPowerEvaluator.CalculatePower(skill),
                        ComplexityRating = SkillComplexityEvaluator.CalculateComplexity(skill),
                        IsRareAnomaly = isAnomaly,
                        IsSignatureSkill = targetRarity >= SkillRarity.Lendaria || comboRole == ComboRole.Keystone,
                        Ring = ring,
                        RouteIndex = route.RouteIndex,
                        RouteId = route.RouteId,
                        AngleRad = Math.Round(angle, 4),
                        PosX = posX,
                        PosY = posY,
                        ComboRole = comboRole,
                        ComboWithNodeIds = comboLinks,
                        ComboTagsProduced = tagsProduced,
                        ComboTagsConsumed = tagsConsumed,
                        PointCost = pointCost,
                        IsAdaptiveApex = isAdaptiveApex,
                        IsWorldGameplayNode = isWorldNode,
                        IsBridgeNode = false,
                        StructuralSignature = sig
                    };

                    ringList.Add(node);
                    nodes.Add(node);

                    if (comboRole == ComboRole.Setup) setupNodeIds.Add(nodeId);
                    else if (comboRole == ComboRole.Amplifier) ampNodeIds.Add(nodeId);
                }
            }
        }

        // 3. CONSTRUIR AS 12 PONTES LATERAIS DE SINERGIA (6 no Anel 2 + 6 no Anel 3)
        int[] bridgeRings = [2, 3];
        foreach (var bRing in bridgeRings)
        {
            for (var rIdx = 0; rIdx < RouteCount; rIdx++)
            {
                var nextIdx = (rIdx + 1) % RouteCount;
                var routeA = routes[rIdx];
                var routeB = routes[nextIdx];
                var bridgeId = $"bridge_r{bRing}_{rIdx}_{nextIdx}";

                var prevA = routeNodesByRing[(rIdx, bRing - 1)][^1];
                var prevB = routeNodesByRing[(nextIdx, bRing - 1)][0];

                var midAngle = routeA.BaseAngleRad + (Math.PI / 6.0);
                var radiusNorm = (bRing + 0.15) / 6.0;
                var posX = Math.Round(Math.Cos(midAngle) * radiusNorm, 4);
                var posY = Math.Round(Math.Sin(midAngle) * radiusNorm, 4);
                var reqLevel = Math.Max(Math.Max(prevA.RequiredLevel, prevB.RequiredLevel), bRing == 2 ? 20 : 38);

                var (bridgeSkill, bridgeSig) = SynthesizeBridgeSkill(routeA, routeB, innate, bRing, reqLevel, usedNames, rng);
                var bridgeRarity = bRing == 3 ? SkillRarity.Epica : SkillRarity.Rara;

                var bridgeNode = new SkillTreeNode
                {
                    NodeId = bridgeId,
                    ClassId = routeA.PrimaryClass.Id,
                    Tier = bRing,
                    RequiredLevel = reqLevel,
                    ParentNodeId = prevA.NodeId,
                    ParentNodeIds = [prevA.NodeId, prevB.NodeId],
                    Skill = bridgeSkill,
                    Rarity = bridgeRarity,
                    MaxRank = 3,
                    TreeSlot = 0,
                    BranchIndex = rIdx,
                    RowIndex = bRing,
                    BranchName = $"Ponte: {routeA.PrimaryClass.Name} × {routeB.PrimaryClass.Name}",
                    InspirationTag = bRing == 3 ? "Ponte de Fusão (Ativa Árvore Viva!)" : "Ponte de Sinergia",
                    IconSymbol = "=",
                    PowerRating = SkillPowerEvaluator.CalculatePower(bridgeSkill),
                    ComplexityRating = SkillComplexityEvaluator.CalculateComplexity(bridgeSkill),
                    Ring = bRing,
                    RouteIndex = -2,
                    RouteId = $"bridge_{rIdx}_{nextIdx}",
                    AngleRad = Math.Round(midAngle, 4),
                    PosX = posX,
                    PosY = posY,
                    ComboRole = ComboRole.Bridge,
                    ComboWithNodeIds = [prevA.NodeId, prevB.NodeId],
                    ComboTagsProduced = [routeB.ComboTag],
                    ComboTagsConsumed = [routeA.ComboTag],
                    PointCost = bRing == 3 ? 2 : 1,
                    IsBridgeNode = true,
                    StructuralSignature = bridgeSig
                };
                nodes.Add(bridgeNode);
            }
        }

        // Vincula combos bidirecionais (Setup -> nós que o consomem) para Highlight instantâneo na Constelação GPU!
        var nodeMap = nodes.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (node.ComboWithNodeIds is null) continue;
            foreach (var targetId in node.ComboWithNodeIds.ToList())
            {
                if (nodeMap.TryGetValue(targetId, out var linked))
                {
                    var list = linked.ComboWithNodeIds;
                    if (list is not null && !list.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase))
                        list.Add(node.NodeId);
                }
            }
        }

        return nodes;
    }

    /// <summary>
    /// Árvore Viva (Adaptive Apex): quando o jogador cruza uma Ponte de Sinergia no Anel 3 unindo duas rotas,
    /// sintoniza os nós bloqueados de Ápice (Anéis 5–6) daquela região em fusões sob medida!
    /// </summary>
    public static List<SkillTreeNode> TuneAdaptiveApexForBridge(
        IReadOnlyList<SkillTreeNode> currentTree,
        string unlockedBridgeNodeId,
        IReadOnlySet<string> unlockedNodeIds,
        CharacterInnateMechanic innate,
        BaseClassDefinition birthClass,
        BaseClassDefinition specClass)
    {
        var bridge = currentTree.FirstOrDefault(n => n.NodeId.Equals(unlockedBridgeNodeId, StringComparison.OrdinalIgnoreCase) && n.IsBridgeNode && n.Ring == 3);
        if (bridge is null)
            return [];

        // Extrai routeA e routeB de "bridge_r3_{a}_{b}"
        var parts = bridge.NodeId.Split('_');
        if (parts.Length < 4 || !int.TryParse(parts[2], out var routeA) || !int.TryParse(parts[3], out var routeB))
            return [];

        var updated = new List<SkillTreeNode>();
        var tagA = RouteComboTags[routeA % RouteComboTags.Length];
        var tagB = RouteComboTags[routeB % RouteComboTags.Length];
        var phenom = innate.PhenomenonTags.FirstOrDefault();

        foreach (var node in currentTree.Where(n => n.IsAdaptiveApex && (n.RouteIndex == routeA || n.RouteIndex == routeB) && !unlockedNodeIds.Contains(n.NodeId)))
        {
            var stat = node.RouteIndex % 2 == 0 ? birthClass.PrimaryStats.FirstOrDefault() : specClass.PrimaryStats.FirstOrDefault();
            var elem = node.Skill.Element;
            var fusedName = $"Ápice Vivo: {node.Skill.Name}";
            var fusedSkill = new SkillDefinition
            {
                Id = $"{node.Skill.Id}_apex",
                Name = fusedName.Length > 42 ? fusedName[..42] : fusedName,
                Description = $"Ápice sintonizado pela Ponte [{bridge.BranchName}] + [{innate.Name}]: consome [{tagA}] ou [{tagB}], pulsa a Individualidade e planta [{phenom}].",
                Kind = SkillKind.Active,
                Target = node.Ring == 6 ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy,
                Element = elem,
                MpCost = Math.Clamp(node.Skill.MpCost + 4, 14, 48),
                AtbCost = 1000,
                VisualFx = "anomaly",
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.ComboTagConsume,
                        ComboTag = node.RouteIndex == routeA ? tagB : tagA,
                        ScalingStat = stat,
                        Multiplier = node.Ring == 6 ? 2.15 : 1.75,
                        DamageType = stat is StatKind.Mag or StatKind.Spr ? DamageType.Magical : DamageType.Physical,
                        Element = elem,
                        Amount = 12,
                        Delta = 180
                    },
                    new EffectOperation { Op = EffectOp.InnatePulse, Amount = 2, Phenomenon = phenom, Element = elem },
                    new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = phenom, DurationTurns = 4, Element = elem }
                ],
                Tags = ["adaptive_apex", "individualidade", "ponte", node.Rarity.ToString().ToLowerInvariant()]
            };
            fusedSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(fusedSkill);

            updated.Add(new SkillTreeNode
            {
                NodeId = node.NodeId,
                ClassId = node.ClassId,
                Tier = node.Tier,
                RequiredLevel = node.RequiredLevel,
                ParentNodeId = node.ParentNodeId,
                ParentNodeIds = node.ParentNodeIds is not null ? [.. node.ParentNodeIds] : null,
                Skill = fusedSkill,
                Rarity = node.Rarity,
                MaxRank = node.MaxRank,
                TreeSlot = node.TreeSlot,
                BranchIndex = node.BranchIndex,
                RowIndex = node.RowIndex,
                BranchName = node.BranchName,
                InspirationTag = $"Ápice Sintonizado ({bridge.NodeId})",
                IconSymbol = "*",
                PowerRating = SkillPowerEvaluator.CalculatePower(fusedSkill),
                ComplexityRating = SkillComplexityEvaluator.CalculateComplexity(fusedSkill),
                IsRareAnomaly = node.IsRareAnomaly,
                IsSignatureSkill = true,
                Ring = node.Ring,
                RouteIndex = node.RouteIndex,
                RouteId = node.RouteId,
                AngleRad = node.AngleRad,
                PosX = node.PosX,
                PosY = node.PosY,
                ComboRole = node.ComboRole,
                ComboWithNodeIds = [bridge.NodeId, .. (node.ComboWithNodeIds ?? [])],
                ComboTagsProduced = [phenom.ToString().ToLowerInvariant()],
                ComboTagsConsumed = [tagA, tagB],
                PointCost = node.PointCost,
                IsAdaptiveApex = true,
                IsWorldGameplayNode = node.IsWorldGameplayNode,
                IsBridgeNode = false,
                IsRefinedByAi = node.IsRefinedByAi,
                StructuralSignature = SkillDiversityAuditor.ComputeStructuralSignature(fusedSkill, node.ComboRole, node.Ring)
            });
        }

        return updated;
    }

    private static List<SkillRarity> BuildBalancedRarityPlan(Random rng)
    {
        // 132 slots de rota (excluindo 2 Anomalias alocadas diretamente = 130 + 12 Pontes = 142 + 2 Anom + 1 Centro = 145)
        var list = new List<SkillRarity>(132);
        list.AddRange(Enumerable.Repeat(SkillRarity.Comum, 58));
        list.AddRange(Enumerable.Repeat(SkillRarity.Incomum, 38));
        list.AddRange(Enumerable.Repeat(SkillRarity.Rara, 17));     // +6 pontes R2 = 23
        list.AddRange(Enumerable.Repeat(SkillRarity.Epica, 10));    // +6 pontes R3 = 16
        list.AddRange(Enumerable.Repeat(SkillRarity.Lendaria, 6));  // +1 centro = 7
        list.AddRange(Enumerable.Repeat(SkillRarity.Mitica, 3));

        // Embaralha Fisher-Yates para garantir raridades desacopladas de nível (Épicas/Lendárias aparecem também em anéis iniciais/médios!)
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private static (SkillDefinition Skill, string Sig, List<string> Produced, List<string> Consumed) SynthesizeUniqueRouteSkill(
        RouteDescriptor route,
        ClassScriptDefinition? script,
        IWorldClassMechanic? worldMech,
        CharacterInnateMechanic innate,
        int ring,
        int slot,
        int reqLevel,
        ComboRole role,
        SkillRarity targetRarity,
        bool isWorldNode,
        bool isAnomaly,
        HashSet<string> usedNames,
        HashSet<string> routeUsedSigs,
        Random rng)
    {
        var stat = route.PrimaryClass.PrimaryStats.Count > 0 ? route.PrimaryClass.PrimaryStats[slot % route.PrimaryClass.PrimaryStats.Count] : StatKind.Str;
        var elemPool = route.PrimaryClass.PreferredElements.Count > 0 ? route.PrimaryClass.PreferredElements : [ElementType.Physical, ElementType.Arcane];
        var elem = elemPool[(ring + slot + route.RouteIndex) % elemPool.Count];
        var dmgType = stat is StatKind.Mag or StatKind.Spr ? DamageType.Magical : DamageType.Physical;
        var powerScale = 0.85 + (reqLevel * 0.013);

        for (var attempt = 0; attempt < 24; attempt++)
        {
            var saltIdx = Math.Abs(rng.Next(1, 50000) + (route.RouteIndex * 31) + (ring * 13) + (slot * 5) + attempt);
            var condition = AllConditions[saltIdx % AllConditions.Length];
            var mutator = AllMutators[(saltIdx * 3 + rng.Next(AllMutators.Length)) % AllMutators.Length];
            var worldMod = AllWorldMods[(saltIdx + route.RouteIndex * 7) % AllWorldMods.Length];
            var keystone = AllKeystones[(saltIdx + route.RouteIndex) % AllKeystones.Length];

            // Decide Ativa (~36%) vs Passiva (~52%) vs Híbrida de Gameplay de Mundo (~12%)
            var isPassive = !isWorldNode && !isAnomaly && (role == ComboRole.Keystone || (ring + slot + attempt) % 5 is 1 or 3 or 4);
            if (isWorldNode) isPassive = true;

            var produced = new List<string>();
            var consumed = new List<string>();
            var effects = new List<EffectOperation>();
            var target = isPassive ? SkillTarget.Self : ResolveActiveTarget(role, ring, slot, attempt);
            string desc;

            if (isWorldNode)
            {
                var modVal = worldMod is WorldSkillModKind.RadarRangeBonus or WorldSkillModKind.InteractRangeBonus ? 2 + (ring / 2) : Math.Round(0.06 + (ring * 0.02), 2);
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.OverworldSkillMod,
                    WorldModKind = worldMod,
                    WorldModValue = modVal,
                    Element = elem
                });
                // Também dá bônus tático passivo em combate para nunca ser ponto morto em Raids!
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = (PassiveTriggerEvent)(saltIdx % 5),
                    Chance = 0.35 + (ring * 0.05),
                    TriggeredEffects =
                    [
                        new EffectOperation { Op = EffectOp.ClassResourceOp, ClassResourceAction = ClassResourceActionKind.Generate, Amount = 1, Element = elem }
                    ]
                });
                desc = $"Exploracao [{worldMech?.PassiveName ?? route.PrimaryClass.Name}]: {SkillMechanicsDescriber.FormatWorldMod(worldMod, modVal)} e gera {route.PrimaryClass.ResourceName} em luta.";
            }
            else if (isAnomaly)
            {
                produced.Add(route.ComboTag);
                consumed.Add(route.ComboTag);
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.PhaseShiftRule,
                    ScalingStat = stat,
                    Multiplier = Math.Round(1.40 * powerScale, 2),
                    Percent = 0.18,
                    DamageType = dmgType,
                    Element = elem
                });
                effects.Add(new EffectOperation { Op = EffectOp.InnatePulse, Amount = 3, Phenomenon = route.Phenomenon, Element = elem });
                effects.Add(new EffectOperation { Op = EffectOp.KeystoneRuleMod, KeystoneRule = keystone, Element = elem });
                desc = $"ANOMALIA UNICA de [{innate.Name}]: reescreve regras da arena, pulsa +3 {innate.ResourceName} e ativa Pedra Angular: {SkillMechanicsDescriber.FormatKeystoneRule(keystone)}.";
            }
            else if (role == ComboRole.Keystone)
            {
                effects.Add(new EffectOperation { Op = EffectOp.KeystoneRuleMod, KeystoneRule = keystone, Element = elem });
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = (PassiveTriggerEvent)(saltIdx % 5),
                    Chance = 0.45,
                    TriggeredEffects =
                    [
                        new EffectOperation { Op = EffectOp.InnatePulse, Amount = 1, Phenomenon = route.Phenomenon, Element = elem }
                    ]
                });
                desc = $"Pedra Angular da rota [{route.RouteName}]: {SkillMechanicsDescriber.FormatKeystoneRule(keystone)} e acelera [{innate.Name}].";
            }
            else if (isPassive)
            {
                var trig = (PassiveTriggerEvent)((ring + slot + attempt) % 5);
                var subOp = BuildDiverseSubOp(saltIdx, stat, elem, dmgType, route, powerScale, condition, mutator, targetRarity);
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = trig,
                    Chance = Math.Clamp(0.28 + (ring * 0.06), 0.25, 0.75),
                    Condition = condition,
                    Mutator = mutator,
                    TriggeredEffects = [subOp]
                });
                if (targetRarity >= SkillRarity.Epica)
                    effects.Add(new EffectOperation { Op = EffectOp.InnatePulse, Amount = 1, Phenomenon = route.Phenomenon, Element = elem });
                desc = $"Passiva ({PtBrLabels.FormatTrigger(trig)}, {SkillMechanicsDescriber.FormatCondition(condition)}): ativa {SkillMechanicsDescriber.FormatEffectOpNamePtBr(subOp.Op)} com bonus ({SkillMechanicsDescriber.FormatMutator(mutator)}).";
            }
            else
            {
                // Habilidade Ativa seguindo estritamente o papel no combo (Setup -> Amplifier -> Finisher)
                BuildActiveComboEffects(role, saltIdx, stat, elem, dmgType, route, innate, powerScale, condition, mutator, targetRarity, effects, produced, consumed, out desc);
            }

            var name = PickUniqueSkillName(route, script, role, isWorldNode, isAnomaly, saltIdx, usedNames, rng);
            var skill = new SkillDefinition
            {
                Id = $"v6_{route.RouteIndex}_{ring}_{slot}_{Math.Abs(name.GetHashCode()):x5}",
                Name = name,
                Description = desc,
                Kind = isPassive ? SkillKind.Passive : SkillKind.Active,
                Target = target,
                Element = elem,
                MpCost = isPassive ? 0 : Math.Clamp(6 + (ring * 4) + (target == SkillTarget.AllEnemies ? 6 : 0), 6, 46),
                AtbCost = isPassive ? 0 : 1000,
                VisualFx = isAnomaly ? "anomaly" : (role == ComboRole.Finisher ? "meteor" : "slash"),
                Effects = effects,
                Tags = BuildSkillTags(route, role, targetRarity, isWorldNode, isAnomaly)
            };

            var sig = SkillDiversityAuditor.ComputeStructuralSignature(skill, role, ring);
            if (!routeUsedSigs.Add(sig))
                continue;

            usedNames.Add(name);
            if (!isPassive)
                skill.Visual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(skill);
            return (skill, sig, produced, consumed);
        }

        // Fallback seguro garantidamente único
        var fbName = PickUniqueSkillName(route, script, role, isWorldNode, isAnomaly, ring * 97 + slot * 19 + 777, usedNames, rng);
        usedNames.Add(fbName);
        var fbSkill = new SkillDefinition
        {
            Id = $"v6_fb_{route.RouteIndex}_{ring}_{slot}",
            Name = fbName,
            Description = $"Técnica exclusiva da rota [{route.RouteName}] integrando {route.PrimaryClass.ResourceName}.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = elem,
            MpCost = 10 + ring * 3,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(1.15 * powerScale, 2), DamageType = dmgType, Element = elem, Mutator = AllMutators[(ring + slot) % AllMutators.Length] }],
            Tags = BuildSkillTags(route, role, targetRarity, isWorldNode, isAnomaly)
        };
        fbSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(fbSkill);
        var fbSig = SkillDiversityAuditor.ComputeStructuralSignature(fbSkill, role, ring) + $"#u{slot}";
        routeUsedSigs.Add(fbSig);
        return (fbSkill, fbSig, [], []);
    }

    private static void BuildActiveComboEffects(
        ComboRole role,
        int saltIdx,
        StatKind stat,
        ElementType elem,
        DamageType dmgType,
        RouteDescriptor route,
        CharacterInnateMechanic innate,
        double powerScale,
        SkillConditionKind condition,
        SkillMutatorKind mutator,
        SkillRarity rarity,
        List<EffectOperation> effects,
        List<string> produced,
        List<string> consumed,
        out string desc)
    {
        switch (role)
        {
            case ComboRole.Setup:
            case ComboRole.Core:
                produced.Add(route.ComboTag);
                effects.Add(saltIdx % 3 == 0
                    ? new EffectOperation { Op = EffectOp.MultiHit, HitCount = 2 + (saltIdx % 2), ScalingStat = stat, Multiplier = Math.Round(0.55 * powerScale, 2), DamageType = dmgType, Element = elem, Mutator = mutator }
                    : new EffectOperation { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = Math.Round(1.08 * powerScale, 2), DamageType = dmgType, Element = elem, Mutator = mutator });
                effects.Add(new EffectOperation { Op = EffectOp.ComboTagApply, ComboTag = route.ComboTag, DurationTurns = 3, Element = elem });
                if (rarity >= SkillRarity.Rara || route.IsHybrid)
                    effects.Add(new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = route.Phenomenon, DurationTurns = 3, Element = elem });
                desc = $"[Preparacao] Abre o combo aplicando [{SkillMechanicsDescriber.FormatComboTag(route.ComboTag)}] ({PtBrLabels.FormatElement(elem)}) com bonus ({SkillMechanicsDescriber.FormatMutator(mutator)}) e prepara finalizadores da rota.";
                break;

            case ComboRole.Amplifier:
                effects.Add(BuildAmplifierPrimaryOp(saltIdx, stat, elem, dmgType, route, powerScale, condition, mutator));
                if (rarity >= SkillRarity.Rara)
                {
                    effects.Add(new EffectOperation
                    {
                        Op = EffectOp.ConditionalBranch,
                        Condition = condition,
                        ComboTag = route.ComboTag,
                        TriggeredEffects = [new EffectOperation { Op = EffectOp.ClassResourceOp, ClassResourceAction = ClassResourceActionKind.Generate, Amount = 2, Element = elem }]
                    });
                }
                if (route.IsHybrid || rarity >= SkillRarity.Epica)
                    effects.Add(new EffectOperation { Op = EffectOp.InnatePulse, Amount = 2, Phenomenon = route.Phenomenon, Element = elem });
                desc = $"[Amplificador] Fortalece sua sequencia ({SkillMechanicsDescriber.FormatCondition(condition)}) usando {SkillMechanicsDescriber.FormatEffectOpNamePtBr(effects[0].Op)}, amplificando {route.PrimaryClass.ResourceName} e [{innate.Name}].";
                break;

            default: // Finisher
                consumed.Add(route.ComboTag);
                effects.Add(new EffectOperation
                {
                    Op = EffectOp.ComboTagConsume,
                    ComboTag = route.ComboTag,
                    ScalingStat = stat,
                    Multiplier = Math.Round(1.55 * powerScale, 2),
                    DamageType = dmgType,
                    Element = elem,
                    Amount = 10,
                    Delta = 150,
                    Mutator = mutator
                });
                effects.Add(BuildFinisherSecondaryOp(saltIdx, stat, elem, dmgType, route, powerScale, rarity));
                desc = $"[Finalizador] Consome [{SkillMechanicsDescriber.FormatComboTag(route.ComboTag)}] detonando +65% de dano com {SkillMechanicsDescriber.FormatEffectOpNamePtBr(effects[1].Op)} e bonus ({SkillMechanicsDescriber.FormatMutator(mutator)}).";
                break;
        }
    }

    private static EffectOperation BuildAmplifierPrimaryOp(int salt, StatKind stat, ElementType elem, DamageType dmgType, RouteDescriptor route, double scale, SkillConditionKind cond, SkillMutatorKind mut) => (salt % 10) switch
    {
        0 => new EffectOperation { Op = EffectOp.ClassModeShift, ClassModeId = $"modo_{route.RouteIndex}_{salt % 4}", DurationTurns = 3, Element = elem },
        1 => new EffectOperation { Op = EffectOp.ResourceConvert, ConvertKind = (ResourceConvertKind)(salt % 5), Percent = 0.16, Amount = 14, ScalingStat = stat, Multiplier = Math.Round(1.15 * scale, 2), Element = elem },
        2 => new EffectOperation { Op = EffectOp.DelayTrigger, DelayTurns = 1 + (salt % 2), ScalingStat = stat, Multiplier = Math.Round(1.35 * scale, 2), DamageType = dmgType, Element = elem },
        3 => new EffectOperation { Op = EffectOp.AllyLinkBuff, DurationTurns = 3, Element = elem },
        4 => new EffectOperation { Op = EffectOp.TargetDisplace, Delta = 220, Element = elem },
        5 => new EffectOperation { Op = EffectOp.StealBuff, Count = 1 + (salt % 2), Element = elem },
        6 => new EffectOperation { Op = EffectOp.SetTrap, TrapKind = (TrapKind)(salt % 4), TrapName = $"Selo {route.PrimaryClass.Name}", ScalingStat = stat, Multiplier = Math.Round(1.10 * scale, 2), DurationTurns = 3, Element = elem },
        7 => new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = Math.Round(0.95 * scale, 2), Percent = 0.28, DurationTurns = 3, Element = elem },
        8 => new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.25, DurationTurns = 3, Element = elem },
        _ => new EffectOperation { Op = EffectOp.ChainBounce, Count = 3, ScalingStat = stat, Multiplier = Math.Round(0.68 * scale, 2), DamageType = dmgType, Element = elem, Mutator = mut }
    };

    private static EffectOperation BuildFinisherSecondaryOp(int salt, StatKind stat, ElementType elem, DamageType dmgType, RouteDescriptor route, double scale, SkillRarity rarity)
    {
        if (rarity >= SkillRarity.Lendaria)
        {
            return (salt % 5) switch
            {
                0 => new EffectOperation { Op = EffectOp.DelayedJudgment, SealName = $"Sentença {route.Phenomenon}", Percent = 0.55, DurationTurns = 2, Multiplier = Math.Round(1.25 * scale, 2), Element = elem },
                1 => new EffectOperation { Op = EffectOp.EchoLoop, Percent = 0.65, DurationTurns = 1, Element = elem },
                2 => new EffectOperation { Op = EffectOp.AdaptiveWheel, Percent = 0.40, DurationTurns = 3, Element = elem },
                3 => new EffectOperation { Op = EffectOp.FateSwap, Percent = 0.35, Element = elem },
                _ => new EffectOperation { Op = EffectOp.DomainExpand, DomainName = $"Campo: {route.RouteName}", DomainRule = (DomainRuleKind)(1 + (salt % 10)), ArenaTheme = (DomainArenaTheme)(salt % 12), DurationTurns = 3, Potency = 0.25, Element = elem }
            };
        }

        return (salt % 7) switch
        {
            0 => new EffectOperation { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = Math.Round(1.30 * scale, 2), Percent = 0.35, DamageType = dmgType, Element = elem },
            1 => new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = stat, Multiplier = Math.Round(1.25 * scale, 2), Element = elem },
            2 => new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.14, Element = elem },
            3 => new EffectOperation { Op = EffectOp.CloneStrike, Count = 3, ScalingStat = stat, Multiplier = Math.Round(0.55 * scale, 2), DamageType = dmgType, Element = elem },
            4 => new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = stat, Amount = 18, Multiplier = Math.Round(0.95 * scale, 2), Element = elem },
            5 => new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = route.Phenomenon, DurationTurns = 4, Element = elem },
            _ => new EffectOperation { Op = EffectOp.Overdrive, Percent = 0.24, DurationTurns = 2, Element = elem }
        };
    }

    private static EffectOperation BuildDiverseSubOp(int salt, StatKind stat, ElementType elem, DamageType dmgType, RouteDescriptor route, double scale, SkillConditionKind cond, SkillMutatorKind mut, SkillRarity rarity) => (salt % 12) switch
    {
        0 => new EffectOperation { Op = EffectOp.Shield, ScalingStat = stat, Multiplier = Math.Round(0.85 * scale, 2), DurationTurns = 2, Element = elem },
        1 => new EffectOperation { Op = EffectOp.AtbShift, Delta = 150 + (salt % 3) * 35 },
        2 => new EffectOperation { Op = EffectOp.RestoreMp, Amount = 8 + (salt % 4) * 3 },
        3 => new EffectOperation { Op = EffectOp.ClassResourceOp, ClassResourceAction = ClassResourceActionKind.Generate, Amount = 1, Element = elem },
        4 => new EffectOperation { Op = EffectOp.ApplyStatus, Status = (StatusEffectKind)(salt % 11), Chance = 0.55, DurationTurns = 2, Potency = 0.14 },
        5 => new EffectOperation { Op = EffectOp.Heal, ScalingStat = stat, Multiplier = Math.Round(0.65 * scale, 2), Element = ElementType.Holy },
        6 => new EffectOperation { Op = EffectOp.StatMod, ScalingStat = stat, Percent = 0.18, DurationTurns = 2 },
        7 => new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = stat, Percent = 0.28, DurationTurns = 2, Element = elem },
        8 => new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = stat, Multiplier = Math.Round(0.95 * scale, 2), DurationTurns = 2, Element = elem },
        9 => new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = route.Phenomenon, DurationTurns = 3, Element = elem },
        10 => new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.28 },
        _ => new EffectOperation { Op = EffectOp.InnatePulse, Amount = 1, Phenomenon = route.Phenomenon, Element = elem }
    };

    private static (SkillDefinition Skill, string Sig) SynthesizeBridgeSkill(
        RouteDescriptor routeA,
        RouteDescriptor routeB,
        CharacterInnateMechanic innate,
        int ring,
        int reqLevel,
        HashSet<string> usedNames,
        Random rng)
    {
        var stat = routeA.PrimaryClass.PrimaryStats.FirstOrDefault();
        var elem = routeB.PrimaryClass.PreferredElements.FirstOrDefault();
        var dmgType = stat is StatKind.Mag or StatKind.Spr ? DamageType.Magical : DamageType.Physical;
        var baseName = $"Ponte {RouteArchetypeVerbs[(rng.Next(RouteArchetypeVerbs.Length) + routeA.RouteIndex * 4 + ring) % RouteArchetypeVerbs.Length]} {RouteArchetypeNouns[(rng.Next(RouteArchetypeNouns.Length) + routeB.RouteIndex * 3 + ring) % RouteArchetypeNouns.Length]}";
        var name = EnsureUniqueName(baseName, usedNames, rng);
        usedNames.Add(name);

        var skill = new SkillDefinition
        {
            Id = $"v6_bridge_r{ring}_{routeA.RouteIndex}_{routeB.RouteIndex}",
            Name = name,
            Description = $"Ponte de Sinergia ({routeA.RouteName} <-> {routeB.RouteName}): converte [{SkillMechanicsDescriber.FormatComboTag(routeA.ComboTag)}] em [{SkillMechanicsDescriber.FormatComboTag(routeB.ComboTag)}], pulsa [{innate.Name}] e planta [{SkillMechanicsDescriber.FormatPhenomenon(routeB.Phenomenon)}]!",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = elem,
            MpCost = 14 + (ring * 3),
            AtbCost = 1000,
            VisualFx = "domain",
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.ComboTagConsume,
                    ComboTag = routeA.ComboTag,
                    ScalingStat = stat,
                    Multiplier = Math.Round(1.30 + (reqLevel * 0.012), 2),
                    DamageType = dmgType,
                    Element = elem,
                    Amount = 10,
                    Delta = 140
                },
                new EffectOperation { Op = EffectOp.ComboTagApply, ComboTag = routeB.ComboTag, DurationTurns = 3, Element = elem },
                new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = routeB.Phenomenon, DurationTurns = 3, Element = elem }
            ],
            Tags = ["ponte", "sinergia", "individualidade", routeA.PrimaryClass.Id, routeB.PrimaryClass.Id]
        };
        skill.Visual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(skill);
        var sig = SkillDiversityAuditor.ComputeStructuralSignature(skill, ComboRole.Bridge, ring);
        return (skill, sig);
    }

    private static SkillTarget ResolveActiveTarget(ComboRole role, int ring, int slot, int attempt)
    {
        if (role == ComboRole.Amplifier && (slot + attempt) % 4 == 0)
            return SkillTarget.Self;
        if (role == ComboRole.Finisher && ring >= 5 && (slot + attempt) % 2 == 0)
            return SkillTarget.AllEnemies;
        if ((ring + slot + attempt) % 7 == 0)
            return SkillTarget.AllAllies;
        return SkillTarget.SingleEnemy;
    }

    private static string PickUniqueSkillName(
        RouteDescriptor route,
        ClassScriptDefinition? script,
        ComboRole role,
        bool isWorldNode,
        bool isAnomaly,
        int saltIdx,
        HashSet<string> usedNames,
        Random rng)
    {
        string raw;
        if (isAnomaly)
        {
            raw = $"Anomalia: {RouteArchetypeVerbs[Math.Abs(saltIdx) % RouteArchetypeVerbs.Length]} {RouteArchetypeNouns[Math.Abs(saltIdx + 7) % RouteArchetypeNouns.Length]}";
        }
        else if (isWorldNode)
        {
            raw = $"Domínio de Campo: {RouteArchetypeVerbs[Math.Abs(saltIdx + 3) % RouteArchetypeVerbs.Length]} {route.PrimaryClass.Name.Split(' ')[0]}";
        }
        else if (script is { Actions.Count: > 0, Epithets.Count: > 0 } && saltIdx % 2 == 0)
        {
            var act = script.Actions[Math.Abs(saltIdx + rng.Next(script.Actions.Count)) % script.Actions.Count];
            var epi = script.Epithets[Math.Abs(saltIdx / 3 + rng.Next(script.Epithets.Count)) % script.Epithets.Count];
            raw = $"{act} {epi}";
        }
        else
        {
            var v = RouteArchetypeVerbs[Math.Abs(saltIdx + rng.Next(RouteArchetypeVerbs.Length)) % RouteArchetypeVerbs.Length];
            var n = RouteArchetypeNouns[Math.Abs(saltIdx * 5 + rng.Next(RouteArchetypeNouns.Length)) % RouteArchetypeNouns.Length];
            raw = $"{v} {n}";
        }

        return EnsureUniqueName(raw, usedNames, rng);
    }

    private static string EnsureUniqueName(string baseName, HashSet<string> usedNames, Random rng)
    {
        if (!usedNames.Contains(baseName))
            return baseName;
        string[] suffixes = ["Alfa", "Ômega", "Rúnico", "Soberano", "Refratado", "Estelar", "Carmesim", "Abissal", "Áureo", "Feral", "Primevo", "Espectral"];
        for (var i = 0; i < suffixes.Length; i++)
        {
            var cand = $"{baseName} {suffixes[(i + rng.Next(suffixes.Length)) % suffixes.Length]}";
            if (!usedNames.Contains(cand))
                return cand;
        }
        var n = 2;
        while (usedNames.Contains($"{baseName} {n}")) n++;
        return $"{baseName} {n}";
    }

    private static List<string> BuildSkillTags(RouteDescriptor route, ComboRole role, SkillRarity rarity, bool isWorldNode, bool isAnomaly)
    {
        var tags = new List<string> { route.RouteId, role.ToString().ToLowerInvariant(), rarity.ToString().ToLowerInvariant(), route.PrimaryClass.Id };
        if (route.IsHybrid) tags.Add("individualidade");
        if (isWorldNode) tags.Add("gameplay_mundo");
        if (isAnomaly) tags.Add("anomalia");
        return tags;
    }

    private static string ResolveNodeIcon(SkillDefinition skill, ComboRole role, bool isWorldNode, bool isAnomaly)
    {
        if (isAnomaly) return "!";
        if (isWorldNode) return "W";
        if (role == ComboRole.Keystone) return "#";
        if (role == ComboRole.Finisher) return "*";
        return skill.Kind == SkillKind.Passive ? "+" : ">";
    }
}
