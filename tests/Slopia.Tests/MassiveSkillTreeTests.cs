using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class MassiveSkillTreeTests
{
    [Fact]
    public void MassiveSkillTree_Generates200BranchedPowerOrderedOriginalNodesWithoutExternalNames()
    {
        var catalog = ClassCatalog.LoadDefault();
        var guerreiro = catalog.GetRequired("guerreiro");
        var mago = catalog.GetRequired("mago");
        var cronomante = catalog.GetRequired("cronomante");

        var forbiddenExternalNames = new[]
        {
            "Jujutsu", "JJK", "Overlord", "Nazarick", "Naruto", "Rasengan", "Susanoo",
            "Pokemon", "Pikachu", "Tensei Slime", "Rimuru", "Beelzebuth", "Azathoth",
            "Path of Exile", "PoE", "Tibia", "Exori", "Utamo", "Hero Siege", "Headhunter"
        };

        foreach (var (birth, spec) in new[] { (guerreiro, mago), (cronomante, cronomante) })
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(birth, spec, treeSeed: 2026);

            Assert.Equal(200, tree.Count);
            Assert.Equal(200, tree.Select(n => n.NodeId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 0));
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 1));

            // Garante ZERO nomes de animes ou jogos externos na árvore!
            var allText = string.Join(" | ", tree.Select(n => $"{n.BranchName} {n.InspirationTag} {n.Skill.Name} {n.Skill.Description}"));
            foreach (var forbidden in forbiddenExternalNames)
            {
                Assert.DoesNotContain(forbidden, allText, StringComparison.OrdinalIgnoreCase);
            }

            // Verifica variedade completa: Cura, Invocação, Transformação, Roubo de Técnica, Execução, Buffs e Debuffs
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.Heal));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.Summon));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.Transform));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.StealSkill));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.Execute));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.Shield));
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.ApplyStatus && e.Status == StatusEffectKind.Poison));

            // Verifica topologia verdadeiramente ramificada (múltiplos pais + conexões cruzadas entre colunas)
            var nodesById = tree.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
            Assert.True(tree.Count(n => n.GetEffectiveParentIds().Count() >= 2) >= 40, "A árvore deve conter bifurcações e convergências multi-pais.");
            Assert.Contains(tree, n => n.GetEffectiveParentIds().Any(pid => nodesById.TryGetValue(pid, out var p) && p.BranchIndex != n.BranchIndex));

            // Verifica ordenação estrita por força (PowerRating crescente da linha 0 até a 19 em nós normais)
            for (var slot = 0; slot <= 1; slot++)
            {
                for (var branch = 0; branch < 5; branch++)
                {
                    var normalBranchNodes = tree
                        .Where(n => n.TreeSlot == slot && n.BranchIndex == branch && !n.IsRareAnomaly)
                        .OrderBy(n => n.RowIndex)
                        .ToList();

                    for (var i = 1; i < normalBranchNodes.Count; i++)
                    {
                        Assert.True(
                            normalBranchNodes[i].PowerRating > normalBranchNodes[i - 1].PowerRating,
                            $"Poder deve crescer da linha {normalBranchNodes[i - 1].RowIndex} para {normalBranchNodes[i].RowIndex}.");
                    }
                }
            }
        }
    }

    [Fact]
    public void MassiveSkillTree_RareAnomaliesAppearWithSmallProbabilityAcrossSeeds()
    {
        var catalog = ClassCatalog.LoadDefault();
        var guerreiro = catalog.GetRequired("guerreiro");
        var mago = catalog.GetRequired("mago");

        var totalAnomalies = 0;
        const int sampleCharacters = 25;
        for (var seed = 1; seed <= sampleCharacters; seed++)
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(guerreiro, mago, treeSeed: seed * 7919);
            var anomalies = tree.Where(n => n.IsRareAnomaly).ToList();
            Assert.True(anomalies.Count <= 4, "Anomalias raras devem ser escassas por personagem.");
            totalAnomalies += anomalies.Count;
        }

        // Em 25 personagens × 200 nós = 5000 nós (~2,5% nas linhas 6..18), deve haver anomalias mas bem raras (< 5%)
        Assert.True(totalAnomalies > 0, "Pelo menos alguns personagens na amostra devem despertar uma Anomalia Rara.");
        Assert.True(totalAnomalies < sampleCharacters * 4, "Anomalias não podem inundar a árvore.");
    }

    [Fact]
    public void SkillTree_BranchedMultiParentUnlockAndMultiRankPersistInSqlite()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-tree200-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "tree200.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);

            var (player, init) = sim.ConnectPlayer("ExploradorTeste", specializedClassId: "mago");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal(200, sheet.AvailableTreeNodes.Count);

            // Raiz Central da Árvore 1 (Branch 2, Row 0) ramifica horizontalmente para Branch 3, Row 0 (Invocação)
            var centerRoot = sheet.AvailableTreeNodes.First(n => n.TreeSlot == 1 && n.BranchIndex == 2 && n.RowIndex == 0);
            var summonBranchRoot = sheet.AvailableTreeNodes.First(n => n.TreeSlot == 1 && n.BranchIndex == 3 && n.RowIndex == 0);
            Assert.Contains(centerRoot.NodeId, summonBranchRoot.GetEffectiveParentIds());

            // Escala determinística estritamente crescente por Nível de evolução
            var r1 = SkillRankScaler.ScaleForRank(centerRoot.Skill, 1);
            var r5 = SkillRankScaler.ScaleForRank(centerRoot.Skill, 5);
            Assert.True(r5.Effects[0].Multiplier > r1.Effects[0].Multiplier);

            player.Record.Level = 15;
            player.Record.UnspentSkillPoints = 8;

            // Desbloqueia a Raiz Central e evolui até o nível 5
            for (var targetRank = 1; targetRank <= 5; targetRank++)
            {
                sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(centerRoot.NodeId));
                sim.StepTick();
                Assert.Equal(targetRank, player.Record.SkillNodeRanks[centerRoot.NodeId]);
            }

            // Agora pode ramificar lateralmente para o Caminho 3 (Invocação & Forma) usando a conexão da Raiz Central!
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(summonBranchRoot.NodeId));
            sim.StepTick();
            Assert.Equal(1, player.Record.SkillNodeRanks[summonBranchRoot.NodeId]);

            // Tentar evoluir além do máximo (5 -> 6) retorna ErrorMessage e NÃO gasta ponto
            var ptsBefore = player.Record.UnspentSkillPoints;
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(centerRoot.NodeId));
            var outgoing = sim.StepTick();
            Assert.Contains(outgoing, o => o.PlayerId == player.Record.Id && o.Message is ErrorMessage);
            Assert.Equal(ptsBefore, player.Record.UnspentSkillPoints);

            // Verifica persistência no SQLite WAL
            sim.DisconnectPlayer(player.Record.Id);
            var reloaded = db.LoadOrCreatePlayer("ExploradorTeste", sim.Map.TownSpawn, classes, "mago", new Random(7));
            Assert.Equal(5, reloaded.SkillNodeRanks[centerRoot.NodeId]);
            Assert.Equal(1, reloaded.SkillNodeRanks[summonBranchRoot.NodeId]);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore cleanup */ }
            }
        }
    }

    [Fact]
    public void BtaEngine_SupportsSummonTransformStealSkillAndPerSkillVisualEvents()
    {
        var battle = new BattleState { BattleId = "vfx_summon_transform_test" };
        var heroStats = new PrimaryStats(14, 14, 18, 14, 14, 10);
        var heroDerived = StatsCalculator.CalculateDerived(15, heroStats);

        var summonSkill = new SkillDefinition
        {
            Id = "sk_invocar_lobo",
            Name = "Chamar Familiar",
            Description = "Invoca um Lobo Espiritual aliado.",
            Kind = SkillKind.Active,
            Target = SkillTarget.Self,
            Element = ElementType.Arcane,
            MpCost = 10,
            VisualFx = "summon",
            Effects = [new EffectOperation { Op = EffectOp.Summon, SummonName = "Lobo Espiritual", ScalingStat = StatKind.Mag, Multiplier = 1.0, DurationTurns = 3, Element = ElementType.Arcane }]
        };

        var transformSkill = new SkillDefinition
        {
            Id = "sk_forma_draconica",
            Name = "Aspecto Draconico",
            Description = "Assume a Forma Draconica (+45% poder).",
            Kind = SkillKind.Active,
            Target = SkillTarget.Self,
            Element = ElementType.Fire,
            MpCost = 12,
            VisualFx = "transform",
            Effects = [new EffectOperation { Op = EffectOp.Transform, TransformName = "Forma Draconica", Percent = 0.45, DurationTurns = 4, Element = ElementType.Fire }]
        };

        var stealSkill = new SkillDefinition
        {
            Id = "sk_devorar_teste",
            Name = "Devorar Essencia",
            Description = "Rouba uma tecnica ativa do inimigo.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Shadow,
            MpCost = 10,
            VisualFx = "devour",
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.1, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new EffectOperation { Op = EffectOp.StealSkill, Chance = 1.0 }
            ]
        };

        var hero = new CombatantState
        {
            Id = "hero_1",
            Name = "Arcanista",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 15,
            Stats = heroStats,
            Derived = heroDerived,
            Hp = heroDerived.MaxHp,
            MaxHp = heroDerived.MaxHp,
            Mp = heroDerived.MaxMp,
            MaxMp = heroDerived.MaxMp,
            Atb = StatsCalculator.AtbMax
        };
        hero.Skills.AddRange([summonSkill, transformSkill, stealSkill]);

        var bossStats = new PrimaryStats(14, 18, 16, 12, 10, 8);
        var bossDerived = StatsCalculator.CalculateDerived(15, bossStats);
        var bossSignatureSkill = new SkillDefinition
        {
            Id = "boss_sopro_magma",
            Name = "Sopro de Magma Ancestral",
            Description = "Incendeia o alvo com fogo ancestral.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Fire,
            MpCost = 8,
            VisualFx = "meteor",
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.8, DamageType = DamageType.Magical, Element = ElementType.Fire }]
        };

        var boss = new CombatantState
        {
            Id = "boss_ifrit",
            Name = "Ifrit",
            IsPlayer = false,
            Side = CombatantSide.Enemies,
            Level = 15,
            Stats = bossStats,
            Derived = bossDerived,
            Hp = 900,
            MaxHp = 900,
            Mp = 120,
            MaxMp = 120,
            Atb = 0
        };
        boss.Skills.Add(bossSignatureSkill);

        battle.Combatants.AddRange([hero, boss]);
        var rng = new Random(123);

        // 1. Invocação cria aliado real na arena e emite evento visual "summon"
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, summonSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        var summon = battle.Combatants.FirstOrDefault(c => c.IsSummon && c.OwnerId == hero.Id);
        Assert.NotNull(summon);
        Assert.Equal("Lobo Espiritual", summon!.Name);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "summon");

        // 2. Transformação ativa ActiveFormName + bônus de poder + evento visual "transform"
        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, transformSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal("Forma Draconica", hero.ActiveFormName);
        Assert.True(hero.TransformDamageBonus >= 0.44);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "transform");

        // 3. Devorador rouba a técnica do monstro com evento visual "devour" e permite conjurá-la!
        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, stealSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        var stolen = hero.Skills.FirstOrDefault(s => s.Name.Contains("Sopro de Magma Ancestral", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(stolen);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "devour" && ev.Label.Contains("ROUBOU", StringComparison.OrdinalIgnoreCase));

        var hpBefore = boss.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, stolen!.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(boss.Hp < hpBefore);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "meteor");
    }

    [Fact]
    public void PtBrLabels_TranslatesAllTriggersStatusesTargetsAndElementsToPortuguese()
    {
        Assert.Equal("Ao Abater", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnKill));
        Assert.Equal("Ao Acertar", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnHit));
        Assert.Equal("Ao Crítico", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnCrit));
        Assert.Equal("Ao Sofrer Dano", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnDamaged));
        Assert.Equal("Início do Turno", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnTurnStart));

        Assert.Equal("Aceleração", PtBrLabels.FormatStatus(StatusEffectKind.Haste));
        Assert.Equal("Paralisia Temporal", PtBrLabels.FormatStatus(StatusEffectKind.Stop));
        Assert.Equal("Todos Inimigos", PtBrLabels.FormatTarget(SkillTarget.AllEnemies));
        Assert.Equal("Fogo", PtBrLabels.FormatElement(ElementType.Fire));
        Assert.Equal("Sombra", PtBrLabels.FormatElement(ElementType.Shadow));
        Assert.Equal("FOR", PtBrLabels.FormatStat(StatKind.Str));
    }

    [Fact]
    public void PowerBudgetValidator_AcceptsStealSkillSummonAndTransformWithinBudget()
    {
        var skill = new SkillDefinition
        {
            Id = "ai_devorador_test",
            Name = "Vortice Devorador",
            Description = "Absorve tecnica inimiga e causa dano sombrio.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Shadow,
            MpCost = 18,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.5, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new EffectOperation { Op = EffectOp.StealSkill, Chance = 0.60 }
            ]
        };

        var result = PowerBudgetValidator.ValidateAndNormalize(skill, level: 45, tierOrRarityMultiplier: 1.25);
        Assert.Contains(result.Skill.Effects, e => e.Op == EffectOp.StealSkill);
        Assert.True(result.FinalScore <= PowerBudgetValidator.MaxBudgetForLevel(45, 1.25) + 0.01);
    }
}
