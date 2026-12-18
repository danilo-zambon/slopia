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

public sealed class StarterWeaponsAndBattleConsumablesTests
{
    [Fact]
    public void All36Classes_HaveDedicatedStarterWeapons_NeverFallback()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);

        var rng = new Random(42);
        foreach (var cls in catalog.All)
        {
            var weapon = ProceduralItemGenerator.CreateStarterWeapon(cls.Id, rng);
            Assert.NotEqual("Lamina do Viajante", weapon.Name);
            Assert.Equal(EquipmentSlot.MainHand, weapon.Slot);
            Assert.True(weapon.BonusAtk + weapon.BonusMatk >= 7, $"Arma inicial fraca demais para {cls.Id}");

            var offHand = ProceduralItemGenerator.CreateStarterOffHand(cls.Id);
            if (weapon.HandRule == HandRule.TwoHanded)
                Assert.Null(offHand);
        }
    }

    [Fact]
    public void BtaEngine_UseItem_ConsumesAuthoritatively_AndBlocksDuplication()
    {
        var battle = new BattleState { BattleId = "b_item_test", OriginX = 10, OriginY = 10 };
        var stats = new PrimaryStats(12, 12, 12, 12, 12, 10);
        var derived = StatsCalculator.CalculateDerived(5, stats);

        var potion = ProceduralItemGenerator.CreateBattleConsumable("elixir");
        var bomb = ProceduralItemGenerator.CreateBattleConsumable("fire_bomb");

        var hero = new CombatantState
        {
            Id = "p1",
            Name = "Heroi",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 5,
            Stats = stats,
            Derived = derived,
            Hp = 30,
            MaxHp = derived.MaxHp,
            Mp = 5,
            MaxMp = derived.MaxMp,
            Atb = 1000
        };
        hero.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 3, Potency = 0.1 });
        hero.BattleConsumables.Add(new BattleConsumableDto(potion.Id, potion.Name, potion.Description, potion.RestoreHp, potion.RestoreMp, potion.CleanseDebuffs, potion.BombDamage, potion.BombElement));
        hero.BattleConsumables.Add(new BattleConsumableDto(bomb.Id, bomb.Name, bomb.Description, bomb.RestoreHp, bomb.RestoreMp, bomb.CleanseDebuffs, bomb.BombDamage, bomb.BombElement));

        var enemy = new CombatantState
        {
            Id = "m1",
            Name = "Slime",
            IsPlayer = false,
            Side = CombatantSide.Enemies,
            Level = 5,
            Stats = stats,
            Derived = derived,
            Hp = 200,
            MaxHp = 200,
            Mp = 20,
            MaxMp = 20,
            Atb = 0
        };
        battle.Combatants.Add(hero);
        battle.Combatants.Add(enemy);

        // Anti-duplicação: o mesmo item não pode ser enfileirado duas vezes!
        Assert.True(BtaEngine.QueueAction(battle, "p1", BattleActionType.UseItem, "p1", potion.Id));
        Assert.False(BtaEngine.QueueAction(battle, "p1", BattleActionType.UseItem, "p1", potion.Id));

        // Pode enfileirar outro consumível distinto
        Assert.True(BtaEngine.QueueAction(battle, "p1", BattleActionType.UseItem, "m1", bomb.Id));

        var events = BtaEngine.AdvanceTick(battle, new Random(7));
        Assert.NotEmpty(events);
        Assert.True(hero.Hp > 30);
        Assert.True(hero.Mp > 5);
        Assert.DoesNotContain(hero.Statuses, s => s.Kind == StatusEffectKind.Poison);
        Assert.Contains(battle.PendingConsumedItems, x => x.PlayerId == "p1" && x.ItemId == potion.Id);
        Assert.Single(hero.BattleConsumables);

        // Próximo turno executa a bomba tática no inimigo!
        hero.Atb = 1000;
        enemy.Atb = 0;
        BtaEngine.AdvanceTick(battle, new Random(7));
        Assert.True(enemy.Hp < 200);
        Assert.Empty(hero.BattleConsumables);
        Assert.Contains(battle.PendingConsumedItems, x => x.PlayerId == "p1" && x.ItemId == bomb.Id);
    }

    [Fact]
    public void WorldSimulation_StarterWeaponAndConsumableTooltip_WorkAuthoritatively()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_p1_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, outbox1) = sim.ConnectPlayer("Alquimista1", "bruxo_runico");
            var sheet = outbox1.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal("Espada de Prata Runica", sheet.Equipped[EquipmentSlot.MainHand].Name);
            Assert.Equal("Medalhao de Prata Runico", sheet.Equipped[EquipmentSlot.OffHand].Name);

            var pot = ProceduralItemGenerator.CreateBattleConsumable("hp_small");
            var dto = new BattleConsumableDto(pot.Id, pot.Name, pot.Description, pot.RestoreHp, pot.RestoreMp, pot.CleanseDebuffs, pot.BombDamage, pot.BombElement);
            var tip = SkillMechanicsDescriber.BuildConsumableTooltip(dto, 2);
            Assert.Contains("+90 Vida", tip);
            Assert.Contains("x2", tip);

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
