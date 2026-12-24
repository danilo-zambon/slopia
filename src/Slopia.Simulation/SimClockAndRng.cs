namespace Slopia.Simulation;

/// <summary>
/// Relógio fixo determinístico do servidor autoritativo (20 Hz = 50 ms por tick).
/// Nenhuma lógica de simulação usa relógio de parede (DateTime.Now).
/// </summary>
public static class SimClock
{
    public const byte TickRateHz = 20;
    public const int TickDurationMs = 1000 / TickRateHz; // 50 ms
    public const int DiagonalStepMultiplier = 2;
    public const int LegacyTurnBaseDurationMs = 2000; // Regra de conversão: 1 turno antigo = 2.000 ms (ajustável por skill)

    public static ushort MsToTicks(int durationMs)
    {
        if (durationMs <= 0)
            return 0;

        var ticks = (durationMs + TickDurationMs - 1) / TickDurationMs;
        return (ushort)Math.Clamp(ticks, 1, ushort.MaxValue);
    }

    public static int ConvertLegacyTurnsToMs(double legacyTurns, double skillScaleFactor = 1.0, int baseTurnMs = LegacyTurnBaseDurationMs)
    {
        if (legacyTurns <= 0 || skillScaleFactor <= 0 || baseTurnMs <= 0)
            return 0;

        return Math.Max(TickDurationMs, (int)Math.Round(legacyTurns * baseTurnMs * skillScaleFactor));
    }
}

/// <summary>
/// PRNG 100% determinístico cross-platform baseado em SplitMix64 + XorShift128+
/// (garante replays e simulações headless bit-a-bit idênticos em Windows e Linux).
/// </summary>
public sealed class DeterministicRng
{
    private ulong _s0;
    private ulong _s1;

    public DeterministicRng(ulong seed)
    {
        var z = seed;
        _s0 = SplitMix64(ref z);
        _s1 = SplitMix64(ref z);
        if (_s0 == 0 && _s1 == 0)
            _s1 = 0x9E3779B97F4A7C15UL;
    }

    public ulong NextUInt64()
    {
        var s1 = _s0;
        var s0 = _s1;
        var result = unchecked(s0 + s1);
        _s0 = s0;
        s1 ^= s1 << 23;
        _s1 = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5);
        return result;
    }

    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
            return minInclusive;

        var range = (ulong)(maxExclusive - minInclusive);
        return minInclusive + (int)(NextUInt64() % range);
    }

    public double NextDouble01() =>
        (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    private static ulong SplitMix64(ref ulong state)
    {
        var z = unchecked(state += 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }
}
