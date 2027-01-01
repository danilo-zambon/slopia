using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;
using Xunit;

namespace Slopia.Tests;

public sealed class InfiniteTibiaWorldAndWaystonesTests
{
    private static ImmutableWorldContent LoadRealContent()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var dataPath = Path.Combine(dir.FullName, "data");
            if (File.Exists(Path.Combine(dataPath, "i18n", "pt-BR.json")))
                return ContentBundleCompiler.LoadFromDirectory(dataPath);
        }
        throw new DirectoryNotFoundException("Diretório 'data/' não encontrado para os testes.");
    }

    [Fact]
    public void SeedDeterminism_SeamlessBorders_AndCapitalZonesPreservedAcrossAnySeed()
    {
        var content = LoadRealContent();
        var seedA1 = GlobalWorldNoiseField.ParseOrHashSeed("slopia-infinito-2027");
        var seedA2 = GlobalWorldNoiseField.ParseOrHashSeed("slopia-infinito-2027");
        var seedB = GlobalWorldNoiseField.ParseOrHashSeed("outra-seed-qualquer");

        Assert.Equal(seedA1, seedA2);
        Assert.NotEqual(seedA1, seedB);

        var grid1 = new WorldGrid3D();
        var grid2 = new WorldGrid3D();
        var reg1 = InfiniteTibiaRegionGenerator.GenerateRegion(grid1, content, seedA1, new MacroRegionCoord(0, 0));
        var reg2 = InfiniteTibiaRegionGenerator.GenerateRegion(grid2, content, seedA2, new MacroRegionCoord(0, 0));

        // 100% determinístico para mesma seed
        Assert.Equal(reg1.City.Name, reg2.City.Name);
        Assert.Equal(reg1.Hunts.Count, reg2.Hunts.Count);
        Assert.Equal(reg1.Dungeons.Count, reg2.Dungeons.Count);
        for (var i = 0; i < reg1.Hunts.Count; i++)
        {
            Assert.Equal(reg1.Hunts[i].Title, reg2.Hunts[i].Title);
            Assert.Equal(reg1.Hunts[i].Focus, reg2.Hunts[i].Focus);
            Assert.Equal(reg1.Hunts[i].MonsterTemplateIds, reg2.Hunts[i].MonsterTemplateIds);
        }

        // Seed diferente gera mundo diferente (Macro-Região (1, 0) tem cidade/hunts distintas)
        var gridDiff = new WorldGrid3D();
        var regEastA = InfiniteTibiaRegionGenerator.GenerateRegion(grid1, content, seedA1, new MacroRegionCoord(1, 0));
        var regSouthA = InfiniteTibiaRegionGenerator.GenerateRegion(grid1, content, seedA1, new MacroRegionCoord(0, 1));
        var regEastB = InfiniteTibiaRegionGenerator.GenerateRegion(gridDiff, content, seedB, new MacroRegionCoord(1, 0));
        Assert.NotEqual(regEastA.City.Name, regEastB.City.Name);

        // Costura 100% sem falha nas bordas Leste (X=127 <-> X=128) e Sul (Y=127 <-> Y=128)
        var eastAnchorY = GlobalWorldNoiseField.GetSharedVerticalRoadAnchorY(seedA1, 0, 0);
        var southAnchorX = GlobalWorldNoiseField.GetSharedHorizontalRoadAnchorX(seedA1, 0, 0);
        for (var off = -1; off <= 1; off++)
        {
            Assert.True(grid1.IsWalkableTerrain(new TileCoord(127, eastAnchorY + off, 0)),
                $"Borda Leste (127,{eastAnchorY + off}) deve ser estrada caminhável!");
            Assert.True(grid1.IsWalkableTerrain(new TileCoord(128, eastAnchorY + off, 0)),
                $"Borda Leste adjacente (128,{eastAnchorY + off}) deve emendar sem costura!");

            Assert.True(grid1.IsWalkableTerrain(new TileCoord(southAnchorX + off, 127, 0)),
                $"Borda Sul ({southAnchorX + off},127) deve ser estrada caminhável!");
            Assert.True(grid1.IsWalkableTerrain(new TileCoord(southAnchorX + off, 128, 0)),
                $"Borda Sul adjacente ({southAnchorX + off},128) deve emendar sem costura!");
        }

        // Capital (0,0) preserva Arena de Treino, Área de Comércio e Waystone da Capital em qualquer seed!
        Assert.Equal(TerrainTileKind.TeleportPortal, grid1.GetTerrain(WorldZonesAndTradeLayout.TempleToTrainingPortal));
        Assert.Equal(TerrainTileKind.TeleportPortal, grid1.GetTerrain(WorldZonesAndTradeLayout.TempleToTradePortal));
        Assert.Equal(TerrainTileKind.TeleportPortal, grid1.GetTerrain(WorldZonesAndTradeLayout.TrainingReturnPortal));
        Assert.Equal(TerrainTileKind.TeleportPortal, grid1.GetTerrain(WorldZonesAndTradeLayout.TradeReturnPortal));
        Assert.Equal(TilePropKind.Waystone, grid1.GetRichCell(reg1.City.CityWaystone.Position).Prop);
        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
            foreach (var ct in stall.CounterTiles)
                Assert.Equal(TerrainTileKind.ShopCounter, grid1.GetTerrain(ct));

        // Cidades regionais possuem Waystone própria!
        Assert.Equal(TilePropKind.Waystone, grid1.GetRichCell(regEastA.City.CityWaystone.Position).Prop);
        Assert.Equal(TilePropKind.Waystone, grid1.GetRichCell(regSouthA.City.CityWaystone.Position).Prop);
    }

    [Fact]
    public void LargeTibiaHunts_StrictVarietyAndFocusDistribution_InfiniteScaling_AndExactOneHourBoss()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        var seed = GlobalWorldNoiseField.ParseOrHashSeed("grind-tibia-hunts");
        world.EnableInfiniteWorldV3(seed);

        // Gera 12 Macro-Regiões cobrindo Anéis 0, 1, 2, 3 e 5 (60+ hunts!)
        MacroRegionCoord[] sampleCoords =
        [
            new(0, 0), new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
            new(1, 1), new(2, 0), new(-2, 1), new(2, -2), new(3, 0),
            new(0, 3), new(5, 0)
        ];

        var allHunts = new List<InfiniteHuntSpec>();
        foreach (var rc in sampleCoords)
        {
            var reg = world.EnsureMacroRegionLoaded(rc);
            Assert.InRange(reg.Hunts.Count, 4, 6);
            Assert.InRange(reg.Dungeons.Count, 1, 2);
            allHunts.AddRange(reg.Hunts);
        }

        Assert.True(allHunts.Count >= 50, $"Esperava >= 50 hunts na amostra, obteve {allHunts.Count}.");

        var singleSpecies = 0;
        var singleFocus = 0;
        var dualFocus = 0;
        var hasXp = false;
        var hasGold = false;
        var hasLoot = false;

        foreach (var h in allHunts)
        {
            // Tamanho grande e multi-andar
            Assert.InRange(h.ExtentSqm, 64, 96);
            Assert.True(h.FloorCount >= 2, $"Hunt '{h.Title}' deve ser multi-andar estilo Tibia.");
            Assert.True(h.Spawns.Count >= 35, $"Hunt '{h.Title}' deve ter alta densidade de grind (>=35 spawns, teve {h.Spawns.Count}).");

            // Regra estrita: no máximo 1..3 variedades de monstros!
            Assert.InRange(h.MonsterTemplateIds.Count, 1, 3);
            if (h.MonsterTemplateIds.Count == 1)
                singleSpecies++;

            // Regra estrita de foco (1 ou 2 focos; 1 é a grande maioria!)
            var isDual = h.Focus is HuntRewardFocusKind.XpAndGold or HuntRewardFocusKind.XpAndLoot or HuntRewardFocusKind.GoldAndLoot;
            if (isDual) dualFocus++; else singleFocus++;
            if (h.Focus == HuntRewardFocusKind.Xp) hasXp = true;
            if (h.Focus == HuntRewardFocusKind.Gold) hasGold = true;
            if (h.Focus == HuntRewardFocusKind.Loot) hasLoot = true;
        }

        Assert.True(singleSpecies > allHunts.Count * 0.45,
            $"Hunts de 1 única variedade devem ser a maioria ({singleSpecies}/{allHunts.Count}).");
        Assert.True(singleFocus > dualFocus * 3,
            $"Hunts de 1 foco devem dominar amplamente sobre 2 focos ({singleFocus} vs {dualFocus}).");
        Assert.True(hasXp && hasGold && hasLoot, "Todas as 3 especializações (XP, Ouro, Loot) devem existir.");

        // Escalonamento infinito de nível além de Nv. 100 e Nv. 500!
        var ring0 = world.LoadedMacroRegions[new MacroRegionCoord(0, 0)];
        var ring2 = world.LoadedMacroRegions[new MacroRegionCoord(2, 0)];
        var ring5 = world.LoadedMacroRegions[new MacroRegionCoord(5, 0)];
        Assert.True(ring0.LevelMax <= 30);
        Assert.True(ring2.LevelMax > 100, $"Anel 2 deve passar de Nv.100 (foi {ring2.LevelMax}).");
        Assert.True(ring5.LevelMin > 500, $"Anel 5 deve passar de Nv.500 (foi {ring5.LevelMin}).");

        // Boss da Hunt em exatamente 1 hora (3600s = 72.000 ticks), sem acumular duplicata!
        var firstHunt = ring0.Hunts[0];
        var scheduledDue = world.HuntBossNextSpawnTicks[firstHunt.HuntId];
        Assert.Equal(72_000UL, scheduledDue);
        Assert.False(world.ActiveHuntBossEntities.ContainsKey(firstHunt.HuntId));

        // Avança até tick 71.980 -> Boss ainda NÃO spawnou!
        while (world.CurrentTick < 71_980UL)
            world.StepSingleTick();
        Assert.False(world.ActiveHuntBossEntities.ContainsKey(firstHunt.HuntId));

        // Avança cruzando tick 72.000 -> Boss de 1h spawna exatamente no prazo!
        while (world.CurrentTick < 72_020UL)
            world.StepSingleTick();
        Assert.True(world.ActiveHuntBossEntities.TryGetValue(firstHunt.HuntId, out var spawnedBossId));
        var bossActor = world.GetActor(spawnedBossId);
        Assert.NotNull(bossActor);
        Assert.True(bossActor!.IsHuntOneHourBoss);
        Assert.Equal(firstHunt.BossLevel, bossActor.Level);

        // Avançar mais ticks com o boss vivo NÃO gera 2º boss na mesma hunt!
        for (var i = 0; i < 40; i++)
            world.StepSingleTick();
        Assert.Equal(spawnedBossId, world.ActiveHuntBossEntities[firstHunt.HuntId]);

        // Matar o Boss de 1h reinicia o cronômetro para EXATAMENTE +72.000 ticks (1h exata)!
        var killer = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_boss_slayer",
            Name = "Slayer",
            Level = 200,
            MaxHp = 50_000,
            Hp = 50_000,
            BaseAttackPower = 999_999,
            AutoAttackRangeSqm = 6,
            Chase = ChaseMode.Chase
        };
        var bossPos = world.GetActorPosition(spawnedBossId)!.Value;
        Assert.True(world.TrySpawnActor(killer, new TileCoord(bossPos.X, bossPos.Y + 1, bossPos.Z)));
        bossActor.Hp = 1;
        world.EnqueueIntent(killer.EntityId, new SetTargetIntentPacket(spawnedBossId));
        for (var i = 0; i < 45 && world.GetActor(spawnedBossId) is not null; i++)
            world.StepSingleTick();

        Assert.Null(world.GetActor(spawnedBossId));
        Assert.False(world.ActiveHuntBossEntities.ContainsKey(firstHunt.HuntId));
        var nextScheduled = world.HuntBossNextSpawnTicks[firstHunt.HuntId];
        Assert.InRange(nextScheduled, world.CurrentTick + 71_950UL, world.CurrentTick + 72_000UL);
    }

    [Fact]
    public async Task Waystones_AutoUnlockByProximity_SqliteV12Persistence_AndDistantRegionTeleport()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        var seed = GlobalWorldNoiseField.ParseOrHashSeed("waystones-test-seed");
        var reg0 = world.EnableInfiniteWorldV3(seed);
        var regEast = world.EnsureMacroRegionLoaded(new MacroRegionCoord(1, 0));

        var player = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_ws_explorer",
            Name = "Explorer",
            Level = 30,
            MaxHp = 1000,
            Hp = 1000
        };
        var spawnOut = new List<OutboundEnvelope>();
        Assert.True(world.TrySpawnActor(player, StarterRegionMapBuilder.TempleSpawn, 4, spawnOut));

        // 1. Capital Waystone já começa desbloqueada!
        Assert.True(player.UnlockedWaystones.ContainsKey(reg0.City.CityWaystone.WaystoneId));
        Assert.Contains(spawnOut, e => e.Packet is WaystoneListSyncPacket);
        Assert.Contains(spawnOut, e => e.Packet is WorldLandmarksSyncPacket);

        // 2. Aproximar-se <= 4 SQMs da Waystone da Dungeon da Região (0,0) desbloqueia automaticamente!
        var dngWs = reg0.Dungeons[0].EntranceWaystone;
        Assert.False(player.UnlockedWaystones.ContainsKey(dngWs.WaystoneId));
        var nearDngTile = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(dngWs.Position.X, dngWs.Position.Y + 2, 0));
        Assert.True(world.Grid.TryTeleportEntity(player.EntityId, nearDngTile));

        var sawUnlockPacket = false;
        for (var i = 0; i < 10; i++)
        {
            var tickOut = world.StepSingleTick();
            if (tickOut.Any(e => e.TargetEntityId == player.EntityId && e.Packet is WaystoneListSyncPacket wl &&
                wl.UnlockedWaystones.Any(w => w.WaystoneId == dngWs.WaystoneId)))
            {
                sawUnlockPacket = true;
            }
        }
        Assert.True(player.UnlockedWaystones.ContainsKey(dngWs.WaystoneId));
        Assert.True(sawUnlockPacket);

        // 3. Aproximar-se da Waystone da Cidade Leste (Região 1,0) desbloqueia também!
        var eastCityWs = regEast.City.CityWaystone;
        var nearEast = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, eastCityWs.ArrivalTile);
        Assert.True(world.Grid.TryTeleportEntity(player.EntityId, nearEast));
        for (var i = 0; i < 10; i++) world.StepSingleTick();
        Assert.True(player.UnlockedWaystones.ContainsKey(eastCityWs.WaystoneId));

        // 4. Opção 2.A: Tentar teleportar Waystone -> Waystone estando LONGE de qualquer Waystone física é BLOQUEADO!
        var farSpot = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(regEast.City.Bounds.MaxX + 20, regEast.City.TempleSpawn.Y, 0));
        Assert.True(world.Grid.TryTeleportEntity(player.EntityId, farSpot));
        world.EnqueueIntent(player.EntityId, new TeleportToWaystoneIntentPacket(dngWs.WaystoneId));
        var blockedOut = world.StepSingleTick();
        Assert.Contains(blockedOut, e => e.TargetEntityId == player.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("Waystone"));
        Assert.Equal(farSpot, world.GetActorPosition(player.EntityId));

        // 5. Opção 2.A: Atalho "Retornar à Capital" funciona de longe e entra em cooldown depois!
        world.EnqueueIntent(player.EntityId, new TeleportToWaystoneIntentPacket(reg0.City.CityWaystone.WaystoneId, IsReturnToCapitalShortcut: true));
        world.StepSingleTick();
        var afterCapPos = world.GetActorPosition(player.EntityId)!.Value;
        Assert.True(afterCapPos.ChebyshevDistance2D(reg0.City.CityWaystone.Position) <= 4);

        // Tentar usar o atalho novamente imediatamente é bloqueado pelo cooldown!
        world.EnqueueIntent(player.EntityId, new TeleportToWaystoneIntentPacket(reg0.City.CityWaystone.WaystoneId, IsReturnToCapitalShortcut: true));
        var cdOut = world.StepSingleTick();
        Assert.Contains(cdOut, e => e.TargetEntityId == player.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("recarga"));

        // 6. Estando perto da Waystone da Capital (<= 4 SQMs), viajar para a Waystone da Cidade Leste funciona!
        world.EnqueueIntent(player.EntityId, new TeleportToWaystoneIntentPacket(eastCityWs.WaystoneId));
        world.StepSingleTick();
        var afterTpPos = world.GetActorPosition(player.EntityId)!.Value;
        Assert.True(afterTpPos.ChebyshevDistance2D(eastCityWs.Position) <= 4,
            $"Jogador deveria ter chegado perto de {eastCityWs.Position}, mas ficou em {afterTpPos}.");

        // 7. Persistência completa em SQLite v12!
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_v12_test_{Guid.NewGuid():N}.db");
        try
        {
            await using var db = new RelationalAccountStore(tempDb);
            var accId = await db.RegisterAccountAsync("ws_tester", "secret123");
            var created = await db.CreateCharacterAsync(accId, "WsHero", "breath_cadence", "umbral_vessel", StarterRegionMapBuilder.TempleSpawn);
            player.ClaimedChestNextEligibleUnixSec["dng_test_chest_1"] = 1_900_000_000L;

            var snap = world.CaptureCharacterPersistenceSnapshot(player.EntityId)! with { CharacterId = created.CharacterId };
            await db.PersistFullCharacterCheckpointAsync(snap);

            var reloaded = (await db.ListAccountCharactersAsync(accId)).Single();
            Assert.NotNull(reloaded.UnlockedWaystones);
            Assert.Contains(reloaded.UnlockedWaystones!, w => w.WaystoneId == reg0.City.CityWaystone.WaystoneId);
            Assert.Contains(reloaded.UnlockedWaystones!, w => w.WaystoneId == dngWs.WaystoneId);
            Assert.Contains(reloaded.UnlockedWaystones!, w => w.WaystoneId == eastCityWs.WaystoneId);
            Assert.NotNull(reloaded.ClaimedChestCooldowns);
            Assert.Equal(1_900_000_000L, reloaded.ClaimedChestCooldowns!["dng_test_chest_1"]);
        }
        finally
        {
            try { File.Delete(tempDb); } catch { }
        }
    }

    [Fact]
    public void Dungeons_GuardedChestsBlockedUntilGuardiansDie_CooldownReset_AndFinalBossGrandChest()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        long fakeNowUtc = 1_800_000_000L;
        world.UtcUnixSecondsProvider = () => fakeNowUtc;

        var reg0 = world.EnableInfiniteWorldV3(GlobalWorldNoiseField.ParseOrHashSeed("dungeon-chests-seed"));
        var dng = reg0.Dungeons[0];
        Assert.True(dng.FloorCount >= 3);
        Assert.Equal(1, dng.EntranceWaystone.Kind);
        Assert.True(dng.GuardedChests.Count >= 2);

        var minorChest = dng.GuardedChests.First(c => !c.IsBossChest);
        var bossChest = dng.GuardedChests.Single(c => c.IsBossChest);

        var hero = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_dng_raider",
            Name = "Raider",
            Level = 80,
            MaxHp = 50_000,
            Hp = 50_000,
            Gold = 0,
            BaseAttackPower = 999_999
        };
        var adjMinor = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(minorChest.Tile.X, minorChest.Tile.Y + 1, minorChest.Tile.Z));
        Assert.True(world.TrySpawnActor(hero, adjMinor));

        // 1. Tentar abrir Baú Protegido com guardiões vivos DEVE BLOQUEAR!
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(minorChest.Tile));
        var blockedMinorOut = world.StepSingleTick();
        Assert.Equal(0, hero.Gold);
        Assert.Contains(blockedMinorOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("protegido"));

        // 2. Despawna/elimina todos os guardiões vinculados ao baú menor -> agora o baú ABRE!
        var minorGuardians = world.GetActorsSnapshot()
            .Where(a => a.IsMonster && string.Equals(a.GuardedChestId, minorChest.ChestId, StringComparison.Ordinal))
            .ToList();
        Assert.True(minorGuardians.Count >= 3, $"Esperava >=3 guardiões no baú, achou {minorGuardians.Count}.");
        foreach (var g in minorGuardians)
            world.DespawnActor(g.EntityId);

        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(minorChest.Tile));
        var openedOut = world.StepSingleTick();
        Assert.True(hero.Gold > 0, "Abrir baú desbloqueado deve conceder ouro escalado!");
        Assert.True(hero.CarriedItems.Count >= 1, "Abrir baú desbloqueado deve conceder equipamento/poções!");
        Assert.Contains(openedOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("BAU PROTEGIDO"));

        // 3. Opção 3.B: Cooldown por personagem bloqueia reabertura imediata, e libera após passar o cooldown!
        var goldAfterFirst = hero.Gold;
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(minorChest.Tile));
        var cdBlockedOut = world.StepSingleTick();
        Assert.Equal(goldAfterFirst, hero.Gold);
        Assert.Contains(cdBlockedOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("Recarrega") ||
                                              (e.Packet is SystemLogMessagePacket log2 && log2.Message.Contains("disponivel em")));

        fakeNowUtc += minorChest.CooldownSeconds + 5;
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(minorChest.Tile));
        world.StepSingleTick();
        Assert.True(hero.Gold > goldAfterFirst, "Após expirar o cooldown (Opção 3.B), o baú deve poder ser saqueado novamente!");

        // 4. Câmara do Boss Final: Baú Supremo trancado enquanto Boss Final vivo, abre ao derrotar Boss Final!
        var adjBossChest = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(bossChest.Tile.X, bossChest.Tile.Y + 1, bossChest.Tile.Z));
        Assert.True(world.Grid.TryTeleportEntity(hero.EntityId, adjBossChest));
        var goldBeforeBossChest = hero.Gold;
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(bossChest.Tile));
        var blockedBossOut = world.StepSingleTick();
        Assert.Equal(goldBeforeBossChest, hero.Gold);
        Assert.Contains(blockedBossOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("Boss Final"));

        var finalBoss = world.GetActorsSnapshot().Single(a => a.IsDungeonFinalBoss && a.OwningDungeonId == dng.DungeonId);
        world.DespawnActor(finalBoss.EntityId);

        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(bossChest.Tile));
        var bossChestOut = world.StepSingleTick();
        Assert.True(hero.Gold > goldBeforeBossChest);
        Assert.Contains(bossChestOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("BAU SUPREMO"));

        // 5. Portal de Retorno Pós-Boss devolve o jogador à superfície (Z=0)!
        var adjPortal = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(dng.ExitPortalTile.X, dng.ExitPortalTile.Y + 1, dng.ExitPortalTile.Z));
        Assert.True(world.Grid.TryTeleportEntity(hero.EntityId, adjPortal));
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(dng.ExitPortalTile));
        world.StepSingleTick();
        var returnedPos = world.GetActorPosition(hero.EntityId)!.Value;
        Assert.Equal((sbyte)0, returnedPos.Z);
        Assert.True(returnedPos.ChebyshevDistance2D(dng.ExitSurfaceReturnTile) <= 4);
    }

    [Fact]
    public void PacketCodec_RoundTrips_WaystoneAndWorldLandmarkPackets()
    {
        var wsList = new WaystoneListSyncPacket(
            348078629001UL,
            "Capital Aurelia",
            OpenModalNow: true,
            ReturnCapitalCooldownSec: 120,
            [
                new WaystoneWireEntry("ws_city_0_0", "Capital Aurelia", 0, (byte)BiomeKind.Fields, 1, new TileCoord(0, -4, 0)),
                new WaystoneWireEntry("ws_dng_1_0_1", "Catacumbas de Kaldor", 1, (byte)BiomeKind.Desert, 55, new TileCoord(320, 44, 0))
            ]);
        var decWs = Assert.IsType<WaystoneListSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(wsList)));
        Assert.Equal(wsList.WorldSeed, decWs.WorldSeed);
        Assert.Equal(wsList.ActiveRegionName, decWs.ActiveRegionName);
        Assert.Equal(wsList.OpenModalNow, decWs.OpenModalNow);
        Assert.Equal(wsList.ReturnCapitalCooldownSec, decWs.ReturnCapitalCooldownSec);
        Assert.Equal(2, decWs.UnlockedWaystones.Count);
        Assert.Equal("ws_dng_1_0_1", decWs.UnlockedWaystones[1].WaystoneId);

        var tpIntent = new TeleportToWaystoneIntentPacket("ws_dng_1_0_1", new TileCoord(0, -4, 0), IsReturnToCapitalShortcut: false);
        var decTp = Assert.IsType<TeleportToWaystoneIntentPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(tpIntent)));
        Assert.Equal(tpIntent, decTp);

        var lm = new WorldLandmarksSyncPacket(
            "Bastiao de Kaldor",
            25,
            65,
            348078629001UL,
            [new WorldBannerWireEntry(2, new TileCoord(210, 90, 0), "[HUNT Nv.30-45] Cavernas", "Foco: XP / UPAR", "#66E5FF")]);
        var decLm = Assert.IsType<WorldLandmarksSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(lm)));
        Assert.Equal(lm.ActiveRegionName, decLm.ActiveRegionName);
        Assert.Equal(lm.ActiveRegionLevelMin, decLm.ActiveRegionLevelMin);
        Assert.Single(decLm.Banners);
        Assert.Equal(lm.Banners[0], decLm.Banners[0]);
    }
}
