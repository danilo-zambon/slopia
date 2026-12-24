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
    public string? MonsterTemplateId { get; init; }
    public TileCoord HomeSpawn { get; init; }
    public ushort OutfitId { get; set; } = 128;
    public byte FootprintW { get; init; } = 1;
    public byte FootprintH { get; init; } = 1;
    public int Level { get; set; } = 1;
    public long Xp { get; set; }
    public int Hp { get; set; } = 150;
    public int MaxHp { get; set; } = 150;
    public int PrimaryResource { get; set; } = 100;
    public int MaxPrimaryResource { get; set; } = 100;
    public int BaseAttackPower { get; set; } = 22;
    public int BaseDefense { get; set; } = 6;
    public int AutoAttackRangeSqm { get; set; } = 1;
    public ushort AutoAttackIntervalTicks { get; set; } = 32; // 1.6s a 20 Hz
    public int PreferredAiRangeSqm { get; set; } = 1;
    public int AggroRadiusSqm { get; set; } = 6;
    public ulong LockedTargetEntityId { get; set; }
    public ulong NextAutoAttackTick { get; set; }
    public Dictionary<string, ulong> ExhaustUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> SkillCooldownUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> ActiveMarksUntilTick { get; } = new(StringComparer.Ordinal);
    public HashSet<ulong> KnownAoiEntities { get; } = [];
    public TileCoord LastViewportCenter { get; set; } = new(int.MinValue, int.MinValue, 0);
}

public sealed record ScheduledRespawn(ulong RespawnAtTick, string MonsterTemplateId, TileCoord SpawnOrigin);

/// <summary>
/// Loop autoritativo determinístico de 20 Hz do mundo em tempo real estilo Tibia:
/// - Hot-swap de Content Bundles na fronteira entre ticks;
/// - Movimento em grid 8-direcional (body-block, diagonal 2×, escadas multi-andar Z);
/// - Target Lock + Auto-Attack cadenciado com Line of Sight (Bresenham);
/// - Skills espaciais (ondas/feixes/explosões/crosshair/projéteis) com grupos de exaustão e VFX procedurais;
/// - IA em tempo real de monstros (aggro, perseguição/kiting, ataques e respawn).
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
    private ulong _nextEntityId = 1000;

    public ulong CurrentTick { get; private set; }
    public WorldGrid3D Grid => _grid;
    public DeterministicRng Rng => _rng;
    public ImmutableWorldContent CurrentContent => _contentStore.Current;

    public AuthoritativeWorldLoop(HotReloadContentStore contentStore, WorldGrid3D? grid = null, ulong rngSeed = 0x510B1AUL)
    {
        _contentStore = contentStore;
        _grid = grid ?? new WorldGrid3D();
        _rng = new DeterministicRng(rngSeed);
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
            if (!actor.IsMonster)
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
        if (!_actors.Remove(entityId, out var removed))
            return;

        var body = _grid.GetEntity(entityId);
        var pos = body?.Position ?? removed.HomeSpawn;
        _grid.RemoveEntity(entityId);
        _aoi.Remove(entityId);

        foreach (var other in _actors.Values)
        {
            if (other.LockedTargetEntityId == entityId)
                other.LockedTargetEntityId = 0;

            if (!other.IsMonster && other.KnownAoiEntities.Remove(entityId))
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

        // 1. Hot-reload atômico na fronteira do tick
        if (_contentStore.TryCommitStagedAtTickBoundary(out var updatedContent) && updatedContent is not null)
        {
            var notify = new ContentVersionChangedPacket(updatedContent.ContentHash, updatedContent.Revision);
            foreach (var actor in _actors.Values.Where(a => !a.IsMonster))
                outbox.Add(new OutboundEnvelope(actor.EntityId, notify));
        }

        CurrentTick++;
        var content = _contentStore.Current;

        // 2. Drena intenções dos clientes
        while (_inbound.TryDequeue(out var cmd))
        {
            if (!_actors.TryGetValue(cmd.ActorEntityId, out var actor) || actor.IsMonster || actor.Hp <= 0)
                continue;

            switch (cmd.Intent)
            {
                case MoveStepIntentPacket move:
                    HandleMoveIntent(actor, move.Direction, outbox);
                    break;

                case SetTargetIntentPacket target:
                    actor.LockedTargetEntityId =
                        target.TargetEntityId != actor.EntityId && _actors.ContainsKey(target.TargetEntityId)
                            ? target.TargetEntityId
                            : 0UL;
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

        // 3. Regeneração natural em Protection Zone e recursos (a cada 1s = 20 ticks)
        if (CurrentTick % SimClock.TickRateHz == 0)
            StepNaturalRegen(content, outbox);

        // 4. IA em tempo real dos monstros no grid
        StepMonstersRealtimeAi(content, outbox);

        // 5. Auto-attack cadenciado estilo Tibia para todos os atores com Target Lock
        StepAutoAttacks(outbox);

        // 6. Respawns agendados
        StepScheduledRespawns(outbox);

        return outbox;
    }

    private void HandleMoveIntent(LiveActorState actor, GridDirection dir, List<OutboundEnvelope> outbox)
    {
        if (!_grid.TryStepEntity(actor.EntityId, dir, CurrentTick, out var from, out var to, out var stepTicks))
            return;

        // Verifica escada multi-andar estilo Tibia (StairsDown / StairsUp)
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
            // Mudança de andar Z: despawna para observadores do andar antigo e sincroniza novo andar
            BroadcastToAoiPlayers(from, new EntityDespawnPacket(actor.EntityId), outbox, excludeEntityId: actor.EntityId);
            BroadcastSpawnToNearbyPlayers(actor, to, outbox);
        }

        if (!actor.IsMonster)
        {
            SendViewportIfMovedFar(actor, to, force: from.Z != to.Z, outbox);
            SyncObserverAoi(actor, outbox);
        }
        else
        {
            SyncMonsterVisibilityForNearbyPlayers(actor, to, outbox);
        }
    }

    private void HandleUseSkillIntent(
        LiveActorState actor,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!content.Skills.TryGetValue(cast.SkillId, out var skill))
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        var isOffensive = skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.DirectDamage or RealtimeEffectOpKind.PeriodicDamage or RealtimeEffectOpKind.ExpandSpatialDomain);
        if (isOffensive && _grid.IsProtectionZone(body.Position))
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

        body.Facing = cast.Facing.ToCardinalFacing(body.Facing);

        var targetEntityId = cast.TargetEntityId != 0 ? cast.TargetEntityId : actor.LockedTargetEntityId;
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
                if (!_actors.TryGetValue(targetEntityId, out var locked) || locked.Hp <= 0)
                    return;
                var tBody = _grid.GetEntity(locked.EntityId);
                if (tBody is null || !body.Position.IsSameFloor(tBody.Position) || body.Position.ChebyshevDistance2D(tBody.Position) > skill.RangeSqm)
                    return;
                if (isOffensive && _grid.IsProtectionZone(tBody.Position))
                    return;
                if (skill.RequiresLineOfSight && !_grid.HasLineOfSight(body.Position, tBody.Position))
                    return;

                body.Facing = GridDirectionExtensions.FromVector(tBody.Position.X - body.Position.X, tBody.Position.Y - body.Position.Y, body.Facing);
                affectedTiles.Add(tBody.Position);
                hitTargets.Add(locked);

                if (body.Position.ChebyshevDistance2D(tBody.Position) > 1)
                {
                    BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, tBody.Position, 4, skill.Visual), outbox);
                }
                break;
            }

            case SpatialTargetingMode.LinearProjectile:
            {
                var (dx, dy) = body.Facing.ToDelta();
                if (targetEntityId != 0 && _actors.TryGetValue(targetEntityId, out var locked) && _grid.GetEntity(locked.EntityId) is { } tb &&
                    tb.Position.IsSameFloor(body.Position) && body.Position.ChebyshevDistance2D(tb.Position) <= skill.RangeSqm &&
                    (!skill.RequiresLineOfSight || _grid.HasLineOfSight(body.Position, tb.Position)))
                {
                    body.Facing = GridDirectionExtensions.FromVector(tb.Position.X - body.Position.X, tb.Position.Y - body.Position.Y, body.Facing);
                    affectedTiles.Add(tb.Position);
                    if (!isOffensive || !_grid.IsProtectionZone(tb.Position))
                        hitTargets.Add(locked);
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
            {
                if (!cast.CrosshairTile.HasValue || skill.TileMaskId is null || !content.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
                    return;
                var aim = cast.CrosshairTile.Value;
                if (!body.Position.IsSameFloor(aim) || body.Position.ChebyshevDistance2D(aim) > skill.RangeSqm)
                    return;
                if (skill.RequiresLineOfSight && !_grid.HasLineOfSight(body.Position, aim))
                    return;
                BroadcastToAoiPlayers(body.Position, new ProjectileSpawnPacket(body.Position, aim, 4, skill.Visual), outbox);
                affectedTiles.AddRange(TileMaskGeometry.ProjectMask(mask, aim, body.Facing, _grid, skill.RequiresLineOfSight));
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
                        if ((dx * dx) + (dy * dy) <= (r * r) + 1)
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

        actor.ExhaustUntilTick[skill.ExhaustGroupId] = CurrentTick + exhaustTicks;
        actor.SkillCooldownUntilTick[skill.Id] = CurrentTick + cooldownTicks;

        if (!actor.IsMonster)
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
                    cooldownTicks)));
        }

        BroadcastToAoiPlayers(
            body.Position,
            new TileEffectVfxPacket(skill.Id, skill.Visual, DurationTicks: 10, AffectedTiles: affectedTiles),
            outbox);

        // Aplica operações de efeito da skill
        foreach (var op in skill.Effects)
        {
            switch (op.Op)
            {
                case RealtimeEffectOpKind.DirectDamage:
                case RealtimeEffectOpKind.ExpandSpatialDomain:
                {
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                    {
                        var rawDmg = (int)Math.Round(actor.BaseAttackPower * op.PotencyMultiplier * (0.92 + (_rng.NextDouble01() * 0.16)));
                        ApplyDamage(actor, victim, rawDmg, op.Element, outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.DirectHeal:
                {
                    var targets = hitTargets.Count > 0 ? hitTargets : [actor];
                    foreach (var ally in targets.Where(a => a.Hp > 0))
                    {
                        var heal = Math.Max(8, (int)Math.Round((20 + actor.Level * 4) * op.PotencyMultiplier));
                        ally.Hp = Math.Min(ally.MaxHp, ally.Hp + heal);
                        var pos = _grid.GetEntity(ally.EntityId)?.Position ?? body.Position;
                        BroadcastToAoiPlayers(
                            pos,
                            new CombatHitEventPacket(actor.EntityId, ally.EntityId, pos, heal, IsHeal: true, IsCritical: false, (byte)op.Element, ally.Hp, ally.MaxHp),
                            outbox);
                    }
                    break;
                }

                case RealtimeEffectOpKind.ApplyMark when !string.IsNullOrWhiteSpace(op.StatusOrMarkTag):
                {
                    var durTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                    foreach (var victim in hitTargets.Where(v => v.EntityId != actor.EntityId && v.Hp > 0))
                        victim.ActiveMarksUntilTick[op.StatusOrMarkTag] = CurrentTick + durTicks;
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
                // Monstros não causam fogo amigo em outros monstros
                if (caster.IsMonster && target.IsMonster)
                    continue;
                results.Add(target);
            }
        }
    }

    private void StepAutoAttacks(List<OutboundEnvelope> outbox)
    {
        foreach (var attacker in _actors.Values.ToList())
        {
            if (attacker.Hp <= 0 || attacker.LockedTargetEntityId == 0 || CurrentTick < attacker.NextAutoAttackTick)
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

            if (!_grid.HasLineOfSight(aBody.Position, tBody.Position))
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

    private void ApplyDamage(LiveActorState attacker, LiveActorState target, int rawDamage, DamageElement element, List<OutboundEnvelope> outbox)
    {
        if (target.Hp <= 0)
            return;

        var isCrit = _rng.NextDouble01() < 0.10;
        var mult = isCrit ? 1.50 : 1.0;
        if (target.ActiveMarksUntilTick.Values.Any(until => CurrentTick < until))
            mult *= 1.18;

        var finalDmg = Math.Max(1, (int)Math.Round((rawDamage * mult) - (target.BaseDefense * 0.45)));
        target.Hp = Math.Max(0, target.Hp - finalDmg);

        var tPos = _grid.GetEntity(target.EntityId)?.Position ?? target.HomeSpawn;
        BroadcastToAoiPlayers(
            tPos,
            new CombatHitEventPacket(attacker.EntityId, target.EntityId, tPos, finalDmg, IsHeal: false, isCrit, (byte)element, target.Hp, target.MaxHp),
            outbox);

        if (!target.IsMonster)
        {
            outbox.Add(new OutboundEnvelope(
                target.EntityId,
                new VitalsAndCooldownDeltaPacket(target.EntityId, target.Hp, target.MaxHp, target.PrimaryResource, target.MaxPrimaryResource, null, 0, null, 0)));
        }

        if (target.Hp <= 0)
            HandleActorDeath(attacker, target, outbox);
    }

    private void HandleActorDeath(LiveActorState killer, LiveActorState victim, List<OutboundEnvelope> outbox)
    {
        if (victim.IsMonster)
        {
            var xpGain = 25 + (victim.Level * 20);
            if (!killer.IsMonster)
                GrantPlayerXp(killer, xpGain, outbox);

            if (victim.MonsterTemplateId is not null)
                _pendingRespawns.Add(new ScheduledRespawn(CurrentTick + 200, victim.MonsterTemplateId, victim.HomeSpawn)); // 10s respawn

            DespawnActor(victim.EntityId, outbox);
            return;
        }

        // Morte de jogador: reviver imediatamente no Templo Seguro (PZ) com vida cheia
        victim.LockedTargetEntityId = 0;
        victim.Hp = victim.MaxHp;
        victim.PrimaryResource = victim.MaxPrimaryResource;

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

    private void StepNaturalRegen(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        foreach (var player in _actors.Values.Where(a => !a.IsMonster && a.Hp > 0))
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

    private void StepMonstersRealtimeAi(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        foreach (var mon in _actors.Values.Where(a => a.IsMonster && a.Hp > 0).ToList())
        {
            var mBody = _grid.GetEntity(mon.EntityId);
            if (mBody is null)
                continue;

            // Adquire ou valida alvo jogador fora de PZ
            LiveActorState? target = null;
            if (mon.LockedTargetEntityId != 0 && _actors.TryGetValue(mon.LockedTargetEntityId, out var curTarget) && curTarget.Hp > 0)
            {
                var tb = _grid.GetEntity(curTarget.EntityId);
                if (tb is not null && tb.Position.IsSameFloor(mBody.Position) &&
                    !_grid.IsProtectionZone(tb.Position) &&
                    mBody.Position.ChebyshevDistance2D(tb.Position) <= mon.AggroRadiusSqm + 3)
                {
                    target = curTarget;
                }
            }

            if (target is null)
            {
                mon.LockedTargetEntityId = 0;
                var bestDist = int.MaxValue;
                foreach (var candidateId in _aoi.QueryViewport(mBody.Position, mon.AggroRadiusSqm, mon.AggroRadiusSqm))
                {
                    if (!_actors.TryGetValue(candidateId, out var p) || p.IsMonster || p.Hp <= 0)
                        continue;
                    var pb = _grid.GetEntity(p.EntityId);
                    if (pb is null || _grid.IsProtectionZone(pb.Position))
                        continue;
                    var d = mBody.Position.ChebyshevDistance2D(pb.Position);
                    if (d <= mon.AggroRadiusSqm && d < bestDist)
                    {
                        bestDist = d;
                        target = p;
                    }
                }

                if (target is not null)
                    mon.LockedTargetEntityId = target.EntityId;
            }

            if (target is null)
                continue;

            var targetBody = _grid.GetEntity(target.EntityId)!;
            var dist = mBody.Position.ChebyshevDistance2D(targetBody.Position);

            // Persegue se longe do alcance preferido; recua (kite) se for criatura à distância e o jogador colou em 1 sqm!
            if (CurrentTick >= mBody.NextStepAllowedTick)
            {
                if (dist > mon.PreferredAiRangeSqm)
                {
                    var dir = ChooseStepDirectionToward(mBody.Position, targetBody.Position);
                    HandleMoveIntent(mon, dir, outbox);
                }
                else if (mon.PreferredAiRangeSqm >= 3 && dist == 1)
                {
                    var retreatDir = ChooseStepDirectionToward(targetBody.Position, mBody.Position);
                    HandleMoveIntent(mon, retreatDir, outbox);
                }
            }

            // Tenta usar skill declarativa do template do monstro quando em alcance
            if (mon.MonsterTemplateId is not null &&
                content.Monsters.TryGetValue(mon.MonsterTemplateId, out var tmpl) &&
                tmpl.SkillIds.Count > 0)
            {
                var skId = tmpl.SkillIds[0];
                if (content.Skills.TryGetValue(skId, out var sk) && dist <= Math.Max(1, sk.RangeSqm))
                {
                    var facing = GridDirectionExtensions.FromVector(targetBody.Position.X - mBody.Position.X, targetBody.Position.Y - mBody.Position.Y, mBody.Facing);
                    HandleUseSkillIntent(mon, new UseSkillIntentPacket(skId, facing, target.EntityId, targetBody.Position), content, outbox);
                }
            }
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

    private static GridDirection ChooseStepDirectionToward(TileCoord from, TileCoord to)
    {
        var dx = Math.Sign(to.X - from.X);
        var dy = Math.Sign(to.Y - from.Y);

        return (dx, dy) switch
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
            {
                outbox.Add(new OutboundEnvelope(observer.EntityId, BuildSpawnPacket(ent, entBody)));
            }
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
            if (!_actors.TryGetValue(observerId, out var obs) || obs.IsMonster)
                continue;

            if (obs.KnownAoiEntities.Add(spawned.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, pkt));
        }
    }

    private void SyncMonsterVisibilityForNearbyPlayers(LiveActorState monster, TileCoord pos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(monster.EntityId);
        if (body is null)
            return;

        var spawnPkt = BuildSpawnPacket(monster, body);
        foreach (var observerId in _aoi.QueryViewport(pos, halfWidthSqm: 12, halfHeightSqm: 10))
        {
            if (_actors.TryGetValue(observerId, out var obs) && !obs.IsMonster && obs.KnownAoiEntities.Add(monster.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, spawnPkt));
        }
    }

    private void BroadcastToAoiPlayers(TileCoord origin, IWirePacket packet, List<OutboundEnvelope> outbox, ulong excludeEntityId = 0)
    {
        foreach (var observerId in _aoi.QueryViewport(origin, halfWidthSqm: 12, halfHeightSqm: 10))
        {
            if (observerId != excludeEntityId && _actors.TryGetValue(observerId, out var obs) && !obs.IsMonster)
                outbox.Add(new OutboundEnvelope(observerId, packet));
        }
    }

    private static EntitySpawnPacket BuildSpawnPacket(LiveActorState actor, SpatialEntityBody body) =>
        new(
            actor.EntityId,
            actor.Name,
            actor.IsMonster,
            body.Position,
            body.Facing,
            actor.OutfitId,
            actor.FootprintW,
            actor.FootprintH,
            actor.Hp,
            actor.MaxHp);
}
