using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor determinístico da Teia de Habilidades estilo Path of Exile (10×10 por classe × 2 = 200 nós).
/// - Origem no centro (4,4) irradiando horizontalmente, verticalmente e em diagonais com rodas/loops e convergências
/// - Sem títulos de colunas fixas e sem nenhum nome de anime ou jogo externo
/// - Sistema completo de Raridade (Comum -> Incomum -> Rara -> Épica -> Lendária -> Mítica -> ANOMALIA ultra-rara)
/// - Inclui habilidades fracas/modestas ("Comum") no miolo até técnicas lendárias/míticas coerentes com cada uma das 20 classes!
/// - Organizada estritamente por força (PowerRating crescente do centro para as bordas)
/// - Anomalia ultra-rara (~0,12% por nó elegível, máx. 1 por personagem — maioria dos personagens terá 0 Anomalias!)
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

    // Compatibilidade com referências anteriores
    public const int BranchesPerTree = GridCols;
    public const int RowsPerTree = GridRows;

    // Chance ultra-rara por nó de anel externo (~128 nós elegíveis × 0.0012 ≈ 14% dos personagens despertam 1 Anomalia!)
    public const double AnomalyChancePerEligibleNode = 0.0012;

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
        Func<StatKind, double, List<EffectOperation>> BuildEffects);

    /// <summary>
    /// Gera exatamente 200 nós únicos (100 da Classe de Nascença + 100 da Classe Especializada/Maestria).
    /// </summary>
    public static List<SkillTreeNode> BuildCharacter200NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int treeSeed = 1337)
    {
        var nodes = new List<SkillTreeNode>(TotalNodesPerCharacter);
        var isPureblood = birthClass.Id.Equals(specializedClass.Id, StringComparison.OrdinalIgnoreCase);

        // Máximo de 1 Anomalia Proibida no personagem inteiro (muito rara!)
        var characterAnomalyAwarded = false;
        nodes.AddRange(BuildClass100NodeWeb(birthClass, treeSlot: 0, isPurebloodMastery: false, treeSeed: unchecked(treeSeed * 31 + 17), ref characterAnomalyAwarded));
        nodes.AddRange(BuildClass100NodeWeb(specializedClass, treeSlot: 1, isPurebloodMastery: isPureblood, treeSeed: unchecked(treeSeed * 97 + 53), ref characterAnomalyAwarded));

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
        ref bool characterAnomalyAwarded)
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

        // Pré-calcula IDs da grade 10×10 com origem no centro (4,4)!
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
        var classPool = GetClassSignaturePool(cls.Id);

        // Constrói todos os 100 nós da teia radial 10×10 (Centro = mais fraco/Comum -> Bordas = Mítica/Pedra Angular!)
        for (var y = 0; y < GridRows; y++)
        {
            for (var x = 0; x < GridCols; x++)
            {
                var nodeId = gridIds[x, y];
                var ring = RingDistance(x, y); // 0 (centro) até 5 (borda mais distante)
                var manhattan = Math.Abs(x - OriginCol) + Math.Abs(y - OriginRow); // 0..10
                var parentIds = ResolvePoEWebParents(gridIds, x, y);
                var primaryParent = parentIds.Count > 0 ? parentIds[0] : null;

                // Preserva nós iniciais de classes.json no centro (4,4), Leste (5,4) e Sul (4,5)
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

                // Determina Raridade e Nível requerido com base na distância radial do centro!
                var isCornerKeystone = (x == 0 && y == 0) || (x == 9 && y == 0) || (x == 0 && y == 9) || (x == 9 && y == 9)
                                       || (x == 9 && y == 4) || (x == 4 && y == 9);
                var isAnomaly = false;
                if (!characterAnomalyAwarded && ring >= 3 && !isCornerKeystone && rng.NextDouble() < AnomalyChancePerEligibleNode)
                {
                    isAnomaly = true;
                    characterAnomalyAwarded = true;
                }

                var rarity = DetermineRarity(ring, manhattan, isCornerKeystone, isAnomaly, x, y, rng);
                var reqLevel = DetermineRequiredLevel(ring, manhattan, isCornerKeystone, rarity);
                var tier = ring switch
                {
                    0 => 1,
                    1 => 1,
                    2 => 2,
                    3 => 3,
                    4 => 4,
                    _ => 5
                };
                var maxRank = rarity switch
                {
                    SkillRarity.Mitica => 1,
                    SkillRarity.Anomalia => 3,
                    SkillRarity.Lendaria => 3,
                    _ => 5
                };

                // Escolhe o blueprint coerente com a raridade E a identidade da classe!
                Blueprint bp;
                if (isAnomaly)
                {
                    bp = AnomalyBlueprints[rng.Next(AnomalyBlueprints.Length)];
                }
                else if (rarity == SkillRarity.Comum)
                {
                    // Mistura habilidades fracas/imperfeitas de propósito com técnicas básicas da classe!
                    var useWeak = (x + y + ring) % 2 == 0;
                    bp = useWeak
                        ? WeakCommonBlueprints[(x * 7 + y * 11 + treeSlot * 3) % WeakCommonBlueprints.Length]
                        : classPool[(x + y) % Math.Min(4, classPool.Length)];
                }
                else
                {
                    // Seleciona habilidades coerentes com a classe + habilidades ricas (Aura, Antimagia, Sombras, Bestas, etc.)
                    var idx = (x * 13 + y * 17 + ring * 5 + treeSlot * 7) % classPool.Length;
                    bp = classPool[idx];
                }

                // Multiplicador cresce estritamente com a distância do centro e a Raridade!
                var rarityMult = rarity switch
                {
                    SkillRarity.Comum => 0.62,
                    SkillRarity.Incomum => 0.88,
                    SkillRarity.Rara => 1.12,
                    SkillRarity.Epica => 1.36,
                    SkillRarity.Lendaria => 1.62,
                    SkillRarity.Mitica => 1.92,
                    SkillRarity.Anomalia => 2.25,
                    _ => 0.80
                };
                var distanceScale = 0.72 + (ring * 0.14) + (manhattan * 0.03) + (isPurebloodMastery ? 0.05 : 0.0);
                var effectiveScale = Math.Round(rarityMult * distanceScale, 2);

                var stat = (x + y) % 3 == 0 ? secondaryStat : primaryStat;
                var elem = bp.Element == ElementType.Physical && primaryElem != ElementType.Physical && rarity >= SkillRarity.Rara
                    ? primaryElem
                    : bp.Element;

                var effects = bp.BuildEffects(stat, effectiveScale);
                var mpCost = bp.IsPassive
                    ? 0
                    : Math.Clamp(bp.BaseMp + (ring * 3) + (rarity >= SkillRarity.Lendaria ? 6 : 0), 5, 78);

                var prefixTitle = rarity switch
                {
                    SkillRarity.Mitica => "Apice: ",
                    SkillRarity.Lendaria when !bp.Name.StartsWith("Soberan", StringComparison.OrdinalIgnoreCase) => "",
                    _ => ""
                };
                var suffixTitle = isPurebloodMastery && !isAnomaly && rarity >= SkillRarity.Rara ? " +" : "";
                var finalName = $"{prefixTitle}{bp.Name}{suffixTitle}";

                var tags = new List<string> { cls.Id, rarity.ToString().ToLowerInvariant() };
                if (isAnomaly) tags.Add("anomalia");
                if (rarity == SkillRarity.Mitica) tags.Add("pedra_angular");

                var skill = new SkillDefinition
                {
                    Id = $"sk_{nodeId}",
                    Name = finalName,
                    Description = bp.Desc,
                    Kind = bp.IsPassive ? SkillKind.Passive : SkillKind.Active,
                    Target = bp.IsPassive ? SkillTarget.Self : bp.Target,
                    Element = elem,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = isAnomaly ? "anomaly" : bp.VisualFx,
                    Effects = effects,
                    Tags = tags
                };

                // Poder estritamente ordenado do centro (fraco) até as bordas (forte) + bônus por Raridade!
                var rawEval = SkillPowerEvaluator.CalculatePower(skill);
                var minPowerForRing = (ring * 18) + (manhattan * 2) + ((int)rarity * 9) + 8;
                var powerRating = isAnomaly
                    ? Math.Max(rawEval + 35, 145 + (ring * 6))
                    : Math.Max(rawEval, minPowerForRing);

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
                    InspirationTag = isAnomaly ? "Anomalia Proibida" : $"{cls.Name} | {bp.SchoolTag}",
                    IconSymbol = isAnomaly ? "!" : (rarity == SkillRarity.Mitica ? "#" : bp.Icon),
                    PowerRating = powerRating,
                    IsRareAnomaly = isAnomaly
                });
            }
        }

        return result;
    }

    private static SkillTreeNode CreateStarterChildNode(
        SkillTreeNode st,
        BaseClassDefinition cls,
        int treeSlot,
        int x,
        int y,
        List<string> webParents,
        int power)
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

    /// <summary>
    /// Topologia radial estilo Path of Exile (10×10):
    /// - Centro (4,4) é a origem (sem pai)
    /// - Cada nó se conecta para dentro (em direção ao centro) por 1 a 3 caminhos:
    ///   horizontal (Esq/Dir), vertical (Cima/Baixo) e diagonais + anéis circulares que formam rodas/clusters!
    /// </summary>
    private static List<string> ResolvePoEWebParents(string[,] gridIds, int x, int y)
    {
        if (x == OriginCol && y == OriginRow)
            return [];

        var parents = new List<string>();
        var curRing = RingDistance(x, y);
        var dx = Math.Sign(OriginCol - x); // direção horizontal rumo ao centro
        var dy = Math.Sign(OriginRow - y); // direção vertical rumo ao centro

        void AddIfValid(int px, int py)
        {
            if (px < 0 || px >= GridCols || py < 0 || py >= GridRows) return;
            var id = gridIds[px, py];
            if (!parents.Contains(id, StringComparer.OrdinalIgnoreCase))
                parents.Add(id);
        }

        // 1. Conexão primária rumo ao centro (eixo horizontal ou vertical)
        if (dx != 0 && RingDistance(x + dx, y) < curRing)
            AddIfValid(x + dx, y);
        if (dy != 0 && RingDistance(x, y + dy) < curRing)
            AddIfValid(x, y + dy);

        // 2. Raio diagonal rumo ao centro (cria encruzilhadas e clusters em estrela!)
        if (dx != 0 && dy != 0 && RingDistance(x + dx, y + dy) < curRing)
            AddIfValid(x + dx, y + dy);

        // 3. Pontes laterais/circulares dentro do mesmo anel (cria rodas e atalhos estilo PoE!)
        if (curRing >= 2 && (x + y) % 2 == 0)
        {
            if (x > 0 && RingDistance(x - 1, y) == curRing && Math.Abs(x - 1 - OriginCol) < Math.Abs(x - OriginCol))
                AddIfValid(x - 1, y);
            else if (x < GridCols - 1 && RingDistance(x + 1, y) == curRing && Math.Abs(x + 1 - OriginCol) < Math.Abs(x - OriginCol))
                AddIfValid(x + 1, y);

            if (y > 0 && RingDistance(x, y - 1) == curRing && Math.Abs(y - 1 - OriginRow) < Math.Abs(y - OriginRow))
                AddIfValid(x, y - 1);
            else if (y < GridRows - 1 && RingDistance(x, y + 1) == curRing && Math.Abs(y + 1 - OriginRow) < Math.Abs(y - OriginRow))
                AddIfValid(x, y + 1);
        }

        // Segurança: todo nó fora do centro sempre possui pelo menos 1 pai rumo ao centro
        if (parents.Count == 0)
        {
            AddIfValid(x + dx, y + dy);
        }

        return parents;
    }

    private static SkillRarity DetermineRarity(int ring, int manhattan, bool isCornerKeystone, bool isAnomaly, int x, int y, Random rng)
    {
        if (isAnomaly) return SkillRarity.Anomalia;
        if (isCornerKeystone) return SkillRarity.Mitica;
        if (ring <= 1) return (x + y) % 3 == 0 ? SkillRarity.Incomum : SkillRarity.Comum;
        if (ring == 2) return (x + y) % 3 == 0 ? SkillRarity.Rara : ((x + y) % 2 == 0 ? SkillRarity.Incomum : SkillRarity.Comum);
        if (ring == 3) return manhattan >= 6 ? SkillRarity.Epica : ((x * 3 + y) % 3 == 0 ? SkillRarity.Epica : SkillRarity.Rara);
        if (ring == 4) return manhattan >= 7 || rng.NextDouble() < 0.35 ? SkillRarity.Lendaria : SkillRarity.Epica;
        return manhattan >= 8 ? SkillRarity.Mitica : SkillRarity.Lendaria;
    }

    private static int DetermineRequiredLevel(int ring, int manhattan, bool isCornerKeystone, SkillRarity rarity)
    {
        if (isCornerKeystone || rarity == SkillRarity.Mitica) return 90 + Math.Min(5, manhattan - 5);
        return ring switch
        {
            0 => 1,
            1 => manhattan <= 1 ? 2 : 5,
            2 => 10 + (manhattan * 2),
            3 => 28 + (manhattan * 3),
            4 => 54 + (manhattan * 3),
            _ => Math.Min(92, 74 + (manhattan * 2))
        };
    }

    // =========================================================================
    // HABILIDADES "COMUM" PROPOSITALMENTE FRACAS / MODESTAS / TRAMPOLIM
    // =========================================================================
    private static readonly Blueprint[] WeakCommonBlueprints =
    [
        new("Golpe Desajeitado", "Ataque improvisado de baixo impacto — util apenas como passo inicial na teia.", "Basica", ".", "attack", false, SkillTarget.SingleEnemy, ElementType.Physical, 7,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.75 * m, 2), 0.55, 1.05), DamageType = DamageType.Physical }]),
        new("Fagulha Fraca", "Pequena centelha instavel que causa dano magico modesto.", "Basica", ".", "fire", false, SkillTarget.SingleEnemy, ElementType.Fire, 8,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.78 * m, 2), 0.55, 1.08), DamageType = DamageType.Magical, Element = ElementType.Fire }]),
        new("Curativo Improvisado", "Atadura simples que restaura apenas uma pequena quantidade de Vida.", "Basica", "+", "heal", false, SkillTarget.Self, ElementType.Holy, 8,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.68 * m, 2), 0.50, 0.95), Element = ElementType.Holy }]),
        new("Escudo Trincado", "Barreira fragil que absorve apenas golpes leves.", "Basica", "#", "shield", false, SkillTarget.Self, ElementType.Physical, 8,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.65 * m, 2), 0.50, 0.95) }]),
        new("Passo Hesitante", "Pequeno ajuste de postura que adianta levemente o proprio ritmo BTA.", "Basica", ">", "chrono", false, SkillTarget.Self, ElementType.Physical, 7,
            (_, _) => [new EffectOperation { Op = EffectOp.AtbShift, Delta = 110 }]),
        new("Sopro Cansado", "Rajada fraca de vento com baixa chance de aplicar Lentidao.", "Basica", "~", "ice", false, SkillTarget.SingleEnemy, ElementType.Ice, 8,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.72 * m, 2), 0.55, 1.00), DamageType = DamageType.Magical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.30, DurationTurns = 1 }]),
        new("Corte Superficial", "Arranhao leve que raramente causa sangramento.", "Basica", "/", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 7,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.80 * m, 2), 0.60, 1.10), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.22, DurationTurns = 1, Potency = 0.05 }]),
        new("Grito Rouco", "Provocacao sem folego que mal chama atencao e da +8% FOR.", "Basica", "!", "shield", false, SkillTarget.Self, ElementType.Physical, 7,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.08, DurationTurns = 2 }]),
        new("Orbe Instavel", "Projetil arcano mal moldado de alcance curto e dano baixo.", "Basica", "*", "magic", false, SkillTarget.SingleEnemy, ElementType.Arcane, 9,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Clamp(Math.Round(0.82 * m, 2), 0.60, 1.12), DamageType = DamageType.Magical, Element = ElementType.Arcane }]),
        new("Respiracao Curta", "Passiva modesta: pequena chance de recuperar +4 de Mana ao iniciar turno.", "Basica", "+", "heal", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.35, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 4 }] }])
    ];

    // =========================================================================
    // ANOMALIAS PROIBIDAS ULTRA-RARAS (~0,12% POR NÓ, MÁX. 1 POR PERSONAGEM!)
    // =========================================================================
    private static readonly Blueprint[] AnomalyBlueprints =
    [
        new("Fenda do Vazio Proibido", "ANOMALIA ULTRA-RARA: Rasga a arena com dano extremo em area, rouba tecnica inimiga e atrasa todos!",
            "Anomalia", "!", "anomaly", false, SkillTarget.AllEnemies, ElementType.Arcane, 24,
            (s, m) => [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.45 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.95 },
                new EffectOperation { Op = EffectOp.AtbShift, Delta = -340 }
            ]),
        new("Coroa da Quimera Primordial", "ANOMALIA ULTRA-RARA: Transformacao suprema (+65% poder), invoca Dragao Astral e ergue escudo divino!",
            "Anomalia", "!", "transform", false, SkillTarget.Self, ElementType.Holy, 26,
            (s, m) => [
                new EffectOperation { Op = EffectOp.Transform, TransformName = "Quimera Primordial", Percent = 0.65, DurationTurns = 5, Element = ElementType.Holy },
                new EffectOperation { Op = EffectOp.Summon, SummonName = "Dragao Astral", ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DurationTurns = 5, Element = ElementType.Arcane, DamageType = DamageType.Magical },
                new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), Element = ElementType.Holy }
            ]),
        new("Eclipse do Fim dos Tempos", "ANOMALIA ULTRA-RARA: Executa todos inimigos abaixo de 45% Vida, paralisa o tempo e drena 60% do dano!",
            "Anomalia", "!", "anomaly", false, SkillTarget.AllEnemies, ElementType.Shadow, 28,
            (s, m) => [
                new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.35 * m, 2), Percent = 0.45, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.70, DurationTurns = 2 },
                new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.60 }
            ]),
        new("Voto do Soberano Absoluto", "ANOMALIA ULTRA-RARA: Juramento supremo que anula todos bonus inimigos, silencia, atordoa e desfere golpe critico!",
            "Anomalia", "!", "anomaly", false, SkillTarget.AllEnemies, ElementType.Holy, 26,
            (s, m) => [
                new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 3 },
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.50 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Holy },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.75, DurationTurns = 2 }
            ])
    ];

    // =========================================================================
    // POOLS COERENTES COM A INDIVIDUALIDADE DE CADA UMA DAS 20 CLASSES!
    // =========================================================================
    private static Blueprint[] GetClassSignaturePool(string classId) => classId.ToLowerInvariant() switch
    {
        "treinador_bestas" => PoolTreinadorBestas,
        "paladino" => PoolPaladino,
        "monge" => PoolMonge,
        "feiticeiro" => PoolFeiticeiro,
        "bardo" => PoolBardo,
        "arqueiro" => PoolArqueiro,
        "cacador" => PoolCacador,
        "assassino" => PoolAssassino,
        "ladino" => PoolAssassino,
        "xama" => PoolXama,
        "ilusionista" => PoolIlusionista,
        "ninja" => PoolNinja,
        "barbaro" => PoolBarbaro,
        "pirata" => PoolPirata,
        "necromante" => PoolNecromante,
        "clerigo" => PoolClerigo,
        "mago" => PoolMago,
        "cronomante" => PoolCronomante,
        "guardiao" => PoolGuardiao,
        _ => PoolGuerreiro
    };

    private static readonly Blueprint[] PoolTreinadorBestas =
    [
        new("Chamar Lobo das Brasas", "Invoca um Lobo das Brasas que incendeia os inimigos por 4 turnos.", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Fire, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Lobo das Brasas", ScalingStat = s, Multiplier = Math.Round(0.85 * m, 2), DurationTurns = 4, Element = ElementType.Fire, DamageType = DamageType.Magical }]),
        new("Chamar Tartaruga Glacial", "Invoca uma Tartaruga de Cristal resistente que protege e ataca com gelo.", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Ice, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Tartaruga Glacial", ScalingStat = s, Multiplier = Math.Round(0.90 * m, 2), DurationTurns = 4, Element = ElementType.Ice, DamageType = DamageType.Magical }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.80 * m, 2), Element = ElementType.Ice }]),
        new("Chamar Coruja Relampago", "Invoca uma Coruja Eletrica que dispara relampagos nos inimigos!", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Lightning, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Coruja Relampago", ScalingStat = s, Multiplier = Math.Round(0.92 * m, 2), DurationTurns = 4, Element = ElementType.Lightning, DamageType = DamageType.Magical }]),
        new("Pocao do Domador", "Cura todos os aliados e bestas invocadas, removendo penalidades.", "Vinculo", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 1 }]),
        new("Evolucao de Besta", "Fortalece todos os aliados e bestas com +26% FOR e Aceleracao!", "Vinculo", ">", "chrono", false, SkillTarget.AllAllies, ElementType.Lightning, 14,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.26, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }]),
        new("Serpente Peconhenta", "Invoca uma Serpente Venenosa que envenena a arena por 4 turnos.", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Poison, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Serpente Venenosa", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Poison, DamageType = DamageType.Magical }]),
        new("Investida Coordenada", "Ataque conjunto com sua matilha contra todos os inimigos!", "Matilha", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -150 }]),
        new("Fenix Curativa", "Invoca uma Fenix Sagrada que cura toda a equipe a cada turno!", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Fenix Sagrada", ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Simbiose Bestial", "Transforma-se em Forma Alfa (+42% poder) compartilhando furia com as bestas!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Fire, 20,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Alfa", Percent = 0.42, DurationTurns = 4, Element = ElementType.Fire }]),
        new("Dragao Jovem", "Invoca um Dragao Elemental de alto poder que incinera os inimigos por 5 turnos!", "Bestas", "&", "summon", false, SkillTarget.Self, ElementType.Fire, 22,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Dragao Elemental", ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), DurationTurns = 5, Element = ElementType.Fire, DamageType = DamageType.Magical }]),
        new("Instinto da Matilha", "Passiva: no inicio do turno, recupera Mana e adianta o ritmo BTA.", "Vinculo", "+", "chrono", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.65, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 160 }] }]),
        new("Soberano das Feras", "Transformacao Alfa + Invocacao de Leviata Ancestral na arena!", "Apice", "#", "summon", false, SkillTarget.Self, ElementType.Lightning, 28,
            (s, m) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Soberano das Feras", Percent = 0.50, DurationTurns = 5, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.Summon, SummonName = "Leviata Ancestral", ScalingStat = s, Multiplier = Math.Round(1.30 * m, 2), DurationTurns = 5, Element = ElementType.Lightning, DamageType = DamageType.Magical }])
    ];

    private static readonly Blueprint[] PoolMonge =
    [
        new("Punho de Aura", "Impacto direto de aura que fere e recua o ritmo BTA do alvo.", "Aura", "/", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 9,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -140 }]),
        new("Correntes do Julgamento", "Prende o alvo com correntes de aura causando Silencio e Atordoamento!", "Voto", "!", "domain", false, SkillTarget.SingleEnemy, ElementType.Holy, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.08 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.75, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.45, DurationTurns = 1 }]),
        new("Aura Elastica", "Moldagem flexivel de aura que ergue Escudo e puxa o ritmo BTA!", "Aura", "#", "shield", false, SkillTarget.Self, ElementType.Arcane, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 240 }]),
        new("Velocidade do Relampago", "Transforma sua aura em corrente eletrica (+38% poder e Aceleracao)!", "Aura", "@", "transform", false, SkillTarget.Self, ElementType.Lightning, 18,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Aura Relampago", Percent = 0.38, DurationTurns = 4, Element = ElementType.Lightning }]),
        new("Voto de Restricao", "Concentra toda a aura em um unico golpe de execucao abaixo de 38% Vida!", "Voto", "X", "anomaly", false, SkillTarget.SingleEnemy, ElementType.Physical, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.38 * m, 2), Percent = 0.38, DamageType = DamageType.Physical }]),
        new("Palma dos Cem Golpes", "Rajada em area de palmas douradas sobre todos os inimigos!", "Aura", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Holy, 20,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -180 }]),
        new("Fluxo Interior", "Passiva: golpes criticos restauram Mana e adiantam o proximo turno!", "Aura", ">", "chrono", true, SkillTarget.Self, ElementType.Holy, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.80, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 260 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 12 }] }]),
        new("Meditar em Batalha", "Cura propria, purifica penalidades e recupera Mana.", "Espiritual", "+", "heal", false, SkillTarget.Self, ElementType.Holy, 10,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 14 }]),
        new("Avatar das Mil Maos", "Invoca uma Estatua Dourada eterea que golpeia os inimigos por 4 turnos!", "Apice", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 24,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Estatua Dourada", ScalingStat = s, Multiplier = Math.Round(1.25 * m, 2), DurationTurns = 4, Element = ElementType.Holy, DamageType = DamageType.Physical }])
    ];

    private static readonly Blueprint[] PoolFeiticeiro =
    [
        new("Lamina Anuladora", "Corte antimagia que dissipa 2 protecoes inimigas e silencia o alvo!", "Antimagia", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Shadow, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.65, DurationTurns = 2 }]),
        new("Fenda Espacial", "Abre um portal cortante em todos os inimigos e atrasa o ritmo BTA!", "Espacial", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.08 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -220 }]),
        new("Espirito do Grimorio", "Invoca um Espirito Elemental de chamas que luta por 4 turnos!", "Grimorio", "&", "summon", false, SkillTarget.Self, ElementType.Fire, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Espirito da Chama", ScalingStat = s, Multiplier = Math.Round(1.00 * m, 2), DurationTurns = 4, Element = ElementType.Fire, DamageType = DamageType.Magical }]),
        new("Dominio da Ruptura", "Expande um dominio sombrio em area que fere, silencia e dissipa bonus!", "Dominio", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Shadow, 21,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.60, DurationTurns = 2 }]),
        new("Uniao Espiritual", "Transforma-se na Forma Anuladora (+45% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Shadow, 22,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Anuladora", Percent = 0.45, DurationTurns = 4, Element = ElementType.Shadow }]),
        new("Raio Dimensional", "Corte sombrio capaz de executar alvos abaixo de 35% Vida!", "Espacial", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Shadow, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.30 * m, 2), Percent = 0.35, DamageType = DamageType.Magical, Element = ElementType.Shadow }]),
        new("Selo Reverso", "Passiva: ao sofrer dano, chance de erguer Barreira Magica e recuperar Mana.", "Grimorio", "#", "shield", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.45, TriggeredEffects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 12 }] }]),
        new("Dominio do Eclipse", "Expansao absoluta em area: dano extremo + Paralisia Temporal!", "Apice", "#", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 28,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.42 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.55, DurationTurns = 2 }])
    ];

    private static readonly Blueprint[] PoolNecromante =
    [
        new("Erguer Soldado Sombrio", "Extrai um Soldado Sombrio para combater ao seu lado por 4 turnos!", "Sombras", "&", "summon", false, SkillTarget.Self, ElementType.Shadow, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Soldado Sombrio", ScalingStat = s, Multiplier = Math.Round(0.92 * m, 2), DurationTurns = 4, Element = ElementType.Shadow, DamageType = DamageType.Physical }]),
        new("Dreno de Almas", "Dano sombrio que rouba 45% do dano como cura vital.", "Dreno", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.45 }]),
        new("Comandante das Sombras", "Invoca um Cavaleiro Sombrio de elite por 5 turnos!", "Sombras", "&", "summon", false, SkillTarget.Self, ElementType.Shadow, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Cavaleiro Sombrio", ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DurationTurns = 5, Element = ElementType.Shadow, DamageType = DamageType.Magical }]),
        new("Praga Necrotica", "Envenena e amaldicoa todos os inimigos na arena!", "Maldicao", "~", "curse", false, SkillTarget.AllEnemies, ElementType.Poison, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.85, DurationTurns = 3, Potency = 0.12 }]),
        new("Soberano das Sombras", "Transformacao abissal (+48% poder) + Escudo de almas!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Shadow, 22,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Soberano Sombrio", Percent = 0.48, DurationTurns = 4, Element = ElementType.Shadow }]),
        new("Absorver Essencia", "Dano sombrio com 70% de chance de ROUBAR uma tecnica do monstro!", "Devorador", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.70 }]),
        new("Colheita de Ossos", "Passiva: ao abater um inimigo, recupera Vida e Mana automaticamente.", "Sombras", "+", "devour", true, SkillTarget.Self, ElementType.Shadow, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 0.90, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.80 * m, 2) }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 16 }] }]),
        new("Legiao dos Caidos", "Dano sombrio em area + Invoca General Sombrio na arena!", "Apice", "#", "summon", false, SkillTarget.AllEnemies, ElementType.Shadow, 28,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.Summon, SummonName = "General Sombrio", ScalingStat = s, Multiplier = Math.Round(1.30 * m, 2), DurationTurns = 5, Element = ElementType.Shadow, DamageType = DamageType.Magical }])
    ];

    private static readonly Blueprint[] PoolIlusionista =
    [
        new("Roubo de Tecnica", "Golpe arcano com 75% de chance de ROUBAR uma habilidade ativa do inimigo!", "Miragem", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Arcane, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.75 }]),
        new("Labirinto Mental", "Cega e silencia todos os inimigos na arena!", "Ilusao", "~", "curse", false, SkillTarget.AllEnemies, ElementType.Shadow, 15,
            (_, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.85, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.65, DurationTurns = 2 }]),
        new("Reflexo Ilusorio", "Invoca uma Miragem Viva para atacar os inimigos por 4 turnos!", "Ilusao", "&", "summon", false, SkillTarget.Self, ElementType.Arcane, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Miragem Viva", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Arcane, DamageType = DamageType.Magical }]),
        new("Troca de Destino", "Dissipa protecoes inimigas e inverte o ritmo BTA!", "Ilusao", ">", "chrono", false, SkillTarget.SingleEnemy, ElementType.Arcane, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -280 }, new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }]),
        new("Mimetismo Perfeito", "Dano em area + 90% de chance de ROUBAR tecnica inimiga!", "Miragem", "%", "devour", false, SkillTarget.AllEnemies, ElementType.Arcane, 22,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.90 }]),
        new("Forma Fantasma", "Transforma-se em Forma Fantasma (+40% poder, Escudo e Aceleracao)!", "Ilusao", "@", "transform", false, SkillTarget.Self, ElementType.Shadow, 20,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Fantasma", Percent = 0.40, DurationTurns = 4, Element = ElementType.Shadow }]),
        new("Engano Reativo", "Passiva: ao sofrer dano, chance de erguer Escudo e adiantar o BTA!", "Ilusao", "#", "shield", true, SkillTarget.Self, ElementType.Arcane, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.48, TriggeredEffects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.90 * m, 2) }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 200 }] }])
    ];

    private static readonly Blueprint[] PoolNinja =
    [
        new("Clones das Sombras", "Invoca um Clone Sombrio aliado que ataca em sincronia por 4 turnos!", "Ninjutsu", "&", "summon", false, SkillTarget.Self, ElementType.Shadow, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Clone Sombrio", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Shadow, DamageType = DamageType.Physical }]),
        new("Corte Relampago", "Investida eletrica veloz com alta chance de atordoar!", "Selo", "*", "lightning", false, SkillTarget.SingleEnemy, ElementType.Lightning, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.24 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.48, DurationTurns = 1 }]),
        new("Espiral de Vento", "Turbulencia cortante que atinge todos os inimigos e atrasa BTA!", "Selo", "*", "slash", false, SkillTarget.AllEnemies, ElementType.Arcane, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -180 }]),
        new("Selo da Substituicao", "Escudo rapido + Aceleracao + +220 BTA!", "Ninjutsu", "#", "shield", false, SkillTarget.Self, ElementType.Shadow, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2) }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 2 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 }]),
        new("Chama Negra", "Fogo sombrio que causa queimadura intensa em todos os inimigos!", "Selo", "*", "fire", false, SkillTarget.AllEnemies, ElementType.Fire, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.85, DurationTurns = 3, Potency = 0.13 }]),
        new("Manto da Tempestade", "Transformacao ninja (+44% poder, Aceleracao e Escudo eletrico)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Lightning, 21,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Manto Relampago", Percent = 0.44, DurationTurns = 4, Element = ElementType.Lightning }]),
        new("Passo Fantasma", "Passiva: ao acertar ataques, chance de ganhar +180 BTA!", "Ninjutsu", ">", "chrono", true, SkillTarget.Self, ElementType.Shadow, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.38, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 180 }] }])
    ];

    private static readonly Blueprint[] PoolPaladino =
    [
        new("Lamina da Aurora", "Golpe sagrado que fere o inimigo e ergue Escudo de luz.", "Luz", "/", "slash", false, SkillTarget.SingleEnemy, ElementType.Holy, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(0.85 * m, 2), Element = ElementType.Holy }]),
        new("Cura da Vanguarda", "Cura todos os aliados e purifica penalidades!", "Luz", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = Math.Round(1.05 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }]),
        new("Aura da Fortitude", "Concede Barreira Fisica e Barreira Magica a todo o grupo!", "Aura", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 17,
            (_, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 3 }]),
        new("Julgamento Divino", "Claridade sagrada sobre todos os inimigos com chance de Cegueira!", "Luz", "*", "domain", false, SkillTarget.AllEnemies, ElementType.Holy, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.70, DurationTurns = 2 }]),
        new("Templario Radiante", "Transforma-se em Templario Radiante (+42% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Holy, 22,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Templario Radiante", Percent = 0.42, DurationTurns = 4, Element = ElementType.Holy }]),
        new("Sentinela Celeste", "Invoca um Guardiao Celeste que cura os aliados por 4 turnos!", "Luz", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 20,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Guardiao Celeste", ScalingStat = StatKind.Spr, Multiplier = Math.Round(1.05 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Escudo da Fe", "Passiva: ao sofrer dano, chance de curar-se e aumentar ameaca.", "Aura", "#", "shield", true, SkillTarget.Self, ElementType.Holy, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.45, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = Math.Round(0.75 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ThreatMod, Flat = 80 }] }])
    ];

    private static readonly Blueprint[] PoolBardo =
    [
        new("Sinfonia Heroica", "Aumenta FOR e MAG de todos os aliados e adianta o ritmo BTA!", "Melodia", ">", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 13,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.24, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 }]),
        new("Cantico de Regeneracao", "Cura o grupo inteiro e aplica Regeneracao por 3 turnos!", "Melodia", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.00 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.11 }]),
        new("Acorde Dissonante", "Onda sonora que fere todos os inimigos e os silencia!", "Dissonancia", "~", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.65, DurationTurns = 2 }]),
        new("Cancao da Mana", "Restaura Mana de todos os aliados e concede Aceleracao!", "Melodia", "+", "chrono", false, SkillTarget.AllAllies, ElementType.Arcane, 10,
            (_, _) => [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 20 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }]),
        new("Solo Relampago", "Acorde eletrico em area que atordoa e atrasa inimigos!", "Dissonancia", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.40, DurationTurns = 1 }]),
        new("Musa Eterea", "Invoca uma Musa Eterea que cura e fortalece o grupo por 4 turnos!", "Melodia", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 20,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Musa Eterea", ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Bis Infinito", "Passiva: no inicio do turno, recupera Mana e acelera o ritmo!", "Melodia", ">", "chrono", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.65, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 160 }] }])
    ];

    private static readonly Blueprint[] PoolXama =
    [
        new("Totem de Trovao", "Ergue um Totem de Trovao que fulmina inimigos por 4 turnos!", "Totem", "&", "summon", false, SkillTarget.Self, ElementType.Lightning, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Totem de Trovao", ScalingStat = s, Multiplier = Math.Round(0.96 * m, 2), DurationTurns = 4, Element = ElementType.Lightning, DamageType = DamageType.Magical }]),
        new("Totem da Vida", "Ergue um Totem Sagrado que cura todo o grupo por 4 turnos!", "Totem", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Totem da Vida", ScalingStat = StatKind.Spr, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Cadeia de Raios", "Relampagos saltam sobre todos os inimigos na arena!", "Tempestade", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }]),
        new("Espirito do Lobo", "Transforma-se em Lobo Ancestral (+40% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Lightning, 20,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Lobo Ancestral", Percent = 0.40, DurationTurns = 4, Element = ElementType.Lightning }]),
        new("Chuva Ancestral", "Cura profunda em todos os aliados + Regeneracao + Purificacao!", "Espiritual", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = Math.Round(1.15 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.10 }]),
        new("Furia dos Elementos", "Chuva de meteoros e raios sobre todos os inimigos!", "Tempestade", "*", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 22,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.28 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 3, Potency = 0.11 }])
    ];

    private static readonly Blueprint[] PoolArqueiro =
    [
        new("Flecha Relampago", "Disparo eletrico certeiro que pode atordoar o alvo!", "Arco", "*", "lightning", false, SkillTarget.SingleEnemy, ElementType.Lightning, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.40, DurationTurns = 1 }]),
        new("Flecha Glacial", "Disparo de gelo que atrasa o BTA e causa Lentidao.", "Arco", "*", "ice", false, SkillTarget.SingleEnemy, ElementType.Ice, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -180 }]),
        new("Chuva de Flechas", "Tempestade de flechas sobre todos os inimigos!", "Arco", "X", "slash", false, SkillTarget.AllEnemies, ElementType.Physical, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Physical }]),
        new("Disparo de Execucao", "Flecha fatal que dobra o dano em alvos abaixo de 35% de Vida!", "Precisao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.32 * m, 2), Percent = 0.35, DamageType = DamageType.Physical }]),
        new("Olhos de Falcao", "Concede +30% DES e Aceleracao por 3 turnos!", "Precisao", ">", "chrono", false, SkillTarget.Self, ElementType.Physical, 12,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Dex, Percent = 0.30, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }]),
        new("Tiro Ricochete", "Passiva: acertos criticos recuperam Mana e adiantam o ritmo BTA!", "Precisao", "!", "slash", true, SkillTarget.Self, ElementType.Physical, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.80, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 240 }, new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }] }])
    ];

    private static readonly Blueprint[] PoolCacador =
    [
        new("Lobo Companheiro", "Invoca um Lobo Cacador para rastrear e morder os inimigos!", "Caca", "&", "summon", false, SkillTarget.Self, ElementType.Physical, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Lobo Cacador", ScalingStat = s, Multiplier = Math.Round(0.95 * m, 2), DurationTurns = 4, Element = ElementType.Physical }]),
        new("Armadilha Venenosa", "Dispara armadilhas que envenenam todos os inimigos!", "Armadilha", "~", "curse", false, SkillTarget.AllEnemies, ElementType.Poison, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.02 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.85, DurationTurns = 3, Potency = 0.12 }]),
        new("Marca da Presa", "Executa alvos feridos abaixo de 35% de Vida com disparo certeiro!", "Caca", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.30 * m, 2), Percent = 0.35, DamageType = DamageType.Physical }]),
        new("Aguia Dourada", "Invoca uma Aguia de Caca veloz por 4 turnos!", "Caca", "&", "summon", false, SkillTarget.Self, ElementType.Lightning, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Aguia Dourada", ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), DurationTurns = 4, Element = ElementType.Lightning, DamageType = DamageType.Physical }]),
        new("Instinto Selvagem", "Transforma-se em Cacador Alfa (+38% poder e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Physical, 20,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Cacador Alfa", Percent = 0.38, DurationTurns = 4, Element = ElementType.Physical }])
    ];

    private static readonly Blueprint[] PoolAssassino =
    [
        new("Golpe Letal", "Execucao furtiva: DOBRO de dano em inimigos abaixo de 38% de Vida!", "Execucao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Shadow, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.34 * m, 2), Percent = 0.38, DamageType = DamageType.Physical, Element = ElementType.Shadow }]),
        new("Lamina Peconhenta", "Veneno mortal que corroe o alvo por 3 turnos!", "Veneno", "~", "curse", false, SkillTarget.SingleEnemy, ElementType.Poison, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Poison }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.90, DurationTurns = 3, Potency = 0.14 }]),
        new("Danca das Adagas", "Tempestade de cortes em todos os inimigos com veneno!", "Lamina", "X", "slash", false, SkillTarget.AllEnemies, ElementType.Shadow, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.14 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.65, DurationTurns = 2, Potency = 0.10 }]),
        new("Ceifador Oculto", "Passiva: ao abater inimigo, ganha +320 BTA e drena Vida!", "Furtivo", "+", "devour", true, SkillTarget.Self, ElementType.Shadow, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 0.90, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 320 }, new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(0.70 * m, 2) }] }]),
        new("Forma das Sombras", "Transforma-se em Sombra Letal (+42% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Shadow, 21,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Sombra Letal", Percent = 0.42, DurationTurns = 4, Element = ElementType.Shadow }]),
        new("Saque Furtivo", "Ataque rapido com 65% de chance de ROUBAR tecnica inimiga!", "Furtivo", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Shadow, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Shadow }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.65 }])
    ];

    private static readonly Blueprint[] PoolBarbaro =
    [
        new("Machado Sedento", "Golpe brutal que converte 45% do dano em Vida!", "Furia", "/", "devour", false, SkillTarget.SingleEnemy, ElementType.Physical, 11,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.26 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.45 }]),
        new("Furia Incontrolavel", "Transformacao Berserker (+48% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Fire, 18,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Furia Indomavel", Percent = 0.48, DurationTurns = 4, Element = ElementType.Fire }]),
        new("Onda Sismica", "Esmaga o chao causando dano em area e atordoamento!", "Furia", "X", "meteor", false, SkillTarget.AllEnemies, ElementType.Physical, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.45, DurationTurns = 1 }]),
        new("Decapitar", "Execucao brutal em inimigos abaixo de 40% de Vida!", "Execucao", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.38 * m, 2), Percent = 0.40, DamageType = DamageType.Physical }]),
        new("Rugido Sangrento", "Passiva: ao sofrer dano, chance de curar-se e ganhar +200 BTA!", "Furia", "+", "devour", true, SkillTarget.Self, ElementType.Fire, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.48, TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Vit, Multiplier = Math.Round(0.75 * m, 2) }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 200 }] }])
    ];

    private static readonly Blueprint[] PoolPirata =
    [
        new("Bala de Canhao", "Disparo explosivo em area que incendeia todos os inimigos!", "Polvora", "*", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 2, Potency = 0.11 }]),
        new("Pilhar Tecnica", "Golpe de sabre com 75% de chance de ROUBAR tecnica inimiga!", "Saque", "%", "devour", false, SkillTarget.SingleEnemy, ElementType.Physical, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.75 }]),
        new("Sorte do Corsario", "Aumenta SOR e DES em +30% e adianta o ritmo BTA!", "Sorte", ">", "chrono", false, SkillTarget.Self, ElementType.Lightning, 12,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Lck, Percent = 0.30, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 }]),
        new("Papagaio Explosivo", "Invoca um Papagaio de Polvora que bombardeia os inimigos!", "Corsario", "&", "summon", false, SkillTarget.Self, ElementType.Fire, 15,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Papagaio Igneo", ScalingStat = s, Multiplier = Math.Round(1.00 * m, 2), DurationTurns = 4, Element = ElementType.Fire, DamageType = DamageType.Magical }]),
        new("Capitao da Tempestade", "Transforma-se em Capitao da Tormenta (+42% poder e Escudo)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Lightning, 21,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Capitao Tormenta", Percent = 0.42, DurationTurns = 4, Element = ElementType.Lightning }])
    ];

    private static readonly Blueprint[] PoolClerigo =
    [
        new("Prece Coletiva", "Cura todos os aliados com luz sagrada!", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.12 * m, 2), Element = ElementType.Holy }]),
        new("Santuario da Vida", "Cura em area + Regeneracao + Purificacao de penalidades!", "Cura", "+", "heal", false, SkillTarget.AllAllies, ElementType.Holy, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Heal, ScalingStat = s, Multiplier = Math.Round(1.05 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.12 }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }]),
        new("Serafim Guardiao", "Invoca um Serafim que cura o grupo continuamente por 4 turnos!", "Luz", "&", "summon", false, SkillTarget.Self, ElementType.Holy, 19,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Serafim Solar", ScalingStat = s, Multiplier = Math.Round(1.10 * m, 2), DurationTurns = 4, Element = ElementType.Holy }]),
        new("Muralha Divina", "Escudo massivo + Barreira Fisica e Magica para todos os aliados!", "Protecao", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 19,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 3 }]),
        new("Encarnacao da Luz", "Transforma-se em Forma Solar (+45% poder de cura e dano)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Holy, 22,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Solar", Percent = 0.45, DurationTurns = 4, Element = ElementType.Holy }]),
        new("Julgamento Celeste", "Dano sagrado em todos os inimigos com Cegueira!", "Luz", "*", "domain", false, SkillTarget.AllEnemies, ElementType.Holy, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.70, DurationTurns = 2 }])
    ];

    private static readonly Blueprint[] PoolMago =
    [
        new("Chuva de Meteoros", "Meteoros flamejantes caem sobre todos os inimigos!", "Fogo", "*", "meteor", false, SkillTarget.AllEnemies, ElementType.Fire, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 3, Potency = 0.11 }]),
        new("Trovao em Cadeia", "Relampagos devastadores sobre todos os inimigos!", "Raio", "*", "lightning", false, SkillTarget.AllEnemies, ElementType.Lightning, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.20 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Lightning }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.35, DurationTurns = 1 }]),
        new("Nevasca Glacial", "Tempestade de gelo em area que atrasa todos os inimigos!", "Gelo", "*", "ice", false, SkillTarget.AllEnemies, ElementType.Ice, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Ice }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -220 }]),
        new("Elemental Arcano", "Invoca um Elemental Arcano para bombardear inimigos por 4 turnos!", "Arcano", "&", "summon", false, SkillTarget.Self, ElementType.Arcane, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Elemental Arcano", ScalingStat = s, Multiplier = Math.Round(1.08 * m, 2), DurationTurns = 4, Element = ElementType.Arcane, DamageType = DamageType.Magical }]),
        new("Sobrecarga Arcana", "Transforma-se em Forma Arcana (+46% poder magico e Escudo)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Arcane, 21,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Arcana", Percent = 0.46, DurationTurns = 4, Element = ElementType.Arcane }]),
        new("Fonte de Eter", "Passiva: no inicio do turno, recupera Mana automaticamente!", "Arcano", "+", "heal", true, SkillTarget.Self, ElementType.Arcane, 0,
            (_, _) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.75, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 14 }] }])
    ];

    private static readonly Blueprint[] PoolCronomante =
    [
        new("Prisao Temporal", "Congela o tempo de um inimigo com Paralisia Temporal!", "Tempo", "~", "chrono", false, SkillTarget.SingleEnemy, ElementType.Arcane, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.16 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.60, DurationTurns = 2 }]),
        new("Aceleracao Coletiva", "Concede Aceleracao e +260 BTA para todos os aliados!", "Tempo", ">", "chrono", false, SkillTarget.AllAllies, ElementType.Arcane, 16,
            (_, _) => [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.AtbShift, Delta = 260 }]),
        new("Colapso do Relogio", "Dominio temporal em area: dano arcano e atraso extremo de BTA!", "Dominio", "O", "domain", false, SkillTarget.AllEnemies, ElementType.Arcane, 20,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Magical, Element = ElementType.Arcane }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -300 }]),
        new("Eco do Futuro", "Invoca um Eco Temporal que luta ao seu lado por 4 turnos!", "Tempo", "&", "summon", false, SkillTarget.Self, ElementType.Arcane, 18,
            (s, m) => [new EffectOperation { Op = EffectOp.Summon, SummonName = "Eco Temporal", ScalingStat = s, Multiplier = Math.Round(1.08 * m, 2), DurationTurns = 4, Element = ElementType.Arcane, DamageType = DamageType.Magical }]),
        new("Forma Atemporal", "Transforma-se em Entidade Atemporal (+44% poder e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Arcane, 22,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Atemporal", Percent = 0.44, DurationTurns = 4, Element = ElementType.Arcane }])
    ];

    private static readonly Blueprint[] PoolGuardiao =
    [
        new("Muralha Viva", "Escudo pesado + Barreira Fisica + Provocacao de Ameaca!", "Escudo", "#", "shield", false, SkillTarget.Self, ElementType.Physical, 12,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = Math.Round(1.30 * m, 2) }, new EffectOperation { Op = EffectOp.ThreatMod, Flat = 160 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }]),
        new("Protecao do Grupo", "Ergue Escudos e Barreira em todos os aliados!", "Escudo", "#", "shield", false, SkillTarget.AllAllies, ElementType.Holy, 17,
            (s, m) => [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = Math.Round(1.12 * m, 2), Element = ElementType.Holy }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3 }]),
        new("Impacto Atordoante", "Golpe de escudo que atordoa e interrompe chefes!", "Combate", "!", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.18 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.55, DurationTurns = 1 }]),
        new("Colosso de Ferro", "Transforma-se em Colosso de Ferro (+40% poder e Escudo colossal)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Physical, 20,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Colosso de Ferro", Percent = 0.40, DurationTurns = 4, Element = ElementType.Physical }]),
        new("Contra-Baluarte", "Passiva: ao sofrer dano, ergue Escudo e recupera Vida!", "Escudo", "#", "shield", true, SkillTarget.Self, ElementType.Physical, 0,
            (s, m) => [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.50, TriggeredEffects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = Math.Round(0.85 * m, 2) }, new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Vit, Multiplier = Math.Round(0.60 * m, 2) }] }])
    ];

    private static readonly Blueprint[] PoolGuerreiro =
    [
        new("Guilhotina de Aco", "Execucao marcial: DOBRO de dano em inimigos abaixo de 35% Vida!", "Lamina", "X", "slash", false, SkillTarget.SingleEnemy, ElementType.Physical, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Execute, ScalingStat = s, Multiplier = Math.Round(1.30 * m, 2), Percent = 0.35, DamageType = DamageType.Physical }]),
        new("Tempestade de Laminas", "Cortes giratorios em todos os inimigos com atraso no BTA!", "Lamina", "X", "slash", false, SkillTarget.AllEnemies, ElementType.Physical, 16,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.15 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.AtbShift, Delta = -160 }]),
        new("Quebra-Armadura", "Golpe pesado que dissipa protecoes inimigas e aplica Queimadura!", "Lamina", "/", "fire", false, SkillTarget.SingleEnemy, ElementType.Fire, 13,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical, Element = ElementType.Fire }, new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }]),
        new("Grito de Vanguarda", "Concede +25% FOR e Aceleracao a todo o grupo!", "Combate", "!", "shield", false, SkillTarget.AllAllies, ElementType.Physical, 15,
            (_, _) => [new EffectOperation { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.25, DurationTurns = 3 }, new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 2 }]),
        new("Avatar da Guerra", "Transformacao marcial (+44% poder, Escudo e Aceleracao)!", "Forma", "@", "transform", false, SkillTarget.Self, ElementType.Fire, 21,
            (_, _) => [new EffectOperation { Op = EffectOp.Transform, TransformName = "Aspecto da Guerra", Percent = 0.44, DurationTurns = 4, Element = ElementType.Fire }]),
        new("Lamina Vampira", "Corte feroz que drena 38% do dano em Vida!", "Lamina", "/", "devour", false, SkillTarget.SingleEnemy, ElementType.Physical, 14,
            (s, m) => [new EffectOperation { Op = EffectOp.Damage, ScalingStat = s, Multiplier = Math.Round(1.22 * m, 2), DamageType = DamageType.Physical }, new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.38 }])
    ];
}
