using Slopia.Core.Combat;
using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class BtaEngineTests
{
    [Fact]
    public void RollRandomStarter_AlwaysDistributes15PointsOverBase5()
    {
        var rng = new Random(42);
        for (var i = 0; i < 50; i++)
        {
            var stats = PrimaryStats.RollRandomStarter(rng);
            var sum = stats.Str + stats.Vit + stats.Mag + stats.Spr + stats.Dex + stats.Lck;

            Assert.Equal(45, sum); // 6 * 5 (base) + 15 (aleatórios)
            Assert.True(stats.Str >= 5 && stats.Vit >= 5 && stats.Mag >= 5);
            Assert.True(stats.Spr >= 5 && stats.Dex >= 5 && stats.Lck >= 5);
        }
    }

    [Fact]
    public void AtbGauge_FillsFasterWithHigherDex()
    {
        var slowStats = new PrimaryStats(8, 8, 5, 5, Dex: 5, Lck: 5);
        var fastStats = new PrimaryStats(8, 8, 5, 5, Dex: 40, Lck: 5);

        var battle = new BattleState { BattleId = "test_speed" };
        var slow = CreateCombatant("p_slow", "Lento", true, CombatantSide.Allies, slowStats);
        var fast = CreateCombatant("p_fast", "Veloz", true, CombatantSide.Allies, fastStats);
        var enemy = CreateCombatant("m_1", "Goblin", false, CombatantSide.Enemies, slowStats);

        battle.Combatants.AddRange([slow, fast, enemy]);

        var rng = new Random(1);
        for (var t = 0; t < 20; t++)
        {
            BtaEngine.AdvanceTick(battle, rng);
        }

        Assert.True(fast.Atb > slow.Atb, $"Esperava BTA rápido ({fast.Atb}) > lento ({slow.Atb})");
    }

    [Fact]
    public void JoinAsAlly_AddsPlayerMidBattleWithInitialAtb()
    {
        var battle = new BattleState { BattleId = "test_join" };
        var stats = new PrimaryStats(10, 10, 5, 5, Dex: 15, Lck: 5);

        battle.Combatants.Add(CreateCombatant("p1", "Danilo", true, CombatantSide.Allies, stats));
        battle.Combatants.Add(CreateCombatant("m1", "Goblin", false, CombatantSide.Enemies, stats));

        var ally = CreateCombatant("p2", "Aliado", true, CombatantSide.Allies, stats);
        var joined = BtaEngine.JoinAsAlly(battle, ally);

        Assert.True(joined);
        Assert.Equal(3, battle.Combatants.Count);
        Assert.InRange(ally.Atb, 100, 300);
        Assert.Contains(battle.RecentLog, l => l.Contains("Aliado entrou na batalha"));
    }

    [Fact]
    public void AntiAfkProtection_AutoDefendsAfterTimeoutAtFullAtb()
    {
        var battle = new BattleState { BattleId = "test_afk" };
        var playerStats = new PrimaryStats(10, 30, 5, 5, Dex: 10, Lck: 5);
        var weakEnemyStats = new PrimaryStats(1, 20, 1, 1, Dex: 1, Lck: 1);

        var player = CreateCombatant("p1", "AfkHero", true, CombatantSide.Allies, playerStats);
        player.Atb = StatsCalculator.AtbMax;
        var enemy = CreateCombatant("m1", "Slime", false, CombatantSide.Enemies, weakEnemyStats);
        enemy.Hp = 999;
        enemy.MaxHp = 999;

        battle.Combatants.AddRange([player, enemy]);

        var rng = new Random(7);
        for (var i = 0; i < BtaEngine.AntiAfkTicks; i++)
        {
            BtaEngine.AdvanceTick(battle, rng);
        }

        Assert.True(player.IsDefending);
        Assert.Equal(0, player.AfkTicksAtFullAtb);
    }

    private static CombatantState CreateCombatant(string id, string name, bool isPlayer, CombatantSide side, PrimaryStats stats)
    {
        var derived = StatsCalculator.CalculateDerived(1, stats);
        return new CombatantState
        {
            Id = id,
            Name = name,
            IsPlayer = isPlayer,
            Side = side,
            Level = 1,
            Stats = stats,
            Derived = derived,
            Hp = derived.MaxHp,
            MaxHp = derived.MaxHp,
            Mp = derived.MaxMp,
            MaxMp = derived.MaxMp
        };
    }
}
