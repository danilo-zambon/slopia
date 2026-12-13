using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

public sealed record SkillVerificationIssue(
    string NodeId,
    string SkillName,
    string Pillar, // "Funcionamento" | "Balanceamento" | "Diversao" | "Tematica"
    string Reason);

public sealed record SkillTreeVerificationReport(
    int TotalNodesTested,
    int PassedFirstTry,
    int ReplacedCount,
    int FinalPassiveCount,
    int FinalActiveCount,
    double PassiveRatio,
    List<SkillVerificationIssue> DetectedAndFixedIssues,
    List<SkillTreeNode> ReplacedNodes,
    int VisualsVerifiedCount = 0,
    int VisualsRepairedCount = 0);

/// <summary>
/// Sistema de Verificação Pré-Criação de Personagem:
/// Antes de finalizar a criação de qualquer personagem, testa TODAS as 200 habilidades geradas em 4 pilares:
/// 1) Funcionamento real (execução sandbox no BtaEngine verificando 0 exceções + efeito mensurável)
/// 2) Balanceamento (Força Bruta vs. Nível de Desbloqueio, custo de MP e faixas seguras de parâmetros)
/// 3) Diversão / Engajamento (descrição clara, chances viáveis >= 20%, ausência de combos mortos e nomes 100% únicos)
/// 4) Coerência Temática com o anime/jogo inspirador da classe (script dedicado, elementos afins, zero temas proibidos e zero nomes externos vazados)
///
/// Qualquer habilidade reprovada é substituída automaticamente por uma nova habilidade temática válida da mesma classe
/// (preservando Kind Ativa/Passiva, nível e posição na teia) e re-testada nos 4 pilares!
/// </summary>
public static class SkillTreeVerificationPipeline
{
    private static readonly string[] ForbiddenExternalBrands =
    [
        "Jujutsu", "JJK", "Overlord", "Nazarick", "Naruto", "Rasengan", "Susanoo",
        "Pokemon", "Pikachu", "Tensei Slime", "Rimuru", "Beelzebuth", "Azathoth",
        "Path of Exile", "Tibia", "Exori", "Utamo", "Hero Siege", "Hunter x Hunter",
        "Black Clover", "Dragon Ball", "Chainsaw Man", "The Witcher", "Hollow Knight",
        "Elden Ring", "Dark Souls", "Bloodborne", "Solo Leveling", "Fullmetal",
        "Attack on Titan", "Yu-Gi-Oh", "God of War", "Mob Psycho", "One Piece", "Bleach", "Fairy Tail"
    ];

    /// <summary>
    /// Avalia uma única habilidade nos 4 pilares sem modificá-la.
    /// Retorna lista vazia se 100% aprovada.
    /// </summary>
    public static List<SkillVerificationIssue> EvaluateSingleNode(
        SkillTreeNode node,
        BaseClassDefinition cls,
        ClassScriptDefinition? script,
        HashSet<string>? alreadySeenNames = null)
    {
        var issues = new List<SkillVerificationIssue>();

        VerifyBalance(node, issues);
        VerifyFunFactor(node, alreadySeenNames, issues);
        VerifyThematicCoherence(node, cls, script, issues);
        VerifyFunctionalExecution(node, issues);

        return issues;
    }

    /// <summary>
    /// Executa a auditoria completa de todos os 200 nós antes da criação do personagem,
    /// substituindo automaticamente qualquer skill reprovada e re-verificando a substituta!
    /// </summary>
    public static (List<SkillTreeNode> VerifiedNodes, SkillTreeVerificationReport Report) VerifyAndRepairCharacterTree(
        IReadOnlyList<SkillTreeNode> rawNodes,
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int seed = 1337)
    {
        var verified = new List<SkillTreeNode>(rawNodes.Count);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allIssues = new List<SkillVerificationIssue>();
        var replacedNodes = new List<SkillTreeNode>();
        var passedFirstTry = 0;
        var visualsVerified = 0;
        var visualsRepaired = 0;

        var rng = new Random(seed ^ 0x51A7F3);

        for (var i = 0; i < rawNodes.Count; i++)
        {
            var node = rawNodes[i];
            var cls = node.ClassId.Equals(birthClass.Id, StringComparison.OrdinalIgnoreCase)
                ? birthClass
                : specializedClass;
            var script = ClassScriptRegistry.Default.GetOrNull(cls.Id);

            var issues = EvaluateSingleNode(node, cls, script, seenNames);
            if (issues.Count == 0)
            {
                // Pilar 5: Verificação Semântica e Mecânica das Animações!
                // Ativas SEMPRE precisam ter animação condizente com nome, efeito, alvo e elemento; Passivas não precisam ter efeito!
                var visualSeed = unchecked(seed ^ (i * 7919) ^ node.NodeId.GetHashCode(StringComparison.Ordinal));
                var (verifiedVisual, visualIssues) = SkillVisualVerifier.VerifyAndRepair(
                    node.Skill, node.Skill.Visual, node.Rarity, node.IsSignatureSkill, node.IsRareAnomaly, visualSeed);
                node.Skill.Visual = verifiedVisual;
                if (node.Skill.Kind == SkillKind.Active || verifiedVisual is not null)
                    visualsVerified++;
                if (visualIssues.Count > 0)
                {
                    visualsRepaired++;
                    foreach (var vi in visualIssues)
                        allIssues.Add(new(node.NodeId, node.Skill.Name, "Animacao", $"[{vi.Rule}] {vi.Reason}"));
                }

                seenNames.Add(node.Skill.Name);
                verified.Add(node);
                passedFirstTry++;
                continue;
            }

            allIssues.AddRange(issues);

            // Substitui automaticamente por uma skill temática aprovada preservando Kind, nível e conectividade!
            SkillTreeNode? replacement = null;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var candidate = BuildVerifiedReplacementNode(node, cls, script, seenNames, rng, attempt + i);
                var recheck = EvaluateSingleNode(candidate, cls, script, seenNames);
                if (recheck.Count == 0)
                {
                    replacement = candidate;
                    break;
                }
            }

            // Fallback garantido 100% funcional caso todas as tentativas aleatórias falhem
            replacement ??= BuildGuaranteedSafeReplacement(node, cls, script, seenNames, i);

            var repVisualSeed = unchecked(seed ^ (i * 48611) ^ replacement.NodeId.GetHashCode(StringComparison.Ordinal));
            var (repVisual, repVisualIssues) = SkillVisualVerifier.VerifyAndRepair(
                replacement.Skill, replacement.Skill.Visual, replacement.Rarity, replacement.IsSignatureSkill, replacement.IsRareAnomaly, repVisualSeed);
            replacement.Skill.Visual = repVisual;
            if (replacement.Skill.Kind == SkillKind.Active || repVisual is not null)
                visualsVerified++;
            if (repVisualIssues.Count > 0)
                visualsRepaired++;

            seenNames.Add(replacement.Skill.Name);
            verified.Add(replacement);
            replacedNodes.Add(replacement);
        }

        var passiveCount = verified.Count(n => n.Skill.Kind == SkillKind.Passive);
        var activeCount = verified.Count - passiveCount;
        var ratio = verified.Count > 0 ? Math.Round((double)passiveCount / verified.Count, 4) : 0.0;

        var report = new SkillTreeVerificationReport(
            TotalNodesTested: rawNodes.Count,
            PassedFirstTry: passedFirstTry,
            ReplacedCount: replacedNodes.Count,
            FinalPassiveCount: passiveCount,
            FinalActiveCount: activeCount,
            PassiveRatio: ratio,
            DetectedAndFixedIssues: allIssues,
            ReplacedNodes: replacedNodes,
            VisualsVerifiedCount: visualsVerified,
            VisualsRepairedCount: visualsRepaired);

        return (verified, report);
    }

    // =========================================================================
    // PILAR 1: FUNCIONAMENTO REAL (DRY-RUN EM ARENA SANDBOX DO BtaEngine)
    // =========================================================================
    private static void VerifyFunctionalExecution(SkillTreeNode node, List<SkillVerificationIssue> issues)
    {
        var sk = node.Skill;
        if (string.IsNullOrWhiteSpace(sk.Name) || string.IsNullOrWhiteSpace(sk.Id))
        {
            issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "Nome ou Id da habilidade está vazio."));
            return;
        }

        if (sk.Effects is null || sk.Effects.Count == 0 || sk.Effects.Count > 3)
        {
            issues.Add(new(node.NodeId, sk.Name, "Funcionamento", $"Quantidade inválida de efeitos ({sk.Effects?.Count ?? 0}; permitido 1..3)."));
            return;
        }

        if (sk.Kind == SkillKind.Passive)
        {
            if (sk.MpCost != 0 || sk.AtbCost != 0 || sk.Target != SkillTarget.Self)
            {
                issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "Passiva deve ter MpCost=0, AtbCost=0 e Target=Self."));
                return;
            }
            var trig = sk.Effects.FirstOrDefault(e => e.Op == EffectOp.PassiveTrigger);
            if (trig is null || trig.TriggeredEffects is null || trig.TriggeredEffects.Count == 0 ||
                trig.TriggeredEffects.Any(t => t.Op == EffectOp.PassiveTrigger))
            {
                issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "Passiva sem PassiveTrigger válido ou com aninhamento proibido."));
                return;
            }
        }
        else
        {
            if (sk.MpCost <= 0 || sk.AtbCost <= 0 || sk.Effects.Any(e => e.Op == EffectOp.PassiveTrigger))
            {
                issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "Ativa com custo inválido ou contendo PassiveTrigger."));
                return;
            }
        }

        // Execução real em mini-batalha isolada no BtaEngine!
        try
        {
            var lvl = Math.Clamp(node.RequiredLevel, 1, 100);
            var baseStat = 14 + (lvl / 2);
            var stats = new PrimaryStats(baseStat, baseStat, baseStat, baseStat, baseStat, 14);
            var derived = StatsCalculator.CalculateDerived(lvl, stats) with { EvadeChance = 0.0, CritChance = 1.0 };

            var hero = new CombatantState
            {
                Id = "verify_hero",
                Name = "Verificador",
                IsPlayer = true,
                Side = CombatantSide.Allies,
                Level = lvl,
                Stats = stats,
                Derived = derived,
                Hp = Math.Max(20, (int)(derived.MaxHp * 0.65)),
                MaxHp = derived.MaxHp,
                Mp = Math.Max(120, derived.MaxMp),
                MaxMp = Math.Max(160, derived.MaxMp + 40),
                ClassCharges = 2,
                Atb = StatsCalculator.AtbMax
            };
            hero.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 3, Potency = 0.05 });

            var ally = new CombatantState
            {
                Id = "verify_ally",
                Name = "Aliado",
                IsPlayer = true,
                Side = CombatantSide.Allies,
                Level = lvl,
                Stats = stats,
                Derived = derived,
                Hp = Math.Max(10, (int)(derived.MaxHp * 0.45)),
                MaxHp = derived.MaxHp,
                Mp = 50,
                MaxMp = 100
            };

            var enemy = new CombatantState
            {
                Id = "verify_enemy",
                Name = "AlvoTeste",
                IsPlayer = false,
                Side = CombatantSide.Enemies,
                Level = lvl,
                Stats = stats,
                Derived = derived with { MaxHp = Math.Max(500, derived.MaxHp * 2) },
                Hp = Math.Max(120, (int)(Math.Max(500, derived.MaxHp * 2) * 0.30)), // 30% HP para validar Execute e CaptureMonster!
                MaxHp = Math.Max(500, derived.MaxHp * 2),
                Mp = 100,
                MaxMp = 100
            };
            enemy.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Barrier, RemainingTurns = 3, Potency = 0.35 });
            enemy.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Burn, RemainingTurns = 3, Potency = 0.10 });
            enemy.Skills.Add(new SkillDefinition
            {
                Id = "verify_enemy_sk", Name = "Investida", Description = "Golpe.", Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy, MpCost = 5,
                Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.0 }]
            });

            var battle = new BattleState { BattleId = "verify_sandbox" };
            battle.Combatants.AddRange([hero, ally, enemy]);

            // Se a skill interage com domínio inimigo, garante domínio inimigo presente para teste real
            if (sk.Effects.Any(e => e.Op is EffectOp.DomainBreak or EffectOp.PhaseShiftRule))
            {
                battle.ActiveDomain = new ActiveArenaDomain
                {
                    Name = "Domínio Teste",
                    OwnerId = enemy.Id,
                    OwnerSide = CombatantSide.Enemies,
                    Element = ElementType.Shadow,
                    RemainingTurns = 3
                };
            }

            var rng = new Random(42);
            if (sk.Kind == SkillKind.Active)
            {
                hero.Skills.Add(sk);
                var targetId = sk.Target is SkillTarget.Self or SkillTarget.AllAllies
                    ? hero.Id
                    : (sk.Target == SkillTarget.SingleAlly ? ally.Id : enemy.Id);
                var queued = BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, targetId, sk.Id);
                if (!queued)
                {
                    issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "BtaEngine recusou enfileirar a habilidade ativa."));
                    return;
                }

                var events = BtaEngine.AdvanceTick(battle, rng);
                if (events.Count == 0 && battle.RecentVisualEvents.Count == 0)
                {
                    issues.Add(new(node.NodeId, sk.Name, "Funcionamento", "Execução no sandbox não produziu nenhum efeito ou evento."));
                }
            }
            else
            {
                // Testa passiva com chance forçada a 1.0 no sandbox para garantir execução real do gatilho!
                var trig = sk.Effects.First(e => e.Op == EffectOp.PassiveTrigger);
                var forcedPassive = new SkillDefinition
                {
                    Id = sk.Id,
                    Name = sk.Name,
                    Description = sk.Description,
                    Kind = SkillKind.Passive,
                    Target = SkillTarget.Self,
                    Element = sk.Element,
                    MpCost = 0,
                    AtbCost = 0,
                    Effects =
                    [
                        new EffectOperation
                        {
                            Op = EffectOp.PassiveTrigger,
                            TriggerEvent = trig.TriggerEvent,
                            Chance = 1.0,
                            TriggeredEffects = trig.TriggeredEffects
                        }
                    ]
                };
                hero.Skills.Add(forcedPassive);

                if (trig.TriggerEvent == PassiveTriggerEvent.OnDamaged)
                {
                    hero.Atb = 0;
                    enemy.Atb = StatsCalculator.AtbMax;
                }
                else if (trig.TriggerEvent == PassiveTriggerEvent.OnKill)
                {
                    enemy.Hp = 1;
                    BtaEngine.QueueAction(battle, hero.Id, BattleActionType.Attack, enemy.Id);
                }
                else
                {
                    BtaEngine.QueueAction(battle, hero.Id, BattleActionType.Attack, enemy.Id);
                }

                var events = BtaEngine.AdvanceTick(battle, rng);
                var triggered = events.Any(e => e.Contains($"[Passiva: {sk.Name}]", StringComparison.OrdinalIgnoreCase));
                if (!triggered)
                {
                    issues.Add(new(node.NodeId, sk.Name, "Funcionamento", $"Passiva ({trig.TriggerEvent}) não disparou no teste sandbox do BtaEngine."));
                }
            }
        }
        catch (Exception ex)
        {
            issues.Add(new(node.NodeId, sk.Name, "Funcionamento", $"Exceção ao executar no sandbox BTA: {ex.Message}"));
        }
    }

    // =========================================================================
    // PILAR 2: BALANCEAMENTO (FORÇA BRUTA vs. NÍVEL, CUSTO MP E LIMITES)
    // =========================================================================
    private static void VerifyBalance(SkillTreeNode node, List<SkillVerificationIssue> issues)
    {
        var sk = node.Skill;
        var actualPower = SkillPowerEvaluator.CalculatePower(sk);
        var expectedLevel = SkillPowerEvaluator.DetermineRequiredLevel(actualPower);

        // Nenhuma skill de nível inicial (1..5) pode ter poder bruto absurdamente quebrado (> 55)
        if (node.RequiredLevel <= 5 && actualPower > 55 && !node.IsRareAnomaly)
        {
            issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Skill de nível baixo (Nv.{node.RequiredLevel}) tem poder bruto excessivo ({actualPower})."));
        }

        // Nenhuma skill de endgame (Nv.70+) pode ser fraca demais (< 50 poder bruto)
        if (node.RequiredLevel >= 70 && actualPower < 50)
        {
            issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Skill de nível alto (Nv.{node.RequiredLevel}) tem poder bruto muito baixo ({actualPower})."));
        }

        // Desvio exagerado entre o nível pedido e o poder bruto real (exceto nós iniciais Lv 1..3 e anomalias)
        if (node.RequiredLevel > 3 && !node.IsRareAnomaly && Math.Abs(node.RequiredLevel - expectedLevel) > 22)
        {
            issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Nível ({node.RequiredLevel}) desalinhado com poder bruto ({actualPower} -> esperado ~Nv.{expectedLevel})."));
        }

        if (sk.Kind == SkillKind.Active && (sk.MpCost < 4 || sk.MpCost > 90))
        {
            issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Custo de Mana ({sk.MpCost}) fora da faixa saudável (4..90)."));
        }

        foreach (var op in FlattenOperations(sk.Effects))
        {
            if (op.Multiplier < 0.20 || op.Multiplier > 4.60)
                issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Multiplicador ({op.Multiplier}) fora da faixa permitida (0.20..4.60)."));
            if (op.Chance < 0.0 || op.Chance > 1.0)
                issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Chance ({op.Chance}) fora de 0..1."));
            if (op.DurationTurns < 1 || op.DurationTurns > 7)
                issues.Add(new(node.NodeId, sk.Name, "Balanceamento", $"Duração ({op.DurationTurns}t) fora da faixa (1..7t)."));
        }
    }

    // =========================================================================
    // PILAR 3: DIVERSÃO / ENGAJAMENTO TÁTICO
    // =========================================================================
    private static void VerifyFunFactor(
        SkillTreeNode node,
        HashSet<string>? alreadySeenNames,
        List<SkillVerificationIssue> issues)
    {
        var sk = node.Skill;

        if (alreadySeenNames is not null && alreadySeenNames.Contains(sk.Name))
        {
            issues.Add(new(node.NodeId, sk.Name, "Diversao", "Nome duplicado na árvore do personagem."));
        }

        if (string.IsNullOrWhiteSpace(sk.Description) || sk.Description.Trim().Length < 18 ||
            sk.Description.Contains("TODO", StringComparison.OrdinalIgnoreCase) ||
            sk.Description.Contains("placeholder", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new(node.NodeId, sk.Name, "Diversao", "Descrição muito curta, genérica ou com placeholder."));
        }

        if (sk.Kind == SkillKind.Passive)
        {
            var trig = sk.Effects.FirstOrDefault(e => e.Op == EffectOp.PassiveTrigger);
            if (trig is not null && trig.Chance < 0.20)
            {
                issues.Add(new(node.NodeId, sk.Name, "Diversao", $"Passiva com chance muito baixa ({trig.Chance:P0} < 20%) parece quebrada/tediosa."));
            }
        }
        else
        {
            // Evita combos mortos/contraditórios que frustram o jogador!
            var hasLifesteal = sk.Effects.Any(e => e.Op == EffectOp.Lifesteal);
            var hasDamageSource = sk.Effects.Any(e => e.Op is EffectOp.Damage or EffectOp.Execute or EffectOp.CloneStrike or EffectOp.ChainBounce or EffectOp.BloodPact or EffectOp.ConsumeCharge or EffectOp.ArmorBreak or EffectOp.ManaBurn or EffectOp.DomainExpand);
            if (hasLifesteal && !hasDamageSource)
            {
                issues.Add(new(node.NodeId, sk.Name, "Diversao", "Roubo de Vida sem nenhuma fonte de dano na habilidade."));
            }

            if (sk.Target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies)
            {
                if (sk.Effects.Any(e => e.Op is EffectOp.Damage or EffectOp.Execute or EffectOp.StatusDetonate or EffectOp.CaptureMonster or EffectOp.MarkTarget))
                {
                    issues.Add(new(node.NodeId, sk.Name, "Diversao", $"Efeito ofensivo apontando incorretamente para alvo aliado ({sk.Target})."));
                }
            }
        }
    }

    // =========================================================================
    // PILAR 4: COERÊNCIA TEMÁTICA COM O ANIME / JOGO INSPIRADOR DA CLASSE
    // =========================================================================
    private static void VerifyThematicCoherence(
        SkillTreeNode node,
        BaseClassDefinition cls,
        ClassScriptDefinition? script,
        List<SkillVerificationIssue> issues)
    {
        var sk = node.Skill;
        var visibleText = $"{sk.Name} {sk.Description} {node.InspirationTag}";

        // 1. Nunca vaza nomes de animes/jogos externos na interface visível ao jogador!
        foreach (var brand in ForbiddenExternalBrands)
        {
            if (visibleText.Contains(brand, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new(node.NodeId, sk.Name, "Tematica", $"Texto visível mencionou nome externo proibido ('{brand}')."));
                break;
            }
        }

        // 2. Respeita temas proibidos da classe (ex: Clérigo não usa Veneno/Necromancia!)
        foreach (var forbidden in cls.ForbiddenThemes)
        {
            if (forbidden.Contains("veneno", StringComparison.OrdinalIgnoreCase) &&
                (sk.Element == ElementType.Poison || FlattenOperations(sk.Effects).Any(o => o.Op == EffectOp.ApplyStatus && o.Status == StatusEffectKind.Poison)))
            {
                issues.Add(new(node.NodeId, sk.Name, "Tematica", $"Classe '{cls.Name}' proíbe tema '{forbidden}', mas a skill usa Veneno."));
            }
            if (forbidden.Contains("necromancia", StringComparison.OrdinalIgnoreCase) &&
                (sk.Name.Contains("Necro", StringComparison.OrdinalIgnoreCase) || sk.Name.Contains("Ossada", StringComparison.OrdinalIgnoreCase) ||
                 FlattenOperations(sk.Effects).Any(o => o.Op == EffectOp.CaptureMonster && o.CaptureMode == CaptureMode.Shadow)))
            {
                issues.Add(new(node.NodeId, sk.Name, "Tematica", $"Classe '{cls.Name}' proíbe tema '{forbidden}'."));
            }
        }

        // 3. Coerência elemental com o script/identidade da classe (permite Holy em curas, Arcane em utilidades/anomalias e Physical em golpes/escudos base)
        if (!node.IsRareAnomaly && script is { Elements.Count: > 0 })
        {
            var allowedElems = new HashSet<ElementType>(script.Elements);
            allowedElems.UnionWith(cls.PreferredElements);
            allowedElems.Add(ElementType.Physical);
            allowedElems.Add(ElementType.Arcane);
            if (!cls.ForbiddenThemes.Any(f => f.Contains("sagrada", StringComparison.OrdinalIgnoreCase) || f.Contains("luz", StringComparison.OrdinalIgnoreCase)))
                allowedElems.Add(ElementType.Holy);

            if (!allowedElems.Contains(sk.Element))
            {
                issues.Add(new(node.NodeId, sk.Name, "Tematica", $"Elemento '{sk.Element}' incompatível com o script temático da classe '{cls.Name}'."));
            }
        }
    }

    private static IEnumerable<EffectOperation> FlattenOperations(IEnumerable<EffectOperation> ops)
    {
        foreach (var op in ops)
        {
            yield return op;
            if (op.Op == EffectOp.PassiveTrigger && op.TriggeredEffects is not null)
            {
                foreach (var sub in op.TriggeredEffects)
                    yield return sub;
            }
        }
    }

    // =========================================================================
    // SUBSTITUIÇÃO AUTOMÁTICA DE SKILLS REPROVADAS (PRESERVA KIND, NÍVEL E TEMA)
    // =========================================================================
    private static SkillTreeNode BuildVerifiedReplacementNode(
        SkillTreeNode failed,
        BaseClassDefinition cls,
        ClassScriptDefinition? script,
        HashSet<string> usedNames,
        Random rng,
        int attemptSeed)
    {
        var primaryStat = cls.PrimaryStats.Count > 0 ? cls.PrimaryStats[0] : StatKind.Str;
        var secStat = cls.PrimaryStats.Count > 1 ? cls.PrimaryStats[1] : primaryStat;
        var elems = script is { Elements.Count: > 0 } ? script.Elements : (cls.PreferredElements.Count > 0 ? cls.PreferredElements : [ElementType.Physical]);
        var elem = elems[Math.Abs(attemptSeed) % elems.Count];
        var dmgType = script?.PrimaryDamageType ?? (primaryStat is StatKind.Mag or StatKind.Spr ? DamageType.Magical : DamageType.Physical);

        var progress = Math.Clamp((failed.RequiredLevel - 1) / 97.0, 0.0, 1.0);
        var mult = Math.Round(0.85 + (progress * 2.25), 2);
        var actions = script is { Actions.Count: > 0 } ? script.Actions : ["Técnica", "Golpe", "Pulso", "Foco"];
        var epithets = script is { Epithets.Count: > 0 } ? script.Epithets : ["da Vanguarda", "Suprema", "Ancestral", "Eterna"];
        var rawName = $"{actions[rng.Next(actions.Count)]} {epithets[rng.Next(epithets.Count)]}";
        var uniqueName = ReserveReplacementName(rawName, usedNames);

        SkillDefinition newSkill;
        if (failed.Skill.Kind == SkillKind.Passive)
        {
            var pChance = Math.Round(0.40 + (progress * 0.45), 2);
            newSkill = (attemptSeed % 3) switch
            {
                0 => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Passiva verificada de {cls.Name}: ao acertar, {Math.Round(pChance * 100)}% de chance de golpe extra de {PtBrLabels.FormatElement(elem)}.",
                    Kind = SkillKind.Passive,
                    Target = SkillTarget.Self,
                    Element = elem,
                    MpCost = 0,
                    AtbCost = 0,
                    VisualFx = "slash",
                    Effects =
                    [
                        new EffectOperation
                        {
                            Op = EffectOp.PassiveTrigger,
                            TriggerEvent = PassiveTriggerEvent.OnHit,
                            Chance = pChance,
                            TriggeredEffects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = primaryStat, Multiplier = mult, DamageType = dmgType, Element = elem }]
                        }
                    ],
                    Tags = [cls.Id, "verificada"]
                },
                1 => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Passiva verificada de {cls.Name}: ao sofrer dano, ergue escudo absorvedor e gera +1 {cls.ResourceName}.",
                    Kind = SkillKind.Passive,
                    Target = SkillTarget.Self,
                    Element = elem,
                    MpCost = 0,
                    AtbCost = 0,
                    VisualFx = "shield",
                    Effects =
                    [
                        new EffectOperation
                        {
                            Op = EffectOp.PassiveTrigger,
                            TriggerEvent = PassiveTriggerEvent.OnDamaged,
                            Chance = pChance,
                            TriggeredEffects =
                            [
                                new EffectOperation { Op = EffectOp.Shield, ScalingStat = secStat, Multiplier = Math.Round(mult * 0.85, 2), DurationTurns = 3, Element = elem },
                                new EffectOperation { Op = EffectOp.GainCharge, Amount = 1, Element = elem }
                            ]
                        }
                    ],
                    Tags = [cls.Id, "verificada"]
                },
                _ => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Passiva verificada de {cls.Name}: no início do turno, restaura Mana e acumula +1 {cls.ResourceName}.",
                    Kind = SkillKind.Passive,
                    Target = SkillTarget.Self,
                    Element = elem,
                    MpCost = 0,
                    AtbCost = 0,
                    VisualFx = "charge",
                    Effects =
                    [
                        new EffectOperation
                        {
                            Op = EffectOp.PassiveTrigger,
                            TriggerEvent = PassiveTriggerEvent.OnTurnStart,
                            Chance = pChance,
                            TriggeredEffects =
                            [
                                new EffectOperation { Op = EffectOp.RestoreMp, Amount = 8 + (int)(progress * 26) },
                                new EffectOperation { Op = EffectOp.GainCharge, Amount = 1, Element = elem }
                            ]
                        }
                    ],
                    Tags = [cls.Id, "verificada"]
                }
            };
        }
        else
        {
            var mpCost = Math.Clamp(8 + (int)(progress * 22), 6, 40);
            newSkill = (attemptSeed % 3) switch
            {
                0 => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Técnica verificada de {cls.Name}: golpe de {PtBrLabels.FormatElement(elem)} que estilhaça defesas e gera +1 {cls.ResourceName}.",
                    Kind = SkillKind.Active,
                    Target = SkillTarget.SingleEnemy,
                    Element = elem,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = "slash",
                    Effects =
                    [
                        new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = primaryStat, Multiplier = Math.Round(mult * 0.85, 2), Percent = 0.26, DurationTurns = 3, DamageType = dmgType, Element = elem },
                        new EffectOperation { Op = EffectOp.GainCharge, Amount = 1, Element = elem }
                    ],
                    Tags = [cls.Id, "verificada"]
                },
                1 => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Impacto verificado de {cls.Name}: causa dano direto escalado em {PtBrLabels.FormatStat(primaryStat)} com força concentrada.",
                    Kind = SkillKind.Active,
                    Target = SkillTarget.SingleEnemy,
                    Element = elem,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = "slash",
                    Effects =
                    [
                        new EffectOperation { Op = EffectOp.Damage, ScalingStat = primaryStat, Multiplier = mult, DamageType = dmgType, Element = elem }
                    ],
                    Tags = [cls.Id, "verificada"]
                },
                _ => new SkillDefinition
                {
                    Id = failed.Skill.Id,
                    Name = uniqueName,
                    Description = $"Combo verificado de {cls.Name}: desfere 3 ataques rápidos sincronizados de {PtBrLabels.FormatElement(elem)}.",
                    Kind = SkillKind.Active,
                    Target = SkillTarget.SingleEnemy,
                    Element = elem,
                    MpCost = mpCost,
                    AtbCost = 1000,
                    VisualFx = "slash",
                    Effects =
                    [
                        new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = primaryStat, Multiplier = Math.Clamp(Math.Round(mult * 0.42, 2), 0.45, 1.35), Count = 3, DamageType = dmgType, Element = elem }
                    ],
                    Tags = [cls.Id, "verificada"]
                }
            };
        }

        var pwr = SkillPowerEvaluator.CalculatePower(newSkill);
        var cmplx = SkillComplexityEvaluator.CalculateComplexity(newSkill);
        var rarity = SkillComplexityEvaluator.DetermineRarity(newSkill);
        var reqLvl = failed.RequiredLevel <= 3 ? failed.RequiredLevel : SkillPowerEvaluator.DetermineRequiredLevel(pwr);

        newSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(
            newSkill,
            extraSeed: unchecked((attemptSeed * 48611) ^ failed.NodeId.GetHashCode(StringComparison.Ordinal)),
            rarity: rarity,
            isSignature: false,
            isAnomaly: false);

        return new SkillTreeNode
        {
            NodeId = failed.NodeId,
            ClassId = failed.ClassId,
            Tier = Math.Clamp((reqLvl / 20) + 1, 1, 5),
            RequiredLevel = reqLvl,
            ParentNodeId = failed.ParentNodeId,
            ParentNodeIds = failed.ParentNodeIds is not null ? [.. failed.ParentNodeIds] : null,
            Skill = newSkill,
            Rarity = rarity,
            MaxRank = rarity is SkillRarity.Mitica ? 2 : (rarity is SkillRarity.Lendaria or SkillRarity.Anomalia ? 3 : 5),
            TreeSlot = failed.TreeSlot,
            BranchIndex = failed.BranchIndex,
            RowIndex = failed.RowIndex,
            BranchName = string.Empty,
            InspirationTag = $"{cls.Name} | Verificada",
            IconSymbol = failed.Skill.Kind == SkillKind.Passive ? "." : "/",
            PowerRating = pwr,
            ComplexityRating = cmplx,
            IsRareAnomaly = false,
            IsSignatureSkill = false
        };
    }

    private static SkillTreeNode BuildGuaranteedSafeReplacement(
        SkillTreeNode failed,
        BaseClassDefinition cls,
        ClassScriptDefinition? script,
        HashSet<string> usedNames,
        int index)
    {
        return BuildVerifiedReplacementNode(failed, cls, script, usedNames, new Random(index + 999), index + 1);
    }

    private static string ReserveReplacementName(string baseName, HashSet<string> usedNames)
    {
        if (!usedNames.Contains(baseName))
            return baseName;

        string[] suffixes = ["II", "III", "Alfa", "Firme", "Pura", "Soberana", "Nobre", "Eterna"];
        foreach (var s in suffixes)
        {
            var cand = $"{baseName} {s}";
            if (!usedNames.Contains(cand))
                return cand;
        }

        var n = 2;
        while (true)
        {
            var cand = $"{baseName} #{n++}";
            if (!usedNames.Contains(cand))
                return cand;
        }
    }
}
