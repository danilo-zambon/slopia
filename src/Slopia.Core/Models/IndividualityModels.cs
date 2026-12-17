using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Slopia.Core.Effects;

namespace Slopia.Core.Models;

/// <summary>
/// Contrato voluntário (Voto Vinculativo de Build) ativável na Constelação [K] e trocável via Respec.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BuildBindingVowId : byte
{
    DeckFiveOverclock = 0,
    NoDirectSelfHealPower = 1,
    TurnOneRevealMastery = 2,
    DualClassFocus = 3,
    GlassPhenomenon = 4,
    SoloVanguard = 5
}

public sealed record BuildBindingVowDefinition(
    BuildBindingVowId Id,
    string Name,
    string RestrictionSummary,
    string RewardSummary,
    int MaxActiveSkillsOverride = 10,
    double AtbSpeedBonus = 0.0,
    int InitialInnateStacksBonus = 0,
    bool ForbidDirectSelfHeal = false,
    double InnatePotencyMultiplier = 1.0,
    double DamageToShieldPercent = 0.0,
    bool RevealInnateTurnOne = false,
    double TurnOneEnemyDamageBonus = 0.0,
    double MpCostReductionPercent = 0.0,
    int InnateMaxStacksBonus = 0,
    double IncomingDamageTakenPenalty = 0.0,
    double PhenomenonResonanceBonus = 0.0,
    double ClassResourceGainMultiplier = 1.0);

public static class BuildBindingVowCatalog
{
    public const int MaxActiveVowsPerPlayer = 2;

    public static IReadOnlyList<BuildBindingVowDefinition> All { get; } =
    [
        new BuildBindingVowDefinition(
            BuildBindingVowId.DeckFiveOverclock,
            "Voto das Cinco Lâminas",
            "Restringe o deck ativo de 10 para 5 habilidades equipadas.",
            "+25% velocidade BTA e +1 pilha inicial da Individualidade em toda batalha.",
            MaxActiveSkillsOverride: 5,
            AtbSpeedBonus: 0.25,
            InitialInnateStacksBonus: 1),

        new BuildBindingVowDefinition(
            BuildBindingVowId.NoDirectSelfHealPower,
            "Voto da Renúncia Vital",
            "Proíbe autocura direta por habilidades (curas aliadas continuam válidas).",
            "+40% potência da Individualidade e 18% do dano causado convertido em Escudo.",
            ForbidDirectSelfHeal: true,
            InnatePotencyMultiplier: 1.40,
            DamageToShieldPercent: 0.18),

        new BuildBindingVowDefinition(
            BuildBindingVowId.TurnOneRevealMastery,
            "Voto da Técnica Revelada",
            "Revela sua Individualidade no Turno 1 (inclusive em PvP) e inimigos causam +15% dano no 1º turno.",
            "-30% custo de MP em todas as skills e +2 limite máximo de pilhas da Individualidade.",
            RevealInnateTurnOne: true,
            TurnOneEnemyDamageBonus: 0.15,
            MpCostReductionPercent: 0.30,
            InnateMaxStacksBonus: 2),

        new BuildBindingVowDefinition(
            BuildBindingVowId.DualClassFocus,
            "Voto da Convergência Dupla",
            "Aumenta em +15% o dano sofrido quando sem Escudo ativo.",
            "Dobra a velocidade de geração dos recursos de ambas as classes (+50%) e +10% BTA.",
            AtbSpeedBonus: 0.10,
            IncomingDamageTakenPenalty: 0.15,
            ClassResourceGainMultiplier: 1.50),

        new BuildBindingVowDefinition(
            BuildBindingVowId.GlassPhenomenon,
            "Voto do Fenômeno Puro",
            "Recebe +20% de dano de ataques críticos inimigos.",
            "+50% potência em Ressonâncias Cooperativas e +25% potência da Individualidade.",
            InnatePotencyMultiplier: 1.25,
            IncomingDamageTakenPenalty: 0.10,
            PhenomenonResonanceBonus: 0.50),

        new BuildBindingVowDefinition(
            BuildBindingVowId.SoloVanguard,
            "Voto da Vanguarda Solitária",
            "Abre mão de bônus de furtividade e sempre inicia com Ameaça +40%.",
            "+18% dano convertido em Escudo e +1 pilha inicial da Individualidade.",
            InitialInnateStacksBonus: 1,
            DamageToShieldPercent: 0.18,
            InnateMaxStacksBonus: 1)
    ];

    public static BuildBindingVowDefinition GetRequired(BuildBindingVowId id) =>
        All.First(v => v.Id == id);

    public static bool TryGet(string rawId, out BuildBindingVowDefinition def)
    {
        if (Enum.TryParse<BuildBindingVowId>(rawId, ignoreCase: true, out var parsed))
        {
            def = GetRequired(parsed);
            return true;
        }

        def = All[0];
        return false;
    }

    public static int ComputeMaxEquippedActiveSkills(IEnumerable<BuildBindingVowId>? activeVows)
    {
        if (activeVows is null)
            return 10;

        var max = 10;
        foreach (var vowId in activeVows)
        {
            var def = GetRequired(vowId);
            if (def.MaxActiveSkillsOverride < max)
                max = def.MaxActiveSkillsOverride;
        }
        return max;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InnateAuraShape : byte
{
    HaloRings = 0,
    SpiralVortex = 1,
    ShardCrown = 2,
    FlameMantle = 3,
    RunicOrbit = 4,
    ShadowTendrils = 5,
    ClockworkGear = 6,
    PrismLattice = 7
}

public sealed record InnateVisualIdentity(
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    InnateAuraShape AuraShape,
    SkillVisualParticleStyle ParticleStyle);

/// <summary>
/// Marco de Despertar da Individualidade (Nv. 30 Técnica Derivada, Nv. 60 Forma Desperta, Nv. 90 Domínio Pessoal).
/// Pré-gerado em background nos níveis 27, 57 e 87 para ativação em 0ms ao atingir o marco.
/// </summary>
public sealed class InnateAwakeningMilestone
{
    public int UnlockLevel { get; init; } // 30, 60 ou 90
    public required string Name { get; init; }
    public required string Description { get; init; }
    public List<EffectOperation> BonusEffects { get; init; } = [];
    public SkillVisualBlueprint? AwakenedFormVisual { get; init; } // Nv. 60: sprite-sheet 6 quadros exclusiva
    public DomainRuleKind PersonalDomainRule { get; init; } = DomainRuleKind.Standard; // Nv. 90
    public DomainArenaTheme PersonalDomainTheme { get; init; } = DomainArenaTheme.CosmicVoid;
    public string? ChosenRouteSignature { get; init; }
    public bool GeneratedByAi { get; init; }
}

/// <summary>
/// Individualidade Única do Personagem (100% declarativa na Effect DSL v6, sem código livre).
/// </summary>
public sealed class CharacterInnateMechanic
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Title { get; init; }
    public required string ThemeSummary { get; init; }
    public required string ResourceName { get; init; }
    public int MaxStacks { get; init; } = 5;
    public int OverloadThreshold { get; init; } = 4;
    public int DecayPerTurn { get; init; }
    public PassiveTriggerEvent TriggerEvent { get; init; } = PassiveTriggerEvent.OnHit;
    public SkillConditionKind TriggerCondition { get; init; } = SkillConditionKind.None;
    public string BindingConditionText { get; init; } = string.Empty;
    public List<EffectOperation> PayoffEffects { get; init; } = [];
    public List<PhenomenonTag> PhenomenonTags { get; init; } = [];
    public required InnateVisualIdentity VisualIdentity { get; init; }
    public required SkillDefinition CoreSkill { get; init; }
    public int AwakeningStage { get; set; } = 1; // 1, 30, 60 ou 90
    public InnateAwakeningMilestone? DerivedTechnique { get; set; } // Nv. 30
    public InnateAwakeningMilestone? AwakenedForm { get; set; }     // Nv. 60
    public InnateAwakeningMilestone? PersonalDomain { get; set; }   // Nv. 90
    public Dictionary<int, InnateAwakeningMilestone> PreGeneratedMilestones { get; init; } = [];
    public bool GeneratedByAi { get; init; }
    public string CharacterSalt { get; init; } = string.Empty;
}

/// <summary>
/// Síntese combinatória determinística de Individualidades Únicas e Despertares (fallback instantâneo e base para IA 2-Passos).
/// Garante que dois personagens com exatamente as mesmas duas classes gerem Individualidades, recursos, fenômenos e payoffs distintos.
/// </summary>
public static class CharacterInnateSynthesizer
{
    private sealed record ArchetypeBlueprint(
        string Prefix,
        string Suffix,
        string ResourceNoun,
        PassiveTriggerEvent Trigger,
        SkillConditionKind Condition,
        string BindingText,
        PhenomenonTag PrimaryTag,
        ElementType Element,
        InnateAuraShape Aura,
        SkillVisualParticleStyle Particle,
        string PrimaryHex,
        string SecondaryHex,
        string AccentHex,
        EffectOp PayoffPrimaryOp,
        EffectOp PayoffSecondaryOp);

    private static readonly ArchetypeBlueprint[] Archetypes =
    [
        new("Soberania", "do Horizonte", "Vértice", PassiveTriggerEvent.OnHit, SkillConditionKind.None, "Exige manter ofensiva contínua; decai 1 pilha ao defender.", PhenomenonTag.Gravidade, ElementType.Arcane, InnateAuraShape.SpiralVortex, SkillVisualParticleStyle.Stars, "#7C4DFF", "#311B92", "#E040FB", EffectOp.GravityCrush, EffectOp.AtbShift),
        new("Espelho", "da Fratura", "Reflexo", PassiveTriggerEvent.OnDamaged, SkillConditionKind.None, "Carrega ao aparar ou sofrer golpes diretos.", PhenomenonTag.Espelho, ElementType.Ice, InnateAuraShape.PrismLattice, SkillVisualParticleStyle.IceShards, "#40C4FF", "#01579B", "#E1F5FE", EffectOp.ReflectShield, EffectOp.Damage),
        new("Pacto", "Carmesim", "Pulso Hemático", PassiveTriggerEvent.OnHit, SkillConditionKind.SelfBelow50Hp, "Amplifica em dobro abaixo de 50% de Vida.", PhenomenonTag.Sangue, ElementType.Shadow, InnateAuraShape.FlameMantle, SkillVisualParticleStyle.BloodDrops, "#D50000", "#4A0000", "#FF8A80", EffectOp.Lifesteal, EffectOp.Damage),
        new("Pêndulo", "do Instante", "Areia Viva", PassiveTriggerEvent.OnTurnStart, SkillConditionKind.None, "Exige alternar habilidades sem repetir o mesmo tipo.", PhenomenonTag.Tempo, ElementType.Arcane, InnateAuraShape.ClockworkGear, SkillVisualParticleStyle.Runes, "#FFD740", "#FF6F00", "#FFF8E1", EffectOp.AtbShift, EffectOp.EchoLoop),
        new("Eclipse", "dos Sussurros", "Véu Sombrio", PassiveTriggerEvent.OnCrit, SkillConditionKind.None, "Desperta somente em acertos críticos ou contra alvos marcados.", PhenomenonTag.Sombra, ElementType.Shadow, InnateAuraShape.ShadowTendrils, SkillVisualParticleStyle.ShadowWisps, "#651FFF", "#1A0033", "#B388FF", EffectOp.DelayedJudgment, EffectOp.MarkTarget),
        new("Forja", "Solar", "Brasa Viva", PassiveTriggerEvent.OnHit, SkillConditionKind.TargetHasBurnOrPoison, "Consome queimaduras e venenos para multiplicar explosão.", PhenomenonTag.Chama, ElementType.Fire, InnateAuraShape.FlameMantle, SkillVisualParticleStyle.Embers, "#FF6D00", "#BF360C", "#FFD180", EffectOp.StatusDetonate, EffectOp.Damage),
        new("Réquiem", "da Ressonância", "Acorde", PassiveTriggerEvent.OnTurnStart, SkillConditionKind.AllyCountAtLeast, "Cresce em harmonia com aliados ou invocações ativas.", PhenomenonTag.Som, ElementType.Holy, InnateAuraShape.HaloRings, SkillVisualParticleStyle.Petals, "#FFD54F", "#F57F17", "#FFFFFF", EffectOp.Heal, EffectOp.StatMod),
        new("Lâmina", "da Ruptura", "Fio Absoluto", PassiveTriggerEvent.OnCrit, SkillConditionKind.None, "Estilhaça armaduras e escudos ao atingir sobrecarga.", PhenomenonTag.Corte, ElementType.Physical, InnateAuraShape.ShardCrown, SkillVisualParticleStyle.Sparks, "#ECEFF1", "#455A64", "#FF5252", EffectOp.ArmorBreak, EffectOp.Execute),
        new("Horizonte", "Nulo", "Entropia", PassiveTriggerEvent.OnHit, SkillConditionKind.TargetHasAnyDebuff, "Alimenta-se de penalidades e escudos dissipados do alvo.", PhenomenonTag.Vazio, ElementType.Arcane, InnateAuraShape.RunicOrbit, SkillVisualParticleStyle.Stars, "#AA00FF", "#12002B", "#EA80FC", EffectOp.ManaBurn, EffectOp.Dispel),
        new("Bastilha", "Prismática", "Faceta", PassiveTriggerEvent.OnDamaged, SkillConditionKind.SelfHasShield, "Transforma absorção de escudo em contra-descarga cristalina.", PhenomenonTag.Cristal, ElementType.Ice, InnateAuraShape.PrismLattice, SkillVisualParticleStyle.IceShards, "#18FFFF", "#006064", "#E0F7FA", EffectOp.Shield, EffectOp.ChainBounce),
        new("Centelha", "da Tempestade", "Voltagem", PassiveTriggerEvent.OnHit, SkillConditionKind.None, "Cada golpe consecutivo eleva a descarga em cadeia.", PhenomenonTag.Trovao, ElementType.Lightning, InnateAuraShape.ShardCrown, SkillVisualParticleStyle.Sparks, "#FFEE58", "#F9A825", "#80D8FF", EffectOp.ChainBounce, EffectOp.AtbShift),
        new("Alquimia", "Peçonhenta", "Miasma", PassiveTriggerEvent.OnHit, SkillConditionKind.TargetHasAnyDebuff, "Converte toxinas acumuladas em drenagem vital e corrosão.", PhenomenonTag.Veneno, ElementType.Poison, InnateAuraShape.SpiralVortex, SkillVisualParticleStyle.Bubbles, "#76FF03", "#1B5E20", "#CCFF90", EffectOp.ApplyStatus, EffectOp.StatusDetonate),
        new("Coroa", "do Paradoxo", "Selo Causal", PassiveTriggerEvent.OnDamaged, SkillConditionKind.None, "Inverte vantagens do agressor ao completar o ciclo.", PhenomenonTag.Espelho, ElementType.Arcane, InnateAuraShape.RunicOrbit, SkillVisualParticleStyle.Runes, "#E040FB", "#4A148C", "#80D8FF", EffectOp.FateSwap, EffectOp.Shield),
        new("Pulso", "da Singularidade", "Colapso", PassiveTriggerEvent.OnKill, SkillConditionKind.None, "Consome abates e quebras de postura para resetar ritmo.", PhenomenonTag.Gravidade, ElementType.Shadow, InnateAuraShape.SpiralVortex, SkillVisualParticleStyle.Stars, "#536DFE", "#1A237E", "#FF4081", EffectOp.Overdrive, EffectOp.GravityCrush),
        new("Cântico", "do Crepúsculo", "Harmonia", PassiveTriggerEvent.OnTurnStart, SkillConditionKind.None, "Alterna cura grupal e ondas sonoras silenciadoras.", PhenomenonTag.Som, ElementType.Arcane, InnateAuraShape.HaloRings, SkillVisualParticleStyle.Petals, "#FF80AB", "#880E4F", "#FFF59D", EffectOp.RestoreMp, EffectOp.ApplyStatus),
        new("Chama", "do Juramento", "Bravura", PassiveTriggerEvent.OnHit, SkillConditionKind.TargetMarked, "Exige marcar o alvo antes da detonação solar.", PhenomenonTag.Chama, ElementType.Holy, InnateAuraShape.FlameMantle, SkillVisualParticleStyle.Embers, "#FFAB40", "#E65100", "#FFFDE7", EffectOp.Damage, EffectOp.Shield),
        new("Sutura", "do Abismo", "Fenda", PassiveTriggerEvent.OnCrit, SkillConditionKind.None, "Abre rasgos dimensionais que ignoram barreiras.", PhenomenonTag.Vazio, ElementType.Shadow, InnateAuraShape.ShadowTendrils, SkillVisualParticleStyle.ShadowWisps, "#7E57C2", "#1C0B36", "#CE93D8", EffectOp.CloneStrike, EffectOp.ArmorBreak),
        new("Fio", "de Mercúrio", "Impulso", PassiveTriggerEvent.OnHit, SkillConditionKind.LastActionWasSetup, "Multiplica efeitos quando disparado logo após uma skill de Setup.", PhenomenonTag.Tempo, ElementType.Lightning, InnateAuraShape.ClockworkGear, SkillVisualParticleStyle.Sparks, "#00E5FF", "#006064", "#FFFF8D", EffectOp.MultiHit, EffectOp.AtbShift)
    ];

    private static readonly string[] FusionDescriptors =
    [
        "Convergente", "Refratada", "Indomável", "Ancestral", "Silenciosa", "Soberana",
        "Estelar", "Viscosa", "Rúnica", "Abissal", "Cintilante", "Solar",
        "Tempestuosa", "Escarlate", "Espectral", "Harmônica", "Irreversível", "Tectônica"
    ];

    public static CharacterInnateMechanic SynthesizeDeterministic(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        string characterSalt)
    {
        var hash = ComputeStableHash($"{birthClass.Id}|{specializedClass.Id}|{characterSalt}");
        var primaryIdx = (int)(hash % (uint)Archetypes.Length);
        var secondaryIdx = (int)(((hash >> 8) + 5) % (uint)Archetypes.Length);
        if (secondaryIdx == primaryIdx)
            secondaryIdx = (secondaryIdx + 1) % Archetypes.Length;

        var descriptorIdx = (int)((hash >> 16) % (uint)FusionDescriptors.Length);
        var a = Archetypes[primaryIdx];
        var b = Archetypes[secondaryIdx];

        var primaryStat = birthClass.PrimaryStats.FirstOrDefault();
        var secondaryStat = specializedClass.PrimaryStats.FirstOrDefault();
        var isMagical = primaryStat is StatKind.Mag or StatKind.Spr;
        var dmgType = isMagical ? DamageType.Magical : DamageType.Physical;

        var fusionName = $"{a.Prefix} {FusionDescriptors[descriptorIdx]} {b.Suffix}";
        var resourceName = $"{a.ResourceNoun} de {birthClass.Name.Split(' ')[0]}";
        var tags = new List<PhenomenonTag> { a.PrimaryTag };
        if (b.PrimaryTag != a.PrimaryTag)
            tags.Add(b.PrimaryTag);

        var maxStacks = 4 + (int)((hash >> 20) % 3); // 4..6
        var overload = Math.Max(3, maxStacks - 1);

        var payoff = BuildPayoffOperations(a, b, primaryStat, secondaryStat, dmgType);
        var visual = new InnateVisualIdentity(a.PrimaryHex, a.SecondaryHex, b.AccentHex, a.Aura, a.Particle);
        var coreId = $"innate_core_{hash:x8}";

        var coreSkill = new SkillDefinition
        {
            Id = coreId,
            Name = $"{a.Prefix}: {b.ResourceNoun}",
            Description = $"Técnica Central da Individualidade [{fusionName}]. Canaliza a fusão de {birthClass.Name} e {specializedClass.Name}, aplicando o fenômeno {a.PrimaryTag} e gerando +2 {resourceName}.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = a.Element,
            MpCost = 10,
            AtbCost = 1000,
            VisualFx = "domain",
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = primaryStat,
                    Multiplier = 1.25,
                    DamageType = dmgType,
                    Element = a.Element
                },
                new EffectOperation
                {
                    Op = EffectOp.PhenomenonSeed,
                    Phenomenon = a.PrimaryTag,
                    Element = a.Element,
                    DurationTurns = 3
                },
                new EffectOperation
                {
                    Op = EffectOp.InnatePulse,
                    Amount = 2,
                    Phenomenon = a.PrimaryTag,
                    Element = a.Element
                }
            ],
            Tags = ["individualidade", "core", "assinatura", a.PrimaryTag.ToString().ToLowerInvariant()]
        };
        coreSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(coreSkill);

        return new CharacterInnateMechanic
        {
            Id = $"innate_{hash:x8}",
            Name = fusionName,
            Title = $"Despertar {FusionDescriptors[descriptorIdx]}",
            ThemeSummary = $"Fusão singular de {birthClass.Name} ({birthClass.ResourceName}) com {specializedClass.Name} ({specializedClass.ResourceName}) manifestada através de {a.PrimaryTag}" +
                           (tags.Count > 1 ? $" e {tags[1]}." : "."),
            ResourceName = resourceName,
            MaxStacks = maxStacks,
            OverloadThreshold = overload,
            DecayPerTurn = a.Trigger == PassiveTriggerEvent.OnHit ? 0 : 0,
            TriggerEvent = a.Trigger,
            TriggerCondition = a.Condition,
            BindingConditionText = a.BindingText,
            PayoffEffects = payoff,
            PhenomenonTags = tags,
            VisualIdentity = visual,
            CoreSkill = coreSkill,
            AwakeningStage = 1,
            GeneratedByAi = false,
            CharacterSalt = characterSalt
        };
    }

    public static InnateAwakeningMilestone SynthesizeMilestoneDeterministic(
        CharacterInnateMechanic innate,
        int milestoneLevel,
        string chosenRouteSignature,
        StatKind primaryStat)
    {
        var hash = ComputeStableHash($"{innate.Id}|{milestoneLevel}|{chosenRouteSignature}");
        var primaryTag = innate.PhenomenonTags.FirstOrDefault();
        var elem = innate.CoreSkill.Element;
        var dmgType = primaryStat is StatKind.Mag or StatKind.Spr ? DamageType.Magical : DamageType.Physical;

        return milestoneLevel switch
        {
            30 => new InnateAwakeningMilestone
            {
                UnlockLevel = 30,
                Name = $"Técnica Derivada: {innate.Name} — Mutação",
                Description = $"Evolução permanente forjada a partir das rotas escolhidas ({chosenRouteSignature}): o payoff da Individualidade passa a plantar {primaryTag} em cadeia e acelerar BTA.",
                BonusEffects =
                [
                    new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = primaryTag, Element = elem, DurationTurns = 4 },
                    new EffectOperation { Op = EffectOp.AtbShift, Delta = 180 }
                ],
                ChosenRouteSignature = chosenRouteSignature,
                GeneratedByAi = false
            },
            60 => new InnateAwakeningMilestone
            {
                UnlockLevel = 60,
                Name = $"Forma Desperta: {innate.Title} Absoluto",
                Description = $"Estado de sobrecarga máxima (3 turnos) que eleva dano/cura em +35%, libera aura de 6 quadros e dobra o ganho de {innate.ResourceName}.",
                BonusEffects =
                [
                    new EffectOperation { Op = EffectOp.Transform, TransformName = $"Forma Desperta: {innate.Title}", Percent = 0.35, DurationTurns = 3, Element = elem },
                    new EffectOperation { Op = EffectOp.Shield, ScalingStat = primaryStat, Multiplier = 1.45, DurationTurns = 3, Element = elem }
                ],
                AwakenedFormVisual = SkillVisualBlueprintGenerator.GenerateForSkill(new SkillDefinition
                {
                    Id = $"{innate.Id}_awaken60_{hash:x4}",
                    Name = $"Forma Desperta: {innate.Name}",
                    Description = "Manifestação suprema da Individualidade em sobrecarga.",
                    Kind = SkillKind.Active,
                    Target = SkillTarget.Self,
                    Element = elem,
                    Effects = [new EffectOperation { Op = EffectOp.Transform, Percent = 0.35, DurationTurns = 3, Element = elem }],
                    Tags = ["individualidade", "forma_desperta", "mitica"]
                }),
                ChosenRouteSignature = chosenRouteSignature,
                GeneratedByAi = false
            },
            _ => new InnateAwakeningMilestone
            {
                UnlockLevel = 90,
                Name = $"Expansão de Domínio Pessoal: Santuário de {innate.Name}",
                Description = $"Campo Absoluto da Individualidade (4 turnos) que transforma toda a arena com a paleta de {innate.Name}, amplificando Ressonâncias e punindo oponentes todo turno.",
                BonusEffects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.DomainExpand,
                        DomainName = $"Campo Absoluto: {innate.Name}",
                        DomainRule = MapPhenomenonToDomainRule(primaryTag),
                        ArenaTheme = MapPhenomenonToArenaTheme(primaryTag),
                        DurationTurns = 4,
                        Potency = 0.32,
                        Element = elem
                    },
                    new EffectOperation { Op = EffectOp.Damage, ScalingStat = primaryStat, Multiplier = 1.85, DamageType = dmgType, Element = elem }
                ],
                PersonalDomainRule = MapPhenomenonToDomainRule(primaryTag),
                PersonalDomainTheme = MapPhenomenonToArenaTheme(primaryTag),
                ChosenRouteSignature = chosenRouteSignature,
                GeneratedByAi = false
            }
        };
    }

    private static List<EffectOperation> BuildPayoffOperations(
        ArchetypeBlueprint a,
        ArchetypeBlueprint b,
        StatKind primaryStat,
        StatKind secondaryStat,
        DamageType dmgType)
    {
        var list = new List<EffectOperation>
        {
            BuildSinglePayoffOp(a.PayoffPrimaryOp, primaryStat, dmgType, a.Element, a.PrimaryTag, 1.45),
            BuildSinglePayoffOp(b.PayoffSecondaryOp, secondaryStat, dmgType, b.Element, b.PrimaryTag, 1.05)
        };
        return list;
    }

    private static EffectOperation BuildSinglePayoffOp(
        EffectOp op,
        StatKind stat,
        DamageType dmgType,
        ElementType elem,
        PhenomenonTag tag,
        double mult) => op switch
    {
        EffectOp.GravityCrush => new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.14, Element = elem },
        EffectOp.AtbShift => new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 },
        EffectOp.ReflectShield => new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = stat, Percent = 0.35, DurationTurns = 2, Element = elem },
        EffectOp.Lifesteal => new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.40 },
        EffectOp.EchoLoop => new EffectOperation { Op = EffectOp.EchoLoop, Percent = 0.60, DurationTurns = 1, Element = elem },
        EffectOp.DelayedJudgment => new EffectOperation { Op = EffectOp.DelayedJudgment, SealName = $"Selo de {tag}", Percent = 0.50, DurationTurns = 2, Multiplier = mult, Element = elem },
        EffectOp.MarkTarget => new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.25, DurationTurns = 3, Element = elem },
        EffectOp.StatusDetonate => new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = stat, Multiplier = mult, Element = elem },
        EffectOp.Heal => new EffectOperation { Op = EffectOp.Heal, ScalingStat = stat, Multiplier = 1.15, Element = ElementType.Holy },
        EffectOp.StatMod => new EffectOperation { Op = EffectOp.StatMod, ScalingStat = stat, Percent = 0.22, DurationTurns = 3 },
        EffectOp.ArmorBreak => new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = stat, Multiplier = 0.90, Percent = 0.28, DurationTurns = 3, Element = elem },
        EffectOp.Execute => new EffectOperation { Op = EffectOp.Execute, ScalingStat = stat, Multiplier = mult, Percent = 0.35, DamageType = dmgType, Element = elem },
        EffectOp.ManaBurn => new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = stat, Amount = 18, Multiplier = 0.95, Element = elem },
        EffectOp.Dispel => new EffectOperation { Op = EffectOp.Dispel, DispelKind = "buff", Count = 1 },
        EffectOp.Shield => new EffectOperation { Op = EffectOp.Shield, ScalingStat = stat, Multiplier = 1.25, DurationTurns = 3, Element = elem },
        EffectOp.ChainBounce => new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = stat, Count = 3, Multiplier = 0.72, DamageType = dmgType, Element = elem },
        EffectOp.ApplyStatus => new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.85, DurationTurns = 3, Potency = 0.14 },
        EffectOp.FateSwap => new EffectOperation { Op = EffectOp.FateSwap, Percent = 0.35, Element = elem },
        EffectOp.Overdrive => new EffectOperation { Op = EffectOp.Overdrive, Percent = 0.25, DurationTurns = 2, Element = elem },
        EffectOp.RestoreMp => new EffectOperation { Op = EffectOp.RestoreMp, Amount = 18 },
        EffectOp.CloneStrike => new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = stat, Count = 3, Multiplier = 0.55, DamageType = dmgType, Element = elem },
        EffectOp.MultiHit => new EffectOperation { Op = EffectOp.MultiHit, ScalingStat = stat, HitCount = 3, Multiplier = 0.52, DamageType = dmgType, Element = elem },
        _ => new EffectOperation { Op = EffectOp.Damage, ScalingStat = stat, Multiplier = mult, DamageType = dmgType, Element = elem }
    };

    private static DomainRuleKind MapPhenomenonToDomainRule(PhenomenonTag tag) => tag switch
    {
        PhenomenonTag.Gravidade => DomainRuleKind.PsychicGravity,
        PhenomenonTag.Corte => DomainRuleKind.GuaranteedHitSlash,
        PhenomenonTag.Tempo => DomainRuleKind.TimeFreeze,
        PhenomenonTag.Sombra => DomainRuleKind.ShadowMonarch,
        PhenomenonTag.Vazio => DomainRuleKind.AntiMagicZone,
        PhenomenonTag.Som => DomainRuleKind.SacredSanctuary,
        PhenomenonTag.Espelho => DomainRuleKind.SensoryOverload,
        PhenomenonTag.Cristal => DomainRuleKind.AlchemyMatrix,
        _ => DomainRuleKind.BladeBarrage
    };

    private static DomainArenaTheme MapPhenomenonToArenaTheme(PhenomenonTag tag) => tag switch
    {
        PhenomenonTag.Gravidade => DomainArenaTheme.PsychicVortex,
        PhenomenonTag.Corte => DomainArenaTheme.BladeField,
        PhenomenonTag.Tempo => DomainArenaTheme.FrozenClock,
        PhenomenonTag.Sombra => DomainArenaTheme.ShadowThrone,
        PhenomenonTag.Chama => DomainArenaTheme.CrimsonShrine,
        PhenomenonTag.Som => DomainArenaTheme.GoldenSanctuary,
        PhenomenonTag.Vazio => DomainArenaTheme.AntiMagicAbyss,
        PhenomenonTag.Cristal => DomainArenaTheme.MoonlightGarden,
        PhenomenonTag.Trovao => DomainArenaTheme.ConquerorStorm,
        PhenomenonTag.Veneno => DomainArenaTheme.AlchemyCircle,
        _ => DomainArenaTheme.CosmicVoid
    };

    public static uint ComputeStableHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return BitConverter.ToUInt32(bytes, 0);
    }
}
