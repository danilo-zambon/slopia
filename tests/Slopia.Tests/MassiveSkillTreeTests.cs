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
    public void MassiveSkillTree_Generates200NodePoEWeb10x10WithRaritiesNoHeadersAndCoherentClasses()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);

        var treinador = catalog.GetRequired("treinador_bestas");
        var feiticeiro = catalog.GetRequired("feiticeiro");
        var monge = catalog.GetRequired("monge");
        var cronomante = catalog.GetRequired("cronomante");

        var forbiddenExternalNames = new[]
        {
            "Jujutsu", "JJK", "Overlord", "Nazarick", "Naruto", "Rasengan", "Susanoo",
            "Pokemon", "Pikachu", "Tensei Slime", "Rimuru", "Beelzebuth", "Azathoth",
            "Path of Exile", "PoE", "Tibia", "Exori", "Utamo", "Hero Siege", "Hunter x Hunter", "Black Clover"
        };

        foreach (var (birth, spec) in new[] { (treinador, feiticeiro), (monge, cronomante), (cronomante, cronomante) })
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(birth, spec, treeSeed: 2026);

            Assert.Equal(200, tree.Count);
            Assert.Equal(200, tree.Select(n => n.NodeId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 0));
            Assert.Equal(100, tree.Count(n => n.TreeSlot == 1));

            // Sem títulos de colunas fixos ("Luz & Cura", "Domínio...", etc.) e zero nomes de animes/jogos!
            Assert.All(tree, n => Assert.True(string.IsNullOrEmpty(n.BranchName)));
            var allText = string.Join(" | ", tree.Select(n => $"{n.InspirationTag} {n.Skill.Name} {n.Skill.Description}"));
            foreach (var forbidden in forbiddenExternalNames)
            {
                Assert.DoesNotContain(forbidden, allText, StringComparison.OrdinalIgnoreCase);
            }

            // Verifica grade 10×10 horizontal + vertical (PoE) com origem no centro (4,4)
            for (var slot = 0; slot <= 1; slot++)
            {
                var slotNodes = tree.Where(n => n.TreeSlot == slot).ToList();
                Assert.Equal(10, slotNodes.Select(n => n.BranchIndex).Distinct().Count());
                Assert.Equal(10, slotNodes.Select(n => n.RowIndex).Distinct().Count());
                var origin = slotNodes.Single(n => n.BranchIndex == MassiveSkillTreeBuilder.OriginCol && n.RowIndex == MassiveSkillTreeBuilder.OriginRow);
                Assert.Empty(origin.GetEffectiveParentIds());
            }

            // Verifica sistema de raridade (Comum..Épica presentes; Lendária/Mítica/Anomalia são verdadeiramente raras!)
            Assert.Contains(tree, n => n.Rarity == SkillRarity.Comum);
            Assert.Contains(tree, n => n.Rarity == SkillRarity.Incomum);
            Assert.Contains(tree, n => n.Rarity == SkillRarity.Rara);
            Assert.Contains(tree, n => n.Rarity == SkillRarity.Epica);
            Assert.True(tree.Count(n => n.Rarity >= SkillRarity.Lendaria) <= 10, "Habilidades Lendárias+ devem ser raras!");

            // Verifica habilidades modestas/fracas ("Comum") no miolo e poder crescendo do centro para as bordas
            var avgCenterPower = tree.Where(n => MassiveSkillTreeBuilder.RingDistance(n.BranchIndex, n.RowIndex) <= 1).Average(n => n.PowerRating);
            var avgRimPower = tree.Where(n => MassiveSkillTreeBuilder.RingDistance(n.BranchIndex, n.RowIndex) >= 4).Average(n => n.PowerRating);
            Assert.True(avgRimPower > avgCenterPower * 2.2, "Habilidades das bordas devem ser muito mais fortes que as do centro.");

            // Verifica ramificação verdadeira em 2D (tanto horizontal quanto vertical + diagonais!)
            var nodesById = tree.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
            Assert.Contains(tree, n => n.GetEffectiveParentIds().Any(pid => nodesById.TryGetValue(pid, out var p) && p.RowIndex == n.RowIndex && p.BranchIndex != n.BranchIndex));
            Assert.Contains(tree, n => n.GetEffectiveParentIds().Any(pid => nodesById.TryGetValue(pid, out var p) && p.BranchIndex == n.BranchIndex && p.RowIndex != n.RowIndex));
            Assert.Contains(tree, n => n.GetEffectiveParentIds().Any(pid => nodesById.TryGetValue(pid, out var p) && p.BranchIndex != n.BranchIndex && p.RowIndex != n.RowIndex));
        }

        // Verifica coerência de classe: Treinador de Bestas tem captura/invocação de bestas, Feiticeiro tem antimagia/domínio!
        var beastTree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(treinador, feiticeiro, treeSeed: 42);
        Assert.Contains(beastTree.Where(n => n.TreeSlot == 0), n => n.Skill.Effects.Any(e => e.Op is EffectOp.Summon or EffectOp.SummonCaptured));
        Assert.Contains(beastTree.Where(n => n.TreeSlot == 0), n => n.Skill.Effects.Any(e => e.Op == EffectOp.CaptureMonster));
        Assert.Contains(beastTree.Where(n => n.TreeSlot == 1), n => n.Skill.Effects.Any(e => e.Op == EffectOp.Dispel));
        Assert.Contains(beastTree.Where(n => n.TreeSlot == 1), n => n.Skill.Effects.Any(e => e.Op == EffectOp.DomainExpand));
    }

    [Fact]
    public void MassiveSkillTree_AnomaliesAreUltraRareMostCharactersHaveZero()
    {
        var catalog = ClassCatalog.LoadDefault();
        var guerreiro = catalog.GetRequired("guerreiro");
        var mago = catalog.GetRequired("mago");

        var charsWithAnomaly = 0;
        const int totalChars = 200;
        for (var seed = 1; seed <= totalChars; seed++)
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(guerreiro, mago, treeSeed: seed * 104729);
            var anomalies = tree.Count(n => n.IsRareAnomaly);
            Assert.InRange(anomalies, 0, 1);
            if (anomalies > 0) charsWithAnomaly++;
        }

        // Maioria esmagadora dos personagens deve ter 0 Anomalias (< 25%), mas deve ser possível despertar raramente (> 0)
        Assert.True(charsWithAnomaly > 0, "Pelo menos alguns personagens em 200 devem despertar uma Anomalia ultra-rara.");
        Assert.True(charsWithAnomaly < totalChars / 4, $"Anomalias devem ser muito raras (obtido {charsWithAnomaly}/{totalChars}).");
    }

    [Fact]
    public void SkillEquipSystem_EnforcesMax10ActiveSkillsAndPersistsInSqlite()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-equip10-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "equip10.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);

            var (player, init) = sim.ConnectPlayer("DeckMaster", specializedClassId: "feiticeiro");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal(200, sheet.AvailableTreeNodes.Count);
            Assert.NotNull(sheet.EquippedActiveSkillIds);
            Assert.NotEmpty(sheet.EquippedActiveSkillIds!);

            // Dá nível alto e pontos para desbloquear vários nós ativos conectados a partir do centro (árvore 60% passivas / 40% ativas)
            player.Record.Level = 95;
            player.Record.UnspentSkillPoints = 70;

            var tree0 = sheet.AvailableTreeNodes
                .Where(n => n.TreeSlot == 0)
                .OrderBy(n => MassiveSkillTreeBuilder.RingDistance(n.BranchIndex, n.RowIndex))
                .ThenBy(n => n.BranchIndex)
                .ThenBy(n => n.RowIndex)
                .ToList();

            var unlockedActives = new List<SkillTreeNode>();
            foreach (var node in tree0)
            {
                if (unlockedActives.Count >= 13) break;
                if (player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase))
                {
                    if (node.Skill.Kind == SkillKind.Active) unlockedActives.Add(node);
                    continue;
                }

                sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(node.NodeId));
                sim.StepTick();

                if (player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase) &&
                    node.Skill.Kind == SkillKind.Active)
                {
                    unlockedActives.Add(node);
                }
            }

            Assert.True(unlockedActives.Count >= 11, "Deve desbloquear ao menos 11 habilidades ativas para testar o limite de 10.");
            // Auto-equip para em 10 habilidades ativas!
            Assert.Equal(WorldSimulation.MaxEquippedActiveSkills, player.Record.EquippedActiveSkillIds.Count);

            // Tentar equipar uma 11ª habilidade ativa sem desequipar outra deve retornar ErrorMessage
            var unequippedActive = unlockedActives.First(n => !player.Record.EquippedActiveSkillIds.Contains(n.Skill.Id, StringComparer.OrdinalIgnoreCase));
            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(unequippedActive.Skill.Id));
            var errOut = sim.StepTick();
            Assert.Contains(errOut, o => o.PlayerId == player.Record.Id && o.Message is ErrorMessage);
            Assert.Equal(10, player.Record.EquippedActiveSkillIds.Count);

            // Desequipa a primeira e equipa a 11ª com sucesso!
            var firstEquippedId = player.Record.EquippedActiveSkillIds[0];
            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(firstEquippedId));
            sim.StepTick();
            Assert.Equal(9, player.Record.EquippedActiveSkillIds.Count);

            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(unequippedActive.Skill.Id));
            sim.StepTick();
            Assert.Equal(10, player.Record.EquippedActiveSkillIds.Count);
            Assert.Contains(unequippedActive.Skill.Id, player.Record.EquippedActiveSkillIds);

            // Persistência no SQLite WAL
            sim.DisconnectPlayer(player.Record.Id);
            var reloaded = db.LoadOrCreatePlayer("DeckMaster", sim.Map.TownSpawn, classes, "feiticeiro", new Random(7));
            Assert.Equal(10, reloaded.EquippedActiveSkillIds.Count);
            Assert.Contains(unequippedActive.Skill.Id, reloaded.EquippedActiveSkillIds);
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
    public void RandomSpecializedClassOption_RollsValidClassesAcrossCatalog()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-randcls-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "randcls.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 99);

            var rolledSpecs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < 12; i++)
            {
                var (p, _) = sim.ConnectPlayer($"Aleatorio_{i}", specializedClassId: "random");
                Assert.True(classes.TryGet(p.Record.SpecializedClassId, out _));
                rolledSpecs.Add(p.Record.SpecializedClassId);
            }

            Assert.True(rolledSpecs.Count >= 3, "A opção 'random' deve sortear classes variadas dentre as 20 classes.");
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
            Name = "Chamar Lobo das Brasas",
            Description = "Invoca um Lobo das Brasas aliado.",
            Kind = SkillKind.Active,
            Target = SkillTarget.Self,
            Element = ElementType.Fire,
            MpCost = 10,
            VisualFx = "summon",
            Effects = [new EffectOperation { Op = EffectOp.Summon, SummonName = "Lobo das Brasas", ScalingStat = StatKind.Mag, Multiplier = 1.0, DurationTurns = 3, Element = ElementType.Fire }]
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
            Name = "Roubo de Tecnica",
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

        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, summonSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Contains(battle.Combatants, c => c.IsSummon && c.OwnerId == hero.Id && c.Name == "Lobo das Brasas");
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "summon");

        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, transformSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal("Forma Draconica", hero.ActiveFormName);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "transform");

        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, stealSkill.Id));
        BtaEngine.AdvanceTick(battle, rng);
        var stolen = hero.Skills.FirstOrDefault(s => s.Name.Contains("Sopro de Magma Ancestral", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(stolen);

        var hpBefore = boss.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, boss.Id, stolen!.Id));
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(boss.Hp < hpBefore);
        Assert.Contains(battle.ToSnapshot().RecentVisualEvents!, ev => ev.Kind == "meteor");
    }

    [Fact]
    public void PtBrLabels_TranslatesRaritiesTriggersStatusesTargetsAndElements()
    {
        Assert.Equal("Comum", PtBrLabels.FormatSkillRarity(SkillRarity.Comum));
        Assert.Equal("Lendária", PtBrLabels.FormatSkillRarity(SkillRarity.Lendaria));
        Assert.Equal("Mítica", PtBrLabels.FormatSkillRarity(SkillRarity.Mitica));
        Assert.Equal("ANOMALIA", PtBrLabels.FormatSkillRarity(SkillRarity.Anomalia));
        Assert.Equal("Ao Abater", PtBrLabels.FormatTrigger(PassiveTriggerEvent.OnKill));
        Assert.Equal("Aceleração", PtBrLabels.FormatStatus(StatusEffectKind.Haste));
        Assert.Equal("Todos Inimigos", PtBrLabels.FormatTarget(SkillTarget.AllEnemies));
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
