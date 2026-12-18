using Slopia.Core.Classes;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class DepotAndForgeTests
{
    [Fact]
    public void Depot_AtomicGoldAndItemTransfers_PreventDuplicationAndOverdraft()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_depot_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, _) = sim.ConnectPlayer("Banqueiro1", "guerreiro");
            player.Record.Gold = 500;
            var sword = ProceduralItemGenerator.RollLootDrop(10, new Random(1));
            player.Record.Inventory.Add(sword);
            db.SavePlayer(player.Record);

            // 1. Depósito e saque atômicos de ouro + bloqueio de overdraft
            var (okDep, _, stored1) = db.TransferDepotGoldAtomic(player.Record, 300);
            Assert.True(okDep);
            Assert.Equal(300, stored1);
            Assert.Equal(200, player.Record.Gold);

            var (overDep, _, _) = db.TransferDepotGoldAtomic(player.Record, 999);
            Assert.False(overDep);
            Assert.Equal(200, player.Record.Gold);

            var (okWit, _, stored2) = db.TransferDepotGoldAtomic(player.Record, -100);
            Assert.True(okWit);
            Assert.Equal(200, stored2);
            Assert.Equal(300, player.Record.Gold);

            // 2. Depósito de item e proteção anti-duplicação
            var (okItem, _, depotItems, _) = db.TransferDepotItemAtomic(player.Record, sword.Id, toDepot: true);
            Assert.True(okItem);
            Assert.Single(depotItems);
            Assert.DoesNotContain(player.Record.Inventory, i => i.Id == sword.Id);

            // Tentar depositar novamente o mesmo ID falha (anti-duplicação!)
            var (dupItem, _, _, _) = db.TransferDepotItemAtomic(player.Record, sword.Id, toDepot: true);
            Assert.False(dupItem);

            // Retira de volta para a mochila
            var (okBack, _, depotAfter, _) = db.TransferDepotItemAtomic(player.Record, sword.Id, toDepot: false);
            Assert.True(okBack);
            Assert.Empty(depotAfter);
            Assert.Contains(player.Record.Inventory, i => i.Id == sword.Id);

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public void Forge_Disenchant_Upgrade_Craft_AndValidatedEnchant_WorkEndToEnd()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_forge_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, _) = sim.ConnectPlayer("Ferreiro1", "guerreiro");
            player.Record.Gold = 1500;
            var junk = ProceduralItemGenerator.RollLootDrop(12, new Random(9));
            player.Record.Inventory.Add(junk);
            for (var i = 0; i < 6; i++)
                player.Record.Inventory.Add(ProceduralItemGenerator.CreateForgeMaterial(BiomeType.Plains, 10, new Random(i + 1), forceEssence: false));
            for (var i = 0; i < 4; i++)
                player.Record.Inventory.Add(ProceduralItemGenerator.CreateForgeMaterial(BiomeType.ArcaneRuins, 10, new Random(i + 20), forceEssence: true));
            db.SavePlayer(player.Record);

            // 1. Desencantar gera Essências e remove o item
            sim.EnqueueCommand(player.Record.Id, new ForgeActionIntent("disenchant", junk.Id));
            sim.StepTick();
            Assert.DoesNotContain(player.Record.Inventory, i => i.Id == junk.Id);

            // 2. Aprimorar arma equipada de +0 para +1 (100% chance até +4) aumenta ATK derivado!
            var mainHand = player.Record.Equipment.Equipped[EquipmentSlot.MainHand];
            var atkBefore = player.Derived.Atk;
            sim.EnqueueCommand(player.Record.Id, new ForgeActionIntent("upgrade", mainHand.Id));
            sim.StepTick();
            Assert.Equal(1, player.Record.Equipment.Equipped[EquipmentSlot.MainHand].UpgradeLevel);
            Assert.True(player.Derived.Atk > atkBefore);

            // 3. Encantar arma equipada valida via PowerBudgetValidator e imbui GrantedSkill
            sim.EnqueueCommand(player.Record.Id, new ForgeActionIntent("enchant", mainHand.Id, "ench_flame"));
            sim.StepTick();
            var enchantedWeapon = player.Record.Equipment.Equipped[EquipmentSlot.MainHand];
            Assert.NotNull(enchantedWeapon.GrantedSkill);
            Assert.False(string.IsNullOrWhiteSpace(enchantedWeapon.EnchantmentName));

            // 4. Craftar consumível BTA
            var invBefore = player.Record.Inventory.Count;
            sim.EnqueueCommand(player.Record.Id, new ForgeActionIntent("craft", null, "craft_elixir"));
            sim.StepTick();
            Assert.Contains(player.Record.Inventory, i => i.IsConsumable && i.Name.Contains("Elixir", StringComparison.OrdinalIgnoreCase));

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
