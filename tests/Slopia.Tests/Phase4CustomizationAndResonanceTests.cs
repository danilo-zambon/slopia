using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase4CustomizationAndResonanceTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void CharacterInnateSynthesis_ProducesHighDiversityEvenWithIdenticalDualPowerSources()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var distinctBuilds = new HashSet<string>(StringComparer.Ordinal);

        // 40 personagens com EXATAMENTE as mesmas 2 Fontes de Poder geram combinações mecânicas e visuais amplamente distintas
        for (var i = 0; i < 40; i++)
        {
            var innate = CharacterCustomizationEngine.SynthesizeInnate(
                "umbral_vessel",
                "breath_cadence",
                characterSalt: $"player_unique_salt_{i}",
                characterLevel: 1,
                content);

            distinctBuilds.Add($"{innate.CoreFragmentId}|{innate.TriggerFragmentId}|{innate.PayoffFragmentId}|{innate.MaxStacks}");
        }

        Assert.True(distinctBuilds.Count >= 25, $"Diversidade combinatória insuficiente: {distinctBuilds.Count}/40.");
    }

    [Fact]
    public void ConstellationProgression_EnforcesSourceAffinity_ParentLinks_AwakeningMilestones_AndAtomicRespec()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        ConstellationNodeDefinition[] extraNodes =
        [
            new("spirit_r1", "constellation.breath_r1.name", "constellation.breath_r1.desc", 1, "spirit_blade", false, ["core_origin"], 2, 1, 1, null, 10, 10, 2),
            new("breath_r2", "constellation.breath_r1.name", "constellation.breath_r1.desc", 2, "breath_cadence", false, ["breath_r1"], 10, 1, 1, null, 20, 15, 4),
            new("umbral_r2", "constellation.umbral_r1.name", "constellation.umbral_r1.desc", 2, "umbral_vessel", false, ["umbral_r1"], 10, 1, 1, null, 20, 15, 4),
            new("bridge_umbral_breath", "constellation.umbral_r1.name", "constellation.umbral_r1.desc", 3, null, true, ["umbral_r2", "breath_r2"], 30, 1, 2, null, 30, 20, 6),
            new("apex_sovereign_domain", "constellation.lexicon_r1.name", "constellation.lexicon_r1.desc", 4, null, false, ["bridge_umbral_breath"], 60, 2, 3, "infinito_dominio_vazio", 50, 40, 10)
        ];
        var content = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { ConstellationNodes = [.. (basePayload.ConstellationNodes ?? []), .. extraNodes] },
            "phase4_constellation_test", 1);
        var unlocked = new HashSet<string>(StringComparer.Ordinal) { "core_origin" };

        // 1. Não pode desbloquear nó de Fonte não possuída pelo personagem (spirit_blade quando é umbral_vessel + breath_cadence)
        Assert.False(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "spirit_r1", 10, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));

        // 2. Desbloqueia rota Solar R1 -> R2 e Umbral R1 -> R2
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "breath_r1", 5, "umbral_vessel", "breath_cadence", 5, unlocked, content, out var c1, out _));
        Assert.Equal((byte)1, c1);
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "breath_r2", 12, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "umbral_r1", 12, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "umbral_r2", 12, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));

        // 3. Ponte do Anel 3 exige Nv.30 (Despertar 30): falha no Nv.25, passa no Nv.30!
        Assert.False(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "bridge_umbral_breath", 25, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "bridge_umbral_breath", 30, "umbral_vessel", "breath_cadence", 5, unlocked, content, out _, out _));

        // 4. Ápice de 2 pontos exige Despertar Nv.60 e 2 pontos disponíveis
        Assert.False(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "apex_sovereign_domain", 60, "umbral_vessel", "breath_cadence", availableSkillPoints: 1, unlocked, content, out _, out _));
        Assert.True(CharacterCustomizationEngine.TryUnlockConstellationNode(
            "apex_sovereign_domain", 60, "umbral_vessel", "breath_cadence", availableSkillPoints: 2, unlocked, content, out var apexCost, out _));
        Assert.Equal((byte)2, apexCost);

        var stats = CharacterCustomizationEngine.ComputeConstellationBonuses(unlocked, content);
        Assert.Equal(7, stats.SpentPoints);
        Assert.Contains("infinito_dominio_vazio", stats.GrantedSkillIds);

        // 5. Respec devolve 100% dos 7 pontos gastos mantendo apenas o Anel 0 gratuito
        var refunded = CharacterCustomizationEngine.RespecConstellation(unlocked, content);
        Assert.Equal(7, refunded);
        Assert.Single(unlocked, "core_origin");
    }

    [Fact]
    public void RealtimeWorldLoop_ExecutesPvpInnateMysteryRevelation_AndOpenWorldCooperativePhenomenonResonance()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 777);

        var innateGravity = new SynthesizedCharacterInnate(
            "sigA", "umbral_vessel", "breath_cadence",
            "core_gravity_horizon", "trig_mark_hunter", "pay_vector_collapse",
            PowerGrade.Grade2, PhenomenonKind.Gravity, PhenomenonKind.Gravity, 5, 30,
            new SkillVisualSpec(ProceduralVfxArchetype.GravityVortex, "#7C4DFF", "#311B92", "#EA80FC", 1));

        var innateSever = new SynthesizedCharacterInnate(
            "sigB", "spirit_blade", "breath_cadence",
            "core_sever_edge", "trig_execution_window", "pay_sever_rupture",
            PowerGrade.Grade2, PhenomenonKind.Sever, PhenomenonKind.Sever, 5, 30,
            new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#ECEFF1", "#455A64", "#FF5252", 2));

        var allyA = new LiveActorState { EntityId = 1, CharacterId = "a", Name = "AllyA", Innate = innateGravity, PrimaryResource = 200, MaxPrimaryResource = 200 };
        var allyB = new LiveActorState { EntityId = 2, CharacterId = "b", Name = "AllyB", Innate = innateSever, PrimaryResource = 200, MaxPrimaryResource = 200 };
        var boss = new LiveActorState { EntityId = 99, CharacterId = "boss", Name = "Boss", IsMonster = true, Hp = 1200, MaxHp = 1200 };

        Assert.True(loop.TrySpawnActor(allyA, new TileCoord(10, 11, 0)));
        Assert.True(loop.TrySpawnActor(allyB, new TileCoord(11, 12, 0)));
        Assert.True(loop.TrySpawnActor(boss, new TileCoord(11, 11, 0)));

        // Antes de qualquer habilidade, AllyB vê a Individualidade de AllyA como "???" (Hidden)
        Assert.Equal(PvpRevealStage.Hidden, loop.GetPvpRevealStageForObserver(allyA.EntityId, allyB.EntityId));
        Assert.Equal("???", CharacterCustomizationEngine.FormatInnateForPvpObserver(innateGravity, PvpRevealStage.Hidden, false, content.Glossary));

        // 1. AllyA atinge o Boss plantando semente de Gravidade e avançando revelação observada por AllyB!
        loop.EnqueueIntent(allyA.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, boss.EntityId, null));
        _ = loop.StepSingleTick();

        Assert.Equal(PvpRevealStage.PhenomenonKnown, loop.GetPvpRevealStageForObserver(allyA.EntityId, allyB.EntityId));
        Assert.True(boss.ActivePhenomenonSeeds.ContainsKey(PhenomenonKind.Gravity));

        // 2. AllyB atinge o mesmo Boss com fenômeno Sever -> Dispara Ressonância Cooperativa "dimensional_rift" (dano bônus + escudo para ambos)!
        var bossHpBeforeResonance = boss.Hp;
        loop.EnqueueIntent(allyB.EntityId, new UseSkillIntentPacket("divergente_impacto_duplo", GridDirection.North, boss.EntityId, null));
        var events = loop.StepSingleTick();

        Assert.False(boss.ActivePhenomenonSeeds.ContainsKey(PhenomenonKind.Gravity)); // Semente consumida na reação!
        Assert.True(boss.Hp < bossHpBeforeResonance);
        Assert.True(allyA.ShieldHp >= 35);
        Assert.True(allyB.ShieldHp >= 35);
        Assert.Contains(events, e => e.Packet is TileEffectVfxPacket vfx && vfx.SkillId == "dimensional_rift");
    }
}
