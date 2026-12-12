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
    public void RareSkills_MythicsAreTrulyScarceCanBeZeroAndAreMuchStronger()
    {
        var catalog = ClassCatalog.LoadDefault();
        var alquimista = catalog.GetRequired("alquimista");
        var espadachim = catalog.GetRequired("espadachim_espiritual");

        var charsWithZeroMythics = 0;
        var charsWithAtLeastOneMythic = 0;
        var commonPowers = new List<int>();
        var mythicPowers = new List<int>();

        for (var seed = 1; seed <= 120; seed++)
        {
            var tree = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(alquimista, espadachim, treeSeed: seed * 7919);
            var mythics = tree.Where(n => n.Rarity == SkillRarity.Mitica).ToList();
            if (mythics.Count == 0) charsWithZeroMythics++;
            else charsWithAtLeastOneMythic++;

            commonPowers.AddRange(tree.Where(n => n.Rarity == SkillRarity.Comum).Select(n => n.PowerRating));
            mythicPowers.AddRange(mythics.Select(n => n.PowerRating));
        }

        Assert.True(charsWithZeroMythics > 0, "Habilidades Míticas devem ser tão raras que vários personagens têm 0 Míticas!");
        Assert.True(charsWithAtLeastOneMythic > 0, "Deve ser possível (ainda que raro) encontrar Míticas!");
        Assert.True(mythicPowers.Average() > commonPowers.Average() * 4.0, "Míticas devem ser drasticamente mais fortes que Comuns!");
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
            for (var t = 0; t < 35; t++)
            {
                var tickOut = sim.StepTick();
                var latest = tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().LastOrDefault();
                if (latest is not null) snap = latest;
            }

            Assert.NotNull(snap);
            Assert.NotNull(snap.ViewportTileRows);
            Assert.True(snap.ViewportOriginX < -400 && snap.ViewportOriginY < -400);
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
}
