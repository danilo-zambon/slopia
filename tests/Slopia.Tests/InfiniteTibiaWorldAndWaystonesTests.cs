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

        // 1. Capital Waystone já começa desbloqueada E o servidor envia RichViewportTilesPacket com os props (Waystone/Lampposts/Depot)!
        Assert.True(player.UnlockedWaystones.ContainsKey(reg0.City.CityWaystone.WaystoneId));
        Assert.Contains(spawnOut, e => e.Packet is WaystoneListSyncPacket);
        Assert.Contains(spawnOut, e => e.Packet is WorldLandmarksSyncPacket);
        var richVp = Assert.Single(spawnOut.Where(e => e.TargetEntityId == player.EntityId && e.Packet is RichViewportTilesPacket)
            .Select(e => (RichViewportTilesPacket)e.Packet));
        var clientHudCheck = new Slopia.Client.UI.TibiaClientHudState(content);
        clientHudCheck.ApplyServerPacket(richVp, nowSec: 1.0);
        Assert.True(clientHudCheck.TryLookupClientRichCell(
            reg0.City.CityWaystone.Position.X, reg0.City.CityWaystone.Position.Y, reg0.City.CityWaystone.Position.Z, out var wsCell));
        Assert.Equal(TilePropKind.Waystone, wsCell.Prop);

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

        // 4. Câmara do Boss Final: Baú Supremo trancado enquanto Boss Final ou escolta estiverem vivos!
        var adjBossChest = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(bossChest.Tile.X, bossChest.Tile.Y + 1, bossChest.Tile.Z));
        Assert.True(world.Grid.TryTeleportEntity(hero.EntityId, adjBossChest));
        var goldBeforeBossChest = hero.Gold;
        world.EnqueueIntent(hero.EntityId, new InteractWorldTileIntentPacket(bossChest.Tile));
        var blockedBossOut = world.StepSingleTick();
        Assert.Equal(goldBeforeBossChest, hero.Gold);
        Assert.Contains(blockedBossOut, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("Boss Final"));

        var bossAndEscorts = world.GetActorsSnapshot()
            .Where(a => a.IsMonster && string.Equals(a.GuardedChestId, bossChest.ChestId, StringComparison.Ordinal))
            .ToList();
        Assert.Contains(bossAndEscorts, a => a.IsDungeonFinalBoss);
        Assert.True(bossAndEscorts.Count >= 3, $"Boss Final deve ter escolta de Elite vinculada ao Baú Supremo (achou {bossAndEscorts.Count}).");
        foreach (var g in bossAndEscorts)
            world.DespawnActor(g.EntityId);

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

    [Fact]
    public void NpcShopClickAndHudHover_NeverWipesActiveNpcShopOrWaystones_AndAllowsBuySell()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        world.EnableInfiniteWorldV3(GlobalWorldNoiseField.ParseOrHashSeed("shop-and-hud-regression"));

        var hud = new Slopia.Client.UI.TibiaClientHudState(content);
        var hero = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_shopper",
            Name = "Shopper",
            Level = 10,
            Gold = 5_000,
            MaxHp = 500,
            Hp = 500
        };

        var stall = WorldZonesAndTradeLayout.MerchantStalls[0];
        var frontOfCounter = new TileCoord(stall.NpcPosition.X, stall.NpcPosition.Y + 2, 0);
        var spawnOut = new List<OutboundEnvelope>();
        Assert.True(world.TrySpawnActor(hero, frontOfCounter, 4, spawnOut));
        foreach (var env in spawnOut.Where(e => e.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(env.Packet, nowSec: 1.0);

        Assert.NotEmpty(hud.UnlockedWaystones);
        Assert.NotEmpty(hud.WorldBanners);

        // Clique na bancada, no NPC ou no tile visual da cabeça (NpcY - 1) deve localizar a loja!
        Assert.Equal(stall.NpcId, WorldZonesAndTradeLayout.FindStallAtTile(stall.NpcPosition)?.NpcId);
        Assert.Equal(stall.NpcId, WorldZonesAndTradeLayout.FindStallAtTile(stall.CounterTiles[0])?.NpcId);
        Assert.Equal(stall.NpcId, WorldZonesAndTradeLayout.FindStallAtTile(new TileCoord(stall.NpcPosition.X, stall.NpcPosition.Y - 1, 0))?.NpcId);

        // Abrir loja no servidor -> envia NpcShopCatalogSyncPacket ao cliente
        world.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket(stall.NpcId, ActionKind: 0, string.Empty, 0));
        var openOut = world.StepSingleTick();
        foreach (var env in openOut.Where(e => e.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(env.Packet, nowSec: 2.0);

        Assert.NotNull(hud.ActiveNpcShop);
        Assert.Equal(stall.NpcId, hud.ActiveNpcShop!.NpcId);
        Assert.NotEmpty(hud.ActiveNpcShop.Offers);

        // Regressão crítica: UpdateOutsideSkillHover(null) a cada frame JAMAIS pode fechar a loja ou limpar Waystones/Placas!
        hud.UpdateOutsideSkillHover(null, nowSec: 2.1);
        Assert.NotNull(hud.ActiveNpcShop);
        Assert.NotEmpty(hud.UnlockedWaystones);
        Assert.NotEmpty(hud.WorldBanners);

        // Comprar item na loja -> reduz ouro e adiciona item na mochila
        var firstOffer = hud.ActiveNpcShop.Offers[0];
        var goldBefore = hero.Gold;
        world.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket(stall.NpcId, ActionKind: 1, firstOffer.ItemTemplateId, Quantity: 1));
        world.StepSingleTick();
        Assert.True(hero.Gold < goldBefore);
        Assert.Contains(hero.CarriedItems, i => i.TemplateId == firstOffer.ItemTemplateId);
    }

    [Fact]
    public void TibiaMultiplicativeLightmap_DaylightPureWhite_CaveSmoothNaturalLightNoYellowWash()
    {
        const int tilesW = 12;
        const int tilesH = 12;
        var texW = tilesW * Slopia.Client.Graphics.TibiaLightmapRenderer.SubSamplesPerTile;
        var texH = tilesH * Slopia.Client.Graphics.TibiaLightmapRenderer.SubSamplesPerTile;
        var buf = new Microsoft.Xna.Framework.Color[texW * texH];

        // 1. Superfície de dia (Z=0, 12h): 100% branco (255,255,255) sem escurecimento
        Slopia.Client.Graphics.TibiaLightmapRenderer.FillLightmapPixels(buf, 0, 0, tilesW, tilesH, floorZ: 0, dayHour0To24: 12.0, []);
        Assert.All(buf, c => { Assert.Equal(255, c.R); Assert.Equal(255, c.G); Assert.Equal(255, c.B); });

        // 2. Caverna (Z=-2) com luz pessoal neutra em (3.5, 3.5) e Waystone ciano em (9.5, 9.5)
        var lights = new List<Slopia.Client.Graphics.TibiaWorldLightSource>
        {
            new(3.5f, 3.5f, 4.5f, 1.00f, 0.99f, 0.96f, 0.88f),
            new(9.5f, 9.5f, 5.0f, 0.76f, 0.96f, 1.00f, 0.94f)
        };
        Slopia.Client.Graphics.TibiaLightmapRenderer.FillLightmapPixels(buf, 0, 0, tilesW, tilesH, floorZ: -2, dayHour0To24: 12.0, lights);

        // Centro do jogador (px=7, py=7 => wx=3.75, wy=3.75): brilhante e neutro (cores originais preservadas, sem névoa amarela!)
        var playerCenter = buf[(7 * texW) + 7];
        Assert.True(playerCenter.R >= 210 && playerCenter.G >= 208 && playerCenter.B >= 202,
            $"Luz pessoal no centro deve ser clara e natural (foi RGB={playerCenter.R},{playerCenter.G},{playerCenter.B}).");
        Assert.True(Math.Abs(playerCenter.R - playerCenter.B) <= 20, "Luz pessoal não pode tingir a cena de amarelo!");

        // Canto escuro fora de qualquer fonte (px=0, py=23 => wx=0.25, wy=11.75): sombra atmosférica escura de caverna
        var darkCorner = buf[(23 * texW) + 0];
        Assert.True(darkCorner.R < 60 && darkCorner.G < 65 && darkCorner.B < 80,
            $"Canto sem luz em caverna deve ficar sombrio (foi RGB={darkCorner.R},{darkCorner.G},{darkCorner.B}).");

        // Decaimento radial monotônico do centro do jogador até o escuro
        var midRing = buf[(11 * texW) + 7];
        Assert.True(playerCenter.R > midRing.R && midRing.R > darkCorner.R);

        // Centro da Waystone (px=19, py=19): matiz ciano suave (B >= G > R)
        var wsCenter = buf[(19 * texW) + 19];
        Assert.True(wsCenter.B > wsCenter.R && wsCenter.B >= 225,
            $"Waystone deve emitir luz ciano luminosa (foi RGB={wsCenter.R},{wsCenter.G},{wsCenter.B}).");
    }

    [Fact]
    public void IsaacRangedChaseAndAutoAttack_ClosesDistanceOnDiagonalOrbitalAndWallCorner()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);

        // Campo aberto limpo 30x30 em Z=0 fora de PZ
        for (var y = -15; y <= 15; y++)
            for (var x = -15; x <= 15; x++)
                world.Grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);

        var isaac = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_isaac_chase",
            Name = "IsaacTest",
            Level = 40,
            MaxHp = 5000,
            Hp = 5000,
            BaseAttackPower = 120,
            Chase = ChaseMode.Chase,
            AutoAttackRangeSqm = 6
        };
        isaac.UnlockedTreeSkillIds.Add("porao_lagrimas_base");

        var dummy = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "mon_target_diag",
            Name = "Alvo",
            IsMonster = true,
            IsTrainingDummy = false,
            Level = 10,
            MaxHp = 50_000,
            Hp = 50_000,
            AggroRadiusSqm = 0, // Fica parado para testar a aproximação real do Isaac!
            AutoAttackRangeSqm = 0
        };

        // 1. Alvo na DIAGONAL (6, 6): Chebyshev = 6, mas distância euclidiana = 8.485 > alcance real (~6.0)!
        // Antes da correção, Isaac parava em (0,0) atirando lágrimas que morriam no ar sem nunca se aproximar!
        Assert.True(world.TrySpawnActor(isaac, new TileCoord(0, 0, 0)));
        Assert.True(world.TrySpawnActor(dummy, new TileCoord(6, 6, 0)));
        world.EnqueueIntent(isaac.EntityId, new SetTargetIntentPacket(dummy.EntityId));

        for (var t = 0; t < 40; t++)
            world.StepSingleTick();

        var posAfterDiag = world.GetActorPosition(isaac.EntityId)!.Value;
        var euclidAfterDiag = MathF.Sqrt(MathF.Pow(6 - posAfterDiag.X, 2) + MathF.Pow(6 - posAfterDiag.Y, 2));
        Assert.True(posAfterDiag != new TileCoord(0, 0, 0), "Isaac em Chase deve se aproximar de alvo diagonal fora do alcance euclidiano!");
        Assert.True(euclidAfterDiag <= 6.05f, $"Isaac deveria ter fechado distância euclidiana <= 6.05 (ficou em {euclidAfterDiag:F2}).");
        Assert.True(dummy.Hp < dummy.MaxHp, "Após fechar distância, os projéteis físicos do Isaac devem atingir o alvo!");

        // 2. Com Tiny Planet (lágrimas orbitais de raio ~3 SQMs): Isaac deve se aproximar ainda mais (<= 3.05 SQMs)!
        var tinyPlanet = content.PoraoRelicCatalog.FirstOrDefault(r => r.OrbitalTears);
        if (tinyPlanet is not null)
        {
            isaac.PoraoRelics.Add(new PoraoRelicSlotEntry(tinyPlanet.Id, 0));
            for (var t = 0; t < 35; t++)
                world.StepSingleTick();

            var posOrbital = world.GetActorPosition(isaac.EntityId)!.Value;
            var euclidOrbital = MathF.Sqrt(MathF.Pow(6 - posOrbital.X, 2) + MathF.Pow(6 - posOrbital.Y, 2));
            Assert.True(euclidOrbital <= 3.05f, $"Com lágrimas orbitais (Tiny Planet), Isaac deve aproximar para <= 3.05 SQMs (ficou em {euclidOrbital:F2}).");
        }
    }

    [Fact]
    public void DungeonsV2_AllLevelCoverage_MassiveMultiFloorSize_Density_MiniBosses_AndDepthDifficulty()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        var seed = GlobalWorldNoiseField.ParseOrHashSeed("dungeons-v2-epic-scale");

        var reg0 = world.EnableInfiniteWorldV3(seed);
        var reg1 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(1, 0));
        var reg1Diag = world.EnsureMacroRegionLoaded(new MacroRegionCoord(1, 1));
        var reg2 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(2, 0));
        var reg3 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(3, 0));
        var reg5 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(5, 0));

        // 1. Cobertura de Dungeons para TODOS os níveis (2 dungeons em TODA Macro-Região, inclusive Capital!)
        Assert.Equal(2, reg0.Dungeons.Count);
        Assert.InRange(reg0.Dungeons[0].RecommendedLevel, 5, 10);   // Dungeon Iniciante (Nv. 7)
        Assert.InRange(reg0.Dungeons[1].RecommendedLevel, 18, 25);  // Dungeon Transição (Nv. 22)

        Assert.Equal(2, reg1.Dungeons.Count);
        Assert.InRange(reg1.Dungeons[0].RecommendedLevel, 28, 45);
        Assert.InRange(reg1.Dungeons[1].RecommendedLevel, 55, 75);

        Assert.Equal(2, reg1Diag.Dungeons.Count);
        Assert.True(reg1Diag.Dungeons[0].RecommendedLevel > reg1.Dungeons[0].RecommendedLevel);

        Assert.Equal(2, reg2.Dungeons.Count);
        Assert.InRange(reg2.Dungeons[0].RecommendedLevel, 80, 115);
        Assert.InRange(reg2.Dungeons[1].RecommendedLevel, 130, 165);

        Assert.Equal(2, reg3.Dungeons.Count);
        Assert.True(reg3.Dungeons[1].RecommendedLevel >= 240);

        Assert.Equal(2, reg5.Dungeons.Count);
        Assert.True(reg5.Dungeons[1].RecommendedLevel >= 600);

        // 2. Tamanho, Profundidade (3..6 andares até Z=-6), Densidade (85..250+ inimigos), Baús & Mini-Bosses
        var beginnerDng = reg0.Dungeons[0];
        Assert.Equal(3, beginnerDng.FloorCount);
        Assert.True(beginnerDng.Spawns.Count >= 80, $"Dungeon iniciante deve ter >= 80 inimigos (teve {beginnerDng.Spawns.Count}).");
        Assert.True(beginnerDng.GuardedChests.Count >= 6, $"Dungeon iniciante deve ter >= 6 baús protegidos (teve {beginnerDng.GuardedChests.Count}).");
        Assert.True(beginnerDng.Spawns.Count(s => s.IsDungeonMiniBoss) >= 1, "Dungeon iniciante deve ter pelo menos 1 Mini-Boss de andar (Z=-2).");
        Assert.Equal(1, beginnerDng.Spawns.Count(s => s.IsDungeonFinalBoss));

        var endgameDng = reg2.Dungeons[1]; // Nv. 142 -> 6 andares (Z = -1 .. -6)!
        Assert.Equal(6, endgameDng.FloorCount);
        Assert.Equal((sbyte)-6, endgameDng.FinalBossTile.Z);
        Assert.True(endgameDng.Spawns.Count >= 180, $"Dungeon endgame deve ter >= 180 inimigos (teve {endgameDng.Spawns.Count}).");
        Assert.True(endgameDng.GuardedChests.Count >= 12, $"Dungeon endgame deve ter >= 12 baús (teve {endgameDng.GuardedChests.Count}).");
        Assert.True(endgameDng.Spawns.Count(s => s.IsDungeonMiniBoss) >= 2, "Dungeon endgame (6 andares) deve ter >= 2 Mini-Bosses (Z=-2 e Z=-4).");

        // 3. Dificuldade Real de Masmorra: Monstros de Dungeon > Monstros de Hunt do mesmo nível, + profundidade + Mini-Boss/Final Boss!
        var actors = world.GetActorsSnapshot();
        var dngF1Normal = actors.First(a => a.OwningDungeonId == beginnerDng.DungeonId && a.DungeonFloorDepth == 1 && !a.IsElite && !a.IsDungeonMiniBoss && !a.IsDungeonFinalBoss);
        var dngF2Normal = actors.First(a => a.OwningDungeonId == beginnerDng.DungeonId && a.DungeonFloorDepth == 2 && !a.IsElite && !a.IsDungeonMiniBoss && !a.IsDungeonFinalBoss);
        var dngMiniBoss = actors.First(a => a.OwningDungeonId == beginnerDng.DungeonId && a.IsDungeonMiniBoss);
        var dngFinalBoss = actors.Single(a => a.OwningDungeonId == beginnerDng.DungeonId && a.IsDungeonFinalBoss);

        // Compara diretamente com um monstro de hunt de nível equivalente ou superior
        var huntNormal = actors.First(a => !string.IsNullOrEmpty(a.OwningHuntId) && a.OwningRegionKey == "0,0" && !a.IsBoss && !a.IsElite && a.Level >= dngF1Normal.Level);
        Assert.True(dngF1Normal.BaseAttackPower > huntNormal.BaseAttackPower || dngF1Normal.BaseDefense > huntNormal.BaseDefense,
            $"Monstro de dungeon (Atk={dngF1Normal.BaseAttackPower}, Def={dngF1Normal.BaseDefense}) deve ser mais forte que hunt normal (Atk={huntNormal.BaseAttackPower}, Def={huntNormal.BaseDefense}).");
        Assert.True(dngF2Normal.BaseAttackPower > dngF1Normal.BaseAttackPower,
            "Andar mais fundo (Z=-2) deve escalar dificuldade acima do Z=-1.");
        Assert.True(dngMiniBoss.MaxHp > dngF2Normal.MaxHp * 2 && !string.IsNullOrWhiteSpace(dngMiniBoss.TelegraphSkillId),
            "Mini-Boss deve ter muito mais HP e telegraph espacial configurado.");
        Assert.True(dngFinalBoss.MaxHp > dngMiniBoss.MaxHp && !string.IsNullOrWhiteSpace(dngFinalBoss.TelegraphSkillId),
            "Boss Final deve ter HP superior ao Mini-Boss e telegraph espacial configurado.");
    }

    [Fact]
    public void DungeonsV2_FinalBossEnragePhase2Below45PercentHp_AndSignalizedFloorTrapsCycle()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        var reg0 = world.EnableInfiniteWorldV3(GlobalWorldNoiseField.ParseOrHashSeed("dungeons-v2-enrage-traps"));
        var dng = reg0.Dungeons[0];

        var boss = world.GetActorsSnapshot().Single(a => a.OwningDungeonId == dng.DungeonId && a.IsDungeonFinalBoss);
        var bossPos = world.GetActorPosition(boss.EntityId)!.Value;

        var hero = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_enrage_tester",
            Name = "Tester",
            Level = 40,
            MaxHp = 2_000,
            Hp = 2_000
        };
        var heroSpawn = StarterRegionMapBuilder.FindFreeSpawnNear(world.Grid, new TileCoord(bossPos.X, bossPos.Y + 4, bossPos.Z));
        Assert.True(world.TrySpawnActor(hero, heroSpawn));

        // 1. Acima de 45% HP (60%): ainda NÃO entra em Enrage!
        var baseAtkBefore = boss.BaseAttackPower;
        var baseIntervalBefore = boss.AutoAttackIntervalTicks;
        boss.Hp = (int)(boss.MaxHp * 0.60);
        for (var i = 0; i < 10; i++) world.StepSingleTick();
        Assert.False(boss.HasTriggeredDungeonEnrage);
        Assert.Equal(0, world.GetActorsSnapshot().Count(a => a.IsTemporaryReinforcement && a.OwningDungeonId == dng.DungeonId));

        // 2. Abaixo de 45% HP (40%): dispara Fase 2 (Enrage) 1 única vez + acelera ataques + invoca 2 reforços de Elite!
        boss.Hp = (int)(boss.MaxHp * 0.40);
        var sawEnrageLog = false;
        for (var i = 0; i < 10; i++)
        {
            var tickOut = world.StepSingleTick();
            if (tickOut.Any(e => e.Packet is SystemLogMessagePacket log && log.Message.Contains("FURIA")))
                sawEnrageLog = true;
        }
        Assert.True(boss.HasTriggeredDungeonEnrage);
        Assert.True(sawEnrageLog, "Enrage do Boss Final deve anunciar FURIA na arena.");
        Assert.True(boss.BaseAttackPower > baseAtkBefore, "Enrage deve aumentar poder de ataque do Boss.");
        Assert.True(boss.AutoAttackIntervalTicks <= baseIntervalBefore, "Enrage deve acelerar velocidade de ataque do Boss.");
        Assert.Equal(2, world.GetActorsSnapshot().Count(a => a.IsTemporaryReinforcement && a.OwningDungeonId == dng.DungeonId));

        // Avançar mais ticks NÃO dispara um segundo Enrage!
        for (var i = 0; i < 20; i++) world.StepSingleTick();
        Assert.Equal(2, world.GetActorsSnapshot().Count(a => a.IsTemporaryReinforcement && a.OwningDungeonId == dng.DungeonId));

        // 3. Armadilhas Sinalizadas Ativas em WorldGen v3 (Opção 2.A): localiza armadilha real no Z=-1 da dungeon!
        TileCoord? foundTrap = null;
        for (var y = dng.EntranceTile.Y - 75; y <= dng.EntranceTile.Y + 75 && foundTrap is null; y++)
        {
            for (var x = dng.EntranceTile.X - 75; x <= dng.EntranceTile.X + 75; x++)
            {
                var c = new TileCoord(x, y, -1);
                if (world.Grid.TryGetRichCell(c, out var cell) &&
                    cell.Prop is TilePropKind.SpikeTrapAnimated or TilePropKind.FireVentTrapAnimated)
                {
                    foundTrap = c;
                    break;
                }
            }
        }
        Assert.NotNull(foundTrap);

        // Teleporta o herói sobre a armadilha e avança até o próximo ciclo ativo (<= 80 ticks = 4s)
        hero.Hp = hero.MaxHp;
        Assert.True(world.Grid.TryTeleportEntity(hero.EntityId, foundTrap!.Value));
        var sawTrapHit = false;
        for (var i = 0; i < 85 && !sawTrapHit; i++)
        {
            var tickOut = world.StepSingleTick();
            if (tickOut.Any(e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("ARMADILHA")))
                sawTrapHit = true;
        }
        Assert.True(sawTrapHit, "Armadilha sinalizada da dungeon deve ativar no ciclo e causar dano proporcional em WorldGen v3!");
        Assert.True(hero.Hp < hero.MaxHp && hero.Hp > 0);
    }

    [Fact]
    public void PoraoPiercingExplosiveSadBombs_NeverCausesExponentialFreeze_AndLightmapStaysFastUnderHeavyVfx()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);

        // Arena limpa 24x24 fora de PZ
        for (var y = -12; y <= 12; y++)
            for (var x = -12; x <= 12; x++)
                world.Grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.DungeonFloor);

        // Reproduz exatamente a combinação que causava explosão exponencial (Piercing + Explosive + SadBombs + TMTRAINER)!
        var hero = new LiveActorState
        {
            EntityId = world.AllocateEntityId(),
            CharacterId = "chr_sadbombs_regression",
            Name = "IsaacRegression",
            Level = 60,
            MaxHp = 10_000,
            Hp = 10_000,
            BaseAttackPower = 150,
            AutoAttackRangeSqm = 6,
            AutoAttackIntervalTicks = 6,
            Chase = ChaseMode.Stand
        };
        hero.UnlockedTreeSkillIds.Add("porao_lagrimas_base");
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_039", 0)); // piercing + extraProjectiles
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_520", 0)); // piercing
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_083", 0)); // explosiveRadiusSqm=1
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_432", 0)); // explosiveRadiusSqm=1 + SadBombs!
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_448", 0)); // spiders
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_471", 0)); // blue flies

        Assert.True(world.TrySpawnActor(hero, new TileCoord(0, 0, 0)));

        // Pack denso de 6 monstros de dungeon empilhados na linha de tiro!
        ulong primaryTargetId = 0;
        for (var i = 0; i < 6; i++)
        {
            var mon = new LiveActorState
            {
                EntityId = world.AllocateEntityId(),
                CharacterId = $"mon_pack_{i}",
                Name = $"Alvo {i}",
                IsMonster = true,
                Level = 50,
                MaxHp = 500_000,
                Hp = 500_000,
                AggroRadiusSqm = 0,
                AutoAttackRangeSqm = 0
            };
            Assert.True(world.TrySpawnActor(mon, new TileCoord(2 + (i % 3), (i / 3) - 1, 0)));
            if (i == 0) primaryTargetId = mon.EntityId;
        }

        world.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(primaryTargetId));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var peakProjectiles = 0;
        var peakVfxPacketsPerTick = 0;
        for (var t = 0; t < 40; t++)
        {
            var outbox = world.StepSingleTick();
            if (world.DebugPoraoProjectiles.Count > peakProjectiles)
                peakProjectiles = world.DebugPoraoProjectiles.Count;
            var vfxCount = outbox.Count(e => e.TargetEntityId == hero.EntityId && e.Packet is SkillCinematicVfxPacket);
            if (vfxCount > peakVfxPacketsPerTick)
                peakVfxPacketsPerTick = vfxCount;
        }
        sw.Stop();

        // Antes da correção, 1 único tiro virava 1 -> 8 -> 64 -> 512 -> 1000 projéteis/tick travando servidor e cliente!
        Assert.True(peakProjectiles < 120, $"SadBombs + Piercing não pode explodir em reação em cadeia (pico={peakProjectiles}).");
        Assert.True(peakVfxPacketsPerTick <= 36, $"Pacotes VFX por tick devem permanecer limitados (pico={peakVfxPacketsPerTick}).");
        Assert.True(sw.ElapsedMilliseconds < 400, $"40 ticks de combate intenso devem rodar suave sem travar (levou {sw.ElapsedMilliseconds}ms).");

        // Cliente: ActiveCinematicVfx respeita teto seguro (<= 96) e Lightmap invertido com 40 luzes roda em < 5ms!
        var hud = new Slopia.Client.UI.TibiaClientHudState(content);
        for (var i = 0; i < 250; i++)
        {
            hud.ApplyServerPacket(new SkillCinematicVfxPacket(
                "porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld,
                VfxBlendMode.Additive, new TileCoord(i % 10, 0, -1), new TileCoord(i % 10, 0, -1), 0, 1.0f, 6), 1.0);
        }
        Assert.True(hud.ActiveCinematicVfx.Count <= 96, $"ActiveCinematicVfx deve respeitar teto seguro (teve {hud.ActiveCinematicVfx.Count}).");

        const int tilesW = 36;
        const int tilesH = 24;
        var buf = new Microsoft.Xna.Framework.Color[tilesW * tilesH * 4];
        var manyLights = Enumerable.Range(0, 40)
            .Select(i => new Slopia.Client.Graphics.TibiaWorldLightSource((i % 10) * 3.5f, (i / 10) * 5.0f, 4.5f, 1f, 0.9f, 0.75f, 0.9f))
            .ToList();
        var lmSw = System.Diagnostics.Stopwatch.StartNew();
        for (var f = 0; f < 10; f++)
            Slopia.Client.Graphics.TibiaLightmapRenderer.FillLightmapPixels(buf, 0, 0, tilesW, tilesH, floorZ: -2, dayHour0To24: 12.0, manyLights);
        lmSw.Stop();
        Assert.True(lmSw.ElapsedMilliseconds < 80, $"10 frames de Lightmap com 40 luzes devem ser ultrarrápidos (levou {lmSw.ElapsedMilliseconds}ms).");
    }

    [Fact]
    public void DungeonsV3_NonLinear4x4Labyrinth_FalseStairsSubCrypts_14IsaacRooms_HighDensity_AndFast20HzServer()
    {
        var content = LoadRealContent();
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        var seed = GlobalWorldNoiseField.ParseOrHashSeed("dungeons-v3-labyrinth-isaac");

        var reg0 = world.EnableInfiniteWorldV3(seed);
        var reg2 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(2, 0));

        var beginnerDng = reg0.Dungeons[0]; // Nv. 7, 3 andares (Z=-1..-3)
        var endgameDng = reg2.Dungeons[1];  // Nv. 142, 6 andares (Z=-1..-6)

        // 1. Alta densidade de inimigos (2.5x-3x mais inimigos: salas + patrulhas de corredor + galerias!)
        Assert.True(beginnerDng.Spawns.Count >= 180,
            $"Dungeon iniciante v3 deve ter >= 180 inimigos (teve {beginnerDng.Spawns.Count}).");
        Assert.True(endgameDng.Spawns.Count >= 420,
            $"Dungeon endgame v3 (6 andares) deve ter >= 420 inimigos (teve {endgameDng.Spawns.Count}).");

        // 2. Diversidade real de salas estilo The Binding of Isaac + Becos Sem Saída + Escadas Falsas!
        Assert.True(beginnerDng.DeadEndRoomCount >= 4,
            $"Dungeon iniciante deve ter >= 4 becos sem saída / ramos falsos (teve {beginnerDng.DeadEndRoomCount}).");
        Assert.True(beginnerDng.FalseStairCount >= 1,
            $"Dungeon iniciante deve ter >= 1 escada falsa levando a Sub-Cripta isolada (teve {beginnerDng.FalseStairCount}).");
        Assert.True(beginnerDng.DistinctRoomLayoutCount >= 8,
            $"Salas devem ser altamente diversificadas estilo Isaac (usou {beginnerDng.DistinctRoomLayoutCount} padrões distintos).");
        Assert.True(endgameDng.FalseStairCount >= 3,
            $"Dungeon de 6 andares deve ter >= 3 escadas falsas espalhadas nos andares (teve {endgameDng.FalseStairCount}).");
        Assert.True(endgameDng.DistinctRoomLayoutCount >= 12,
            $"Dungeon grande deve exibir quase todos os 14 padrões distintos de sala (usou {endgameDng.DistinctRoomLayoutCount}).");

        // 3. BFS 3D REAL na grade da Dungeon: valida conectividade da Entrada Z=0 até o Boss Final E isolamento real da Sub-Cripta Falsa!
        static HashSet<TileCoord> FloodWalkable3D(WorldGrid3D grid, TileCoord start, int minX, int maxX, int minY, int maxY)
        {
            var visited = new HashSet<TileCoord> { start };
            var q = new Queue<TileCoord>();
            q.Enqueue(start);
            (int Dx, int Dy)[] dirs = [(0, -1), (0, 1), (-1, 0), (1, 0)];

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                var terrain = grid.GetTerrain(cur);

                // Transição de escadas exatamente como o servidor executa (landing em (x, y+1, z±1))
                if (terrain == TerrainTileKind.StairsDown && cur.Z > WorldGrid3D.MinZ)
                {
                    var below = new TileCoord(cur.X, cur.Y + 1, (sbyte)(cur.Z - 1));
                    if (grid.IsWalkableTerrain(below) && visited.Add(below))
                        q.Enqueue(below);
                }
                else if (terrain == TerrainTileKind.StairsUp && cur.Z < 0)
                {
                    var above = new TileCoord(cur.X, cur.Y + 1, (sbyte)(cur.Z + 1));
                    if (grid.IsWalkableTerrain(above) && visited.Add(above))
                        q.Enqueue(above);
                }

                foreach (var (dx, dy) in dirs)
                {
                    var nx = cur.X + dx;
                    var ny = cur.Y + dy;
                    if (nx < minX || nx > maxX || ny < minY || ny > maxY) continue;
                    var nxt = new TileCoord(nx, ny, cur.Z);
                    if (!grid.IsWalkableTerrain(nxt) || !visited.Add(nxt)) continue;
                    q.Enqueue(nxt);
                }
            }
            return visited;
        }

        // Verifica alcançabilidade real do Boss Final em ambas as dungeons (Iniciante 3 andares E Endgame 6 andares!)
        foreach (var dng in new[] { beginnerDng, endgameDng })
        {
            var minX = Math.Min(dng.EntranceTile.X, dng.FinalBossTile.X) - 75;
            var maxX = Math.Max(dng.EntranceTile.X, dng.FinalBossTile.X) + 75;
            var minY = Math.Min(dng.EntranceTile.Y, dng.FinalBossTile.Y) - 75;
            var maxY = Math.Max(dng.EntranceTile.Y, dng.FinalBossTile.Y) + 75;

            var reachable = FloodWalkable3D(world.Grid, dng.EntranceTile, minX, maxX, minY, maxY);
            Assert.True(reachable.Contains(dng.FinalBossTile),
                $"BFS 3D deve alcançar o Boss Final de '{dng.Title}' em {dng.FinalBossTile} a partir de {dng.EntranceTile}!");

            // Verifica que Z=-1 tem >= 2 StairsDown (1 verdadeira + 1 falsa) e que a Sub-Cripta em Z=-2 é FISICAMENTE ISOLADA do caminho principal em Z=-2!
            var stairsDownZ1 = reachable
                .Where(t => t.Z == -1 && world.Grid.GetTerrain(t) == TerrainTileKind.StairsDown)
                .ToList();
            Assert.True(stairsDownZ1.Count >= 2,
                $"Andar Z=-1 de '{dng.Title}' deve ter >= 2 escadas de descida (verdadeira + falsa), achou {stairsDownZ1.Count}.");

            // Flood 2D (sem usar escadas!) a partir de cada landing em Z=-2 -> devem ser 2 componentes desconectados!
            var landingA = new TileCoord(stairsDownZ1[0].X, stairsDownZ1[0].Y + 1, -2);
            var landingB = new TileCoord(stairsDownZ1[1].X, stairsDownZ1[1].Y + 1, -2);
            var comp2D = new HashSet<TileCoord> { landingA };
            var q2d = new Queue<TileCoord>();
            q2d.Enqueue(landingA);
            (int Dx, int Dy)[] d4 = [(0, -1), (0, 1), (-1, 0), (1, 0)];
            while (q2d.Count > 0)
            {
                var c = q2d.Dequeue();
                foreach (var (dx, dy) in d4)
                {
                    var n = new TileCoord(c.X + dx, c.Y + dy, -2);
                    if (n.X < minX || n.X > maxX || n.Y < minY || n.Y > maxY) continue;
                    if (!world.Grid.IsWalkableTerrain(n) || !comp2D.Add(n)) continue;
                    q2d.Enqueue(n);
                }
            }
            Assert.False(comp2D.Contains(landingB),
                $"Sub-Cripta da Escada Falsa ({landingB}) em Z=-2 deve ser FISICAMENTE ISOLADA da rota principal ({landingA})!");
        }

        // 4. Performance 20 Hz do servidor com índice por andar Z mesmo com milhares de monstros carregados!
        world.EnsureMacroRegionLoaded(new MacroRegionCoord(1, 0));
        world.EnsureMacroRegionLoaded(new MacroRegionCoord(-1, 0));
        world.EnsureMacroRegionLoaded(new MacroRegionCoord(0, 1));
        var totalActors = world.GetActorsSnapshot().Count;
        Assert.True(totalActors >= 2500, $"Esperava >= 2500 atores carregados em 5 regiões (teve {totalActors}).");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var t = 0; t < 200; t++)
            world.StepSingleTick();
        sw.Stop();
        var avgMs = sw.Elapsed.TotalMilliseconds / 200.0;
        Assert.True(avgMs < 5.0, $"Com índice por andar Z, 200 ticks com {totalActors} atores devem rodar < 5 ms/tick (foi {avgMs:F2} ms/tick).");
    }

    [Fact]
    public void DungeonRoomLayoutsCatalog_Has85UniqueVariableSizeLayouts_All4DoorConnectable_AndUsedInDungeons()
    {
        var content = LoadRealContent();
        var layouts = content.DungeonRoomLayouts;

        // 1. Catálogo completo de 85 blueprints únicos e 15×15 exatos
        Assert.True(layouts.Count >= 85, $"Esperava >= 85 tipos de sala em dungeon_room_layouts.json (achou {layouts.Count}).");

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        var sizeCategories = new HashSet<string>(StringComparer.Ordinal);
        var distinctDimensions = new HashSet<(int W, int H)>();

        foreach (var layout in layouts)
        {
            Assert.True(seenIds.Add(layout.Id), $"ID de sala duplicado: {layout.Id}");
            Assert.Equal(15, layout.AsciiRows.Count);
            Assert.All(layout.AsciiRows, row => Assert.Equal(15, row.Length));

            var sig = string.Join('\n', layout.AsciiRows);
            Assert.True(seenSignatures.Add(sig), $"Layout ASCII duplicado encontrado em: {layout.Id}");

            sizeCategories.Add(layout.SizeCategory);
            distinctDimensions.Add((layout.InteriorWidth, layout.InteriorHeight));
        }

        // 2. Variedade real de tamanhos (Small 7×7..9×9, Narrow 15×5..7×15, Medium, Large 15×15 e Irregular!)
        Assert.Contains("Small", sizeCategories);
        Assert.Contains("Narrow", sizeCategories);
        Assert.Contains("Medium", sizeCategories);
        Assert.Contains("Large", sizeCategories);
        Assert.Contains("Irregular", sizeCategories);
        Assert.True(distinctDimensions.Count >= 10,
            $"Salas devem possuir múltiplos tamanhos distintos (achou apenas {distinctDimensions.Count} combinações W×H).");

        // 3. Estampa TODAS as 85 salas em WorldGrid3D com as 4 portas abertas e valida por BFS 2D que N/S/L/O se conectam + spawns livres!
        var rng = new DeterministicRng(987654321UL);
        (int Dx, int Dy)[] d4 = [(0, -1), (0, 1), (-1, 0), (1, 0)];

        foreach (var layout in layouts)
        {
            var grid = new WorldGrid3D();
            var spawns = InfiniteTibiaRegionGenerator.StampDataDrivenDungeonRoom(
                grid,
                worldSeed: 123456UL,
                rx: 0,
                ry: 0,
                z: -1,
                BiomeKind.Desert,
                TerrainTileKind.Lava,
                layout,
                openN: true,
                openS: true,
                openW: true,
                openE: true,
                trapsEnabled: true,
                densityMult: 1.0,
                rng);

            Assert.True(spawns.Count >= 5, $"Sala '{layout.Id}' deve fornecer >= 5 spawns caminháveis (deu {spawns.Count}).");

            var northDoor = new TileCoord(0, -7, -1);
            var southDoor = new TileCoord(0, 7, -1);
            var westDoor = new TileCoord(-7, 0, -1);
            var eastDoor = new TileCoord(7, 0, -1);

            Assert.True(grid.IsWalkableTerrain(northDoor), $"Porta Norte bloqueada em '{layout.Id}'.");
            Assert.True(grid.IsWalkableTerrain(southDoor), $"Porta Sul bloqueada em '{layout.Id}'.");
            Assert.True(grid.IsWalkableTerrain(westDoor), $"Porta Oeste bloqueada em '{layout.Id}'.");
            Assert.True(grid.IsWalkableTerrain(eastDoor), $"Porta Leste bloqueada em '{layout.Id}'.");

            var seen = new HashSet<TileCoord> { northDoor };
            var q = new Queue<TileCoord>();
            q.Enqueue(northDoor);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                foreach (var (dx, dy) in d4)
                {
                    var nx = cur.X + dx;
                    var ny = cur.Y + dy;
                    if (nx < -7 || nx > 7 || ny < -7 || ny > 7) continue;
                    var nxt = new TileCoord(nx, ny, -1);
                    if (!grid.IsWalkableTerrain(nxt) || !seen.Add(nxt)) continue;
                    q.Enqueue(nxt);
                }
            }

            Assert.True(seen.Contains(southDoor) && seen.Contains(westDoor) && seen.Contains(eastDoor),
                $"BFS local 15×15 falhou em conectar todas as 4 portas abertas na sala '{layout.Id}'!");
        }

        // 4. Dungeon endgame (6 andares) usa o baralho global de 85 salas + Big Rooms 2×1/1×2 sem repetir salas entre andares!
        var store = new HotReloadContentStore(content);
        var world = new AuthoritativeWorldLoop(store);
        world.EnableInfiniteWorldV3(GlobalWorldNoiseField.ParseOrHashSeed("dungeons-85-variable-sizes"));
        var reg2 = world.EnsureMacroRegionLoaded(new MacroRegionCoord(2, 0));
        var endgameDng = reg2.Dungeons[1];

        Assert.True(endgameDng.DistinctRoomLayoutCount >= 30,
            $"Dungeon de 6 andares deve sortear >= 30 layouts distintos sem repetição do catálogo de 85+ salas (usou {endgameDng.DistinctRoomLayoutCount}).");
    }
}
