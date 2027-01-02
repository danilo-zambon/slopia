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
                WriteString(w, p.VocationId);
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

            case SummonCommandIntentPacket p:
                WriteByte(w, (byte)p.Command);
                WriteUInt64(w, p.TargetEntityId);
                WriteBool(w, p.AnchorTile.HasValue);
                if (p.AnchorTile.HasValue)
                    WriteCoord(w, p.AnchorTile.Value);
                break;

            case SelectSkillModifierIntentPacket p:
                WriteString(w, p.SkillId);
                WriteString(w, p.VariantId ?? string.Empty);
                WriteUInt64(w, unchecked((ulong)BitConverter.DoubleToInt64Bits(p.IntensityRatio)));
                break;

            case TriggerRemoteSkillActionIntentPacket p:
                WriteString(w, p.SkillIdOrMarkTag);
                WriteByte(w, p.SubActionCode);
                WriteBool(w, p.TargetTile.HasValue);
                if (p.TargetTile.HasValue)
                    WriteCoord(w, p.TargetTile.Value);
                break;

            case AllocateTreeNodeIntentPacket p:
                WriteString(w, p.TargetNodeOrBridgeId);
                break;

            case RespecTreeIntentPacket:
                break;

            case AdminSetIndividualitiesIntentPacket p:
                WriteInt32(w, p.IndividualityIds.Count);
                foreach (var id in p.IndividualityIds)
                    WriteString(w, id ?? string.Empty);
                break;

            case DeleteCharacterIntentPacket p:
                WriteString(w, p.CharacterId);
                break;

            case UpdateCharacterSettingsIntentPacket p:
                WriteByte(w, p.DisplayMode);
                WriteByte(w, p.FontSize);
                break;

            case CharacterSettingsSyncPacket p:
                WriteByte(w, p.DisplayMode);
                WriteByte(w, p.FontSize);
                break;

            case CharacterTreeSyncPacket p:
                WriteString(w, p.VocationId);
                WriteUInt64(w, p.TreeSeed);
                WriteInt32(w, p.SpentPoints);
                WriteInt32(w, p.MaxSkillPoints);
                WriteInt32(w, p.RespecCount);
                WriteInt32(w, p.NextRespecGoldCost);
                WriteInt32(w, p.AssignedVariantIds.Count);
                foreach (var v in p.AssignedVariantIds) WriteString(w, v);
                WriteInt32(w, p.AllocatedNodeOrBridgeIds.Count);
                foreach (var a in p.AllocatedNodeOrBridgeIds) WriteString(w, a);
                WriteInt32(w, p.VisibleBridgeIds.Count);
                foreach (var b in p.VisibleBridgeIds) WriteString(w, b);
                WriteBool(w, p.IsAdminAccount);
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
                    WriteString(w, c.VocationId);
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
                WriteUInt64(w, p.OwnerEntityId);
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
                    var rolledCount = it.RolledSkillIds?.Count ?? 0;
                    WriteByte(w, (byte)Math.Min(byte.MaxValue, rolledCount));
                    if (it.RolledSkillIds is not null)
                    {
                        foreach (var sid in it.RolledSkillIds)
                            WriteString(w, sid);
                    }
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

            case SkillBarOverrideDeltaPacket p:
                WriteUInt64(w, p.EntityId);
                WriteString(w, p.OverrideSourceId);
                WriteBool(w, p.LockedUntilCondition);
                WriteInt32(w, p.ActiveSkillIds.Count);
                foreach (var sid in p.ActiveSkillIds)
                    WriteString(w, sid);
                break;

            case SecondaryMetersDeltaPacket p:
                WriteUInt64(w, p.EntityId);
                WriteInt32(w, p.Meters.Count);
                foreach (var m in p.Meters)
                {
                    WriteString(w, m.MeterId);
                    WriteInt32(w, m.CurrentValue);
                    WriteInt32(w, m.MinValue);
                    WriteInt32(w, m.MaxValue);
                }
                break;

            case PerceptualProjectionDeltaPacket p:
                WriteByte(w, p.FilterKind);
                WriteUInt64(w, p.SubjectEntityId);
                WriteUInt16(w, p.DurationTicks);
                WriteInt32(w, p.PredictedOrSpoofedTiles.Count);
                foreach (var tc in p.PredictedOrSpoofedTiles)
                    WriteCoord(w, tc);
                WriteString(w, p.MetadataTag ?? string.Empty);
                break;

            case AllocateAttributePointIntentPacket p:
                WriteByte(w, p.AttributeCode);
                WriteUInt16(w, p.Amount);
                break;

            case RespecAttributesIntentPacket:
                break;

            case UpdateHotbarIntentPacket p:
                WriteHotbarEntries(w, p.Slots);
                break;

            case CharacterHotbarSyncPacket p:
                WriteHotbarEntries(w, p.Slots);
                break;

            case UpdateAutoCombatConfigIntentPacket p:
                WriteAutoCombatConfig(w, p.Config);
                break;

            case AutoCombatConfigSyncPacket p:
                WriteAutoCombatConfig(w, p.Config);
                break;

            case DropItemToGroundIntentPacket p:
                WriteString(w, p.InstanceId ?? string.Empty);
                WriteCoord(w, p.TargetTile);
                break;

            case PickupGroundItemIntentPacket p:
                WriteString(w, p.GroundItemId ?? string.Empty);
                break;

            case GroundItemSpawnPacket p:
                WriteString(w, p.GroundItemId ?? string.Empty);
                WriteCoord(w, p.Position);
                WriteString(w, p.TemplateId ?? string.Empty);
                WriteUInt16(w, p.SpriteItemId);
                WriteInt32(w, p.Quantity);
                break;

            case GroundItemDespawnPacket p:
                WriteString(w, p.GroundItemId ?? string.Empty);
                break;

            case NpcShopActionIntentPacket p:
                WriteString(w, p.NpcId ?? string.Empty);
                WriteByte(w, p.ActionKind);
                WriteString(w, p.ItemTemplateOrInstanceId ?? string.Empty);
                WriteUInt16(w, p.Quantity);
                break;

            case InteractWorldTileIntentPacket p:
                WriteCoord(w, p.Tile);
                WriteString(w, p.OptionId ?? string.Empty);
                break;

            case RichViewportTilesPacket p:
                WriteCoord(w, p.TopLeft);
                WriteByte(w, p.Width);
                WriteByte(w, p.Height);
                WriteInt32(w, p.RichCells.Length);
                var rcSpan = w.GetSpan(p.RichCells.Length);
                p.RichCells.CopyTo(rcSpan);
                w.Advance(p.RichCells.Length);
                WriteBool(w, p.UpperFloorCells is { Length: > 0 });
                if (p.UpperFloorCells is { Length: > 0 } upper)
                {
                    WriteInt32(w, upper.Length);
                    var upSpan = w.GetSpan(upper.Length);
                    upper.CopyTo(upSpan);
                    w.Advance(upper.Length);
                }
                break;

            case NpcShopCatalogSyncPacket p:
                WriteString(w, p.NpcId ?? string.Empty);
                WriteString(w, p.ShopTitle ?? string.Empty);
                WriteString(w, p.CategoryTag ?? string.Empty);
                WriteInt32(w, p.Offers.Count);
                foreach (var o in p.Offers)
                {
                    WriteString(w, o.ItemTemplateId ?? string.Empty);
                    WriteInt32(w, o.BuyPriceGold);
                    WriteInt32(w, o.SellPriceGold);
                }
                break;

            case CharacterAttributesSyncPacket p:
                WriteInt32(w, p.Level);
                WriteInt32(w, p.SpentPoints);
                WriteInt32(w, p.MaxAttributePoints);
                WriteInt32(w, p.Might);
                WriteInt32(w, p.Fortitude);
                WriteInt32(w, p.Focus);
                WriteInt32(w, p.Willpower);
                WriteInt32(w, p.Agility);
                WriteInt32(w, p.Precision);
                WriteInt32(w, p.AttackPower);
                WriteInt32(w, p.Defense);
                WriteInt32(w, p.CritChancePermille);
                WriteInt32(w, p.CooldownReductionMs);
                WriteInt32(w, p.EnergyRegenPerSec);
                WriteInt32(w, p.DefensePoints);
                WriteInt32(w, p.MaxEnergyPoints);
                WriteInt32(w, p.CooldownHastePoints);
                WriteInt32(w, p.AttackSpeedPoints);
                WriteInt32(w, p.VitalRegenPoints);
                WriteInt32(w, p.CritDamagePoints);
                WriteInt32(w, p.MagicResistPoints);
                WriteInt32(w, p.LifestealPoints);
                WriteInt32(w, p.TenacityPoints);
                WriteInt32(w, p.DefensePenetrationPoints);
                WriteInt32(w, p.SummonPowerPoints);
                WriteInt32(w, p.EvasionPoints);
                WriteInt32(w, p.PhysicalMitigationPermille);
                WriteInt32(w, p.MagicDefense);
                WriteInt32(w, p.MagicMitigationPermille);
                WriteInt32(w, p.CritDamagePercent);
                WriteInt32(w, p.CooldownReductionPermille);
                WriteInt32(w, p.HpRegenPerSec);
                WriteInt32(w, p.AttackSpeedBonusPermille);
                WriteInt32(w, p.EffectiveAutoAttackMs);
                WriteInt32(w, p.MoveSpeedBonusPermille);
                WriteInt32(w, p.SkillPowerBonusPermille);
                WriteInt32(w, p.LifestealPermille);
                WriteInt32(w, p.TenacityPermille);
                WriteInt32(w, p.DefensePenetrationPermille);
                WriteInt32(w, p.SummonPowerBonusPermille);
                WriteInt32(w, p.EvasionPermille);
                WriteInt32(w, p.StatusDurationPoints);
                WriteInt32(w, p.StatusDurationBonusPermille);
                WriteInt32(w, p.StatusPotencyPoints);
                WriteInt32(w, p.StatusPotencyBonusPermille);
                WriteInt32(w, p.SummonDurationPoints);
                WriteInt32(w, p.SummonDurationBonusPermille);
                WriteInt32(w, p.AreaSizePoints);
                WriteInt32(w, p.AreaSizeBonusPermille);
                WriteInt32(w, p.SkillResetPoints);
                WriteInt32(w, p.SkillResetChancePermille);
                WriteInt32(w, p.LuckPoints);
                WriteInt32(w, p.LuckBonusPermille);
                break;

            case SkillCinematicVfxPacket p:
                WriteString(w, p.SkillId ?? string.Empty);
                WriteString(w, p.VfxAssetId ?? string.Empty);
                WriteString(w, p.SecondaryAssetId ?? string.Empty);
                WriteByte(w, (byte)p.AnchorMode);
                WriteByte(w, (byte)p.BlendMode);
                WriteCoord(w, p.OriginTile);
                WriteCoord(w, p.TargetTile);
                WriteUInt64(w, p.AnchorEntityId);
                WriteInt32(w, BitConverter.SingleToInt32Bits(p.WorldScaleTiles));
                WriteUInt16(w, p.DurationTicks);
                WriteInt32(w, BitConverter.SingleToInt32Bits(p.RotationRad));
                WriteString(w, p.TintHex ?? string.Empty);
                break;

            case ActiveDomainSyncPacket p:
                WriteInt32(w, p.Domains.Count);
                foreach (var d in p.Domains)
                {
                    WriteUInt64(w, d.OwnerEntityId);
                    WriteString(w, d.SkillId ?? string.Empty);
                    WriteString(w, d.DomainThemeId ?? string.Empty);
                    WriteString(w, d.CenterpieceAssetId ?? string.Empty);
                    WriteString(w, d.BackdropAssetId ?? string.Empty);
                    WriteCoord(w, d.Center);
                    WriteByte(w, d.RadiusSqm);
                    WriteUInt16(w, d.RemainingTicks);
                    WriteUInt16(w, d.TotalDurationTicks);
                    WriteString(w, d.PrimaryColorHex ?? "#6366F1");
                }
                break;

            case ActiveTetherSyncPacket p:
                WriteInt32(w, p.Tethers.Count);
                foreach (var t in p.Tethers)
                {
                    WriteUInt64(w, t.SourceEntityId);
                    WriteUInt64(w, t.TargetEntityId);
                    WriteCoord(w, t.TargetFallbackTile);
                    WriteString(w, t.ColorHex ?? "#EC4899");
                    WriteString(w, t.StyleKind ?? "bungee_gum");
                    WriteUInt16(w, t.RemainingTicks);
                }
                break;

            case ActorAuraAndChannelSyncPacket p:
                WriteUInt64(w, p.EntityId);
                WriteString(w, p.ChannelSkillId ?? string.Empty);
                WriteInt32(w, BitConverter.SingleToInt32Bits(p.ChannelProgress01));
                WriteString(w, p.ChannelAssetId ?? string.Empty);
                WriteInt32(w, p.ActiveAuraAssetIds.Count);
                foreach (var a in p.ActiveAuraAssetIds)
                    WriteString(w, a ?? string.Empty);
                WriteBool(w, p.HasAfterimageTrail);
                WriteBool(w, p.HasInfinityBarrier);
                WriteBool(w, p.InZoneState);
                var toggles = p.ActiveToggleSkillIds;
                WriteInt32(w, toggles?.Count ?? 0);
                if (toggles is not null)
                {
                    foreach (var tid in toggles)
                        WriteString(w, tid ?? string.Empty);
                }
                break;

            case CinematicImpactEventPacket p:
                WriteCoord(w, p.Epicenter);
                WriteUInt16(w, p.HitstopMs);
                WriteByte(w, (byte)p.FlashMode);
                WriteUInt16(w, p.FlashDurationMs);
                WriteByte(w, p.CameraShakePx);
                WriteUInt16(w, p.CameraShakeDurationMs);
                break;

            case TargetLockSyncPacket p:
                WriteUInt64(w, p.TargetEntityId);
                break;

            case ActorActiveEffectsSyncPacket p:
            {
                var count = Math.Min(32, p.Effects.Count);
                WriteInt32(w, count);
                for (var i = 0; i < count; i++)
                {
                    var e = p.Effects[i];
                    WriteString(w, e.EffectId ?? string.Empty);
                    WriteByte(w, e.Category);
                    WriteString(w, e.Title ?? string.Empty);
                    WriteString(w, e.Details ?? string.Empty);
                    WriteString(w, e.IconSkillId ?? string.Empty);
                    WriteString(w, e.AccentColorHex ?? "#38BDF8");
                    WriteUInt32(w, e.RemainingMs);
                    WriteUInt32(w, e.TotalDurationMs);
                }
                var stats = p.LiveStats;
                var sCount = stats is null ? 0 : Math.Min(32, stats.Count);
                WriteInt32(w, sCount);
                for (var i = 0; i < sCount; i++)
                {
                    var s = stats![i];
                    WriteByte(w, s.StatCode);
                    WriteInt32(w, s.BaseValue);
                    WriteInt32(w, s.BuffDelta);
                    WriteInt32(w, s.TotalValue);
                    WriteByte(w, s.UnitKind);
                }
                break;
            }

            case SelectTenShadowIntentPacket p:
                WriteByte(w, unchecked((byte)p.ShadowIndex));
                break;

            case ActorSpecialKitSyncPacket p:
            {
                var cCount = Math.Min(128, p.CopiedSkillIds.Count);
                WriteInt32(w, cCount);
                for (var i = 0; i < cCount; i++)
                    WriteString(w, p.CopiedSkillIds[i] ?? string.Empty);

                WriteByte(w, unchecked((byte)p.SelectedTenShadowIndex));

                var spCount = Math.Min(256, p.CapturedSpirits.Count);
                WriteInt32(w, spCount);
                for (var i = 0; i < spCount; i++)
                {
                    var sp = p.CapturedSpirits[i];
                    WriteString(w, sp.SpiritId ?? string.Empty);
                    WriteString(w, sp.DisplayName ?? string.Empty);
                    WriteInt32(w, sp.Level);
                    WriteUInt16(w, sp.OutfitId);
                    WriteInt32(w, sp.CurrentHp);
                    WriteInt32(w, sp.MaxHp);
                    WriteByte(w, sp.IsDeployed ? (byte)1 : (byte)0);
                    WriteInt32(w, sp.SkillCount);
                }

                var relics = p.PoraoRelics;
                var rCount = relics is null ? 0 : Math.Min(32, relics.Count);
                WriteInt32(w, rCount);
                for (var i = 0; i < rCount; i++)
                {
                    WriteString(w, relics![i].RelicId ?? string.Empty);
                    WriteInt32(w, relics[i].GlitchSeed);
                }
                WriteByte(w, unchecked((byte)p.SelectedPoraoSlotIndex));
                WriteByte(w, unchecked((byte)p.PoraoNextReplaceSlotIndex));
                WriteUInt32(w, p.NextPoraoRelicMs);
                WriteByte(w, p.PoraoGeneratorActive ? (byte)1 : (byte)0);
                WriteString(w, p.PoraoActiveTransformations ?? string.Empty);

                var fams = p.ActivePoraoFamiliars;
                var fCount = fams is null ? 0 : Math.Min(32, fams.Count);
                WriteInt32(w, fCount);
                for (var i = 0; i < fCount; i++)
                {
                    WriteString(w, fams![i].RelicId ?? string.Empty);
                    WriteByte(w, fams[i].FamiliarKind);
                }
                WriteByte(w, p.HolyMantleShieldUp ? (byte)1 : (byte)0);
                break;
            }

            case SelectPoraoRelicSlotIntentPacket p:
                WriteByte(w, unchecked((byte)p.SlotIndex));
                break;

            case PhysicsWorldEntitiesSyncPacket p:
            {
                var pCount = Math.Min(1200, p.Projectiles.Count);
                WriteInt32(w, pCount);
                for (var i = 0; i < pCount; i++)
                {
                    var pr = p.Projectiles[i];
                    WriteUInt32(w, pr.ProjId);
                    WriteByte(w, pr.VisualKind);
                    WriteInt32(w, BitConverter.SingleToInt32Bits(pr.X));
                    WriteInt32(w, BitConverter.SingleToInt32Bits(pr.Y));
                    WriteByte(w, unchecked((byte)pr.Z));
                    WriteInt32(w, BitConverter.SingleToInt32Bits(pr.Vx));
                    WriteInt32(w, BitConverter.SingleToInt32Bits(pr.Vy));
                    WriteInt32(w, BitConverter.SingleToInt32Bits(pr.Scale));
                    WriteUInt32(w, pr.ColorRgba);
                    WriteByte(w, pr.Flags);
                }

                var cCount = Math.Min(256, p.Creeps.Count);
                WriteInt32(w, cCount);
                for (var i = 0; i < cCount; i++)
                {
                    var cr = p.Creeps[i];
                    WriteInt32(w, cr.TileX);
                    WriteInt32(w, cr.TileY);
                    WriteByte(w, unchecked((byte)cr.Z));
                    WriteByte(w, cr.CreepKind);
                    WriteInt32(w, BitConverter.SingleToInt32Bits(cr.RemainingRatio01));
                }
                break;
            }

            case WaystoneListSyncPacket p:
            {
                WriteUInt64(w, p.WorldSeed);
                WriteString(w, p.ActiveRegionName ?? string.Empty);
                WriteBool(w, p.OpenModalNow);
                WriteUInt32(w, p.ReturnCapitalCooldownSec);
                var count = Math.Min(512, p.UnlockedWaystones.Count);
                WriteInt32(w, count);
                for (var i = 0; i < count; i++)
                {
                    var ws = p.UnlockedWaystones[i];
                    WriteString(w, ws.WaystoneId);
                    WriteString(w, ws.DisplayName);
                    WriteByte(w, ws.Kind);
                    WriteByte(w, ws.Biome);
                    WriteInt32(w, ws.RecommendedLevel);
                    WriteCoord(w, ws.Position);
                }
                break;
            }

            case TeleportToWaystoneIntentPacket p:
            {
                WriteString(w, p.WaystoneId ?? string.Empty);
                WriteBool(w, p.SourceWaystoneTile.HasValue);
                if (p.SourceWaystoneTile.HasValue)
                    WriteCoord(w, p.SourceWaystoneTile.Value);
                WriteBool(w, p.IsReturnToCapitalShortcut);
                break;
            }

            case WorldLandmarksSyncPacket p:
            {
                WriteString(w, p.ActiveRegionName ?? string.Empty);
                WriteInt32(w, p.ActiveRegionLevelMin);
                WriteInt32(w, p.ActiveRegionLevelMax);
                WriteUInt64(w, p.WorldSeed);
                var bCount = Math.Min(256, p.Banners.Count);
                WriteInt32(w, bCount);
                for (var i = 0; i < bCount; i++)
                {
                    var b = p.Banners[i];
                    WriteByte(w, b.Kind);
                    WriteCoord(w, b.Position);
                    WriteString(w, b.Title ?? string.Empty);
                    WriteString(w, b.Subtitle ?? string.Empty);
                    WriteString(w, b.AccentHex ?? "#66E5FF");
                }
                break;
            }

            case ArchonSubSkillIntentPacket p:
            {
                WriteByte(w, (byte)p.SubAction);
                WriteUInt64(w, p.TargetEntityId);
                WriteUInt64(w, p.SecondaryTargetEntityId);
                WriteBool(w, p.TargetTile.HasValue);
                if (p.TargetTile.HasValue)
                    WriteCoord(w, p.TargetTile.Value);
                WriteByte(w, p.ModifierFlags);
                break;
            }

            case ArchonWorldStateSyncPacket p:
            {
                byte flags = 0;
                if (p.SelfHasArchonIdentity) flags |= 1 << 0;
                if (p.SelfHasInfiniteStats) flags |= 1 << 1;
                if (p.SelfIsTrueInvisible) flags |= 1 << 2;
                if (p.SelfHasSixPathsActive) flags |= 1 << 3;
                if (p.SelfHasInviolableActive) flags |= 1 << 4;
                if (p.SelfHasSubmissionAuraActive) flags |= 1 << 5;
                if (p.SelfHasDragonDiveActive) flags |= 1 << 6;
                if (p.SelfHasEternalFlameAuraActive) flags |= 1 << 7;
                WriteByte(w, flags);
                WriteUInt32(w, p.SelfPantheonBlessingRemainingMs);
                WriteUInt32(w, p.WorldTimeStopRemainingMs);
                WriteUInt64(w, p.TimeStopOwnerEntityId);
                WriteBool(w, p.SelfIsUnderSovereignWill);
                WriteUInt64(w, p.SelfSovereignWillTargetId);
                WriteString(w, p.RouletteSkillName ?? string.Empty);
                WriteString(w, p.RouletteClassName ?? string.Empty);
                WriteUInt32(w, p.RouletteRemainingMs);
                WriteUInt32(w, p.BigBangFxRemainingMs);
                WriteUInt32(w, p.RewindFxRemainingMs);

                var bhCount = Math.Min(32, p.BlackHoles.Count);
                WriteInt32(w, bhCount);
                for (var i = 0; i < bhCount; i++)
                {
                    var bh = p.BlackHoles[i];
                    WriteUInt64(w, bh.HoleId);
                    WriteCoord(w, bh.Center);
                    WriteByte(w, bh.RadiusSqm);
                    WriteUInt32(w, bh.RemainingMs);
                }

                var mnCount = Math.Min(256, p.MyceliumNests.Count);
                WriteInt32(w, mnCount);
                for (var i = 0; i < mnCount; i++)
                {
                    var mn = p.MyceliumNests[i];
                    WriteCoord(w, mn.Position);
                    WriteByte(w, mn.Stage);
                }

                var emCount = Math.Min(256, p.MarkedEntities.Count);
                WriteInt32(w, emCount);
                for (var i = 0; i < emCount; i++)
                {
                    var em = p.MarkedEntities[i];
                    WriteUInt64(w, em.EntityId);
                    WriteUInt16(w, em.Flags);
                    WriteUInt64(w, em.SovereignTargetEntityId);
                    WriteByte(w, em.EternalFlameStage);
                    WriteUInt16(w, em.SentenceRemainingSec);
                    WriteInt32(w, em.TimeStopAccumulatedDamage);
                    WriteString(w, em.EmblemLabel ?? string.Empty);
                    WriteString(w, em.AccentHex ?? string.Empty);
                }

                var apCount = Math.Min(128, p.ActivePulses.Count);
                WriteInt32(w, apCount);
                for (var i = 0; i < apCount; i++)
                {
                    var ap = p.ActivePulses[i];
                    WriteByte(w, ap.Kind);
                    WriteCoord(w, ap.Origin);
                    WriteCoord(w, ap.Target);
                    WriteInt32(w, BitConverter.SingleToInt32Bits(ap.Progress01));
                    WriteString(w, ap.ColorHex ?? string.Empty);
                }
                break;
            }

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
                return new CreateCharacterIntentPacket(r.ReadString(), r.ReadString(), r.ReadString(), r.ReadString());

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

            case PacketOpcode.SummonCommandIntent:
            {
                var cmd = (SummonCommandKind)r.ReadByte();
                var tid = r.ReadUInt64();
                TileCoord? anchor = r.ReadBool() ? r.ReadCoord() : null;
                return new SummonCommandIntentPacket(cmd, tid, anchor);
            }

            case PacketOpcode.SelectSkillModifierIntent:
            {
                var sid = r.ReadString();
                var vid = r.ReadString();
                var ratio = BitConverter.Int64BitsToDouble(unchecked((long)r.ReadUInt64()));
                return new SelectSkillModifierIntentPacket(sid, vid, ratio);
            }

            case PacketOpcode.TriggerRemoteSkillActionIntent:
            {
                var tag = r.ReadString();
                var sub = r.ReadByte();
                TileCoord? tc = r.ReadBool() ? r.ReadCoord() : null;
                return new TriggerRemoteSkillActionIntentPacket(tag, sub, tc);
            }

            case PacketOpcode.AllocateTreeNodeIntent:
                return new AllocateTreeNodeIntentPacket(r.ReadString());

            case PacketOpcode.RespecTreeIntent:
                return new RespecTreeIntentPacket();

            case PacketOpcode.AdminSetIndividualitiesIntent:
            {
                var count = r.ReadInt32();
                if (count < 0 || count > 16)
                    throw new InvalidDataException($"Quantidade inválida de individualidades admin: {count}");
                var ids = new List<string>(count);
                for (var i = 0; i < count; i++) ids.Add(r.ReadString());
                return new AdminSetIndividualitiesIntentPacket(ids);
            }

            case PacketOpcode.DeleteCharacterIntent:
                return new DeleteCharacterIntentPacket(r.ReadString());

            case PacketOpcode.UpdateCharacterSettingsIntent:
                return new UpdateCharacterSettingsIntentPacket(r.ReadByte(), r.Remaining > 0 ? r.ReadByte() : (byte)1);

            case PacketOpcode.CharacterSettingsSync:
                return new CharacterSettingsSyncPacket(r.ReadByte(), r.Remaining > 0 ? r.ReadByte() : (byte)1);

            case PacketOpcode.CharacterTreeSync:
            {
                var voc = r.ReadString();
                var seed = r.ReadUInt64();
                var spent = r.ReadInt32();
                var maxPts = r.ReadInt32();
                var respecs = r.ReadInt32();
                var nextCost = r.ReadInt32();
                var vCount = r.ReadInt32();
                if (vCount < 0 || vCount > 32)
                    throw new InvalidDataException($"Quantidade inválida de variantes na árvore: {vCount}");
                var variants = new List<string>(vCount);
                for (var i = 0; i < vCount; i++) variants.Add(r.ReadString());
                var aCount = r.ReadInt32();
                if (aCount < 0 || aCount > 2048)
                    throw new InvalidDataException($"Quantidade inválida de nós alocados na árvore: {aCount}");
                var allocs = new List<string>(aCount);
                for (var i = 0; i < aCount; i++) allocs.Add(r.ReadString());
                var bCount = r.ReadInt32();
                if (bCount < 0 || bCount > 512)
                    throw new InvalidDataException($"Quantidade inválida de pontes na árvore: {bCount}");
                var bridges = new List<string>(bCount);
                for (var i = 0; i < bCount; i++) bridges.Add(r.ReadString());
                var isAdmin = r.Remaining > 0 && r.ReadBool();
                return new CharacterTreeSyncPacket(voc, seed, spent, maxPts, respecs, nextCost, variants, allocs, bridges, isAdmin);
            }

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
                    (PvpAggressorMark)r.ReadByte(),
                    r.ReadUInt64());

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
                    var rolledCount = r.ReadByte();
                    string[]? rolled = null;
                    if (rolledCount > 0)
                    {
                        if (rolledCount > 16)
                            throw new InvalidDataException($"Quantidade inválida de skills sorteadas no item: {rolledCount}");
                        rolled = new string[rolledCount];
                        for (var s = 0; s < rolledCount; s++)
                            rolled[s] = r.ReadString();
                    }
                    list.Add(new InventoryItemWireEntry(inst, tmpl, qty, slot, rolled));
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

            case PacketOpcode.SkillBarOverrideDelta:
            {
                var eid = r.ReadUInt64();
                var src = r.ReadString();
                var locked = r.ReadBool();
                var count = r.ReadInt32();
                if (count < 0 || count > 32)
                    throw new InvalidDataException($"Quantidade inválida de skills na barra: {count}");
                var list = new List<string>(count);
                for (var i = 0; i < count; i++)
                    list.Add(r.ReadString());
                return new SkillBarOverrideDeltaPacket(eid, src, locked, list);
            }

            case PacketOpcode.SecondaryMetersDelta:
            {
                var eid = r.ReadUInt64();
                var count = r.ReadInt32();
                if (count < 0 || count > 32)
                    throw new InvalidDataException($"Quantidade inválida de medidores secundários: {count}");
                var list = new List<SecondaryMeterWireEntry>(count);
                for (var i = 0; i < count; i++)
                    list.Add(new SecondaryMeterWireEntry(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
                return new SecondaryMetersDeltaPacket(eid, list);
            }

            case PacketOpcode.PerceptualProjectionDelta:
            {
                var kind = r.ReadByte();
                var subj = r.ReadUInt64();
                var dur = r.ReadUInt16();
                var count = r.ReadInt32();
                if (count < 0 || count > 512)
                    throw new InvalidDataException($"Quantidade inválida de tiles em projeção perceptual: {count}");
                var tiles = new List<TileCoord>(count);
                for (var i = 0; i < count; i++)
                    tiles.Add(r.ReadCoord());
                var meta = r.ReadString();
                return new PerceptualProjectionDeltaPacket(kind, subj, dur, tiles, meta);
            }

            case PacketOpcode.AllocateAttributePointIntent:
                return new AllocateAttributePointIntentPacket(r.ReadByte(), r.ReadUInt16());

            case PacketOpcode.RespecAttributesIntent:
                return new RespecAttributesIntentPacket();

            case PacketOpcode.UpdateHotbarIntent:
                return new UpdateHotbarIntentPacket(ReadHotbarEntries(ref r));

            case PacketOpcode.CharacterHotbarSync:
                return new CharacterHotbarSyncPacket(ReadHotbarEntries(ref r));

            case PacketOpcode.UpdateAutoCombatConfigIntent:
                return new UpdateAutoCombatConfigIntentPacket(ReadAutoCombatConfig(ref r));

            case PacketOpcode.AutoCombatConfigSync:
                return new AutoCombatConfigSyncPacket(ReadAutoCombatConfig(ref r));

            case PacketOpcode.DropItemToGroundIntent:
                return new DropItemToGroundIntentPacket(r.ReadString(), r.ReadCoord());

            case PacketOpcode.PickupGroundItemIntent:
                return new PickupGroundItemIntentPacket(r.ReadString());

            case PacketOpcode.GroundItemSpawn:
                return new GroundItemSpawnPacket(
                    r.ReadString(),
                    r.ReadCoord(),
                    r.ReadString(),
                    r.ReadUInt16(),
                    r.ReadInt32());

            case PacketOpcode.GroundItemDespawn:
                return new GroundItemDespawnPacket(r.ReadString());

            case PacketOpcode.NpcShopActionIntent:
                return new NpcShopActionIntentPacket(r.ReadString(), r.ReadByte(), r.ReadString(), r.ReadUInt16());

            case PacketOpcode.InteractWorldTileIntent:
            {
                var tile = r.ReadCoord();
                var opt = r.ReadString();
                return new InteractWorldTileIntentPacket(tile, string.IsNullOrEmpty(opt) ? null : opt);
            }

            case PacketOpcode.RichViewportTiles:
            {
                var topLeft = r.ReadCoord();
                var width = r.ReadByte();
                var height = r.ReadByte();
                var cellBytesLen = r.ReadInt32();
                if (cellBytesLen < 0 || cellBytesLen > 65536)
                    throw new InvalidDataException($"Tamanho inválido de RichViewportTiles: {cellBytesLen}");
                var richCells = r.ReadBytes(cellBytesLen);
                byte[]? upperCells = null;
                if (r.ReadBool())
                {
                    var upperLen = r.ReadInt32();
                    if (upperLen < 0 || upperLen > 65536)
                        throw new InvalidDataException($"Tamanho inválido de UpperFloorCells: {upperLen}");
                    upperCells = r.ReadBytes(upperLen);
                }
                return new RichViewportTilesPacket(topLeft, width, height, richCells, upperCells);
            }

            case PacketOpcode.NpcShopCatalogSync:
            {
                var npcId = r.ReadString();
                var title = r.ReadString();
                var cat = r.ReadString();
                var count = r.ReadInt32();
                if (count < 0 || count > 256)
                    throw new InvalidDataException($"Quantidade inválida de ofertas NPC: {count}");
                var offers = new List<NpcShopOfferWireEntry>(count);
                for (var i = 0; i < count; i++)
                    offers.Add(new NpcShopOfferWireEntry(r.ReadString(), r.ReadInt32(), r.ReadInt32()));
                return new NpcShopCatalogSyncPacket(npcId, title, cat, offers);
            }

            case PacketOpcode.CharacterAttributesSync:
                return new CharacterAttributesSyncPacket(
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32(),
                    r.ReadInt32());

            case PacketOpcode.SkillCinematicVfx:
            {
                var skId = r.ReadString();
                var assetId = r.ReadString();
                var secAsset = r.ReadString();
                var anchor = (VfxAnchorMode)r.ReadByte();
                var blend = (VfxBlendMode)r.ReadByte();
                var orig = r.ReadCoord();
                var tgt = r.ReadCoord();
                var anchorEnt = r.ReadUInt64();
                var worldScale = BitConverter.Int32BitsToSingle(r.ReadInt32());
                var durTicks = r.ReadUInt16();
                var rot = BitConverter.Int32BitsToSingle(r.ReadInt32());
                var tint = r.ReadString();
                return new SkillCinematicVfxPacket(
                    skId,
                    assetId,
                    string.IsNullOrEmpty(secAsset) ? null : secAsset,
                    anchor,
                    blend,
                    orig,
                    tgt,
                    anchorEnt,
                    worldScale,
                    durTicks,
                    rot,
                    string.IsNullOrEmpty(tint) ? null : tint);
            }

            case PacketOpcode.ActiveDomainSync:
            {
                var count = r.ReadInt32();
                if (count < 0 || count > 32)
                    throw new InvalidDataException($"Quantidade inválida de domínios ativos: {count}");
                var list = new List<ActiveDomainWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    var owner = r.ReadUInt64();
                    var skId = r.ReadString();
                    var theme = r.ReadString();
                    var cp = r.ReadString();
                    var bd = r.ReadString();
                    var center = r.ReadCoord();
                    var rad = r.ReadByte();
                    var rem = r.ReadUInt16();
                    var tot = r.ReadUInt16();
                    var col = r.ReadString();
                    list.Add(new ActiveDomainWireEntry(
                        owner,
                        skId,
                        theme,
                        string.IsNullOrEmpty(cp) ? null : cp,
                        string.IsNullOrEmpty(bd) ? null : bd,
                        center,
                        rad,
                        rem,
                        tot,
                        col));
                }
                return new ActiveDomainSyncPacket(list);
            }

            case PacketOpcode.ActiveTetherSync:
            {
                var count = r.ReadInt32();
                if (count < 0 || count > 64)
                    throw new InvalidDataException($"Quantidade inválida de vínculos elásticos: {count}");
                var list = new List<ActiveTetherWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    list.Add(new ActiveTetherWireEntry(
                        r.ReadUInt64(),
                        r.ReadUInt64(),
                        r.ReadCoord(),
                        r.ReadString(),
                        r.ReadString(),
                        r.ReadUInt16()));
                }
                return new ActiveTetherSyncPacket(list);
            }

            case PacketOpcode.ActorAuraAndChannelSync:
            {
                var eid = r.ReadUInt64();
                var chSkill = r.ReadString();
                var chProg = BitConverter.Int32BitsToSingle(r.ReadInt32());
                var chAsset = r.ReadString();
                var aCount = r.ReadInt32();
                if (aCount < 0 || aCount > 16)
                    throw new InvalidDataException($"Quantidade inválida de auras ativas: {aCount}");
                var auras = new List<string>(aCount);
                for (var i = 0; i < aCount; i++)
                    auras.Add(r.ReadString());
                var after = r.ReadBool();
                var inf = r.ReadBool();
                var zone = r.ReadBool();
                var tCount = r.ReadInt32();
                if (tCount < 0 || tCount > 16)
                    throw new InvalidDataException($"Quantidade inválida de skills toggle ativas: {tCount}");
                var toggles = new List<string>(tCount);
                for (var i = 0; i < tCount; i++)
                    toggles.Add(r.ReadString());
                return new ActorAuraAndChannelSyncPacket(
                    eid,
                    string.IsNullOrEmpty(chSkill) ? null : chSkill,
                    chProg,
                    string.IsNullOrEmpty(chAsset) ? null : chAsset,
                    auras,
                    after,
                    inf,
                    zone,
                    toggles);
            }

            case PacketOpcode.CinematicImpactEvent:
                return new CinematicImpactEventPacket(
                    r.ReadCoord(),
                    r.ReadUInt16(),
                    (ScreenFlashMode)r.ReadByte(),
                    r.ReadUInt16(),
                    r.ReadByte(),
                    r.ReadUInt16());

            case PacketOpcode.TargetLockSync:
                return new TargetLockSyncPacket(r.ReadUInt64());

            case PacketOpcode.ActorActiveEffectsSync:
            {
                var count = r.ReadInt32();
                if (count < 0 || count > 32)
                    throw new InvalidDataException($"Quantidade inválida de efeitos ativos no HUD: {count}");
                var list = new List<ActiveEffectWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    var effId = r.ReadString();
                    var cat = r.ReadByte();
                    var title = r.ReadString();
                    var details = r.ReadString();
                    var iconSk = r.ReadString();
                    var colorHex = r.ReadString();
                    var remMs = r.ReadUInt32();
                    var totMs = r.ReadUInt32();
                    list.Add(new ActiveEffectWireEntry(
                        effId,
                        cat,
                        title,
                        details,
                        string.IsNullOrEmpty(iconSk) ? null : iconSk,
                        colorHex,
                        remMs,
                        totMs));
                }
                var sCount = r.ReadInt32();
                if (sCount < 0 || sCount > 32)
                    throw new InvalidDataException($"Quantidade inválida de status ao vivo no HUD: {sCount}");
                var stats = new List<LiveStatSnapshotWireEntry>(sCount);
                for (var i = 0; i < sCount; i++)
                {
                    stats.Add(new LiveStatSnapshotWireEntry(
                        r.ReadByte(),
                        r.ReadInt32(),
                        r.ReadInt32(),
                        r.ReadInt32(),
                        r.ReadByte()));
                }
                return new ActorActiveEffectsSyncPacket(list, stats);
            }

            case PacketOpcode.SelectTenShadowIntent:
                return new SelectTenShadowIntentPacket(unchecked((sbyte)r.ReadByte()));

            case PacketOpcode.ActorSpecialKitSync:
            {
                var cCount = r.ReadInt32();
                if (cCount < 0 || cCount > 128)
                    throw new InvalidDataException($"Quantidade inválida de skills copiadas no HUD: {cCount}");
                var copied = new List<string>(cCount);
                for (var i = 0; i < cCount; i++)
                    copied.Add(r.ReadString());

                var selectedShadow = unchecked((sbyte)r.ReadByte());

                var spCount = r.ReadInt32();
                if (spCount < 0 || spCount > 256)
                    throw new InvalidDataException($"Quantidade inválida de monstros capturados no HUD: {spCount}");
                var spirits = new List<CapturedSpiritWireEntry>(spCount);
                for (var i = 0; i < spCount; i++)
                {
                    spirits.Add(new CapturedSpiritWireEntry(
                        r.ReadString(),
                        r.ReadString(),
                        r.ReadInt32(),
                        r.ReadUInt16(),
                        r.ReadInt32(),
                        r.ReadInt32(),
                        r.ReadByte() != 0,
                        r.ReadInt32()));
                }

                var rCount = r.ReadInt32();
                if (rCount < 0 || rCount > 32)
                    throw new InvalidDataException($"Quantidade inválida de relíquias do Porão no HUD: {rCount}");
                var relics = new List<PoraoRelicWireEntry>(rCount);
                for (var i = 0; i < rCount; i++)
                    relics.Add(new PoraoRelicWireEntry(r.ReadString(), r.ReadInt32()));

                var selRelicSlot = unchecked((sbyte)r.ReadByte());
                var nextReplaceSlot = unchecked((sbyte)r.ReadByte());
                var nextGenMs = r.ReadUInt32();
                var genActive = r.ReadByte() != 0;
                var transStr = r.ReadString();

                var fCount = r.ReadInt32();
                if (fCount < 0 || fCount > 32)
                    throw new InvalidDataException($"Quantidade inválida de familiares do Porão: {fCount}");
                var familiars = new List<PoraoFamiliarVisualWireEntry>(fCount);
                for (var i = 0; i < fCount; i++)
                    familiars.Add(new PoraoFamiliarVisualWireEntry(r.ReadString(), r.ReadByte()));
                var mantleUp = r.ReadByte() != 0;

                return new ActorSpecialKitSyncPacket(
                    copied,
                    selectedShadow,
                    spirits,
                    relics,
                    selRelicSlot,
                    nextReplaceSlot,
                    nextGenMs,
                    genActive,
                    string.IsNullOrEmpty(transStr) ? null : transStr,
                    familiars,
                    mantleUp);
            }

            case PacketOpcode.SelectPoraoRelicSlotIntent:
                return new SelectPoraoRelicSlotIntentPacket(unchecked((sbyte)r.ReadByte()));

            case PacketOpcode.PhysicsWorldEntitiesSync:
            {
                var pCount = r.ReadInt32();
                if (pCount < 0 || pCount > 1200)
                    throw new InvalidDataException($"Quantidade inválida de projéteis físicos: {pCount}");
                var projs = new List<PhysicsProjectileWireEntry>(pCount);
                for (var i = 0; i < pCount; i++)
                {
                    var pid = r.ReadUInt32();
                    var kind = r.ReadByte();
                    var x = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var y = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var z = unchecked((sbyte)r.ReadByte());
                    var vx = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var vy = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var sc = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var col = r.ReadUInt32();
                    var flags = r.ReadByte();
                    projs.Add(new PhysicsProjectileWireEntry(pid, kind, x, y, z, vx, vy, sc, col, flags));
                }

                var cCount = r.ReadInt32();
                if (cCount < 0 || cCount > 256)
                    throw new InvalidDataException($"Quantidade inválida de poças de creep: {cCount}");
                var creeps = new List<GroundCreepWireEntry>(cCount);
                for (var i = 0; i < cCount; i++)
                {
                    var tx = r.ReadInt32();
                    var ty = r.ReadInt32();
                    var tz = unchecked((sbyte)r.ReadByte());
                    var ck = r.ReadByte();
                    var rem = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    creeps.Add(new GroundCreepWireEntry(tx, ty, tz, ck, rem));
                }
                return new PhysicsWorldEntitiesSyncPacket(projs, creeps);
            }

            case PacketOpcode.WaystoneListSync:
            {
                var seed = r.ReadUInt64();
                var regName = r.ReadString();
                var openNow = r.ReadBool();
                var retCd = r.ReadUInt32();
                var count = r.ReadInt32();
                if (count < 0 || count > 512)
                    throw new InvalidDataException($"Quantidade inválida de Waystones: {count}");
                var list = new List<WaystoneWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    list.Add(new WaystoneWireEntry(
                        r.ReadString(),
                        r.ReadString(),
                        r.ReadByte(),
                        r.ReadByte(),
                        r.ReadInt32(),
                        r.ReadCoord()));
                }
                return new WaystoneListSyncPacket(seed, regName, openNow, retCd, list);
            }

            case PacketOpcode.TeleportToWaystoneIntent:
            {
                var wsId = r.ReadString();
                TileCoord? src = r.ReadBool() ? r.ReadCoord() : null;
                var retCap = r.ReadBool();
                return new TeleportToWaystoneIntentPacket(wsId, src, retCap);
            }

            case PacketOpcode.WorldLandmarksSync:
            {
                var regName = r.ReadString();
                var lvlMin = r.ReadInt32();
                var lvlMax = r.ReadInt32();
                var seed = r.ReadUInt64();
                var count = r.ReadInt32();
                if (count < 0 || count > 256)
                    throw new InvalidDataException($"Quantidade inválida de placas/marcos no mundo: {count}");
                var list = new List<WorldBannerWireEntry>(count);
                for (var i = 0; i < count; i++)
                {
                    list.Add(new WorldBannerWireEntry(
                        r.ReadByte(),
                        r.ReadCoord(),
                        r.ReadString(),
                        r.ReadString(),
                        r.ReadString()));
                }
                return new WorldLandmarksSyncPacket(regName, lvlMin, lvlMax, seed, list);
            }

            case PacketOpcode.ArchonSubSkillIntent:
            {
                var sub = (ArchonSubActionKind)r.ReadByte();
                var tid = r.ReadUInt64();
                var tid2 = r.ReadUInt64();
                TileCoord? tile = r.ReadBool() ? r.ReadCoord() : null;
                var mods = r.ReadByte();
                return new ArchonSubSkillIntentPacket(sub, tid, tid2, tile, mods);
            }

            case PacketOpcode.ArchonWorldStateSync:
            {
                var flags = r.ReadByte();
                var blessMs = r.ReadUInt32();
                var tsMs = r.ReadUInt32();
                var tsOwner = r.ReadUInt64();
                var underWill = r.ReadBool();
                var willTarget = r.ReadUInt64();
                var rSk = r.ReadString();
                var rCl = r.ReadString();
                var rMs = r.ReadUInt32();
                var bbMs = r.ReadUInt32();
                var rwMs = r.ReadUInt32();

                var bhCount = r.ReadInt32();
                if (bhCount < 0 || bhCount > 64)
                    throw new InvalidDataException($"Quantidade inválida de buracos negros: {bhCount}");
                var bhs = new List<ArchonBlackHoleWireEntry>(bhCount);
                for (var i = 0; i < bhCount; i++)
                    bhs.Add(new ArchonBlackHoleWireEntry(r.ReadUInt64(), r.ReadCoord(), r.ReadByte(), r.ReadUInt32()));

                var mnCount = r.ReadInt32();
                if (mnCount < 0 || mnCount > 512)
                    throw new InvalidDataException($"Quantidade inválida de ninhos de micélio: {mnCount}");
                var mns = new List<ArchonMyceliumNestWireEntry>(mnCount);
                for (var i = 0; i < mnCount; i++)
                    mns.Add(new ArchonMyceliumNestWireEntry(r.ReadCoord(), r.ReadByte()));

                var emCount = r.ReadInt32();
                if (emCount < 0 || emCount > 512)
                    throw new InvalidDataException($"Quantidade inválida de marcas do Arconte: {emCount}");
                var ems = new List<ArchonEntityMarkWireEntry>(emCount);
                for (var i = 0; i < emCount; i++)
                {
                    var eid = r.ReadUInt64();
                    var ef = r.ReadUInt16();
                    var st = r.ReadUInt64();
                    var flame = r.ReadByte();
                    var sentSec = r.ReadUInt16();
                    var tsDmg = r.ReadInt32();
                    var emb = r.ReadString();
                    var hex = r.ReadString();
                    ems.Add(new ArchonEntityMarkWireEntry(
                        eid, ef, st, flame, sentSec, tsDmg,
                        string.IsNullOrEmpty(emb) ? null : emb,
                        string.IsNullOrEmpty(hex) ? null : hex));
                }

                var apCount = r.ReadInt32();
                if (apCount < 0 || apCount > 256)
                    throw new InvalidDataException($"Quantidade inválida de pulsos do Arconte: {apCount}");
                var aps = new List<ArchonCalamityPulseWireEntry>(apCount);
                for (var i = 0; i < apCount; i++)
                {
                    var k = r.ReadByte();
                    var o = r.ReadCoord();
                    var t = r.ReadCoord();
                    var pr = BitConverter.Int32BitsToSingle(r.ReadInt32());
                    var hex = r.ReadString();
                    aps.Add(new ArchonCalamityPulseWireEntry(k, o, t, pr, string.IsNullOrEmpty(hex) ? null : hex));
                }

                return new ArchonWorldStateSyncPacket(
                    (flags & (1 << 0)) != 0,
                    (flags & (1 << 1)) != 0,
                    (flags & (1 << 2)) != 0,
                    (flags & (1 << 3)) != 0,
                    (flags & (1 << 4)) != 0,
                    (flags & (1 << 5)) != 0,
                    (flags & (1 << 6)) != 0,
                    (flags & (1 << 7)) != 0,
                    blessMs,
                    tsMs,
                    tsOwner,
                    underWill,
                    willTarget,
                    string.IsNullOrEmpty(rSk) ? null : rSk,
                    string.IsNullOrEmpty(rCl) ? null : rCl,
                    rMs,
                    bbMs,
                    rwMs,
                    bhs,
                    mns,
                    ems,
                    aps);
            }

            default:
                throw new InvalidDataException($"Opcode desconhecido no protocolo binário: 0x{(byte)opcode:X2}");
        }
    }

    private static void WriteHotbarEntries(IBufferWriter<byte> w, IReadOnlyList<HotbarSlotWireEntry> slots)
    {
        var count = Math.Min(16, slots.Count);
        WriteInt32(w, count);
        for (var i = 0; i < count; i++)
        {
            var s = slots[i];
            WriteByte(w, s.SlotIndex);
            WriteByte(w, s.Kind);
            WriteString(w, s.TargetId ?? string.Empty);
            WriteInt32(w, s.KeyCode);
        }
    }

    private static IReadOnlyList<HotbarSlotWireEntry> ReadHotbarEntries(ref SpanReader r)
    {
        var count = r.ReadInt32();
        if (count < 0 || count > 16)
            throw new InvalidDataException($"Quantidade inválida de slots na hotbar: {count}");
        var list = new List<HotbarSlotWireEntry>(count);
        for (var i = 0; i < count; i++)
            list.Add(new HotbarSlotWireEntry(r.ReadByte(), r.ReadByte(), r.ReadString(), r.ReadInt32()));
        return list;
    }

    private static void WriteAutoCombatConfig(IBufferWriter<byte> w, AutoCombatConfigWireData cfg)
    {
        WriteBool(w, cfg.AutoCombatEnabled);
        var skills = cfg.SkillPriorityOrder ?? [];
        var count = Math.Min(32, skills.Count);
        WriteInt32(w, count);
        for (var i = 0; i < count; i++)
            WriteString(w, skills[i] ?? string.Empty);
        WriteBool(w, cfg.AutoHpPotionEnabled);
        WriteByte(w, cfg.HpPotionThresholdPercent);
        WriteBool(w, cfg.AutoMpPotionEnabled);
        WriteByte(w, cfg.MpPotionThresholdPercent);
        WriteBool(w, cfg.AutoLootEnabled);
        WriteBool(w, cfg.AutoEquipBestItemsEnabled);
        WriteBool(w, cfg.AutoTargetNextEnemyEnabled);
        WriteBool(w, cfg.LootRarityFilterEnabled);
        WriteByte(w, (byte)(cfg.IgnoredLootRarityMask & 0x1F));
    }

    private static AutoCombatConfigWireData ReadAutoCombatConfig(ref SpanReader r)
    {
        var enabled = r.ReadBool();
        var count = r.ReadInt32();
        if (count < 0 || count > 32)
            throw new InvalidDataException($"Quantidade inválida de skills na rotação automática: {count}");
        var order = new List<string>(count);
        for (var i = 0; i < count; i++)
            order.Add(r.ReadString());
        var autoHp = r.ReadBool();
        var hpPct = r.ReadByte();
        var autoMp = r.ReadBool();
        var mpPct = r.ReadByte();
        var autoLoot = r.ReadBool();
        var autoEquip = r.ReadBool();
        var autoNextTarget = r.ReadBool();
        var lootFilter = r.ReadBool();
        var ignoredMask = (byte)(r.ReadByte() & 0x1F);
        return new AutoCombatConfigWireData(enabled, order, autoHp, hpPct, autoMp, mpPct, autoLoot, autoEquip, autoNextTarget, lootFilter, ignoredMask);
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
        WriteBool(w, v.ProjectileArchetype.HasValue);
        if (v.ProjectileArchetype.HasValue)
            WriteByte(w, (byte)v.ProjectileArchetype.Value);
        WriteBool(w, v.ImpactArchetype.HasValue);
        if (v.ImpactArchetype.HasValue)
            WriteByte(w, (byte)v.ImpactArchetype.Value);
        WriteBool(w, v.AreaArchetype.HasValue);
        if (v.AreaArchetype.HasValue)
            WriteByte(w, (byte)v.AreaArchetype.Value);
        WriteString(w, v.OutlineColorHex ?? "#14101C");
        WriteUInt16(w, v.FrameDurationMs);
        WriteByte(w, v.CameraShakePx);
        WriteUInt16(w, v.CameraShakeDurationMs);
        WriteBool(w, v.Sound is not null);
        if (v.Sound is not null)
        {
            WriteByte(w, (byte)v.Sound.PrimarySfx);
            WriteBool(w, v.Sound.LayerSfx.HasValue);
            if (v.Sound.LayerSfx.HasValue)
                WriteByte(w, (byte)v.Sound.LayerSfx.Value);
            WriteByte(w, unchecked((byte)v.Sound.PitchSemitones));
            WriteInt32(w, v.Sound.Seed);
        }
        var layers = v.Layers;
        WriteInt32(w, layers?.Count ?? 0);
        if (layers is not null)
        {
            foreach (var layer in layers)
            {
                WriteByte(w, (byte)layer.Archetype);
                WriteString(w, layer.ColorHex);
                WriteUInt16(w, layer.DelayMs);
                WriteUInt16(w, layer.DurationMs);
                WriteInt32(w, BitConverter.SingleToInt32Bits(layer.ScaleMultiplier));
                WriteByte(w, layer.Alpha);
            }
        }
        WriteString(w, v.VfxAssetId ?? string.Empty);
        WriteString(w, v.SecondaryVfxAssetId ?? string.Empty);
        WriteByte(w, (byte)v.AnchorMode);
        WriteByte(w, (byte)v.BlendMode);
        WriteInt32(w, BitConverter.SingleToInt32Bits(v.WorldScaleTiles));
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
        ProceduralVfxArchetype? projArch = r.ReadBool() ? (ProceduralVfxArchetype)r.ReadByte() : null;
        ProceduralVfxArchetype? impArch = r.ReadBool() ? (ProceduralVfxArchetype)r.ReadByte() : null;
        ProceduralVfxArchetype? areaArch = r.ReadBool() ? (ProceduralVfxArchetype)r.ReadByte() : null;
        var outline = r.ReadString();
        var frameDur = r.ReadUInt16();
        var shakePx = r.ReadByte();
        var shakeMs = r.ReadUInt16();
        SkillSoundSpec? sound = null;
        if (r.ReadBool())
        {
            var prim = (ProceduralSkillSfxKind)r.ReadByte();
            ProceduralSkillSfxKind? layerSfx = r.ReadBool() ? (ProceduralSkillSfxKind)r.ReadByte() : null;
            var pitch = unchecked((sbyte)r.ReadByte());
            var sSeed = r.ReadInt32();
            sound = new SkillSoundSpec(prim, layerSfx, pitch, sSeed);
        }
        var layerCount = r.ReadInt32();
        if (layerCount < 0 || layerCount > 8)
            throw new InvalidDataException($"Quantidade inválida de camadas de VFX: {layerCount}");
        List<SkillVisualLayerSpec>? layers = null;
        if (layerCount > 0)
        {
            layers = new List<SkillVisualLayerSpec>(layerCount);
            for (var i = 0; i < layerCount; i++)
            {
                layers.Add(new SkillVisualLayerSpec(
                    (ProceduralVfxArchetype)r.ReadByte(),
                    r.ReadString(),
                    r.ReadUInt16(),
                    r.ReadUInt16(),
                    BitConverter.Int32BitsToSingle(r.ReadInt32()),
                    r.ReadByte()));
            }
        }

        var vfxAssetId = r.Remaining > 0 ? r.ReadString() : string.Empty;
        var secAssetId = r.Remaining > 0 ? r.ReadString() : string.Empty;
        var anchorMode = r.Remaining > 0 ? (VfxAnchorMode)r.ReadByte() : VfxAnchorMode.PerTile;
        var blendMode = r.Remaining > 0 ? (VfxBlendMode)r.ReadByte() : VfxBlendMode.Additive;
        var worldScale = r.Remaining >= 4 ? BitConverter.Int32BitsToSingle(r.ReadInt32()) : 1.5f;

        return new SkillVisualSpec(
            arch,
            c1,
            c2,
            c3,
            seed,
            frames,
            scale,
            projArch,
            impArch,
            areaArch,
            string.IsNullOrEmpty(outline) ? "#14101C" : outline,
            frameDur == 0 ? (ushort)70 : frameDur,
            shakePx,
            shakeMs,
            sound,
            layers,
            string.IsNullOrEmpty(vfxAssetId) ? null : vfxAssetId,
            string.IsNullOrEmpty(secAssetId) ? null : secAssetId,
            anchorMode,
            blendMode,
            worldScale <= 0f ? 1.5f : worldScale);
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

        public readonly int Remaining => _span.Length - _pos;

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
