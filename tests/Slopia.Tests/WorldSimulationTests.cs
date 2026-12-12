using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldSimulationTests
{
    [Fact]
    public void TwoPlayers_CanCooperateInVisibleBtaBattleAndPersistXp()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-test-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "test.db");

        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 123);

            var (p1, p1Init) = sim.ConnectPlayer("Danilo", "guerreiro");
            var (p2, _) = sim.ConnectPlayer("Aliado", "clerigo");

            var initialSnapshot = p1Init.Select(o => o.Message).OfType<WorldSnapshotMessage>().First();
            Assert.NotEmpty(initialSnapshot.Monsters);
            var targetMonster = initialSnapshot.Monsters.OrderBy(m => m.Level).First();

            // Posiciona os dois jogadores próximos ao monstro para simular encontro no mapa
            p1.Record.X = targetMonster.X;
            p1.Record.Y = targetMonster.Y;
            p2.Record.X = targetMonster.X;
            p2.Record.Y = targetMonster.Y;

            // Jogador 1 inicia batalha via InteractIntent
            sim.EnqueueCommand(p1.Record.Id, new InteractIntent());
            var tick1 = sim.StepTick();
            var startedBattle = tick1
                .Where(m => m.PlayerId == p1.Record.Id)
                .Select(m => m.Message)
                .OfType<BattleStateMessage>()
                .FirstOrDefault();

            Assert.NotNull(startedBattle);
            Assert.Equal(1, sim.ActiveBattleCount);

            // Jogador 2 entra na batalha visível para auxiliar via InteractIntent!
            sim.EnqueueCommand(p2.Record.Id, new InteractIntent());
            var tick2 = sim.StepTick();
            var joinedState = tick2
                .Where(m => m.PlayerId == p2.Record.Id)
                .Select(m => m.Message)
                .OfType<BattleStateMessage>()
                .FirstOrDefault();

            Assert.NotNull(joinedState);
            var battleId = joinedState.Battle.BattleId;
            Assert.Equal(2, joinedState.Battle.Combatants.Count(c => c.Side == CombatantSide.Allies));

            // Ambos atacam repetidamente até vencer a batalha BTA
            BattleEndedMessage? endedForP1 = null;
            BattleEndedMessage? endedForP2 = null;

            for (var tick = 0; tick < 600 && (endedForP1 is null || endedForP2 is null); tick++)
            {
                if (tick % 10 == 0)
                {
                    sim.EnqueueCommand(p1.Record.Id, new BattleActionIntent(battleId, BattleActionType.Attack, null));
                    sim.EnqueueCommand(p2.Record.Id, new BattleActionIntent(battleId, BattleActionType.Attack, null));
                }

                var outbox = sim.StepTick();
                endedForP1 ??= outbox.Where(o => o.PlayerId == p1.Record.Id).Select(o => o.Message).OfType<BattleEndedMessage>().FirstOrDefault();
                endedForP2 ??= outbox.Where(o => o.PlayerId == p2.Record.Id).Select(o => o.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            Assert.NotNull(endedForP1);
            Assert.NotNull(endedForP2);
            Assert.Equal(BattleOutcome.AlliesWon, endedForP1.Outcome);
            Assert.Equal(0, sim.ActiveBattleCount);
            Assert.True(p1.Record.Xp > 0 || p1.Record.Level > 1);
            Assert.True(p2.Record.Xp > 0 || p2.Record.Level > 1);

            // Confirma persistência no SQLite WAL ao reconectar
            sim.DisconnectPlayer(p1.Record.Id);
            var reloaded = db.LoadOrCreatePlayer("Danilo", sim.Map.TownSpawn, classes, null, new Random(1));
            Assert.Equal(p1.Record.Id, reloaded.Id);
            Assert.Equal(p1.Record.Xp, reloaded.Xp);
            Assert.Equal(p1.Record.Level, reloaded.Level);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore sqlite lock cleanup */ }
            }
        }
    }
}
