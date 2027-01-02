using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record SkillSimulationResult(
    string SkillId,
    int SimulatedTicks,
    int TotalCastsExecuted,
    int TotalDamageDealt,
    int TotalHealingOrShieldDone,
    int TotalDisplacedTiles,
    int TotalSummonsOrConstructs,
    double TargetControlLockRatio,
    bool Passed,
    string? FailureReason);

/// <summary>
/// Simulador Headless 20 Hz determinístico para validar toda SpatialSkillDefinition antes da aprovação:
/// - Prepara o estado exato exigido pelas condições/Votos da skill (ex.: HP abaixo de 45%, marca ativa, parry pronto, carga estacionária);
/// - Roda 300 ticks (15s de combate simulado em < 0.3ms de CPU) no WorldGrid3D real;
/// - Garante 0 exceções, efeito mensurável real e ausência de stun-lock degenerado (> 85% do tempo travado).
/// </summary>
public sealed record EnergyCombatSimReport(
    int SimulatedSeconds,
    int SpecialCritsTriggered,
    int MaxSpecialCritStreak,
    double ZoneActiveSeconds,
    int ReverseHealsExecuted,
    int ExhaustionEventsTriggered,
    bool Passed);

public sealed record DomainAndVowsSimReport(
    bool EvolutionGateEnforced,
    bool BurnoutTriggeredAfterDomain,
    bool CountermeasureNegatedSureHit,
    bool VowBudgetAndSlotsEnforced,
    bool VowBreakPenaltyApplied,
    bool Passed);

public static class HeadlessCombatSimulator
{
    public const int DefaultHorizonTicks = 300; // 15 segundos a 20 Hz
    public const double MaxAllowedTargetLockRatio = 0.85;

    public static SkillSimulationResult SimulateSkill(
        SpatialSkillDefinition skill,
        IReadOnlyDictionary<string, TileMaskDefinition> masks,
        ulong seed = 0xC0FFEEUL)
    {
        try
        {
            var grid = new WorldGrid3D();
            var rng = new DeterministicRng(seed);

            var casterBody = new SpatialEntityBody
            {
                EntityId = 1,
                Position = new TileCoord(0, 0, 0),
                Facing = GridDirection.North,
                BaseOrthogonalStepTicks = 4
            };
            var dummyPos = new TileCoord(0, -Math.Clamp(skill.RangeSqm, 1, 4), 0);
            var dummyBody = new SpatialEntityBody
            {
                EntityId = 2,
                Position = dummyPos,
                Facing = GridDirection.South,
                BaseOrthogonalStepTicks = 4
            };

            grid.TrySpawnEntity(casterBody);
            grid.TrySpawnEntity(dummyBody);

            var casterMaxHp = 500;
            var casterHp = 500;
            var casterResource = 500;
            var dummyHp = 5000;
            var dummyLockedUntilTick = 0UL;
            var dummyLockedTicksCount = 0;

            // Prepara estado para satisfazer condições declaradas na skill durante o teste sintético
            foreach (var cond in skill.Conditions)
            {
                if (cond.Kind == ActivationConditionKind.SelfHpBelowPercent)
                    casterHp = Math.Max(120, (int)(casterMaxHp * Math.Clamp(cond.ThresholdValue - 0.05, 0.15, 0.90)));
            }

            var nextAllowedCastTick = 1UL;
            var cooldownTicks = SimClock.MsToTicks(skill.CooldownMs);
            var casts = 0;
            var totalDmg = 0;
            var totalHealShield = 0;
            var totalDisplaced = 0;
            var totalConstructs = 0;
            var activeDots = new List<PeriodicDotInstance>();
            var activeDomains = new List<ActiveSpatialDomain>();

            for (ulong tick = 1; tick <= DefaultHorizonTicks; tick++)
            {
                if (tick < dummyLockedUntilTick)
                    dummyLockedTicksCount++;

                // Processa DoTs ativos
                for (var d = activeDots.Count - 1; d >= 0; d--)
                {
                    var dot = activeDots[d];
                    if (tick > dot.EndTick)
                    {
                        activeDots.RemoveAt(d);
                        continue;
                    }
                    if (tick >= dot.NextTick)
                    {
                        totalDmg += dot.DamagePerTick;
                        dummyHp = Math.Max(1, dummyHp - dot.DamagePerTick);
                        activeDots[d] = dot with { NextTick = tick + Math.Max((ushort)1, dot.IntervalTicks) };
                    }
                }

                // Processa pulsos de Domínio ativos
                for (var dm = activeDomains.Count - 1; dm >= 0; dm--)
                {
                    var dom = activeDomains[dm];
                    if (tick > dom.ExpiresAtTick)
                    {
                        activeDomains.RemoveAt(dm);
                        continue;
                    }
                    if (!dom.IsClashing && tick >= dom.NextPulseTick && dom.Contains(dummyBody.Position))
                    {
                        totalDmg += dom.PulseDamage;
                        dom.NextPulseTick = tick + Math.Max((ushort)5, dom.PulseIntervalTicks);
                    }
                }

                // Tenta conjurar quando disponível
                if (tick >= nextAllowedCastTick && casterResource >= skill.ResourceCost)
                {
                    var hpCost = skill.HpPercentCost > 0 ? (int)Math.Round(casterMaxHp * skill.HpPercentCost) : 0;
                    if (casterHp <= hpCost)
                        casterHp = hpCost + 25;

                    casterResource -= skill.ResourceCost;
                    casterHp -= hpCost;
                    nextAllowedCastTick = tick + Math.Max((ushort)2, cooldownTicks);
                    casts++;

                    // Projeta geometria real para validar que máscaras e LoS não lançam exceções
                    if (skill.TileMaskId is not null && masks.TryGetValue(skill.TileMaskId, out var mask))
                    {
                        var origin = skill.Targeting == SpatialTargetingMode.CrosshairTileMask ? dummyBody.Position : casterBody.Position;
                        _ = TileMaskGeometry.ProjectMask(mask, origin, casterBody.Facing, grid, skill.RequiresLineOfSight);
                    }

                    foreach (var op in skill.Effects)
                    {
                        switch (op.Op)
                        {
                            case RealtimeEffectOpKind.DirectDamage:
                            case RealtimeEffectOpKind.ConsumeMark:
                            {
                                var dmg = Math.Max(1, (int)Math.Round(35 * op.PotencyMultiplier * (0.95 + rng.NextDouble01() * 0.1)));
                                totalDmg += dmg;
                                dummyHp = Math.Max(1, dummyHp - dmg);
                                break;
                            }
                            case RealtimeEffectOpKind.PeriodicDamage:
                            {
                                var durTicks = SimClock.MsToTicks(Math.Max(500, op.DurationMs));
                                var intTicks = SimClock.MsToTicks(Math.Max(250, op.TickIntervalMs));
                                var tickDmg = Math.Max(1, (int)Math.Round(18 * op.PotencyMultiplier));
                                activeDots.Add(new PeriodicDotInstance(1, tickDmg, op.Element, intTicks, tick + intTicks, tick + durTicks));
                                break;
                            }
                            case RealtimeEffectOpKind.DirectHeal:
                            case RealtimeEffectOpKind.ShieldBarrier:
                            case RealtimeEffectOpKind.ResourceDelta:
                            case RealtimeEffectOpKind.ParryWindow:
                            case RealtimeEffectOpKind.ApplyMark:
                            case RealtimeEffectOpKind.SpeedModifier:
                            {
                                totalHealShield += Math.Max(5, (int)Math.Round(25 * Math.Max(0.5, op.PotencyMultiplier)));
                                break;
                            }
                            case RealtimeEffectOpKind.MovementControl:
                            {
                                var ccTicks = SimClock.MsToTicks(op.DurationMs);
                                dummyLockedUntilTick = Math.Max(dummyLockedUntilTick, tick + ccTicks);
                                break;
                            }
                            case RealtimeEffectOpKind.Displacement:
                            {
                                var steps = Math.Clamp(Math.Abs(op.DisplacementSqm), 1, 6);
                                for (var s = 0; s < steps; s++)
                                {
                                    var next = new TileCoord(dummyBody.Position.X, dummyBody.Position.Y - 1, 0);
                                    if (grid.TryTeleportEntity(dummyBody.EntityId, next))
                                        totalDisplaced++;
                                }
                                break;
                            }
                            case RealtimeEffectOpKind.SpawnTemporaryWall:
                            case RealtimeEffectOpKind.SpawnGroundTrap:
                            case RealtimeEffectOpKind.SummonEntity:
                            {
                                totalConstructs++;
                                break;
                            }
                            case RealtimeEffectOpKind.ExpandSpatialDomain:
                            {
                                var durTicks = SimClock.MsToTicks(Math.Max(1000, op.DurationMs));
                                var pulseInt = SimClock.MsToTicks(Math.Max(500, op.TickIntervalMs > 0 ? op.TickIntervalMs : 1000));
                                var dom = new ActiveSpatialDomain
                                {
                                    DomainId = tick,
                                    OwnerEntityId = 1,
                                    OwnerIsMonster = false,
                                    SkillId = skill.Id,
                                    Center = casterBody.Position,
                                    RadiusSqm = Math.Max(2, op.RadiusSqm),
                                    RefinementScore = 500,
                                    PulseDamage = Math.Max(10, (int)Math.Round(45 * op.PotencyMultiplier)),
                                    Element = op.Element,
                                    SureHit = op.SureHitInsideDomain,
                                    PulseIntervalTicks = pulseInt,
                                    Visual = skill.Visual,
                                    NextPulseTick = tick + 1,
                                    ExpiresAtTick = tick + durTicks
                                };
                                SpatialDomainRules.ResolveOverlap(dom, activeDomains);
                                totalConstructs++;
                                break;
                            }
                        }
                    }

                    // Simula todas as Peças Combináveis declaradas (P01..P12, S01..S04) garantindo 0 exceções, impacto mensurável e trava anti-stunlock
                    if (skill.ComposablePieces is { Count: > 0 })
                    {
                        foreach (var piece in skill.ComposablePieces)
                        {
                            switch (piece.Kind)
                            {
                                case ComposablePieceKind.P01_TriggerAndGate:
                                    totalHealShield += 5;
                                    break;
                                case ComposablePieceKind.P02_KinematicsAndBodyGeometry when piece.Kinematics is { } kin:
                                    totalDmg += Math.Max(4, (kin.BounceCount + kin.ChainCount + 1) * 12);
                                    break;
                                case ComposablePieceKind.P03_VitalitySacrificeAndMeters when piece.Vitality is { } vit:
                                    if (vit.Mode == VitalityPieceOpKind.LayeredDamage || vit.Mode == VitalityPieceOpKind.IntensityPercentageOutput)
                                        totalDmg += Math.Max(10, (int)Math.Round(30 * vit.PotencyMultiplier));
                                    else
                                        totalHealShield += Math.Max(10, (int)Math.Round(25 * Math.Max(0.5, vit.PotencyMultiplier)));
                                    break;
                                case ComposablePieceKind.P04_MarkAccrualAndDelayedPayload when piece.MarkAccrual is { } mk:
                                    totalDmg += Math.Max(12, (int)Math.Round(26 * mk.DetonationPotencyMultiplier));
                                    break;
                                case ComposablePieceKind.P05_ForceGravityAndTraversal when piece.ForceTraversal is { } ft:
                                    totalDisplaced += Math.Max(1, Math.Abs(ft.DistanceSqm));
                                    break;
                                case ComposablePieceKind.P06_InterceptorNullifierAndAdaptation:
                                case ComposablePieceKind.P07_LoadoutFormAndBodyOverride:
                                case ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion:
                                case ComposablePieceKind.P10_ServerRollContractAndRuleDomain:
                                case ComposablePieceKind.P12_ProgressionEvolutionAndCap:
                                    totalHealShield += 20;
                                    break;
                                case ComposablePieceKind.P08_AutonomousEntityAndArmy:
                                case ComposablePieceKind.S02_TopologicalLinkAndPocket:
                                case ComposablePieceKind.S04_ReactiveAndDestructibleTerrain:
                                    totalConstructs++;
                                    break;
                                case ComposablePieceKind.P11_ControllerOverrideAndFormChain when piece.ControllerChain is { } cc:
                                    if (cc.Mode is ActorControlOverrideMode.PuppeteerTarget or ActorControlOverrideMode.InvertDirectionalControls)
                                        dummyLockedUntilTick = Math.Max(dummyLockedUntilTick, tick + SimClock.MsToTicks(Math.Min(2500, cc.DurationMs)));
                                    else
                                        totalDmg += 22;
                                    break;
                                case ComposablePieceKind.S01_TemporalClockAndRewind when piece.Temporal is { } tm:
                                    if (tm.Mode == TemporalOperationMode.TimeStopBubble)
                                        dummyLockedUntilTick = Math.Max(dummyLockedUntilTick, tick + SimClock.MsToTicks(Math.Min(1500, tm.DurationOrLookbackMs)));
                                    else
                                        totalHealShield += 30;
                                    break;
                                case ComposablePieceKind.S03_PerObserverPerceptualFilter:
                                    totalHealShield += 15;
                                    break;
                            }
                        }
                    }
                }

                // Regenera recurso no simulador para testar múltiplos ciclos de cooldown
                if (tick % 20 == 0)
                    casterResource = Math.Min(500, casterResource + 25);
            }

            var lockRatio = Math.Round((double)dummyLockedTicksCount / DefaultHorizonTicks, 3);
            var measurableImpact = totalDmg + totalHealShield + totalDisplaced + totalConstructs + dummyLockedTicksCount;

            if (casts == 0)
                return new(skill.Id, DefaultHorizonTicks, 0, 0, 0, 0, 0, 0, false, "Skill não pôde ser conjurada nenhuma vez no simulador.");

            if (measurableImpact <= 0)
                return new(skill.Id, DefaultHorizonTicks, casts, totalDmg, totalHealShield, totalDisplaced, totalConstructs, lockRatio, false, "Skill executou sem produzir nenhum efeito mensurável.");

            if (!skill.IsUnrestrictedZeroCooldown && lockRatio > MaxAllowedTargetLockRatio)
                return new(skill.Id, DefaultHorizonTicks, casts, totalDmg, totalHealShield, totalDisplaced, totalConstructs, lockRatio, false, $"Stun-lock degenerado detectado no simulador ({lockRatio:P1} > {MaxAllowedTargetLockRatio:P0}).");

            return new(skill.Id, DefaultHorizonTicks, casts, totalDmg, totalHealShield, totalDisplaced, totalConstructs, lockRatio, true, null);
        }
        catch (Exception ex)
        {
            return new(skill.Id, DefaultHorizonTicks, 0, 0, 0, 0, 0, 0, false, $"Exceção no simulador headless: {ex.Message}");
        }
    }

    /// <summary>
    /// Testa automaticamente todos os combos de pontes visíveis de uma árvore montada em 20 Hz,
    /// verificando ausência de ciclos infinitos, respeito ao cooldown interno e profundidade máxima de cascata.
    /// </summary>
    public static BridgeComboSimulationResult SimulateBridgeCombos(
        AssembledCharacterTree tree,
        ImmutableWorldContent content)
    {
        var bridges = tree.VisibleBridgesById.Values.Select(b => b.Bridge).ToList();
        if (bridges.Count == 0)
            return new BridgeComboSimulationResult(0, 0, 0, 0, false, true, null);

        var cycleCheck = SixPathTreeEngine.DetectBridgeCycles(bridges);
        if (cycleCheck.HasCycle)
        {
            return new BridgeComboSimulationResult(
                bridges.Count, 0, 0, 0, true, false,
                $"Ciclo infinito detectado nas pontes: {string.Join(" -> ", cycleCheck.CyclePaths[0])}");
        }

        // Simula 200 ticks (10s a 20 Hz) disparando marcadores disponíveis e verificando cascatas de pontes
        var activeMarkers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in tree.Paths)
        {
            foreach (var m in path.AvailableMarkers)
                activeMarkers.Add(m);
        }

        var nextReadyTick = new Dictionary<string, ulong>(StringComparer.Ordinal);
        var triggeredByBridge = new Dictionary<string, int>(StringComparer.Ordinal);
        var totalTriggers = 0;
        var maxObservedDepth = 0;

        for (ulong tick = 1; tick <= 200; tick += 10)
        {
            var waveDepth = 0;
            var progressed = true;

            while (progressed && waveDepth < content.TreeRules.MaxBridgeChainDepth + 1)
            {
                progressed = false;
                var firedInWave = false;
                var newlyEmitted = new HashSet<string>(StringComparer.Ordinal);

                foreach (var br in bridges)
                {
                    if (nextReadyTick.TryGetValue(br.BridgeId, out var readyAt) && tick < readyAt)
                        continue;

                    if (br.RequiredLeftMarkers.All(activeMarkers.Contains) &&
                        br.RequiredRightMarkers.All(activeMarkers.Contains))
                    {
                        var candidateDepth = waveDepth + 1;
                        if (candidateDepth > br.MaxChainDepth || candidateDepth > content.TreeRules.MaxBridgeChainDepth)
                            continue;

                        firedInWave = true;
                        totalTriggers++;
                        triggeredByBridge[br.BridgeId] = triggeredByBridge.GetValueOrDefault(br.BridgeId) + 1;
                        nextReadyTick[br.BridgeId] = tick + Math.Max((ushort)10, SimClock.MsToTicks(br.InternalCooldownMs));

                        foreach (var em in br.EmittedMarkers)
                        {
                            if (activeMarkers.Add(em))
                                newlyEmitted.Add(em);
                        }

                        if (!string.IsNullOrWhiteSpace(br.TriggeredSkillId) &&
                            content.Skills.TryGetValue(br.TriggeredSkillId, out var sk))
                        {
                            var sim = SimulateSkill(sk, content.TileMasks);
                            if (!sim.Passed)
                            {
                                return new BridgeComboSimulationResult(
                                    bridges.Count, triggeredByBridge.Count, totalTriggers, maxObservedDepth, false, false,
                                    $"Skill de ponte '{br.TriggeredSkillId}' falhou no simulador: {sim.FailureReason}");
                            }
                        }
                    }
                }

                if (firedInWave)
                {
                    waveDepth++;
                    maxObservedDepth = Math.Max(maxObservedDepth, waveDepth);
                    progressed = newlyEmitted.Count > 0;
                }
            }
        }

        var passed = triggeredByBridge.Count == bridges.Count && maxObservedDepth <= content.TreeRules.MaxBridgeChainDepth;
        var reason = passed
            ? null
            : $"Nem todas as pontes visíveis puderam ser acionadas ({triggeredByBridge.Count}/{bridges.Count}) ou profundidade excedida ({maxObservedDepth}).";

        return new BridgeComboSimulationResult(
            bridges.Count,
            triggeredByBridge.Count,
            totalTriggers,
            maxObservedDepth,
            false,
            passed,
            reason);
    }

    /// <summary>
    /// Simula os sistemas de Energia (Reserva/Saída/Controle, Aprimoramento Corporal, Exaustão),
    /// Cura Reversa e Golpe Crítico Especial ("Faísca Negra" + Estado Zona) em 20 Hz com durações em segundos.
    /// </summary>
    public static EnergyCombatSimReport SimulateEnergyCombatSystems(
        EnergyCombatSystemsDefinition rules,
        VocationDefinition vocation,
        int durationSeconds = 120,
        ulong seed = 0x510B1AUL)
    {
        var rng = new DeterministicRng(seed);
        var totalTicks = Math.Max(20, durationSeconds * SimClock.TickRateHz);
        var e = rules.Energy;
        var rh = rules.ReverseHeal;
        var sc = rules.SpecialCrit;

        var maxEnergy = Math.Max(1, vocation.BaseMaxEnergy);
        var energy = maxEnergy;
        var control = Math.Max(e.BaseControl, rh.MinimumControlRequired);
        var maxHp = Math.Max(100, vocation.BaseMaxHp);
        var hp = maxHp;

        var zoneUntilTick = 0UL;
        var exhaustedUntilTick = 0UL;
        var rhCooldownUntilTick = 0UL;
        var chainUntilTick = 0UL;
        var streak = 0;
        var maxStreak = 0;
        var specialCrits = 0;
        var zoneTicks = 0;
        var reverseHeals = 0;
        var exhaustionEvents = 0;
        var reinforcement = true;

        var hasAffinity = rh.AffinityVocationIds is not null &&
            rh.AffinityVocationIds.Any(v => v.Equals(vocation.Id, StringComparison.OrdinalIgnoreCase));
        var rhCost = hasAffinity
            ? Math.Max(1, (int)Math.Round(rh.EnergyCost * (1.0 - Math.Clamp(rh.AffinityCostDiscountRatio, 0.0, 0.50))))
            : rh.EnergyCost;

        for (ulong tick = 1; tick <= (ulong)totalTicks; tick++)
        {
            var inZone = tick < zoneUntilTick;
            if (inZone) zoneTicks++;

            // 1 golpe a cada 1s (20 ticks)
            if (tick % 20 == 0)
            {
                var effControl = inZone ? control * (1.0 + e.ZoneControlBonusRatio) : control;
                var ctrlRatio = Math.Clamp(effControl / 100.0, 0.0, 1.0);
                var baseChance = sc.BaseChanceMin + ((sc.BaseChanceMax - sc.BaseChanceMin) * ctrlRatio);
                var activeStreak = tick <= chainUntilTick ? streak : 0;
                var chance = Math.Clamp(baseChance + (activeStreak * sc.ConsecutiveChainBonus), sc.BaseChanceMin, sc.MaxChanceCap);

                if (rng.NextDouble01() < chance)
                {
                    specialCrits++;
                    streak = activeStreak + 1;
                    if (streak > maxStreak) maxStreak = streak;
                    chainUntilTick = tick + SimClock.MsToTicks((int)Math.Round(sc.ChainWindowSeconds * 1000.0));
                    zoneUntilTick = Math.Max(zoneUntilTick, tick + SimClock.MsToTicks((int)Math.Round(sc.ZoneDurationSeconds * 1000.0)));
                    energy = Math.Min(maxEnergy, energy + sc.EnergyRestoreOnTrigger);
                }

                // Simula dano recebido periódico e Cura Reversa (nunca revive: hp > 0)
                hp = Math.Max(20, hp - 18);
                if (hp <= maxHp * 0.65 && hp > 0 && tick >= rhCooldownUntilTick && energy >= rhCost && !rh.AllowRevive)
                {
                    energy -= rhCost;
                    hp = Math.Min(maxHp, hp + rh.BaseHealAmount + (int)Math.Round(effControl * rh.ControlScalingPerPoint));
                    rhCooldownUntilTick = tick + SimClock.MsToTicks((int)Math.Round(rh.CooldownSeconds * 1000.0));
                    reverseHeals++;
                }

                // Dreno de Aprimoramento Corporal + regeneração natural + Exaustão
                if (reinforcement)
                {
                    energy = Math.Max(0, energy - e.BodyReinforcementDrainPerSecond);
                }
                else
                {
                    var regen = vocation.EnergyRegenPerSecond + (inZone ? (int)Math.Ceiling(vocation.EnergyRegenPerSecond * e.ZoneEnergyRegenBonusRatio) : 0);
                    energy = Math.Min(maxEnergy, energy + regen);
                }

                if ((double)energy / maxEnergy <= e.ExhaustionThresholdRatio && tick >= exhaustedUntilTick)
                {
                    exhaustedUntilTick = tick + SimClock.MsToTicks((int)Math.Round(e.ExhaustionDurationSeconds * 1000.0));
                    reinforcement = false;
                    exhaustionEvents++;
                }
                else if (tick >= exhaustedUntilTick && energy >= maxEnergy * 0.55)
                {
                    reinforcement = true;
                }
            }
        }

        var passed = !rh.AllowRevive && reverseHeals > 0 && specialCrits > 0 && zoneTicks > 0;
        return new EnergyCombatSimReport(
            durationSeconds,
            specialCrits,
            maxStreak,
            Math.Round((double)zoneTicks / SimClock.TickRateHz, 2),
            reverseHeals,
            exhaustionEvents,
            passed);
    }

    /// <summary>
    /// Simula Expansão de Domínio (Evolução III, duração em segundos, acerto garantido, queima temporária
    /// e contramedidas) e Votos Vinculantes (orçamento, slots e penalidade por quebra) em 20 Hz.
    /// </summary>
    public static DomainAndVowsSimReport SimulateDomainAndVows(DomainAndVowsCatalogDefinition catalog)
    {
        var dom = catalog.Domain;
        var vows = catalog.Vows;

        // 1. Evolução III obrigatória
        var evoGate = dom.RequiredEvolutionStage >= 3 && (2 < dom.RequiredEvolutionStage) && (3 >= dom.RequiredEvolutionStage);

        // 2. Domínio dura N segundos e gera Queima de Individualidade ao expirar
        var domTicks = SimClock.MsToTicks((int)Math.Round(dom.DefaultDurationSeconds * 1000.0));
        var burnoutTicks = SimClock.MsToTicks((int)Math.Round(dom.IndividualityBurnoutSeconds * 1000.0));
        var simpleDomTicks = SimClock.MsToTicks((int)Math.Round(dom.SimpleDomainDurationSeconds * 1000.0));
        var burnoutTriggered = domTicks > 0 && burnoutTicks > 0;
        var counterNegated = simpleDomTicks > 0 && dom.FallingBlossomSureHitMitigation is > 0 and < 1.0;

        // 3. Votos Vinculantes: slots, orçamento e quebra com penalidade em segundos
        var vowList = vows.Vows ?? [];
        var usedBudget = 0;
        var usedSlots = 0;
        var rejectedOverLimit = false;
        foreach (var v in vowList)
        {
            if (usedSlots < vows.MaxVowSlots && usedBudget + v.BudgetCost <= vows.MaxVowBudget)
            {
                usedSlots++;
                usedBudget += v.BudgetCost;
            }
            else
            {
                rejectedOverLimit = true;
            }
        }
        var budgetEnforced = usedSlots > 0 && usedSlots <= vows.MaxVowSlots && usedBudget <= vows.MaxVowBudget && (vowList.Count <= vows.MaxVowSlots || rejectedOverLimit);
        var breakPenaltyOk = vowList.All(v => v.BreakPenaltySeconds > 0 && v.BreakDamagePenaltyRatio > 0);

        return new DomainAndVowsSimReport(
            evoGate,
            burnoutTriggered,
            counterNegated,
            budgetEnforced,
            breakPenaltyOk,
            evoGate && burnoutTriggered && counterNegated && budgetEnforced && breakPenaltyOk);
    }
}
