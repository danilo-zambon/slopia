using System.Globalization;
using Slopia.Core.Models;

namespace Slopia.Core.Effects;

public sealed record SkillVisualVerificationIssue(string Rule, string Reason);

public sealed record SkillVisualSemanticContext(
    bool HasDomain,
    bool HasSummon,
    bool HasTransform,
    bool HasHeal,
    bool HasShield,
    bool HasChrono,
    bool HasChain,
    bool HasMultiHit,
    bool HasDrain,
    bool HasOffensiveDamage,
    bool IsAllyOrSelfTarget,
    bool IsPureHeal,
    bool IsPureShield,
    bool IsPureSupport,
    bool HasBladeHint,
    bool HasMeteorHint,
    bool HasLightningHint,
    bool HasBeamHint,
    bool HasBiteHint,
    bool HasChronoHint,
    bool HasShieldHint,
    bool HasHealHint,
    bool HasShadowVoidHint,
    bool HasFireHint,
    bool HasIceHint,
    bool HasPoisonHint,
    bool HasBloodHint);

/// <summary>
/// Sistema de Verificação Semântica e Mecânica das Animações Geradas para Habilidades:
/// Audita cada SkillVisualBlueprint em relação ao NOME, DESCRIÇÃO, EFEITOS (Effect DSL),
/// ALVO, ELEMENTO e CONTEXTO da habilidade — reparando automaticamente qualquer incoerência!
/// Regra especial: habilidades PASSIVAS não precisam necessariamente ter efeitos visuais (Visual = null é válido!).
/// </summary>
public static class SkillVisualVerifier
{
    public static SkillVisualSemanticContext AnalyzeContext(SkillDefinition skill)
    {
        var text = SkillVisualBlueprintGenerator.NormalizeText($"{skill.Name} {skill.Description}");
        var ops = skill.Effects;

        var hasDomain = ops.Any(e => e.Op is EffectOp.DomainExpand or EffectOp.PhaseShiftRule or EffectOp.AdaptiveWheel or EffectOp.DomainBreak);
        var hasSummon = ops.Any(e => e.Op is EffectOp.Summon or EffectOp.SummonCaptured or EffectOp.CaptureMonster or EffectOp.DivineIntervention);
        var hasTransform = ops.Any(e => e.Op is EffectOp.Transform or EffectOp.Overdrive or EffectOp.BindingVow or EffectOp.FateSwap);
        var hasHeal = ops.Any(e => e.Op is EffectOp.Heal or EffectOp.RestoreMp or EffectOp.Dispel or EffectOp.TimeRewind or EffectOp.SoulLink);
        var hasShield = ops.Any(e => e.Op is EffectOp.Shield or EffectOp.CounterStance or EffectOp.ReflectShield or EffectOp.ThreatMod or EffectOp.SetTrap);
        var hasChrono = ops.Any(e => e.Op is EffectOp.AtbShift or EffectOp.EchoLoop or EffectOp.TimeRewind or EffectOp.DelayedJudgment);
        var hasChain = ops.Any(e => e.Op is EffectOp.ChainBounce);
        var hasMultiHit = ops.Any(e => e.Op is EffectOp.CloneStrike or EffectOp.Execute or EffectOp.ConsumeCharge);
        var hasDrain = ops.Any(e => e.Op is EffectOp.Lifesteal or EffectOp.StealSkill or EffectOp.ManaBurn or EffectOp.BloodPact or EffectOp.GravityCrush or EffectOp.StatusDetonate);
        var hasDamage = ops.Any(e => e.Op is EffectOp.Damage or EffectOp.ArmorBreak or EffectOp.CloneStrike or EffectOp.ChainBounce or EffectOp.Execute or EffectOp.BloodPact or EffectOp.StatusDetonate or EffectOp.GravityCrush or EffectOp.ManaBurn or EffectOp.Lifesteal);

        var isAllyOrSelf = skill.Target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies;
        var isPureHeal = isAllyOrSelf && hasHeal && !hasDamage && !hasDomain && !hasSummon;
        var isPureShield = isAllyOrSelf && hasShield && !hasDamage && !hasHeal && !hasDomain && !hasSummon;
        var isPureSupport = isAllyOrSelf && !hasDamage;

        static bool HasAny(string haystack, params string[] needles)
        {
            foreach (var n in needles)
                if (haystack.Contains(n, StringComparison.Ordinal))
                    return true;
            return false;
        }

        return new SkillVisualSemanticContext(
            HasDomain: hasDomain,
            HasSummon: hasSummon,
            HasTransform: hasTransform,
            HasHeal: hasHeal,
            HasShield: hasShield,
            HasChrono: hasChrono,
            HasChain: hasChain,
            HasMultiHit: hasMultiHit,
            HasDrain: hasDrain,
            HasOffensiveDamage: hasDamage,
            IsAllyOrSelfTarget: isAllyOrSelf,
            IsPureHeal: isPureHeal,
            IsPureShield: isPureShield,
            IsPureSupport: isPureSupport,
            HasBladeHint: HasAny(text, "corte", "lamina", "espada", "katana", "adaga", "talho", "iaijutsu", "foice", "estocada", "machado", "sabre", "lanca", "flecha", "disparo"),
            HasMeteorHint: HasAny(text, "meteoro", "cometa", "estrela cadente", "chuva de", "queda celeste", "orbital", "asteroide", "diluvio"),
            HasLightningHint: HasAny(text, "relampago", "trovao", "raio", "eletric", "tempestade", "fulminante", "volt", "choque"),
            HasBeamHint: HasAny(text, "feixe", "laser", "canhao", "jato", "rajada", "sopro", "disparo"),
            HasBiteHint: HasAny(text, "mordida", "presa", "abocanh", "garra", "dilacer", "feroz", "bote"),
            HasChronoHint: HasAny(text, "tempo", "crono", "relogio", "paradoxo", "retroced", "eco temporal", "futuro"),
            HasShieldHint: HasAny(text, "escudo", "barreira", "egide", "muralha", "guarda", "defesa", "reflexo", "armadilha", "basti"),
            HasHealHint: HasAny(text, "cura", "bencao", "restaur", "purific", "misericordia", "renasc", "oracao", "prece", "vital"),
            HasShadowVoidHint: HasAny(text, "sombra", "abismo", "vazio", "maldicao", "eclipse", "trevas", "necro", "espectr", "vampir"),
            HasFireHint: HasAny(text, "fogo", "chama", "brasa", "lava", "magma", "solar", "inferno", "inciner", "queim", "fenix", "cinza"),
            HasIceHint: HasAny(text, "gelo", "geada", "neve", "glacial", "congel", "nevasca", "crio", "inverno"),
            HasPoisonHint: HasAny(text, "veneno", "toxico", "acido", "peconha", "esporo", "praga", "gosma"),
            HasBloodHint: HasAny(text, "sangue", "carmesim", "hemorrag", "sangrento", "vampir"));
    }

    /// <summary>
    /// Audita se a animação gerada é 100% condizente com a habilidade, seu nome, efeito, alvo, elemento e contexto.
    /// Retorna lista vazia quando aprovada.
    /// </summary>
    public static List<SkillVisualVerificationIssue> Evaluate(
        SkillDefinition skill,
        SkillVisualBlueprint? visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false)
    {
        var issues = new List<SkillVisualVerificationIssue>();

        // Skills passivas NÃO precisam necessariamente ter animação/efeito visual!
        if (skill.Kind == SkillKind.Passive)
        {
            if (visual is null)
                return issues;

            ValidateBasicFormat(visual, issues);
            return issues;
        }

        // Toda habilidade ATIVA precisa ter uma planta visual válida e coerente!
        if (visual is null)
        {
            issues.Add(new("Presenca", "Habilidade ativa está sem planta visual (SkillVisualBlueprint)."));
            return issues;
        }

        ValidateBasicFormat(visual, issues);
        var ctx = AnalyzeContext(skill);

        // 1. Coerência Mecânica com Effect DSL
        if (ctx.HasDomain && (visual.Archetype != SkillVisualArchetype.DomainExpansion || visual.Motion != SkillVisualMotion.ExpandingRing || !visual.HasGroundSigil))
            issues.Add(new("EfeitoDominio", "Habilidade de Domínio deve usar arquétipo DomainExpansion, movimento ExpandingRing e selo no solo."));

        if (ctx.HasSummon && !ctx.HasDomain && visual.Archetype is not (SkillVisualArchetype.SummonPortal or SkillVisualArchetype.RunicCircle or SkillVisualArchetype.DomainExpansion))
            issues.Add(new("EfeitoInvocacao", "Habilidade de Invocação/Captura deve usar portal/círculo rúnico compatível."));

        if (ctx.IsPureHeal)
        {
            if (visual.Archetype is not (SkillVisualArchetype.HealingBloom or SkillVisualArchetype.RunicCircle or SkillVisualArchetype.ShieldDome))
                issues.Add(new("EfeitoCura", $"Habilidade de cura pura não pode usar arquétipo ofensivo '{visual.Archetype}'."));
            if (visual.Motion is SkillVisualMotion.Projectile or SkillVisualMotion.MeleeArc or SkillVisualMotion.BeamConnect or SkillVisualMotion.FallingFromSky)
                issues.Add(new("MovimentoCura", $"Habilidade de cura pura não deve usar movimento ofensivo '{visual.Motion}'."));
        }

        if (ctx.IsPureShield)
        {
            if (visual.Archetype is not (SkillVisualArchetype.ShieldDome or SkillVisualArchetype.RunicCircle or SkillVisualArchetype.ShockwaveNova))
                issues.Add(new("EfeitoEscudo", $"Habilidade defensiva pura não pode usar arquétipo '{visual.Archetype}'."));
            if (visual.Motion is SkillVisualMotion.Projectile or SkillVisualMotion.MeleeArc or SkillVisualMotion.FallingFromSky)
                issues.Add(new("MovimentoEscudo", $"Habilidade defensiva pura não deve usar movimento '{visual.Motion}'."));
        }

        if (ctx.HasChain && !ctx.HasDomain && !ctx.HasSummon && !ctx.HasMeteorHint &&
            visual.Archetype is not (SkillVisualArchetype.ChainArc or SkillVisualArchetype.LightningStrike))
        {
            issues.Add(new("EfeitoCadeia", "Habilidade em cadeia (ChainBounce) deve usar ChainArc ou LightningStrike."));
        }

        // 2. Coerência com Alvo (Target) e Ofensividade
        if (skill.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies && ctx.HasOffensiveDamage)
        {
            if (visual.Archetype is SkillVisualArchetype.HealingBloom or SkillVisualArchetype.ShieldDome)
                issues.Add(new("OfensivoVsSuporte", $"Habilidade ofensiva contra inimigos não pode usar arquétipo de suporte '{visual.Archetype}'."));
        }

        if (skill.Target == SkillTarget.Self && visual.Motion is SkillVisualMotion.Projectile or SkillVisualMotion.BeamConnect)
        {
            issues.Add(new("AlvoSelf", $"Habilidade de alvo próprio (Self) não pode disparar projétil/feixe '{visual.Motion}'."));
        }

        if (skill.Target == SkillTarget.AllEnemies && visual.Archetype == SkillVisualArchetype.FangBite)
        {
            issues.Add(new("AlvoArea", "Habilidade em área (AllEnemies) não deve usar mordida pontual FangBite."));
        }

        // 3. Coerência Semântica com o NOME e DESCRIÇÃO da Habilidade!
        if (!ctx.HasDomain && !ctx.HasSummon && !ctx.IsPureSupport)
        {
            if (ctx.HasBladeHint && !ctx.HasMeteorHint && !ctx.HasLightningHint && !ctx.HasChain &&
                visual.Archetype is SkillVisualArchetype.HealingBloom or SkillVisualArchetype.ShieldDome or SkillVisualArchetype.ChronoClock or SkillVisualArchetype.SummonPortal)
            {
                issues.Add(new("NomeLamina", $"Skill com contexto de lâmina/corte ('{skill.Name}') recebeu arquétipo incoerente '{visual.Archetype}'."));
            }

            if (ctx.HasMeteorHint &&
                visual.Archetype is not (SkillVisualArchetype.MeteorDrop or SkillVisualArchetype.LightningStrike or SkillVisualArchetype.BladeBarrage or SkillVisualArchetype.ShockwaveNova or SkillVisualArchetype.DomainExpansion))
            {
                issues.Add(new("NomeMeteoro", $"Skill com contexto de queda celeste/meteoro ('{skill.Name}') recebeu arquétipo incoerente '{visual.Archetype}'."));
            }

            if (ctx.HasLightningHint &&
                visual.Archetype is not (SkillVisualArchetype.LightningStrike or SkillVisualArchetype.ChainArc or SkillVisualArchetype.ElementalBeam or SkillVisualArchetype.ShockwaveNova or SkillVisualArchetype.DomainExpansion))
            {
                issues.Add(new("NomeRelampago", $"Skill elétrica/trovão ('{skill.Name}') recebeu arquétipo incoerente '{visual.Archetype}'."));
            }

            if (ctx.HasBiteHint && skill.Target != SkillTarget.AllEnemies &&
                visual.Archetype is SkillVisualArchetype.HealingBloom or SkillVisualArchetype.ShieldDome or SkillVisualArchetype.ChronoClock or SkillVisualArchetype.MeteorDrop)
            {
                issues.Add(new("NomeMordida", $"Skill de mordida/garra ('{skill.Name}') recebeu arquétipo incoerente '{visual.Archetype}'."));
            }
        }

        // 4. Coerência de Partículas com Elemento & Contexto
        if (skill.Element == ElementType.Fire && visual.ParticleStyle is SkillVisualParticleStyle.IceShards or SkillVisualParticleStyle.Bubbles)
            issues.Add(new("ParticulaFogo", $"Skill de Fogo não pode emitir partículas '{visual.ParticleStyle}'."));

        if (skill.Element == ElementType.Ice && visual.ParticleStyle is SkillVisualParticleStyle.Embers or SkillVisualParticleStyle.BloodDrops)
            issues.Add(new("ParticulaGelo", $"Skill de Gelo não pode emitir partículas '{visual.ParticleStyle}'."));

        if (skill.Element == ElementType.Poison && visual.ParticleStyle is SkillVisualParticleStyle.IceShards or SkillVisualParticleStyle.Embers)
            issues.Add(new("ParticulaVeneno", $"Skill de Veneno não pode emitir partículas '{visual.ParticleStyle}'."));

        if (skill.Element == ElementType.Lightning && visual.ParticleStyle is SkillVisualParticleStyle.IceShards or SkillVisualParticleStyle.Bubbles or SkillVisualParticleStyle.Petals)
            issues.Add(new("ParticulaRaio", $"Skill de Raio não pode emitir partículas '{visual.ParticleStyle}'."));

        // 5. Coerência da Paleta de Cor Primária com o Elemento (Anomalias têm liberdade cromática intencional!)
        if (!isAnomaly && rarity != SkillRarity.Anomalia && TryParseHexHue(visual.PrimaryColorHex, out var hue, out var sat))
        {
            var hueOk = skill.Element switch
            {
                ElementType.Fire => hue <= 62.0 || hue >= 335.0,
                ElementType.Ice => hue is >= 165.0 and <= 240.0 || sat < 0.25,
                ElementType.Lightning => (hue is >= 32.0 and <= 75.0) || (hue is >= 170.0 and <= 235.0),
                ElementType.Poison => (hue is >= 78.0 and <= 165.0) || (hue is >= 260.0 and <= 315.0),
                ElementType.Holy => (hue is >= 28.0 and <= 72.0) || sat < 0.22,
                ElementType.Shadow => (hue is >= 245.0 and <= 355.0) || sat < 0.25,
                ElementType.Arcane => (hue is >= 210.0 and <= 330.0) || (hue is >= 175.0 and <= 215.0),
                _ => true
            };

            if (!hueOk)
            {
                issues.Add(new("CorElemento", $"Cor primária {visual.PrimaryColorHex} (matiz {hue:0}°) não condiz com elemento {skill.Element}."));
            }
        }

        return issues;
    }

    /// <summary>
    /// Audita a animação gerada e, se detectar qualquer incoerência, reconstrói/repara automaticamente
    /// garantindo 0 falhas de coerência. Para skills passivas sem visual, preserva null sem forçar efeito!
    /// </summary>
    public static (SkillVisualBlueprint? VerifiedVisual, List<SkillVisualVerificationIssue> DetectedIssues) VerifyAndRepair(
        SkillDefinition skill,
        SkillVisualBlueprint? currentVisual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false,
        int extraSeed = 0)
    {
        if (skill.Kind == SkillKind.Passive)
        {
            if (currentVisual is null)
                return (null, []);

            var pIssues = Evaluate(skill, currentVisual, rarity, isAnomaly);
            return pIssues.Count == 0 ? (currentVisual, pIssues) : (null, pIssues);
        }

        var issues = Evaluate(skill, currentVisual, rarity, isAnomaly);
        if (issues.Count == 0)
            return (currentVisual, issues);

        // Reparo determinístico guiado por contexto semântico + mecânico + elementar!
        var seed = currentVisual?.VisualSeed is > 0
            ? currentVisual.VisualSeed
            : SkillVisualBlueprintGenerator.ComputeVisualSeed(skill.Id, skill.Name, skill.Element, extraSeed);
        var rng = new Random(seed ^ 0x2F6E2B1);
        var ctx = AnalyzeContext(skill);

        var fixedArchetype = SkillVisualBlueprintGenerator.PickContextAwareArchetype(skill, ctx, rng);
        var fixedMotion = SkillVisualBlueprintGenerator.PickContextAwareMotion(fixedArchetype, skill.Target, ctx, rng);
        var fixedParticle = SkillVisualBlueprintGenerator.PickContextAwareParticleStyle(skill.Element, fixedArchetype, ctx, rng);
        var (pri, sec, acc, outl) = SkillVisualBlueprintGenerator.BuildHarmonizedPalette(skill.Element, isAnomaly, isSignature, rarity, rng);

        var fixedScale = currentVisual is not null
            ? Math.Clamp(currentVisual.Scale, 0.85, 1.75)
            : (rarity >= SkillRarity.Lendaria || isAnomaly ? 1.38 : 1.08);
        var fixedGroundSigil = ctx.HasDomain || ctx.HasSummon || ctx.HasChrono || (currentVisual?.HasGroundSigil ?? false);
        var fixedTrail = fixedMotion is SkillVisualMotion.Projectile or SkillVisualMotion.FallingFromSky or SkillVisualMotion.OrbitingSwarm or SkillVisualMotion.BeamConnect;

        var repaired = new SkillVisualBlueprint(
            VisualSeed: seed,
            Archetype: fixedArchetype,
            Motion: fixedMotion,
            ParticleStyle: fixedParticle,
            CoreShape: Math.Clamp(currentVisual?.CoreShape ?? rng.Next(0, 12), 0, 11),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            FrameCount: Math.Max(6, currentVisual?.FrameCount ?? 6),
            Scale: Math.Round(fixedScale, 2),
            HasGroundSigil: fixedGroundSigil,
            HasTrail: fixedTrail,
            HasImpactBurst: !ctx.IsPureSupport);

        return (repaired, issues);
    }

    private static void ValidateBasicFormat(SkillVisualBlueprint visual, List<SkillVisualVerificationIssue> issues)
    {
        if (visual.FrameCount < 6)
            issues.Add(new("Quadros", $"FrameCount ({visual.FrameCount}) deve ser >= 6 para animação fluida."));
        if (visual.Scale is < 0.75 or > 1.85)
            issues.Add(new("Escala", $"Escala ({visual.Scale}) fora da faixa saudável [0.75..1.85]."));
        if (!IsValidHex(visual.PrimaryColorHex) || !IsValidHex(visual.SecondaryColorHex) ||
            !IsValidHex(visual.AccentColorHex) || !IsValidHex(visual.OutlineColorHex))
        {
            issues.Add(new("FormatoCor", "Uma ou mais cores hexadecimais da planta visual são inválidas."));
        }
    }

    private static bool IsValidHex(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) &&
        hex.Length == 7 &&
        hex[0] == '#' &&
        int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);

    private static bool TryParseHexHue(string? hex, out double hue, out double sat)
    {
        hue = 0;
        sat = 0;
        if (!IsValidHex(hex))
            return false;

        var r = int.Parse(hex!.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var g = int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var b = int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        var l = (max + min) * 0.5;
        sat = d <= 0.0001 ? 0.0 : d / (1.0 - Math.Abs(2.0 * l - 1.0));

        if (d <= 0.0001)
        {
            hue = 0;
        }
        else if (max == r)
        {
            hue = 60.0 * (((g - b) / d) % 6.0);
        }
        else if (max == g)
        {
            hue = 60.0 * (((b - r) / d) + 2.0);
        }
        else
        {
            hue = 60.0 * (((r - g) / d) + 4.0);
        }

        if (hue < 0) hue += 360.0;
        return true;
    }
}
