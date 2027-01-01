using System.Text;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

/// <summary>
/// Campo global contínuo e 100% determinístico para geração infinita por seed (WorldGen v3):
/// - Permite seeds numéricas ou textuais (hash FNV-1a 64-bit estável entre plataformas);
/// - Avalia elevação, temperatura, umidade, biomas e rios em qualquer coordenada global (wx, wy) sem costuras;
/// - Calcula âncoras de estradas compartilhadas nas arestas das Macro-Regiões 256×256 para costura exata pixel-a-pixel;
/// - Calcula a curva infinita de nível por distância radial da Capital (0, 0).
/// </summary>
public static class GlobalWorldNoiseField
{
    public const int DefaultMacroRegionSize = 256;

    /// <summary>
    /// Converte uma seed textual ou numérica em uma ulong determinística (nunca zero).
    /// </summary>
    public static ulong ParseOrHashSeed(string? rawSeed, ulong fallbackSeed = 348078629001UL)
    {
        if (string.IsNullOrWhiteSpace(rawSeed))
            return fallbackSeed == 0 ? 348078629001UL : fallbackSeed;

        var trimmed = rawSeed.Trim();
        if (ulong.TryParse(trimmed, out var parsedUlong))
            return parsedUlong == 0 ? 348078629001UL : parsedUlong;
        if (long.TryParse(trimmed, out var parsedLong))
        {
            var u = unchecked((ulong)parsedLong);
            return u == 0 ? 348078629001UL : u;
        }

        // FNV-1a 64-bit determinístico + finalizador SplitMix64
        const ulong fnvOffset = 14695981039346656037UL;
        const ulong fnvPrime = 1099511628211UL;
        var hash = fnvOffset;
        foreach (var b in Encoding.UTF8.GetBytes(trimmed))
        {
            hash ^= b;
            hash *= fnvPrime;
        }
        hash = SplitMix64(hash);
        return hash == 0 ? 348078629001UL : hash;
    }

    public static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    public static ulong HashCoords(ulong seed, int a, int b, ulong salt = 0)
    {
        var h = seed ^ (salt * 0x9E3779B97F4A7C15UL);
        h ^= unchecked((ulong)(uint)a) * 0xBF58476D1CE4E5B9UL;
        h ^= unchecked((ulong)(uint)b) * 0x94D049BB133111EBUL;
        return SplitMix64(h);
    }

    public static double Hash01(ulong seed, int gx, int gy, ulong salt = 0)
    {
        var h = HashCoords(seed, gx, gy, salt);
        return (h >> 11) * (1.0 / (1UL << 53));
    }

    public static double SampleValueNoise2D(ulong seed, double x, double y, ulong salt = 0)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        // Quintic smoothstep para derivada contínua sem costuras visíveis
        var u = fx * fx * fx * (fx * ((fx * 6.0) - 15.0) + 10.0);
        var v = fy * fy * fy * (fy * ((fy * 6.0) - 15.0) + 10.0);

        var n00 = Hash01(seed, x0, y0, salt);
        var n10 = Hash01(seed, x0 + 1, y0, salt);
        var n01 = Hash01(seed, x0, y0 + 1, salt);
        var n11 = Hash01(seed, x0 + 1, y0 + 1, salt);

        var nx0 = n00 + ((n10 - n00) * u);
        var nx1 = n01 + ((n11 - n01) * u);
        return nx0 + ((nx1 - nx0) * v);
    }

    public static double SampleFbm(ulong seed, double wx, double wy, double baseFreq, int octaves, ulong salt = 0)
    {
        double sum = 0.0;
        double amp = 0.5;
        double norm = 0.0;
        double freq = baseFreq;

        for (var i = 0; i < octaves; i++)
        {
            sum += SampleValueNoise2D(seed, wx * freq, wy * freq, salt + (ulong)(i * 31)) * amp;
            norm += amp;
            amp *= 0.5;
            freq *= 2.02;
        }

        return norm > 0.0 ? sum / norm : 0.5;
    }

    public static double SampleElevation(ulong seed, int wx, int wy) =>
        SampleFbm(seed, wx, wy, 0.0055, 4, salt: 101);

    public static double SampleTemperature(ulong seed, int wx, int wy) =>
        SampleFbm(seed, wx + 1317, wy - 881, 0.0026, 3, salt: 202);

    public static double SampleMoisture(ulong seed, int wx, int wy) =>
        SampleFbm(seed, wx - 2411, wy + 1907, 0.0026, 3, salt: 303);

    /// <summary>
    /// Fator contínuo de rio (meandro suave sem costura entre regiões).
    /// </summary>
    public static bool IsRiverChannel(ulong seed, int wx, int wy)
    {
        // Mantém a Capital central (0,0) e suas zonas de treino/comércio livres de rios rasgando o templo
        if (Math.Abs(wx) <= 78 && Math.Abs(wy) <= 26)
            return false;

        var riverA = SampleFbm(seed, wx + 503, wy - 317, 0.0034, 3, salt: 404);
        var distToCenter = Math.Abs(riverA - 0.5);
        return distToCenter < 0.0175;
    }

    /// <summary>
    /// Resolve o bioma geográfico determinístico em qualquer coordenada global (wx, wy).
    /// </summary>
    public static BiomeKind ResolveBiomeAt(ulong seed, int wx, int wy)
    {
        var distOrigin = Math.Sqrt(((double)wx * wx) + ((double)wy * wy));

        // Região inicial ao redor da Capital (0, 0) é sempre acolhedora (Campos / Bosques)
        if (distOrigin < 86.0)
        {
            var localMoist = SampleMoisture(seed, wx, wy);
            return distOrigin > 44.0 && localMoist > 0.60 ? BiomeKind.Forest : BiomeKind.Fields;
        }

        // Dither orgânico nas bordas entre biomas para evitar fronteiras geométricas retas
        var warpX = (SampleFbm(seed, wx, wy, 0.028, 2, salt: 505) - 0.5) * 18.0;
        var warpY = (SampleFbm(seed, wx + 73, wy - 91, 0.028, 2, salt: 606) - 0.5) * 18.0;
        var sx = (int)Math.Round(wx + warpX);
        var sy = (int)Math.Round(wy + warpY);

        var temp = SampleTemperature(seed, sx, sy);
        var moist = SampleMoisture(seed, sx, sy);
        var elev = SampleElevation(seed, sx, sy);
        var outerFactor = Math.Clamp((distOrigin - 120.0) / 380.0, 0.0, 1.0);

        // Biomas mais hostis desbloqueiam progressivamente a partir do Anel 1+
        if (outerFactor > 0.35 && temp > 0.74 && moist < 0.34 && elev > 0.54)
            return BiomeKind.VolcanicLands;

        if (outerFactor > 0.25 && temp is >= 0.30 and <= 0.64 && moist < 0.30)
            return BiomeKind.DeadLands;

        if (temp < 0.28)
            return elev > 0.58 || outerFactor > 0.15 ? BiomeKind.Snow : BiomeKind.Mountains;

        if (elev > 0.68)
            return BiomeKind.Mountains;

        if (temp > 0.66 && moist < 0.38)
            return BiomeKind.Desert;

        if (temp > 0.62 && moist > 0.64)
            return BiomeKind.Jungle;

        if (moist > 0.70 && elev < 0.48)
            return BiomeKind.Swamp;

        if (moist > 0.56 && elev < 0.36 && temp > 0.42)
            return BiomeKind.CoastAndIslands;

        if (moist > 0.50)
            return BiomeKind.Forest;

        return BiomeKind.Fields;
    }

    public static int FloorDiv(int value, int divisor)
    {
        var q = value / divisor;
        var r = value % divisor;
        return r < 0 ? q - 1 : q;
    }

    public static (int RegionX, int RegionY) WorldToRegionCoord(int wx, int wy, int regionSize = DefaultMacroRegionSize)
    {
        var half = regionSize / 2;
        return (FloorDiv(wx + half, regionSize), FloorDiv(wy + half, regionSize));
    }

    public static WorldRect2D GetRegionBounds(int rx, int ry, int regionSize = DefaultMacroRegionSize)
    {
        var half = regionSize / 2;
        var minX = (rx * regionSize) - half;
        var minY = (ry * regionSize) - half;
        return new WorldRect2D(minX, minY, minX + regionSize - 1, minY + regionSize - 1);
    }

    /// <summary>
    /// Âncora X da estrada que cruza a borda horizontal entre a Região (rx, topRy) [Norte] e (rx, topRy + 1) [Sul].
    /// Como ambos os lados usam exatamente (rx, topRy), a estrada emenda sem costura na borda!
    /// </summary>
    public static int GetSharedHorizontalRoadAnchorX(ulong seed, int rx, int topRy, int regionSize = DefaultMacroRegionSize)
    {
        var bounds = GetRegionBounds(rx, topRy, regionSize);
        var center = bounds.MinX + (regionSize / 2);
        var offset = (int)(HashCoords(seed, rx, topRy, salt: 9001) % 33UL) - 16; // [-16..+16] em torno do eixo central
        return center + offset;
    }

    /// <summary>
    /// Âncora Y da estrada que cruza a borda vertical entre a Região (leftRx, ry) [Oeste] e (leftRx + 1, ry) [Leste].
    /// </summary>
    public static int GetSharedVerticalRoadAnchorY(ulong seed, int leftRx, int ry, int regionSize = DefaultMacroRegionSize)
    {
        var bounds = GetRegionBounds(leftRx, ry, regionSize);
        var center = bounds.MinY + (regionSize / 2);
        var offset = (int)(HashCoords(seed, leftRx, ry, salt: 9002) % 33UL) - 16;
        return center + offset;
    }

    /// <summary>
    /// Curva de progressão infinita por Anel radial (distância a partir da Capital (0, 0)):
    /// Retorna (MinLevel, MaxLevel, LowDungeonLevel, HighDungeonLevel) garantindo 2 dungeons
    /// em níveis distintos em TODA Macro-Região — cobrindo Nv. 6-10 (iniciantes) até Nv. 1000+ sem lacunas!
    /// </summary>
    public static (int MinLevel, int MaxLevel, int LowDungeonLevel, int HighDungeonLevel) ComputeRegionLevelBand(int rx, int ry)
    {
        var ring = Math.Max(Math.Abs(rx), Math.Abs(ry));
        var radial = Math.Sqrt(((double)rx * rx) + ((double)ry * ry));
        if (ring == 0)
            return (2, 25, 7, 22);
        if (ring == 1)
        {
            var bonus = radial > 1.2 ? 12 : 0; // Diagonais do Anel 1 ligeiramente mais fortes
            return (25 + bonus, 65 + bonus, 32 + bonus, 62 + bonus);
        }
        if (ring == 2)
        {
            var bonus = (int)Math.Round((radial - 2.0) * 24.0);
            return (75 + bonus, 145 + bonus, 88 + bonus, 142 + bonus);
        }
        if (ring == 3)
        {
            var bonus = (int)Math.Round((radial - 3.0) * 35.0);
            return (155 + bonus, 255 + bonus, 175 + bonus, 255 + bonus);
        }

        // Progressão infinita para Anéis 4..∞
        var extra = ring - 3;
        var baseMin = 260 + (extra * 130) + (extra * extra * 22);
        var diagBonus = (int)Math.Round(Math.Max(0.0, radial - ring) * (50.0 + (extra * 18.0)));
        var minLv = baseMin + diagBonus;
        var span = 100 + (extra * 25);
        return (minLv, minLv + span, minLv + (int)(span * 0.25), minLv + (int)(span * 0.90));
    }
}
