using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public readonly record struct ArchonHistorySnapshot(
    ulong Tick,
    TileCoord Position,
    GridDirection Facing,
    int Hp,
    int ShieldHp,
    int PrimaryResource,
    bool WasAlive);

public sealed record ArchonDeadAllyRecord(
    ulong EntityId,
    ulong DiedAtTick,
    TileCoord Position,
    int HpBeforeDeath,
    int ResourceBeforeDeath);

public sealed class ActiveArchonHeavensJudgment
{
    public required ulong InstanceId { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required ulong StartedAtTick { get; init; }
    public required ulong ExpiresAtTick { get; init; }
    public ulong NextPulseTick { get; set; }
    public int CalamityCursor { get; set; }
}

public sealed class ActiveArchonBlackHole
{
    public required ulong HoleId { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required TileCoord Center { get; init; }
    public required int RadiusSqm { get; init; }
    public required ulong StartedAtTick { get; init; }
    public required ulong ExpiresAtTick { get; init; }
    public ulong NextPullTick { get; set; }
}

public sealed class ActiveArchonPantheonDomainState
{
    public required ulong OwnerEntityId { get; init; }
    public required TileCoord Center { get; init; }
    public required int RadiusSqm { get; init; }
    public required ulong StartedAtTick { get; init; }
    public required ulong ExpiresAtTick { get; set; }
    public ulong NextActionTick { get; set; }
    public int ActionStepIndex { get; set; }
    public int AccumulatedBuffStacks { get; set; }
    public List<string> AttackDeck { get; } = [];
    public int AttackDeckCursor { get; set; }
    public List<string> BuffDeck { get; } = [];
    public int BuffDeckCursor { get; set; }
    public List<int> SummonDeck { get; } = [];
    public int SummonDeckCursor { get; set; }
}

public sealed class ActiveArchonMyceliumNest
{
    public required TileCoord Position { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required ulong CreatedAtTick { get; init; }
    public ulong NextSpreadTick { get; set; }
    public ulong NextSpawnCheckTick { get; set; }
    public byte Stage { get; set; } = 1;
}

public sealed partial class LiveActorState
{
    // --- Toggles Absolutos do Arconte da Origem (Skills 1, 2, 3, 9, 10, 12, 16) ---
    public bool ArchonInfiniteStatsActive { get; set; }
    public bool ArchonSubmissionAuraActive { get; set; }
    public bool ArchonSixPathsActive { get; set; }
    public bool ArchonInviolableActive { get; set; }
    public bool ArchonDragonDiveActive { get; set; }
    public bool ArchonTrueInvisibilityActive { get; set; }
    public bool ArchonEternalFlameAuraActive { get; set; }

    // --- Timers e estados de habilidades do Arconte ---
    public ulong ArchonPantheonBlessingUntilTick { get; set; }
    public ulong ArchonPretaAbsorbUntilTick { get; set; }
    public ulong ArchonGudodamaNextTick { get; set; }
    public ulong ArchonDragonDiveNextTick { get; set; }
    public ulong NextAutoCombatZeroCdTick { get; set; }
    public TileCoord? ArchonLastSafePosition { get; set; }

    // --- Efeitos sofridos por alvos do Arconte ---
    public ulong ForcedKneelUntilTick { get; set; }
    public ulong ForcedKneelOwnerEntityId { get; set; }

    // Skill 5: Micélio Primordial
    public ulong MyceliumOwnerEntityId { get; set; }
    public bool IsMyceliumReproducedClone { get; set; }
    public ulong MyceliumNextRegenTick { get; set; }
    public ulong MyceliumNextSpreadTick { get; set; }
    public TileCoord MyceliumLastStepPos { get; set; }
    public int MyceliumStuckSteps { get; set; }
    public bool IsMyceliumInfected => MyceliumOwnerEntityId != 0;

    // Vínculo estrito de invocação criada dentro de um Domínio (some junto quando o Domínio acaba!)
    public ulong BoundDomainOwnerEntityId { get; set; }
    public string? BoundDomainSkillId { get; set; }

    // Skill 4 & 8: Criaturas Colossais da Criação e Clones da Legião
    public bool IsArchonCreationCreature { get; set; }
    public ArchonCreatureAbilityKind ArchonCreatureAbility { get; set; }
    public int ArchonCreatureAbilityRadius { get; set; } = 4;
    public DamageElement ArchonCreatureElement { get; set; } = DamageElement.Astral;
    public string? ArchonEmblemLabel { get; set; }
    public string? ArchonAccentHex { get; set; }
    public ulong ArchonCreatureNextAbilityTick { get; set; }
    public bool IsArchonImmortalSummon { get; set; }
    public bool IsArchonReflectionClone { get; set; }
    public string? ArchonCloneIndividualityId { get; set; }
    public ulong SummonCreatedAtTick { get; set; }

    // Skill 13: Vontade Soberana
    public ulong SovereignWillControllerEntityId { get; set; }
    public ulong SovereignWillAssignedTargetId { get; set; }
    public bool IsUnderSovereignWill => SovereignWillControllerEntityId != 0 && SovereignWillAssignedTargetId != 0;

    // Skill 14: Sentença Absoluta (60s incuráveis + propagação exponencial 1->2->4->8)
    public ulong AbsoluteSentenceOwnerEntityId { get; set; }
    public ulong AbsoluteSentenceUntilTick { get; set; }
    public ulong AbsoluteSentenceNextDotTick { get; set; }
    public bool HasAbsoluteSentence(ulong tick) => AbsoluteSentenceOwnerEntityId != 0 && tick < AbsoluteSentenceUntilTick;

    // Skill 16: Chama Eterna (nunca se apaga, +15%/s exponencial sem teto)
    public ulong EternalFlameOwnerEntityId { get; set; }
    public ulong EternalFlameStartedTick { get; set; }
    public ulong EternalFlameNextTick { get; set; }
    public double EternalFlameCurrentDps { get; set; }
    public bool HasEternalFlame => EternalFlameOwnerEntityId != 0;

    // Skill 18: Tempo Zero (dano acumulado durante parada de tempo)
    public int TimeStopAccumulatedDamage { get; set; }
    public ulong TimeStopAccumulatedAttackerId { get; set; }

    // Skill 19: Histórico de 10 segundos (200 ticks) para Reversão Seletiva
    public Queue<ArchonHistorySnapshot> ArchonRewindHistory { get; } = new(208);

    // Skill 11 / 19 / 20: Visual rápido no cliente
    public string? ArchonRouletteSkillName { get; set; }
    public string? ArchonRouletteClassName { get; set; }
    public ulong ArchonRouletteFxUntilTick { get; set; }
    public ulong ArchonBigBangFxUntilTick { get; set; }
    public ulong ArchonRewindFxUntilTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    private readonly List<ActiveArchonHeavensJudgment> _archonHeavensJudgments = [];
    private readonly List<ActiveArchonBlackHole> _archonBlackHoles = [];
    private readonly Dictionary<ulong, ActiveArchonPantheonDomainState> _archonPantheonDomains = [];
    private readonly Dictionary<TileCoord, ActiveArchonMyceliumNest> _archonMyceliumNests = [];
    private readonly Dictionary<ulong, double> _archonMyceliumBiomass = [];
    private readonly List<ArchonDeadAllyRecord> _archonRecentDeadAllies = [];
    private readonly List<ArchonCalamityPulseWireEntry> _archonTransientPulses = [];
    private sealed class BigBangBatchContext
    {
        public required ulong CasterEntityId { get; init; }
        public long TotalXp { get; set; }
        public int TotalGold { get; set; }
        public int TotalItemsLooted { get; set; }
        public int TotalItemsOverflowCorpse { get; set; }
        public int KilledCount { get; set; }
    }

    private bool _archonSystemEverActivated;
    private int _archonInfectedCount;
    private int _archonSovereignControlledCount;
    private bool _bypassResurrectionOnDeath;
    private BigBangBatchContext? _activeBigBangBatch;

    // Skill 18 — Tempo Zero global (nenhum inimigo ou boss é imune!)
    public ulong WorldArchonTimeStopOwnerEntityId { get; private set; }
    public ulong WorldArchonTimeStopUntilTick { get; private set; }
    public bool IsWorldArchonTimeStopActive => WorldArchonTimeStopOwnerEntityId != 0 && CurrentTick < WorldArchonTimeStopUntilTick;

    public IReadOnlyList<ActiveArchonBlackHole> ActiveArchonBlackHoles => _archonBlackHoles;
    public IReadOnlyDictionary<TileCoord, ActiveArchonMyceliumNest> ActiveArchonMyceliumNests => _archonMyceliumNests;
    public IReadOnlyList<ActiveArchonHeavensJudgment> ActiveArchonHeavensJudgments => _archonHeavensJudgments;

    // Caps máximos reais do jogo quando Skill 1 ("Fonte Inesgotável") está ativa
    private const int ArchonCapAttackPower = 9_999_999;
    private const int ArchonCapMaxHp = 9_999_999;
    private const int ArchonCapMaxResource = 9_999_999;
    private const int ArchonCapDefense = 999_999;
    private const int ArchonCapMightAgi = 99_999;
    private const int ArchonCapRegenPerSec = 999_999;

    public bool HasArchonIdentity(LiveActorState actor)
    {
        if (actor.AssembledTree is { } tree)
        {
            for (var i = 0; i < tree.Paths.Count; i++)
            {
                if (string.Equals(tree.Paths[i].IndividualityId, "ind_arconte_origem", StringComparison.Ordinal))
                    return true;
            }
        }
        foreach (var sid in actor.UnlockedTreeSkillIds)
        {
            if (sid.StartsWith("arconte_", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public bool IsActorFrozenByArchonTimeStop(LiveActorState actor)
    {
        if (!IsWorldArchonTimeStopActive)
            return false;
        if (actor.EntityId == WorldArchonTimeStopOwnerEntityId)
            return false;
        if (actor.IsSummon && actor.OwnerEntityId == WorldArchonTimeStopOwnerEntityId)
            return false;
        if (actor.MyceliumOwnerEntityId == WorldArchonTimeStopOwnerEntityId)
            return false;
        if (actor.ArchonInviolableActive)
            return false;
        return true;
    }

    public bool IsActorKneelingBySubmission(LiveActorState actor)
    {
        if (actor.ArchonInviolableActive)
            return false;
        return CurrentTick < actor.ForcedKneelUntilTick;
    }

    public bool IsActorControlledOrDisabledByArchon(LiveActorState actor)
    {
        if (actor.ArchonInviolableActive)
            return false;
        return IsActorKneelingBySubmission(actor) || actor.HasAbsoluteSentence(CurrentTick);
    }

    public bool IsActorImmuneToArchonBypass(LiveActorState target) => target.ArchonInviolableActive;

    public bool CanArchonSkillIgnoreRestrictions(SpatialSkillDefinition skill) =>
        skill.IsUnrestrictedZeroCooldown || skill.Id.StartsWith("arconte_", StringComparison.Ordinal);

    /// <summary>
    /// Verifica prioridade absoluta da Skill 9 ("Existência Inviolável") ANTES de qualquer dano ou execução no jogo.
    /// Executa a Retaliação x7 ignorando defesa, escudos, esquiva e imunidades, atingindo invocação E dono!
    /// </summary>
    private bool TryHandleArchonInviolableDefense(
        LiveActorState attacker,
        LiveActorState target,
        int rawDamage,
        DamageElement element,
        bool isRetaliationPass,
        List<OutboundEnvelope> outbox)
    {
        // Invocações das Portões da Criação são imortais durante os 60s
        if (target.IsArchonImmortalSummon && target.IsSummon)
            return true;

        // Absorção Caminho Preta (Skill 3)
        if (CurrentTick < target.ArchonPretaAbsorbUntilTick && attacker.EntityId != target.EntityId)
        {
            target.PrimaryResource = target.MaxPrimaryResource;
            target.Hp = Math.Min(target.MaxHp, target.Hp + Math.Max(10, rawDamage));
            var absorbPos = _grid.GetEntity(target.EntityId)?.Position ?? target.HomeSpawn;
            BroadcastToAoiPlayers(absorbPos, new CombatHitEventPacket(attacker.EntityId, target.EntityId, absorbPos, 0, false, false, (byte)DamageElement.Astral, target.Hp, target.MaxHp), outbox);
            return true;
        }

        // Skill 9 — EXISTÊNCIA INVIOLÁVEL (Prioridade Máxima Absoluta!)
        if (!target.ArchonInviolableActive)
            return false;

        var tPos = _grid.GetEntity(target.EntityId)?.Position ?? target.HomeSpawn;
        BroadcastToAoiPlayers(
            tPos,
            new CombatHitEventPacket(attacker.EntityId, target.EntityId, tPos, 0, IsHeal: false, IsCritical: false, (byte)DamageElement.Radiant, target.Hp, target.MaxHp),
            outbox);

        if (IsHumanPlayer(target))
            outbox.Add(new OutboundEnvelope(target.EntityId, new SystemLogMessagePacket(0, "Existencia Inviolavel: IMUNE!")));

        // Retaliação x7: devolve 7x o dano total que receberia ao atacante (e ao dono se for invocação),
        // ignorando defesas, escudos, esquiva, imunidades e sem poder ser refletido de volta!
        if (!isRetaliationPass && rawDamage > 0 && attacker.EntityId != target.EntityId && attacker.Hp > 0 && !attacker.IsNpc)
        {
            var retalDmg = (int)Math.Min(int.MaxValue / 2L, (long)rawDamage * 7L);
            ApplyArchonAbsoluteRetaliationDamage(target, attacker, retalDmg, tPos, outbox);

            if (attacker.IsSummon && attacker.OwnerEntityId != 0 &&
                attacker.OwnerEntityId != target.EntityId &&
                _actors.TryGetValue(attacker.OwnerEntityId, out var summOwner) &&
                summOwner.Hp > 0 && !summOwner.IsNpc)
            {
                ApplyArchonAbsoluteRetaliationDamage(target, summOwner, retalDmg, tPos, outbox);
            }
        }

        return true;
    }

    private void ApplyArchonAbsoluteRetaliationDamage(
        LiveActorState archon,
        LiveActorState victim,
        int damage,
        TileCoord originPos,
        List<OutboundEnvelope> outbox)
    {
        // Única coisa acima ou igual à Retaliação x7 é outra Existência Inviolável (Skill 9)
        if (victim.ArchonInviolableActive || victim.IsNpc || victim.Hp <= 0)
            return;

        var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
        _archonTransientPulses.Add(new ArchonCalamityPulseWireEntry(11, originPos, vPos, 0.5f, "#FACC15"));

        if (IsActorFrozenByArchonTimeStop(victim))
        {
            AccumulateTimeStopDamage(archon, victim, damage);
            return;
        }

        victim.Hp = Math.Max(0, victim.Hp - damage);
        if (victim.IsTrainingDummy && victim.Hp < 250_000)
            victim.Hp = victim.MaxHp;

        BroadcastToAoiPlayers(
            vPos,
            new CombatHitEventPacket(archon.EntityId, victim.EntityId, vPos, damage, IsHeal: false, IsCritical: true, (byte)DamageElement.Radiant, victim.Hp, victim.MaxHp),
            outbox);
        if (IsHumanPlayer(victim))
        {
            outbox.Add(new OutboundEnvelope(victim.EntityId, new VitalsAndCooldownDeltaPacket(victim.EntityId, victim.Hp, victim.MaxHp, victim.PrimaryResource, victim.MaxPrimaryResource, null, 0, null, 0)));
            outbox.Add(new OutboundEnvelope(victim.EntityId, new SystemLogMessagePacket(1, $"Retaliacao x7 do Arconte: -{damage}!")));
        }

        if (victim.Hp <= 0)
            ForceKillByArchon(archon, victim, outbox, ignoreResurrection: true);
    }

    private void AccumulateTimeStopDamage(LiveActorState attacker, LiveActorState target, int damage)
    {
        if (damage <= 0 || target.ArchonInviolableActive || target.IsNpc)
            return;
        target.TimeStopAccumulatedDamage = (int)Math.Min(int.MaxValue / 2L, (long)target.TimeStopAccumulatedDamage + damage);
        target.TimeStopAccumulatedAttackerId = attacker.EntityId;
    }

    /// <summary>
    /// Mata instantaneamente qualquer alvo (incluindo chefes, imortais e imunes), respeitando exclusivamente Skill 9.
    /// </summary>
    private void ForceKillByArchon(LiveActorState killer, LiveActorState victim, List<OutboundEnvelope> outbox, bool ignoreResurrection)
    {
        if (victim.ArchonInviolableActive || victim.IsNpc || victim.IsTrainingDummy)
            return;
        if (victim.Hp <= 0 && !_actors.ContainsKey(victim.EntityId))
            return;

        if (ignoreResurrection)
        {
            victim.BankedHealPool = 0;
            victim.BankedHealReleaseActive = false;
            victim.ShieldHp = 0;
            victim.EnergyArmorHp = 0;
        }

        var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
        var dealt = Math.Max(1, victim.Hp);
        victim.Hp = 0;
        if (_activeBigBangBatch is null)
        {
            BroadcastToAoiPlayers(
                vPos,
                new CombatHitEventPacket(killer.EntityId, victim.EntityId, vPos, dealt, IsHeal: false, IsCritical: true, (byte)DamageElement.Radiant, 0, victim.MaxHp),
                outbox);
        }
        else if (_grid.GetEntity(killer.EntityId) is { } kb && vPos.IsSameFloor(kb.Position) && vPos.ChebyshevDistance2D(kb.Position) <= 14)
        {
            BroadcastToAoiPlayers(
                vPos,
                new CombatHitEventPacket(killer.EntityId, victim.EntityId, vPos, dealt, IsHeal: false, IsCritical: true, (byte)DamageElement.Radiant, 0, victim.MaxHp),
                outbox);
        }
        if (ignoreResurrection)
        {
            _bypassResurrectionOnDeath = true;
            try
            {
                HandleActorDeath(killer, victim, outbox);
            }
            finally
            {
                _bypassResurrectionOnDeath = false;
            }
        }
        else
        {
            HandleActorDeath(killer, victim, outbox);
        }
    }

    /// <summary>
    /// Executa qualquer uma das 20 skills do Arconte da Origem (sempre 0 custo, 0 CD, 0 canalização).
    /// </summary>
    private bool TryExecuteArchonSkillStep(
        LiveActorState actor,
        SpatialEntityBody body,
        SpatialSkillDefinition skill,
        UseSkillIntentPacket cast,
        LiveActorState? primaryTarget,
        ChoreographyStepSpec step,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        _archonSystemEverActivated = true;
        switch (step.Kind)
        {
            case ChoreographyStepKind.ArchonInfiniteSourceToggle:
                ToggleArchonSkill1InfiniteSource(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonSubmissionDecreeToggle:
                ToggleArchonSkill2SubmissionDecree(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonSixPathsHeritageToggle:
                ToggleArchonSkill3SixPaths(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonGatesOfCreation:
                ExecuteArchonSkill4GatesOfCreation(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonPrimordialMycelium:
                ExecuteArchonSkill5PrimordialMycelium(actor, body, primaryTarget, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonDomainAbsolutePantheon:
                ExecuteArchonSkill6DomainPantheon(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonHeavensJudgment:
                ExecuteArchonSkill7HeavensJudgment(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonLegionOfReflections:
                ExecuteArchonSkill8LegionOfReflections(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonInviolableExistenceToggle:
                ToggleArchonSkill9Inviolable(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonCelestialDragonDiveToggle:
                ToggleArchonSkill10DragonDive(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonRouletteOfDestiny:
                ExecuteArchonSkill11RouletteOfDestiny(actor, body, primaryTarget, cast, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonVeilOfNonexistenceToggle:
                ToggleArchonSkill12VeilOfNonexistence(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonSovereignWill:
                ExecuteArchonSkill13SovereignWill(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonAbsoluteSentence:
                ExecuteArchonSkill14AbsoluteSentence(actor, body, primaryTarget, outbox);
                return true;
            case ChoreographyStepKind.ArchonEventHorizon:
                ExecuteArchonSkill15EventHorizon(actor, body, cast, primaryTarget, outbox);
                return true;
            case ChoreographyStepKind.ArchonEternalFlameToggle:
                ToggleArchonSkill16EternalFlame(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonAllPantheonsBlessing:
                ExecuteArchonSkill17PantheonBlessing(actor, body, content, outbox);
                return true;
            case ChoreographyStepKind.ArchonTimeZero:
                ExecuteArchonSkill18TimeZero(actor, body, outbox);
                return true;
            case ChoreographyStepKind.ArchonTimeReversal:
                ExecuteArchonSkill19TimeReversal(actor, body, rewindSelfPosition: false, outbox);
                return true;
            case ChoreographyStepKind.ArchonFinalJudgmentBigBang:
                ExecuteArchonSkill20BigBang(actor, body, outbox);
                return true;
            default:
                return false;
        }
    }

    // =========================================================================
    // SKILL 1 — FONTE INESGOTÁVEL (Passiva Toggle)
    // =========================================================================
    private void ToggleArchonSkill1InfiniteSource(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        actor.ArchonInfiniteStatsActive = !actor.ArchonInfiniteStatsActive;
        ApplyAggregatedVocationAndTreeStats(actor, content);
        if (actor.ArchonInfiniteStatsActive)
        {
            actor.Hp = actor.MaxHp;
            actor.PrimaryResource = actor.MaxPrimaryResource;
            BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
                "arconte_fonte_inesgotavel", "vfx_archon_infinite_source", null,
                VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 4.5f, 24), outbox);
            BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 0, ScreenFlashMode.ArchonWhiteWave, 420, 3, 240), outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Fonte Inesgotavel LIGADA: todos os 24 atributos travados no infinito (∞)!")));
        }
        else if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Fonte Inesgotavel DESLIGADA.")));
        }

        if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, BuildAttributesSyncPacket(actor)));
            outbox.Add(new OutboundEnvelope(actor.EntityId, new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
        }
    }

    // =========================================================================
    // SKILL 2 — DECRETO DE SUBMISSÃO (Passiva Toggle)
    // =========================================================================
    private void ToggleArchonSkill2SubmissionDecree(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonSubmissionAuraActive = !actor.ArchonSubmissionAuraActive;
        if (actor.ArchonSubmissionAuraActive)
        {
            ApplySubmissionDecreePulse(actor, body, outbox, announceBoom: true);
            BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 0, ScreenFlashMode.ArchonGravityVignette, 500, 4, 300), outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Decreto de Submissao LIGADO: todos os hostis na tela se ajoelham!")));
        }
        else
        {
            // Desativar solta todos imediatamente!
            foreach (var other in _actors.Values)
            {
                if (other.ForcedKneelOwnerEntityId == actor.EntityId)
                {
                    other.ForcedKneelUntilTick = 0;
                    other.ForcedKneelOwnerEntityId = 0;
                }
            }
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Decreto de Submissao DESLIGADO: todos os alvos foram soltos.")));
        }
    }

    private void ApplySubmissionDecreePulse(LiveActorState archon, SpatialEntityBody body, List<OutboundEnvelope> outbox, bool announceBoom)
    {
        const int screenRadius = 12;
        foreach (var candId in _aoi.QueryViewport(body.Position, screenRadius + 1, screenRadius + 1))
        {
            if (!_actors.TryGetValue(candId, out var target) || !IsHostileToArchon(archon, target))
                continue;
            if (target.ArchonInviolableActive)
                continue;
            var tBody = _grid.GetEntity(target.EntityId);
            if (tBody is null || !tBody.Position.IsSameFloor(body.Position) || tBody.Position.ChebyshevDistance2D(body.Position) > screenRadius)
                continue;

            var newlyKneeled = CurrentTick >= target.ForcedKneelUntilTick;
            target.ForcedKneelUntilTick = CurrentTick + 6;
            target.ForcedKneelOwnerEntityId = archon.EntityId;
            target.ActiveChannel = null; // interrompe qualquer canalização inimiga
            if (newlyKneeled || announceBoom)
            {
                BroadcastToAoiPlayers(tBody.Position, new SkillCinematicVfxPacket(
                    "arconte_decreto_submissao", "vfx_archon_submission_decree", null,
                    VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tBody.Position, tBody.Position, target.EntityId, 2.2f, 12), outbox);
            }
        }

        // Projéteis inimigos que entram na aura perdem toda a força e caem no chão!
        for (var i = _animeMovingOrbs.Count - 1; i >= 0; i--)
        {
            var orb = _animeMovingOrbs[i];
            if (orb.CasterEntityId != archon.EntityId &&
                orb.CurrentTile.IsSameFloor(body.Position) &&
                orb.CurrentTile.ChebyshevDistance2D(body.Position) <= screenRadius)
            {
                _animeMovingOrbs.RemoveAt(i);
            }
        }
        for (var i = _poraoProjectiles.Count - 1; i >= 0; i--)
        {
            var pr = _poraoProjectiles[i];
            if (pr.OwnerEntityId != archon.EntityId &&
                pr.Z == body.Position.Z &&
                MathF.Abs(pr.X - body.Position.X) <= screenRadius &&
                MathF.Abs(pr.Y - body.Position.Y) <= screenRadius)
            {
                _poraoProjectiles.RemoveAt(i);
            }
        }
    }

    // =========================================================================
    // SKILL 3 — HERANÇA DOS SEIS CAMINHOS (Passiva Toggle + 9 Sub-Skills)
    // =========================================================================
    private void ToggleArchonSkill3SixPaths(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        actor.ArchonSixPathsActive = !actor.ArchonSixPathsActive;
        if (actor.ArchonSixPathsActive)
        {
            actor.ArchonGudodamaNextTick = CurrentTick + 8;
            // Limpa ilusões/confusão/cegueira/controle mental imediatamente
            actor.SensoryIllusionUntilTick = 0;
            actor.SensoryDeprivationUntilTick = 0;
            actor.InvertControlsUntilTick = 0;
            actor.PuppeteerUntilTick = 0;
            BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
                "arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null,
                VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 3.8f, 22), outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Heranca dos Seis Caminhos LIGADA: Sol (Yang) + Lua (Yin) ativos! Use a barra Seis Caminhos (Alt+1..9).")));
        }
        else if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Heranca dos Seis Caminhos DESLIGADA.")));
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
    }

    private void HandleArchonSubSkillIntent(LiveActorState actor, ArchonSubSkillIntentPacket intent, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        if (body is null)
            return;

        // Reversão com Shift (Skill 19 voltando também a posição do próprio Arconte)
        if (intent.SubAction == ArchonSubActionKind.TimeReversalWithSelfPosition)
        {
            if (!EnforceTreeSkillUnlock || actor.UnlockedTreeSkillIds.Contains("arconte_reversao"))
                ExecuteArchonSkill19TimeReversal(actor, body, rewindSelfPosition: true, outbox);
            return;
        }

        // Sub-skills da Skill 3 ("Herança dos Seis Caminhos") exigem o Toggle ligado
        if (!actor.ArchonSixPathsActive)
        {
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Ative 'Heranca dos Seis Caminhos' primeiro para usar tecnicas do Sol/Lua.")));
            return;
        }

        var targetId = intent.TargetEntityId != 0 ? intent.TargetEntityId : actor.LockedTargetEntityId;
        var primary = targetId != 0 ? _actors.GetValueOrDefault(targetId) : null;
        if (primary is null || primary.Hp <= 0)
            primary = FindNearestHostile(actor, body.Position, 14);

        switch (intent.SubAction)
        {
            case ArchonSubActionKind.SixPathsYangHealTouch:
            {
                // Poder Yang (Sol): cura 100% HP, remove todos debuffs, salva de morte crítica e revive aliado morto!
                var healTarget = (primary is not null && !IsHostileToArchon(actor, primary)) ? primary : actor;
                // Também revive qualquer aliado morto recente próximo!
                for (var r = _archonRecentDeadAllies.Count - 1; r >= 0; r--)
                {
                    var dead = _archonRecentDeadAllies[r];
                    if (_actors.TryGetValue(dead.EntityId, out var deadActor) && deadActor.Hp <= 0)
                    {
                        deadActor.Hp = deadActor.MaxHp;
                        deadActor.PrimaryResource = deadActor.MaxPrimaryResource;
                        _grid.TryTeleportEntity(deadActor.EntityId, dead.Position);
                        _archonRecentDeadAllies.RemoveAt(r);
                    }
                }
                healTarget.Hp = healTarget.MaxHp;
                healTarget.PrimaryResource = healTarget.MaxPrimaryResource;
                CleanseAllDebuffsOnActor(healTarget);
                var hPos = _grid.GetEntity(healTarget.EntityId)?.Position ?? body.Position;
                BroadcastToAoiPlayers(hPos, new CombatHitEventPacket(actor.EntityId, healTarget.EntityId, hPos, healTarget.MaxHp, IsHeal: true, IsCritical: true, (byte)DamageElement.Radiant, healTarget.Hp, healTarget.MaxHp), outbox);
                BroadcastToAoiPlayers(hPos, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, hPos, hPos, healTarget.EntityId, 3.0f, 16), outbox);
                if (IsHumanPlayer(healTarget))
                    outbox.Add(new OutboundEnvelope(healTarget.EntityId, new VitalsAndCooldownDeltaPacket(healTarget.EntityId, healTarget.Hp, healTarget.MaxHp, healTarget.PrimaryResource, healTarget.MaxPrimaryResource, null, 0, null, 0)));
                break;
            }

            case ArchonSubActionKind.SixPathsAmenotejikaraSwap:
            {
                // Amenotejikara: troca instantânea e inesquivável sem rastro entre dois alvos ou Arconte <-> alvo/tile
                var actorA = intent.SecondaryTargetEntityId != 0 && _actors.TryGetValue(intent.SecondaryTargetEntityId, out var sec) ? sec : actor;
                var bodyA = _grid.GetEntity(actorA.EntityId);
                if (bodyA is null) break;

                if (primary is not null && primary.EntityId != actorA.EntityId && _grid.GetEntity(primary.EntityId) is { } bodyB && bodyA.Position.IsSameFloor(bodyB.Position))
                {
                    var posA = bodyA.Position;
                    var posB = bodyB.Position;
                    if (_grid.TryAtomicSwapEntities(actorA.EntityId, primary.EntityId))
                    {
                        BroadcastToAoiPlayers(posA, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, posA, posA, 0, 2.2f, 8), outbox);
                        BroadcastToAoiPlayers(posB, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, posB, posB, 0, 2.2f, 8), outbox);
                        BroadcastEntityTeleportSync(actorA, posA, posB, outbox);
                        BroadcastEntityTeleportSync(primary, posB, posA, outbox);
                    }
                }
                else if (intent.TargetTile is { } dstTile && dstTile.IsSameFloor(bodyA.Position) && _grid.IsWalkableTerrain(dstTile))
                {
                    var oldPos = bodyA.Position;
                    if (_grid.TryTeleportEntity(actorA.EntityId, dstTile))
                    {
                        BroadcastToAoiPlayers(oldPos, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, oldPos, oldPos, 0, 2.0f, 8), outbox);
                        BroadcastEntityTeleportSync(actorA, oldPos, dstTile, outbox);
                    }
                }
                break;
            }

            case ArchonSubActionKind.SixPathsRinneganGenjutsu:
            {
                if (primary is null || primary.ArchonInviolableActive) break;
                primary.MovementLockedUntilTick = Math.Max(primary.MovementLockedUntilTick, CurrentTick + 120); // 6s paralisa inclusive chefes!
                primary.SensoryIllusionUntilTick = Math.Max(primary.SensoryIllusionUntilTick, CurrentTick + 120);
                var pPos = _grid.GetEntity(primary.EntityId)?.Position ?? body.Position;
                BroadcastToAoiPlayers(pPos, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_sovereign_will", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, pPos, pPos, primary.EntityId, 2.8f, 18), outbox);
                break;
            }

            case ArchonSubActionKind.SixPathsDevaShinraTensei:
            {
                // Caminho Deva: Shinra Tensei — repele tudo ao redor em raio 7 + dano ignorando escudos + destrói Magic Walls
                var dmg = ComputeArchonDivineDamage(actor, 4.2);
                foreach (var v in CollectHostilesInRadius(actor, body.Position, 7))
                {
                    if (v.ArchonInviolableActive) continue;
                    ApplyArchonDamageRespectingTimeStop(actor, v, dmg, DamageElement.Astral, outbox, bypassImmunities: true);
                    PushActorAwayFrom(v, body.Position, 5, outbox);
                }
                for (var dx = -7; dx <= 7; dx++)
                {
                    for (var dy = -7; dy <= 7; dy++)
                    {
                        var tc = new TileCoord(body.Position.X + dx, body.Position.Y + dy, body.Position.Z);
                        DestroyTemporaryWallAtTile(tc, outbox);
                    }
                }
                BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_submission_decree", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 5.5f, 16), outbox);
                BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 30, ScreenFlashMode.GoldenImpactFlash, 240, 8, 260), outbox);
                break;
            }

            case ArchonSubActionKind.SixPathsDevaBanshoTenin:
            {
                // Caminho Deva: Bansho Ten'in — puxa o alvo até o Arconte
                if (primary is null || primary.ArchonInviolableActive) break;
                var pBody = _grid.GetEntity(primary.EntityId);
                if (pBody is null) break;
                var pullTile = FindNearestFreeTileAround(body.Position, 1);
                var oldPullPos = pBody.Position;
                if (pullTile.HasValue && _grid.TryTeleportEntity(primary.EntityId, pullTile.Value))
                    BroadcastEntityTeleportSync(primary, oldPullPos, pullTile.Value, outbox);
                ApplyArchonDamageRespectingTimeStop(actor, primary, ComputeArchonDivineDamage(actor, 3.0), DamageElement.Astral, outbox, bypassImmunities: true);
                break;
            }

            case ArchonSubActionKind.SixPathsPretaAbsorb:
            {
                // Caminho Preta: absorve qualquer energia/skill por 6s e drena escudos/mana de inimigos próximos
                actor.ArchonPretaAbsorbUntilTick = CurrentTick + 120;
                actor.PrimaryResource = actor.MaxPrimaryResource;
                actor.Hp = actor.MaxHp;
                foreach (var v in CollectHostilesInRadius(actor, body.Position, 6))
                {
                    if (v.ArchonInviolableActive) continue;
                    v.ShieldHp = 0;
                    v.EnergyArmorHp = 0;
                    v.PrimaryResource = 0;
                }
                BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 3.5f, 16), outbox);
                break;
            }

            case ArchonSubActionKind.SixPathsFourPathsPulse:
            {
                // Naraka (cura aliados), Humano (arranca alma), Animal (invoca fera), Asura (barragem mecânica AoE)
                var dmg = ComputeArchonDivineDamage(actor, 4.0);
                foreach (var v in CollectHostilesInRadius(actor, body.Position, 8))
                {
                    if (v.ArchonInviolableActive) continue;
                    ApplyArchonDamageRespectingTimeStop(actor, v, dmg, DamageElement.Umbral, outbox, bypassImmunities: true);
                }
                foreach (var ally in _actors.Values)
                {
                    if (IsHumanPlayer(ally) && ally.Hp > 0 && !IsHostileToArchon(actor, ally) &&
                        _grid.GetEntity(ally.EntityId) is { } ab && ab.Position.IsSameFloor(body.Position) && ab.Position.ChebyshevDistance2D(body.Position) <= 10)
                    {
                        ally.Hp = ally.MaxHp;
                        CleanseAllDebuffsOnActor(ally);
                    }
                }
                SpawnArchonAnimalPathSummon(actor, body.Position, outbox);
                break;
            }

            case ArchonSubActionKind.SixPathsSusanooIndraArrow:
            {
                // Susanoo Perfeito + Flecha de Indra: ataque máximo da Parte B
                var targetPos = primary is not null && _grid.GetEntity(primary.EntityId) is { } pb ? pb.Position : OffsetInFacing(body.Position, body.Facing, 6);
                var dmg = ComputeArchonDivineDamage(actor, 9.0);
                foreach (var v in CollectHostilesInRadius(actor, targetPos, 5))
                {
                    if (v.ArchonInviolableActive) continue;
                    ApplyArchonDamageRespectingTimeStop(actor, v, dmg, DamageElement.Voltaic, outbox, bypassImmunities: true);
                }
                BroadcastToAoiPlayers(targetPos, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_six_paths", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, body.Position, targetPos, actor.EntityId, 5.2f, 20), outbox);
                BroadcastToAoiPlayers(targetPos, new CinematicImpactEventPacket(targetPos, 45, ScreenFlashMode.ElectricWhiteFlash, 300, 10, 320), outbox);
                break;
            }

            case ArchonSubActionKind.SixPathsChibakuTensei:
            {
                // Sinergia Sol + Lua: Chibaku Tensei dos Seis Caminhos — sela em mini-lua rochosa e derrota instantaneamente (inclusive chefes)!
                if (primary is null || primary.ArchonInviolableActive) break;
                var sealPos = _grid.GetEntity(primary.EntityId)?.Position ?? body.Position;
                BroadcastToAoiPlayers(sealPos, new SkillCinematicVfxPacket("arconte_heranca_seis_caminhos", "vfx_archon_chibaku_tensei", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.DualCoreAndGlow, sealPos, sealPos, primary.EntityId, 5.5f, 34), outbox);
                BroadcastToAoiPlayers(sealPos, new CinematicImpactEventPacket(sealPos, 60, ScreenFlashMode.CosmicVoidVignette, 520, 12, 420), outbox);
                if (IsActorFrozenByArchonTimeStop(primary))
                    AccumulateTimeStopDamage(actor, primary, Math.Max(999_999, primary.MaxHp * 5));
                else
                    ForceKillByArchon(actor, primary, outbox, ignoreResurrection: true);
                break;
            }
        }
    }

    private void SpawnArchonAnimalPathSummon(LiveActorState owner, TileCoord nearPos, List<OutboundEnvelope> outbox)
    {
        var spawnTile = FindNearestFreeTileAround(nearPos, 3) ?? nearPos;
        var animalEid = AllocateEntityId();
        var summon = new LiveActorState
        {
            EntityId = animalEid,
            CharacterId = $"archon_animal_{animalEid}",
            Name = "Besta dos Seis Caminhos",
            Level = Math.Max(100, owner.Level),
            MaxHp = Math.Max(500_000, owner.MaxHp),
            Hp = Math.Max(500_000, owner.MaxHp),
            BaseAttackPower = Math.Max(25_000, owner.BaseAttackPower),
            BaseDefense = Math.Max(10_000, owner.BaseDefense),
            OutfitId = 9001,
            IsSummon = true,
            OwnerEntityId = owner.EntityId,
            HomeSpawn = spawnTile,
            SummonExpiresAtTick = CurrentTick + 400, // 20s
            SummonCreatedAtTick = CurrentTick,
            IsArchonImmortalSummon = true,
            ArchonEmblemLabel = "Caminho Animal",
            ArchonAccentHex = "#A855F7"
        };
        var sBody = new SpatialEntityBody { EntityId = summon.EntityId, Position = spawnTile, Facing = GridDirection.South, BaseOrthogonalStepTicks = 3, OwnerEntityId = owner.EntityId };
        if (_grid.TrySpawnEntity(sBody))
        {
            _actors[summon.EntityId] = summon;
            RegisterActorInFastIndexesLocked(summon, spawnTile.Z);
            _aoi.Upsert(summon.EntityId, spawnTile);
            if (CurrentTick < owner.ArchonPantheonBlessingUntilTick)
                summon.ArchonPantheonBlessingUntilTick = owner.ArchonPantheonBlessingUntilTick;
            BroadcastSpawnToNearbyPlayers(summon, spawnTile, outbox);
        }
    }

    private bool IsArchonSkillAlreadyActiveForAutoCombat(LiveActorState actor, string skillId) => skillId switch
    {
        "arconte_fonte_inesgotavel" => actor.ArchonInfiniteStatsActive,
        "arconte_decreto_submissao" => actor.ArchonSubmissionAuraActive,
        "arconte_heranca_seis_caminhos" => actor.ArchonSixPathsActive,
        "arconte_existencia_inviolavel" => actor.ArchonInviolableActive,
        "arconte_chuva_dragoes" => actor.ArchonDragonDiveActive,
        "arconte_veu_inexistente" => actor.ArchonTrueInvisibilityActive,
        "arconte_chama_eterna" => actor.ArchonEternalFlameAuraActive,
        // Skills com regra de cancelamento no 2º uso: auto-combat nunca deve cancelar!
        "arconte_micelio_primordial" => _actors.Values.Any(a => a.MyceliumOwnerEntityId == actor.EntityId && a.Hp > 0) ||
                                        _archonMyceliumNests.Values.Any(n => n.OwnerEntityId == actor.EntityId),
        "arconte_sentenca_absoluta" => _actors.Values.Any(a => a.AbsoluteSentenceOwnerEntityId == actor.EntityId && CurrentTick < a.AbsoluteSentenceUntilTick),
        // Buffs/domínios de longa duração: renova só quando faltar < 3s
        "arconte_dominio_panteao" => _archonPantheonDomains.TryGetValue(actor.EntityId, out var dom) && dom.ExpiresAtTick > CurrentTick + 60,
        "arconte_bencao_panteoes" => actor.ArchonPantheonBlessingUntilTick > CurrentTick + 60,
        "arconte_tempo_zero" => WorldArchonTimeStopOwnerEntityId == actor.EntityId && WorldArchonTimeStopUntilTick > CurrentTick + 40,
        _ => false
    };

    // =========================================================================
    // SKILL 4 — PORTÕES DA CRIAÇÃO (5 de 25 Criaturas Colossais, 60s, empilhável)
    // =========================================================================
    private void ExecuteArchonSkill4GatesOfCreation(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var catalog = content.ArchonCreationCreatureCatalog;
        if (catalog.Count == 0)
            return;

        // Teto de segurança anti-freeze (permite até 25 criaturas colossais simultâneas; acima disso substitui as 5 mais antigas)
        var existingOwned = _actors.Values
            .Where(a => a.IsArchonCreationCreature && a.OwnerEntityId == actor.EntityId && a.Hp > 0)
            .OrderBy(a => a.SummonCreatedAtTick)
            .ToList();
        if (existingOwned.Count > 20)
        {
            foreach (var old in existingOwned.Take(existingOwned.Count - 20))
                DespawnActor(old.EntityId, outbox);
        }

        // Embaralha índices sem repetição para sortear 5 criaturas distintas
        var pool = Enumerable.Range(0, catalog.Count).ToList();
        var count = Math.Min(5, pool.Count);
        for (var i = 0; i < count; i++)
        {
            var pickIdx = i + _rng.NextInt(0, pool.Count - i);
            (pool[i], pool[pickIdx]) = (pool[pickIdx], pool[i]);
            var spec = catalog[pool[i]];

            var spawnTile = FindNearestFreeTileAround(body.Position, 4) ?? body.Position;
            var displayName = content.Glossary.Resolve(spec.NameKey);
            var cEid = AllocateEntityId();
            var creature = new LiveActorState
            {
                EntityId = cEid,
                CharacterId = $"archon_creation_{cEid}",
                Name = displayName,
                Level = Math.Max(200, actor.Level),
                MaxHp = ArchonCapMaxHp,
                Hp = ArchonCapMaxHp,
                MaxPrimaryResource = ArchonCapMaxResource,
                PrimaryResource = ArchonCapMaxResource,
                BaseAttackPower = Math.Max(150_000, actor.BaseAttackPower),
                BaseDefense = ArchonCapDefense,
                BaseMagicDefense = ArchonCapDefense,
                OutfitId = spec.OutfitId,
                IsSummon = true,
                OwnerEntityId = actor.EntityId,
                HomeSpawn = spawnTile,
                SummonExpiresAtTick = CurrentTick + 1200, // 60s
                SummonCreatedAtTick = CurrentTick,
                IsArchonCreationCreature = true,
                IsArchonImmortalSummon = true,
                ArchonCreatureAbility = spec.AbilityKind,
                ArchonCreatureAbilityRadius = spec.AbilityRadiusSqm,
                ArchonCreatureElement = spec.AttackElement,
                ArchonEmblemLabel = displayName,
                ArchonAccentHex = spec.PrimaryColorHex,
                ArchonCreatureNextAbilityTick = CurrentTick + 12 + (ulong)(i * 4),
                AutoAttackRangeSqm = Math.Max(2, spec.AbilityRadiusSqm)
            };
            if (CurrentTick < actor.ArchonPantheonBlessingUntilTick)
                creature.ArchonPantheonBlessingUntilTick = actor.ArchonPantheonBlessingUntilTick;

            var cBody = new SpatialEntityBody { EntityId = creature.EntityId, Position = spawnTile, Facing = body.Facing, BaseOrthogonalStepTicks = 3, OwnerEntityId = actor.EntityId };
            if (_grid.TrySpawnEntity(cBody))
            {
                _actors[creature.EntityId] = creature;
                RegisterActorInFastIndexesLocked(creature, spawnTile.Z);
                _aoi.Upsert(creature.EntityId, spawnTile);
                BroadcastSpawnToNearbyPlayers(creature, spawnTile, outbox);
                BroadcastToAoiPlayers(spawnTile, new SkillCinematicVfxPacket(
                    "arconte_portoes_criacao", "vfx_archon_creation_portal", null,
                    VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, spawnTile, spawnTile, creature.EntityId, 3.8f, 22, 0f, spec.PrimaryColorHex), outbox);
            }
        }
    }

    private void StepArchonCreationCreatureAbility(LiveActorState creature, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        if (CurrentTick < creature.ArchonCreatureNextAbilityTick)
            return;
        creature.ArchonCreatureNextAbilityTick = CurrentTick + 42; // ~2.1s

        if (!_actors.TryGetValue(creature.OwnerEntityId, out var owner))
            return;

        var hostiles = CollectHostilesInRadius(owner, body.Position, Math.Max(5, creature.ArchonCreatureAbilityRadius + 3));
        if (hostiles.Count == 0)
            return;

        var dmg = ComputeArchonDivineDamage(owner, 4.5);
        var centerTarget = hostiles[0];
        var tPos = _grid.GetEntity(centerTarget.EntityId)?.Position ?? body.Position;

        switch (creature.ArchonCreatureAbility)
        {
            case ArchonCreatureAbilityKind.PhoenixRebirthHealNova:
            case ArchonCreatureAbilityKind.ContinentTurtleShieldCrush:
                owner.Hp = owner.MaxHp;
                owner.ShieldHp = Math.Max(owner.ShieldHp, 500_000);
                owner.ShieldUntilTick = Math.Max(owner.ShieldUntilTick, CurrentTick + 200);
                foreach (var h in hostiles)
                    ApplyArchonDamageRespectingTimeStop(owner, h, dmg, creature.ArchonCreatureElement, outbox, bypassImmunities: true);
                break;

            case ArchonCreatureAbilityKind.SpectralReaperExecute:
                foreach (var h in hostiles)
                {
                    if (!h.ArchonInviolableActive && h.Hp <= h.MaxHp * 0.45)
                        ForceKillByArchon(owner, h, outbox, ignoreResurrection: true);
                    else
                        ApplyArchonDamageRespectingTimeStop(owner, h, (int)Math.Min(int.MaxValue / 4L, (long)Math.Round(dmg * 1.4)), DamageElement.Umbral, outbox, bypassImmunities: true);
                }
                break;

            case ArchonCreatureAbilityKind.FenrirStarDevour:
                foreach (var h in hostiles.Take(2))
                {
                    ApplyArchonDamageRespectingTimeStop(owner, h, (int)Math.Min(int.MaxValue / 4L, (long)Math.Round(dmg * 1.8)), DamageElement.Umbral, outbox, bypassImmunities: true);
                    creature.ActiveSpeedEffectMultiplier = Math.Min(3.0, creature.ActiveSpeedEffectMultiplier + 0.25);
                    creature.ActiveSpeedEffectUntilTick = CurrentTick + 200;
                }
                break;

            case ArchonCreatureAbilityKind.BasiliskPetrifyGaze:
            case ArchonCreatureAbilityKind.GlacialScreenFreeze:
                foreach (var h in hostiles)
                {
                    if (!h.ArchonInviolableActive)
                        h.MovementLockedUntilTick = Math.Max(h.MovementLockedUntilTick, CurrentTick + 45);
                    ApplyArchonDamageRespectingTimeStop(owner, h, dmg, creature.ArchonCreatureElement, outbox, bypassImmunities: true);
                }
                break;

            default:
                foreach (var h in hostiles)
                    ApplyArchonDamageRespectingTimeStop(owner, h, dmg, creature.ArchonCreatureElement, outbox, bypassImmunities: true);
                break;
        }

        BroadcastToAoiPlayers(tPos, new SkillCinematicVfxPacket(
            "arconte_portoes_criacao", "vfx_archon_creation_portal", null,
            VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, tPos, centerTarget.EntityId, 3.2f, 14, 0f, creature.ArchonAccentHex), outbox);
    }

    // =========================================================================
    // SKILL 5 — MICÉLIO PRIMORDIAL (Contaminação Biológica + Ninhos + Biomassa + Cancelamento)
    // =========================================================================
    private void ExecuteArchonSkill5PrimordialMycelium(
        LiveActorState actor,
        SpatialEntityBody body,
        LiveActorState? primaryTarget,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        // Regra de cancelamento: se houver QUALQUER criatura ou flora contaminada no mundo, cancela tudo!
        var hasAnyInfectedActor = _actors.Values.Any(a => a.MyceliumOwnerEntityId == actor.EntityId && a.Hp > 0);
        var hasAnyNest = _archonMyceliumNests.Values.Any(n => n.OwnerEntityId == actor.EntityId);
        if (hasAnyInfectedActor || hasAnyNest)
        {
            CancelAllPrimordialMyceliumForOwner(actor, body.Position, outbox);
            return;
        }

        var target = (primaryTarget is not null && primaryTarget.Hp > 0 && IsHostileToArchon(actor, primaryTarget))
            ? primaryTarget
            : FindNearestHostile(actor, body.Position, 14);
        if (target is null || target.ArchonInviolableActive || target.IsTrainingDummy || target.IsNpc)
            return;

        InfectActorWithMycelium(actor, target, outbox);
        if (_grid.GetEntity(target.EntityId) is { } tBody)
            TryCreateMyceliumNestAt(actor, tBody.Position);
    }

    private void CancelAllPrimordialMyceliumForOwner(LiveActorState owner, TileCoord origin, List<OutboundEnvelope> outbox)
    {
        var infected = _actors.Values.Where(a => a.MyceliumOwnerEntityId == owner.EntityId).ToList();
        foreach (var inf in infected)
        {
            var pos = _grid.GetEntity(inf.EntityId)?.Position ?? origin;
            BroadcastToAoiPlayers(pos, new SkillCinematicVfxPacket(
                "arconte_micelio_primordial", "vfx_archon_mycelium_spores", null,
                VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, pos, pos, 0, 2.5f, 14), outbox);

            // Monstros originais contaminados concedem XP/loot ao Arconte ao se desfazerem em esporos!
            if (inf.IsMonster && !inf.IsMyceliumReproducedClone && inf.Hp > 0)
            {
                inf.MyceliumOwnerEntityId = 0;
                inf.Hp = 0;
                HandleActorDeath(owner, inf, outbox);
            }
            else
            {
                DespawnActor(inf.EntityId, outbox);
            }
        }
        _archonInfectedCount = _actors.Values.Count(a => a.IsMyceliumInfected && a.Hp > 0);

        var nestsToRemove = _archonMyceliumNests.Where(kv => kv.Value.OwnerEntityId == owner.EntityId).Select(kv => kv.Key).ToList();
        foreach (var k in nestsToRemove)
            _archonMyceliumNests.Remove(k);

        _archonMyceliumBiomass[owner.EntityId] = 0.0;
        if (IsHumanPlayer(owner))
            outbox.Add(new OutboundEnvelope(owner.EntityId, new SystemLogMessagePacket(0, "Micelio Primordial CANCELADO: todas as criaturas e ninhos se desfizeram em esporos.")));
    }

    private void InfectActorWithMycelium(LiveActorState owner, LiveActorState victim, List<OutboundEnvelope> outbox)
    {
        if (victim.IsMyceliumInfected || victim.ArchonInviolableActive || victim.IsNpc || victim.IsTrainingDummy || victim.EntityId == owner.EntityId)
            return;

        victim.MyceliumOwnerEntityId = owner.EntityId;
        _archonInfectedCount++;
        victim.MaxHp = Math.Min(ArchonCapMaxHp, Math.Max(victim.MaxHp * 3, 50_000));
        victim.Hp = victim.MaxHp;
        victim.BaseAttackPower = Math.Min(ArchonCapAttackPower, Math.Max(victim.BaseAttackPower * 3, 8_000));
        victim.BaseDefense = Math.Min(ArchonCapDefense, Math.Max(victim.BaseDefense * 2, 2_000));
        victim.LockedTargetEntityId = 0;
        victim.MyceliumNextRegenTick = CurrentTick + 20;
        victim.MyceliumNextSpreadTick = CurrentTick + 16;

        if (_grid.GetEntity(victim.EntityId) is { } vBody)
        {
            // Criatura convertida pelo Micélio não dá body-block no Arconte!
            vBody.OwnerEntityId = owner.EntityId;
            BroadcastToAoiPlayers(vBody.Position, new SkillCinematicVfxPacket(
                "arconte_micelio_primordial", "vfx_archon_mycelium_spores", null,
                VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, vBody.Position, vBody.Position, victim.EntityId, 2.8f, 16), outbox);
        }
    }

    private void TryCreateMyceliumNestAt(LiveActorState owner, TileCoord pos)
    {
        if (_archonMyceliumNests.Count >= 160 || _archonMyceliumNests.ContainsKey(pos))
            return;

        var terrain = _grid.GetTerrain(pos);
        var isFloraOrNatural = terrain is TerrainTileKind.Grass or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass
            or TerrainTileKind.SwampMud or TerrainTileKind.Dirt or TerrainTileKind.TreeBlocked or TerrainTileKind.TownStone or TerrainTileKind.CaveFloor;
        if (!isFloraOrNatural)
            return;

        _archonMyceliumNests[pos] = new ActiveArchonMyceliumNest
        {
            Position = pos,
            OwnerEntityId = owner.EntityId,
            CreatedAtTick = CurrentTick,
            NextSpreadTick = CurrentTick + 120, // espalha flora vizinha bem devagar (6s)
            NextSpawnCheckTick = CurrentTick + 60
        };
    }

    private void OnMyceliumInfectedActorDied(LiveActorState victim, TileCoord deathPos)
    {
        if (!victim.IsMyceliumInfected)
            return;
        var ownerId = victim.MyceliumOwnerEntityId;
        var gain = Math.Max(50.0, victim.MaxHp * 0.15);
        _archonMyceliumBiomass[ownerId] = _archonMyceliumBiomass.GetValueOrDefault(ownerId) + gain;

        // Esfera verde de Biomassa voa até o ninho mais próximo!
        var nearestNest = _archonMyceliumNests.Values
            .Where(n => n.OwnerEntityId == ownerId && n.Position.IsSameFloor(deathPos))
            .OrderBy(n => n.Position.ChebyshevDistance2D(deathPos))
            .FirstOrDefault();
        if (nearestNest is not null)
            _archonTransientPulses.Add(new ArchonCalamityPulseWireEntry(12, deathPos, nearestNest.Position, 0.5f, "#4ADE80"));
    }

    private void ConvertKilledMonsterToMyceliumHost(LiveActorState owner, LiveActorState killedVictim, TileCoord deathPos, List<OutboundEnvelope> outbox)
    {
        if (killedVictim.ArchonInviolableActive || killedVictim.IsNpc || killedVictim.IsTrainingDummy)
            return;
        if (_actors.Values.Count(a => a.MyceliumOwnerEntityId == owner.EntityId && a.Hp > 0) >= 32)
            return;

        var spawnPos = (_grid.IsWalkableTerrain(deathPos) && !_grid.GetOccupyingEntityId(deathPos).HasValue)
            ? deathPos
            : FindNearestFreeTileAround(deathPos, 2);
        if (!spawnPos.HasValue)
            return;

        var newEid = AllocateEntityId();
        var host = new LiveActorState
        {
            EntityId = newEid,
            CharacterId = $"mycelium_conv_{newEid}",
            Name = killedVictim.Name.Contains("(Micelio)", StringComparison.Ordinal) ? killedVictim.Name : $"{killedVictim.Name} (Micelio)",
            MonsterTemplateId = killedVictim.MonsterTemplateId,
            Level = Math.Max(owner.Level, killedVictim.Level),
            MaxHp = Math.Min(ArchonCapMaxHp, Math.Max(killedVictim.MaxHp * 3, 50_000)),
            Hp = Math.Min(ArchonCapMaxHp, Math.Max(killedVictim.MaxHp * 3, 50_000)),
            BaseAttackPower = Math.Min(ArchonCapAttackPower, Math.Max(killedVictim.BaseAttackPower * 3, 8_000)),
            BaseDefense = Math.Min(ArchonCapDefense, Math.Max(killedVictim.BaseDefense * 2, 2_000)),
            OutfitId = killedVictim.OutfitId,
            IsMonster = true,
            HomeSpawn = spawnPos.Value,
            LeashRadiusSqm = 200,
            MyceliumOwnerEntityId = owner.EntityId,
            IsMyceliumReproducedClone = true, // XP/loot já concedido na morte original!
            MyceliumNextRegenTick = CurrentTick + 20,
            MyceliumNextSpreadTick = CurrentTick + 16
        };
        var hBody = new SpatialEntityBody
        {
            EntityId = host.EntityId,
            Position = spawnPos.Value,
            Facing = GridDirection.South,
            BaseOrthogonalStepTicks = 3,
            OwnerEntityId = owner.EntityId
        };
        if (_grid.TrySpawnEntity(hBody))
        {
            _actors[host.EntityId] = host;
            RegisterActorInFastIndexesLocked(host, spawnPos.Value.Z);
            _aoi.Upsert(host.EntityId, spawnPos.Value);
            _archonInfectedCount++;
            TryCreateMyceliumNestAt(owner, spawnPos.Value);
            BroadcastSpawnToNearbyPlayers(host, spawnPos.Value, outbox);
            BroadcastToAoiPlayers(spawnPos.Value, new SkillCinematicVfxPacket(
                "arconte_micelio_primordial", "vfx_archon_mycelium_spores", null,
                VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, spawnPos.Value, spawnPos.Value, host.EntityId, 2.8f, 16), outbox);
        }
    }

    private void StepArchonMyceliumEcosystem(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // 1. Criaturas contaminadas: regeneram, espalham flora e CAÇAM implacavelmente o inimigo não-contaminado mais próximo
        // (independente da distância ou andar Z — mesmo em andares sem jogador no Mundo Infinito v3!). Só contaminam novos inimigos APÓS MATÁ-LOS!
        var infectedActors = _actors.Values.Where(a => a.IsMyceliumInfected && a.Hp > 0).ToList();
        for (var i = 0; i < infectedActors.Count; i++)
        {
            var inf = infectedActors[i];
            if (!inf.IsMyceliumInfected || inf.Hp <= 0 || !_actors.ContainsKey(inf.EntityId))
                continue;
            if (!_actors.TryGetValue(inf.MyceliumOwnerEntityId, out var owner))
                continue;
            var iBody = _grid.GetEntity(inf.EntityId);
            if (iBody is null)
                continue;

            if (CurrentTick >= inf.MyceliumNextRegenTick)
            {
                inf.MyceliumNextRegenTick = CurrentTick + 20;
                inf.Hp = Math.Min(inf.MaxHp, inf.Hp + Math.Max(50, inf.MaxHp / 15));
            }

            if (CurrentTick >= inf.MyceliumNextSpreadTick)
            {
                inf.MyceliumNextSpreadTick = CurrentTick + 24;
                TryCreateMyceliumNestAt(owner, iBody.Position);
            }

            // IA autônoma de caça em alcance infinito (mesmo andar -> qualquer andar Z via escadas!)
            if (CurrentTick >= iBody.NextStepAllowedTick)
            {
                var huntTarget = FindNearestNonInfectedTarget(owner, iBody.Position);
                if (huntTarget is not null && _grid.GetEntity(huntTarget.EntityId) is { } hBody)
                {
                    inf.LockedTargetEntityId = huntTarget.EntityId;
                    var dist = iBody.Position.ChebyshevDistance2D(hBody.Position);
                    if (dist > 1)
                    {
                        StepMyceliumSmartToward(inf, iBody, hBody.Position, stopRangeSqm: 1, outbox);
                    }
                    else if (CurrentTick >= inf.NextAutoAttackTick)
                    {
                        inf.NextAutoAttackTick = CurrentTick + 8; // ataque rápido para abater e converter!
                        ApplyDamage(inf, huntTarget, Math.Max(150, inf.BaseAttackPower), DamageElement.Corrosive, outbox);
                    }
                }
                else
                {
                    // Sem inimigos no mesmo andar -> procura o inimigo não-contaminado mais próximo em QUALQUER andar Z e usa escadas!
                    var crossFloorTarget = FindNearestNonInfectedTargetAnyFloor(owner, iBody.Position);
                    if (crossFloorTarget is not null && _grid.GetEntity(crossFloorTarget.EntityId) is { } cfBody)
                    {
                        var wantUp = cfBody.Position.Z > iBody.Position.Z;
                        var stairTile = FindNearestStairTile(iBody.Position, wantUp);
                        if (stairTile.HasValue)
                        {
                            if (iBody.Position.ChebyshevDistance2D(stairTile.Value) <= 1)
                            {
                                TryTransitMyceliumAcrossFloor(inf, iBody, stairTile.Value, wantUp, outbox);
                            }
                            else
                            {
                                StepMyceliumSmartToward(inf, iBody, stairTile.Value, stopRangeSqm: 1, outbox);
                            }
                        }
                    }
                }
            }
        }

        // 2. Ninhos de flora: espalham esporos devagar na flora vizinha e reproduzem fauna usando Biomassa (sem infectar inimigos vivos à distância!)
        if (_archonMyceliumNests.Count == 0)
            return;

        var nestsSnapshot = _archonMyceliumNests.Values.ToList();
        foreach (var nest in nestsSnapshot)
        {
            if (!_actors.TryGetValue(nest.OwnerEntityId, out var owner))
                continue;

            // Espalha esporos devagar para flora vizinha
            if (CurrentTick >= nest.NextSpreadTick)
            {
                nest.NextSpreadTick = CurrentTick + 140;
                nest.Stage = (byte)Math.Min(3, nest.Stage + 1);
                var dx = _rng.NextInt(-3, 4);
                var dy = _rng.NextInt(-3, 4);
                TryCreateMyceliumNestAt(owner, new TileCoord(nest.Position.X + dx, nest.Position.Y + dy, nest.Position.Z));
            }

            // Reproduz nova criatura contaminada usando Biomassa e a fauna nativa do mapa!
            if (CurrentTick >= nest.NextSpawnCheckTick)
            {
                nest.NextSpawnCheckTick = CurrentTick + 80;
                var biomass = _archonMyceliumBiomass.GetValueOrDefault(owner.EntityId);
                var infectedCount = _actors.Values.Count(a => a.MyceliumOwnerEntityId == owner.EntityId && a.Hp > 0);
                if (biomass >= 100.0 && infectedCount < 24 && content.Monsters.Count > 0)
                {
                    _archonMyceliumBiomass[owner.EntityId] = biomass - 100.0;
                    var spawnPos = FindNearestFreeTileAround(nest.Position, 2);
                    if (spawnPos.HasValue)
                    {
                        var nativeTemplate = content.Monsters.Values.First();
                        var spEid = AllocateEntityId();
                        var spawned = new LiveActorState
                        {
                            EntityId = spEid,
                            CharacterId = $"mycelium_{spEid}",
                            Name = $"{content.Glossary.Resolve(nativeTemplate.NameKey)} (Micelio)",
                            MonsterTemplateId = nativeTemplate.Id,
                            Level = Math.Max(owner.Level, nativeTemplate.Level),
                            MaxHp = Math.Max(nativeTemplate.MaxHp * 3, 20_000),
                            Hp = Math.Max(nativeTemplate.MaxHp * 3, 20_000),
                            BaseAttackPower = Math.Max(nativeTemplate.Level * 30, 4_000),
                            BaseDefense = Math.Max(nativeTemplate.Level * 12, 1_500),
                            OutfitId = nativeTemplate.SpriteOutfitId,
                            IsMonster = true,
                            HomeSpawn = spawnPos.Value,
                            LeashRadiusSqm = 100,
                            MyceliumOwnerEntityId = owner.EntityId,
                            IsMyceliumReproducedClone = true,
                            MyceliumNextRegenTick = CurrentTick + 20,
                            MyceliumNextSpreadTick = CurrentTick + 12
                        };
                        var sb = new SpatialEntityBody { EntityId = spawned.EntityId, Position = spawnPos.Value, Facing = GridDirection.South, BaseOrthogonalStepTicks = 4, OwnerEntityId = owner.EntityId };
                        if (_grid.TrySpawnEntity(sb))
                        {
                            _actors[spawned.EntityId] = spawned;
                            RegisterActorInFastIndexesLocked(spawned, spawnPos.Value.Z);
                            _aoi.Upsert(spawned.EntityId, spawnPos.Value);
                            _archonInfectedCount++;
                            BroadcastSpawnToNearbyPlayers(spawned, spawnPos.Value, outbox);
                            BroadcastToAoiPlayers(spawnPos.Value, new SkillCinematicVfxPacket(
                                "arconte_micelio_primordial", "vfx_archon_mycelium_spores", null,
                                VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, spawnPos.Value, spawnPos.Value, spawned.EntityId, 2.5f, 14), outbox);
                        }
                    }
                }
            }
        }
    }

    // =========================================================================
    // SKILL 6 — EXPANSÃO DE DOMÍNIO: PANTEÃO ABSOLUTO (Barreira Fechada 60s, fila 0,5s)
    // =========================================================================
    private void ExecuteArchonSkill6DomainPantheon(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        const int radius = 12;
        const ulong durationTicks = 1200; // 60s

        // Reusar renova duração para 60s (e renova a duração das invocações vinculadas a este domínio)!
        if (_archonPantheonDomains.TryGetValue(actor.EntityId, out var existing))
        {
            existing.ExpiresAtTick = CurrentTick + durationTicks;
            foreach (var s in _actors.Values)
            {
                if (s.IsSummon && s.BoundDomainOwnerEntityId == actor.EntityId && s.BoundDomainSkillId == "arconte_dominio_panteao")
                    s.SummonExpiresAtTick = existing.ExpiresAtTick;
            }
        }
        else
        {
            var dom = new ActiveArchonPantheonDomainState
            {
                OwnerEntityId = actor.EntityId,
                Center = body.Position,
                RadiusSqm = radius,
                StartedAtTick = CurrentTick,
                ExpiresAtTick = CurrentTick + durationTicks,
                NextActionTick = CurrentTick + 10 // a cada 0.5s
            };
            RefillPantheonDecks(dom, content);
            _archonPantheonDomains[actor.EntityId] = dom;
        }

        // Também registra na lista de domínios ativos (barreira fechada + visual de constelações)
        _animeDomains.RemoveAll(d => d.OwnerEntityId == actor.EntityId && d.SkillId == "arconte_dominio_panteao");
        _animeDomains.Add(new ActiveAnimeDomainState
        {
            OwnerEntityId = actor.EntityId,
            SkillId = "arconte_dominio_panteao",
            Spec = new AnimeDomainBehaviorSpec("ArchonAbsolutePantheon", "vfx_archon_pantheon_mandala", "vfx_archon_pantheon_domain", "#FDE047", radius, 60000, 500),
            Center = body.Position,
            EffectiveRadiusSqm = radius,
            IsOpenBarrier = false,
            StartedTick = CurrentTick,
            NextBehaviorTick = CurrentTick + 10,
            ExpiresAtTick = CurrentTick + durationTicks,
            TotalDurationTicks = (ushort)durationTicks,
            PotencyAmplifier = 2.0
        });
        BroadcastActiveDomainsSnapshot(body.Position, outbox);
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 35, ScreenFlashMode.CosmicVoidVignette, 420, 6, 280), outbox);
    }

    private void RefillPantheonDecks(ActiveArchonPantheonDomainState dom, ImmutableWorldContent content)
    {
        if (dom.AttackDeckCursor >= dom.AttackDeck.Count)
        {
            dom.AttackDeck.Clear();
            foreach (var sk in content.Skills.Values)
            {
                if (!sk.Id.StartsWith("arconte_", StringComparison.Ordinal) && IsSkillConsideredOffensive(sk))
                    dom.AttackDeck.Add(sk.Id);
            }
            ShuffleList(dom.AttackDeck);
            dom.AttackDeckCursor = 0;
        }
        if (dom.BuffDeckCursor >= dom.BuffDeck.Count)
        {
            dom.BuffDeck.Clear();
            foreach (var sk in content.Skills.Values)
            {
                if (!sk.Id.StartsWith("arconte_", StringComparison.Ordinal) && !IsSkillConsideredOffensive(sk))
                    dom.BuffDeck.Add(sk.Id);
            }
            if (dom.BuffDeck.Count == 0)
                dom.BuffDeck.Add("buff_panteao_primordial");
            ShuffleList(dom.BuffDeck);
            dom.BuffDeckCursor = 0;
        }
        if (dom.SummonDeckCursor >= dom.SummonDeck.Count)
        {
            dom.SummonDeck.Clear();
            var totalSummonKinds = Math.Max(10, content.ArchonCreationCreatureCatalog.Count + 11);
            for (var i = 0; i < totalSummonKinds; i++)
                dom.SummonDeck.Add(i);
            ShuffleList(dom.SummonDeck);
            dom.SummonDeckCursor = 0;
        }
    }

    private void StepArchonPantheonDomains(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (_archonPantheonDomains.Count == 0)
            return;

        List<ulong>? expired = null;
        foreach (var (ownerId, dom) in _archonPantheonDomains)
        {
            if (CurrentTick >= dom.ExpiresAtTick || !_actors.TryGetValue(ownerId, out var owner) || owner.Hp <= 0)
            {
                expired ??= [];
                expired.Add(ownerId);
                continue;
            }

            if (CurrentTick < dom.NextActionTick)
                continue;
            dom.NextActionTick = CurrentTick + 10; // estritamente 1 efeito a cada 0,5s (nunca simultâneos!)

            RefillPantheonDecks(dom, content);
            dom.ActionStepIndex++;

            // Ciclo: Invocação a cada 5s (passo 10, 20, 30...), senão alterna Ataque -> Buff -> Ataque -> Buff
            if (dom.ActionStepIndex % 10 == 0 && dom.SummonDeck.Count > 0)
            {
                var sPick = dom.SummonDeck[dom.SummonDeckCursor++];
                SpawnPantheonDomainSummon(owner, dom, sPick, content, outbox);
            }
            else if (dom.ActionStepIndex % 2 == 1 && dom.AttackDeck.Count > 0)
            {
                var atkSkillId = dom.AttackDeck[dom.AttackDeckCursor++];
                ExecutePantheonDomainAttack(owner, dom, atkSkillId, content, outbox);
            }
            else if (dom.BuffDeck.Count > 0)
            {
                var buffSkillId = dom.BuffDeck[dom.BuffDeckCursor++];
                ApplyPantheonDomainBuff(owner, dom, buffSkillId, outbox);
            }
        }

        if (expired is not null)
        {
            foreach (var eid in expired)
            {
                _archonPantheonDomains.Remove(eid);
                DespawnSummonsBoundToDomain(eid, "arconte_dominio_panteao", outbox);
            }
        }
    }

    private void ExecutePantheonDomainAttack(LiveActorState owner, ActiveArchonPantheonDomainState dom, string skillId, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var hostiles = CollectHostilesInRadius(owner, dom.Center, dom.RadiusSqm);
        if (hostiles.Count == 0)
            return;

        var dmg = ComputeArchonDivineDamage(owner, 3.8);
        var vfxId = content.Skills.TryGetValue(skillId, out var sk) && !string.IsNullOrWhiteSpace(sk.Visual.VfxAssetId)
            ? sk.Visual.VfxAssetId
            : "vfx_archon_pantheon_domain";
        var elem = sk?.Effects.FirstOrDefault()?.Element ?? DamageElement.Astral;

        foreach (var v in hostiles)
        {
            if (v.ArchonInviolableActive) continue;
            ApplyArchonDamageRespectingTimeStop(owner, v, dmg, elem, outbox, bypassImmunities: true);
            if (_grid.GetEntity(v.EntityId) is { } vb)
            {
                BroadcastToAoiPlayers(vb.Position, new SkillCinematicVfxPacket(
                    skillId, vfxId, null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, vb.Position, vb.Position, v.EntityId, 2.8f, 12), outbox);
            }
        }
    }

    private void ApplyPantheonDomainBuff(LiveActorState owner, ActiveArchonPantheonDomainState dom, string buffSkillId, List<OutboundEnvelope> outbox)
    {
        dom.AccumulatedBuffStacks++;
        owner.ShieldHp = Math.Min(ArchonCapMaxHp, owner.ShieldHp + 25_000);
        owner.ShieldUntilTick = Math.Max(owner.ShieldUntilTick, dom.ExpiresAtTick);
        owner.AnimeZoneUntilTick = Math.Max(owner.AnimeZoneUntilTick, dom.ExpiresAtTick);
        owner.AnimeOutputDamageMultiplier = Math.Max(owner.AnimeOutputDamageMultiplier, 1.0 + Math.Min(10.0, dom.AccumulatedBuffStacks * 0.25));
        owner.AnimeOutputDamageMultiplierUntilTick = Math.Max(owner.AnimeOutputDamageMultiplierUntilTick, dom.ExpiresAtTick);
        if (_grid.GetEntity(owner.EntityId) is { } ob)
        {
            BroadcastToAoiPlayers(ob.Position, new SkillCinematicVfxPacket(
                buffSkillId, "vfx_archon_pantheon_blessing", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, ob.Position, ob.Position, owner.EntityId, 2.6f, 10), outbox);
        }
    }

    private void SpawnPantheonDomainSummon(LiveActorState owner, ActiveArchonPantheonDomainState dom, int pickIndex, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var spawnPos = FindNearestFreeTileAround(dom.Center, 4) ?? dom.Center;
        ushort outfitId = 9001;
        var label = "Invocacao do Panteao";
        var hex = "#FDE047";
        var creatures = content.ArchonCreationCreatureCatalog;
        if (pickIndex < creatures.Count)
        {
            var c = creatures[pickIndex];
            outfitId = c.OutfitId;
            label = content.Glossary.Resolve(c.NameKey);
            hex = c.PrimaryColorHex;
        }
        else
        {
            var shIdx = (pickIndex - creatures.Count) % 10;
            outfitId = (ushort)(9001 + shIdx);
            label = CanonicalTenShadows[shIdx].DisplayName;
        }

        var sumEid = AllocateEntityId();
        var sum = new LiveActorState
        {
            EntityId = sumEid,
            CharacterId = $"archon_pantheon_{sumEid}",
            Name = label,
            Level = Math.Max(150, owner.Level),
            MaxHp = Math.Max(400_000, owner.MaxHp / 2),
            Hp = Math.Max(400_000, owner.MaxHp / 2),
            BaseAttackPower = Math.Max(80_000, owner.BaseAttackPower),
            BaseDefense = Math.Max(20_000, owner.BaseDefense),
            OutfitId = outfitId,
            IsSummon = true,
            OwnerEntityId = owner.EntityId,
            HomeSpawn = spawnPos,
            SummonExpiresAtTick = dom.ExpiresAtTick,
            SummonCreatedAtTick = CurrentTick,
            BoundDomainOwnerEntityId = owner.EntityId,
            BoundDomainSkillId = "arconte_dominio_panteao",
            IsArchonImmortalSummon = true,
            ArchonEmblemLabel = label,
            ArchonAccentHex = hex
        };
        if (CurrentTick < owner.ArchonPantheonBlessingUntilTick)
            sum.ArchonPantheonBlessingUntilTick = owner.ArchonPantheonBlessingUntilTick;

        var sBody = new SpatialEntityBody { EntityId = sum.EntityId, Position = spawnPos, Facing = GridDirection.South, BaseOrthogonalStepTicks = 3, OwnerEntityId = owner.EntityId };
        if (_grid.TrySpawnEntity(sBody))
        {
            _actors[sum.EntityId] = sum;
            RegisterActorInFastIndexesLocked(sum, spawnPos.Z);
            _aoi.Upsert(sum.EntityId, spawnPos);
            BroadcastSpawnToNearbyPlayers(sum, spawnPos, outbox);
        }
    }

    // =========================================================================
    // SKILL 7 — JUÍZO DOS CÉUS (10 Calamidades ancoradas no Arconte, 30s, empilhável)
    // =========================================================================
    private void ExecuteArchonSkill7HeavensJudgment(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        // Teto seguro de até 5 tempestades empilhadas simultaneamente por Arconte (15 calamidades/pulso, zero freeze)
        var ownedJudgments = _archonHeavensJudgments.Where(j => j.OwnerEntityId == actor.EntityId).OrderBy(j => j.StartedAtTick).ToList();
        if (ownedJudgments.Count >= 5)
            _archonHeavensJudgments.Remove(ownedJudgments[0]);

        _archonHeavensJudgments.Add(new ActiveArchonHeavensJudgment
        {
            InstanceId = AllocateEntityId(),
            OwnerEntityId = actor.EntityId,
            StartedAtTick = CurrentTick,
            ExpiresAtTick = CurrentTick + 600, // 30s
            NextPulseTick = CurrentTick
        });
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 0, ScreenFlashMode.ArchonApocalypseSky, 600, 7, 450), outbox);
    }

    private void StepArchonHeavensJudgments(List<OutboundEnvelope> outbox)
    {
        for (var i = _archonHeavensJudgments.Count - 1; i >= 0; i--)
        {
            var hj = _archonHeavensJudgments[i];
            if (CurrentTick >= hj.ExpiresAtTick || !_actors.TryGetValue(hj.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _archonHeavensJudgments.RemoveAt(i);
                continue;
            }
            if (CurrentTick < hj.NextPulseTick)
                continue;
            hj.NextPulseTick = CurrentTick + 5; // a cada 0.25s sobreposição contínua!

            var oBody = _grid.GetEntity(owner.EntityId);
            if (oBody is null) continue;

            var hostiles = CollectHostilesInRadius(owner, oBody.Position, 12);
            var dmg = ComputeArchonDivineDamage(owner, 3.2);

            // Dispara 3 calamidades diferentes em sobreposição a cada pulso dentre as 10 calamidades!
            for (var c = 0; c < 3; c++)
            {
                var calamityKind = (byte)((hj.CalamityCursor++) % 10);
                var elem = calamityKind switch
                {
                    0 or 4 or 7 => DamageElement.Thermal,
                    2 => DamageElement.Voltaic,
                    5 or 6 => DamageElement.Cryo,
                    8 => DamageElement.Astral,
                    _ => DamageElement.Physical
                };
                var hex = calamityKind switch
                {
                    0 => "#F97316", // Meteoro
                    1 => "#94A3B8", // Furacão/Tornado
                    2 => "#38BDF8", // Raio
                    3 => "#A16207", // Terremoto
                    4 => "#EF4444", // Erupção vulcânica
                    5 => "#0EA5E9", // Tsunami
                    6 => "#BAE6FD", // Nevasca/Granizo
                    7 => "#DC2626", // Tempestade de fogo
                    8 => "#7C3AED", // Mini buraco negro
                    _ => "#78716C"  // Avalanche de rocha
                };

                TileCoord strikeTile;
                if (hostiles.Count > 0)
                {
                    var victim = hostiles[_rng.NextInt(0, hostiles.Count)];
                    strikeTile = _grid.GetEntity(victim.EntityId)?.Position ?? oBody.Position;
                    if (!victim.ArchonInviolableActive)
                    {
                        ApplyArchonDamageRespectingTimeStop(owner, victim, dmg, elem, outbox, bypassImmunities: true);
                        // Furacões (1) arrastam, Mini buracos negros (8) sugam, Raios/Nevascas (2/6) atordoam
                        if (calamityKind == 1)
                            PushActorAwayFrom(victim, oBody.Position, 2, outbox);
                        else if (calamityKind == 8)
                            TryStepToward(victim, strikeTile, outbox);
                        else if (calamityKind is 2 or 6)
                            victim.MovementLockedUntilTick = Math.Max(victim.MovementLockedUntilTick, CurrentTick + 12);
                    }
                }
                else
                {
                    var ox = _rng.NextInt(-10, 11);
                    var oy = _rng.NextInt(-8, 9);
                    if (Math.Abs(ox) <= 1 && Math.Abs(oy) <= 1) ox = 3; // olho de calma ao redor do Arconte
                    strikeTile = new TileCoord(oBody.Position.X + ox, oBody.Position.Y + oy, oBody.Position.Z);
                }

                _archonTransientPulses.Add(new ArchonCalamityPulseWireEntry(calamityKind, oBody.Position, strikeTile, 0.5f, hex));
            }
        }
    }

    // =========================================================================
    // SKILL 8 — LEGIÃO DOS REFLEXOS (5 Clones com 5 Individualidades distintas, 60s, empilhável)
    // =========================================================================
    private void ExecuteArchonSkill8LegionOfReflections(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        var eligibleInds = content.Individualities.Values
            .Where(ind => !string.Equals(ind.Id, "ind_arconte_origem", StringComparison.Ordinal))
            .ToList();
        if (eligibleInds.Count == 0)
            return;

        // Teto seguro de até 15 clones simultâneos por Arconte (substitui os 5 mais antigos se exceder)
        var existingClones = _actors.Values
            .Where(a => a.IsArchonReflectionClone && a.OwnerEntityId == actor.EntityId && a.Hp > 0)
            .OrderBy(a => a.SummonCreatedAtTick)
            .ToList();
        if (existingClones.Count > 10)
        {
            foreach (var old in existingClones.Take(existingClones.Count - 10))
                DespawnActor(old.EntityId, outbox);
        }

        ShuffleList(eligibleInds);
        var cloneCount = Math.Min(5, eligibleInds.Count);
        for (var i = 0; i < cloneCount; i++)
        {
            var ind = eligibleInds[i];
            var spawnTile = FindNearestFreeTileAround(body.Position, 4) ?? body.Position;
            var className = content.Glossary.Resolve(ind.NameKey);
            var cloneSkills = new List<string>();
            foreach (var vid in ind.VariantIds)
            {
                if (!content.TreeVariants.TryGetValue(vid, out var variant)) continue;
                foreach (var n in variant.Nodes)
                {
                    if (!string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
                        content.Skills.TryGetValue(n.GrantedSkillId, out var sk) &&
                        !sk.IsPassiveActivation &&
                        !cloneSkills.Contains(n.GrantedSkillId))
                    {
                        cloneSkills.Add(n.GrantedSkillId);
                    }
                }
            }

            var cloneEid = AllocateEntityId();
            var clone = new LiveActorState
            {
                EntityId = cloneEid,
                CharacterId = $"archon_clone_{cloneEid}",
                Name = $"Reflexo ({className})",
                Level = actor.Level,
                MaxHp = actor.MaxHp,
                Hp = actor.MaxHp,
                MaxPrimaryResource = actor.MaxPrimaryResource,
                PrimaryResource = actor.MaxPrimaryResource,
                BaseAttackPower = actor.BaseAttackPower,
                BaseDefense = actor.BaseDefense,
                BaseMagicDefense = actor.BaseMagicDefense,
                ArchonInfiniteStatsActive = actor.ArchonInfiniteStatsActive,
                OutfitId = (ushort)(128 + (i * 2)),
                IsSummon = true,
                OwnerEntityId = actor.EntityId,
                HomeSpawn = spawnTile,
                SummonExpiresAtTick = CurrentTick + 1200, // 60s
                SummonCreatedAtTick = CurrentTick,
                IsArchonReflectionClone = true,
                ArchonCloneIndividualityId = ind.Id,
                ArchonEmblemLabel = className,
                ArchonAccentHex = i switch { 0 => "#38BDF8", 1 => "#F472B6", 2 => "#FACC15", 3 => "#4ADE80", _ => "#A855F7" }
            };
            clone.CapturedSkillIds.AddRange(cloneSkills);
            if (CurrentTick < actor.ArchonPantheonBlessingUntilTick)
                clone.ArchonPantheonBlessingUntilTick = actor.ArchonPantheonBlessingUntilTick;

            var cBody = new SpatialEntityBody { EntityId = clone.EntityId, Position = spawnTile, Facing = body.Facing, BaseOrthogonalStepTicks = 3, OwnerEntityId = actor.EntityId };
            if (_grid.TrySpawnEntity(cBody))
            {
                _actors[clone.EntityId] = clone;
                RegisterActorInFastIndexesLocked(clone, spawnTile.Z);
                _aoi.Upsert(clone.EntityId, spawnTile);
                BroadcastSpawnToNearbyPlayers(clone, spawnTile, outbox);
                BroadcastToAoiPlayers(spawnTile, new SkillCinematicVfxPacket(
                    "arconte_legiao_reflexos", "vfx_archon_reflection_clone", null,
                    VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, spawnTile, clone.EntityId, 2.8f, 16), outbox);
            }
        }
    }

    // =========================================================================
    // SKILL 9 — EXISTÊNCIA INVIOLÁVEL (Toggle — Prioridade Máxima + Retaliação x7)
    // =========================================================================
    private void ToggleArchonSkill9Inviolable(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonInviolableActive = !actor.ArchonInviolableActive;
        if (actor.ArchonInviolableActive)
        {
            actor.ArchonLastSafePosition = body.Position;
            CleanseAllDebuffsOnActor(actor);
            BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
                "arconte_existencia_inviolavel", "vfx_archon_inviolable_film", null,
                VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 3.0f, 18), outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Existencia Inviolavel LIGADA: imortalidade absoluta (prioridade maxima) + Retaliacao x7!")));
        }
        else if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Existencia Inviolavel DESLIGADA.")));
        }
    }

    // =========================================================================
    // SKILL 10 — CHUVA DE DRAGÕES CELESTIAIS (Dragon Dive — Passiva Toggle)
    // =========================================================================
    private void ToggleArchonSkill10DragonDive(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonDragonDiveActive = !actor.ArchonDragonDiveActive;
        if (actor.ArchonDragonDiveActive)
        {
            actor.ArchonDragonDiveNextTick = CurrentTick;
            BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
                "arconte_chuva_dragoes", "vfx_archon_dragon_dive", null,
                VfxAnchorMode.SkyToGround, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 5.2f, 26), outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Chuva de Dragoes Celestiais LIGADA: dragoes dourados chovem sem parar sobre os inimigos!")));
        }
        else if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Chuva de Dragoes Celestiais DESLIGADA.")));
        }
    }

    // =========================================================================
    // SKILL 11 — ROLETA DO DESTINO (Instantânea, sem atraso, exclui ela mesma)
    // =========================================================================
    private void ExecuteArchonSkill11RouletteOfDestiny(
        LiveActorState actor,
        SpatialEntityBody body,
        LiveActorState? primaryTarget,
        UseSkillIntentPacket cast,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var candidates = content.Skills.Values
            .Where(s => s.Scope == SkillScope.Tree && !string.Equals(s.Id, "arconte_roleta_destino", StringComparison.Ordinal) && !s.IsPassiveActivation)
            .ToList();
        if (candidates.Count == 0)
            return;

        var chosen = candidates[_rng.NextInt(0, candidates.Count)];
        var chosenName = content.Glossary.Resolve(chosen.NameKey);
        var sourceInd = content.TreeVariants.Values.FirstOrDefault(v => v.Nodes.Any(n => n.GrantedSkillId == chosen.Id));
        var className = sourceInd is not null && content.Individualities.TryGetValue(sourceInd.IndividualityId, out var indDef)
            ? content.Glossary.Resolve(indDef.NameKey)
            : "Todas as Classes";

        actor.ArchonRouletteSkillName = chosenName;
        actor.ArchonRouletteClassName = className;
        actor.ArchonRouletteFxUntilTick = CurrentTick + 8; // ~0.4s visual rápido em paralelo

        var target = (primaryTarget is not null && primaryTarget.Hp > 0 && IsHostileToArchon(actor, primaryTarget))
            ? primaryTarget
            : FindNearestHostile(actor, body.Position, 14);
        var targetPos = target is not null && _grid.GetEntity(target.EntityId) is { } tb ? tb.Position : OffsetInFacing(body.Position, body.Facing, 4);

        var isOffensive = IsSkillConsideredOffensive(chosen);
        var isSummon = chosen.Effects.Any(e => e.Op == RealtimeEffectOpKind.SummonEntity);
        var isHealOrShield = chosen.Effects.Any(e => e.Op is RealtimeEffectOpKind.DirectHeal or RealtimeEffectOpKind.ShieldBarrier);

        if (isSummon)
        {
            SpawnArchonAnimalPathSummon(actor, body.Position, outbox);
        }
        else if (isOffensive && target is not null && !target.ArchonInviolableActive)
        {
            var elem = chosen.Effects.FirstOrDefault()?.Element ?? DamageElement.Astral;
            var dmg = ComputeArchonDivineDamage(actor, 4.8);
            ApplyArchonDamageRespectingTimeStop(actor, target, dmg, elem, outbox, bypassImmunities: true);
            if (chosen.Effects.Any(e => e.Op == RealtimeEffectOpKind.MovementControl))
                target.MovementLockedUntilTick = Math.Max(target.MovementLockedUntilTick, CurrentTick + 40);
        }
        else if (isHealOrShield || !isOffensive)
        {
            actor.Hp = actor.MaxHp;
            actor.PrimaryResource = actor.MaxPrimaryResource;
            actor.ShieldHp = Math.Max(actor.ShieldHp, 150_000);
            actor.ShieldUntilTick = Math.Max(actor.ShieldUntilTick, CurrentTick + 300);
            actor.ActiveSpeedEffectMultiplier = Math.Max(actor.ActiveSpeedEffectMultiplier, 1.5);
            actor.ActiveSpeedEffectUntilTick = Math.Max(actor.ActiveSpeedEffectUntilTick, CurrentTick + 200);
        }

        var vfx = !string.IsNullOrWhiteSpace(chosen.Visual.VfxAssetId) ? chosen.Visual.VfxAssetId : "vfx_archon_roulette_wheel";
        BroadcastToAoiPlayers(targetPos, new SkillCinematicVfxPacket(
            chosen.Id, vfx, null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, targetPos, target?.EntityId ?? actor.EntityId, 3.2f, 16), outbox);
        if (IsHumanPlayer(actor))
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Roleta do Destino: [{chosenName}] ({className}) executada instantaneamente!")));
    }

    // =========================================================================
    // SKILL 12 — VÉU DO INEXISTENTE (Invisibilidade REAL Server-Side AOI + IA)
    // =========================================================================
    private void ToggleArchonSkill12VeilOfNonexistence(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonTrueInvisibilityActive = !actor.ArchonTrueInvisibilityActive;
        if (actor.ArchonTrueInvisibilityActive)
        {
            // Remove imediatamente o Arconte de TODOS os outros clientes e limpa aggro de todas as criaturas/chefes!
            foreach (var other in _actors.Values)
            {
                if (other.EntityId == actor.EntityId) continue;
                if (other.LockedTargetEntityId == actor.EntityId)
                    other.LockedTargetEntityId = 0;
                if (IsHumanPlayer(other) && other.KnownAoiEntities.Remove(actor.EntityId))
                    outbox.Add(new OutboundEnvelope(other.EntityId, new EntityDespawnPacket(actor.EntityId)));
            }
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Veu do Inexistente LIGADO: invisibilidade real no servidor (imune a revelacao; atacar nao quebra).")));
        }
        else
        {
            BroadcastSpawnToNearbyPlayers(actor, body.Position, outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Veu do Inexistente DESLIGADO.")));
        }
    }

    // =========================================================================
    // SKILL 13 — VONTADE SOBERANA (Controle Mental de todas Criaturas, Chefes e Players na Tela)
    // =========================================================================
    private void ExecuteArchonSkill13SovereignWill(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        var victims = new List<LiveActorState>();
        foreach (var cand in _actors.Values)
        {
            if (cand.EntityId == actor.EntityId || cand.Hp <= 0 || cand.IsNpc || cand.IsTrainingDummy || cand.ArchonInviolableActive)
                continue;
            if (cand.IsSummon && cand.OwnerEntityId == actor.EntityId)
                continue;
            var cBody = _grid.GetEntity(cand.EntityId);
            if (cBody is null || !cBody.Position.IsSameFloor(body.Position) || cBody.Position.ChebyshevDistance2D(body.Position) > 12)
                continue;
            victims.Add(cand);
        }

        if (victims.Count < 2)
            return;

        for (var i = 0; i < victims.Count; i++)
        {
            var controlled = victims[i];
            var assigned = victims[(i + 1) % victims.Count];
            controlled.SovereignWillControllerEntityId = actor.EntityId;
            controlled.SovereignWillAssignedTargetId = assigned.EntityId;
            _archonSovereignControlledCount++;
            controlled.LockedTargetEntityId = assigned.EntityId;
            if (IsHumanPlayer(controlled))
            {
                controlled.Chase = ChaseMode.Chase;
                outbox.Add(new OutboundEnvelope(controlled.EntityId, new TargetLockSyncPacket(assigned.EntityId)));
                outbox.Add(new OutboundEnvelope(controlled.EntityId, new SystemLogMessagePacket(3, "SUA VONTADE PERTENCE AO ARCONTE!")));
            }
        }

        BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
            "arconte_vontade_soberana", "vfx_archon_sovereign_will", null,
            VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 5.0f, 22), outbox);
    }

    private void StepArchonSovereignWillControl(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        SnapshotActorsToBuffer();
        for (var i = 0; i < _tickActorBuffer.Count; i++)
        {
            var ctrl = _tickActorBuffer[i];
            if (!ctrl.IsUnderSovereignWill)
                continue;
            if (ctrl.Hp <= 0 || !_actors.ContainsKey(ctrl.EntityId))
            {
                ctrl.SovereignWillControllerEntityId = 0;
                ctrl.SovereignWillAssignedTargetId = 0;
                _archonSovereignControlledCount = Math.Max(0, _archonSovereignControlledCount - 1);
                continue;
            }

            if (!_actors.TryGetValue(ctrl.SovereignWillAssignedTargetId, out var target) || target.Hp <= 0 || !_actors.ContainsKey(target.EntityId))
            {
                // Alvo morreu -> controlado fica livre!
                ctrl.SovereignWillControllerEntityId = 0;
                ctrl.SovereignWillAssignedTargetId = 0;
                _archonSovereignControlledCount = Math.Max(0, _archonSovereignControlledCount - 1);
                if (IsHumanPlayer(ctrl))
                    outbox.Add(new OutboundEnvelope(ctrl.EntityId, new SystemLogMessagePacket(0, "Os fios da Vontade Soberana se romperam: voce esta livre.")));
                continue;
            }

            if (IsActorFrozenByArchonTimeStop(ctrl))
                continue;

            ctrl.LockedTargetEntityId = target.EntityId;
            var cBody = _grid.GetEntity(ctrl.EntityId);
            var tBody = _grid.GetEntity(target.EntityId);
            if (cBody is null || tBody is null || !cBody.Position.IsSameFloor(tBody.Position))
                continue;

            var dist = cBody.Position.ChebyshevDistance2D(tBody.Position);
            var range = Math.Max(1, ctrl.AutoAttackRangeSqm);
            if (dist > range)
            {
                TryStepToward(ctrl, tBody.Position, outbox);
            }
            else if (CurrentTick >= ctrl.NextAutoAttackTick)
            {
                ctrl.NextAutoAttackTick = CurrentTick + Math.Max(6UL, (ulong)ComputeEffectiveAutoAttackIntervalTicks(ctrl));
                var raw = Math.Max(20, ctrl.BaseAttackPower);
                ApplyDamage(ctrl, target, raw, DamageElement.Physical, outbox);
            }
        }
    }

    // =========================================================================
    // SKILL 14 — SENTENÇA ABSOLUTA (Todos Debuffs/DoTs no Máx 60s + Propagação 1->2->4->8 + Cancelamento)
    // =========================================================================
    private void ExecuteArchonSkill14AbsoluteSentence(LiveActorState actor, SpatialEntityBody body, LiveActorState? primaryTarget, List<OutboundEnvelope> outbox)
    {
        // Regra de cancelamento: se houver QUALQUER inimigo afetado pela Sentença do Arconte no mapa, cancela toda a cadeia!
        var activeVictims = _actors.Values.Where(a => a.AbsoluteSentenceOwnerEntityId == actor.EntityId && CurrentTick < a.AbsoluteSentenceUntilTick).ToList();
        if (activeVictims.Count > 0)
        {
            foreach (var v in activeVictims)
                ClearAbsoluteSentenceOnActor(v);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Sentenca Absoluta CANCELADA: correntes partidas em {activeVictims.Count} alvo(s).")));
            return;
        }

        var target = (primaryTarget is not null && primaryTarget.Hp > 0 && IsHostileToArchon(actor, primaryTarget))
            ? primaryTarget
            : FindNearestHostile(actor, body.Position, 14);
        if (target is null || target.ArchonInviolableActive || target.IsNpc || target.IsTrainingDummy)
            return;

        ApplyAbsoluteSentenceToTarget(actor, target, outbox);
    }

    private void ApplyAbsoluteSentenceToTarget(LiveActorState owner, LiveActorState target, List<OutboundEnvelope> outbox)
    {
        if (target.ArchonInviolableActive || target.IsNpc || target.IsTrainingDummy || target.Hp <= 0)
            return;

        const ulong sixtySecTicks = 1200; // 60s exatos
        target.AbsoluteSentenceOwnerEntityId = owner.EntityId;
        target.AbsoluteSentenceUntilTick = CurrentTick + sixtySecTicks;
        target.AbsoluteSentenceNextDotTick = CurrentTick + 10; // todos os DoTs pulsando a cada 0.5s!

        // Aplica todos os controles/reduções/vulnerabilidades no máximo (ignora imunidades/chefes)
        target.MovementLockedUntilTick = Math.Max(target.MovementLockedUntilTick, CurrentTick + sixtySecTicks);
        target.ZetsuSilencedUntilTick = Math.Max(target.ZetsuSilencedUntilTick, CurrentTick + sixtySecTicks);
        target.SensoryDeprivationUntilTick = Math.Max(target.SensoryDeprivationUntilTick, CurrentTick + sixtySecTicks);
        target.ActiveSpeedEffectMultiplier = 0.20;
        target.ActiveSpeedEffectUntilTick = Math.Max(target.ActiveSpeedEffectUntilTick, CurrentTick + sixtySecTicks);
        target.ForbidSelfHealFromVow = true;
        target.IncomingDamageVowMultiplier = Math.Max(target.IncomingDamageVowMultiplier, 2.5);

        if (_grid.GetEntity(target.EntityId) is { } tb)
        {
            BroadcastToAoiPlayers(tb.Position, new SkillCinematicVfxPacket(
                "arconte_sentenca_absoluta", "vfx_archon_absolute_sentence", null,
                VfxAnchorMode.CenterpieceWorld, VfxBlendMode.DualCoreAndGlow, tb.Position, tb.Position, target.EntityId, 3.4f, 20), outbox);
        }
    }

    private static void ClearAbsoluteSentenceOnActor(LiveActorState v)
    {
        v.AbsoluteSentenceOwnerEntityId = 0;
        v.AbsoluteSentenceUntilTick = 0;
        v.MovementLockedUntilTick = 0;
        v.ZetsuSilencedUntilTick = 0;
        v.SensoryDeprivationUntilTick = 0;
        v.ForbidSelfHealFromVow = false;
        v.IncomingDamageVowMultiplier = 1.0;
        v.ActiveSpeedEffectMultiplier = 1.0;
        v.ActiveSpeedEffectUntilTick = 0;
    }

    private void OnAbsoluteSentenceVictimDied(LiveActorState victim, TileCoord deathPos, List<OutboundEnvelope> outbox)
    {
        if (!victim.HasAbsoluteSentence(CurrentTick))
            return;

        var ownerId = victim.AbsoluteSentenceOwnerEntityId;
        victim.AbsoluteSentenceOwnerEntityId = 0;
        victim.AbsoluteSentenceUntilTick = 0;
        if (!_actors.TryGetValue(ownerId, out var owner))
            return;

        // Propagação exponencial: espalha na hora para os 2 inimigos vivos mais próximos ainda NÃO afetados!
        var nextTargets = _actors.Values
            .Where(cand => cand.EntityId != victim.EntityId && cand.Hp > 0 && !cand.HasAbsoluteSentence(CurrentTick) &&
                           !cand.ArchonInviolableActive && IsHostileToArchon(owner, cand) && !cand.IsTrainingDummy &&
                           _grid.GetEntity(cand.EntityId) is { } cb && cb.Position.IsSameFloor(deathPos))
            .OrderBy(cand => _grid.GetEntity(cand.EntityId)!.Position.ChebyshevDistance2D(deathPos))
            .Take(2)
            .ToList();

        foreach (var nt in nextTargets)
            ApplyAbsoluteSentenceToTarget(owner, nt, outbox);
    }

    // =========================================================================
    // SKILL 15 — HORIZONTE DE EVENTOS (Buraco Negro 60s, atração irrefreável + OHKO ao contato)
    // =========================================================================
    private void ExecuteArchonSkill15EventHorizon(LiveActorState actor, SpatialEntityBody body, UseSkillIntentPacket cast, LiveActorState? primaryTarget, List<OutboundEnvelope> outbox)
    {
        TileCoord center;
        if (cast.CrosshairTile is { } ch && ch.IsSameFloor(body.Position))
            center = ch;
        else if (primaryTarget is not null && _grid.GetEntity(primaryTarget.EntityId) is { } ptb && ptb.Position.IsSameFloor(body.Position))
            center = ptb.Position;
        else
            center = OffsetInFacing(body.Position, body.Facing, 4);

        // Teto seguro de até 8 buracos negros simultâneos por Arconte (substitui o mais antigo se exceder)
        var ownedHoles = _archonBlackHoles.Where(b => b.OwnerEntityId == actor.EntityId).OrderBy(b => b.StartedAtTick).ToList();
        if (ownedHoles.Count >= 8)
            _archonBlackHoles.Remove(ownedHoles[0]);

        var hole = new ActiveArchonBlackHole
        {
            HoleId = AllocateEntityId(),
            OwnerEntityId = actor.EntityId,
            Center = center,
            RadiusSqm = 14,
            StartedAtTick = CurrentTick,
            ExpiresAtTick = CurrentTick + 1200, // 60s
            NextPullTick = CurrentTick
        };
        _archonBlackHoles.Add(hole);
        BroadcastToAoiPlayers(center, new SkillCinematicVfxPacket(
            "arconte_horizonte_eventos", "vfx_archon_black_hole", null,
            VfxAnchorMode.CenterpieceWorld, VfxBlendMode.DualCoreAndGlow, center, center, 0, 4.5f, 30), outbox);
    }

    private void StepArchonBlackHoles(List<OutboundEnvelope> outbox)
    {
        for (var i = _archonBlackHoles.Count - 1; i >= 0; i--)
        {
            var bh = _archonBlackHoles[i];
            if (CurrentTick >= bh.ExpiresAtTick || !_actors.TryGetValue(bh.OwnerEntityId, out var owner))
            {
                _archonBlackHoles.RemoveAt(i);
                continue;
            }

            // Suga e destrói projéteis inimigos
            for (var o = _animeMovingOrbs.Count - 1; o >= 0; o--)
            {
                var orb = _animeMovingOrbs[o];
                if (orb.CasterEntityId != owner.EntityId &&
                    orb.CurrentTile.IsSameFloor(bh.Center) &&
                    orb.CurrentTile.ChebyshevDistance2D(bh.Center) <= bh.RadiusSqm)
                {
                    _animeMovingOrbs.RemoveAt(o);
                }
            }
            for (var p = _poraoProjectiles.Count - 1; p >= 0; p--)
            {
                var pr = _poraoProjectiles[p];
                if (pr.OwnerEntityId != owner.EntityId &&
                    pr.Z == bh.Center.Z &&
                    MathF.Abs(pr.X - bh.Center.X) <= bh.RadiusSqm &&
                    MathF.Abs(pr.Y - bh.Center.Y) <= bh.RadiusSqm)
                {
                    _poraoProjectiles.RemoveAt(p);
                }
            }

            if (CurrentTick < bh.NextPullTick)
                continue;
            bh.NextPullTick = CurrentTick + 4; // puxa continuamente a cada 200ms

            var hostiles = CollectHostilesInRadius(owner, bh.Center, bh.RadiusSqm);
            foreach (var h in hostiles)
            {
                if (h.ArchonInviolableActive || h.IsNpc || h.IsTrainingDummy || h.Hp <= 0)
                    continue;
                var hBody = _grid.GetEntity(h.EntityId);
                if (hBody is null) continue;

                var dist = hBody.Position.ChebyshevDistance2D(bh.Center);
                if (dist <= 1)
                {
                    // Morte instantânea ao contato (ignora vida, escudos, imortalidade, ressurreição e chefes)!
                    if (IsActorFrozenByArchonTimeStop(h))
                        AccumulateTimeStopDamage(owner, h, Math.Max(999_999, h.MaxHp * 5));
                    else
                        ForceKillByArchon(owner, h, outbox, ignoreResurrection: true);
                    continue;
                }

                // Puxa mais forte quanto mais perto do centro (2 passos se <= 4 SQMs, 1 passo se mais longe)
                var steps = dist <= 4 ? 2 : 1;
                for (var s = 0; s < steps; s++)
                {
                    var dx = Math.Sign(bh.Center.X - hBody.Position.X);
                    var dy = Math.Sign(bh.Center.Y - hBody.Position.Y);
                    var oldPull = hBody.Position;
                    var next = new TileCoord(hBody.Position.X + dx, hBody.Position.Y + dy, hBody.Position.Z);
                    if (_grid.TryTeleportEntity(h.EntityId, next))
                        BroadcastEntityTeleportSync(h, oldPull, next, outbox);
                    if (next.ChebyshevDistance2D(bh.Center) <= 1)
                    {
                        if (IsActorFrozenByArchonTimeStop(h))
                            AccumulateTimeStopDamage(owner, h, Math.Max(999_999, h.MaxHp * 5));
                        else
                            ForceKillByArchon(owner, h, outbox, ignoreResurrection: true);
                        break;
                    }
                }
            }
        }
    }

    // =========================================================================
    // SKILL 16 — CHAMA ETERNA (Aura Toggle + Fogo inextinguível +15%/s exponencial)
    // =========================================================================
    private void ToggleArchonSkill16EternalFlame(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonEternalFlameAuraActive = !actor.ArchonEternalFlameAuraActive;
        if (actor.ArchonEternalFlameAuraActive)
        {
            IgniteHostilesInEternalFlameAura(actor, body, outbox);
            if (IsHumanPlayer(actor))
                outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Chama Eterna LIGADA: todo inimigo na aura acende fogo inextinguivel (+15%/s sem teto)!")));
        }
        else if (IsHumanPlayer(actor))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Chama Eterna DESLIGADA (chamas ja acesas continuam queimando ate a morte!).")));
        }
    }

    private void IgniteHostilesInEternalFlameAura(LiveActorState owner, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        foreach (var h in CollectHostilesInRadius(owner, body.Position, 10))
        {
            if (h.HasEternalFlame || h.ArchonInviolableActive || h.IsNpc || h.IsTrainingDummy || h.Hp <= 0)
                continue;
            h.EternalFlameOwnerEntityId = owner.EntityId;
            h.EternalFlameStartedTick = CurrentTick;
            h.EternalFlameNextTick = CurrentTick + 20; // 1s
            h.EternalFlameCurrentDps = 12.0; // começa baixo e cresce +15%/s exponencialmente sem teto!
            if (_grid.GetEntity(h.EntityId) is { } hb)
            {
                BroadcastToAoiPlayers(hb.Position, new SkillCinematicVfxPacket(
                    "arconte_chama_eterna", "vfx_archon_eternal_flame", null,
                    VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, body.Position, hb.Position, h.EntityId, 2.2f, 14), outbox);
            }
        }
    }

    public byte ComputeEternalFlameVisualStage(LiveActorState actor)
    {
        if (!actor.HasEternalFlame) return 0;
        var elapsedSec = (CurrentTick >= actor.EternalFlameStartedTick ? CurrentTick - actor.EternalFlameStartedTick : 0UL) / 20.0;
        if (elapsedSec < 10.0) return 1; // Laranja
        if (elapsedSec < 22.0) return 2; // Vermelho intenso
        if (elapsedSec < 36.0) return 3; // Azul
        if (elapsedSec < 52.0) return 4; // Branco incandescente
        return 5; // Negro com bordas douradas
    }

    // =========================================================================
    // SKILL 17 — BÊNÇÃO DE TODOS OS PANTEÕES (5 minutos = 6000 ticks, renova ao reusar)
    // =========================================================================
    private void ExecuteArchonSkill17PantheonBlessing(LiveActorState actor, SpatialEntityBody body, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        const ulong fiveMinTicks = 6000;
        var until = CurrentTick + fiveMinTicks;
        actor.ArchonPantheonBlessingUntilTick = until;
        ApplyPantheonBlessingToActor(actor, until);

        // Aplica em TODAS as invocações atuais do Arconte (Criaturas Skill 4, Domínio Skill 6, Clones Skill 8, Roleta Skill 11, etc.)
        foreach (var other in _actors.Values)
        {
            if (other.IsSummon && other.OwnerEntityId == actor.EntityId && other.Hp > 0)
                ApplyPantheonBlessingToActor(other, until);
        }

        BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
            "arconte_bencao_panteoes", "vfx_archon_pantheon_blessing", null,
            VfxAnchorMode.SkyToGround, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 5.0f, 28), outbox);
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 0, ScreenFlashMode.GoldenImpactFlash, 380, 3, 220), outbox);
        if (IsHumanPlayer(actor))
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Bencao de Todos os Panteoes ATIVA por 5:00 em voce e todas as suas invocacoes!")));
    }

    private static void ApplyPantheonBlessingToActor(LiveActorState target, ulong untilTick)
    {
        target.ArchonPantheonBlessingUntilTick = untilTick;
        target.Hp = target.MaxHp;
        target.PrimaryResource = target.MaxPrimaryResource;
        target.ShieldHp = Math.Max(target.ShieldHp, Math.Max(200_000, target.MaxHp));
        target.ShieldUntilTick = Math.Max(target.ShieldUntilTick, untilTick);
        target.AnimeZoneUntilTick = Math.Max(target.AnimeZoneUntilTick, untilTick);
        target.AnimeOutputDamageMultiplier = Math.Max(target.AnimeOutputDamageMultiplier, 3.5);
        target.AnimeOutputDamageMultiplierUntilTick = Math.Max(target.AnimeOutputDamageMultiplierUntilTick, untilTick);
        target.ActiveSpeedEffectMultiplier = Math.Max(target.ActiveSpeedEffectMultiplier, 2.2);
        target.ActiveSpeedEffectUntilTick = Math.Max(target.ActiveSpeedEffectUntilTick, untilTick);
    }

    // =========================================================================
    // SKILL 18 — TEMPO ZERO (15s de parada de tempo global + dano acumulado)
    // =========================================================================
    private void ExecuteArchonSkill18TimeZero(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        WorldArchonTimeStopOwnerEntityId = actor.EntityId;
        WorldArchonTimeStopUntilTick = CurrentTick + 300; // 15s (renova ao reusar)
        BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
            "arconte_tempo_zero", "vfx_archon_time_zero", null,
            VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 6.0f, 24), outbox);
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 40, ScreenFlashMode.ArchonTimeStopMono, 420, 4, 240), outbox);
        if (IsHumanPlayer(actor))
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, "Tempo Zero ATIVO (15s): todo o mundo congelou! Danos acumulados explodirao ao retomar.")));
    }

    private void ReleaseArchonTimeStopAccumulatedDamage(List<OutboundEnvelope> outbox)
    {
        var owner = _actors.GetValueOrDefault(WorldArchonTimeStopOwnerEntityId);
        WorldArchonTimeStopOwnerEntityId = 0;
        WorldArchonTimeStopUntilTick = 0;

        SnapshotActorsToBuffer();
        for (var i = 0; i < _tickActorBuffer.Count; i++)
        {
            var victim = _tickActorBuffer[i];
            if (victim.TimeStopAccumulatedDamage <= 0 || victim.Hp <= 0 || !_actors.ContainsKey(victim.EntityId))
            {
                victim.TimeStopAccumulatedDamage = 0;
                victim.TimeStopAccumulatedAttackerId = 0;
                continue;
            }

            var dmg = victim.TimeStopAccumulatedDamage;
            var attacker = _actors.GetValueOrDefault(victim.TimeStopAccumulatedAttackerId) ?? owner ?? victim;
            victim.TimeStopAccumulatedDamage = 0;
            victim.TimeStopAccumulatedAttackerId = 0;

            if (victim.ArchonInviolableActive)
                continue;

            var vPos = _grid.GetEntity(victim.EntityId)?.Position ?? victim.HomeSpawn;
            victim.Hp = Math.Max(0, victim.Hp - dmg);
            if (victim.IsTrainingDummy && victim.Hp < 250_000)
                victim.Hp = victim.MaxHp;

            BroadcastToAoiPlayers(vPos, new CombatHitEventPacket(attacker.EntityId, victim.EntityId, vPos, dmg, false, true, (byte)DamageElement.Astral, victim.Hp, victim.MaxHp), outbox);
            if (IsHumanPlayer(victim))
                outbox.Add(new OutboundEnvelope(victim.EntityId, new VitalsAndCooldownDeltaPacket(victim.EntityId, victim.Hp, victim.MaxHp, victim.PrimaryResource, victim.MaxPrimaryResource, null, 0, null, 0)));
            if (victim.Hp <= 0)
                HandleActorDeath(attacker, victim, outbox);
        }
    }

    // =========================================================================
    // SKILL 19 — REVERSÃO (Volta 10s seletivamente a favor do Arconte)
    // =========================================================================
    private void ExecuteArchonSkill19TimeReversal(LiveActorState actor, SpatialEntityBody body, bool rewindSelfPosition, List<OutboundEnvelope> outbox)
    {
        var targetTick = CurrentTick > 200 ? CurrentTick - 200 : 0UL;
        actor.ArchonRewindFxUntilTick = CurrentTick + 12; // ~0.6s filtro sépia visual sem travar nada

        // 1. Revive aliados mortos nos últimos 10 segundos (mesmo que já tenham feito respawn automático no templo)!
        HashSet<ulong>? revivedAllyIds = null;
        for (var i = _archonRecentDeadAllies.Count - 1; i >= 0; i--)
        {
            var dead = _archonRecentDeadAllies[i];
            if (dead.DiedAtTick < targetTick)
            {
                _archonRecentDeadAllies.RemoveAt(i);
                continue;
            }
            if (_actors.TryGetValue(dead.EntityId, out var ally) && ally.EntityId != actor.EntityId && !IsHostileToArchon(actor, ally))
            {
                ally.Hp = Math.Min(ally.MaxHp, Math.Max(1, dead.HpBeforeDeath));
                ally.PrimaryResource = Math.Min(ally.MaxPrimaryResource, Math.Max(0, dead.ResourceBeforeDeath));
                CleanseAllDebuffsOnActor(ally);
                var oldAllyPos = _grid.GetEntity(ally.EntityId)?.Position ?? dead.Position;
                var destPos = _grid.TryTeleportEntity(ally.EntityId, dead.Position)
                    ? dead.Position
                    : (FindNearestFreeTileAround(dead.Position, 2) is { } altPos && _grid.TryTeleportEntity(ally.EntityId, altPos) ? altPos : oldAllyPos);
                if (destPos != oldAllyPos)
                {
                    _aoi.Upsert(ally.EntityId, destPos);
                    BroadcastEntityTeleportSync(ally, oldAllyPos, destPos, outbox);
                }
                if (IsHumanPlayer(ally))
                {
                    outbox.Add(new OutboundEnvelope(ally.EntityId, new VitalsAndCooldownDeltaPacket(ally.EntityId, ally.Hp, ally.MaxHp, ally.PrimaryResource, ally.MaxPrimaryResource, null, 0, null, 0)));
                    outbox.Add(new OutboundEnvelope(ally.EntityId, new SystemLogMessagePacket(0, "Reversao do Arconte trouxe voce de volta ao campo de batalha!")));
                }
                revivedAllyIds ??= [];
                revivedAllyIds.Add(ally.EntityId);
                _archonRecentDeadAllies.RemoveAt(i);
            }
        }

        // 2. Desfaz invocações inimigas criadas nos últimos 10 segundos!
        var enemyRecentSummons = _actors.Values
            .Where(s => s.IsSummon && s.OwnerEntityId != actor.EntityId && s.SummonCreatedAtTick >= targetTick)
            .ToList();
        foreach (var es in enemyRecentSummons)
            DespawnActor(es.EntityId, outbox);

        // 3. Reversão seletiva em cada ator vivo
        SnapshotActorsToBuffer();
        for (var i = 0; i < _tickActorBuffer.Count; i++)
        {
            var other = _tickActorBuffer[i];
            if (other.Hp <= 0 || other.IsNpc || !_actors.ContainsKey(other.EntityId))
                continue;
            if (revivedAllyIds is not null && revivedAllyIds.Contains(other.EntityId))
                continue;

            var snap = FindClosestRewindSnapshot(other, targetTick);
            if (other.EntityId == actor.EntityId)
            {
                if (rewindSelfPosition && snap.HasValue)
                {
                    var oldSelfPos = _grid.GetEntity(actor.EntityId)?.Position ?? body.Position;
                    if (_grid.TryTeleportEntity(actor.EntityId, snap.Value.Position))
                        BroadcastEntityTeleportSync(actor, oldSelfPos, snap.Value.Position, outbox);
                }
                continue;
            }

            if (IsHostileToArchon(actor, other))
            {
                if (other.ArchonInviolableActive) continue;
                // Desfaz tudo que foi BOM para o inimigo nos últimos 10s (curas, escudos, buffs, fuga/posição),
                // preservando TODO dano e debuffs aplicados pelo Arconte!
                if (snap.HasValue)
                {
                    if (other.Hp > snap.Value.Hp)
                        other.Hp = Math.Max(1, snap.Value.Hp);
                    if (other.ShieldHp > snap.Value.ShieldHp)
                        other.ShieldHp = snap.Value.ShieldHp;
                    var oldEnemyPos = _grid.GetEntity(other.EntityId)?.Position ?? snap.Value.Position;
                    var destPos = _grid.TryTeleportEntity(other.EntityId, snap.Value.Position)
                        ? snap.Value.Position
                        : (FindNearestFreeTileAround(snap.Value.Position, 2) is { } altPos && _grid.TryTeleportEntity(other.EntityId, altPos) ? altPos : oldEnemyPos);
                    if (destPos != oldEnemyPos)
                        BroadcastEntityTeleportSync(other, oldEnemyPos, destPos, outbox);
                }
                other.AnimeZoneUntilTick = 0;
                other.AnimeOutputDamageMultiplier = 1.0;
                other.ActiveSpeedEffectMultiplier = Math.Min(1.0, other.ActiveSpeedEffectMultiplier);
                // Skills usadas pelos inimigos entram em cooldown!
                other.GlobalCooldownUntilTick = Math.Max(other.GlobalCooldownUntilTick, CurrentTick + 100);
            }
            else if (IsHumanPlayer(other) || (other.IsSummon && other.OwnerEntityId == actor.EntityId))
            {
                // Aliados têm dano e debuffs dos últimos 10s desfeitos!
                if (snap.HasValue && other.Hp < snap.Value.Hp)
                    other.Hp = Math.Min(other.MaxHp, snap.Value.Hp);
                CleanseAllDebuffsOnActor(other);
            }
        }

        BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
            "arconte_reversao", "vfx_archon_time_reversal", null,
            VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 5.5f, 14), outbox);
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 0, ScreenFlashMode.ArchonRewindSepia, 520, 3, 240), outbox);
    }

    private static ArchonHistorySnapshot? FindClosestRewindSnapshot(LiveActorState actor, ulong targetTick)
    {
        if (actor.ArchonRewindHistory.Count == 0)
            return null;
        ArchonHistorySnapshot? best = null;
        foreach (var s in actor.ArchonRewindHistory)
        {
            best = s;
            if (s.Tick >= targetTick)
                break;
        }
        return best;
    }

    // =========================================================================
    // SKILL 20 — JUÍZO FINAL: BIG BANG (Aniquilação Instantânea do Mapa Inteiro!)
    // =========================================================================
    private void ExecuteArchonSkill20BigBang(LiveActorState actor, SpatialEntityBody body, List<OutboundEnvelope> outbox)
    {
        actor.ArchonBigBangFxUntilTick = CurrentTick + 44; // 2.2s sequência silêncio -> colapso -> clarão -> onda cósmica

        BroadcastToAoiPlayers(body.Position, new SkillCinematicVfxPacket(
            "arconte_juizo_final_big_bang", "vfx_archon_big_bang", null,
            VfxAnchorMode.FullDomainOverlay, VfxBlendMode.Additive, body.Position, body.Position, actor.EntityId, 8.0f, 44), outbox);
        BroadcastToAoiPlayers(body.Position, new CinematicImpactEventPacket(body.Position, 75, ScreenFlashMode.ArchonBigBangCollapse, 1600, 14, 700), outbox);

        // Mata TODOS os inimigos do mapa inteiro (monstros, elites, chefes, invocações inimigas e hostis PvP — inclusive fora da tela e em TODOS os andares Z no Mundo Infinito v3!),
        // concedendo 100% do XP e saque/ouro em lote (zero freeze por tempestade de pacotes!)
        var allActorsSnapshot = _actors.Values.ToList();
        var batch = new BigBangBatchContext { CasterEntityId = actor.EntityId };
        _activeBigBangBatch = batch;
        try
        {
            for (var i = 0; i < allActorsSnapshot.Count; i++)
            {
                var cand = allActorsSnapshot[i];
                if (cand.EntityId == actor.EntityId || cand.Hp <= 0 || cand.IsNpc || cand.IsTrainingDummy || cand.ArchonInviolableActive)
                    continue;
                if (!IsHostileToArchon(actor, cand))
                    continue;

                if (IsActorFrozenByArchonTimeStop(cand))
                {
                    AccumulateTimeStopDamage(actor, cand, Math.Max(999_999, cand.MaxHp * 10));
                }
                else
                {
                    ForceKillByArchon(actor, cand, outbox, ignoreResurrection: true);
                }
                batch.KilledCount++;
            }
        }
        finally
        {
            _activeBigBangBatch = null;
        }

        if (IsHumanPlayer(actor))
        {
            if (batch.TotalXp > 0)
                GrantPlayerXp(actor, (int)Math.Min(int.MaxValue / 2L, batch.TotalXp), outbox);
            if (batch.TotalItemsLooted > 0)
                TryAutoEquipBestItems(actor, _contentStore.Current, outbox);
            if (batch.TotalGold > 0 || batch.TotalItemsLooted > 0)
                SendInventorySync(actor, outbox);
            if (actor.LockedTargetEntityId != 0 && (!_actors.TryGetValue(actor.LockedTargetEntityId, out var curT) || curT.Hp <= 0))
            {
                actor.LockedTargetEntityId = 0;
                outbox.Add(new OutboundEnvelope(actor.EntityId, new TargetLockSyncPacket(0)));
            }
            var lootInfo = batch.TotalGold > 0 || batch.TotalItemsLooted > 0
                ? $" | +{batch.TotalXp} XP | +{batch.TotalGold} ouro | {batch.TotalItemsLooted} item(ns)"
                : (batch.TotalXp > 0 ? $" | +{batch.TotalXp} XP" : string.Empty);
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Juizo Final: Big Bang aniquilou {batch.KilledCount} inimigo(s) em todo o mapa{lootInfo}!")));
        }
    }

    // =========================================================================
    // TICK LOOP 20 Hz DO ARCONTE DA ORIGEM (Skills 1–20 + Histórico + Sincronização)
    // =========================================================================
    private void StepArchonOriginSystems(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        // Fast-path O(1): quando nenhum Arconte da Origem existe/ativou sistemas neste mundo, custo = 0 ns!
        if (!_archonSystemEverActivated)
            return;

        _archonTransientPulses.Clear();

        // 0. Verifica fim do Tempo Zero e libera todos os danos acumulados de uma vez!
        if (WorldArchonTimeStopOwnerEntityId != 0 && CurrentTick >= WorldArchonTimeStopUntilTick)
            ReleaseArchonTimeStopAccumulatedDamage(outbox);

        // 1. Grava histórico de 10 segundos (200 ticks) a cada 5 ticks (0.25s) apenas para jogadores e entidades próximas de algum Arconte (O(viewport), zero freeze em mundo infinito!)
        if (CurrentTick % 5 == 0)
        {
            var recorded = new HashSet<ulong>();
            foreach (var archon in _actors.Values)
            {
                if (!IsHumanPlayer(archon) || !HasArchonIdentity(archon))
                    continue;
                var ab = _grid.GetEntity(archon.EntityId);
                if (ab is null) continue;

                void RecordSnap(LiveActorState ent, SpatialEntityBody eb)
                {
                    if (!recorded.Add(ent.EntityId)) return;
                    while (ent.ArchonRewindHistory.Count >= 42)
                        ent.ArchonRewindHistory.Dequeue();
                    ent.ArchonRewindHistory.Enqueue(new ArchonHistorySnapshot(
                        CurrentTick, eb.Position, eb.Facing, ent.Hp, ent.ShieldHp, ent.PrimaryResource, ent.Hp > 0));
                }

                RecordSnap(archon, ab);
                foreach (var nearId in _aoi.QueryViewport(ab.Position, 26, 26))
                {
                    if (_actors.TryGetValue(nearId, out var near) && !near.IsNpc && _grid.GetEntity(nearId) is { } nb)
                        RecordSnap(near, nb);
                }
            }
            if (_archonRecentDeadAllies.Count > 0 && CurrentTick > 220)
                _archonRecentDeadAllies.RemoveAll(r => r.DiedAtTick < CurrentTick - 220);
        }

        // 2. Processa toggles e efeitos periódicos por ator
        SnapshotActorsToBuffer();
        for (var i = 0; i < _tickActorBuffer.Count; i++)
        {
            var actor = _tickActorBuffer[i];
            if (actor.Hp <= 0 || !_actors.ContainsKey(actor.EntityId))
                continue;
            var body = _grid.GetEntity(actor.EntityId);
            if (body is null)
                continue;

            // Skill 1: Fonte Inesgotável mantém HP/Mana sempre no máximo e limpa qualquer redução de atributo
            if (actor.ArchonInfiniteStatsActive)
            {
                actor.Hp = actor.MaxHp;
                actor.PrimaryResource = actor.MaxPrimaryResource;
            }

            // Skill 9: Salva último ponto seguro e devolve se pisar em zona letal/lava
            if (actor.ArchonInviolableActive)
            {
                var terr = _grid.GetTerrain(body.Position);
                if (terr == TerrainTileKind.Lava && actor.ArchonLastSafePosition is { } safePos && _grid.IsWalkableTerrain(safePos))
                {
                    var oldLavaPos = body.Position;
                    if (_grid.TryTeleportEntity(actor.EntityId, safePos))
                        BroadcastEntityTeleportSync(actor, oldLavaPos, safePos, outbox);
                }
                else if (terr != TerrainTileKind.Lava && _grid.IsWalkableTerrain(body.Position))
                {
                    actor.ArchonLastSafePosition = body.Position;
                }
                CleanseAllDebuffsOnActor(actor);
            }

            // Skill 2: Decreto de Submissão (aura contínua tela inteira)
            if (actor.ArchonSubmissionAuraActive)
                ApplySubmissionDecreePulse(actor, body, outbox, announceBoom: false);

            // Skill 3: 9 Gudōdama auto-ofensivas/defensivas
            if (actor.ArchonSixPathsActive && CurrentTick >= actor.ArchonGudodamaNextTick)
            {
                actor.ArchonGudodamaNextTick = CurrentTick + 10; // a cada 0.5s
                // Intercepta projéteis inimigos automaticamente
                for (var o = _animeMovingOrbs.Count - 1; o >= 0; o--)
                {
                    if (_animeMovingOrbs[o].CasterEntityId != actor.EntityId &&
                        _animeMovingOrbs[o].CurrentTile.IsSameFloor(body.Position) &&
                        _animeMovingOrbs[o].CurrentTile.ChebyshevDistance2D(body.Position) <= 4)
                    {
                        _animeMovingOrbs.RemoveAt(o);
                    }
                }
                for (var p = _poraoProjectiles.Count - 1; p >= 0; p--)
                {
                    var pr = _poraoProjectiles[p];
                    if (pr.OwnerEntityId != actor.EntityId &&
                        pr.Z == body.Position.Z &&
                        MathF.Abs(pr.X - body.Position.X) <= 4 &&
                        MathF.Abs(pr.Y - body.Position.Y) <= 4)
                    {
                        _poraoProjectiles.RemoveAt(p);
                    }
                }
                // Ataca inimigos próximos com as 9 esferas negras
                var nearHostiles = CollectHostilesInRadius(actor, body.Position, 7);
                if (nearHostiles.Count > 0)
                {
                    var gdmg = ComputeArchonDivineDamage(actor, 2.8);
                    foreach (var nh in nearHostiles.Take(3))
                    {
                        if (nh.ArchonInviolableActive) continue;
                        nh.ShieldHp = 0; // anula qualquer técnica/escudo
                        ApplyArchonDamageRespectingTimeStop(actor, nh, gdmg, DamageElement.Umbral, outbox, bypassImmunities: true);
                    }
                }
            }

            // Skill 4: Habilidades únicas das 25 Criaturas Colossais
            if (actor.IsArchonCreationCreature)
                StepArchonCreationCreatureAbility(actor, body, outbox);

            // Skill 10: Chuva de Dragões Celestiais (Dragon Dive contínua)
            if (actor.ArchonDragonDiveActive && CurrentTick >= actor.ArchonDragonDiveNextTick)
            {
                actor.ArchonDragonDiveNextTick = CurrentTick + 6; // a cada 0.3s
                var targets = CollectHostilesInRadius(actor, body.Position, 12);
                var ddmg = ComputeArchonDivineDamage(actor, 3.0);
                foreach (var t in targets.Take(6))
                {
                    if (t.ArchonInviolableActive) continue;
                    var tp = _grid.GetEntity(t.EntityId)?.Position ?? body.Position;
                    _archonTransientPulses.Add(new ArchonCalamityPulseWireEntry(10, body.Position, tp, 0.5f, "#FACC15"));
                    ApplyArchonDamageRespectingTimeStop(actor, t, ddmg, DamageElement.Radiant, outbox, bypassImmunities: true);
                }
            }

            // Skill 14: Sentença Absoluta — todos os DoTs no máximo a cada 0.5s
            if (actor.HasAbsoluteSentence(CurrentTick) && CurrentTick >= actor.AbsoluteSentenceNextDotTick)
            {
                actor.AbsoluteSentenceNextDotTick = CurrentTick + 10;
                if (!actor.ArchonInviolableActive)
                {
                    var owner = _actors.GetValueOrDefault(actor.AbsoluteSentenceOwnerEntityId) ?? actor;
                    var dotDmg = Math.Max(150, (int)Math.Round(actor.MaxHp * 0.045));
                    ApplyArchonDamageRespectingTimeStop(owner, actor, dotDmg, DamageElement.Corrosive, outbox, bypassImmunities: true);
                }
            }
            else if (actor.AbsoluteSentenceOwnerEntityId != 0 && CurrentTick >= actor.AbsoluteSentenceUntilTick)
            {
                ClearAbsoluteSentenceOnActor(actor);
            }

            // Skill 16: Aura de Chama Eterna ignita inimigos próximos
            if (actor.ArchonEternalFlameAuraActive && CurrentTick % 5 == 0)
                IgniteHostilesInEternalFlameAura(actor, body, outbox);

            // Skill 16: Chama Eterna inextinguível (+15%/s exponencial sem teto até matar!)
            if (actor.HasEternalFlame && CurrentTick >= actor.EternalFlameNextTick)
            {
                actor.EternalFlameNextTick = CurrentTick + 20; // 1s
                if (!actor.ArchonInviolableActive && actor.Hp > 0)
                {
                    var owner = _actors.GetValueOrDefault(actor.EternalFlameOwnerEntityId) ?? actor;
                    var flameDmg = (int)Math.Clamp(Math.Round(actor.EternalFlameCurrentDps), 1.0, int.MaxValue / 2.0);
                    actor.EternalFlameCurrentDps = Math.Min(1e12, actor.EternalFlameCurrentDps * 1.15);
                    ApplyArchonDamageRespectingTimeStop(owner, actor, flameDmg, DamageElement.Thermal, outbox, bypassImmunities: true);
                }
            }
        }

        // 3. Processa subsistemas globais do Arconte (somente quando ativos)
        if (_archonInfectedCount > 0 || _archonMyceliumNests.Count > 0)
            StepArchonMyceliumEcosystem(content, outbox);
        if (_archonPantheonDomains.Count > 0)
            StepArchonPantheonDomains(content, outbox);
        if (_archonHeavensJudgments.Count > 0)
            StepArchonHeavensJudgments(outbox);
        if (_archonBlackHoles.Count > 0)
            StepArchonBlackHoles(outbox);
        if (_archonSovereignControlledCount > 0)
            StepArchonSovereignWillControl(content, outbox);

        // 4. Sincroniza pacote ArchonWorldStateSync (0xAF) para clientes humanos relevantes (a cada 4 ticks = 5 Hz)
        if (CurrentTick % 4 == 0)
            BroadcastArchonWorldStateSync(outbox);
    }

    private void BroadcastArchonWorldStateSync(List<OutboundEnvelope> outbox)
    {
        var hasGlobalActivity = IsWorldArchonTimeStopActive ||
            _archonBlackHoles.Count > 0 ||
            _archonMyceliumNests.Count > 0 ||
            _archonTransientPulses.Count > 0 ||
            _archonHeavensJudgments.Count > 0 ||
            _archonPantheonDomains.Count > 0;

        foreach (var viewer in _actors.Values)
        {
            if (!IsHumanPlayer(viewer) || viewer.Hp <= 0)
                continue;
            var vBody = _grid.GetEntity(viewer.EntityId);
            if (vBody is null) continue;

            var viewerIsArchon = HasArchonIdentity(viewer);
            var viewerRelevant = hasGlobalActivity || viewerIsArchon || viewer.IsUnderSovereignWill ||
                viewer.ArchonBigBangFxUntilTick > CurrentTick || viewer.ArchonRewindFxUntilTick > CurrentTick;
            if (!viewerRelevant)
                continue;

            var bhs = new List<ArchonBlackHoleWireEntry>();
            foreach (var bh in _archonBlackHoles)
            {
                if (bh.Center.IsSameFloor(vBody.Position) && bh.Center.ChebyshevDistance2D(vBody.Position) <= 20)
                {
                    var remMs = bh.ExpiresAtTick > CurrentTick ? (uint)((bh.ExpiresAtTick - CurrentTick) * SimClock.TickDurationMs) : 0u;
                    bhs.Add(new ArchonBlackHoleWireEntry(bh.HoleId, bh.Center, (byte)bh.RadiusSqm, remMs));
                }
            }

            var nests = new List<ArchonMyceliumNestWireEntry>();
            foreach (var mn in _archonMyceliumNests.Values)
            {
                if (mn.Position.IsSameFloor(vBody.Position) && mn.Position.ChebyshevDistance2D(vBody.Position) <= 18)
                    nests.Add(new ArchonMyceliumNestWireEntry(mn.Position, mn.Stage));
            }

            var marks = new List<ArchonEntityMarkWireEntry>();
            foreach (var entId in _aoi.QueryViewport(vBody.Position, halfWidthSqm: 18, halfHeightSqm: 18))
            {
                if (!_actors.TryGetValue(entId, out var ent) || ent.Hp <= 0) continue;
                if (ent.EntityId != viewer.EntityId && !CanObserverPerceiveActor(viewer, ent))
                    continue;
                var eb = _grid.GetEntity(ent.EntityId);
                if (eb is null || !eb.Position.IsSameFloor(vBody.Position))
                    continue;

                ArchonEntityMarkFlags flags = ArchonEntityMarkFlags.None;
                if (IsActorKneelingBySubmission(ent)) flags |= ArchonEntityMarkFlags.Kneeling;
                if (ent.IsMyceliumInfected) flags |= ArchonEntityMarkFlags.MyceliumInfected;
                if (ent.IsUnderSovereignWill) flags |= ArchonEntityMarkFlags.SovereignWillControlled;
                if (ent.HasAbsoluteSentence(CurrentTick)) flags |= ArchonEntityMarkFlags.AbsoluteSentence;
                if (viewer.ArchonSixPathsActive && IsHostileToArchon(viewer, ent)) flags |= ArchonEntityMarkFlags.HostileIntentOutline;
                if (HasArchonIdentity(ent)) flags |= ArchonEntityMarkFlags.ArchonIdentityActive;
                if (ent.IsArchonCreationCreature) flags |= ArchonEntityMarkFlags.CreationCreature;
                if (ent.IsArchonReflectionClone) flags |= ArchonEntityMarkFlags.ReflectionClone;
                if (ent.ArchonInviolableActive) flags |= ArchonEntityMarkFlags.InviolableFilm;
                if (ent.ArchonSixPathsActive) flags |= ArchonEntityMarkFlags.SixPathsActive;
                if (ent.ArchonInfiniteStatsActive) flags |= ArchonEntityMarkFlags.InfiniteSourceActive;
                if (CurrentTick < ent.ArchonPantheonBlessingUntilTick) flags |= ArchonEntityMarkFlags.PantheonBlessed;

                var flameStage = ComputeEternalFlameVisualStage(ent);
                var sentSec = ent.HasAbsoluteSentence(CurrentTick)
                    ? (ushort)Math.Min(ushort.MaxValue, (ent.AbsoluteSentenceUntilTick - CurrentTick) / 20UL)
                    : (ushort)0;

                if (flags != ArchonEntityMarkFlags.None || flameStage > 0 || ent.TimeStopAccumulatedDamage > 0)
                {
                    marks.Add(new ArchonEntityMarkWireEntry(
                        ent.EntityId,
                        (ushort)flags,
                        ent.SovereignWillAssignedTargetId,
                        flameStage,
                        sentSec,
                        ent.TimeStopAccumulatedDamage,
                        ent.ArchonEmblemLabel,
                        ent.ArchonAccentHex));
                }
            }

            var blessMs = viewer.ArchonPantheonBlessingUntilTick > CurrentTick
                ? (uint)((viewer.ArchonPantheonBlessingUntilTick - CurrentTick) * SimClock.TickDurationMs)
                : 0u;
            var tsMs = IsWorldArchonTimeStopActive
                ? (uint)((WorldArchonTimeStopUntilTick - CurrentTick) * SimClock.TickDurationMs)
                : 0u;
            var rMs = viewer.ArchonRouletteFxUntilTick > CurrentTick
                ? (uint)((viewer.ArchonRouletteFxUntilTick - CurrentTick) * SimClock.TickDurationMs)
                : 0u;
            var bbMs = viewer.ArchonBigBangFxUntilTick > CurrentTick
                ? (uint)((viewer.ArchonBigBangFxUntilTick - CurrentTick) * SimClock.TickDurationMs)
                : 0u;
            var rwMs = viewer.ArchonRewindFxUntilTick > CurrentTick
                ? (uint)((viewer.ArchonRewindFxUntilTick - CurrentTick) * SimClock.TickDurationMs)
                : 0u;

            outbox.Add(new OutboundEnvelope(viewer.EntityId, new ArchonWorldStateSyncPacket(
                viewerIsArchon,
                viewer.ArchonInfiniteStatsActive,
                viewer.ArchonTrueInvisibilityActive,
                viewer.ArchonSixPathsActive,
                viewer.ArchonInviolableActive,
                viewer.ArchonSubmissionAuraActive,
                viewer.ArchonDragonDiveActive,
                viewer.ArchonEternalFlameAuraActive,
                blessMs,
                tsMs,
                WorldArchonTimeStopOwnerEntityId,
                viewer.IsUnderSovereignWill,
                viewer.SovereignWillAssignedTargetId,
                rMs > 0 ? viewer.ArchonRouletteSkillName : null,
                rMs > 0 ? viewer.ArchonRouletteClassName : null,
                rMs,
                bbMs,
                rwMs,
                bhs,
                nests,
                marks,
                [.. _archonTransientPulses])));
        }
    }

    // =========================================================================
    // HELPERS AUXILIARES DETERMINÍSTICOS
    // =========================================================================
    private bool IsHostileToArchon(LiveActorState archon, LiveActorState other)
    {
        if (other.EntityId == archon.EntityId || other.Hp <= 0 || other.IsNpc)
            return false;
        if (other.IsSummon && other.OwnerEntityId == archon.EntityId)
            return false;
        if (other.MyceliumOwnerEntityId == archon.EntityId)
            return false;
        if (other.IsMonster)
            return true;
        if (other.IsSummon && other.OwnerEntityId != archon.EntityId)
            return true;
        if (IsHumanPlayer(other) && IsHumanPlayer(archon))
        {
            if (!string.IsNullOrEmpty(archon.PartyId) && archon.PartyId == other.PartyId)
                return false;
            return _contentStore.Current.PvpRules.Enabled;
        }
        return false;
    }

    private void ClearAllArchonEffectsForOwner(LiveActorState actor, List<OutboundEnvelope> outbox)
    {
        var wasInvisible = actor.ArchonTrueInvisibilityActive;
        var hadSubmission = actor.ArchonSubmissionAuraActive;

        actor.ArchonInfiniteStatsActive = false;
        actor.ArchonSubmissionAuraActive = false;
        actor.ArchonSixPathsActive = false;
        actor.ArchonInviolableActive = false;
        actor.ArchonDragonDiveActive = false;
        actor.ArchonTrueInvisibilityActive = false;
        actor.ArchonEternalFlameAuraActive = false;
        actor.ArchonPantheonBlessingUntilTick = 0;
        actor.ArchonPretaAbsorbUntilTick = 0;
        actor.ArchonGudodamaNextTick = 0;
        actor.ArchonDragonDiveNextTick = 0;
        actor.ArchonRouletteSkillName = null;
        actor.ArchonRouletteClassName = null;
        actor.ArchonRouletteFxUntilTick = 0;
        actor.ArchonBigBangFxUntilTick = 0;
        actor.ArchonRewindFxUntilTick = 0;

        if (hadSubmission)
        {
            foreach (var other in _actors.Values)
            {
                if (other.ForcedKneelOwnerEntityId == actor.EntityId)
                {
                    other.ForcedKneelUntilTick = 0;
                    other.ForcedKneelOwnerEntityId = 0;
                }
            }
        }

        if (wasInvisible && _grid.GetEntity(actor.EntityId) is { } aBody)
            BroadcastSpawnToNearbyPlayers(actor, aBody.Position, outbox);

        // Cancela Micélio Primordial, Buracos Negros, Juízo dos Céus, Domínio Panteão, Sentença Absoluta, Vontade Soberana e Tempo Zero do dono
        if (_actors.Values.Any(a => a.MyceliumOwnerEntityId == actor.EntityId) ||
            _archonMyceliumNests.Values.Any(n => n.OwnerEntityId == actor.EntityId))
        {
            var infected = _actors.Values.Where(a => a.MyceliumOwnerEntityId == actor.EntityId).ToList();
            foreach (var inf in infected)
            {
                if (inf.IsMyceliumReproducedClone)
                    DespawnActor(inf.EntityId, outbox);
                else
                {
                    inf.MyceliumOwnerEntityId = 0;
                    if (_grid.GetEntity(inf.EntityId) is { } ib)
                        ib.OwnerEntityId = 0;
                }
            }
            foreach (var k in _archonMyceliumNests.Where(kv => kv.Value.OwnerEntityId == actor.EntityId).Select(kv => kv.Key).ToList())
                _archonMyceliumNests.Remove(k);
            _archonMyceliumBiomass.Remove(actor.EntityId);
            _archonInfectedCount = _actors.Values.Count(a => a.IsMyceliumInfected && a.Hp > 0);
        }

        _archonBlackHoles.RemoveAll(bh => bh.OwnerEntityId == actor.EntityId);
        _archonHeavensJudgments.RemoveAll(hj => hj.OwnerEntityId == actor.EntityId);
        if (_archonPantheonDomains.Remove(actor.EntityId))
            DespawnSummonsBoundToDomain(actor.EntityId, "arconte_dominio_panteao", outbox);

        foreach (var other in _actors.Values)
        {
            if (other.AbsoluteSentenceOwnerEntityId == actor.EntityId)
                ClearAbsoluteSentenceOnActor(other);
            if (other.SovereignWillControllerEntityId == actor.EntityId)
            {
                other.SovereignWillControllerEntityId = 0;
                other.SovereignWillAssignedTargetId = 0;
                _archonSovereignControlledCount = Math.Max(0, _archonSovereignControlledCount - 1);
            }
        }

        if (WorldArchonTimeStopOwnerEntityId == actor.EntityId)
        {
            WorldArchonTimeStopOwnerEntityId = 0;
            WorldArchonTimeStopUntilTick = 0;
        }
    }

    private LiveActorState? FindNearestHostile(LiveActorState archon, TileCoord origin, int radiusSqm)
    {
        LiveActorState? best = null;
        var bestDist = int.MaxValue;
        foreach (var candId in _aoi.QueryViewport(origin, radiusSqm + 1, radiusSqm + 1))
        {
            if (!_actors.TryGetValue(candId, out var cand) || !IsHostileToArchon(archon, cand)) continue;
            var cb = _grid.GetEntity(cand.EntityId);
            if (cb is null || !cb.Position.IsSameFloor(origin)) continue;
            var d = cb.Position.ChebyshevDistance2D(origin);
            if (d <= radiusSqm && d < bestDist)
            {
                bestDist = d;
                best = cand;
            }
        }
        return best;
    }

    private LiveActorState? FindNearestNonInfectedTarget(LiveActorState owner, TileCoord origin)
    {
        LiveActorState? best = null;
        var bestDist = int.MaxValue;
        foreach (var cand in _actors.Values)
        {
            if (cand.IsMyceliumInfected || !IsHostileToArchon(owner, cand) || cand.IsTrainingDummy) continue;
            var cb = _grid.GetEntity(cand.EntityId);
            if (cb is null || !cb.Position.IsSameFloor(origin)) continue;
            var d = cb.Position.ChebyshevDistance2D(origin);
            if (d < bestDist)
            {
                bestDist = d;
                best = cand;
            }
        }
        return best;
    }

    private LiveActorState? FindNearestNonInfectedTargetAnyFloor(LiveActorState owner, TileCoord origin)
    {
        LiveActorState? best = null;
        var bestScore = int.MaxValue;
        foreach (var cand in _actors.Values)
        {
            if (cand.IsMyceliumInfected || !IsHostileToArchon(owner, cand) || cand.IsTrainingDummy) continue;
            var cb = _grid.GetEntity(cand.EntityId);
            if (cb is null || cb.Position.IsSameFloor(origin)) continue;
            var d = cb.Position.ChebyshevDistance2D(origin);
            var dz = Math.Abs(cb.Position.Z - origin.Z);
            var score = d + (dz * 12);
            if (score < bestScore)
            {
                bestScore = score;
                best = cand;
            }
        }
        return best;
    }

    private TileCoord? FindNearestStairTile(TileCoord origin, bool wantUp)
    {
        TileCoord? best = null;
        var bestDist = int.MaxValue;
        // O(K) sobre o índice de escadas do andar Z no WorldGrid3D — zero freeze e alcance infinito!
        foreach (var tc in _grid.GetFloorTransitionTiles(origin.Z))
        {
            var terr = _grid.GetTerrain(tc);
            var matches = wantUp
                ? terr is TerrainTileKind.StairsUp or TerrainTileKind.RopeSpotUp or TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest
                : terr is TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown;
            if (!matches) continue;
            var d = tc.ChebyshevDistance2D(origin);
            if (d < bestDist)
            {
                bestDist = d;
                best = tc;
            }
        }
        return best;
    }

    private void StepMyceliumSmartToward(LiveActorState inf, SpatialEntityBody iBody, TileCoord finalGoal, int stopRangeSqm, List<OutboundEnvelope> outbox)
    {
        var start = iBody.Position;
        var dist = start.ChebyshevDistance2D(finalGoal);

        // Para alvos muito distantes (> 48 SQMs), projeta um waypoint intermediário alcançável ao longo do vetor
        // para que o A* navegue suavemente ao redor de paredes, rios e construções pelo mapa inteiro!
        var stepGoal = finalGoal;
        var effStop = stopRangeSqm;
        if (dist > 48)
        {
            var ratio = 40.0 / dist;
            var wx = start.X + (int)Math.Round((finalGoal.X - start.X) * ratio);
            var wy = start.Y + (int)Math.Round((finalGoal.Y - start.Y) * ratio);
            var candidate = new TileCoord(wx, wy, start.Z);
            stepGoal = _grid.IsWalkableTerrain(candidate)
                ? candidate
                : (FindNearestFreeTileAround(candidate, 5) ?? finalGoal);
            effStop = 2;
        }

        var moved = TryStepToward(inf, stepGoal, outbox, stopRangeSqm: effStop);
        if (!moved)
        {
            // Desvio inteligente de obstáculos (wall-slide sem voltar para o tile anterior)
            GridDirection? bestDetour = null;
            var bestScore = int.MaxValue;
            foreach (var dir in new[] { GridDirection.North, GridDirection.South, GridDirection.East, GridDirection.West, GridDirection.NorthEast, GridDirection.NorthWest, GridDirection.SouthEast, GridDirection.SouthWest })
            {
                if (!_grid.CanStepBetween(iBody, start, dir, out var next))
                    continue;
                if (_grid.IsProtectionZone(next) && !_grid.IsProtectionZone(start))
                    continue;
                if (next == inf.MyceliumLastStepPos && inf.MyceliumStuckSteps < 2)
                    continue;
                var nd = next.ChebyshevDistance2D(finalGoal);
                var score = (nd * 10) + (dir.IsDiagonal() ? 3 : 0);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDetour = dir;
                }
            }
            if (bestDetour.HasValue)
                moved = HandleMoveIntent(inf, bestDetour.Value, outbox);
        }

        if (moved)
        {
            inf.MyceliumLastStepPos = start;
            inf.MyceliumStuckSteps = 0;
        }
        else
        {
            inf.MyceliumStuckSteps++;
            inf.CachedChasePath.Clear();
            inf.CachedChasePathIndex = 0;
            inf.NextAStarRetryTick = 0;
        }
    }

    private void TryTransitMyceliumAcrossFloor(LiveActorState inf, SpatialEntityBody iBody, TileCoord stairTile, bool goingUp, List<OutboundEnvelope> outbox)
    {
        var rawNextZ = goingUp ? iBody.Position.Z + 1 : iBody.Position.Z - 1;
        if (rawNextZ < WorldGrid3D.MinZ || rawNextZ > WorldGrid3D.MaxZ)
            return;

        var nextZ = (sbyte)rawNextZ;
        var preferredLanding = new TileCoord(stairTile.X, stairTile.Y + 1, nextZ);
        if (IsInfiniteWorldV3Enabled)
            EnsureRegionsAroundTileLoadedLocked(preferredLanding, outbox);

        TileCoord? freeDest = null;
        if (_grid.IsWalkableTerrain(preferredLanding) && !_grid.GetOccupyingEntityId(preferredLanding).HasValue)
            freeDest = preferredLanding;
        else
            freeDest = FindNearestFreeTileAround(new TileCoord(stairTile.X, stairTile.Y, nextZ), 3);

        if (!freeDest.HasValue)
            return;

        var oldZ = iBody.Position.Z;
        if (!_grid.TryTeleportEntity(inf.EntityId, freeDest.Value))
            return;

        UnregisterActorFromFastIndexesLocked(inf, oldZ);
        RegisterActorInFastIndexesLocked(inf, freeDest.Value.Z);
        iBody.NextStepAllowedTick = CurrentTick + 4;
        inf.CachedChasePath.Clear();
        inf.CachedChasePathIndex = 0;
        _aoi.Upsert(inf.EntityId, freeDest.Value);
        // Remove da visão dos jogadores do andar antigo e exibe para quem está no novo andar!
        foreach (var obs in _actors.Values)
        {
            if (IsHumanPlayer(obs) && obs.KnownAoiEntities.Remove(inf.EntityId))
                outbox.Add(new OutboundEnvelope(obs.EntityId, new EntityDespawnPacket(inf.EntityId)));
        }
        BroadcastSpawnToNearbyPlayers(inf, freeDest.Value, outbox);
    }

    private List<LiveActorState> CollectHostilesInRadius(LiveActorState archon, TileCoord center, int radiusSqm)
    {
        var list = new List<LiveActorState>();
        foreach (var candId in _aoi.QueryViewport(center, radiusSqm + 1, radiusSqm + 1))
        {
            if (!_actors.TryGetValue(candId, out var cand) || !IsHostileToArchon(archon, cand)) continue;
            var cb = _grid.GetEntity(cand.EntityId);
            if (cb is null || !cb.Position.IsSameFloor(center)) continue;
            if (cb.Position.ChebyshevDistance2D(center) <= radiusSqm)
                list.Add(cand);
        }
        return list;
    }

    private int ComputeArchonDivineDamage(LiveActorState actor, double scale)
    {
        var baseAtk = actor.ArchonInfiniteStatsActive
            ? ArchonCapAttackPower
            : Math.Max(500, actor.BaseAttackPower);
        var mult = CurrentTick < actor.ArchonPantheonBlessingUntilTick ? 2.5 : 1.0;
        return (int)Math.Min(int.MaxValue / 4L, Math.Max(100L, (long)Math.Round(baseAtk * scale * mult)));
    }

    private void ApplyArchonDamageRespectingTimeStop(
        LiveActorState attacker,
        LiveActorState target,
        int damage,
        DamageElement element,
        List<OutboundEnvelope> outbox,
        bool bypassImmunities)
    {
        if (target.ArchonInviolableActive || target.IsNpc || target.Hp <= 0)
            return;

        if (IsActorFrozenByArchonTimeStop(target))
        {
            AccumulateTimeStopDamage(attacker, target, damage);
            return;
        }

        ApplyDamage(
            attacker,
            target,
            damage,
            element,
            outbox,
            allowParry: !bypassImmunities,
            isDomainSureHit: bypassImmunities,
            bypassShieldsOverride: bypassImmunities,
            allowAnimeReflect: !bypassImmunities,
            bonusDefensePenetration: bypassImmunities ? 1.0 : 0.0,
            forceCritical: attacker.ArchonInfiniteStatsActive);
    }

    private static void CleanseAllDebuffsOnActor(LiveActorState actor)
    {
        actor.MovementLockedUntilTick = 0;
        actor.ZetsuSilencedUntilTick = 0;
        actor.SensoryDeprivationUntilTick = 0;
        actor.SensoryIllusionUntilTick = 0;
        actor.InvertControlsUntilTick = 0;
        actor.PuppeteerUntilTick = 0;
        actor.BerserkLossOfControlUntilTick = 0;
        actor.ForbidSelfHealFromVow = false;
        actor.ActiveJudgmentSentence = null;
        actor.IncomingDamageVowMultiplier = 1.0;
        if (actor.ActiveSpeedEffectMultiplier < 1.0)
        {
            actor.ActiveSpeedEffectMultiplier = 1.0;
            actor.ActiveSpeedEffectUntilTick = 0;
        }
        actor.ActiveDots.Clear();
    }

    private void PushActorAwayFrom(LiveActorState target, TileCoord origin, int distanceSqm, List<OutboundEnvelope> outbox)
    {
        if (target.ArchonInviolableActive) return;
        var tb = _grid.GetEntity(target.EntityId);
        if (tb is null) return;
        var dx = Math.Sign(tb.Position.X - origin.X);
        var dy = Math.Sign(tb.Position.Y - origin.Y);
        if (dx == 0 && dy == 0) dy = -1;
        for (var s = 0; s < distanceSqm; s++)
        {
            var oldPos = tb.Position;
            var next = new TileCoord(tb.Position.X + dx, tb.Position.Y + dy, tb.Position.Z);
            if (!_grid.TryTeleportEntity(target.EntityId, next))
                break;
            BroadcastEntityTeleportSync(target, oldPos, next, outbox);
        }
    }

    private TileCoord? FindNearestFreeTileAround(TileCoord center, int maxRadius)
    {
        for (var r = 1; r <= maxRadius; r++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    var tc = new TileCoord(center.X + dx, center.Y + dy, center.Z);
                    if (_grid.IsWalkableTerrain(tc) && !_grid.GetOccupyingEntityId(tc).HasValue)
                        return tc;
                }
            }
        }
        return _grid.IsWalkableTerrain(center) ? center : null;
    }

    private static TileCoord OffsetInFacing(TileCoord origin, GridDirection facing, int dist)
    {
        var (dx, dy) = facing.ToDelta();
        return new TileCoord(origin.X + (dx * dist), origin.Y + (dy * dist), origin.Z);
    }

    private void BroadcastEntityTeleportSync(LiveActorState actor, TileCoord oldPos, TileCoord newPos, List<OutboundEnvelope> outbox)
    {
        var body = _grid.GetEntity(actor.EntityId);
        var facing = body?.Facing ?? GridDirection.South;
        foreach (var viewer in _actors.Values)
        {
            if (!IsHumanPlayer(viewer)) continue;
            if (viewer.EntityId != actor.EntityId && !CanObserverPerceiveActor(viewer, actor))
                continue;
            if (_grid.GetEntity(viewer.EntityId) is { } vb && vb.Position.IsSameFloor(newPos) && vb.Position.ChebyshevDistance2D(newPos) <= 22)
            {
                outbox.Add(new OutboundEnvelope(viewer.EntityId, new EntityStepPacket(actor.EntityId, oldPos, newPos, facing, 1)));
            }
        }
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = _rng.NextInt(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
