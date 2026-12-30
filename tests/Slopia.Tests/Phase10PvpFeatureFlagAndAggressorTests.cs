using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase10PvpFeatureFlagAndAggressorTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void PvpFeatureFlag_WhenDisabled_BlocksAllHostilityBetweenPlayers_WhilePreservingPve()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 1001)
        {
            PvpFeatureFlagOverride = false
        };

        var playerA = new LiveActorState { EntityId = 1, CharacterId = "pa", Name = "PlayerA", BaseAttackPower = 75, AutoAttackIntervalTicks = 6 };
        var playerB = new LiveActorState { EntityId = 2, CharacterId = "pb", Name = "PlayerB", Hp = 200, MaxHp = 200 };
        var monster = new LiveActorState { EntityId = 3, CharacterId = "m1", Name = "Monster", IsMonster = true, HomeSpawn = new TileCoord(10, 11, 0), Hp = 200, MaxHp = 200 };

        Assert.True(loop.TrySpawnActor(playerA, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(playerB, new TileCoord(11, 10, 0)));
        Assert.True(loop.TrySpawnActor(monster, new TileCoord(10, 11, 0)));

        // Com a Feature Flag de PvP desligada, nem Auto-Attack nem Skill ofensiva em área atingem PlayerB!
        loop.EnqueueIntent(playerA.EntityId, new SetTargetIntentPacket(playerB.EntityId));
        loop.EnqueueIntent(playerA.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, playerB.EntityId, null));
        for (var i = 0; i < 10; i++) _ = loop.StepSingleTick();

        Assert.Equal(200, playerB.Hp);
        Assert.Equal(PvpAggressorMark.None, playerA.AggressorMark);

        // PvE no mesmo mapa continua funcionando 100%!
        loop.EnqueueIntent(playerA.EntityId, new SetTargetIntentPacket(monster.EntityId));
        for (var i = 0; i < 10; i++) _ = loop.StepSingleTick();
        Assert.True(monster.Hp < 200);
    }

    [Fact]
    public void PvpAggressorSystem_MarksUnprovokedAttacker_AllowsUnpenalizedSelfDefense_BlocksPzEntry_AndEscalatesSerialAggressor()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 1002)
        {
            PvpFeatureFlagOverride = true
        };
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var rogue = new LiveActorState { EntityId = 1, CharacterId = "chr_rogue", Name = "Rogue", BaseAttackPower = 85, Hp = 600, MaxHp = 600, Gold = 500 };
        rogue.CarriedItems.Add(new OwnedItemStack("rogue_amu", "sanctuary_covenant_amulet", 1, EquipmentSlotKind.Amulet));
        rogue.CarriedItems.Add(new OwnedItemStack("rogue_wep", "crimson_katana_1h", 1, EquipmentSlotKind.MainHand));

        var defender = new LiveActorState { EntityId = 2, CharacterId = "chr_def", Name = "Defender", BaseAttackPower = 110, Hp = 600, MaxHp = 600 };

        // Posiciona ambos na porta Leste do Templo PZ: Templo termina em X=5 (portão TownStone PZ em (5,0,0)), estrada fora de PZ em (6,0,0) e (7,0,0)
        Assert.True(loop.TrySpawnActor(defender, new TileCoord(6, 0, 0)));
        Assert.True(loop.TrySpawnActor(rogue, new TileCoord(7, 0, 0)));

        // 1. Ataque não provocado: Rogue ataca Defender -> Rogue recebe PvpAggressorMark.Aggressor (marca branca) e emite PvpMarkChangedPacket!
        loop.EnqueueIntent(rogue.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.West, defender.EntityId, null));
        var atkOut = loop.StepSingleTick();

        Assert.Equal(PvpAggressorMark.Aggressor, rogue.AggressorMark);
        Assert.Equal(PvpAggressorMark.None, defender.AggressorMark);
        Assert.Contains(atkOut, e => e.Packet is PvpMarkChangedPacket pm && pm.EntityId == rogue.EntityId && pm.AggressorMark == PvpAggressorMark.Aggressor);

        // 2. Legítima Defesa (Self-Defense): Defender revida contra Rogue -> Defender NÃO recebe marca de agressor!
        loop.EnqueueIntent(defender.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, rogue.EntityId, null));
        _ = loop.StepSingleTick();
        Assert.Equal(PvpAggressorMark.None, defender.AggressorMark);
        Assert.True(rogue.Hp < 600);

        // 3. PZ Lock: Defender (sem marca de agressor!) PODE entrar no Templo PZ (5,0,0), mas Rogue (marcado como Aggressor!) é BLOQUEADO na porta do PZ!
        loop.EnqueueIntent(defender.EntityId, new MoveStepIntentPacket(GridDirection.West, 1)); // (6,0,0) -> (5,0,0) PZ!
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(5, 0, 0), loop.Grid.GetEntity(defender.EntityId)!.Position);

        for (var i = 0; i < 6; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(rogue.EntityId, new MoveStepIntentPacket(GridDirection.West, 1)); // (7,0,0) -> (6,0,0) fora de PZ (permitido)
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(6, 0, 0), loop.Grid.GetEntity(rogue.EntityId)!.Position);

        // Defender dá 1 passo p/ Oeste (4,0,0) deixando o portão (5,0,0) livre, e Rogue tenta entrar no PZ (5,0,0) -> BLOQUEADO pelo AggressorMark!
        for (var i = 0; i < 6; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(defender.EntityId, new MoveStepIntentPacket(GridDirection.West, 2));
        _ = loop.StepSingleTick();
        loop.EnqueueIntent(rogue.EntityId, new MoveStepIntentPacket(GridDirection.West, 2));
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(6, 0, 0), loop.Grid.GetEntity(rogue.EntityId)!.Position);

        // 4. Escalonamento para SerialAggressor (3 abates injustificados) -> perde 100% dos itens e ouro ao morrer MESMO com Amuleto de Proteção!
        for (var v = 0; v < 3; v++)
        {
            for (var t = 0; t < 55; t++) _ = loop.StepSingleTick();
            var innocent = new LiveActorState { EntityId = (ulong)(50 + v), CharacterId = $"inn_{v}", Name = $"Innocent{v}", Hp = 15, MaxHp = 150 };
            Assert.True(loop.TrySpawnActor(innocent, new TileCoord(7, 0, 0)));
            loop.EnqueueIntent(rogue.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, innocent.EntityId, null));
            _ = loop.StepSingleTick();
        }

        Assert.Equal(3, rogue.UnjustifiedPvpKills);
        Assert.Equal(PvpAggressorMark.SerialAggressor, rogue.AggressorMark);

        // Defender sai do Templo e abate o SerialAggressor em combate justificado:
        // Defender continua sem marca de agressor e Rogue dropa 100% dos itens + 500g (ignorando o Amuleto de Proteção)!
        Assert.True(loop.Grid.TryTeleportEntity(defender.EntityId, new TileCoord(7, 0, 0)));
        rogue.Hp = 20;
        for (var t = 0; t < 42; t++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(defender.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.West, rogue.EntityId, null));
        _ = loop.StepSingleTick();

        Assert.Equal(PvpAggressorMark.None, defender.AggressorMark);
        Assert.Equal(0, rogue.Gold);
        Assert.Empty(rogue.CarriedItems);
        Assert.Contains(loop.WorldCorpses.Values, c => c.VictimCharacterId == rogue.CharacterId && c.DroppedGold == 500 && c.DroppedItems.Count == 2);
    }
}
