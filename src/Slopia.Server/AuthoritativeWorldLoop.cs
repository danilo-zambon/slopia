using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public readonly record struct OutboundEnvelope(ulong TargetEntityId, IWirePacket Packet);

public sealed partial class LiveActorState
{
    public required ulong EntityId { get; init; }
    public required string CharacterId { get; init; }
    public required string Name { get; init; }
    public bool IsMonster { get; init; }
    public bool IsBoss { get; init; }
    public bool IsTrainingDummy { get; init; }
    public bool IsNpc { get; init; }
    public string? NpcShopId { get; init; }
    public int LeashRadiusSqm { get; init; } = 14;
    public ushort TelegraphLeadTicks { get; init; }
    public string? TelegraphSkillId { get; init; }
    public bool IsSummon { get; init; }
    public ulong OwnerEntityId { get; init; }
    public ulong SummonExpiresAtTick { get; set; }
    public string? MonsterTemplateId { get; init; }
    public TileCoord HomeSpawn { get; init; }
    public ushort OutfitId { get; set; } = 128;
    public byte FootprintW { get; set; } = 1;
    public byte FootprintH { get; set; } = 1;
    public int Level { get; set; } = 1;
    public int HighestLevelReached { get; set; } = 1;
    public long Xp { get; set; }
    public int Gold { get; set; } = 100;
    public List<OwnedItemStack> CarriedItems { get; } = [];
    public HashSet<string> ActiveEquippedItemSkillIds { get; } = new(StringComparer.Ordinal);
    public double ItemSynergyAttackMultiplier { get; set; } = 1.0;
    public double ItemSynergyDefenseMultiplier { get; set; } = 1.0;
    public double ItemSynergySkillPotencyMultiplier { get; set; } = 1.0;
    public double ItemSynergyCooldownReductionRatio { get; set; }
    public List<PowerGrade> ActiveItemSynergyGrades { get; } = [];
    public string? PartyId { get; set; }
    public ulong CombatLockUntilTick { get; set; }
    public PvpAggressorMark AggressorMark { get; set; } = PvpAggressorMark.None;
    public ulong AggressorMarkUntilTick { get; set; }
    public int UnjustifiedPvpKills { get; set; }
    public HashSet<ulong> JustifiedSelfDefenseTargets { get; } = [];
    public int Hp { get; set; } = 150;
    public int MaxHp { get; set; } = 150;
    public int ShieldHp { get; set; }
    public ulong ShieldUntilTick { get; set; }
    public int PrimaryResource { get; set; } = 100;
    public int MaxPrimaryResource { get; set; } = 100;
    public int BaseAttackPower { get; set; } = 22;
    public int BaseDefense { get; set; } = 6;
    public int Might { get; set; }
    public int Agility { get; set; }
    public int EquippedBonusAttack { get; set; }
    public int EquippedBonusDefense { get; set; }
    public int EquippedBonusMaxHp { get; set; }
    public int EquippedBonusAgility { get; set; }
    public ulong NextItemUseAllowedTick { get; set; }
    public HashSet<string> PendingPartyInvites { get; } = new(StringComparer.Ordinal);
    public HashSet<string> KnownAoiCorpses { get; } = new(StringComparer.Ordinal);
    public HashSet<string> KnownAoiGroundItems { get; } = new(StringComparer.Ordinal);
    public FightStance Stance { get; set; } = FightStance.Balanced;
    public ChaseMode Chase { get; set; } = ChaseMode.Stand;
    public byte DisplayMode { get; set; }
    public byte FontSize { get; set; } = 1;
    public ulong ManualMoveOverrideUntilTick { get; set; }
    public GridDirection? BufferedMoveDirection { get; set; }
    public ulong BufferedMoveExpiresAtTick { get; set; }
    public ulong GlobalCooldownUntilTick { get; set; }
    public double ActiveSpeedEffectMultiplier { get; set; } = 1.0;
    public ulong ActiveSpeedEffectUntilTick { get; set; }
    public int AutoAttackRangeSqm { get; set; } = 1;
    public ushort AutoAttackIntervalTicks { get; set; } = 32;
    public int PreferredAiRangeSqm { get; set; } = 1;
    public int AggroRadiusSqm { get; set; } = 6;
    public ulong LockedTargetEntityId { get; set; }
    public ulong NextAutoAttackTick { get; set; }
    public ulong LastMovedAtTick { get; set; }
    public ulong MovementLockedUntilTick { get; set; }
    public ulong CcDiminishingImmunityUntilTick { get; set; }
    public ulong ParryUntilTick { get; set; }
    public double ParryCounterMultiplier { get; set; } = 1.0;
    public ulong ParryRiposteReadyUntilTick { get; set; }
    public HashSet<string> ActiveBindingVows { get; } = new(StringComparer.Ordinal);
    public bool ForbidSelfHealFromVow { get; set; }
    public ulong ForbidSelfHealFromVowUntilTick { get; set; }
    public bool ExposesAuraInPvpFromVow { get; set; }
    public double IncomingDamageVowMultiplier { get; set; } = 1.0;
    public SynthesizedCharacterInnate? Innate { get; set; }
    public HashSet<string> UnlockedConstellationNodes { get; } = new(StringComparer.Ordinal);
    public string VocationId { get; set; } = "guerreiro";
    public EnergyBehaviorKind EnergyBehavior { get; set; } = EnergyBehaviorKind.SteadyRegen;
    public int EnergyGainOnHit { get; set; } = 3;
    public AssembledCharacterTree? AssembledTree { get; set; }
    public HashSet<string> AllocatedTreeNodes { get; } = new(StringComparer.Ordinal);
    public int RespecCount { get; set; }
    public CharacterAttributeAllocation AllocatedAttributes { get; set; } = new();
    public List<HotbarSlotWireEntry> SavedHotbarSlots { get; } = [];
    public AutoCombatConfigWireData AutoCombatConfig { get; set; } = new(false, [], false, 65, false, 50, false);
    public bool LastAutoPotionWasHp { get; set; }
    public ulong LastAutoPotionEmptyNoticeTick { get; set; }
    public ulong LastAutoLootFullNoticeTick { get; set; }
    public HashSet<string> UnlockedTreeSkillIds { get; } = new(StringComparer.Ordinal);
    public double TreeDamageMultiplierBonus { get; set; }
    public int TreeCooldownReductionMs { get; set; }
    public int TreeEnergyRegenPerSecond { get; set; }
    public AggregatedTreeMechanicalEffects TreeEffects { get; set; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    public double AttributeDamageMultiplierBonus { get; set; }
    public int AttributeCooldownReductionMs { get; set; }
    public double AttributeCooldownReductionRatio { get; set; }
    public double AttributeCritChanceBonus { get; set; }
    public double AttributeCritDamageBonus { get; set; }
    public int AttributeEnergyRegenBonus { get; set; }
    public int AttributeHpRegenBonus { get; set; }
    public double AttributeAttackSpeedBonus { get; set; }
    public double AttributeMoveSpeedBonus { get; set; }
    public int BaseMagicDefense { get; set; }
    public double AttributeLifestealRatio { get; set; }
    public double AttributeTenacityRatio { get; set; }
    public double AttributeDefensePenetrationRatio { get; set; }
    public double AttributeSummonPowerBonus { get; set; }
    public double AttributeEvasionChance { get; set; }
    public double AttributeStatusDurationBonus { get; set; }
    public double AttributeStatusPotencyBonus { get; set; }
    public double AttributeSummonDurationBonus { get; set; }
    public double AttributeAreaSizeBonus { get; set; }
    public double AttributeSkillResetChance { get; set; }
    public double AttributeLuckBonus { get; set; }
    public int ConsecutiveSkillResetCount { get; set; }
    public Dictionary<ulong, PvpRevealStage> PvpRevealByObserver { get; } = [];
    public Dictionary<PhenomenonKind, (ulong PlanterEntityId, ulong ExpiresAtTick)> ActivePhenomenonSeeds { get; } = [];
    public List<PeriodicDotInstance> ActiveDots { get; } = [];
    public Dictionary<string, ulong> ExhaustUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> SkillCooldownUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> ActiveMarksUntilTick { get; } = new(StringComparer.Ordinal);
    public HashSet<ulong> KnownAoiEntities { get; } = [];
    public TileCoord LastViewportCenter { get; set; } = new(int.MinValue, int.MinValue, 0);
    public List<TileCoord> CachedChasePath { get; } = [];
    public int CachedChasePathIndex { get; set; }
    public TileCoord CachedChaseTargetPos { get; set; }
    public ulong CachedChasePathComputedTick { get; set; }
    public ulong NextAStarRetryTick { get; set; }
}

public sealed record ScheduledRespawn(
    ulong RespawnAtTick,
    string MonsterTemplateId,
    TileCoord SpawnOrigin,
    string? OwningHuntId = null,
    ulong CalibratedRespawnTicks = 200,
    int ScaledTargetLevel = 0,
    HuntRewardFocusKind? HuntFocus = null,
    string? OwningRegionKey = null,
    string? GuardedChestId = null,
    string? OwningDungeonId = null,
    bool IsDungeonFinalBoss = false,
    bool IsElite = false,
    int DungeonFloorDepth = 0,
    bool IsDungeonMiniBoss = false);

public sealed record PendingBossTelegraph(
    ulong BossEntityId,
    string SkillId,
    ulong DetonateAtTick,
    IReadOnlyList<TileCoord> LockedWarningTiles,
    SkillVisualSpec Visual);

public sealed record PendingDelayedSkillImpact(
    ulong CasterEntityId,
    SpatialSkillDefinition Skill,
    bool IsOffensive,
    IReadOnlyList<TileCoord> LockedTiles,
    ulong DetonateAtTick,
    double PotencyAmplifier = 1.0);

/// <summary>
/// Loop autoritativo determinístico de 20 Hz do mundo em tempo real com suporte completo às 14 operações
/// da Effect DSL espacial (DoT, Escudos, Parry/Counter em ticks, Marcas/Detonação, Empurrão/Puxão/Dash,
/// Paredes Temporárias, Armadilhas de Piso, Invocações Físicas e Expansão de Domínio com Domain Clash).
/// </summary>
public sealed partial class AuthoritativeWorldLoop
{
    public const byte ViewportWidth = 57;
    public const byte ViewportHeight = 35;
    public const int AoiHalfWidthSqm = 29;
    public const int AoiHalfHeightSqm = 19;
    public const ulong DefaultGroundCleanIntervalTicks = 2UL * 60UL * 60UL * SimClock.TickRateHz; // 2 horas (144.000 ticks)
    public const ulong DefaultGroundCleanWarningLeadTicks = 5UL * 60UL * SimClock.TickRateHz; // 5 minutos antes (6.000 ticks)

    private readonly HotReloadContentStore _contentStore;
    private readonly WorldGrid3D _grid;
    private readonly SpatialAoiGrid _aoi = new();
    private readonly DeterministicRng _rng;
    public LiveSkillKillSwitch SkillKillSwitch { get; }
    public RuntimeTelemetryCollector Telemetry { get; } = new();
    public ItemOwnershipLedger ItemLedger { get; } = new();
    private readonly ConcurrentQueue<(ulong ActorEntityId, IWirePacket Intent)> _inbound = new();
    private readonly HashSet<ulong> _bufferedMoveActorIds = [];
    private readonly HashSet<ulong> _autoCombatActorIds = [];
    private readonly Dictionary<ulong, LiveActorState> _actors = [];
    private readonly List<ScheduledRespawn> _pendingRespawns = [];
    private readonly List<TemporaryWallInstance> _temporaryWalls = [];
    private readonly List<GroundTrapInstance> _groundTraps = [];
    private readonly List<ActiveSpatialDomain> _activeDomains = [];
    private readonly List<PendingBossTelegraph> _bossTelegraphs = [];
    private readonly List<PendingDelayedSkillImpact> _delayedSkillImpacts = [];
    private readonly Dictionary<string, WorldCorpseContainer> _worldCorpses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorldGroundItem> _worldGroundItems = new(StringComparer.Ordinal);
    private ulong _nextGroundCleanTick;
    private bool _groundCleanWarningSentForCycle;
    private readonly HashSet<ulong> _pendingCombatLogoutEntities = [];
    private readonly List<LiveActorState> _tickActorBuffer = new(512);
    private readonly PriorityQueue<TileCoord, (int F, int Tie)> _astarOpen = new(384);
    private readonly Dictionary<TileCoord, int> _astarGScore = new(384);
    private readonly Dictionary<TileCoord, TileCoord> _astarCameFrom = new(384);
    private static readonly GridDirection[] DeterministicAStarDirs =
    [
        GridDirection.North, GridDirection.East, GridDirection.South, GridDirection.West,
        GridDirection.NorthEast, GridDirection.SouthEast, GridDirection.SouthWest, GridDirection.NorthWest
    ];
    private readonly object _worldGate = new();
    private bool _isExecutingTick;
    private ulong _nextEntityId = 1000;
    private ulong _nextObjectSeq;

    public ulong CurrentTick { get; private set; }
    public bool EnforceTreeSkillUnlock { get; set; } = true;
    public WorldReplayRecorder? ActiveReplayRecorder { get; set; }
    public WorldGrid3D Grid => _grid;
    public DeterministicRng Rng => _rng;
    public ImmutableWorldContent CurrentContent => _contentStore.Current;
    public IReadOnlyList<ActiveSpatialDomain> ActiveDomains => _activeDomains;
    public IReadOnlyList<GroundTrapInstance> GroundTraps => _groundTraps;
    public IReadOnlyList<TemporaryWallInstance> TemporaryWalls => _temporaryWalls;
    public IReadOnlyList<PendingBossTelegraph> BossTelegraphs => _bossTelegraphs;
    public IReadOnlyList<PendingDelayedSkillImpact> DelayedSkillImpacts => _delayedSkillImpacts;
    public IReadOnlyDictionary<string, WorldCorpseContainer> WorldCorpses => _worldCorpses;
    public IReadOnlyDictionary<string, WorldGroundItem> WorldGroundItems => _worldGroundItems;
    public ulong GroundCleanIntervalTicks { get; set; } = DefaultGroundCleanIntervalTicks;
    public ulong GroundCleanWarningLeadTicks { get; set; } = DefaultGroundCleanWarningLeadTicks;
    public bool? PvpFeatureFlagOverride { get; set; }
    public bool IsPvpEnabled => PvpFeatureFlagOverride ?? _contentStore.Current.PvpRules.Enabled;

    public bool CanLogoutSafely(ulong actorEntityId)
    {
        lock (_worldGate)
        {
            return !_actors.TryGetValue(actorEntityId, out var a) ||
                (CurrentTick >= a.CombatLockUntilTick && a.AggressorMark == PvpAggressorMark.None);
        }
    }

    public void ScheduleCombatLogout(ulong actorEntityId)
    {
        lock (_worldGate)
        {
            if (_actors.ContainsKey(actorEntityId))
                _pendingCombatLogoutEntities.Add(actorEntityId);
        }
    }

    public void CancelPendingCombatLogout(ulong actorEntityId)
    {
        lock (_worldGate)
        {
            _pendingCombatLogoutEntities.Remove(actorEntityId);
        }
    }

    public AuthoritativeWorldLoop(
        HotReloadContentStore contentStore,
        WorldGrid3D? grid = null,
        ulong rngSeed = 0x510B1AUL,
        LiveSkillKillSwitch? skillKillSwitch = null)
    {
        _contentStore = contentStore;
        _grid = grid ?? new WorldGrid3D();
        _rng = new DeterministicRng(rngSeed);
        SkillKillSwitch = skillKillSwitch ?? new LiveSkillKillSwitch();
        ApplyTerrainMovementRules(_contentStore.Current);
    }

    private void ApplyTerrainMovementRules(ImmutableWorldContent content)
    {
        foreach (var rule in content.TerrainMovementRules.Values)
            _grid.SetTerrainStepCostMultiplier(rule.Terrain, rule.StepCostMultiplier);
    }

    public ulong AllocateEntityId() => Interlocked.Increment(ref _nextEntityId);
    private ulong AllocateObjectSequence() => Interlocked.Increment(ref _nextObjectSeq);

    public void AdvanceEntityIdFloor(ulong minEntityId)
    {
        ulong cur;
        while ((cur = Interlocked.Read(ref _nextEntityId)) < minEntityId)
        {
            if (Interlocked.CompareExchange(ref _nextEntityId, minEntityId, cur) == cur)
                break;
        }
    }

    public LiveActorState? GetActor(ulong entityId)
    {
        lock (_worldGate)
        {
            return _actors.GetValueOrDefault(entityId);
        }
    }

    public TileCoord? GetActorPosition(ulong entityId)
    {
        lock (_worldGate)
        {
            return _grid.GetEntity(entityId)?.Position;
        }
    }

    public CharacterPersistenceSnapshot? CaptureCharacterPersistenceSnapshot(ulong entityId)
    {
        lock (_worldGate)
        {
            if (!_actors.TryGetValue(entityId, out var actor) || !IsHumanPlayer(actor))
                return null;

            var pos = _grid.GetEntity(entityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
            var items = actor.CarriedItems
                .Select(i => new OwnedItemStack(
                    i.InstanceId,
                    i.TemplateId,
                    i.Quantity,
                    i.EquippedSlot,
                    i.RolledSkillIds is null ? null : i.RolledSkillIds.ToList()))
                .ToList();
            var indIds = actor.AssembledTree is not null
                ? actor.AssembledTree.Paths.Select(p => p.IndividualityId).Distinct(StringComparer.Ordinal).ToList()
                : [];
            // Sincroniza HP atual das maldições capturadas em campo antes de salvar o snapshot no SQLite
            foreach (var sum in _actors.Values)
            {
                if (sum.IsSummon && sum.OwnerEntityId == actor.EntityId && sum.Hp > 0 && !string.IsNullOrEmpty(sum.CapturedSpiritId))
                    SyncDeployedCapturedSpiritHp(actor, sum);
            }
            return new CharacterPersistenceSnapshot(
                actor.CharacterId,
                pos,
                actor.Level,
                actor.Xp,
                actor.Hp,
                actor.MaxHp,
                actor.Gold,
                actor.VocationId,
                actor.AssembledTree?.TreeSeed ?? 0UL,
                indIds,
                actor.AllocatedTreeNodes.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                actor.RespecCount,
                items,
                actor.Stance,
                actor.Chase,
                actor.PrimaryResource,
                actor.MaxPrimaryResource,
                actor.OutfitId,
                actor.DisplayMode,
                actor.AllocatedAttributes,
                actor.SavedHotbarSlots.ToList(),
                actor.AutoCombatConfig,
                Math.Max(actor.Level, actor.HighestLevelReached),
                actor.FontSize,
                actor.CapturedSpirits.ToList(),
                actor.GetOrderedCopiedSkillIds(),
                actor.PoraoRelics.ToList(),
                actor.UnlockedWaystones.Values.ToList(),
                new Dictionary<string, long>(actor.ClaimedChestNextEligibleUnixSec, StringComparer.Ordinal));
        }
    }

    public IReadOnlyList<CharacterPersistenceSnapshot> CaptureAllOnlineCharacterSnapshots()
    {
        lock (_worldGate)
        {
            var snapshots = new List<CharacterPersistenceSnapshot>();
            foreach (var actor in _actors.Values)
            {
                if (!IsHumanPlayer(actor))
                    continue;
                var snap = CaptureCharacterPersistenceSnapshot(actor.EntityId);
                if (snap is not null)
                    snapshots.Add(snap);
            }
            return snapshots;
        }
    }

    public bool TrySpawnActor(LiveActorState actor, TileCoord desiredPos, ushort baseStepTicks = 4, List<OutboundEnvelope>? outbox = null)
    {
        lock (_worldGate)
        {
            var freePos = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, desiredPos, actor.FootprintW, actor.FootprintH);
            var body = new SpatialEntityBody
            {
                EntityId = actor.EntityId,
                Position = freePos,
                FootprintW = actor.FootprintW,
                FootprintH = actor.FootprintH,
                BaseOrthogonalStepTicks = baseStepTicks,
                OwnerEntityId = actor.IsSummon ? actor.OwnerEntityId : 0UL
            };

            if (!_grid.TrySpawnEntity(body))
                return false;

            if (!_isExecutingTick)
                ActiveReplayRecorder?.RecordSpawn(CurrentTick, actor, desiredPos, baseStepTicks, outbox is not null);

            _actors[actor.EntityId] = actor;
            RegisterActorInFastIndexesLocked(actor, freePos.Z);
            if (actor.IsAdminAccount)
                EnforceAdminPrivileges(actor, _contentStore.Current);
            if (actor.IsSummon)
            {
                ApplyOwnerSummonPowerBonus(actor);
                if (actor.NextAutoAttackTick == 0)
                    actor.NextAutoAttackTick = CurrentTick + 6;
                if (actor.GlobalCooldownUntilTick == 0)
                    actor.GlobalCooldownUntilTick = CurrentTick + 6;
            }

            if (IsHumanPlayer(actor) &&
                (actor.AutoCombatConfig.AutoCombatEnabled || actor.AutoCombatConfig.AutoHpPotionEnabled || actor.AutoCombatConfig.AutoMpPotionEnabled ||
                 actor.AutoCombatConfig.AutoLootEnabled || actor.AutoCombatConfig.AutoEquipBestItemsEnabled || actor.AutoCombatConfig.AutoTargetNextEnemyEnabled))
            {
                _autoCombatActorIds.Add(actor.EntityId);
            }
            _aoi.Upsert(actor.EntityId, freePos);

            if (IsHumanPlayer(actor))
            {
                OnHumanPlayerSpawnedInInfiniteWorldLocked(actor, freePos, outbox: null);
                RecalculateEquipmentBonuses(actor, _contentStore.Current);
            }

            if (outbox is not null)
            {
                if (IsHumanPlayer(actor))
                {
                    SendViewportIfMovedFar(actor, freePos, force: true, outbox);
                    SyncObserverAoi(actor, outbox);
                    SendInventorySync(actor, outbox);
                    TryAutoEquipBestItems(actor, _contentStore.Current, outbox);
                    EmitCharacterTreeSync(actor, _contentStore.Current, outbox);
                    OnHumanPlayerSpawnedInInfiniteWorldLocked(actor, freePos, outbox);
                    outbox.Add(new OutboundEnvelope(
                        actor.EntityId,
                        new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
                }
                BroadcastSpawnToNearbyPlayers(actor, freePos, outbox);
            }

            return true;
        }
    }

    public void DespawnActor(ulong entityId, List<OutboundEnvelope>? outbox = null)
    {
        lock (_worldGate)
        {
            var removedFloorZ = _grid.GetEntity(entityId)?.Position.Z;
            if (!_actors.Remove(entityId, out var removedActor))
                return;
            UnregisterActorFromFastIndexesLocked(removedActor, removedFloorZ);

            // Ao desconectar um jogador humano, recolhe/despawna suas invocações ativas salvando o HP das maldições capturadas
            if (IsHumanPlayer(removedActor))
            {
                var ownedSummonIds = _actors.Values
                    .Where(a => a.IsSummon && a.OwnerEntityId == entityId)
                    .Select(a => a.EntityId)
                    .ToList();
                foreach (var sid in ownedSummonIds)
                {
                    if (_actors.TryGetValue(sid, out var sum))
                        SyncDeployedCapturedSpiritHp(removedActor, sum);
                    DespawnActor(sid, outbox);
                }
            }

            _bufferedMoveActorIds.Remove(entityId);
            _autoCombatActorIds.Remove(entityId);

            if (!_isExecutingTick)
                ActiveReplayRecorder?.RecordExternalDespawn(CurrentTick, entityId, outbox is not null);

            _grid.RemoveEntity(entityId);
            _aoi.Remove(entityId);

            // Se o ator dono de um Domínio sair/morrer, seu Domínio colapsa e atualiza eventuais disputas
            if (_activeDomains.RemoveAll(d => d.OwnerEntityId == entityId) > 0)
                SpatialDomainRules.RefreshClashFlags(_activeDomains);

            foreach (var other in _humanPlayerActors)
            {
                if (other.LockedTargetEntityId == entityId)
                    other.LockedTargetEntityId = 0;

                if (other.KnownAoiEntities.Remove(entityId))
                    outbox?.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(entityId)));
            }
            foreach (var sum in _summonActors)
            {
                if (sum.LockedTargetEntityId == entityId)
                    sum.LockedTargetEntityId = 0;
            }
            if (removedFloorZ is { } rfz && _monstersByFloorZ.TryGetValue(rfz, out var sameFloorMons))
            {
                for (var mi = 0; mi < sameFloorMons.Count; mi++)
                {
                    if (sameFloorMons[mi].LockedTargetEntityId == entityId)
                        sameFloorMons[mi].LockedTargetEntityId = 0;
                }
            }
        }
    }

    public bool SpawnMonsterFromTemplate(
        string templateId,
        TileCoord spawnPos,
        List<OutboundEnvelope>? outbox = null,
        string? owningHuntId = null,
        ulong calibratedRespawnTicks = 200)
    {
        if (!_contentStore.Current.Monsters.TryGetValue(templateId, out var tmpl))
            return false;

        var id = AllocateEntityId();
        var stepTicks = SimClock.MsToTicks(tmpl.StepDurationMs);
        var atkTicks = SimClock.MsToTicks(tmpl.AttackIntervalMs);

        var mon = new LiveActorState
        {
            EntityId = id,
            CharacterId = $"mon_{id}",
            Name = tmpl.NameKey,
            IsMonster = true,
            IsBoss = tmpl.IsBoss,
            OwningHuntId = owningHuntId,
            CalibratedRespawnTicks = calibratedRespawnTicks,
            LeashRadiusSqm = Math.Max(6, tmpl.LeashRadiusSqm),
            TelegraphLeadTicks = tmpl.TelegraphLeadMs > 0 ? SimClock.MsToTicks(tmpl.TelegraphLeadMs) : (ushort)0,
            TelegraphSkillId = tmpl.TelegraphSkillId,
            MonsterTemplateId = tmpl.Id,
            HomeSpawn = spawnPos,
            OutfitId = tmpl.SpriteOutfitId,
            FootprintW = tmpl.FootprintW,
            FootprintH = tmpl.FootprintH,
            Level = tmpl.Level,
            Hp = tmpl.MaxHp,
            MaxHp = tmpl.MaxHp,
            BaseAttackPower = 12 + (tmpl.Level * 3),
            BaseDefense = 2 + tmpl.Level,
            AutoAttackRangeSqm = Math.Max(1, tmpl.PreferredRangeSqm),
            AutoAttackIntervalTicks = atkTicks,
            PreferredAiRangeSqm = Math.Max(1, tmpl.PreferredRangeSqm),
            AggroRadiusSqm = tmpl.AggroRadiusSqm
        };

        return TrySpawnActor(mon, spawnPos, stepTicks, outbox);
    }

    /// <summary>
    /// Popula os Bonecos de Treino na Arena de Treino e os 5 NPCs Comerciantes por categoria atrás de suas bancadas na Área de Comércio.
    /// </summary>
    public void PopulateTrainingAndTradeWorldEntities(List<OutboundEnvelope>? outbox = null)
    {
        var dummies = new (string CharId, string Name, TileCoord Pos)[]
        {
            ("dummy_training_main", "Boneco de Treino", WorldZonesAndTradeLayout.TrainingDummyPrimaryTile),
            ("dummy_training_aoe", "Boneco de Area", WorldZonesAndTradeLayout.TrainingDummySecondaryTile)
        };

        foreach (var (cid, name, pos) in dummies)
        {
            if (_actors.Values.Any(a => string.Equals(a.CharacterId, cid, StringComparison.Ordinal)))
                continue;

            var dummy = new LiveActorState
            {
                EntityId = AllocateEntityId(),
                CharacterId = cid,
                Name = name,
                IsMonster = true,
                IsTrainingDummy = true,
                HomeSpawn = pos,
                OutfitId = 9014,
                FootprintW = 1,
                FootprintH = 1,
                Level = 1,
                Hp = 1_000_000,
                MaxHp = 1_000_000,
                BaseAttackPower = 0,
                BaseDefense = 0,
                AutoAttackRangeSqm = 0,
                AggroRadiusSqm = 0
            };
            TrySpawnActor(dummy, pos, 20, outbox);
        }

        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
        {
            if (_actors.Values.Any(a => string.Equals(a.NpcShopId, stall.NpcId, StringComparison.Ordinal)))
                continue;

            var npc = new LiveActorState
            {
                EntityId = AllocateEntityId(),
                CharacterId = stall.NpcId,
                Name = stall.DisplayName,
                IsNpc = true,
                NpcShopId = stall.NpcId,
                HomeSpawn = stall.NpcPosition,
                OutfitId = stall.OutfitId,
                FootprintW = 1,
                FootprintH = 1,
                Level = 100,
                Hp = 10_000,
                MaxHp = 10_000
            };
            TrySpawnActor(npc, stall.NpcPosition, 20, outbox);
        }
    }

    public void EnqueueIntent(ulong actorEntityId, IWirePacket intent) =>
        _inbound.Enqueue((actorEntityId, intent));

    public IReadOnlyList<OutboundEnvelope> StepSingleTick()
    {
        lock (_worldGate)
        {
            _isExecutingTick = true;
            try
            {
                return StepSingleTickLocked();
            }
            finally
            {
                _isExecutingTick = false;
            }
        }
    }

    private IReadOnlyList<OutboundEnvelope> StepSingleTickLocked()
    {
        var outbox = new List<OutboundEnvelope>();

        if (_contentStore.TryCommitStagedAtTickBoundary(out var updatedContent) && updatedContent is not null)
        {
            ApplyTerrainMovementRules(updatedContent);
            var notify = new ContentVersionChangedPacket(updatedContent.ContentHash, updatedContent.Revision);
            foreach (var actor in _actors.Values.Where(IsHumanPlayer))
                outbox.Add(new OutboundEnvelope(actor.EntityId, notify));
        }

        CurrentTick++;
        var content = _contentStore.Current;

        while (_inbound.TryDequeue(out var cmd))
        {
            if (!_actors.TryGetValue(cmd.ActorEntityId, out var actor) || !IsHumanPlayer(actor) || actor.Hp <= 0)
                continue;

            ActiveReplayRecorder?.RecordDequeuedIntent(CurrentTick, cmd.ActorEntityId, cmd.Intent);

            switch (cmd.Intent)
            {
                case MoveStepIntentPacket move:
                    if (CurrentTick < actor.BerserkLossOfControlUntilTick || CurrentTick < actor.PuppeteerUntilTick ||
                        actor.IsUnderSovereignWill || IsActorKneelingBySubmission(actor) || IsActorFrozenByArchonTimeStop(actor))
                        break;
                    actor.ManualMoveOverrideUntilTick = CurrentTick + 8;
                    var effectiveMoveDir = ResolveEffectiveInputDirection(actor, move.Direction);
                    if (!HandleMoveIntent(actor, effectiveMoveDir, outbox))
                    {
                        var moveBody = _grid.GetEntity(actor.EntityId);
                        if (moveBody is not null &&
                            CurrentTick < moveBody.NextStepAllowedTick &&
                            moveBody.NextStepAllowedTick - CurrentTick == 1)
                        {
                            actor.BufferedMoveDirection = effectiveMoveDir;
                            actor.BufferedMoveExpiresAtTick = moveBody.NextStepAllowedTick;
                            _bufferedMoveActorIds.Add(actor.EntityId);
                        }
                    }
                    else
                    {
                        actor.BufferedMoveDirection = null;
                        _bufferedMoveActorIds.Remove(actor.EntityId);
                    }
                    break;

                case SetTargetIntentPacket target:
                    if (CurrentTick < actor.BerserkLossOfControlUntilTick || CurrentTick < actor.PuppeteerUntilTick ||
                        actor.IsUnderSovereignWill || IsActorKneelingBySubmission(actor) || IsActorFrozenByArchonTimeStop(actor))
                        break;
                    if (target.TargetEntityId != actor.EntityId &&
                        _actors.TryGetValue(target.TargetEntityId, out var lockedTarget) &&
                        !lockedTarget.IsNpc &&
                        !(lockedTarget.IsSummon && lockedTarget.OwnerEntityId == actor.EntityId) &&
                        CanActorOffensivelyTarget(actor, lockedTarget) &&
                        lockedTarget.Hp > 0 &&
                        _grid.GetEntity(actor.EntityId) is { } selfTargetBody &&
                        _grid.GetEntity(lockedTarget.EntityId) is { } destTargetBody &&
                        selfTargetBody.Position.IsSameFloor(destTargetBody.Position))
                    {
                        actor.LockedTargetEntityId = target.TargetEntityId;
                    }
                    else
                    {
                        actor.LockedTargetEntityId = 0UL;
                    }
                    break;

                case SetCombatModesIntentPacket modes:
                    if (Enum.IsDefined(modes.Stance))
                        actor.Stance = modes.Stance;
                    if (Enum.IsDefined(modes.Chase))
                        actor.Chase = modes.Chase;
                    SendInventorySync(actor, outbox);
                    break;

                case UpdateCharacterSettingsIntentPacket settings:
                    actor.DisplayMode = (byte)Math.Clamp((int)settings.DisplayMode, 0, 2);
                    actor.FontSize = (byte)Math.Clamp((int)settings.FontSize, 0, 2);
                    break;

                case UseSkillIntentPacket cast:
                    if (CurrentTick < actor.BerserkLossOfControlUntilTick || CurrentTick < actor.PuppeteerUntilTick)
                        break;
                    var effectiveCast = CurrentTick < actor.InvertControlsUntilTick
                        ? cast with { Facing = InvertDirection(cast.Facing) }
                        : cast;
                    HandleUseSkillIntent(actor, effectiveCast, content, outbox);
                    break;

                case UseItemIntentPacket useItem:
                    HandleUseItemIntent(actor, useItem, content, outbox);
                    break;

                case EquipItemIntentPacket equipItem:
                    HandleEquipItemIntent(actor, equipItem, content, outbox);
                    break;

                case LootCorpseIntentPacket lootCorpse:
                    _ = TryLootWorldCorpse(lootCorpse.CorpseId, actor, out _, out _, outbox);
                    break;

                case DropItemToGroundIntentPacket dropItem:
                    HandleDropItemToGroundIntent(actor, dropItem, content, outbox);
                    break;

                case PickupGroundItemIntentPacket pickupItem:
                    HandlePickupGroundItemIntent(actor, pickupItem, content, outbox);
                    break;

                case NpcShopActionIntentPacket shopAction:
                    HandleNpcShopActionIntent(actor, shopAction, content, outbox);
                    break;

                case PartyActionIntentPacket partyAct:
                    HandlePartyActionIntent(actor, partyAct, content, outbox);
                    break;

                case SummonCommandIntentPacket sumCmd:
                    HandleSummonCommandIntent(actor, sumCmd, outbox);
                    break;

                case SelectSkillModifierIntentPacket selMod:
                    HandleSelectSkillModifierIntent(actor, selMod, content);
                    break;

                case TriggerRemoteSkillActionIntentPacket trigRem:
                    HandleTriggerRemoteSkillActionIntent(actor, trigRem, content, outbox);
                    break;

                case AllocateTreeNodeIntentPacket allocTree:
                    HandleAllocateTreeNodeIntent(actor, allocTree, content, outbox);
                    break;

                case RespecTreeIntentPacket:
                    HandleRespecTreeIntent(actor, content, outbox);
                    break;

                case AdminSetIndividualitiesIntentPacket adminPaths:
                    HandleAdminSetIndividualitiesIntent(actor, adminPaths.IndividualityIds, content, outbox);
                    break;

                case AllocateAttributePointIntentPacket allocAttr:
                    HandleAllocateAttributePointIntent(actor, allocAttr, content, outbox);
                    break;

                case RespecAttributesIntentPacket:
                    HandleRespecAttributesIntent(actor, content, outbox);
                    break;

                case UpdateHotbarIntentPacket hotbarUpd:
                    HandleUpdateHotbarIntent(actor, hotbarUpd, outbox);
                    break;

                case UpdateAutoCombatConfigIntentPacket autoCfgUpd:
                    HandleUpdateAutoCombatConfigIntent(actor, autoCfgUpd, outbox);
                    break;

                case SelectTenShadowIntentPacket selShadow:
                {
                    var clamped = selShadow.ShadowIndex is >= 0 and < 10 ? selShadow.ShadowIndex : (sbyte)-1;
                    actor.SelectedTenShadowIndex = clamped;
                    if (IsHumanPlayer(actor))
                    {
                        var label = clamped < 0 ? "Aleatorio" : CanonicalTenShadows[clamped].DisplayName;
                        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Dez Sombras (Invocar Sombra): selecionado [{label}].")));
                    }
                    break;
                }

                case SelectPoraoRelicSlotIntentPacket selPorao:
                {
                    actor.SelectedPoraoSlotIndex = selPorao.SlotIndex >= 0 && selPorao.SlotIndex < actor.PoraoRelics.Count
                        ? selPorao.SlotIndex
                        : (sbyte)-1;
                    break;
                }

                case InteractWorldTileIntentPacket interactTile:
                    HandleInteractWorldTileIntent(actor, interactTile, outbox);
                    break;

                case TeleportToWaystoneIntentPacket tpWs:
                    if (actor.IsUnderSovereignWill || IsActorKneelingBySubmission(actor) || IsActorFrozenByArchonTimeStop(actor))
                        break;
                    HandleTeleportToWaystoneIntentLocked(actor, tpWs, outbox);
                    break;

                case ArchonSubSkillIntentPacket archonSub:
                    HandleArchonSubSkillIntent(actor, archonSub, content, outbox);
                    break;

                case SayChatIntentPacket chat when !string.IsNullOrWhiteSpace(chat.Text):
                {
                    if (chat.Text.TrimStart().StartsWith("/seed", StringComparison.OrdinalIgnoreCase))
                    {
                        HandleSeedChatCommandLocked(actor, outbox);
                        break;
                    }
                    if (chat.Text.TrimStart().StartsWith("/adminpaths", StringComparison.OrdinalIgnoreCase))
                    {
                        HandleAdminPathsChatCommand(actor, chat.Text, content, outbox);
                        break;
                    }
                    if (chat.Text.TrimStart().StartsWith("/acervo", StringComparison.OrdinalIgnoreCase))
                    {
                        HandleAcervoChatCommand(actor, outbox);
                        break;
                    }
                    var pos = _grid.GetEntity(actor.EntityId)?.Position ?? default;
                    var safeText = chat.Text.Length > 140 ? chat.Text[..140] : chat.Text;
                    BroadcastToAoiPlayers(pos, new SpeechBubblePacket(actor.EntityId, actor.Name, pos, chat.Channel, safeText), outbox);
                    NotifyTargetActionPerformed(actor, WatchedTargetActionKind.ChatReply, content, outbox);
                    break;
                }
            }
        }

        StepBufferedPlayerMoves(outbox);
        StepPlayerChaseMovement(outbox);
        StepComposableRuntimeSystems(content, outbox);
        StepAnimeChoreographies(content, outbox);
        StepArchonOriginSystems(content, outbox);
        StepPoraoRelicsAndFetuses(content, outbox);
        StepSyncPlayerActiveEffectsHud(content, outbox);
        StepTemporaryConstructsAndDomains(outbox);
        StepPendingBossTelegraphs(content, outbox);
        StepPendingDelayedSkills(content, outbox);
        StepPeriodicDotsAndShields(outbox);
        StepStaggeredNaturalRegen(outbox);

        StepMonstersAndSummonsRealtimeAi(content, outbox);
        StepPlayerAutoCombatAndPotions(content, outbox);
        StepAutoAttacks(outbox);
        StepScheduledRespawns(outbox);
        StepWorldV2Runtime(content, outbox);
        StepInfiniteWorldV3Runtime(content, outbox);
        StepScheduledGroundItemCleanup(outbox);
        StepPendingCombatLogouts(outbox);

        return outbox;
    }

    private void DespawnSummonsBoundToDomain(ulong ownerEntityId, string domainSkillId, List<OutboundEnvelope> outbox)
    {
        var toDespawn = _actors.Values
            .Where(a => a.IsSummon &&
                        a.BoundDomainOwnerEntityId == ownerEntityId &&
                        string.Equals(a.BoundDomainSkillId, domainSkillId, StringComparison.Ordinal))
            .Select(a => a.EntityId)
            .ToList();
        for (var i = 0; i < toDespawn.Count; i++)
            DespawnActor(toDespawn[i], outbox);
    }

    private void StepPendingCombatLogouts(List<OutboundEnvelope> outbox)
    {
        if (_pendingCombatLogoutEntities.Count == 0)
            return;

        List<ulong>? ready = null;
        foreach (var eid in _pendingCombatLogoutEntities)
        {
            if (!_actors.TryGetValue(eid, out var actor) ||
                (CurrentTick >= actor.CombatLockUntilTick && actor.AggressorMark == PvpAggressorMark.None))
            {
                ready ??= [];
                ready.Add(eid);
            }
        }

        if (ready is null)
            return;

        foreach (var eid in ready)
        {
            _pendingCombatLogoutEntities.Remove(eid);
            if (_actors.ContainsKey(eid))
                DespawnActor(eid, outbox);
        }
    }

    private bool HandleMoveIntent(LiveActorState actor, GridDirection dir, List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < actor.MovementLockedUntilTick || actor.IsIsolatedInPocketOrCapsule || IsActorFrozenByTimeStop(actor) ||
            IsActorLockedByStationaryChannel(actor) || IsActorKneelingBySubmission(actor))
            return false;

        var bodyBefore = _grid.GetEntity(actor.EntityId);
        if (bodyBefore is null)
            return false;

        RefreshEntityEffectiveSpeed(actor, bodyBefore, _contentStore.Current.CombatRules);

        var (dx, dy) = dir.ToDelta();
        var intended = new TileCoord(bodyBefore.Position.X + dx, bodyBefore.Position.Y + dy, bodyBefore.Position.Z);

        // Monstros comuns nunca pisam em escadas ou portais de teleporte (exceto criaturas do Micélio Primordial, que sobem/descem escadas para caçar!)
        if (actor.IsMonster && !actor.IsSummon && !actor.IsMyceliumInfected)
        {
            for (var fy = 0; fy < bodyBefore.FootprintH; fy++)
            {
                for (var fx = 0; fx < bodyBefore.FootprintW; fx++)
                {
                    var footTile = _grid.GetTerrain(new TileCoord(intended.X + fx, intended.Y + fy, intended.Z));
                    if (footTile is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.TeleportPortal)
                        return false;
                }
            }
        }

        if (BlocksStepByElasticTether(actor, intended))
            return false;

        // Agressores marcados (White/Red Aggressor Mark) têm entrada bloqueada em Protection Zone (PZ Lock estilo Tibia),
        // enquanto vítimas inocentes podem correr para dentro do Templo PZ!
        if (IsHumanPlayer(actor) &&
            actor.AggressorMark != PvpAggressorMark.None &&
            _contentStore.Current.PvpRules.BlockProtectionZoneWhileMarked &&
            !_grid.IsProtectionZone(bodyBefore.Position) &&
            _grid.IsProtectionZone(intended))
        {
            return false;
        }

        // Barreira física de Expansão de Domínio impede cruzar o perímetro a pé (exceto Santuário de Barreira Aberta do Sukuna!)
        if (SpatialDomainRules.BlocksStepAcrossPerimeter(bodyBefore.Position, intended, _activeDomains) ||
            BlocksStepByAnimeDomainBarrier(actor, bodyBefore.Position, intended))
            return false;

        if (!_grid.TryStepEntity(actor.EntityId, dir, CurrentTick, out var from, out var to, out var stepTicks))
            return false;

        actor.LastMovedAtTick = CurrentTick;
        actor.LastRecordedStepDirection = dir;

        // S02: Retransmissão instantânea de passo por Par de Portais Bidirecionais!
        if (TryRelayStepThroughPortal(actor, to, outbox))
            to = _grid.GetEntity(actor.EntityId)!.Position;

        // S02: Elo de espelhamento de sombra (MirrorOwnerSteps) força a vítima amarrada a repetir o passo!
        foreach (var tether in _elasticTethers)
        {
            if (CurrentTick < tether.ExpiresAtTick && tether.MirrorOwnerSteps && tether.OwnerEntityId == actor.EntityId &&
                _actors.TryGetValue(tether.TargetEntityId, out var mirrored) && mirrored.Hp > 0 && _currentTriggerRecursionDepth < 2)
            {
                _currentTriggerRecursionDepth++;
                try
                {
                    HandleMoveIntent(mirrored, dir, outbox);
                }
                finally
                {
                    _currentTriggerRecursionDepth--;
                }
            }
        }

        var steppedTerrain = _grid.GetTerrain(to);
        var teleportedByPortal = false;
        string? portalAnnouncement = null;
        if (IsHumanPlayer(actor))
        {
            if (IsInfiniteWorldV3Enabled)
                EnsureRegionsAroundTileLoadedLocked(to, outbox);

            if ((steppedTerrain is TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown) && to.Z > WorldGrid3D.MinZ)
            {
                var lower = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, new TileCoord(to.X, to.Y + 1, (sbyte)(to.Z - 1)), actor.FootprintW, actor.FootprintH);
                if (_grid.TryTeleportEntity(actor.EntityId, lower))
                    to = lower;
            }
            else if (steppedTerrain == TerrainTileKind.StairsUp && to.Z < WorldGrid3D.MaxZ)
            {
                var upper = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, new TileCoord(to.X, to.Y + 1, (sbyte)(to.Z + 1)), actor.FootprintW, actor.FootprintH);
                if (_grid.TryTeleportEntity(actor.EntityId, upper))
                    to = upper;
            }
            else if (steppedTerrain is TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest && to.Z < WorldGrid3D.MaxZ)
            {
                var (rdx, rdy) = steppedTerrain switch
                {
                    TerrainTileKind.RampNorth => (0, -1),
                    TerrainTileKind.RampEast => (1, 0),
                    TerrainTileKind.RampSouth => (0, 1),
                    _ => (-1, 0)
                };
                var upper = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, new TileCoord(to.X + rdx, to.Y + rdy, (sbyte)(to.Z + 1)), actor.FootprintW, actor.FootprintH);
                if (_grid.TryTeleportEntity(actor.EntityId, upper))
                    to = upper;
            }
            else if (steppedTerrain == TerrainTileKind.TeleportPortal &&
                     WorldZonesAndTradeLayout.TryGetTeleportAt(to, out var tpLink))
            {
                var dest = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, tpLink.Destination, actor.FootprintW, actor.FootprintH);
                if (_grid.TryTeleportEntity(actor.EntityId, dest))
                {
                    to = dest;
                    teleportedByPortal = true;
                    portalAnnouncement = tpLink.DestinationAnnouncement;
                }
            }
        }

        _aoi.Upsert(actor.EntityId, to);
        if (IsHumanPlayer(actor))
            actor.PoraoLastActionTick = CurrentTick;
        var body = _grid.GetEntity(actor.EntityId)!;

        if (from.Z == to.Z && !teleportedByPortal)
        {
            BroadcastToAoiPlayers(to, new EntityStepPacket(actor.EntityId, from, to, body.Facing, stepTicks), outbox);
        }
        else
        {
            // Ao trocar de andar ou usar portal de teleporte: limpa o alvo travado deste ator e de qualquer entidade antiga,
            // remove o ID do KnownAoiEntities de observadores anteriores (evitando entidades permanentemente invisíveis)
            // e envia um EntitySpawnPacket atualizado para o próprio jogador sincronizar o novo local imediatamente!
            actor.LockedTargetEntityId = 0;
            foreach (var other in _actors.Values)
            {
                if (other.EntityId == actor.EntityId)
                    continue;
                if (other.LockedTargetEntityId == actor.EntityId)
                    other.LockedTargetEntityId = 0;
                if (IsHumanPlayer(other) && other.KnownAoiEntities.Remove(actor.EntityId))
                    outbox.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(actor.EntityId)));
            }

            if (IsHumanPlayer(actor))
            {
                actor.KnownAoiEntities.Add(actor.EntityId);
                outbox.Add(new OutboundEnvelope(actor.EntityId, BuildSpawnPacket(actor, body)));
                if (!string.IsNullOrEmpty(portalAnnouncement))
                    outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, portalAnnouncement)));
            }

            BroadcastSpawnToNearbyPlayers(actor, to, outbox);
        }

        if (IsHumanPlayer(actor))
        {
            SendViewportIfMovedFar(actor, to, force: from.Z != to.Z || teleportedByPortal, outbox);
            SyncObserverAoi(actor, outbox);
        }
        else
        {
            SyncEntityVisibilityForNearbyPlayers(actor, to, outbox);
        }

        // Verifica acionamento de Armadilhas de Piso (SpawnGroundTrap) no tile pisado
        CheckGroundTrapsTriggeredOnStep(actor, to, outbox);
        NotifyTargetActionPerformed(actor, WatchedTargetActionKind.MoveStep, _contentStore.Current, outbox);
        FireReactiveTrigger(actor, SkillTriggerKind.OnStepMoved, null, _contentStore.Current, outbox);
        return true;
    }

    private void RefreshEntityEffectiveSpeed(LiveActorState actor, SpatialEntityBody body, CombatRulesDefinition rules)
    {
        if (actor.ActiveSpeedEffectMultiplier != 1.0 && CurrentTick >= actor.ActiveSpeedEffectUntilTick)
            actor.ActiveSpeedEffectMultiplier = 1.0;

        // Mantém SpeedMultiplier = 1.0 para personagens Nv.1 com Agility=0 sem efeito ativo (preservando invariantes base),
        // e escala dinamicamente via curva hiperbólica estilo LoL para Agility + contribuição limitada de Nível e Haste/Slow!
        var attrRules = _contentStore.Current.AttributeRules;
        var rawAgi = Math.Max(0, actor.Agility) * attrRules.MoveSpeedRawPerPoint;
        var agiBonus = AttributeScalingEngine.ComputeHyperbolicRate(rawAgi, attrRules.MoveSpeedMaxBonus, attrRules.MoveSpeedHalfPointK);
        var lvBonus = actor.Agility > 0 ? Math.Min(0.45, Math.Max(0, actor.Level - 1) * rules.LevelSpeedBonusPerLevel) : 0.0;
        var statFactor = 1.0 + agiBonus + lvBonus;

        body.SpeedMultiplier = Math.Clamp(statFactor * actor.ActiveSpeedEffectMultiplier, 0.25, 4.0);
    }

    private void StepBufferedPlayerMoves(List<OutboundEnvelope> outbox)
    {
        if (_bufferedMoveActorIds.Count == 0)
            return;

        // Ordena deterministicamente por EntityId (preservando replay bit-a-bit) apenas os poucos atores com passo pendente
        var readyIds = new List<ulong>(_bufferedMoveActorIds);
        readyIds.Sort();

        for (var idx = 0; idx < readyIds.Count; idx++)
        {
            var actorId = readyIds[idx];
            if (!_actors.TryGetValue(actorId, out var player) || !player.BufferedMoveDirection.HasValue)
            {
                _bufferedMoveActorIds.Remove(actorId);
                continue;
            }

            if (!IsHumanPlayer(player) || player.Hp <= 0 ||
                CurrentTick > player.BufferedMoveExpiresAtTick ||
                CurrentTick < player.BerserkLossOfControlUntilTick ||
                CurrentTick < player.PuppeteerUntilTick)
            {
                player.BufferedMoveDirection = null;
                _bufferedMoveActorIds.Remove(actorId);
                continue;
            }

            var body = _grid.GetEntity(player.EntityId);
            if (body is null)
            {
                player.BufferedMoveDirection = null;
                _bufferedMoveActorIds.Remove(actorId);
                continue;
            }

            if (CurrentTick < body.NextStepAllowedTick)
                continue;

            var dir = player.BufferedMoveDirection.Value;
            player.BufferedMoveDirection = null;
            _bufferedMoveActorIds.Remove(actorId);
            player.ManualMoveOverrideUntilTick = CurrentTick + 8;
            HandleMoveIntent(player, dir, outbox);
        }
    }

    private void StepPlayerChaseMovement(List<OutboundEnvelope> outbox)
    {
        for (var idx = 0; idx < _humanPlayerActors.Count; idx++)
        {
            var player = _humanPlayerActors[idx];
            if (player.Hp <= 0 ||
                player.Chase != ChaseMode.Chase ||
                player.LockedTargetEntityId == 0 ||
                CurrentTick < player.ManualMoveOverrideUntilTick ||
                CurrentTick < player.MovementLockedUntilTick)
            {
                continue;
            }
            if (!_actors.TryGetValue(player.LockedTargetEntityId, out var target) || target.Hp <= 0)
            {
                player.LockedTargetEntityId = 0;
                continue;
            }

            var pBody = _grid.GetEntity(player.EntityId);
            var tBody = _grid.GetEntity(target.EntityId);
            if (pBody is null || tBody is null || !pBody.Position.IsSameFloor(tBody.Position))
            {
                player.LockedTargetEntityId = 0;
                continue;
            }

            if (_grid.IsProtectionZone(tBody.Position))
                continue;

            if (CurrentTick < pBody.NextStepAllowedTick)
                continue;

            PoraoTearSynergyProfile? precomputedPoraoProf = IsHumanPlayer(player) && HasPoraoTearsPassive(player)
                ? ComputePoraoSynergyProfile(player, _contentStore.Current)
                : null;
            if (!CanBasicAttackReachFrom(player, pBody.Position, tBody.Position, out var desiredRange, out var requireLos, precomputedPoraoProf))
            {
                var capturedPlayer = player;
                var capturedTargetPos = tBody.Position;
                var capturedProf = precomputedPoraoProf;
                TryStepToward(
                    player,
                    tBody.Position,
                    outbox,
                    stopRangeSqm: desiredRange,
                    requireLosAtStop: requireLos,
                    goalPredicate: candidatePos => CanBasicAttackReachFrom(capturedPlayer, candidatePos, capturedTargetPos, out _, out _, capturedProf));
            }
        }
    }

    /// <summary>
    /// Verifica se o raio contínuo sub-tile entre dois centros de tiles está livre de paredes que bloqueiam projéteis
    /// (alinhado exatamente à colisão física de PoraoPhysicsEngine contra _grid.BlocksProjectiles).
    /// </summary>
    private bool HasClearContinuousProjectilePath(TileCoord from, TileCoord to)
    {
        if (from.Z != to.Z)
            return false;
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var dist = MathF.Sqrt((dx * dx) + (dy * dy));
        if (dist <= 1.25f)
            return true;

        var steps = Math.Max(2, (int)MathF.Ceiling(dist * 3.0f));
        for (var i = 1; i < steps; i++)
        {
            var t = i / (float)steps;
            var sx = (int)MathF.Round(from.X + (dx * t));
            var sy = (int)MathF.Round(from.Y + (dy * t));
            if ((sx == from.X && sy == from.Y) || (sx == to.X && sy == to.Y))
                continue;
            if (_grid.BlocksProjectiles(new TileCoord(sx, sy, from.Z)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Fonte única de verdade para alcance e linha de tiro do ataque básico (usada por Chase E StepAutoAttacks):
    /// garante que personagens ranged (especialmente a classe do Porão/Isaac) nunca fiquem parados fora do alcance
    /// euclidiano real das lágrimas/bombas/facas/orbitais, nem atrás de quinas de parede ou dentro de PZ!
    /// </summary>
    private bool CanBasicAttackReachFrom(
        LiveActorState attacker,
        TileCoord fromPos,
        TileCoord targetPos,
        out int chaseStopRangeSqm,
        out bool requireLos,
        PoraoTearSynergyProfile? precomputedPoraoProf = null)
    {
        chaseStopRangeSqm = Math.Max(1, attacker.AutoAttackRangeSqm + attacker.DynamicReachBonusSqm);
        requireLos = chaseStopRangeSqm > 1;

        if (!fromPos.IsSameFloor(targetPos))
            return false;

        // Se o jogador estiver em Protection Zone e o alvo fora, precisa sair da PZ para atacar!
        if (_grid.IsProtectionZone(fromPos) && !_grid.IsProtectionZone(targetPos))
            return false;

        if (IsHumanPlayer(attacker) && HasPoraoTearsPassive(attacker))
        {
            var prof = precomputedPoraoProf ?? ComputePoraoSynergyProfile(attacker, _contentStore.Current);
            var effectiveReach = ComputeEffectivePoraoReachTiles(prof) + attacker.DynamicReachBonusSqm;
            chaseStopRangeSqm = Math.Max(1, (int)MathF.Floor(effectiveReach));
            requireLos = !prof.Spectral;

            var dx = targetPos.X - fromPos.X;
            var dy = targetPos.Y - fromPos.Y;
            var euclidDist = MathF.Sqrt((dx * dx) + (dy * dy));
            if (euclidDist > effectiveReach + 0.05f)
                return false;

            if (!prof.Spectral)
            {
                if (!HasEffectiveLineOfSight(attacker.EntityId, fromPos, targetPos))
                    return false;
                if (!HasClearContinuousProjectilePath(fromPos, targetPos))
                    return false;
            }
            return true;
        }

        var cheb = fromPos.ChebyshevDistance2D(targetPos);
        if (cheb > chaseStopRangeSqm)
            return false;
        if (requireLos && !HasEffectiveLineOfSight(attacker.EntityId, fromPos, targetPos))
            return false;
        return true;
    }

    private bool TryStepToward(
        LiveActorState actor,
        TileCoord targetPos,
        List<OutboundEnvelope> outbox,
        int stopRangeSqm = 1,
        bool requireLosAtStop = false,
        Func<TileCoord, bool>? goalPredicate = null)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || !body.Position.IsSameFloor(targetPos))
            return false;

        var start = body.Position;
        var initialDist = FootprintChebyshevDistance(start, body.FootprintW, body.FootprintH, targetPos);
        if (initialDist == 0)
            return false;
        if (goalPredicate is not null)
        {
            if (goalPredicate(start))
                return false;
        }
        else if (stopRangeSqm > 0 && initialDist <= stopRangeSqm && (!requireLosAtStop || HasEffectiveLineOfSight(actor.EntityId, start, targetPos)))
        {
            return false;
        }

        // 0. Fast-path O(1) em campo aberto (sem parede na Linha de Visão): tenta o passo direto ótimo primeiro!
        // Se houver qualquer obstáculo, parede, quina, sala em U ou criatura bloqueando o passo, cai automaticamente no A* completo.
        var hasDirectLos = HasEffectiveLineOfSight(actor.EntityId, start, targetPos);
        if (hasDirectLos)
        {
            var dx = targetPos.X - start.X;
            var dy = targetPos.Y - start.Y;
            var sx = Math.Sign(dx);
            var sy = Math.Sign(dy);
            GridDirection primaryDir;
            if (Math.Abs(dx) > Math.Abs(dy))
                primaryDir = sx > 0 ? GridDirection.East : GridDirection.West;
            else if (Math.Abs(dy) > Math.Abs(dx))
                primaryDir = sy > 0 ? GridDirection.South : GridDirection.North;
            else
                primaryDir = ChooseStepDirectionToward(start, targetPos);

            if (_grid.CanStepBetween(body, start, primaryDir, out var directNext) &&
                FootprintChebyshevDistance(directNext, body.FootprintW, body.FootprintH, targetPos) < initialDist &&
                IsStepAllowedForAutoPath(actor, body, start, directNext, targetPos, stopRangeSqm) &&
                HandleMoveIntent(actor, primaryDir, outbox))
            {
                actor.CachedChasePath.Clear();
                actor.CachedChasePathIndex = 0;
                actor.NextAStarRetryTick = 0;
                return true;
            }
        }

        // 1. Tenta reutilizar o próximo passo do caminho A* em cache (O(1) sem alocar!)
        if (actor.CachedChasePathIndex < actor.CachedChasePath.Count &&
            CurrentTick - actor.CachedChasePathComputedTick <= 20UL &&
            actor.CachedChaseTargetPos.IsSameFloor(targetPos) &&
            actor.CachedChaseTargetPos.ChebyshevDistance2D(targetPos) <= 1)
        {
            var cachedNext = actor.CachedChasePath[actor.CachedChasePathIndex];
            if (cachedNext.IsSameFloor(start) && start.ChebyshevDistance2D(cachedNext) == 1)
            {
                var cachedDir = ChooseStepDirectionToward(start, cachedNext);
                if (IsStepAllowedForAutoPath(actor, body, start, cachedNext, targetPos, stopRangeSqm) &&
                    HandleMoveIntent(actor, cachedDir, outbox))
                {
                    actor.CachedChasePathIndex++;
                    return true;
                }
            }
        }

        actor.CachedChasePath.Clear();
        actor.CachedChasePathIndex = 0;

        // Backoff curto (500ms) caso o destino estivesse completamente bloqueado/cercado, evitando recalcular A* 20x/s sob carga!
        if (CurrentTick < actor.NextAStarRetryTick &&
            actor.CachedChaseTargetPos.IsSameFloor(targetPos) &&
            actor.CachedChaseTargetPos.ChebyshevDistance2D(targetPos) <= 1)
        {
            return false;
        }

        // 2. A* Determinístico limitado com custo real do Tibia (ortogonal = 10*terreno, diagonal = 20*terreno)
        var maxExpansions = IsHumanPlayer(actor) ? 260 : (actor.IsMyceliumInfected ? 480 : 64);
        var maxSearchRadius = Math.Clamp(initialDist + 14, 14, IsHumanPlayer(actor) ? 26 : (actor.IsMyceliumInfected ? 72 : 16));
        if (TryComputeBoundedAStarPath(actor, body, start, targetPos, stopRangeSqm, requireLosAtStop, maxExpansions, maxSearchRadius, actor.CachedChasePath, goalPredicate))
        {
            actor.CachedChaseTargetPos = targetPos;
            actor.CachedChasePathComputedTick = CurrentTick;
            actor.CachedChasePathIndex = 0;
            actor.NextAStarRetryTick = 0;

            var firstTile = actor.CachedChasePath[0];
            var firstDir = ChooseStepDirectionToward(start, firstTile);
            if (HandleMoveIntent(actor, firstDir, outbox))
            {
                actor.CachedChasePathIndex = 1;
                return true;
            }
            actor.CachedChasePath.Clear();
            actor.CachedChasePathIndex = 0;
        }

        actor.CachedChaseTargetPos = targetPos;
        actor.NextAStarRetryTick = CurrentTick + 10UL;

        // 3. Fallback tático imediato: tenta qualquer passo válido que reduza a distância
        GridDirection? bestFallback = null;
        var bestFallbackScore = int.MaxValue;
        for (var i = 0; i < DeterministicAStarDirs.Length; i++)
        {
            var dir = DeterministicAStarDirs[i];
            if (!_grid.CanStepBetween(body, start, dir, out var next))
                continue;
            if (!IsStepAllowedForAutoPath(actor, body, start, next, targetPos, stopRangeSqm))
                continue;
            var nextDist = FootprintChebyshevDistance(next, body.FootprintW, body.FootprintH, targetPos);
            if (nextDist >= initialDist)
                continue;
            var score = (nextDist * 20) + (Math.Abs(next.X - targetPos.X) + Math.Abs(next.Y - targetPos.Y)) * 4 + (dir.IsDiagonal() ? 5 : 0);
            if (score < bestFallbackScore)
            {
                bestFallbackScore = score;
                bestFallback = dir;
            }
        }

        return bestFallback.HasValue && HandleMoveIntent(actor, bestFallback.Value, outbox);
    }

    private static int FootprintChebyshevDistance(TileCoord topLeft, byte w, byte h, TileCoord target)
    {
        if (w <= 1 && h <= 1)
            return topLeft.ChebyshevDistance2D(target);
        var nearestX = Math.Clamp(target.X, topLeft.X, topLeft.X + w - 1);
        var nearestY = Math.Clamp(target.Y, topLeft.Y, topLeft.Y + h - 1);
        return Math.Max(Math.Abs(target.X - nearestX), Math.Abs(target.Y - nearestY));
    }

    private bool IsStepAllowedForAutoPath(
        LiveActorState actor,
        SpatialEntityBody body,
        TileCoord from,
        TileCoord to,
        TileCoord targetPos,
        int stopRangeSqm)
    {
        // Evita pisar acidentalmente em escadas ou portais de teleporte durante perseguição automática
        var allowExactPortalTarget = stopRangeSqm == 0 && to == targetPos && (IsHumanPlayer(actor) || actor.IsMyceliumInfected);
        if (!allowExactPortalTarget)
        {
            for (var fy = 0; fy < body.FootprintH; fy++)
            {
                for (var fx = 0; fx < body.FootprintW; fx++)
                {
                    var footTile = _grid.GetTerrain(new TileCoord(to.X + fx, to.Y + fy, to.Z));
                    if (footTile is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.TeleportPortal)
                        return false;
                }
            }
        }

        // Monstros e invocações (em modo ofensivo) não entram em Protection Zone; agressores marcados também respeitam PZ Lock
        if (!_grid.IsProtectionZone(from) && _grid.IsProtectionZone(to))
        {
            if (actor.IsMonster && !actor.IsSummon)
                return false;
            if (IsHumanPlayer(actor) &&
                actor.AggressorMark != PvpAggressorMark.None &&
                _contentStore.Current.PvpRules.BlockProtectionZoneWhileMarked)
                return false;
        }

        if (BlocksStepByElasticTether(actor, to))
            return false;

        if (SpatialDomainRules.BlocksStepAcrossPerimeter(from, to, _activeDomains) ||
            BlocksStepByAnimeDomainBarrier(actor, from, to))
            return false;

        return true;
    }

    private bool TryComputeBoundedAStarPath(
        LiveActorState actor,
        SpatialEntityBody body,
        TileCoord start,
        TileCoord targetPos,
        int stopRangeSqm,
        bool requireLosAtStop,
        int maxExpansions,
        int maxSearchRadius,
        List<TileCoord> outputSteps,
        Func<TileCoord, bool>? goalPredicate = null)
    {
        _astarOpen.Clear();
        _astarGScore.Clear();
        _astarCameFrom.Clear();

        var safeStop = Math.Max(0, stopRangeSqm);
        _astarGScore[start] = 0;
        var tieSeq = 0;
        _astarOpen.Enqueue(start, (EstimateAStarHeuristic(start, targetPos), tieSeq++));

        TileCoord? reachedGoal = null;
        var bestFallbackNode = start;
        var bestFallbackCheb = FootprintChebyshevDistance(start, body.FootprintW, body.FootprintH, targetPos);
        var bestFallbackManh = Math.Abs(start.X - targetPos.X) + Math.Abs(start.Y - targetPos.Y);
        var bestFallbackG = 0;

        var expansions = 0;
        while (_astarOpen.Count > 0 && expansions < maxExpansions)
        {
            var current = _astarOpen.Dequeue();
            if (!_astarGScore.TryGetValue(current, out var curG))
                continue;

            var curCheb = FootprintChebyshevDistance(current, body.FootprintW, body.FootprintH, targetPos);
            var reached = goalPredicate is not null
                ? (current != start && goalPredicate(current))
                : (current != start && curCheb <= safeStop && (!requireLosAtStop || HasEffectiveLineOfSight(actor.EntityId, current, targetPos)));
            if (reached)
            {
                reachedGoal = current;
                break;
            }

            if (current != start)
            {
                var curManh = Math.Abs(current.X - targetPos.X) + Math.Abs(current.Y - targetPos.Y);
                if (curCheb < bestFallbackCheb ||
                    (curCheb == bestFallbackCheb && (curManh < bestFallbackManh || (curManh == bestFallbackManh && curG < bestFallbackG))))
                {
                    bestFallbackNode = current;
                    bestFallbackCheb = curCheb;
                    bestFallbackManh = curManh;
                    bestFallbackG = curG;
                }
            }

            expansions++;

            for (var i = 0; i < DeterministicAStarDirs.Length; i++)
            {
                var dir = DeterministicAStarDirs[i];
                if (!_grid.CanStepBetween(body, current, dir, out var next))
                    continue;
                if (next.ChebyshevDistance2D(start) > maxSearchRadius)
                    continue;
                if (!IsStepAllowedForAutoPath(actor, body, current, next, targetPos, safeStop))
                    continue;

                var terrainMult = body.IgnoreTerrainStepPenalty || body.AllowSolidPermeation
                    ? 1.0
                    : _grid.GetTerrainStepCostMultiplier(_grid.GetTerrain(next));
                var stepCost = Math.Max(4, (int)Math.Round((dir.IsDiagonal() ? 20.0 : 10.0) * terrainMult));
                var tentativeG = curG + stepCost;

                if (_astarGScore.TryGetValue(next, out var prevG) && tentativeG >= prevG)
                    continue;

                _astarGScore[next] = tentativeG;
                _astarCameFrom[next] = current;
                var fScore = tentativeG + EstimateAStarHeuristic(next, targetPos);
                _astarOpen.Enqueue(next, (fScore, tieSeq++));
            }
        }

        var endNode = reachedGoal ?? (bestFallbackNode != start ? bestFallbackNode : (TileCoord?)null);
        if (!endNode.HasValue)
            return false;

        outputSteps.Clear();
        var cursor = endNode.Value;
        while (cursor != start)
        {
            outputSteps.Add(cursor);
            if (!_astarCameFrom.TryGetValue(cursor, out var prev))
            {
                outputSteps.Clear();
                return false;
            }
            cursor = prev;
        }
        outputSteps.Reverse();
        return outputSteps.Count > 0;
    }

    private static int EstimateAStarHeuristic(TileCoord a, TileCoord b)
    {
        // Como passo diagonal custa 2× o ortogonal no Tibia (igual a 2 passos ortogonais),
        // Manhattan × 8 (respeitando estradas com fator 0.8) é 100% admissível e favorece caminhos limpos!
        var dx = Math.Abs(a.X - b.X);
        var dy = Math.Abs(a.Y - b.Y);
        return ((dx + dy) * 8) + Math.Max(dx, dy);
    }

    private bool TryStepAwayFrom(LiveActorState actor, TileCoord threatPos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return false;

        var awayX = body.Position.X + Math.Sign(body.Position.X - threatPos.X);
        var awayY = body.Position.Y + Math.Sign(body.Position.Y - threatPos.Y);
        if (awayX == body.Position.X && awayY == body.Position.Y)
            awayX += 1;

        if (TryStepToward(actor, new TileCoord(awayX, awayY, body.Position.Z), outbox, stopRangeSqm: 0))
            return true;

        // Se encurralado contra parede, tenta passo perpendicular para escapar da quina
        foreach (var escapeDir in new[] { GridDirection.North, GridDirection.East, GridDirection.South, GridDirection.West })
        {
            var (dx, dy) = escapeDir.ToDelta();
            var cand = new TileCoord(body.Position.X + dx, body.Position.Y + dy, body.Position.Z);
            if (cand.ChebyshevDistance2D(threatPos) >= body.Position.ChebyshevDistance2D(threatPos) &&
                HandleMoveIntent(actor, escapeDir, outbox))
            {
                return true;
            }
        }

        return false;
    }

    public void RecalculateEquipmentBonuses(LiveActorState actor, ImmutableWorldContent content)
    {
        var newAtk = 0;
        var newDef = 0;
        var newHp = 0;
        var newAgi = 0;

        actor.ActiveEquippedItemSkillIds.Clear();
        foreach (var stack in actor.CarriedItems)
        {
            if (!stack.EquippedSlot.HasValue || !content.Items.TryGetValue(stack.TemplateId, out var tmpl))
                continue;

            newAtk += tmpl.BonusAttack;
            newDef += tmpl.BonusDefense;
            newHp += tmpl.BonusMaxHp;
            newAgi += tmpl.BonusAgility;

            // Todas as skills exclusivas de item sorteadas nesta instância ficam ativas sem limite simultâneo enquanto equipada!
            if (stack.RolledSkillIds is not null)
            {
                foreach (var sid in stack.RolledSkillIds)
                {
                    if (content.Skills.TryGetValue(sid, out var sk) && sk.Scope == SkillScope.Item)
                        actor.ActiveEquippedItemSkillIds.Add(sid);
                }
            }
        }

        // Sinergias determinísticas por Grau de Item equipado (Grau 4 até Grau Especial)
        var synergy = EconomyPvpAndWorldRules.ComputeEquippedItemGradeSynergies(
            actor.CarriedItems, content.Items, content.ItemSkillRules);
        actor.ItemSynergyAttackMultiplier = 1.0 + synergy.AttackMultiplierBonus;
        actor.ItemSynergyDefenseMultiplier = 1.0 + synergy.DefenseMultiplierBonus;
        actor.ItemSynergySkillPotencyMultiplier = 1.0 + synergy.SkillPotencyBonus;
        actor.ItemSynergyCooldownReductionRatio = synergy.CooldownReductionRatio;
        actor.ActiveItemSynergyGrades.Clear();
        actor.ActiveItemSynergyGrades.AddRange(synergy.ActiveSynergyGrades);

        var synergyAtkFlat = synergy.AttackMultiplierBonus > 0 ? (int)Math.Round(newAtk * synergy.AttackMultiplierBonus) : 0;
        var synergyDefFlat = synergy.DefenseMultiplierBonus > 0 ? (int)Math.Round(newDef * synergy.DefenseMultiplierBonus) : 0;
        newAtk += synergyAtkFlat;
        newDef += synergyDefFlat;

        actor.BaseAttackPower = Math.Max(1, actor.BaseAttackPower + (newAtk - actor.EquippedBonusAttack));
        actor.BaseDefense = Math.Max(0, actor.BaseDefense + (newDef - actor.EquippedBonusDefense));
        actor.BaseMagicDefense = Math.Max(0, actor.BaseMagicDefense + (newDef - actor.EquippedBonusDefense));
        actor.MaxHp = Math.Max(50, actor.MaxHp + (newHp - actor.EquippedBonusMaxHp));
        actor.Hp = Math.Min(actor.Hp, actor.MaxHp);
        actor.Agility = Math.Max(0, actor.Agility + (newAgi - actor.EquippedBonusAgility));

        actor.EquippedBonusAttack = newAtk;
        actor.EquippedBonusDefense = newDef;
        actor.EquippedBonusMaxHp = newHp;
        actor.EquippedBonusAgility = newAgi;
    }

    public void SendInventorySync(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(actor))
            return;

        var content = _contentStore.Current;
        var curWeight = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(actor.CarriedItems, content.Items);
        var maxCap = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(actor.Level, actor.Might, content.CombatRules);
        var entries = actor.CarriedItems
            .Select(i => new InventoryItemWireEntry(i.InstanceId, i.TemplateId, i.Quantity, i.EquippedSlot.HasValue ? (byte)i.EquippedSlot.Value : null, i.RolledSkillIds))
            .ToList();

        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new InventorySyncPacket(actor.Gold, curWeight, maxCap, actor.Stance, actor.Chase, actor.PartyId, entries)));
    }

    private void HandleEquipItemIntent(
        LiveActorState actor,
        EquipItemIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var idx = actor.CarriedItems.FindIndex(i => i.InstanceId == req.InstanceId);
        if (idx < 0)
            return;

        var stack = actor.CarriedItems[idx];
        if (!content.Items.TryGetValue(stack.TemplateId, out var tmpl))
            return;

        if (!req.Equip)
        {
            actor.CarriedItems[idx] = stack with { EquippedSlot = null };
        }
        else
        {
            if (tmpl.Slot == EquipmentSlotKind.Consumable || actor.Level < tmpl.RequiredLevel)
                return;

            var targetSlot = tmpl.Slot;
            if (tmpl.Slot is EquipmentSlotKind.Ring1 or EquipmentSlotKind.Ring2 &&
                req.TargetSlot is EquipmentSlotKind.Ring1 or EquipmentSlotKind.Ring2)
            {
                targetSlot = req.TargetSlot.Value;
            }

            for (var i = 0; i < actor.CarriedItems.Count; i++)
            {
                if (i == idx || !actor.CarriedItems[i].EquippedSlot.HasValue)
                    continue;

                var otherSlot = actor.CarriedItems[i].EquippedSlot!.Value;
                var conflict = otherSlot == targetSlot
                    || (tmpl.IsTwoHanded && otherSlot == EquipmentSlotKind.OffHand)
                    || (targetSlot == EquipmentSlotKind.OffHand && otherSlot == EquipmentSlotKind.MainHand &&
                        content.Items.TryGetValue(actor.CarriedItems[i].TemplateId, out var mh) && mh.IsTwoHanded);

                if (conflict)
                    actor.CarriedItems[i] = actor.CarriedItems[i] with { EquippedSlot = null };
            }

            actor.CarriedItems[idx] = stack with { EquippedSlot = targetSlot };
        }

        RecalculateEquipmentBonuses(actor, content);
        SendInventorySync(actor, outbox);
        EmitCharacterAttributesSync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private void HandleUseItemIntent(
        LiveActorState actor,
        UseItemIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < actor.NextItemUseAllowedTick || actor.IsUnderSovereignWill || IsActorKneelingBySubmission(actor) || IsActorFrozenByArchonTimeStop(actor))
            return;

        var idx = actor.CarriedItems.FindIndex(i => i.Quantity > 0 && i.InstanceId == req.InstanceOrTemplateId);
        if (idx < 0)
            idx = actor.CarriedItems.FindIndex(i => i.Quantity > 0 && !i.EquippedSlot.HasValue && i.TemplateId == req.InstanceOrTemplateId);
        if (idx < 0)
        {
            if (IsHumanPlayer(actor) && CurrentTick >= actor.LastAutoPotionEmptyNoticeTick)
            {
                actor.LastAutoPotionEmptyNoticeTick = CurrentTick + 40;
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Voce nao possui este item na mochila.")));
            }
            return;
        }

        var stack = actor.CarriedItems[idx];
        if (!content.Items.TryGetValue(stack.TemplateId, out var tmpl))
            return;

        if (actor.Level < tmpl.RequiredLevel)
            return;

        var hasPotionEffect = tmpl.RestoreHpAmount > 0 || tmpl.RestoreResourceAmount > 0;
        var hasRuneSkill = !string.IsNullOrWhiteSpace(tmpl.GrantedSkillId) && content.Skills.ContainsKey(tmpl.GrantedSkillId);
        if (!hasPotionEffect && !hasRuneSkill)
            return;

        // Poções puras podem ser bebidas mesmo sob controle de movimento (stun/root); apenas runas ofensivas/táticas ficam bloqueadas
        if (hasRuneSkill && CurrentTick < actor.MovementLockedUntilTick)
            return;

        var casterBody = _grid.GetEntity(actor.EntityId);
        if (casterBody is null)
            return;

        var targetId = req.TargetEntityId != 0 ? req.TargetEntityId : actor.LockedTargetEntityId;
        LiveActorState? resolvedActorTarget = actor;

        if (tmpl.UsageTarget == ItemUsageTargetKind.TargetActor)
        {
            // Runas/poções de cura pura sem skill ofensiva nunca devem curar um monstro travado como alvo: priorizam o próprio jogador!
            var isPureHealConsumable = !hasRuneSkill && hasPotionEffect;
            var candidateTarget = targetId != 0 ? _actors.GetValueOrDefault(targetId) : null;
            if (isPureHealConsumable && (candidateTarget is null || candidateTarget.IsMonster))
                resolvedActorTarget = actor;
            else
                resolvedActorTarget = candidateTarget ?? (hasPotionEffect ? actor : null);

            if (resolvedActorTarget is null || resolvedActorTarget.Hp <= 0)
                return;
            var tb = _grid.GetEntity(resolvedActorTarget.EntityId);
            var maxRange = Math.Max(1, tmpl.RuneRangeSqm);
            if (tb is null || !casterBody.Position.IsSameFloor(tb.Position) || casterBody.Position.ChebyshevDistance2D(tb.Position) > maxRange)
                return;
            if (!HasEffectiveLineOfSight(actor.EntityId, casterBody.Position, tb.Position))
                return;
        }
        else if (tmpl.UsageTarget == ItemUsageTargetKind.TargetTile)
        {
            var aimTile = req.TargetTile ?? (_grid.GetEntity(targetId)?.Position ?? casterBody.Position);
            var maxRange = Math.Max(1, tmpl.RuneRangeSqm);
            if (!casterBody.Position.IsSameFloor(aimTile) || casterBody.Position.ChebyshevDistance2D(aimTile) > maxRange)
                return;
            if (!HasEffectiveLineOfSight(actor.EntityId, casterBody.Position, aimTile))
                return;
        }

        if (hasRuneSkill)
        {
            var runeSkill = content.Skills[tmpl.GrantedSkillId!];
            var aimTile = req.TargetTile ?? (resolvedActorTarget is not null ? _grid.GetEntity(resolvedActorTarget.EntityId)?.Position : null) ?? casterBody.Position;
            var aimFacing = GridDirectionExtensions.FromVector(aimTile.X - casterBody.Position.X, aimTile.Y - casterBody.Position.Y, casterBody.Facing);
            var aimActorId = resolvedActorTarget?.EntityId ?? targetId;

            if (!TryExecuteRuneSpatialSkill(actor, casterBody, runeSkill, aimFacing, aimActorId, aimTile, Math.Max(1, tmpl.RuneRangeSqm), content, outbox))
                return;
        }

        if (hasPotionEffect)
        {
            var recipient = resolvedActorTarget ?? actor;
            var rPos = _grid.GetEntity(recipient.EntityId)?.Position ?? casterBody.Position;

            // Frascos/poções consumíveis sempre funcionam (Votos Vinculativos restringem técnicas mágicas de autocura, nunca poções físicas!)
            if (tmpl.RestoreHpAmount > 0)
            {
                recipient.Hp = Math.Min(recipient.MaxHp, recipient.Hp + tmpl.RestoreHpAmount);
                BroadcastToAoiPlayers(
                    rPos,
                    new CombatHitEventPacket(actor.EntityId, recipient.EntityId, rPos, tmpl.RestoreHpAmount, IsHeal: true, IsCritical: false, (byte)DamageElement.Radiant, recipient.Hp, recipient.MaxHp),
                    outbox);
            }

            if (tmpl.RestoreResourceAmount > 0)
            {
                recipient.PrimaryResource = Math.Min(recipient.MaxPrimaryResource, recipient.PrimaryResource + tmpl.RestoreResourceAmount);
            }

            var potionVfx = new SkillVisualSpec(
                ProceduralVfxArchetype.AuraPulse,
                tmpl.RestoreResourceAmount > 0 ? "#40C4FF" : "#69F0AE",
                "#004D40",
                "#FFFFFF",
                28741,
                5,
                0.95f);
            BroadcastToAoiPlayers(rPos, new TileEffectVfxPacket(tmpl.Id, potionVfx, 8, [rPos]), outbox);

            if (IsHumanPlayer(recipient))
            {
                outbox.Add(new OutboundEnvelope(
                    recipient.EntityId,
                    new VitalsAndCooldownDeltaPacket(recipient.EntityId, recipient.Hp, recipient.MaxHp, recipient.PrimaryResource, recipient.MaxPrimaryResource, "healing", SimClock.MsToTicks(content.CombatRules.ItemUseCooldownMs), null, 0)));
            }
        }

        // Consome 1 carga/unidade do item
        if (stack.Quantity > 1)
            actor.CarriedItems[idx] = stack with { Quantity = stack.Quantity - 1 };
        else
            actor.CarriedItems.RemoveAt(idx);

        actor.NextItemUseAllowedTick = CurrentTick + SimClock.MsToTicks(content.CombatRules.ItemUseCooldownMs);
        SendInventorySync(actor, outbox);
    }

    private bool TryExecuteRuneSpatialSkill(
        LiveActorState actor,
        SpatialEntityBody body,
        SpatialSkillDefinition skill,
        GridDirection facing,
        ulong targetEntityId,
        TileCoord aimTile,
        int maxRangeSqm,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var isOffensive = IsSkillConsideredOffensive(skill);

        if (isOffensive && (_grid.IsProtectionZone(body.Position) || _grid.IsProtectionZone(aimTile)))
            return false;

        body.Facing = facing.ToCardinalFacing(body.Facing);
        List<TileCoord> affectedTiles = [];
        List<LiveActorState> hitTargets = [];

        if (skill.TileMaskId is not null && content.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
        {
            var origin = skill.Targeting is SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CenteredMask
                ? body.Position
                : aimTile;
            affectedTiles.AddRange(TileMaskGeometry.ProjectMask(mask, origin, body.Facing, _grid, skill.RequiresLineOfSight));
            CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
        }
        else if (targetEntityId != 0 && _actors.TryGetValue(targetEntityId, out var tActor) && tActor.Hp > 0 &&
                 _grid.GetEntity(tActor.EntityId) is { } tb && tb.Position.IsSameFloor(body.Position) &&
                 body.Position.ChebyshevDistance2D(tb.Position) <= maxRangeSqm)
        {
            if (isOffensive && (_grid.IsProtectionZone(tb.Position) || !CanActorOffensivelyTarget(actor, tActor)))
                return false;
            affectedTiles.Add(tb.Position);
            hitTargets.Add(tActor);
            if (body.Position.ChebyshevDistance2D(tb.Position) > 1)
                BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, tb.Position, 4, skill.Visual), outbox);
        }
        else
        {
            affectedTiles.Add(aimTile);
            CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
            if (body.Position.ChebyshevDistance2D(aimTile) > 1)
                BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, aimTile, 4, skill.Visual), outbox);
        }

        if (isOffensive)
        {
            foreach (var hVictim in hitTargets.Where(v => v.EntityId != actor.EntityId).ToList())
            {
                if (!RegisterPvpHostileAction(actor, hVictim, outbox))
                    hitTargets.Remove(hVictim);
            }
        }

        if (skill.ImpactDelayMs > 0)
        {
            var delayTicks = SimClock.MsToTicks(skill.ImpactDelayMs);
            var warnVisual = new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, skill.Visual.PrimaryColorHex, skill.Visual.SecondaryColorHex, "#FFD54F", skill.Visual.Seed ^ 0x55AA, 6, 1.05f);
            BroadcastToAoiPlayers(body.Position, new TileEffectVfxPacket($"{skill.Id}:warning", warnVisual, delayTicks, affectedTiles), outbox);
            _delayedSkillImpacts.Add(new PendingDelayedSkillImpact(actor.EntityId, skill, isOffensive, affectedTiles, CurrentTick + delayTicks));
            return true;
        }

        BroadcastToAoiPlayers(body.Position, new TileEffectVfxPacket(skill.Id, skill.Visual, 10, affectedTiles), outbox);
        ExecuteSkillOperations(actor, body, skill, content, affectedTiles, hitTargets, outbox);
        var runeCastIntent = new UseSkillIntentPacket(skill.Id, facing, targetEntityId, aimTile);
        var runePrimaryTarget = targetEntityId != 0 ? _actors.GetValueOrDefault(targetEntityId) : null;
        ExecuteComposablePiecesForCast(actor, body, skill, runeCastIntent, runePrimaryTarget, affectedTiles, hitTargets, content, outbox);

        var isHealCast = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectHeal);
        NotifyTargetActionPerformed(actor, isHealCast ? WatchedTargetActionKind.CastHeal : WatchedTargetActionKind.UseSkill, content, outbox);
        return true;
    }

    private void HandlePartyActionIntent(
        LiveActorState actor,
        PartyActionIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        switch (req.Action)
        {
            case PartyActionKind.Invite:
            {
                var invitee = _actors.Values.FirstOrDefault(a =>
                    IsHumanPlayer(a) &&
                    a.EntityId != actor.EntityId &&
                    string.Equals(a.Name, req.TargetCharacterName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (invitee is null)
                    return;

                actor.PartyId ??= $"party_{AllocateEntityId()}";
                invitee.PendingPartyInvites.Add(actor.PartyId);
                SendInventorySync(actor, outbox);
                outbox.Add(new OutboundEnvelope(invitee.EntityId, new SystemLogMessagePacket(2, $"Convite de Party recebido de {actor.Name}.")));
                break;
            }

            case PartyActionKind.Accept:
            {
                string? chosenParty = null;
                if (!string.IsNullOrWhiteSpace(req.TargetCharacterName))
                {
                    var inviter = _actors.Values.FirstOrDefault(a =>
                        IsHumanPlayer(a) &&
                        !string.IsNullOrEmpty(a.PartyId) &&
                        string.Equals(a.Name, req.TargetCharacterName.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (inviter?.PartyId is not null && actor.PendingPartyInvites.Contains(inviter.PartyId))
                        chosenParty = inviter.PartyId;
                }
                chosenParty ??= actor.PendingPartyInvites.FirstOrDefault();
                if (chosenParty is null)
                    return;

                actor.PartyId = chosenParty;
                actor.PendingPartyInvites.Remove(chosenParty);
                foreach (var member in _actors.Values.Where(a => IsHumanPlayer(a) && a.PartyId == chosenParty))
                {
                    SendInventorySync(member, outbox);
                    outbox.Add(new OutboundEnvelope(member.EntityId, new SystemLogMessagePacket(2, $"{actor.Name} entrou na Party (XP compartilhada ativa).")));
                }
                break;
            }

            case PartyActionKind.Leave:
            {
                var oldParty = actor.PartyId;
                if (string.IsNullOrEmpty(oldParty))
                    return;
                actor.PartyId = null;
                SendInventorySync(actor, outbox);
                foreach (var member in _actors.Values.Where(a => IsHumanPlayer(a) && a.PartyId == oldParty))
                    outbox.Add(new OutboundEnvelope(member.EntityId, new SystemLogMessagePacket(2, $"{actor.Name} saiu da Party.")));
                break;
            }
        }
    }

    private void CheckGroundTrapsTriggeredOnStep(LiveActorState stepper, TileCoord steppedCoord, List<OutboundEnvelope> outbox)
    {
        if (_groundTraps.Count == 0 || _grid.IsProtectionZone(steppedCoord))
            return;

        for (var i = _groundTraps.Count - 1; i >= 0; i--)
        {
            var trap = _groundTraps[i];
            if (trap.Coord != steppedCoord || trap.OwnerEntityId == stepper.EntityId)
                continue;

            // Fogo amigo bloqueado entre monstros ou dono/invocação
            if (trap.OwnerIsMonster && stepper.IsMonster)
                continue;
            if (stepper.IsSummon && stepper.OwnerEntityId == trap.OwnerEntityId)
                continue;
            if (!trap.OwnerIsMonster && IsHumanPlayer(stepper))
            {
                var trapOwner = _actors.GetValueOrDefault(trap.OwnerEntityId);
                if (!IsPvpEnabled || (trapOwner is not null && !CanExecutePvpHostility(trapOwner, stepper)))
                    continue;
            }

            _groundTraps.RemoveAt(i);
            BroadcastToAoiPlayers(steppedCoord, new TileEffectVfxPacket("ground_trap", trap.Visual, 8, [steppedCoord]), outbox);

            if (trap.RootTicks > 0 && CurrentTick >= stepper.CcDiminishingImmunityUntilTick)
            {
                var trapOwner = _actors.GetValueOrDefault(trap.OwnerEntityId);
                var effRoot = ComputeDebuffTicks(trapOwner, stepper, trap.RootTicks);
                stepper.MovementLockedUntilTick = Math.Max(stepper.MovementLockedUntilTick, CurrentTick + effRoot);
                stepper.CcDiminishingImmunityUntilTick = CurrentTick + (ulong)(effRoot * 2);
            }

            var owner = _actors.GetValueOrDefault(trap.OwnerEntityId) ?? stepper;
            ApplyDamage(owner, stepper, trap.Damage, trap.Element, outbox, allowParry: false);
        }
    }

    private void HandleUseSkillIntent(
        LiveActorState actor,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox,
        bool bypassCastChannel = false)
    {
        if (!content.Skills.TryGetValue(cast.SkillId, out var skill))
            return;

        // Skills do Arconte da Origem: 0 custo, 0 cooldown, 0 canalização, instantâneas,
        // jamais podem ser silenciadas, bloqueadas, anuladas ou roubadas e não quebram Véu do Inexistente!
        if (CanArchonSkillIgnoreRestrictions(skill))
        {
            if (IsHumanPlayer(actor) && !IsSkillAllowedForHumanCast(actor, skill))
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Voce precisa desbloquear esta skill na Arvore de Skills [K].")));
                return;
            }
            var archonBody = _grid.GetEntity(actor.EntityId);
            if (archonBody is null)
                return;
            var archonTargetId = cast.TargetEntityId != 0 ? cast.TargetEntityId : actor.LockedTargetEntityId;
            var archonPrimary = archonTargetId != 0 ? _actors.GetValueOrDefault(archonTargetId) : null;
            if (skill.Choreography?.Steps is { Count: > 0 } archonSteps)
            {
                foreach (var st in archonSteps)
                    TryExecuteArchonSkillStep(actor, archonBody, skill, cast, archonPrimary, st, content, outbox);
            }
            BroadcastActorAuraAndChannelState(actor, archonBody.Position, outbox);
            return;
        }

        if (actor.IsIsolatedInPocketOrCapsule || IsActorFrozenByTimeStop(actor) || IsActorKneelingBySubmission(actor) || actor.HasAbsoluteSentence(CurrentTick))
            return;

        var isSelfCleanseSkill = skill.Choreography?.Steps?.Any(s => s.CleanseDebuffs) == true;
        if (CurrentTick < actor.MovementLockedUntilTick && !isSelfCleanseSkill)
            return;

        // Zetsu Forçado (Corrente Prisão do Kurapika): impede conjuração de qualquer habilidade!
        if (CurrentTick < actor.ZetsuSilencedUntilTick && !isSelfCleanseSkill)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Zetsu Forcado (Corrente Prisao): impossivel conjurar habilidades!")));
            return;
        }

        // Sentença da Corrente de Julgamento (Kurapika): tentar conjurar qualquer skill viola a regra e executa imediatamente!
        if (actor.ActiveJudgmentSentence is { } activeSentence && CurrentTick < activeSentence.ExpiresAtTick)
        {
            TriggerJudgmentChainExecution(actor, "tentou usar habilidade", outbox);
            if (actor.Hp <= 0)
                return;
        }

        // Skills "ativas passivas" (Ligar/Desligar): se já estiver LIGADA, clicar novamente DESLIGA imediatamente (mesmo em PZ ou sob GCD)!
        if (TryDeactivateSustainedToggleIfActive(actor, skill, content, outbox))
            return;

        // Skills internas de monstros só podem ser conjuradas por humanos se estiverem copiadas no Grimório (Yuta)
        if (skill.Scope == SkillScope.Monster && IsHumanPlayer(actor) && !actor.CopiedSkillVault.Contains(skill.Id))
            return;

        // Kill-Switch operacional sem deploy: bloqueia imediatamente qualquer skill desativada em runtime!
        if (SkillKillSwitch.IsSkillDisabled(skill.Id))
        {
            if (IsHumanPlayer(actor))
            {
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new SystemLogMessagePacket(2, content.Glossary.Resolve("system.skill_disabled_live"))));
            }
            return;
        }

        // Skills de ativação passiva disparam automaticamente por gatilhos no servidor (não são conjuradas manualmente).
        if (skill.IsPassiveActivation && IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(0, "Skill passiva: ativa automaticamente quando a condicao ocorre em combate.")));
            return;
        }

        // Skills exclusivas de item só funcionam enquanto o item correspondente estiver equipado (ou se copiadas no Grimório).
        if (skill.Scope == SkillScope.Item && IsHumanPlayer(actor) &&
            !actor.ActiveEquippedItemSkillIds.Contains(skill.Id) &&
            !actor.CopiedSkillVault.Contains(skill.Id))
            return;

        // Skills de árvore exigem o nó correspondente alocado (ou override/empréstimo temporário ativo) quando o personagem possui árvore montada.
        if (skill.Scope == SkillScope.Tree && IsHumanPlayer(actor) && !IsSkillAllowedForHumanCast(actor, skill))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new SystemLogMessagePacket(1, "Voce precisa desbloquear esta skill na Arvore de Skills [K].")));
            return;
        }

        // Expansão de Domínio exige Evolução III e não pode ser conjurada sob Queima de Individualidade ou Exaustão.
        if (skill.Targeting == SpatialTargetingMode.SpatialDomain && !CanCastSpatialDomain(actor, content))
            return;

        // Durante Queima de Individualidade pós-Domínio, skills de árvore (técnica inata) ficam temporariamente bloqueadas.
        if (skill.Scope == SkillScope.Tree && IsHumanPlayer(actor) && actor.IsIndividualityBurnedOut(CurrentTick))
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        var isOffensive = IsSkillConsideredOffensive(skill);

        // S01 Trecho Apagado: o usuário se reposiciona intangível sem poder causar ataques diretos até a retomada!
        if (isOffensive && CurrentTick < actor.SkippedTimeActiveUntilTick)
            return;

        // S03 Furtividade quebra imediatamente ao desferir ação ofensiva, revelando o atacante no AOI!
        if (isOffensive && CurrentTick < actor.TrueStealthUntilTick)
        {
            actor.TrueStealthUntilTick = 0;
            BroadcastSpawnToNearbyPlayers(actor, body.Position, outbox);
        }

        if (isOffensive && _grid.IsProtectionZone(body.Position))
            return;

        if (IsSkillCastBlockedByNullificationOrLoadout(actor, body.Position, skill))
            return;

        if (CurrentTick < actor.GlobalCooldownUntilTick)
            return;

        if (actor.PrimaryResource < skill.ResourceCost)
            return;

        var hpSacrifice = skill.HpPercentCost > 0 ? Math.Max(1, (int)Math.Round(actor.MaxHp * skill.HpPercentCost)) : 0;
        if (hpSacrifice > 0 && actor.Hp <= hpSacrifice)
            return;

        if (actor.ExhaustUntilTick.TryGetValue(skill.ExhaustGroupId, out var exUntil) && CurrentTick < exUntil)
            return;

        if (actor.SkillCooldownUntilTick.TryGetValue(skill.Id, out var skUntil) && CurrentTick < skUntil)
            return;

        var targetEntityId = cast.TargetEntityId != 0 ? cast.TargetEntityId : actor.LockedTargetEntityId;
        var primaryTarget = targetEntityId != 0 ? _actors.GetValueOrDefault(targetEntityId) : null;
        if (primaryTarget is not null &&
            _grid.GetEntity(primaryTarget.EntityId) is { } primaryTargetBody &&
            !body.Position.IsSameFloor(primaryTargetBody.Position))
        {
            primaryTarget = null;
        }

        if (!EvaluateActivationConditions(actor, body.Position, primaryTarget, skill.Conditions, skill.BindingVow?.Id))
            return;

        if (!EvaluateComposableTriggerGates(actor, body, primaryTarget, skill, content))
            return;

        // Canalização real (castTimeMs > 0) para skills com coreografia de anime antes de disparar o efeito!
        if (!bypassCastChannel && TryBeginAnimeCastChannel(actor, body, skill, cast, content, outbox))
            return;

        // Ativação de skill "ativa passiva" (Ligar/Desligar) com manutenção contínua e/ou reserva de HP/Mana Máximos
        if (skill.IsSustainedToggle && TryActivateSustainedToggle(actor, body, skill, content, outbox))
            return;

        body.Facing = cast.Facing.ToCardinalFacing(body.Facing);
        if (primaryTarget is not null && primaryTarget.EntityId != actor.EntityId &&
            _grid.GetEntity(primaryTarget.EntityId) is { } aimTargetBody &&
            aimTargetBody.Position.IsSameFloor(body.Position))
        {
            body.Facing = GridDirectionExtensions.FromVector(
                aimTargetBody.Position.X - body.Position.X,
                aimTargetBody.Position.Y - body.Position.Y,
                body.Facing);
        }

        List<TileCoord> affectedTiles = [];
        List<LiveActorState> hitTargets = [];

        var effectiveRangeSqm = skill.RangeSqm + actor.DynamicReachBonusSqm + actor.NextCastRangeBonusSqm;

        switch (skill.Targeting)
        {
            case SpatialTargetingMode.Self:
                affectedTiles.Add(body.Position);
                hitTargets.Add(actor);
                break;

            case SpatialTargetingMode.TargetLock:
            {
                if (primaryTarget is null || primaryTarget.Hp <= 0)
                    return;
                if (isOffensive && !CanActorOffensivelyTarget(actor, primaryTarget))
                    return;
                var tBody = _grid.GetEntity(primaryTarget.EntityId);
                if (tBody is null || !body.Position.IsSameFloor(tBody.Position) || body.Position.ChebyshevDistance2D(tBody.Position) > effectiveRangeSqm)
                    return;
                if (isOffensive && _grid.IsProtectionZone(tBody.Position))
                    return;
                if (skill.RequiresLineOfSight && !HasEffectiveLineOfSight(actor.EntityId, body.Position, tBody.Position))
                    return;

                body.Facing = GridDirectionExtensions.FromVector(tBody.Position.X - body.Position.X, tBody.Position.Y - body.Position.Y, body.Facing);
                affectedTiles.Add(tBody.Position);
                hitTargets.Add(primaryTarget);

                if (body.Position.ChebyshevDistance2D(tBody.Position) > 1)
                    BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, tBody.Position, 4, skill.Visual), outbox);
                break;
            }

            case SpatialTargetingMode.LinearProjectile:
            {
                var (dx, dy) = body.Facing.ToDelta();
                if (primaryTarget is not null && _grid.GetEntity(primaryTarget.EntityId) is { } tb &&
                    tb.Position.IsSameFloor(body.Position) && body.Position.ChebyshevDistance2D(tb.Position) <= skill.RangeSqm &&
                    (!skill.RequiresLineOfSight || HasEffectiveLineOfSight(actor.EntityId, body.Position, tb.Position)))
                {
                    body.Facing = GridDirectionExtensions.FromVector(tb.Position.X - body.Position.X, tb.Position.Y - body.Position.Y, body.Facing);
                    affectedTiles.Add(tb.Position);
                    if ((!isOffensive || !_grid.IsProtectionZone(tb.Position)) && (!isOffensive || CanActorOffensivelyTarget(actor, primaryTarget)))
                        hitTargets.Add(primaryTarget);
                    BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, tb.Position, 4, skill.Visual), outbox);
                }
                else
                {
                    var endTile = body.Position;
                    var curRay = body.Position;
                    for (var step = 1; step <= Math.Max(1, effectiveRangeSqm); step++)
                    {
                        var probe = new TileCoord(curRay.X + dx, curRay.Y + dy, curRay.Z);
                        if (_grid.BlocksProjectiles(probe))
                            break;

                        // S02: Projétil linear entrando em um Portal emerge do Portal parceiro preservando o vetor!
                        var hitPortal = _portalPairs.FirstOrDefault(p =>
                            CurrentTick < p.ExpiresAtTick && p.RelayProjectiles && (p.TileA == probe || p.TileB == probe));
                        if (hitPortal is not null)
                        {
                            var exitTile = hitPortal.TileA == probe ? hitPortal.TileB : hitPortal.TileA;
                            BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(curRay, probe, 2, skill.Visual), outbox);
                            curRay = exitTile;
                            endTile = exitTile;
                            continue;
                        }

                        curRay = probe;
                        endTile = probe;
                        if (_grid.GetOccupyingEntityId(probe) is { } occId && occId != actor.EntityId && _actors.TryGetValue(occId, out var hitActor))
                        {
                            if ((!isOffensive || !_grid.IsProtectionZone(probe)) && (!isOffensive || CanActorOffensivelyTarget(actor, hitActor)))
                                hitTargets.Add(hitActor);
                            break;
                        }
                    }
                    affectedTiles.Add(endTile);
                    BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, endTile, 4, skill.Visual), outbox);
                }
                break;
            }

            case SpatialTargetingMode.DirectionalMask:
            case SpatialTargetingMode.CenteredMask:
            {
                if (skill.TileMaskId is null || !content.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
                    return;
                affectedTiles.AddRange(TileMaskGeometry.ProjectMask(mask, body.Position, body.Facing, _grid, skill.RequiresLineOfSight));
                ExpandAoETilesByAreaBonus(actor, body.Position, affectedTiles, skill.RequiresLineOfSight);
                CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
                break;
            }

            case SpatialTargetingMode.CrosshairTileMask:
            case SpatialTargetingMode.GroundTrap:
            {
                var aim = cast.CrosshairTile ?? (_grid.GetEntity(targetEntityId)?.Position ?? body.Position);
                if (!body.Position.IsSameFloor(aim) || body.Position.ChebyshevDistance2D(aim) > Math.Max(1, skill.RangeSqm))
                    return;
                if (skill.RequiresLineOfSight && !HasEffectiveLineOfSight(actor.EntityId, body.Position, aim))
                    return;

                if (skill.TileMaskId is not null && content.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
                {
                    affectedTiles.AddRange(TileMaskGeometry.ProjectMask(mask, aim, body.Facing, _grid, skill.RequiresLineOfSight));
                    ExpandAoETilesByAreaBonus(actor, body.Position, affectedTiles, skill.RequiresLineOfSight);
                }
                else
                {
                    affectedTiles.Add(aim);
                }

                CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
                break;
            }

            case SpatialTargetingMode.SpatialDomain:
            default:
            {
                var domainOpRadius = skill.Effects
                    .FirstOrDefault(e => e.Op == RealtimeEffectOpKind.ExpandSpatialDomain && e.RadiusSqm > 0)?.RadiusSqm ?? skill.RangeSqm;
                var r = ScaleAreaRadius(actor, Math.Clamp(domainOpRadius, 1, 7), maxRadius: 12);
                affectedTiles.AddRange(ActiveSpatialDomain.GetCircularAreaTiles(body.Position, r));
                CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
                break;
            }
        }

        // Ativa o Voto Vinculativo embutido somente após todas as validações (condições, alcance, LoS e PZ) terem sucesso
        if (skill.BindingVow is not null)
        {
            actor.ActiveBindingVows.Add(skill.BindingVow.Id);
            if (skill.BindingVow.ForbidsSelfHeal)
            {
                actor.ForbidSelfHealFromVow = true;
                actor.ForbidSelfHealFromVowUntilTick = Math.Max(actor.ForbidSelfHealFromVowUntilTick, CurrentTick + 120); // 6s temporário
            }
            if (skill.BindingVow.ExposesPositionOrAura)
                actor.ExposesAuraInPvpFromVow = true;
            if (skill.BindingVow.IncomingDamageMultiplier > actor.IncomingDamageVowMultiplier)
                actor.IncomingDamageVowMultiplier = skill.BindingVow.IncomingDamageMultiplier;
        }

        // Consome custos e ativa exaustão + cooldown
        actor.PrimaryResource -= skill.ResourceCost;
        actor.Hp -= hpSacrifice;

        var isNoCooldownArmyToggle = string.Equals(skill.Id, "acervo_exercito_maldicoes", StringComparison.Ordinal);
        var exhaustDef = content.ExhaustGroups[skill.ExhaustGroupId];
        var exhaustTicks = isNoCooldownArmyToggle ? (ushort)0 : SimClock.MsToTicks(exhaustDef.DefaultCooldownMs);
        var boundSkillUpgrades = CountAllocatedUpgradesForSkill(actor, skill.Id);
        var flatCdrMs = actor.TreeCooldownReductionMs + actor.AttributeCooldownReductionMs + (boundSkillUpgrades * 30);
        var baseCdAfterFlat = Math.Max(100, skill.CooldownMs - flatCdrMs);
        var combinedCdrRatio = Math.Clamp(actor.AttributeCooldownReductionRatio + actor.ItemSynergyCooldownReductionRatio, 0.0, 0.78);
        var effectiveCooldownMs = (int)Math.Max(100, Math.Round(baseCdAfterFlat * (1.0 - combinedCdrRatio)));
        var cooldownTicks = isNoCooldownArmyToggle ? (ushort)0 : SimClock.MsToTicks(effectiveCooldownMs);
        var gcdTicks = isNoCooldownArmyToggle ? (ushort)0 : SimClock.MsToTicks(content.CombatRules.GlobalCooldownMs);

        if (boundSkillUpgrades > 0)
            actor.NextCastPotencyAmplifier = Math.Max(1.0, actor.NextCastPotencyAmplifier) * (1.0 + (boundSkillUpgrades * 0.04));

        // Efeitos passivos de conjuração da árvore (Escudo ao Conjurar / Impulso Tático)
        if (IsHumanPlayer(actor))
        {
            if (actor.TreeEffects.ShieldOnCastAmount > 0)
            {
                var boostedTreeShield = Math.Max(1, (int)Math.Round(actor.TreeEffects.ShieldOnCastAmount * (1.0 + GetEffectiveStatusPotencyBonus(actor))));
                actor.ShieldHp = Math.Max(actor.ShieldHp, boostedTreeShield);
                actor.ShieldUntilTick = Math.Max(actor.ShieldUntilTick, CurrentTick + ComputeBuffTicks(actor, 80));
            }
            if (actor.TreeEffects.HasteOnCastTicks > 0)
            {
                actor.ActiveSpeedEffectMultiplier = Math.Max(actor.ActiveSpeedEffectMultiplier, ApplyBuffPotencyToHaste(actor, 1.25));
                actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + ComputeBuffTicks(actor, (ulong)actor.TreeEffects.HasteOnCastTicks));
            }
        }

        var didSkillReset = false;
        if (!isNoCooldownArmyToggle)
        {
            actor.GlobalCooldownUntilTick = CurrentTick + gcdTicks;
            actor.ExhaustUntilTick[skill.ExhaustGroupId] = CurrentTick + exhaustTicks;

            // Chance de Reset de Skill (amplificada pela Sorte) com balanceamento por CD da skill + trava anti-loop (máx. 2 consecutivos!)
            if (cooldownTicks > 0 && !skill.IsSustainedToggle && !skill.IsPassiveActivation)
            {
                var baseResetChance = GetEffectiveSkillResetChance(actor);
                var cdBalanceFactor = skill.CooldownMs > 30_000 ? 0.40 : (skill.CooldownMs >= 15_000 ? 0.65 : 1.0);
                var dampedResetChance = (actor.ConsecutiveSkillResetCount switch
                {
                    0 => baseResetChance,
                    1 => baseResetChance * 0.50,
                    _ => 0.0
                }) * cdBalanceFactor;
                if (dampedResetChance > 0.0 && _rng.NextDouble01() < dampedResetChance)
                {
                    didSkillReset = true;
                    cooldownTicks = 0;
                    actor.SkillCooldownUntilTick.Remove(skill.Id);
                    actor.ConsecutiveSkillResetCount++;
                }
                else
                {
                    actor.ConsecutiveSkillResetCount = 0;
                    actor.SkillCooldownUntilTick[skill.Id] = CurrentTick + cooldownTicks;
                }
            }
            else
            {
                actor.SkillCooldownUntilTick[skill.Id] = CurrentTick + cooldownTicks;
            }
        }

        if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new VitalsAndCooldownDeltaPacket(
                    actor.EntityId,
                    actor.Hp,
                    actor.MaxHp,
                    actor.PrimaryResource,
                    actor.MaxPrimaryResource,
                    skill.ExhaustGroupId,
                    exhaustTicks,
                    skill.Id,
                    cooldownTicks,
                    gcdTicks)));
            if (didSkillReset)
            {
                var skillName = content.Glossary.Resolve(skill.NameKey);
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"[RESET] {skillName} recarregada instantaneamente!")));
            }
        }

        if (isOffensive)
        {
            foreach (var hVictim in hitTargets.Where(v => v.EntityId != actor.EntityId).ToList())
            {
                if (!RegisterPvpHostileAction(actor, hVictim, outbox))
                    hitTargets.Remove(hVictim);
            }
        }

        if (skill.ImpactDelayMs > 0)
        {
            var delayTicks = SimClock.MsToTicks(skill.ImpactDelayMs);
            var warnVisual = new SkillVisualSpec(
                ProceduralVfxArchetype.RunicSeal,
                skill.Visual.PrimaryColorHex,
                skill.Visual.SecondaryColorHex,
                "#FFD54F",
                skill.Visual.Seed ^ 0x55AA,
                6,
                1.05f);

            BroadcastToAoiPlayers(
                body.Position,
                new TileEffectVfxPacket($"{skill.Id}:warning", warnVisual, delayTicks, affectedTiles),
                outbox);

            var capturedAmp = Math.Max(1.0, actor.NextCastPotencyAmplifier);
            actor.LastCastSkillId = skill.Id;
            RevealTechniqueInPublicProfile(actor, skill.Id);
            Telemetry.RecordSkillUse(skill.Id);
            actor.NextCastPotencyAmplifier = 1.0;
            actor.NextCastRangeBonusSqm = 0;

            _delayedSkillImpacts.Add(new PendingDelayedSkillImpact(
                actor.EntityId,
                skill,
                isOffensive,
                affectedTiles,
                CurrentTick + delayTicks,
                capturedAmp));

            if (actor.Innate is not null)
                AdvancePvpInnateRevelation(actor, body.Position);
            return;
        }

        if (skill.Choreography is null)
        {
            BroadcastToAoiPlayers(
                body.Position,
                new TileEffectVfxPacket(skill.Id, skill.Visual, DurationTicks: 10, AffectedTiles: affectedTiles),
                outbox);
        }

        var capturedChoreoAmp = Math.Max(1.0, actor.NextCastPotencyAmplifier);
        ExecuteSkillOperations(actor, body, skill, content, affectedTiles, hitTargets, outbox);
        ExecuteComposablePiecesForCast(actor, body, skill, cast, primaryTarget, affectedTiles, hitTargets, content, outbox);
        ExecuteAnimeChoreographyOnCast(actor, body, skill, cast, primaryTarget, affectedTiles, hitTargets, isOffensive, capturedChoreoAmp, content, outbox);

        actor.LastCastSkillId = skill.Id;
        RevealTechniqueInPublicProfile(actor, skill.Id);
        Telemetry.RecordSkillUse(skill.Id);
        actor.NextCastPotencyAmplifier = 1.0;
        actor.NextCastRangeBonusSqm = 0;
        if (isOffensive)
        {
            foreach (var survivor in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                survivor.LastSurvivedEnemySkillId = skill.Id;
        }

        var isHealCast = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectHeal);
        NotifyTargetActionPerformed(actor, isHealCast ? WatchedTargetActionKind.CastHeal : WatchedTargetActionKind.UseSkill, content, outbox);

        // Avança revelação PvP da Individualidade para observadores próximos e avalia Ressonância Cooperativa no mapa aberto!
        if (actor.Innate is not null)
        {
            AdvancePvpInnateRevelation(actor, body.Position);
            TriggerCooperativePhenomenonResonance(actor, body.Position, hitTargets, content, outbox);
        }
    }

    public PvpRevealStage GetPvpRevealStageForObserver(ulong targetActorId, ulong observerActorId)
    {
        if (!_actors.TryGetValue(targetActorId, out var target) || target.Innate is null)
            return PvpRevealStage.Hidden;
        if (target.ExposesAuraInPvpFromVow)
            return PvpRevealStage.FullyRevealed;
        return target.PvpRevealByObserver.GetValueOrDefault(observerActorId, PvpRevealStage.Hidden);
    }

    private void AdvancePvpInnateRevelation(LiveActorState caster, TileCoord pos)
    {
        foreach (var obsId in _aoi.QueryViewport(pos, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (obsId == caster.EntityId || !_actors.TryGetValue(obsId, out var obs) || !IsHumanPlayer(obs))
                continue;

            var cur = caster.PvpRevealByObserver.GetValueOrDefault(obsId, PvpRevealStage.Hidden);
            if (cur < PvpRevealStage.FullyRevealed)
                caster.PvpRevealByObserver[obsId] = (PvpRevealStage)((byte)cur + 1);
        }
    }

    private void TriggerCooperativePhenomenonResonance(
        LiveActorState caster,
        TileCoord casterPos,
        IReadOnlyList<LiveActorState> hitTargets,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (caster.Innate is null || hitTargets.Count == 0)
            return;

        var incomingPhenom = caster.Innate.PrimaryPhenomenon;
        foreach (var victim in hitTargets.Where(v => v.EntityId != caster.EntityId && v.Hp > 0))
        {
            var matched = false;
            foreach (var (existingPhenom, seedInfo) in victim.ActivePhenomenonSeeds.ToList())
            {
                if (CurrentTick >= seedInfo.ExpiresAtTick)
                {
                    victim.ActivePhenomenonSeeds.Remove(existingPhenom);
                    continue;
                }

                // Ressonância Cooperativa: disparada apenas quando OUTRO aliado plantou a semente de fenômeno!
                if (seedInfo.PlanterEntityId == caster.EntityId)
                    continue;

                var rule = CharacterCustomizationEngine.LookupResonance(existingPhenom, incomingPhenom, content);
                if (rule is null)
                    continue;

                victim.ActivePhenomenonSeeds.Remove(existingPhenom);
                matched = true;

                var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? casterPos;
                BroadcastToAoiPlayers(vPos, new TileEffectVfxPacket(rule.Id, rule.Visual, 14, [vPos]), outbox);

                var resDamage = Math.Max(10, (int)Math.Round(caster.BaseAttackPower * rule.BonusDamageMultiplier));
                ApplyDamage(caster, victim, resDamage, rule.Element, outbox, allowParry: false);

                if (rule.AllyShieldAmount > 0)
                {
                    caster.ShieldHp = Math.Max(caster.ShieldHp, rule.AllyShieldAmount);
                    caster.ShieldUntilTick = Math.Max(caster.ShieldUntilTick, CurrentTick + 120);
                    if (_actors.TryGetValue(seedInfo.PlanterEntityId, out var allyPlanter) && allyPlanter.Hp > 0)
                    {
                        allyPlanter.ShieldHp = Math.Max(allyPlanter.ShieldHp, rule.AllyShieldAmount);
                        allyPlanter.ShieldUntilTick = Math.Max(allyPlanter.ShieldUntilTick, CurrentTick + 120);
                    }
                }
                break;
            }

            if (!matched && victim.Hp > 0)
            {
                victim.ActivePhenomenonSeeds[incomingPhenom] = (caster.EntityId, CurrentTick + 100); // Janela de 5s (100 ticks)
            }
        }
    }

    private void ExecuteSkillOperations(
        LiveActorState actor,
        SpatialEntityBody casterBody,
        SpatialSkillDefinition skill,
        ImmutableWorldContent content,
        IReadOnlyList<TileCoord> affectedTiles,
        IReadOnlyList<LiveActorState> hitTargets,
        List<OutboundEnvelope> outbox)
    {
        var isAoeSkill = affectedTiles.Count > 1;
        var treeAndAttrDmgMult = 1.0
            + Math.Max(0.0, actor.TreeDamageMultiplierBonus)
            + Math.Max(0.0, actor.AttributeDamageMultiplierBonus)
            + (isAoeSkill ? Math.Max(0.0, actor.TreeEffects.AoeDamageBonus) : 0.0);
        var ampMult = Math.Max(1.0, actor.NextCastPotencyAmplifier) * Math.Max(1.0, actor.ItemSynergySkillPotencyMultiplier) * treeAndAttrDmgMult;
        var procBurnApplied = false;
        var procEnergyLeeched = false;
        foreach (var op in skill.Effects)
        {
            switch (op.Op)
            {
                case RealtimeEffectOpKind.DirectDamage:
                {
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        var perTargetMult = 1.0;
                        if (actor.TreeEffects.ExecuteLowHpDamageBonus > 0 && victim.MaxHp > 0 && (victim.Hp * 100L) <= (victim.MaxHp * 35L))
                            perTargetMult += actor.TreeEffects.ExecuteLowHpDamageBonus;
                        if (actor.TreeEffects.MarkComboDamageBonus > 0 && victim.ActiveMarksUntilTick.Values.Any(u => CurrentTick < u))
                            perTargetMult += actor.TreeEffects.MarkComboDamageBonus;

                        var rawDmg = (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * ampMult * perTargetMult * (0.92 + (_rng.NextDouble01() * 0.16)));
                        var hpBefore = victim.Hp;
                        ApplyDamage(
                            actor,
                            victim,
                            rawDmg,
                            op.Element,
                            outbox,
                            attackLayer: actor.AdaptationUnlockedPenetration ? DamageLayerKind.AstralSoul : DamageLayerKind.Physical);

                        var dealt = Math.Max(0, hpBefore - victim.Hp);
                        // Sifão Vital (Lifesteal) da árvore
                        if (dealt > 0 && actor.TreeEffects.LifestealRatio > 0 && actor.Hp > 0 && !actor.ForbidSelfHealFromVow)
                        {
                            var leechHp = Math.Max(1, (int)Math.Round(dealt * actor.TreeEffects.LifestealRatio));
                            actor.Hp = Math.Min(actor.MaxHp, actor.Hp + leechHp);
                        }
                        // Fluxo Vampiro (Energy Leech) da árvore
                        if (!procEnergyLeeched && dealt > 0 && actor.TreeEffects.EnergyLeechOnHit > 0)
                        {
                            actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + actor.TreeEffects.EnergyLeechOnHit);
                            procEnergyLeeched = true;
                        }
                        // Queimadura Residual (DoT) da árvore (escala com Tempo/Efeito Buff/Debuff do conjurador e Tenacidade do alvo)
                        if (!procBurnApplied && victim.Hp > 0 && actor.TreeEffects.BurnDotDamagePerTick > 0)
                        {
                            var burnDur = ComputeDebuffTicks(actor, victim, 60);
                            var burnDmg = Math.Max(1, (int)Math.Round(actor.TreeEffects.BurnDotDamagePerTick * (1.0 + GetEffectiveStatusPotencyBonus(actor))));
                            victim.ActiveDots.Add(new PeriodicDotInstance(actor.EntityId, burnDmg, DamageElement.Thermal, 20, CurrentTick + 20, CurrentTick + burnDur));
                            procBurnApplied = true;
                        }
                        // Pressão Paralisante (Slow) da árvore (escala com Tempo/Efeito Buff/Debuff do conjurador e Tenacidade do alvo)
                        if (victim.Hp > 0 && actor.TreeEffects.SlowOnHitTicks > 0)
                        {
                            var slowDur = ComputeDebuffTicks(actor, victim, (ulong)actor.TreeEffects.SlowOnHitTicks);
                            victim.ActiveSpeedEffectMultiplier = Math.Min(victim.ActiveSpeedEffectMultiplier, ApplyDebuffPotencyToSlow(actor, 0.72));
                            victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + slowDur);
                        }
                    }
                    break;
                }

                case RealtimeEffectOpKind.PeriodicDamage:
                {
                    var rawDurTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    var intTicks = SimClock.MsToTicks(Math.Max(250, op.TickIntervalMs > 0 ? op.TickIntervalMs : 500));
                    var tickDmg = Math.Max(2, (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * ampMult * 0.45 * (1.0 + GetEffectiveStatusPotencyBonus(actor))));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        var effDur = ComputeDebuffTicks(actor, victim, rawDurTicks);
                        victim.ActiveDots.Add(new PeriodicDotInstance(
                            actor.EntityId,
                            tickDmg,
                            op.Element,
                            intTicks,
                            CurrentTick + intTicks,
                            CurrentTick + effDur));
                    }
                    break;
                }

                case RealtimeEffectOpKind.DirectHeal:
                {
                    var targets = hitTargets.Count > 0 ? hitTargets : [actor];
                    foreach (var ally in targets.Where(a => a.Hp > 0))
                    {
                        var heal = Math.Max(8, (int)Math.Round((20 + (actor.Level * 4)) * op.PotencyMultiplier * ampMult));
                        if (CurrentTick < ally.InvertHealToDamageUntilTick)
                        {
                            ApplyDamage(actor, ally, heal, DamageElement.Umbral, outbox, allowParry: false, attackLayer: DamageLayerKind.AstralSoul);
                            continue;
                        }

                        // Voto Vinculativo que proíbe autocura direta!
                        if (ally.EntityId == actor.EntityId && actor.ForbidSelfHealFromVow)
                            continue;

                        ally.Hp = Math.Min(ally.MaxHp, ally.Hp + heal);
                        var pos = _grid.GetEntity(ally.EntityId)?.Position ?? casterBody.Position;
                        BroadcastToAoiPlayers(
                            pos,
                            new CombatHitEventPacket(actor.EntityId, ally.EntityId, pos, heal, IsHeal: true, IsCritical: false, (byte)op.Element, ally.Hp, ally.MaxHp),
                            outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.ShieldBarrier:
                {
                    var shield = Math.Max(12, (int)Math.Round((25 + (actor.Level * 5)) * op.PotencyMultiplier * (1.0 + GetEffectiveStatusPotencyBonus(actor))));
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(1000, op.DurationMs)));
                    actor.ShieldHp = Math.Max(actor.ShieldHp, shield);
                    actor.ShieldUntilTick = Math.Max(actor.ShieldUntilTick, CurrentTick + durTicks);
                    break;
                }

                case RealtimeEffectOpKind.ResourceDelta:
                {
                    var delta = (int)Math.Round(20 * op.PotencyMultiplier);
                    actor.PrimaryResource = Math.Clamp(actor.PrimaryResource + delta, 0, actor.MaxPrimaryResource);
                    break;
                }

                case RealtimeEffectOpKind.MovementControl:
                {
                    var ccTicks = SimClock.MsToTicks(Math.Max(200, op.DurationMs));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        if (CurrentTick < victim.CcDiminishingImmunityUntilTick)
                            continue;
                        var effCc = ComputeDebuffTicks(actor, victim, ccTicks);
                        victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + effCc);
                        victim.CcDiminishingImmunityUntilTick = CurrentTick + (ulong)(effCc * 2);
                    }
                    break;
                }

                case RealtimeEffectOpKind.Displacement:
                {
                    if (skill.Targeting == SpatialTargetingMode.Self || hitTargets.All(t => t.EntityId == actor.EntityId))
                    {
                        // Dash / Blink do próprio conjurador na direção atual
                        DisplaceEntityAlongVector(actor, casterBody.Facing.ToDelta(), Math.Max(1, Math.Abs(op.DisplacementSqm)), outbox);
                    }
                    else
                    {
                        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        {
                            var vBody = _grid.GetEntity(victim.EntityId);
                            if (vBody is null) continue;

                            // Positivo = empurra (knockback); Negativo = puxa (pull/atração)!
                            var vx = Math.Sign(vBody.Position.X - casterBody.Position.X);
                            var vy = Math.Sign(vBody.Position.Y - casterBody.Position.Y);
                            if (vx == 0 && vy == 0) (vx, vy) = casterBody.Facing.ToDelta();
                            if (op.DisplacementSqm < 0) { vx = -vx; vy = -vy; }

                            DisplaceEntityAlongVector(victim, (vx, vy), Math.Abs(op.DisplacementSqm), outbox);
                        }
                    }
                    break;
                }

                case RealtimeEffectOpKind.ParryWindow:
                {
                    var parryTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(250, op.DurationMs)));
                    actor.ParryUntilTick = CurrentTick + parryTicks;
                    actor.ParryCounterMultiplier = Math.Max(0.5, op.PotencyMultiplier * (1.0 + GetEffectiveStatusPotencyBonus(actor)));
                    break;
                }

                case RealtimeEffectOpKind.ApplyMark when !string.IsNullOrWhiteSpace(op.StatusOrMarkTag):
                {
                    var rawDurTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        victim.ActiveMarksUntilTick[op.StatusOrMarkTag] = CurrentTick + ComputeDebuffTicks(actor, victim, rawDurTicks);
                    break;
                }

                case RealtimeEffectOpKind.ConsumeMark:
                {
                    var tag = op.StatusOrMarkTag ?? string.Empty;
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        var hadMark = !string.IsNullOrEmpty(tag)
                            ? (victim.ActiveMarksUntilTick.TryGetValue(tag, out var u) && CurrentTick < u && victim.ActiveMarksUntilTick.Remove(tag))
                            : victim.ActiveMarksUntilTick.Any(kv => CurrentTick < kv.Value);

                        if (hadMark && string.IsNullOrEmpty(tag))
                            victim.ActiveMarksUntilTick.Clear();

                        var markDetonateBonus = 1.0 + (0.75 * (1.0 + GetEffectiveStatusPotencyBonus(actor)));
                        var mult = hadMark ? op.PotencyMultiplier * markDetonateBonus : op.PotencyMultiplier;
                        var rawDmg = (int)Math.Round(actor.BaseAttackPower * mult);
                        if (hadMark)
                            actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + 15);
                        ApplyDamage(actor, victim, rawDmg, op.Element, outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.SpawnTemporaryWall:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(1000, op.DurationMs));
                    foreach (var tile in affectedTiles)
                    {
                        if (_grid.IsProtectionZone(tile) || _grid.GetOccupyingEntityId(tile).HasValue)
                            continue;
                        if (_temporaryWalls.Any(w => w.Coord == tile))
                            continue;

                        var prev = _grid.GetTerrain(tile);
                        if (prev is TerrainTileKind.StoneWall or TerrainTileKind.MagicWall)
                            continue;

                        _grid.SetTerrain(tile, TerrainTileKind.MagicWall);
                        _temporaryWalls.Add(new TemporaryWallInstance(tile, prev, CurrentTick + durTicks));
                        RefreshViewportForNearbyPlayers(tile, outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.SpawnGroundTrap:
                {
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(2000, op.DurationMs)));
                    var dmg = Math.Max(10, (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier));
                    foreach (var tile in affectedTiles)
                    {
                        if (!_grid.IsWalkableTerrain(tile) || _grid.IsProtectionZone(tile))
                            continue;
                        _groundTraps.Add(new GroundTrapInstance(
                            AllocateEntityId(),
                            actor.EntityId,
                            actor.IsMonster,
                            tile,
                            dmg,
                            op.Element,
                            RootTicks: 16,
                            skill.Visual,
                            CurrentTick + durTicks));
                    }
                    break;
                }

                case RealtimeEffectOpKind.SummonEntity:
                {
                    // Jogadores NÃO possuem limite fixo artificial de entidades ativas; apenas templates de monstros PvE usam MaxSummons do seu JSON!
                    var maxAllowedSummons = actor.IsMonster && actor.MonsterTemplateId is not null &&
                        content.Monsters.TryGetValue(actor.MonsterTemplateId, out var mTmpl) && mTmpl.MaxSummons > 0
                            ? mTmpl.MaxSummons
                            : int.MaxValue;
                    var activeSummons = _actors.Values.Count(a => a.IsSummon && a.OwnerEntityId == actor.EntityId);
                    if (activeSummons >= maxAllowedSummons)
                        break;

                    var summonId = AllocateEntityId();
                    var durTicks = SimClock.MsToTicks(Math.Max(4000, op.DurationMs));
                    var effectiveOwnerId = actor.IsSummon ? actor.OwnerEntityId : actor.EntityId;
                    var summon = new LiveActorState
                    {
                        EntityId = summonId,
                        CharacterId = $"sum_{summonId}",
                        Name = op.StatusOrMarkTag ?? skill.NameKey,
                        IsMonster = actor.IsSummon ? false : actor.IsMonster,
                        IsSummon = true,
                        OwnerEntityId = effectiveOwnerId,
                        SummonExpiresAtTick = CurrentTick + durTicks,
                        OutfitId = 67,
                        Hp = Math.Max(60, (int)(actor.MaxHp * 0.55)),
                        MaxHp = Math.Max(60, (int)(actor.MaxHp * 0.55)),
                        BaseAttackPower = Math.Max(12, (int)(actor.BaseAttackPower * op.PotencyMultiplier * 0.65)),
                        AutoAttackIntervalTicks = 24
                    };
                    var desired = new TileCoord(casterBody.Position.X + 1, casterBody.Position.Y, casterBody.Position.Z);
                    TrySpawnActor(summon, desired, baseStepTicks: 4, outbox);
                    break;
                }

                case RealtimeEffectOpKind.ExpandSpatialDomain:
                {
                    var band = content.GradeBands[skill.Grade];
                    var eval = PowerIndexCalculator.Evaluate(skill, band);
                    var vowBonus = 1.0 + (actor.ActiveBindingVows.Count * 0.15);
                    var refinement = eval.EffectivePowerIndex * vowBonus * (1.0 + (actor.Level * 0.02));
                    var durTicks = ComputeBuffTicks(actor, SimClock.MsToTicks(Math.Max(2000, op.DurationMs)));
                    var pulseTicks = SimClock.MsToTicks(Math.Max(500, op.TickIntervalMs > 0 ? op.TickIntervalMs : 1000));
                    var pulseDmg = Math.Max(10, (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * 0.55));

                    var isOpenBarrier = string.Equals(skill.Id, "santuario_dominio_altar", StringComparison.Ordinal);
                    var baseDomRadius = Math.Clamp(op.RadiusSqm > 0 ? op.RadiusSqm : skill.RangeSqm, 2, 7);
                    var domain = new ActiveSpatialDomain
                    {
                        DomainId = AllocateEntityId(),
                        OwnerEntityId = actor.EntityId,
                        OwnerIsMonster = actor.IsMonster,
                        SkillId = skill.Id,
                        Center = casterBody.Position,
                        RadiusSqm = isOpenBarrier
                            ? ScaleAreaRadius(actor, baseDomRadius, maxRadius: 14, areaBonusScale: 1.25)
                            : ScaleAreaRadius(actor, baseDomRadius, maxRadius: 12),
                        RefinementScore = refinement,
                        PulseDamage = pulseDmg,
                        Element = op.Element,
                        SureHit = op.SureHitInsideDomain,
                        PulseIntervalTicks = pulseTicks,
                        Visual = skill.Visual,
                        IsOpenBarrier = isOpenBarrier,
                        NextPulseTick = CurrentTick + pulseTicks,
                        ExpiresAtTick = CurrentTick + durTicks
                    };

                    var clashOutcome = SpatialDomainRules.ResolveOverlap(domain, _activeDomains);
                    if (clashOutcome != DomainClashOutcome.ExistingDomainShatteredNew && !domain.IsClashing)
                    {
                        // Pulso inicial imediato ao expandir Domínio sem disputa
                        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                            ApplyDamage(actor, victim, pulseDmg, op.Element, outbox, allowParry: !domain.SureHit, isDomainSureHit: domain.SureHit);
                    }
                    break;
                }

                case RealtimeEffectOpKind.SpeedModifier:
                {
                    var rawDurTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    if (op.PotencyMultiplier >= 1.0)
                    {
                        var buffDur = ComputeBuffTicks(actor, rawDurTicks);
                        actor.ActiveSpeedEffectMultiplier = ApplyBuffPotencyToHaste(actor, op.PotencyMultiplier);
                        actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + buffDur);
                    }
                    else
                    {
                        var slowMult = ApplyDebuffPotencyToSlow(actor, op.PotencyMultiplier);
                        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        {
                            var debuffDur = ComputeDebuffTicks(actor, victim, rawDurTicks);
                            victim.ActiveSpeedEffectMultiplier = slowMult;
                            victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + debuffDur);
                        }
                    }
                    break;
                }
            }
        }
    }

    private void DisplaceEntityAlongVector(LiveActorState entity, (int Dx, int Dy) dirVec, int maxSteps, List<OutboundEnvelope> outbox)
    {
        if (dirVec.Dx == 0 && dirVec.Dy == 0)
            return;

        var body = _grid.GetEntity(entity.EntityId);
        if (body is null)
            return;

        var start = body.Position;
        var current = start;

        for (var s = 0; s < Math.Clamp(maxSteps, 1, 8); s++)
        {
            var next = new TileCoord(current.X + dirVec.Dx, current.Y + dirVec.Dy, current.Z);
            if (_grid.IsProtectionZone(next) != _grid.IsProtectionZone(start))
                break;
            if (SpatialDomainRules.BlocksStepAcrossPerimeter(current, next, _activeDomains))
                break;
            if (!_grid.TryTeleportEntity(entity.EntityId, next))
                break;
            current = next;
        }

        if (current != start)
        {
            _aoi.Upsert(entity.EntityId, current);
            BroadcastToAoiPlayers(current, new EntityStepPacket(entity.EntityId, start, current, body.Facing, StepDurationTicks: 2), outbox);
            if (IsHumanPlayer(entity))
            {
                SendViewportIfMovedFar(entity, current, force: false, outbox);
                SyncObserverAoi(entity, outbox);
            }
            CheckGroundTrapsTriggeredOnStep(entity, current, outbox);
        }
    }

    private bool EvaluateActivationConditions(
        LiveActorState actor,
        TileCoord actorPos,
        LiveActorState? target,
        IReadOnlyList<ActivationConditionSpec> conditions,
        string? pendingVowId = null)
    {
        foreach (var cond in conditions)
        {
            var ok = cond.Kind switch
            {
                ActivationConditionKind.None => true,
                ActivationConditionKind.SelfHpBelowPercent =>
                    actor.Hp <= Math.Max(1, (int)Math.Round(actor.MaxHp * cond.ThresholdValue)),
                ActivationConditionKind.TargetHpBelowPercent =>
                    target is not null && target.Hp <= Math.Max(1, (int)Math.Round(target.MaxHp * cond.ThresholdValue)),
                ActivationConditionKind.RequiresActiveMark =>
                    target is not null && (!string.IsNullOrWhiteSpace(cond.RequiredTag)
                        ? (target.ActiveMarksUntilTick.TryGetValue(cond.RequiredTag, out var u) && CurrentTick < u)
                        : target.ActiveMarksUntilTick.Values.Any(v => CurrentTick < v)),
                ActivationConditionKind.RequiresResourceAbovePercent =>
                    actor.PrimaryResource >= (int)Math.Round(actor.MaxPrimaryResource * cond.ThresholdValue),
                ActivationConditionKind.RequiresStationaryCharge =>
                    CurrentTick - actor.LastMovedAtTick >= SimClock.MsToTicks((int)Math.Max(200, cond.ThresholdValue)),
                ActivationConditionKind.RequiresActiveBindingVow =>
                    !string.IsNullOrWhiteSpace(cond.RequiredTag)
                        ? (actor.ActiveBindingVows.Contains(cond.RequiredTag) || string.Equals(pendingVowId, cond.RequiredTag, StringComparison.Ordinal))
                        : (actor.ActiveBindingVows.Count > 0 || !string.IsNullOrEmpty(pendingVowId)),
                ActivationConditionKind.RequiresParrySuccess =>
                    CurrentTick <= actor.ParryRiposteReadyUntilTick,
                ActivationConditionKind.InsideOwnDomain =>
                    _activeDomains.Any(d => d.OwnerEntityId == actor.EntityId && !d.IsClashing && d.Contains(actorPos)),
                _ => true
            };

            if (!ok)
                return false;
        }

        return true;
    }

    private bool HasEffectiveLineOfSight(ulong casterEntityId, TileCoord from, TileCoord to)
    {
        // Dentro do próprio Domínio ativo (sem Domain Clash), o efeito de acerto garantido ignora obstáculos internos!
        if (_activeDomains.Any(d => d.OwnerEntityId == casterEntityId && d.SureHit && !d.IsClashing && d.Contains(from) && d.Contains(to)))
            return true;

        return _grid.HasLineOfSight(from, to);
    }

    private void StepTemporaryConstructsAndDomains(List<OutboundEnvelope> outbox)
    {
        // 1. Paredes temporárias expiradas restauram o piso original
        for (var i = _temporaryWalls.Count - 1; i >= 0; i--)
        {
            var wall = _temporaryWalls[i];
            if (CurrentTick < wall.ExpiresAtTick)
                continue;

            _temporaryWalls.RemoveAt(i);
            _grid.SetTerrain(wall.Coord, wall.OriginalTerrain);
            RefreshViewportForNearbyPlayers(wall.Coord, outbox);
        }

        // 2. Armadilhas expiradas
        _groundTraps.RemoveAll(t => CurrentTick >= t.ExpiresAtTick);

        // 3. Invocações expiradas (devolvendo recursos/reconhecimento de clones antes do despawn)
        List<LiveActorState>? expiredSummons = null;
        for (var si = 0; si < _summonActors.Count; si++)
        {
            var sum = _summonActors[si];
            if (CurrentTick >= sum.SummonExpiresAtTick)
            {
                expiredSummons ??= [];
                expiredSummons.Add(sum);
            }
        }
        if (expiredSummons is not null)
        {
            foreach (var expiredSummon in expiredSummons)
            {
                if (_actors.TryGetValue(expiredSummon.OwnerEntityId, out var expOwner))
                    OnAutonomousEntityDespawning(expiredSummon, expOwner, wasKilledInCombat: false, outbox);
                DespawnActor(expiredSummon.EntityId, outbox);
            }
        }

        // 4. Pulsos e expiração de Domínios Espaciais
        var removedDomain = false;
        for (var i = _activeDomains.Count - 1; i >= 0; i--)
        {
            var dom = _activeDomains[i];
            if (CurrentTick >= dom.ExpiresAtTick || !_actors.ContainsKey(dom.OwnerEntityId))
            {
                if (_actors.TryGetValue(dom.OwnerEntityId, out var expiredOwner))
                    TriggerPostDomainBurnout(expiredOwner, _contentStore.Current, outbox);
                _activeDomains.RemoveAt(i);
                removedDomain = true;
                continue;
            }

            if (CurrentTick < dom.NextPulseTick)
                continue;

            dom.NextPulseTick = CurrentTick + Math.Max((ushort)5, dom.PulseIntervalTicks);

            // Se estiver em Domain Clash equilibrado, os sure-hits se cancelam mutuamente!
            if (dom.IsClashing)
                continue;

            var owner = _actors[dom.OwnerEntityId];
            var perimeterTiles = ActiveSpatialDomain.GetCircularPerimeterTiles(dom.Center, dom.RadiusSqm);
            BroadcastToAoiPlayers(dom.Center, new TileEffectVfxPacket(dom.SkillId, dom.Visual, 8, perimeterTiles), outbox);

            foreach (var id in _aoi.QueryViewport(dom.Center, dom.RadiusSqm, dom.RadiusSqm))
            {
                if (id == dom.OwnerEntityId || !_actors.TryGetValue(id, out var target) || target.Hp <= 0)
                    continue;
                if (dom.OwnerIsMonster && target.IsMonster)
                    continue;
                if (target.IsSummon && target.OwnerEntityId == dom.OwnerEntityId)
                    continue;

                var tBody = _grid.GetEntity(id);
                if (tBody is null || !dom.Contains(tBody.Position) || _grid.IsProtectionZone(tBody.Position))
                    continue;

                ApplyDamage(owner, target, dom.PulseDamage, dom.Element, outbox, allowParry: !dom.SureHit, isDomainSureHit: dom.SureHit);
            }
        }

        if (removedDomain)
            SpatialDomainRules.RefreshClashFlags(_activeDomains);
    }

    private void StepPendingBossTelegraphs(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        for (var i = _bossTelegraphs.Count - 1; i >= 0; i--)
        {
            var bt = _bossTelegraphs[i];
            if (!_actors.TryGetValue(bt.BossEntityId, out var boss) || boss.Hp <= 0)
            {
                _bossTelegraphs.RemoveAt(i);
                continue;
            }

            if (CurrentTick < bt.DetonateAtTick)
                continue;

            _bossTelegraphs.RemoveAt(i);
            if (!content.Skills.TryGetValue(bt.SkillId, out var skill))
                continue;

            var bPos = _grid.GetEntity(boss.EntityId)?.Position ?? boss.HomeSpawn;
            if (bt.LockedWarningTiles.Count == 0 || !bPos.IsSameFloor(bt.LockedWarningTiles[0]))
                continue;
            BroadcastToAoiPlayers(bPos, new TileEffectVfxPacket(skill.Id, bt.Visual, 10, bt.LockedWarningTiles), outbox);

            var hitVictims = new List<LiveActorState>();
            CollectTargetsInTiles(boss, bt.LockedWarningTiles, isOffensive: true, hitVictims);

            var mult = skill.Effects.FirstOrDefault()?.PotencyMultiplier ?? 2.20;
            var elem = skill.Effects.FirstOrDefault()?.Element ?? DamageElement.Astral;
            foreach (var victim in hitVictims)
            {
                var raw = (int)Math.Round(boss.BaseAttackPower * mult * 1.35);
                ApplyDamage(boss, victim, raw, elem, outbox);
            }
        }
    }

    private void StepPendingDelayedSkills(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        for (var i = _delayedSkillImpacts.Count - 1; i >= 0; i--)
        {
            var pending = _delayedSkillImpacts[i];
            if (CurrentTick < pending.DetonateAtTick)
                continue;

            _delayedSkillImpacts.RemoveAt(i);
            if (!_actors.TryGetValue(pending.CasterEntityId, out var caster) || caster.Hp <= 0)
                continue;

            var cBody = _grid.GetEntity(caster.EntityId);
            if (cBody is null)
                continue;

            var originPos = pending.LockedTiles.Count > 0 ? pending.LockedTiles[0] : cBody.Position;
            BroadcastToAoiPlayers(
                originPos,
                new TileEffectVfxPacket(pending.Skill.Id, pending.Skill.Visual, DurationTicks: 10, AffectedTiles: pending.LockedTiles),
                outbox);

            // Reavalia apenas quem permaneceu nos tiles marcados no instante exato do impacto (quem saiu escapa!)
            var hitTargets = new List<LiveActorState>();
            if (pending.Skill.Targeting == SpatialTargetingMode.Self)
            {
                if (pending.LockedTiles.Contains(cBody.Position))
                    hitTargets.Add(caster);
            }
            else
            {
                CollectTargetsInTiles(caster, pending.LockedTiles, pending.IsOffensive, hitTargets);
            }

            var savedAmp = caster.NextCastPotencyAmplifier;
            caster.NextCastPotencyAmplifier = Math.Max(1.0, pending.PotencyAmplifier);
            try
            {
                ExecuteSkillOperations(caster, cBody, pending.Skill, content, pending.LockedTiles, hitTargets, outbox);
                var delayedIntent = new UseSkillIntentPacket(pending.Skill.Id, cBody.Facing, hitTargets.FirstOrDefault()?.EntityId ?? 0, originPos);
                ExecuteComposablePiecesForCast(caster, cBody, pending.Skill, delayedIntent, hitTargets.FirstOrDefault(), pending.LockedTiles.ToList(), hitTargets, content, outbox);
            }
            finally
            {
                caster.NextCastPotencyAmplifier = savedAmp;
            }

            if (caster.Innate is not null && hitTargets.Count > 0)
                TriggerCooperativePhenomenonResonance(caster, cBody.Position, hitTargets, content, outbox);
        }
    }

    public static bool IsEssentialExplorationItem(ItemTemplateDefinition tmpl) =>
        tmpl.Id.EndsWith("_key", StringComparison.OrdinalIgnoreCase)
        || string.Equals(tmpl.Id, "explorers_rope", StringComparison.OrdinalIgnoreCase)
        || string.Equals(tmpl.Id, "sturdy_shovel", StringComparison.OrdinalIgnoreCase);

    public static bool ShouldIgnoreItemByLootFilter(LiveActorState actor, ItemTemplateDefinition? tmpl)
    {
        var cfg = actor.AutoCombatConfig;
        if (!cfg.LootRarityFilterEnabled || cfg.IgnoredLootRarityMask == 0 || tmpl is null)
            return false;
        if (IsEssentialExplorationItem(tmpl))
            return false;
        var bit = 1 << (int)tmpl.Rarity;
        return (cfg.IgnoredLootRarityMask & bit) != 0;
    }

    public void RegisterWorldCorpse(WorldCorpseContainer corpse, List<OutboundEnvelope>? outbox = null)
    {
        lock (_worldGate)
            SpawnWorldCorpse(corpse, outbox ?? []);
    }

    public bool TryLootWorldCorpse(
        string corpseId,
        LiveActorState looter,
        out int goldLooted,
        out int itemsLooted,
        List<OutboundEnvelope>? outbox = null,
        bool bypassDistanceCheck = false,
        bool suppressCapFullNotice = false,
        bool suppressFilterNotice = false)
    {
        return TryLootWorldCorpse(corpseId, looter, out goldLooted, out itemsLooted, out _, outbox, bypassDistanceCheck, suppressCapFullNotice, suppressFilterNotice);
    }

    public bool TryLootWorldCorpse(
        string corpseId,
        LiveActorState looter,
        out int goldLooted,
        out int itemsLooted,
        out int itemsSkippedByFilter,
        List<OutboundEnvelope>? outbox = null,
        bool bypassDistanceCheck = false,
        bool suppressCapFullNotice = false,
        bool suppressFilterNotice = false)
    {
        goldLooted = 0;
        itemsLooted = 0;
        itemsSkippedByFilter = 0;

        if (!_worldCorpses.TryGetValue(corpseId, out var corpse))
            return false;

        if (CurrentTick >= corpse.ExpiresAtTick)
        {
            RemoveWorldCorpse(corpseId, corpse.Position, outbox);
            return false;
        }

        // Respeita janela de prioridade do vencedor ou de membros de sua Party (KillerLootPriorityTicks)
        var hasPriority = string.IsNullOrEmpty(corpse.KillerCharacterId)
            || string.Equals(looter.CharacterId, corpse.KillerCharacterId, StringComparison.Ordinal)
            || (!string.IsNullOrEmpty(corpse.KillerPartyId) && corpse.KillerPartyId == looter.PartyId);

        if (CurrentTick < corpse.PriorityLootUntilTick && !hasPriority)
            return false;

        var lBody = _grid.GetEntity(looter.EntityId);
        var maxDist = bypassDistanceCheck ? AoiHalfWidthSqm : 1;
        if (lBody is null || !lBody.Position.IsSameFloor(corpse.Position) || lBody.Position.ChebyshevDistance2D(corpse.Position) > maxDist)
            return false;

        var content = _contentStore.Current;
        var maxCapOz = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(looter.Level, looter.Might, content.CombatRules);
        var curWeightOz = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(looter.CarriedItems, content.Items);
        var freeCapOz = Math.Max(0, maxCapOz - curWeightOz);

        if (corpse.DroppedGold > 0)
        {
            looter.Gold += corpse.DroppedGold;
            goldLooted = corpse.DroppedGold;
        }

        var unlootedDueToWeight = new List<OwnedItemStack>();
        var skippedByFilter = new List<OwnedItemStack>();
        foreach (var stack in corpse.DroppedItems)
        {
            content.Items.TryGetValue(stack.TemplateId, out var tmpl);
            if (ShouldIgnoreItemByLootFilter(looter, tmpl))
            {
                skippedByFilter.Add(stack);
                itemsSkippedByFilter++;
                continue;
            }

            var unitOz = tmpl is not null ? Math.Max(1, tmpl.WeightOz) : 10;
            var maxAffordableQty = freeCapOz / unitOz;

            if (maxAffordableQty <= 0)
            {
                unlootedDueToWeight.Add(stack);
                continue;
            }

            var takeQty = Math.Min(stack.Quantity, maxAffordableQty);
            freeCapOz -= takeQty * unitOz;
            itemsLooted++;

            // Empilha consumíveis iguais na mochila; equipamentos mantêm instância própria
            var isStackable = tmpl is not null && tmpl.Slot == EquipmentSlotKind.Consumable;
            var existingIdx = isStackable
                ? looter.CarriedItems.FindIndex(i => !i.EquippedSlot.HasValue && i.TemplateId == stack.TemplateId)
                : -1;

            if (existingIdx >= 0)
            {
                var ex = looter.CarriedItems[existingIdx];
                looter.CarriedItems[existingIdx] = ex with { Quantity = ex.Quantity + takeQty };
            }
            else
            {
                var backpackCount = looter.CarriedItems.Count(i => !i.EquippedSlot.HasValue);
                if (backpackCount >= EconomyPvpAndWorldRules.MaxBackpackSlots)
                {
                    freeCapOz += takeQty * unitOz;
                    itemsLooted--;
                    unlootedDueToWeight.Add(stack);
                    continue;
                }
                looter.CarriedItems.Add(stack with { Quantity = takeQty, EquippedSlot = null });
            }

            if (takeQty < stack.Quantity)
                unlootedDueToWeight.Add(stack with { Quantity = stack.Quantity - takeQty });
        }

        if (goldLooted == 0 && itemsLooted == 0)
        {
            if (unlootedDueToWeight.Count > 0 && !suppressCapFullNotice && outbox is not null && IsHumanPlayer(looter))
                outbox.Add(new OutboundEnvelope(looter.EntityId, new SystemLogMessagePacket(1, "Capacidade (Cap) ou mochila insuficiente para carregar o saque.")));
            else if (skippedByFilter.Count > 0 && !suppressFilterNotice && outbox is not null && IsHumanPlayer(looter))
                outbox.Add(new OutboundEnvelope(looter.EntityId, new SystemLogMessagePacket(0, $"Filtro de Loot: ignorou {skippedByFilter.Count} item(ns) de raridade bloqueada.")));
            return false;
        }

        var remainingItems = unlootedDueToWeight.Count == 0 && skippedByFilter.Count == 0
            ? null
            : unlootedDueToWeight.Concat(skippedByFilter).ToList();

        if (remainingItems is null)
        {
            RemoveWorldCorpse(corpseId, corpse.Position, outbox);
        }
        else
        {
            _worldCorpses[corpseId] = corpse with { DroppedGold = 0, DroppedItems = remainingItems };
            if (unlootedDueToWeight.Count > 0 && !suppressCapFullNotice && outbox is not null && IsHumanPlayer(looter))
                outbox.Add(new OutboundEnvelope(looter.EntityId, new SystemLogMessagePacket(1, "Parte do saque permaneceu no corpo por limite de peso (Cap) ou mochila.")));
            if (skippedByFilter.Count > 0 && !suppressFilterNotice && outbox is not null && IsHumanPlayer(looter))
                outbox.Add(new OutboundEnvelope(looter.EntityId, new SystemLogMessagePacket(0, $"Filtro de Loot: ignorou {skippedByFilter.Count} item(ns) de raridade bloqueada.")));
        }

        if (outbox is not null && IsHumanPlayer(looter))
        {
            if (looter.IsAdminAccount)
                looter.Gold = AdminInfiniteGoldAmount;
            SendInventorySync(looter, outbox);
            if (itemsLooted > 0)
                TryAutoEquipBestItems(looter, _contentStore.Current, outbox);
        }

        return true;
    }

    private void SpawnWorldCorpse(WorldCorpseContainer corpse, List<OutboundEnvelope> outbox)
    {
        _worldCorpses[corpse.CorpseId] = corpse;
        var pkt = new CorpseSpawnPacket(
            corpse.CorpseId,
            corpse.Position,
            corpse.SpriteItemId,
            corpse.OwnerNameOrKey,
            corpse.DroppedGold,
            corpse.DroppedItems.Count);

        foreach (var observerId in _aoi.QueryViewport(corpse.Position, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && obs.KnownAoiCorpses.Add(corpse.CorpseId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, pkt));
        }
    }

    private void RemoveWorldCorpse(string corpseId, TileCoord pos, List<OutboundEnvelope>? outbox)
    {
        if (!_worldCorpses.Remove(corpseId))
            return;

        foreach (var obs in _actors.Values.Where(IsHumanPlayer))
        {
            if (obs.KnownAoiCorpses.Remove(corpseId))
                outbox?.Add(new OutboundEnvelope(obs.EntityId, new CorpseDespawnPacket(corpseId)));
        }
    }

    private void HandleDropItemToGroundIntent(
        LiveActorState actor,
        DropItemToGroundIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (string.IsNullOrWhiteSpace(req.InstanceId))
            return;

        var idx = actor.CarriedItems.FindIndex(i => string.Equals(i.InstanceId, req.InstanceId, StringComparison.Ordinal));
        if (idx < 0)
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        var targetTile = req.TargetTile;
        if (!body.Position.IsSameFloor(targetTile) ||
            body.Position.ChebyshevDistance2D(targetTile) > 3 ||
            !_grid.IsWalkableTerrain(targetTile) ||
            !HasEffectiveLineOfSight(actor.EntityId, body.Position, targetTile))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Nao e possivel jogar o item nesse local.")));
            return;
        }

        var stack = actor.CarriedItems[idx];
        var wasEquipped = stack.EquippedSlot.HasValue;
        actor.CarriedItems.RemoveAt(idx);
        if (wasEquipped)
            RecalculateEquipmentBonuses(actor, content);

        var spriteId = content.Items.TryGetValue(stack.TemplateId, out var tmpl) ? tmpl.SpriteItemId : (ushort)2886;
        var groundId = $"gitem_{AllocateObjectSequence()}";
        var groundItem = new WorldGroundItem(
            groundId,
            targetTile,
            stack with { EquippedSlot = null },
            spriteId,
            CurrentTick,
            actor.CharacterId);

        SpawnWorldGroundItem(groundItem, outbox);
        SendInventorySync(actor, outbox);
        if (wasEquipped)
            TryAutoEquipBestItems(actor, content, outbox);
    }

    private void HandlePickupGroundItemIntent(
        LiveActorState actor,
        PickupGroundItemIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (string.IsNullOrWhiteSpace(req.GroundItemId) || !_worldGroundItems.TryGetValue(req.GroundItemId, out var groundItem))
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || !body.Position.IsSameFloor(groundItem.Position) || body.Position.ChebyshevDistance2D(groundItem.Position) > 2)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Chegue mais perto para pegar este item.")));
            return;
        }

        var stack = groundItem.Item;
        var tmpl = content.Items.GetValueOrDefault(stack.TemplateId);
        var unitOz = tmpl is not null ? Math.Max(1, tmpl.WeightOz) : 10;
        var neededOz = unitOz * Math.Max(1, stack.Quantity);
        var maxCapOz = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(actor.Level, actor.Might, content.CombatRules);
        var curWeightOz = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(actor.CarriedItems, content.Items);

        if (curWeightOz + neededOz > maxCapOz)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Capacidade (Cap) insuficiente para carregar este item.")));
            return;
        }

        var isStackable = tmpl is not null && tmpl.Slot == EquipmentSlotKind.Consumable;
        var existingIdx = isStackable
            ? actor.CarriedItems.FindIndex(i => !i.EquippedSlot.HasValue && i.TemplateId == stack.TemplateId)
            : -1;

        if (existingIdx < 0)
        {
            var backpackCount = actor.CarriedItems.Count(i => !i.EquippedSlot.HasValue);
            if (backpackCount >= EconomyPvpAndWorldRules.MaxBackpackSlots)
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Mochila cheia ({EconomyPvpAndWorldRules.MaxBackpackSlots}/{EconomyPvpAndWorldRules.MaxBackpackSlots} slots).")));
                return;
            }
            actor.CarriedItems.Add(stack with { EquippedSlot = null });
        }
        else
        {
            var ex = actor.CarriedItems[existingIdx];
            actor.CarriedItems[existingIdx] = ex with { Quantity = ex.Quantity + Math.Max(1, stack.Quantity) };
        }

        RemoveWorldGroundItem(groundItem.GroundItemId, outbox);
        SendInventorySync(actor, outbox);
        TryAutoEquipBestItems(actor, content, outbox);
    }

    private void SpawnWorldGroundItem(WorldGroundItem groundItem, List<OutboundEnvelope> outbox)
    {
        _worldGroundItems[groundItem.GroundItemId] = groundItem;
        var pkt = new GroundItemSpawnPacket(
            groundItem.GroundItemId,
            groundItem.Position,
            groundItem.Item.TemplateId,
            groundItem.SpriteItemId,
            Math.Max(1, groundItem.Item.Quantity));

        foreach (var observerId in _aoi.QueryViewport(groundItem.Position, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && obs.KnownAoiGroundItems.Add(groundItem.GroundItemId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, pkt));
        }
    }

    private void RemoveWorldGroundItem(string groundItemId, List<OutboundEnvelope>? outbox)
    {
        if (!_worldGroundItems.Remove(groundItemId))
            return;

        foreach (var obs in _actors.Values.Where(IsHumanPlayer))
        {
            if (obs.KnownAoiGroundItems.Remove(groundItemId))
                outbox?.Add(new OutboundEnvelope(obs.EntityId, new GroundItemDespawnPacket(groundItemId)));
        }
    }

    private void HandleNpcShopActionIntent(
        LiveActorState actor,
        NpcShopActionIntentPacket req,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var stall = WorldZonesAndTradeLayout.FindStallByNpcId(req.NpcId);
        if (stall is null)
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null || !body.Position.IsSameFloor(stall.NpcPosition))
            return;

        var nearNpcOrCounter = body.Position.ChebyshevDistance2D(stall.NpcPosition) <= 4 ||
            stall.CounterTiles.Any(ct => body.Position.IsSameFloor(ct) && body.Position.ChebyshevDistance2D(ct) <= 3);
        if (!nearNpcOrCounter)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Chegue mais perto da bancada para negociar com este vendedor.")));
            return;
        }

        var stallItems = WorldZonesAndTradeLayout.GetStallItems(stall, content);

        if (req.ActionKind == 0)
        {
            var offers = stallItems
                .Select(it =>
                {
                    var (buy, sell) = EconomyPvpAndWorldRules.QuoteNpcItemPrices(it.BaseGoldValue, currentStock: 10, targetStock: 10, playerReputation: 0);
                    return new NpcShopOfferWireEntry(it.Id, buy, sell);
                })
                .ToList();

            outbox.Add(new OutboundEnvelope(
                actor.EntityId,
                new NpcShopCatalogSyncPacket(stall.NpcId, $"{stall.CategorySign} - {stall.DisplayName}", stall.CategorySign, offers)));
            return;
        }

        if (req.ActionKind == 1)
        {
            var tmpl = stallItems.FirstOrDefault(i => string.Equals(i.Id, req.ItemTemplateOrInstanceId, StringComparison.Ordinal));
            if (tmpl is null)
                return;

            var qty = Math.Clamp((int)req.Quantity, 1, tmpl.Slot == EquipmentSlotKind.Consumable ? 100 : 1);
            var (buyUnit, _) = EconomyPvpAndWorldRules.QuoteNpcItemPrices(tmpl.BaseGoldValue, currentStock: 10, targetStock: 10, playerReputation: 0);
            var totalCost = buyUnit * qty;

            if (!actor.IsAdminAccount && actor.Gold < totalCost)
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Ouro insuficiente ({actor.Gold}/{totalCost}g).")));
                return;
            }

            var unitOz = Math.Max(1, tmpl.WeightOz);
            var maxCapOz = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(actor.Level, actor.Might, content.CombatRules);
            var curWeightOz = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(actor.CarriedItems, content.Items);
            if (curWeightOz + (unitOz * qty) > maxCapOz)
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Capacidade (Cap) insuficiente para comprar este item.")));
                return;
            }

            var isStackable = tmpl.Slot == EquipmentSlotKind.Consumable;
            var existingIdx = isStackable
                ? actor.CarriedItems.FindIndex(i => !i.EquippedSlot.HasValue && i.TemplateId == tmpl.Id)
                : -1;

            if (existingIdx < 0)
            {
                var backpackCount = actor.CarriedItems.Count(i => !i.EquippedSlot.HasValue);
                if (backpackCount >= EconomyPvpAndWorldRules.MaxBackpackSlots)
                {
                    outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Mochila cheia ({EconomyPvpAndWorldRules.MaxBackpackSlots}/{EconomyPvpAndWorldRules.MaxBackpackSlots} slots).")));
                    return;
                }
                var instId = $"shop_{AllocateObjectSequence()}";
                var created = isStackable
                    ? new OwnedItemStack(instId, tmpl.Id, qty, null)
                    : EconomyPvpAndWorldRules.CreateRolledItemInstance(instId, tmpl, content.ItemSkillRules, _rng, quantity: 1);
                actor.CarriedItems.Add(created);
            }
            else
            {
                var ex = actor.CarriedItems[existingIdx];
                actor.CarriedItems[existingIdx] = ex with { Quantity = ex.Quantity + qty };
            }

            if (actor.IsAdminAccount)
                actor.Gold = AdminInfiniteGoldAmount;
            else
                actor.Gold -= totalCost;
            SendInventorySync(actor, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, actor.IsAdminAccount
                ? $"Comprou {qty}x {content.Glossary.Resolve(tmpl.NameKey)} (Ouro Infinito Admin)."
                : $"Comprou {qty}x {content.Glossary.Resolve(tmpl.NameKey)} por {totalCost}g.")));
            TryAutoEquipBestItems(actor, content, outbox);
            return;
        }

        if (req.ActionKind == 2)
        {
            var idx = actor.CarriedItems.FindIndex(i => string.Equals(i.InstanceId, req.ItemTemplateOrInstanceId, StringComparison.Ordinal));
            if (idx < 0)
                return;

            var stack = actor.CarriedItems[idx];
            if (!content.Items.TryGetValue(stack.TemplateId, out var tmpl) || !stall.AcceptedSlots.Contains(tmpl.Slot))
            {
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, $"Este vendedor negocia apenas itens da categoria {stall.CategorySign}.")));
                return;
            }

            var (_, sellUnit) = EconomyPvpAndWorldRules.QuoteNpcItemPrices(tmpl.BaseGoldValue, currentStock: 10, targetStock: 10, playerReputation: 0);
            var sellQty = Math.Clamp((int)req.Quantity, 1, Math.Max(1, stack.Quantity));
            var totalGold = Math.Max(1, sellUnit * sellQty);

            var wasEquipped = stack.EquippedSlot.HasValue;
            if (sellQty >= stack.Quantity)
                actor.CarriedItems.RemoveAt(idx);
            else
                actor.CarriedItems[idx] = stack with { Quantity = stack.Quantity - sellQty };

            if (wasEquipped)
                RecalculateEquipmentBonuses(actor, content);

            actor.Gold += totalGold;
            SendInventorySync(actor, outbox);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Vendeu {sellQty}x {content.Glossary.Resolve(tmpl.NameKey)} por {totalGold}g.")));
            if (wasEquipped)
                TryAutoEquipBestItems(actor, content, outbox);
        }
    }

    private void StepScheduledGroundItemCleanup(List<OutboundEnvelope> outbox)
    {
        var interval = GroundCleanIntervalTicks;
        if (interval == 0)
            return;

        if (_nextGroundCleanTick == 0)
            _nextGroundCleanTick = CurrentTick + interval - 1;

        var warningLead = Math.Min(GroundCleanWarningLeadTicks, interval > 1 ? interval - 1 : 0);
        var warningTick = _nextGroundCleanTick > warningLead ? _nextGroundCleanTick - warningLead : 1UL;

        if (!_groundCleanWarningSentForCycle && CurrentTick >= warningTick && CurrentTick < _nextGroundCleanTick)
        {
            _groundCleanWarningSentForCycle = true;
            var warnPkt = new SystemLogMessagePacket(3, "AVISO: Limpeza de itens no chao em 5 minutos! Recolha seus itens.");
            foreach (var obs in _actors.Values)
            {
                if (IsHumanPlayer(obs))
                    outbox.Add(new OutboundEnvelope(obs.EntityId, warnPkt));
            }
        }

        if (CurrentTick >= _nextGroundCleanTick)
        {
            var removedCount = _worldGroundItems.Count;
            _worldGroundItems.Clear();

            var doneMsg = removedCount > 0
                ? $"LIMPEZA DO CHAO: {removedCount} item(ns) no chao foram removidos."
                : "LIMPEZA DO CHAO concluida.";
            var donePkt = new SystemLogMessagePacket(3, doneMsg);

            foreach (var obs in _actors.Values)
            {
                if (!IsHumanPlayer(obs))
                    continue;

                if (obs.KnownAoiGroundItems.Count > 0)
                {
                    foreach (var gid in obs.KnownAoiGroundItems)
                        outbox.Add(new OutboundEnvelope(obs.EntityId, new GroundItemDespawnPacket(gid)));
                    obs.KnownAoiGroundItems.Clear();
                }

                outbox.Add(new OutboundEnvelope(obs.EntityId, donePkt));
            }

            _nextGroundCleanTick = CurrentTick + interval;
            _groundCleanWarningSentForCycle = false;
        }
    }

    private void StepPeriodicDotsAndShields(List<OutboundEnvelope> outbox)
    {
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            if (actor.ShieldHp > 0 && CurrentTick >= actor.ShieldUntilTick)
                actor.ShieldHp = 0;

            if (actor.ForbidSelfHealFromVow && actor.ForbidSelfHealFromVowUntilTick > 0 && CurrentTick >= actor.ForbidSelfHealFromVowUntilTick)
            {
                actor.ForbidSelfHealFromVow = false;
                actor.ForbidSelfHealFromVowUntilTick = 0;
            }

            if (actor.AggressorMark != PvpAggressorMark.None && CurrentTick >= actor.AggressorMarkUntilTick)
            {
                if (actor.AggressorMark == PvpAggressorMark.SerialAggressor)
                    actor.UnjustifiedPvpKills = 0;
                SetActorAggressorMark(actor, PvpAggressorMark.None, 0, outbox);
            }

            for (var i = actor.ActiveDots.Count - 1; i >= 0; i--)
            {
                var dot = actor.ActiveDots[i];
                if (CurrentTick > dot.EndTick)
                {
                    actor.ActiveDots.RemoveAt(i);
                    continue;
                }

                if (CurrentTick >= dot.NextTick)
                {
                    actor.ActiveDots[i] = dot with { NextTick = CurrentTick + Math.Max((ushort)1, dot.IntervalTicks) };
                    var source = _actors.GetValueOrDefault(dot.SourceEntityId) ?? actor;
                    ApplyDamage(source, actor, dot.DamagePerTick, dot.Element, outbox, allowParry: false, requireSameFloor: false);
                    if (actor.Hp <= 0)
                        break;
                }
            }
        }
    }

    private void CollectTargetsInTiles(LiveActorState caster, IReadOnlyList<TileCoord> tiles, bool isOffensive, List<LiveActorState> results)
    {
        var casterPos = _grid.GetEntity(caster.EntityId)?.Position;
        var seen = new HashSet<ulong>();
        foreach (var tile in tiles)
        {
            if (casterPos.HasValue && !casterPos.Value.IsSameFloor(tile))
                continue;
            if (isOffensive && _grid.IsProtectionZone(tile))
                continue;

            if (_grid.GetOccupyingEntityId(tile) is { } id && id != caster.EntityId && seen.Add(id) && _actors.TryGetValue(id, out var target) && target.Hp > 0)
            {
                if (_grid.GetEntity(target.EntityId) is { } targetBody && !targetBody.Position.IsSameFloor(tile))
                    continue;
                if (caster.IsMonster && target.IsMonster && !caster.IsSummon && !target.IsSummon)
                    continue;
                if (target.IsSummon && target.OwnerEntityId == caster.EntityId)
                    continue;
                // Proteção contra fogo amigo entre membros do mesmo Grupo (Party) e feature flag de PvP!
                if (isOffensive && !CanActorOffensivelyTarget(caster, target))
                    continue;
                results.Add(target);
            }
        }
    }

    private void StepAutoAttacks(List<OutboundEnvelope> outbox)
    {
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var attacker = _tickActorBuffer[idx];
            if (attacker.Hp <= 0 || attacker.IsNpc || attacker.IsTrainingDummy || !_actors.ContainsKey(attacker.EntityId) || CurrentTick < attacker.MovementLockedUntilTick ||
                attacker.IsIsolatedInPocketOrCapsule || IsActorFrozenByTimeStop(attacker) || IsActorKneelingBySubmission(attacker) || CurrentTick < attacker.SkippedTimeActiveUntilTick ||
                attacker.LockedTargetEntityId == 0 || CurrentTick < attacker.NextAutoAttackTick)
                continue;

            if (!_actors.TryGetValue(attacker.LockedTargetEntityId, out var target) || target.Hp <= 0)
            {
                attacker.LockedTargetEntityId = 0;
                continue;
            }

            var aBody = _grid.GetEntity(attacker.EntityId);
            var tBody = _grid.GetEntity(target.EntityId);
            if (aBody is null || tBody is null || !aBody.Position.IsSameFloor(tBody.Position))
            {
                attacker.LockedTargetEntityId = 0;
                continue;
            }

            if (!CanActorOffensivelyTarget(attacker, target))
                continue;

            if (_grid.IsProtectionZone(aBody.Position) || _grid.IsProtectionZone(tBody.Position))
                continue;

            var dist = aBody.Position.ChebyshevDistance2D(tBody.Position);
            if (!CanBasicAttackReachFrom(attacker, aBody.Position, tBody.Position, out _, out _))
                continue;

            aBody.Facing = GridDirectionExtensions.FromVector(tBody.Position.X - aBody.Position.X, tBody.Position.Y - aBody.Position.Y, aBody.Facing);
            var effectiveAutoTicks = ComputeEffectiveAutoAttackIntervalTicks(attacker);
            attacker.NextAutoAttackTick = CurrentTick + effectiveAutoTicks;
            NotifyTargetActionPerformed(attacker, WatchedTargetActionKind.Attack, _contentStore.Current, outbox);

            // Individualidade do Porão (The Binding of Isaac): ataque básico transformado em lágrimas à distância com sinergias de 15 relíquias!
            if (TryExecutePoraoTearBasicAttack(attacker, aBody, target, tBody, outbox))
                continue;

            if (dist > 1)
            {
                var boltSpec = new SkillVisualSpec(ProceduralVfxArchetype.PiercingLance, "#FFD54F", "#FF8F00", "#FFFFFF", 701, 4, 0.8f);
                BroadcastToAoiPlayers(aBody.Position, new ProjectileSpawnPacket(aBody.Position, tBody.Position, 3, boltSpec), outbox);
            }

            var raw = (int)Math.Round((attacker.BaseAttackPower + attacker.EnergyArmorCoAttackBonus) * (0.85 + (_rng.NextDouble01() * 0.30)));
            if (attacker.IsRikaToggleGuardian)
            {
                // Rika (Guardiã Espectral) atinge até 5 inimigos simultaneamente em cada golpe (alcance escala com Área de Efeito do dono)!
                var rikaOwner = attacker.OwnerEntityId != 0 ? _actors.GetValueOrDefault(attacker.OwnerEntityId) : null;
                var rikaRange = ScaleAreaRadius(rikaOwner, 3, maxRadius: 5);
                var rikaTargets = FindRikaMultiTargets(attacker, aBody, target, tBody, maxTargets: 5, rangeSqm: rikaRange);
                foreach (var (rt, rtBody) in rikaTargets)
                {
                    ApplyDamage(attacker, rt, raw, DamageElement.Astral, outbox);
                    if (rt.EntityId != target.EntityId)
                    {
                        var rRot = MathF.Atan2(rtBody.Position.Y - aBody.Position.Y, rtBody.Position.X - aBody.Position.X);
                        BroadcastToAoiPlayers(
                            rtBody.Position,
                            new SkillCinematicVfxPacket("espelho_manifestacao_guardia", "vfx_yuta_rika_claw_slam", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, aBody.Position, rtBody.Position, rt.EntityId, 2.4f, 8, rRot),
                            outbox);
                    }
                }
            }
            else
            {
                ApplyDamage(attacker, target, raw, DamageElement.Physical, outbox);
            }
        }
    }

    private void ApplyDamage(
        LiveActorState attacker,
        LiveActorState target,
        int rawDamage,
        DamageElement element,
        List<OutboundEnvelope> outbox,
        bool allowParry = true,
        DamageLayerKind attackLayer = DamageLayerKind.Physical,
        bool isDomainSureHit = false,
        bool isReflectableProjectile = false,
        IReadOnlyList<string>? perceptionCuttableTags = null,
        bool requireSameFloor = true,
        bool bypassShieldsOverride = false,
        bool allowAnimeReflect = true,
        double bonusDefensePenetration = 0.0,
        bool forceCritical = false,
        double bonusCritDamage = 0.0)
    {
        if (target.Hp <= 0 || target.IsNpc)
            return;

        // PRIORIDADE MÁXIMA ABSOLUTA: Skill 9 ("Existência Inviolável" + Retaliação x7) + Invocações Imortais + Caminho Preta!
        if (TryHandleArchonInviolableDefense(attacker, target, rawDamage, element, isRetaliationPass: false, outbox))
            return;

        // Skill 3 — Senjutsu dos Seis Caminhos: todos os ataques do Arconte ignoram imunidades a dano!
        if (attacker.ArchonSixPathsActive)
            bypassShieldsOverride = true;

        if (TryHandleAnimeDefenseHooks(attacker, target, rawDamage, element, isDomainSureHit, allowAnimeReflect, outbox))
            return;

        // Proteção absoluta contra ataques entre andares diferentes (Z distinto)
        if (requireSameFloor && attacker.EntityId != target.EntityId)
        {
            var atkBody = _grid.GetEntity(attacker.EntityId);
            var tgtBody = _grid.GetEntity(target.EntityId);
            if (atkBody is not null && tgtBody is not null && !atkBody.Position.IsSameFloor(tgtBody.Position))
                return;
        }

        var content = _contentStore.Current;
        if (!TryPreProcessIncomingDamageComposable(
                attacker,
                ref target,
                ref rawDamage,
                element,
                attackLayer,
                isDomainSureHit,
                isReflectableProjectile,
                perceptionCuttableTags,
                content,
                outbox,
                out var bypassArmorAndShield))
        {
            return;
        }

        // Agressão PvP entre jogadores humanos (atrás de Feature Flag + Marcação de Agressor + Legítima Defesa)!
        var effectiveAttacker = attacker.IsSummon && _actors.TryGetValue(attacker.OwnerEntityId, out var sumOwner) ? sumOwner : attacker;
        var effectiveDefender = target.IsSummon && _actors.TryGetValue(target.OwnerEntityId, out var defOwner) ? defOwner : target;

        // Regra de facção: inimigos do mapa NÃO podem se atacar, salvo sob confusão/perda de controle/Vontade Soberana/Micélio!
        if (effectiveAttacker.IsMonster && effectiveDefender.IsMonster &&
            !IsActorUnderConfusionEffect(attacker) && !attacker.IsUnderSovereignWill &&
            !attacker.IsMyceliumInfected && !target.IsMyceliumInfected &&
            effectiveAttacker.EntityId != effectiveDefender.EntityId)
        {
            return;
        }
        // Jogador nunca causa dano em suas próprias invocações
        if (effectiveAttacker.EntityId == effectiveDefender.EntityId && attacker.EntityId != target.EntityId)
            return;

        if (target.IsTrainingDummy)
            target.LastDamagedAtTick = CurrentTick;

        if (target.IsRitualTrialEntity && effectiveAttacker.EntityId != target.RitualChallengerEntityId)
            target.RitualInvalidatedByInterference = true;
        if (IsHumanPlayer(effectiveAttacker) && IsHumanPlayer(target) && effectiveAttacker.EntityId != target.EntityId)
        {
            if (!RegisterPvpHostileAction(effectiveAttacker, target, outbox))
                return;
        }

        // Esquiva (Evasion + Kanmuru/Furtividade) — chance assintótica estilo LoL; NUNCA anula Sure-Hit de Domínios nem auto-dano!
        var effEvasion = GetEffectiveEvasionChance(target);
        if (!isDomainSureHit && attacker.EntityId != target.EntityId && effEvasion > 0.0 &&
            _rng.NextDouble01() < effEvasion)
        {
            var dodgePos = _grid.GetEntity(target.EntityId)?.Position ?? target.HomeSpawn;
            BroadcastToAoiPlayers(
                dodgePos,
                new CombatHitEventPacket(attacker.EntityId, target.EntityId, dodgePos, 0, IsHeal: false, IsCritical: false, (byte)element, target.Hp, target.MaxHp),
                outbox);
            if (IsHumanPlayer(target))
                outbox.Add(new OutboundEnvelope(target.EntityId, new SystemLogMessagePacket(0, "Esquiva!")));
            return;
        }

        var rules = content.CombatRules;
        var attackStanceMult = GetStanceAttackMultiplier(attacker.Stance, rules) * attacker.OffenseAllocationMultiplier;
        var defenseStanceMult = GetStanceDefenseMultiplier(target.Stance, rules) * target.DefenseAllocationMultiplier;

        var effectiveCritChance = GetEffectiveCritChance(attacker);
        var isCrit = forceCritical || (_rng.NextDouble01() < effectiveCritChance);
        var mult = isCrit ? (1.50 + GetEffectiveCritDamageBonus(attacker) + Math.Max(0.0, bonusCritDamage)) : 1.0;
        if (target.ActiveMarksUntilTick.Values.Any(until => CurrentTick < until))
            mult *= 1.18;
        if (TryConsumeWeakSpotMultiplier(target, out var weakSpotMult))
        {
            isCrit = true;
            mult *= weakSpotMult;
        }
        mult *= target.IncomingDamageVowMultiplier;
        mult *= GetFixedWeaknessMultiplier(target, element);
        mult *= attackStanceMult / Math.Max(0.25, defenseStanceMult);

        // Janela real de Parry/Contra-golpe em ticks!
        var parried = allowParry && !isDomainSureHit && CurrentTick <= target.ParryUntilTick;
        if (parried)
        {
            mult *= 0.35;
            target.ParryUntilTick = 0;
            target.ParryRiposteReadyUntilTick = CurrentTick + 60; // 3s para ativar riposte condicional
            FireReactiveTrigger(target, SkillTriggerKind.OnParrySuccess, attacker, content, outbox);
        }

        if (isDomainSureHit && !ApplyDomainCountermeasureToSureHit(target, content, ref rawDamage))
            return;

        var isPhysical = element == DamageElement.Physical;
        var rawDefStat = isPhysical
            ? target.BaseDefense
            : (target.BaseMagicDefense > 0 ? target.BaseMagicDefense : (int)Math.Round(target.BaseDefense * 0.85));
        var penRatio = GetEffectiveDefensePenetration(attacker, bonusDefensePenetration);
        var effectiveDefense = (bypassArmorAndShield || bypassShieldsOverride)
            ? 0.0
            : Math.Max(0.0, rawDefStat * GetEffectiveDefenseMultiplier(target) * defenseStanceMult * (1.0 - penRatio));
        if (target.BodyReinforcementActive && !bypassArmorAndShield && !bypassShieldsOverride)
            effectiveDefense *= 1.0 + content.EnergyCombatSystems.Energy.BodyReinforcementDefenseBonus;
        var defHalfPointK = isPhysical ? content.AttributeRules.ArmorHalfPointK : content.AttributeRules.MagicResistHalfPointK;
        var defenseMitigationMult = 1.0 - AttributeScalingEngine.ComputeLolMitigationRatio(effectiveDefense, defHalfPointK);

        // Roda Dourada de Adaptação (Mahoraga Summon + Toggle do Megumi): 0% -> 30% -> 60% -> 85% -> 100% IMUNE por elemento/skill + cura 12% HP!
        var wheelMult = ApplyMahoragaWheelAdaptation(attacker, target, element, outbox);
        if (wheelMult <= 0.0)
            return;
        mult *= wheelMult;

        // Passiva Reativa da Rika (Yuta — 0 Mana): aparece automaticamente ao ser atacado e reduz 20% do dano sofrido!
        mult *= TryTriggerReactiveRikaDefense(attacker, target, outbox);

        mult *= GetActiveCatalogVowDamageMultiplier(attacker, content);
        mult *= GetBestiaryBonusDamageMultiplier(attacker, target, content);
        if (target.IsBoss)
        {
            var sigKey = !string.IsNullOrWhiteSpace(attacker.LastCastSkillId)
                ? $"skill:{attacker.LastCastSkillId}"
                : $"elem:{element}";
            mult *= ComputeAndAdvanceAdaptiveBossMultiplier(target, sigKey, content);
        }

        // Regras separadas para PvP com normalização ajustável em dados (ZERO alteração no PvE!)
        var isHumanPvp = IsHumanPlayer(effectiveAttacker) && IsHumanPlayer(target) && effectiveAttacker.EntityId != target.EntityId;
        if (isHumanPvp && content.PvpRules.PvpNormalizationEnabled)
        {
            mult *= content.PvpRules.PvpDamageMultiplier;
            var gradeDiff = (int)effectiveAttacker.CharacterGrade - (int)target.CharacterGrade;
            if (gradeDiff > 0 && content.PvpRules.PvpGradeGapCompressionRatio > 0)
            {
                var compression = Math.Clamp(content.PvpRules.PvpGradeGapCompressionRatio, 0.0, 1.0);
                var reduction = Math.Clamp(gradeDiff * 0.06 * compression, 0.0, 0.35);
                mult *= 1.0 - reduction;
            }
        }

        if (TryApplySpecialCritAndEnergyOutput(attacker, content, ref rawDamage, outbox, isHumanPvp))
            isCrit = true;
        var finalDmg = Math.Max(1, (int)Math.Round(rawDamage * mult * defenseMitigationMult));

        // Skill 18 — Tempo Zero: dano em alvos congelados acumula e explode tudo de uma vez ao retomar o tempo!
        if (IsActorFrozenByArchonTimeStop(target))
        {
            AccumulateTimeStopDamage(attacker, target, finalDmg);
            return;
        }

        // Armadura de Energia (P03/M022) absorve antes do Escudo comum e da Vida
        if (!bypassArmorAndShield && !bypassShieldsOverride && target.EnergyArmorHp > 0 && CurrentTick < target.EnergyArmorUntilTick)
        {
            var armAbsorbed = Math.Min(target.EnergyArmorHp, finalDmg);
            target.EnergyArmorHp -= armAbsorbed;
            finalDmg -= armAbsorbed;
            if (target.EnergyArmorHp <= 0)
                target.EnergyArmorCoAttackBonus = 0;
        }

        // Escudo temporário absorve dano antes da Vida
        if (!bypassArmorAndShield && !bypassShieldsOverride && finalDmg > 0 && target.ShieldHp > 0 && CurrentTick < target.ShieldUntilTick)
        {
            var absorbed = Math.Min(target.ShieldHp, finalDmg);
            target.ShieldHp -= absorbed;
            finalDmg -= absorbed;
        }

        target.Hp = Math.Max(0, target.Hp - finalDmg);
        if (target.IsTrainingDummy && target.Hp < 250_000)
            target.Hp = target.MaxHp;

        // Roubo de Vida (Vampirismo) dos atributos — cura o atacante proporcionalmente ao dano real causado!
        if (finalDmg > 0 && attacker.EntityId != target.EntityId && attacker.AttributeLifestealRatio > 0.0 &&
            attacker.Hp > 0 && attacker.Hp < attacker.MaxHp && !attacker.ForbidSelfHealFromVow)
        {
            var leechHp = Math.Max(1, (int)Math.Round(finalDmg * Math.Clamp(attacker.AttributeLifestealRatio, 0.0, 0.50)));
            attacker.Hp = Math.Min(attacker.MaxHp, attacker.Hp + leechHp);
            if (IsHumanPlayer(attacker))
            {
                outbox.Add(new OutboundEnvelope(
                    attacker.EntityId,
                    new VitalsAndCooldownDeltaPacket(attacker.EntityId, attacker.Hp, attacker.MaxHp, attacker.PrimaryResource, attacker.MaxPrimaryResource, null, 0, null, 0)));
            }
        }

        // Cura Guardada (P03/M026): se liberada e alvo sobreviveu ao hit atômico, regenera imediatamente do reservatório!
        if (target.Hp > 0 && finalDmg > 0 && target.BankedHealReleaseActive && target.BankedHealPool > 0 && !target.ForbidSelfHealFromVow)
        {
            var instantRestore = Math.Min(target.BankedHealPool, target.MaxHp - target.Hp);
            if (instantRestore > 0)
            {
                target.BankedHealPool -= instantRestore;
                target.Hp += instantRestore;
            }
            if (target.BankedHealPool <= 0)
                target.BankedHealReleaseActive = false;
        }

        var tPos = _grid.GetEntity(target.EntityId)?.Position ?? target.HomeSpawn;
        BroadcastToAoiPlayers(
            tPos,
            new CombatHitEventPacket(attacker.EntityId, target.EntityId, tPos, finalDmg, IsHeal: false, isCrit, (byte)element, target.Hp, target.MaxHp),
            outbox);

        if (IsHumanPlayer(target))
        {
            outbox.Add(new OutboundEnvelope(
                target.EntityId,
                new VitalsAndCooldownDeltaPacket(target.EntityId, target.Hp, target.MaxHp, target.PrimaryResource, target.MaxPrimaryResource, null, 0, null, 0)));
        }

        // Contra-Fluxo Reativo (Thorns Reflect) da árvore de skills
        if (allowParry && finalDmg > 0 && target.Hp > 0 && target.TreeEffects.ThornsReflectRatio > 0 &&
            attacker.EntityId != target.EntityId && attacker.Hp > 0)
        {
            var reflectDmg = Math.Max(1, (int)Math.Round(finalDmg * target.TreeEffects.ThornsReflectRatio));
            ApplyDamage(target, attacker, reflectDmg, DamageElement.Physical, outbox, allowParry: false);
        }

        if (parried && target.Hp > 0 && attacker.EntityId != target.EntityId && attacker.Hp > 0)
        {
            var counterDmg = Math.Max(4, (int)Math.Round(target.BaseAttackPower * target.ParryCounterMultiplier));
            ApplyDamage(target, attacker, counterDmg, DamageElement.Physical, outbox, allowParry: false);
        }

        if (finalDmg > 0 && attacker.EntityId != target.EntityId)
        {
            FireReactiveTrigger(attacker, SkillTriggerKind.OnHitDealt, target, content, outbox, triggerDamageAmount: finalDmg, originOverride: tPos);
            if (target.Hp > 0)
            {
                if (allowParry)
                    FireReactiveTrigger(target, SkillTriggerKind.OnDamageTaken, attacker, content, outbox, triggerDamageAmount: finalDmg, originOverride: tPos);
                if (target.Hp <= target.MaxHp * 0.35)
                    FireReactiveTrigger(target, SkillTriggerKind.OnLowVitals, attacker, content, outbox, triggerDamageAmount: finalDmg, originOverride: tPos);
            }
        }

        if (target.Hp <= 0)
        {
            if (TryPreventDeathOrConditionalMortality(attacker, target, element, attackLayer, content, outbox))
                return;

            FireReactiveTrigger(attacker, SkillTriggerKind.OnKill, target, content, outbox, triggerDamageAmount: finalDmg, originOverride: tPos);
            HandleActorDeath(attacker, target, outbox);
        }
    }

    private void HandleActorDeath(LiveActorState killer, LiveActorState victim, List<OutboundEnvelope> outbox)
    {
        var archonDeathPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
        OnAbsoluteSentenceVictimDied(victim, archonDeathPos, outbox);
        OnMyceliumInfectedActorDied(victim, archonDeathPos);
        if (IsHumanPlayer(victim))
        {
            _archonRecentDeadAllies.Add(new ArchonDeadAllyRecord(
                victim.EntityId,
                CurrentTick,
                archonDeathPos,
                Math.Max(1, victim.MaxHp),
                victim.MaxPrimaryResource));
        }
        victim.EternalFlameOwnerEntityId = 0;
        victim.SovereignWillControllerEntityId = 0;
        victim.SovereignWillAssignedTargetId = 0;
        if (killer.IsSummon && killer.ActiveAutonomousArchetype == AutonomousEntityArchetype.CorpseExtractedArmy &&
            _actors.TryGetValue(killer.OwnerEntityId, out var monarchOwner) && killer.SummonArchetypeTag is not null)
        {
            var vIdx = monarchOwner.ExtractedArmyVault.FindIndex(s => s.SoldierId == killer.SummonArchetypeTag);
            if (vIdx >= 0)
            {
                var curS = monarchOwner.ExtractedArmyVault[vIdx];
                monarchOwner.ExtractedArmyVault[vIdx] = curS with { BattlesWon = curS.BattlesWon + 1 };
            }
        }

        if (victim.IsSummon)
        {
            if (_actors.TryGetValue(victim.OwnerEntityId, out var sOwner))
            {
                OnAutonomousEntityDespawning(victim, sOwner, wasKilledInCombat: true, outbox);
                OnCapturedSpiritSummonDied(victim, sOwner, outbox);
                if (victim.IsRikaToggleGuardian && !string.IsNullOrEmpty(victim.RikaToggleSkillId))
                    DeactivateSustainedToggle(sOwner, victim.RikaToggleSkillId, "desativada (Guardia abatida)", _contentStore.Current, outbox, applyOffCooldown: true);
            }
            TryAutoTargetNextEnemyOnKill(victim, outbox);
            DespawnActor(victim.EntityId, outbox);
            return;
        }

        if (victim.IsRitualTrialEntity)
        {
            if (!victim.RitualInvalidatedByInterference &&
                !string.IsNullOrEmpty(victim.SummonArchetypeTag) &&
                _actors.TryGetValue(victim.RitualChallengerEntityId, out var challenger))
            {
                challenger.UnlockedTamedSummonTags.Add(victim.SummonArchetypeTag);
            }
            TryAutoTargetNextEnemyOnKill(victim, outbox);
            DespawnActor(victim.EntityId, outbox);
            return;
        }

        if (victim.IsSimulatedAdventurerNpc)
        {
            var simPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
            OnSimulatedNpcDied(victim, simPos, outbox);
            TryAutoTargetNextEnemyOnKill(victim, outbox);
            DespawnActor(victim.EntityId, outbox);
            return;
        }

        if (victim.IsMonster)
        {
            var mDeathPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
            LiveActorState? xpOwner = killer;
            if (killer.IsSummon && killer.OwnerEntityId != 0)
                xpOwner = _actors.GetValueOrDefault(killer.OwnerEntityId);
            else if (killer.IsMyceliumInfected && killer.MyceliumOwnerEntityId != 0)
                xpOwner = _actors.GetValueOrDefault(killer.MyceliumOwnerEntityId);
            else if (killer.IsUnderSovereignWill && killer.SovereignWillControllerEntityId != 0)
                xpOwner = _actors.GetValueOrDefault(killer.SovereignWillControllerEntityId);
            else if (!IsHumanPlayer(killer) && victim.HasEternalFlame && victim.EternalFlameOwnerEntityId != 0)
                xpOwner = _actors.GetValueOrDefault(victim.EternalFlameOwnerEntityId);
            else if (!IsHumanPlayer(killer) && victim.AbsoluteSentenceOwnerEntityId != 0)
                xpOwner = _actors.GetValueOrDefault(victim.AbsoluteSentenceOwnerEntityId);
            var xpGain = 25 + (victim.Level * 20);
            var mTmpl = victim.MonsterTemplateId is not null
                ? _contentStore.Current.Monsters.GetValueOrDefault(victim.MonsterTemplateId)
                : null;

            var goldDrop = 0;
            var itemsDrop = new List<OwnedItemStack>();
            if (mTmpl is not null)
            {
                var killerLuck = xpOwner is not null ? GetEffectiveLuckBonus(xpOwner) : 0.0;
                (goldDrop, itemsDrop) = EconomyPvpAndWorldRules.RollMonsterLoot(
                    mTmpl,
                    _rng,
                    () => $"loot_{AllocateObjectSequence()}",
                    _contentStore.Current.Items,
                    _contentStore.Current.ItemSkillRules,
                    luckBonus: killerLuck);
            }

            // Aplica multiplicadores de Foco da Hunt (XP / Ouro / Loot), Boss de 1h e avisos de Baús Protegidos!
            ApplyInfiniteWorldKillHooksLocked(xpOwner, victim, mDeathPos, ref xpGain, ref goldDrop, itemsDrop, _contentStore.Current, outbox);

            var isBigBangBatch = _activeBigBangBatch is not null && xpOwner is not null && xpOwner.EntityId == _activeBigBangBatch.CasterEntityId;
            if (xpOwner is not null && IsHumanPlayer(xpOwner))
            {
                if (isBigBangBatch)
                {
                    _activeBigBangBatch!.TotalXp += xpGain;
                }
                else if (!string.IsNullOrEmpty(xpOwner.PartyId))
                {
                    var partyMembersInAoi = _actors.Values
                        .Where(a => IsHumanPlayer(a) && a.PartyId == xpOwner.PartyId && a.Hp > 0 &&
                                    _grid.GetEntity(a.EntityId) is { } mb && mb.Position.IsSameFloor(mDeathPos) &&
                                    mb.Position.ChebyshevDistance2D(mDeathPos) <= 14)
                        .ToList();

                    if (partyMembersInAoi.Count > 1)
                    {
                        var shared = Math.Max(10, (int)Math.Round((xpGain * 1.15) / partyMembersInAoi.Count));
                        foreach (var member in partyMembersInAoi)
                            GrantPlayerXp(member, shared, outbox);
                    }
                    else
                    {
                        GrantPlayerXp(xpOwner, xpGain, outbox);
                    }
                }
                else
                {
                    GrantPlayerXp(xpOwner, xpGain, outbox);
                }
            }

            if (mTmpl is not null)
            {
                // Proteção contra azar (Pity System) para bosses: se não veio item raro, chance sobe a cada kill sem raro!
                if (mTmpl.IsBoss && xpOwner is not null && IsHumanPlayer(xpOwner))
                {
                    var rareEntries = mTmpl.LootTable?
                        .Where(lt => _contentStore.Current.Items.TryGetValue(lt.ItemTemplateId, out var idf) && idf.Rarity >= ItemRarity.Rare)
                        .ToList();
                    if (rareEntries is { Count: > 0 })
                    {
                        var gotRare = itemsDrop.Any(it => _contentStore.Current.Items.TryGetValue(it.TemplateId, out var idf) && idf.Rarity >= ItemRarity.Rare);
                        if (!gotRare)
                        {
                            var pityEntry = rareEntries[0];
                            var pityChance = ComputeEffectiveBossRareDropChance(xpOwner, mTmpl.Id, pityEntry.DropChance);
                            if (_rng.NextDouble01() < pityChance)
                            {
                                itemsDrop.Add(CreateOwnedItemInstance(pityEntry.ItemTemplateId, 1));
                                gotRare = true;
                            }
                        }
                        RecordBossRareDropOutcome(xpOwner, mTmpl.Id, gotRare);
                    }
                }

                if (goldDrop > 0 || itemsDrop.Count > 0)
                {
                    if (isBigBangBatch && xpOwner is not null && IsHumanPlayer(xpOwner))
                    {
                        // Big Bang coleta ouro e itens diretamente de TODOS os inimigos do mapa (inclusive fora da tela!)
                        // respeitando o Filtro de Raridade, Cap e 60 slots sem inundar a rede com 1000 corpos/syncs!
                        if (goldDrop > 0)
                        {
                            xpOwner.Gold += goldDrop;
                            _activeBigBangBatch!.TotalGold += goldDrop;
                        }
                        var itemsLookup = _contentStore.Current.Items;
                        var maxCapOz = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(xpOwner.Level, xpOwner.Might, _contentStore.Current.CombatRules);
                        var carriedOz = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(xpOwner.CarriedItems, itemsLookup);
                        var freeCapOz = Math.Max(0, maxCapOz - carriedOz);
                        var backpackCount = xpOwner.CarriedItems.Count(i => !i.EquippedSlot.HasValue);

                        foreach (var stack in itemsDrop)
                        {
                            var tmpl = itemsLookup.GetValueOrDefault(stack.TemplateId);
                            if (ShouldIgnoreItemByLootFilter(xpOwner, tmpl))
                                continue;
                            var unitOz = Math.Max(1, tmpl?.WeightOz ?? 10);
                            var needOz = unitOz * Math.Max(1, stack.Quantity);
                            var isStackable = tmpl is not null && tmpl.Slot == EquipmentSlotKind.Consumable;
                            if (needOz > freeCapOz)
                                continue;
                            if (isStackable)
                            {
                                var existingIdx = xpOwner.CarriedItems.FindIndex(i => !i.EquippedSlot.HasValue && i.TemplateId == stack.TemplateId);
                                if (existingIdx >= 0)
                                {
                                    var cur = xpOwner.CarriedItems[existingIdx];
                                    xpOwner.CarriedItems[existingIdx] = cur with { Quantity = cur.Quantity + stack.Quantity };
                                    freeCapOz -= needOz;
                                    _activeBigBangBatch!.TotalItemsLooted++;
                                    continue;
                                }
                            }
                            if (backpackCount >= EconomyPvpAndWorldRules.MaxBackpackSlots)
                                continue;
                            xpOwner.CarriedItems.Add(stack with { EquippedSlot = null });
                            backpackCount++;
                            freeCapOz -= needOz;
                            _activeBigBangBatch!.TotalItemsLooted++;
                        }
                    }
                    else
                    {
                        var mCorpseId = $"corpse_{AllocateObjectSequence()}";
                        var mCorpse = new WorldCorpseContainer(
                            mCorpseId,
                            victim.CharacterId,
                            xpOwner?.CharacterId,
                            mDeathPos,
                            goldDrop,
                            itemsDrop,
                            CurrentTick + EconomyPvpAndWorldRules.KillerLootPriorityTicks,
                            CurrentTick + EconomyPvpAndWorldRules.CorpseExpirationTicks,
                            mTmpl.CorpseSpriteItemId,
                            mTmpl.NameKey,
                            xpOwner?.PartyId);
                        SpawnWorldCorpse(mCorpse, outbox);

                        if (xpOwner is not null && IsHumanPlayer(xpOwner))
                        {
                            var autoLooted = false;
                            var autoSkipped = 0;
                            if (xpOwner.Hp > 0 && xpOwner.AutoCombatConfig.AutoLootEnabled)
                            {
                                var suppressNotice = CurrentTick < xpOwner.LastAutoLootFullNoticeTick;
                                autoLooted = TryLootWorldCorpse(mCorpseId, xpOwner, out var autoGold, out var autoItems, out autoSkipped, outbox, bypassDistanceCheck: true, suppressCapFullNotice: suppressNotice);
                                if (autoLooted)
                                {
                                    var skipSuffix = autoSkipped > 0 ? $" ({autoSkipped} ignorado(s))" : string.Empty;
                                    outbox.Add(new OutboundEnvelope(
                                        xpOwner.EntityId,
                                        new SystemLogMessagePacket(0, $"Auto-Loot: +{autoGold} ouro, {autoItems} item(ns){skipSuffix}.")));
                                }
                                else if (autoSkipped == 0 && _worldCorpses.ContainsKey(mCorpseId))
                                {
                                    xpOwner.LastAutoLootFullNoticeTick = CurrentTick + 100;
                                }
                            }

                            if (!autoLooted && autoSkipped == 0)
                            {
                                outbox.Add(new OutboundEnvelope(
                                    xpOwner.EntityId,
                                    new SystemLogMessagePacket(1, $"Saque em corpo: {goldDrop} ouro, {itemsDrop.Count} item(ns).")));
                            }
                        }
                    }
                }

                // Boss de Hunt 1h tem seu próprio cronômetro exato de 3600s em _huntBossNextSpawnTick;
                // Reforços temporários de Enrage de Boss Final não entram em _pendingRespawns!
                if (!victim.IsHuntOneHourBoss && !victim.IsTemporaryReinforcement)
                {
                    var respTicks = victim.CalibratedRespawnTicks > 0 ? victim.CalibratedRespawnTicks : 200UL;
                    _pendingRespawns.Add(new ScheduledRespawn(
                        CurrentTick + respTicks,
                        victim.MonsterTemplateId!,
                        victim.HomeSpawn,
                        victim.OwningHuntId,
                        respTicks,
                        ScaledTargetLevel: IsInfiniteWorldV3Enabled ? victim.Level : 0,
                        HuntFocus: victim.OwningHuntFocus,
                        OwningRegionKey: victim.OwningRegionKey,
                        GuardedChestId: victim.GuardedChestId,
                        OwningDungeonId: victim.OwningDungeonId,
                        IsDungeonFinalBoss: victim.IsDungeonFinalBoss,
                        IsElite: victim.IsElite,
                        DungeonFloorDepth: victim.DungeonFloorDepth,
                        IsDungeonMiniBoss: victim.IsDungeonMiniBoss));
                }
            }

            if (!isBigBangBatch)
                TryAutoTargetNextEnemyOnKill(victim, outbox);
            DespawnActor(victim.EntityId, outbox);

            // Skill 5 (Micélio Primordial): criaturas infectadas só contaminam um inimigo APÓS MATÁ-LO!
            if (killer.IsMyceliumInfected && !victim.IsMyceliumInfected &&
                _actors.TryGetValue(killer.MyceliumOwnerEntityId, out var mycOwner))
            {
                ConvertKilledMonsterToMyceliumHost(mycOwner, victim, mDeathPos, outbox);
            }
            return;
        }

        // Penalidade de Morte Estilo Tibia (PvP e PvE): verifica antes Vidas Extras do Porão (Dead Cat / 1Up! / Guppy's Collar)!
        var contentOnDeath = _contentStore.Current;
        if (!_bypassResurrectionOnDeath && TryConsumePoraoExtraLifeOnLethal(victim, contentOnDeath, outbox))
            return;

        var rulesOnDeath = contentOnDeath.CombatRules;
        var deathCoord = _grid.GetEntity(victim.EntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
        var effectiveKiller = killer.IsSummon && _actors.TryGetValue(killer.OwnerEntityId, out var kOwner) ? kOwner : killer;
        WorldTelemetry.RecordDeath(deathCoord, victim.Level, effectiveKiller.MonsterTemplateId ?? effectiveKiller.Name, CurrentTick);
        var isPvpDeath = IsHumanPlayer(effectiveKiller) && effectiveKiller.EntityId != victim.EntityId;

        if (isPvpDeath)
        {
            var wasJustifiedKill = victim.AggressorMark != PvpAggressorMark.None ||
                effectiveKiller.JustifiedSelfDefenseTargets.Contains(victim.EntityId);

            if (!wasJustifiedKill)
            {
                effectiveKiller.UnjustifiedPvpKills++;
                var pvpRules = contentOnDeath.PvpRules;
                if (effectiveKiller.UnjustifiedPvpKills >= pvpRules.SerialAggressorKillThreshold)
                {
                    SetActorAggressorMark(
                        effectiveKiller,
                        PvpAggressorMark.SerialAggressor,
                        CurrentTick + SimClock.MsToTicks(pvpRules.SerialAggressorDurationMs),
                        outbox);
                }
                else
                {
                    SetActorAggressorMark(
                        effectiveKiller,
                        PvpAggressorMark.Aggressor,
                        CurrentTick + SimClock.MsToTicks(pvpRules.AggressorMarkDurationMs),
                        outbox);
                }
            }
        }

        var dropResult = victim.AggressorMark == PvpAggressorMark.SerialAggressor
            ? EconomyPvpAndWorldRules.ComputeSerialAggressorFullDrops(victim.CarriedItems, victim.Gold)
            : isPvpDeath
                ? EconomyPvpAndWorldRules.ComputeTibiaStylePvpDrops(victim.CarriedItems, victim.Gold, contentOnDeath.Items, _rng)
                : EconomyPvpAndWorldRules.ComputeTibiaStyleDeathDrops(
                    victim.CarriedItems,
                    victim.Gold,
                    contentOnDeath.Items,
                    _rng,
                    rulesOnDeath.PveBackpackDropChance,
                    rulesOnDeath.PveEquipmentDropChance,
                    goldLossRatio: 0.15);

        victim.CarriedItems.Clear();
        victim.CarriedItems.AddRange(dropResult.SurvivingItems);
        victim.Gold = Math.Max(0, victim.Gold - dropResult.DroppedGold);

        var xpLossPct = isPvpDeath ? rulesOnDeath.PvpDeathXpLossPercent : rulesOnDeath.PveDeathXpLossPercent;
        var oldLevel = victim.Level;
        victim.HighestLevelReached = Math.Max(victim.HighestLevelReached, oldLevel);
        var (newLevel, newXp, _) = EconomyPvpAndWorldRules.ApplyDeathExperiencePenalty(
            victim.Level,
            victim.Xp,
            xpLossPct,
            dropResult.AmuletConsumedAndProtectedAll,
            XpForNextLevel);

        if (newLevel < oldLevel)
        {
            var lostLevels = oldLevel - newLevel;
            victim.MaxHp = Math.Max(100, victim.MaxHp - (18 * lostLevels));
            victim.MaxPrimaryResource = Math.Max(50, victim.MaxPrimaryResource - (8 * lostLevels));
            victim.BaseAttackPower = Math.Max(10, victim.BaseAttackPower - (3 * lostLevels));
            victim.BaseDefense = Math.Max(1, victim.BaseDefense - lostLevels);
        }
        victim.Level = newLevel;
        victim.Xp = newXp;
        // Desliga todas as skills toggle ativas antes de recalcular vida/mana máximas no respawn!
        DeactivateAllSustainedToggles(victim, contentOnDeath, outbox);

        // Ao morrer, todas as relíquias do Porão são roletadas aleatoriamente (sem perder quantidade!)
        RerollAllPoraoRelicsOnDeath(victim, contentOnDeath, outbox);

        victim.ForbidSelfHealFromVow = false;
        victim.ForbidSelfHealFromVowUntilTick = 0;
        RecalculateEquipmentBonuses(victim, contentOnDeath);
        ApplyAggregatedVocationAndTreeStats(victim, contentOnDeath);
        TryAutoEquipBestItems(victim, contentOnDeath, outbox);

        if (!dropResult.AmuletConsumedAndProtectedAll && (dropResult.DroppedGold > 0 || dropResult.DroppedItems.Count > 0))
        {
            var corpseId = $"corpse_{AllocateObjectSequence()}";
            var pCorpse = new WorldCorpseContainer(
                corpseId,
                victim.CharacterId,
                isPvpDeath ? killer.CharacterId : null,
                deathCoord,
                dropResult.DroppedGold,
                dropResult.DroppedItems,
                isPvpDeath ? CurrentTick + EconomyPvpAndWorldRules.KillerLootPriorityTicks : CurrentTick,
                CurrentTick + EconomyPvpAndWorldRules.CorpseExpirationTicks,
                SpriteItemId: 3058,
                OwnerNameOrKey: victim.Name,
                KillerPartyId: isPvpDeath ? killer.PartyId : null);
            SpawnWorldCorpse(pCorpse, outbox);
        }

        victim.CombatLockUntilTick = 0;
        victim.JustifiedSelfDefenseTargets.Clear();
        if (victim.AggressorMark == PvpAggressorMark.Aggressor)
            SetActorAggressorMark(victim, PvpAggressorMark.None, 0, outbox);

        victim.LockedTargetEntityId = 0;
        victim.ActiveDots.Clear();
        victim.MovementLockedUntilTick = 0;
        victim.Hp = victim.MaxHp;
        victim.PrimaryResource = victim.MaxPrimaryResource;

        if (_activeDomains.RemoveAll(d => d.OwnerEntityId == victim.EntityId) > 0)
            SpatialDomainRules.RefreshClashFlags(_activeDomains);

        var respawnPos = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, StarterRegionMapBuilder.TempleSpawn);
        var oldPos = _grid.GetEntity(victim.EntityId)?.Position ?? respawnPos;
        _grid.TryTeleportEntity(victim.EntityId, respawnPos);
        _aoi.Upsert(victim.EntityId, respawnPos);

        outbox.Add(new OutboundEnvelope(victim.EntityId, new ActorDiedPacket(victim.EntityId, killer.Name, respawnPos)));
        outbox.Add(new OutboundEnvelope(
            victim.EntityId,
            new ProgressDeltaPacket(victim.EntityId, victim.Level, victim.Xp, XpForNextLevel(victim.Level))));
        outbox.Add(new OutboundEnvelope(
            victim.EntityId,
            new VitalsAndCooldownDeltaPacket(victim.EntityId, victim.Hp, victim.MaxHp, victim.PrimaryResource, victim.MaxPrimaryResource, null, 0, null, 0)));
        SendInventorySync(victim, outbox);
        EmitCharacterTreeSync(victim, contentOnDeath, outbox);
        EmitCharacterAttributesSync(victim, outbox);

        foreach (var other in _actors.Values)
        {
            if (other.EntityId == victim.EntityId)
                continue;
            if (other.LockedTargetEntityId == victim.EntityId)
                other.LockedTargetEntityId = 0;
            if (IsHumanPlayer(other) && other.KnownAoiEntities.Remove(victim.EntityId))
                outbox.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(victim.EntityId)));
        }
        if (_grid.GetEntity(victim.EntityId) is { } respawnBody)
        {
            victim.KnownAoiEntities.Add(victim.EntityId);
            outbox.Add(new OutboundEnvelope(victim.EntityId, BuildSpawnPacket(victim, respawnBody)));
        }
        SendViewportIfMovedFar(victim, respawnPos, force: true, outbox);
        SyncObserverAoi(victim, outbox);
        BroadcastSpawnToNearbyPlayers(victim, respawnPos, outbox);
    }

    private void GrantPlayerXp(LiveActorState player, int xpGain, List<OutboundEnvelope> outbox)
    {
        player.Xp += xpGain;
        var leveledUp = false;
        while (player.Level < SixPathTreeEngine.MaxPlayerLevel && player.Xp >= XpForNextLevel(player.Level))
        {
            player.Xp -= XpForNextLevel(player.Level);
            player.Level++;
            if (player.Level > player.HighestLevelReached)
                player.HighestLevelReached = player.Level;
            player.MaxHp += 18;
            player.MaxPrimaryResource += 8;
            player.BaseAttackPower += 3;
            player.BaseDefense += 1;
            player.Hp = player.MaxHp;
            player.PrimaryResource = player.MaxPrimaryResource;
            leveledUp = true;
        }

        outbox.Add(new OutboundEnvelope(
            player.EntityId,
            new ProgressDeltaPacket(player.EntityId, player.Level, player.Xp, XpForNextLevel(player.Level))));

        if (leveledUp)
        {
            ApplyAggregatedVocationAndTreeStats(player, _contentStore.Current);
            TryAutoEquipBestItems(player, _contentStore.Current, outbox);
            EmitCharacterTreeSync(player, _contentStore.Current, outbox);
            EmitCharacterAttributesSync(player, outbox);
            outbox.Add(new OutboundEnvelope(
                player.EntityId,
                new VitalsAndCooldownDeltaPacket(
                    player.EntityId,
                    player.Hp,
                    player.MaxHp,
                    player.PrimaryResource,
                    player.MaxPrimaryResource,
                    null,
                    0,
                    null,
                    0)));
        }
    }

    public static long XpForNextLevel(int level)
    {
        var lv = Math.Max(1L, level);
        return 50L + (lv * lv * 20L);
    }

    private void StepStaggeredNaturalRegen(List<OutboundEnvelope> outbox)
    {
        // Limpeza de corpos expirados uma vez por segundo
        if (CurrentTick % SimClock.TickRateHz == 0 && _worldCorpses.Count > 0)
        {
            List<(string Id, TileCoord Pos)>? expired = null;
            foreach (var kv in _worldCorpses)
            {
                if (CurrentTick >= kv.Value.ExpiresAtTick)
                {
                    expired ??= [];
                    expired.Add((kv.Key, kv.Value.Position));
                }
            }
            if (expired is not null)
            {
                foreach (var e in expired)
                    RemoveWorldCorpse(e.Id, e.Pos, outbox);
            }
        }

        // Regeneração natural de 1 Hz escalonada deterministicamente por (EntityId + CurrentTick) % 20 == 0
        // (elimina picos de cauda p99 mantendo exatamente 1 pulso por segundo por entidade!)
        SnapshotActorsToBuffer();
        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var actor = _tickActorBuffer[idx];
            if (actor.Hp <= 0 || IsActorFrozenByArchonTimeStop(actor) || ((actor.EntityId + CurrentTick) % SimClock.TickRateHz) != 0 || !_actors.ContainsKey(actor.EntityId))
                continue;

            if (actor.IsMonster)
            {
                if (actor.PrimaryResource < actor.MaxPrimaryResource)
                    actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + 10);
                continue;
            }

            if (!IsHumanPlayer(actor))
                continue;

            var pos = _grid.GetEntity(actor.EntityId)?.Position ?? default;
            var inPz = _grid.IsProtectionZone(pos);
            var hpRegen = HasActiveHpDrainingToggle(actor) ? 0 : ((inPz ? 8 : 2) + Math.Max(0, actor.AttributeHpRegenBonus));
            var baseResRegen = Math.Max(5, actor.TreeEnergyRegenPerSecond) + actor.AttributeEnergyRegenBonus;
            if (CurrentTick < actor.AnimeZoneUntilTick)
                baseResRegen = (int)Math.Round(baseResRegen * 1.20);
            var resRegen = (CurrentTick < actor.PowerNullifiedUntilTick || HasActiveResourceDrainingToggle(actor))
                ? 0
                : (inPz ? baseResRegen + 5 : baseResRegen);

            StepEnergySystemsPerSecond(actor, _contentStore.Current, outbox);

            if (actor.Hp < actor.MaxHp || actor.PrimaryResource < actor.MaxPrimaryResource)
            {
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + hpRegen);
                actor.PrimaryResource = Math.Min(actor.MaxPrimaryResource, actor.PrimaryResource + resRegen);
                outbox.Add(new OutboundEnvelope(
                    actor.EntityId,
                    new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
            }
        }
    }

    private readonly List<TileCoord> _activeHumanPositionsBuffer = [];

    private void StepMonstersAndSummonsRealtimeAi(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        SnapshotActorsToBuffer();
        _activeHumanPositionsBuffer.Clear();
        for (var i = 0; i < _tickActorBuffer.Count; i++)
        {
            var a = _tickActorBuffer[i];
            if ((IsHumanPlayer(a) || a.IsSummon) && a.Hp > 0 && _grid.GetEntity(a.EntityId) is { } hb)
                _activeHumanPositionsBuffer.Add(hb.Position);
        }

        for (var idx = 0; idx < _tickActorBuffer.Count; idx++)
        {
            var aiActor = _tickActorBuffer[idx];
            if ((!aiActor.IsMonster && !aiActor.IsSummon) || aiActor.IsTrainingDummy || aiActor.IsNpc || aiActor.Hp <= 0 || !_actors.ContainsKey(aiActor.EntityId))
                continue;
            if (CurrentTick < aiActor.MovementLockedUntilTick || aiActor.IsIsolatedInPocketOrCapsule || IsActorFrozenByTimeStop(aiActor) ||
                IsActorKneelingBySubmission(aiActor) || aiActor.IsMyceliumInfected || aiActor.IsUnderSovereignWill)
                continue;

            var mBody = _grid.GetEntity(aiActor.EntityId);
            if (mBody is null)
                continue;

            if (aiActor.IsSummon)
            {
                StepSummonAi(aiActor, mBody, content, outbox);
                continue;
            }

            // Otimização O(1) para mundo infinito com centenas de salas/andares de dungeons:
            // Monstros ociosos em seu posto sem nenhum jogador no mesmo andar a <= 24 SQMs permanecem dormentes!
            if (aiActor.LockedTargetEntityId == 0 &&
                mBody.Position.IsSameFloor(aiActor.HomeSpawn) &&
                mBody.Position.ChebyshevDistance2D(aiActor.HomeSpawn) <= 2)
            {
                var anyPlayerNear = false;
                for (var hi = 0; hi < _activeHumanPositionsBuffer.Count; hi++)
                {
                    var hp = _activeHumanPositionsBuffer[hi];
                    if (hp.Z == mBody.Position.Z && hp.ChebyshevDistance2D(mBody.Position) <= 24)
                    {
                        anyPlayerNear = true;
                        break;
                    }
                }
                if (!anyPlayerNear)
                    continue;
            }

            MonsterTemplateDefinition? tmpl = null;
            if (aiActor.MonsterTemplateId is not null)
                content.Monsters.TryGetValue(aiActor.MonsterTemplateId, out tmpl);

            // Regra de Leash:
            // - Bosses (e monstros presos em outro andar ou muito distantes): retornam ao HomeSpawn e restauram HP;
            // - Monstros comuns que excedem LeashRadiusSqm: soltam o alvo e caminham de volta ao posto sem "sumir do nada" na frente do jogador!
            var sameFloorAsHome = mBody.Position.IsSameFloor(aiActor.HomeSpawn);
            var distFromHome = mBody.Position.ChebyshevDistance2D(aiActor.HomeSpawn);
            var mustTeleportHome = !sameFloorAsHome ||
                (aiActor.IsBoss && distFromHome > aiActor.LeashRadiusSqm) ||
                (!aiActor.IsBoss && distFromHome > aiActor.LeashRadiusSqm + 14);

            if (mustTeleportHome)
            {
                aiActor.LockedTargetEntityId = 0;
                aiActor.Hp = aiActor.MaxHp;
                var homeFree = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, aiActor.HomeSpawn, aiActor.FootprintW, aiActor.FootprintH);
                if (_grid.TryTeleportEntity(aiActor.EntityId, homeFree))
                {
                    _aoi.Upsert(aiActor.EntityId, homeFree);
                    foreach (var obs in _actors.Values)
                    {
                        if (obs.LockedTargetEntityId == aiActor.EntityId)
                            obs.LockedTargetEntityId = 0;
                        if (IsHumanPlayer(obs) && obs.KnownAoiEntities.Remove(aiActor.EntityId))
                            outbox.Add(new OutboundEnvelope(obs.EntityId, new EntityDespawnPacket(aiActor.EntityId)));
                    }
                    BroadcastSpawnToNearbyPlayers(aiActor, homeFree, outbox);
                }
                continue;
            }

            if (!aiActor.IsBoss && distFromHome > aiActor.LeashRadiusSqm)
            {
                aiActor.LockedTargetEntityId = 0;
                if (CurrentTick >= mBody.NextStepAllowedTick)
                    TryStepToward(aiActor, aiActor.HomeSpawn, outbox, stopRangeSqm: 0);
                continue;
            }

            LiveActorState? target = null;
            if (aiActor.LockedTargetEntityId != 0 && _actors.TryGetValue(aiActor.LockedTargetEntityId, out var curTarget) && curTarget.Hp > 0)
            {
                var tb = _grid.GetEntity(curTarget.EntityId);
                if (tb is not null && tb.Position.IsSameFloor(mBody.Position) &&
                    !_grid.IsProtectionZone(tb.Position) &&
                    mBody.Position.ChebyshevDistance2D(tb.Position) <= aiActor.AggroRadiusSqm + 3)
                {
                    target = curTarget;
                }
            }

            // Troca dinâmica de alvo (TargetSwitchChance) periódica quando há múltiplos adversários no raio de aggro
            var shouldAttemptRetarget = target is not null && tmpl is { TargetSwitchChance: > 0 } && (CurrentTick % 20 == 0) &&
                _rng.NextDouble01() < tmpl.TargetSwitchChance;

            if (target is null || shouldAttemptRetarget)
            {
                var previousTargetId = target?.EntityId ?? 0UL;
                LiveActorState? bestCandidate = null;
                var bestDist = int.MaxValue;

                foreach (var candidateId in _aoi.QueryViewport(mBody.Position, aiActor.AggroRadiusSqm + 6, aiActor.AggroRadiusSqm + 6))
                {
                    if (shouldAttemptRetarget && candidateId == previousTargetId)
                        continue;
                    if (!_actors.TryGetValue(candidateId, out var p) || (p.IsMonster && !p.IsSummon) || p.Hp <= 0)
                        continue;
                    var pb = _grid.GetEntity(p.EntityId);
                    if (pb is null || !pb.Position.IsSameFloor(mBody.Position) || _grid.IsProtectionZone(pb.Position) || !CanObserverPerceiveActor(aiActor, p))
                        continue;
                    var effectiveAggro = (int)Math.Round(aiActor.AggroRadiusSqm * GetActorCurseAggroMultiplier(p));
                    var d = mBody.Position.ChebyshevDistance2D(pb.Position);
                    if (d <= effectiveAggro && d < bestDist)
                    {
                        bestDist = d;
                        bestCandidate = p;
                    }
                }

                if (bestCandidate is not null)
                {
                    target = bestCandidate;
                    aiActor.LockedTargetEntityId = target.EntityId;
                }
                else if (target is null)
                {
                    aiActor.LockedTargetEntityId = 0;
                }
            }

            if (target is null)
                continue;

            var targetBody = _grid.GetEntity(target.EntityId);
            if (targetBody is null || !mBody.Position.IsSameFloor(targetBody.Position) || _grid.IsProtectionZone(targetBody.Position))
            {
                aiActor.LockedTargetEntityId = 0;
                continue;
            }
            var dist = mBody.Position.ChebyshevDistance2D(targetBody.Position);
            var isFleeingLowHp = tmpl is { FleeBelowHpPercent: > 0 } &&
                aiActor.Hp <= Math.Max(1, (int)Math.Round(aiActor.MaxHp * tmpl.FleeBelowHpPercent));

            if (CurrentTick >= mBody.NextStepAllowedTick)
            {
                if (isFleeingLowHp)
                {
                    // Foge com pouca vida ("creature runs in low health") sem ultrapassar o raio de leash
                    if (distFromHome < Math.Max(4, aiActor.LeashRadiusSqm - 1))
                        TryStepAwayFrom(aiActor, targetBody.Position, outbox);
                }
                else if (dist > aiActor.PreferredAiRangeSqm ||
                         (aiActor.PreferredAiRangeSqm > 1 && !HasEffectiveLineOfSight(aiActor.EntityId, mBody.Position, targetBody.Position)))
                {
                    var stepped = TryStepToward(
                        aiActor,
                        targetBody.Position,
                        outbox,
                        stopRangeSqm: Math.Max(1, aiActor.PreferredAiRangeSqm),
                        requireLosAtStop: aiActor.PreferredAiRangeSqm > 1);
                    // Se bloqueado por body-block e possui TargetSwitchChance, troca para adversário adjacente acessível no mesmo andar!
                    if (!stepped && tmpl is { TargetSwitchChance: > 0 })
                    {
                        var adjacentAlt = _aoi.QueryViewport(mBody.Position, aiActor.AggroRadiusSqm, aiActor.AggroRadiusSqm)
                            .Where(id => id != target.EntityId &&
                                         _actors.TryGetValue(id, out var a) &&
                                         (!a.IsMonster || a.IsSummon) &&
                                         a.Hp > 0 &&
                                         _grid.GetEntity(a.EntityId) is { } ab &&
                                         ab.Position.IsSameFloor(mBody.Position) &&
                                         !_grid.IsProtectionZone(ab.Position) &&
                                         CanObserverPerceiveActor(aiActor, a))
                            .Select(id => _actors[id])
                            .OrderBy(a => _grid.GetEntity(a.EntityId)?.Position.ChebyshevDistance2D(mBody.Position) ?? 99)
                            .FirstOrDefault();

                        if (adjacentAlt is not null)
                        {
                            target = adjacentAlt;
                            aiActor.LockedTargetEntityId = target.EntityId;
                            targetBody = _grid.GetEntity(target.EntityId)!;
                            dist = mBody.Position.ChebyshevDistance2D(targetBody.Position);
                        }
                    }
                }
                else if (aiActor.PreferredAiRangeSqm >= 2 && dist < aiActor.PreferredAiRangeSqm)
                {
                    // Mantém distância ideal (kiting contínuo para criaturas à distância) sem cruzar o raio de leash
                    if (distFromHome < Math.Max(4, aiActor.LeashRadiusSqm - 1))
                        TryStepAwayFrom(aiActor, targetBody.Position, outbox);
                }
            }

            // Revalida andar e distância após eventual movimento antes de telegraph ou skills
            mBody = _grid.GetEntity(aiActor.EntityId);
            targetBody = _grid.GetEntity(target.EntityId);
            if (mBody is null || targetBody is null || !mBody.Position.IsSameFloor(targetBody.Position) || _grid.IsProtectionZone(targetBody.Position))
            {
                aiActor.LockedTargetEntityId = 0;
                continue;
            }
            dist = mBody.Position.ChebyshevDistance2D(targetBody.Position);

            // Boss com Telegraph Espacial: trava os tiles no chão com antecedência permitindo esquiva posicional!
            if (aiActor.IsBoss &&
                aiActor.TelegraphLeadTicks > 0 &&
                !string.IsNullOrWhiteSpace(aiActor.TelegraphSkillId) &&
                content.Skills.TryGetValue(aiActor.TelegraphSkillId, out var teleSkill) &&
                !_bossTelegraphs.Any(bt => bt.BossEntityId == aiActor.EntityId) &&
                (!aiActor.SkillCooldownUntilTick.TryGetValue(teleSkill.Id, out var teleCd) || CurrentTick >= teleCd) &&
                dist <= Math.Max(2, teleSkill.RangeSqm))
            {
                var facing = GridDirectionExtensions.FromVector(targetBody.Position.X - mBody.Position.X, targetBody.Position.Y - mBody.Position.Y, mBody.Facing);
                mBody.Facing = facing;

                IReadOnlyList<TileCoord> warningTiles = teleSkill.TileMaskId is not null && content.TileMasks.TryGetValue(teleSkill.TileMaskId, out var tMask)
                    ? TileMaskGeometry.ProjectMask(tMask, mBody.Position, facing, _grid, teleSkill.RequiresLineOfSight)
                    : [targetBody.Position];

                var warnVisual = new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#FF1744", "#B71C1C", "#FFD54F", 88801, 6, 1.15f);
                _bossTelegraphs.Add(new PendingBossTelegraph(
                    aiActor.EntityId,
                    teleSkill.Id,
                    CurrentTick + aiActor.TelegraphLeadTicks,
                    warningTiles,
                    teleSkill.Visual));

                aiActor.SkillCooldownUntilTick[teleSkill.Id] = CurrentTick + aiActor.TelegraphLeadTicks + SimClock.MsToTicks(teleSkill.CooldownMs);
                BroadcastToAoiPlayers(mBody.Position, new TileEffectVfxPacket("telegraph_warning", warnVisual, aiActor.TelegraphLeadTicks, warningTiles), outbox);
                continue;
            }

            // Rotação inteligente de skills em tempo real (invocações, áreas, projéteis e controle)
            // Enquanto um Boss está telegrafando seu ataque espacial, mantém foco no telegraph sem sobrepor outras skills.
            if (tmpl is not null && tmpl.SkillIds.Count > 0 && CurrentTick >= aiActor.GlobalCooldownUntilTick &&
                (!aiActor.IsBoss || !_bossTelegraphs.Any(bt => bt.BossEntityId == aiActor.EntityId)))
            {
                var facing = GridDirectionExtensions.FromVector(targetBody.Position.X - mBody.Position.X, targetBody.Position.Y - mBody.Position.Y, mBody.Facing);
                foreach (var skId in tmpl.SkillIds)
                {
                    if (!content.Skills.TryGetValue(skId, out var sk))
                        continue;
                    if (aiActor.SkillCooldownUntilTick.TryGetValue(skId, out var skCd) && CurrentTick < skCd)
                        continue;
                    if (aiActor.ExhaustUntilTick.TryGetValue(sk.ExhaustGroupId, out var exCd) && CurrentTick < exCd)
                        continue;

                    var isSummonSkill = sk.Effects.Any(e => e.Op == RealtimeEffectOpKind.SummonEntity);
                    if (isSummonSkill)
                    {
                        var maxSum = tmpl.MaxSummons > 0 ? tmpl.MaxSummons : 1;
                        var curSum = _actors.Values.Count(a => a.IsSummon && a.OwnerEntityId == aiActor.EntityId);
                        if (curSum >= maxSum)
                            continue;
                    }

                    var inSkillRange = sk.Targeting == SpatialTargetingMode.Self || dist <= Math.Max(1, sk.RangeSqm);
                    if (!inSkillRange)
                        continue;

                    var prevGlobal = aiActor.GlobalCooldownUntilTick;
                    HandleUseSkillIntent(aiActor, new UseSkillIntentPacket(skId, facing, target.EntityId, targetBody.Position), content, outbox);
                    if (aiActor.GlobalCooldownUntilTick > prevGlobal)
                        break;
                }
            }
        }
    }

    private void StepSummonAi(LiveActorState summon, SpatialEntityBody sBody, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (!_actors.TryGetValue(summon.OwnerEntityId, out var owner))
            return;

        // Regeneração natural de energia para invocações com skills (maldições do Geto ou invocações de monstros)
        if ((summon.CapturedSkillIds.Count > 0 || summon.MonsterTemplateId is not null) && CurrentTick % 20 == 0 && summon.PrimaryResource < summon.MaxPrimaryResource)
            summon.PrimaryResource = Math.Min(summon.MaxPrimaryResource, summon.PrimaryResource + 20);

        if (summon.CurrentSummonCommand == SummonCommandKind.HoldTile && summon.SummonHoldAnchorTile.HasValue)
        {
            summon.LockedTargetEntityId = 0;
            var anchor = summon.SummonHoldAnchorTile.Value;
            if (sBody.Position.IsSameFloor(anchor) && sBody.Position != anchor && CurrentTick >= sBody.NextStepAllowedTick)
                TryStepToward(summon, anchor, outbox, stopRangeSqm: 0);
            return;
        }

        if (_grid.GetEntity(owner.EntityId) is { } currentOwnerBody && !sBody.Position.IsSameFloor(currentOwnerBody.Position))
        {
            summon.LockedTargetEntityId = 0;
            var followPos = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, currentOwnerBody.Position, summon.FootprintW, summon.FootprintH);
            if (_grid.TryTeleportEntity(summon.EntityId, followPos))
            {
                _aoi.Upsert(summon.EntityId, followPos);
                foreach (var obs in _actors.Values)
                {
                    if (IsHumanPlayer(obs) && obs.KnownAoiEntities.Remove(summon.EntityId))
                        outbox.Add(new OutboundEnvelope(obs.EntityId, new EntityDespawnPacket(summon.EntityId)));
                }
                BroadcastSpawnToNearbyPlayers(summon, followPos, outbox);
            }
            return;
        }

        // Valida se o alvo atual ainda é vivo, válido, no mesmo andar, fora de PZ e ofensivamente atacável
        if (summon.LockedTargetEntityId != 0)
        {
            if (!_actors.TryGetValue(summon.LockedTargetEntityId, out var curT) ||
                curT.Hp <= 0 ||
                _grid.GetEntity(curT.EntityId) is not { } curTb ||
                !sBody.Position.IsSameFloor(curTb.Position) ||
                _grid.IsProtectionZone(curTb.Position) ||
                !CanActorOffensivelyTarget(summon, curT) ||
                sBody.Position.ChebyshevDistance2D(curTb.Position) > 12)
            {
                summon.LockedTargetEntityId = 0;
            }
        }

        if (summon.CurrentSummonCommand is SummonCommandKind.DefendOwner or SummonCommandKind.Intercept &&
            _grid.GetEntity(owner.EntityId) is { } ownerBody)
        {
            var threat = _aoi.QueryViewport(ownerBody.Position, 7, 7)
                .Where(id => id != owner.EntityId &&
                             id != summon.EntityId &&
                             _actors.TryGetValue(id, out var a) &&
                             a.Hp > 0 &&
                             !a.IsNpc &&
                             !a.IsTrainingDummy &&
                             _grid.GetEntity(a.EntityId) is { } ab &&
                             ab.Position.IsSameFloor(sBody.Position) &&
                             !_grid.IsProtectionZone(ab.Position) &&
                             CanActorOffensivelyTarget(summon, a))
                .Select(id => _actors[id])
                .OrderByDescending(a => a.LockedTargetEntityId == owner.EntityId ? 1 : 0)
                .ThenBy(a => _grid.GetEntity(a.EntityId)?.Position.ChebyshevDistance2D(ownerBody.Position) ?? 99)
                .FirstOrDefault();

            if (threat is not null && _grid.GetEntity(threat.EntityId) is { } thBody && sBody.Position.IsSameFloor(thBody.Position))
            {
                summon.LockedTargetEntityId = threat.EntityId;
                TryCastCapturedSpiritSkills(summon, sBody, threat, thBody, content, outbox);
                var reqRange = Math.Max(1, summon.PreferredAiRangeSqm);
                if (sBody.Position.ChebyshevDistance2D(thBody.Position) > reqRange && CurrentTick >= sBody.NextStepAllowedTick)
                    TryStepToward(summon, thBody.Position, outbox, stopRangeSqm: reqRange, requireLosAtStop: reqRange > 1);
                return;
            }
        }

        // Prioriza alvo do dono se o dono está atacando alguém válido; caso contrário, TODA invocação (de jogador OU de monstro/boss!)
        // adquire automaticamente o inimigo hostil mais próximo (priorizando quem está atacando o dono)!
        if (summon.CurrentSummonCommand != SummonCommandKind.AttackTarget &&
            owner.LockedTargetEntityId != 0 &&
            _actors.TryGetValue(owner.LockedTargetEntityId, out var ownerTarget) &&
            ownerTarget.Hp > 0 &&
            CanActorOffensivelyTarget(summon, ownerTarget) &&
            _grid.GetEntity(ownerTarget.EntityId) is { } otb &&
            otb.Position.IsSameFloor(sBody.Position) &&
            !_grid.IsProtectionZone(otb.Position))
        {
            summon.LockedTargetEntityId = ownerTarget.EntityId;
        }

        if (summon.LockedTargetEntityId == 0 && !_grid.IsProtectionZone(sBody.Position))
        {
            var scanCenter = _grid.GetEntity(owner.EntityId)?.Position ?? sBody.Position;
            if (!scanCenter.IsSameFloor(sBody.Position))
                scanCenter = sBody.Position;

            var ownerIsPlayer = IsHumanPlayer(owner);
            var scanRadius = (summon.IsArchonReflectionClone || summon.IsArchonCreationCreature) ? 14 : 8;
            var autoTarget = _aoi.QueryViewport(scanCenter, scanRadius, scanRadius)
                .Where(id => id != owner.EntityId && id != summon.EntityId &&
                             _actors.TryGetValue(id, out var cand) &&
                             cand.Hp > 0 &&
                             !cand.IsNpc &&
                             !cand.IsTrainingDummy &&
                             (ownerIsPlayer ? (cand.IsMonster || (cand.IsSummon && _actors.TryGetValue(cand.OwnerEntityId, out var co) && co.IsMonster) || CanActorOffensivelyTarget(owner, cand)) : (!cand.IsMonster || (cand.IsSummon && _actors.TryGetValue(cand.OwnerEntityId, out var po) && IsHumanPlayer(po)))) &&
                             CanActorOffensivelyTarget(summon, cand) &&
                             _grid.GetEntity(cand.EntityId) is { } cb &&
                             cb.Position.IsSameFloor(sBody.Position) &&
                             !_grid.IsProtectionZone(cb.Position) &&
                             CanObserverPerceiveActor(summon, cand))
                .Select(id => _actors[id])
                .OrderByDescending(a => a.LockedTargetEntityId == owner.EntityId || a.LockedTargetEntityId == summon.EntityId ? 1 : 0)
                .ThenBy(a => _grid.GetEntity(a.EntityId)?.Position.ChebyshevDistance2D(sBody.Position) ?? 99)
                .ThenBy(a => a.EntityId)
                .FirstOrDefault();

            if (autoTarget is not null)
                summon.LockedTargetEntityId = autoTarget.EntityId;
        }

        if (summon.LockedTargetEntityId != 0 &&
            _actors.TryGetValue(summon.LockedTargetEntityId, out var target) &&
            target.Hp > 0 &&
            _grid.GetEntity(target.EntityId) is { } tBody &&
            sBody.Position.IsSameFloor(tBody.Position) &&
            !_grid.IsProtectionZone(tBody.Position))
        {
            var dist = sBody.Position.ChebyshevDistance2D(tBody.Position);
            var desiredRange = Math.Max(1, summon.PreferredAiRangeSqm);
            if (CurrentTick >= sBody.NextStepAllowedTick)
            {
                if (dist > desiredRange || (desiredRange > 1 && !HasEffectiveLineOfSight(summon.EntityId, sBody.Position, tBody.Position)))
                    TryStepToward(summon, tBody.Position, outbox, stopRangeSqm: desiredRange, requireLosAtStop: desiredRange > 1);
                else if (desiredRange >= 2 && dist < desiredRange)
                    TryStepAwayFrom(summon, tBody.Position, outbox);
            }

            // Revalida posição e conjura skills de forma inteligente (maldições do Geto OU invocações de monstros/bosses!)
            sBody = _grid.GetEntity(summon.EntityId) ?? sBody;
            dist = sBody.Position.ChebyshevDistance2D(tBody.Position);
            TryCastCapturedSpiritSkills(summon, sBody, target, tBody, content, outbox);

            // Se for uma das Dez Sombras ou Quimera do Megumi, escolhe inteligentemente a melhor habilidade canônica!
            if (summon.TenShadowAbilities.Count > 0 && CurrentTick >= summon.NextTenShadowAbilityTick && !_grid.IsProtectionZone(sBody.Position))
            {
                var abKind = SelectSmartTenShadowAbility(summon, owner, target, dist);
                ExecuteTenShadowAbility(summon, owner, sBody, abKind, target, tBody.Position, 0.72, outbox);
                summon.NextTenShadowAbilityTick = CurrentTick + 50; // a cada 2.5s
            }
            // Se for a Guardiã Espectral (Rika), desfere esmagamento espectral devastador em até 5 inimigos simultaneamente!
            else if (summon.IsRikaToggleGuardian && CurrentTick >= summon.NextTenShadowAbilityTick && dist <= ScaleAreaRadius(owner, 3, maxRadius: 5) && !_grid.IsProtectionZone(sBody.Position))
            {
                var rikaRange = ScaleAreaRadius(owner, 3, maxRadius: 5);
                var rikaDmg = Math.Max(
                    (int)Math.Round(summon.BaseAttackPower * 1.45),
                    ComputeChoreoDamage(owner, 2.35));
                var rikaTargets = FindRikaMultiTargets(summon, sBody, target, tBody, maxTargets: 5, rangeSqm: rikaRange);
                foreach (var (rt, rtBody) in rikaTargets)
                {
                    ApplyDamage(summon, rt, rikaDmg, DamageElement.Astral, outbox);
                    var rRot = MathF.Atan2(rtBody.Position.Y - sBody.Position.Y, rtBody.Position.X - sBody.Position.X);
                    BroadcastToAoiPlayers(
                        rtBody.Position,
                        new SkillCinematicVfxPacket("espelho_manifestacao_guardia", "vfx_yuta_rika_claw_slam", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, sBody.Position, rtBody.Position, rt.EntityId, 3.6f, 12, rRot),
                        outbox);
                }
                summon.NextTenShadowAbilityTick = CurrentTick + 32; // a cada 1.6s
            }
        }
        else if (_grid.GetEntity(owner.EntityId) is { } oBody &&
                 sBody.Position.IsSameFloor(oBody.Position) &&
                 sBody.Position.ChebyshevDistance2D(oBody.Position) > 2 &&
                 CurrentTick >= sBody.NextStepAllowedTick)
        {
            TryStepToward(summon, oBody.Position, outbox);
        }
    }

    private void TryCastCapturedSpiritSkills(
        LiveActorState summon,
        SpatialEntityBody sBody,
        LiveActorState target,
        SpatialEntityBody tBody,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < summon.GlobalCooldownUntilTick)
            return;
        if (_grid.IsProtectionZone(sBody.Position) || _grid.IsProtectionZone(tBody.Position))
            return;

        IReadOnlyList<string> skillPool = summon.CapturedSkillIds;
        if (skillPool.Count == 0 && !string.IsNullOrEmpty(summon.MonsterTemplateId) &&
            content.Monsters.TryGetValue(summon.MonsterTemplateId, out var mTmpl) && mTmpl.SkillIds.Count > 0)
        {
            skillPool = mTmpl.SkillIds;
        }
        if (skillPool.Count == 0)
            return;

        var dist = sBody.Position.ChebyshevDistance2D(tBody.Position);
        var facing = GridDirectionExtensions.FromVector(tBody.Position.X - sBody.Position.X, tBody.Position.Y - sBody.Position.Y, sBody.Facing);

        // Escolhe inteligentemente a melhor skill pronta (cura/escudo se ferido, controle/AoE/dano mais forte no alcance e LoS!)
        SpatialSkillDefinition? bestSkill = null;
        var bestScore = double.MinValue;

        if (summon.IsArchonReflectionClone)
            summon.PrimaryResource = summon.MaxPrimaryResource;

        foreach (var skId in skillPool)
        {
            if (!content.Skills.TryGetValue(skId, out var sk))
                continue;
            if (!summon.IsArchonReflectionClone && sk.Effects.Any(e => e.Op == RealtimeEffectOpKind.SummonEntity))
                continue; // Invocações comuns não invocam em cascata infinita
            if (!summon.IsArchonReflectionClone && summon.PrimaryResource < sk.ResourceCost)
                continue;
            if (summon.SkillCooldownUntilTick.TryGetValue(skId, out var skCd) && CurrentTick < skCd)
                continue;
            if (summon.ExhaustUntilTick.TryGetValue(sk.ExhaustGroupId, out var exCd) && CurrentTick < exCd)
                continue;

            var inRange = sk.Targeting == SpatialTargetingMode.Self || dist <= Math.Max(1, sk.RangeSqm);
            if (!inRange)
                continue;
            if (sk.RequiresLineOfSight && sk.Targeting != SpatialTargetingMode.Self &&
                !_grid.HasLineOfSight(sBody.Position, tBody.Position))
                continue;

            var isShieldOrSupport = sk.Targeting == SpatialTargetingMode.Self && sk.Effects.Any(e => e.Op is RealtimeEffectOpKind.ShieldBarrier or RealtimeEffectOpKind.SpeedModifier);
            if (isShieldOrSupport && summon.Hp > summon.MaxHp * 0.78 && summon.ShieldHp > 0)
                continue;

            var score = sk.Effects.Sum(e => e.PotencyMultiplier) * 10.0;
            if (isShieldOrSupport && summon.Hp <= summon.MaxHp * 0.65)
                score += 40.0;
            if (sk.Effects.Any(e => e.Op == RealtimeEffectOpKind.MovementControl) && CurrentTick >= target.MovementLockedUntilTick)
                score += 18.0;
            if (sk.RangeSqm >= dist && dist >= 2)
                score += 10.0;

            if (score > bestScore)
            {
                bestScore = score;
                bestSkill = sk;
            }
        }

        if (bestSkill is not null)
        {
            HandleUseSkillIntent(summon, new UseSkillIntentPacket(bestSkill.Id, facing, target.EntityId, tBody.Position), content, outbox);
        }
    }

    private void StepScheduledRespawns(List<OutboundEnvelope> outbox)
    {
        for (var i = _pendingRespawns.Count - 1; i >= 0; i--)
        {
            var r = _pendingRespawns[i];
            if (CurrentTick < r.RespawnAtTick)
                continue;

            _pendingRespawns.RemoveAt(i);
            TryProcessOutOfSightRespawn(r, outbox);
        }
    }

    private static bool IsHumanPlayer(LiveActorState actor) => !actor.IsMonster && !actor.IsSummon && !actor.IsNpc;

    private static double GetStanceAttackMultiplier(FightStance stance, CombatRulesDefinition rules) => stance switch
    {
        FightStance.Offensive => rules.OffensiveAttackMultiplier,
        FightStance.Defensive => rules.DefensiveAttackMultiplier,
        _ => rules.BalancedAttackMultiplier
    };

    private static double GetStanceDefenseMultiplier(FightStance stance, CombatRulesDefinition rules) => stance switch
    {
        FightStance.Offensive => rules.OffensiveDefenseMultiplier,
        FightStance.Defensive => rules.DefensiveDefenseMultiplier,
        _ => rules.BalancedDefenseMultiplier
    };

    private static GridDirection ChooseStepDirectionToward(TileCoord from, TileCoord to) =>
        (Math.Sign(to.X - from.X), Math.Sign(to.Y - from.Y)) switch
        {
            (0, -1) => GridDirection.North,
            (1, 0) => GridDirection.East,
            (0, 1) => GridDirection.South,
            (-1, 0) => GridDirection.West,
            (1, -1) => GridDirection.NorthEast,
            (1, 1) => GridDirection.SouthEast,
            (-1, 1) => GridDirection.SouthWest,
            (-1, -1) => GridDirection.NorthWest,
            _ => GridDirection.South
        };

    private void RefreshViewportForNearbyPlayers(TileCoord changedCoord, List<OutboundEnvelope> outbox)
    {
        foreach (var observerId in _aoi.QueryViewport(changedCoord, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && _grid.GetEntity(observerId) is { } ob)
                SendViewportIfMovedFar(obs, ob.Position, force: true, outbox);
        }
    }

    private void SendViewportIfMovedFar(LiveActorState player, TileCoord pos, bool force, List<OutboundEnvelope> outbox)
    {
        if (!force && player.LastViewportCenter.IsSameFloor(pos) && player.LastViewportCenter.ChebyshevDistance2D(pos) < 1)
            return;

        player.LastViewportCenter = pos;
        var topLeft = new TileCoord(pos.X - (ViewportWidth / 2), pos.Y - (ViewportHeight / 2), pos.Z);
        var tiles = _grid.ExtractViewportTerrainBytes(topLeft, ViewportWidth, ViewportHeight);
        outbox.Add(new OutboundEnvelope(player.EntityId, new ViewportTilesPacket(topLeft, ViewportWidth, ViewportHeight, tiles)));

        if (ActiveBakedWorld is not null || IsInfiniteWorldV3Enabled)
        {
            var richCells = _grid.ExtractRichViewportBytes(topLeft, ViewportWidth, ViewportHeight, out var anyRich);
            if (anyRich)
            {
                byte[]? upperCells = null;
                if (pos.Z < WorldGrid3D.MaxZ)
                {
                    var up = _grid.ExtractRichViewportBytes(new TileCoord(topLeft.X, topLeft.Y, (sbyte)(pos.Z + 1)), ViewportWidth, ViewportHeight, out var anyUp);
                    if (anyUp) upperCells = up;
                }
                outbox.Add(new OutboundEnvelope(player.EntityId, new RichViewportTilesPacket(topLeft, ViewportWidth, ViewportHeight, richCells, upperCells)));
            }
        }
    }

    public void SyncObserverAoi(LiveActorState observer, List<OutboundEnvelope> outbox)
    {
        var oBody = _grid.GetEntity(observer.EntityId);
        if (oBody is null)
            return;

        var nearbyList = _aoi.QueryViewport(oBody.Position, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm);
        var nearbyIds = new HashSet<ulong>(nearbyList.Count);
        for (var i = 0; i < nearbyList.Count; i++)
        {
            var cid = nearbyList[i];
            if (_actors.TryGetValue(cid, out var sub) && CanObserverPerceiveActor(observer, sub))
                nearbyIds.Add(cid);
        }

        List<ulong>? vanished = null;
        foreach (var knownId in observer.KnownAoiEntities)
        {
            if (!nearbyIds.Contains(knownId))
            {
                vanished ??= [];
                vanished.Add(knownId);
            }
        }
        if (vanished is not null)
        {
            for (var i = 0; i < vanished.Count; i++)
            {
                observer.KnownAoiEntities.Remove(vanished[i]);
                outbox.Add(new OutboundEnvelope(observer.EntityId, new EntityDespawnPacket(vanished[i])));
            }
        }

        foreach (var visibleId in nearbyIds)
        {
            if (!observer.KnownAoiEntities.Add(visibleId))
                continue;

            if (_actors.TryGetValue(visibleId, out var ent) && _grid.GetEntity(visibleId) is { } entBody)
                outbox.Add(new OutboundEnvelope(observer.EntityId, BuildSpawnPacket(ent, entBody)));
        }

        // Sincroniza corpos físicos com loot visíveis no andar Z atual sem alocações supérfluas quando não há corpos
        if (_worldCorpses.Count == 0)
        {
            if (observer.KnownAoiCorpses.Count > 0)
            {
                foreach (var gone in observer.KnownAoiCorpses)
                    outbox.Add(new OutboundEnvelope(observer.EntityId, new CorpseDespawnPacket(gone)));
                observer.KnownAoiCorpses.Clear();
            }
        }
        else
        {
            var nearbyCorpseIds = _worldCorpses.Values
                .Where(c => CurrentTick < c.ExpiresAtTick && c.Position.IsSameFloor(oBody.Position) && c.Position.ChebyshevDistance2D(oBody.Position) <= AoiHalfWidthSqm)
                .Select(c => c.CorpseId)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var goneCorpse in observer.KnownAoiCorpses.Where(id => !nearbyCorpseIds.Contains(id)).ToList())
            {
                observer.KnownAoiCorpses.Remove(goneCorpse);
                outbox.Add(new OutboundEnvelope(observer.EntityId, new CorpseDespawnPacket(goneCorpse)));
            }

            foreach (var cid in nearbyCorpseIds)
            {
                if (!observer.KnownAoiCorpses.Add(cid))
                    continue;
                var c = _worldCorpses[cid];
                outbox.Add(new OutboundEnvelope(
                    observer.EntityId,
                    new CorpseSpawnPacket(c.CorpseId, c.Position, c.SpriteItemId, c.OwnerNameOrKey, c.DroppedGold, c.DroppedItems.Count)));
            }
        }

        // Sincroniza itens soltos no chão visíveis no andar Z atual
        if (_worldGroundItems.Count == 0)
        {
            if (observer.KnownAoiGroundItems.Count > 0)
            {
                foreach (var goneG in observer.KnownAoiGroundItems)
                    outbox.Add(new OutboundEnvelope(observer.EntityId, new GroundItemDespawnPacket(goneG)));
                observer.KnownAoiGroundItems.Clear();
            }
            return;
        }

        var nearbyGroundIds = _worldGroundItems.Values
            .Where(g => g.Position.IsSameFloor(oBody.Position) && g.Position.ChebyshevDistance2D(oBody.Position) <= AoiHalfWidthSqm)
            .Select(g => g.GroundItemId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var goneG in observer.KnownAoiGroundItems.Where(id => !nearbyGroundIds.Contains(id)).ToList())
        {
            observer.KnownAoiGroundItems.Remove(goneG);
            outbox.Add(new OutboundEnvelope(observer.EntityId, new GroundItemDespawnPacket(goneG)));
        }

        foreach (var gid in nearbyGroundIds)
        {
            if (!observer.KnownAoiGroundItems.Add(gid))
                continue;
            var g = _worldGroundItems[gid];
            outbox.Add(new OutboundEnvelope(
                observer.EntityId,
                new GroundItemSpawnPacket(g.GroundItemId, g.Position, g.Item.TemplateId, g.SpriteItemId, Math.Max(1, g.Item.Quantity))));
        }
    }

    private void BroadcastSpawnToNearbyPlayers(LiveActorState spawned, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(spawned.EntityId);
        if (body is null)
            return;

        var pkt = BuildSpawnPacket(spawned, body);
        foreach (var observerId in _aoi.QueryViewport(pos, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && CanObserverPerceiveActor(obs, spawned) && obs.KnownAoiEntities.Add(spawned.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, pkt));
        }
    }

    private void SyncEntityVisibilityForNearbyPlayers(LiveActorState entity, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(entity.EntityId);
        if (body is null)
            return;

        var spawnPkt = BuildSpawnPacket(entity, body);
        foreach (var observerId in _aoi.QueryViewport(pos, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (!_actors.TryGetValue(observerId, out var obs) || !IsHumanPlayer(obs))
                continue;
            if (CanObserverPerceiveActor(obs, entity))
            {
                if (obs.KnownAoiEntities.Add(entity.EntityId))
                    outbox.Add(new OutboundEnvelope(obs.EntityId, spawnPkt));
            }
            else if (obs.KnownAoiEntities.Remove(entity.EntityId))
            {
                outbox.Add(new OutboundEnvelope(obs.EntityId, new EntityDespawnPacket(entity.EntityId)));
            }
        }
    }

    private void BroadcastToAoiPlayers(TileCoord origin, IWirePacket packet, List<OutboundEnvelope> outbox, ulong excludeEntityId = 0)
    {
        var subjectId = packet switch
        {
            EntityStepPacket step => step.EntityId,
            EntitySpawnPacket sp => sp.EntityId,
            SpeechBubblePacket sb => sb.SpeakerEntityId,
            ActorAuraAndChannelSyncPacket au => au.EntityId,
            _ => 0UL
        };
        var subject = subjectId != 0 ? _actors.GetValueOrDefault(subjectId) : null;

        foreach (var observerId in _aoi.QueryViewport(origin, halfWidthSqm: AoiHalfWidthSqm, halfHeightSqm: AoiHalfHeightSqm))
        {
            if (observerId != excludeEntityId && _actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs))
            {
                if (subject is not null && subject.EntityId != obs.EntityId && !CanObserverPerceiveActor(obs, subject))
                    continue;
                outbox.Add(new OutboundEnvelope(observerId, packet));
            }
        }
    }

    private bool IsActorUnderConfusionEffect(LiveActorState actor) =>
        CurrentTick < actor.BerserkLossOfControlUntilTick ||
        CurrentTick < actor.PuppeteerUntilTick ||
        CurrentTick < actor.InvertControlsUntilTick ||
        actor.IsUnderSovereignWill ||
        actor.IsMyceliumInfected;

    private bool CanActorOffensivelyTarget(LiveActorState attacker, LiveActorState target)
    {
        if (attacker.IsNpc || target.IsNpc)
            return false;

        var effAttacker = attacker.IsSummon && _actors.TryGetValue(attacker.OwnerEntityId, out var owner) ? owner : attacker;
        var effTarget = target.IsSummon && _actors.TryGetValue(target.OwnerEntityId, out var tOwner) ? tOwner : target;

        if (effAttacker.EntityId == effTarget.EntityId)
            return false;

        // Inimigos do mapa NÃO podem se atacar, exceto quando sob efeito de confusão / perda de controle!
        if (effAttacker.IsMonster && effTarget.IsMonster && !IsActorUnderConfusionEffect(attacker))
            return false;

        if (IsHumanPlayer(effAttacker) && IsHumanPlayer(effTarget) && effAttacker.EntityId != effTarget.EntityId)
            return CanExecutePvpHostility(effAttacker, effTarget);

        return true;
    }

    private bool CanExecutePvpHostility(LiveActorState humanAttacker, LiveActorState humanTarget)
    {
        if (!IsPvpEnabled)
            return false;
        if (!string.IsNullOrEmpty(humanAttacker.PartyId) && humanAttacker.PartyId == humanTarget.PartyId)
            return false;
        return true;
    }

    private bool RegisterPvpHostileAction(LiveActorState attacker, LiveActorState target, List<OutboundEnvelope> outbox)
    {
        var effAttacker = attacker.IsSummon && _actors.TryGetValue(attacker.OwnerEntityId, out var owner) ? owner : attacker;
        if (!IsHumanPlayer(effAttacker) || !IsHumanPlayer(target) || effAttacker.EntityId == target.EntityId)
            return true;

        if (!CanExecutePvpHostility(effAttacker, target))
            return false;

        effAttacker.CombatLockUntilTick = Math.Max(effAttacker.CombatLockUntilTick, CurrentTick + EconomyPvpAndWorldRules.PvpCombatLockTicks);
        target.CombatLockUntilTick = Math.Max(target.CombatLockUntilTick, CurrentTick + EconomyPvpAndWorldRules.PvpCombatLockTicks);

        var isJustifiedDefense = target.AggressorMark != PvpAggressorMark.None ||
            effAttacker.JustifiedSelfDefenseTargets.Contains(target.EntityId);

        if (!isJustifiedDefense)
        {
            target.JustifiedSelfDefenseTargets.Add(effAttacker.EntityId);
            var pvpRules = _contentStore.Current.PvpRules;
            var markTicks = SimClock.MsToTicks(pvpRules.AggressorMarkDurationMs);
            var nextMark = effAttacker.AggressorMark == PvpAggressorMark.SerialAggressor
                ? PvpAggressorMark.SerialAggressor
                : PvpAggressorMark.Aggressor;

            SetActorAggressorMark(effAttacker, nextMark, Math.Max(effAttacker.AggressorMarkUntilTick, CurrentTick + markTicks), outbox);
        }

        return true;
    }

    private void SetActorAggressorMark(LiveActorState actor, PvpAggressorMark nextMark, ulong untilTick, List<OutboundEnvelope> outbox)
    {
        var changed = actor.AggressorMark != nextMark;
        actor.AggressorMark = nextMark;
        actor.AggressorMarkUntilTick = nextMark == PvpAggressorMark.None ? 0 : untilTick;

        if (changed)
        {
            var pos = _grid.GetEntity(actor.EntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
            BroadcastToAoiPlayers(pos, new PvpMarkChangedPacket(actor.EntityId, nextMark), outbox);
        }
    }

    private readonly List<LiveActorState> _humanPlayerActors = [];
    private readonly List<LiveActorState> _summonActors = [];
    private readonly List<LiveActorState> _nonMonsterSupportActors = [];
    private readonly List<LiveActorState> _dungeonFinalBossActors = [];
    private readonly Dictionary<sbyte, List<LiveActorState>> _monstersByFloorZ = [];

    private void RegisterActorInFastIndexesLocked(LiveActorState actor, sbyte floorZ)
    {
        if (IsHumanPlayer(actor))
        {
            _humanPlayerActors.Add(actor);
        }
        else if (actor.IsSummon)
        {
            _summonActors.Add(actor);
        }
        else if (actor.IsMonster && !actor.IsTrainingDummy && !actor.IsNpc)
        {
            if (!_monstersByFloorZ.TryGetValue(floorZ, out var list))
            {
                list = [];
                _monstersByFloorZ[floorZ] = list;
            }
            list.Add(actor);
            if (actor.IsDungeonFinalBoss)
                _dungeonFinalBossActors.Add(actor);
        }
        else
        {
            _nonMonsterSupportActors.Add(actor);
        }
    }

    private void UnregisterActorFromFastIndexesLocked(LiveActorState actor, sbyte? knownFloorZ)
    {
        if (IsHumanPlayer(actor))
        {
            _humanPlayerActors.Remove(actor);
        }
        else if (actor.IsSummon)
        {
            _summonActors.Remove(actor);
        }
        else if (actor.IsMonster && !actor.IsTrainingDummy && !actor.IsNpc)
        {
            if (actor.IsDungeonFinalBoss)
                _dungeonFinalBossActors.Remove(actor);

            if (knownFloorZ is { } z && _monstersByFloorZ.TryGetValue(z, out var zList) && zList.Remove(actor))
                return;

            foreach (var list in _monstersByFloorZ.Values)
            {
                if (list.Remove(actor))
                    break;
            }
        }
        else
        {
            _nonMonsterSupportActors.Remove(actor);
        }
    }

    private void SnapshotActorsToBuffer()
    {
        _tickActorBuffer.Clear();
        if (!IsInfiniteWorldV3Enabled || _actors.Count <= 350)
        {
            foreach (var a in _actors.Values)
                _tickActorBuffer.Add(a);
            return;
        }

        // Índice O(1) por andar Z no Mundo Infinito v3:
        // processa sempre jogadores humanos, invocações, NPCs/bonecos e SOMENTE monstros em andares Z ativos!
        uint activeFloorMask = 0;
        for (var i = 0; i < _humanPlayerActors.Count; i++)
        {
            var p = _humanPlayerActors[i];
            _tickActorBuffer.Add(p);
            if (p.Hp > 0 && _grid.GetEntity(p.EntityId) is { } pb)
                activeFloorMask |= 1u << Math.Clamp(pb.Position.Z + 8, 0, 30);
        }
        for (var i = 0; i < _summonActors.Count; i++)
        {
            var s = _summonActors[i];
            _tickActorBuffer.Add(s);
            if (s.Hp > 0 && _grid.GetEntity(s.EntityId) is { } sb)
                activeFloorMask |= 1u << Math.Clamp(sb.Position.Z + 8, 0, 30);
        }
        for (var i = 0; i < _nonMonsterSupportActors.Count; i++)
            _tickActorBuffer.Add(_nonMonsterSupportActors[i]);

        if (activeFloorMask == 0)
            return;

        foreach (var (floorZ, list) in _monstersByFloorZ)
        {
            var bit = 1u << Math.Clamp(floorZ + 8, 0, 30);
            if ((activeFloorMask & bit) == 0)
                continue;
            for (var i = 0; i < list.Count; i++)
                _tickActorBuffer.Add(list[i]);
        }
    }

    public string ComputeWorldStateDigestSha256()
    {
        lock (_worldGate)
        {
            var sb = new StringBuilder(2048);
            sb.Append($"T:{CurrentTick}|");

            foreach (var actor in _actors.Values.OrderBy(a => a.EntityId))
            {
                var body = _grid.GetEntity(actor.EntityId);
                var pos = body?.Position ?? default;
                var facing = body?.Facing ?? GridDirection.South;
                sb.Append($"A:{actor.EntityId}:{actor.Name}:{pos.X},{pos.Y},{pos.Z}:{(byte)facing}:{actor.Hp}/{actor.MaxHp}:{actor.ShieldHp}:{actor.PrimaryResource}/{actor.MaxPrimaryResource}:L{actor.Level}:X{actor.Xp}:G{actor.Gold}:S{(byte)actor.Stance}:C{(byte)actor.Chase}:M{(byte)actor.AggressorMark}:K{actor.UnjustifiedPvpKills}:I{actor.CarriedItems.Count}|");
            }

            foreach (var dom in _activeDomains.OrderBy(d => d.DomainId))
                sb.Append($"D:{dom.DomainId}:{dom.Center.X},{dom.Center.Y},{dom.Center.Z}:{dom.IsClashing}:{dom.ExpiresAtTick}|");

            foreach (var trap in _groundTraps.OrderBy(t => t.TrapId))
                sb.Append($"TR:{trap.TrapId}:{trap.Coord.X},{trap.Coord.Y},{trap.Coord.Z}|");

            foreach (var wall in _temporaryWalls.OrderBy(w => w.Coord.X).ThenBy(w => w.Coord.Y).ThenBy(w => w.Coord.Z))
                sb.Append($"W:{wall.Coord.X},{wall.Coord.Y},{wall.Coord.Z}:{wall.ExpiresAtTick}|");

            foreach (var corpse in _worldCorpses.Values.OrderBy(c => c.CorpseId, StringComparer.Ordinal))
                sb.Append($"CP:{corpse.CorpseId}:{corpse.Position.X},{corpse.Position.Y},{corpse.Position.Z}:G{corpse.DroppedGold}:I{corpse.DroppedItems.Count}|");

            AppendComposableStateToDigest(sb);

            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }
    }

    private static EntitySpawnPacket BuildSpawnPacket(LiveActorState actor, SpatialEntityBody body) =>
        new(
            actor.EntityId,
            actor.Name,
            actor.IsMonster || actor.IsSummon,
            body.Position,
            body.Facing,
            actor.OutfitId,
            actor.FootprintW,
            actor.FootprintH,
            actor.Hp,
            actor.MaxHp,
            actor.AggressorMark,
            actor.OwnerEntityId);
}
