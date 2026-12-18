using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class DayNightWeatherAndAudioTests
{
    [Fact]
    public void WorldClockAndWeather_CoversAllFourTimePhases_AndRespectsBiomeAndSubsoil()
    {
        var phasesSeen = new HashSet<WorldTimePhase>();
        for (long t = 0; t < WorldClockAndWeather.TicksPerInGameDay; t += 300)
        {
            var st = WorldClockAndWeather.Compute(t, BiomeType.Plains, 0, mapSeed: 2026);
            phasesSeen.Add(st.TimePhase);
            Assert.InRange(st.Hour24, 0, 23);
            Assert.InRange(st.DaylightFactor, 0.20, 1.0);
        }

        Assert.Contains(WorldTimePhase.Dawn, phasesSeen);
        Assert.Contains(WorldTimePhase.Day, phasesSeen);
        Assert.Contains(WorldTimePhase.Dusk, phasesSeen);
        Assert.Contains(WorldTimePhase.Night, phasesSeen);

        // Subsolo Z < 0 deve permanecer sempre Limpo (sem chuva/neve subterrânea)
        for (long t = 0; t < 50_000; t += 2_400)
        {
            var under = WorldClockAndWeather.Compute(t, BiomeType.Tundra, -1, mapSeed: 2026);
            Assert.Equal(WorldWeatherKind.Clear, under.Weather);
        }

        // Biomas extremos devem gerar clima característico (Blizzard na Tundra, Ashfall no Vulcão)
        var tundraWeathers = Enumerable.Range(0, 30)
            .Select(i => WorldClockAndWeather.Compute(i * WorldClockAndWeather.WeatherPeriodTicks, BiomeType.Tundra, 0, 2026).Weather)
            .ToHashSet();
        var volcanoWeathers = Enumerable.Range(0, 30)
            .Select(i => WorldClockAndWeather.Compute(i * WorldClockAndWeather.WeatherPeriodTicks, BiomeType.Volcano, 0, 2026).Weather)
            .ToHashSet();
        Assert.Contains(WorldWeatherKind.Blizzard, tundraWeathers);
        Assert.Contains(WorldWeatherKind.Ashfall, volcanoWeathers);
    }

    [Fact]
    public void WorldSimulation_SyncsClockAndWeather_InWorldSnapshot()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_atmo_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, outbox) = sim.ConnectPlayer("Astronomo1", "mago");
            var snap = outbox.Select(o => o.Message).OfType<WorldSnapshotMessage>().First();
            Assert.Equal(WorldTimePhase.Day, snap.TimePhase); // Inicia às 08:00
            Assert.Equal(8, snap.WorldHour);

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
