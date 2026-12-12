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
}
