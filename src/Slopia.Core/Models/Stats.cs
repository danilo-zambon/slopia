using Slopia.Core.Effects;

namespace Slopia.Core.Models;

/// <summary>
/// Os 6 atributos primários inspirados em Final Fantasy VII original.
/// </summary>
public sealed record PrimaryStats(
    int Str,
    int Vit,
    int Mag,
    int Spr,
    int Dex,
    int Lck)
{
    public static PrimaryStats Zero => new(0, 0, 0, 0, 0, 0);

    public static PrimaryStats CreateDefaultLevel1() => new(Str: 8, Vit: 8, Mag: 7, Spr: 7, Dex: 8, Lck: 7);

    /// <summary>
    /// Piso base de 5 em cada stat + 15 pontos distribuídos aleatoriamente.
    /// </summary>
    public static PrimaryStats RollRandomStarter(Random rng)
    {
        var values = new[] { 5, 5, 5, 5, 5, 5 };
        for (var i = 0; i < 15; i++)
        {
            values[rng.Next(values.Length)]++;
        }

        return new PrimaryStats(values[0], values[1], values[2], values[3], values[4], values[5]);
    }

    public int Get(StatKind stat) => stat switch
    {
        StatKind.Str => Str,
        StatKind.Vit => Vit,
        StatKind.Mag => Mag,
        StatKind.Spr => Spr,
        StatKind.Dex => Dex,
        StatKind.Lck => Lck,
        _ => Str
    };

    public PrimaryStats WithIncrement(StatKind stat, int delta = 1) => stat switch
    {
        StatKind.Str => this with { Str = Str + delta },
        StatKind.Vit => this with { Vit = Vit + delta },
        StatKind.Mag => this with { Mag = Mag + delta },
        StatKind.Spr => this with { Spr = Spr + delta },
        StatKind.Dex => this with { Dex = Dex + delta },
        StatKind.Lck => this with { Lck = Lck + delta },
        _ => this
    };

    public PrimaryStats Add(PrimaryStats other) => new(
        Str + other.Str,
        Vit + other.Vit,
        Mag + other.Mag,
        Spr + other.Spr,
        Dex + other.Dex,
        Lck + other.Lck);
}

/// <summary>
/// Atributos derivados calculados de forma determinística pelo servidor.
/// </summary>
public sealed record DerivedStats(
    int MaxHp,
    int MaxMp,
    int Atk,
    int Def,
    int Matk,
    int Mdef,
    double CritChance,
    double EvadeChance,
    double AtbRatePerTick);

public static class StatsCalculator
{
    public const int BaseTickRateHz = 20;
    public const int AtbMax = 1000;
    public const double BaseAtbPerTick = 12.0;

    public static DerivedStats CalculateDerived(
        int level,
        PrimaryStats baseStats,
        EquipmentLoadout? equipment = null)
    {
        if (equipment is not null)
        {
            var bonus = equipment.AggregateBonuses();
            var totalStats = baseStats.Add(bonus.Stats);
            return CalculateDerived(
                level,
                totalStats,
                weaponAtk: Math.Max(4, bonus.Atk),
                armorDef: Math.Max(2, bonus.Def),
                weaponMatk: Math.Max(4, bonus.Matk),
                armorMdef: Math.Max(2, bonus.Mdef),
                bonusHp: bonus.Hp,
                bonusMp: bonus.Mp);
        }

        return CalculateDerived(level, baseStats, 6, 3, 4, 3, 0, 0);
    }

    public static DerivedStats CalculateDerived(
        int level,
        PrimaryStats stats,
        int weaponAtk,
        int armorDef,
        int weaponMatk = 4,
        int armorMdef = 3,
        int bonusHp = 0,
        int bonusMp = 0)
    {
        var clampedLevel = Math.Clamp(level, 1, 100);
        var maxHp = 60 + (clampedLevel * 12) + (stats.Vit * 8) + bonusHp;
        var maxMp = 20 + (clampedLevel * 4) + (stats.Mag * 4) + (stats.Spr * 2) + bonusMp;
        var atk = stats.Str + weaponAtk;
        var def = stats.Vit + armorDef;
        var matk = stats.Mag + weaponMatk;
        var mdef = stats.Spr + armorMdef;
        var critChance = Math.Clamp(0.03 + (stats.Lck * 0.0025), 0.03, 0.65);
        var evadeChance = Math.Clamp(0.02 + (stats.Dex * 0.0020) + (stats.Lck * 0.0008), 0.02, 0.55);
        var atbRate = BaseAtbPerTick * (1.0 + (stats.Dex * 0.015));

        return new DerivedStats(maxHp, maxMp, atk, def, matk, mdef, critChance, evadeChance, atbRate);
    }

    public static int XpRequiredForNextLevel(int currentLevel)
    {
        var lvl = Math.Clamp(currentLevel, 1, 100);
        return 50 + (lvl * lvl * 15);
    }
}
