using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Slopia.Contracts;

/// <summary>
/// Codec binário compacto e determinístico para transporte TCP_NODELAY.
/// Frame wire: [uint32 payloadLen (little-endian)] [byte opcode] [payload bytes...]
/// </summary>
public static class PacketCodec
{
    public const int HeaderSize = 5;
    public const int MaxPayloadBytes = 256 * 1024;

    public static byte[] Encode(IWirePacket packet)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        var headerSpan = buffer.GetSpan(HeaderSize);
        headerSpan.Clear();
        buffer.Advance(HeaderSize);

        WritePayload(buffer, packet);

        var totalLen = buffer.WrittenCount;
        var payloadLen = totalLen - HeaderSize;
        if (payloadLen > MaxPayloadBytes)
            throw new InvalidOperationException($"Pacote {packet.Opcode} excedeu MaxPayloadBytes ({payloadLen} > {MaxPayloadBytes}).");

        var result = buffer.WrittenSpan.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0, 4), payloadLen);
        result[4] = (byte)packet.Opcode;
        return result;
    }

    public static bool TryPeekFrameLength(ReadOnlySpan<byte> available, out int totalFrameBytes)
    {
        if (available.Length < HeaderSize)
        {
            totalFrameBytes = 0;
            return false;
        }

        var payloadLen = BinaryPrimitives.ReadInt32LittleEndian(available[..4]);
        if (payloadLen < 0 || payloadLen > MaxPayloadBytes)
            throw new InvalidDataException($"Tamanho de frame inválido no protocolo binário: {payloadLen}.");

        totalFrameBytes = HeaderSize + payloadLen;
        return available.Length >= totalFrameBytes;
    }

    public static IWirePacket DecodeFrame(ReadOnlySpan<byte> fullFrame)
    {
        if (fullFrame.Length < HeaderSize)
            throw new InvalidDataException("Frame menor que o cabeçalho mínimo de 5 bytes.");

        var payloadLen = BinaryPrimitives.ReadInt32LittleEndian(fullFrame[..4]);
        if (payloadLen < 0 || payloadLen > MaxPayloadBytes || fullFrame.Length < HeaderSize + payloadLen)
            throw new InvalidDataException("Comprimento do payload inconsistente com o frame recebido.");

        var opcode = (PacketOpcode)fullFrame[4];
        var reader = new SpanReader(fullFrame.Slice(HeaderSize, payloadLen));
        return ReadPayload(opcode, ref reader);
    }

    private static void WritePayload(IBufferWriter<byte> w, IWirePacket packet)
    {
        switch (packet)
        {
            case PingPacket p:
                WriteUInt64(w, p.ClientTimestampMs);
                break;

            case PongPacket p:
                WriteUInt64(w, p.ClientTimestampMs);
                WriteUInt64(w, p.ServerTick);
                break;

            case AuthenticateAccountPacket p:
                WriteString(w, p.Login);
                WriteString(w, p.Password);
                WriteString(w, p.ClientContentHash);
                WriteBool(w, p.RegisterIfMissing);
                break;

            case CreateCharacterIntentPacket p:
                WriteString(w, p.Name);
                WriteString(w, p.PrimarySourceId);
                WriteString(w, p.SecondarySourceId);
                break;

            case SelectCharacterPacket p:
                WriteString(w, p.CharacterId);
                break;

            case MoveStepIntentPacket p:
                WriteByte(w, (byte)p.Direction);
                WriteUInt32(w, p.Sequence);
                break;

            case SetTargetIntentPacket p:
                WriteUInt64(w, p.TargetEntityId);
                break;

            case UseSkillIntentPacket p:
                WriteString(w, p.SkillId);
                WriteByte(w, (byte)p.Facing);
                WriteUInt64(w, p.TargetEntityId);
                WriteBool(w, p.CrosshairTile.HasValue);
                if (p.CrosshairTile.HasValue)
                    WriteCoord(w, p.CrosshairTile.Value);
                break;

            case SayChatIntentPacket p:
                WriteByte(w, p.Channel);
                WriteString(w, p.Text);
                WriteString(w, p.WhisperTarget ?? string.Empty);
                break;

            case SetCombatModesIntentPacket p:
                WriteByte(w, (byte)p.Stance);
                WriteByte(w, (byte)p.Chase);
                break;

            case UseItemIntentPacket p:
                WriteString(w, p.InstanceOrTemplateId);
                WriteUInt64(w, p.TargetEntityId);
                WriteBool(w, p.TargetTile.HasValue);
                if (p.TargetTile.HasValue)
                    WriteCoord(w, p.TargetTile.Value);
                break;

            case EquipItemIntentPacket p:
                WriteString(w, p.InstanceId);
                WriteBool(w, p.Equip);
                WriteBool(w, p.TargetSlot.HasValue);
                if (p.TargetSlot.HasValue)
                    WriteByte(w, (byte)p.TargetSlot.Value);
                break;

            case LootCorpseIntentPacket p:
                WriteString(w, p.CorpseId);
                break;

            case PartyActionIntentPacket p:
                WriteByte(w, (byte)p.Action);
                WriteString(w, p.TargetCharacterName);
                break;

            case AuthResultPacket p:
                WriteBool(w, p.Success);
                WriteString(w, p.ErrorCodeI18nKey);
                WriteString(w, p.AccountId);
                WriteInt32(w, p.Characters.Count);
                foreach (var c in p.Characters)
                {
                    WriteString(w, c.CharacterId);
                    WriteString(w, c.Name);
                    WriteInt32(w, c.Level);
                    WriteString(w, c.PrimarySourceId);
                    WriteString(w, c.SecondarySourceId);
                }
                break;

            case EnterWorldPacket p:
                WriteUInt64(w, p.SelfEntityId);
                WriteUInt64(w, p.CurrentTick);
                WriteByte(w, p.TickRateHz);
                WriteCoord(w, p.Position);
                WriteString(w, p.ContentBundleHash);
                break;

            case ViewportTilesPacket p:
                WriteCoord(w, p.TopLeft);
                WriteByte(w, p.Width);
                WriteByte(w, p.Height);
                WriteInt32(w, p.Tiles.Length);
                var span = w.GetSpan(p.Tiles.Length);
                p.Tiles.CopyTo(span);
                w.Advance(p.Tiles.Length);
                break;

            case EntitySpawnPacket p:
                WriteUInt64(w, p.EntityId);
                WriteString(w, p.NameOrI18nKey);
                WriteBool(w, p.IsMonster);
                WriteCoord(w, p.Position);
                WriteByte(w, (byte)p.Facing);
                WriteUInt16(w, p.OutfitOrSpriteId);
                WriteByte(w, p.FootprintW);
                WriteByte(w, p.FootprintH);
                WriteInt32(w, p.Hp);
                WriteInt32(w, p.MaxHp);
                WriteByte(w, (byte)p.AggressorMark);
                break;

            case EntityDespawnPacket p:
                WriteUInt64(w, p.EntityId);
                break;

            case EntityStepPacket p:
                WriteUInt64(w, p.EntityId);
                WriteCoord(w, p.From);
                WriteCoord(w, p.To);
                WriteByte(w, (byte)p.Facing);
                WriteUInt16(w, p.StepDurationTicks);
                break;

            case VitalsAndCooldownDeltaPacket p:
                WriteUInt64(w, p.EntityId);
                WriteInt32(w, p.Hp);
                WriteInt32(w, p.MaxHp);
                WriteInt32(w, p.PrimaryResource);
                WriteInt32(w, p.MaxPrimaryResource);
                WriteString(w, p.TriggeredExhaustGroupId ?? string.Empty);
                WriteUInt16(w, p.ExhaustTicks);
                WriteString(w, p.TriggeredSkillId ?? string.Empty);
                WriteUInt16(w, p.SkillCooldownTicks);
                WriteUInt16(w, p.GlobalCooldownTicks);
                break;

            case CombatHitEventPacket p:
                WriteUInt64(w, p.AttackerEntityId);
                WriteUInt64(w, p.TargetEntityId);
                WriteCoord(w, p.TargetPos);
                WriteInt32(w, p.Amount);
                WriteBool(w, p.IsHeal);
                WriteBool(w, p.IsCritical);
                WriteByte(w, p.ElementCode);
                WriteInt32(w, p.TargetHpAfter);
                WriteInt32(w, p.TargetMaxHp);
                break;

            case ProjectileSpawnPacket p:
                WriteCoord(w, p.From);
                WriteCoord(w, p.To);
                WriteUInt16(w, p.TravelTicks);
                WriteVisualSpec(w, p.Visual);
                break;

            case ActorDiedPacket p:
                WriteUInt64(w, p.EntityId);
                WriteString(w, p.KillerNameOrKey);
                WriteCoord(w, p.RespawnPosition);
                break;

            case ProgressDeltaPacket p:
                WriteUInt64(w, p.EntityId);
                WriteInt32(w, p.Level);
                WriteUInt64(w, unchecked((ulong)p.Xp));
                WriteUInt64(w, unchecked((ulong)p.NextLevelXp));
                break;

            case TileEffectVfxPacket p:
                WriteString(w, p.SkillId);
                WriteVisualSpec(w, p.Visual);
                WriteUInt16(w, p.DurationTicks);
                WriteInt32(w, p.AffectedTiles.Count);
                foreach (var tile in p.AffectedTiles)
                    WriteCoord(w, tile);
                break;

            case ContentVersionChangedPacket p:
                WriteString(w, p.NewBundleHash);
                WriteInt32(w, p.NewRevision);
                break;

            case SpeechBubblePacket p:
                WriteUInt64(w, p.SpeakerEntityId);
                WriteString(w, p.SpeakerName);
                WriteCoord(w, p.Origin);
                WriteByte(w, p.Channel);
                WriteString(w, p.Text);
                break;

            case InventorySyncPacket p:
                WriteInt32(w, p.Gold);
                WriteInt32(w, p.CurrentWeightOz);
                WriteInt32(w, p.MaxCapacityOz);
                WriteByte(w, (byte)p.Stance);
                WriteByte(w, (byte)p.Chase);
                WriteString(w, p.PartyId ?? string.Empty);
                WriteInt32(w, p.Items.Count);
                foreach (var it in p.Items)
                {
                    WriteString(w, it.InstanceId);
                    WriteString(w, it.TemplateId);
                    WriteInt32(w, it.Quantity);
                    WriteBool(w, it.EquippedSlotCode.HasValue);
                    if (it.EquippedSlotCode.HasValue)
                        WriteByte(w, it.EquippedSlotCode.Value);
                }
                break;

            case CorpseSpawnPacket p:
                WriteString(w, p.CorpseId);
                WriteCoord(w, p.Position);
                WriteUInt16(w, p.SpriteItemId);
                WriteString(w, p.OwnerNameOrKey);
                WriteInt32(w, p.GoldAmount);
                WriteInt32(w, p.ItemCount);
                break;

            case CorpseDespawnPacket p:
                WriteString(w, p.CorpseId);
                break;

            case SystemLogMessagePacket p:
                WriteByte(w, p.Category);
                WriteString(w, p.Message);
                break;

            case PvpMarkChangedPacket p:
                WriteUInt64(w, p.EntityId);
                WriteByte(w, (byte)p.AggressorMark);
                break;

            default:
                throw new NotSupportedException($"Tipo de pacote não suportado para escrita: {packet.GetType().Name}");
        }
    }

    private static IWirePacket ReadPayload(PacketOpcode opcode, ref SpanReader r)
    {
        switch (opcode)
        {
            case PacketOpcode.Ping:
                return new PingPacket(r.ReadUInt64());

            case PacketOpcode.Pong:
                return new PongPacket(r.ReadUInt64(), r.ReadUInt64());

            case PacketOpcode.AuthenticateAccount:
                return new AuthenticateAccountPacket(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadBool());

            case PacketOpcode.CreateCharacterIntent:
                return new CreateCharacterIntentPacket(r.ReadString(), r.ReadString(), r.ReadString());

            case PacketOpcode.SelectCharacter:
                return new SelectCharacterPacket(r.ReadString());

            case PacketOpcode.MoveStepIntent:
                return new MoveStepIntentPacket((GridDirection)r.ReadByte(), r.ReadUInt32());

            case PacketOpcode.SetTargetIntent:
                return new SetTargetIntentPacket(r.ReadUInt64());

            case PacketOpcode.UseSkillIntent:
            {
                var skillId = r.ReadString();
                var facing = (GridDirection)r.ReadByte();
                var targetId = r.ReadUInt64();
                var hasTile = r.ReadBool();
                TileCoord? tile = hasTile ? r.ReadCoord() : null;
                return new UseSkillIntentPacket(skillId, facing, targetId, tile);
            }

            case PacketOpcode.SayChatIntent:
            {
                var ch = r.ReadByte();
                var text = r.ReadString();
                var whisper = r.ReadString();
                return new SayChatIntentPacket(ch, text, string.IsNullOrEmpty(whisper) ? null : whisper);
            }

            case PacketOpcode.SetCombatModesIntent:
                return new SetCombatModesIntentPacket((FightStance)r.ReadByte(), (ChaseMode)r.ReadByte());

            case PacketOpcode.UseItemIntent:
            {
                var idOrTmpl = r.ReadString();
                var targetId = r.ReadUInt64();
                TileCoord? tile = r.ReadBool() ? r.ReadCoord() : null;
                return new UseItemIntentPacket(idOrTmpl, targetId, tile);
            }

            case PacketOpcode.EquipItemIntent:
            {
                var instId = r.ReadString();
                var equip = r.ReadBool();
                EquipmentSlotKind? slot = r.ReadBool() ? (EquipmentSlotKind)r.ReadByte() : null;
                return new EquipItemIntentPacket(instId, equip, slot);
            }

            case PacketOpcode.LootCorpseIntent:
                return new LootCorpseIntentPacket(r.ReadString());

            case PacketOpcode.PartyActionIntent:
                return new PartyActionIntentPacket((PartyActionKind)r.ReadByte(), r.ReadString());

            case PacketOpcode.AuthResult:
            {
                var ok = r.ReadBool();
                var err = r.ReadString();
                var accId = r.ReadString();
                var count = r.ReadInt32();
                if (count < 0 || count > 64)
                    throw new InvalidDataException($"Quantidade inválida de personagens: {count}");
                var list = new List<AccountCharacterEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    list.Add(new AccountCharacterEntry(
                        r.ReadString(),
                        r.ReadString(),
                        r.ReadInt32(),
                        r.ReadString(),
                        r.ReadString()));
                }
                return new AuthResultPacket(ok, err, accId, list);
            }

            case PacketOpcode.EnterWorld:
                return new EnterWorldPacket(
                    r.ReadUInt64(),
                    r.ReadUInt64(),
                    r.ReadByte(),
                    r.ReadCoord(),
                    r.ReadString());

            case PacketOpcode.ViewportTiles:
            {
                var topLeft = r.ReadCoord();
                var width = r.ReadByte();
                var height = r.ReadByte();
                var len = r.ReadInt32();
                if (len < 0 || len > 4096)
                    throw new InvalidDataException($"Comprimento de ViewportTiles inválido: {len}");
                var bytes = r.ReadBytes(len);
                return new ViewportTilesPacket(topLeft, width, height, bytes);
            }

            case PacketOpcode.EntitySpawn:
                return new EntitySpawnPacket(
                    r.ReadUInt64(),
                    r.ReadString(),
                    r.ReadBool(),
                    r.ReadCoord(),
                    (GridDirection)r.ReadByte(),
                    r.ReadUInt16(),
                    r.ReadByte(),
                    r.ReadByte(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    (PvpAggressorMark)r.ReadByte());

            case PacketOpcode.EntityDespawn:
                return new EntityDespawnPacket(r.ReadUInt64());

            case PacketOpcode.EntityStep:
                return new EntityStepPacket(
                    r.ReadUInt64(),
                    r.ReadCoord(),
                    r.ReadCoord(),
                    (GridDirection)r.ReadByte(),
                    r.ReadUInt16());

            case PacketOpcode.VitalsAndCooldownDelta:
            {
                var id = r.ReadUInt64();
                var hp = r.ReadInt32();
                var maxHp = r.ReadInt32();
                var res = r.ReadInt32();
                var maxRes = r.ReadInt32();
                var exGroup = r.ReadString();
                var exTicks = r.ReadUInt16();
                var skId = r.ReadString();
                var skTicks = r.ReadUInt16();
                var gcdTicks = r.ReadUInt16();
                return new VitalsAndCooldownDeltaPacket(
                    id,
                    hp,
                    maxHp,
                    res,
                    maxRes,
                    string.IsNullOrEmpty(exGroup) ? null : exGroup,
                    exTicks,
                    string.IsNullOrEmpty(skId) ? null : skId,
                    skTicks,
                    gcdTicks);
            }

            case PacketOpcode.CombatHitEvent:
                return new CombatHitEventPacket(
                    r.ReadUInt64(),
                    r.ReadUInt64(),
                    r.ReadCoord(),
                    r.ReadInt32(),
                    r.ReadBool(),
                    r.ReadBool(),
                    r.ReadByte(),
                    r.ReadInt32(),
                    r.ReadInt32());

            case PacketOpcode.ProjectileSpawn:
                return new ProjectileSpawnPacket(
                    r.ReadCoord(),
                    r.ReadCoord(),
                    r.ReadUInt16(),
                    ReadVisualSpec(ref r));

            case PacketOpcode.ActorDied:
                return new ActorDiedPacket(
                    r.ReadUInt64(),
                    r.ReadString(),
                    r.ReadCoord());

            case PacketOpcode.ProgressDelta:
                return new ProgressDeltaPacket(
                    r.ReadUInt64(),
                    r.ReadInt32(),
                    unchecked((long)r.ReadUInt64()),
                    unchecked((long)r.ReadUInt64()));

            case PacketOpcode.TileEffectVfx:
            {
                var skillId = r.ReadString();
                var visual = ReadVisualSpec(ref r);
                var dur = r.ReadUInt16();
                var tileCount = r.ReadInt32();
                if (tileCount < 0 || tileCount > 1024)
                    throw new InvalidDataException($"Quantidade inválida de tiles em VFX: {tileCount}");
                var tiles = new List<TileCoord>(tileCount);
                for (var i = 0; i < tileCount; i++)
                    tiles.Add(r.ReadCoord());
                return new TileEffectVfxPacket(skillId, visual, dur, tiles);
            }

            case PacketOpcode.ContentVersionChanged:
                return new ContentVersionChangedPacket(r.ReadString(), r.ReadInt32());

            case PacketOpcode.SpeechBubble:
                return new SpeechBubblePacket(
                    r.ReadUInt64(),
                    r.ReadString(),
                    r.ReadCoord(),
                    r.ReadByte(),
                    r.ReadString());

            case PacketOpcode.InventorySync:
            {
                var gold = r.ReadInt32();
                var weight = r.ReadInt32();
                var maxCap = r.ReadInt32();
                var stance = (FightStance)r.ReadByte();
                var chase = (ChaseMode)r.ReadByte();
                var party = r.ReadString();
                var count = r.ReadInt32();
                if (count < 0 || count > 512)
                    throw new InvalidDataException($"Quantidade inválida de itens no InventorySync: {count}");
                var list = new List<InventoryItemWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    var inst = r.ReadString();
                    var tmpl = r.ReadString();
                    var qty = r.ReadInt32();
                    byte? slot = r.ReadBool() ? r.ReadByte() : null;
                    list.Add(new InventoryItemWireEntry(inst, tmpl, qty, slot));
                }
                return new InventorySyncPacket(gold, weight, maxCap, stance, chase, string.IsNullOrEmpty(party) ? null : party, list);
            }

            case PacketOpcode.CorpseSpawn:
                return new CorpseSpawnPacket(
                    r.ReadString(),
                    r.ReadCoord(),
                    r.ReadUInt16(),
                    r.ReadString(),
                    r.ReadInt32(),
                    r.ReadInt32());

            case PacketOpcode.CorpseDespawn:
                return new CorpseDespawnPacket(r.ReadString());

            case PacketOpcode.SystemLogMessage:
                return new SystemLogMessagePacket(r.ReadByte(), r.ReadString());

            case PacketOpcode.PvpMarkChanged:
                return new PvpMarkChangedPacket(r.ReadUInt64(), (PvpAggressorMark)r.ReadByte());

            default:
                throw new InvalidDataException($"Opcode desconhecido no protocolo binário: 0x{(byte)opcode:X2}");
        }
    }

    private static void WriteVisualSpec(IBufferWriter<byte> w, SkillVisualSpec v)
    {
        WriteByte(w, (byte)v.Archetype);
        WriteString(w, v.PrimaryColorHex);
        WriteString(w, v.SecondaryColorHex);
        WriteString(w, v.AccentColorHex);
        WriteInt32(w, v.Seed);
        WriteByte(w, v.FrameCount);
        WriteInt32(w, BitConverter.SingleToInt32Bits(v.Scale));
    }

    private static SkillVisualSpec ReadVisualSpec(ref SpanReader r)
    {
        var arch = (ProceduralVfxArchetype)r.ReadByte();
        var c1 = r.ReadString();
        var c2 = r.ReadString();
        var c3 = r.ReadString();
        var seed = r.ReadInt32();
        var frames = r.ReadByte();
        var scale = BitConverter.Int32BitsToSingle(r.ReadInt32());
        return new SkillVisualSpec(arch, c1, c2, c3, seed, frames, scale);
    }

    private static void WriteByte(IBufferWriter<byte> w, byte v)
    {
        var s = w.GetSpan(1);
        s[0] = v;
        w.Advance(1);
    }

    private static void WriteBool(IBufferWriter<byte> w, bool v) => WriteByte(w, v ? (byte)1 : (byte)0);

    private static void WriteUInt16(IBufferWriter<byte> w, ushort v)
    {
        var s = w.GetSpan(2);
        BinaryPrimitives.WriteUInt16LittleEndian(s, v);
        w.Advance(2);
    }

    private static void WriteInt32(IBufferWriter<byte> w, int v)
    {
        var s = w.GetSpan(4);
        BinaryPrimitives.WriteInt32LittleEndian(s, v);
        w.Advance(4);
    }

    private static void WriteUInt32(IBufferWriter<byte> w, uint v)
    {
        var s = w.GetSpan(4);
        BinaryPrimitives.WriteUInt32LittleEndian(s, v);
        w.Advance(4);
    }

    private static void WriteUInt64(IBufferWriter<byte> w, ulong v)
    {
        var s = w.GetSpan(8);
        BinaryPrimitives.WriteUInt64LittleEndian(s, v);
        w.Advance(8);
    }

    private static void WriteCoord(IBufferWriter<byte> w, TileCoord c)
    {
        var s = w.GetSpan(9);
        BinaryPrimitives.WriteInt32LittleEndian(s[..4], c.X);
        BinaryPrimitives.WriteInt32LittleEndian(s.Slice(4, 4), c.Y);
        s[8] = unchecked((byte)c.Z);
        w.Advance(9);
    }

    private static void WriteString(IBufferWriter<byte> w, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            WriteUInt16(w, 0);
            return;
        }

        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount > ushort.MaxValue)
            throw new InvalidOperationException("String excede 65535 bytes no protocolo binário.");

        WriteUInt16(w, (ushort)byteCount);
        var span = w.GetSpan(byteCount);
        Encoding.UTF8.GetBytes(value, span);
        w.Advance(byteCount);
    }

    private ref struct SpanReader(ReadOnlySpan<byte> span)
    {
        private ReadOnlySpan<byte> _span = span;
        private int _pos = 0;

        public byte ReadByte()
        {
            Ensure(1);
            return _span[_pos++];
        }

        public byte[] ReadBytes(int count)
        {
            Ensure(count);
            var arr = _span.Slice(_pos, count).ToArray();
            _pos += count;
            return arr;
        }

        public bool ReadBool() => ReadByte() != 0;

        public ushort ReadUInt16()
        {
            Ensure(2);
            var v = BinaryPrimitives.ReadUInt16LittleEndian(_span.Slice(_pos, 2));
            _pos += 2;
            return v;
        }

        public int ReadInt32()
        {
            Ensure(4);
            var v = BinaryPrimitives.ReadInt32LittleEndian(_span.Slice(_pos, 4));
            _pos += 4;
            return v;
        }

        public uint ReadUInt32()
        {
            Ensure(4);
            var v = BinaryPrimitives.ReadUInt32LittleEndian(_span.Slice(_pos, 4));
            _pos += 4;
            return v;
        }

        public ulong ReadUInt64()
        {
            Ensure(8);
            var v = BinaryPrimitives.ReadUInt64LittleEndian(_span.Slice(_pos, 8));
            _pos += 8;
            return v;
        }

        public TileCoord ReadCoord()
        {
            var x = ReadInt32();
            var y = ReadInt32();
            var z = unchecked((sbyte)ReadByte());
            return new TileCoord(x, y, z);
        }

        public string ReadString()
        {
            var len = ReadUInt16();
            if (len == 0)
                return string.Empty;
            Ensure(len);
            var str = Encoding.UTF8.GetString(_span.Slice(_pos, len));
            _pos += len;
            return str;
        }

        private readonly void Ensure(int bytes)
        {
            if (_pos + bytes > _span.Length)
                throw new InvalidDataException("Fim inesperado do payload binário.");
        }
    }
}
