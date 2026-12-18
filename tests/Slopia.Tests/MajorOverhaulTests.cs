using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class MajorOverhaulTests
{
    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-overhaul-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "overhaul.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore cleanup */ }
        }
    }

    [Fact]
    public void RarityDependsOnEffectComplexity_AndUnlockLevelDependsOnRawCombatPower()
    {
        // 1. Skill de DANO BRUTO puro altíssimo (3.6x) -> Complexidade BAIXA (Comum), mas NÍVEL ALTO de desbloqueio!
        var rawPowerSimpleSkill = new SkillDefinition
        {
            Id = "raw_heavy",
            Name = "Corte Bruto Colossal",
            Description = "Apenas dano bruto altíssimo.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Physical,
            MpCost = 20,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 3.60, DamageType = DamageType.Physical, Element = ElementType.Physical }]
        };
        var rawRarity = SkillComplexityEvaluator.DetermineRarity(rawPowerSimpleSkill);
        var rawPower = SkillPowerEvaluator.CalculatePower(rawPowerSimpleSkill);
        var rawLevel = SkillPowerEvaluator.DetermineRequiredLevel(rawPower);

        // 2. Skill tática SUPER ÚNICA/COMPLEXA com poder bruto modesto (Captura + Marca) -> Raridade ALTA (Épica/Lendária), mas NÍVEL BAIXO!
        var complexUtilitySkill = new SkillDefinition
        {
            Id = "tactical_capture",
            Name = "Orbe Tático de Captura",
            Description = "Captura monstros enfraquecidos para sua equipe.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Arcane,
            MpCost = 8,
            Effects = [new EffectOperation { Op = EffectOp.CaptureMonster, CaptureMode = CaptureMode.Beast, Chance = 0.80, Percent = 0.30, Element = ElementType.Arcane }],
            Tags = ["assinatura"]
        };
        var utilRarity = SkillComplexityEvaluator.DetermineRarity(complexUtilitySkill);
        var utilPower = SkillPowerEvaluator.CalculatePower(complexUtilitySkill);
        var utilLevel = SkillPowerEvaluator.DetermineRequiredLevel(utilPower);

        Assert.Equal(SkillRarity.Comum, rawRarity);
        Assert.True(rawLevel >= 30, $"Skill de dano bruto 3.6x deve exigir nível alto (obtido Nv.{rawLevel}, Power={rawPower}).");
        Assert.True(utilRarity >= SkillRarity.Epica, $"Skill com mecânica única de Captura deve ter raridade alta (obtido {utilRarity}).");
        Assert.True(utilLevel < rawLevel, $"Skill utilitária de baixo poder bruto (Nv.{utilLevel}) deve desbloquear antes da skill de dano bruto alto (Nv.{rawLevel})!");

        // 3. Na árvore de 200 nós, o RequiredLevel cresce monotonicamente com o PowerRating!
        var catalog = ClassCatalog.LoadDefault();
        var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(
            catalog.GetRequired("feiticeiro"),
            catalog.GetRequired("treinador_bestas"),
            treeSeed: 4242);

        var lowPowerNodes = tree.Where(n => n.PowerRating <= 30).ToList();
        var highPowerNodes = tree.Where(n => n.PowerRating >= 95).ToList();
        Assert.NotEmpty(lowPowerNodes);
        Assert.NotEmpty(highPowerNodes);
        Assert.True(highPowerNodes.Average(n => n.RequiredLevel) > lowPowerNodes.Average(n => n.RequiredLevel) + 35);
    }

    [Fact]
    public void NewClassMechanics_ChargesDomainCounterMarkCloneBloodPactExchangeChainWorkInBta()
    {
        var battle = new BattleState { BattleId = "mechanics_test" };
        var heroStats = new PrimaryStats(18, 18, 18, 16, 16, 12);
        var heroDerived = StatsCalculator.CalculateDerived(20, heroStats);

        var hero = new CombatantState
        {
            Id = "h1",
            Name = "Mestre",
            ResourceName = "Pressao Espiritual",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 20,
            Stats = heroStats,
            Derived = heroDerived,
            Hp = heroDerived.MaxHp,
            MaxHp = heroDerived.MaxHp,
            Mp = heroDerived.MaxMp,
            MaxMp = heroDerived.MaxMp
        };

        var skCharge = new SkillDefinition
        {
            Id = "sk_charge", Name = "Acumular", Description = "Gera 3 cargas.", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.GainCharge, Amount = 3 }]
        };
        var skConsume = new SkillDefinition
        {
            Id = "sk_consume", Name = "Liberar", Description = "Consome cargas.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.ConsumeCharge, ScalingStat = StatKind.Str, Multiplier = 1.2 }]
        };
        var skDomain = new SkillDefinition
        {
            Id = "sk_domain", Name = "Dominio", Description = "Expande dominio.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, MpCost = 8, Element = ElementType.Arcane,
            Effects = [new EffectOperation { Op = EffectOp.DomainExpand, DomainName = "Arena Astral", DurationTurns = 4, Potency = 0.25, Element = ElementType.Arcane }]
        };
        var skCounter = new SkillDefinition
        {
            Id = "sk_counter", Name = "Postura", Description = "Contra-golpe.", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = StatKind.Str, Multiplier = 1.4, DurationTurns = 2 }]
        };
        var skMark = new SkillDefinition
        {
            Id = "sk_mark", Name = "Marcar", Description = "Marca alvo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.35, DurationTurns = 3 }]
        };
        var skClone = new SkillDefinition
        {
            Id = "sk_clone", Name = "Combo", Description = "3 golpes.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = StatKind.Dex, Multiplier = 0.6, Count = 3 }]
        };
        var skPact = new SkillDefinition
        {
            Id = "sk_pact", Name = "Pacto", Description = "Sacrifica HP.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.BloodPact, ScalingStat = StatKind.Str, Multiplier = 1.5, Percent = 0.15 }]
        };
        var skExchange = new SkillDefinition
        {
            Id = "sk_ex", Name = "Troca", Description = "Troca equivalente.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.EquivalentExchange, ScalingStat = StatKind.Mag, Multiplier = 1.2, DamageType = DamageType.Magical }]
        };
        var skChain = new SkillDefinition
        {
            Id = "sk_chain", Name = "Cadeia", Description = "Salta entre alvos.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = 0.65, Count = 3, DamageType = DamageType.Magical, Element = ElementType.Lightning }]
        };

        hero.Skills.AddRange([skCharge, skConsume, skDomain, skCounter, skMark, skClone, skPact, skExchange, skChain]);

        var eStats = new PrimaryStats(12, 20, 10, 10, 10, 5);
        var eDerived = StatsCalculator.CalculateDerived(20, eStats);
        var e1 = new CombatantState { Id = "e1", Name = "Alvo1", IsPlayer = false, Side = CombatantSide.Enemies, Level = 20, Stats = eStats, Derived = eDerived, Hp = 5000, MaxHp = 5000, Mp = 100, MaxMp = 100 };
        var e2 = new CombatantState { Id = "e2", Name = "Alvo2", IsPlayer = false, Side = CombatantSide.Enemies, Level = 20, Stats = eStats, Derived = eDerived, Hp = 5000, MaxHp = 5000, Mp = 100, MaxMp = 100 };
        battle.Combatants.AddRange([hero, e1, e2]);
        var rng = new Random(42);

        // 1. GainCharge & ConsumeCharge
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skCharge.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(3, hero.ClassCharges);

        hero.Atb = StatsCalculator.AtbMax;
        var hpBeforeConsume = e1.Hp;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skConsume.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(0, hero.ClassCharges);
        Assert.True(e1.Hp < hpBeforeConsume);

        // 2. DomainExpand
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skDomain.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.NotNull(battle.ActiveDomain);
        Assert.Equal("Arena Astral", battle.ActiveDomain!.Name);

        // 3. MarkTarget & CloneStrike
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skMark.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(e1.MarkedRemainingTurns > 0);

        hero.Atb = StatsCalculator.AtbMax;
        var hpBeforeClone = e1.Hp;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skClone.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(e1.Hp < hpBeforeClone);

        // 4. CounterStance triggers automatic counter-attack when enemy strikes!
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skCounter.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.CounterStanceTurns > 0);

        var e1HpBeforeAttack = e1.Hp;
        e1.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(e1.Hp < e1HpBeforeAttack, "Contra-Postura deve revidar automaticamente no atacante!");

        // 5. BloodPact, EquivalentExchange, ChainBounce
        hero.Atb = StatsCalculator.AtbMax;
        var heroHpBeforePact = hero.Hp;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skPact.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.Hp < heroHpBeforePact);

        hero.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 3, Potency = 0.08 });
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skExchange.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.False(hero.HasStatus(StatusEffectKind.Poison), "Troca Equivalente deve purificar debuff!");

        var e2HpBeforeChain = e2.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, e1.Id, skChain.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(e2.Hp < e2HpBeforeChain, "ChainBounce deve ricochetear atingindo o segundo inimigo!");
    }

    [Fact]
    public void SmartAutoBattlePlanner_HealsWoundedAlliesExecutesAndSpendsClassCharges()
    {
        var allyHeal = new CombatSkillSummaryDto("heal_ally", "Cura", 10, SkillTarget.SingleAlly, "Cura aliado.", [EffectOp.Heal], ElementType.Holy, 50);
        var execSkill = new CombatSkillSummaryDto("exec", "Executar", 12, SkillTarget.SingleEnemy, "Executa.", [EffectOp.Execute], ElementType.Physical, 60);
        var consumeSkill = new CombatSkillSummaryDto("burst", "Detonar", 12, SkillTarget.SingleEnemy, "Consome.", [EffectOp.ConsumeCharge], ElementType.Arcane, 65);

        // 1. Prioriza curar aliado gravemente ferido!
        var snapHeal = new BattleSnapshotDto(
            "b1", 10, 10, false, BattleOutcome.Ongoing, 1,
            [
                new("self", "Curandeiro", '@', true, CombatantSide.Allies, 10, 200, 200, 100, 100, 0, 1000, 1000, false, BattleActionType.None, null, null, true, [], [allyHeal, execSkill]),
                new("ally", "Tanque", '@', true, CombatantSide.Allies, 10, 40, 200, 50, 100, 0, 500, 1000, false, BattleActionType.None, null, null, true, [], []),
                new("e1", "Orc", 'o', false, CombatantSide.Enemies, 10, 300, 300, 50, 50, 0, 200, 1000, false, BattleActionType.None, null, null, true, [], [])
            ],
            []);

        var healDecision = AutoBattlePlanner.DecideNextAction(snapHeal, "self");
        Assert.NotNull(healDecision);
        Assert.Equal("heal_ally", healDecision.SkillId);
        Assert.Equal("ally", healDecision.TargetId);

        // 2. Executa inimigo abaixo de 38% HP!
        var snapExec = new BattleSnapshotDto(
            "b2", 10, 10, false, BattleOutcome.Ongoing, 1,
            [
                new("self", "Assassino", '@', true, CombatantSide.Allies, 10, 200, 200, 100, 100, 0, 1000, 1000, false, BattleActionType.None, null, null, true, [], [execSkill, consumeSkill], ClassCharges: 1),
                new("e1", "Chefe", 'B', false, CombatantSide.Enemies, 10, 500, 500, 50, 50, 0, 200, 1000, false, BattleActionType.None, null, null, true, [], []),
                new("e2", "Ferido", 'g', false, CombatantSide.Enemies, 10, 60, 200, 50, 50, 0, 200, 1000, false, BattleActionType.None, null, null, true, [], [])
            ],
            []);

        var execDecision = AutoBattlePlanner.DecideNextAction(snapExec, "self");
        Assert.NotNull(execDecision);
        Assert.Equal("exec", execDecision.SkillId);
        Assert.Equal("e2", execDecision.TargetId);

        // 3. Dispara ConsumeCharge ao acumular >= 3 cargas!
        var snapBurst = new BattleSnapshotDto(
            "b3", 10, 10, false, BattleOutcome.Ongoing, 1,
            [
                new("self", "Mago", '@', true, CombatantSide.Allies, 10, 200, 200, 100, 100, 0, 1000, 1000, false, BattleActionType.None, null, null, true, [], [consumeSkill], ClassCharges: 4),
                new("e1", "Golem", 'G', false, CombatantSide.Enemies, 10, 500, 500, 50, 50, 0, 200, 1000, false, BattleActionType.None, null, null, true, [], [])
            ],
            []);

        var burstDecision = AutoBattlePlanner.DecideNextAction(snapBurst, "self");
        Assert.NotNull(burstDecision);
        Assert.Equal("burst", burstDecision.SkillId);
    }

    [Fact]
    public void Overworld_Has3Cities10BiomesRegionalLevelsAggressiveAndPeacefulMobsAndFullRecoveryOnBattleEnd()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 55);

            // Mapa expandido com 3 cidades seguras e múltiplos biomas
            Assert.True(sim.Map.Width >= 180 && sim.Map.Height >= 100);
            Assert.Equal(3, sim.Map.Cities.Count);
            Assert.True(sim.NpcCount >= 10);

            var (player, init) = sim.ConnectPlayer("Explorador", "cavaleiro_draconico");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            // Mundo mais vivo: dezenas de monstros (tanto agressivos quanto pacíficos!) e faixas de nível variadas
            Assert.True(snap.Monsters.Count >= 60);
            Assert.Contains(snap.Monsters, m => m.IsAggressive);
            Assert.Contains(snap.Monsters, m => !m.IsAggressive);
            Assert.Contains(snap.Monsters, m => m.Level <= 6);
            Assert.Contains(snap.Monsters, m => m.Level >= 60);

            // 1. Monstro AGRESSIVO persegue e inicia batalha por conta própria fora da cidade!
            var aggroMob = snap.Monsters.First(m => m.IsAggressive && m.Level <= 6);
            player.Record.X = aggroMob.X + 1;
            player.Record.Y = aggroMob.Y;
            if (!sim.Map.IsWalkable(player.Record.X, player.Record.Y) || sim.Map.GetZoneType(player.Record.X, player.Record.Y) == ZoneType.SafeTown)
            {
                player.Record.X = aggroMob.X;
                player.Record.Y = aggroMob.Y;
            }

            BattleStateMessage? autoAmbush = null;
            for (var t = 0; t < 40 && autoAmbush is null; t++)
            {
                var tickOut = sim.StepTick();
                autoAmbush ??= tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            }
            Assert.NotNull(autoAmbush);

            // 2. Causa dano ao monstro e depois foge -> monstro sobrevivente RECUPERA 100% HP (e MP)!
            var bId = autoAmbush.Battle.BattleId;
            var targetEnemyId = autoAmbush.Battle.Combatants.First(c => c.Side == CombatantSide.Enemies).Id;
            sim.EnqueueCommand(player.Record.Id, new BattleActionIntent(bId, BattleActionType.Attack, targetEnemyId));
            for (var t = 0; t < 120; t++) sim.StepTick();

            // Foge da batalha
            BattleEndedMessage? fledMsg = null;
            for (var t = 0; t < 400 && fledMsg is null; t++)
            {
                if (t % 12 == 0)
                    sim.EnqueueCommand(player.Record.Id, new BattleActionIntent(bId, BattleActionType.Flee, null));
                var tickOut = sim.StepTick();
                fledMsg ??= tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            if (fledMsg is { Outcome: BattleOutcome.Fled })
            {
                var afterSnap = sim.StepTick().Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault()
                                ?? sim.StepTick().Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
                var recovered = afterSnap.Monsters.FirstOrDefault(m => m.Id == targetEnemyId);
                Assert.NotNull(recovered);
                Assert.Equal(recovered.MaxHp, recovered.Hp);
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void HighLevelDungeons_AreLargerThanLowLevelDungeonsAndHaveMoreGuardedChests()
    {
        var seq = 0;
        var rng = new Random(10);
        var lowTier = EndgameCatalog.GetDungeonTierForLevel(1);
        var highTier = EndgameCatalog.GetDungeonTierForLevel(95);

        var (lowInst, lowMobs) = DungeonInstanceGenerator.GenerateDungeon("d_low", lowTier, 1, 0, rng, () => ++seq);
        var (highInst, highMobs) = DungeonInstanceGenerator.GenerateDungeon("d_high", highTier, 1, 0, rng, () => ++seq);

        Assert.True(highInst.Width > lowInst.Width && highInst.Height > lowInst.Height, "Masmorras de alto nível devem ser maiores!");
        Assert.True(highInst.ChestPositions.Count > lowInst.ChestPositions.Count, "Masmorras de alto nível devem ter mais baús de tesouro!");
        Assert.True(highMobs.Count(m => m.GuardedChestPos.HasValue) > lowMobs.Count(m => m.GuardedChestPos.HasValue), "Baús de alto nível devem ter mais guardiões!");
    }

    [Fact]
    public void SkillTree_HasZeroDuplicateSkillNamesAndDistinctEffectsAcrossRarities()
    {
        var catalog = ClassCatalog.LoadDefault();
        var pairs = new[]
        {
            ("guerreiro", "mago"),
            ("alquimista", "cronomante"),
            ("ninja", "espadachim_espiritual"),
            ("necromante", "necromante")
        };

        foreach (var (birthId, specId) in pairs)
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(
                catalog.GetRequired(birthId),
                catalog.GetRequired(specId),
                treeSeed: 9001);

            Assert.Equal(200, tree.Count);

            // ZERO nomes repetidos em toda a árvore de 200 nós!
            var uniqueNames = tree.Select(n => n.Skill.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Assert.Equal(200, uniqueNames);

            // Diversidade mecânica: usa mais de 18 operações distintas da Effect DSL numa única build!
            var distinctOps = tree
                .SelectMany(n => n.Skill.Effects)
                .Select(e => e.Op)
                .Distinct()
                .Count();
            Assert.True(distinctOps >= 18, $"Esperado >= 18 operações distintas para {birthId}/{specId}, obtido {distinctOps}.");
        }
    }

    [Fact]
    public void BtaEngine_ExecutesAll8NewSkillEffectsCorrectly()
    {
        var rng = new Random(77);
        var stats = new PrimaryStats(22, 22, 24, 20, 18, 12);
        var derived = StatsCalculator.CalculateDerived(20, stats, 20, 12);

        var skManaBurn = new SkillDefinition { Id = "sk_mb", Name = "Queima Mana", Description = "MB", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = 1.0, Amount = 25, Element = ElementType.Arcane }] };
        var skReflect = new SkillDefinition { Id = "sk_ref", Name = "Espelho", Description = "Ref", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Spr, Percent = 0.40, DurationTurns = 3 }] };
        var skBreak = new SkillDefinition { Id = "sk_brk", Name = "Quebra", Description = "Brk", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = StatKind.Str, Multiplier = 1.0, Percent = 0.35, DurationTurns = 3 }] };
        var skDetonate = new SkillDefinition { Id = "sk_det", Name = "Detonar", Description = "Det", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = StatKind.Mag, Multiplier = 1.1 }] };
        var skRewind = new SkillDefinition { Id = "sk_rew", Name = "Rebobinar", Description = "Rew", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.TimeRewind, Percent = 0.35 }] };
        var skLink = new SkillDefinition { Id = "sk_lnk", Name = "Elo", Description = "Lnk", Kind = SkillKind.Active, Target = SkillTarget.AllAllies, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.SoulLink, ScalingStat = StatKind.Spr, Multiplier = 0.7 }] };
        var skGravity = new SkillDefinition { Id = "sk_grv", Name = "Gravidade", Description = "Grv", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.20 }] };
        var skOverdrive = new SkillDefinition { Id = "sk_ovd", Name = "Sobrecarga", Description = "Ovd", Kind = SkillKind.Active, Target = SkillTarget.Self, MpCost = 5, Effects = [new EffectOperation { Op = EffectOp.Overdrive, ScalingStat = StatKind.Mag, Percent = 0.30, DurationTurns = 3 }] };

        var derivedNoEvade = derived with { EvadeChance = 0 };
        var hero = new CombatantState
        {
            Id = "h1", Name = "CronoMago", Glyph = '@', IsPlayer = true, Side = CombatantSide.Allies, Level = 20,
            Stats = stats, Derived = derivedNoEvade, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = derived.MaxMp, MaxMp = derived.MaxMp, Atb = StatsCalculator.AtbMax
        };
        hero.Skills.AddRange([skManaBurn, skReflect, skBreak, skDetonate, skRewind, skLink, skGravity, skOverdrive]);
        var ally = new CombatantState
        {
            Id = "a1", Name = "Aliado", Glyph = '@', IsPlayer = true, Side = CombatantSide.Allies, Level = 20,
            Stats = stats, Derived = derivedNoEvade, Hp = derived.MaxHp / 4, MaxHp = derived.MaxHp, Mp = derived.MaxMp, MaxMp = derived.MaxMp, Atb = 0
        };
        var enemy = new CombatantState
        {
            Id = "e1", Name = "Tita", Glyph = 'G', IsPlayer = false, Side = CombatantSide.Enemies, Level = 20,
            Stats = stats, Derived = derivedNoEvade with { MaxHp = 2500, MaxMp = 200 }, Hp = 2500, MaxHp = 2500, Mp = 200, MaxMp = 200, Atb = 0
        };

        var battle = new BattleState { BattleId = "b_new8" };
        battle.Combatants.AddRange([hero, ally, enemy]);

        // 1. ManaBurn drains enemy MP and deals damage
        var mpBefore = enemy.Mp;
        var hpBefore = enemy.Hp;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skManaBurn.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(enemy.Mp < mpBefore && enemy.Hp < hpBefore);

        // 2. ArmorBreak sets ArmorBrokenTurns > 0
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skBreak.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(enemy.ArmorBrokenTurns > 0);

        // 3. StatusDetonate deals extra damage when debuffs are present
        enemy.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 3, Potency = 0.08 });
        enemy.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Burn, RemainingTurns = 3, Potency = 0.08 });
        var hpBeforeDet = enemy.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skDetonate.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(enemy.Hp < hpBeforeDet);

        // 4. ReflectShield activates reflection and reflects enemy attack back!
        hero.Threat = 10000;
        ally.Threat = 0;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skReflect.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.ReflectShieldTurns > 0);
        var eHpBeforeHit = enemy.Hp;
        enemy.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(enemy.Hp < eHpBeforeHit, "Escudo Refletor deve devolver dano ao atacante!");

        // 5. TimeRewind heals HP and cleanses Poison
        hero.Hp = hero.Derived.MaxHp / 2;
        hero.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 2, Potency = 0.1 });
        var hpBeforeRewind = hero.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skRewind.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.Hp > hpBeforeRewind);
        Assert.False(hero.HasStatus(StatusEffectKind.Poison));

        // 6. SoulLink boosts wounded ally HP substantially
        ally.Hp = 20;
        hero.Hp = hero.Derived.MaxHp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, ally.Id, skLink.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(ally.Hp > 100, "Elo Espiritual deve equalizar e curar o aliado ferido!");

        // 7. GravityCrush deals substantial % current HP damage
        var hpBeforeGrav = enemy.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skGravity.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hpBeforeGrav - enemy.Hp >= 200);

        // 8. Overdrive grants Haste + ATB boost
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skOverdrive.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(hero.HasStatus(StatusEffectKind.Haste));
        Assert.True(hero.Atb >= 250);
    }

    [Fact]
    public void PveDefeat_DeductsXpAndGoldAndPersistsToDatabase()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 12);
            var (player, init) = sim.ConnectPlayer("Azarado", "mago");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            player.Record.Xp = 100;
            player.Record.Gold = 500;
            player.Record.Hp = 1; // Morre no primeiro ataque do monstro forte!
            db.SavePlayer(player.Record);

            // Encosta num monstro de nível alto agressivo fora da vila
            var highMob = snap.Monsters.First(m => m.IsAggressive && m.Level >= 40);
            player.Record.X = highMob.X;
            player.Record.Y = highMob.Y;

            BattleEndedMessage? ended = null;
            for (var t = 0; t < 300 && ended is null; t++)
            {
                var tickOut = sim.StepTick();
                ended ??= tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            Assert.NotNull(ended);
            Assert.Equal(BattleOutcome.EnemiesWon, ended.Outcome);
            Assert.Contains("XP", ended.Summary);
            Assert.Contains("ouro", ended.Summary, StringComparison.OrdinalIgnoreCase);

            var reloaded = db.LoadOrCreatePlayer("Azarado", sim.Map.TownSpawn, classes, "mago", new Random(1));
            Assert.True(reloaded.Xp < 100, $"XP deveria ter reduzido após derrota PvE (atual: {reloaded.Xp})");
            Assert.True(reloaded.Gold < 500, $"Ouro deveria ter reduzido após derrota PvE (atual: {reloaded.Gold})");
            Assert.True(reloaded.Xp >= 0 && reloaded.Gold >= 0);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void DeleteCharacter_RequiresExactExcluirConfirmationAndDeletesAtomically()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 33);
            var (player, _) = sim.ConnectPlayer("PersonagemTemp", "ladino");
            Assert.True(db.PlayerExistsByName("PersonagemTemp"));

            // 1. Palavra errada deve ser rejeitada e manter o personagem intacto
            sim.EnqueueCommand(player.Record.Id, new DeleteCharacterIntent("apagar"));
            var errOut = sim.StepTick();
            Assert.Contains(errOut, m => m.PlayerId == player.Record.Id && m.Message is ErrorMessage);
            Assert.True(db.PlayerExistsByName("PersonagemTemp"));

            // 2. Digitar exatamente "excluir" exclui permanentemente e retorna CharacterDeletedMessage
            sim.EnqueueCommand(player.Record.Id, new DeleteCharacterIntent("excluir"));
            var delOut = sim.StepTick();
            var deleted = delOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<CharacterDeletedMessage>().FirstOrDefault();
            Assert.NotNull(deleted);
            Assert.Equal("PersonagemTemp", deleted.PlayerName);
            Assert.False(db.PlayerExistsByName("PersonagemTemp"));
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void Overworld_SpawnsHighVarietyOfEnemySpeciesAcrossBiomes()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 88);
            var (_, init) = sim.ConnectPlayer("Observador", "cacador");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            var distinctSpecies = snap.Monsters.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Assert.True(snap.Monsters.Count >= 80, $"Esperado >= 80 monstros no continente, obtido {snap.Monsters.Count}.");
            Assert.True(distinctSpecies >= 22, $"Esperado >= 22 espécies distintas ativas simultaneamente, obtido {distinctSpecies}.");
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void CharacterCreation_NeverAssignsDuplicateBirthAndSpecializedClasses()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var rng = new Random(12345);
            var spawn = new GridPos(10, 10);

            // 1. Cria 60 personagens com classe especializada fixa (ex: feiticeiro) -> nascença nunca pode repetir!
            for (var i = 0; i < 60; i++)
            {
                var rec = db.LoadOrCreatePlayer($"Feiticeiro_{i}", spawn, classes, "feiticeiro", rng);
                Assert.Equal("feiticeiro", rec.SpecializedClassId);
                Assert.NotEqual(rec.SpecializedClassId, rec.BirthClassId, StringComparer.OrdinalIgnoreCase);
            }

            // 2. Cria 60 personagens com classe especializada aleatória ("random") -> nascença nunca pode repetir!
            for (var i = 0; i < 60; i++)
            {
                var rec = db.LoadOrCreatePlayer($"Aleatorio_{i}", spawn, classes, "random", rng);
                Assert.NotEqual(rec.SpecializedClassId, rec.BirthClassId, StringComparer.OrdinalIgnoreCase);
            }

            // 3. Personagem legado salvo com classe duplicada (feiticeiro/feiticeiro) é corrigido automaticamente ao carregar!
            var legacy = db.LoadOrCreatePlayer("LegadoDuplicado", spawn, classes, "feiticeiro", rng);
            legacy.BirthClassId = "feiticeiro";
            legacy.SpecializedClassId = "feiticeiro";
            db.SavePlayer(legacy);

            var reloaded = db.LoadOrCreatePlayer("LegadoDuplicado", spawn, classes, "feiticeiro", rng);
            Assert.Equal("feiticeiro", reloaded.SpecializedClassId);
            Assert.NotEqual("feiticeiro", reloaded.BirthClassId, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void AccountLogin_CreatesUniqueCharacterPerUsernameAndEnforcesPasswordAcrossClients()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 404);

            // 1. Rejeita usuario/senha curtos demais
            var (pShort, _, errShort, _) = sim.TryAuthenticateAndConnectPlayer("ab", "1234", "mago");
            Assert.Null(pShort);
            Assert.NotNull(errShort);

            var (pWeak, _, errWeak, _) = sim.TryAuthenticateAndConnectPlayer("DaniloConta", "123", "mago");
            Assert.Null(pWeak);
            Assert.NotNull(errWeak);

            // 2. Cria conta unica (usuario + senha) com personagem unico
            var (created, _, errCreate, replaced1) = sim.TryAuthenticateAndConnectPlayer("DaniloConta", "segredo123", "cronomante");
            Assert.NotNull(created);
            Assert.Null(errCreate);
            Assert.False(replaced1);
            var originalId = created.Record.Id;
            created.Record.Gold = 777;
            db.SavePlayer(created.Record);

            // 3. Rejeita senha incorreta sem duplicar personagem
            var (wrongPass, _, errWrong, _) = sim.TryAuthenticateAndConnectPlayer("daniloconta", "senhaErrada", "guerreiro");
            Assert.Null(wrongPass);
            Assert.Contains("Senha incorreta", errWrong ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            // 4. Outro cliente entra com mesmo usuario e senha correta -> transfere sessao para o MESMO personagem!
            var (fromAnotherClient, _, errTransfer, replaced2) = sim.TryAuthenticateAndConnectPlayer("DANILOCONTA", "segredo123", "guerreiro");
            Assert.NotNull(fromAnotherClient);
            Assert.Null(errTransfer);
            Assert.True(replaced2);
            Assert.Equal(originalId, fromAnotherClient.Record.Id);
            Assert.Equal(777, fromAnotherClient.Record.Gold);
            Assert.Equal("cronomante", fromAnotherClient.Record.SpecializedClassId);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void InfiniteWorld_GeneratesChunksDynamicallyInAllDirectionsWith18LargeBiomes()
    {
        var map = new ProceduralMapGenerator(seed: 2026);
        var initialChunks = map.GeneratedChunkCount;

        // Explora coordenadas muito distantes tanto positivas quanto negativas (estilo Minecraft!)
        var discoveredBiomes = new HashSet<BiomeType>();
        for (var x = -900; x <= 900; x += 45)
        {
            for (var y = -900; y <= 900; y += 45)
            {
                _ = map.GetTile(x, y);
                discoveredBiomes.Add(map.GetBiome(x, y));
            }
        }

        Assert.True(map.GeneratedChunkCount > initialChunks + 200, $"Esperado geração dinâmica de chunks sob demanda (inicial {initialChunks}, atual {map.GeneratedChunkCount}).");
        Assert.True(discoveredBiomes.Count >= 14, $"Esperado >= 14 biomas distintos no mundo infinito, encontrado {discoveredBiomes.Count}.");

        // Viewport funciona perfeitamente em coordenadas negativas!
        var (originX, originY, rows) = map.GetViewportTiles(-420, -310, 52, 40);
        Assert.Equal(-420 - 26, originX);
        Assert.Equal(-310 - 20, originY);
        Assert.Equal(40, rows.Length);
        Assert.All(rows, r => Assert.Equal(52, r.Length));
    }

    [Fact]
    public void Bestiary_HasOver100BiomeNativeSpeciesAndSpawnsDynamicallyInNegativeCoords()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 99);

            // Verifica catálogo completo: 102 espécies (6 por bioma × 17 biomas selvagens)
            Assert.True(WorldSimulation.GetTotalBestiarySpeciesCount() >= 100);
            var countsByBiome = WorldSimulation.GetBestiarySpeciesCountByBiome();
            Assert.True(countsByBiome.Count >= 17);
            Assert.All(countsByBiome.Values, c => Assert.True(c >= 6));

            // Move jogador para longe em coordenadas negativas e avança ticks -> spawn dinâmico ao redor!
            var (player, _) = sim.ConnectPlayer("DesbravadorInfinito", "cacador");
            var farPos = sim.Map.FindRandomWalkableNear(-500, -450, 0, 20, new Random(7));
            Assert.NotNull(farPos);
            player.Record.X = farPos.Value.X;
            player.Record.Y = farPos.Value.Y;

            WorldSnapshotMessage? snap = null;
            WorldSnapshotMessage? lastFullViewportSnap = null;
            for (var t = 0; t < 35; t++)
            {
                var tickOut = sim.StepTick();
                var latest = tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().LastOrDefault();
                if (latest is not null)
                {
                    snap = latest;
                    if (latest.ViewportTileRows is not null)
                        lastFullViewportSnap = latest;
                }
            }

            Assert.NotNull(snap);
            Assert.NotNull(lastFullViewportSnap);
            Assert.NotNull(lastFullViewportSnap!.ViewportTileRows);
            Assert.True(lastFullViewportSnap.ViewportOriginX < -400 && lastFullViewportSnap.ViewportOriginY < -400);
            Assert.Contains(snap.Monsters, m => Math.Abs(m.X - player.Record.X) <= 35 && Math.Abs(m.Y - player.Record.Y) <= 35);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void ActiveSkills_AllowsUnlockingUnlimitedActivesAndEquippingUpTo10()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 77);
            var (player, init) = sim.ConnectPlayer("MestreDasSkills", "mago");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            // Dá nível e pontos suficientes para desbloquear > 15 habilidades ativas sem nenhum limite!
            player.Record.Level = 100;
            player.Record.UnspentSkillPoints = 120;

            // Desbloqueia nós em BFS a partir dos nós iniciais (ou sem pai) até acumular >= 14 ativas desbloqueadas
            var unlockedActiveIds = new List<string>();
            var unlockedNodeSet = new HashSet<string>(player.Record.UnlockedNodeIds, StringComparer.OrdinalIgnoreCase);

            for (var pass = 0; pass < 8 && unlockedActiveIds.Count < 14; pass++)
            {
                foreach (var node in sheet.AvailableTreeNodes)
                {
                    if (unlockedNodeSet.Contains(node.NodeId))
                        continue;
                    var parents = node.GetEffectiveParentIds().ToList();
                    if (parents.Count > 0 && !parents.Any(p => unlockedNodeSet.Contains(p)))
                        continue;

                    sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(node.NodeId));
                    sim.StepTick();
                    if (player.Record.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase))
                    {
                        unlockedNodeSet.Add(node.NodeId);
                        if (node.Skill.Kind == SkillKind.Active && !unlockedActiveIds.Contains(node.Skill.Id, StringComparer.OrdinalIgnoreCase))
                            unlockedActiveIds.Add(node.Skill.Id);
                    }
                    if (unlockedActiveIds.Count >= 14)
                        break;
                }
            }

            Assert.True(unlockedActiveIds.Count >= 14, $"Personagem deve poder desbloquear ilimitadas ativas (desbloqueadas: {unlockedActiveIds.Count}).");
            // Máximo 10 equipadas automaticamente
            Assert.Equal(WorldSimulation.MaxEquippedActiveSkills, player.Record.EquippedActiveSkillIds.Count);

            // Tentar equipar uma 11ª sem desequipar deve retornar erro!
            var eleventhId = unlockedActiveIds.First(id => !player.Record.EquippedActiveSkillIds.Contains(id, StringComparer.OrdinalIgnoreCase));
            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(eleventhId));
            var errOut = sim.StepTick();
            Assert.Contains(errOut, m => m.PlayerId == player.Record.Id && m.Message is ErrorMessage);

            // Desequipa a primeira e equipa a 11ª no lugar (troca livre pelo menu do Inventário!)
            var firstEquipped = player.Record.EquippedActiveSkillIds[0];
            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(firstEquipped));
            sim.StepTick();
            Assert.Equal(9, player.Record.EquippedActiveSkillIds.Count);

            sim.EnqueueCommand(player.Record.Id, new ToggleEquipSkillIntent(eleventhId));
            sim.StepTick();
            Assert.Equal(10, player.Record.EquippedActiveSkillIds.Count);
            Assert.Contains(eleventhId, player.Record.EquippedActiveSkillIds, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void All36Classes_HaveDedicatedScriptsWithSignatureAndBasedSkillsAndZeroDuplicates()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);

        var scripts = ClassScriptRegistry.Default;
        Assert.Equal(36, scripts.All.Count);

        string[] forbiddenBrandLeak = ["Jujutsu", "Naruto", "Pokemon", "One Piece", "Dragon Ball", "Chainsaw", "Witcher", "Hollow Knight", "Elden Ring", "Solo Leveling", "Fullmetal", "Hunter x Hunter", "Black Clover", "Attack on Titan", "Yu-Gi-Oh", "God of War", "Mob Psycho"];

        foreach (var cls in catalog.All)
        {
            Assert.True(scripts.TryGet(cls.Id, out var script) && script is not null, $"Script ausente para a classe '{cls.Id}'.");
            Assert.True(script!.SignatureSkills.Count >= 8, $"Classe '{cls.Id}' deve ter >= 8 skills assinatura/canônicas (tem {script.SignatureSkills.Count}).");
            Assert.False(string.IsNullOrWhiteSpace(script.InternalReferenceGuide));

            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(cls, catalog.GetRequired(cls.Id == "mago" ? "guerreiro" : "mago"), treeSeed: 2026);
            var ownNodes = tree.Where(n => n.TreeSlot == 0).ToList();
            Assert.Equal(100, ownNodes.Count);
            Assert.Equal(100, ownNodes.Select(n => n.Skill.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains(ownNodes, n => n.IsSignatureSkill);
            Assert.Contains(ownNodes, n => !n.IsSignatureSkill);

            // Garante que nomes de obras externas nunca vazem em textos visíveis ao jogador
            foreach (var leak in forbiddenBrandLeak)
            {
                Assert.DoesNotContain(leak, cls.Name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(leak, cls.Lore, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void BeastTamerAndShadowMonarch_CaptureMonstersAndSummonThemInNextBattle()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 101);
            var (tamer, _) = sim.ConnectPlayer("DomadorReal", "treinador_bestas");

            // Captura direta via CaptureMonster em batalha BTA
            var stats = new PrimaryStats(18, 18, 22, 22, 16, 12);
            var derived = StatsCalculator.CalculateDerived(15, stats);
            var hero = new CombatantState
            {
                Id = tamer.Record.Id, Name = tamer.Record.Name, IsPlayer = true, Side = CombatantSide.Allies, Level = 15,
                Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = derived.MaxMp, MaxMp = derived.MaxMp, Atb = StatsCalculator.AtbMax
            };
            var captureSkill = new SkillDefinition
            {
                Id = "cap_orb", Name = "Orbe de Captura", Description = "Captura.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 5,
                Effects = [new EffectOperation { Op = EffectOp.CaptureMonster, CaptureMode = CaptureMode.Beast, Chance = 1.0, Percent = 0.50, Element = ElementType.Ice }]
            };
            var summonCapSkill = new SkillDefinition
            {
                Id = "call_cap", Name = "Vai, Companheiro!", Description = "Chama capturado.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Fire, MpCost = 5,
                Effects = [new EffectOperation { Op = EffectOp.SummonCaptured, CaptureMode = CaptureMode.Beast, SummonName = "Fallback", ScalingStat = StatKind.Spr, Multiplier = 1.1, DurationTurns = 4, Element = ElementType.Fire }]
            };
            hero.Skills.AddRange([captureSkill, summonCapSkill]);

            var mob = new CombatantState
            {
                Id = "m_wolf", Name = "Lobo Glacial", Glyph = 'w', IsPlayer = false, Side = CombatantSide.Enemies, Level = 12,
                Stats = stats, Derived = derived, Hp = 60, MaxHp = 200, Mp = 50, MaxMp = 50
            };

            var b1 = new BattleState { BattleId = "b_cap_1" };
            b1.Combatants.AddRange([hero, mob]);

            BtaEngine.QueueAction(b1, hero.Id, BattleActionType.UseSkill, mob.Id, captureSkill.Id);
            BtaEngine.AdvanceTick(b1, new Random(7));

            Assert.False(mob.IsAlive, "Monstro abaixo do limiar deve ser capturado imediatamente!");
            Assert.Single(b1.CapturedInBattle);
            Assert.Equal("Lobo Glacial", b1.CapturedInBattle[0].Companion.Name);

            // Persiste no banco SQLite WAL e recarrega o personagem!
            tamer.Record.CapturedCompanions.Add(b1.CapturedInBattle[0].Companion);
            db.SavePlayer(tamer.Record);
            var reloaded = db.LoadOrCreatePlayer("DomadorReal", sim.Map.TownSpawn, classes, "treinador_bestas", new Random(2));
            Assert.Contains(reloaded.CapturedCompanions, c => c.Name == "Lobo Glacial" && c.Mode == CaptureMode.Beast);

            // Próximo combate: SummonCaptured invoca o próprio Lobo Glacial capturado!
            var hero2 = new CombatantState
            {
                Id = reloaded.Id, Name = reloaded.Name, IsPlayer = true, Side = CombatantSide.Allies, Level = 15,
                Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = derived.MaxMp, MaxMp = derived.MaxMp, Atb = StatsCalculator.AtbMax
            };
            hero2.CapturedCompanions.AddRange(reloaded.CapturedCompanions);
            hero2.Skills.Add(summonCapSkill);
            var enemy2 = new CombatantState
            {
                Id = "m_orc", Name = "Orc", Glyph = 'o', IsPlayer = false, Side = CombatantSide.Enemies, Level = 14,
                Stats = stats, Derived = derived, Hp = 400, MaxHp = 400, Mp = 50, MaxMp = 50
            };
            var b2 = new BattleState { BattleId = "b_cap_2" };
            b2.Combatants.AddRange([hero2, enemy2]);

            BtaEngine.QueueAction(b2, hero2.Id, BattleActionType.UseSkill, hero2.Id, summonCapSkill.Id);
            BtaEngine.AdvanceTick(b2, new Random(7));

            Assert.Contains(b2.Combatants, c => c.IsSummon && c.Name.Contains("Lobo Glacial", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void DomainExpansion_EnforcesRealCombatRulesAndDomainBreakShattersIt()
    {
        var rng = new Random(55);
        var stats = new PrimaryStats(20, 20, 24, 20, 18, 12);
        var derived = StatsCalculator.CalculateDerived(25, stats);

        var sorcerer = new CombatantState
        {
            Id = "sorc", Name = "Feiticeiro", IsPlayer = true, Side = CombatantSide.Allies, Level = 25,
            Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = 300, MaxMp = 300, Atb = StatsCalculator.AtbMax
        };
        var skShrine = new SkillDefinition
        {
            Id = "shrine", Name = "Santuário Malevolente", Description = "Acerto garantido.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Shadow, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.DomainExpand, DomainName = "Santuário Malevolente", DurationTurns = 4, Potency = 0.34, Element = ElementType.Shadow, DomainRule = DomainRuleKind.GuaranteedHitSlash, ArenaTheme = DomainArenaTheme.CrimsonShrine }]
        };
        var skHit = new SkillDefinition
        {
            Id = "hit", Name = "Corte", Description = "Corte.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Physical, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.2, DamageType = DamageType.Physical, Element = ElementType.Physical }]
        };
        var skBreak = new SkillDefinition
        {
            Id = "dom_break", Name = "Ruptura Antimagia", Description = "Quebra domínio.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.DomainBreak, ScalingStat = StatKind.Str, Multiplier = 1.3, DamageType = DamageType.Physical, Element = ElementType.Shadow }]
        };
        sorcerer.Skills.AddRange([skShrine, skHit, skBreak]);

        // Inimigo com esquiva máxima e atacante cego — fora do domínio erraria quase tudo; no Santuário Malevolente o acerto é 100% garantido!
        var dodger = new CombatantState
        {
            Id = "e_dodge", Name = "Esquivador", IsPlayer = false, Side = CombatantSide.Enemies, Level = 25,
            Stats = stats, Derived = derived with { EvadeChance = 1.0 }, Hp = 3000, MaxHp = 3000, Mp = 100, MaxMp = 100
        };
        var battle = new BattleState { BattleId = "b_dom_rules" };
        battle.Combatants.AddRange([sorcerer, dodger]);

        BtaEngine.QueueAction(battle, sorcerer.Id, BattleActionType.UseSkill, dodger.Id, skShrine.Id);
        BtaEngine.AdvanceTick(battle, rng);

        Assert.NotNull(battle.ActiveDomain);
        Assert.Equal(DomainRuleKind.GuaranteedHitSlash, battle.ActiveDomain!.Rule);
        Assert.Equal(DomainArenaTheme.CrimsonShrine, battle.ActiveDomain!.ArenaTheme);

        // Mesmo cego contra 100% de esquiva, acerta 3 vezes seguidas enquanto o domínio de 4t está ativo!
        sorcerer.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Blind, RemainingTurns = 5, Potency = 0.5 });
        for (var i = 0; i < 3; i++)
        {
            var hpBefore = dodger.Hp;
            sorcerer.Atb = StatsCalculator.AtbMax;
            BtaEngine.QueueAction(battle, sorcerer.Id, BattleActionType.UseSkill, dodger.Id, skHit.Id);
            BtaEngine.AdvanceTick(battle, rng);
            Assert.True(dodger.Hp < hpBefore, "Santuário Malevolente deve garantir 100% de acerto ignorando esquiva e cegueira!");
        }

        // DomainBreak estilhaça completamente o domínio ativo!
        sorcerer.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, sorcerer.Id, BattleActionType.UseSkill, dodger.Id, skBreak.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Null(battle.ActiveDomain);
    }

    [Fact]
    public void ClericPantheonAndDuelistTraps_ExecuteDivineInterventionsAndAutoTriggers()
    {
        var rng = new Random(88);
        var stats = new PrimaryStats(18, 20, 24, 26, 16, 12);
        var derived = StatsCalculator.CalculateDerived(20, stats);

        var cleric = new CombatantState
        {
            Id = "cleric", Name = "Arauto", IsPlayer = true, Side = CombatantSide.Allies, Level = 20,
            Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = 300, MaxMp = 300, Atb = StatsCalculator.AtbMax
        };
        var fallenAlly = new CombatantState
        {
            Id = "ally_dead", Name = "GuerreiroCaido", IsPlayer = true, Side = CombatantSide.Allies, Level = 20,
            Stats = stats, Derived = derived, Hp = 0, MaxHp = derived.MaxHp, Mp = 50, MaxMp = 100
        };
        var enemy = new CombatantState
        {
            Id = "e1", Name = "Demonio", IsPlayer = false, Side = CombatantSide.Enemies, Level = 20,
            Stats = stats, Derived = derived with { EvadeChance = 0 }, Hp = 2000, MaxHp = 2000, Mp = 100, MaxMp = 100
        };

        var skMercy = new SkillDefinition
        {
            Id = "mercy", Name = "Prece à Misericórdia", Description = "Ressuscita e cura.", Kind = SkillKind.Active, Target = SkillTarget.AllAllies, Element = ElementType.Holy, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.DivineIntervention, DeityName = "Deusa da Misericórdia", DeityAspect = DeityAspect.Mercy, ScalingStat = StatKind.Spr, Multiplier = 1.4, Element = ElementType.Holy }]
        };
        var skTrap = new SkillDefinition
        {
            Id = "mirror", Name = "Força Espelho", Description = "Armadilha.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Holy, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.SetTrap, TrapName = "Força Espelho", TrapKind = TrapKind.MirrorForce, ScalingStat = StatKind.Mag, Multiplier = 1.4, DurationTurns = 3, Element = ElementType.Holy }]
        };
        cleric.Skills.AddRange([skMercy, skTrap]);

        var battle = new BattleState { BattleId = "b_divine_trap" };
        battle.Combatants.AddRange([cleric, fallenAlly, enemy]);

        // 1. Deusa da Misericórdia ressuscita o aliado caído!
        Assert.False(fallenAlly.IsAlive);
        BtaEngine.QueueAction(battle, cleric.Id, BattleActionType.UseSkill, cleric.Id, skMercy.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(fallenAlly.IsAlive, "Intervenção da Deusa da Misericórdia deve ressuscitar aliado caído!");

        // 2. Força Espelho dispara automaticamente quando o inimigo ataca e reflete dano nele!
        cleric.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, cleric.Id, BattleActionType.UseSkill, cleric.Id, skTrap.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Single(battle.ActiveTraps);

        var eHpBefore = enemy.Hp;
        enemy.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Empty(battle.ActiveTraps);
        Assert.True(enemy.Hp < eHpBefore, "Força Espelho deve disparar automaticamente ao ataque inimigo e refletir dano!");
    }

    [Fact]
    public void HighRarityComplexMechanics_DelayedJudgmentVowWheelFateSwapEchoAndDomainUsurpationWorkInBta()
    {
        var rng = new Random(123);
        var stats = new PrimaryStats(22, 22, 26, 22, 18, 12);
        var derived = StatsCalculator.CalculateDerived(30, stats) with { EvadeChance = 0 };

        var hero = new CombatantState
        {
            Id = "h_complex", Name = "Estrategista", IsPlayer = true, Side = CombatantSide.Allies, Level = 30,
            Stats = stats, Derived = derived, Hp = derived.MaxHp, MaxHp = derived.MaxHp, Mp = 400, MaxMp = 400, Atb = StatsCalculator.AtbMax
        };
        var enemy = new CombatantState
        {
            Id = "e_complex", Name = "Arquichefe", IsPlayer = false, Side = CombatantSide.Enemies, Level = 30,
            Stats = stats, Derived = derived with { MaxHp = 6000, MaxMp = 300 }, Hp = 6000, MaxHp = 6000, Mp = 300, MaxMp = 300
        };

        var skSeal = new SkillDefinition
        {
            Id = "sk_seal", Name = "Sentença", Description = "Selo.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.DelayedJudgment, SealName = "Sentença", ScalingStat = StatKind.Mag, Multiplier = 1.0, Percent = 0.80, DurationTurns = 2, Element = ElementType.Shadow }]
        };
        var skStrike = new SkillDefinition
        {
            Id = "sk_strike", Name = "Golpe", Description = "Dano.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 20,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.4, DamageType = DamageType.Magical, Element = ElementType.Fire }]
        };
        var skVow = new SkillDefinition
        {
            Id = "sk_vow", Name = "Voto", Description = "Sem cura.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Shadow, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.BindingVow, VowKind = BindingVowKind.NoHealDoublePower, DurationTurns = 3, Potency = 0.55 }]
        };
        var skHeal = new SkillDefinition
        {
            Id = "sk_heal", Name = "Cura", Description = "Cura.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Holy, MpCost = 5,
            Effects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 1.5 }]
        };
        var skWheel = new SkillDefinition
        {
            Id = "sk_wheel", Name = "Roda", Description = "Adapta.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Holy, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.AdaptiveWheel, DurationTurns = 4, Percent = 0.50, Element = ElementType.Holy }]
        };
        var skSwap = new SkillDefinition
        {
            Id = "sk_swap", Name = "Inversão", Description = "Troca.", Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.FateSwap, Percent = 0.45, Element = ElementType.Arcane }]
        };
        var skEcho = new SkillDefinition
        {
            Id = "sk_echo", Name = "Eco", Description = "Repete.", Kind = SkillKind.Active, Target = SkillTarget.Self, Element = ElementType.Arcane, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.EchoLoop, DurationTurns = 1, Percent = 0.70, Element = ElementType.Arcane }]
        };
        var skParadox = new SkillDefinition
        {
            Id = "sk_paradox", Name = "Paradoxo", Description = "Rouba domínio.", Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Arcane, MpCost = 10,
            Effects = [new EffectOperation { Op = EffectOp.PhaseShiftRule, ScalingStat = StatKind.Mag, Multiplier = 1.4, Percent = 0.20, DamageType = DamageType.Magical, Element = ElementType.Arcane }]
        };
        hero.Skills.AddRange([skSeal, skStrike, skVow, skHeal, skWheel, skSwap, skEcho, skParadox]);

        var battle = new BattleState { BattleId = "b_complex_6" };
        battle.Combatants.AddRange([hero, enemy]);

        // 1. DelayedJudgment grava dano causado e detona ignorando escudo ao expirar!
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skSeal.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.NotNull(enemy.DelayedSeal);

        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skStrike.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.True(enemy.DelayedSeal!.RecordedDamage > 0, "Selo deve gravar o dano recebido!");

        enemy.ShieldHp = 9999; // Escudo gigante — detonação da Sentença IGNORA escudos!
        var hpBeforeDetonation = enemy.Hp;
        enemy.Atb = StatsCalculator.AtbMax; BtaEngine.AdvanceTick(battle, rng); // 2t -> 1t
        enemy.Atb = StatsCalculator.AtbMax; BtaEngine.AdvanceTick(battle, rng); // 1t -> 0t DETONA!
        Assert.Null(enemy.DelayedSeal);
        Assert.True(enemy.Hp < hpBeforeDetonation, "Sentença Retardada deve detonar causando dano direto ignorando escudos!");
        enemy.ShieldHp = 0;

        // 2. BindingVow(NoHealDoublePower) bloqueia curas no usuário!
        hero.Hp = hero.MaxHp / 2;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skVow.Id);
        BtaEngine.AdvanceTick(battle, rng);
        var hpBlocked = hero.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skHeal.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(hpBlocked, hero.Hp);

        // 3. AdaptiveWheel registra elemento sofrido quando atacado!
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skWheel.Id);
        BtaEngine.AdvanceTick(battle, rng);
        enemy.Atb = StatsCalculator.AtbMax;
        BtaEngine.AdvanceTick(battle, rng);
        Assert.NotEmpty(hero.AdaptedElements);

        // 4. FateSwap transfere Veneno do herói para o inimigo e rouba Haste do inimigo!
        hero.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Poison, RemainingTurns = 3, Potency = 0.1 });
        enemy.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Haste, RemainingTurns = 3, Potency = 0.4 });
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skSwap.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.False(hero.HasStatus(StatusEffectKind.Poison));
        Assert.True(enemy.HasStatus(StatusEffectKind.Poison));
        Assert.True(hero.HasStatus(StatusEffectKind.Haste));

        // 5. EchoLoop repete a próxima habilidade ativa automaticamente sem custo extra de MP!
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, hero.Id, skEcho.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(1, hero.EchoLoopTurns);

        var mpBeforeEchoCast = hero.Mp;
        var enemyHpBeforeEcho = enemy.Hp;
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skStrike.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.Equal(0, hero.EchoLoopTurns);
        Assert.Equal(mpBeforeEchoCast - skStrike.MpCost, hero.Mp); // Eco não consome MP extra!
        Assert.True(enemy.Hp < enemyHpBeforeEcho);

        // 6. PhaseShiftRule ROUBA / INVERTE a posse de um Domínio inimigo para o lado aliado!
        battle.ActiveDomain = new ActiveArenaDomain
        {
            Name = "Domínio Inimigo",
            OwnerId = enemy.Id,
            OwnerSide = CombatantSide.Enemies,
            Element = ElementType.Shadow,
            Rule = DomainRuleKind.GuaranteedHitSlash,
            ArenaTheme = DomainArenaTheme.CrimsonShrine,
            RemainingTurns = 3
        };
        hero.Atb = StatsCalculator.AtbMax;
        BtaEngine.QueueAction(battle, hero.Id, BattleActionType.UseSkill, enemy.Id, skParadox.Id);
        BtaEngine.AdvanceTick(battle, rng);
        Assert.NotNull(battle.ActiveDomain);
        Assert.Equal(CombatantSide.Allies, battle.ActiveDomain!.OwnerSide);
        Assert.Equal(hero.Id, battle.ActiveDomain!.OwnerId);

        // 7. Todas as 36 classes possuem skills de alta raridade (Lendária/Mítica) com essas mecânicas complexas!
        var catalog = ClassCatalog.LoadDefault();
        foreach (var cls in catalog.All)
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(cls, catalog.GetRequired(cls.Id == "mago" ? "guerreiro" : "mago"), treeSeed: 777);
            var ownComplex = tree.Where(n => n.TreeSlot == 0 && n.Rarity >= SkillRarity.Lendaria).ToList();
            Assert.NotEmpty(ownComplex);
            Assert.Contains(ownComplex, n => n.Skill.Effects.Any(e => e.Op is EffectOp.DelayedJudgment or EffectOp.BindingVow or EffectOp.AdaptiveWheel or EffectOp.FateSwap or EffectOp.EchoLoop or EffectOp.PhaseShiftRule));
        }
    }

    [Fact]
    public void SkillTree_Has60PercentPassivesAnd40PercentActivesWellDistributedAcrossLevelsAndRarities()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);

        foreach (var cls in catalog.All)
        {
            var partner = catalog.GetRequired(cls.Id == "mago" ? "guerreiro" : "mago");
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(cls, partner, treeSeed: 4040);

            Assert.Equal(200, tree.Count);

            // Verifica proporção exata 60% Passivas / 40% Ativas na árvore de 100 nós da classe e nos 200 nós totais
            var ownTree = tree.Where(n => n.TreeSlot == 0).ToList();
            var ownPassives = ownTree.Where(n => n.Skill.Kind == SkillKind.Passive).ToList();
            var ownActives = ownTree.Where(n => n.Skill.Kind == SkillKind.Active).ToList();

            Assert.Equal(60, ownPassives.Count);
            Assert.Equal(40, ownActives.Count);
            Assert.Equal(120, tree.Count(n => n.Skill.Kind == SkillKind.Passive));
            Assert.Equal(80, tree.Count(n => n.Skill.Kind == SkillKind.Active));

            // Distribuição saudável entre faixas de nível (baixo, médio e alto) tanto para Ativas quanto para Passivas!
            var aLow = ownActives.Count(n => n.RequiredLevel <= 25);
            var aMid = ownActives.Count(n => n.RequiredLevel is >= 26 and <= 65);
            var aHigh = ownActives.Count(n => n.RequiredLevel >= 66);
            var pLow = ownPassives.Count(n => n.RequiredLevel <= 25);
            var pMid = ownPassives.Count(n => n.RequiredLevel is >= 26 and <= 65);
            var pHigh = ownPassives.Count(n => n.RequiredLevel >= 66);

            Assert.True(aLow >= 6, $"{cls.Id}: faltam ativas de nível baixo (<=25) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");
            Assert.True(aMid >= 10, $"{cls.Id}: faltam ativas de nível médio (26..65) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");
            Assert.True(aHigh >= 8, $"{cls.Id}: faltam ativas de nível alto (>=66) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");

            Assert.True(pLow >= 10, $"{cls.Id}: faltam passivas de nível baixo (<=25) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");
            Assert.True(pMid >= 18, $"{cls.Id}: faltam passivas de nível médio (26..65) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");
            Assert.True(pHigh >= 12, $"{cls.Id}: faltam passivas de nível alto (>=66) [A={aLow}/{aMid}/{aHigh}, P={pLow}/{pMid}/{pHigh}].");

            // Distribuição entre raridades para Ativas E para Passivas!
            var activeRarities = ownActives.Select(n => n.Rarity).Distinct().ToHashSet();
            var passiveRarities = ownPassives.Select(n => n.Rarity).Distinct().ToHashSet();

            Assert.True(activeRarities.Count >= 4, $"{cls.Id}: ativas devem cobrir >= 4 raridades distintas (atual: {string.Join(", ", activeRarities)}).");
            Assert.True(passiveRarities.Count >= 4, $"{cls.Id}: passivas devem cobrir >= 4 raridades distintas (atual: {string.Join(", ", passiveRarities)}).");
            Assert.Contains(ownActives, n => n.Rarity >= SkillRarity.Lendaria);
            Assert.Contains(ownPassives, n => n.Rarity >= SkillRarity.Lendaria);
        }
    }

    [Fact]
    public void SkillVerificationPipeline_DetectsAndReplacesBrokenUnbalancedUnfunAndOffThemeSkills()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.GetRequired("clerigo");
        var spec = catalog.GetRequired("feiticeiro");

        var rawTree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(birth, spec, treeSeed: 9001);

        static SkillTreeNode CloneNodeWith(SkillTreeNode src, SkillDefinition newSkill, int? requiredLevel = null) => new()
        {
            NodeId = src.NodeId,
            ClassId = src.ClassId,
            TreeSlot = src.TreeSlot,
            ParentNodeId = src.ParentNodeId,
            RequiredLevel = requiredLevel ?? src.RequiredLevel,
            MaxRank = src.MaxRank,
            BranchIndex = src.BranchIndex,
            RowIndex = src.RowIndex,
            BranchName = src.BranchName,
            Rarity = src.Rarity,
            IsRareAnomaly = src.IsRareAnomaly,
            Skill = newSkill
        };

        // Injeta propositalmente 4 defeitos cobrindo TODOS os 4 pilares do verificador!
        // 1) Pilar Funcionamento: skill ativa sem nenhum efeito (lista vazia)
        var brokenIdx = rawTree.FindIndex(n => n.TreeSlot == 0 && n.Skill.Kind == SkillKind.Active && n.RequiredLevel >= 10);
        var brokenOrig = rawTree[brokenIdx];
        rawTree[brokenIdx] = CloneNodeWith(brokenOrig, new SkillDefinition
        {
            Id = brokenOrig.Skill.Id,
            Name = "Prece Quebrada Teste",
            Description = "Habilidade defeituosa sem nenhum efeito operacional.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Holy,
            MpCost = 10,
            Effects = []
        });

        // 2) Pilar Balanceamento: skill de Nv.1 com poder absurdo (multiplicador 4.5 + 150 MP)
        var unbalIdx = rawTree.FindIndex(n => n.TreeSlot == 1 && n.Skill.Kind == SkillKind.Active && n.RequiredLevel <= 5);
        var unbalOrig = rawTree[unbalIdx];
        rawTree[unbalIdx] = CloneNodeWith(unbalOrig, new SkillDefinition
        {
            Id = unbalOrig.Skill.Id,
            Name = "Apocalipse Nivel Um",
            Description = "Dano massivo completamente desbalanceado para nivel 1.",
            Kind = SkillKind.Active,
            Target = SkillTarget.AllEnemies,
            Element = ElementType.Arcane,
            MpCost = 150,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 4.5, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                new EffectOperation { Op = EffectOp.DomainExpand, ScalingStat = StatKind.Mag, Multiplier = 3.0, DurationTurns = 6, Element = ElementType.Arcane }
            ]
        }, requiredLevel: 1);

        // 3) Pilar Diversao: passiva tediosa com 5% de chance
        var unfunIdx = rawTree.FindIndex(n => n.TreeSlot == 0 && n.Skill.Kind == SkillKind.Passive && n.RequiredLevel >= 15);
        var unfunOrig = rawTree[unfunIdx];
        rawTree[unfunIdx] = CloneNodeWith(unfunOrig, new SkillDefinition
        {
            Id = unfunOrig.Skill.Id,
            Name = "Passiva Quase Nunca Ativa",
            Description = "Passiva entediante com apenas 5% de chance.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Holy,
            MpCost = 0,
            AtbCost = 0,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnHit,
                    Chance = 0.05,
                    TriggeredEffects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 0.7, Element = ElementType.Holy }]
                }
            ]
        });

        // 4) Pilar Tematica: Clerigo usando Veneno + marca externa vazada ("Naruto")!
        var themeIdx = rawTree.FindIndex(n => n.TreeSlot == 0 && n.Skill.Kind == SkillKind.Active && n.RequiredLevel >= 20 && n.NodeId != brokenOrig.NodeId);
        var themeOrig = rawTree[themeIdx];
        rawTree[themeIdx] = CloneNodeWith(themeOrig, new SkillDefinition
        {
            Id = themeOrig.Skill.Id,
            Name = "Golpe Naruto Venenoso",
            Description = "Ataque fora do tema sagrado usando veneno proibido e marca externa.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Poison,
            MpCost = 14,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.4, DamageType = DamageType.Magical, Element = ElementType.Poison }]
        });

        var (repaired, report) = SkillTreeVerificationPipeline.VerifyAndRepairCharacterTree(rawTree, birth, spec, seed: 9001);

        Assert.Equal(200, report.TotalNodesTested);
        Assert.True(report.ReplacedCount >= 4, $"Esperado >= 4 substituições, obtido {report.ReplacedCount}.");
        Assert.Contains(report.DetectedAndFixedIssues, i => i.Pillar == "Funcionamento" && i.NodeId == brokenOrig.NodeId);
        Assert.Contains(report.DetectedAndFixedIssues, i => i.Pillar == "Balanceamento" && i.NodeId == unbalOrig.NodeId);
        Assert.Contains(report.DetectedAndFixedIssues, i => i.Pillar == "Diversao" && i.NodeId == unfunOrig.NodeId);
        Assert.Contains(report.DetectedAndFixedIssues, i => i.Pillar == "Tematica" && i.NodeId == themeOrig.NodeId);

        // Todas as 4 skills defeituosas foram substituídas preservando NodeId e Kind (Ativa/Passiva)
        Assert.NotEqual("Prece Quebrada Teste", repaired[brokenIdx].Skill.Name);
        Assert.Equal(SkillKind.Active, repaired[brokenIdx].Skill.Kind);
        Assert.NotEqual("Apocalipse Nivel Um", repaired[unbalIdx].Skill.Name);
        Assert.Equal(SkillKind.Active, repaired[unbalIdx].Skill.Kind);
        Assert.NotEqual("Passiva Quase Nunca Ativa", repaired[unfunIdx].Skill.Name);
        Assert.Equal(SkillKind.Passive, repaired[unfunIdx].Skill.Kind);
        Assert.NotEqual("Golpe Naruto Venenoso", repaired[themeIdx].Skill.Name);
        Assert.Equal(SkillKind.Active, repaired[themeIdx].Skill.Kind);

        // Proporção 60% Passivas / 40% Ativas permanece intacta após reparo!
        Assert.Equal(120, report.FinalPassiveCount);
        Assert.Equal(80, report.FinalActiveCount);
        Assert.Equal(0.60, report.PassiveRatio, 2);

        // Segunda auditoria sobre a árvore já reparada deve passar 100% sem nenhuma substituição!
        var (_, secondPass) = SkillTreeVerificationPipeline.VerifyAndRepairCharacterTree(repaired, birth, spec, seed: 9001);
        Assert.Equal(200, secondPass.PassedFirstTry);
        Assert.Equal(0, secondPass.ReplacedCount);
        Assert.Empty(secondPass.DetectedAndFixedIssues);
    }

    [Fact]
    public void CharacterCreation_RunsPreCreationSkillVerificationAcrossAllClasses()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 55);
            var (player, _) = sim.ConnectPlayer("Auditado", specializedClassId: "feiticeiro");

            Assert.NotNull(db.LastCreationVerificationReport);
            Assert.Equal(UnifiedRadialTreeBuilder.TotalUnifiedNodes, db.LastCreationVerificationReport!.TotalNodesTested);
            Assert.True(db.LastCreationVerificationReport.FinalPassiveCount >= 60);
            Assert.True(db.LastCreationVerificationReport.FinalActiveCount >= 40);
            Assert.NotNull(db.LastDiversityAuditReport);
            Assert.True(db.LastDiversityAuditReport!.Passed);

            // Executa a auditoria completa (incluindo sandbox BtaEngine real) em todas as 36 classes!
            foreach (var cls in classes.All)
            {
                var partner = classes.GetRequired(cls.Id == "clerigo" ? "guerreiro" : "clerigo");
                var raw = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(cls, partner, treeSeed: 2026);
                var (verified, rep) = SkillTreeVerificationPipeline.VerifyAndRepairCharacterTree(raw, cls, partner, seed: 2026);

                Assert.Equal(200, verified.Count);
                Assert.Equal(120, rep.FinalPassiveCount);
                Assert.Equal(80, rep.FinalActiveCount);

                // Após verificação, toda a árvore da classe deve passar 100% limpa em re-auditoria!
                var (_, recheck) = SkillTreeVerificationPipeline.VerifyAndRepairCharacterTree(verified, cls, partner, seed: 2026);
                Assert.Equal(0, recheck.ReplacedCount);
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }
}
