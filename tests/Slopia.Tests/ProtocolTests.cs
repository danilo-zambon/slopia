using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Xunit;

namespace Slopia.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void ClientMessages_RoundTripSerializeCorrectly()
    {
        ClientMessage[] messages =
        [
            new LoginIntent("Danilo", "mago"),
            new MoveIntent(1, -1),
            new InteractIntent(),
            new JoinBattleIntent("bat_1"),
            new BattleActionIntent("bat_1", BattleActionType.UseSkill, "mon_1", "mag_seta_ignea"),
            new ChatSendIntent("Alguém ajuda na batalha!"),
            new AllocateStatIntent(StatKind.Mag),
            new UnlockSkillNodeIntent("mag_t1_tempestade_arcana"),
            new EquipItemIntent("itm_123", EquipmentSlot.MainHand),
            new UnequipSlotIntent(EquipmentSlot.OffHand),
            new IdentifyItemIntent("itm_relic_01"),
            new ChatSendIntent("Oi grupo!", ChatChannel.Party),
            new ChatSendIntent("Segredo", ChatChannel.Whisper, "Aliado"),
            new PartyIntent("invite", "p2"),
            new TradeIntent("set_gold", Gold: 50),
            new DuelRequestIntent("challenge", "p2"),
            new PvpAttackIntent("p2"),
            new LootCorpseIntent("crp_1"),
            new NpcChatIntent("npc_aldo", "Ola mercador!"),
            new ShopTransactionIntent("npc_aldo", "buy", "pocao_vida"),
            new UseItemIntent("itm_pot_1"),
            new EnterDungeonIntent(21, AsParty: true),
            new LeaveInstanceIntent(),
            new EnterRaidIntent("raid_cinzas_40")
        ];

        foreach (var original in messages)
        {
            var json = ProtocolSerializer.SerializeClient(original);
            var restored = ProtocolSerializer.DeserializeClient(json);

            Assert.NotNull(restored);
            Assert.Equal(original, restored);
        }
    }

    [Fact]
    public void ServerMessages_RoundTripSerializeCorrectly()
    {
        ServerMessage[] messages =
        [
            new WelcomeMessage("p1", "Danilo", "Continente de Slopia", 96, 54, ["###", "#.#", "###"], 20),
            new BattleEndedMessage("bat_1", BattleOutcome.AlliesWon, "Vitória! +40 XP"),
            new LogMessage("combat", "Golpe crítico!"),
            new ErrorMessage("Ação inválida."),
            new PartyUpdateMessage(new PartyStateDto("pty_1", "p1", []), null),
            new TradeUpdateMessage(null, "p2", "Aliado"),
            new DuelInviteMessage("p2", "Aliado"),
            new WorldEventBannerMessage(null, "Evento encerrado"),
            new InstanceStateMessage(null, 96, 54, null, [])
        ];

        foreach (var original in messages)
        {
            var json = ProtocolSerializer.SerializeServer(original);
            var restored = ProtocolSerializer.DeserializeServer(json);

            Assert.NotNull(restored);
            Assert.Equal(original.GetType(), restored.GetType());
        }
    }

    [Fact]
    public void BattleStateMessage_RoundTripsThreeActionQueueAndVisualEvents()
    {
        var battle = new BattleState { BattleId = "bat_rt" };
        var stats = new PrimaryStats(10, 10, 10, 10, 10, 10);
        var derived = StatsCalculator.CalculateDerived(1, stats);
        var p = new CombatantState
        {
            Id = "p1", Name = "Heroi", IsPlayer = true, Side = CombatantSide.Allies,
            Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = derived.MaxMp, MaxMp = derived.MaxMp
        };
        battle.Combatants.Add(p);
        Slopia.Core.Combat.BtaEngine.QueueAction(battle, "p1", BattleActionType.Attack, "m1");
        Slopia.Core.Combat.BtaEngine.QueueAction(battle, "p1", BattleActionType.Defend, null);
        Slopia.Core.Combat.BtaEngine.QueueAction(battle, "p1", BattleActionType.Attack, "m1");
        battle.AddVisualEvent("p1", "m1", "attack", 42, true, "CRIT -42!", ElementType.Physical);

        var json = ProtocolSerializer.SerializeServer(new BattleStateMessage(battle.ToSnapshot()));
        var restored = ProtocolSerializer.DeserializeServer(json) as BattleStateMessage;

        Assert.NotNull(restored);
        var restoredHero = restored.Battle.Combatants.Single(c => c.Id == "p1");
        Assert.NotNull(restoredHero.ActionQueue);
        Assert.Equal(3, restoredHero.ActionQueue.Count);
        Assert.Equal("Atacar", restoredHero.ActionQueue[0].Label);
        Assert.Equal("Defender", restoredHero.ActionQueue[1].Label);
        Assert.NotNull(restored.Battle.RecentVisualEvents);
        Assert.Single(restored.Battle.RecentVisualEvents);
        Assert.Equal(42, restored.Battle.RecentVisualEvents[0].Amount);
    }
}
