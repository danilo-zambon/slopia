using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase9TibiaHudAndLatencyResponsivenessTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void TibiaClientHudState_TracksMultiFloorMinimap_PaperdollEquipment_BackpackCap_Corpses_Chat_AndCrosshair()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);

        // 1. Entrada no mundo e sincronização de Viewport -> popula Minimapa no andar Z=0
        hud.ApplyServerPacket(new EnterWorldPacket(100, 1, 20, new TileCoord(0, 0, 0), content.ContentHash), nowSec: 1.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(100, "Auron", false, new TileCoord(0, 0, 0), GridDirection.South, 128, 1, 1, 150, 150), nowSec: 1.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(200, "monster.feral_stalker.name", true, new TileCoord(2, 0, 0), GridDirection.West, 27, 1, 1, 140, 140), nowSec: 1.0);

        var tilesZ0 = new byte[4] { (byte)TerrainTileKind.TownStone, (byte)TerrainTileKind.Road, (byte)TerrainTileKind.StairsDown, (byte)TerrainTileKind.Grass };
        hud.ApplyServerPacket(new ViewportTilesPacket(new TileCoord(0, 0, 0), 2, 2, tilesZ0), nowSec: 1.0);

        Assert.True(hud.InWorld);
        Assert.Equal(4, hud.ExploredMinimap.Count);
        Assert.Equal(TerrainTileKind.StairsDown, hud.ExploredMinimap[new TileCoord(0, 1, 0)]);
        Assert.Single(hud.GetBattleListEntities());

        // 2. Sincronização de Inventário, Equipamentos (9 slots), Peso (Cap) e Posturas
        hud.ApplyServerPacket(new InventorySyncPacket(
            Gold: 340,
            CurrentWeightOz: 110,
            MaxCapacityOz: 450,
            Stance: FightStance.Offensive,
            Chase: ChaseMode.Chase,
            PartyId: "party_1",
            Items:
            [
                new InventoryItemWireEntry("eq_1", "crimson_katana_1h", 1, (byte)EquipmentSlotKind.MainHand),
                new InventoryItemWireEntry("eq_2", "obsidian_tower_shield", 1, (byte)EquipmentSlotKind.OffHand),
                new InventoryItemWireEntry("bag_1", "vital_elixir_flask", 5, null),
                new InventoryItemWireEntry("bag_2", "frostfire_field_rune", 3, null)
            ]), nowSec: 1.1);

        Assert.Equal(340, hud.Gold);
        Assert.Equal(110, hud.CurrentWeightOz);
        Assert.Equal(450, hud.MaxCapacityOz);
        Assert.Equal(FightStance.Offensive, hud.Stance);
        Assert.Equal(ChaseMode.Chase, hud.Chase);
        Assert.Equal(2, hud.EquippedSlots.Count);
        Assert.Equal(2, hud.BackpackItems.Count);

        // 3. Mira Crosshair (Runa em tile ou em criatura) e Hotbar (skills + poções + runas)
        hud.ArmCrosshairForItem("bag_2");
        Assert.True(hud.IsCrosshairArmed);
        var runeOnTilePkt = Assert.IsType<UseItemIntentPacket>(hud.ResolveArmedCrosshairClick(new TileCoord(3, 1, 0), null));
        Assert.Equal("bag_2", runeOnTilePkt.InstanceOrTemplateId);
        Assert.Equal(new TileCoord(3, 1, 0), runeOnTilePkt.TargetTile);
        Assert.False(hud.IsCrosshairArmed);

        // Hotbar de Poção (slot 5 = vital_elixir_flask) dispara UseItemIntentPacket no próprio personagem!
        var potionSlotIdx = hud.Hotbar.FindIndex(h => h.TargetId == "vital_elixir_flask");
        Assert.True(potionSlotIdx >= 0);
        var potPkt = Assert.IsType<UseItemIntentPacket>(hud.TriggerHotbarSlot(potionSlotIdx, preferCrosshairOnTileItems: false));
        Assert.Equal("vital_elixir_flask", potPkt.InstanceOrTemplateId);
        Assert.Equal(100UL, potPkt.TargetEntityId);

        // 4. Corpo adjacente e Chat + Comandos de Party
        hud.ApplyServerPacket(new CorpseSpawnPacket("corpse_7", new TileCoord(1, 0, 0), 2886, "monster.feral_stalker.name", 20, 1), nowSec: 1.2);
        Assert.NotNull(hud.FindNearestLootableCorpse());
        hud.ApplyServerPacket(new CorpseDespawnPacket("corpse_7"), nowSec: 1.5);
        Assert.Null(hud.FindNearestLootableCorpse());

        var partyInvite = Assert.IsType<PartyActionIntentPacket>(hud.SubmitChatLine("/party invite Bruno"));
        Assert.Equal(PartyActionKind.Invite, partyInvite.Action);
        Assert.Equal("Bruno", partyInvite.TargetCharacterName);

        var chatSay = Assert.IsType<SayChatIntentPacket>(hud.SubmitChatLine("Bora descer na masmorra!"));
        Assert.Equal("Bora descer na masmorra!", chatSay.Text);
    }

    [Fact]
    public void InputBuffering_QueuesMidStepTurn_AndDispatchesWith75msPipelineLookaheadFor150msRtt()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(1, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), nowSec: 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(1, "Hero", false, new TileCoord(10, 10, 0), GridDirection.South, 128, 1, 1, 150, 150), nowSec: 0.0);

        // Servidor confirma passo de 4 ticks (200 ms)
        hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(10, 10, 0), new TileCoord(11, 10, 0), GridDirection.East, 4), nowSec: 0.0);

        // 1. Em t = 0.00s, jogador inicia passo Leste -> despacha imediatamente (seq = 1)
        var step1 = hud.RequestOrPumpBufferedMove(GridDirection.East, nowSec: 0.00);
        Assert.NotNull(step1);
        Assert.Equal(GridDirection.East, step1!.Direction);
        Assert.Equal(1U, step1.Sequence);

        // 2. Em t = 0.05s (no meio do passo de 200ms), jogador toca Norte para desviar de área!
        // Não despacha cedo demais, mas guarda Norte no buffer de 1 passo
        Assert.Null(hud.RequestOrPumpBufferedMove(GridDirection.North, nowSec: 0.05));

        // 3. Em t = 0.13s (>= 200ms - 75ms de lookahead p/ compensar RTT de 150ms), mesmo após soltar a tecla (null),
        // o buffer bombeia automaticamente o passo Norte (seq = 2) para chegar ao servidor bem na abertura do tick!
        var bufferedTurn = hud.RequestOrPumpBufferedMove(null, nowSec: 0.13);
        Assert.NotNull(bufferedTurn);
        Assert.Equal(GridDirection.North, bufferedTurn!.Direction);
        Assert.Equal(2U, bufferedTurn.Sequence);
    }

    [Fact]
    public void ServerMoveBuffer_ExecutesEarlyPipelinedStepOnExactCooldownTick_WithoutStutter()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store);
        var hero = new LiveActorState { EntityId = 10, CharacterId = "hero_fluid", Name = "FluidHero" };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        // Tick 1: inicia passo para Leste -> move para (11,10) e agenda cooldown de stepTicks
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        var tick1Out = loop.StepSingleTick();
        var firstStep = tick1Out.Select(e => e.Packet).OfType<EntityStepPacket>().Single(p => p.EntityId == hero.EntityId);
        Assert.Equal(new TileCoord(11, 10, 0), firstStep.To);
        var expectedNextTick = loop.CurrentTick + firstStep.StepDurationTicks;

        // Envia próximo passo 1 tick (50ms) ANTES do cooldown expirar (pipelining): servidor deve bufferizar em vez de descartar!
        while (loop.CurrentTick < expectedNextTick - 2)
            _ = loop.StepSingleTick();

        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.East, 2));
        var earlyOut = loop.StepSingleTick();
        Assert.DoesNotContain(earlyOut, e => e.Packet is EntityStepPacket s && s.EntityId == hero.EntityId);

        // Avança até o tick exato em que o cooldown abre -> o passo bufferizado dispara imediatamente sem 1 tick de pausa!
        IReadOnlyList<OutboundEnvelope> readyOut = [];
        while (loop.CurrentTick < expectedNextTick)
            readyOut = loop.StepSingleTick();

        var secondStep = readyOut.Select(e => e.Packet).OfType<EntityStepPacket>().Single(p => p.EntityId == hero.EntityId);
        Assert.Equal(new TileCoord(11, 10, 0), secondStep.From);
        Assert.Equal(new TileCoord(12, 10, 0), secondStep.To);
    }

    [Fact]
    public void ClientInterpolation_PreservesRenderPosContinuity_AndKeepsWalkAnimSmoothAcrossSteps()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(1, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), nowSec: 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(1, "Hero", false, new TileCoord(10, 10, 0), GridDirection.East, 128, 1, 1, 150, 150), nowSec: 0.0);

        // Passo 1: (10,10) -> (11,10) em 200ms; avança 185ms (RenderPos.X = 10.925)
        hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(10, 10, 0), new TileCoord(11, 10, 0), GridDirection.East, 4), nowSec: 0.0);
        hud.TickAnimations(nowSec: 0.185, dt: 0.185);
        var self = hud.Entities[1];
        var posBeforeSecondStep = self.RenderPos.X;
        Assert.InRange(posBeforeSecondStep, 10.92f, 10.93f);

        // Passo 2 chega 15ms antes de terminar o passo 1: deve partir do RenderPos atual (sem salto abrupto p/ 11.0!)
        hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(11, 10, 0), new TileCoord(12, 10, 0), GridDirection.East, 4), nowSec: 0.185);
        Assert.Equal(posBeforeSecondStep, self.StepFromRenderPos.X, precision: 4);

        hud.TickAnimations(nowSec: 0.201, dt: 0.016);
        Assert.True(self.RenderPos.X > posBeforeSecondStep && self.RenderPos.X < 11.15f);

        // Ao finalizar o passo 2, mantém WalkAnimHoldRemainingSec > 0 por um breve grace period para não piscar frame idle
        hud.TickAnimations(nowSec: 0.400, dt: 0.200);
        Assert.Equal(0, self.StepTotalSec);
        Assert.True(self.WalkAnimHoldRemainingSec > 0);
    }
}
