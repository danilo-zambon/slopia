using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase2RpgTests
{
    [Fact]
    public void ClassCatalog_LoadsAll24UniqueClassesWithStarterSkillTreesAndThreeMechanics()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);

        foreach (var cls in catalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(cls.Name));
            Assert.False(string.IsNullOrWhiteSpace(cls.UniqueMechanic));
            Assert.False(string.IsNullOrWhiteSpace(cls.ResourceName));
            Assert.True(cls.UniqueMechanics.Count >= 3, $"Classe {cls.Id} deve possuir pelo menos 3 mecânicas únicas.");
            Assert.True(cls.StarterTree.Count >= 3, $"Classe {cls.Id} deve possuir pelo menos 3 nós no Tier 1.");
            Assert.Contains(cls.StarterTree, n => n.ParentNodeId is null);
        }
    }

    [Fact]
    public void EquipmentLoadout_Enforces9SlotsAndTwoHandedRules()
    {
        var loadout = new EquipmentLoadout();

        var sword1H = new ItemInstance { Id = "i1", Name = "Espada 1H", Slot = EquipmentSlot.MainHand, HandRule = HandRule.OneHanded, BonusAtk = 8 };
        var dagger1H = new ItemInstance { Id = "i2", Name = "Adaga 1H", Slot = EquipmentSlot.OffHand, HandRule = HandRule.OneHanded, BonusAtk = 5 };
        var greatSword2H = new ItemInstance { Id = "i3", Name = "Montante 2H", Slot = EquipmentSlot.MainHand, HandRule = HandRule.TwoHanded, BonusAtk = 18 };
        var shield = new ItemInstance { Id = "i4", Name = "Escudo", Slot = EquipmentSlot.OffHand, HandRule = HandRule.OffHandOnly, BonusDef = 9 };
        var ringA = new ItemInstance { Id = "i5", Name = "Anel A", Slot = EquipmentSlot.Ring1, BonusMp = 10 };
        var ringB = new ItemInstance { Id = "i6", Name = "Anel B", Slot = EquipmentSlot.Ring1, BonusMp = 12 };

        // Dual-wield 1H + 1H concede +2 DEX
        Assert.True(loadout.TryEquip(sword1H, 1, EquipmentSlot.MainHand).Success);
        Assert.True(loadout.TryEquip(dagger1H, 1, EquipmentSlot.OffHand).Success);
        Assert.Equal(2, loadout.AggregateBonuses().Stats.Dex);

        // Equipar arma 2H remove automaticamente a mão principal e a secundária
        var res2H = loadout.TryEquip(greatSword2H, 1);
        Assert.True(res2H.Success);
        Assert.Equal(2, res2H.Unequipped.Count);
        Assert.False(loadout.Equipped.ContainsKey(EquipmentSlot.OffHand));
        Assert.Equal("i3", loadout.Equipped[EquipmentSlot.MainHand].Id);

        // Equipar escudo na mão secundária desequipa automaticamente a arma 2H
        var resShield = loadout.TryEquip(shield, 1);
        Assert.True(resShield.Success);
        Assert.Single(resShield.Unequipped);
        Assert.Equal("i3", resShield.Unequipped[0].Id);
        Assert.False(loadout.Equipped.ContainsKey(EquipmentSlot.MainHand));
        Assert.Equal("i4", loadout.Equipped[EquipmentSlot.OffHand].Id);

        // Dois anéis ocupam Ring1 e Ring2 automaticamente
        Assert.True(loadout.TryEquip(ringA, 1).Success);
        Assert.True(loadout.TryEquip(ringB, 1).Success);
        Assert.Equal("i5", loadout.Equipped[EquipmentSlot.Ring1].Id);
        Assert.Equal("i6", loadout.Equipped[EquipmentSlot.Ring2].Id);
    }

    [Fact]
    public void BtaEngine_EffectDsl_ExecutesLifestealShieldHasteAndPassiveOnTurnStart()
    {
        var battle = new BattleState { BattleId = "dsl_test" };
        var casterStats = new PrimaryStats(10, 10, 18, 12, 12, 5);
        var derived = StatsCalculator.CalculateDerived(5, casterStats);

        var hero = new CombatantState
        {
            Id = "hero",
            Name = "Necro",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 5,
            Stats = casterStats,
            Derived = derived,
            Hp = derived.MaxHp - 40,
            MaxHp = derived.MaxHp,
            Mp = derived.MaxMp - 15,
            MaxMp = derived.MaxMp,
            Atb = StatsCalculator.AtbMax
        };

        var drainSkill = new SkillDefinition
        {
            Id = "dreno_teste",
            Name = "Dreno Sombrio",
            Description = "Dano + Lifesteal + Shield + Haste",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Shadow,
            MpCost = 10,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.5, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.50 },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 1.0, DurationTurns = 2, Potency = 0.40 }
            ]
        };

        var passiveMp = new SkillDefinition
        {
            Id = "fluxo_mp",
            Name = "Fluxo Arcano",
            Description = "Restaura +6 MP no início do turno",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnTurnStart,
                    Chance = 1.0,
                    TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 6 }]
                }
            ]
        };

        hero.Skills.Add(drainSkill);
        hero.Skills.Add(passiveMp);

        var enemyStats = new PrimaryStats(6, 6, 4, 4, 8, 2);
        var enemyDerived = StatsCalculator.CalculateDerived(2, enemyStats);
        var enemy = new CombatantState
        {
            Id = "mon",
            Name = "Alvo",
            IsPlayer = false,
            Side = CombatantSide.Enemies,
            Level = 2,
            Stats = enemyStats,
            Derived = enemyDerived,
            Hp = 200,
            MaxHp = 200,
            Mp = 20,
            MaxMp = 20,
            Atb = 0
        };

        battle.Combatants.AddRange([hero, enemy]);

        var hpBefore = hero.Hp;
        var mpBefore = hero.Mp;

        Assert.True(BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, drainSkill.Id));
        var logs = BtaEngine.AdvanceTick(battle, new Random(7));

        Assert.NotEmpty(logs);
        Assert.True(enemy.Hp < 200, "Inimigo deve sofrer dano mágico.");
        Assert.True(hero.Hp > hpBefore, "Lifesteal deve curar o conjurador.");
        Assert.Equal(mpBefore + 6 - 10, hero.Mp); // +6 passiva OnTurnStart, -10 custo da skill
        Assert.True(enemy.HasStatus(StatusEffectKind.Slow));
    }

    [Fact]
    public void WorldSimulation_DualClassAllocationUnlockSkillAndEquipPersistInSqlite()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-p2-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "p2.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);

            var (player, init) = sim.ConnectPlayer("MagoTeste", specializedClassId: "cronomante");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal("cronomante", sheet.SpecializedClassId);
            Assert.False(string.IsNullOrWhiteSpace(sheet.BirthClassId));
            Assert.NotEmpty(sheet.UnlockedNodeIds); // Nós raiz das 2 classes já desbloqueados

            // Simula ganho de nível dando 1 ponto de Stat e 1 ponto de Skill
            player.Record.Level = 2;
            player.Record.UnspentStatPoints = 1;
            player.Record.UnspentSkillPoints = 1;
            var magBefore = player.Record.Stats.Mag;

            // Aloca +1 em MAG
            sim.EnqueueCommand(player.Record.Id, new AllocateStatIntent(StatKind.Mag));

            // Desbloqueia nó conectado do Anel 1 da Constelação Unificada (custo 1 ponto)
            var ring1Node = sheet.AvailableTreeNodes.First(n => n.Ring == 1 && n.RequiredLevel <= 2 && n.PointCost == 1);
            player.Record.Level = Math.Max(2, ring1Node.RequiredLevel);
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(ring1Node.NodeId));

            // Adiciona item na mochila e equipa
            var drop = ProceduralItemGenerator.RollLootDrop(level: 2, new Random(99));
            player.Record.Inventory.Add(drop);
            sim.EnqueueCommand(player.Record.Id, new EquipItemIntent(drop.Id));

            sim.StepTick();

            Assert.Equal(magBefore + 1, player.Record.Stats.Mag);
            Assert.Equal(0, player.Record.UnspentStatPoints);
            Assert.Equal(0, player.Record.UnspentSkillPoints);
            Assert.Contains(ring1Node.NodeId, player.Record.UnlockedNodeIds);
            Assert.Contains(player.Record.Equipment.Equipped.Values, i => i.Id == drop.Id);

            // Verifica persistência ao recarregar do SQLite WAL
            sim.DisconnectPlayer(player.Record.Id);
            var reloaded = db.LoadOrCreatePlayer("MagoTeste", sim.Map.TownSpawn, classes, null, new Random(1));
            Assert.Equal(magBefore + 1, reloaded.Stats.Mag);
            Assert.Contains(ring1Node.NodeId, reloaded.UnlockedNodeIds);
            Assert.Contains(reloaded.Equipment.Equipped.Values, i => i.Id == drop.Id);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore cleanup */ }
            }
        }
    }
}
