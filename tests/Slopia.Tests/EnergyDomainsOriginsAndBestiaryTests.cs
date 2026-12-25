using ApprovalStudio;
using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class EnergyDomainsOriginsAndBestiaryTests
{
    private static string ResolveDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "balance", "energy_combat_systems.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Diretório 'data/' não encontrado.");
    }

    [Fact]
    public void Phase1_Energy_ReverseHeal_SpecialCrit_AndZone_WorkInRuntimeAndSimulator()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var clerigo = content.Vocations["clerigo"];

        // 1. Simulador 20 Hz valida Energia, Cura Reversa, Faísca Negra e Zona em segundos
        var simReport = HeadlessCombatSimulator.SimulateEnergyCombatSystems(content.EnergyCombatSystems, clerigo, durationSeconds: 180, seed: 777UL);
        Assert.True(simReport.Passed);
        Assert.True(simReport.SpecialCritsTriggered > 0);
        Assert.True(simReport.ZoneActiveSeconds > 0);
        Assert.True(simReport.ReverseHealsExecuted > 0);

        // 2. Runtime autoritativo: Aprimoramento Corporal, Cura Reversa (nunca revive) e Exaustão
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 12345UL);

        var healer = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_clerigo",
            Name = "ClerigoTest",
            VocationId = "clerigo",
            Level = 25,
            Hp = 120,
            MaxHp = 300,
            PrimaryResource = 150,
            MaxPrimaryResource = 150,
            EnergyOutput = 30,
            EnergyControl = 35
        };
        var deadAlly = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_dead",
            Name = "FallenAlly",
            Hp = 0,
            MaxHp = 200
        };

        loop.TrySpawnActor(healer, new TileCoord(12, 10, 0));
        loop.TrySpawnActor(deadAlly, new TileCoord(13, 10, 0));

        // Cura Reversa JAMAIS revive alvo morto
        Assert.False(loop.TryCastReverseHeal(healer, deadAlly.EntityId, content));
        Assert.Equal(0, deadAlly.Hp);

        // Cura Reversa funciona em alvo vivo com Controle suficiente
        Assert.True(loop.TryCastReverseHeal(healer, healer.EntityId, content));
        Assert.True(healer.Hp > 120);

        // Em recarga, falha imediatamente
        Assert.False(loop.TryCastReverseHeal(healer, healer.EntityId, content));

        // Aprimoramento Corporal ativa e drena energia
        Assert.True(loop.TryToggleBodyReinforcement(healer, true, content));
        Assert.True(healer.BodyReinforcementActive);

        // Chance base do crítico especial está em 1%..3% e cresce em sequência até o teto
        var baseChance = loop.ComputeSpecialCritChance(healer, content);
        Assert.InRange(baseChance, 0.01, 0.03);
        healer.SpecialCritStreak = 3;
        healer.SpecialCritChainUntilTick = loop.CurrentTick + 100;
        var streakChance = loop.ComputeSpecialCritChance(healer, content);
        Assert.True(streakChance > baseChance);
        Assert.True(streakChance <= content.EnergyCombatSystems.SpecialCrit.MaxChanceCap);
    }

    [Fact]
    public void Phase2_DomainEvolutionIII_Burnout_Countermeasures_AndBindingVows_Enforced()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());

        // Simulador 20 Hz para Domínio e Votos
        var sim = HeadlessCombatSimulator.SimulateDomainAndVows(content.DomainAndVows);
        Assert.True(sim.Passed);

        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 999UL);

        var novice = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_novice",
            Name = "Novice",
            Level = 5,
            ExplicitEvolutionStage = 2,
            Hp = 200,
            MaxHp = 200,
            PrimaryResource = 150,
            MaxPrimaryResource = 150
        };
        var master = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_master",
            Name = "Master",
            Level = 30,
            ExplicitEvolutionStage = 3,
            Hp = 400,
            MaxHp = 400,
            PrimaryResource = 200,
            MaxPrimaryResource = 200
        };

        loop.TrySpawnActor(novice, new TileCoord(12, 10, 0));
        loop.TrySpawnActor(master, new TileCoord(14, 10, 0));

        // Evolução II não pode expandir Domínio; Evolução III pode
        Assert.False(loop.CanCastSpatialDomain(novice, content));
        Assert.True(loop.CanCastSpatialDomain(master, content));

        // Queima temporária bloqueia Domínio e skills de árvore temporariamente
        loop.TriggerPostDomainBurnout(master, content, null);
        Assert.True(master.IsIndividualityBurnedOut(loop.CurrentTick));
        Assert.False(loop.CanCastSpatialDomain(master, content));

        // Contramedida de Domínio (Domínio Simples) ativa com custo de energia
        Assert.True(loop.TryActivateDomainCountermeasure(novice, DomainCountermeasureKind.SimpleDomain, content));
        Assert.Equal(DomainCountermeasureKind.SimpleDomain, novice.ActiveDomainCountermeasure);

        // Votos Vinculantes: orçamento, slots e penalidade por quebra
        Assert.True(loop.TryBindCatalogVow(novice, "vow_action_no_retreat", content));     // 3 pts
        Assert.True(loop.TryBindCatalogVow(novice, "vow_time_overtime_seal", content));    // 4 pts (total 7)
        Assert.True(loop.TryBindCatalogVow(novice, "vow_info_reveal_technique", content)); // 2 pts (total 9, 3 slots cheios)
        Assert.False(loop.TryBindCatalogVow(novice, "vow_condition_stationary_focus", content)); // 4º slot bloqueado!

        var boostedMult = loop.GetActiveCatalogVowDamageMultiplier(novice, content);
        Assert.True(boostedMult > 1.30);

        // Quebrar voto aplica penalidade severa e bloqueia novos votos durante a penalidade
        Assert.True(loop.BreakCatalogVow(novice, "vow_action_no_retreat", content));
        Assert.True(novice.IsUnderVowBreakPenalty(loop.CurrentTick));
        Assert.True(loop.GetActiveCatalogVowDamageMultiplier(novice, content) < 1.0);
        Assert.False(loop.TryBindCatalogVow(novice, "vow_condition_stationary_focus", content));
    }

    [Fact]
    public void Phase3_Origins80_14_4_2_CelestialRestrictionPhysicalOnly_10Clans_Grades_AndVeilsOnlyRaidOrExam()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        Assert.Equal(10, content.OriginsAndClans.Clans.Count);

        // Distribuição estatística das Origens (10.000 sorteios determinísticos)
        var rng = new DeterministicRng(20261225UL);
        var counts = new Dictionary<CharacterOriginKind, int>();
        for (var i = 0; i < 10_000; i++)
        {
            var o = SixPathTreeEngine.RollCharacterOriginDeterministic(content.OriginsAndClans, rng);
            counts[o] = counts.GetValueOrDefault(o) + 1;
        }
        Assert.InRange(counts[CharacterOriginKind.Common], 7800, 8200);
        Assert.InRange(counts[CharacterOriginKind.Clan], 1250, 1550);
        Assert.InRange(counts[CharacterOriginKind.Vessel], 320, 480);
        Assert.InRange(counts[CharacterOriginKind.CelestialRestriction], 140, 260);

        // Restrição Celeste recebe APENAS individualidades físicas e 0 energia
        var physInds = SixPathTreeEngine.RollIndividualitiesForOrigin(CharacterOriginKind.CelestialRestriction, 4, content, rng);
        Assert.True(physInds.Count >= 2);
        Assert.All(physInds, id => Assert.True(SixPathTreeEngine.IsPhysicalIndividuality(content.Individualities[id])));

        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 555UL);
        var restricted = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_celestial",
            Name = "ZeroEnergy",
            Hp = 200,
            MaxHp = 200,
            PrimaryResource = 100,
            MaxPrimaryResource = 100,
            BaseAttackPower = 20
        };
        loop.ApplyCharacterOriginAndClan(restricted, CharacterOriginKind.CelestialRestriction, null, content);
        Assert.Equal(0, restricted.MaxPrimaryResource);
        Assert.Equal(0, restricted.PrimaryResource);
        Assert.True(restricted.BaseAttackPower >= 30);

        // Véus valem APENAS para Raids e Exames de Promoção
        var veilManager = new VeilInstanceManager(store);
        var examVeil = veilManager.TryCreateVeil(VeilScopeKind.PromotionExam, "exam_veil_grade3", ["chr_celestial"]);
        Assert.True(examVeil.Created);
        var raidVeil = veilManager.TryCreateVeil(VeilScopeKind.Raid, "raid_citadel_of_despair", ["chr_celestial"]);
        Assert.True(raidVeil.Created);
        var invalidVeil = veilManager.TryCreateVeil((VeilScopeKind)99, "open_world_dungeon", ["chr_celestial"]);
        Assert.False(invalidVeil.Created);
    }

    [Fact]
    public void Phase4_And_Phase5_CursesExorciseAbsorbPermanentLoss_AdaptiveBoss_Bestiary_PublicProfile_AndHud()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 888UL);

        var player = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_exorcist",
            Name = "ExorcistOne",
            Level = 30,
            Hp = 400,
            MaxHp = 400,
            PrimaryResource = 150,
            MaxPrimaryResource = 150
        };
        loop.ApplyCharacterOriginAndClan(player, CharacterOriginKind.Clan, "cla_kurogane", content);

        var boss = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "boss_archon",
            Name = "AbyssalArchon",
            IsMonster = true,
            IsBoss = true,
            MonsterTemplateId = "abyssal_archon_boss",
            Hp = 5000,
            MaxHp = 5000
        };

        // 1. Exorcismo e Fragmentos de Boss + Bestiário
        Assert.True(loop.TryDisposeDefeatedCurse(player, "abyssal_archon_boss", CurseDispositionKind.Exorcise, content));
        Assert.True(player.BossFragments >= 2);
        Assert.True(loop.GetBestiaryBonusDamageMultiplier(player, boss, content) > 1.0);

        // 2. Absorção de Maldições respeita limite e possui perda definitiva
        var cap = loop.GetMaxAbsorbedCursesForActor(player, content);
        for (var i = 0; i < cap; i++)
            Assert.True(loop.TryDisposeDefeatedCurse(player, "feral_stalker", CurseDispositionKind.Absorb, content));
        Assert.False(loop.TryDisposeDefeatedCurse(player, "feral_stalker", CurseDispositionKind.Absorb, content)); // limite atingido!

        var firstCurseId = player.AbsorbedCurses[0].CurseInstanceId;
        Assert.True(loop.LoseAbsorbedCursePermanently(player, firstCurseId));
        Assert.Equal(cap - 1, player.AbsorbedCurses.Count);

        // 3. Boss Adaptativo acumula resistência crescente a repetições com teto configurável
        var mult1 = loop.ComputeAndAdvanceAdaptiveBossMultiplier(boss, "skill:crimson_wave_slash", content);
        var mult2 = loop.ComputeAndAdvanceAdaptiveBossMultiplier(boss, "skill:crimson_wave_slash", content);
        var mult3 = loop.ComputeAndAdvanceAdaptiveBossMultiplier(boss, "skill:crimson_wave_slash", content);
        Assert.Equal(1.0, mult1);
        Assert.True(mult2 < mult1 && mult3 < mult2);

        double lastMult = mult3;
        for (var i = 0; i < 15; i++)
            lastMult = loop.ComputeAndAdvanceAdaptiveBossMultiplier(boss, "skill:crimson_wave_slash", content);
        var expectedFloor = 1.0 - content.CursesAndBestiary.AdaptiveBossRules.MaxAdaptiveResistanceCap;
        Assert.InRange(lastMult, expectedFloor - 0.001, expectedFloor + 0.001);

        // 4. Registro Público expõe Grau, Clã e apenas técnicas reveladas
        loop.RevealTechniqueInPublicProfile(player, "crimson_wave_slash");
        var profile = loop.GetPublicCharacterProfile(player, content);
        Assert.Equal("cla_kurogane", profile.ClanId);
        Assert.Contains("crimson_wave_slash", profile.RevealedTechniqueIds);

        // 5. Interface do Cliente: Aura de Energia, Ícones e Tela de Despertar
        var hud = new TibiaClientHudState(content);
        hud.UpdateEnergyCombatHudState(CharacterOriginKind.Clan, 120, 150, bodyReinforcementActive: true, inZoneState: true,
            isEnergyExhausted: false, isIndividualityBurnedOut: false, DomainCountermeasureKind.SimpleDomain, activeVowCount: 2);
        Assert.True(hud.EnergyAura.Visible);
        Assert.True(hud.EnergyAura.InZoneState);
        Assert.Contains("icon_zone_state", hud.ActiveStatusIcons);
        Assert.Contains("icon_binding_vow", hud.ActiveStatusIcons);

        hud.UpdateEnergyCombatHudState(CharacterOriginKind.CelestialRestriction, 0, 0, false, false, false, false, DomainCountermeasureKind.None, 0);
        Assert.False(hud.EnergyAura.Visible);

        hud.OpenAwakeningScreen(CharacterOriginKind.Clan, "cla_kurogane", PowerGrade.Grade4, ["ind_veia_infinita"], 112, 20, 20);
        Assert.NotNull(hud.AwakeningScreen);
        Assert.True(hud.AwakeningScreen!.IsOpen);
        Assert.Equal("Clã Kurogane", hud.AwakeningScreen.ClanName);

        // 6. Validação completa dos 4 portões + 0 vazamentos de IP no catálogo inteiro
        var payload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
        var report = ApprovalPipeline.AuditPayload(payload);
        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.True(report.IsApproved);
    }
}
