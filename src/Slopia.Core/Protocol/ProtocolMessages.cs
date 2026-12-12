using System.Text.Json;
using System.Text.Json.Serialization;
using Slopia.Core.Models;

namespace Slopia.Core.Protocol;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LoginIntent), "login")]
[JsonDerivedType(typeof(MoveIntent), "move")]
[JsonDerivedType(typeof(InteractIntent), "interact")]
[JsonDerivedType(typeof(JoinBattleIntent), "join_battle")]
[JsonDerivedType(typeof(BattleActionIntent), "battle_action")]
[JsonDerivedType(typeof(ChatSendIntent), "chat")]
public abstract record ClientMessage;

public sealed record LoginIntent(string PlayerName) : ClientMessage;
public sealed record MoveIntent(int Dx, int Dy) : ClientMessage;
public sealed record InteractIntent() : ClientMessage;
public sealed record JoinBattleIntent(string BattleId) : ClientMessage;
public sealed record BattleActionIntent(string BattleId, BattleActionType Action, string? TargetId) : ClientMessage;
public sealed record ChatSendIntent(string Text) : ClientMessage;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(WelcomeMessage), "welcome")]
[JsonDerivedType(typeof(WorldSnapshotMessage), "world_snapshot")]
[JsonDerivedType(typeof(BattleStateMessage), "battle_state")]
[JsonDerivedType(typeof(BattleEndedMessage), "battle_ended")]
[JsonDerivedType(typeof(LogMessage), "log")]
[JsonDerivedType(typeof(ErrorMessage), "error")]
public abstract record ServerMessage;

public sealed record WelcomeMessage(
    string PlayerId,
    string PlayerName,
    string ZoneName,
    int MapWidth,
    int MapHeight,
    string[] TileRows,
    int TickRateHz) : ServerMessage;

public sealed record WorldSnapshotMessage(
    long Tick,
    string ZoneName,
    ZoneType CurrentZoneType,
    PlayerSummaryDto Self,
    PrimaryStats SelfStats,
    int Xp,
    int XpToNextLevel,
    List<PlayerSummaryDto> Players,
    List<MonsterSummaryDto> Monsters,
    List<BattleMarkerDto> Battles) : ServerMessage;

public sealed record BattleStateMessage(BattleSnapshotDto Battle) : ServerMessage;

public sealed record BattleEndedMessage(
    string BattleId,
    BattleOutcome Outcome,
    string Summary) : ServerMessage;

public sealed record LogMessage(string Category, string Text) : ServerMessage;

public sealed record ErrorMessage(string Text) : ServerMessage;

public static class ProtocolSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static string SerializeClient(ClientMessage message) =>
        JsonSerializer.Serialize(message, Options);

    public static ClientMessage? DeserializeClient(string json) =>
        JsonSerializer.Deserialize<ClientMessage>(json, Options);

    public static string SerializeServer(ServerMessage message) =>
        JsonSerializer.Serialize(message, Options);

    public static ServerMessage? DeserializeServer(string json) =>
        JsonSerializer.Deserialize<ServerMessage>(json, Options);
}
