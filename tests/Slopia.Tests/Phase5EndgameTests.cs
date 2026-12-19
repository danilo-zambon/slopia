using System.Diagnostics;
using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.AI;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase5EndgameTests
{
    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-p5-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "p5.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* sqlite cleanup */ }
        }
    }

    [Fact]
    public void DungeonGenerator_CreatesPlayableInstancesAcrossAll10BracketsAndScalesForParty()
    {
        var seq = 0;
        var rng = new Random(42);

        foreach (var tier in EndgameCatalog.DungeonTiers)
        {
            var (soloInst, soloMonsters) = DungeonInstanceGenerator.GenerateDungeon(
                $"d_solo_{tier.Id}", tier, partySize: 1, currentTick: 10, rng, () => ++seq);
            var (groupInst, groupMonsters) = DungeonInstanceGenerator.GenerateDungeon(
                $"d_grp_{tier.Id}", tier, partySize: 4, currentTick: 10, rng, () => ++seq);

            Assert.True(soloInst.IsWalkable(soloInst.EntranceSpawn.X, soloInst.EntranceSpawn.Y));
            Assert.Equal(TileType.DungeonPortal, soloInst.GetTile(soloInst.ExitPortalPos.X, soloInst.ExitPortalPos.Y));
            Assert.True(soloInst.ChestPositions.Count >= 2);
            foreach (var chest in soloInst.ChestPositions)
            {
                Assert.Equal(TileType.TreasureChest, soloInst.GetTile(chest.X, chest.Y));
                Assert.Contains(soloMonsters, m => m.GuardedChestPos == chest);
            }
            Assert.True(soloMonsters.Count >= 5);

            var soloBoss = soloMonsters.Single(m => m.IsDungeonBoss);
            var groupBoss = groupMonsters.Single(m => m.IsDungeonBoss);
            Assert.True(groupBoss.Derived.MaxHp > soloBoss.Derived.MaxHp, $"Boss em grupo deve escalar HP em {tier.Name}");
            Assert.True(groupInst.DifficultyScale > soloInst.DifficultyScale);
        }
    }

    [Fact]
    public void DungeonEndToEnd_PartyEntersIsolatedInstanceLootsChestDefeatsBossAndExits()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 19);
            var (leader, _) = sim.ConnectPlayer("LiderDng", "guerreiro");
            var (ally, _) = sim.ConnectPlayer("AliadoDng", "clerigo");
            var (overworldObserver, _) = sim.ConnectPlayer("Observador", "ladino");

            // Deixa os 2 heróis fortes para limpar a masmorra Lv 1-10 rapidamente
            foreach (var h in new[] { leader, ally })
            {
                h.Record.Level = 15;
                h.Record.Stats = new PrimaryStats(32, 28, 18, 18, 22, 16);
                h.TotalStats = h.Record.Stats;
                h.Derived = StatsCalculator.CalculateDerived(15, h.Record.Stats, h.Record.Equipment);
                h.Record.Hp = h.Derived.MaxHp;
                h.Record.Mp = h.Derived.MaxMp;
            }

            // Forma Party
            sim.EnqueueCommand(leader.Record.Id, new PartyIntent("invite", ally.Record.Id));
            sim.StepTick();
            sim.EnqueueCommand(ally.Record.Id, new PartyIntent("accept"));
            sim.StepTick();

            // Entra na Masmorra Lv 1-10 em Grupo
            sim.EnqueueCommand(leader.Record.Id, new EnterDungeonIntent(1, AsParty: true));
            var enterOut = sim.StepTick();
            var instMsg = enterOut.Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<InstanceStateMessage>().FirstOrDefault();
            Assert.NotNull(instMsg?.Instance);
            Assert.Equal(InstanceKind.Dungeon, instMsg.Instance.Kind);
            Assert.NotNull(leader.InstanceId);
            Assert.Equal(leader.InstanceId, ally.InstanceId);
            Assert.Null(overworldObserver.InstanceId);

            // Isolamento AOI: observador no Overworld NÃO enxerga jogadores/monstros dentro da masmorra!
            var snapTick = sim.StepTick();
            if (!snapTick.Any(m => m.Message is WorldSnapshotMessage))
                snapTick = sim.StepTick();
            var obsSnap = snapTick.Where(m => m.PlayerId == overworldObserver.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            Assert.DoesNotContain(obsSnap.Players, p => p.Id == leader.Record.Id);

            // Encontra um baú protegido no mapa da instância e confirma que o Guardião bloqueia o saque até ser derrotado!
            var leaderSnap = sim.StepTick().Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault()
                             ?? sim.StepTick().Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            Assert.NotNull(instMsg.TileRows);
            GridPos chestPos = default;
            for (var ry = 0; ry < instMsg.MapHeight; ry++)
                for (var rx = 0; rx < instMsg.MapWidth; rx++)
                    if (instMsg.TileRows[ry][rx] == '$')
                        chestPos = new GridPos(rx, ry);
            Assert.NotEqual(default, chestPos);

            // Tentar abrir o baú enquanto o Guardião está vivo DEVE ser bloqueado e iniciar combate com o Guardião!
            var goldBeforeChest = leader.Record.Gold;
            var invBeforeChest = leader.Record.Inventory.Count;
            leader.Record.X = chestPos.X;
            leader.Record.Y = chestPos.Y;
            sim.EnqueueCommand(leader.Record.Id, new InteractIntent());
            var guardOut = sim.StepTick();
            Assert.Contains(guardOut, m => m.PlayerId == leader.Record.Id && m.Message is ErrorMessage);
            Assert.Equal(goldBeforeChest, leader.Record.Gold);

            // Derrota o Guardião do Baú em grupo!
            var guardBattle = guardOut.Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(guardBattle);
            ally.Record.X = chestPos.X;
            ally.Record.Y = chestPos.Y;
            sim.EnqueueCommand(ally.Record.Id, new JoinBattleIntent(guardBattle.Battle.BattleId));
            sim.StepTick();
            BattleEndedMessage? guardEnded = null;
            for (var t = 0; t < 900 && guardEnded is null; t++)
            {
                if (t % 8 == 0)
                {
                    sim.EnqueueCommand(leader.Record.Id, new BattleActionIntent(guardBattle.Battle.BattleId, BattleActionType.Attack, null));
                    sim.EnqueueCommand(ally.Record.Id, new BattleActionIntent(guardBattle.Battle.BattleId, BattleActionType.Attack, null));
                }
                var tickOut = sim.StepTick();
                guardEnded ??= tickOut.Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }
            Assert.NotNull(guardEnded);
            Assert.Equal(BattleOutcome.AlliesWon, guardEnded.Outcome);

            // Agora sem guardiões vivos, o baú pode ser saqueado com recompensas ricas!
            var goldAfterGuard = leader.Record.Gold;
            var invAfterGuard = leader.Record.Inventory.Count;
            leader.Record.X = chestPos.X;
            leader.Record.Y = chestPos.Y;
            sim.EnqueueCommand(leader.Record.Id, new InteractIntent());
            sim.StepTick();
            Assert.True(leader.Record.Gold > goldAfterGuard);
            Assert.True(leader.Record.Inventory.Count > invAfterGuard);

            // Tentar saquear o mesmo baú novamente não duplica loot!
            var goldAfterFirst = leader.Record.Gold;
            sim.EnqueueCommand(leader.Record.Id, new InteractIntent());
            sim.StepTick();
            Assert.Equal(goldAfterFirst, leader.Record.Gold);

            // Enfrenta e derrota o Boss Final (encontra posição via snapshot da instância)
            var bossSnap = sim.StepTick().Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault()
                           ?? sim.StepTick().Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            var bossMob = bossSnap.Monsters.OrderByDescending(m => m.MaxHp).First();
            leader.Record.X = bossMob.X; leader.Record.Y = bossMob.Y;
            ally.Record.X = bossMob.X; ally.Record.Y = bossMob.Y;
            sim.EnqueueCommand(leader.Record.Id, new InteractIntent());
            var startBattleOut = sim.StepTick();
            var bMsg = startBattleOut.Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(bMsg);

            sim.EnqueueCommand(ally.Record.Id, new JoinBattleIntent(bMsg.Battle.BattleId));
            sim.StepTick();

            BattleEndedMessage? ended = null;
            for (var t = 0; t < 600 && ended is null; t++)
            {
                if (t % 8 == 0)
                {
                    sim.EnqueueCommand(leader.Record.Id, new BattleActionIntent(bMsg.Battle.BattleId, BattleActionType.Attack, null));
                    sim.EnqueueCommand(ally.Record.Id, new BattleActionIntent(bMsg.Battle.BattleId, BattleActionType.Attack, null));
                }
                var tickOut = sim.StepTick();
                ended ??= tickOut.Where(m => m.PlayerId == leader.Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            Assert.NotNull(ended);
            Assert.Equal(BattleOutcome.AlliesWon, ended.Outcome);

            // Retorna ao Overworld via LeaveInstanceIntent
            sim.EnqueueCommand(leader.Record.Id, new LeaveInstanceIntent());
            sim.StepTick();
            Assert.Null(leader.InstanceId);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void RaidEndgame_MultiPhaseBossThreatTelegraphInterruptAndMythicLootPersistInSqlite()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 77);
            var players = new[]
            {
                sim.ConnectPlayer("TanqueRaid", "guardiao").Player,
                sim.ConnectPlayer("MagoRaid", "mago").Player,
                sim.ConnectPlayer("ClerigoRaid", "clerigo").Player,
                sim.ConnectPlayer("LadinoRaid", "ladino").Player
            };

            // Configura equipe Lv 45 equipada para a Raid Lv 40 (Cidadela das Cinzas)
            foreach (var p in players)
            {
                p.Record.Level = 45;
                p.Record.Stats = new PrimaryStats(58, 56, 55, 50, 48, 35);
                p.Record.Equipment.TryEquip(new ItemInstance
                {
                    Id = $"wep_{p.Record.Id}",
                    Name = "Espada Veterana Lv.40",
                    Slot = EquipmentSlot.MainHand,
                    HandRule = HandRule.OneHanded,
                    Rarity = ItemRarity.Epico,
                    RequiredLevel = 40,
                    BonusAtk = 68,
                    BonusMatk = 68
                }, 45);
                p.Record.Equipment.TryEquip(new ItemInstance
                {
                    Id = $"arm_{p.Record.Id}",
                    Name = "Armadura Veterana Lv.40",
                    Slot = EquipmentSlot.Armor,
                    Rarity = ItemRarity.Epico,
                    RequiredLevel = 40,
                    BonusDef = 55,
                    BonusMdef = 55,
                    BonusHp = 280
                }, 45);
                p.TotalStats = p.Record.Stats;
                p.Derived = StatsCalculator.CalculateDerived(45, p.Record.Stats, p.Record.Equipment);
                p.Record.Hp = p.Derived.MaxHp;
                p.Record.Mp = p.Derived.MaxMp;
            }

            // Todos os 4 jogadores entram na mesma instância de Raid compartilhada!
            foreach (var p in players)
            {
                sim.EnqueueCommand(p.Record.Id, new EnterRaidIntent("raid_cinzas_40"));
                sim.StepTick();
            }

            var sharedInstId = players[0].InstanceId;
            Assert.NotNull(sharedInstId);
            Assert.All(players, p => Assert.Equal(sharedInstId, p.InstanceId));

            // Posiciona equipe na Arena do Boss (encontra posição exata do Chefe de Raide) e inicia o confronto
            var raidSnap = sim.StepTick().Where(m => m.PlayerId == players[0].Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault()
                           ?? sim.StepTick().Where(m => m.PlayerId == players[0].Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            var raidBossMob = raidSnap.Monsters.First();
            foreach (var p in players)
            {
                p.Record.X = raidBossMob.X;
                p.Record.Y = raidBossMob.Y;
            }

            sim.EnqueueCommand(players[0].Record.Id, new InteractIntent());
            var startOut = sim.StepTick();
            var initialBattle = startOut.Where(m => m.PlayerId == players[0].Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(initialBattle);
            Assert.NotNull(initialBattle.Battle.BossState);
            Assert.Equal(3, initialBattle.Battle.BossState.TotalPhases);

            var battleId = initialBattle.Battle.BattleId;
            for (var i = 1; i < players.Length; i++)
            {
                sim.EnqueueCommand(players[i].Record.Id, new JoinBattleIntent(battleId));
            }
            sim.StepTick();

            var sawTelegraph = false;
            var sawInterruptLog = false;
            var maxPhaseSeen = 1;
            BattleEndedMessage? raidEnded = null;

            for (var t = 0; t < 1800 && raidEnded is null; t++)
            {
                var tickOut = sim.StepTick();

                var battleSnaps = tickOut.Select(m => m.Message).OfType<BattleStateMessage>().Select(m => m.Battle).ToList();
                var latestSnap = battleSnaps.LastOrDefault();
                var telegraphCasterId = latestSnap?.ActiveTelegraph?.CasterId;
                if (telegraphCasterId is not null)
                {
                    sawTelegraph = true;
                    // Toda a equipe reage ao Telegraph com [0] BattleActionType.Interrupt!
                    foreach (var p in players)
                    {
                        sim.EnqueueCommand(p.Record.Id, new BattleActionIntent(battleId, BattleActionType.Interrupt, telegraphCasterId, ClearQueue: true));
                    }
                }

                foreach (var bSnap in battleSnaps)
                {
                    if (bSnap.BossState is not null && bSnap.BossState.CurrentPhase > maxPhaseSeen)
                        maxPhaseSeen = bSnap.BossState.CurrentPhase;

                    if (bSnap.RecentLog.Any(l =>
                            l.Contains("[INTERROMPIDO!]", StringComparison.OrdinalIgnoreCase) ||
                            l.Contains("quebrou a conjuração", StringComparison.OrdinalIgnoreCase)))
                        sawInterruptLog = true;
                }

                if (telegraphCasterId is null && t % 8 == 0)
                {
                    foreach (var p in players)
                    {
                        sim.EnqueueCommand(p.Record.Id, new BattleActionIntent(battleId, BattleActionType.Attack, null));
                    }
                }

                raidEnded ??= tickOut.Where(m => m.PlayerId == players[0].Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            Assert.NotNull(raidEnded);
            Assert.Equal(BattleOutcome.AlliesWon, raidEnded.Outcome);
            Assert.True(maxPhaseSeen >= 2, $"Esperava múltiplas fases do Raid Boss, máximo visto: {maxPhaseSeen}");
            Assert.True(sawTelegraph, "Raid Boss deve conjurar ao menos um Telegraph visível!");
            Assert.True(sawInterruptLog, "Jogador deve conseguir interromper Telegraph de Raid Boss com BattleActionType.Interrupt!");

            // Todos os 4 participantes receberam Loot Mítico e raid_progress persistido atomicamente no SQLite!
            foreach (var p in players)
            {
                Assert.Contains(p.Record.Inventory, i => i.Rarity == ItemRarity.Mitico && i.GrantedSkill is not null);
                var progress = db.LoadPlayerRaidProgress(p.Record.Id);
                var cinzas = progress.Single(r => r.RaidId == "raid_cinzas_40");
                Assert.Equal(1, cinzas.ClearsCount);
                Assert.True(cinzas.BestClearSeconds >= 1);
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void BalanceAudit_Level1To100ProgressionAndPowerBudgetScaleSmoothly()
    {
        var classes = ClassCatalog.LoadDefault();
        Assert.Equal(36, classes.All.Count);

        var prevXp = 0;
        var prevHp = 0;
        var prevBudget = 0.0;

        for (var level = 1; level <= 100; level++)
        {
            var xpReq = StatsCalculator.XpRequiredForNextLevel(level);
            Assert.True(xpReq > prevXp, $"Curva de XP deve ser estritamente crescente no Lv.{level}");
            prevXp = xpReq;

            // Simula alocação balanceada de +1 stat por nível distribuída entre os 6 stats
            var extraPerStat = (level - 1) / 6;
            var stats = new PrimaryStats(
                8 + extraPerStat,
                8 + extraPerStat,
                7 + extraPerStat,
                7 + extraPerStat,
                8 + extraPerStat,
                7 + extraPerStat);
            var derived = StatsCalculator.CalculateDerived(level, stats);

            Assert.True(derived.MaxHp > prevHp);
            Assert.InRange(derived.CritChance, 0.03, 0.65);
            Assert.InRange(derived.EvadeChance, 0.02, 0.55);
            Assert.True(derived.AtbRatePerTick > 0 && !double.IsNaN(derived.AtbRatePerTick));
            prevHp = derived.MaxHp;

            var budget = PowerBudgetValidator.MaxBudgetForLevel(level);
            Assert.True(budget >= prevBudget);
            prevBudget = budget;
        }

        // Loot Mítico de Lv 100 gera stats válidos e skill DSL
        var mythic100 = ProceduralItemGenerator.CreateMythicRaidDrop(100, "da Convergencia Mitica", new Random(100));
        Assert.Equal(ItemRarity.Mitico, mythic100.Rarity);
        Assert.NotNull(mythic100.GrantedSkill);
        Assert.True(mythic100.BasePrice > 1000);
    }

    [Fact]
    public void LoadTest_TwentyConcurrentPlayersAndAsyncAiQueueStayWellUnder20HzTickBudget()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var dispatcher = new AiJobDispatcher();
            var sim = new WorldSimulation(db, classes, dispatcher, mapSeed: 1337, rngSeed: 101);

            var players = new List<ConnectedPlayer>();
            for (var i = 1; i <= 20; i++)
            {
                var cls = classes.All[i % classes.All.Count].Id;
                var (p, _) = sim.ConnectPlayer($"StressHero_{i:00}", cls);
                players.Add(p);
            }

            Assert.Equal(20, sim.OnlinePlayerCount);

            // Dispara evento mundial ativo + 200 ticks (10 segundos simulados a 20 Hz) com comandos simultâneos e fila de IA
            sim.TriggerWorldEvent(WorldEventType.TownInvasion);

            var sw = Stopwatch.StartNew();
            const int totalTicks = 200;
            for (var tick = 0; tick < totalTicks; tick++)
            {
                foreach (var p in players)
                {
                    if (tick % 4 == 0)
                        sim.EnqueueCommand(p.Record.Id, new MoveIntent((tick % 2 == 0) ? 1 : -1, 0));
                    if (tick == 10)
                        sim.EnqueueCommand(p.Record.Id, new NpcChatIntent("npc_aldo", "Como estao os precos da vila?"));
                    if (tick % 25 == 0)
                        sim.EnqueueCommand(p.Record.Id, new ChatSendIntent($"Ping {tick}", ChatChannel.Local));
                }

                sim.StepTick();
            }
            sw.Stop();

            var avgTickMs = sw.Elapsed.TotalMilliseconds / totalTicks;
            // Orçamento do servidor autoritativo 20 Hz é 50 ms por tick; com 20 jogadores + IA assíncrona deve ficar muito abaixo!
            Assert.True(avgTickMs < 25.0, $"Tick médio ({avgTickMs:F2}ms) ultrapassou margem segura de 25ms (< 50ms orçamento 20 Hz)!");
        }
        finally
        {
            CleanupDir(dir);
        }
    }
}
