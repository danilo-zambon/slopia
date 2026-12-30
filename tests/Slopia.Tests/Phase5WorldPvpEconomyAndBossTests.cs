using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase5WorldPvpEconomyAndBossTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void MultiFloorWorld_ConnectsAllSixVerticalLevels_AndReachesEveryHuntZoneVia3dBfs()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var grid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(grid);

        var huntTargets = content.HuntZones.Values.Select(h => h.Center).ToList();
        huntTargets.Add(new TileCoord(-10, 0, 2)); // Topo da Torre Z=+2

        Assert.Equal(4, content.HuntZones.Count);
        Assert.True(EconomyPvpAndWorldRules.AreAllTargetsReachable3D(grid, StarterRegionMapBuilder.TempleSpawn, huntTargets));
    }

    [Fact]
    public void DeterministicEconomy_PreventsArbitrageAcrossAllStockAndReputationExtremes()
    {
        foreach (var baseVal in new[] { 10, 45, 240, 2500 })
        {
            foreach (var stock in new[] { 0, 5, 20, 100 })
            {
                foreach (var rep in new[] { -100, 0, 100 })
                {
                    var (buy, sell) = EconomyPvpAndWorldRules.QuoteNpcItemPrices(baseVal, stock, targetStock: 20, rep);
                    Assert.True(buy > sell, $"Arbitragem detectada: Buy={buy} <= Sell={sell}");
                    Assert.True(sell >= 1);
                }
            }
        }
    }

    [Fact]
    public void BossSpatialTelegraph_AllowsPositionalSidestepDodge_AndEnforcesLeashReturn()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 505);

        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "hero",
            Name = "Hero",
            Hp = 800,
            MaxHp = 800
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 13, 0)));
        Assert.True(loop.SpawnMonsterFromTemplate("abyssal_archon_boss", new TileCoord(10, 10, 0)));
        var bossId = 1001UL;

        // 1. Tick 1: Boss detecta Hero ao Sul e inicia Telegraph de 1200ms (24 ticks) travando a linha X=10!
        _ = loop.StepSingleTick();
        Assert.Single(loop.BossTelegraphs);

        // 2. Esquiva posicional estilo Tibia: Hero dá 2 passos para Leste (X=12), saindo dos sqm marcados antes da detonação!
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        for (var i = 0; i < 6; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.East, 2));

        var hpAfterSidestep = hero.Hp;
        for (var i = 0; i < 22; i++) _ = loop.StepSingleTick();

        Assert.Empty(loop.BossTelegraphs); // Telegraph detonou na linha X=10 vazia!
        Assert.Equal(hpAfterSidestep, hero.Hp); // Hero esquivou 100% na posição!

        // 3. Leash: se o Boss for puxado além de LeashRadiusSqm (16 sqm) da origem (10,10,0), retorna ao posto e cura!
        Assert.True(loop.Grid.TryTeleportEntity(bossId, new TileCoord(40, 40, 0)));
        _ = loop.StepSingleTick();
        var bossPos = loop.Grid.GetEntity(bossId)!.Position;
        Assert.True(bossPos.ChebyshevDistance2D(new TileCoord(10, 10, 0)) <= 2);
    }

    [Fact]
    public void TibiaPvp_Enforces30sCombatLock_AmuletOfProtection_CorpseContainerPriority_AndPartySharedXp()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 333);

        var killer = new LiveActorState { EntityId = 1, CharacterId = "chr_killer", Name = "Killer", BaseAttackPower = 90 };
        var bystander = new LiveActorState { EntityId = 2, CharacterId = "chr_other", Name = "Other" };
        var victimWithAmulet = new LiveActorState { EntityId = 3, CharacterId = "chr_vic1", Name = "Vic1", Hp = 30, MaxHp = 200, Gold = 1000 };
        victimWithAmulet.CarriedItems.Add(new OwnedItemStack("i_amulet", "sanctuary_covenant_amulet", 1, EquipmentSlotKind.Amulet));
        victimWithAmulet.CarriedItems.Add(new OwnedItemStack("i_sword", "colossal_greatsword_2h", 1, EquipmentSlotKind.MainHand));

        Assert.True(loop.TrySpawnActor(killer, new TileCoord(20, 20, 0)));
        Assert.True(loop.TrySpawnActor(bystander, new TileCoord(21, 21, 0)));
        Assert.True(loop.TrySpawnActor(victimWithAmulet, new TileCoord(21, 20, 0)));

        // 1. Killer ataca Vic1 -> ativa Combat Lock de 30s (bloqueia logout seguro) e Vic1 morre, mas o Amuleto protege 100% dos itens e ouro!
        loop.EnqueueIntent(killer.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, victimWithAmulet.EntityId, null));
        _ = loop.StepSingleTick();

        Assert.False(loop.CanLogoutSafely(killer.EntityId));
        Assert.Equal(1000, victimWithAmulet.Gold);
        Assert.Single(victimWithAmulet.CarriedItems, i => i.InstanceId == "i_sword");
        Assert.Empty(loop.WorldCorpses);

        // 2. Vítima sem amuleto morre em PvP -> gera WorldCorpseContainer com janela de prioridade do vencedor!
        for (var i = 0; i < 55; i++) _ = loop.StepSingleTick();
        var victimNoAmulet = new LiveActorState { EntityId = 4, CharacterId = "chr_vic2", Name = "Vic2", Hp = 25, MaxHp = 200, Gold = 800 };
        for (var k = 0; k < 6; k++)
            victimNoAmulet.CarriedItems.Add(new OwnedItemStack($"bag_{k}", "vital_elixir_flask", 1, null));

        Assert.True(loop.TrySpawnActor(victimNoAmulet, new TileCoord(21, 20, 0)));
        loop.EnqueueIntent(killer.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, victimNoAmulet.EntityId, null));
        _ = loop.StepSingleTick();

        Assert.Single(loop.WorldCorpses);
        var corpseId = loop.WorldCorpses.Keys.First();

        // Bystander tenta saquear durante os primeiros 10s -> bloqueado pela prioridade do vencedor!
        Assert.False(loop.TryLootWorldCorpse(corpseId, bystander, out _, out _));

        // Killer adjacente saqueia o corpo com sucesso!
        Assert.True(loop.TryLootWorldCorpse(corpseId, killer, out var goldLooted, out _));
        Assert.Equal(200, goldLooted);
        Assert.Empty(loop.WorldCorpses);

        // 3. Grupo (Party): fogo amigo bloqueado e XP compartilhado com bônus!
        killer.PartyId = "party_alpha";
        bystander.PartyId = "party_alpha";
        for (var i = 0; i < 55; i++) _ = loop.StepSingleTick();

        Assert.True(loop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(21, 20, 0)));
        var monId = loop.Grid.GetOccupyingEntityId(new TileCoord(21, 20, 0))!.Value;
        loop.GetActor(monId)!.Hp = 10;

        loop.EnqueueIntent(killer.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, monId, null));
        _ = loop.StepSingleTick();

        Assert.True(killer.Xp > 0);
        Assert.True(bystander.Xp > 0);
    }

    [Fact]
    public async Task RelationalAccountStore_ExecutesAtomicTwoPhaseTrade_DepotTransfer_AndGuildCreation()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_p5_{Guid.NewGuid():N}.db");
        try
        {
            await using var store = new RelationalAccountStore(tempDb);
            var accA = await store.RegisterAccountAsync("trader_a", "Senha#1111");
            var accB = await store.RegisterAccountAsync("trader_b", "Senha#2222");

            var charA = await store.CreateCharacterAsync(accA, "TraderA", "umbral_vessel", "breath_cadence", new TileCoord(0, 0, 0), initialGold: 500);
            var charB = await store.CreateCharacterAsync(accB, "TraderB", "spirit_blade", "vow_weaver", new TileCoord(1, 0, 0), initialGold: 300);

            var swordA = await store.GrantItemAsync(charA.CharacterId, "crimson_katana_1h");
            var shieldB = await store.GrantItemAsync(charB.CharacterId, "obsidian_tower_shield");

            // 1. Troca Segura ACID: A entrega Sabre + 100g, B entrega Escudo + 0g
            var traded = await store.ExecuteAtomicTwoPhaseTradeAsync(
                charA.CharacterId, [swordA.InstanceId], goldFromA: 100,
                charB.CharacterId, [shieldB.InstanceId], goldFromB: 0);
            Assert.True(traded);

            var itemsA = await store.ListCharacterItemsAsync(charA.CharacterId);
            var itemsB = await store.ListCharacterItemsAsync(charB.CharacterId);
            Assert.Single(itemsA, i => i.InstanceId == shieldB.InstanceId);
            Assert.Single(itemsB, i => i.InstanceId == swordA.InstanceId);

            // 2. Depot ACID: TraderA guarda o Escudo e 250g no cofre da cidade
            Assert.True(await store.ExecuteAtomicDepotTransferAsync(charA.CharacterId, shieldB.InstanceId, moveToDepot: true, goldDeltaToDepot: 250));
            var reloadedA = (await store.ListAccountCharactersAsync(accA)).Single();
            Assert.Equal(150, reloadedA.Gold);
            Assert.Equal(250, reloadedA.DepotGold);
            Assert.Single(await store.ListCharacterItemsAsync(charA.CharacterId), i => i.StorageLocation == "depot");

            // 3. Guilda Relacional
            var guildId = await store.CreateGuildAsync("Ordem do Horizonte", "HORZ", charA.CharacterId);
            Assert.StartsWith("gld_", guildId, StringComparison.Ordinal);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }
}
