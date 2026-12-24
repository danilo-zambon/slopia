using Slopia.Client.Audio;
using Slopia.Client.UI;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Wave1ComposableCoreTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void PacketCodec_RoundtripsComposablePackets_AndMultiLayerPixelArtVisualSpecWithSound()
    {
        var richVisual = new SkillVisualSpec(
            ProceduralVfxArchetype.SlashArc,
            "#FF3D00",
            "#BF360C",
            "#FFF59D",
            40123,
            FrameCount: 8,
            Scale: 1.25f,
            ProjectileArchetype: ProceduralVfxArchetype.PiercingLance,
            ImpactArchetype: ProceduralVfxArchetype.FlameBurst,
            AreaArchetype: ProceduralVfxArchetype.RunicSeal,
            OutlineColorHex: "#100C18",
            FrameDurationMs: 65,
            CameraShakePx: 4,
            CameraShakeDurationMs: 220,
            Sound: new SkillSoundSpec(ProceduralSkillSfxKind.FlameWave, ProceduralSkillSfxKind.BloodSlash, -2, 8801),
            Layers:
            [
                new SkillVisualLayerSpec(ProceduralVfxArchetype.ExpandingWave, "#FFD54F", DelayMs: 60, DurationMs: 240, ScaleMultiplier: 1.2f, Alpha: 210)
            ]);

        IWirePacket[] packets =
        [
            new SummonCommandIntentPacket(SummonCommandKind.HoldTile, 701UL, new TileCoord(15, 22, -1)),
            new SelectSkillModifierIntentPacket("crimson_wave_slash", "short_chant", 0.85),
            new TriggerRemoteSkillActionIntentPacket("delayed_bomb_seal", 1, new TileCoord(10, 12, 0)),
            new SkillBarOverrideDeltaPacket(501UL, "roulette_scythe_form", true, ["crimson_wave_slash", "umbral_lance_bolt"]),
            new SecondaryMetersDeltaPacket(501UL, [new SecondaryMeterWireEntry("thermal_bipolar", -45, -100, 100)]),
            new PerceptualProjectionDeltaPacket(1, 902UL, 30, [new TileCoord(11, 11, 0), new TileCoord(12, 11, 0)], "future_telegraph"),
            new TileEffectVfxPacket("crimson_wave_slash", richVisual, 14, [new TileCoord(10, 10, 0)])
        ];

        foreach (var pkt in packets)
        {
            var encoded = PacketCodec.Encode(pkt);
            var decoded = PacketCodec.DecodeFrame(encoded);
            Assert.Equal(pkt.Opcode, decoded.Opcode);

            if (decoded is TileEffectVfxPacket dv)
            {
                Assert.Equal(ProceduralVfxArchetype.PiercingLance, dv.Visual.ProjectileArchetype);
                Assert.Equal(ProceduralVfxArchetype.FlameBurst, dv.Visual.ImpactArchetype);
                Assert.Equal(ProceduralVfxArchetype.RunicSeal, dv.Visual.AreaArchetype);
                Assert.Equal((byte)4, dv.Visual.CameraShakePx);
                Assert.NotNull(dv.Visual.Sound);
                Assert.Equal(ProceduralSkillSfxKind.FlameWave, dv.Visual.Sound!.PrimarySfx);
                Assert.Single(dv.Visual.Layers!);
            }
        }
    }

    [Fact]
    public void SchemaValidator_RejectsDuplicateVisualSignatures_AndRegistersMissingMechanicsExplicitly()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);

        var firstSkill = payload.Skills[0];
        var secondSkill = payload.Skills[1] with
        {
            // Mesmo visual (ainda que com Seed diferente) deve ser rejeitado!
            Visual = firstSkill.Visual with { Seed = firstSkill.Visual.Seed + 999 },
            RequestedMechanics = ["non_existent_quantum_paradox_xyz"]
        };

        var mutatedSkills = payload.Skills.ToList();
        mutatedSkills[1] = secondSkill;

        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            mutatedSkills,
            payload.Monsters,
            payload.InnateFragments,
            payload.ConstellationNodes,
            payload.PhenomenonResonances,
            payload.Items,
            payload.HuntZones,
            payload.TerrainMovementRules,
            payload.CombatRules,
            payload.PvpRules,
            payload.ResolutionPriorities,
            payload.SafetyLimits,
            payload.ContextPolicies,
            payload.TerrainReactions);

        Assert.Contains(errors, e => e.Category == "duplicate_visual" && e.ItemId == secondSkill.Id);
        Assert.Contains(errors, e => e.Category == "missing_mechanic" && e.ItemId == secondSkill.Id);
    }

    [Fact]
    public void PixelArtVfxAndSkillSfx_SynthesizePhaseSheetsWithOutline_AndDriveHudCameraShakeAndMeters()
    {
        var spec = new SkillVisualSpec(
            ProceduralVfxArchetype.EnergyBeam,
            "#00E5FF",
            "#1A237E",
            "#FFFFFF",
            77123,
            FrameCount: 6,
            Scale: 1.1f,
            ProjectileArchetype: ProceduralVfxArchetype.PiercingLance,
            ImpactArchetype: ProceduralVfxArchetype.CrystalShards,
            AreaArchetype: ProceduralVfxArchetype.RunicSeal,
            OutlineColorHex: "#14101C",
            FrameDurationMs: 60,
            CameraShakePx: 5,
            CameraShakeDurationMs: 250,
            Sound: new SkillSoundSpec(ProceduralSkillSfxKind.AstralBeam, ProceduralSkillSfxKind.CrystalShatter, 3, 4412),
            Layers: [new SkillVisualLayerSpec(ProceduralVfxArchetype.AuraPulse, "#80D8FF", 40, 200, 1.15f, 200)]);

        var projSheet = ProceduralSkillVfxSynthesizer.SynthesizeProjectileSheet(spec);
        var impSheet = ProceduralSkillVfxSynthesizer.SynthesizeImpactSheet(spec);
        var areaSheet = ProceduralSkillVfxSynthesizer.SynthesizeAreaSheet(spec);

        Assert.Equal(32 * 6, projSheet.Width);
        Assert.Equal(64 * 6, impSheet.Width);
        Assert.Equal(32 * 6, areaSheet.Width);

        // Confirma presença do contorno escuro 1px estilo Tibia (#14101C = 20, 16, 28)
        var hasDarkOutline = false;
        for (var i = 0; i < impSheet.RgbaPixels.Length; i += 4)
        {
            if (impSheet.RgbaPixels[i] == 20 && impSheet.RgbaPixels[i + 1] == 16 && impSheet.RgbaPixels[i + 2] == 28 && impSheet.RgbaPixels[i + 3] == 240)
            {
                hasDarkOutline = true;
                break;
            }
        }
        Assert.True(hasDarkOutline);

        var pcmA = ProceduralSfxSynthesizer.SynthesizeSkillSoundPcm16(spec.Sound!);
        var pcmB = ProceduralSfxSynthesizer.SynthesizeSkillSoundPcm16(spec.Sound!);
        Assert.Equal(pcmA, pcmB);
        Assert.True(pcmA.Length > 500);

        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(101, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 1.0);
        hud.ApplyServerPacket(new TileEffectVfxPacket("pure_arc_lance", spec, 10, [new TileCoord(10, 9, 0)]), 1.0);
        hud.ApplyServerPacket(new SecondaryMetersDeltaPacket(101, [new SecondaryMeterWireEntry("crimson_gauge", 65, 0, 100)]), 1.0);
        hud.TickAnimations(1.05, 0.05);

        Assert.NotEqual(Microsoft.Xna.Framework.Vector2.Zero, hud.CameraShakeOffsetPx);
        Assert.Equal(65, hud.SecondaryMeters["crimson_gauge"].CurrentValue);
    }

    [Fact]
    public void Wave1Runtime_ExecutesPermeationWithWallEjection_BipolarAndIntensityBacklash_CompoundBankruptcy_AndPriorityInterceptors()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());

        // Adiciona skills de teste da Onda 1 usando apenas chaves i18n existentes
        var permeationSkill = new SpatialSkillDefinition(
            "test_solid_permeation",
            "skill.thunder_flash_stride.name",
            "skill.thunder_flash_stride.desc",
            "iron_physique",
            PowerGrade.Grade2,
            SpatialTargetingMode.Self,
            "movement",
            null,
            0,
            false,
            1500,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.AuraPulse, "#118AB2", "#073B4C", "#FFD166", 90101, 5, 1.05f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P05_ForceGravityAndTraversal,
                    ForceTraversal: new ForceGravityTraversalSpec(
                        ForceAndTraversalOpKind.GrantTraversalOrPermeation,
                        TraversalFlags: TraversalModeFlags.SolidPermeation,
                        DurationMs: 1000,
                        EjectionImpulseSqm: 2))
            ]);

        var percentageSkill = new SpatialSkillDefinition(
            "test_percentage_overdrive",
            "skill.titan_gale_smash.name",
            "skill.titan_gale_smash.desc",
            "iron_physique",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "attack",
            null,
            3,
            false,
            1200,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.ExpandingWave, "#06D6A0", "#1B4332", "#FFFFFF", 90102, 6, 1.25f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P03_VitalitySacrificeAndMeters,
                    Vitality: new VitalityAndMeterSpec(
                        VitalityPieceOpKind.IntensityPercentageOutput,
                        DamageLayerKind.Physical,
                        DamageElement.Physical,
                        PotencyMultiplier: 1.5,
                        SafeIntensityThresholdRatio: 0.45,
                        SelfBacklashMultiplier: 0.30))
            ]);

        var compoundLoanSkill = new SpatialSkillDefinition(
            "test_compound_accrual",
            "skill.verdict_chain_contract.name",
            "skill.verdict_chain_contract.desc",
            "vow_weaver",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "attack",
            null,
            4,
            false,
            1200,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#F77F00", "#003049", "#FCBF49", 90103, 7, 1.15f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P04_MarkAccrualAndDelayedPayload,
                    MarkAccrual: new MarkAndAccrualSpec(
                        "compound_debt_mark",
                        MarkAnchorKind.Actor,
                        MarkDetonationKind.ThresholdCompoundBankruptcy,
                        DurationMs: 12000,
                        DelayOrIntervalMs: 500,
                        CompoundInterestRate: 0.60)),
                new ComposableSkillPiece(
                    ComposablePieceKind.P06_InterceptorNullifierAndAdaptation,
                    Interceptor: new InterceptorNullifierAdaptSpec(InterceptorModeKind.MutualDamageToCounterLedger))
            ]);

        var perceptionSeverSkill = new SpatialSkillDefinition(
            "test_perception_sever",
            "skill.pure_arc_lance.name",
            "skill.pure_arc_lance.desc",
            "astral_lexicon",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "attack",
            null,
            4,
            false,
            1200,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#EF476F", "#2B2D42", "#EDF2F4", 90104, 5, 1.18f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P06_InterceptorNullifierAndAdaptation,
                    Interceptor: new InterceptorNullifierAdaptSpec(
                        InterceptorModeKind.PerceptionRuleSever,
                        PerceptionCuttableDefenseTags: ["cloth", "flesh"])),
                new ComposableSkillPiece(
                    ComposablePieceKind.P03_VitalitySacrificeAndMeters,
                    Vitality: new VitalityAndMeterSpec(VitalityPieceOpKind.LayeredDamage, DamageLayerKind.Physical, DamageElement.Astral, 2.0))
            ]);

        var extPayload = basePayload with
        {
            Skills = [.. basePayload.Skills, permeationSkill, percentageSkill, compoundLoanSkill, perceptionSeverSkill]
        };

        var content = ContentBundleCompiler.BuildImmutableSnapshot(extPayload, "wave1hash", 1);
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 12345);
        loop.PvpFeatureFlagOverride = true;

        // Coloca parede sólida em (10, 9, 0)
        loop.Grid.SetTerrain(new TileCoord(10, 9, 0), TerrainTileKind.StoneWall);

        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "c1",
            Name = "Hero",
            Hp = 300,
            MaxHp = 300,
            PrimaryResource = 250,
            MaxPrimaryResource = 250,
            BaseAttackPower = 40
        };
        var rival = new LiveActorState
        {
            EntityId = 2,
            CharacterId = "c2",
            Name = "Rival",
            Hp = 400,
            MaxHp = 400,
            PrimaryResource = 45,
            MaxPrimaryResource = 45,
            BaseAttackPower = 30,
            BaseDefense = 80,
            ShieldHp = 200,
            ShieldUntilTick = 9999,
            InnateDefenseMaterialTag = "cloth"
        };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(rival, new TileCoord(12, 10, 0)));

        // 1) Permeação Sólida: atravessa parede StoneWall em (10,9,0) e ao expirar dentro da parede ejeta para tile livre com bônus cinético!
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_solid_permeation", GridDirection.North, 0, null));
        loop.StepSingleTick();
        loop.EnqueueIntent(1, new MoveStepIntentPacket(GridDirection.North, 1));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(10, 9, 0), loop.Grid.GetEntity(1)!.Position); // Dentro da parede sólida!

        for (var t = 0; t < 22; t++)
            loop.StepSingleTick();

        var ejectedPos = loop.Grid.GetEntity(1)!.Position;
        Assert.NotEqual(new TileCoord(10, 9, 0), ejectedPos); // Ejetado deterministicamente para fora da parede!
        Assert.Equal(1.65, hero.NextStrikeEjectionBonusMultiplier);

        // 2) Corte pela Percepção: ignora o ShieldHp=200 e BaseDefense=80 de "cloth", mas seria bloqueado por SpatialBarrier!
        // Note: hero foi ejetado para (10,7,0), a 3 sqm de rival (12,10,0) -> dentro do RangeSqm=4!
        var hpBeforeSever = rival.Hp;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_perception_sever", GridDirection.East, 2, null));
        for (var t = 0; t < 42; t++) // Aguarda exaustão de 2000ms (40 ticks) do grupo "attack"
            loop.StepSingleTick();
        Assert.True(rival.Hp < hpBeforeSever);
        Assert.Equal(200, rival.ShieldHp); // O escudo convencional foi atravessado diretamente pelo corte de percepção!

        // 3) Poder por Porcentagem (100%): causa impacto massivo no alvo + auto-dano nos membros do próprio usuário (>45% limiar seguro)
        var heroHpBefore100 = hero.Hp;
        loop.EnqueueIntent(1, new SelectSkillModifierIntentPacket("test_percentage_overdrive", string.Empty, 1.00));
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_percentage_overdrive", GridDirection.East, 2, null));
        for (var t = 0; t < 42; t++) // Aguarda exaustão de 2000ms (40 ticks)
            loop.StepSingleTick();
        Assert.True(hero.Hp < heroHpBefore100); // Sofreu backlash de 100%!

        // 4) Contador de Juros Compostos & Falência: golpes não ferem HP real durante a dívida e os juros disparam Falência desligando skills!
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_compound_accrual", GridDirection.East, 2, null));
        for (var t = 0; t < 60; t++)
            loop.StepSingleTick();

        Assert.True(rival.PowerNullifiedUntilTick > loop.CurrentTick);
        Assert.Equal(0, rival.PrimaryResource);
    }
}
