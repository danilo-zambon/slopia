using Slopia.Core.Classes;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class PaperdollAndAppearanceTests
{
    [Fact]
    public void CharacterAppearance_PersistsInSqlite_AndUpdatesPaperdollVisualSignatureOnEquip()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_pd_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var customAppearance = new CharacterAppearanceDto("#B8323A", "#C6D0DC", "#C68652");
            var (player, outbox1) = sim.ConnectPlayer("Estilista1", "guerreiro", customAppearance);
            var snap1 = outbox1.Select(o => o.Message).OfType<WorldSnapshotMessage>().First();

            Assert.NotNull(snap1.Self.VisualSignature);
            Assert.Equal("#B8323A", snap1.Self.VisualSignature!.Appearance.CloakColorHex);
            Assert.Equal("#C6D0DC", snap1.Self.VisualSignature.Appearance.HairColorHex);
            Assert.Equal("#C68652", snap1.Self.VisualSignature.Appearance.SkinToneHex);
            Assert.Equal("sword", snap1.Self.VisualSignature.MainHandArchetype);
            Assert.Equal("shield", snap1.Self.VisualSignature.OffHandArchetype);

            var initialKey = snap1.Self.VisualSignature.CacheKey;

            // Equipa um Cajado Lendário e verifica atualização imediata da assinatura visual e CacheKey!
            var legStaff = new ItemInstance
            {
                Id = "itm_leg_staff_1",
                Name = "Cajado Solar Lendario",
                Slot = EquipmentSlot.MainHand,
                HandRule = HandRule.TwoHanded,
                Rarity = ItemRarity.Lendario,
                RequiredLevel = 1,
                BonusMatk = 20
            };
            player.Record.Inventory.Add(legStaff);
            sim.EnqueueCommand(player.Record.Id, new EquipItemIntent(legStaff.Id));
            sim.StepTick();

            var sigAfter = PaperdollPalettes.BuildSignature(player.Record.SpecializedClassId, player.Record.Appearance, player.Record.Equipment.Equipped);
            Assert.Equal("staff", sigAfter.MainHandArchetype);
            Assert.Equal("none", sigAfter.OffHandArchetype);
            Assert.Equal(ItemRarity.Lendario, sigAfter.MaxEquippedRarity);
            Assert.NotEqual(initialKey, sigAfter.CacheKey);

            // Desconecta e reconecta para confirmar persistência da aparência no SQLite!
            sim.DisconnectPlayer(player.Record.Id);
            var (reloaded, _) = sim.ConnectPlayer("Estilista1", "guerreiro");
            Assert.Equal("#B8323A", reloaded.Record.Appearance.CloakColorHex);
            Assert.Equal("#C6D0DC", reloaded.Record.Appearance.HairColorHex);
            Assert.Equal("#C68652", reloaded.Record.Appearance.SkinToneHex);
            sim.DisconnectPlayer(reloaded.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
