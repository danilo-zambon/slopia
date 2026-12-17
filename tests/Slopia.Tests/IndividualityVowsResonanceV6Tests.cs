using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class IndividualityVowsResonanceV6Tests
{
    private static CombatantState CreateCombatant(
        string id,
        string name,
        CombatantSide side,
        bool isPlayer = true,
        int hp = 400,
        int mp = 120,
        int level = 30)
    {
        var stats = new PrimaryStats(28, 24, 28, 22, 24, 18);
        var derived = StatsCalculator.CalculateDerived(level, stats);
        return new CombatantState
        {
            Id = id,
            Name = name,
            IsPlayer = isPlayer,
            Side = side,
            Level = level,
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
    public void TwoCharactersWithIdenticalClasses_GenerateDistinctIndividualities()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.GetRequired("guerreiro");
        var spec = catalog.GetRequired("feiticeiro");

        var innateA = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "player_alpha_001");
        var innateB = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "player_beta_999");

        Assert.NotEqual(innateA.Id, innateB.Id);
        Assert.NotEqual(innateA.Name, innateB.Name);
        Assert.NotEqual(innateA.CoreSkill.Id, innateB.CoreSkill.Id);
        Assert.NotEmpty(innateA.PayoffEffects);
        Assert.NotEmpty(innateB.PayoffEffects);
        Assert.NotEmpty(innateA.PhenomenonTags);
        Assert.NotEmpty(innateB.PhenomenonTags);
    }

    [Fact]
    public void EffectDslV6_HasAll58Ops_AndExecutesCombosConditionsAndDelays()
    {
        Assert.Equal(58, Enum.GetValues<EffectOp>().Length);

        var battle = new BattleState { BattleId = "b_dsl_v6" };
        var hero = CreateCombatant("p1", "Herói", CombatantSide.Allies);
        var foe = CreateCombatant("m1", "Golem", CombatantSide.Enemies, isPlayer: false, hp: 900);

        hero.Skills.Add(new SkillDefinition
        {
            Id = "setup_skill",
            Name = "Abertura de Fenda",
            Description = "Aplica tag de combo e marca.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 6,
            Effects =
            [
                new EffectOperation { Op = EffectOp.ComboTagApply, ComboTag = "fenda_aberta", DurationTurns = 3 },
                new EffectOperation { Op = EffectOp.ClassModeShift, ClassModeId = "forma_carmesim", DurationTurns = 3 }
            ]
        });
        hero.Skills.Add(new SkillDefinition
        {
            Id = "finisher_skill",
            Name = "Corte de Ruptura",
            Description = "Consome fenda e dispara multi-golpe condicional.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 10,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.ComboTagConsume,
                    ComboTag = "fenda_aberta",
                    ScalingStat = StatKind.Str,
                    Multiplier = 1.4,
                    Amount = 8,
                    Delta = 150
                },
                new EffectOperation
                {
                    Op = EffectOp.ConditionalBranch,
                    Condition = SkillConditionKind.SelfInClassMode,
                    ClassModeId = "forma_carmesim",
                    TriggeredEffects =
                    [
                        new EffectOperation { Op = EffectOp.MultiHit, HitCount = 3, ScalingStat = StatKind.Str, Multiplier = 0.55, Mutator = SkillMutatorKind.ArmorShredOnMultiHit }
                    ]
                },
                new EffectOperation
                {
                    Op = EffectOp.DelayTrigger,
                    DelayTurns = 1,
                    TriggeredEffects =
                    [
                        new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.30 }
                    ]
                }
            ]
        });

        battle.Combatants.Add(hero);
        battle.Combatants.Add(foe);
        var rng = new Random(42);

        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "m1", "setup_skill");
        BtaEngine.AdvanceTick(battle, rng);

        Assert.True(foe.ActiveComboTags.ContainsKey("fenda_aberta"));
        Assert.Equal("forma_carmesim", hero.ActiveClassModeId);

        hero.Atb = 1000;
        var hpBeforeFinisher = foe.Hp;
        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "m1", "finisher_skill");
        BtaEngine.AdvanceTick(battle, rng);

        Assert.False(foe.ActiveComboTags.ContainsKey("fenda_aberta"));
        Assert.True(foe.Hp < hpBeforeFinisher);
        Assert.True(foe.ArmorBrokenTurns > 0);
        Assert.Single(foe.PendingDelayedTriggers);

        // Próximo turno do inimigo detona o DelayTrigger!
        var hpBeforeDelay = foe.Hp;
        foe.Atb = 1000;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Empty(foe.PendingDelayedTriggers);
        Assert.True(foe.Hp < hpBeforeDelay);
    }

    [Fact]
    public void CooperativeResonanceMatrix_IsO1AndTriggersDoubleTechBetweenPlayers()
    {
        // Todas as 12×12 combinações existem sem nulos
        foreach (var a in Enum.GetValues<PhenomenonTag>())
        {
            foreach (var b in Enum.GetValues<PhenomenonTag>())
            {
                var reaction = CooperativeResonanceEngine.Lookup(a, b);
                Assert.False(string.IsNullOrWhiteSpace(reaction.Name));
                Assert.True(reaction.BonusDamageMultiplier > 1.0);
            }
        }

        var special = CooperativeResonanceEngine.Lookup(PhenomenonTag.Gravidade, PhenomenonTag.Corte);
        Assert.Equal("Fenda Dimensional", special.Name);

        var battle = new BattleState { BattleId = "b_coop" };
        var p1 = CreateCombatant("p1", "Kael", CombatantSide.Allies);
        var p2 = CreateCombatant("p2", "Lyra", CombatantSide.Allies);
        var boss = CreateCombatant("boss", "Titã", CombatantSide.Enemies, isPlayer: false, hp: 1500);

        p1.Skills.Add(new SkillDefinition
        {
            Id = "seed_grav",
            Name = "Poço Gravitacional",
            Description = "Planta Gravidade.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = PhenomenonTag.Gravidade, DurationTurns = 3 }]
        });
        p2.Skills.Add(new SkillDefinition
        {
            Id = "seed_cut",
            Name = "Fio da Ruptura",
            Description = "Planta Corte e dispara Ressonância.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.PhenomenonSeed, Phenomenon = PhenomenonTag.Corte, DurationTurns = 3 }]
        });

        battle.Combatants.Add(p1);
        battle.Combatants.Add(p2);
        battle.Combatants.Add(boss);
        var rng = new Random(7);

        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "boss", "seed_grav");
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(boss.PhenomenonMarks.ContainsKey(PhenomenonTag.Gravidade));

        var hpBeforeResonance = boss.Hp;
        p2.Atb = 1000;
        BtaEngine.QueueAction(battle, "p2", BattleActionType.UseSkill, "boss", "seed_cut");
        var logs = BtaEngine.AdvanceTick(battle, rng);

        Assert.Contains(logs, l => l.Contains("RESSONÂNCIA COOPERATIVA") && l.Contains("Fenda Dimensional"));
        Assert.True(boss.Hp < hpBeforeResonance);
        Assert.True(boss.ArmorBrokenTurns > 0);
        Assert.Contains(battle.RecentVisualEvents, ev => ev.Kind == "coop_resonance");
    }

    [Fact]
    public void BuildBindingVows_EnforceDeckCap_NoSelfHeal_ShieldConversion_AndMpDiscount()
    {
        Assert.Equal(5, BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills([BuildBindingVowId.DeckFiveOverclock]));
        Assert.Equal(10, BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills([]));

        var catalog = ClassCatalog.LoadDefault();
        var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(
            catalog.GetRequired("monge"), catalog.GetRequired("assassino"), "vow_test_salt");

        var battle = new BattleState { BattleId = "b_vows" };
        var hero = CreateCombatant("p1", "Votante", CombatantSide.Allies, hp: 300, mp: 100);
        hero.Hp = 150;
        hero.Innate = innate;
        hero.BuildVows.Add(BuildBindingVowId.NoDirectSelfHealPower);
        hero.BuildVows.Add(BuildBindingVowId.TurnOneRevealMastery);

        hero.Skills.Add(new SkillDefinition
        {
            Id = "self_heal",
            Name = "Cura Própria",
            Description = "Tenta curar a si mesmo.",
            Kind = SkillKind.Active,
            Target = SkillTarget.Self,
            MpCost = 20,
            Effects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 1.5 }]
        });
        hero.Skills.Add(new SkillDefinition
        {
            Id = "strike",
            Name = "Golpe Sólido",
            Description = "Causa dano e gera escudo via Voto.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 20,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.5 }]
        });

        var foe = CreateCombatant("m1", "Ogro", CombatantSide.Enemies, isPlayer: false, hp: 600);
        foe.Atb = 0;
        battle.Combatants.Add(hero);
        battle.Combatants.Add(foe);
        var rng = new Random(13);

        // Autocura proibida pelo Voto + MP com 30% de desconto (20 -> 14)
        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "p1", "self_heal");
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(150, hero.Hp);
        Assert.Equal(86, hero.Mp); // 100 - 14

        // Dano converte 18% em escudo
        hero.Atb = 1000;
        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "m1", "strike");
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.ShieldHp > 0);
        Assert.Equal(innate.MaxStacks + 2, BtaEngine.GetEffectiveInnateMaxStacks(hero));
    }

    [Fact]
    public void AwakeningMilestones_30_60_90_ActivateDerivedFormAndPersonalDomain()
    {
        var catalog = ClassCatalog.LoadDefault();
        var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(
            catalog.GetRequired("feiticeiro"), catalog.GetRequired("cronomante"), "awaken_90_salt");
        innate.AwakeningStage = 90;
        innate.DerivedTechnique = CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, 30, "rota_0+rota_4", StatKind.Mag);
        innate.AwakenedForm = CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, 60, "rota_0+rota_4", StatKind.Mag);
        innate.PersonalDomain = CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, 90, "rota_0+rota_4", StatKind.Mag);

        var battle = new BattleState { BattleId = "b_awaken" };
        var hero = CreateCombatant("p1", "Desperto", CombatantSide.Allies, level: 90);
        hero.Innate = innate;
        hero.InnateStacks = innate.OverloadThreshold - 1;
        hero.Skills.Add(innate.CoreSkill);

        var foe = CreateCombatant("m1", "Dragão", CombatantSide.Enemies, isPlayer: false, hp: 1200, level: 90);
        battle.Combatants.Add(hero);
        battle.Combatants.Add(foe);

        BtaEngine.QueueAction(battle, "p1", BattleActionType.UseSkill, "m1", innate.CoreSkill.Id);
        BtaEngine.AdvanceTick(battle, new Random(99));

        Assert.True(hero.InnateAwakenedFormActive);
        Assert.NotNull(innate.AwakenedForm!.AwakenedFormVisual);
        Assert.NotNull(battle.ActiveDomain);
        Assert.Equal(innate.PersonalDomain!.Name, battle.ActiveDomain!.Name);
    }

    [Fact]
    public void PvpFog_HidesOpponentIndividualityUntilActionsRevealProgressively()
    {
        var catalog = ClassCatalog.LoadDefault();
        var innateP1 = CharacterInnateSynthesizer.SynthesizeDeterministic(catalog.GetRequired("ladino"), catalog.GetRequired("ninja"), "pvp_a");
        var innateP2 = CharacterInnateSynthesizer.SynthesizeDeterministic(catalog.GetRequired("paladino"), catalog.GetRequired("guardiao"), "pvp_b");

        var battle = new BattleState { BattleId = "b_pvp", IsPvp = true, PvpMode = PvpMode.ConsensualDuel };
        var p1 = CreateCombatant("p1", "RivalA", CombatantSide.Allies);
        var p2 = CreateCombatant("p2", "RivalB", CombatantSide.Enemies);
        p1.Innate = innateP1;
        p2.Innate = innateP2;
        p2.Skills.Add(innateP2.CoreSkill);

        battle.Combatants.Add(p1);
        battle.Combatants.Add(p2);

        // Antes de p2 agir, p1 vê a Individualidade de p2 como "???"
        var snapBefore = battle.ToSnapshot(viewerId: "p1");
        var p2DtoBefore = snapBefore.Combatants.First(c => c.Id == "p2");
        Assert.NotNull(p2DtoBefore.InnateHud);
        Assert.True(p2DtoBefore.InnateHud!.IsHiddenInPvp);
        Assert.Equal("???", p2DtoBefore.InnateHud.Name);
        Assert.Equal("???", p2DtoBefore.InnateHud.ResourceName);

        // Quando p2 usa a Skill Central da Individualidade, nome/recurso/fenômeno são revelados!
        BtaEngine.QueueAction(battle, "p2", BattleActionType.UseSkill, "p1", innateP2.CoreSkill.Id);
        BtaEngine.AdvanceTick(battle, new Random(5));

        var snapAfter = battle.ToSnapshot(viewerId: "p1");
        var p2DtoAfter = snapAfter.Combatants.First(c => c.Id == "p2");
        Assert.False(p2DtoAfter.InnateHud!.IsHiddenInPvp);
        Assert.Equal(innateP2.Name, p2DtoAfter.InnateHud.Name);
        Assert.Equal(innateP2.ResourceName, p2DtoAfter.InnateHud.ResourceName);
    }
}
