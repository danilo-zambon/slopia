namespace Slopia.Contracts;

public enum PacketOpcode : byte
{
    // Client -> Server (0x01 .. 0x3F)
    Ping = 0x01,
    AuthenticateAccount = 0x02,
    SelectCharacter = 0x03,
    MoveStepIntent = 0x04,
    SetTargetIntent = 0x05,
    UseSkillIntent = 0x06,
    SayChatIntent = 0x07,

    // Server -> Client (0x80 .. 0xFE)
    Pong = 0x80,
    AuthResult = 0x81,
    EnterWorld = 0x82,
    EntitySpawn = 0x83,
    EntityDespawn = 0x84,
    EntityStep = 0x85,
    VitalsAndCooldownDelta = 0x86,
    TileEffectVfx = 0x87,
    ContentVersionChanged = 0x88,
    SpeechBubble = 0x89
}

public interface IWirePacket
{
    PacketOpcode Opcode { get; }
}

// --- Client -> Server Intents (Cliente nunca envia dano, acerto ou posição final arbitrária) ---

public sealed record PingPacket(ulong ClientTimestampMs) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.Ping;
}

public sealed record AuthenticateAccountPacket(
    string Login,
    string Password,
    string ClientContentHash) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AuthenticateAccount;
}

public sealed record SelectCharacterPacket(string CharacterId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SelectCharacter;
}

public sealed record MoveStepIntentPacket(GridDirection Direction, uint Sequence) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.MoveStepIntent;
}

public sealed record SetTargetIntentPacket(ulong TargetEntityId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SetTargetIntent;
}

public sealed record UseSkillIntentPacket(
    string SkillId,
    GridDirection Facing,
    ulong TargetEntityId,
    TileCoord? CrosshairTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UseSkillIntent;
}

public sealed record SayChatIntentPacket(byte Channel, string Text, string? WhisperTarget) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SayChatIntent;
}

// --- Server -> Client Authoritative Events / Deltas ---

public sealed record AccountCharacterEntry(
    string CharacterId,
    string Name,
    int Level,
    string PrimarySourceId,
    string SecondarySourceId);

public sealed record PongPacket(ulong ClientTimestampMs, ulong ServerTick) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.Pong;
}

public sealed record AuthResultPacket(
    bool Success,
    string ErrorCodeI18nKey,
    string AccountId,
    IReadOnlyList<AccountCharacterEntry> Characters) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AuthResult;
}

public sealed record EnterWorldPacket(
    ulong SelfEntityId,
    ulong CurrentTick,
    byte TickRateHz,
    TileCoord Position,
    string ContentBundleHash) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EnterWorld;
}

public sealed record EntitySpawnPacket(
    ulong EntityId,
    string NameOrI18nKey,
    bool IsMonster,
    TileCoord Position,
    GridDirection Facing,
    ushort OutfitOrSpriteId,
    byte FootprintW,
    byte FootprintH,
    int Hp,
    int MaxHp) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntitySpawn;
}

public sealed record EntityDespawnPacket(ulong EntityId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntityDespawn;
}

public sealed record EntityStepPacket(
    ulong EntityId,
    TileCoord From,
    TileCoord To,
    GridDirection Facing,
    ushort StepDurationTicks) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntityStep;
}

public sealed record VitalsAndCooldownDeltaPacket(
    ulong EntityId,
    int Hp,
    int MaxHp,
    int PrimaryResource,
    int MaxPrimaryResource,
    string? TriggeredExhaustGroupId,
    ushort ExhaustTicks,
    string? TriggeredSkillId,
    ushort SkillCooldownTicks) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.VitalsAndCooldownDelta;
}

/// <summary>
/// Evento visual autoritativo de habilidade no mapa: carrega exclusivamente especificações do
/// sintetizador procedural próprio (zero IDs de efeitos mágicos de PixelArt/otsp).
/// </summary>
public sealed record TileEffectVfxPacket(
    string SkillId,
    SkillVisualSpec Visual,
    ushort DurationTicks,
    IReadOnlyList<TileCoord> AffectedTiles) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.TileEffectVfx;
}

public sealed record ContentVersionChangedPacket(
    string NewBundleHash,
    int NewRevision) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ContentVersionChanged;
}

public sealed record SpeechBubblePacket(
    ulong SpeakerEntityId,
    string SpeakerName,
    TileCoord Origin,
    byte Channel,
    string Text) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SpeechBubble;
}
