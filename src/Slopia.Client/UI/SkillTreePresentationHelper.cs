using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.UI;

public enum SkillFocusCategory : byte
{
    PhysicalDamage = 0,     // Vermelho
    MagicEnergyDamage = 1,  // Azul
    VitalDefense = 2,       // Verde
    MobilitySpeed = 3,      // Amarelo
    ControlDebuff = 4,      // Roxo
    SummonDomainUtility = 5 // Ciano
}

public readonly record struct SkillCategoryLegendItem(
    SkillFocusCategory Category,
    string ShortLabel,
    string ColorName,
    Color Color);

public readonly record struct ParsedNodeUpgradeBinding(
    string? OwnerSkillId,
    string? ParentUpgradeNodeId,
    string? EffectTag)
{
    public bool IsSubUpgrade => !string.IsNullOrWhiteSpace(ParentUpgradeNodeId);
    public bool HasOwnerSkill => !string.IsNullOrWhiteSpace(OwnerSkillId);
}

public enum SkillPreviewMode : byte
{
    SelfBuff = 0,
    SelfDash = 1,
    ParryCounter = 2,
    SummonAlly = 3,
    MeleeStrike = 4,
    RangedProjectile = 5,
    AreaMask = 6,
    CircularDomain = 7,
    GroundTrap = 8,
    TemporaryWall = 9,
    PassiveOnDamageTaken = 10,
    PassiveOnKillAoe = 11,
    PassiveOnHitProc = 12,
    PassiveOnLowVitals = 13,
    PassiveOnStepMoved = 14,
    PassiveOnParry = 15
}

public sealed record SkillPreviewPlan(
    SkillPreviewMode Mode,
    int GridCols,
    int GridRows,
    (int X, int Y) HeroStart,
    (int X, int Y) HeroEnd,
    IReadOnlyList<(int X, int Y)> DummyPositions,
    IReadOnlyList<(int X, int Y)> EffectTiles,
    IReadOnlyList<(int X, int Y)> PerimeterTiles,
    int TargetDisplacementDeltaX,
    bool SwapsHeroAndDummy,
    bool HasSummon,
    bool HasHealOrShield,
    bool HasOffensiveDamage,
    string ActionLabel);

/// <summary>
/// Centraliza classificação de cores por foco na Skill Tree, legenda visual,
/// explicações ricas em português para skills/melhorias/sub-melhorias,
/// preview animado ("pequeno vídeo" em tempo real) e tooltip detalhado de 1s fora da Skill Tree.
/// </summary>
public static class SkillTreePresentationHelper
{
    public static readonly SkillCategoryLegendItem[] LegendItems =
    [
        new(SkillFocusCategory.PhysicalDamage, "Dano Fisico", "Vermelho", new Color(238, 72, 72)),
        new(SkillFocusCategory.MagicEnergyDamage, "Dano Magico / Fluxo", "Azul", new Color(68, 165, 250)),
        new(SkillFocusCategory.VitalDefense, "Vida / Defesa / Cura", "Verde", new Color(72, 212, 102)),
        new(SkillFocusCategory.MobilitySpeed, "Mobilidade / Vel.", "Amarelo", new Color(250, 210, 62)),
        new(SkillFocusCategory.ControlDebuff, "Controle / Debuff", "Roxo", new Color(188, 98, 242)),
        new(SkillFocusCategory.SummonDomainUtility, "Invocacao / Dominio", "Ciano", new Color(52, 220, 232))
    ];

    public static Color GetCategoryColor(SkillFocusCategory category) => category switch
    {
        SkillFocusCategory.PhysicalDamage => new Color(238, 72, 72),
        SkillFocusCategory.MagicEnergyDamage => new Color(68, 165, 250),
        SkillFocusCategory.VitalDefense => new Color(72, 212, 102),
        SkillFocusCategory.MobilitySpeed => new Color(250, 210, 62),
        SkillFocusCategory.ControlDebuff => new Color(188, 98, 242),
        SkillFocusCategory.SummonDomainUtility => new Color(52, 220, 232),
        _ => new Color(195, 205, 225)
    };

    public static string GetCategoryLabel(SkillFocusCategory category) => category switch
    {
        SkillFocusCategory.PhysicalDamage => "Dano Fisico",
        SkillFocusCategory.MagicEnergyDamage => "Dano Magico / Fluxo",
        SkillFocusCategory.VitalDefense => "Vida / Defesa / Cura",
        SkillFocusCategory.MobilitySpeed => "Mobilidade / Velocidade",
        SkillFocusCategory.ControlDebuff => "Controle / Debuff",
        SkillFocusCategory.SummonDomainUtility => "Invocacao / Dominio / Tatico",
        _ => "Geral"
    };

    public static ParsedNodeUpgradeBinding ParseUpgradeBinding(string? targetModifierTag)
    {
        if (string.IsNullOrWhiteSpace(targetModifierTag))
            return new ParsedNodeUpgradeBinding(null, null, null);

        string? ownerSkillId = null;
        string? parentUpgradeId = null;
        string? effectTag = null;

        foreach (var part in targetModifierTag.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("skill:", StringComparison.OrdinalIgnoreCase))
                ownerSkillId = part["skill:".Length..];
            else if (part.StartsWith("subupgrade:", StringComparison.OrdinalIgnoreCase))
                parentUpgradeId = part["subupgrade:".Length..];
            else if (part.StartsWith("effect_", StringComparison.OrdinalIgnoreCase))
                effectTag = part;
        }

        return new ParsedNodeUpgradeBinding(ownerSkillId, parentUpgradeId, effectTag);
    }

    public static SkillFocusCategory ClassifySkill(SpatialSkillDefinition skill)
    {
        var hasDirectHeal = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectHeal);
        var hasDefenseOp = skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.ShieldBarrier or RealtimeEffectOpKind.ParryWindow);
        var hasDamageOp = skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.DirectDamage or RealtimeEffectOpKind.PeriodicDamage);

        if ((hasDirectHeal || hasDefenseOp) && !hasDamageOp)
            return SkillFocusCategory.VitalDefense;

        if (skill.Targeting == SpatialTargetingMode.SpatialDomain ||
            skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.SummonEntity or RealtimeEffectOpKind.SpawnTemporaryWall or RealtimeEffectOpKind.SpawnGroundTrap or RealtimeEffectOpKind.ExpandSpatialDomain) ||
            (skill.ComposablePieces is not null && skill.ComposablePieces.Any(p =>
                p.Kind is ComposablePieceKind.P07_LoadoutFormAndBodyOverride
                    or ComposablePieceKind.P08_AutonomousEntityAndArmy
                    or ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion
                    or ComposablePieceKind.S02_TopologicalLinkAndPocket)))
        {
            return SkillFocusCategory.SummonDomainUtility;
        }

        if (skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.Displacement or RealtimeEffectOpKind.SpeedModifier) ||
            (skill.ComposablePieces is not null && skill.ComposablePieces.Any(p => p.Kind is ComposablePieceKind.P02_KinematicsAndBodyGeometry or ComposablePieceKind.P05_ForceGravityAndTraversal)))
        {
            return SkillFocusCategory.MobilitySpeed;
        }

        if (skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.MovementControl or RealtimeEffectOpKind.ApplyMark or RealtimeEffectOpKind.ConsumeMark or RealtimeEffectOpKind.ResourceDelta) ||
            (skill.ComposablePieces is not null && skill.ComposablePieces.Any(p =>
                p.Kind is ComposablePieceKind.P06_InterceptorNullifierAndAdaptation
                    or ComposablePieceKind.P10_ServerRollContractAndRuleDomain
                    or ComposablePieceKind.P11_ControllerOverrideAndFormChain
                    or ComposablePieceKind.S01_TemporalClockAndRewind
                    or ComposablePieceKind.S03_PerObserverPerceptualFilter)))
        {
            if (!hasDamageOp || skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.MovementControl))
                return SkillFocusCategory.ControlDebuff;
        }

        if (skill.ComposablePieces is not null && skill.ComposablePieces.Any(p => p.Kind == ComposablePieceKind.P03_VitalitySacrificeAndMeters))
            return SkillFocusCategory.VitalDefense;

        var dmgOp = skill.Effects.FirstOrDefault(e => e.Op is RealtimeEffectOpKind.DirectDamage or RealtimeEffectOpKind.PeriodicDamage);
        if (dmgOp is not null)
        {
            return dmgOp.Element switch
            {
                DamageElement.Physical => SkillFocusCategory.PhysicalDamage,
                _ => SkillFocusCategory.MagicEnergyDamage
            };
        }

        return hasDirectHeal || hasDefenseOp
            ? SkillFocusCategory.VitalDefense
            : SkillFocusCategory.MagicEnergyDamage;
    }

    public static SkillFocusCategory ClassifyNode(VariantTreeNodeDefinition node, ImmutableWorldContent content)
    {
        if (!string.IsNullOrWhiteSpace(node.GrantedSkillId) && content.Skills.TryGetValue(node.GrantedSkillId, out var sk))
            return ClassifySkill(sk);

        var binding = ParseUpgradeBinding(node.TargetModifierTag);
        var tag = binding.EffectTag ?? node.TargetModifierTag ?? string.Empty;

        if (tag.Contains("effect_lifesteal", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_thorns_reflect", StringComparison.OrdinalIgnoreCase))
            return SkillFocusCategory.VitalDefense;

        if (tag.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_cd_haste", StringComparison.OrdinalIgnoreCase))
            return SkillFocusCategory.MobilitySpeed;

        if (tag.Contains("effect_slow_chill", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_mark_detonator", StringComparison.OrdinalIgnoreCase))
            return SkillFocusCategory.ControlDebuff;

        if (tag.Contains("effect_crit_surge", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_execute_low_hp", StringComparison.OrdinalIgnoreCase))
            return SkillFocusCategory.PhysicalDamage;

        if (tag.Contains("effect_energy_leech", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_dot_burn", StringComparison.OrdinalIgnoreCase) ||
            tag.Contains("effect_aoe_amplification", StringComparison.OrdinalIgnoreCase))
            return SkillFocusCategory.MagicEnergyDamage;

        if (binding.HasOwnerSkill && content.Skills.TryGetValue(binding.OwnerSkillId!, out var ownerSkill))
            return ClassifySkill(ownerSkill);

        return SkillFocusCategory.SummonDomainUtility;
    }

    public static string TranslateTargeting(SpatialTargetingMode mode) => mode switch
    {
        SpatialTargetingMode.Self => "No proprio personagem",
        SpatialTargetingMode.TargetLock => "Alvo travado",
        SpatialTargetingMode.LinearProjectile => "Projetil em linha reta",
        SpatialTargetingMode.DirectionalMask => "Area direcional a frente",
        SpatialTargetingMode.CenteredMask => "Area ao redor do personagem",
        SpatialTargetingMode.CrosshairTileMask => "Area no SQM mirado",
        SpatialTargetingMode.GroundTrap => "Armadilha no chao",
        SpatialTargetingMode.SpatialDomain => "Expansao de Dominio",
        _ => mode.ToString()
    };

    public static string TranslateElement(DamageElement element) => element switch
    {
        DamageElement.Physical => "Fisico",
        DamageElement.Thermal => "Termico/Fogo",
        DamageElement.Cryo => "Gelo",
        DamageElement.Voltaic => "Eletrico",
        DamageElement.Astral => "Astral/Magico",
        DamageElement.Radiant => "Radiante",
        DamageElement.Umbral => "Umbral/Sombrio",
        DamageElement.Corrosive => "Corrosivo",
        _ => element.ToString()
    };

    public static string TranslateTrigger(SkillTriggerKind trigger) => trigger switch
    {
        SkillTriggerKind.OnDamageTaken => "Ao sofrer dano",
        SkillTriggerKind.OnKill => "Ao abater inimigo",
        SkillTriggerKind.OnHitDealt => "Ao acertar ataque",
        SkillTriggerKind.OnLowVitals => "Com Vida baixa (<=35%)",
        SkillTriggerKind.OnStepMoved => "Ao se movimentar",
        SkillTriggerKind.OnParrySuccess => "Ao aparar ataque",
        SkillTriggerKind.OnFatalDamage => "Ao sofrer dano fatal",
        SkillTriggerKind.BeforeIncomingHit => "Antes de receber golpe",
        _ => "Ativacao manual"
    };

    /// <summary>
    /// Constrói uma explicação clara em português do funcionamento real da skill (mira, efeitos, elementos e mecânicas especiais).
    /// </summary>
    public static string BuildRichSkillExplanation(SpatialSkillDefinition skill, ImmutableWorldContent content)
    {
        var parts = new List<string>();
        var trigger = skill.GetPrimaryTriggerKind();

        if (trigger != SkillTriggerKind.OnManualCast)
        {
            parts.Add($"ATIVACAO PASSIVA ({TranslateTrigger(trigger)}): dispara automaticamente");
        }
        else
        {
            var targetPhrase = skill.Targeting switch
            {
                SpatialTargetingMode.Self => "Ativa no proprio personagem",
                SpatialTargetingMode.TargetLock => $"Acerta o alvo travado em ate {Math.Max(1, skill.RangeSqm)} SQM",
                SpatialTargetingMode.LinearProjectile => $"Dispara um projetil linear ate {Math.Max(1, skill.RangeSqm)} SQM",
                SpatialTargetingMode.DirectionalMask => $"Varre uma area a sua frente ({Math.Max(1, skill.RangeSqm)} SQM)",
                SpatialTargetingMode.CenteredMask => $"Explode em area ao redor de voce ({Math.Max(1, skill.RangeSqm)} SQM)",
                SpatialTargetingMode.CrosshairTileMask => $"Atinge a area no SQM mirado (ate {Math.Max(1, skill.RangeSqm)} SQM)",
                SpatialTargetingMode.GroundTrap => $"Posiciona armadilha no chao (ate {Math.Max(1, skill.RangeSqm)} SQM)",
                SpatialTargetingMode.SpatialDomain => $"Expande um Dominio circular de raio {Math.Clamp(skill.RangeSqm, 1, 7)} SQM",
                _ => $"Alcance de {Math.Max(1, skill.RangeSqm)} SQM"
            };
            parts.Add(targetPhrase);
        }

        foreach (var op in skill.Effects)
        {
            var pct = (int)Math.Round(op.PotencyMultiplier * 100.0);
            var elem = TranslateElement(op.Element);
            var durSec = op.DurationMs > 0 ? $"{op.DurationMs / 1000.0:F1}s" : string.Empty;

            switch (op.Op)
            {
                case RealtimeEffectOpKind.DirectDamage:
                    if (string.Equals(op.StatusOrMarkTag, "passive_reflect_damage", StringComparison.OrdinalIgnoreCase))
                        parts.Add($"devolve parte do dano recebido em {elem} ao agressor");
                    else
                        parts.Add($"causa dano {elem} ({pct}% do Ataque)");
                    break;
                case RealtimeEffectOpKind.PeriodicDamage:
                    parts.Add($"aplica dano continuo {elem} por {durSec}");
                    break;
                case RealtimeEffectOpKind.DirectHeal:
                    parts.Add($"restaura Vida ({pct}% de potencia)");
                    break;
                case RealtimeEffectOpKind.ShieldBarrier:
                    parts.Add($"cria Escudo protetor por {durSec}");
                    break;
                case RealtimeEffectOpKind.ParryWindow:
                    parts.Add($"abre janela de Parry/contra-ataque por {durSec}");
                    break;
                case RealtimeEffectOpKind.MovementControl:
                    parts.Add($"aplica controle/imobilizacao por {durSec}");
                    break;
                case RealtimeEffectOpKind.SpeedModifier:
                    parts.Add(op.PotencyMultiplier >= 1.0
                        ? $"aumenta velocidade de movimento por {durSec}"
                        : $"reduz a velocidade do inimigo por {durSec}");
                    break;
                case RealtimeEffectOpKind.Displacement:
                    parts.Add(op.DisplacementSqm >= 0
                        ? $"desloca/empurra {Math.Max(1, op.DisplacementSqm)} SQM"
                        : $"puxa/avanca {Math.Abs(op.DisplacementSqm)} SQM");
                    break;
                case RealtimeEffectOpKind.ApplyMark:
                    parts.Add($"marca o alvo por {durSec} para combos");
                    break;
                case RealtimeEffectOpKind.ConsumeMark:
                    parts.Add("detona marcas ativas para dano explosivo");
                    break;
                case RealtimeEffectOpKind.SummonEntity:
                    parts.Add($"invoca aliado autonomo por {durSec}");
                    break;
                case RealtimeEffectOpKind.SpawnTemporaryWall:
                    parts.Add($"ergue barreira fisica por {durSec}");
                    break;
                case RealtimeEffectOpKind.SpawnGroundTrap:
                    parts.Add($"arma armadilha explosiva no solo por {durSec}");
                    break;
                case RealtimeEffectOpKind.ResourceDelta:
                    parts.Add(op.PotencyMultiplier >= 0 ? "recupera Energia/Fluxo" : "drena Energia do alvo");
                    break;
                case RealtimeEffectOpKind.ExpandSpatialDomain:
                    parts.Add($"ativa efeitos de Dominio por {durSec}");
                    break;
            }
        }

        if (skill.ComposablePieces is not null)
        {
            foreach (var p in skill.ComposablePieces)
            {
                var pDesc = p.Kind switch
                {
                    ComposablePieceKind.P02_KinematicsAndBodyGeometry => "deslocamento/reposicionamento tatico no grid",
                    ComposablePieceKind.P05_ForceGravityAndTraversal => "manipula gravidade/forca ou troca de posicao",
                    ComposablePieceKind.P07_LoadoutFormAndBodyOverride => "substitui temporariamente sua barra por tecnicas da forma",
                    ComposablePieceKind.P08_AutonomousEntityAndArmy => "controla entidade/clone autonomo",
                    ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion => "interage/amplifica tecnicas no combate",
                    ComposablePieceKind.S01_TemporalClockAndRewind => "manipula tempo (parada ou retorno)",
                    ComposablePieceKind.S02_TopologicalLinkAndPocket => "abre portal espacial ou elo de ligacao",
                    ComposablePieceKind.S03_PerObserverPerceptualFilter => "ativa furtividade ou ilusao perceptual",
                    _ => null
                };
                if (pDesc is not null && !parts.Contains(pDesc))
                    parts.Add(pDesc);
            }
        }

        if (skill.ImpactDelayMs > 0)
            parts.Add($"impacto atrasado em {skill.ImpactDelayMs / 1000.0:F1}s");

        var sentence = string.Join(", ", parts) + ".";
        var glossaryDesc = content.Glossary.Resolve(skill.DescriptionKey);
        if (!string.IsNullOrWhiteSpace(glossaryDesc) &&
            !glossaryDesc.Equals(skill.DescriptionKey, StringComparison.Ordinal) &&
            !glossaryDesc.StartsWith("skill.", StringComparison.Ordinal))
        {
            return $"{sentence} {glossaryDesc}";
        }

        return sentence;
    }

    public static string BuildSkillTacticalStatsLine(SpatialSkillDefinition skill)
    {
        var cdSec = skill.CooldownMs / 1000.0;
        var trigger = skill.GetPrimaryTriggerKind();
        if (trigger != SkillTriggerKind.OnManualCast)
            return $"PASSIVA ({TranslateTrigger(trigger)}) | Recarga int.: {cdSec:F1}s";

        if (skill.Choreography?.SustainedToggle is { } tog)
        {
            var costs = new List<string>();
            if (tog.ResourceDrainPerSecond > 0)
            {
                costs.Add(tog.ResourceDrainRampPerSecond > 0 && tog.MaxResourceDrainPerSecond > tog.ResourceDrainPerSecond
                    ? $"{tog.ResourceDrainPerSecond:0.#}->{tog.MaxResourceDrainPerSecond:0.#} Fluxo/s"
                    : $"{tog.ResourceDrainPerSecond:0.#} Fluxo/s");
            }
            if (tog.TriggerExtraResourceCost > 0)
                costs.Add($"+{tog.TriggerExtraResourceCost}/proc");
            if (tog.HpDrainPerSecond > 0)
            {
                costs.Add(tog.HpDrainRampPerSecond > 0 && tog.MaxHpDrainPerSecond > tog.HpDrainPerSecond
                    ? $"{tog.HpDrainPerSecond:0.#}->{tog.MaxHpDrainPerSecond:0.#} HP/s"
                    : $"{tog.HpDrainPerSecond:0.#} HP/s");
            }
            if (tog.ReservedMaxHpPercent > 0)
                costs.Add($"-{Math.Round(tog.ReservedMaxHpPercent * 100)}% HP Max");
            else if (tog.ReservedMaxHpFlat > 0)
                costs.Add($"-{tog.ReservedMaxHpFlat} HP Max");
            if (tog.ReservedMaxResourcePercent > 0)
                costs.Add($"-{Math.Round(tog.ReservedMaxResourcePercent * 100)}% Fluxo Max");
            else if (tog.ReservedMaxResourceFlat > 0)
                costs.Add($"-{tog.ReservedMaxResourceFlat} Fluxo Max");

            var costStr = costs.Count > 0 ? string.Join(" | ", costs) : $"{skill.ResourceCost} Fluxo";
            return $"ATIVA PASSIVA (Ligar/Desligar) | {costStr} | CD off: {tog.ToggleOffCooldownMs / 1000.0:F1}s";
        }

        var rangeText = skill.Targeting == SpatialTargetingMode.Self ? "Proprio" : $"{Math.Max(1, skill.RangeSqm)} SQM";
        return $"Alcance: {rangeText} | Custo: {skill.ResourceCost} Fluxo | Recarga: {cdSec:F1}s";
    }

    /// <summary>
    /// Monta o plano determinístico de coreografia da mini-arena de demonstração (7×5 SQMs) usando a
    /// geometria REAL de TileMaskGeometry.ProjectMask, ActiveSpatialDomain circular e física real de Displacement/Triggers.
    /// </summary>
    public static SkillPreviewPlan BuildSkillPreviewPlan(SpatialSkillDefinition skill, ImmutableWorldContent content)
    {
        const int cols = 7;
        const int rows = 5;

        static bool InBounds(int x, int y) => x is >= 0 and < cols && y is >= 0 and < rows;
        static List<(int X, int Y)> ProjectRealMask(SpatialSkillDefinition sk, ImmutableWorldContent c, int originX, int originY)
        {
            if (!string.IsNullOrWhiteSpace(sk.TileMaskId) && c.TileMasks.TryGetValue(sk.TileMaskId, out var mask))
            {
                return TileMaskGeometry.ProjectMask(mask, new TileCoord(originX, originY, 0), GridDirection.East, losGrid: null, requireLineOfSight: false)
                    .Where(t => InBounds(t.X, t.Y))
                    .Select(t => (t.X, t.Y))
                    .Distinct()
                    .ToList();
            }
            return [];
        }

        var hasDamage = skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.DirectDamage or RealtimeEffectOpKind.PeriodicDamage or RealtimeEffectOpKind.ConsumeMark);
        var hasHealOrShield = skill.Effects.Any(e => e.Op is RealtimeEffectOpKind.DirectHeal or RealtimeEffectOpKind.ShieldBarrier);
        var hasParry = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.ParryWindow);
        var hasSummon = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.SummonEntity) ||
            (skill.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.P08_AutonomousEntityAndArmy) ?? false);
        var hasWall = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.SpawnTemporaryWall);
        var hasTrap = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.SpawnGroundTrap);
        var dispOp = skill.Effects.FirstOrDefault(e => e.Op == RealtimeEffectOpKind.Displacement);
        var isSwap = skill.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.P05_ForceGravityAndTraversal &&
            p.ForceTraversal?.Mode == ForceAndTraversalOpKind.AtomicSwapPositions) ?? false;

        var trigger = skill.GetPrimaryTriggerKind();
        if (trigger != SkillTriggerKind.OnManualCast)
        {
            switch (trigger)
            {
                case SkillTriggerKind.OnDamageTaken:
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnDamageTaken, cols, rows,
                        HeroStart: (2, 2), HeroEnd: (2, 2),
                        DummyPositions: [(4, 2)],
                        EffectTiles: [(4, 2)],
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                        ActionLabel: "DEVOLVE DANO!");

                case SkillTriggerKind.OnKill:
                {
                    var killOrigin = (3, 2);
                    var maskTiles = ProjectRealMask(skill, content, killOrigin.Item1, killOrigin.Item2);
                    if (maskTiles.Count == 0)
                        maskTiles = ActiveSpatialDomain.GetCircularAreaTiles(new TileCoord(3, 2, 0), 1).Select(t => (t.X, t.Y)).ToList();
                    var surrounding = maskTiles.Where(t => t != (1, 2) && t != killOrigin).Take(3).ToList();
                    var dummies = new List<(int X, int Y)> { killOrigin };
                    dummies.AddRange(surrounding);
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnKillAoe, cols, rows,
                        HeroStart: (1, 2), HeroEnd: (1, 2),
                        DummyPositions: dummies,
                        EffectTiles: maskTiles,
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                        ActionLabel: "AO ABATER!");
                }

                case SkillTriggerKind.OnLowVitals:
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnLowVitals, cols, rows,
                        HeroStart: (2, 2), HeroEnd: (2, 2),
                        DummyPositions: [(4, 2)],
                        EffectTiles: [(2, 2)],
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: true, HasOffensiveDamage: false,
                        ActionLabel: "ESCUDO AUTO!");

                case SkillTriggerKind.OnStepMoved:
                {
                    var stepOrigin = (3, 2);
                    var maskTiles = ProjectRealMask(skill, content, stepOrigin.Item1, stepOrigin.Item2);
                    if (maskTiles.Count == 0)
                        maskTiles = [(2, 1), (3, 1), (4, 1), (2, 3), (3, 3), (4, 3)];
                    var dummies = maskTiles.Where(t => t.Y != 2).Take(2).ToList();
                    if (dummies.Count == 0) dummies.Add((3, 1));
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnStepMoved, cols, rows,
                        HeroStart: (1, 2), HeroEnd: (4, 2),
                        DummyPositions: dummies,
                        EffectTiles: maskTiles,
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                        ActionLabel: "AO MOVER!");
                }

                case SkillTriggerKind.OnParrySuccess:
                {
                    var maskTiles = ProjectRealMask(skill, content, 2, 2);
                    if (maskTiles.Count == 0) maskTiles = [(3, 2), (2, 1), (2, 3)];
                    var dummies = new List<(int X, int Y)> { (3, 2) };
                    foreach (var t in maskTiles)
                        if (t != (2, 2) && t != (3, 2) && dummies.Count < 3) dummies.Add(t);
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnParry, cols, rows,
                        HeroStart: (2, 2), HeroEnd: (2, 2),
                        DummyPositions: dummies,
                        EffectTiles: maskTiles,
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                        ActionLabel: "CONTRA-GOLPE!");
                }

                default: // OnHitDealt ou outros gatilhos reativos
                    return new SkillPreviewPlan(
                        SkillPreviewMode.PassiveOnHitProc, cols, rows,
                        HeroStart: (2, 2), HeroEnd: (2, 2),
                        DummyPositions: [(4, 2)],
                        EffectTiles: [(4, 2)],
                        PerimeterTiles: [],
                        TargetDisplacementDeltaX: dispOp is not null && dispOp.DisplacementSqm > 0 ? 1 : 0,
                        SwapsHeroAndDummy: false,
                        HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                        ActionLabel: "PASSIVA!");
            }
        }

        // 1. Expansão de Domínio -> Área estritamente CIRCULAR centrada no herói em (3, 2)
        if (skill.Targeting == SpatialTargetingMode.SpatialDomain)
        {
            var center = new TileCoord(3, 2, 0);
            var area = ActiveSpatialDomain.GetCircularAreaTiles(center, radiusSqm: 2)
                .Where(t => InBounds(t.X, t.Y))
                .Select(t => (t.X, t.Y))
                .ToList();
            var perim = ActiveSpatialDomain.GetCircularPerimeterTiles(center, radiusSqm: 2)
                .Where(t => InBounds(t.X, t.Y))
                .Select(t => (t.X, t.Y))
                .ToList();
            return new SkillPreviewPlan(
                SkillPreviewMode.CircularDomain, cols, rows,
                HeroStart: (3, 2), HeroEnd: (3, 2),
                DummyPositions: [(1, 2), (5, 2), (3, 0)],
                EffectTiles: area,
                PerimeterTiles: perim,
                TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                HasSummon: hasSummon, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                ActionLabel: "DOMINIO!");
        }

        // 2. CenteredMask -> Herói no centro (3,2) + projeção REAL da TileMask + bonecos sobre tiles atingidos!
        if (skill.Targeting == SpatialTargetingMode.CenteredMask)
        {
            var maskTiles = ProjectRealMask(skill, content, 3, 2);
            if (maskTiles.Count == 0)
                maskTiles = ActiveSpatialDomain.GetCircularAreaTiles(new TileCoord(3, 2, 0), 1).Select(t => (t.X, t.Y)).ToList();

            var candidates = maskTiles.Where(t => t != (3, 2)).ToList();
            var dummies = new List<(int X, int Y)>();
            // Prefere bonecos em lados opostos dentro da máscara real (funciona tanto em anel oco 5x5 quanto em 3x3!)
            var eastTile = candidates.OrderByDescending(t => t.X).ThenBy(t => Math.Abs(t.Y - 2)).FirstOrDefault();
            var westTile = candidates.OrderBy(t => t.X).ThenBy(t => Math.Abs(t.Y - 2)).FirstOrDefault();
            var northTile = candidates.OrderBy(t => t.Y).ThenBy(t => Math.Abs(t.X - 3)).FirstOrDefault();
            if (candidates.Count > 0)
            {
                dummies.Add(eastTile);
                if (westTile != eastTile) dummies.Add(westTile);
                if (northTile != eastTile && northTile != westTile) dummies.Add(northTile);
            }
            else
            {
                dummies.Add((4, 2));
            }

            return new SkillPreviewPlan(
                SkillPreviewMode.AreaMask, cols, rows,
                HeroStart: (3, 2), HeroEnd: (3, 2),
                DummyPositions: dummies,
                EffectTiles: maskTiles,
                PerimeterTiles: [],
                TargetDisplacementDeltaX: dispOp is not null ? Math.Sign(dispOp.DisplacementSqm) : 0,
                SwapsHeroAndDummy: false,
                HasSummon: hasSummon, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: hasDamage ? "-120" : (hasHealOrShield ? "+CURA/ESC" : "AREA!"));
        }

        // 3. DirectionalMask -> Herói em (1,2) olhando Leste + projeção REAL da TileMask (beam = linha reta, wave = 3x3, cone = leque!)
        if (skill.Targeting == SpatialTargetingMode.DirectionalMask)
        {
            var maskTiles = ProjectRealMask(skill, content, 1, 2);
            if (maskTiles.Count == 0)
                maskTiles = [(2, 2), (3, 2), (4, 2)];

            var dummies = new List<(int X, int Y)>();
            // Coloca bonecos SOMENTE nos tiles que a máscara realmente atinge!
            var centerLine = maskTiles.Where(t => t.Y == 2 && t.X >= 3).OrderBy(t => t.X).ToList();
            if (centerLine.Count > 0)
                dummies.Add(centerLine[Math.Min(1, centerLine.Count - 1)]);
            foreach (var side in maskTiles.Where(t => t.Y != 2 && t.X >= 2).OrderBy(t => Math.Abs(t.X - 3)).ThenBy(t => t.Y))
            {
                if (dummies.Count >= 3) break;
                if (!dummies.Contains(side)) dummies.Add(side);
            }
            if (dummies.Count == 0)
                dummies.Add(maskTiles[^1]);

            return new SkillPreviewPlan(
                SkillPreviewMode.AreaMask, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: dummies,
                EffectTiles: maskTiles,
                PerimeterTiles: [],
                TargetDisplacementDeltaX: dispOp is not null ? Math.Clamp(dispOp.DisplacementSqm, -2, 2) : 0,
                SwapsHeroAndDummy: false,
                HasSummon: hasSummon, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: hasWall ? "BARREIRA!" : (hasDamage ? "-120" : "AREA!"));
        }

        // 4. CrosshairTileMask -> Herói em (1,2), mira centrada em (4,2) + projeção REAL da TileMask!
        if (skill.Targeting == SpatialTargetingMode.CrosshairTileMask)
        {
            var maskTiles = ProjectRealMask(skill, content, 4, 2);
            if (maskTiles.Count == 0)
                maskTiles = [(4, 2)];

            var dummies = new List<(int X, int Y)>();
            if (maskTiles.Contains((4, 2))) dummies.Add((4, 2));
            foreach (var t in maskTiles)
            {
                if (dummies.Count >= 3) break;
                if (t != (1, 2) && !dummies.Contains(t)) dummies.Add(t);
            }
            if (dummies.Count == 0) dummies.Add((4, 2));

            return new SkillPreviewPlan(
                hasWall && !hasDamage ? SkillPreviewMode.TemporaryWall : SkillPreviewMode.AreaMask,
                cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: dummies,
                EffectTiles: maskTiles,
                PerimeterTiles: [],
                TargetDisplacementDeltaX: dispOp is not null ? Math.Sign(dispOp.DisplacementSqm) : 0,
                SwapsHeroAndDummy: false,
                HasSummon: hasSummon, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: hasWall ? "BARREIRA!" : (hasDamage ? "-120" : "AREA!"));
        }

        // 5. GroundTrap -> Barreira de parede ou Armadilha que detona quando o inimigo pisa!
        if (skill.Targeting == SpatialTargetingMode.GroundTrap)
        {
            if (hasWall && !hasTrap)
            {
                return new SkillPreviewPlan(
                    SkillPreviewMode.TemporaryWall, cols, rows,
                    HeroStart: (1, 2), HeroEnd: (1, 2),
                    DummyPositions: [(5, 2)],
                    EffectTiles: [(3, 1), (3, 2), (3, 3)],
                    PerimeterTiles: [],
                    TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                    HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                    ActionLabel: "BARREIRA!");
            }

            return new SkillPreviewPlan(
                SkillPreviewMode.GroundTrap, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: [(5, 2)],
                EffectTiles: [(3, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                ActionLabel: "ARMADILHA!");
        }

        // 6. Self -> Parry, Summon, Dash próprio ou Buff/Cura/Escudo próprio!
        if (skill.Targeting == SpatialTargetingMode.Self)
        {
            if (hasParry)
            {
                return new SkillPreviewPlan(
                    SkillPreviewMode.ParryCounter, cols, rows,
                    HeroStart: (2, 2), HeroEnd: (2, 2),
                    DummyPositions: [(3, 2)],
                    EffectTiles: [(2, 2), (3, 2)],
                    PerimeterTiles: [],
                    TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                    HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                    ActionLabel: "APARAR!");
            }

            if (hasSummon)
            {
                return new SkillPreviewPlan(
                    SkillPreviewMode.SummonAlly, cols, rows,
                    HeroStart: (1, 2), HeroEnd: (1, 2),
                    DummyPositions: [(5, 2)],
                    EffectTiles: [(3, 2), (5, 2)],
                    PerimeterTiles: [],
                    TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                    HasSummon: true, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                    ActionLabel: "INVOCADO!");
            }

            var selfDash = dispOp is not null || skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.SpeedModifier && e.PotencyMultiplier >= 1.0);
            if (selfDash)
            {
                return new SkillPreviewPlan(
                    SkillPreviewMode.SelfDash, cols, rows,
                    HeroStart: (1, 2), HeroEnd: (4, 2),
                    DummyPositions: [(5, 2)],
                    EffectTiles: [(2, 2), (3, 2), (4, 2)],
                    PerimeterTiles: [],
                    TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                    HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                    ActionLabel: hasHealOrShield ? "+IMPULSO/ESC" : "+IMPULSO!");
            }

            return new SkillPreviewPlan(
                SkillPreviewMode.SelfBuff, cols, rows,
                HeroStart: (3, 2), HeroEnd: (3, 2),
                DummyPositions: hasDamage ? [(5, 2)] : [],
                EffectTiles: [(3, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: hasHealOrShield ? "+CURA/ESC" : "ATIVADO!");
        }

        // 7. LinearProjectile -> Projétil do herói (1,2) até o boneco (5,2), respeitando push/pull real!
        if (skill.Targeting == SpatialTargetingMode.LinearProjectile)
        {
            var deltaX = dispOp is not null ? Math.Clamp(dispOp.DisplacementSqm, -3, 1) : 0;
            return new SkillPreviewPlan(
                SkillPreviewMode.RangedProjectile, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: [(5, 2)],
                EffectTiles: [(5, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: deltaX,
                SwapsHeroAndDummy: isSwap,
                HasSummon: hasSummon, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: deltaX < 0 ? "PUXAO!" : (deltaX > 0 ? "EMPURRAO!" : "-120"));
        }

        // 8. TargetLock -> Diferencia CORPO-A-CORPO (Range <= 1) vs A DISTÂNCIA (Range > 1), Push vs Pull vs Swap vs Wall vs Summon!
        if (hasWall && !hasDamage)
        {
            return new SkillPreviewPlan(
                SkillPreviewMode.TemporaryWall, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: [(5, 2)],
                EffectTiles: [(3, 1), (3, 2), (3, 3)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: false,
                ActionLabel: "BARREIRA!");
        }

        if (hasSummon)
        {
            return new SkillPreviewPlan(
                SkillPreviewMode.SummonAlly, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: [(5, 2)],
                EffectTiles: [(3, 2), (5, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: 0, SwapsHeroAndDummy: false,
                HasSummon: true, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: true,
                ActionLabel: "INVOCADO!");
        }

        var isMelee = skill.RangeSqm <= 1;
        if (isMelee)
        {
            var pushDx = dispOp is not null ? Math.Clamp(dispOp.DisplacementSqm, 0, 2) : 0;
            return new SkillPreviewPlan(
                SkillPreviewMode.MeleeStrike, cols, rows,
                HeroStart: (2, 2), HeroEnd: (2, 2),
                DummyPositions: [(3, 2)],
                EffectTiles: [(3, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: pushDx,
                SwapsHeroAndDummy: false,
                HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: pushDx > 0 ? "EMPURRAO!" : (hasDamage ? "-120" : "ACERTO!"));
        }
        else
        {
            var dispDx = dispOp is not null ? Math.Clamp(dispOp.DisplacementSqm, -3, 1) : 0;
            return new SkillPreviewPlan(
                SkillPreviewMode.RangedProjectile, cols, rows,
                HeroStart: (1, 2), HeroEnd: (1, 2),
                DummyPositions: [(5, 2)],
                EffectTiles: [(5, 2)],
                PerimeterTiles: [],
                TargetDisplacementDeltaX: dispDx,
                SwapsHeroAndDummy: isSwap,
                HasSummon: false, HasHealOrShield: hasHealOrShield, HasOffensiveDamage: hasDamage,
                ActionLabel: isSwap ? "TROCA!" : (dispDx < 0 ? "PUXAO!" : (dispDx > 0 ? "EMPURRAO!" : "-120")));
        }
    }

    /// <summary>
    /// Renderiza o pequeno vídeo/preview animado da skill (e do efeito da melhoria, se houver) em uma mini-arena Tibia 7×5.
    /// Usa exatamente BuildSkillPreviewPlan (geometria real de TileMask, Domínio circular, Push/Pull/Swap e Gatilhos Passivos).
    /// </summary>
    public static void DrawAnimatedSkillPreview(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ImmutableWorldContent content,
        Rectangle rect,
        SpatialSkillDefinition skill,
        string? upgradeEffectTag,
        ushort heroOutfitId,
        double nowSec)
    {
        var category = ClassifySkill(skill);
        var catColor = GetCategoryColor(category);
        var plan = BuildSkillPreviewPlan(skill, content);

        // Moldura estilo player de vídeo
        DrawBox(sb, sprites, rect, new Color(10, 12, 18), catColor);

        var innerX = rect.X + 6;
        var innerY = rect.Y + 19;
        var innerW = Math.Max(70, rect.Width - 12);
        var innerH = Math.Max(52, rect.Height - 24);
        var tileW = Math.Max(13, Math.Min(innerW / plan.GridCols, innerH / plan.GridRows));
        var gridW = tileW * plan.GridCols;
        var gridH = tileW * plan.GridRows;
        var gridX = innerX + ((innerW - gridW) / 2);
        var gridY = innerY + ((innerH - gridH) / 2);

        // Cabeçalho "DEMO" com indicador piscando
        var recBlink = ((int)(nowSec * 2.5) & 1) == 0;
        sb.Draw(sprites.CircleFilled, new Rectangle(rect.X + 7, rect.Y + 6, 7, 7), recBlink ? new Color(245, 65, 65) : new Color(120, 35, 35));
        var headerText = skill.IsPassiveActivation
            ? $"DEMO PASSIVA: {TranslateTrigger(skill.GetPrimaryTriggerKind())}"
            : $"DEMO: {GetCategoryLabel(category)}";
        var fittedHeader = WrapLines(font, headerText, rect.Width - 26, scale: 1).FirstOrDefault() ?? headerText;
        font.DrawOutlined(sb, fittedHeader, rect.X + 18, rect.Y + 4, catColor, scale: 1);

        // 1. Piso da mini-arena 7×5
        var floorTex = sprites.GetTerrainTexture(TerrainTileKind.DungeonFloor, 0);
        for (var gy = 0; gy < plan.GridRows; gy++)
        {
            for (var gx = 0; gx < plan.GridCols; gx++)
            {
                var tx = gridX + (gx * tileW);
                var ty = gridY + (gy * tileW);
                sb.Draw(floorTex, new Rectangle(tx, ty, tileW, tileW), new Color(180, 190, 206));
            }
        }

        // Ciclo contínuo de 2.6s (0..1)
        const double cycleDuration = 2.6;
        var cycle = (float)((nowSec % cycleDuration) / cycleDuration);

        var heroTileX = (float)plan.HeroStart.X;
        var heroTileY = (float)plan.HeroStart.Y;
        var hasHasteUpgrade = !string.IsNullOrEmpty(upgradeEffectTag) && upgradeEffectTag.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase);

        if (plan.Mode is SkillPreviewMode.SelfDash or SkillPreviewMode.PassiveOnStepMoved && cycle is >= 0.16f and < 0.84f)
        {
            var t = Math.Clamp((cycle - 0.16f) / 0.42f, 0f, 1f);
            heroTileX = MathHelper.Lerp(plan.HeroStart.X, plan.HeroEnd.X, t);
            heroTileY = MathHelper.Lerp(plan.HeroStart.Y, plan.HeroEnd.Y, t);
        }
        else if (plan.SwapsHeroAndDummy && plan.DummyPositions.Count > 0 && cycle is >= 0.48f and < 0.88f)
        {
            heroTileX = plan.DummyPositions[0].X;
            heroTileY = plan.DummyPositions[0].Y;
        }
        else if (hasHasteUpgrade && cycle is >= 0.50f and < 0.88f)
        {
            var boostT = Math.Clamp((cycle - 0.50f) / 0.30f, 0f, 1f);
            heroTileX = Math.Clamp(plan.HeroStart.X + boostT, 0f, plan.GridCols - 1f);
        }

        var (vfxSheet, _, frameCount, vfxFw, vfxFh) = sprites.GetSkillVisualSheetAndFrame0(skill.Visual);
        var vfxPhaseStart = plan.Mode is SkillPreviewMode.PassiveOnDamageTaken or SkillPreviewMode.PassiveOnKillAoe or SkillPreviewMode.PassiveOnLowVitals or SkillPreviewMode.PassiveOnParry or SkillPreviewMode.GroundTrap
            ? 0.44f
            : 0.18f;
        var vfxActive = cycle >= vfxPhaseStart && cycle < 0.88f;
        var vfxNorm = Math.Clamp((cycle - vfxPhaseStart) / Math.Max(0.1f, 0.88f - vfxPhaseStart), 0f, 0.999f);
        var vfxFrame = Math.Clamp((int)(vfxNorm * frameCount), 0, frameCount - 1);
        var vfxSrc = new Rectangle(vfxFrame * vfxFw, 0, vfxFw, vfxFh);

        // 2. Desenha destaque sutil dos tiles de área / domínio circular ANTES das entidades
        if (vfxActive && plan.Mode == SkillPreviewMode.CircularDomain)
        {
            foreach (var (ax, ay) in plan.EffectTiles)
            {
                var fx = gridX + (ax * tileW);
                var fy = gridY + (ay * tileW);
                sb.Draw(sprites.WhitePixel, new Rectangle(fx, fy, tileW, tileW), catColor * 0.24f);
            }
            foreach (var (px, py) in plan.PerimeterTiles)
            {
                var fx = gridX + (px * tileW);
                var fy = gridY + (py * tileW);
                sb.Draw(vfxSheet, new Rectangle(fx - 2, fy - 2, tileW + 4, tileW + 4), vfxSrc, new Color(255, 255, 255, 235));
            }
        }
        else if (plan.Mode == SkillPreviewMode.GroundTrap)
        {
            var trapTile = plan.EffectTiles[0];
            var tx = gridX + (trapTile.X * tileW);
            var ty = gridY + (trapTile.Y * tileW);
            sb.Draw(sprites.CircleRing, new Rectangle(tx + 1, ty + 1, tileW - 2, tileW - 2), catColor);
        }
        else if (vfxActive && plan.Mode == SkillPreviewMode.TemporaryWall)
        {
            var mwTex = sprites.GetMagicWallTexture(((int)(nowSec * 6.0)) & 3);
            foreach (var (wx, wy) in plan.EffectTiles)
            {
                var fx = gridX + (wx * tileW);
                var fy = gridY + (wy * tileW);
                sb.Draw(mwTex, new Rectangle(fx, fy, tileW, tileW), Color.White);
                sb.Draw(vfxSheet, new Rectangle(fx - 2, fy - 2, tileW + 4, tileW + 4), vfxSrc, new Color(255, 255, 255, 165));
            }
        }

        // 3. Desenha Herói
        var heroPxX = gridX + (int)MathF.Round(heroTileX * tileW);
        var heroPxY = gridY + (int)MathF.Round(heroTileY * tileW);
        var heroWalkPhase = (plan.Mode is SkillPreviewMode.SelfDash or SkillPreviewMode.PassiveOnStepMoved || hasHasteUpgrade) && cycle is >= 0.16f and < 0.84f
            ? (((int)(nowSec * 10) & 3) | 1)
            : 0;
        var heroHurt = plan.Mode is SkillPreviewMode.PassiveOnDamageTaken or SkillPreviewMode.PassiveOnLowVitals && cycle is >= 0.16f and < 0.44f;
        var heroTex = sprites.GetOutfitTexture(heroOutfitId == 0 ? (ushort)128 : heroOutfitId, GridDirection.East, heroWalkPhase);
        sb.Draw(heroTex, new Rectangle(heroPxX - 3, heroPxY - 5, tileW + 6, tileW + 6), heroHurt ? new Color(255, 145, 145) : Color.White);

        if (plan.Mode == SkillPreviewMode.PassiveOnLowVitals)
        {
            var heroHpPct = cycle < 0.46f ? 0.25f : 0.65f;
            sb.Draw(sprites.WhitePixel, new Rectangle(heroPxX + 1, heroPxY - 6, tileW - 2, 3), Color.Black);
            sb.Draw(sprites.WhitePixel, new Rectangle(heroPxX + 2, heroPxY - 5, (int)((tileW - 4) * heroHpPct), 2), heroHpPct < 0.35f ? new Color(245, 65, 65) : new Color(75, 235, 115));
        }

        if ((plan.Mode is SkillPreviewMode.ParryCounter or SkillPreviewMode.PassiveOnParry or SkillPreviewMode.PassiveOnLowVitals) && cycle >= 0.35f && cycle < 0.85f)
        {
            sb.Draw(sprites.CircleRing, new Rectangle(heroPxX - 4, heroPxY - 4, tileW + 8, tileW + 8), new Color(110, 245, 185, 230));
        }

        // 4. Desenha Bonecos Alvo (com push/pull/swap/morte real!)
        var dummyTex = sprites.GetOutfitTexture(27, GridDirection.West, 0);
        var primaryDummyPx = new Point(gridX + (4 * tileW), gridY + (2 * tileW));

        for (var i = 0; i < plan.DummyPositions.Count; i++)
        {
            var dStart = plan.DummyPositions[i];
            float dx = dStart.X;
            float dy = dStart.Y;

            // Fase 1 de inimigo avançando em Parry / PassiveOnDamageTaken / GroundTrap
            if (i == 0 && plan.Mode == SkillPreviewMode.GroundTrap && cycle >= 0.14f)
            {
                var walkT = Math.Clamp((cycle - 0.14f) / 0.30f, 0f, 1f);
                dx = MathHelper.Lerp(dStart.X, plan.EffectTiles[0].X, walkT);
            }
            else if (i == 0 && plan.Mode is SkillPreviewMode.PassiveOnDamageTaken or SkillPreviewMode.ParryCounter or SkillPreviewMode.PassiveOnParry or SkillPreviewMode.PassiveOnLowVitals && cycle is >= 0.14f and < 0.42f)
            {
                var lunge = MathF.Sin(((cycle - 0.14f) / 0.28f) * MathF.PI);
                dx = dStart.X - (lunge * 0.7f);
            }
            else if (plan.SwapsHeroAndDummy && i == 0 && cycle is >= 0.48f and < 0.88f)
            {
                dx = plan.HeroStart.X;
                dy = plan.HeroStart.Y;
            }
            else if (plan.TargetDisplacementDeltaX != 0 && cycle is >= 0.48f and < 0.88f)
            {
                var dispT = Math.Clamp((cycle - 0.48f) / 0.24f, 0f, 1f);
                var targetX = Math.Clamp(dStart.X + plan.TargetDisplacementDeltaX, Math.Min(plan.HeroStart.X + 1, dStart.X), plan.GridCols - 1);
                dx = MathHelper.Lerp(dStart.X, targetX, dispT);
            }

            var dPxX = gridX + (int)MathF.Round(dx * tileW);
            var dPxY = gridY + (int)MathF.Round(dy * tileW);
            if (i == 0) primaryDummyPx = new Point(dPxX, dPxY);

            var isKilledPrimary = plan.Mode == SkillPreviewMode.PassiveOnKillAoe && i == 0 && cycle >= 0.42f;
            var isHit = plan.HasOffensiveDamage && (
                (plan.Mode == SkillPreviewMode.PassiveOnKillAoe && i == 0 && cycle >= 0.20f) ||
                (plan.Mode == SkillPreviewMode.PassiveOnKillAoe && i > 0 && cycle is >= 0.48f and < 0.88f) ||
                (plan.Mode != SkillPreviewMode.PassiveOnKillAoe && vfxActive && cycle >= vfxPhaseStart + 0.12f));

            var tint = isKilledPrimary
                ? new Color(160, 80, 80, 95)
                : (isHit ? new Color(255, 145, 145) : Color.White);
            sb.Draw(dummyTex, new Rectangle(dPxX - 3, dPxY - 5, tileW + 6, tileW + 6), tint);

            var hpPct = isKilledPrimary ? 0f : (isHit ? 0.52f : 1.0f);
            sb.Draw(sprites.WhitePixel, new Rectangle(dPxX + 1, dPxY - 6, tileW - 2, 3), Color.Black);
            if (hpPct > 0f)
                sb.Draw(sprites.WhitePixel, new Rectangle(dPxX + 2, dPxY - 5, (int)((tileW - 4) * hpPct), 2), isHit ? new Color(245, 95, 70) : new Color(65, 225, 95));
        }

        // Invocação aparecendo e atacando
        if (plan.HasSummon && cycle >= 0.24f)
        {
            var sumTex = sprites.GetOutfitTexture(67, GridDirection.East, 0);
            var sumX = gridX + (3 * tileW);
            var sumY = gridY + (2 * tileW);
            sb.Draw(sumTex, new Rectangle(sumX - 2, sumY - 4, tileW + 4, tileW + 4), new Color(185, 245, 255));
        }

        // 5. Animação do VFX real da skill
        if (vfxActive)
        {
            if (plan.Mode is SkillPreviewMode.RangedProjectile or SkillPreviewMode.PassiveOnDamageTaken)
            {
                var pT = Math.Clamp((cycle - vfxPhaseStart) / 0.26f, 0f, 1f);
                var drawX = (int)MathF.Round(MathHelper.Lerp(heroPxX, primaryDummyPx.X, pT));
                var drawY = (int)MathF.Round(MathHelper.Lerp(heroPxY, primaryDummyPx.Y, pT));
                var size = pT < 1f ? tileW + 6 : tileW + 14;
                sb.Draw(vfxSheet, new Rectangle(drawX - ((size - tileW) / 2), drawY - ((size - tileW) / 2), size, size), vfxSrc, Color.White);
            }
            else if (plan.Mode is SkillPreviewMode.SelfBuff or SkillPreviewMode.PassiveOnLowVitals)
            {
                sb.Draw(vfxSheet, new Rectangle(heroPxX - 8, heroPxY - 8, tileW + 16, tileW + 16), vfxSrc, Color.White);
            }
            else if (plan.Mode != SkillPreviewMode.CircularDomain && plan.Mode != SkillPreviewMode.TemporaryWall)
            {
                foreach (var (ax, ay) in plan.EffectTiles)
                {
                    var fx = gridX + (ax * tileW);
                    var fy = gridY + (ay * tileW);
                    sb.Draw(vfxSheet, new Rectangle(fx - 2, fy - 2, tileW + 4, tileW + 4), vfxSrc, new Color(255, 255, 255, 232));
                }
            }
        }

        // 6. Rótulo de impacto / efeito da melhoria (estritamente dentro da área interna do vídeo!)
        if (cycle >= vfxPhaseStart + 0.14f && cycle < 0.90f)
        {
            var floatUp = (int)((cycle - (vfxPhaseStart + 0.14f)) * 18f);
            var anchorPx = plan.Mode is SkillPreviewMode.SelfBuff or SkillPreviewMode.SelfDash or SkillPreviewMode.PassiveOnLowVitals
                ? new Point(heroPxX, heroPxY)
                : primaryDummyPx;
            var lblW = font.MeasureWidth(plan.ActionLabel, 1);
            var lx = Math.Clamp(anchorPx.X + ((tileW - lblW) / 2), rect.X + 6, Math.Max(rect.X + 6, rect.Right - lblW - 6));
            var ly = Math.Clamp(anchorPx.Y - 8 - floatUp, innerY + 2, rect.Bottom - 14);
            font.DrawOutlined(sb, plan.ActionLabel, lx, ly, catColor, scale: 1);

            if (!string.IsNullOrEmpty(upgradeEffectTag))
            {
                var (upLabel, upCol, onHero) = upgradeEffectTag switch
                {
                    var t when t.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase) => ("+VELOCIDADE!", new Color(255, 222, 72), true),
                    var t when t.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase) => ("+ESCUDO!", new Color(82, 235, 130), true),
                    var t when t.Contains("effect_lifesteal", StringComparison.OrdinalIgnoreCase) => ("+ROUBO VIDA", new Color(82, 235, 130), true),
                    var t when t.Contains("effect_energy_leech", StringComparison.OrdinalIgnoreCase) => ("+ENERGIA", new Color(82, 185, 255), true),
                    var t when t.Contains("effect_dot_burn", StringComparison.OrdinalIgnoreCase) => ("QUEIMADURA!", new Color(255, 145, 62), false),
                    var t when t.Contains("effect_slow_chill", StringComparison.OrdinalIgnoreCase) => ("LENTIDAO!", new Color(195, 115, 250), false),
                    var t when t.Contains("effect_crit_surge", StringComparison.OrdinalIgnoreCase) => ("CRITICO!", new Color(255, 88, 88), false),
                    var t when t.Contains("effect_execute_low_hp", StringComparison.OrdinalIgnoreCase) => ("EXECUCAO!", new Color(255, 72, 72), false),
                    var t when t.Contains("effect_cd_haste", StringComparison.OrdinalIgnoreCase) => ("-RECARGA", new Color(255, 222, 72), true),
                    var t when t.Contains("effect_thorns_reflect", StringComparison.OrdinalIgnoreCase) => ("ESPINHOS!", new Color(82, 235, 130), true),
                    var t when t.Contains("effect_aoe_amplification", StringComparison.OrdinalIgnoreCase) => ("+AREA!", new Color(82, 185, 255), false),
                    var t when t.Contains("effect_mark_detonator", StringComparison.OrdinalIgnoreCase) => ("SELO DETON!", new Color(195, 115, 250), false),
                    _ => (string.Empty, Color.White, true)
                };

                if (!string.IsNullOrEmpty(upLabel))
                {
                    var uw = font.MeasureWidth(upLabel, 1);
                    var ux = Math.Clamp((onHero ? heroPxX : primaryDummyPx.X) + ((tileW - uw) / 2), rect.X + 6, Math.Max(rect.X + 6, rect.Right - uw - 6));
                    var uy = Math.Clamp((onHero ? heroPxY : primaryDummyPx.Y) + tileW - 4, innerY + 12, rect.Bottom - 14);
                    if (onHero && upgradeEffectTag.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase))
                        sb.Draw(sprites.CircleRing, new Rectangle(heroPxX - 4, heroPxY - 4, tileW + 8, tileW + 8), new Color(82, 235, 130, 210));
                    font.DrawOutlined(sb, upLabel, ux, uy, upCol, scale: 1);
                }
            }
        }
    }

    /// <summary>
    /// Desenha o tooltip detalhado de skill ao pairar o mouse fora da Skill Tree por >= 1.0s.
    /// </summary>
    public static void DrawSkillHoverTooltip(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        string skillId,
        Point mousePos,
        int viewportW,
        int viewportH)
    {
        if (!hud.Content.Skills.TryGetValue(skillId, out var skill))
            return;

        var cat = ClassifySkill(skill);
        var catCol = GetCategoryColor(cat);
        var name = hud.Content.Glossary.Resolve(skill.NameKey);
        var richDesc = BuildRichSkillExplanation(skill, hud.Content);
        var statsLine = BuildSkillTacticalStatsLine(skill);

        // Lista eventuais melhorias alocadas na árvore que pertencem especificamente a esta skill
        var activeUpgrades = new List<string>();
        if (hud.TreeState is not null)
        {
            var alloc = new HashSet<string>(hud.TreeState.AllocatedNodeOrBridgeIds, StringComparer.Ordinal);
            foreach (var variant in hud.GetResolvedTreeVariants())
            {
                foreach (var n in variant.Nodes)
                {
                    if (!alloc.Contains(n.NodeId))
                        continue;
                    var bind = ParseUpgradeBinding(n.TargetModifierTag);
                    if (string.Equals(bind.OwnerSkillId, skill.Id, StringComparison.Ordinal))
                        activeUpgrades.Add(hud.Content.Glossary.Resolve(n.NameKey));
                }
            }
        }

        var boxW = Math.Clamp(viewportW - 24, 340, 480);
        var textMaxW = boxW - 24;
        var headerTextW = Math.Max(120, boxW - 72);
        var lineH = font.LineHeight(1) + 3;

        var nameLines = WrapLines(font, name, headerTextW, scale: 1);
        var catLines = WrapLines(font, $"[{GetCategoryLabel(cat)}] {TranslateTargeting(skill.Targeting)}", headerTextW, scale: 1);
        var statsLines = WrapLines(font, statsLine, textMaxW, scale: 1);
        var wrappedDesc = WrapLines(font, richDesc, textMaxW, scale: 1);

        var upgradeWrapped = new List<string>();
        foreach (var upName in activeUpgrades.Take(3))
            upgradeWrapped.AddRange(WrapLines(font, $"+ {upName}", textMaxW, scale: 1));

        var headerTextH = ((nameLines.Count + catLines.Count) * lineH) + 2;
        var headerH = Math.Max(46, headerTextH);
        var bodyH = (statsLines.Count * lineH) + 6 + (wrappedDesc.Count * lineH) +
            (upgradeWrapped.Count > 0 ? (10 + lineH + (upgradeWrapped.Count * lineH)) : 0);
        var boxH = Math.Min(viewportH - 20, 22 + headerH + 8 + bodyH + 10);

        var bx = mousePos.X + 16;
        var by = mousePos.Y - boxH - 12;
        if (bx + boxW > viewportW - 10) bx = viewportW - boxW - 10;
        if (bx < 10) bx = 10;
        if (by < 10) by = Math.Min(viewportH - boxH - 10, mousePos.Y + 22);
        if (by < 10) by = 10;

        var maxDrawY = by + boxH - 8;
        DrawBox(sb, sprites, new Rectangle(bx, by, boxW, boxH), new Color(16, 18, 26, 244), catCol);

        // Ícone + Nome + Categoria (com quebra de linha estrita dentro de headerTextW)
        var (sheet, sheetSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(skill.Visual);
        DrawBox(sb, sprites, new Rectangle(bx + 10, by + 10, 42, 42), new Color(24, 28, 40), catCol);
        sb.Draw(sheet, new Rectangle(bx + 13, by + 13, 36, 36), sheetSrc0, Color.White);

        var hy = by + 10;
        foreach (var nl in nameLines)
        {
            if (hy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, nl, bx + 60, hy, Color.White, scale: 1);
            hy += lineH;
        }
        foreach (var cl in catLines)
        {
            if (hy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, cl, bx + 60, hy, catCol, scale: 1);
            hy += lineH;
        }

        var cy = Math.Max(by + 58, hy + 6);
        foreach (var sl in statsLines)
        {
            if (cy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, sl, bx + 12, cy, new Color(255, 224, 140), scale: 1);
            cy += lineH;
        }
        cy += 4;

        foreach (var line in wrappedDesc)
        {
            if (cy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, line, bx + 12, cy, new Color(215, 225, 240), scale: 1);
            cy += lineH;
        }

        if (upgradeWrapped.Count > 0 && cy + (lineH * 2) <= maxDrawY)
        {
            cy += 6;
            font.DrawOutlined(sb, "MELHORIAS ATIVAS NESTA SKILL:", bx + 12, cy, new Color(135, 245, 175), scale: 1);
            cy += lineH;
            foreach (var ul in upgradeWrapped)
            {
                if (cy + lineH > maxDrawY) break;
                font.DrawOutlined(sb, ul, bx + 12, cy, new Color(180, 248, 200), scale: 1);
                cy += lineH;
            }
        }
    }

    public static List<string> WrapLines(TibiaMiniFont font, string text, int maxW, int scale)
    {
        var stepX = Math.Max(1, TibiaMiniFont.GetEffectiveMetrics(scale).StepX);
        return WrapLinesByCharWidth(text, maxW, stepX);
    }

    /// <summary>
    /// Quebra linhas por palavra e, caso alguma palavra isolada ultrapasse maxW, divide a palavra
    /// garantindo matematicamente que NENHUMA linha exceda maxW em qualquer tamanho de fonte.
    /// </summary>
    public static List<string> WrapLinesByCharWidth(string text, int maxW, int stepX)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return lines;

        var safeStep = Math.Max(1, stepX);
        var maxCharsPerLine = Math.Max(4, maxW / safeStep);
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cur = string.Empty;

        foreach (var rawWord in words)
        {
            var word = rawWord;
            while (word.Length > maxCharsPerLine)
            {
                if (!string.IsNullOrEmpty(cur))
                {
                    lines.Add(cur);
                    cur = string.Empty;
                }
                lines.Add(word[..maxCharsPerLine]);
                word = word[maxCharsPerLine..];
            }

            if (string.IsNullOrEmpty(word))
                continue;

            var cand = string.IsNullOrEmpty(cur) ? word : $"{cur} {word}";
            if (cand.Length > maxCharsPerLine && !string.IsNullOrEmpty(cur))
            {
                lines.Add(cur);
                cur = word;
            }
            else
            {
                cur = cand;
            }
        }

        if (!string.IsNullOrEmpty(cur))
            lines.Add(cur);
        return lines;
    }

    private static void DrawBox(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color fill, Color border)
    {
        TibiaUiTheme.DrawTooltipBox(sb, sprites, rect, border);
    }
}
