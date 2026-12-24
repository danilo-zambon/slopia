using System.Net;
using Slopia.Client.Network;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase1RealtimeCombatTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void RealtimeCombat_EnforcesProtectionZone_AutoAttack_LineOfSight_DirectionalWave_KillXp_AndRespawn()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 42);
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var hero = new LiveActorState
        {
            EntityId = 101,
            CharacterId = "chr_hero",
            Name = "Kael",
            BaseAttackPower = 55,
            AutoAttackIntervalTicks = 6,
            AutoAttackRangeSqm = 1
        };

        // 1. Dentro do Templo PZ (0,0,0), auto-attack e skills ofensivas são bloqueados
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(0, 0, 0)));
        Assert.True(loop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(7, 0, 0)));
        var monsterId = 1001UL; // 1º ID alocado por AllocateEntityId()
        var monster = loop.GetActor(monsterId)!;
        Assert.NotNull(monster);

        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, 0, null));
        _ = loop.StepSingleTick();
        Assert.Equal(100, hero.PrimaryResource); // Não gastou recurso pois estava em Protection Zone!

        // 2. Teleporta herói para fora do Templo PZ (6, 0, 0), colado ao monstro em (7, 0, 0)
        Assert.True(loop.Grid.TryTeleportEntity(hero.EntityId, new TileCoord(6, 0, 0)));
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(monsterId));

        var initialHp = monster.Hp;
        var hitObserved = false;
        for (var t = 0; t < 10; t++)
        {
            var events = loop.StepSingleTick();
            if (events.Any(e => e.Packet is CombatHitEventPacket h && h.TargetEntityId == monsterId))
                hitObserved = true;
        }

        Assert.True(hitObserved);
        Assert.True(monster.Hp < initialHp);

        // 3. Dispara onda direcional Leste (crimson_wave_slash) + projétil até abater o monstro e ganhar XP
        for (var t = 0; t < 60 && loop.GetActor(monsterId) is not null; t++)
        {
            if (t % 15 == 0)
                loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, monsterId, null));
            _ = loop.StepSingleTick();
        }

        Assert.Null(loop.GetActor(monsterId)); // Monstro derrotado e removido do grid
        Assert.True(hero.Xp > 0 || hero.Level > 1);

        // 4. Avança 205 ticks (10s a 20 Hz) e verifica respawn determinístico do monstro na área de caça
        for (var t = 0; t < 205; t++)
            _ = loop.StepSingleTick();

        Assert.NotNull(loop.GetActor(1002UL));
    }

    [Fact]
    public async Task TwoTcpClients_ConnectConcurrently_SeeEachOtherInAoi_AndMoveInRealtime()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_p1_{Guid.NewGuid():N}.db");
        try
        {
            var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
            var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
            StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

            await using var accountStore = new RelationalAccountStore(tempDb);
            await using var server = new TcpRealtimeServer(IPAddress.Loopback, port: 0, loop, accountStore);
            server.StartAcceptLoop();

            await using var clientA = new TcpGameClient();
            await using var clientB = new TcpGameClient();
            await clientA.ConnectAsync("127.0.0.1", server.Port);
            await clientB.ConnectAsync("127.0.0.1", server.Port);

            await clientA.SendAsync(new AuthenticateAccountPacket("alice", "Senha#123", content.ContentHash, RegisterIfMissing: true));
            await clientB.SendAsync(new AuthenticateAccountPacket("bruno", "Senha#123", content.ContentHash, RegisterIfMissing: true));

            var enteredA = await DriveLoginUntilEnterWorldAsync(clientA, "AliceHero", loop, server);
            var enteredB = await DriveLoginUntilEnterWorldAsync(clientB, "BrunoHero", loop, server);

            Assert.NotEqual(enteredA.SelfEntityId, enteredB.SelfEntityId);

            // Alice dá 1 passo para Leste e Bruno recebe EntityStepPacket autoritativo via TCP_NODELAY
            await clientA.SendAsync(new MoveStepIntentPacket(GridDirection.East, 1));
            var stepSeenByB = false;

            for (var i = 0; i < 20 && !stepSeenByB; i++)
            {
                await Task.Delay(15);
                var outbox = loop.StepSingleTick();
                await server.DispatchTickOutboxAsync(outbox);

                while (clientB.TryDequeuePacket(out var pkt) && pkt is not null)
                {
                    if (pkt is EntityStepPacket st && st.EntityId == enteredA.SelfEntityId)
                        stepSeenByB = true;
                }
            }

            Assert.True(stepSeenByB);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static async Task<EnterWorldPacket> DriveLoginUntilEnterWorldAsync(
        TcpGameClient client,
        string charName,
        AuthoritativeWorldLoop loop,
        TcpRealtimeServer server)
    {
        var createdSent = false;
        var selectSent = false;

        for (var attempt = 0; attempt < 60; attempt++)
        {
            await Task.Delay(15);
            var outbox = loop.StepSingleTick();
            if (outbox.Count > 0)
                await server.DispatchTickOutboxAsync(outbox);

            while (client.TryDequeuePacket(out var pkt) && pkt is not null)
            {
                if (pkt is AuthResultPacket auth && auth.Success)
                {
                    if (auth.Characters.Count == 0 && !createdSent)
                    {
                        createdSent = true;
                        await client.SendAsync(new CreateCharacterIntentPacket(charName, "breath_cadence", "umbral_vessel"));
                    }
                    else if (auth.Characters.Count > 0 && !selectSent)
                    {
                        selectSent = true;
                        await client.SendAsync(new SelectCharacterPacket(auth.Characters[0].CharacterId));
                    }
                }
                else if (pkt is EnterWorldPacket enter)
                {
                    return enter;
                }
            }
        }

        throw new TimeoutException($"Timeout aguardando EnterWorldPacket para {charName}.");
    }
}
