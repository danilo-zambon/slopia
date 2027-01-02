using System.Security.Cryptography;
using System.Text;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record AssignedTreePath(
    int PathIndex,
    string IndividualityId,
    string VariantId,
    TreeVariantDefinition Variant,
    IReadOnlySet<string> AvailableMarkers);

public sealed record VisibleBridgeInstance(
    int OwnerPathIndex,
    int PartnerPathIndex,
    string OwnerVariantId,
    string PartnerVariantId,
    BridgeNodeDefinition Bridge);

public sealed record AssembledCharacterTree(
    ulong TreeSeed,
    string VocationId,
    IReadOnlyList<string> IndividualityIds,
    IReadOnlyList<AssignedTreePath> Paths,
    IReadOnlyDictionary<string, VariantTreeNodeDefinition> NodesById,
    IReadOnlyDictionary<string, int> NodePathIndexById,
    IReadOnlyDictionary<string, VisibleBridgeInstance> VisibleBridgesById,
    IReadOnlyList<string> CenterRootNodeIds,
    IReadOnlyList<string> ValidationErrors)
{
    public bool IsValid => ValidationErrors.Count == 0;
    public int TotalBaseNodes => NodesById.Count;
    public int TotalVisibleBridges => VisibleBridgesById.Count;
}

public sealed record CharacterAttributeAllocation(
    int Might = 0,
    int Fortitude = 0,
    int Focus = 0,
    int Willpower = 0,
    int Agility = 0,
    int Precision = 0,
    int Defense = 0,
    int MaxEnergy = 0,
    int CooldownHaste = 0,
    int AttackSpeed = 0,
    int VitalRegen = 0,
    int CritDamage = 0,
    int MagicResist = 0,
    int Lifesteal = 0,
    int Tenacity = 0,
    int DefensePenetration = 0,
    int SummonPower = 0,
    int Evasion = 0,
    int StatusDuration = 0,
    int StatusPotency = 0,
    int SummonDuration = 0,
    int AreaSize = 0,
    int SkillResetChance = 0,
    int Luck = 0)
{
    public const int AttributeCount = 24;

    public int TotalSpent =>
        Math.Max(0, Might) + Math.Max(0, Fortitude) + Math.Max(0, Focus)
        + Math.Max(0, Willpower) + Math.Max(0, Agility) + Math.Max(0, Precision)
        + Math.Max(0, Defense) + Math.Max(0, MaxEnergy) + Math.Max(0, CooldownHaste)
        + Math.Max(0, AttackSpeed) + Math.Max(0, VitalRegen) + Math.Max(0, CritDamage)
        + Math.Max(0, MagicResist) + Math.Max(0, Lifesteal) + Math.Max(0, Tenacity)
        + Math.Max(0, DefensePenetration) + Math.Max(0, SummonPower) + Math.Max(0, Evasion)
        + Math.Max(0, StatusDuration) + Math.Max(0, StatusPotency) + Math.Max(0, SummonDuration)
        + Math.Max(0, AreaSize) + Math.Max(0, SkillResetChance) + Math.Max(0, Luck);

    public int Get(StatAttribute attr) => attr switch
    {
        StatAttribute.Might => Might,
        StatAttribute.Fortitude => Fortitude,
        StatAttribute.Focus => Focus,
        StatAttribute.Willpower => Willpower,
        StatAttribute.Agility => Agility,
        StatAttribute.Precision => Precision,
        StatAttribute.Defense => Defense,
        StatAttribute.MaxEnergy => MaxEnergy,
        StatAttribute.CooldownHaste => CooldownHaste,
        StatAttribute.AttackSpeed => AttackSpeed,
        StatAttribute.VitalRegen => VitalRegen,
        StatAttribute.CritDamage => CritDamage,
        StatAttribute.MagicResist => MagicResist,
        StatAttribute.Lifesteal => Lifesteal,
        StatAttribute.Tenacity => Tenacity,
        StatAttribute.DefensePenetration => DefensePenetration,
        StatAttribute.SummonPower => SummonPower,
        StatAttribute.Evasion => Evasion,
        StatAttribute.StatusDuration => StatusDuration,
        StatAttribute.StatusPotency => StatusPotency,
        StatAttribute.SummonDuration => SummonDuration,
        StatAttribute.AreaSize => AreaSize,
        StatAttribute.SkillResetChance => SkillResetChance,
        StatAttribute.Luck => Luck,
        _ => 0
    };

    public CharacterAttributeAllocation WithAdded(StatAttribute attr, int delta) => attr switch
    {
        StatAttribute.Might => this with { Might = Math.Max(0, Might + delta) },
        StatAttribute.Fortitude => this with { Fortitude = Math.Max(0, Fortitude + delta) },
        StatAttribute.Focus => this with { Focus = Math.Max(0, Focus + delta) },
        StatAttribute.Willpower => this with { Willpower = Math.Max(0, Willpower + delta) },
        StatAttribute.Agility => this with { Agility = Math.Max(0, Agility + delta) },
        StatAttribute.Precision => this with { Precision = Math.Max(0, Precision + delta) },
        StatAttribute.Defense => this with { Defense = Math.Max(0, Defense + delta) },
        StatAttribute.MaxEnergy => this with { MaxEnergy = Math.Max(0, MaxEnergy + delta) },
        StatAttribute.CooldownHaste => this with { CooldownHaste = Math.Max(0, CooldownHaste + delta) },
        StatAttribute.AttackSpeed => this with { AttackSpeed = Math.Max(0, AttackSpeed + delta) },
        StatAttribute.VitalRegen => this with { VitalRegen = Math.Max(0, VitalRegen + delta) },
        StatAttribute.CritDamage => this with { CritDamage = Math.Max(0, CritDamage + delta) },
        StatAttribute.MagicResist => this with { MagicResist = Math.Max(0, MagicResist + delta) },
        StatAttribute.Lifesteal => this with { Lifesteal = Math.Max(0, Lifesteal + delta) },
        StatAttribute.Tenacity => this with { Tenacity = Math.Max(0, Tenacity + delta) },
        StatAttribute.DefensePenetration => this with { DefensePenetration = Math.Max(0, DefensePenetration + delta) },
        StatAttribute.SummonPower => this with { SummonPower = Math.Max(0, SummonPower + delta) },
        StatAttribute.Evasion => this with { Evasion = Math.Max(0, Evasion + delta) },
        StatAttribute.StatusDuration => this with { StatusDuration = Math.Max(0, StatusDuration + delta) },
        StatAttribute.StatusPotency => this with { StatusPotency = Math.Max(0, StatusPotency + delta) },
        StatAttribute.SummonDuration => this with { SummonDuration = Math.Max(0, SummonDuration + delta) },
        StatAttribute.AreaSize => this with { AreaSize = Math.Max(0, AreaSize + delta) },
        StatAttribute.SkillResetChance => this with { SkillResetChance = Math.Max(0, SkillResetChance + delta) },
        StatAttribute.Luck => this with { Luck = Math.Max(0, Luck + delta) },
        _ => this
    };
}

/// <summary>
/// Resultado consolidado 1-para-1 dos 18 atributos alocados, combinando curvas sublineares suaves
/// (status escaláveis) e curvas assintóticas estilo League of Legends (valor bruto -> % impossível de chegar a 100%).
/// </summary>
public readonly record struct ComputedAttributeBonuses(
    int AttackBonus,
    int MaxHpBonus,
    double SkillPowerBonus,
    int EnergyRegenPerSecBonus,
    double MoveSpeedRaw,
    double MoveSpeedBonus,
    double CritChanceRaw,
    double CritChanceBonus,
    int PhysicalDefenseRawBonus,
    int MaxEnergyBonus,
    double CooldownHasteRaw,
    double CooldownReductionRatio,
    double AttackSpeedRaw,
    double AttackSpeedBonus,
    int HpRegenPerSecBonus,
    double CritDamageBonus,
    int MagicResistRawBonus,
    double LifestealRaw,
    double LifestealRatio,
    double TenacityRaw,
    double TenacityRatio,
    double DefensePenetrationRaw,
    double DefensePenetrationRatio,
    double SummonPowerBonus,
    double EvasionRaw,
    double EvasionChance,
    double StatusDurationRaw,
    double StatusDurationBonus,
    double StatusPotencyRaw,
    double StatusPotencyBonus,
    double SummonDurationRaw,
    double SummonDurationBonus,
    double AreaSizeRaw,
    double AreaSizeBonus,
    double SkillResetRaw,
    double SkillResetChance,
    double LuckRaw,
    double LuckBonus);

/// <summary>
/// Motor determinístico e data-driven de escalonamento dos 18 atributos puros 1-para-1.
/// Compartilhado entre Servidor (combate 20 Hz) e Cliente (preview exato de bônus e próximo ponto).
/// </summary>
public static class AttributeScalingEngine
{
    /// <summary>
    /// Curva sublinear contínua: derivada exata em p=0 igual a basePerPoint e estritamente decrescente a cada ponto extra.
    /// Impede ataque/vida infinitos sem nunca desperdiçar um ponto em níveis altíssimos.
    /// </summary>
    public static double ComputeSublinearValue(int points, double basePerPoint, double knee, double exponent)
    {
        if (points <= 0 || basePerPoint <= 0.0)
            return 0.0;
        var k = Math.Max(1.0, knee);
        var exp = Math.Clamp(exponent, 0.10, 0.99);
        return basePerPoint * k * (Math.Pow(1.0 + (points / k), exp) - 1.0) / exp;
    }

    /// <summary>
    /// Curva hiperbólica assintótica estilo League of Legends: MaxCap * raw / (raw + K).
    /// Nunca atinge MaxCap (nem 100%) e oferece retorno decrescente natural conforme o valor bruto cresce.
    /// </summary>
    public static double ComputeHyperbolicRate(double rawValue, double maxCap, double halfPointK)
    {
        if (rawValue <= 0.0 || maxCap <= 0.0)
            return 0.0;
        var k = Math.Max(1.0, halfPointK);
        return maxCap * (rawValue / (rawValue + k));
    }

    /// <summary>
    /// Fórmula clássica de mitigação de Armadura / Resistência Mágica estilo LoL: raw / (raw + K).
    /// Ex.: 100 Armadura = 50% redução; 300 = 75%; 1000 = 90.9%; nunca atinge 100%.
    /// </summary>
    public static double ComputeLolMitigationRatio(double rawDefense, double halfPointK = 100.0)
    {
        if (rawDefense <= 0.0)
            return 0.0;
        var k = Math.Max(1.0, halfPointK);
        return rawDefense / (rawDefense + k);
    }

    public static ComputedAttributeBonuses Compute(CharacterAttributeAllocation alloc, AttributeScalingRulesDefinition? rules = null)
    {
        var r = rules ?? new AttributeScalingRulesDefinition();
        var knee = r.SublinearKnee;
        var exp = r.SublinearExponent;

        var atk = (int)Math.Round(ComputeSublinearValue(alloc.Might, r.AttackBasePerPoint, knee, exp));
        var hp = (int)Math.Round(ComputeSublinearValue(alloc.Fortitude, r.MaxHpBasePerPoint, knee, exp));
        var skillPow = ComputeSublinearValue(alloc.Focus, r.SkillPowerBasePerPoint, knee, exp);
        var mpRegen = (int)Math.Round(ComputeSublinearValue(alloc.Willpower, r.EnergyRegenBasePerPoint, knee, exp));
        var msRaw = Math.Max(0, alloc.Agility) * r.MoveSpeedRawPerPoint;
        var msBonus = ComputeHyperbolicRate(msRaw, r.MoveSpeedMaxBonus, r.MoveSpeedHalfPointK);
        var critRaw = Math.Max(0, alloc.Precision) * r.CritChanceRawPerPoint;
        var critBonus = ComputeHyperbolicRate(critRaw, r.CritChanceMaxBonus, r.CritChanceHalfPointK);
        var armRaw = (int)Math.Round(Math.Max(0, alloc.Defense) * r.ArmorRawPerPoint);
        var maxMp = (int)Math.Round(ComputeSublinearValue(alloc.MaxEnergy, r.MaxEnergyBasePerPoint, knee, exp));
        var hasteRaw = Math.Max(0, alloc.CooldownHaste) * r.CooldownHasteRawPerPoint;
        var cdrRatio = ComputeHyperbolicRate(hasteRaw, r.CooldownHasteMaxRatio, r.CooldownHasteHalfPointK);
        var asRaw = Math.Max(0, alloc.AttackSpeed) * r.AttackSpeedRawPerPoint;
        var asBonus = ComputeHyperbolicRate(asRaw, r.AttackSpeedMaxBonus, r.AttackSpeedHalfPointK);
        var hpRegen = (int)Math.Round(ComputeSublinearValue(alloc.VitalRegen, r.VitalRegenBasePerPoint, knee, exp));
        var critDmg = ComputeSublinearValue(alloc.CritDamage, r.CritDamageBasePerPoint, knee, exp);
        var mrRaw = (int)Math.Round(Math.Max(0, alloc.MagicResist) * r.MagicResistRawPerPoint);
        var lsRaw = Math.Max(0, alloc.Lifesteal) * r.LifestealRawPerPoint;
        var lsRatio = ComputeHyperbolicRate(lsRaw, r.LifestealMaxRatio, r.LifestealHalfPointK);
        var tenRaw = Math.Max(0, alloc.Tenacity) * r.TenacityRawPerPoint;
        var tenRatio = ComputeHyperbolicRate(tenRaw, r.TenacityMaxRatio, r.TenacityHalfPointK);
        var penRaw = Math.Max(0, alloc.DefensePenetration) * r.DefensePenetrationRawPerPoint;
        var penRatio = ComputeHyperbolicRate(penRaw, r.DefensePenetrationMaxRatio, r.DefensePenetrationHalfPointK);
        var sumPow = ComputeSublinearValue(alloc.SummonPower, r.SummonPowerBasePerPoint, knee, exp);
        var evaRaw = Math.Max(0, alloc.Evasion) * r.EvasionRawPerPoint;
        var evaChance = ComputeHyperbolicRate(evaRaw, r.EvasionMaxChance, r.EvasionHalfPointK);
        var statusDurRaw = Math.Max(0, alloc.StatusDuration) * r.StatusDurationRawPerPoint;
        var statusDurBonus = ComputeHyperbolicRate(statusDurRaw, r.StatusDurationMaxBonus, r.StatusDurationHalfPointK);
        var statusPotRaw = Math.Max(0, alloc.StatusPotency) * r.StatusPotencyRawPerPoint;
        var statusPotBonus = ComputeHyperbolicRate(statusPotRaw, r.StatusPotencyMaxBonus, r.StatusPotencyHalfPointK);
        var sumDurRaw = Math.Max(0, alloc.SummonDuration) * r.SummonDurationRawPerPoint;
        var sumDurBonus = ComputeHyperbolicRate(sumDurRaw, r.SummonDurationMaxBonus, r.SummonDurationHalfPointK);
        var areaRaw = Math.Max(0, alloc.AreaSize) * r.AreaSizeRawPerPoint;
        var areaBonus = ComputeHyperbolicRate(areaRaw, r.AreaSizeMaxBonus, r.AreaSizeHalfPointK);
        var resetRaw = Math.Max(0, alloc.SkillResetChance) * r.SkillResetRawPerPoint;
        var resetChance = ComputeHyperbolicRate(resetRaw, r.SkillResetMaxChance, r.SkillResetHalfPointK);
        var luckRaw = Math.Max(0, alloc.Luck) * r.LuckRawPerPoint;
        var luckBonus = ComputeHyperbolicRate(luckRaw, r.LuckMaxBonus, r.LuckHalfPointK);

        return new ComputedAttributeBonuses(
            AttackBonus: atk,
            MaxHpBonus: hp,
            SkillPowerBonus: skillPow,
            EnergyRegenPerSecBonus: mpRegen,
            MoveSpeedRaw: msRaw,
            MoveSpeedBonus: msBonus,
            CritChanceRaw: critRaw,
            CritChanceBonus: critBonus,
            PhysicalDefenseRawBonus: armRaw,
            MaxEnergyBonus: maxMp,
            CooldownHasteRaw: hasteRaw,
            CooldownReductionRatio: cdrRatio,
            AttackSpeedRaw: asRaw,
            AttackSpeedBonus: asBonus,
            HpRegenPerSecBonus: hpRegen,
            CritDamageBonus: critDmg,
            MagicResistRawBonus: mrRaw,
            LifestealRaw: lsRaw,
            LifestealRatio: lsRatio,
            TenacityRaw: tenRaw,
            TenacityRatio: tenRatio,
            DefensePenetrationRaw: penRaw,
            DefensePenetrationRatio: penRatio,
            SummonPowerBonus: sumPow,
            EvasionRaw: evaRaw,
            EvasionChance: evaChance,
            StatusDurationRaw: statusDurRaw,
            StatusDurationBonus: statusDurBonus,
            StatusPotencyRaw: statusPotRaw,
            StatusPotencyBonus: statusPotBonus,
            SummonDurationRaw: sumDurRaw,
            SummonDurationBonus: sumDurBonus,
            AreaSizeRaw: areaRaw,
            AreaSizeBonus: areaBonus,
            SkillResetRaw: resetRaw,
            SkillResetChance: resetChance,
            LuckRaw: luckRaw,
            LuckBonus: luckBonus);
    }

    public static (string CurrentBonusText, string NextGainText) FormatCardSummary(
        StatAttribute attr,
        int points,
        AttributeScalingRulesDefinition? rules = null)
    {
        var r = rules ?? new AttributeScalingRulesDefinition();
        var p = Math.Max(0, points);
        var knee = r.SublinearKnee;
        var exp = r.SublinearExponent;

        switch (attr)
        {
            case StatAttribute.Might:
            {
                var cur = ComputeSublinearValue(p, r.AttackBasePerPoint, knee, exp);
                var nxt = ComputeSublinearValue(p + 1, r.AttackBasePerPoint, knee, exp) - cur;
                return ($"Ataque: +{(int)Math.Round(cur)} ATQ Base", $"+{nxt:F2} ATQ");
            }
            case StatAttribute.Fortitude:
            {
                var cur = ComputeSublinearValue(p, r.MaxHpBasePerPoint, knee, exp);
                var nxt = ComputeSublinearValue(p + 1, r.MaxHpBasePerPoint, knee, exp) - cur;
                return ($"Vida Maxima: +{(int)Math.Round(cur)} HP", $"+{nxt:F1} HP");
            }
            case StatAttribute.Focus:
            {
                var cur = ComputeSublinearValue(p, r.SkillPowerBasePerPoint, knee, exp) * 100.0;
                var nxt = (ComputeSublinearValue(p + 1, r.SkillPowerBasePerPoint, knee, exp) * 100.0) - cur;
                return ($"Poder de Skill: +{cur:F1}% Dano", $"+{nxt:F2}%");
            }
            case StatAttribute.Willpower:
            {
                var cur = ComputeSublinearValue(p, r.EnergyRegenBasePerPoint, knee, exp);
                var nxt = ComputeSublinearValue(p + 1, r.EnergyRegenBasePerPoint, knee, exp) - cur;
                return ($"Regen. de Energia: +{(int)Math.Round(cur)} MP/s", $"+{nxt:F2}/s");
            }
            case StatAttribute.Agility:
            {
                var raw = p * r.MoveSpeedRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.MoveSpeedMaxBonus, r.MoveSpeedHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.MoveSpeedRawPerPoint, r.MoveSpeedMaxBonus, r.MoveSpeedHalfPointK) * 100.0) - cur;
                return ($"Agilidade: {raw:F0} (+{cur:F1}% Vel. Mov.)", $"+{nxt:F2}%");
            }
            case StatAttribute.Precision:
            {
                var raw = p * r.CritChanceRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.CritChanceMaxBonus, r.CritChanceHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.CritChanceRawPerPoint, r.CritChanceMaxBonus, r.CritChanceHalfPointK) * 100.0) - cur;
                return ($"Precisao: {raw:F0} (+{cur:F1}% Critico)", $"+{nxt:F2}%");
            }
            case StatAttribute.Defense:
            {
                var raw = p * r.ArmorRawPerPoint;
                var cur = ComputeLolMitigationRatio(raw, r.ArmorHalfPointK) * 100.0;
                var nxt = (ComputeLolMitigationRatio((p + 1) * r.ArmorRawPerPoint, r.ArmorHalfPointK) * 100.0) - cur;
                return ($"Armadura: {raw:F0} (-{cur:F1}% Dano Fis.)", $"+{nxt:F2}%");
            }
            case StatAttribute.MaxEnergy:
            {
                var cur = ComputeSublinearValue(p, r.MaxEnergyBasePerPoint, knee, exp);
                var nxt = ComputeSublinearValue(p + 1, r.MaxEnergyBasePerPoint, knee, exp) - cur;
                return ($"Energia Maxima: +{(int)Math.Round(cur)} MP", $"+{nxt:F1} MP");
            }
            case StatAttribute.CooldownHaste:
            {
                var raw = p * r.CooldownHasteRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.CooldownHasteMaxRatio, r.CooldownHasteHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.CooldownHasteRawPerPoint, r.CooldownHasteMaxRatio, r.CooldownHasteHalfPointK) * 100.0) - cur;
                return ($"Aceleracao de Recarga: {raw:F0} (-{cur:F1}% CD)", $"+{nxt:F2}%");
            }
            case StatAttribute.AttackSpeed:
            {
                var raw = p * r.AttackSpeedRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.AttackSpeedMaxBonus, r.AttackSpeedHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.AttackSpeedRawPerPoint, r.AttackSpeedMaxBonus, r.AttackSpeedHalfPointK) * 100.0) - cur;
                return ($"Vel. de Ataque: {raw:F0} (+{cur:F1}% Vel. Atq.)", $"+{nxt:F2}%");
            }
            case StatAttribute.VitalRegen:
            {
                var cur = ComputeSublinearValue(p, r.VitalRegenBasePerPoint, knee, exp);
                var nxt = ComputeSublinearValue(p + 1, r.VitalRegenBasePerPoint, knee, exp) - cur;
                return ($"Regen. de Vida: +{(int)Math.Round(cur)} HP/s", $"+{nxt:F2}/s");
            }
            case StatAttribute.CritDamage:
            {
                var cur = ComputeSublinearValue(p, r.CritDamageBasePerPoint, knee, exp) * 100.0;
                var nxt = (ComputeSublinearValue(p + 1, r.CritDamageBasePerPoint, knee, exp) * 100.0) - cur;
                return ($"Dano Critico: +{cur:F1}% Mult. Crit.", $"+{nxt:F2}%");
            }
            case StatAttribute.MagicResist:
            {
                var raw = p * r.MagicResistRawPerPoint;
                var cur = ComputeLolMitigationRatio(raw, r.MagicResistHalfPointK) * 100.0;
                var nxt = (ComputeLolMitigationRatio((p + 1) * r.MagicResistRawPerPoint, r.MagicResistHalfPointK) * 100.0) - cur;
                return ($"Resist. Magica: {raw:F0} (-{cur:F1}% Dano Mag.)", $"+{nxt:F2}%");
            }
            case StatAttribute.Lifesteal:
            {
                var raw = p * r.LifestealRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.LifestealMaxRatio, r.LifestealHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.LifestealRawPerPoint, r.LifestealMaxRatio, r.LifestealHalfPointK) * 100.0) - cur;
                return ($"Roubo de Vida: {raw:F0} ({cur:F1}% Cura)", $"+{nxt:F2}%");
            }
            case StatAttribute.Tenacity:
            {
                var raw = p * r.TenacityRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.TenacityMaxRatio, r.TenacityHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.TenacityRawPerPoint, r.TenacityMaxRatio, r.TenacityHalfPointK) * 100.0) - cur;
                return ($"Tenacidade: {raw:F0} (-{cur:F1}% CC/Debuffs)", $"+{nxt:F2}%");
            }
            case StatAttribute.DefensePenetration:
            {
                var raw = p * r.DefensePenetrationRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.DefensePenetrationMaxRatio, r.DefensePenetrationHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.DefensePenetrationRawPerPoint, r.DefensePenetrationMaxRatio, r.DefensePenetrationHalfPointK) * 100.0) - cur;
                return ($"Penetracao: {raw:F0} ({cur:F1}% Def/RM)", $"+{nxt:F2}%");
            }
            case StatAttribute.SummonPower:
            {
                var cur = ComputeSublinearValue(p, r.SummonPowerBasePerPoint, knee, exp) * 100.0;
                var nxt = (ComputeSublinearValue(p + 1, r.SummonPowerBasePerPoint, knee, exp) * 100.0) - cur;
                return ($"Poder de Invocacao: +{cur:F1}% HP/ATQ", $"+{nxt:F2}%");
            }
            case StatAttribute.Evasion:
            {
                var raw = p * r.EvasionRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.EvasionMaxChance, r.EvasionHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.EvasionRawPerPoint, r.EvasionMaxChance, r.EvasionHalfPointK) * 100.0) - cur;
                return ($"Esquiva: {raw:F0} ({cur:F1}% Chance)", $"+{nxt:F2}%");
            }
            case StatAttribute.StatusDuration:
            {
                var raw = p * r.StatusDurationRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.StatusDurationMaxBonus, r.StatusDurationHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.StatusDurationRawPerPoint, r.StatusDurationMaxBonus, r.StatusDurationHalfPointK) * 100.0) - cur;
                return ($"Tempo Buff/Debuff: {raw:F0} (+{cur:F1}% Duracao)", $"+{nxt:F2}%");
            }
            case StatAttribute.StatusPotency:
            {
                var raw = p * r.StatusPotencyRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.StatusPotencyMaxBonus, r.StatusPotencyHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.StatusPotencyRawPerPoint, r.StatusPotencyMaxBonus, r.StatusPotencyHalfPointK) * 100.0) - cur;
                return ($"Efeito Buff/Debuff: {raw:F0} (+{cur:F1}% Potencia)", $"+{nxt:F2}%");
            }
            case StatAttribute.SummonDuration:
            {
                var raw = p * r.SummonDurationRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.SummonDurationMaxBonus, r.SummonDurationHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.SummonDurationRawPerPoint, r.SummonDurationMaxBonus, r.SummonDurationHalfPointK) * 100.0) - cur;
                return ($"Tempo Invocacao: {raw:F0} (+{cur:F1}% Tempo)", $"+{nxt:F2}%");
            }
            case StatAttribute.AreaSize:
            {
                var raw = p * r.AreaSizeRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.AreaSizeMaxBonus, r.AreaSizeHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.AreaSizeRawPerPoint, r.AreaSizeMaxBonus, r.AreaSizeHalfPointK) * 100.0) - cur;
                return ($"Area de Efeito: {raw:F0} (+{cur:F1}% Raio/AoE)", $"+{nxt:F2}%");
            }
            case StatAttribute.SkillResetChance:
            {
                var raw = p * r.SkillResetRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.SkillResetMaxChance, r.SkillResetHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.SkillResetRawPerPoint, r.SkillResetMaxChance, r.SkillResetHalfPointK) * 100.0) - cur;
                return ($"Reset de Skill: {raw:F0} ({cur:F1}% Chance)", $"+{nxt:F2}%");
            }
            case StatAttribute.Luck:
            {
                var raw = p * r.LuckRawPerPoint;
                var cur = ComputeHyperbolicRate(raw, r.LuckMaxBonus, r.LuckHalfPointK) * 100.0;
                var nxt = (ComputeHyperbolicRate((p + 1) * r.LuckRawPerPoint, r.LuckMaxBonus, r.LuckHalfPointK) * 100.0) - cur;
                return ($"Sorte: {raw:F0} (+{cur:F1}% Drops/RNG)", $"+{nxt:F2}%");
            }
            default:
                return ("0", "+0");
        }
    }
}

public sealed record AggregatedTreeMechanicalEffects(
    double LifestealRatio,
    int EnergyLeechOnHit,
    double CritChanceBonus,
    int BurnDotDamagePerTick,
    int SlowOnHitTicks,
    int ShieldOnCastAmount,
    double ExecuteLowHpDamageBonus,
    double AoeDamageBonus,
    double ThornsReflectRatio,
    int HasteOnCastTicks,
    double MarkComboDamageBonus,
    double SummonPassiveRegenRatio = 0.0);

public sealed record AggregatedSixPathBuildStats(
    string VocationId,
    int Level,
    int SpentPoints,
    int MaxSkillPoints,
    int MaxHp,
    int MaxEnergy,
    int AttackPower,
    int Defense,
    int EnergyRegenPerSecond,
    EnergyBehaviorKind EnergyBehavior,
    int EnergyGainOnHit,
    double TotalDamageMultiplierBonus,
    int TotalCooldownReductionMs,
    IReadOnlyList<string> GrantedSkillIds,
    IReadOnlyList<string> ActiveBridgeIds,
    IReadOnlySet<string> ActiveMarkers);

public sealed record BridgeCycleCheckResult(
    bool HasCycle,
    IReadOnlyList<IReadOnlyList<string>> CyclePaths);

public sealed record BridgeComboSimulationResult(
    int VisibleBridgeCount,
    int TestedBridgeCount,
    int TriggeredCombos,
    int MaxObservedChainDepth,
    bool HasCycle,
    bool Passed,
    string? FailureReason);

public sealed record CharacterSimilarityReport(
    int SimulatedCharacters,
    int InvalidTrees,
    int CharactersWithUnreachableNodes,
    int CharactersWithBridgeCycles,
    int IdenticalBuildPairs,
    int TotalPairsCompared,
    double MeanIndividualityJaccard,
    double MeanVariantJaccard,
    double MeanAllocatedNodeJaccard,
    double P50AllocatedNodeJaccard,
    double P95AllocatedNodeJaccard,
    double MaxAllocatedNodeJaccard,
    int DistinctVocationsUsed,
    int DistinctIndividualitiesUsed,
    int DistinctVariantsUsed);

/// <summary>
/// Motor determinístico da Árvore Completa de 6 Caminhos, 26 Vocações, Pontes por Marcadores e Anti-Loop:
/// - Personagem possui 1 Vocação (26 classes) + 2 a 6 Individualidades + semente salva no servidor;
/// - Sempre monta exatamente 6 caminhos partindo do centro (1..3 caminhos por individualidade, sem repetir variante,
///   respeitando exclusivamente as variantes aprovadas disponíveis);
/// - Pontes (6..10 por variante) só aparecem quando o personagem pode usar ambos os lados por marcadores;
/// - Proíbe laços infinitos (detecção de ciclos em grafo direcionado de marcadores);
/// - Orçamento limitado a 150 pontos (em ~450 nós) e redistribuição (Respec) com custo configurável em dados.
/// </summary>
public static class SixPathTreeEngine
{
    /// <summary>
    /// Nível máximo praticamente infinito (999.999) que mantém 100% de segurança contra overflow em Int32/Int64.
    /// </summary>
    public const int MaxPlayerLevel = 999_999;

    /// <summary>
    /// Nível teto para ganho de pontos da Árvore de Habilidades (100 pontos no nível 100).
    /// Pontos de Atributos continuam sendo ganhos em qualquer nível sem limite.
    /// </summary>
    public const int SkillTreePointCapLevel = 100;

    public static int ComputeMaxSkillPointsForLevel(int level, CharacterTreeRulesDefinition rules)
    {
        var clamped = Math.Clamp(level, 1, SkillTreePointCapLevel);
        // 1 ponto de árvore de habilidades por nível (somente até o nível 100 -> MaxLevelSkillPoints = 100)
        return Math.Clamp((int)Math.Floor(clamped * (rules.MaxLevelSkillPoints / 100.0)), 1, rules.MaxLevelSkillPoints);
    }

    public static int ComputeMaxAttributePointsForLevel(int level, CharacterTreeRulesDefinition? rules = null)
    {
        var clamped = Math.Clamp(level, 1, MaxPlayerLevel);
        var earlyCap = rules is not null && rules.AttributeEarlyPointsCapLevel > 0
            ? rules.AttributeEarlyPointsCapLevel
            : SkillTreePointCapLevel;
        var earlyPerLevel = rules is not null && rules.AttributePointsPerLevelUpToCap > 0
            ? rules.AttributePointsPerLevelUpToCap
            : 2;
        var postPerLevel = rules is not null && rules.AttributePointsPerLevelAfterCap > 0
            ? rules.AttributePointsPerLevelAfterCap
            : 1;

        if (clamped <= earlyCap)
            return clamped * earlyPerLevel;

        return (earlyCap * earlyPerLevel) + ((clamped - earlyCap) * postPerLevel);
    }

    /// <summary>
    /// Agrega todos os efeitos mecânicos reais dos nós passivos, modificadores, keystones e pontes alocados na árvore.
    /// Nenhum nó da árvore serve apenas para status puro: cada nó ativa efeitos tangíveis em combate.
    /// </summary>
    public static AggregatedTreeMechanicalEffects AggregateTreeMechanicalEffects(
        AssembledCharacterTree tree,
        IReadOnlyCollection<string> allocatedIds)
    {
        double lifesteal = 0;
        int energyLeech = 0;
        double critBonus = 0;
        int burnDot = 0;
        int slowTicks = 0;
        int shieldOnCast = 0;
        double executeBonus = 0;
        double aoeBonus = 0;
        double thorns = 0;
        int hasteTicks = 0;
        double markCombo = 0;
        double summonRegen = 0;

        foreach (var id in allocatedIds)
        {
            if (tree.NodesById.TryGetValue(id, out var node))
            {
                var tierScale = 1.0 + Math.Max(0, node.Tier - 1) * 0.15;
                var kindScale = node.Kind == SkillTreeNodeKind.Keystone ? 2.0 : (node.Kind == SkillTreeNodeKind.Modifier ? 1.35 : 1.0);
                var mult = tierScale * kindScale;
                var tag = node.TargetModifierTag ?? string.Empty;

                if (tag.Contains("effect_lifesteal", StringComparison.OrdinalIgnoreCase))
                    lifesteal += 0.025 * mult;
                else if (tag.Contains("effect_energy_leech", StringComparison.OrdinalIgnoreCase))
                    energyLeech += Math.Max(1, (int)Math.Round(2.0 * mult));
                else if (tag.Contains("effect_crit_surge", StringComparison.OrdinalIgnoreCase))
                    critBonus += 0.02 * mult;
                else if (tag.Contains("effect_dot_burn", StringComparison.OrdinalIgnoreCase))
                    burnDot += Math.Max(2, (int)Math.Round(3.0 * mult));
                else if (tag.Contains("effect_slow_chill", StringComparison.OrdinalIgnoreCase))
                    slowTicks += Math.Max(6, (int)Math.Round(10.0 * mult));
                else if (tag.Contains("effect_shield_on_cast", StringComparison.OrdinalIgnoreCase))
                    shieldOnCast += Math.Max(6, (int)Math.Round(10.0 * mult));
                else if (tag.Contains("effect_execute_low_hp", StringComparison.OrdinalIgnoreCase))
                    executeBonus += 0.04 * mult;
                else if (tag.Contains("effect_aoe_amplification", StringComparison.OrdinalIgnoreCase))
                    aoeBonus += 0.03 * mult;
                else if (tag.Contains("effect_thorns_reflect", StringComparison.OrdinalIgnoreCase))
                    thorns += 0.03 * mult;
                else if (tag.Contains("effect_dash_momentum", StringComparison.OrdinalIgnoreCase))
                    hasteTicks += Math.Max(6, (int)Math.Round(10.0 * mult));
                else if (tag.Contains("effect_summon_regen", StringComparison.OrdinalIgnoreCase))
                    summonRegen += 0.03 * mult;
                else if (tag.Contains("effect_mark_detonator", StringComparison.OrdinalIgnoreCase))
                    markCombo += 0.035 * mult;
            }
            else if (tree.VisibleBridgesById.TryGetValue(id, out var brInst))
            {
                markCombo += Math.Max(0.02, (brInst.Bridge.ComboBonusMultiplier - 1.0) * 0.5);
            }
        }

        return new AggregatedTreeMechanicalEffects(
            LifestealRatio: Math.Min(0.35, Math.Round(lifesteal, 4)),
            EnergyLeechOnHit: Math.Min(35, energyLeech),
            CritChanceBonus: Math.Min(0.45, Math.Round(critBonus, 4)),
            BurnDotDamagePerTick: Math.Min(80, burnDot),
            SlowOnHitTicks: Math.Min(80, slowTicks),
            ShieldOnCastAmount: Math.Min(240, shieldOnCast),
            ExecuteLowHpDamageBonus: Math.Min(0.60, Math.Round(executeBonus, 4)),
            AoeDamageBonus: Math.Min(0.50, Math.Round(aoeBonus, 4)),
            ThornsReflectRatio: Math.Min(0.35, Math.Round(thorns, 4)),
            HasteOnCastTicks: Math.Min(80, hasteTicks),
            MarkComboDamageBonus: Math.Min(0.60, Math.Round(markCombo, 4)),
            SummonPassiveRegenRatio: Math.Min(0.15, Math.Round(summonRegen, 4)));
    }

    public static int ComputeRespecGoldCost(int allocatedNodeCount, int previousRespecCount, CharacterTreeRulesDefinition rules)
    {
        if (allocatedNodeCount <= 0)
            return 0;
        return rules.BaseRespecGoldCost
            + Math.Max(0, previousRespecCount) * rules.RespecGoldCostPerPreviousRespec
            + allocatedNodeCount * rules.RespecGoldCostPerAllocatedNode;
    }

    public static ulong DeriveDeterministicTreeSeed(string characterId, string vocationId, IReadOnlyList<string> individualityIds, ulong serverSalt = 0)
    {
        var canonical = $"{characterId}|{vocationId}|{string.Join(",", individualityIds.OrderBy(i => i, StringComparer.Ordinal))}|{serverSalt}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return BitConverter.ToUInt64(hash, 0);
    }

    /// <summary>
    /// Sorteia deterministicamente a Origem do personagem seguindo os pesos em dados (80% Comum, 14% Clã, 4% Receptáculo, 2% Restrição Celeste).
    /// </summary>
    public static CharacterOriginKind RollCharacterOriginDeterministic(
        OriginsAndClansCatalogDefinition catalog,
        DeterministicRng rng)
    {
        if (catalog.Origins.Count == 0)
            return CharacterOriginKind.Common;

        var totalWeight = catalog.Origins.Sum(o => Math.Max(0.0, o.ProbabilityWeight));
        if (totalWeight <= 0)
            return CharacterOriginKind.Common;

        var roll = rng.NextDouble01() * totalWeight;
        var acc = 0.0;
        foreach (var orig in catalog.Origins)
        {
            acc += Math.Max(0.0, orig.ProbabilityWeight);
            if (roll <= acc)
                return orig.Origin;
        }

        return catalog.Origins[^1].Origin;
    }

    public static ClanDefinition? RollClanDeterministic(
        OriginsAndClansCatalogDefinition catalog,
        DeterministicRng rng)
    {
        if (catalog.Clans.Count == 0)
            return null;
        return catalog.Clans[rng.NextInt(0, catalog.Clans.Count)];
    }

    public static bool IsPhysicalIndividuality(IndividualityDefinition ind) =>
        ind.IsPhysicalOnly ||
        ind.PowerSourceId.Equals("iron_physique", StringComparison.Ordinal) ||
        ind.PowerSourceId.Equals("breath_cadence", StringComparison.Ordinal);

    /// <summary>
    /// Sorteia individualidades respeitando a Origem: Restrição Celeste recebe APENAS individualidades físicas.
    /// </summary>
    public static IReadOnlyList<string> RollIndividualitiesForOrigin(
        CharacterOriginKind origin,
        int desiredCount,
        ImmutableWorldContent content,
        DeterministicRng rng)
    {
        var candidates = content.Individualities.Values
            .Where(ind => origin != CharacterOriginKind.CelestialRestriction || IsPhysicalIndividuality(ind))
            .OrderBy(ind => ind.Id, StringComparer.Ordinal)
            .ToList();

        var maxAllowed = Math.Min(content.TreeRules.MaxIndividualities, candidates.Count);
        var minAllowed = Math.Min(content.TreeRules.MinIndividualities, maxAllowed);
        var targetCount = maxAllowed <= 0 ? 0 : Math.Clamp(desiredCount, minAllowed, maxAllowed);
        var chosen = new List<string>(targetCount);
        for (var i = 0; i < targetCount && candidates.Count > 0; i++)
        {
            var idx = rng.NextInt(0, candidates.Count);
            chosen.Add(candidates[idx].Id);
            candidates.RemoveAt(idx);
        }

        return chosen;
    }

    /// <summary>
    /// Monta deterministicamente a Árvore Completa de 6 Caminhos a partir da semente salva.
    /// </summary>
    public static AssembledCharacterTree AssembleCharacterTree(
        string vocationId,
        IReadOnlyList<string> individualityIds,
        ulong treeSeed,
        ImmutableWorldContent content)
    {
        var rules = content.TreeRules;
        var errors = new List<string>();

        if (!content.Vocations.ContainsKey(vocationId))
            errors.Add($"Vocação '{vocationId}' inexistente no catálogo.");

        var distinctInds = individualityIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        if (distinctInds.Count < rules.MinIndividualities || distinctInds.Count > rules.MaxIndividualities)
            errors.Add($"Personagem deve ter entre {rules.MinIndividualities} e {rules.MaxIndividualities} individualidades distintas (recebido: {distinctInds.Count}).");

        var approvedVariantsByInd = new Dictionary<string, List<TreeVariantDefinition>>(StringComparer.Ordinal);
        var totalApprovedCapacity = 0;

        foreach (var indId in distinctInds)
        {
            if (!content.Individualities.TryGetValue(indId, out var ind))
            {
                errors.Add($"Individualidade '{indId}' inexistente.");
                continue;
            }

            var approved = ind.VariantIds
                .Where(vid => content.TreeVariants.TryGetValue(vid, out var v) && v.IsApproved)
                .Select(vid => content.TreeVariants[vid])
                .OrderBy(v => v.VariantId, StringComparer.Ordinal)
                .ToList();

            if (approved.Count == 0)
            {
                errors.Add($"Individualidade '{indId}' não possui nenhuma variante aprovada.");
                continue;
            }

            approvedVariantsByInd[indId] = approved;
            totalApprovedCapacity += Math.Min(rules.MaxPathsPerIndividuality, approved.Count);
        }

        var effectiveTotalPaths = rules.ExpectedNodesPerVariant == 0
            ? Math.Min(rules.TotalPaths, totalApprovedCapacity)
            : rules.TotalPaths;

        if (totalApprovedCapacity < effectiveTotalPaths || effectiveTotalPaths <= 0)
            errors.Add($"Capacidade total de variantes aprovadas ({totalApprovedCapacity}) é insuficiente para preencher os {effectiveTotalPaths} caminhos.");

        if (errors.Count > 0)
        {
            return new AssembledCharacterTree(
                treeSeed, vocationId, distinctInds, [],
                new Dictionary<string, VariantTreeNodeDefinition>(),
                new Dictionary<string, int>(),
                new Dictionary<string, VisibleBridgeInstance>(),
                [], errors);
        }

        var rng = new DeterministicRng(treeSeed);

        // 1. Distribuir os caminhos entre as N individualidades (cada uma ocupa 1..min(3, aprovadas))
        var pathCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var indId in distinctInds)
            pathCounts[indId] = rules.MinPathsPerIndividuality;

        var remainingPaths = Math.Max(0, effectiveTotalPaths - distinctInds.Count * rules.MinPathsPerIndividuality);
        while (remainingPaths > 0)
        {
            var eligible = distinctInds
                .Where(id => pathCounts[id] < Math.Min(rules.MaxPathsPerIndividuality, approvedVariantsByInd[id].Count))
                .ToList();

            if (eligible.Count == 0)
            {
                errors.Add("Impossível distribuir todos os 6 caminhos sem violar limite de variantes aprovadas.");
                break;
            }

            var chosen = eligible[rng.NextInt(0, eligible.Count)];
            pathCounts[chosen]++;
            remainingPaths--;
        }

        // 2. Sortear variantes sem repetição para cada individualidade e embaralhar a ordem radial dos 6 caminhos
        var rawPaths = new List<(string IndId, TreeVariantDefinition Variant)>(rules.TotalPaths);
        foreach (var indId in distinctInds)
        {
            var pool = new List<TreeVariantDefinition>(approvedVariantsByInd[indId]);
            var need = pathCounts[indId];
            for (var k = 0; k < need; k++)
            {
                var idx = rng.NextInt(0, pool.Count);
                rawPaths.Add((indId, pool[idx]));
                pool.RemoveAt(idx);
            }
        }

        // Fisher-Yates determinístico para posicionar os 6 caminhos ao redor do centro
        for (var i = rawPaths.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (rawPaths[i], rawPaths[j]) = (rawPaths[j], rawPaths[i]);
        }

        // 2B. Deduplicação determinística de GrantedSkillId entre todos os 6 caminhos da árvore montada
        // Garante que NENHUMA skill apareça repetida na árvore completa de qualquer personagem (102/102 únicas),
        // preservando skills passivas como passivas, supremas/ativas como ativas e sincronizando os rótulos skill:<id>| nas melhorias filhas.
        var deduplicatedVariants = BuildDeduplicatedVariantsForOrderedPaths(
            rawPaths.Select(r => r.Variant).ToList(),
            treeSeed,
            content);

        var paths = new List<AssignedTreePath>(rules.TotalPaths);
        var nodesById = new Dictionary<string, VariantTreeNodeDefinition>(StringComparer.Ordinal);
        var nodePathIndexById = new Dictionary<string, int>(StringComparer.Ordinal);
        var centerRootNodeIds = new List<string>();
        var seenTreeSkills = new HashSet<string>(StringComparer.Ordinal);

        for (var p = 0; p < rawPaths.Count; p++)
        {
            var indId = rawPaths[p].IndId;
            var variant = deduplicatedVariants[p];
            var markers = new HashSet<string>(variant.SignatureMarkers, StringComparer.Ordinal);
            foreach (var node in variant.Nodes)
            {
                if (node.ProducedMarkers is not null)
                {
                    foreach (var pm in node.ProducedMarkers)
                        markers.Add(pm);
                }

                if (!nodesById.TryAdd(node.NodeId, node))
                    errors.Add($"Nó duplicado '{node.NodeId}' na árvore montada.");
                else
                    nodePathIndexById[node.NodeId] = p;

                if (!string.IsNullOrWhiteSpace(node.GrantedSkillId) && !seenTreeSkills.Add(node.GrantedSkillId))
                    errors.Add($"Skill repetida '{node.GrantedSkillId}' na árvore montada.");

                if (node.ParentNodeIds.Count == 0)
                    centerRootNodeIds.Add(node.NodeId);
            }

            paths.Add(new AssignedTreePath(p, indId, variant.VariantId, variant, markers));
        }

        // 3. Filtrar pontes: só aparecem se o personagem puder usar os dois lados por marcadores
        var visibleBridges = new Dictionary<string, VisibleBridgeInstance>(StringComparer.Ordinal);
        foreach (var ownerPath in paths)
        {
            foreach (var bridge in ownerPath.Variant.Bridges)
            {
                if (!bridge.RequiredLeftMarkers.All(ownerPath.AvailableMarkers.Contains))
                    continue;

                // Busca outro caminho (da mesma individualidade se permitido, ou de outra) que forneça os marcadores da direita
                AssignedTreePath? partner = null;
                foreach (var candidate in paths)
                {
                    if (candidate.PathIndex == ownerPath.PathIndex)
                        continue;
                    if (!bridge.AllowSameIndividuality &&
                        string.Equals(candidate.IndividualityId, ownerPath.IndividualityId, StringComparison.Ordinal))
                        continue;
                    if (bridge.RequiredRightMarkers.All(candidate.AvailableMarkers.Contains))
                    {
                        partner = candidate;
                        break;
                    }
                }

                if (partner is null)
                    continue;

                visibleBridges[bridge.BridgeId] = new VisibleBridgeInstance(
                    ownerPath.PathIndex,
                    partner.PathIndex,
                    ownerPath.VariantId,
                    partner.VariantId,
                    bridge);
            }
        }

        // 4. Verificação de integridade: zero nós inalcançáveis (BFS a partir do centro) e zero ciclos em pontes
        var unreachable = FindUnreachableIds(nodesById, visibleBridges, centerRootNodeIds);
        if (unreachable.Count > 0)
            errors.Add($"Árvore contém {unreachable.Count} nó(s)/ponte(s) inalcançáveis a partir do centro.");

        var cycleCheck = DetectBridgeCycles(visibleBridges.Values.Select(b => b.Bridge).ToList());
        if (cycleCheck.HasCycle)
            errors.Add($"Ciclo infinito detectado nas pontes visíveis ({cycleCheck.CyclePaths.Count} ciclo(s)).");

        return new AssembledCharacterTree(
            treeSeed,
            vocationId,
            distinctInds,
            paths,
            nodesById,
            nodePathIndexById,
            visibleBridges,
            centerRootNodeIds,
            errors);
    }

    /// <summary>
    /// Resolve deterministicamente a lista de variantes na ordem dos 6 caminhos garantindo ZERO skills repetidas
    /// em toda a árvore montada (inclusive entre caminhos de mesma individualidade ou fonte de poder).
    /// Compartilhado entre Servidor (AssembleCharacterTree) e Cliente (SkillTreeModalController/HUD).
    /// </summary>
    public static IReadOnlyList<TreeVariantDefinition> BuildDeduplicatedVariantsForOrderedPaths(
        IReadOnlyList<TreeVariantDefinition> orderedVariants,
        ulong treeSeed,
        ImmutableWorldContent content)
    {
        if (orderedVariants.Count == 0)
            return orderedVariants;

        var usedSkills = new HashSet<string>(StringComparer.Ordinal);
        var treeSkills = content.Skills.Values
            .Where(s => s.Scope == SkillScope.Tree)
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

        if (treeSkills.Count == 0)
            return orderedVariants;

        var rng = new DeterministicRng(treeSeed ^ 0x9E3779B97F4A7C15UL);
        var result = new List<TreeVariantDefinition>(orderedVariants.Count);

        for (var p = 0; p < orderedVariants.Count; p++)
        {
            var variant = orderedVariants[p];
            var indPowerSource = content.Individualities.TryGetValue(variant.IndividualityId, out var indDef)
                ? indDef.PowerSourceId
                : null;

            var nodeMap = variant.Nodes.ToDictionary(n => n.NodeId, StringComparer.Ordinal);
            var replacedSkillByNodeId = new Dictionary<string, (string OldSkillId, string NewSkillId)>(StringComparer.Ordinal);
            var updatedNodes = new List<VariantTreeNodeDefinition>(variant.Nodes.Count);

            // Passo 1: garantir unicidade de GrantedSkillId nos nós de skill desta variante em relação aos caminhos já processados
            foreach (var node in variant.Nodes)
            {
                if (string.IsNullOrWhiteSpace(node.GrantedSkillId))
                {
                    updatedNodes.Add(node);
                    continue;
                }

                var origSkillId = node.GrantedSkillId;
                if (usedSkills.Add(origSkillId))
                {
                    updatedNodes.Add(node);
                    continue;
                }

                // Precisa substituir por uma skill de árvore ainda não usada nesta árvore completa
                content.Skills.TryGetValue(origSkillId, out var origSkill);
                var wantPassive = origSkill?.IsPassiveActivation ?? false;
                var wantSupreme = node.Kind == SkillTreeNodeKind.Supreme;
                var preferSource = origSkill?.PowerSourceId ?? indPowerSource;

                var replacement = PickUnusedTreeSkill(treeSkills, usedSkills, wantPassive, wantSupreme, preferSource, rng);
                if (replacement is null)
                {
                    updatedNodes.Add(node);
                    continue;
                }

                usedSkills.Add(replacement.Id);
                replacedSkillByNodeId[node.NodeId] = (origSkillId, replacement.Id);
                updatedNodes.Add(node with { GrantedSkillId = replacement.Id });
            }

            // Passo 2: se houve substituição nesta variante, atualiza a referência skill:<oldId>| nos nós de melhoria/sub-melhoria filhos
            if (replacedSkillByNodeId.Count > 0)
            {
                // Mapeia cada nó para seu nó-skill ancestral imediato dentro da variante
                string? FindOwnerSkillNodeId(string nodeId)
                {
                    var curId = nodeId;
                    for (var guard = 0; guard < 8; guard++)
                    {
                        if (!nodeMap.TryGetValue(curId, out var cur))
                            return null;
                        if (!string.IsNullOrWhiteSpace(cur.GrantedSkillId))
                            return cur.NodeId;
                        if (cur.ParentNodeIds.Count == 0)
                            return null;
                        curId = cur.ParentNodeIds[0];
                    }
                    return null;
                }

                for (var i = 0; i < updatedNodes.Count; i++)
                {
                    var n = updatedNodes[i];
                    if (!string.IsNullOrWhiteSpace(n.GrantedSkillId) || string.IsNullOrWhiteSpace(n.TargetModifierTag))
                        continue;

                    var ownerNodeId = FindOwnerSkillNodeId(n.NodeId);
                    if (ownerNodeId is null || !replacedSkillByNodeId.TryGetValue(ownerNodeId, out var rep))
                        continue;

                    var oldPrefix = $"skill:{rep.OldSkillId}|";
                    var newPrefix = $"skill:{rep.NewSkillId}|";
                    if (n.TargetModifierTag.Contains(oldPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        updatedNodes[i] = n with
                        {
                            TargetModifierTag = n.TargetModifierTag.Replace(oldPrefix, newPrefix, StringComparison.OrdinalIgnoreCase)
                        };
                    }
                }
            }

            result.Add(replacedSkillByNodeId.Count > 0 ? variant with { Nodes = updatedNodes } : variant);
        }

        return result;
    }

    public static IReadOnlyList<TreeVariantDefinition> ResolveDeduplicatedVariantsForSync(
        IReadOnlyList<string> assignedVariantIds,
        ulong treeSeed,
        ImmutableWorldContent content)
    {
        var ordered = new List<TreeVariantDefinition>(assignedVariantIds.Count);
        foreach (var vid in assignedVariantIds)
        {
            if (content.TreeVariants.TryGetValue(vid, out var v))
                ordered.Add(v);
        }
        return BuildDeduplicatedVariantsForOrderedPaths(ordered, treeSeed, content);
    }

    private static SpatialSkillDefinition? PickUnusedTreeSkill(
        List<SpatialSkillDefinition> allTreeSkills,
        HashSet<string> usedSkills,
        bool wantPassive,
        bool wantSupreme,
        string? preferSource,
        DeterministicRng rng)
    {
        var candidates = allTreeSkills
            .Where(s => !usedSkills.Contains(s.Id) && s.IsPassiveActivation == wantPassive)
            .ToList();

        if (candidates.Count == 0)
            candidates = allTreeSkills.Where(s => !usedSkills.Contains(s.Id)).ToList();
        if (candidates.Count == 0)
            return null;

        // Prioridade 1: mesma Fonte de Poder (e grau alto se for Suprema)
        if (!string.IsNullOrWhiteSpace(preferSource))
        {
            var sameSrc = candidates.Where(s => string.Equals(s.PowerSourceId, preferSource, StringComparison.Ordinal)).ToList();
            if (sameSrc.Count > 0)
            {
                if (wantSupreme)
                {
                    var highGrade = sameSrc.Where(s => s.Grade >= PowerGrade.Grade1).ToList();
                    if (highGrade.Count > 0)
                        return highGrade[rng.NextInt(0, highGrade.Count)];
                }
                return sameSrc[rng.NextInt(0, sameSrc.Count)];
            }
        }

        // Prioridade 2: grau alto para Suprema
        if (wantSupreme)
        {
            var highGradeAny = candidates.Where(s => s.Grade >= PowerGrade.Grade1).ToList();
            if (highGradeAny.Count > 0)
                return highGradeAny[rng.NextInt(0, highGradeAny.Count)];
        }

        return candidates[rng.NextInt(0, candidates.Count)];
    }

    /// <summary>
    /// Verifica alcançabilidade completa por BFS a partir do centro (todos os ~450 nós + todas as pontes visíveis).
    /// </summary>
    public static IReadOnlyList<string> FindUnreachableIds(
        IReadOnlyDictionary<string, VariantTreeNodeDefinition> nodesById,
        IReadOnlyDictionary<string, VisibleBridgeInstance> visibleBridgesById,
        IReadOnlyList<string> centerRootNodeIds)
    {
        var childrenByParent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var node in nodesById.Values)
        {
            foreach (var pid in node.ParentNodeIds)
            {
                if (!childrenByParent.TryGetValue(pid, out var list))
                {
                    list = [];
                    childrenByParent[pid] = list;
                }
                list.Add(node.NodeId);
            }
        }

        var visited = new HashSet<string>(centerRootNodeIds, StringComparer.Ordinal);
        var queue = new Queue<string>(centerRootNodeIds);
        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            if (!childrenByParent.TryGetValue(curr, out var kids))
                continue;
            foreach (var kid in kids)
            {
                if (visited.Add(kid))
                    queue.Enqueue(kid);
            }
        }

        var unreachable = new List<string>();
        foreach (var nodeId in nodesById.Keys)
        {
            if (!visited.Contains(nodeId))
                unreachable.Add(nodeId);
        }

        foreach (var (bridgeId, bridge) in visibleBridgesById)
        {
            if (!visited.Contains(bridge.Bridge.AnchorNodeId))
                unreachable.Add(bridgeId);
        }

        return unreachable;
    }

    /// <summary>
    /// Detecta ciclos direcionados no grafo de pontes (EmittedMarkers -> RequiredLeft/RightMarkers).
    /// Garante impossibilidade de laços infinitos em combos de pontes.
    /// </summary>
    public static BridgeCycleCheckResult DetectBridgeCycles(IReadOnlyList<BridgeNodeDefinition> bridges)
    {
        if (bridges.Count == 0)
            return new BridgeCycleCheckResult(false, []);

        var adj = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var a in bridges)
        {
            var edges = new List<string>();
            if (a.EmittedMarkers.Count > 0)
            {
                var emitted = new HashSet<string>(a.EmittedMarkers, StringComparer.Ordinal);
                foreach (var b in bridges)
                {
                    if (b.RequiredLeftMarkers.Any(emitted.Contains) || b.RequiredRightMarkers.Any(emitted.Contains))
                        edges.Add(b.BridgeId);
                }
            }
            adj[a.BridgeId] = edges;
        }

        // DFS 3-cores: 0 = unvisited, 1 = visiting, 2 = visited
        var color = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new List<string>();
        var cycles = new List<IReadOnlyList<string>>();

        void Dfs(string u)
        {
            color[u] = 1;
            stack.Add(u);
            foreach (var v in adj[u])
            {
                var c = color.GetValueOrDefault(v, 0);
                if (c == 1)
                {
                    var idx = stack.IndexOf(v);
                    if (idx >= 0)
                    {
                        var cycle = stack.Skip(idx).Append(v).ToList();
                        cycles.Add(cycle);
                    }
                }
                else if (c == 0)
                {
                    Dfs(v);
                }
            }
            stack.RemoveAt(stack.Count - 1);
            color[u] = 2;
        }

        foreach (var b in bridges)
        {
            if (color.GetValueOrDefault(b.BridgeId, 0) == 0)
                Dfs(b.BridgeId);
        }

        return new BridgeCycleCheckResult(cycles.Count > 0, cycles);
    }

    /// <summary>
    /// Tenta alocar um nó base ou uma ponte visível respeitando nível, conectividade a partir do centro e limite de 150 pontos.
    /// </summary>
    public static bool TryAllocateNodeOrBridge(
        AssembledCharacterTree tree,
        string targetId,
        int characterLevel,
        ISet<string> allocatedIds,
        CharacterTreeRulesDefinition rules,
        out int pointsSpent,
        out string? failureReason,
        int? highestLevelReached = null)
    {
        pointsSpent = 0;
        failureReason = null;

        if (!tree.IsValid)
        {
            failureReason = "Árvore do personagem inválida.";
            return false;
        }

        if (allocatedIds.Contains(targetId))
        {
            failureReason = "Nó ou ponte já alocado.";
            return false;
        }

        var earnedLevel = Math.Max(characterLevel, highestLevelReached ?? characterLevel);
        var maxPoints = ComputeMaxSkillPointsForLevel(earnedLevel, rules);
        var currentSpent = ComputeSpentPoints(tree, allocatedIds);

        if (tree.NodesById.TryGetValue(targetId, out var node))
        {
            if (characterLevel < node.RequiredLevel)
            {
                failureReason = $"Requer nível {node.RequiredLevel}.";
                return false;
            }
            if (node.ParentNodeIds.Count > 0 && !node.ParentNodeIds.Any(allocatedIds.Contains))
            {
                failureReason = "Exige ao menos um nó pai conectado alocado.";
                return false;
            }
            if (currentSpent + node.PointCost > maxPoints)
            {
                failureReason = $"Orçamento de pontos excedido ({currentSpent + node.PointCost}/{maxPoints}).";
                return false;
            }

            allocatedIds.Add(targetId);
            pointsSpent = node.PointCost;
            return true;
        }

        if (tree.VisibleBridgesById.TryGetValue(targetId, out var bridgeInst))
        {
            var br = bridgeInst.Bridge;
            if (characterLevel < br.RequiredLevel)
            {
                failureReason = $"Ponte requer nível {br.RequiredLevel}.";
                return false;
            }
            if (!allocatedIds.Contains(br.AnchorNodeId))
            {
                failureReason = $"Ponte exige nó âncora '{br.AnchorNodeId}' alocado.";
                return false;
            }
            if (currentSpent + br.PointCost > maxPoints)
            {
                failureReason = $"Orçamento de pontos excedido ({currentSpent + br.PointCost}/{maxPoints}).";
                return false;
            }

            allocatedIds.Add(targetId);
            pointsSpent = br.PointCost;
            return true;
        }

        failureReason = "Nó ou ponte inexistente ou indisponível nesta árvore.";
        return false;
    }

    public static int ComputeSpentPoints(AssembledCharacterTree tree, IEnumerable<string> allocatedIds)
    {
        var spent = 0;
        foreach (var id in allocatedIds)
        {
            if (tree.NodesById.TryGetValue(id, out var node))
                spent += node.PointCost;
            else if (tree.VisibleBridgesById.TryGetValue(id, out var br))
                spent += br.Bridge.PointCost;
        }
        return spent;
    }

    /// <summary>
    /// Executa redistribuição (Respec) cobrando o custo em ouro definido em dados.
    /// </summary>
    public static bool TryPaidRespec(
        ISet<string> allocatedIds,
        ref int currentGold,
        ref int respecCount,
        CharacterTreeRulesDefinition rules,
        out int goldPaid,
        out string? failureReason)
    {
        goldPaid = 0;
        failureReason = null;

        if (allocatedIds.Count == 0)
        {
            failureReason = "Nenhum nó alocado para redistribuir.";
            return false;
        }

        var cost = ComputeRespecGoldCost(allocatedIds.Count, respecCount, rules);
        if (currentGold < cost)
        {
            failureReason = $"Ouro insuficiente para redistribuir ({currentGold}/{cost}).";
            return false;
        }

        currentGold -= cost;
        respecCount++;
        allocatedIds.Clear();
        goldPaid = cost;
        return true;
    }

    /// <summary>
    /// Agrega atributos da Vocação (26 classes) + nós e pontes alocados na Árvore Completa.
    /// </summary>
    public static AggregatedSixPathBuildStats AggregateCharacterStats(
        AssembledCharacterTree tree,
        int characterLevel,
        IReadOnlyCollection<string> allocatedIds,
        ImmutableWorldContent content)
    {
        var vocation = content.Vocations[tree.VocationId];
        var clampedLv = Math.Clamp(characterLevel, 1, MaxPlayerLevel);
        var maxHp = vocation.BaseMaxHp + (clampedLv - 1) * vocation.HpPerLevel;
        var maxEnergy = vocation.BaseMaxEnergy + (clampedLv - 1) * vocation.EnergyPerLevel;
        var atk = vocation.BaseAttackPower + (clampedLv - 1) * 2;
        var def = vocation.BaseDefense + (clampedLv - 1);
        var dmgMult = 0.0;
        var cdrMs = 0;
        var spent = 0;
        var skills = new List<string>();
        var bridges = new List<string>();
        var markers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var id in allocatedIds)
        {
            if (tree.NodesById.TryGetValue(id, out var node))
            {
                spent += node.PointCost;
                maxHp += node.BonusMaxHp;
                maxEnergy += node.BonusMaxResource;
                atk += node.BonusAttackPower;
                def += node.BonusDefense;
                dmgMult += node.DamageMultiplierBonus;
                cdrMs += node.CooldownReductionMs;
                if (!string.IsNullOrWhiteSpace(node.GrantedSkillId))
                    skills.Add(node.GrantedSkillId);
                if (node.ProducedMarkers is not null)
                {
                    foreach (var pm in node.ProducedMarkers)
                        markers.Add(pm);
                }
            }
            else if (tree.VisibleBridgesById.TryGetValue(id, out var brInst))
            {
                spent += brInst.Bridge.PointCost;
                dmgMult += Math.Max(0, brInst.Bridge.ComboBonusMultiplier - 1.0) * 0.25;
                bridges.Add(brInst.Bridge.BridgeId);
                foreach (var em in brInst.Bridge.EmittedMarkers)
                    markers.Add(em);
            }
        }

        return new AggregatedSixPathBuildStats(
            vocation.Id,
            clampedLv,
            spent,
            ComputeMaxSkillPointsForLevel(clampedLv, content.TreeRules),
            maxHp,
            maxEnergy,
            atk,
            def,
            vocation.EnergyRegenPerSecond,
            vocation.EnergyBehavior,
            vocation.EnergyGainOnHit,
            Math.Round(dmgMult, 4),
            cdrMs,
            skills.Distinct(StringComparer.Ordinal).ToList(),
            bridges,
            markers);
    }

    /// <summary>
    /// Simula N personagens (ex.: 1.000) com escolhas realistas de vocação, 2..6 individualidades,
    /// alocação conectada de até 150 pontos e gera relatório quantitativo de similaridade (Jaccard).
    /// </summary>
    public static CharacterSimilarityReport SimulatePopulationAndMeasureSimilarity(
        int characterCount,
        ImmutableWorldContent content,
        ulong masterSeed = 0x510F1A2026UL)
    {
        var rng = new DeterministicRng(masterSeed);
        var rules = content.TreeRules;
        var vocList = content.Vocations.Values.OrderBy(v => v.Id, StringComparer.Ordinal).ToList();
        var indList = content.Individualities.Values.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();

        var invalidTrees = 0;
        var unreachableChars = 0;
        var cycleChars = 0;

        var usedVocations = new HashSet<string>(StringComparer.Ordinal);
        var usedInds = new HashSet<string>(StringComparer.Ordinal);
        var usedVariants = new HashSet<string>(StringComparer.Ordinal);

        var indSets = new List<HashSet<string>>(characterCount);
        var variantSets = new List<HashSet<string>>(characterCount);
        var allocatedSets = new List<HashSet<string>>(characterCount);

        for (var i = 0; i < characterCount; i++)
        {
            var voc = vocList[rng.NextInt(0, vocList.Count)];
            var indCount = rng.NextInt(rules.MinIndividualities, rules.MaxIndividualities + 1);

            // Sorteia 2..6 individualidades distintas ponderadas por Grau (quanto mais forte, mais rara; Anomaly = 0,1% exato)
            var chosenInds = RollIndividualitiesForCharacter(content, indCount, rng);
            var treeSeed = DeriveDeterministicTreeSeed($"sim_char_{i}", voc.Id, chosenInds, masterSeed);
            var tree = AssembleCharacterTree(voc.Id, chosenInds, treeSeed, content);

            if (!tree.IsValid)
                invalidTrees++;

            var unreachable = FindUnreachableIds(tree.NodesById, tree.VisibleBridgesById, tree.CenterRootNodeIds);
            if (unreachable.Count > 0)
                unreachableChars++;

            var cycles = DetectBridgeCycles(tree.VisibleBridgesById.Values.Select(b => b.Bridge).ToList());
            if (cycles.HasCycle)
                cycleChars++;

            usedVocations.Add(voc.Id);
            foreach (var ind in chosenInds) usedInds.Add(ind);
            foreach (var p in tree.Paths) usedVariants.Add(p.VariantId);

            // Simula alocação conectada realista de até 150 pontos (priorizando 2..4 caminhos favoritos + pontes)
            var allocated = SimulateRealisticBuildAllocation(tree, 100, rules, rng);

            indSets.Add(new HashSet<string>(chosenInds, StringComparer.Ordinal));
            variantSets.Add(new HashSet<string>(tree.Paths.Select(p => p.VariantId), StringComparer.Ordinal));
            allocatedSets.Add(allocated);
        }

        // Comparação par-a-par completa (para 1.000 personagens = 499.500 pares; roda em ~150ms)
        var totalPairs = 0;
        var identicalPairs = 0;
        double sumIndJac = 0;
        double sumVarJac = 0;
        double sumAllocJac = 0;
        var allocJaccards = new List<double>(characterCount * (characterCount - 1) / 2);

        for (var a = 0; a < characterCount; a++)
        {
            for (var b = a + 1; b < characterCount; b++)
            {
                totalPairs++;
                var ij = Jaccard(indSets[a], indSets[b]);
                var vj = Jaccard(variantSets[a], variantSets[b]);
                var aj = Jaccard(allocatedSets[a], allocatedSets[b]);

                sumIndJac += ij;
                sumVarJac += vj;
                sumAllocJac += aj;
                allocJaccards.Add(aj);

                if (aj >= 0.9999 && vj >= 0.9999)
                    identicalPairs++;
            }
        }

        allocJaccards.Sort();
        var p50 = allocJaccards.Count > 0 ? allocJaccards[allocJaccards.Count / 2] : 0;
        var p95 = allocJaccards.Count > 0 ? allocJaccards[(int)(allocJaccards.Count * 0.95)] : 0;
        var max = allocJaccards.Count > 0 ? allocJaccards[^1] : 0;

        return new CharacterSimilarityReport(
            characterCount,
            invalidTrees,
            unreachableChars,
            cycleChars,
            identicalPairs,
            totalPairs,
            Math.Round(sumIndJac / Math.Max(1, totalPairs), 4),
            Math.Round(sumVarJac / Math.Max(1, totalPairs), 4),
            Math.Round(sumAllocJac / Math.Max(1, totalPairs), 4),
            Math.Round(p50, 4),
            Math.Round(p95, 4),
            Math.Round(max, 4),
            usedVocations.Count,
            usedInds.Count,
            usedVariants.Count);
    }

    private static HashSet<string> SimulateRealisticBuildAllocation(
        AssembledCharacterTree tree,
        int level,
        CharacterTreeRulesDefinition rules,
        DeterministicRng rng)
    {
        var allocated = new HashSet<string>(StringComparer.Ordinal);
        if (!tree.IsValid || tree.CenterRootNodeIds.Count == 0)
            return allocated;

        // Mapa de filhos para expansão em fronteira conectada
        var childrenByParent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var node in tree.NodesById.Values)
        {
            foreach (var pid in node.ParentNodeIds)
            {
                if (!childrenByParent.TryGetValue(pid, out var list))
                {
                    list = [];
                    childrenByParent[pid] = list;
                }
                list.Add(node.NodeId);
            }
        }

        var bridgesByAnchor = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (bid, inst) in tree.VisibleBridgesById)
        {
            if (!bridgesByAnchor.TryGetValue(inst.Bridge.AnchorNodeId, out var list))
            {
                list = [];
                bridgesByAnchor[inst.Bridge.AnchorNodeId] = list;
            }
            list.Add(bid);
        }

        // Escolhe 2 a 4 caminhos preferidos para criar builds com foco distinto
        var preferredPathCount = rng.NextInt(2, 5);
        var preferredPaths = new HashSet<int>();
        while (preferredPaths.Count < preferredPathCount)
            preferredPaths.Add(rng.NextInt(0, tree.Paths.Count));

        var frontier = new List<string>(tree.CenterRootNodeIds);
        var maxPoints = ComputeMaxSkillPointsForLevel(level, rules);
        var spent = 0;

        while (spent < maxPoints && frontier.Count > 0)
        {
            // Filtra candidatos acessíveis e dentro do orçamento restante
            var affordable = new List<string>();
            foreach (var cand in frontier)
            {
                if (allocated.Contains(cand))
                    continue;
                if (tree.NodesById.TryGetValue(cand, out var n) && n.RequiredLevel <= level && spent + n.PointCost <= maxPoints)
                    affordable.Add(cand);
                else if (tree.VisibleBridgesById.TryGetValue(cand, out var b) && b.Bridge.RequiredLevel <= level && spent + b.Bridge.PointCost <= maxPoints)
                    affordable.Add(cand);
            }

            if (affordable.Count == 0)
                break;

            // Dá peso maior a caminhos preferidos e a pontes disponíveis
            var preferredCandidates = affordable
                .Where(id =>
                    tree.VisibleBridgesById.ContainsKey(id) ||
                    (tree.NodePathIndexById.TryGetValue(id, out var pi) && preferredPaths.Contains(pi)))
                .ToList();

            var pool = preferredCandidates.Count > 0 && rng.NextDouble01() < 0.80 ? preferredCandidates : affordable;
            var pick = pool[rng.NextInt(0, pool.Count)];

            if (TryAllocateNodeOrBridge(tree, pick, level, allocated, rules, out var cost, out _))
            {
                spent += cost;
                frontier.Remove(pick);

                if (childrenByParent.TryGetValue(pick, out var kids))
                {
                    foreach (var kid in kids)
                    {
                        if (!allocated.Contains(kid) && !frontier.Contains(kid))
                            frontier.Add(kid);
                    }
                }
                if (bridgesByAnchor.TryGetValue(pick, out var brs))
                {
                    foreach (var br in brs)
                    {
                        if (!allocated.Contains(br) && !frontier.Contains(br))
                            frontier.Add(br);
                    }
                }
            }
            else
            {
                frontier.Remove(pick);
            }
        }

        return allocated;
    }

    public static double? ResolveFixedRollChance(IndividualityDefinition ind, ImmutableWorldContent content)
    {
        if (ind.FixedRollChance is > 0.0)
            return Math.Clamp(ind.FixedRollChance.Value, 0.0, 1.0);
        if (content.IndividualityGradeRarities.TryGetValue(ind.Grade, out var rule) && rule.FixedChancePerCharacter is > 0.0)
            return Math.Clamp(rule.FixedChancePerCharacter.Value, 0.0, 1.0);
        return null;
    }

    public static double ResolveEffectiveRollWeight(IndividualityDefinition ind, ImmutableWorldContent content)
    {
        if (content.IndividualityGradeRarities.TryGetValue(ind.Grade, out var rule) && rule.DefaultRollWeight > 0.0)
            return rule.DefaultRollWeight;
        return Math.Max(0.0001, ind.RollWeight);
    }

    /// <summary>
    /// Sorteia N individualidades distintas para um personagem respeitando estritamente a classificação de Grau:
    /// - Individualidades com chance fixa (ex.: Arconte da Origem / Anomaly = 0,1% exato por personagem) fazem teste independente;
    /// - Os demais slots são preenchidos sem reposição por sorteio ponderado pelo Grau (Grade4 > Grade3 > Grade2 > Grade1 > SemiSpecial > SpecialGrade).
    /// </summary>
    public static List<string> RollIndividualitiesForCharacter(
        ImmutableWorldContent content,
        int count,
        DeterministicRng rng)
    {
        var ordered = content.Individualities.Values
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();

        var result = new List<string>(count);
        var weightedPool = new List<(IndividualityDefinition Ind, double Weight)>(ordered.Count);

        foreach (var ind in ordered)
        {
            var fixedChance = ResolveFixedRollChance(ind, content);
            if (fixedChance.HasValue)
            {
                if (result.Count < count && rng.NextDouble01() < fixedChance.Value)
                    result.Add(ind.Id);
            }
            else
            {
                weightedPool.Add((ind, ResolveEffectiveRollWeight(ind, content)));
            }
        }

        while (result.Count < count && weightedPool.Count > 0)
        {
            var totalWeight = 0.0;
            for (var j = 0; j < weightedPool.Count; j++)
                totalWeight += weightedPool[j].Weight;

            var roll = rng.NextDouble01() * totalWeight;
            var acc = 0.0;
            var pickedIdx = weightedPool.Count - 1;
            for (var j = 0; j < weightedPool.Count; j++)
            {
                acc += weightedPool[j].Weight;
                if (roll <= acc)
                {
                    pickedIdx = j;
                    break;
                }
            }
            result.Add(weightedPool[pickedIdx].Ind.Id);
            weightedPool.RemoveAt(pickedIdx);
        }

        return result;
    }

    private static List<string> PickWeightedDistinct(
        IReadOnlyList<IndividualityDefinition> all,
        int count,
        DeterministicRng rng)
    {
        var pool = new List<IndividualityDefinition>(all);
        var result = new List<string>(count);
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var totalWeight = pool.Sum(p => p.RollWeight);
            var roll = rng.NextDouble01() * totalWeight;
            var acc = 0.0;
            var pickedIdx = pool.Count - 1;
            for (var j = 0; j < pool.Count; j++)
            {
                acc += pool[j].RollWeight;
                if (roll <= acc)
                {
                    pickedIdx = j;
                    break;
                }
            }
            result.Add(pool[pickedIdx].Id);
            pool.RemoveAt(pickedIdx);
        }
        return result;
    }

    private static double Jaccard(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 && b.Count == 0)
            return 1.0;

        var intersection = 0;
        var smaller = a.Count <= b.Count ? a : b;
        var larger = a.Count <= b.Count ? b : a;
        foreach (var item in smaller)
        {
            if (larger.Contains(item))
                intersection++;
        }

        var union = a.Count + b.Count - intersection;
        return union == 0 ? 0.0 : (double)intersection / union;
    }
}
