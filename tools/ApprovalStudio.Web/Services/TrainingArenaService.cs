using ApprovalStudio.Web.Storage;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;

namespace ApprovalStudio.Web.Services;

public sealed record ArenaTestRequest(
    string? SkillId,
    SpatialSkillDefinition? DraftSkill,
    Dictionary<string, string>? DraftGlossary,
    string Scenario = "dummy", // "dummy" | "moving_target" | "group_3" | "boss_3x3"
    GridDirection Facing = GridDirection.North,
    int TargetOffsetX = 0,
    int TargetOffsetY = -2,
    int DurationTicks = 60);

public sealed record ArenaEntitySnapshot(
    ulong EntityId,
    string Name,
    bool IsCaster,
    bool IsBoss,
    int X,
    int Y,
    byte FootprintW,
    byte FootprintH,
    int HpBefore,
    int HpAfter,
    int MaxHp);

public sealed record ArenaEventEntry(
    ulong Tick,
    string Kind,
    string Summary,
    int? X = null,
    int? Y = null,
    int? Amount = null);

public sealed record ArenaTestResult(
    string SkillId,
    string Scenario,
    int SimulatedTicks,
    int TotalDamageDealt,
    int TotalHealingDone,
    int CastsSucceeded,
    IReadOnlyList<TileCoord> AffectedTiles,
    IReadOnlyList<ArenaEntitySnapshot> Entities,
    IReadOnlyList<ArenaEventEntry> Events,
    SkillVisualSpec Visual);

/// <summary>
/// Arena de Treino 20 Hz determinística executando o AuthoritativeWorldLoop real do servidor:
/// - Permite testar qualquer skill (publicada ou rascunho em edição) contra Boneco Estático,
///   Boneco Móvel, Grupo de 3 Alvos ou Boss de Treino 3×3 sem afetar o servidor em produção.
/// </summary>
public sealed class TrainingArenaService
{
    private readonly StudioStateStore _store;
    private readonly PackedBundlePayload _basePayload;

    public TrainingArenaService(StudioStateStore store, PackedBundlePayload basePayload)
    {
        _store = store;
        _basePayload = basePayload;
    }

    public ArenaTestResult RunArenaScenario(ArenaTestRequest req)
    {
        var skill = ResolveSkill(req);
        var durationTicks = Math.Clamp(req.DurationTicks <= 0 ? 60 : req.DurationTicks, 20, 200);

        // Monta um snapshot imutável isolado com a skill testada (incluindo rascunho não publicado!)
        var mergedGlossary = new Dictionary<string, string>(_basePayload.Glossary, StringComparer.Ordinal);
        if (req.DraftGlossary is not null)
        {
            foreach (var (k, v) in req.DraftGlossary)
                mergedGlossary[k] = v;
        }
        if (!mergedGlossary.ContainsKey(skill.NameKey))
            mergedGlossary[skill.NameKey] = skill.Id;
        if (!mergedGlossary.ContainsKey(skill.DescriptionKey))
            mergedGlossary[skill.DescriptionKey] = skill.Id;

        var skillsList = _basePayload.Skills
            .Where(s => !s.Id.Equals(skill.Id, StringComparison.Ordinal))
            .Append(skill)
            .ToList();

        var arenaContent = new ImmutableWorldContent(
            contentHash: "arena-sandbox",
            revision: 1,
            glossary: new GlossaryCatalog(_basePayload.Locale, mergedGlossary),
            gradeBands: _basePayload.GradeBands,
            exhaustGroups: _basePayload.ExhaustGroups,
            tileMasks: _basePayload.TileMasks,
            powerSources: _basePayload.PowerSources,
            skills: skillsList,
            monsters: _basePayload.Monsters,
            innateFragments: _basePayload.InnateFragments,
            constellationNodes: _basePayload.ConstellationNodes,
            phenomenonResonances: _basePayload.PhenomenonResonances,
            items: _basePayload.Items,
            huntZones: _basePayload.HuntZones,
            terrainMovementRules: _basePayload.TerrainMovementRules,
            combatRules: _basePayload.CombatRules,
            pvpRules: _basePayload.PvpRules,
            resolutionPriorities: _basePayload.ResolutionPriorities,
            safetyLimits: _basePayload.SafetyLimits,
            contextPolicies: _basePayload.ContextPolicies,
            terrainReactions: _basePayload.TerrainReactions);

        var grid = new WorldGrid3D();
        for (var y = -8; y <= 8; y++)
        {
            for (var x = -8; x <= 8; x++)
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.DungeonFloor);
        }

        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(arenaContent), grid, rngSeed: 0xA2E4A1UL);

        var caster = new LiveActorState
        {
            EntityId = 1001,
            CharacterId = "arena_tester",
            Name = "Curador (Treino)",
            IsMonster = false,
            Level = 45,
            Hp = 2000,
            MaxHp = 2000,
            PrimaryResource = 2000,
            MaxPrimaryResource = 2000,
            BaseAttackPower = 85,
            BaseDefense = 25
        };

        // Satisfaz condições de HP baixo ou marca para que a skill dispare durante o teste
        foreach (var cond in skill.Conditions)
        {
            if (cond.Kind == ActivationConditionKind.SelfHpBelowPercent)
                caster.Hp = Math.Max(200, (int)(caster.MaxHp * Math.Clamp(cond.ThresholdValue - 0.05, 0.15, 0.85)));
        }

        var casterPos = new TileCoord(0, 0, 0);
        loop.TrySpawnActor(caster, casterPos);

        var targetX = Math.Clamp(req.TargetOffsetX, -5, 5);
        var targetY = Math.Clamp(req.TargetOffsetY, -5, 5);
        if (targetX == 0 && targetY == 0)
            targetY = -2;

        var trackedActors = new List<(LiveActorState Actor, int InitialHp)> { (caster, caster.Hp) };
        ulong primaryTargetId = 0;

        switch (req.Scenario.ToLowerInvariant())
        {
            case "boss_3x3":
            {
                var boss = new LiveActorState
                {
                    EntityId = 2001,
                    CharacterId = "arena_boss",
                    Name = "Boss de Treino 3×3",
                    IsMonster = true,
                    IsBoss = true,
                    FootprintW = 3,
                    FootprintH = 3,
                    Level = 60,
                    Hp = 12000,
                    MaxHp = 12000,
                    BaseAttackPower = 40,
                    BaseDefense = 18,
                    AggroRadiusSqm = 8,
                    LeashRadiusSqm = 10,
                    HomeSpawn = new TileCoord(targetX, targetY - 1, 0),
                    TelegraphLeadTicks = 16
                };
                loop.TrySpawnActor(boss, boss.HomeSpawn, baseStepTicks: 8);
                trackedActors.Add((boss, boss.Hp));
                primaryTargetId = boss.EntityId;
                break;
            }
            case "group_3":
            {
                TileCoord[] offsets = [new(targetX, targetY, 0), new(targetX - 1, targetY, 0), new(targetX + 1, targetY, 0)];
                for (var i = 0; i < offsets.Length; i++)
                {
                    var d = CreateDummy(2001UL + (ulong)i, $"Alvo Treino #{i + 1}", 4000, aggroRadius: 0);
                    loop.TrySpawnActor(d, offsets[i], baseStepTicks: 6);
                    trackedActors.Add((d, d.Hp));
                    if (i == 0) primaryTargetId = d.EntityId;
                }
                break;
            }
            case "moving_target":
            {
                var mover = CreateDummy(2001, "Boneco Móvel", 5000, aggroRadius: 6);
                loop.TrySpawnActor(mover, new TileCoord(targetX, targetY, 0), baseStepTicks: 5);
                trackedActors.Add((mover, mover.Hp));
                primaryTargetId = mover.EntityId;
                break;
            }
            default:
            {
                var dummy = CreateDummy(2001, "Boneco Estático", 5000, aggroRadius: 0);
                loop.TrySpawnActor(dummy, new TileCoord(targetX, targetY, 0), baseStepTicks: 6);
                trackedActors.Add((dummy, dummy.Hp));
                primaryTargetId = dummy.EntityId;
                break;
            }
        }

        // Seleciona alvo e dispara skill no tick 1
        var crosshair = new TileCoord(targetX, targetY, 0);
        loop.EnqueueIntent(caster.EntityId, new SetTargetIntentPacket(primaryTargetId));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket(skill.Id, req.Facing, primaryTargetId, crosshair));

        var totalDamage = 0;
        var totalHealing = 0;
        var casts = 0;
        var affectedTiles = new HashSet<TileCoord>();
        var events = new List<ArenaEventEntry>();

        for (ulong t = 1; t <= (ulong)durationTicks; t++)
        {
            var outbox = loop.StepSingleTick();
            var seenPackets = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var env in outbox)
            {
                if (!seenPackets.Add(env.Packet))
                    continue;

                switch (env.Packet)
                {
                    case CombatHitEventPacket hit:
                    {
                        if (hit.IsHeal)
                        {
                            totalHealing += hit.Amount;
                            events.Add(new ArenaEventEntry(t, "Heal", $"+{hit.Amount} HP em #{hit.TargetEntityId}", hit.TargetPos.X, hit.TargetPos.Y, hit.Amount));
                        }
                        else
                        {
                            totalDamage += hit.Amount;
                            events.Add(new ArenaEventEntry(t, "Damage", $"{hit.Amount} dano{(hit.IsCritical ? " (CRIT)" : "")} em #{hit.TargetEntityId}", hit.TargetPos.X, hit.TargetPos.Y, hit.Amount));
                        }
                        break;
                    }
                    case TileEffectVfxPacket vfx:
                    {
                        casts++;
                        foreach (var tile in vfx.AffectedTiles)
                            affectedTiles.Add(tile);
                        events.Add(new ArenaEventEntry(t, "Vfx", $"Skill '{vfx.SkillId}' atingiu {vfx.AffectedTiles.Count} sqm"));
                        break;
                    }
                    case ProjectileSpawnPacket proj:
                    {
                        affectedTiles.Add(proj.To);
                        events.Add(new ArenaEventEntry(t, "Projectile", $"Projétil ({proj.From.X},{proj.From.Y}) -> ({proj.To.X},{proj.To.Y})", proj.To.X, proj.To.Y));
                        break;
                    }
                    case EntityStepPacket step:
                    {
                        events.Add(new ArenaEventEntry(t, "Move", $"Entidade #{step.EntityId} moveu para ({step.To.X},{step.To.Y})", step.To.X, step.To.Y));
                        break;
                    }
                }
            }
        }

        // Garante projeção geométrica dos tiles da máscara mesmo quando a skill é buff/self sem pacote de hit
        if (affectedTiles.Count == 0 && skill.TileMaskId is not null && arenaContent.TileMasks.TryGetValue(skill.TileMaskId, out var mask))
        {
            var origin = skill.Targeting == SpatialTargetingMode.CrosshairTileMask ? crosshair : casterPos;
            foreach (var tile in TileMaskGeometry.ProjectMask(mask, origin, req.Facing, grid, skill.RequiresLineOfSight))
                affectedTiles.Add(tile);
        }

        var entities = trackedActors.Select(ta =>
        {
            var body = grid.GetEntity(ta.Actor.EntityId);
            return new ArenaEntitySnapshot(
                ta.Actor.EntityId,
                ta.Actor.Name,
                ta.Actor.EntityId == caster.EntityId,
                ta.Actor.IsBoss,
                body?.Position.X ?? 0,
                body?.Position.Y ?? 0,
                ta.Actor.FootprintW,
                ta.Actor.FootprintH,
                ta.InitialHp,
                ta.Actor.Hp,
                ta.Actor.MaxHp);
        }).ToList();

        return new ArenaTestResult(
            SkillId: skill.Id,
            Scenario: req.Scenario,
            SimulatedTicks: durationTicks,
            TotalDamageDealt: totalDamage,
            TotalHealingDone: totalHealing,
            CastsSucceeded: Math.Max(casts, totalDamage > 0 || totalHealing > 0 ? 1 : 0),
            AffectedTiles: affectedTiles.ToList(),
            Entities: entities,
            Events: events.Take(80).ToList(),
            Visual: skill.Visual);
    }

    private SpatialSkillDefinition ResolveSkill(ArenaTestRequest req)
    {
        if (req.DraftSkill is not null)
            return req.DraftSkill;

        if (!string.IsNullOrWhiteSpace(req.SkillId))
        {
            var hist = _store.GetSkillVersionHistory(req.SkillId);
            if (hist.Count > 0)
                return SkillInspectionService.DeserializeSkill(hist[0].SkillJson);
        }

        throw new InvalidOperationException("Informe 'skillId' ou 'draftSkill' para executar a arena de treino.");
    }

    private static LiveActorState CreateDummy(ulong id, string name, int hp, int aggroRadius) => new()
    {
        EntityId = id,
        CharacterId = $"dummy_{id}",
        Name = name,
        IsMonster = true,
        IsBoss = false,
        FootprintW = 1,
        FootprintH = 1,
        Level = 30,
        Hp = hp,
        MaxHp = hp,
        BaseAttackPower = aggroRadius > 0 ? 15 : 0,
        BaseDefense = 8,
        AggroRadiusSqm = aggroRadius,
        LeashRadiusSqm = 10
    };
}
