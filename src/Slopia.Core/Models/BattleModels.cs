using Slopia.Core.Combat.ClassMechanics;
using Slopia.Core.Effects;
using Slopia.Core.Sprites;

namespace Slopia.Core.Models;

public enum BattleActionType : byte
{
    None = 0,
    Attack = 1,
    Defend = 2,
    Flee = 3,
    UseSkill = 4,
    Interrupt = 5,
    UseItem = 6
}

public enum CombatantSide : byte
{
    Allies = 0,
    Enemies = 1
}

public enum BattleOutcome : byte
{
    Ongoing = 0,
    AlliesWon = 1,
    EnemiesWon = 2,
    Fled = 3
}

public sealed record QueuedBattleAction(
    BattleActionType Action,
    string? TargetId = null,
    string? SkillId = null,
    string? Label = null);

public sealed record BattleVisualEventDto(
    long Seq,
    long Tick,
    string ActorId,
    string TargetId,
    string Kind,
    int Amount,
    bool IsCrit,
    string Label,
    ElementType Element,
    string? SkillId = null,
    string? SkillName = null,
    SkillVisualBlueprint? SkillVisual = null);

public sealed class CombatantState
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public char Glyph { get; init; } = '@';
    public string? ClassId { get; init; }
    public string? BirthClassId { get; init; }
    public string? SpecializedClassId { get; init; }
    public bool IsPlayer { get; init; }
    public bool IsNpcAlly { get; init; }
    public bool IsSummon { get; init; }
    public string? OwnerId { get; init; }
    public int SummonRemainingTurns { get; set; }
    public string? ActiveFormName { get; set; }
    public int TransformRemainingTurns { get; set; }
    public double TransformDamageBonus { get; set; }

    // Mecânicas exclusivas de classe em combate BTA (Cargas, Contra-Postura, Marca de Alvo)
    public string ResourceName { get; init; } = "Energia";
    public int ClassCharges { get; set; }
    public const int MaxClassCharges = 5;
    public int CounterStanceTurns { get; set; }
    public double CounterStanceMultiplier { get; set; }
    public StatKind CounterStanceStat { get; set; } = StatKind.Str;
    public ElementType CounterStanceElement { get; set; } = ElementType.Physical;
    public int MarkedRemainingTurns { get; set; }
    public double MarkedBonusDamage { get; set; }
    public int ReflectShieldTurns { get; set; }
    public double ReflectPercent { get; set; }
    public int ArmorBrokenTurns { get; set; }
    public double ArmorBreakPercent { get; set; }

    // Companheiros capturados/extraídos (Treinador de Bestas / Monarca das Sombras)
    public List<CapturedCompanion> CapturedCompanions { get; init; } = [];
    public int NextCapturedSummonIndex { get; set; }
    public CaptureMode CaptureMarkMode { get; set; } = CaptureMode.None;
    public string? CaptureMarkOwnerId { get; set; }

    // Mecânicas Complexas de Alta Raridade (Lendária / Mítica / Anomalia)
    public ActiveDelayedSeal? DelayedSeal { get; set; }
    public BindingVowKind? ActiveVow { get; set; }
    public int BindingVowTurns { get; set; }
    public int AdaptiveWheelTurns { get; set; }
    public double AdaptiveDamageReduction { get; set; }
    public HashSet<ElementType> AdaptedElements { get; } = [];
    public string? AdaptedRevengeTargetId { get; set; }
    public int EchoLoopTurns { get; set; }
    public double EchoPotency { get; set; }

    // v6.0: Individualidade Única, Votos Vinculativos de Build, Combos, Delays, Fenômenos & Keystones
    public CharacterInnateMechanic? Innate { get; set; }
    public int InnateStacks { get; set; }
    public bool InnateAwakenedFormActive { get; set; }
    public int InnateAwakenedFormTurns { get; set; }
    public bool InnateDomainUsedInBattle { get; set; }
    public List<BuildBindingVowId> BuildVows { get; init; } = [];
    public Dictionary<string, int> ActiveComboTags { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PendingDelayedTrigger> PendingDelayedTriggers { get; } = [];
    public Dictionary<PhenomenonTag, PhenomenonMarkState> PhenomenonMarks { get; } = [];
    public HashSet<KeystoneRuleKind> ActiveKeystones { get; } = [];
    public bool LastActionWasSetup { get; set; }
    public int TurnsTaken { get; set; }
    public string? LinkedAllyId { get; set; }
    public int LinkedAllyTurns { get; set; }
    public bool IsInSubterraneanZone { get; set; }
    public string? ActiveClassModeId { get; set; }
    public int ActiveClassModeTurns { get; set; }
    public bool NextSetupZeroMp { get; set; }
    public Dictionary<string, ClassRuntimeState> ClassStates { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ActionModifierContext? PendingActionMod { get; set; }
    public List<BattleConsumableDto> BattleConsumables { get; init; } = [];
    public HeroVisualSignatureDto? VisualSignature { get; init; }
    public GameSpriteBlueprint? MonsterSprite { get; init; }
    public int TileFootprint { get; init; } = 1;

    public bool IsRaidBoss { get; init; }
    public int BossPhase { get; set; } = 1;
    public int TotalBossPhases { get; init; } = 1;
    public int BossTurnsExecuted { get; set; }
    public List<BossPhaseScript> PhaseScripts { get; init; } = [];
    public CombatantSide Side { get; init; }
    public int Level { get; init; } = 1;
    public required PrimaryStats Stats { get; init; }
    public required DerivedStats Derived { get; init; }

    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public int Mp { get; set; }
    public int MaxMp { get; set; }
    public int ShieldHp { get; set; }
    public double Threat { get; set; } = 10.0;

    /// <summary>
    /// Barra BTA de 0 a 1000.
    /// </summary>
    public double Atb { get; set; }
    public bool IsDefending { get; set; }
    public int AfkTicksAtFullAtb { get; set; }

    public BattleActionType QueuedAction { get; set; } = BattleActionType.None;
    public string? QueuedTargetId { get; set; }
    public string? QueuedSkillId { get; set; }

    /// <summary>
    /// Fila de até 3 ações pré-selecionadas em combate BTA.
    /// </summary>
    public List<QueuedBattleAction> ActionQueue { get; } = [];

    public List<ActiveStatusEffect> Statuses { get; } = [];
    public List<SkillDefinition> Skills { get; } = [];

    public bool IsAlive => Hp > 0;
    public bool HasStatus(StatusEffectKind kind) => Statuses.Any(s => s.Kind == kind && s.RemainingTurns > 0);

    public void SyncLegacyQueuedFields()
    {
        if (ActionQueue.Count > 0)
        {
            var head = ActionQueue[0];
            QueuedAction = head.Action;
            QueuedTargetId = head.TargetId;
            QueuedSkillId = head.SkillId;
        }
        else
        {
            QueuedAction = BattleActionType.None;
            QueuedTargetId = null;
            QueuedSkillId = null;
        }
    }
}

public sealed class PendingDelayedTrigger
{
    public required string SourceActorId { get; init; }
    public required string SkillName { get; init; }
    public int RemainingTurns { get; set; } = 1;
    public List<EffectOperation> Effects { get; init; } = [];
    public ElementType Element { get; init; } = ElementType.Arcane;
}

public sealed class PhenomenonMarkState
{
    public PhenomenonTag Tag { get; init; }
    public required string OwnerId { get; init; }
    public CombatantSide OwnerSide { get; init; }
    public int RemainingTurns { get; set; } = 3;
}

public sealed record InnateCombatHudDto(
    string Name,
    string ResourceName,
    int Stacks,
    int MaxStacks,
    int AwakeningStage,
    bool IsAwakenedFormActive,
    List<PhenomenonTag> PhenomenonTags,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    InnateAuraShape AuraShape,
    bool IsHiddenInPvp,
    string RevealedSummary);

public sealed record ClassHudSummaryDto(
    string ClassId,
    string ResourceName,
    int ResourceValue,
    int MaxResource,
    string ModeLabel,
    string StatusSummary);

public sealed class ActiveDelayedSeal
{
    public required string Name { get; init; }
    public required string OwnerId { get; init; }
    public int RemainingTurns { get; set; } = 2;
    public double RecordPercent { get; init; } = 0.65;
    public int RecordedDamage { get; set; }
    public int BaseBonusDamage { get; init; } = 30;
    public ElementType Element { get; init; } = ElementType.Shadow;
}

public sealed class ActiveArenaDomain
{
    public required string Name { get; init; }
    public string OwnerId { get; set; } = string.Empty;
    public CombatantSide OwnerSide { get; set; }
    public ElementType Element { get; init; } = ElementType.Arcane;
    public double Potency { get; init; } = 0.22;
    public int RemainingTurns { get; set; } = 4;
    public DomainRuleKind Rule { get; init; } = DomainRuleKind.Standard;
    public DomainArenaTheme ArenaTheme { get; init; } = DomainArenaTheme.Arcane;
}

public sealed record ActiveDomainDto(
    string Name,
    string OwnerId,
    CombatantSide OwnerSide,
    ElementType Element,
    int RemainingTurns,
    DomainRuleKind Rule = DomainRuleKind.Standard,
    DomainArenaTheme ArenaTheme = DomainArenaTheme.Arcane);

public sealed class ActiveTrapState
{
    public required string Name { get; init; }
    public TrapKind Kind { get; init; }
    public required string OwnerId { get; init; }
    public CombatantSide OwnerSide { get; init; }
    public StatKind ScalingStat { get; init; } = StatKind.Mag;
    public double Multiplier { get; init; } = 1.25;
    public ElementType Element { get; init; } = ElementType.Arcane;
    public int RemainingTurns { get; set; } = 3;
}

public sealed record BattleCaptureRecord(string PlayerId, CapturedCompanion Companion);

public sealed class BattleState
{
    public required string BattleId { get; init; }
    public int OriginX { get; init; }
    public int OriginY { get; init; }
    public int OriginZ { get; init; }
    public bool IsPvp { get; init; }
    public PvpMode PvpMode { get; init; } = PvpMode.None;
    public string? InitiatorId { get; init; }
    public string? InstanceId { get; init; }
    public string? RaidId { get; init; }
    public ActiveBossTelegraph? ActiveTelegraph { get; set; }
    public ActiveArenaDomain? ActiveDomain { get; set; }
    public List<ActiveTrapState> ActiveTraps { get; } = [];
    public List<BattleCaptureRecord> CapturedInBattle { get; } = [];
    public Dictionary<string, HashSet<string>> RevealedPvpFacts { get; } = new(StringComparer.Ordinal);
    public int PassiveTriggerDepth { get; set; }
    public long Tick { get; set; }
    public BattleOutcome Outcome { get; set; } = BattleOutcome.Ongoing;
    public List<CombatantState> Combatants { get; } = [];
    public Queue<string> RecentLog { get; } = new();
    public Queue<BattleVisualEventDto> RecentVisualEvents { get; } = new();
    public List<(string PlayerId, string ItemId)> PendingConsumedItems { get; } = [];
    public SkillDefinition? CurrentCastingSkill { get; set; }
    private long _visualEventSeq;

    public void AddVisualEvent(string actorId, string targetId, string kind, int amount, bool isCrit, string label, ElementType element = ElementType.Physical)
    {
        var castSkill = CurrentCastingSkill;
        var visual = castSkill is not null
            ? (castSkill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(castSkill))
            : null;
        RecentVisualEvents.Enqueue(new BattleVisualEventDto(
            ++_visualEventSeq,
            Tick,
            actorId,
            targetId,
            kind,
            amount,
            isCrit,
            label,
            element,
            castSkill?.Id,
            castSkill?.Name,
            visual));
        while (RecentVisualEvents.Count > 24)
        {
            RecentVisualEvents.Dequeue();
        }
    }

    public void AddLog(string line)
    {
        RecentLog.Enqueue(line);
        while (RecentLog.Count > 14)
        {
            RecentLog.Dequeue();
        }
    }

    public void RevealPvpFact(string targetCombatantId, string factKey)
    {
        if (!RevealedPvpFacts.TryGetValue(targetCombatantId, out var set))
        {
            set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            RevealedPvpFacts[targetCombatantId] = set;
        }
        set.Add(factKey);
    }

    private static List<ClassHudSummaryDto> BuildClassMechanicsHud(CombatantState c)
    {
        var list = new List<ClassHudSummaryDto>(2);
        foreach (var (cid, state) in c.ClassStates)
        {
            var eng = ClassMechanicRegistry.GetOrNull(cid);
            if (eng is not null)
                list.Add(eng.GetHudSummary(c, state));
        }
        return list;
    }

    public BattleSnapshotDto ToSnapshot(string? viewerId = null)
    {
        var viewer = !string.IsNullOrWhiteSpace(viewerId)
            ? Combatants.FirstOrDefault(c => c.Id == viewerId)
            : null;

        var list = Combatants.Select(c =>
        {
            InnateCombatHudDto? innateHud = null;
            if (c.Innate is not null)
            {
                var hideInPvp = IsPvp && viewer is not null && viewer.Side != c.Side;
                var revealed = RevealedPvpFacts.TryGetValue(c.Id, out var facts) ? facts : null;
                var revealAll = !hideInPvp || c.BuildVows.Contains(BuildBindingVowId.TurnOneRevealMastery);
                var showName = revealAll || (revealed?.Contains("name") == true);
                var showResource = revealAll || (revealed?.Contains("resource") == true);
                var showPayoff = revealAll || (revealed?.Contains("payoff") == true);
                var showTags = revealAll || (revealed?.Contains("phenomenon") == true);

                var maxStacks = c.Innate.MaxStacks + c.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).InnateMaxStacksBonus);
                var summary = revealAll
                    ? $"{c.Innate.Title} (Estágio Nv.{c.Innate.AwakeningStage})"
                    : showPayoff
                        ? $"Revelado: {c.Innate.Name} | Gatilho: {c.Innate.TriggerEvent}"
                        : showResource
                            ? $"Recurso detectado: {c.Innate.ResourceName}"
                            : "Individualidade Oculta (???) — observe ações em combate";

                innateHud = new InnateCombatHudDto(
                    showName ? c.Innate.Name : "???",
                    showResource ? c.Innate.ResourceName : "???",
                    showResource ? c.InnateStacks : 0,
                    showResource ? maxStacks : 0,
                    revealAll ? c.Innate.AwakeningStage : 0,
                    c.InnateAwakenedFormActive,
                    showTags ? [.. c.Innate.PhenomenonTags] : [],
                    c.Innate.VisualIdentity.PrimaryColorHex,
                    c.Innate.VisualIdentity.SecondaryColorHex,
                    c.Innate.VisualIdentity.AccentColorHex,
                    c.Innate.VisualIdentity.AuraShape,
                    hideInPvp && !showName,
                    summary);
            }

            return new CombatantSnapshotDto(
            c.Id,
            c.Name,
            c.Glyph,
            c.IsPlayer,
            c.Side,
            c.Level,
            c.Hp,
            c.MaxHp,
            c.Mp,
            c.MaxMp,
            c.ShieldHp,
            (int)Math.Round(c.Atb),
            StatsCalculator.AtbMax,
            c.IsDefending,
            c.QueuedAction,
            c.QueuedTargetId,
            c.QueuedSkillId,
            c.IsAlive,
            c.Statuses.Where(s => s.RemainingTurns > 0).Select(s => s.Kind).Distinct().ToList(),
            c.Skills.Where(s => s.Kind == SkillKind.Active)
                .Select(s => new CombatSkillSummaryDto(
                    s.Id,
                    s.Name,
                    s.MpCost,
                    s.Target,
                    s.Description,
                    s.Effects.Select(e => e.Op).Distinct().ToList(),
                    s.Element,
                    SkillPowerEvaluator.CalculatePower(s),
                    [.. s.Tags],
                    s.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(s),
                    SkillMechanicsDescriber.BuildCombatTooltip(s, c.ResourceName)))
                .ToList(),
            c.Threat,
            new List<QueuedBattleAction>(c.ActionQueue),
            c.IsSummon,
            c.ActiveFormName,
            c.ClassCharges,
            CombatantState.MaxClassCharges,
            c.ResourceName,
            c.CounterStanceTurns > 0,
            c.MarkedRemainingTurns > 0,
            c.ReflectShieldTurns > 0,
            c.ArmorBrokenTurns > 0,
            ActiveTraps.Any(t => t.OwnerId == c.Id && t.RemainingTurns > 0),
            c.DelayedSeal is { RemainingTurns: > 0 },
            c.BindingVowTurns > 0 || c.BuildVows.Count > 0,
            c.AdaptiveWheelTurns > 0,
            c.EchoLoopTurns > 0,
            c.ClassId,
            innateHud,
            [.. c.BuildVows],
            [.. c.PhenomenonMarks.Keys],
            BuildClassMechanicsHud(c),
            c.BattleConsumables.Count > 0 ? [.. c.BattleConsumables] : null,
            c.VisualSignature,
            c.MonsterSprite,
            c.TileFootprint,
            c.IsRaidBoss);
        }).ToList();

        BossPhaseDto? bossDto = null;
        var boss = Combatants.FirstOrDefault(c => c.IsRaidBoss && c.IsAlive)
                   ?? Combatants.FirstOrDefault(c => c.IsRaidBoss);
        if (boss is not null)
        {
            var topThreat = Combatants
                .Where(c => c.Side == CombatantSide.Allies && c.IsAlive)
                .OrderByDescending(c => c.Threat)
                .FirstOrDefault();
            var phaseName = boss.PhaseScripts.FirstOrDefault(p => p.PhaseNumber == boss.BossPhase)?.PhaseName
                            ?? $"Fase {boss.BossPhase}";
            bossDto = new BossPhaseDto(
                boss.Id,
                boss.Name,
                boss.BossPhase,
                boss.TotalBossPhases,
                phaseName,
                topThreat?.Id,
                topThreat?.Name);
        }

        ActiveTelegraphDto? teleDto = ActiveTelegraph is not null
            ? new ActiveTelegraphDto(
                ActiveTelegraph.CasterId,
                ActiveTelegraph.CasterName,
                ActiveTelegraph.SkillName,
                ActiveTelegraph.Element,
                ActiveTelegraph.ChargeTicks,
                ActiveTelegraph.MaxChargeTicks,
                ActiveTelegraph.Interruptible)
            : null;

        ActiveDomainDto? domainDto = ActiveDomain is not null && ActiveDomain.RemainingTurns > 0
            ? new ActiveDomainDto(ActiveDomain.Name, ActiveDomain.OwnerId, ActiveDomain.OwnerSide, ActiveDomain.Element, ActiveDomain.RemainingTurns, ActiveDomain.Rule, ActiveDomain.ArenaTheme)
            : null;

        return new BattleSnapshotDto(
            BattleId,
            OriginX,
            OriginY,
            IsPvp,
            Outcome,
            Tick,
            list,
            RecentLog.ToList(),
            PvpMode,
            bossDto,
            teleDto,
            RecentVisualEvents.ToList(),
            domainDto);
    }
}

public sealed record CombatSkillSummaryDto(
    string Id,
    string Name,
    int MpCost,
    SkillTarget Target,
    string Description,
    List<EffectOp>? Ops = null,
    ElementType Element = ElementType.Physical,
    int EstimatedPower = 0,
    List<string>? Tags = null,
    SkillVisualBlueprint? Visual = null,
    string? DetailedTooltip = null);

public sealed record CombatantSnapshotDto(
    string Id,
    string Name,
    char Glyph,
    bool IsPlayer,
    CombatantSide Side,
    int Level,
    int Hp,
    int MaxHp,
    int Mp,
    int MaxMp,
    int ShieldHp,
    int Atb,
    int AtbMax,
    bool IsDefending,
    BattleActionType QueuedAction,
    string? QueuedTargetId,
    string? QueuedSkillId,
    bool IsAlive,
    List<StatusEffectKind> ActiveStatuses,
    List<CombatSkillSummaryDto> ActiveSkills,
    double Threat = 10.0,
    List<QueuedBattleAction>? ActionQueue = null,
    bool IsSummon = false,
    string? ActiveFormName = null,
    int ClassCharges = 0,
    int MaxClassCharges = 5,
    string ResourceName = "Energia",
    bool HasCounterStance = false,
    bool IsMarked = false,
    bool HasReflectShield = false,
    bool IsArmorBroken = false,
    bool HasActiveTrap = false,
    bool HasDelayedSeal = false,
    bool HasBindingVow = false,
    bool HasAdaptiveWheel = false,
    bool HasEchoLoop = false,
    string? ClassId = null,
    InnateCombatHudDto? InnateHud = null,
    List<BuildBindingVowId>? ActiveBuildVows = null,
    List<PhenomenonTag>? ActivePhenomenonMarks = null,
    List<ClassHudSummaryDto>? ClassMechanicsHud = null,
    List<BattleConsumableDto>? Consumables = null,
    HeroVisualSignatureDto? VisualSignature = null,
    GameSpriteBlueprint? MonsterSprite = null,
    int TileFootprint = 1,
    bool IsRaidBoss = false);

public sealed record BattleConsumableDto(
    string ItemId,
    string Name,
    string Description,
    int RestoreHp,
    int RestoreMp,
    bool CleanseDebuffs,
    int BombDamage,
    ElementType BombElement = ElementType.Fire);

public sealed record BattleSnapshotDto(
    string BattleId,
    int OriginX,
    int OriginY,
    bool IsPvp,
    BattleOutcome Outcome,
    long Tick,
    List<CombatantSnapshotDto> Combatants,
    List<string> RecentLog,
    PvpMode PvpMode = PvpMode.None,
    BossPhaseDto? BossState = null,
    ActiveTelegraphDto? ActiveTelegraph = null,
    List<BattleVisualEventDto>? RecentVisualEvents = null,
    ActiveDomainDto? ActiveDomain = null);
