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
    public int Hp { get; set; } = 150;
    public int MaxHp { get; set; } = 150;
    public int PrimaryResource { get; set; } = 100;
    public int MaxPrimaryResource { get; set; } = 100;
    public ulong LockedTargetEntityId { get; set; }
    public Dictionary<string, ulong> ExhaustUntilTick { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ulong> SkillCooldownUntilTick { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Loop autoritativo determinístico de 20 Hz do mundo em tempo real (sem IA, sem turnos e sem I/O bloqueante).
/// </summary>
public sealed class AuthoritativeWorldLoop
{
    private readonly HotReloadContentStore _contentStore;
    private readonly WorldGrid3D _grid;
    private readonly SpatialAoiGrid _aoi = new();
    private readonly DeterministicRng _rng;
    private readonly ConcurrentQueue<(ulong ActorEntityId, IWirePacket Intent)> _inbound = new();
    private readonly Dictionary<ulong, LiveActorState> _actors = [];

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

    public bool TrySpawnActor(LiveActorState actor, TileCoord position, ushort baseStepTicks = 4)
    {
        var body = new SpatialEntityBody
        {
            EntityId = actor.EntityId,
            Position = position,
            BaseOrthogonalStepTicks = baseStepTicks
        };

        if (!_grid.TrySpawnEntity(body))
            return false;

        _actors[actor.EntityId] = actor;
        _aoi.Upsert(actor.EntityId, position);
        return true;
    }

    public void EnqueueIntent(ulong actorEntityId, IWirePacket intent) =>
        _inbound.Enqueue((actorEntityId, intent));

    /// <summary>
    /// Executa 1 tick fixo de 50ms:
    /// 1) Comita eventual hot-reload de Content Bundle exatamente na fronteira antes do tick;
    /// 2) Processa intenções de movimento/target/skills no grid 3D;
    /// 3) Emite apenas deltas binários para observadores dentro da AOI.
    /// </summary>
    public IReadOnlyList<OutboundEnvelope> StepSingleTick()
    {
        var outbox = new List<OutboundEnvelope>();

        // 1. Hot-swap atômico entre ticks (publicação de conteúdo sem novo deploy!)
        if (_contentStore.TryCommitStagedAtTickBoundary(out var updatedContent) && updatedContent is not null)
        {
            var notify = new ContentVersionChangedPacket(updatedContent.ContentHash, updatedContent.Revision);
            foreach (var actorId in _actors.Keys)
                outbox.Add(new OutboundEnvelope(actorId, notify));
        }

        CurrentTick++;
        var content = _contentStore.Current;

        // 2. Processa fila de intenções recebidas da rede
        while (_inbound.TryDequeue(out var cmd))
        {
            if (!_actors.TryGetValue(cmd.ActorEntityId, out var actor))
                continue;

            switch (cmd.Intent)
            {
                case MoveStepIntentPacket move:
                    HandleMoveIntent(actor, move, outbox);
                    break;

                case SetTargetIntentPacket target:
                    actor.LockedTargetEntityId = _actors.ContainsKey(target.TargetEntityId) ? target.TargetEntityId : 0UL;
                    break;

                case UseSkillIntentPacket cast:
                    HandleUseSkillIntent(actor, cast, content, outbox);
                    break;
            }
        }

        return outbox;
    }

    private void HandleMoveIntent(LiveActorState actor, MoveStepIntentPacket move, List<OutboundEnvelope> outbox)
    {
        if (!_grid.TryStepEntity(actor.EntityId, move.Direction, CurrentTick, out var from, out var to, out var stepTicks))
            return;

        _aoi.Upsert(actor.EntityId, to);
        var body = _grid.GetEntity(actor.EntityId)!;
        var packet = new EntityStepPacket(actor.EntityId, from, to, body.Facing, stepTicks);
        BroadcastToAoi(to, packet, outbox);
    }

    private void HandleUseSkillIntent(
        LiveActorState actor,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (!content.Skills.TryGetValue(cast.SkillId, out var skill))
            return;

        if (actor.PrimaryResource < skill.ResourceCost)
            return;

        if (actor.ExhaustUntilTick.TryGetValue(skill.ExhaustGroupId, out var exUntil) && CurrentTick < exUntil)
            return;

        if (actor.SkillCooldownUntilTick.TryGetValue(skill.Id, out var skUntil) && CurrentTick < skUntil)
            return;

        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        body.Facing = cast.Facing.ToCardinalFacing(body.Facing);

        IReadOnlyList<TileCoord> affectedTiles;
        if (skill.Targeting is SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CenteredMask &&
            skill.TileMaskId is not null &&
            content.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
        {
            affectedTiles = TileMaskGeometry.ProjectMask(mask, body.Position, body.Facing, _grid, skill.RequiresLineOfSight);
        }
        else if (skill.Targeting == SpatialTargetingMode.CrosshairTileMask &&
                 cast.CrosshairTile.HasValue &&
                 skill.TileMaskId is not null &&
                 content.TileMasks.TryGetValue(skill.TileMaskId, out var crossMask))
        {
            var aim = cast.CrosshairTile.Value;
            if (!body.Position.IsSameFloor(aim) || body.Position.ChebyshevDistance2D(aim) > skill.RangeSqm)
                return;
            if (skill.RequiresLineOfSight && !_grid.HasLineOfSight(body.Position, aim))
                return;
            affectedTiles = TileMaskGeometry.ProjectMask(crossMask, aim, body.Facing, _grid, skill.RequiresLineOfSight);
        }
        else
        {
            affectedTiles = [body.Position];
        }

        // Consome recursos e aplica cooldown + exaustão em ticks
        actor.PrimaryResource -= skill.ResourceCost;
        var exhaustDef = content.ExhaustGroups[skill.ExhaustGroupId];
        var exhaustTicks = SimClock.MsToTicks(exhaustDef.DefaultCooldownMs);
        var cooldownTicks = SimClock.MsToTicks(skill.CooldownMs);

        actor.ExhaustUntilTick[skill.ExhaustGroupId] = CurrentTick + exhaustTicks;
        actor.SkillCooldownUntilTick[skill.Id] = CurrentTick + cooldownTicks;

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

        var vfxPacket = new TileEffectVfxPacket(
            skill.Id,
            skill.Visual,
            DurationTicks: 12,
            AffectedTiles: affectedTiles);

        BroadcastToAoi(body.Position, vfxPacket, outbox);
    }

    private void BroadcastToAoi(TileCoord origin, IWirePacket packet, List<OutboundEnvelope> outbox)
    {
        foreach (var observerId in _aoi.QueryViewport(origin))
        {
            if (_actors.ContainsKey(observerId))
                outbox.Add(new OutboundEnvelope(observerId, packet));
        }
    }
}
