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
            new LoginIntent("Danilo"),
            new MoveIntent(1, -1),
            new InteractIntent(),
            new JoinBattleIntent("bat_1"),
            new BattleActionIntent("bat_1", BattleActionType.Attack, "mon_1"),
            new ChatSendIntent("Alguém ajuda na batalha!")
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
            new WelcomeMessage("p1", "Danilo", "Planícies de Slopia", 64, 34, ["###", "#.#", "###"], 20),
            new BattleEndedMessage("bat_1", BattleOutcome.AlliesWon, "Vitória! +40 XP"),
            new LogMessage("combat", "Golpe crítico!"),
            new ErrorMessage("Ação inválida.")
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
