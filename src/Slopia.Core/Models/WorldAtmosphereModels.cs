using System.Text.Json.Serialization;

namespace Slopia.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldTimePhase : byte
{
    Dawn = 0,  // 05:00 - 07:59
    Day = 1,   // 08:00 - 17:59
    Dusk = 2,  // 18:00 - 20:59
    Night = 3  // 21:00 - 04:59
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldWeatherKind : byte
{
    Clear = 0,
    Rain = 1,
    Storm = 2,
    Blizzard = 3,
    Fog = 4,
    Ashfall = 5
}

public readonly record struct WorldAtmosphereState(
    WorldTimePhase TimePhase,
    int Hour24,
    int Minute60,
    double DaylightFactor,
    WorldWeatherKind Weather);

/// <summary>
/// Relógio mundial determinístico (24h em 14.400 ticks = 12 min reais a 20 Hz, iniciando às 08:00)
/// e motor de clima regional determinístico por bioma e andar Z (subsolos Z &lt; 0 ficam protegidos).
/// </summary>
public static class WorldClockAndWeather
{
    public const long TicksPerInGameDay = 14_400; // 12 min reais a 20 Hz (600 ticks = 1 hora)
    public const long StartingHourOffsetTicks = 8 * 600; // Inicia às 08:00 da manhã
    public const long WeatherPeriodTicks = 2_400; // Muda clima a cada ~2 min reais

    public static WorldAtmosphereState Compute(long tick, BiomeType biome, int z, int mapSeed)
    {
        var dayTick = (Math.Max(0, tick) + StartingHourOffsetTicks) % TicksPerInGameDay;
        var totalMinutes = (int)((dayTick * 1440) / TicksPerInGameDay);
        var hour = (totalMinutes / 60) % 24;
        var minute = totalMinutes % 60;

        var phase = hour switch
        {
            >= 5 and < 8 => WorldTimePhase.Dawn,
            >= 8 and < 18 => WorldTimePhase.Day,
            >= 18 and < 21 => WorldTimePhase.Dusk,
            _ => WorldTimePhase.Night
        };

        var daylight = phase switch
        {
            WorldTimePhase.Day => 1.0,
            WorldTimePhase.Dawn => 0.45 + ((hour - 5 + minute / 60.0) / 3.0) * 0.55,
            WorldTimePhase.Dusk => 1.0 - ((hour - 18 + minute / 60.0) / 3.0) * 0.70,
            _ => 0.25
        };

        var weather = ComputeRegionalWeather(tick, biome, z, mapSeed);
        return new WorldAtmosphereState(phase, hour, minute, Math.Clamp(daylight, 0.20, 1.0), weather);
    }

    public static WorldWeatherKind ComputeRegionalWeather(long tick, BiomeType biome, int z, int mapSeed)
    {
        if (z < 0)
            return WorldWeatherKind.Clear; // Subsolos e masmorras não têm chuva/neve

        var bucket = (Math.Max(0, tick) / WeatherPeriodTicks) + 1;
        var hash = unchecked((uint)(bucket * 2654435761u ^ ((uint)biome * 374761393u) ^ ((uint)mapSeed * 668265263u)));
        var roll = (int)(hash % 100);

        return biome switch
        {
            BiomeType.Tundra or BiomeType.FrozenPeaks => roll < 50 ? WorldWeatherKind.Blizzard : (roll < 70 ? WorldWeatherKind.Fog : WorldWeatherKind.Clear),
            BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss => roll < 55 ? WorldWeatherKind.Ashfall : (roll < 75 ? WorldWeatherKind.Fog : WorldWeatherKind.Clear),
            BiomeType.Swamp or BiomeType.CursedGraveyard or BiomeType.MushroomGrove => roll < 45 ? WorldWeatherKind.Fog : (roll < 75 ? WorldWeatherKind.Rain : WorldWeatherKind.Clear),
            BiomeType.Desert or BiomeType.Savanna => roll < 15 ? WorldWeatherKind.Fog : WorldWeatherKind.Clear,
            BiomeType.PvpFrontier => roll < 30 ? WorldWeatherKind.Storm : (roll < 55 ? WorldWeatherKind.Rain : WorldWeatherKind.Clear),
            BiomeType.Town => roll < 22 ? WorldWeatherKind.Rain : WorldWeatherKind.Clear,
            _ => roll < 18 ? WorldWeatherKind.Storm : (roll < 42 ? WorldWeatherKind.Rain : (roll < 54 ? WorldWeatherKind.Fog : WorldWeatherKind.Clear))
        };
    }

    public static string FormatTimePhasePtBr(WorldTimePhase p) => p switch
    {
        WorldTimePhase.Dawn => "Amanhecer",
        WorldTimePhase.Day => "Dia",
        WorldTimePhase.Dusk => "Entardecer",
        WorldTimePhase.Night => "Noite",
        _ => "Dia"
    };

    public static string FormatWeatherPtBr(WorldWeatherKind w) => w switch
    {
        WorldWeatherKind.Rain => "Chuva",
        WorldWeatherKind.Storm => "Tempestade",
        WorldWeatherKind.Blizzard => "Nevasca",
        WorldWeatherKind.Fog => "Nevoa",
        WorldWeatherKind.Ashfall => "Cinzas",
        _ => "Limpo"
    };
}
