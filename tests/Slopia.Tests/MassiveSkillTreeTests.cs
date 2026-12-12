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
    public void MassiveSkillTree_GeneratesExact200UniqueNodesAcross5BranchesForBothHybridAndPureblood()
    {
        var catalog = ClassCatalog.LoadDefault();
        var guerreiro = catalog.GetRequired("guerreiro");
        var mago = catalog.GetRequired("mago");
        var cronomante = catalog.GetRequired("cronomante");

        foreach (var (birth, spec) in new[] { (guerreiro, mago), (cronomante, cronomante) })
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(birth, spec);

            Assert.Equal(200, tree.Count);
            Assert.Equal(200, tree.Select(n => n.NodeId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 0));
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 1));

            for (var slot = 0; slot <= 1; slot++)
            {
                for (var branch = 0; branch < 5; branch++)
                {
                    var branchNodes = tree.Where(n => n.TreeSlot == slot && n.BranchIndex == branch).ToList();
                    Assert.Equal(20, branchNodes.Count);
                    Assert.Equal(Enumerable.Range(0, 20), branchNodes.Select(n => n.RowIndex).OrderBy(r => r));
                    Assert.Equal(1, branchNodes.Single(n => n.RowIndex == 19).MaxRank);
                }
            }

            // Verifica todas as inspirações de animes e jogos pedidas pelo usuário
            var tags = string.Join(" | ", tree.Select(n => $"{n.InspirationTag} {n.BranchName} {n.Skill.Name} {n.Skill.Description}"));
            Assert.Contains("Jujutsu Kaisen", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Overlord", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Tibia", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Naruto", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Pokemon", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Tensei Slime", tags, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Path of Exile", tags, StringComparison.OrdinalIgnoreCase);

            // Verifica presença real da mecânica de roubar habilidade de monstros (Predador Slime)
            Assert.Contains(tree, n => n.Skill.Effects.Any(e => e.Op == EffectOp.StealSkill));
        }
    }

    [Fact]
    public void SkillTree_MultiRankUpgradeScalesSkillPowerAndPersistsInSqlite()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-tree200-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "tree200.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);

            var (player, init) = sim.ConnectPlayer("RimuruTeste", specializedClassId: "mago");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal(200, sheet.AvailableTreeNodes.Count);

            // Escolhe um nó raiz de Rank 5 (Branch 3 Predador Slime Row 0 da árvore 1)
            var slimeRoot = sheet.AvailableTreeNodes.First(n => n.TreeSlot == 1 && n.BranchIndex == 3 && n.RowIndex == 0);
            Assert.Equal(5, slimeRoot.MaxRank);

            // Escala determinística estritamente crescente por Rank
            var r1 = SkillRankScaler.ScaleForRank(slimeRoot.Skill, 1);
            var r5 = SkillRankScaler.ScaleForRank(slimeRoot.Skill, 5);
            Assert.True(r5.Effects[0].Multiplier > r1.Effects[0].Multiplier);
            var baseStealChance = slimeRoot.Skill.Effects.First(x => x.Op == EffectOp.StealSkill).Chance;
            Assert.Contains(r5.Effects, e => e.Op == EffectOp.StealSkill && e.Chance > baseStealChance);

            // Dá pontos para upar até o Rank 5 + 1 tentativa excedente
            player.Record.Level = 15;
            player.Record.UnspentSkillPoints = 7;

            for (var targetRank = 1; targetRank <= 5; targetRank++)
            {
                sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(slimeRoot.NodeId));
                sim.StepTick();
                Assert.Equal(targetRank, player.Record.SkillNodeRanks[slimeRoot.NodeId]);
            }

            Assert.Equal(2, player.Record.UnspentSkillPoints);

            // Tentar melhorar além do MaxRank (5 -> 6) deve retornar ErrorMessage e NÃO gastar ponto
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(slimeRoot.NodeId));
            var outgoing = sim.StepTick();
            Assert.Contains(outgoing, o => o.PlayerId == player.Record.Id && o.Message is ErrorMessage);
            Assert.Equal(5, player.Record.SkillNodeRanks[slimeRoot.NodeId]);
            Assert.Equal(2, player.Record.UnspentSkillPoints);

            // Verifica persistência de SkillNodeRanks no SQLite WAL
            sim.DisconnectPlayer(player.Record.Id);
            var reloaded = db.LoadOrCreatePlayer("RimuruTeste", sim.Map.TownSpawn, classes, "mago", new Random(7));
            Assert.Equal(5, reloaded.SkillNodeRanks[slimeRoot.NodeId]);
            Assert.Contains(slimeRoot.NodeId, reloaded.UnlockedNodeIds);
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
    public void BtaEngine_SlimePredatorStealSkillCopiesEnemyActiveSkillIntoPlayerSkills()
    {
        var battle = new BattleState { BattleId = "slime_steal_test" };
        var heroStats = new PrimaryStats(12, 12, 18, 12, 14, 10);
        var heroDerived = StatsCalculator.CalculateDerived(10, heroStats);

        var predatorSkill = new SkillDefinition
        {
            Id = "slime_predador_teste",
            Name = "Predador: Devorar Skill",
            Description = "Causa dano e rouba uma habilidade ativa do alvo.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Arcane,
            MpCost = 10,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.1, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new EffectOperation { Op = EffectOp.StealSkill, Chance = 1.0 }
            ]
        };

        var hero = new CombatantState
        {
            Id = "hero_rimuru",
            Name = "Rimuru",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 10,
            Stats = heroStats,
            Derived = heroDerived,
            Hp = heroDerived.MaxHp,
            MaxHp = heroDerived.MaxHp,
            Mp = heroDerived.MaxMp,
            MaxMp = heroDerived.MaxMp,
            Atb = StatsCalculator.AtbMax
        };
        hero.Skills.Add(predatorSkill);

        var bossStats = new PrimaryStats(14, 18, 16, 12, 10, 8);
        var bossDerived = StatsCalculator.CalculateDerived(10, bossStats);
        var bossSignatureSkill = new SkillDefinition
        {
            Id = "boss_sopro_magma",
            Name = "Sopro de Magma Ancestral",
            Description = "Incendeia o alvo com fogo ancestral.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Fire,
            MpCost = 8,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.8, DamageType = DamageType.Magical, Element = ElementType.Fire }
            ]
        };

        var boss = new CombatantState
        {
            Id = "boss_ifrit",
            Name = "Ifrit",
            IsPlayer = false,
            Side = CombatantSide.Enemies,
            Level = 10,
            Stats = bossStats,
            Derived = bossDerived,
            Hp = 600,
            MaxHp = 600,
            Mp = 120,
            MaxMp = 120,
            Atb = 0
        };
        boss.Skills.Add(bossSignatureSkill);

        battle.Combatants.Add(hero);
        battle.Combatants.Add(boss);

        var rng = new Random(123);
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, predatorSkill.Id));
        var logs = BtaEngine.AdvanceTick(battle, rng);

        // Jogador deve ter absorvido a habilidade ativa do monstro!
        var stolen = hero.Skills.FirstOrDefault(s => s.Name.Contains("Sopro de Magma Ancestral", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(stolen);
        Assert.StartsWith("[Roubada]", stolen!.Name);
        Assert.Contains(logs, l => l.Contains("PREDADOR SLIME", StringComparison.OrdinalIgnoreCase));
        var snap = battle.ToSnapshot();
        Assert.NotNull(snap.RecentVisualEvents);
        Assert.Contains(snap.RecentVisualEvents!, ev => ev.Label.Contains("ROUBOU", StringComparison.OrdinalIgnoreCase));

        // Jogador consegue conjurar imediatamente a habilidade roubada no próximo turno!
        var hpBeforeStolenCast = boss.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, stolen.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(boss.Hp < hpBeforeStolenCast, "A habilidade roubada deve causar dano real quando conjurada.");
    }

    [Fact]
    public void PowerBudgetValidator_AcceptsStealSkillWithinBudget()
    {
        var skill = new SkillDefinition
        {
            Id = "ai_beelzebuth_test",
            Name = "Gula de Beelzebuth",
            Description = "Absorve técnica inimiga e causa dano sombrio.",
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
