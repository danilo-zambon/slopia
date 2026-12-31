using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record RecordedActorSpawnEntry(
    ulong SpawnTick,
    bool EmitInitialOutbox,
    ulong EntityId,
    string CharacterId,
    string Name,
    bool IsMonster,
    bool IsBoss,
    bool IsSummon,
    ulong OwnerEntityId,
    ulong SummonExpiresAtTick,
    string? MonsterTemplateId,
    TileCoord DesiredPosition,
    TileCoord HomeSpawn,
    ushort OutfitId,
    byte FootprintW,
    byte FootprintH,
    ushort BaseStepTicks,
    int Level,
    long Xp,
    int Gold,
    int Hp,
    int MaxHp,
    int PrimaryResource,
    int MaxPrimaryResource,
    int BaseAttackPower,
    int BaseDefense,
    int Might,
    int Agility,
    int AutoAttackRangeSqm,
    ushort AutoAttackIntervalTicks,
    int PreferredAiRangeSqm,
    int AggroRadiusSqm,
    int LeashRadiusSqm,
    ushort TelegraphLeadTicks,
    string? TelegraphSkillId,
    IReadOnlyList<OwnedItemStack> InitialItems,
    int BaseMagicDefense = 0);

public sealed record RecordedExternalDespawnEntry(
    ulong AfterTick,
    ulong EntityId,
    bool EmitOutbox);

public sealed record RecordedTickIntentEntry(
    ulong Tick,
    ulong ActorEntityId,
    byte[] WireFrameBytes);

public sealed record WorldReplayDocument(
    ulong RngSeed,
    string ContentBundleHash,
    bool? PvpFeatureFlagOverride,
    bool UsesStarterRegionMap,
    ulong FinalTick,
    int TotalOutboundPackets,
    string FinalWorldStateDigestSha256,
    IReadOnlyList<RecordedActorSpawnEntry> Spawns,
    IReadOnlyList<RecordedExternalDespawnEntry> ExternalDespawns,
    IReadOnlyList<RecordedTickIntentEntry> Intents);

/// <summary>
/// Gravador anexável ao AuthoritativeWorldLoop para capturar entradas externas (spawns, despawns de sessão e intenções por tick)
/// permitindo replay determinístico bit-a-bit inclusive de batalhas TCP multi-cliente reais.
/// </summary>
public sealed class WorldReplayRecorder
{
    private readonly List<RecordedActorSpawnEntry> _spawns = [];
    private readonly List<RecordedExternalDespawnEntry> _despawns = [];
    private readonly List<RecordedTickIntentEntry> _intents = [];

    public ulong RngSeed { get; }
    public bool UsesStarterRegionMap { get; }

    public WorldReplayRecorder(ulong rngSeed, bool usesStarterRegionMap = true)
    {
        RngSeed = rngSeed;
        UsesStarterRegionMap = usesStarterRegionMap;
    }

    public void RecordSpawn(ulong tick, LiveActorState actor, TileCoord desiredPos, ushort baseStepTicks, bool emitInitialOutbox)
    {
        _spawns.Add(new RecordedActorSpawnEntry(
            tick,
            emitInitialOutbox,
            actor.EntityId,
            actor.CharacterId,
            actor.Name,
            actor.IsMonster,
            actor.IsBoss,
            actor.IsSummon,
            actor.OwnerEntityId,
            actor.SummonExpiresAtTick,
            actor.MonsterTemplateId,
            desiredPos,
            actor.HomeSpawn,
            actor.OutfitId,
            actor.FootprintW,
            actor.FootprintH,
            baseStepTicks,
            actor.Level,
            actor.Xp,
            actor.Gold,
            actor.Hp,
            actor.MaxHp,
            actor.PrimaryResource,
            actor.MaxPrimaryResource,
            actor.BaseAttackPower,
            actor.BaseDefense,
            actor.Might,
            actor.Agility,
            actor.AutoAttackRangeSqm,
            actor.AutoAttackIntervalTicks,
            actor.PreferredAiRangeSqm,
            actor.AggroRadiusSqm,
            actor.LeashRadiusSqm,
            actor.TelegraphLeadTicks,
            actor.TelegraphSkillId,
            actor.CarriedItems.ToList(),
            actor.BaseMagicDefense));
    }

    public void RecordExternalDespawn(ulong afterTick, ulong entityId, bool emitOutbox)
    {
        _despawns.Add(new RecordedExternalDespawnEntry(afterTick, entityId, emitOutbox));
    }

    public void RecordDequeuedIntent(ulong tick, ulong actorEntityId, IWirePacket intent)
    {
        _intents.Add(new RecordedTickIntentEntry(tick, actorEntityId, PacketCodec.Encode(intent)));
    }

    public WorldReplayDocument BuildDocument(AuthoritativeWorldLoop loop, int totalOutboundPackets) =>
        new(
            RngSeed,
            loop.CurrentContent.ContentHash,
            loop.PvpFeatureFlagOverride,
            UsesStarterRegionMap,
            loop.CurrentTick,
            totalOutboundPackets,
            loop.ComputeWorldStateDigestSha256(),
            _spawns.ToList(),
            _despawns.ToList(),
            _intents.ToList());
}

public sealed record ReplayVerificationResult(
    bool MatchedBitForBit,
    ulong ReplayedTicks,
    int ExpectedOutboundPackets,
    int ActualOutboundPackets,
    string ExpectedStateDigestSha256,
    string ActualStateDigestSha256);

/// <summary>
/// Reprodutor determinístico offline: reconstrói o mundo do zero a partir da semente + log de eventos externos
/// e comprova igualdade bit-a-bit do digest SHA-256 final e do fluxo total de pacotes emitidos.
/// </summary>
public static class DeterministicReplayRunner
{
    private static readonly JsonSerializerOptions ReplayJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static byte[] SerializeToBytes(WorldReplayDocument doc) =>
        JsonSerializer.SerializeToUtf8Bytes(doc, ReplayJsonOptions);

    public static WorldReplayDocument DeserializeFromBytes(ReadOnlySpan<byte> bytes) =>
        JsonSerializer.Deserialize<WorldReplayDocument>(bytes, ReplayJsonOptions)
        ?? throw new InvalidDataException("Documento de replay determinístico inválido.");

    public static ReplayVerificationResult ReplayAndVerify(WorldReplayDocument doc, ImmutableWorldContent content)
    {
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: doc.RngSeed)
        {
            PvpFeatureFlagOverride = doc.PvpFeatureFlagOverride
        };

        if (doc.UsesStarterRegionMap)
            StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var spawnsByTick = doc.Spawns
            .GroupBy(s => s.SpawnTick)
            .ToDictionary(g => g.Key, g => g.ToList());

        var despawnsByTick = doc.ExternalDespawns
            .GroupBy(d => d.AfterTick)
            .ToDictionary(g => g.Key, g => g.ToList());

        var intentsByTick = doc.Intents
            .GroupBy(i => i.Tick)
            .ToDictionary(g => g.Key, g => g.ToList());

        var totalPackets = 0;

        if (spawnsByTick.TryGetValue(0UL, out var initialSpawns))
            totalPackets += ApplyRecordedSpawns(loop, initialSpawns);
        if (despawnsByTick.TryGetValue(0UL, out var initialDespawns))
            totalPackets += ApplyRecordedDespawns(loop, initialDespawns);

        for (ulong nextTick = 1; nextTick <= doc.FinalTick; nextTick++)
        {
            if (intentsByTick.TryGetValue(nextTick, out var tickIntents))
            {
                foreach (var entry in tickIntents)
                {
                    var pkt = PacketCodec.DecodeFrame(entry.WireFrameBytes);
                    loop.EnqueueIntent(entry.ActorEntityId, pkt);
                }
            }

            var outbox = loop.StepSingleTick();
            totalPackets += outbox.Count;

            if (spawnsByTick.TryGetValue(nextTick, out var midSessionSpawns))
                totalPackets += ApplyRecordedSpawns(loop, midSessionSpawns);
            if (despawnsByTick.TryGetValue(nextTick, out var midSessionDespawns))
                totalPackets += ApplyRecordedDespawns(loop, midSessionDespawns);
        }

        var actualDigest = loop.ComputeWorldStateDigestSha256();
        var matched = totalPackets == doc.TotalOutboundPackets &&
            string.Equals(actualDigest, doc.FinalWorldStateDigestSha256, StringComparison.Ordinal);

        return new ReplayVerificationResult(
            matched,
            loop.CurrentTick,
            doc.TotalOutboundPackets,
            totalPackets,
            doc.FinalWorldStateDigestSha256,
            actualDigest);
    }

    private static int ApplyRecordedSpawns(AuthoritativeWorldLoop loop, IReadOnlyList<RecordedActorSpawnEntry> entries)
    {
        var spawnPackets = 0;
        foreach (var s in entries)
        {
            loop.AdvanceEntityIdFloor(s.EntityId);
            var actor = new LiveActorState
            {
                EntityId = s.EntityId,
                CharacterId = s.CharacterId,
                Name = s.Name,
                IsMonster = s.IsMonster,
                IsBoss = s.IsBoss,
                IsSummon = s.IsSummon,
                OwnerEntityId = s.OwnerEntityId,
                SummonExpiresAtTick = s.SummonExpiresAtTick,
                MonsterTemplateId = s.MonsterTemplateId,
                HomeSpawn = s.HomeSpawn,
                OutfitId = s.OutfitId,
                FootprintW = s.FootprintW,
                FootprintH = s.FootprintH,
                Level = s.Level,
                Xp = s.Xp,
                Gold = s.Gold,
                Hp = s.Hp,
                MaxHp = s.MaxHp,
                PrimaryResource = s.PrimaryResource,
                MaxPrimaryResource = s.MaxPrimaryResource,
                BaseAttackPower = s.BaseAttackPower,
                BaseDefense = s.BaseDefense,
                BaseMagicDefense = s.BaseMagicDefense,
                Might = s.Might,
                Agility = s.Agility,
                AutoAttackRangeSqm = s.AutoAttackRangeSqm,
                AutoAttackIntervalTicks = s.AutoAttackIntervalTicks,
                PreferredAiRangeSqm = s.PreferredAiRangeSqm,
                AggroRadiusSqm = s.AggroRadiusSqm,
                LeashRadiusSqm = s.LeashRadiusSqm,
                TelegraphLeadTicks = s.TelegraphLeadTicks,
                TelegraphSkillId = s.TelegraphSkillId
            };
            actor.CarriedItems.AddRange(s.InitialItems);

            List<OutboundEnvelope>? outbox = s.EmitInitialOutbox ? [] : null;
            loop.TrySpawnActor(actor, s.DesiredPosition, s.BaseStepTicks, outbox);
            if (outbox is not null)
                spawnPackets += outbox.Count;
        }
        return spawnPackets;
    }

    private static int ApplyRecordedDespawns(AuthoritativeWorldLoop loop, IReadOnlyList<RecordedExternalDespawnEntry> entries)
    {
        var despawnPackets = 0;
        foreach (var d in entries)
        {
            List<OutboundEnvelope>? outbox = d.EmitOutbox ? [] : null;
            loop.DespawnActor(d.EntityId, outbox);
            if (outbox is not null)
                despawnPackets += outbox.Count;
        }
        return despawnPackets;
    }
}
