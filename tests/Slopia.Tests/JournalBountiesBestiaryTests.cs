using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class JournalBountiesBestiaryTests
{
    [Fact]
    public void BountyContracts_AndBestiaryMastery_TrackProgressClaimAndTiers()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_jb_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, _) = sim.ConnectPlayer("Cacador1", "cacador");
            var pid = player.Record.Id;

            // 1. Abrir Diário & Quadro de Caçadas das Hunts
            sim.EnqueueCommand(pid, new RequestJournalAndBountiesIntent("open"));
            var out1 = sim.StepTick();
            var journal1 = out1.Where(o => o.PlayerId == pid).Select(o => o.Message).OfType<JournalAndBountiesMessage>().FirstOrDefault();
            Assert.NotNull(journal1);
            Assert.Equal(4, journal1!.AvailableBounties.Count);

            var contract = journal1.AvailableBounties[0];

            // 2. Aceitar contrato
            sim.EnqueueCommand(pid, new RequestJournalAndBountiesIntent("accept_bounty", contract.ContractId));
            var out2 = sim.StepTick();
            var journal2 = out2.Where(o => o.PlayerId == pid).Select(o => o.Message).OfType<JournalAndBountiesMessage>().First();
            Assert.Contains(journal2.ActiveQuests, q => q.QuestId == contract.ContractId);

            // 3. Simula conclusão do contrato e resgata recompensa (Ouro + XP + Material de Forja)
            db.UpsertPlayerBounty(pid, contract.ContractId, $"Cacada: {contract.TargetSpecies}", contract.HuntName, contract.TargetSpecies, contract.Biome, contract.FloorZ, contract.Goal, contract.Goal, contract.RewardGold, contract.RewardXp, contract.RewardMaterials, claimed: false);
            var goldBefore = player.Record.Gold;
            var invBefore = player.Record.Inventory.Count;

            sim.EnqueueCommand(pid, new RequestJournalAndBountiesIntent("claim_bounty", contract.ContractId));
            var out3 = sim.StepTick();
            Assert.True(player.Record.Gold >= goldBefore + contract.RewardGold);
            Assert.True(player.Record.Inventory.Count > invBefore);

            // 4. Bestiário + Bônus de Maestria de Caçador (25 -> Grau 1 +5% | 100 -> Grau 2 +10%)
            for (var k = 0; k < 25; k++)
                db.IncrementBestiaryKill(pid, "Lobo da Floresta", BiomeType.Forest, "Alcateia do Bosque", 'w', "#CCCCCC");

            sim.EnqueueCommand(pid, new RequestBestiaryIntent());
            var out4 = sim.StepTick();
            var bestiary = out4.Where(o => o.PlayerId == pid).Select(o => o.Message).OfType<BestiaryStateMessage>().FirstOrDefault();
            Assert.NotNull(bestiary);
            var wolf = Assert.Single(bestiary!.Entries);
            Assert.Equal(25, wolf.KillCount);
            Assert.Equal(1, wolf.MasteryTier);
            Assert.Equal(5.0, wolf.BonusDamagePercent);
            Assert.Equal(5.0, wolf.BonusLootPercent);

            Assert.Equal((2, 10.0, 10.0), WorldSimulation.ComputeBestiaryMastery(100));

            sim.DisconnectPlayer(pid);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
