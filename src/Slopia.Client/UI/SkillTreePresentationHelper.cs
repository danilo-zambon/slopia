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

    /// <summary>
    /// Constrói uma explicação clara em português do funcionamento real da skill (mira, efeitos, elementos e mecânicas especiais).
    /// </summary>
    public static string BuildRichSkillExplanation(SpatialSkillDefinition skill, ImmutableWorldContent content)
    {
        var parts = new List<string>();

        var targetPhrase = skill.Targeting switch
        {
            SpatialTargetingMode.Self => "Ativa no proprio personagem",
            SpatialTargetingMode.TargetLock => $"Acerta o alvo travado em ate {Math.Max(1, skill.RangeSqm)} SQM",
            SpatialTargetingMode.LinearProjectile => $"Dispara um projetil linear ate {Math.Max(1, skill.RangeSqm)} SQM",
            SpatialTargetingMode.DirectionalMask => $"Varre uma area a sua frente ({Math.Max(1, skill.RangeSqm)} SQM)",
            SpatialTargetingMode.CenteredMask => $"Explode em area ao redor de voce ({Math.Max(1, skill.RangeSqm)} SQM)",
            SpatialTargetingMode.CrosshairTileMask => $"Atinge a area no SQM mirado (ate {Math.Max(1, skill.RangeSqm)} SQM)",
            SpatialTargetingMode.GroundTrap => $"Posiciona armadilha no chao (ate {Math.Max(1, skill.RangeSqm)} SQM)",
            SpatialTargetingMode.SpatialDomain => $"Expande um Dominio Espacial de raio {Math.Clamp(skill.RangeSqm, 1, 6)} SQM",
            _ => $"Alcance de {Math.Max(1, skill.RangeSqm)} SQM"
        };
        parts.Add(targetPhrase);

        foreach (var op in skill.Effects)
        {
            var pct = (int)Math.Round(op.PotencyMultiplier * 100.0);
            var elem = TranslateElement(op.Element);
            var durSec = op.DurationMs > 0 ? $"{op.DurationMs / 1000.0:F1}s" : string.Empty;

            switch (op.Op)
            {
                case RealtimeEffectOpKind.DirectDamage:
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
        var rangeText = skill.Targeting == SpatialTargetingMode.Self ? "Proprio" : $"{Math.Max(1, skill.RangeSqm)} SQM";
        return $"Alcance: {rangeText} | Custo: {skill.ResourceCost} Fluxo | Recarga: {cdSec:F1}s";
    }

    /// <summary>
    /// Renderiza o pequeno vídeo/preview animado da skill (e do efeito da melhoria, se houver) em uma mini-arena Tibia.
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

        // Moldura estilo player de vídeo
        DrawBox(sb, sprites, rect, new Color(10, 12, 18), catColor);

        const int cols = 7;
        const int rows = 3;
        var innerX = rect.X + 6;
        var innerY = rect.Y + 20;
        var innerW = Math.Max(70, rect.Width - 12);
        var innerH = Math.Max(48, rect.Height - 26);
        var tileW = Math.Max(18, Math.Min(innerW / cols, innerH / rows));
        var gridW = tileW * cols;
        var gridH = tileW * rows;
        var gridX = innerX + ((innerW - gridW) / 2);
        var gridY = innerY + ((innerH - gridH) / 2);

        // Cabeçalho "VIDEO PREVIEW" com indicador piscando
        var recBlink = ((int)(nowSec * 2.5) & 1) == 0;
        sb.Draw(sprites.CircleFilled, new Rectangle(rect.X + 7, rect.Y + 6, 8, 8), recBlink ? new Color(245, 65, 65) : new Color(120, 35, 35));
        font.DrawOutlined(sb, $"DEMO: {GetCategoryLabel(category)}", rect.X + 19, rect.Y + 4, catColor, scale: 1);

        // 1. Piso da mini-arena
        var floorTex = sprites.GetTerrainTexture(TerrainTileKind.DungeonFloor, 0);
        for (var gy = 0; gy < rows; gy++)
        {
            for (var gx = 0; gx < cols; gx++)
            {
                var tx = gridX + (gx * tileW);
                var ty = gridY + (gy * tileW);
                sb.Draw(floorTex, new Rectangle(tx, ty, tileW, tileW), new Color(185, 195, 210));
            }
        }

        // Ciclo contínuo de 2.4s (0..1)
        const double cycleDuration = 2.4;
        var cycle = (float)((nowSec % cycleDuration) / cycleDuration);

        var heroGridX = 1;
        var heroGridY = 1;
        var dummyGridX = 5;
        var dummyGridY = 1;

        var isDash = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.Displacement) ||
            (skill.ComposablePieces?.Any(p => p.Kind is ComposablePieceKind.P02_KinematicsAndBodyGeometry or ComposablePieceKind.P05_ForceGravityAndTraversal) ?? false);
        var isSelf = skill.Targeting == SpatialTargetingMode.Self;
        var isSummon = skill.Effects.Any(e => e.Op == RealtimeEffectOpKind.SummonEntity) ||
            (skill.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.P08_AutonomousEntityAndArmy) ?? false);
        var isProjectile = skill.Targeting == SpatialTargetingMode.LinearProjectile ||
            (skill.Targeting == SpatialTargetingMode.TargetLock && skill.RangeSqm > 1);
        var isAoe = skill.Targeting is SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CenteredMask or SpatialTargetingMode.CrosshairTileMask or SpatialTargetingMode.SpatialDomain or SpatialTargetingMode.GroundTrap;

        // Posição animada do herói (avança se for dash ou se tiver upgrade de velocidade!)
        var heroDrawTileX = (float)heroGridX;
        var hasHasteUpgrade = !string.IsNullOrEmpty(upgradeEffectTag) && upgradeEffectTag.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase);
        if (isDash && cycle is >= 0.20f and < 0.78f)
        {
            var dashT = Math.Clamp((cycle - 0.20f) / 0.28f, 0f, 1f);
            heroDrawTileX = MathHelper.Lerp(1f, 4f, dashT);
        }
        else if (hasHasteUpgrade && cycle is >= 0.45f and < 0.88f)
        {
            var boostT = Math.Clamp((cycle - 0.45f) / 0.35f, 0f, 1f);
            heroDrawTileX = MathHelper.Lerp(1f, 2.35f, boostT);
        }

        var vfxSheet = sprites.GetProceduralSkillVfxSheet(skill.Visual);
        var frameCount = Math.Max(1, vfxSheet.Width / 64);
        var vfxFrame = Math.Clamp((int)(((cycle - 0.18f) / 0.65f) * frameCount), 0, frameCount - 1);
        var vfxSrc = new Rectangle(vfxFrame * 64, 0, 64, 64);

        // 2. Desenha Herói e Boneco(s) Alvo
        var heroPxX = gridX + (int)MathF.Round(heroDrawTileX * tileW);
        var heroPxY = gridY + (heroGridY * tileW);
        var heroWalkPhase = (isDash || hasHasteUpgrade) && cycle is >= 0.20f and < 0.80f ? (((int)(nowSec * 10) & 3) | 1) : 0;
        var heroTex = sprites.GetOutfitTexture(heroOutfitId == 0 ? (ushort)128 : heroOutfitId, GridDirection.East, heroWalkPhase);
        sb.Draw(heroTex, new Rectangle(heroPxX - 4, heroPxY - 6, tileW + 6, tileW + 6), Color.White);

        var dummyHit = !isSelf && cycle is >= 0.52f and < 0.88f;
        var dummyHpPct = dummyHit ? 0.55f : 1.0f;
        var dummyPxX = gridX + (dummyGridX * tileW);
        var dummyPxY = gridY + (dummyGridY * tileW);
        var dummyTex = sprites.GetOutfitTexture(27, GridDirection.West, 0);
        sb.Draw(dummyTex, new Rectangle(dummyPxX - 4, dummyPxY - 6, tileW + 6, tileW + 6), dummyHit ? new Color(255, 165, 165) : Color.White);
        // Barra de vida do boneco
        sb.Draw(sprites.WhitePixel, new Rectangle(dummyPxX + 2, dummyPxY - 7, tileW - 4, 4), Color.Black);
        sb.Draw(sprites.WhitePixel, new Rectangle(dummyPxX + 3, dummyPxY - 6, (int)((tileW - 6) * dummyHpPct), 2), dummyHit ? new Color(245, 95, 70) : new Color(65, 225, 95));

        if (isAoe)
        {
            // Bonecos secundários para demonstrar área!
            var sub1Y = gridY;
            var sub2Y = gridY + (2 * tileW);
            var subX = gridX + (4 * tileW);
            sb.Draw(dummyTex, new Rectangle(subX - 2, sub1Y - 4, tileW + 2, tileW + 2), dummyHit ? new Color(255, 165, 165) : new Color(220, 220, 230));
            sb.Draw(dummyTex, new Rectangle(subX - 2, sub2Y - 4, tileW + 2, tileW + 2), dummyHit ? new Color(255, 165, 165) : new Color(220, 220, 230));
        }

        // Invocação aparecendo ao lado do herói
        if (isSummon && cycle >= 0.28f)
        {
            var sumTex = sprites.GetOutfitTexture(67, GridDirection.East, 0);
            sb.Draw(sumTex, new Rectangle(gridX + (2 * tileW) - 2, gridY - 2, tileW + 2, tileW + 2), new Color(185, 245, 255));
        }

        // 3. Animação do VFX real da skill
        if (cycle is >= 0.16f and < 0.84f)
        {
            if (isProjectile)
            {
                var pT = Math.Clamp((cycle - 0.16f) / 0.36f, 0f, 1f);
                if (pT < 1f)
                {
                    var px = (int)MathF.Round(MathHelper.Lerp(heroPxX + (tileW * 0.5f), dummyPxX, pT));
                    sb.Draw(vfxSheet, new Rectangle(px - 6, heroPxY - 4, tileW + 10, tileW + 10), vfxSrc, Color.White);
                }
                else
                {
                    sb.Draw(vfxSheet, new Rectangle(dummyPxX - 8, dummyPxY - 8, tileW + 16, tileW + 16), vfxSrc, Color.White);
                }
            }
            else if (isSelf)
            {
                sb.Draw(vfxSheet, new Rectangle(heroPxX - 10, heroPxY - 10, tileW + 20, tileW + 20), vfxSrc, Color.White);
            }
            else if (isAoe)
            {
                // Projeta tiles de área real ou padrão 3x3 centrado no alvo/frente
                var tilesToShow = new List<(int X, int Y)>();
                if (skill.Targeting == SpatialTargetingMode.CenteredMask || skill.Targeting == SpatialTargetingMode.SpatialDomain)
                {
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                            tilesToShow.Add((Math.Clamp(heroGridX + dx, 0, cols - 1), Math.Clamp(heroGridY + dy, 0, rows - 1)));
                }
                else if (skill.Targeting == SpatialTargetingMode.DirectionalMask)
                {
                    tilesToShow.Add((2, 1));
                    tilesToShow.Add((3, 1));
                    tilesToShow.Add((4, 0));
                    tilesToShow.Add((4, 1));
                    tilesToShow.Add((4, 2));
                    tilesToShow.Add((5, 1));
                }
                else
                {
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                            tilesToShow.Add((Math.Clamp(4 + dx, 0, cols - 1), Math.Clamp(1 + dy, 0, rows - 1)));
                }

                foreach (var (ax, ay) in tilesToShow)
                {
                    var fx = gridX + (ax * tileW);
                    var fy = gridY + (ay * tileW);
                    sb.Draw(vfxSheet, new Rectangle(fx - 3, fy - 3, tileW + 6, tileW + 6), vfxSrc, new Color(255, 255, 255, 230));
                }
            }
            else
            {
                sb.Draw(vfxSheet, new Rectangle(dummyPxX - 8, dummyPxY - 8, tileW + 16, tileW + 16), vfxSrc, Color.White);
            }
        }

        // 4. Splat de impacto / efeito especial da melhoria selecionada!
        if (cycle is >= 0.50f and < 0.90f)
        {
            var floatUp = (int)((cycle - 0.50f) * 28f);
            if (!isSelf)
            {
                var splat = isSummon ? "INVOCADO" : "-120";
                font.DrawOutlined(sb, splat, dummyPxX, dummyPxY - 12 - floatUp, catColor, scale: 1);
            }
            else
            {
                var selfTxt = category == SkillFocusCategory.VitalDefense ? "+CURA/ESC" : "ATIVADO";
                font.DrawOutlined(sb, selfTxt, heroPxX - 4, heroPxY - 12 - floatUp, catColor, scale: 1);
            }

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
                    var ux = onHero ? heroPxX - 4 : dummyPxX - 8;
                    var uy = (onHero ? heroPxY : dummyPxY) + tileW - 8 - (floatUp / 2);
                    if (onHero && upgradeEffectTag.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase))
                        sb.Draw(sprites.CircleRing, new Rectangle(heroPxX - 4, heroPxY - 4, tileW + 8, tileW + 8), new Color(82, 235, 130, 210));
                    font.DrawOutlined(sb, upLabel, Math.Max(rect.X + 8, ux), Math.Clamp(uy, rect.Y + 20, rect.Bottom - 16), upCol, scale: 1);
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
            foreach (var vid in hud.TreeState.AssignedVariantIds)
            {
                if (!hud.Content.TreeVariants.TryGetValue(vid, out var variant))
                    continue;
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
        var sheet = sprites.GetProceduralSkillVfxSheet(skill.Visual);
        DrawBox(sb, sprites, new Rectangle(bx + 10, by + 10, 42, 42), new Color(24, 28, 40), catCol);
        sb.Draw(sheet, new Rectangle(bx + 13, by + 13, 36, 36), new Rectangle(0, 0, 64, 64), Color.White);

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
        sb.Draw(sprites.WhitePixel, rect, fill);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, rect.Width, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Bottom - 2, rect.Width, 2), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, 2, rect.Height), border);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - 2, rect.Y, 2, rect.Height), border);
    }
}
