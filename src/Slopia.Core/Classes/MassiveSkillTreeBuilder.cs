using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Construtor determinístico da Árvore de Habilidades Massiva (200 nós por personagem):
/// - 2 árvores completas (Árvore 1: Classe de Nascença = 100 nós | Árvore 2: Especializada/Maestria = 100 nós)
/// - 5 caminhos visuais estilo Hero Siege × 20 patamares (Lv 1..95) por árvore = 100 nós/árvore = 200 nós totais!
/// - Habilidades únicas inspiradas em Jujutsu Kaisen, Overlord, Tibia, Naruto, Pokémon, Tensei Slime (roubo de skill!) e Path of Exile 1 & 2.
/// </summary>
public static class MassiveSkillTreeBuilder
{
    public const int BranchesPerTree = 5;
    public const int RowsPerTree = 20;
    public const int NodesPerTree = BranchesPerTree * RowsPerTree; // 100
    public const int TotalNodesPerCharacter = NodesPerTree * 2;    // 200

    public static readonly string[] BranchNames =
    [
        "Dominio JJK",
        "Supremo/Tibia",
        "Ninja/Pokemon",
        "Predador Slime",
        "PoE Keystones"
    ];

    public static List<SkillTreeNode> BuildCharacter200NodeTree(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass)
    {
        var isPureblood = birthClass.Id.Equals(specializedClass.Id, StringComparison.OrdinalIgnoreCase);
        var result = new List<SkillTreeNode>(TotalNodesPerCharacter);

        result.AddRange(BuildClass100NodeTree(birthClass, treeSlot: 0, isPurebloodMastery: false));
        result.AddRange(BuildClass100NodeTree(specializedClass, treeSlot: 1, isPurebloodMastery: isPureblood));

        return result;
    }

    public static List<SkillTreeNode> BuildClass100NodeTree(
        BaseClassDefinition cls,
        int treeSlot,
        bool isPurebloodMastery)
    {
        var nodes = new List<SkillTreeNode>(NodesPerTree);
        var prefix = isPurebloodMastery ? $"{cls.Id}_m" : $"{cls.Id}_t{treeSlot}";
        var primaryStat = cls.PrimaryStats.FirstOrDefault();
        var secondaryStat = cls.PrimaryStats.Count > 1 ? cls.PrimaryStats[1] : StatKind.Dex;
        var preferredElem = cls.PreferredElements.FirstOrDefault();
        var isMagicClass = primaryStat is StatKind.Mag or StatKind.Spr;

        // Mapeia nós do StarterTree (para compatibilidade 100% com saves e testes existentes!)
        var starterRoot = !isPurebloodMastery ? cls.StarterTree.FirstOrDefault(n => n.ParentNodeId is null) : null;
        var starterChildren = !isPurebloodMastery ? cls.StarterTree.Where(n => n.ParentNodeId is not null).ToList() : [];

        for (var branch = 0; branch < BranchesPerTree; branch++)
        {
            var templates = GetBranchTemplates(branch);
            string? prevNodeId = null;

            for (var row = 0; row < RowsPerTree; row++)
            {
                var reqLevel = row == 0 ? 1 : (row == 1 ? 2 : Math.Min(95, row * 5));
                var tier = (row / 4) + 1; // Tiers 1..5
                var maxRank = row == RowsPerTree - 1 ? 1 : (row >= 17 ? 3 : 5);
                var tpl = templates[row];

                // Preserva IDs exatos do StarterTree nos nós iniciais dos caminhos 0..2
                string nodeId;
                SkillDefinition skill;
                if (row == 0 && branch == 0 && starterRoot is not null)
                {
                    nodeId = starterRoot.NodeId;
                    skill = starterRoot.Skill;
                }
                else if (row == 1 && branch < starterChildren.Count)
                {
                    var stChild = starterChildren[branch];
                    nodeId = stChild.NodeId;
                    skill = stChild.Skill;
                }
                else
                {
                    nodeId = $"{prefix}_b{branch}_r{row:D2}";
                    skill = BuildUniqueSkillFromTemplate(
                        nodeId,
                        tpl,
                        cls,
                        isPurebloodMastery,
                        primaryStat,
                        secondaryStat,
                        preferredElem,
                        isMagicClass,
                        reqLevel);
                }

                // Nó raiz de cada um dos 5 caminhos (row == 0) tem ParentNodeId = null para livre escolha de build!
                var parentId = row == 0 ? null : prevNodeId;
                if (row == 1 && branch < starterChildren.Count && starterChildren[branch].ParentNodeId is not null)
                {
                    parentId = starterChildren[branch].ParentNodeId;
                }

                nodes.Add(new SkillTreeNode
                {
                    NodeId = nodeId,
                    ClassId = cls.Id,
                    Tier = tier,
                    RequiredLevel = reqLevel,
                    ParentNodeId = parentId,
                    Skill = skill,
                    MaxRank = maxRank,
                    TreeSlot = treeSlot,
                    BranchIndex = branch,
                    RowIndex = row,
                    BranchName = BranchNames[branch],
                    InspirationTag = tpl.Inspiration,
                    IconSymbol = tpl.Icon
                });

                prevNodeId = nodeId;
            }
        }

        return nodes;
    }

    private sealed record ArchetypeNodeTemplate(
        string BaseName,
        string Inspiration,
        string Icon,
        SkillKind Kind,
        SkillTarget Target,
        ElementType? ForcedElement,
        string MechanicKey,
        string Description);

    private static SkillDefinition BuildUniqueSkillFromTemplate(
        string nodeId,
        ArchetypeNodeTemplate tpl,
        BaseClassDefinition cls,
        bool isMastery,
        StatKind primaryStat,
        StatKind secondaryStat,
        ElementType classElem,
        bool isMagicClass,
        int reqLevel)
    {
        var elem = tpl.ForcedElement ?? classElem;
        var dmgType = (elem is ElementType.Physical && !isMagicClass) ? DamageType.Physical : DamageType.Magical;
        if (tpl.MechanicKey is "black_flash" or "flicker" or "exori_gran" or "multistrike" or "eight_gates" or "world_slash")
            dmgType = DamageType.Physical;

        var scaleStat = dmgType == DamageType.Magical ? (isMagicClass ? primaryStat : StatKind.Mag) : (isMagicClass ? secondaryStat : primaryStat);
        var lvlFactor = 1.0 + (reqLevel * 0.008);
        var mpCost = tpl.Kind == SkillKind.Passive ? 0 : Math.Clamp(8 + (reqLevel / 4) + (tpl.Target == SkillTarget.AllEnemies ? 5 : 0), 8, 42);
        var masteryTag = isMastery ? " II" : "";
        var name = $"{tpl.BaseName}{masteryTag}";
        if (name.Length > 34) name = name[..34];

        var effects = BuildEffects(tpl.MechanicKey, scaleStat, secondaryStat, dmgType, elem, lvlFactor);

        return new SkillDefinition
        {
            Id = $"sk_{nodeId}",
            Name = name,
            Description = $"[{tpl.Inspiration}] {tpl.Description} (Sintonia: {cls.Name}).",
            Kind = tpl.Kind,
            Target = tpl.Kind == SkillKind.Passive ? SkillTarget.Self : tpl.Target,
            Element = elem,
            MpCost = mpCost,
            AtbCost = tpl.Kind == SkillKind.Passive ? 0 : 1000,
            Effects = effects,
            Tags = [tpl.Inspiration.ToLowerInvariant().Replace(' ', '_'), cls.Id, tpl.MechanicKey]
        };
    }

    private static List<EffectOperation> BuildEffects(
        string key,
        StatKind mainStat,
        StatKind secStat,
        DamageType dmgType,
        ElementType elem,
        double f)
    {
        double M(double v) => Math.Clamp(Math.Round(v * f, 2), 0.55, 2.55);

        return key switch
        {
            // === JUJUTSU KAISEN ===
            "cursed_strike" => [new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.25), DamageType = dmgType, Element = ElementType.Shadow }],
            "black_flash" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.70,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.10), DamageType = DamageType.Physical, Element = ElementType.Shadow },
                        new() { Op = EffectOp.AtbShift, Delta = 260 }
                    ]
                }
            ],
            "ratio_73" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = M(1.55), DamageType = DamageType.Physical, Element = ElementType.Physical },
                new() { Op = EffectOp.StatMod, ScalingStat = StatKind.Lck, Percent = 0.25, DurationTurns = 3 }
            ],
            "boogie_woogie" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = secStat, Multiplier = M(1.20), DamageType = dmgType, Element = ElementType.Arcane },
                new() { Op = EffectOp.AtbShift, Delta = -320 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.65, DurationTurns = 2, Potency = 0.30 }
            ],
            "reverse_cursed" =>
            [
                new() { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = M(1.65) },
                new() { Op = EffectOp.Dispel, DispelKind = "debuff", Count = 2 }
            ],
            "hollow_purple" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.75), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new() { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 },
                new() { Op = EffectOp.AtbShift, Delta = -220 }
            ],
            "malevolent_shrine" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.45), DamageType = DamageType.Physical, Element = ElementType.Shadow },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.75, DurationTurns = 3, Potency = 0.14 }
            ],
            "unlimited_void" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.30), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stop, Chance = 0.55, DurationTurns = 2, Potency = 1.0 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.70, DurationTurns = 2, Potency = 1.0 }
            ],
            "world_slash" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.95), DamageType = DamageType.Physical, Element = ElementType.Shadow },
                new() { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }
            ],
            "domain_barrier" =>
            [
                new() { Op = EffectOp.Shield, ScalingStat = StatKind.Spr, Multiplier = M(1.85), DurationTurns = 3 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3, Potency = 0.35 }
            ],

            // === OVERLORD & TIBIA ===
            "exura_vita" =>
            [
                new() { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = M(1.70) },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 3, Potency = 0.10 }
            ],
            "sudden_death" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.80), DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.45, DurationTurns = 2, Potency = 0.12 }
            ],
            "utamo_vita" =>
            [
                new() { Op = EffectOp.Shield, ScalingStat = StatKind.Mag, Multiplier = M(2.10), DurationTurns = 3 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.MBarrier, Chance = 1.0, DurationTurns = 3, Potency = 0.35 }
            ],
            "exori_gran" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = M(1.40), DamageType = DamageType.Physical, Element = ElementType.Physical },
                new() { Op = EffectOp.ThreatMod, Multiplier = 1.4, Flat = 30 }
            ],
            "grasp_heart" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.65), DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.55, DurationTurns = 1, Potency = 1.0 },
                new() { Op = EffectOp.AtbShift, Delta = -300 }
            ],
            "despair_aura" =>
            [
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.85, DurationTurns = 3, Potency = 0.40 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.65, DurationTurns = 2, Potency = 0.35 }
            ],
            "fallen_down" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.60), DamageType = DamageType.Magical, Element = ElementType.Holy },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.80, DurationTurns = 3, Potency = 0.14 }
            ],
            "mas_flam" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.50), DamageType = DamageType.Magical, Element = ElementType.Fire },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.70, DurationTurns = 3, Potency = 0.12 }
            ],
            "overlord_tgoalid" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.90), DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.90, DurationTurns = 4, Potency = 0.16 },
                new() { Op = EffectOp.Dispel, DispelKind = "buff", Count = 2 }
            ],

            // === NARUTO & POKEMON ===
            "quick_attack" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = M(1.15), DamageType = DamageType.Physical, Element = ElementType.Physical },
                new() { Op = EffectOp.AtbShift, Delta = 240 }
            ],
            "shadow_clones" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.40,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(0.75), DamageType = DamageType.Physical, Element = elem }
                    ]
                }
            ],
            "chidori" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = M(1.65), DamageType = DamageType.Magical, Element = ElementType.Lightning },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Stun, Chance = 0.45, DurationTurns = 1, Potency = 1.0 }
            ],
            "dragon_dance" =>
            [
                new() { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.25, DurationTurns = 3 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3, Potency = 0.50 }
            ],
            "rasenshuriken" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.50), DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new() { Op = EffectOp.AtbShift, Delta = -240 }
            ],
            "giga_drain" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.30), DamageType = DamageType.Magical, Element = ElementType.Poison },
                new() { Op = EffectOp.Lifesteal, Percent = 0.50 }
            ],
            "amaterasu" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.45), DamageType = DamageType.Magical, Element = ElementType.Fire },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 1.0, DurationTurns = 4, Potency = 0.16 }
            ],
            "eight_gates" =>
            [
                new() { Op = EffectOp.StatMod, ScalingStat = StatKind.Str, Percent = 0.35, DurationTurns = 3 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3, Potency = 0.50 },
                new() { Op = EffectOp.AtbShift, Delta = 300 }
            ],
            "hyper_beam" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(2.15), DamageType = DamageType.Magical, Element = ElementType.Arcane }
            ],
            "susanoo" =>
            [
                new() { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = M(2.10), DurationTurns = 3 },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3, Potency = 0.35 },
                new() { Op = EffectOp.ThreatMod, Multiplier = 1.8, Flat = 50 }
            ],

            // === TENSEI SLIME (RIMURU - ROUBO DE HABILIDADES!) ===
            "slime_predator" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.25), DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new() { Op = EffectOp.StealSkill, Chance = 0.55 },
                new() { Op = EffectOp.Lifesteal, Percent = 0.25 }
            ],
            "slime_beelzebuth" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.65), DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new() { Op = EffectOp.Lifesteal, Percent = 0.40 },
                new() { Op = EffectOp.StealSkill, Chance = 0.85 }
            ],
            "slime_great_sage" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.55,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.RestoreMp, Amount = 10 },
                        new() { Op = EffectOp.AtbShift, Delta = 140 }
                    ]
                }
            ],
            "slime_regen" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.50,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.Heal, ScalingStat = StatKind.Vit, Multiplier = M(0.85) }
                    ]
                }
            ],
            "slime_megiddo" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.55), DamageType = DamageType.Magical, Element = ElementType.Holy },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.70, DurationTurns = 2, Potency = 0.35 }
            ],
            "slime_steel_thread" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = M(1.25), DamageType = DamageType.Physical, Element = ElementType.Physical },
                new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.85, DurationTurns = 3, Potency = 0.40 },
                new() { Op = EffectOp.AtbShift, Delta = -220 }
            ],

            // === PATH OF EXILE 1 & 2 ===
            "flicker" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = StatKind.Dex, Multiplier = M(1.30), DamageType = DamageType.Physical, Element = ElementType.Lightning },
                new() { Op = EffectOp.AtbShift, Delta = 320 }
            ],
            "cast_on_crit" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnCrit, Chance = 0.80,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = M(1.25), DamageType = DamageType.Magical, Element = ElementType.Ice },
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.60, DurationTurns = 2, Potency = 0.35 }
                    ]
                }
            ],
            "headhunter" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 1.0,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 3, Potency = 0.50 },
                        new() { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = M(1.50), DurationTurns = 3 }
                    ]
                }
            ],
            "righteous_fire" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.65,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Regen, Chance = 1.0, DurationTurns = 2, Potency = 0.10 },
                        new() { Op = EffectOp.StatMod, ScalingStat = StatKind.Mag, Percent = 0.20, DurationTurns = 2 }
                    ]
                }
            ],
            "vaal_pact" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.45), DamageType = dmgType, Element = ElementType.Shadow },
                new() { Op = EffectOp.Lifesteal, Percent = 0.55 }
            ],
            "herald_shatter" =>
            [
                new()
                {
                    Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnKill, Chance = 1.0,
                    TriggeredEffects =
                    [
                        new() { Op = EffectOp.AtbShift, Delta = 350 },
                        new() { Op = EffectOp.RestoreMp, Amount = 16 }
                    ]
                }
            ],
            "multistrike" =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(0.85), DamageType = DamageType.Physical, Element = elem },
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(0.95), DamageType = DamageType.Physical, Element = elem }
            ],
            _ =>
            [
                new() { Op = EffectOp.Damage, ScalingStat = mainStat, Multiplier = M(1.40), DamageType = dmgType, Element = elem }
            ]
        };
    }

    private static ArchetypeNodeTemplate[] GetBranchTemplates(int branchIndex) => branchIndex switch
    {
        // CAMINHO 0: JUJUTSU KAISEN (20 nós únicos)
        0 =>
        [
            new("Energia Amaldicoada", "Jujutsu Kaisen", "*", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "cursed_strike", "Canaliza energia amaldicoada em um golpe concentrado."),
            new("Fulgor Negro (Black Flash)", "Jujutsu Kaisen", "!", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "black_flash", "Passiva: Criticos distorcem o espaco causando dano sombrio extra e +260 BTA!"),
            new("Tecnica da Relacao 7:3", "Jujutsu Kaisen", "/", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Physical, "ratio_73", "Cria um ponto fraco forcado no alvo elevando sua Sorte critica."),
            new("Dominio Simples", "Jujutsu Kaisen", "O", SkillKind.Active, SkillTarget.Self, ElementType.Arcane, "domain_barrier", "Ergue barreira anti-dominio com Escudo e reducao de dano."),
            new("Boogie Woogie", "Jujutsu Kaisen", "~", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "boogie_woogie", "Palmas que trocam posicoes, cegam e atrasam drasticamente o BTA do alvo."),
            new("Energia Reversa", "Jujutsu Kaisen", "+", SkillKind.Active, SkillTarget.Self, ElementType.Holy, "reverse_cursed", "Converte energia amaldicoada em cura intensa e purifica 2 debuffs."),
            new("Fogo de Jogo: Meteoro", "Jujutsu Kaisen", "^", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Fire, "mas_flam", "Invoca chamas vulcanicas amaldicoadas que queimam todos os inimigos."),
            new("Lamina da Alma", "Jujutsu Kaisen", "X", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "world_slash", "Corta diretamente a alma do inimigo removendo buffs."),
            new("Voto Vinculativo", "Jujutsu Kaisen", "&", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "black_flash", "Pacto de risco que potencializa ataques criticos e ritmo BTA."),
            new("Azul: Atracao Infinita", "Jujutsu Kaisen", "@", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "boogie_woogie", "Campo gravitacional que puxa inimigos e atrasa sua barra BTA."),
            new("Vermelho: Repulsao", "Jujutsu Kaisen", "#", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Fire, "hollow_purple", "Explosao repulsiva que dissipa buffs e empurra o BTA inimigo."),
            new("Dez Sombras: Cao Divino", "Jujutsu Kaisen", "W", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "shadow_clones", "Passiva: Invocacao das sombras ataca junto ao acertar o alvo."),
            new("Santuario Malevolente", "Jujutsu Kaisen", "S", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Shadow, "malevolent_shrine", "Chuva implacavel de cortes invisiveis em toda a arena."),
            new("Energia Reversa Coletiva", "Jujutsu Kaisen", "+", SkillKind.Active, SkillTarget.AllAllies, ElementType.Holy, "reverse_cursed", "Irradia energia positiva curando e purificando todo o grupo."),
            new("Vazio Roxo (Hollow Purple)", "Jujutsu Kaisen", "%", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "hollow_purple", "Colisao de massa imaginaria que aniquila defesas e buffs."),
            new("Roda de Mahoraga", "Jujutsu Kaisen", "0", SkillKind.Passive, SkillTarget.Self, ElementType.Holy, "slime_regen", "Passiva: Ao sofrer dano, adapta-se regenerando HP automaticamente."),
            new("Vazio Ilimitado", "Jujutsu Kaisen", "8", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "unlimited_void", "Sobrecarga sensorial infinita aplicando Stop e Silencio em area!"),
            new("Corte que Divide o Mundo", "Jujutsu Kaisen", "Z", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "world_slash", "Corte espacial absoluto ignorando protecoes."),
            new("Fulgor Negro Perpetuo", "Jujutsu Kaisen", "!", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "black_flash", "Passiva Elite: Entra na Zona, encadeando criticos e turnos extras."),
            new("KEYSTONE: Expansao Absoluta", "Jujutsu Kaisen", "K", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "unlimited_void", "Keystone Suprema: Dominio perfeito congelando o BTA de todos os inimigos!")
        ],

        // CAMINHO 1: OVERLORD & TIBIA (20 nós únicos)
        1 =>
        [
            new("Exura Vita", "Tibia", "+", SkillKind.Active, SkillTarget.Self, ElementType.Holy, "exura_vita", "Cura classica instantanea de emergencia com Regeneracao."),
            new("Runa Sudden Death (SD)", "Tibia", "D", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "sudden_death", "Dispara a lendaria runa negra de dano letal em alvo unico."),
            new("Utamo Vita (Mana Shield)", "Tibia", "O", SkillKind.Active, SkillTarget.Self, ElementType.Arcane, "utamo_vita", "Escudo de Mana massivo escalado por MAG + Barreira Magica."),
            new("Exori Gran", "Tibia", "X", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Physical, "exori_gran", "Giro brutal de arma acertando todos os inimigos e gerando Aggro."),
            new("Grasp Heart", "Overlord", "H", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "grasp_heart", "Feitico favorito de Ainz: esmaga o coracao, atordoa e drena BTA!"),
            new("Aura do Desespero", "Overlord", "~", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Shadow, "despair_aura", "Terror de Nazarick aplicando Lentidao e Cegueira em todos."),
            new("Exevo Gran Mas Flam", "Tibia", "^", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Fire, "mas_flam", "Inferno de fogo em area classica dos Master Sorcerers."),
            new("Tripla Maximizacao", "Overlord", "M", SkillKind.Passive, SkillTarget.Self, ElementType.Arcane, "slime_great_sage", "Passiva: Recupera MP e acelera BTA no inicio do turno."),
            new("Reality Slash", "Overlord", "/", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "world_slash", "Rasga o tecido da realidade removendo buffs do alvo."),
            new("Exeta Res (Desafio)", "Tibia", "T", SkillKind.Active, SkillTarget.Self, ElementType.Physical, "susanoo", "Provocacao absoluta de Knight com Escudo e Barreira."),
            new("Black Hole de Nazarick", "Overlord", "@", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Shadow, "boogie_woogie", "Singularidade que suga inimigos e destrói seu BTA."),
            new("Exevo Gran Mas Frigo", "Tibia", "*", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Ice, "rasenshuriken", "Tempestade glacial eterna retardando toda a linha inimiga."),
            new("Armadura de Momon", "Overlord", "A", SkillKind.Active, SkillTarget.Self, ElementType.Physical, "domain_barrier", "Conjuracao marcial sombria conferindo defesa suprema."),
            new("Fallen Down", "Overlord", "F", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Holy, "fallen_down", "Magia de Super-Patamar: pilar de luz incinerando toda a arena!"),
            new("Exura Sio Coletivo", "Tibia", "+", SkillKind.Active, SkillTarget.AllAllies, ElementType.Holy, "exura_vita", "Cura druida instantanea sustentando toda a Party/Raid."),
            new("Time Stop de Nazarick", "Overlord", "8", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "unlimited_void", "Congela o tempo dos inimigos aplicando Stop e Silencio."),
            new("The Goal of All Life", "Overlord", "Z", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "overlord_tgoalid", "Anula imunidades e aplica dano sombrio + veneno mortal!"),
            new("Runa Avalanche Suprema", "Tibia", "V", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Ice, "fallen_down", "Barragem gelida massiva em area."),
            new("Senhor dos Mortos", "Overlord", "L", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "headhunter", "Passiva Elite: Ao abater inimigos ganha Haste e Escudo."),
            new("KEYSTONE: Trono de Nazarick", "Overlord", "K", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Shadow, "overlord_tgoalid", "Keystone Suprema: Super-Tier Magic de destruicao total!")
        ],

        // CAMINHO 2: NARUTO & POKEMON (20 nós únicos)
        2 =>
        [
            new("Ataque Rapido", "Pokemon", ">", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Physical, "quick_attack", "Golpe prioritario que ja adianta +240 na sua barra BTA!"),
            new("Clones das Sombras", "Naruto", "C", SkillKind.Passive, SkillTarget.Self, ElementType.Physical, "shadow_clones", "Passiva: 40% de chance ao acertar de um clone atacar junto!"),
            new("Danca do Dragao", "Pokemon", "D", SkillKind.Active, SkillTarget.Self, ElementType.Fire, "dragon_dance", "Buff classico: eleva STR e ativa Haste (+50% BTA)!"),
            new("Chidori Relampago", "Naruto", "!", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Lightning, "chidori", "Estocada eletrica veloz com chance de Atordoar."),
            new("Giga Dreno", "Pokemon", "G", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Poison, "giga_drain", "Absorve 50% do dano causado como cura vital."),
            new("Rasengan", "Naruto", "@", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "rasenshuriken", "Esfera de chakra espiral causando impacto e atrasando BTA."),
            new("Toxico + Proteger", "Pokemon", "P", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Poison, "sudden_death", "Envenena progressivamente enquanto prepara defesa."),
            new("Substituicao (Kawarimi)", "Naruto", "~", SkillKind.Passive, SkillTarget.Self, ElementType.Physical, "slime_regen", "Passiva: Ao receber dano, troca por tronco recuperando HP."),
            new("Investida Trovao", "Pokemon", "T", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Lightning, "chidori", "Descarga eletrica em area com chance de paralisia/stun."),
            new("Amaterasu", "Naruto", "^", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Fire, "amaterasu", "Chamas negras inextinguiveis garantindo Queimadura severa!"),
            new("Velocidade Extrema", "Pokemon", ">", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Physical, "flicker", "Prioridade maxima com enorme ganho de BTA (+320)!"),
            new("Tsukuyomi", "Naruto", "8", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "grasp_heart", "Genjutsu de 72 horas em 1 segundo: Stun + dreno de BTA."),
            new("Oito Portoes Internos", "Naruto", "8", SkillKind.Active, SkillTarget.Self, ElementType.Fire, "eight_gates", "Explosao fisica: +35% STR, Haste e +300 BTA instantaneo!"),
            new("Hiper Raio", "Pokemon", "#", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "hyper_beam", "Feixe colossal de altissimo multiplicador em alvo unico!"),
            new("Rasenshuriken", "Naruto", "*", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "rasenshuriken", "Lamina celular de vento destruindo todos os inimigos."),
            new("Susanoo Perfeito", "Naruto", "S", SkillKind.Active, SkillTarget.Self, ElementType.Arcane, "susanoo", "Avatar colossal concedendo Escudo, Barreira e Aggro."),
            new("Julgamento de Arceus", "Pokemon", "J", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Holy, "fallen_down", "Chuva divina de luz pura sobre toda a arena."),
            new("Kamui Dimensional", "Naruto", "O", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "world_slash", "Distorce o espaco removendo buffs e causando dano extremo."),
            new("Vontade do Fogo", "Naruto", "+", SkillKind.Passive, SkillTarget.Self, ElementType.Fire, "righteous_fire", "Passiva Elite: Regenera vida e amplifica poder a cada turno."),
            new("KEYSTONE: Seis Caminhos", "Naruto", "K", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Holy, "fallen_down", "Keystone Suprema: Poder divino combinado sobre todos os inimigos!")
        ],

        // CAMINHO 3: TENSEI SLIME / RIMURU (ROUBO DE HABILIDADES!) (20 nós únicos)
        3 =>
        [
            new("Predador: Devorar Skill", "Tensei Slime", "P", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "slime_predator", "Habilidade de Rimuru: causa dano e ROUBA uma skill ativa do monstro alvo!"),
            new("Regeneracao Celular", "Tensei Slime", "+", SkillKind.Passive, SkillTarget.Self, ElementType.Holy, "slime_regen", "Passiva: Ao sofrer dano, celulas de slime curam voce automaticamente."),
            new("Fio Pegajoso de Aco", "Tensei Slime", "~", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Physical, "slime_steel_thread", "Prende o alvo com fios de aco aplicando Lentidao e -220 BTA."),
            new("Grande Sabio: Analise", "Tensei Slime", "G", SkillKind.Passive, SkillTarget.Self, ElementType.Arcane, "slime_great_sage", "Passiva: A cada turno recupera MP e adianta +140 BTA."),
            new("Chama Negra de Ifrit", "Tensei Slime", "^", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Fire, "amaterasu", "Chamas absorvidas de Ifrit incinerando inimigos com Queimadura."),
            new("Mimetismo Monstruoso", "Tensei Slime", "M", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "slime_predator", "Copia a essencia do monstro roubando sua habilidade de combate!"),
            new("Sopro Paralizante", "Tensei Slime", "!", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Poison, "grasp_heart", "Toxina absorvida que atordoa e atrasa o inimigo."),
            new("Defesa Absoluta: Uriel", "Tensei Slime", "O", SkillKind.Active, SkillTarget.Self, ElementType.Holy, "utamo_vita", "Barreira espacial de Uriel absorvendo ataques magicos e fisicos."),
            new("Lamina de Agua Cortante", "Tensei Slime", "/", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Ice, "ratio_73", "Jato de alta pressao com alta chance critica."),
            new("Sombra do Lobo Tempest", "Tensei Slime", "W", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Lightning, "flicker", "Investida relampago de Ranga acelerando +320 BTA!"),
            new("Absorcao de Mana", "Tensei Slime", "E", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "giga_drain", "Drena vitalidade e essencia diretamente do oponente."),
            new("Gula (Gluttony)", "Tensei Slime", "B", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "slime_beelzebuth", "Evolucao de Predador: 85% de chance de ROUBAR skill + 40% Lifesteal!"),
            new("Megiddo: Ira dos Deuses", "Tensei Slime", "*", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Holy, "slime_megiddo", "Raios solares concentrados por gotas d'agua cegando e abatendo alvos!"),
            new("Rafael: Sabedoria Suprema", "Tensei Slime", "R", SkillKind.Passive, SkillTarget.Self, ElementType.Arcane, "slime_great_sage", "Passiva: Otimiza seus turnos com MP continuo e avanco de BTA."),
            new("Tempestade de Veldora", "Tensei Slime", "T", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Lightning, "rasenshuriken", "Furia do Dragao da Tempestade varrendo todos os inimigos."),
            new("Corpo Universal", "Tensei Slime", "U", SkillKind.Active, SkillTarget.AllAllies, ElementType.Holy, "reverse_cursed", "Purifica debuffs e regenera toda a equipe."),
            new("Rei da Gula: Beelzebuth", "Tensei Slime", "Z", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "slime_beelzebuth", "Devoracao suprema: alto dano, drenagem e ROUBO quase garantido de skill!"),
            new("Prisao Infinita", "Tensei Slime", "8", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Arcane, "unlimited_void", "Sela o inimigo em dimensao imaginaria aplicando Stop!"),
            new("Soberania Demoniaca", "Tensei Slime", "D", SkillKind.Passive, SkillTarget.Self, ElementType.Shadow, "headhunter", "Passiva Elite: Ao abater alvos absorve poder ganhando Haste e Escudo."),
            new("KEYSTONE: Azathoth Devorador", "Tensei Slime", "K", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "slime_beelzebuth", "Keystone Suprema: Deus do Vazio que devora vida e rouba habilidades de Bosses!")
        ],

        // CAMINHO 4: PATH OF EXILE 1 & 2 (20 nós únicos)
        _ =>
        [
            new("Flicker Strike", "Path of Exile", ">", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Lightning, "flicker", "Teleporta golpeando o alvo e recarrega +320 BTA para combos freneticos!"),
            new("Herald of Ice", "Path of Exile", "*", SkillKind.Passive, SkillTarget.Self, ElementType.Ice, "herald_shatter", "Passiva: Ao abater um inimigo, explode em gelo dando +350 BTA e +16 MP!"),
            new("Vaal Pact", "Path of Exile", "V", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "vaal_pact", "Pacto Vaal convertendo 55% do dano causado em cura imediata!"),
            new("Multistrike Support", "Path of Exile", "X", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Physical, "multistrike", "Desfere dois impactos consecutivos em um unico turno!"),
            new("Righteous Fire", "Path of Exile", "^", SkillKind.Passive, SkillTarget.Self, ElementType.Fire, "righteous_fire", "Passiva: Aura flamejante que ativa Regen e buff de MAG todo turno."),
            new("Cast on Crit: Cometa", "Path of Exile 2", "!", SkillKind.Passive, SkillTarget.Self, ElementType.Ice, "cast_on_crit", "Passiva PoE 2: Criticos disparam automaticamente um Cometa Gelido!"),
            new("Temporal Chains", "Path of Exile", "~", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Arcane, "despair_aura", "Maldicao temporal retardando e cegando todos os inimigos."),
            new("Essence Drain", "Path of Exile", "E", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Shadow, "giga_drain", "Dreno caotico continuo que sustenta seu HP."),
            new("Cyclone Giratorio", "Path of Exile", "@", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Physical, "exori_gran", "Giro imparavel atingindo toda a arena e gerando Aggro."),
            new("Eldritch Battery", "Path of Exile", "B", SkillKind.Active, SkillTarget.Self, ElementType.Arcane, "utamo_vita", "Converte energia arcana em Escudo de Energia massivo."),
            new("Bell of the Monk", "Path of Exile 2", "O", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Lightning, "chidori", "Sino resonante de PoE 2 irradiando choques eletricos e Stun."),
            new("Herald of Thunder", "Path of Exile", "T", SkillKind.Passive, SkillTarget.Self, ElementType.Lightning, "shadow_clones", "Passiva: Raios automaticos atingem inimigos apos seus golpes."),
            new("Shattering Concoction", "Path of Exile 2", "S", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Ice, "rasenshuriken", "Frasco alquimico explosivo atrasando o BTA de todos os alvos."),
            new("Headhunter: Cacador", "Path of Exile", "H", SkillKind.Passive, SkillTarget.Self, ElementType.Holy, "headhunter", "Passiva Iconica: Ao matar um inimigo, rouba seus afixos (Haste + Escudo)!"),
            new("Archmage Surge", "Path of Exile", "A", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Lightning, "hyper_beam", "Descarrega poder arcano macico escalado por magia!"),
            new("Blight & Contagion", "Path of Exile", "P", SkillKind.Active, SkillTarget.AllEnemies, ElementType.Poison, "overlord_tgoalid", "Praga caotica que se espalha corroendo defesas."),
            new("Chaos Inoculation", "Path of Exile", "C", SkillKind.Active, SkillTarget.Self, ElementType.Arcane, "domain_barrier", "Imunidade caotica: Escudo denso + Barreira contra dano."),
            new("Hammer of the Gods", "Path of Exile 2", "G", SkillKind.Active, SkillTarget.SingleEnemy, ElementType.Fire, "world_slash", "Martelo colossal de PoE 2 esmagando buffs e armaduras!"),
            new("Cast on Shock: Raio", "Path of Exile 2", "!", SkillKind.Passive, SkillTarget.Self, ElementType.Lightning, "cast_on_crit", "Passiva Elite PoE 2: Criticos descarregam tempestade elemental!"),
            new("KEYSTONE: Mageblood", "Path of Exile", "K", SkillKind.Active, SkillTarget.Self, ElementType.Holy, "eight_gates", "Keystone Suprema: Frascos permanentes concedendo +35% Stat, Haste e +300 BTA!")
        ]
    };
}
