using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Combat.ClassMechanics;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class ClassCombatEnginesV6Tests
{
    public static IEnumerable<object[]> All36ClassIds()
    {
        var catalog = ClassCatalog.LoadDefault();
        foreach (var cls in catalog.All)
            yield return [cls.Id];
    }

    private static CombatantState MakeUnit(string id, string name, CombatantSide side, string? classId, bool isPlayer = true, int hp = 500, int mp = 120)
    {
        var stats = new PrimaryStats(26, 22, 26, 22, 24, 18);
        var derived = StatsCalculator.CalculateDerived(30, stats);
        return new CombatantState
        {
            Id = id,
            Name = name,
            ClassId = classId,
            BirthClassId = classId,
            IsPlayer = isPlayer,
            Side = side,
            Level = 30,
            Stats = stats,
            Derived = derived,
            Hp = hp,
            MaxHp = hp,
            Mp = mp,
            MaxMp = mp,
            Atb = 1000
        };
    }

    [Fact]
    public void All36Classes_Have36DistinctDedicatedEngineTypes()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);
        Assert.Equal(36, ClassMechanicRegistry.Count);

        var types = new HashSet<Type>();
        foreach (var cls in catalog.All)
        {
            var eng = ClassMechanicRegistry.GetRequired(cls.Id);
            Assert.Equal(cls.Id, eng.ClassId);
            Assert.False(string.IsNullOrWhiteSpace(eng.ResourceName));
            Assert.True(eng.MaxResource >= 3);
            Assert.True(types.Add(eng.GetType()), $"Classe '{cls.Id}' reutilizou tipo duplicado {eng.GetType().Name}!");
        }
        Assert.Equal(36, types.Count);
    }

    [Theory]
    [MemberData(nameof(All36ClassIds))]
    public void EachOf36ClassEngines_ExecutesUniqueStatefulLoopInBtaEngine(string classId)
    {
        var battle = new BattleState { BattleId = $"b_eng_{classId}" };
        var hero = MakeUnit("p1", $"Heroi_{classId}", CombatantSide.Allies, classId, isPlayer: true, hp: 600, mp: 200);
        hero.Skills.Add(new SkillDefinition
        {
            Id = "sk_a",
            Name = "Técnica Alfa",
            Description = "Habilidade de teste Alfa.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Fire,
            MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.25, Element = ElementType.Fire }]
        });
        hero.Skills.Add(new SkillDefinition
        {
            Id = "sk_b",
            Name = "Técnica Beta",
            Description = "Habilidade de teste Beta.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Lightning,
            MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.25, DamageType = DamageType.Magical, Element = ElementType.Lightning }]
        });

        var boss = MakeUnit("boss", "Dummy", CombatantSide.Enemies, null, isPlayer: false, hp: 2500, mp: 200);
        boss.Atb = 0;
        boss.Skills.Add(new SkillDefinition
        {
            Id = "boss_flare",
            Name = "Sopro Flamejante",
            Description = "Ataque elemental.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Fire,
            MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.1, DamageType = DamageType.Magical, Element = ElementType.Fire }]
        });

        battle.Combatants.Add(hero);
        battle.Combatants.Add(boss);
        var rng = new Random(1337);

        // Executa 5 turnos alternando sk_a e sk_b + 1 ataque recebido do boss para exercitar todos os hooks
        for (var turn = 0; turn < 5; turn++)
        {
            hero.Atb = 1000;
            boss.Atb = turn == 2 ? 1000 : 0;
            BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "boss", turn % 2 == 0 ? "sk_a" : "sk_b");
            BtaEngine.AdvanceTick(battle, rng);
        }

        Assert.True(hero.ClassStates.TryGetValue(classId, out var state));
        var eng = ClassMechanicRegistry.GetRequired(classId);
        var hud = eng.GetHudSummary(hero, state!);

        Assert.Equal(classId, hud.ClassId);
        Assert.Equal(eng.ResourceName, hud.ResourceName);
        Assert.False(string.IsNullOrWhiteSpace(hud.ModeLabel));
        Assert.True(boss.Hp < boss.MaxHp);

        var snap = battle.ToSnapshot("p1");
        var heroDto = snap.Combatants.First(c => c.Id == "p1");
        Assert.NotNull(heroDto.ClassMechanicsHud);
        Assert.Contains(heroDto.ClassMechanicsHud!, h => h.ClassId == classId);
    }

    [Fact]
    public void DeepStateMachines_VerifyKeySignatureBehaviors()
    {
        var rng = new Random(77);

        // 1) Cavaleiro Antimagia estilhaça Domínio inimigo com +55% dano
        var bAnti = new BattleState
        {
            BattleId = "b_anti",
            ActiveDomain = new ActiveArenaDomain { Name = "Domínio Sombrio", OwnerId = "boss", OwnerSide = CombatantSide.Enemies, RemainingTurns = 4 }
        };
        var anti = MakeUnit("p1", "Asta", CombatantSide.Allies, "cavaleiro_antimagia");
        var enemy = MakeUnit("boss", "Mago Chefe", CombatantSide.Enemies, null, isPlayer: false, hp: 1000);
        enemy.Atb = 0;
        bAnti.Combatants.Add(anti);
        bAnti.Combatants.Add(enemy);
        BtaEngine.QueueAction(bAnti, "p1", BattleActionType.Attack, "boss");
        var logsAnti = BtaEngine.AdvanceTick(bAnti, rng);
        Assert.Null(bAnti.ActiveDomain);
        Assert.Contains(logsAnti, l => l.Contains("RUPTURA DE DOMÍNIO"));

        // 2) Ilusionista anula golpe direto estilhaçando Espelho e refletindo dano
        var bIlu = new BattleState { BattleId = "b_ilu" };
        var ilu = MakeUnit("p1", "Miragem", CombatantSide.Allies, "ilusionista", hp: 500);
        ilu.Atb = 0;
        var attacker = MakeUnit("m1", "Orc", CombatantSide.Enemies, null, isPlayer: false, hp: 500);
        bIlu.Combatants.Add(ilu);
        bIlu.Combatants.Add(attacker);
        BtaEngine.AdvanceTick(bIlu, rng);
        Assert.Equal(500, ilu.Hp);
        Assert.True(attacker.Hp < 500);
        Assert.Equal(1, ilu.ClassStates["ilusionista"].Resource);

        // 3) Ladino rouba skill ativa real do inimigo após 2 análises
        var bLad = new BattleState { BattleId = "b_lad" };
        var lad = MakeUnit("p1", "Devorador", CombatantSide.Allies, "ladino");
        var target = MakeUnit("m1", "Lich", CombatantSide.Enemies, null, isPlayer: false, hp: 1000);
        target.Atb = 0;
        target.Skills.Add(new SkillDefinition
        {
            Id = "lich_bolt",
            Name = "Raio Necrótico",
            Description = "Raio sombrio.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 12,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.3 }]
        });
        bLad.Combatants.Add(lad);
        bLad.Combatants.Add(target);
        for (var i = 0; i < 3; i++)
        {
            lad.Atb = 1000;
            target.Atb = 0;
            BtaEngine.QueueAction(bLad, "p1", BattleActionType.Attack, "m1");
            BtaEngine.AdvanceTick(bLad, rng);
        }
        Assert.Contains(lad.Skills, s => s.Id == "pred_lich_bolt");

        // 4) Duelista de Arcanos compra cartas e ativa Carta Armadilha ao sofrer golpe
        var bDuel = new BattleState { BattleId = "b_duel" };
        var duel = MakeUnit("p1", "Duelista", CombatantSide.Allies, "duelista_arcanos");
        duel.Atb = 0;
        var foeDuel = MakeUnit("m1", "Cavaleiro", CombatantSide.Enemies, null, isPlayer: false, hp: 600);
        bDuel.Combatants.Add(duel);
        bDuel.Combatants.Add(foeDuel);
        var logsDuel = BtaEngine.AdvanceTick(bDuel, rng);
        Assert.Contains(logsDuel, l => l.Contains("CARTA ARMADILHA"));
        Assert.True(foeDuel.Hp < 600);

        // 5) Mestre Espiral perfura Escudo inimigo com a Broca Quebra-Barreiras
        var bEsp = new BattleState { BattleId = "b_esp" };
        var esp = MakeUnit("p1", "Espiral", CombatantSide.Allies, "mestre_almas");
        var shielded = MakeUnit("m1", "Guardião", CombatantSide.Enemies, null, isPlayer: false, hp: 600);
        shielded.ShieldHp = 400;
        shielded.Atb = 0;
        bEsp.Combatants.Add(esp);
        bEsp.Combatants.Add(shielded);
        BtaEngine.QueueAction(bEsp, "p1", BattleActionType.Attack, "m1");
        var logsEsp = BtaEngine.AdvanceTick(bEsp, rng);
        Assert.Equal(0, shielded.ShieldHp);
        Assert.True(shielded.Hp < 600);
        Assert.Contains(logsEsp, l => l.Contains("BROCA QUEBRA-BARREIRAS"));
    }
}
