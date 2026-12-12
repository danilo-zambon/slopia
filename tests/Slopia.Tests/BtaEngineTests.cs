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

    [Fact]
    public void ActionQueue_SupportsUpTo3QueuedActionsAndExecutesSequentially()
    {
        var battle = new BattleState { BattleId = "test_queue3" };
        var pStats = new PrimaryStats(12, 20, 10, 10, Dex: 20, Lck: 5);
        var eStats = new PrimaryStats(1, 30, 1, 1, Dex: 1, Lck: 1);

        var player = CreateCombatant("p1", "ComboHero", true, CombatantSide.Allies, pStats);
        var enemy = CreateCombatant("m1", "Boneco", false, CombatantSide.Enemies, eStats);
        enemy.Hp = 9999;
        enemy.MaxHp = 9999;
        battle.Combatants.AddRange([player, enemy]);

        // Enfileira exatamente 3 ações; a 4ª deve ser rejeitada (limite = 3)
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, enemy.Id));
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Defend, null));
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, enemy.Id));
        Assert.False(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Defend, null));
        Assert.Equal(3, player.ActionQueue.Count);

        var rng = new Random(123);
        var hpBefore = enemy.Hp;

        // 1º turno: executa Attack -> sobram 2 na fila
        player.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(2, player.ActionQueue.Count);
        Assert.Equal(BattleActionType.Defend, player.ActionQueue[0].Action);
        Assert.True(enemy.Hp < hpBefore);

        // 2º turno: executa Defend -> sobra 1 na fila
        player.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Single(player.ActionQueue);
        Assert.True(player.IsDefending);
        Assert.Equal(BattleActionType.Attack, player.ActionQueue[0].Action);

        // 3º turno: executa 2º Attack -> fila esvazia
        var hpBeforeSecondAttack = enemy.Hp;
        player.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Empty(player.ActionQueue);
        Assert.False(player.IsDefending);
        Assert.True(enemy.Hp < hpBeforeSecondAttack);
    }

    [Fact]
    public void ActionQueue_ClearAndUrgentTelegraphInterruptWorkCorrectly()
    {
        var battle = new BattleState { BattleId = "test_queue_int" };
        var pStats = new PrimaryStats(12, 20, 10, 10, Dex: 20, Lck: 5);
        var bStats = new PrimaryStats(10, 30, 10, 10, Dex: 10, Lck: 5);

        var player = CreateCombatant("p1", "Interrupter", true, CombatantSide.Allies, pStats);
        var boss = CreateCombatant("boss1", "Boss", false, CombatantSide.Enemies, bStats);
        boss.Hp = 5000;
        boss.MaxHp = 5000;
        battle.Combatants.AddRange([player, boss]);

        // Enche os 3 slots da fila com ataques normais
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, boss.Id));
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, boss.Id));
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, boss.Id));
        Assert.Equal(3, player.ActionQueue.Count);

        // Quando surge um Telegraph ativo, Interrupt fura para a posição 0 mantendo limite de 3!
        battle.ActiveTelegraph = new ActiveBossTelegraph
        {
            CasterId = boss.Id,
            CasterName = boss.Name,
            SkillName = "CATACLISMO",
            Interruptible = true,
            MaxChargeTicks = 80
        };
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Interrupt, boss.Id));
        Assert.Equal(3, player.ActionQueue.Count);
        Assert.Equal(BattleActionType.Interrupt, player.ActionQueue[0].Action);

        // Limpar fila esvazia todos os slots
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.None, null));
        Assert.Empty(player.ActionQueue);
    }

    [Fact]
    public void VisualEvents_AndAutoBattlePlannerWorkCorrectly()
    {
        var battle = new BattleState { BattleId = "test_auto_fx" };
        var pStats = new PrimaryStats(14, 14, 12, 10, Dex: 20, Lck: 8);
        var bStats = new PrimaryStats(10, 20, 10, 10, Dex: 5, Lck: 5);

        var player = CreateCombatant("p1", "AutoHero", true, CombatantSide.Allies, pStats);
        var boss = CreateCombatant("boss1", "Boss", false, CombatantSide.Enemies, bStats);
        boss.Hp = 2000;
        boss.MaxHp = 2000;
        battle.Combatants.AddRange([player, boss]);

        // 1. Quando Telegraph está ativo, AutoBattlePlanner prioriza Interrupt!
        battle.ActiveTelegraph = new ActiveBossTelegraph
        {
            CasterId = boss.Id,
            CasterName = boss.Name,
            SkillName = "CATACLISMO",
            Interruptible = true,
            MaxChargeTicks = 80
        };
        var intIntent = AutoBattlePlanner.DecideNextAction(battle.ToSnapshot(), player.Id);
        Assert.NotNull(intIntent);
        Assert.Equal(BattleActionType.Interrupt, intIntent.Action);

        // 2. Quando fila já tem ação manual, AutoBattlePlanner retorna null (nunca atropela o jogador!)
        battle.ActiveTelegraph = null;
        Assert.True(BtaEngine.QueueAction(battle, player.Id, BattleActionType.Attack, boss.Id));
        Assert.Null(AutoBattlePlanner.DecideNextAction(battle.ToSnapshot(), player.Id));

        // 3. Executar turno gera BattleVisualEventDto para animações estilo Loop Hero!
        player.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, new Random(10));
        Assert.NotEmpty(battle.RecentVisualEvents);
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
