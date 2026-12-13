using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Core.Effects;

public enum SkillVisualArchetype : byte
{
    SlashArc = 0,
    EnergyOrb = 1,
    ElementalBeam = 2,
    MeteorDrop = 3,
    ShockwaveNova = 4,
    RunicCircle = 5,
    LightningStrike = 6,
    ShadowVortex = 7,
    ShieldDome = 8,
    HealingBloom = 9,
    SummonPortal = 10,
    ChainArc = 11,
    FangBite = 12,
    ChronoClock = 13,
    BladeBarrage = 14,
    DomainExpansion = 15
}

public enum SkillVisualMotion : byte
{
    Projectile = 0,
    MeleeArc = 1,
    FallingFromSky = 2,
    GroundEruption = 3,
    ExpandingRing = 4,
    OrbitingSwarm = 5,
    BeamConnect = 6,
    SelfAura = 7
}

public enum SkillVisualParticleStyle : byte
{
    Sparks = 0,
    Embers = 1,
    IceShards = 2,
    ShadowWisps = 3,
    Petals = 4,
    Runes = 5,
    Lightning = 6,
    Bubbles = 7,
    Stars = 8,
    BloodDrops = 9
}

/// <summary>
/// Planta visual única gerada no momento em que cada habilidade é criada (ex.: criação do personagem,
/// árvore de 200 nós, habilidades de monstros/chefes ou IA). O cliente sintetiza a partir dela uma
/// sprite-sheet RGBA 32-bit exclusiva de 6 quadros fluidos + partículas sob medida para a habilidade.
/// </summary>
public sealed record SkillVisualBlueprint(
    int VisualSeed,
    SkillVisualArchetype Archetype,
    SkillVisualMotion Motion,
    SkillVisualParticleStyle ParticleStyle,
    int CoreShape,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    string OutlineColorHex,
    int FrameCount = 6,
    double Scale = 1.0,
    bool HasGroundSigil = false,
    bool HasTrail = true,
    bool HasImpactBurst = true);

/// <summary>
/// Gerador semântico e determinístico de sprites/efeitos únicos para cada habilidade no instante de sua criação.
/// Combina o NOME, DESCRIÇÃO, contexto temático, elemento, operações da Effect DSL, alvo, raridade e seed da árvore
/// para produzir uma assinatura visual coerente e verificada.
/// Habilidades passivas não precisam necessariamente de efeitos visuais (GenerateForSkillOrNull retorna null).
/// </summary>
public static class SkillVisualBlueprintGenerator
{
    /// <summary>
    /// Gera a planta visual verificada para habilidades ativas; para passivas, retorna null por padrão
    /// (pois habilidades passivas não precisam necessariamente ter animações/efeitos visuais).
    /// </summary>
    public static SkillVisualBlueprint? GenerateForSkillOrNull(
        SkillDefinition skill,
        int extraSeed = 0,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false)
    {
        if (skill.Kind == SkillKind.Passive)
            return null;

        return GenerateForSkill(skill, extraSeed, rarity, isSignature, isAnomaly);
    }

    public static SkillVisualBlueprint GenerateForSkill(
        SkillDefinition skill,
        int extraSeed = 0,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false)
    {
        var visualSeed = ComputeVisualSeed(skill.Id, skill.Name, skill.Element, extraSeed);
        var rng = new Random(visualSeed);

        var ctx = SkillVisualVerifier.AnalyzeContext(skill);
        var archetype = PickContextAwareArchetype(skill, ctx, rng);
        var motion = PickContextAwareMotion(archetype, skill.Target, ctx, rng);
        var particle = PickContextAwareParticleStyle(skill.Element, archetype, ctx, rng);
        var (primary, secondary, accent, outline) = BuildHarmonizedPalette(skill.Element, isAnomaly, isSignature, rarity, rng);

        var coreShape = rng.Next(0, 12);
        var scale = (rarity, isAnomaly, ctx.HasDomain) switch
        {
            (_, true, _) or (_, _, true) or (SkillRarity.Anomalia, _, _) => 1.55,
            (SkillRarity.Mitica, _, _) => 1.45,
            (SkillRarity.Lendaria, _, _) => 1.32,
            (SkillRarity.Epica, _, _) => 1.18,
            _ => isSignature ? 1.22 : 1.0 + (rng.NextDouble() * 0.14)
        };

        var hasGroundSigil = ctx.HasDomain || ctx.HasSummon || ctx.HasChrono || isAnomaly || rarity >= SkillRarity.Epica || rng.NextDouble() < 0.35;
        var hasTrail = motion is SkillVisualMotion.Projectile or SkillVisualMotion.FallingFromSky or SkillVisualMotion.OrbitingSwarm or SkillVisualMotion.BeamConnect;
        var hasImpactBurst = skill.Kind == SkillKind.Active && !ctx.IsPureSupport;

        var raw = new SkillVisualBlueprint(
            VisualSeed: visualSeed,
            Archetype: archetype,
            Motion: motion,
            ParticleStyle: particle,
            CoreShape: coreShape,
            PrimaryColorHex: primary,
            SecondaryColorHex: secondary,
            AccentColorHex: accent,
            OutlineColorHex: outline,
            FrameCount: 6,
            Scale: Math.Round(scale, 2),
            HasGroundSigil: hasGroundSigil,
            HasTrail: hasTrail,
            HasImpactBurst: hasImpactBurst);

        // Toda nova sprite de habilidade gerada passa imediatamente pelo pipeline de análise/regeneração de coerência!
        var audit = SpriteCoherencePipeline.EnsureCoherentSkillVisual(
            skill, raw, rarity, isSignature, isAnomaly, extraSeed);
        return audit.FinalBlueprint;
    }

    public static int ComputeVisualSeed(string skillId, string skillName, ElementType element, int extraSeed = 0)
    {
        var payload = $"{skillId}|{skillName}|{(int)element}|{extraSeed}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return BitConverter.ToInt32(bytes, 0) & 0x7FFFFFFF;
    }

    public static string NormalizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;
        var formD = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    internal static SkillVisualArchetype PickContextAwareArchetype(
        SkillDefinition skill,
        SkillVisualSemanticContext ctx,
        Random rng)
    {
        // 1. Mecânicas soberanas da Effect DSL têm prioridade absoluta
        if (ctx.HasDomain) return SkillVisualArchetype.DomainExpansion;
        if (ctx.HasSummon) return SkillVisualArchetype.SummonPortal;
        if (ctx.IsPureHeal) return SkillVisualArchetype.HealingBloom;
        if (ctx.IsPureShield) return SkillVisualArchetype.ShieldDome;

        // 2. Semântica explícita de Meteoro/Relâmpago e Cadeia (prioridade alinhada com SkillVisualVerifier!)
        if (ctx.HasMeteorHint && !ctx.IsPureSupport)
            return (skill.Element == ElementType.Lightning || ctx.HasLightningHint)
                ? SkillVisualArchetype.LightningStrike
                : SkillVisualArchetype.MeteorDrop;
        if (ctx.HasChain)
            return (skill.Element == ElementType.Lightning || ctx.HasLightningHint) && rng.Next(2) == 0
                ? SkillVisualArchetype.LightningStrike
                : SkillVisualArchetype.ChainArc;
        if (ctx.HasLightningHint && !ctx.IsPureSupport)
            return skill.Target == SkillTarget.AllEnemies
                ? SkillVisualArchetype.LightningStrike
                : (rng.Next(2) == 0 ? SkillVisualArchetype.LightningStrike : SkillVisualArchetype.ChainArc);

        // 3. Semântica explícita do NOME e DESCRIÇÃO da habilidade!
        if (ctx.HasBiteHint && !ctx.IsPureSupport && skill.Target != SkillTarget.AllEnemies)
            return SkillVisualArchetype.FangBite;
        if (ctx.HasBeamHint && !ctx.IsPureSupport && skill.Target != SkillTarget.Self)
            return SkillVisualArchetype.ElementalBeam;
        if (ctx.HasBladeHint && !ctx.IsPureSupport)
            return (ctx.HasMultiHit || skill.Target == SkillTarget.AllEnemies) ? SkillVisualArchetype.BladeBarrage : SkillVisualArchetype.SlashArc;
        if (ctx.HasChrono || ctx.HasChronoHint)
            return SkillVisualArchetype.ChronoClock;
        if (ctx.HasShieldHint && ctx.IsAllyOrSelfTarget && !ctx.HasOffensiveDamage)
            return SkillVisualArchetype.ShieldDome;
        if (ctx.HasHealHint && ctx.IsAllyOrSelfTarget && !ctx.HasOffensiveDamage)
            return SkillVisualArchetype.HealingBloom;
        if (ctx.HasShadowVoidHint && !ctx.IsPureSupport)
            return SkillVisualArchetype.ShadowVortex;

        // 3. Operações mecânicas secundárias
        if (ctx.HasTransform) return SkillVisualArchetype.RunicCircle;
        if (ctx.HasDrain) return skill.Target == SkillTarget.AllEnemies ? SkillVisualArchetype.ShadowVortex : (rng.Next(2) == 0 ? SkillVisualArchetype.ShadowVortex : SkillVisualArchetype.FangBite);
        if (ctx.HasMultiHit) return rng.Next(2) == 0 ? SkillVisualArchetype.BladeBarrage : SkillVisualArchetype.SlashArc;

        // 4. Alvo em área (AllEnemies)
        if (skill.Target == SkillTarget.AllEnemies)
        {
            return skill.Element switch
            {
                ElementType.Fire => rng.Next(2) == 0 ? SkillVisualArchetype.MeteorDrop : SkillVisualArchetype.ShockwaveNova,
                ElementType.Lightning => SkillVisualArchetype.LightningStrike,
                ElementType.Shadow => SkillVisualArchetype.ShadowVortex,
                ElementType.Ice => SkillVisualArchetype.ShockwaveNova,
                ElementType.Arcane => rng.Next(2) == 0 ? SkillVisualArchetype.MeteorDrop : SkillVisualArchetype.RunicCircle,
                _ => rng.Next(2) == 0 ? SkillVisualArchetype.BladeBarrage : SkillVisualArchetype.ShockwaveNova
            };
        }

        // 5. Alvo pessoal/aliado sem dano direto
        if (ctx.IsAllyOrSelfTarget && !ctx.HasOffensiveDamage)
            return ctx.HasHeal ? SkillVisualArchetype.HealingBloom : SkillVisualArchetype.RunicCircle;

        // 6. Elemento & Dano padrão
        var primaryOp = skill.Effects.FirstOrDefault()?.Op ?? EffectOp.Damage;
        return skill.Element switch
        {
            ElementType.Physical => primaryOp == EffectOp.ArmorBreak
                ? SkillVisualArchetype.ShockwaveNova
                : (rng.Next(2) == 0 ? SkillVisualArchetype.SlashArc : SkillVisualArchetype.BladeBarrage),
            ElementType.Fire => rng.Next(3) switch { 0 => SkillVisualArchetype.EnergyOrb, 1 => SkillVisualArchetype.MeteorDrop, _ => SkillVisualArchetype.ElementalBeam },
            ElementType.Ice => rng.Next(3) switch { 0 => SkillVisualArchetype.EnergyOrb, 1 => SkillVisualArchetype.ShockwaveNova, _ => SkillVisualArchetype.BladeBarrage },
            ElementType.Lightning => rng.Next(2) == 0 ? SkillVisualArchetype.LightningStrike : SkillVisualArchetype.ChainArc,
            ElementType.Poison => rng.Next(2) == 0 ? SkillVisualArchetype.ShadowVortex : SkillVisualArchetype.EnergyOrb,
            ElementType.Arcane => rng.Next(3) switch { 0 => SkillVisualArchetype.ElementalBeam, 1 => SkillVisualArchetype.EnergyOrb, _ => SkillVisualArchetype.RunicCircle },
            ElementType.Holy => rng.Next(2) == 0 ? SkillVisualArchetype.ElementalBeam : SkillVisualArchetype.RunicCircle,
            ElementType.Shadow => rng.Next(2) == 0 ? SkillVisualArchetype.ShadowVortex : SkillVisualArchetype.SlashArc,
            _ => SkillVisualArchetype.EnergyOrb
        };
    }

    internal static SkillVisualMotion PickContextAwareMotion(
        SkillVisualArchetype archetype,
        SkillTarget target,
        SkillVisualSemanticContext ctx,
        Random rng)
    {
        if (target == SkillTarget.Self)
        {
            return archetype switch
            {
                SkillVisualArchetype.DomainExpansion or SkillVisualArchetype.ShockwaveNova => SkillVisualMotion.ExpandingRing,
                SkillVisualArchetype.SummonPortal or SkillVisualArchetype.RunicCircle => SkillVisualMotion.GroundEruption,
                _ => SkillVisualMotion.SelfAura
            };
        }

        if (ctx.IsPureSupport)
        {
            return archetype is SkillVisualArchetype.DomainExpansion or SkillVisualArchetype.ShockwaveNova
                ? SkillVisualMotion.ExpandingRing
                : (target == SkillTarget.AllAllies ? SkillVisualMotion.ExpandingRing : SkillVisualMotion.SelfAura);
        }

        return archetype switch
        {
            SkillVisualArchetype.SlashArc or SkillVisualArchetype.FangBite => SkillVisualMotion.MeleeArc,
            SkillVisualArchetype.BladeBarrage => rng.Next(2) == 0 ? SkillVisualMotion.Projectile : SkillVisualMotion.MeleeArc,
            SkillVisualArchetype.MeteorDrop or SkillVisualArchetype.LightningStrike => SkillVisualMotion.FallingFromSky,
            SkillVisualArchetype.ElementalBeam or SkillVisualArchetype.ChainArc => SkillVisualMotion.BeamConnect,
            SkillVisualArchetype.ShockwaveNova or SkillVisualArchetype.DomainExpansion => SkillVisualMotion.ExpandingRing,
            SkillVisualArchetype.ShieldDome or SkillVisualArchetype.HealingBloom => SkillVisualMotion.SelfAura,
            SkillVisualArchetype.SummonPortal or SkillVisualArchetype.RunicCircle => SkillVisualMotion.GroundEruption,
            SkillVisualArchetype.ChronoClock => target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies
                ? SkillVisualMotion.SelfAura
                : SkillVisualMotion.OrbitingSwarm,
            SkillVisualArchetype.ShadowVortex => rng.Next(2) == 0 ? SkillVisualMotion.GroundEruption : SkillVisualMotion.OrbitingSwarm,
            _ => SkillVisualMotion.Projectile
        };
    }

    internal static SkillVisualParticleStyle PickContextAwareParticleStyle(
        ElementType element,
        SkillVisualArchetype archetype,
        SkillVisualSemanticContext ctx,
        Random rng)
    {
        if (archetype == SkillVisualArchetype.HealingBloom)
            return rng.Next(2) == 0 ? SkillVisualParticleStyle.Petals : SkillVisualParticleStyle.Stars;
        if (ctx.HasFireHint && element is ElementType.Fire or ElementType.Physical)
            return SkillVisualParticleStyle.Embers;
        if (ctx.HasIceHint && element is ElementType.Ice or ElementType.Physical)
            return SkillVisualParticleStyle.IceShards;
        if (ctx.HasPoisonHint && element is ElementType.Poison or ElementType.Physical)
            return SkillVisualParticleStyle.Bubbles;
        if (ctx.HasBloodHint && element is ElementType.Shadow or ElementType.Physical)
            return SkillVisualParticleStyle.BloodDrops;

        return element switch
        {
            ElementType.Fire => rng.Next(2) == 0 ? SkillVisualParticleStyle.Embers : SkillVisualParticleStyle.Sparks,
            ElementType.Ice => SkillVisualParticleStyle.IceShards,
            ElementType.Lightning => SkillVisualParticleStyle.Lightning,
            ElementType.Poison => rng.Next(2) == 0 ? SkillVisualParticleStyle.Bubbles : SkillVisualParticleStyle.ShadowWisps,
            ElementType.Shadow => rng.Next(2) == 0 ? SkillVisualParticleStyle.ShadowWisps : SkillVisualParticleStyle.BloodDrops,
            ElementType.Holy => rng.Next(2) == 0 ? SkillVisualParticleStyle.Stars : SkillVisualParticleStyle.Petals,
            ElementType.Arcane => rng.Next(2) == 0 ? SkillVisualParticleStyle.Runes : SkillVisualParticleStyle.Stars,
            _ => rng.Next(2) == 0 ? SkillVisualParticleStyle.Sparks : SkillVisualParticleStyle.Runes
        };
    }

    internal static (string Primary, string Secondary, string Accent, string Outline) BuildHarmonizedPalette(
        ElementType element,
        bool isAnomaly,
        bool isSignature,
        SkillRarity rarity,
        Random rng)
    {
        var (baseHue, sat, lit) = element switch
        {
            ElementType.Fire => (14.0 + rng.NextDouble() * 30.0, 0.92, 0.56),
            ElementType.Ice => (186.0 + rng.NextDouble() * 32.0, 0.85, 0.62),
            ElementType.Lightning => (44.0 + rng.NextDouble() * 18.0, 0.96, 0.60),
            ElementType.Poison => (106.0 + rng.NextDouble() * 36.0, 0.84, 0.48),
            ElementType.Arcane => (262.0 + rng.NextDouble() * 44.0, 0.88, 0.60),
            ElementType.Holy => (40.0 + rng.NextDouble() * 20.0, 0.90, 0.68),
            ElementType.Shadow => (276.0 + rng.NextDouble() * 52.0, 0.78, 0.42),
            _ => (200.0 + rng.NextDouble() * 40.0, 0.35 + rng.NextDouble() * 0.35, 0.66)
        };

        if (isAnomaly || rarity == SkillRarity.Anomalia)
        {
            baseHue = (baseHue + 145.0 + rng.NextDouble() * 50.0) % 360.0;
            sat = 0.96;
        }
        else if (isSignature || rarity >= SkillRarity.Lendaria)
        {
            sat = Math.Min(1.0, sat + 0.08);
        }

        var secHue = (baseHue + 28.0 + rng.NextDouble() * 34.0) % 360.0;
        var accHue = (baseHue + 180.0 + rng.NextDouble() * 40.0 - 20.0) % 360.0;

        var primary = HslToHex(baseHue, sat, lit);
        var secondary = HslToHex(secHue, Math.Clamp(sat - 0.08, 0.25, 1.0), Math.Clamp(lit + 0.14, 0.35, 0.88));
        var accent = rarity >= SkillRarity.Epica || isAnomaly
            ? HslToHex(accHue, 0.95, 0.78)
            : HslToHex(baseHue, Math.Clamp(sat * 0.6, 0.15, 0.9), 0.90);
        var outline = HslToHex(baseHue, Math.Clamp(sat * 0.75, 0.2, 0.85), 0.16);

        return (primary, secondary, accent, outline);
    }

    private static string HslToHex(double h, double s, double l)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        var c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = l - (c / 2.0);

        var (r1, g1, b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        var r = Math.Clamp((int)Math.Round((r1 + m) * 255.0), 0, 255);
        var g = Math.Clamp((int)Math.Round((g1 + m) * 255.0), 0, 255);
        var b = Math.Clamp((int)Math.Round((b1 + m) * 255.0), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
