using System.Collections.Concurrent;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public readonly record struct OutboundEnvelope(ulong TargetEntityId, IWirePacket Packet);

public sealed class LiveActorState
{
    public required ulong EntityId { get; init; }
    public required string CharacterId { get; init; }
    public required string Name { get; init; }
    public bool IsMonster { get; init; }
    public bool IsBoss { get; init; }
    public int LeashRadiusSqm { get; init; } = 14;
    public ushort TelegraphLeadTicks { get; init; }
    public string? TelegraphSkillId { get; init; }
    public bool IsSummon { get; init; }
    public ulong OwnerEntityId { get; init; }
    public ulong SummonExpiresAtTick { get; init; }
    public string? MonsterTemplateId { get; init; }
    public TileCoord HomeSpawn { get; init; }
    public ushort OutfitId { get; set; } = 128;
    public byte FootprintW { get; init; } = 1;
    public byte FootprintH { get; init; } = 1;
    public int Level { get; set; } = 1;
    public long Xp { get; set; }
    public int Gold { get; set; } = 100;
    public List<OwnedItemStack> CarriedItems { get; } = [];
    public string? PartyId { get; set; }
    public ulong CombatLockUntilTick { get; set; }
    public int Hp { get; set; } = 150;
    public int MaxHp { get; set; } = 150;
    public int ShieldHp { get; set; }
    public ulong ShieldUntilTick { get; set; }
    public int PrimaryResource { get; set; } = 100;
    public int MaxPrimaryResource { get; set; } = 100;
    public int BaseAttackPower { get; set; } = 22;
    public int BaseDefense { get; set; } = 6;
    public int Agility { get; set; }
    public FightStance Stance { get; set; } = FightStance.Balanced;
    public ChaseMode Chase { get; set; } = ChaseMode.Stand;
    public ulong ManualMoveOverrideUntilTick { get; set; }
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
    public bool ExposesAuraInPvpFromVow { get; set; }
    public double IncomingDamageVowMultiplier { get; set; } = 1.0;
    public SynthesizedCharacterInnate? Innate { get; set; }
    public HashSet<string> UnlockedConstellationNodes { get; } = new(StringComparer.Ordinal);
    public Dictionary<ulong, PvpRevealStage> PvpRevealByObserver { get; } = [];
    public Dictionary<PhenomenonKind, (ulong PlanterEntityId, ulong ExpiresAtTick)> ActivePhenomenonSeeds { get; } = [];
    public List<PeriodicDotInstance> ActiveDots { get; } = [];
    public Dictionary<string, ulong> ExhaustUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> SkillCooldownUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> ActiveMarksUntilTick { get; } = new(StringComparer.Ordinal);
    public HashSet<ulong> KnownAoiEntities { get; } = [];
    public TileCoord LastViewportCenter { get; set; } = new(int.MinValue, int.MinValue, 0);
}

public sealed record ScheduledRespawn(ulong RespawnAtTick, string MonsterTemplateId, TileCoord SpawnOrigin);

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
    ulong DetonateAtTick);

/// <summary>
/// Loop autoritativo determinístico de 20 Hz do mundo em tempo real com suporte completo às 14 operações
/// da Effect DSL espacial (DoT, Escudos, Parry/Counter em ticks, Marcas/Detonação, Empurrão/Puxão/Dash,
/// Paredes Temporárias, Armadilhas de Piso, Invocações Físicas e Expansão de Domínio com Domain Clash).
/// </summary>
public sealed class AuthoritativeWorldLoop
{
    public const byte ViewportWidth = 21;
    public const byte ViewportHeight = 17;

    private readonly HotReloadContentStore _contentStore;
    private readonly WorldGrid3D _grid;
    private readonly SpatialAoiGrid _aoi = new();
    private readonly DeterministicRng _rng;
    private readonly ConcurrentQueue<(ulong ActorEntityId, IWirePacket Intent)> _inbound = new();
    private readonly Dictionary<ulong, LiveActorState> _actors = [];
    private readonly List<ScheduledRespawn> _pendingRespawns = [];
    private readonly List<TemporaryWallInstance> _temporaryWalls = [];
    private readonly List<GroundTrapInstance> _groundTraps = [];
    private readonly List<ActiveSpatialDomain> _activeDomains = [];
    private readonly List<PendingBossTelegraph> _bossTelegraphs = [];
    private readonly List<PendingDelayedSkillImpact> _delayedSkillImpacts = [];
    private readonly Dictionary<string, WorldCorpseContainer> _worldCorpses = new(StringComparer.Ordinal);
    private ulong _nextEntityId = 1000;

    public ulong CurrentTick { get; private set; }
    public WorldGrid3D Grid => _grid;
    public DeterministicRng Rng => _rng;
    public ImmutableWorldContent CurrentContent => _contentStore.Current;
    public IReadOnlyList<ActiveSpatialDomain> ActiveDomains => _activeDomains;
    public IReadOnlyList<GroundTrapInstance> GroundTraps => _groundTraps;
    public IReadOnlyList<TemporaryWallInstance> TemporaryWalls => _temporaryWalls;
    public IReadOnlyList<PendingBossTelegraph> BossTelegraphs => _bossTelegraphs;
    public IReadOnlyList<PendingDelayedSkillImpact> DelayedSkillImpacts => _delayedSkillImpacts;
    public IReadOnlyDictionary<string, WorldCorpseContainer> WorldCorpses => _worldCorpses;

    public bool CanLogoutSafely(ulong actorEntityId) =>
        !_actors.TryGetValue(actorEntityId, out var a) || CurrentTick >= a.CombatLockUntilTick;

    public AuthoritativeWorldLoop(HotReloadContentStore contentStore, WorldGrid3D? grid = null, ulong rngSeed = 0x510B1AUL)
    {
        _contentStore = contentStore;
        _grid = grid ?? new WorldGrid3D();
        _rng = new DeterministicRng(rngSeed);
        ApplyTerrainMovementRules(_contentStore.Current);
    }

    private void ApplyTerrainMovementRules(ImmutableWorldContent content)
    {
        foreach (var rule in content.TerrainMovementRules.Values)
            _grid.SetTerrainStepCostMultiplier(rule.Terrain, rule.StepCostMultiplier);
    }

    public ulong AllocateEntityId() => Interlocked.Increment(ref _nextEntityId);

    public LiveActorState? GetActor(ulong entityId) => _actors.GetValueOrDefault(entityId);

    public bool TrySpawnActor(LiveActorState actor, TileCoord desiredPos, ushort baseStepTicks = 4, List<OutboundEnvelope>? outbox = null)
    {
        var freePos = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, desiredPos, actor.FootprintW, actor.FootprintH);
        var body = new SpatialEntityBody
        {
            EntityId = actor.EntityId,
            Position = freePos,
            FootprintW = actor.FootprintW,
            FootprintH = actor.FootprintH,
            BaseOrthogonalStepTicks = baseStepTicks
        };

        if (!_grid.TrySpawnEntity(body))
            return false;

        _actors[actor.EntityId] = actor;
        _aoi.Upsert(actor.EntityId, freePos);

        if (outbox is not null)
        {
            if (IsHumanPlayer(actor))
            {
                SendViewportIfMovedFar(actor, freePos, force: true, outbox);
                SyncObserverAoi(actor, outbox);
            }
            BroadcastSpawnToNearbyPlayers(actor, freePos, outbox);
        }

        return true;
    }

    public void DespawnActor(ulong entityId, List<OutboundEnvelope>? outbox = null)
    {
        if (!_actors.Remove(entityId, out _))
            return;

        _grid.RemoveEntity(entityId);
        _aoi.Remove(entityId);

        // Se o ator dono de um Domínio sair/morrer, seu Domínio colapsa e atualiza eventuais disputas
        if (_activeDomains.RemoveAll(d => d.OwnerEntityId == entityId) > 0)
            SpatialDomainRules.RefreshClashFlags(_activeDomains);

        foreach (var other in _actors.Values)
        {
            if (other.LockedTargetEntityId == entityId)
                other.LockedTargetEntityId = 0;

            if (IsHumanPlayer(other) && other.KnownAoiEntities.Remove(entityId))
                outbox?.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(entityId)));
        }
    }

    public bool SpawnMonsterFromTemplate(string templateId, TileCoord spawnPos, List<OutboundEnvelope>? outbox = null)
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

    public void EnqueueIntent(ulong actorEntityId, IWirePacket intent) =>
        _inbound.Enqueue((actorEntityId, intent));

    public IReadOnlyList<OutboundEnvelope> StepSingleTick()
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

            switch (cmd.Intent)
            {
                case MoveStepIntentPacket move:
                    actor.ManualMoveOverrideUntilTick = CurrentTick + 8;
                    HandleMoveIntent(actor, move.Direction, outbox);
                    break;

                case SetTargetIntentPacket target:
                    actor.LockedTargetEntityId =
                        target.TargetEntityId != actor.EntityId && _actors.ContainsKey(target.TargetEntityId)
                            ? target.TargetEntityId
                            : 0UL;
                    break;

                case SetCombatModesIntentPacket modes:
                    if (Enum.IsDefined(modes.Stance))
                        actor.Stance = modes.Stance;
                    if (Enum.IsDefined(modes.Chase))
                        actor.Chase = modes.Chase;
                    break;

                case UseSkillIntentPacket cast:
                    HandleUseSkillIntent(actor, cast, content, outbox);
                    break;

                case SayChatIntentPacket chat when !string.IsNullOrWhiteSpace(chat.Text):
                {
                    var pos = _grid.GetEntity(actor.EntityId)?.Position ?? default;
                    var safeText = chat.Text.Length > 140 ? chat.Text[..140] : chat.Text;
                    BroadcastToAoiPlayers(pos, new SpeechBubblePacket(actor.EntityId, actor.Name, pos, chat.Channel, safeText), outbox);
                    break;
                }
            }
        }

        StepPlayerChaseMovement(outbox);
        StepTemporaryConstructsAndDomains(outbox);
        StepPendingBossTelegraphs(content, outbox);
        StepPendingDelayedSkills(content, outbox);
        StepPeriodicDotsAndShields(outbox);

        if (CurrentTick % SimClock.TickRateHz == 0)
            StepNaturalRegen(outbox);

        StepMonstersAndSummonsRealtimeAi(content, outbox);
        StepAutoAttacks(outbox);
        StepScheduledRespawns(outbox);

        return outbox;
    }

    private bool HandleMoveIntent(LiveActorState actor, GridDirection dir, List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < actor.MovementLockedUntilTick)
            return false;

        var bodyBefore = _grid.GetEntity(actor.EntityId);
        if (bodyBefore is null)
            return false;

        RefreshEntityEffectiveSpeed(actor, bodyBefore, _contentStore.Current.CombatRules);

        var (dx, dy) = dir.ToDelta();
        var intended = new TileCoord(bodyBefore.Position.X + dx, bodyBefore.Position.Y + dy, bodyBefore.Position.Z);

        // Barreira física de Expansão de Domínio impede cruzar o perímetro a pé
        if (SpatialDomainRules.BlocksStepAcrossPerimeter(bodyBefore.Position, intended, _activeDomains))
            return false;

        if (!_grid.TryStepEntity(actor.EntityId, dir, CurrentTick, out var from, out var to, out var stepTicks))
            return false;

        actor.LastMovedAtTick = CurrentTick;

        var steppedTerrain = _grid.GetTerrain(to);
        if (steppedTerrain == TerrainTileKind.StairsDown && to.Z > WorldGrid3D.MinZ)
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

        _aoi.Upsert(actor.EntityId, to);
        var body = _grid.GetEntity(actor.EntityId)!;

        if (from.Z == to.Z)
        {
            BroadcastToAoiPlayers(to, new EntityStepPacket(actor.EntityId, from, to, body.Facing, stepTicks), outbox);
        }
        else
        {
            BroadcastToAoiPlayers(from, new EntityDespawnPacket(actor.EntityId), outbox, excludeEntityId: actor.EntityId);
            BroadcastSpawnToNearbyPlayers(actor, to, outbox);
        }

        if (IsHumanPlayer(actor))
        {
            SendViewportIfMovedFar(actor, to, force: from.Z != to.Z, outbox);
            SyncObserverAoi(actor, outbox);
        }
        else
        {
            SyncEntityVisibilityForNearbyPlayers(actor, to, outbox);
        }

        // Verifica acionamento de Armadilhas de Piso (SpawnGroundTrap) no tile pisado
        CheckGroundTrapsTriggeredOnStep(actor, to, outbox);
        return true;
    }

    private void RefreshEntityEffectiveSpeed(LiveActorState actor, SpatialEntityBody body, CombatRulesDefinition rules)
    {
        if (actor.ActiveSpeedEffectMultiplier != 1.0 && CurrentTick >= actor.ActiveSpeedEffectUntilTick)
            actor.ActiveSpeedEffectMultiplier = 1.0;

        // Mantém SpeedMultiplier = 1.0 para personagens Nv.1 com Agility=0 sem efeito ativo (preservando invariantes base),
        // e escala dinamicamente com Agility, Nível (quando Agility > 0) e efeitos Haste/Slow!
        var statFactor = 1.0 + (actor.Agility * rules.AgilitySpeedBonusPerPoint)
            + (actor.Agility > 0 ? Math.Max(0, actor.Level - 1) * rules.LevelSpeedBonusPerLevel : 0.0);

        body.SpeedMultiplier = Math.Clamp(statFactor * actor.ActiveSpeedEffectMultiplier, 0.25, 4.0);
    }

    private void StepPlayerChaseMovement(List<OutboundEnvelope> outbox)
    {
        foreach (var player in _actors.Values.Where(a =>
                     IsHumanPlayer(a) &&
                     a.Hp > 0 &&
                     a.Chase == ChaseMode.Chase &&
                     a.LockedTargetEntityId != 0 &&
                     CurrentTick >= a.ManualMoveOverrideUntilTick &&
                     CurrentTick >= a.MovementLockedUntilTick).ToList())
        {
            if (!_actors.TryGetValue(player.LockedTargetEntityId, out var target) || target.Hp <= 0)
            {
                player.LockedTargetEntityId = 0;
                continue;
            }

            var pBody = _grid.GetEntity(player.EntityId);
            var tBody = _grid.GetEntity(target.EntityId);
            if (pBody is null || tBody is null || !pBody.Position.IsSameFloor(tBody.Position))
                continue;

            if (_grid.IsProtectionZone(tBody.Position))
                continue;

            if (CurrentTick < pBody.NextStepAllowedTick)
                continue;

            var dist = pBody.Position.ChebyshevDistance2D(tBody.Position);
            if (dist > Math.Max(1, player.AutoAttackRangeSqm))
                TryStepToward(player, tBody.Position, outbox);
        }
    }

    private bool TryStepToward(LiveActorState actor, TileCoord targetPos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return false;

        var dx = targetPos.X - body.Position.X;
        var dy = targetPos.Y - body.Position.Y;
        if (dx == 0 && dy == 0)
            return false;

        var candidates = new List<GridDirection>(3);
        var sx = Math.Sign(dx);
        var sy = Math.Sign(dy);

        // Quando um eixo domina, o passo ortogonal reduz a distância Chebyshev na metade do tempo de um diagonal!
        if (Math.Abs(dx) > Math.Abs(dy))
        {
            candidates.Add(sx > 0 ? GridDirection.East : GridDirection.West);
            if (sy != 0)
            {
                candidates.Add(ChooseStepDirectionToward(body.Position, targetPos));
                candidates.Add(sy > 0 ? GridDirection.South : GridDirection.North);
            }
        }
        else if (Math.Abs(dy) > Math.Abs(dx))
        {
            candidates.Add(sy > 0 ? GridDirection.South : GridDirection.North);
            if (sx != 0)
            {
                candidates.Add(ChooseStepDirectionToward(body.Position, targetPos));
                candidates.Add(sx > 0 ? GridDirection.East : GridDirection.West);
            }
        }
        else
        {
            candidates.Add(ChooseStepDirectionToward(body.Position, targetPos));
            candidates.Add(sx > 0 ? GridDirection.East : GridDirection.West);
            candidates.Add(sy > 0 ? GridDirection.South : GridDirection.North);
        }

        foreach (var dir in candidates)
        {
            if (HandleMoveIntent(actor, dir, outbox))
                return true;
        }

        return false;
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

            _groundTraps.RemoveAt(i);
            BroadcastToAoiPlayers(steppedCoord, new TileEffectVfxPacket("ground_trap", trap.Visual, 8, [steppedCoord]), outbox);

            if (trap.RootTicks > 0 && CurrentTick >= stepper.CcDiminishingImmunityUntilTick)
            {
                stepper.MovementLockedUntilTick = Math.Max(stepper.MovementLockedUntilTick, CurrentTick + trap.RootTicks);
                stepper.CcDiminishingImmunityUntilTick = CurrentTick + (ulong)(trap.RootTicks * 2);
            }

            var owner = _actors.GetValueOrDefault(trap.OwnerEntityId) ?? stepper;
            ApplyDamage(owner, stepper, trap.Damage, trap.Element, outbox, allowParry: false);
        }
    }

    private void HandleUseSkillIntent(
        LiveActorState actor,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < actor.MovementLockedUntilTick)
            return;

        if (!content.Skills.TryGetValue(cast.SkillId, out var skill))
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        var isOffensive = skill.Effects.Any(e => e.Op is
            RealtimeEffectOpKind.DirectDamage or
            RealtimeEffectOpKind.PeriodicDamage or
            RealtimeEffectOpKind.ConsumeMark or
            RealtimeEffectOpKind.MovementControl or
            RealtimeEffectOpKind.ExpandSpatialDomain ||
            (e.Op == RealtimeEffectOpKind.SpeedModifier && e.PotencyMultiplier < 1.0));

        if (isOffensive && _grid.IsProtectionZone(body.Position))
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

        // Se a skill carrega um Voto Vinculativo embutido, ativa o pacto no conjurador antes de avaliar condições
        if (skill.BindingVow is not null)
        {
            actor.ActiveBindingVows.Add(skill.BindingVow.Id);
            if (skill.BindingVow.ForbidsSelfHeal)
                actor.ForbidSelfHealFromVow = true;
            if (skill.BindingVow.ExposesPositionOrAura)
                actor.ExposesAuraInPvpFromVow = true;
            if (skill.BindingVow.IncomingDamageMultiplier > actor.IncomingDamageVowMultiplier)
                actor.IncomingDamageVowMultiplier = skill.BindingVow.IncomingDamageMultiplier;
        }

        if (!EvaluateActivationConditions(actor, body.Position, primaryTarget, skill.Conditions))
            return;

        body.Facing = cast.Facing.ToCardinalFacing(body.Facing);

        List<TileCoord> affectedTiles = [];
        List<LiveActorState> hitTargets = [];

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
                var tBody = _grid.GetEntity(primaryTarget.EntityId);
                if (tBody is null || !body.Position.IsSameFloor(tBody.Position) || body.Position.ChebyshevDistance2D(tBody.Position) > skill.RangeSqm)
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
                    if (!isOffensive || !_grid.IsProtectionZone(tb.Position))
                        hitTargets.Add(primaryTarget);
                    BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, tb.Position, 4, skill.Visual), outbox);
                }
                else
                {
                    var endTile = body.Position;
                    for (var step = 1; step <= Math.Max(1, skill.RangeSqm); step++)
                    {
                        var probe = new TileCoord(body.Position.X + (dx * step), body.Position.Y + (dy * step), body.Position.Z);
                        if (_grid.BlocksProjectiles(probe))
                            break;
                        endTile = probe;
                        if (_grid.GetOccupyingEntityId(probe) is { } occId && occId != actor.EntityId && _actors.TryGetValue(occId, out var hitActor))
                        {
                            if (!isOffensive || !_grid.IsProtectionZone(probe))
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
                    affectedTiles.AddRange(TileMaskGeometry.ProjectMask(mask, aim, body.Facing, _grid, skill.RequiresLineOfSight));
                else
                    affectedTiles.Add(aim);

                CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
                break;
            }

            case SpatialTargetingMode.SpatialDomain:
            default:
            {
                var r = Math.Clamp(skill.RangeSqm, 1, 6);
                for (var dy = -r; dy <= r; dy++)
                {
                    for (var dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) <= r)
                            affectedTiles.Add(new TileCoord(body.Position.X + dx, body.Position.Y + dy, body.Position.Z));
                    }
                }
                CollectTargetsInTiles(actor, affectedTiles, isOffensive, hitTargets);
                break;
            }
        }

        // Consome custos e ativa exaustão + cooldown
        actor.PrimaryResource -= skill.ResourceCost;
        actor.Hp -= hpSacrifice;

        var exhaustDef = content.ExhaustGroups[skill.ExhaustGroupId];
        var exhaustTicks = SimClock.MsToTicks(exhaustDef.DefaultCooldownMs);
        var cooldownTicks = SimClock.MsToTicks(skill.CooldownMs);
        var gcdTicks = SimClock.MsToTicks(content.CombatRules.GlobalCooldownMs);

        actor.GlobalCooldownUntilTick = CurrentTick + gcdTicks;
        actor.ExhaustUntilTick[skill.ExhaustGroupId] = CurrentTick + exhaustTicks;
        actor.SkillCooldownUntilTick[skill.Id] = CurrentTick + cooldownTicks;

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

            _delayedSkillImpacts.Add(new PendingDelayedSkillImpact(
                actor.EntityId,
                skill,
                isOffensive,
                affectedTiles,
                CurrentTick + delayTicks));

            if (actor.Innate is not null)
                AdvancePvpInnateRevelation(actor, body.Position);
            return;
        }

        BroadcastToAoiPlayers(
            body.Position,
            new TileEffectVfxPacket(skill.Id, skill.Visual, DurationTicks: 10, AffectedTiles: affectedTiles),
            outbox);

        ExecuteSkillOperations(actor, body, skill, content, affectedTiles, hitTargets, outbox);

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
        foreach (var obsId in _aoi.QueryViewport(pos, halfWidthSqm: 12, halfHeightSqm: 10))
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
        foreach (var op in skill.Effects)
        {
            switch (op.Op)
            {
                case RealtimeEffectOpKind.DirectDamage:
                {
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        var rawDmg = (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * (0.92 + (_rng.NextDouble01() * 0.16)));
                        ApplyDamage(actor, victim, rawDmg, op.Element, outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.PeriodicDamage:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    var intTicks = SimClock.MsToTicks(Math.Max(250, op.TickIntervalMs > 0 ? op.TickIntervalMs : 500));
                    var tickDmg = Math.Max(2, (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * 0.45));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        victim.ActiveDots.Add(new PeriodicDotInstance(
                            actor.EntityId,
                            tickDmg,
                            op.Element,
                            intTicks,
                            CurrentTick + intTicks,
                            CurrentTick + durTicks));
                    }
                    break;
                }

                case RealtimeEffectOpKind.DirectHeal:
                {
                    var targets = hitTargets.Count > 0 ? hitTargets : [actor];
                    foreach (var ally in targets.Where(a => a.Hp > 0))
                    {
                        // Voto Vinculativo que proíbe autocura direta!
                        if (ally.EntityId == actor.EntityId && actor.ForbidSelfHealFromVow)
                            continue;

                        var heal = Math.Max(8, (int)Math.Round((20 + (actor.Level * 4)) * op.PotencyMultiplier));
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
                    var shield = Math.Max(12, (int)Math.Round((25 + (actor.Level * 5)) * op.PotencyMultiplier));
                    var durTicks = SimClock.MsToTicks(Math.Max(1000, op.DurationMs));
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
                        victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + ccTicks);
                        victim.CcDiminishingImmunityUntilTick = CurrentTick + (ulong)(ccTicks * 2);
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
                    var parryTicks = SimClock.MsToTicks(Math.Max(250, op.DurationMs));
                    actor.ParryUntilTick = CurrentTick + parryTicks;
                    actor.ParryCounterMultiplier = Math.Max(0.5, op.PotencyMultiplier);
                    break;
                }

                case RealtimeEffectOpKind.ApplyMark when !string.IsNullOrWhiteSpace(op.StatusOrMarkTag):
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        victim.ActiveMarksUntilTick[op.StatusOrMarkTag] = CurrentTick + durTicks;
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

                        var mult = hadMark ? op.PotencyMultiplier * 1.75 : op.PotencyMultiplier;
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
                        if (prev == TerrainTileKind.StoneWall)
                            continue;

                        _grid.SetTerrain(tile, TerrainTileKind.StoneWall);
                        _temporaryWalls.Add(new TemporaryWallInstance(tile, prev, CurrentTick + durTicks));
                        RefreshViewportForNearbyPlayers(tile, outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.SpawnGroundTrap:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(2000, op.DurationMs));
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
                    var activeSummons = _actors.Values.Count(a => a.IsSummon && a.OwnerEntityId == actor.EntityId);
                    if (activeSummons >= 2)
                        break;

                    var summonId = AllocateEntityId();
                    var durTicks = SimClock.MsToTicks(Math.Max(4000, op.DurationMs));
                    var summon = new LiveActorState
                    {
                        EntityId = summonId,
                        CharacterId = $"sum_{summonId}",
                        Name = op.StatusOrMarkTag ?? skill.NameKey,
                        IsMonster = actor.IsMonster,
                        IsSummon = true,
                        OwnerEntityId = actor.EntityId,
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
                    var durTicks = SimClock.MsToTicks(Math.Max(2000, op.DurationMs));
                    var pulseTicks = SimClock.MsToTicks(Math.Max(500, op.TickIntervalMs > 0 ? op.TickIntervalMs : 1000));
                    var pulseDmg = Math.Max(10, (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * 0.55));

                    var domain = new ActiveSpatialDomain
                    {
                        DomainId = AllocateEntityId(),
                        OwnerEntityId = actor.EntityId,
                        OwnerIsMonster = actor.IsMonster,
                        SkillId = skill.Id,
                        Center = casterBody.Position,
                        RadiusSqm = Math.Clamp(op.RadiusSqm > 0 ? op.RadiusSqm : skill.RangeSqm, 2, 7),
                        RefinementScore = refinement,
                        PulseDamage = pulseDmg,
                        Element = op.Element,
                        SureHit = op.SureHitInsideDomain,
                        PulseIntervalTicks = pulseTicks,
                        Visual = skill.Visual,
                        NextPulseTick = CurrentTick + pulseTicks,
                        ExpiresAtTick = CurrentTick + durTicks
                    };

                    var clashOutcome = SpatialDomainRules.ResolveOverlap(domain, _activeDomains);
                    if (clashOutcome != DomainClashOutcome.ExistingDomainShatteredNew && !domain.IsClashing)
                    {
                        // Pulso inicial imediato ao expandir Domínio sem disputa
                        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                            ApplyDamage(actor, victim, pulseDmg, op.Element, outbox, allowParry: !domain.SureHit);
                    }
                    break;
                }

                case RealtimeEffectOpKind.SpeedModifier:
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    if (op.PotencyMultiplier >= 1.0)
                    {
                        actor.ActiveSpeedEffectMultiplier = Math.Clamp(op.PotencyMultiplier, 1.0, 2.5);
                        actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + durTicks);
                    }
                    else
                    {
                        var slowMult = Math.Clamp(op.PotencyMultiplier, 0.30, 0.99);
                        foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        {
                            victim.ActiveSpeedEffectMultiplier = slowMult;
                            victim.ActiveSpeedEffectUntilTick = Math.Max(victim.ActiveSpeedEffectUntilTick, CurrentTick + durTicks);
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
        IReadOnlyList<ActivationConditionSpec> conditions)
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
                        ? actor.ActiveBindingVows.Contains(cond.RequiredTag)
                        : actor.ActiveBindingVows.Count > 0,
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

        // 3. Invocações expiradas
        foreach (var expiredSummon in _actors.Values.Where(a => a.IsSummon && CurrentTick >= a.SummonExpiresAtTick).ToList())
            DespawnActor(expiredSummon.EntityId, outbox);

        // 4. Pulsos e expiração de Domínios Espaciais
        var removedDomain = false;
        for (var i = _activeDomains.Count - 1; i >= 0; i--)
        {
            var dom = _activeDomains[i];
            if (CurrentTick >= dom.ExpiresAtTick || !_actors.ContainsKey(dom.OwnerEntityId))
            {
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
            var perimeterTiles = new List<TileCoord>();
            for (var dy = -dom.RadiusSqm; dy <= dom.RadiusSqm; dy++)
            {
                for (var dx = -dom.RadiusSqm; dx <= dom.RadiusSqm; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == dom.RadiusSqm)
                        perimeterTiles.Add(new TileCoord(dom.Center.X + dx, dom.Center.Y + dy, dom.Center.Z));
                }
            }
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

                ApplyDamage(owner, target, dom.PulseDamage, dom.Element, outbox, allowParry: !dom.SureHit);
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

            ExecuteSkillOperations(caster, cBody, pending.Skill, content, pending.LockedTiles, hitTargets, outbox);

            if (caster.Innate is not null && hitTargets.Count > 0)
                TriggerCooperativePhenomenonResonance(caster, cBody.Position, hitTargets, content, outbox);
        }
    }

    public bool TryLootWorldCorpse(string corpseId, LiveActorState looter, out int goldLooted, out int itemsLooted)
    {
        goldLooted = 0;
        itemsLooted = 0;

        if (!_worldCorpses.TryGetValue(corpseId, out var corpse))
            return false;

        if (CurrentTick >= corpse.ExpiresAtTick)
        {
            _worldCorpses.Remove(corpseId);
            return false;
        }

        // Respeita janela de prioridade do vencedor (KillerLootPriorityTicks)
        if (CurrentTick < corpse.PriorityLootUntilTick &&
            !string.IsNullOrEmpty(corpse.KillerCharacterId) &&
            !string.Equals(looter.CharacterId, corpse.KillerCharacterId, StringComparison.Ordinal))
        {
            return false;
        }

        var lBody = _grid.GetEntity(looter.EntityId);
        if (lBody is null || !lBody.Position.IsSameFloor(corpse.Position) || lBody.Position.ChebyshevDistance2D(corpse.Position) > 1)
            return false;

        looter.Gold += corpse.DroppedGold;
        looter.CarriedItems.AddRange(corpse.DroppedItems);
        goldLooted = corpse.DroppedGold;
        itemsLooted = corpse.DroppedItems.Count;
        _worldCorpses.Remove(corpseId);
        return true;
    }

    private void StepPeriodicDotsAndShields(List<OutboundEnvelope> outbox)
    {
        foreach (var actor in _actors.Values.ToList())
        {
            if (actor.Hp <= 0)
                continue;

            if (actor.ShieldHp > 0 && CurrentTick >= actor.ShieldUntilTick)
                actor.ShieldHp = 0;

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
                    ApplyDamage(source, actor, dot.DamagePerTick, dot.Element, outbox, allowParry: false);
                    if (actor.Hp <= 0)
                        break;
                }
            }
        }
    }

    private void CollectTargetsInTiles(LiveActorState caster, IReadOnlyList<TileCoord> tiles, bool isOffensive, List<LiveActorState> results)
    {
        var seen = new HashSet<ulong>();
        foreach (var tile in tiles)
        {
            if (isOffensive && _grid.IsProtectionZone(tile))
                continue;

            if (_grid.GetOccupyingEntityId(tile) is { } id && id != caster.EntityId && seen.Add(id) && _actors.TryGetValue(id, out var target) && target.Hp > 0)
            {
                if (caster.IsMonster && target.IsMonster && !caster.IsSummon && !target.IsSummon)
                    continue;
                if (target.IsSummon && target.OwnerEntityId == caster.EntityId)
                    continue;
                // Proteção contra fogo amigo entre membros do mesmo Grupo (Party)!
                if (isOffensive && !string.IsNullOrEmpty(caster.PartyId) && caster.PartyId == target.PartyId)
                    continue;
                results.Add(target);
            }
        }
    }

    private void StepAutoAttacks(List<OutboundEnvelope> outbox)
    {
        foreach (var attacker in _actors.Values.ToList())
        {
            if (attacker.Hp <= 0 || CurrentTick < attacker.MovementLockedUntilTick || attacker.LockedTargetEntityId == 0 || CurrentTick < attacker.NextAutoAttackTick)
                continue;

            if (!_actors.TryGetValue(attacker.LockedTargetEntityId, out var target) || target.Hp <= 0)
            {
                attacker.LockedTargetEntityId = 0;
                continue;
            }

            var aBody = _grid.GetEntity(attacker.EntityId);
            var tBody = _grid.GetEntity(target.EntityId);
            if (aBody is null || tBody is null || !aBody.Position.IsSameFloor(tBody.Position))
                continue;

            if (_grid.IsProtectionZone(aBody.Position) || _grid.IsProtectionZone(tBody.Position))
                continue;

            var dist = aBody.Position.ChebyshevDistance2D(tBody.Position);
            if (dist > attacker.AutoAttackRangeSqm)
                continue;

            if (!HasEffectiveLineOfSight(attacker.EntityId, aBody.Position, tBody.Position))
                continue;

            aBody.Facing = GridDirectionExtensions.FromVector(tBody.Position.X - aBody.Position.X, tBody.Position.Y - aBody.Position.Y, aBody.Facing);
            attacker.NextAutoAttackTick = CurrentTick + Math.Max((ushort)6, attacker.AutoAttackIntervalTicks);

            if (dist > 1)
            {
                var boltSpec = new SkillVisualSpec(ProceduralVfxArchetype.PiercingLance, "#FFD54F", "#FF8F00", "#FFFFFF", 701, 4, 0.8f);
                BroadcastToAoiPlayers(aBody.Position, new ProjectileSpawnPacket(aBody.Position, tBody.Position, 3, boltSpec), outbox);
            }

            var raw = (int)Math.Round(attacker.BaseAttackPower * (0.85 + (_rng.NextDouble01() * 0.30)));
            ApplyDamage(attacker, target, raw, DamageElement.Physical, outbox);
        }
    }

    private void ApplyDamage(
        LiveActorState attacker,
        LiveActorState target,
        int rawDamage,
        DamageElement element,
        List<OutboundEnvelope> outbox,
        bool allowParry = true)
    {
        if (target.Hp <= 0)
            return;

        // Agressão PvP entre jogadores humanos ativa Combat Lock estilo Tibia (30s = 600 ticks)!
        if (IsHumanPlayer(attacker) && IsHumanPlayer(target) && attacker.EntityId != target.EntityId)
        {
            if (!string.IsNullOrEmpty(attacker.PartyId) && attacker.PartyId == target.PartyId)
                return;

            attacker.CombatLockUntilTick = Math.Max(attacker.CombatLockUntilTick, CurrentTick + EconomyPvpAndWorldRules.PvpCombatLockTicks);
            target.CombatLockUntilTick = Math.Max(target.CombatLockUntilTick, CurrentTick + EconomyPvpAndWorldRules.PvpCombatLockTicks);
        }

        var rules = _contentStore.Current.CombatRules;
        var attackStanceMult = GetStanceAttackMultiplier(attacker.Stance, rules);
        var defenseStanceMult = GetStanceDefenseMultiplier(target.Stance, rules);

        var isCrit = _rng.NextDouble01() < 0.10;
        var mult = isCrit ? 1.50 : 1.0;
        if (target.ActiveMarksUntilTick.Values.Any(until => CurrentTick < until))
            mult *= 1.18;
        mult *= target.IncomingDamageVowMultiplier;
        mult *= attackStanceMult / defenseStanceMult;

        // Janela real de Parry/Contra-golpe em ticks!
        var parried = allowParry && CurrentTick <= target.ParryUntilTick;
        if (parried)
        {
            mult *= 0.35;
            target.ParryUntilTick = 0;
            target.ParryRiposteReadyUntilTick = CurrentTick + 60; // 3s para ativar riposte condicional
        }

        var effectiveDefense = target.BaseDefense * defenseStanceMult;
        var finalDmg = Math.Max(1, (int)Math.Round((rawDamage * mult) - (effectiveDefense * 0.45)));

        // Escudo temporário absorve dano antes da Vida
        if (target.ShieldHp > 0 && CurrentTick < target.ShieldUntilTick)
        {
            var absorbed = Math.Min(target.ShieldHp, finalDmg);
            target.ShieldHp -= absorbed;
            finalDmg -= absorbed;
        }

        target.Hp = Math.Max(0, target.Hp - finalDmg);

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

        if (parried && target.Hp > 0 && attacker.EntityId != target.EntityId && attacker.Hp > 0)
        {
            var counterDmg = Math.Max(4, (int)Math.Round(target.BaseAttackPower * target.ParryCounterMultiplier));
            ApplyDamage(target, attacker, counterDmg, DamageElement.Physical, outbox, allowParry: false);
        }

        if (target.Hp <= 0)
            HandleActorDeath(attacker, target, outbox);
    }

    private void HandleActorDeath(LiveActorState killer, LiveActorState victim, List<OutboundEnvelope> outbox)
    {
        if (victim.IsSummon)
        {
            DespawnActor(victim.EntityId, outbox);
            return;
        }

        if (victim.IsMonster)
        {
            var xpOwner = killer.IsSummon ? _actors.GetValueOrDefault(killer.OwnerEntityId) : killer;
            var xpGain = 25 + (victim.Level * 20);
            if (xpOwner is not null && IsHumanPlayer(xpOwner))
            {
                if (!string.IsNullOrEmpty(xpOwner.PartyId))
                {
                    var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
                    var partyMembersInAoi = _actors.Values
                        .Where(a => IsHumanPlayer(a) && a.PartyId == xpOwner.PartyId && a.Hp > 0 &&
                                    _grid.GetEntity(a.EntityId) is { } mb && mb.Position.IsSameFloor(vPos) &&
                                    mb.Position.ChebyshevDistance2D(vPos) <= 14)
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

            if (victim.MonsterTemplateId is not null)
                _pendingRespawns.Add(new ScheduledRespawn(CurrentTick + 200, victim.MonsterTemplateId, victim.HomeSpawn));

            DespawnActor(victim.EntityId, outbox);
            return;
        }

        // Morte em PvP Aberto (killer humano != vítima): avalia Amuleto de Proteção ou cria Corpse Container no tile!
        var deathCoord = _grid.GetEntity(victim.EntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
        if (IsHumanPlayer(killer) && killer.EntityId != victim.EntityId)
        {
            var dropResult = EconomyPvpAndWorldRules.ComputeTibiaStylePvpDrops(
                victim.CarriedItems,
                victim.Gold,
                _contentStore.Current.Items,
                _rng);

            victim.CarriedItems.Clear();
            victim.CarriedItems.AddRange(dropResult.SurvivingItems);
            victim.Gold = Math.Max(0, victim.Gold - dropResult.DroppedGold);

            if (!dropResult.AmuletConsumedAndProtectedAll && (dropResult.DroppedGold > 0 || dropResult.DroppedItems.Count > 0))
            {
                var corpseId = $"corpse_{AllocateEntityId()}";
                _worldCorpses[corpseId] = new WorldCorpseContainer(
                    corpseId,
                    victim.CharacterId,
                    killer.CharacterId,
                    deathCoord,
                    dropResult.DroppedGold,
                    dropResult.DroppedItems,
                    CurrentTick + EconomyPvpAndWorldRules.KillerLootPriorityTicks,
                    CurrentTick + EconomyPvpAndWorldRules.CorpseExpirationTicks);
            }
        }

        victim.CombatLockUntilTick = 0;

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
            new VitalsAndCooldownDeltaPacket(victim.EntityId, victim.Hp, victim.MaxHp, victim.PrimaryResource, victim.MaxPrimaryResource, null, 0, null, 0)));

        BroadcastToAoiPlayers(oldPos, new EntityDespawnPacket(victim.EntityId), outbox, excludeEntityId: victim.EntityId);
        SendViewportIfMovedFar(victim, respawnPos, force: true, outbox);
        SyncObserverAoi(victim, outbox);
        BroadcastSpawnToNearbyPlayers(victim, respawnPos, outbox);
    }

    private static void GrantPlayerXp(LiveActorState player, int xpGain, List<OutboundEnvelope> outbox)
    {
        player.Xp += xpGain;
        while (player.Level < 100 && player.Xp >= XpForNextLevel(player.Level))
        {
            player.Xp -= XpForNextLevel(player.Level);
            player.Level++;
            player.MaxHp += 18;
            player.MaxPrimaryResource += 8;
            player.BaseAttackPower += 3;
            player.BaseDefense += 1;
            player.Hp = player.MaxHp;
            player.PrimaryResource = player.MaxPrimaryResource;
        }

        outbox.Add(new OutboundEnvelope(
            player.EntityId,
            new ProgressDeltaPacket(player.EntityId, player.Level, player.Xp, XpForNextLevel(player.Level))));
    }

    public static long XpForNextLevel(int level) => 50L + (level * level * 20L);

    private void StepNaturalRegen(List<OutboundEnvelope> outbox)
    {
        foreach (var player in _actors.Values.Where(a => IsHumanPlayer(a) && a.Hp > 0))
        {
            var pos = _grid.GetEntity(player.EntityId)?.Position ?? default;
            var inPz = _grid.IsProtectionZone(pos);
            var hpRegen = inPz ? 8 : 2;
            var resRegen = inPz ? 10 : 5;

            if (player.Hp < player.MaxHp || player.PrimaryResource < player.MaxPrimaryResource)
            {
                player.Hp = Math.Min(player.MaxHp, player.Hp + hpRegen);
                player.PrimaryResource = Math.Min(player.MaxPrimaryResource, player.PrimaryResource + resRegen);
                outbox.Add(new OutboundEnvelope(
                    player.EntityId,
                    new VitalsAndCooldownDeltaPacket(player.EntityId, player.Hp, player.MaxHp, player.PrimaryResource, player.MaxPrimaryResource, null, 0, null, 0)));
            }
        }
    }

    private void StepMonstersAndSummonsRealtimeAi(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        foreach (var aiActor in _actors.Values.Where(a => (a.IsMonster || a.IsSummon) && a.Hp > 0).ToList())
        {
            if (CurrentTick < aiActor.MovementLockedUntilTick)
                continue;

            var mBody = _grid.GetEntity(aiActor.EntityId);
            if (mBody is null)
                continue;

            if (aiActor.IsSummon)
            {
                StepSummonAi(aiActor, mBody, outbox);
                continue;
            }

            // Regra de Leash: se arrastado além de LeashRadiusSqm do HomeSpawn, reseta alvo e retorna ao posto!
            if (mBody.Position.IsSameFloor(aiActor.HomeSpawn) &&
                mBody.Position.ChebyshevDistance2D(aiActor.HomeSpawn) > aiActor.LeashRadiusSqm)
            {
                aiActor.LockedTargetEntityId = 0;
                aiActor.Hp = aiActor.MaxHp;
                var homeFree = StarterRegionMapBuilder.FindFreeSpawnNear(_grid, aiActor.HomeSpawn, aiActor.FootprintW, aiActor.FootprintH);
                if (_grid.TryTeleportEntity(aiActor.EntityId, homeFree))
                    _aoi.Upsert(aiActor.EntityId, homeFree);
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

            if (target is null)
            {
                aiActor.LockedTargetEntityId = 0;
                var bestDist = int.MaxValue;
                foreach (var candidateId in _aoi.QueryViewport(mBody.Position, aiActor.AggroRadiusSqm, aiActor.AggroRadiusSqm))
                {
                    if (!_actors.TryGetValue(candidateId, out var p) || (p.IsMonster && !p.IsSummon) || p.Hp <= 0)
                        continue;
                    var pb = _grid.GetEntity(p.EntityId);
                    if (pb is null || _grid.IsProtectionZone(pb.Position))
                        continue;
                    var d = mBody.Position.ChebyshevDistance2D(pb.Position);
                    if (d <= aiActor.AggroRadiusSqm && d < bestDist)
                    {
                        bestDist = d;
                        target = p;
                    }
                }

                if (target is not null)
                    aiActor.LockedTargetEntityId = target.EntityId;
            }

            if (target is null)
                continue;

            var targetBody = _grid.GetEntity(target.EntityId)!;
            var dist = mBody.Position.ChebyshevDistance2D(targetBody.Position);

            if (CurrentTick >= mBody.NextStepAllowedTick)
            {
                if (dist > aiActor.PreferredAiRangeSqm)
                    HandleMoveIntent(aiActor, ChooseStepDirectionToward(mBody.Position, targetBody.Position), outbox);
                else if (aiActor.PreferredAiRangeSqm >= 3 && dist == 1)
                    HandleMoveIntent(aiActor, ChooseStepDirectionToward(targetBody.Position, mBody.Position), outbox);
            }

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

            if (aiActor.MonsterTemplateId is not null &&
                content.Monsters.TryGetValue(aiActor.MonsterTemplateId, out var tmpl) &&
                tmpl.SkillIds.Count > 0)
            {
                var skId = tmpl.SkillIds[0];
                if (content.Skills.TryGetValue(skId, out var sk) && dist <= Math.Max(1, sk.RangeSqm))
                {
                    var facing = GridDirectionExtensions.FromVector(targetBody.Position.X - mBody.Position.X, targetBody.Position.Y - mBody.Position.Y, mBody.Facing);
                    HandleUseSkillIntent(aiActor, new UseSkillIntentPacket(skId, facing, target.EntityId, targetBody.Position), content, outbox);
                }
            }
        }
    }

    private void StepSummonAi(LiveActorState summon, SpatialEntityBody sBody, List<OutboundEnvelope> outbox)
    {
        if (!_actors.TryGetValue(summon.OwnerEntityId, out var owner))
            return;

        summon.LockedTargetEntityId = owner.LockedTargetEntityId;
        if (summon.LockedTargetEntityId != 0 && _actors.TryGetValue(summon.LockedTargetEntityId, out var target) && _grid.GetEntity(target.EntityId) is { } tBody)
        {
            if (sBody.Position.ChebyshevDistance2D(tBody.Position) > 1 && CurrentTick >= sBody.NextStepAllowedTick)
                HandleMoveIntent(summon, ChooseStepDirectionToward(sBody.Position, tBody.Position), outbox);
        }
        else if (_grid.GetEntity(owner.EntityId) is { } oBody && sBody.Position.ChebyshevDistance2D(oBody.Position) > 2 && CurrentTick >= sBody.NextStepAllowedTick)
        {
            HandleMoveIntent(summon, ChooseStepDirectionToward(sBody.Position, oBody.Position), outbox);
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
            SpawnMonsterFromTemplate(r.MonsterTemplateId, r.SpawnOrigin, outbox);
        }
    }

    private static bool IsHumanPlayer(LiveActorState actor) => !actor.IsMonster && !actor.IsSummon;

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
        foreach (var observerId in _aoi.QueryViewport(changedCoord, halfWidthSqm: 12, halfHeightSqm: 10))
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
    }

    public void SyncObserverAoi(LiveActorState observer, List<OutboundEnvelope> outbox)
    {
        var oBody = _grid.GetEntity(observer.EntityId);
        if (oBody is null)
            return;

        var nearbyIds = _aoi.QueryViewport(oBody.Position, halfWidthSqm: 12, halfHeightSqm: 10).ToHashSet();

        foreach (var vanishedId in observer.KnownAoiEntities.Where(id => !nearbyIds.Contains(id)).ToList())
        {
            observer.KnownAoiEntities.Remove(vanishedId);
            outbox.Add(new OutboundEnvelope(observer.EntityId, new EntityDespawnPacket(vanishedId)));
        }

        foreach (var visibleId in nearbyIds)
        {
            if (!observer.KnownAoiEntities.Add(visibleId))
                continue;

            if (_actors.TryGetValue(visibleId, out var ent) && _grid.GetEntity(visibleId) is { } entBody)
                outbox.Add(new OutboundEnvelope(observer.EntityId, BuildSpawnPacket(ent, entBody)));
        }
    }

    private void BroadcastSpawnToNearbyPlayers(LiveActorState spawned, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(spawned.EntityId);
        if (body is null)
            return;

        var pkt = BuildSpawnPacket(spawned, body);
        foreach (var observerId in _aoi.QueryViewport(pos, halfWidthSqm: 12, halfHeightSqm: 10))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && obs.KnownAoiEntities.Add(spawned.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, pkt));
        }
    }

    private void SyncEntityVisibilityForNearbyPlayers(LiveActorState entity, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(entity.EntityId);
        if (body is null)
            return;

        var spawnPkt = BuildSpawnPacket(entity, body);
        foreach (var observerId in _aoi.QueryViewport(pos, halfWidthSqm: 12, halfHeightSqm: 10))
        {
            if (_actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs) && obs.KnownAoiEntities.Add(entity.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, spawnPkt));
        }
    }

    private void BroadcastToAoiPlayers(TileCoord origin, IWirePacket packet, List<OutboundEnvelope> outbox, ulong excludeEntityId = 0)
    {
        foreach (var observerId in _aoi.QueryViewport(origin, halfWidthSqm: 12, halfHeightSqm: 10))
        {
            if (observerId != excludeEntityId && _actors.TryGetValue(observerId, out var obs) && IsHumanPlayer(obs))
                outbox.Add(new OutboundEnvelope(observerId, packet));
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
            actor.MaxHp);
}
