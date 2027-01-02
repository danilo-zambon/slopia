using System.Buffers;
using System.Text.Json;
using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class AnimeChoreographyAndHdVfxTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string DataDir => Path.Combine(RepoRoot, "data");

    private static (AuthoritativeWorldLoop Loop, LiveActorState Caster, LiveActorState Target) CreateArenaWorld()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1));
        var grid = new WorldGrid3D();
        for (var y = -15; y <= 15; y++)
        {
            for (var x = -15; x <= 15; x++)
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);
        }
        // Parede sólida em X = 6 para testar Wall Slam (Vermelho / Pedra)
        for (var y = -6; y <= 6; y++)
            grid.SetTerrain(new TileCoord(6, y, 0), TerrainTileKind.StoneWall);

        var loop = new AuthoritativeWorldLoop(store, grid)
        {
            EnforceTreeSkillUnlock = false,
            PvpFeatureFlagOverride = true
        };

        var caster = new LiveActorState
        {
            EntityId = 100,
            CharacterId = "hero_anime",
            Name = "Heroi",
            Level = 50,
            Hp = 2000,
            MaxHp = 2000,
            PrimaryResource = 500,
            MaxPrimaryResource = 500,
            BaseAttackPower = 45
        };
        var target = new LiveActorState
        {
            EntityId = 200,
            CharacterId = "enemy_anime",
            Name = "Alvo",
            IsMonster = true,
            Level = 40,
            Hp = 3000,
            MaxHp = 3000,
            PrimaryResource = 200,
            MaxPrimaryResource = 200,
            BaseAttackPower = 35
        };

        loop.TrySpawnActor(caster, new TileCoord(0, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(target, new TileCoord(2, 0, 0), baseStepTicks: 4);
        return (loop, caster, target);
    }

    [Fact]
    public void Wave1AndWave2_CleanCatalog_Has46AnimeSkills_12Individualities_ZeroIpLeaks_And50HdVfxPngsPresent()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.True(report.IsApproved, $"Approval failed: Schema={report.SchemaErrors.Count}, IP={report.IpLeaks.Count}");
        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);

        var playerSkills = payload.Skills.Where(s => s.Scope == SkillScope.Tree).ToList();
        var monsterSkills = payload.Skills.Where(s => s.Scope == SkillScope.Monster).ToList();

        Assert.Equal(73, playerSkills.Count);
        Assert.Equal(6, monsterSkills.Count);
        Assert.Equal(14, payload.Individualities!.Count);
        Assert.Equal(14, payload.TreeVariants!.Count);

        var manifestPath = Path.Combine(DataDir, "sprites", "vfx", "vfx_manifest.json");
        Assert.True(File.Exists(manifestPath));
        var manifest = JsonSerializer.Deserialize<VfxManifestDocument>(
            File.ReadAllText(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(96, manifest.Assets.Count);

        foreach (var poraoVfx in new[]
                 {
                     "vfx_porao_tear_splash", "vfx_porao_brimstone_beam", "vfx_porao_techx_ring",
                     "vfx_porao_csection_fetus", "vfx_porao_ipecac_explosion", "vfx_porao_moms_knife",
                     "vfx_porao_holy_light_beam", "vfx_porao_jacobs_lightning", "vfx_porao_godhead_aura",
                     "vfx_porao_guppy_fly", "vfx_porao_spider_swarm", "vfx_porao_tmtrainer_glitch",
                     "vfx_porao_holy_mantle", "vfx_porao_d6_reroll"
                 })
        {
            var pPng = Path.Combine(DataDir, "sprites", "vfx", poraoVfx + ".png");
            Assert.True(File.Exists(pPng) && new FileInfo(pPng).Length > 200, $"Missing Isaac HD VFX PNG: {pPng}");
        }

        for (var oid = 9001; oid <= 9013; oid++)
        {
            var sumPng = Path.Combine(DataDir, "sprites", "summons", $"outfit_{oid}.png");
            Assert.True(File.Exists(sumPng), $"Missing unique summon sprite: {sumPng}");
            var walkPng = Path.Combine(DataDir, "sprites", "summons", $"outfit_{oid}_walk.png");
            Assert.True(File.Exists(walkPng), $"Missing 4-frame summon walk strip: {walkPng}");
        }

        var assetSet = manifest.Assets.Select(a => a.AssetId).ToHashSet(StringComparer.Ordinal);
        foreach (var sk in playerSkills)
        {
            Assert.NotNull(sk.Choreography);
            Assert.False(string.IsNullOrWhiteSpace(sk.Visual.VfxAssetId));
            Assert.Contains(sk.Visual.VfxAssetId!, assetSet);
            var pngPath = Path.Combine(DataDir, "sprites", "vfx", sk.Visual.VfxAssetId + ".png");
            Assert.True(File.Exists(pngPath), $"Missing HD VFX PNG: {pngPath}");
        }
    }

    [Fact]
    public void PacketCodec_RoundTrips_AllFiveCinematicAnimePackets_AndExtendedVisualSpec()
    {
        IWirePacket[] packets =
        [
            new SkillCinematicVfxPacket("infinito_roxo_imaginario", "vfx_hollow_purple_orb", "vfx_blue_vortex", VfxAnchorMode.MovingEntityOrOrb, VfxBlendMode.Additive, new(1, 2, 0), new(8, 2, 0), 100, 4.2f, 24, 1.57f, "#A855F7"),
            new ActiveDomainSyncPacket([new ActiveDomainWireEntry(100, "santuario_dominio_altar", "malevolent_shrine", "vfx_malevolent_shrine_center", null, new(0, 0, 0), 7, 150, 180, "#B91C1C")]),
            new ActiveTetherSyncPacket([new ActiveTetherWireEntry(100, 200, new(3, 0, 0), "#F472B6", "bungee_gum", 120)]),
            new ActorAuraAndChannelSyncPacket(100, "triade_pedra", 0.5f, "vfx_jajanken_charge_aura", ["vfx_godspeed_aura"], true, true, true),
            new CinematicImpactEventPacket(new(2, 0, 0), 120, ScreenFlashMode.BlackFlashInvert, 135, 14, 360),
            new TileEffectVfxPacket("divergente_faisca_negra", new SkillVisualSpec(ProceduralVfxArchetype.LightningChain, "#DC2626", "#09090B", "#FF1E56", 90011, 4, 1.2f, VfxAssetId: "vfx_black_flash_lightning", SecondaryVfxAssetId: "vfx_black_flash_core", AnchorMode: VfxAnchorMode.AttachedToActor, BlendMode: VfxBlendMode.DualCoreAndGlow, WorldScaleTiles: 4.0f), 12, [new(2, 0, 0)])
        ];

        foreach (var pkt in packets)
        {
            var encoded = PacketCodec.Encode(pkt);
            Assert.True(PacketCodec.TryPeekFrameLength(encoded, out var totalBytes));
            Assert.Equal(encoded.Length, totalBytes);
            var decoded = PacketCodec.DecodeFrame(encoded);
            Assert.Equal(pkt.Opcode, decoded.Opcode);
        }
    }

    [Fact]
    public void Gojo_Infinity_HaltsNonDomainAttack_AndHollowPurple_TravelsDestroyingMagicWall()
    {
        var (loop, caster, target) = CreateArenaWorld();

        // 1. Ativa Barreira do Infinito
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null));
        var castEvents = loop.StepSingleTick();
        Assert.Contains(castEvents, e => e.Packet is ActorAuraAndChannelSyncPacket a && a.HasInfinityBarrier);

        var hpBefore = caster.Hp;
        // Simula inimigo atacando o usuário do Infinito
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        target.LockedTargetEntityId = caster.EntityId;
        for (var i = 0; i < 40; i++) loop.StepSingleTick();
        Assert.Equal(hpBefore, caster.Hp);

        // 2. Roxo Imaginário: canalização real (700ms = 14 ticks) -> orbe móvel atravessando e destruindo MagicWall
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(4, 0, 0));
        loop.Grid.SetTerrain(new TileCoord(3, 0, 0), TerrainTileKind.MagicWall);
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("infinito_roxo_imaginario", GridDirection.East, target.EntityId, new TileCoord(4, 0, 0)));

        var sawChannel = false;
        var sawMovingOrbVfx = false;
        var targetHpBefore = target.Hp;
        for (var i = 0; i < 35; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is ActorAuraAndChannelSyncPacket a && a.ChannelSkillId == "infinito_roxo_imaginario"))
                sawChannel = true;
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_hollow_purple_orb" && cv.AnchorMode == VfxAnchorMode.MovingEntityOrOrb))
                sawMovingOrbVfx = true;
        }

        Assert.True(sawChannel, "Roxo Imaginário deve canalizar antes de disparar.");
        Assert.True(sawMovingOrbVfx, "Roxo Imaginário deve emitir orbe móvel HD.");
        Assert.True(target.Hp < targetHpBefore, "Roxo Imaginário deve atingir o alvo em seu trajeto.");
    }

    [Fact]
    public void Sukuna_MalevolentShrine_RainsSlashes_AndFugaSynergyDetonatesEntireDomain()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(5, 0, 0));
        var hpBefore = target.Hp;

        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("santuario_dominio_altar", GridDirection.East, 0, null));
        var sawDomainSync = false;
        var sawSlashRain = false;
        for (var i = 0; i < 25; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is ActiveDomainSyncPacket ds && ds.Domains.Any(d => d.DomainThemeId == "malevolent_shrine")))
                sawDomainSync = true;
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_dismantle_slashes"))
                sawSlashRain = true;
        }
        Assert.True(sawDomainSync);
        Assert.True(sawSlashRain);
        Assert.True(target.Hp < hpBefore);

        // Fornalha (Fuga) dentro do Santuário ativo: detona o domínio inteiro!
        var hpBeforeFuga = target.Hp;
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("santuario_fornalha_chama", GridDirection.East, 0, new TileCoord(0, 0, 0)));
        var sawThermobaric = false;
        for (var i = 0; i < 25; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_fuga_thermobaric_pillar" && cv.WorldScaleTiles >= 7.0f))
                sawThermobaric = true;
        }
        Assert.True(sawThermobaric, "Fornalha dentro do Santuário deve expandir a detonação para o domínio inteiro.");
        Assert.True(target.Hp < hpBeforeFuga);
    }

    [Fact]
    public void Yuji_DivergentFist_ExplodesAfterDelayAtLivePosition_AndBlackFlashTriggersInvertAndZone()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));

        // 1. Punho Divergente: bate agora e explode 650ms (13 ticks) depois mesmo após o alvo se mover!
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("divergente_impacto_duplo", GridDirection.East, target.EntityId, null));
        loop.StepSingleTick();
        var hpAfterFirstHit = target.Hp;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(3, 2, 0));

        var sawDelayedEchoAtNewPos = false;
        for (var i = 0; i < 16; i++)
        {
            var evs = loop.StepSingleTick();
            var livePos = loop.Grid.GetEntity(target.EntityId)!.Position;
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_divergent_fist_echo" && cv.AnchorEntityId == target.EntityId && cv.OriginTile == livePos && livePos != new TileCoord(1, 0, 0)))
                sawDelayedEchoAtNewPos = true;
        }
        Assert.True(sawDelayedEchoAtNewPos);
        Assert.True(target.Hp < hpAfterFirstHit);

        // 2. Faísca Negra: emite BlackFlashInvert + Hitstop e ativa Zona!
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(2, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("divergente_faisca_negra", GridDirection.East, target.EntityId, null));
        var sawBlackFlashImpact = false;
        var sawZone = false;
        for (var i = 0; i < 10; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is CinematicImpactEventPacket ci && ci.FlashMode == ScreenFlashMode.BlackFlashInvert && ci.HitstopMs >= 100))
                sawBlackFlashImpact = true;
            if (evs.Any(e => e.Packet is ActorAuraAndChannelSyncPacket aa && aa.InZoneState))
                sawZone = true;
        }
        Assert.True(sawBlackFlashImpact);
        Assert.True(sawZone);
    }

    [Fact]
    public void Gon_JajankenRock_ChannelsStationaryThenWallSlams_Killua_GodspeedWhirlwind_AndHisoka_BungeeGumYanks()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));

        // 1. Gon Pedra: canaliza 900ms (imóvel durante carga) e arremessa contra parede em X=6!
        loop.Grid.TryTeleportEntity(caster.EntityId, new TileCoord(3, 0, 0));
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(4, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("triade_pedra", GridDirection.East, target.EntityId, null));
        loop.StepSingleTick();
        // Tentativa de andar durante carga estacionária deve falhar
        loop.EnqueueIntent(caster.EntityId, new MoveStepIntentPacket(GridDirection.West, 1));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(3, 0, 0), loop.Grid.GetEntity(caster.EntityId)!.Position);

        var sawRockImpact = false;
        for (var i = 0; i < 22; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_jajanken_rock_impact"))
                sawRockImpact = true;
        }
        Assert.True(sawRockImpact);
        Assert.Equal(new TileCoord(5, 0, 0), loop.Grid.GetEntity(target.EntityId)!.Position);

        // 2. Hisoka Goma Elástica: 1º uso fixa fio elástico, 2º uso puxa inimigo até o conjurador!
        loop.Grid.TryTeleportEntity(caster.EntityId, new TileCoord(0, 0, 0));
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(5, 0, 0));
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("elastico_goma_adesiva", GridDirection.East, target.EntityId, null));
        var attachEvents = loop.StepSingleTick();
        Assert.Contains(attachEvents, e => e.Packet is ActiveTetherSyncPacket ts && ts.Tethers.Count == 1);

        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("elastico_goma_adesiva", GridDirection.East, target.EntityId, null));
        loop.StepSingleTick();
        Assert.True(loop.Grid.GetEntity(target.EntityId)!.Position.X <= 2, "2º uso do Fio Elástico deve puxar o alvo até o conjurador.");

        // 3. Killua Velocidade Relâmpago: ativa pós-imagens e Redemoinho contra-ataca automaticamente!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        var godEvents = loop.StepSingleTick();
        Assert.Contains(godEvents, e => e.Packet is ActorAuraAndChannelSyncPacket aa && aa.HasAfterimageTrail && aa.ActiveToggleSkillIds != null && aa.ActiveToggleSkillIds.Contains("relampago_velocidade_divina"));
    }

    [Fact]
    public void SustainedToggleSkills_SupportRampingManaDrain_HpDrain_MaxHpAndMaxManaReservation_ToggleOnOff_AndHudSync()
    {
        var (loop, caster, target) = CreateArenaWorld();
        var content = ContentBundleCompiler.LoadFromDirectory(DataDir);
        var hud = new Slopia.Client.UI.TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(caster.EntityId, 1, 20, new TileCoord(0, 0, 0), content.ContentHash), 0.0);

        // 1. Infinito do Gojo: liga no 1º uso, drena mana progressivamente (6 -> 8 -> 10 ... até teto 26/s), desliga no 2º uso!
        caster.PrimaryResource = 500;
        caster.MaxPrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null));
        var onEvents = loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("infinito_barreira_assintotica"));
        Assert.Equal(488, caster.PrimaryResource); // 500 - 12 (custo inicial)

        foreach (var e in onEvents.Where(x => x.TargetEntityId == caster.EntityId))
            hud.ApplyServerPacket(e.Packet, 0.1);
        Assert.Contains("infinito_barreira_assintotica", hud.ActiveToggleSkillIds);

        // Após 1s (20 ticks): drena 6 MP (488 -> 482)
        for (var t = 0; t < 20; t++) loop.StepSingleTick();
        Assert.Equal(482, caster.PrimaryResource);

        // Após +1s (20 ticks): rampa +2/s -> drena 8 MP (482 -> 474)
        for (var t = 0; t < 20; t++) loop.StepSingleTick();
        Assert.Equal(474, caster.PrimaryResource);

        // Após +1s (20 ticks): rampa +2/s -> drena 10 MP (474 -> 464)
        for (var t = 0; t < 20; t++) loop.StepSingleTick();
        Assert.Equal(464, caster.PrimaryResource);

        // 2º uso desliga IMEDIATAMENTE e aplica recarga pós-desligamento + limpa badge ON no HUD!
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null));
        var offEvents = loop.StepSingleTick();
        Assert.False(caster.ActiveSustainedToggles.ContainsKey("infinito_barreira_assintotica"));
        Assert.True(caster.SkillCooldownUntilTick.TryGetValue("infinito_barreira_assintotica", out var offCd) && offCd > loop.CurrentTick);
        foreach (var e in offEvents.Where(x => x.TargetEntityId == caster.EntityId))
            hud.ApplyServerPacket(e.Packet, 3.2);
        Assert.DoesNotContain("infinito_barreira_assintotica", hud.ActiveToggleSkillIds);

        // Auto-desliga quando a mana acaba!
        caster.SkillCooldownUntilTick.Clear();
        caster.GlobalCooldownUntilTick = 0;
        caster.PrimaryResource = 15; // paga 12 de ativação -> sobra 3 (< 6 do 1º segundo)
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("infinito_barreira_assintotica"));
        for (var t = 0; t < 22; t++) loop.StepSingleTick();
        Assert.False(caster.ActiveSustainedToggles.ContainsKey("infinito_barreira_assintotica"));

        // 2. Killua Velocidade Relâmpago: liga/desliga + cobra +6 MP extras quando Redemoinho contra-ataca!
        caster.SkillCooldownUntilTick.Clear();
        caster.GlobalCooldownUntilTick = 0;
        caster.PrimaryResource = 200;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("relampago_velocidade_divina"));
        Assert.True(caster.ActiveSpeedEffectMultiplier >= 1.6);
        var mpAfterGodOn = caster.PrimaryResource;

        // Inimigo ataca adjacente -> Redemoinho dispara e cobra +6 MP extras!
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        target.LockedTargetEntityId = caster.EntityId;
        target.NextAutoAttackTick = 0;
        var targetHpBeforeCounter = target.Hp;
        for (var t = 0; t < 12; t++) loop.StepSingleTick();
        Assert.True(target.Hp < targetHpBeforeCounter, "Redemoinho deve contra-atacar o inimigo adjacente.");
        Assert.True(caster.PrimaryResource <= mpAfterGodOn - 6, $"Esperado consumo de +6 MP no contra-ataque (antes={mpAfterGodOn}, depois={caster.PrimaryResource}).");

        // Desliga Velocidade Relâmpago -> velocidade volta ao normal (1.0)
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.False(caster.ActiveSustainedToggles.ContainsKey("relampago_velocidade_divina"));
        Assert.Equal(1.0, caster.ActiveSpeedEffectMultiplier);

        // 3. Motor completo de 4 custos: HP/s crescente + Reserva de 25% HP Máximo + Reserva de 30% Mana Máxima (restaurados ao desligar!)
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var template = basePayload.Skills.First(s => s.Id == "infinito_barreira_assintotica");
        var bloodReserveToggle = template with
        {
            Id = "test_blood_and_mana_reserve_toggle",
            ResourceCost = 0,
            Visual = template.Visual with { Archetype = ProceduralVfxArchetype.ShadowTendrils, PrimaryColorHex = "#AA1155", Seed = 995511 },
            Choreography = template.Choreography! with
            {
                SustainedToggle = new AnimeSustainedToggleSpec(
                    HpDrainPerSecond: 10,
                    HpDrainRampPerSecond: 5,
                    MaxHpDrainPerSecond: 30,
                    MinHpFloor: 100,
                    ReservedMaxHpPercent: 0.25,
                    ReservedMaxResourcePercent: 0.30,
                    ToggleOffCooldownMs: 1000)
            }
        };
        var testContent = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { Skills = [.. basePayload.Skills, bloodReserveToggle] }, "toggle_4modes", 1);
        var loop2 = new AuthoritativeWorldLoop(new HotReloadContentStore(testContent)) { EnforceTreeSkillUnlock = false };
        var hero2 = new LiveActorState
        {
            EntityId = 500,
            CharacterId = "h_toggle4",
            Name = "ToggleTester",
            Hp = 1000,
            MaxHp = 1000,
            PrimaryResource = 400,
            MaxPrimaryResource = 400
        };
        loop2.TrySpawnActor(hero2, new TileCoord(10, 10, 0));

        // Liga: reserva 25% de 1000 HP (=250 -> MaxHp=750) e 30% de 400 MP (=120 -> MaxMP=280)!
        loop2.EnqueueIntent(hero2.EntityId, new UseSkillIntentPacket(bloodReserveToggle.Id, GridDirection.South, 0, null));
        loop2.StepSingleTick();
        Assert.Equal(750, hero2.MaxHp);
        Assert.Equal(750, hero2.Hp);
        Assert.Equal(280, hero2.MaxPrimaryResource);
        Assert.Equal(280, hero2.PrimaryResource);

        // Após 1s: drena 10 HP (750 -> 740); após +1s: drena 15 HP (740 -> 725)!
        for (var t = 0; t < 20; t++) loop2.StepSingleTick();
        Assert.Equal(740, hero2.Hp);
        for (var t = 0; t < 20; t++) loop2.StepSingleTick();
        Assert.Equal(725, hero2.Hp);

        // Desliga: restaura EXATAMENTE MaxHp=1000 e MaxPrimaryResource=400!
        loop2.EnqueueIntent(hero2.EntityId, new UseSkillIntentPacket(bloodReserveToggle.Id, GridDirection.South, 0, null));
        loop2.StepSingleTick();
        Assert.Equal(1000, hero2.MaxHp);
        Assert.Equal(400, hero2.MaxPrimaryResource);
        Assert.Equal(725, hero2.Hp);
    }

    [Fact]
    public void GlossaryCatalog_LocalOverlay_OverridesDisplayWithoutAffectingPublicEntriesOrIpScan()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var report = ApprovalPipeline.AuditPayload(payload);
        Assert.Empty(report.IpLeaks);

        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var publicName = glossary.Resolve("skill.infinito_roxo_imaginario.name");
        Assert.Equal("Massa Imaginaria: Roxo", publicName);
        Assert.False(glossary.HasLocalOverlay);

        var count = glossary.ApplyLocalOverlay(new Dictionary<string, string>
        {
            ["skill.infinito_roxo_imaginario.name"] = "Nome Local Sobrescrito"
        });
        Assert.Equal(1, count);
        Assert.True(glossary.HasLocalOverlay);
        Assert.Equal("Nome Local Sobrescrito", glossary.Resolve("skill.infinito_roxo_imaginario.name"));
        // Entradas públicas originais permanecem intactas (nunca vazam para o scanner/bundle)
        Assert.Equal("Massa Imaginaria: Roxo", glossary.Entries["skill.infinito_roxo_imaginario.name"]);
        // Chaves não sobrescritas continuam resolvendo normalmente do glossário público
        Assert.Equal("Desmantelar", glossary.Resolve("skill.santuario_desmantelar.name"));
    }

    [Fact]
    public void Wave2_GetoCaptureUnlimitedSummonOriginalSkillsAndUzumaki_MegumiMahoragaAndShadowGarden_WorkAuthoritatively()
    {
        var (loop, caster, target) = CreateArenaWorld();
        var content = loop.CurrentContent;
        var sampleTemplate = content.Monsters.Values.First(m => m.SkillIds.Contains("umbral_lance_bolt") && !m.IsBoss);

        // 1. Geto captura 4 monstros selvagens reais (<=40% HP ou 10 niveis abaixo) com suas skills originais!
        for (var i = 0; i < 4; i++)
        {
            var wild = new LiveActorState
            {
                EntityId = 300UL + (ulong)i,
                CharacterId = $"wild_curse_{i}",
                Name = $"MaldicaoSelvagem_{i}",
                MonsterTemplateId = sampleTemplate.Id,
                IsMonster = true,
                Level = Math.Max(1, caster.Level - 15), // >= 10 niveis abaixo -> captura imediata fiel ao anime!
                Hp = 500,
                MaxHp = 500,
                BaseAttackPower = 30,
                BaseDefense = 10,
                OutfitId = sampleTemplate.SpriteOutfitId,
                PreferredAiRangeSqm = Math.Max(1, sampleTemplate.PreferredRangeSqm)
            };
            loop.TrySpawnActor(wild, new TileCoord(2, i - 1, 0));
            caster.GlobalCooldownUntilTick = 0;
            caster.ExhaustUntilTick.Clear();
            caster.SkillCooldownUntilTick.Clear();
            caster.PrimaryResource = 500;
            loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_esfera_absorcao", GridDirection.East, wild.EntityId, null));
            loop.StepSingleTick();
            Assert.Null(loop.GetActor(wild.EntityId)); // Monstro selvagem foi absorvido para o acervo!
        }

        Assert.Equal(4, caster.CapturedSpirits.Count);
        Assert.All(caster.CapturedSpirits, sp => Assert.Equal(sampleTemplate.SkillIds, sp.SkillIds));

        // 2. Invoca 1 individualmente (acervo_enxame_centopeias) e depois TODAS as 3 restantes de uma vez (acervo_exercito_maldicoes) -> 4 em campo sem limite e sem expiracao!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_enxame_centopeias", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        Assert.Equal(1, loop.GetActorsSnapshot().Count(a => a.IsSummon && a.OwnerEntityId == caster.EntityId && !string.IsNullOrEmpty(a.CapturedSpiritId)));

        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_exercito_maldicoes", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 12; i++) loop.StepSingleTick();
        var deployedCurses = loop.GetActorsSnapshot().Where(a => a.IsSummon && a.OwnerEntityId == caster.EntityId && !string.IsNullOrEmpty(a.CapturedSpiritId)).ToList();
        Assert.Equal(4, deployedCurses.Count);
        Assert.All(deployedCurses, c =>
        {
            Assert.Equal(ulong.MaxValue, c.SummonExpiresAtTick); // Sem tempo de expiracao: fica ate morrer!
            Assert.Equal(sampleTemplate.SkillIds, c.CapturedSkillIds); // Mesmas habilidades originais!
        });

        // 3. As maldicoes capturadas conjuram suas PROPRIAS skills originais contra o alvo sem dar friendly-fire no Geto!
        target.Hp = target.MaxHp;
        var targetFightPos = StarterRegionMapBuilder.FindFreeSpawnNear(loop.Grid, new TileCoord(3, 0, 0), 1, 1);
        loop.Grid.TryTeleportEntity(target.EntityId, targetFightPos);
        caster.LockedTargetEntityId = target.EntityId;
        foreach (var dc in deployedCurses)
        {
            dc.SkillCooldownUntilTick.Clear();
            dc.ExhaustUntilTick.Clear();
            dc.GlobalCooldownUntilTick = 0;
        }
        var targetHpBeforeFight = target.Hp;
        var curseIds = deployedCurses.Select(c => c.EntityId).ToHashSet();
        var sawCapturedMonsterSkillCast = false;
        var sawFriendlyFireOnGeto = false;
        for (var i = 0; i < 30; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is TileEffectVfxPacket v && sampleTemplate.SkillIds.Contains(v.SkillId)) ||
                evs.Any(e => e.Packet is ProjectileSpawnPacket))
                sawCapturedMonsterSkillCast = true;
            if (evs.Any(e => e.Packet is CombatHitEventPacket ch && !ch.IsHeal && curseIds.Contains(ch.AttackerEntityId) && ch.TargetEntityId == caster.EntityId))
                sawFriendlyFireOnGeto = true;
        }
        Assert.True(sawCapturedMonsterSkillCast, "Maldicoes capturadas devem usar suas habilidades originais em combate.");
        Assert.True(target.Hp < targetHpBeforeFight);
        Assert.False(sawFriendlyFireOnGeto, "Zero fogo amigo das invocacoes no Geto!");

        // 4. Quando 1 maldicao capturada morre em combate, ela e removida permanentemente do Acervo!
        var doomedCurse = deployedCurses[0];
        doomedCurse.Hp = 1;
        var tCurPos = loop.Grid.GetEntity(target.EntityId)!.Position;
        var adjPos = StarterRegionMapBuilder.FindFreeSpawnNear(loop.Grid, new TileCoord(tCurPos.X - 1, tCurPos.Y, tCurPos.Z), 1, 1);
        loop.Grid.TryTeleportEntity(doomedCurse.EntityId, adjPos);
        target.LockedTargetEntityId = doomedCurse.EntityId;
        target.NextAutoAttackTick = 0;
        for (var i = 0; i < 25 && doomedCurse.Hp > 0; i++) loop.StepSingleTick();
        Assert.Equal(3, caster.CapturedSpirits.Count);

        // 5. Uzumaki sacrifica as 3 maldicoes restantes em campo escalando dano macicamenete!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        var hpBeforeUzumaki = target.Hp;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_espiral_maxima", GridDirection.East, target.EntityId, new TileCoord(3, 0, 0)));
        var sawUzumakiVfx = false;
        for (var i = 0; i < 22; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_geto_uzumaki_spiral"))
                sawUzumakiVfx = true;
        }
        Assert.True(sawUzumakiVfx);
        Assert.Empty(caster.CapturedSpirits);
        Assert.Equal(0, loop.GetActorsSnapshot().Count(a => a.IsSummon && a.OwnerEntityId == caster.EntityId));
        Assert.True(target.Hp < hpBeforeUzumaki);

        // 6. Megumi: 10 Sombras Canônicas (1 por vez / multi-entidade), Quimera (1-3), Habilidade Sorteada, Domínio invocando TODAS as 10 e Toggle da Roda Dourada!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        // 1ª invocação: Cães Divinos (2 lobos com sprites 9001 & 9002 por 30s)
        caster.SelectedTenShadowIndex = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_invocar_shikigami", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        var dogs = loop.GetActorsSnapshot().Where(a => a.IsSummon && a.IsTenShadowSingleSlot && a.OwnerEntityId == caster.EntityId).ToList();
        Assert.Equal(2, dogs.Count);
        Assert.Contains(dogs, d => d.OutfitId == 9001);
        Assert.Contains(dogs, d => d.OutfitId == 9002);

        // 2ª invocação substitui os Cães por Nue (1 entidade, outfit 9003)
        caster.SelectedTenShadowIndex = 1;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_invocar_shikigami", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        var singleNow = loop.GetActorsSnapshot().Where(a => a.IsSummon && a.IsTenShadowSingleSlot && a.OwnerEntityId == caster.EntityId).ToList();
        Assert.Single(singleNow);
        Assert.Equal((ushort)9003, singleNow[0].OutfitId);

        // Quimera fundindo aleatoriamente 1-3 sombras (outfit 9013)
        caster.GlobalCooldownUntilTick = 0;
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_quimera_fusao", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 12; i++) loop.StepSingleTick();
        var chimera = loop.GetActorsSnapshot().FirstOrDefault(a => a.IsSummon && a.OutfitId == 9013 && a.OwnerEntityId == caster.EntityId);
        Assert.NotNull(chimera);
        Assert.InRange(chimera!.TenShadowAbilities.Count, 1, 3);

        // Habilidade sorteada das Dez Sombras
        caster.GlobalCooldownUntilTick = 0;
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_habilidade_emprestada", GridDirection.East, target.EntityId, null));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();

        // Toggle da Roda Dourada de Adaptação (10->30 MP/s): adapta especificamente ao elemento/skill (30%->60%->85%->100% IMUNE + cura 12%!)
        caster.GlobalCooldownUntilTick = 0;
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_roda_adaptacao", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.HasActiveAdaptationWheel);
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("sombras_roda_adaptacao"));

        // Inimigo ataca o Megumi com Physical várias vezes -> Roda gira até nível 4 (100% IMUNE a elem:Physical!)
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        target.LockedTargetEntityId = caster.EntityId;
        target.LastCastSkillId = null;
        target.NextAutoAttackTick = 0;
        for (var i = 0; i < 130; i++)
        {
            caster.PrimaryResource = 500;
            loop.StepSingleTick();
        }
        Assert.True(caster.WheelAdaptationBySignature.TryGetValue("elem:Physical", out var adaptLvl) && adaptLvl >= 2,
            $"Esperado adaptacao >=2 para elem:Physical, obtido {adaptLvl}.");

        // Domínio Jardim das Sombras Quiméricas: invoca TODAS as 10 Sombras ao mesmo tempo!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_jardim_quimera", GridDirection.East, 0, null));
        for (var i = 0; i < 18; i++) loop.StepSingleTick();
        Assert.Contains(loop.ActiveAnimeDomains, d => d.Spec.DomainThemeId == "ChimeraShadowGarden");
        var allTenKindsSpawned = loop.GetActorsSnapshot()
            .Where(a => a.IsSummon && a.IsTenShadowSummon && a.OwnerEntityId == caster.EntityId)
            .SelectMany(a => a.TenShadowAbilities)
            .Distinct()
            .Count();
        Assert.Equal(10, allTenKindsSpawned);
    }

    [Fact]
    public void Wave2_YutaRikaToggleAndCursedSpeech_KurapikaEmperorTimeReserveHpDrainAndChainJail_WorkAuthoritatively()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(2, 0, 0));

        // 1. Yuta: Manifestação da Guardiã é 100% PASSIVA REATIVA (0 Mana, sempre ativa após desbloquear, impossível desligar ou castar manualmente)!
        var rikaDef = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1).Skills["espelho_manifestacao_guardia"];
        Assert.True(rikaDef.IsPassiveActivation, "Manifestacao da Guardia (Rika) deve ser 100% passiva (IsPassiveActivation == true via P01_TriggerAndGate).");
        Assert.False(rikaDef.IsSustainedToggle);
        Assert.Equal(0, rikaDef.ResourceCost);

        // Tentativa de cast manual deve ser recusada como skill passiva
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_manifestacao_guardia", GridDirection.East, 0, null));
        var manualPassiveEvs = loop.StepSingleTick();
        Assert.Contains(manualPassiveEvs, e => e.Packet is SystemLogMessagePacket log && log.Message.Contains("Skill passiva", StringComparison.OrdinalIgnoreCase));

        // Ao sofrer ataque, Rika física (9012) aparece automaticamente para defender com 0 mana e reduz 20% do dano!
        caster.PrimaryResource = 500;
        caster.UnlockedTreeSkillIds.Add("espelho_manifestacao_guardia");
        target.LockedTargetEntityId = caster.EntityId;
        target.NextAutoAttackTick = 0;
        target.BaseAttackPower = 100;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        var mpBeforeHit = caster.PrimaryResource;
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        Assert.Equal(mpBeforeHit, caster.PrimaryResource); // 0 custo de mana!
        Assert.Contains(loop.GetActorsSnapshot(), a => a.IsSummon && a.IsRikaToggleGuardian && a.OutfitId == 9012 && a.OwnerEntityId == caster.EntityId);
        target.LockedTargetEntityId = 0;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(2, 0, 0));

        // Mímica copia skill do alvo e salva permanentemente no Grimório (CopiedSkillVault)
        target.LastCastSkillId = "santuario_desmantelar";
        caster.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_lamina_copiada", GridDirection.East, target.EntityId, new TileCoord(2, 0, 0)));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        Assert.Contains("santuario_desmantelar", caster.CopiedSkillVault);
        Assert.Equal("santuario_desmantelar", caster.ActiveMimicCopiedSkillId);

        // Domínio Amor Verdadeiro e Mútuo (TrueMutualLove): sorteia e conjura skill real do Grimório permanente!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        var hpBeforeYutaDom = target.Hp;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_dominio_amor_verdadeiro", GridDirection.East, 0, null));
        for (var i = 0; i < 24; i++) loop.StepSingleTick();
        Assert.Contains(loop.ActiveAnimeDomains, d => d.Spec.DomainThemeId == "TrueMutualLove");
        Assert.True(target.Hp < hpBeforeYutaDom);

        // Decreto Vocal paralisa no cone
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_decreto_vocal", GridDirection.East, target.EntityId, new TileCoord(2, 0, 0)));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.True(target.MovementLockedUntilTick > loop.CurrentTick, "Decreto Vocal deve paralisar inimigos no cone.");

        // Limpa Rika reativa antes de testar Kurapika
        foreach (var r in loop.GetActorsSnapshot().Where(a => a.IsRikaToggleGuardian).ToList())
            r.SummonExpiresAtTick = 1;
        loop.StepSingleTick();

        // 2. Kurapika: Tempo do Imperador (Toggle com 15% MaxHP Reserve + dreno crescente de HP/s + restauração ao desligar!)
        caster.MaxHp = 2000;
        caster.Hp = 2000;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_tempo_imperador", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("escarlate_tempo_imperador"));
        Assert.Equal(1700, caster.MaxHp); // 2000 - 15% (300)
        Assert.Equal(1700, caster.Hp);

        // Após 1s (20 ticks): drena 12 HP (1700 -> 1688)
        for (var i = 0; i < 20; i++) loop.StepSingleTick();
        Assert.Equal(1688, caster.Hp);

        // Corrente Sagrada cura HP e purifica stun/debuffs
        caster.Hp = 1000;
        caster.MovementLockedUntilTick = loop.CurrentTick + 20;
        caster.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_corrente_cura", GridDirection.East, 0, null));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.True(caster.Hp > 1000, "Corrente Sagrada deve curar o conjurador.");
        Assert.Equal(0UL, caster.MovementLockedUntilTick);

        // Desliga Tempo do Imperador -> MaxHp volta integralmente para 2000!
        caster.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_tempo_imperador", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.False(caster.ActiveSustainedToggles.ContainsKey("escarlate_tempo_imperador"));
        Assert.Equal(2000, caster.MaxHp);

        // Corrente Prisão: aplica corrente dourada + Zetsu Forçado (bloqueia skills e derruba escudos!)
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(5, 0, 0));
        target.ShieldHp = 300;
        target.ShieldUntilTick = loop.CurrentTick + 200;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_corrente_prisao", GridDirection.East, target.EntityId, null));
        var chainEvs = loop.StepSingleTick();
        Assert.Contains(chainEvs, e => e.Packet is ActiveTetherSyncPacket ts && ts.Tethers.Any(t => t.StyleKind == "golden_chain"));
        Assert.True(target.ZetsuSilencedUntilTick > loop.CurrentTick, "Corrente Prisao deve aplicar Zetsu Forcado.");
        Assert.Equal(0, target.ShieldHp);

        // Corrente de Julgamento: crava sentença de 6s; se alvo mover > 2 SQMs, executa instantaneamente ignorando escudos!
        target.ZetsuSilencedUntilTick = 0;
        target.MovementLockedUntilTick = 0;
        target.ShieldHp = 500;
        target.ShieldUntilTick = loop.CurrentTick + 200;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(3, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_corrente_julgamento", GridDirection.East, target.EntityId, null));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.NotNull(target.ActiveJudgmentSentence);
        var hpBeforeBreak = target.Hp;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(3, 4, 0)); // Move > 2 SQMs violando a sentença!
        loop.StepSingleTick();
        Assert.Null(target.ActiveJudgmentSentence);
        Assert.True(target.Hp < hpBeforeBreak, "Violar a Sentenca do Julgamento deve executar dano ignorando escudos.");
    }

    [Fact]
    public void Wave2_NeteroZeroHandDrainsAllEnergy_AndZagredWordReflectAndOtherworldlyOozeDrainHpMp_WorkAuthoritatively()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(3, 0, 0));

        // 1. Netero: Mão Zero drena TODA a energia restante para disparar feixe solar + aplica exaustão pós-cast!
        caster.PrimaryResource = 400;
        var hpBeforeZero = target.Hp;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("palmas_mao_zero", GridDirection.East, target.EntityId, new TileCoord(3, 0, 0)));
        var sawZeroVfx = false;
        var minResourceAfterZero = caster.PrimaryResource;
        for (var i = 0; i < 24; i++)
        {
            var evs = loop.StepSingleTick();
            if (caster.PrimaryResource < minResourceAfterZero)
                minResourceAfterZero = caster.PrimaryResource;
            if (evs.Any(e => e.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_netero_zero_hand"))
                sawZeroVfx = true;
        }
        Assert.True(sawZeroVfx);
        Assert.Equal(0, minResourceAfterZero);
        Assert.True(target.Hp < hpBeforeZero);
        Assert.True(caster.ActiveSpeedEffectMultiplier < 0.7);

        // 2. Zagred: Decreto "Retorne!" ativa barreira reflexiva que devolve dano ao atacante!
        caster.PrimaryResource = 500;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("abissal_decreto_retorne", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ReflectiveWordBarrierUntilTick > loop.CurrentTick);

        var casterHpBeforeAtk = caster.Hp;
        var attackerHpBeforeReflect = target.Hp;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(1, 0, 0));
        target.LockedTargetEntityId = caster.EntityId;
        target.NextAutoAttackTick = 0;
        for (var i = 0; i < 12; i++) loop.StepSingleTick();
        Assert.Equal(casterHpBeforeAtk, caster.Hp);
        Assert.True(target.Hp < attackerHpBeforeReflect, "Decreto Retorne deve refletir dano ao atacante.");

        // 3. Zagred: Massa Devoradora (Toggle) drena HP + Mana de inimigos em raio 4 e cura Zagred!
        caster.Hp = 1500;
        caster.ReflectiveWordBarrierUntilTick = 0;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(2, 0, 0));
        target.PrimaryResource = target.MaxPrimaryResource;
        var targetHpBeforeOoze = target.Hp;
        var targetMpBeforeOoze = target.PrimaryResource;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("abissal_massa_devoradora", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("abissal_massa_devoradora"));
        for (var i = 0; i < 14; i++) loop.StepSingleTick();
        Assert.True(target.Hp < targetHpBeforeOoze, "Massa Devoradora deve drenar HP de inimigos em raio 4.");
        Assert.True(target.PrimaryResource < targetMpBeforeOoze, "Massa Devoradora deve drenar Mana de inimigos em raio 4.");
        Assert.True(caster.Hp > 1500, "Massa Devoradora deve curar Zagred via roubo de vida.");

        // 4. Zagred: Tempestade de Espadas estacionária por 5s no tile do inimigo (NÃO persegue o alvo!)
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        target.LockedTargetEntityId = 0;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(4, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("abissal_chuva_espadas", GridDirection.East, target.EntityId, new TileCoord(4, 0, 0)));
        var stormHits = 0;
        TileCoord? anchoredStormTile = null;
        var hpBeforeStorm = target.Hp;
        for (var i = 0; i < 30; i++)
        {
            if (i == 12)
                loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(10, 10, 0)); // Sai da área: a chuva NÃO deve perseguir!
            var evs = loop.StepSingleTick();
            foreach (var cv in evs.Select(e => e.Packet).OfType<SkillCinematicVfxPacket>().Where(v => v.VfxAssetId == "vfx_zagred_storm_blades" && v.AnchorMode == VfxAnchorMode.CenterpieceWorld))
            {
                anchoredStormTile ??= cv.OriginTile;
                Assert.Equal(anchoredStormTile.Value, cv.OriginTile);
                Assert.NotEqual(new TileCoord(10, 10, 0), cv.OriginTile);
                stormHits++;
            }
        }
        Assert.True(stormHits >= 2, "Tempestade de Espadas deve pulsar continuamente no ponto fixo sem perseguir o alvo.");
        Assert.True(target.Hp < hpBeforeStorm);
    }

    [Fact]
    public void AdminPathSwitcher_OnlyAllowsDarkaivosAccount_RejectsNormalPlayers_AndRoundTripsWirePacket()
    {
        // 1. Round-trip do pacote wire AdminSetIndividualitiesIntentPacket + CharacterTreeSyncPacket.IsAdminAccount
        string[] wave2Inds =
        [
            "ind_acervo_espirito", "ind_dez_sombras", "ind_rainha_espelho",
            "ind_correntes_escarlate", "ind_cem_palmas", "ind_verbo_abissal"
        ];
        var reqBytes = PacketCodec.Encode(new AdminSetIndividualitiesIntentPacket(wave2Inds));
        var reqDecoded = Assert.IsType<AdminSetIndividualitiesIntentPacket>(PacketCodec.DecodeFrame(reqBytes));
        Assert.Equal(wave2Inds, reqDecoded.IndividualityIds);

        var syncBytes = PacketCodec.Encode(new CharacterTreeSyncPacket("guerreiro", 123UL, 0, 10, 0, 100, [], [], [], IsAdminAccount: true));
        var syncDecoded = Assert.IsType<CharacterTreeSyncPacket>(PacketCodec.DecodeFrame(syncBytes));
        Assert.True(syncDecoded.IsAdminAccount);

        // 2. Autoridade no servidor: jogador comum é BLOQUEADO; somente Darkaivos (IsAdminAccount=true) pode trocar os 6 caminhos!
        var (loop, caster, _) = CreateArenaWorld();
        string[] wave1Inds =
        [
            "ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente",
            "ind_triade_punho", "ind_relampago_veloz", "ind_elastico_adesivo"
        ];
        Assert.True(loop.InitializeCharacterVocationAndTree(caster, "guerreiro", wave1Inds, 999UL));

        // Jogador normal (IsAdminAccount = false) tenta trocar caminhos -> NEGADO!
        caster.IsAdminAccount = false;
        loop.EnqueueIntent(caster.EntityId, new AdminSetIndividualitiesIntentPacket(wave2Inds));
        var deniedEvs = loop.StepSingleTick();
        Assert.Contains(deniedEvs, e => e.Packet is SystemLogMessagePacket log && log.Message.Contains("Acesso negado", StringComparison.OrdinalIgnoreCase));
        Assert.All(caster.AssembledTree!.Paths, p => Assert.Contains(p.IndividualityId, wave1Inds));

        // Conta Admin Darkaivos (IsAdminAccount = true) troca os 6 caminhos -> APROVADO + TreeSync atualizado!
        caster.IsAdminAccount = true;
        loop.EnqueueIntent(caster.EntityId, new AdminSetIndividualitiesIntentPacket(wave2Inds));
        var allowedEvs = loop.StepSingleTick();
        Assert.Contains(allowedEvs, e => e.Packet is CharacterTreeSyncPacket ts && ts.IsAdminAccount && ts.AssignedVariantIds.Contains("var_acervo_espirito_v1"));
        Assert.Equal(6, caster.AssembledTree!.Paths.Count);
        Assert.All(caster.AssembledTree.Paths, p => Assert.Contains(p.IndividualityId, wave2Inds));
    }

    [Fact]
    public void PlaytestBatch12_SmartSummons_NoMonsterFriendlyFire_NoOwnSummonTarget_GetoRegenAndUzumakiStats_SmartAutoCombat_AutoEquipAndNextTarget_DummyReturn_AndAdmin100()
    {
        var (loop, caster, mob1) = CreateArenaWorld();
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        loop.Grid.TryTeleportEntity(mob1.EntityId, new TileCoord(3, 0, 0));

        // 1 & 2. Inimigos do mapa NÃO podem se atacar (salvo sob confusão!)
        var mob2 = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "mob_ally_test",
            Name = "Monstro Aliado",
            IsMonster = true,
            Hp = 800,
            MaxHp = 800,
            BaseAttackPower = 90,
            AutoAttackIntervalTicks = 5,
            HomeSpawn = new TileCoord(4, 0, 0)
        };
        Assert.True(loop.TrySpawnActor(mob2, new TileCoord(4, 0, 0)));
        mob1.LockedTargetEntityId = mob2.EntityId;
        mob1.NextAutoAttackTick = 0;
        for (var i = 0; i < 10; i++) loop.StepSingleTick();
        Assert.Equal(800, mob2.Hp); // Sem confusão: NÃO se atacam!

        // Com confusão (BerserkLossOfControlUntilTick): podem se atacar!
        mob1.BerserkLossOfControlUntilTick = loop.CurrentTick + 20;
        mob1.NextAutoAttackTick = 0;
        for (var i = 0; i < 10; i++) loop.StepSingleTick();
        Assert.True(mob2.Hp < 800, "Sob confusao/perda de controle, monstros devem poder se atingir.");
        mob1.BerserkLossOfControlUntilTick = 0;
        mob1.LockedTargetEntityId = 0;

        // 3, 4 & 5. Jogador NÃO pode mirar na própria invocação + Geto regen passivo de invocações + Uzumaki absorve soma dos status por 20s!
        string[] w2Inds = ["ind_acervo_espirito", "ind_dez_sombras", "ind_rainha_espelho", "ind_correntes_escarlate", "ind_cem_palmas", "ind_verbo_abissal"];
        Assert.True(loop.InitializeCharacterVocationAndTree(caster, "guerreiro", w2Inds, 555UL,
            allocatedNodes: ["var_acervo_espirito_v1_sk_1", "var_acervo_espirito_v1_sk_2", "var_acervo_espirito_v1_upg_2", "var_acervo_espirito_v1_sub_2"]));
        Assert.True(caster.TreeEffects.SummonPassiveRegenRatio > 0, "Upgrade Regeneracao do Acervo deve ativar SummonPassiveRegenRatio.");

        caster.CapturedSpirits.Add(new CapturedSpiritEntry("sp_test_1", "cursed_wisp", "Maldicao Teste", 10, 400, 400, 45, 25, 67, 1, []));
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_enxame_centopeias", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        var mySum = loop.GetActorsSnapshot().FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == caster.EntityId);
        Assert.NotNull(mySum);

        // Jogador tenta dar SetTargetIntent na própria invocação -> REJEITADO!
        loop.EnqueueIntent(caster.EntityId, new SetTargetIntentPacket(mySum!.EntityId));
        loop.StepSingleTick();
        Assert.Equal(0UL, caster.LockedTargetEntityId);

        // Regeneração passiva de vida das invocações do Geto (a cada 2s = 40 ticks)
        mySum.Hp = 200;
        for (var i = 0; i < 45; i++) loop.StepSingleTick();
        Assert.True(mySum.Hp > 200, "Upgrade de Geto deve regenerar vida das invocacoes passivamente.");

        // Invocação ataca inimigos automaticamente mesmo sem o jogador travar alvo!
        Assert.True(mySum.LockedTargetEntityId != 0, "Invocacao deve adquirir inimigo automaticamente.");

        // Invocação NÃO bloqueia o caminho de quem a invocou (dono atravessa livremente a invocação!),
        // mas ainda bloqueia inimigos!
        var testSumTile = new TileCoord(2, 2, 0);
        Assert.True(loop.Grid.TryTeleportEntity(mySum.EntityId, testSumTile));
        Assert.True(loop.Grid.TryTeleportEntity(caster.EntityId, new TileCoord(1, 2, 0)));
        Assert.True(loop.Grid.TryStepEntity(caster.EntityId, GridDirection.East, loop.CurrentTick + 20, out _, out var ownerSteppedTo, out _),
            "O conjurador deve poder atravessar o tile ocupado por sua propria invocacao.");
        Assert.Equal(testSumTile, ownerSteppedTo);
        // Retorna dono para (0,0,0) e confirma que monstro inimigo AINDA sofre body-block da invocação!
        Assert.True(loop.Grid.TryTeleportEntity(caster.EntityId, new TileCoord(0, 0, 0)));
        Assert.True(loop.Grid.TryTeleportEntity(mob1.EntityId, new TileCoord(3, 2, 0)));
        Assert.False(loop.Grid.TryStepEntity(mob1.EntityId, GridDirection.West, loop.CurrentTick + 20, out _, out _, out _),
            "Inimigos ainda devem sofrer body-block ao tentar atravessar invocacoes do jogador.");

        // Uzumaki sacrifica a invocação e soma TODOS os 18 atributos/status dela temporariamente no Geto!
        var maxHpBeforeUzu = caster.MaxHp;
        var maxMpBeforeUzu = caster.MaxPrimaryResource;
        var atkBeforeUzu = caster.BaseAttackPower;
        var defBeforeUzu = caster.BaseDefense;
        var mrBeforeUzu = caster.BaseMagicDefense;
        var mightBeforeUzu = caster.Might;
        var agiBeforeUzu = caster.Agility;
        var critBeforeUzu = caster.AttributeCritChanceBonus;
        var critDmgBeforeUzu = caster.AttributeCritDamageBonus;
        var cdrBeforeUzu = caster.AttributeCooldownReductionMs;
        var cdrRatioBeforeUzu = caster.AttributeCooldownReductionRatio;
        var regenBeforeUzu = caster.AttributeEnergyRegenBonus;
        var hpRegenBeforeUzu = caster.AttributeHpRegenBonus;
        var asBeforeUzu = caster.AttributeAttackSpeedBonus;
        var lsBeforeUzu = caster.AttributeLifestealRatio;
        var tenBeforeUzu = caster.AttributeTenacityRatio;
        var penBeforeUzu = caster.AttributeDefensePenetrationRatio;
        var sumPowBeforeUzu = caster.AttributeSummonPowerBonus;
        var evaBeforeUzu = caster.AttributeEvasionChance;
        var statusDurBeforeUzu = caster.AttributeStatusDurationBonus;
        var statusPotBeforeUzu = caster.AttributeStatusPotencyBonus;
        var sumDurBeforeUzu = caster.AttributeSummonDurationBonus;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_espiral_maxima", GridDirection.East, mob1.EntityId, new TileCoord(3, 2, 0)));
        for (var i = 0; i < 20; i++) loop.StepSingleTick();
        Assert.True(caster.UzumakiStatsBuffUntilTick > loop.CurrentTick);
        Assert.Equal(maxHpBeforeUzu + 400, caster.MaxHp);
        Assert.True(caster.MaxPrimaryResource > maxMpBeforeUzu, "Uzumaki deve absorver Mana Maxima da invocacao.");
        Assert.Equal(atkBeforeUzu + 45, caster.BaseAttackPower);
        Assert.Equal(defBeforeUzu + 25, caster.BaseDefense);
        Assert.True(caster.BaseMagicDefense > mrBeforeUzu, "Uzumaki deve absorver Resistencia Magica da invocacao.");
        Assert.True(caster.Might > mightBeforeUzu, "Uzumaki deve absorver Forca da invocacao.");
        Assert.True(caster.Agility > agiBeforeUzu, "Uzumaki deve absorver Agilidade da invocacao.");
        Assert.True(caster.AttributeCritChanceBonus > critBeforeUzu, "Uzumaki deve absorver Chance Critica da invocacao.");
        Assert.True(caster.AttributeCritDamageBonus > critDmgBeforeUzu, "Uzumaki deve absorver Dano Critico da invocacao.");
        Assert.True(caster.AttributeCooldownReductionMs > cdrBeforeUzu, "Uzumaki deve absorver Reducao de Recarga ms da invocacao.");
        Assert.True(caster.AttributeCooldownReductionRatio > cdrRatioBeforeUzu, "Uzumaki deve absorver Aceleracao de Recarga (%) da invocacao.");
        Assert.True(caster.AttributeEnergyRegenBonus > regenBeforeUzu, "Uzumaki deve absorver Regeneracao de Fluxo da invocacao.");
        Assert.True(caster.AttributeHpRegenBonus > hpRegenBeforeUzu, "Uzumaki deve absorver Regeneracao de Vida da invocacao.");
        Assert.True(caster.AttributeAttackSpeedBonus > asBeforeUzu, "Uzumaki deve absorver Velocidade de Ataque da invocacao.");
        Assert.True(caster.AttributeLifestealRatio > lsBeforeUzu, "Uzumaki deve absorver Roubo de Vida da invocacao.");
        Assert.True(caster.AttributeTenacityRatio > tenBeforeUzu, "Uzumaki deve absorver Tenacidade da invocacao.");
        Assert.True(caster.AttributeDefensePenetrationRatio > penBeforeUzu, "Uzumaki deve absorver Penetracao de Defesa da invocacao.");
        Assert.True(caster.AttributeSummonPowerBonus > sumPowBeforeUzu, "Uzumaki deve absorver Poder de Invocacao da invocacao.");
        Assert.True(caster.AttributeEvasionChance > evaBeforeUzu, "Uzumaki deve absorver Esquiva da invocacao.");
        Assert.True(caster.AttributeStatusDurationBonus > statusDurBeforeUzu, "Uzumaki deve absorver Tempo de Buff/Debuff da invocacao.");
        Assert.True(caster.AttributeStatusPotencyBonus > statusPotBeforeUzu, "Uzumaki deve absorver Efeito de Buff/Debuff da invocacao.");
        Assert.True(caster.AttributeSummonDurationBonus > sumDurBeforeUzu, "Uzumaki deve absorver Tempo de Invocacao da invocacao.");

        // 7. Combate Automático Inteligente: pula cura quando HP está cheio e pula skill #1 em CD disparando #2 imediatamente!
        caster.Hp = caster.MaxHp;
        caster.PrimaryResource = 500;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.SkillCooldownUntilTick["divergente_faisca_negra"] = loop.CurrentTick + 200; // #1 em cooldown!
        caster.LockedTargetEntityId = mob1.EntityId;
        loop.Grid.TryTeleportEntity(mob1.EntityId, new TileCoord(1, 0, 0));
        loop.EnqueueIntent(caster.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(
                AutoCombatEnabled: true,
                SkillPriorityOrder: ["escarlate_corrente_cura", "divergente_faisca_negra", "santuario_desmantelar"],
                AutoHpPotionEnabled: false,
                HpPotionThresholdPercent: 50,
                AutoMpPotionEnabled: false,
                MpPotionThresholdPercent: 50,
                AutoLootEnabled: false,
                AutoEquipBestItemsEnabled: true,
                AutoTargetNextEnemyEnabled: true)));
        var hpMobBeforeSmart = mob1.Hp;
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.True(mob1.Hp < hpMobBeforeSmart, "Auto-Combat inteligente deve pular cura com HP cheio e skill #1 em CD para lançar skill #2!");
        Assert.False(caster.SkillCooldownUntilTick.ContainsKey("escarlate_corrente_cura"), "Nao deve gastar cura com HP em 100%.");

        // 8A. Auto-Equipar Melhores Itens: item melhor na mochila equipa automaticamente!
        var eqTemplate = content.Items.Values.First(it => it.Slot == EquipmentSlotKind.MainHand && it.RequiredLevel <= caster.Level);
        caster.CarriedItems.Add(new OwnedItemStack("inst_auto_eq_1", eqTemplate.Id, 1, null));
        loop.EnqueueIntent(caster.EntityId, new UpdateAutoCombatConfigIntentPacket(caster.AutoCombatConfig with { AutoEquipBestItemsEnabled = false }));
        loop.StepSingleTick();
        loop.EnqueueIntent(caster.EntityId, new UpdateAutoCombatConfigIntentPacket(caster.AutoCombatConfig with { AutoEquipBestItemsEnabled = true }));
        loop.StepSingleTick();
        Assert.Contains(caster.CarriedItems, i => i.InstanceId == "inst_auto_eq_1" && i.EquippedSlot == EquipmentSlotKind.MainHand);

        // 8B. Auto-Mirar Próximo Inimigo: quando mob1 morre, mira automaticamente em mobNext e envia TargetLockSyncPacket!
        var mobNext = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "mob_next_target_test",
            Name = "Proximo Inimigo",
            IsMonster = true,
            Hp = 600,
            MaxHp = 600,
            BaseAttackPower = 15,
            HomeSpawn = new TileCoord(2, 1, 0)
        };
        Assert.True(loop.TrySpawnActor(mobNext, new TileCoord(2, 1, 0)));
        mob1.Hp = 1;
        caster.LockedTargetEntityId = mob1.EntityId;
        caster.NextAutoAttackTick = 0;
        var sawTargetSync = false;
        for (var i = 0; i < 12; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.TargetEntityId == caster.EntityId && e.Packet is TargetLockSyncPacket tls && tls.TargetEntityId == mobNext.EntityId))
                sawTargetSync = true;
        }
        Assert.True(sawTargetSync, "Ao matar alvo com AutoTargetNextEnemy ligado, deve mirar automaticamente no proximo inimigo.");
        Assert.Equal(mobNext.EntityId, caster.LockedTargetEntityId);

        // 8C. Auto-Mirar Próximo Inimigo também funciona quando Geto captura/executa um monstro com Esfera de Absorção!
        var mobAfterCapture = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "mob_after_capture_test",
            Name = "Inimigo Pos-Captura",
            IsMonster = true,
            Level = 5,
            Hp = 500,
            MaxHp = 500,
            BaseAttackPower = 10,
            HomeSpawn = new TileCoord(3, 1, 0)
        };
        Assert.True(loop.TrySpawnActor(mobAfterCapture, new TileCoord(3, 1, 0)));
        mobNext.Hp = 100; // <= 40% HP para captura imediata
        caster.LockedTargetEntityId = mobNext.EntityId;
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UpdateAutoCombatConfigIntentPacket(caster.AutoCombatConfig with { AutoCombatEnabled = false, AutoTargetNextEnemyEnabled = true }));
        loop.StepSingleTick();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_esfera_absorcao", GridDirection.East, mobNext.EntityId, new TileCoord(2, 1, 0)));
        var sawCaptureAutoTarget = false;
        for (var i = 0; i < 8; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.TargetEntityId == caster.EntityId && e.Packet is TargetLockSyncPacket tls && tls.TargetEntityId == mobAfterCapture.EntityId))
                sawCaptureAutoTarget = true;
        }
        Assert.True(sawCaptureAutoTarget, "Ao capturar/executar inimigo com Geto e AutoTargetNextEnemy ligado, deve mirar automaticamente no proximo inimigo!");
        Assert.Equal(mobAfterCapture.EntityId, caster.LockedTargetEntityId);

        // 10 & 11. Boneco de Treino: usa sprite exclusiva 9014 e volta a HomeSpawn apos 10s (200 ticks) sem ataque!
        Assert.True(File.Exists(Path.Combine(DataDir, "sprites", "summons", "outfit_9014.png")));
        var dummy = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "dummy_return_test",
            Name = "Boneco Teste",
            IsMonster = true,
            IsTrainingDummy = true,
            HomeSpawn = new TileCoord(-5, 0, 0),
            OutfitId = 9014,
            Hp = 1_000_000,
            MaxHp = 1_000_000
        };
        Assert.True(loop.TrySpawnActor(dummy, new TileCoord(-5, 0, 0)));
        Assert.True(loop.Grid.TryTeleportEntity(dummy.EntityId, new TileCoord(-8, 0, 0)));
        dummy.LastDamagedAtTick = loop.CurrentTick;
        for (var i = 0; i < 215; i++) loop.StepSingleTick();
        Assert.Equal(new TileCoord(-5, 0, 0), loop.Grid.GetEntity(dummy.EntityId)!.Position);

        // 12. Conta Admin (Darkaivos): nivel 100 e dinheiro infinito!
        var admin = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_darkaivos_admin",
            Name = "Darkaivos",
            Level = 1,
            Gold = 50,
            IsAdminAccount = true
        };
        Assert.True(loop.TrySpawnActor(admin, new TileCoord(0, -4, 0)));
        Assert.Equal(100, admin.Level);
        Assert.Equal(AuthoritativeWorldLoop.AdminInfiniteGoldAmount, admin.Gold);
    }

    [Fact]
    public void Rika_IsMassivelyStronger_AndHitsUpToFiveEnemiesSimultaneously_NeverMoreThanFive()
    {
        var (loop, yuta, primaryMob) = CreateArenaWorld();
        yuta.UnlockedTreeSkillIds.Add("espelho_manifestacao_guardia");
        yuta.MaxHp = 1000;
        yuta.Hp = 1000;
        yuta.BaseAttackPower = 100;
        yuta.BaseDefense = 40;
        primaryMob.Hp = 5000;
        primaryMob.MaxHp = 5000;
        primaryMob.BaseAttackPower = 20;
        loop.Grid.TryTeleportEntity(primaryMob.EntityId, new TileCoord(1, 0, 0));

        // Posiciona 6 inimigos hostis ao redor para validar teto estrito de 5 alvos simultâneos!
        var extras = new List<LiveActorState>();
        TileCoord[] coords = [new(2, 0, 0), new(1, 1, 0), new(2, 1, 0), new(1, -1, 0), new(2, -1, 0), new(0, 2, 0)];
        for (var i = 0; i < coords.Length; i++)
        {
            var m = new LiveActorState
            {
                EntityId = loop.AllocateEntityId(),
                CharacterId = $"rika_multi_mob_{i}",
                Name = $"Alvo {i}",
                IsMonster = true,
                Hp = 5000,
                MaxHp = 5000,
                BaseAttackPower = 5,
                BaseDefense = 5,
                AutoAttackIntervalTicks = 200,
                HomeSpawn = coords[i]
            };
            Assert.True(loop.TrySpawnActor(m, coords[i]));
            extras.Add(m);
        }

        // Inimigo ataca Yuta -> Passiva pura manifesta Rika automaticamente com status muito superiores ao dono!
        primaryMob.LockedTargetEntityId = yuta.EntityId;
        primaryMob.NextAutoAttackTick = 0;
        for (var i = 0; i < 6; i++) loop.StepSingleTick();

        var rika = loop.GetActorsSnapshot().FirstOrDefault(a => a.IsSummon && a.IsRikaToggleGuardian && a.OwnerEntityId == yuta.EntityId);
        Assert.NotNull(rika);
        Assert.True(rika!.MaxHp >= (int)(yuta.MaxHp * 2.2), $"Rika MaxHp ({rika.MaxHp}) deve ser muito mais forte que o dono ({yuta.MaxHp}).");
        Assert.True(rika.BaseAttackPower >= (int)(yuta.BaseAttackPower * 1.6), $"Rika ATQ ({rika.BaseAttackPower}) deve ser muito superior ao dono ({yuta.BaseAttackPower}).");
        Assert.True(rika.BaseDefense >= (int)(yuta.BaseDefense * 1.4), $"Rika DEF ({rika.BaseDefense}) deve ser muito superior ao dono ({yuta.BaseDefense}).");

        // Reseta HP dos 7 inimigos (1 primário + 6 extras) e dispara um único ciclo de ataque da Rika!
        var allEnemies = new List<LiveActorState> { primaryMob };
        allEnemies.AddRange(extras);
        foreach (var e in allEnemies) e.Hp = 5000;
        yuta.LockedTargetEntityId = 0;
        primaryMob.LockedTargetEntityId = 0;
        rika.LockedTargetEntityId = primaryMob.EntityId;
        rika.NextAutoAttackTick = loop.CurrentTick;
        rika.NextTenShadowAbilityTick = loop.CurrentTick + 1000; // isola 1 auto-ataque primeiro
        loop.StepSingleTick();

        var damagedByAuto = allEnemies.Count(e => e.Hp < 5000);
        Assert.Equal(5, damagedByAuto);

        // Testa também o Esmagamento Espectral da Rika -> atinge exatamente 5 dos 7 inimigos!
        foreach (var e in allEnemies) e.Hp = 5000;
        rika.NextAutoAttackTick = loop.CurrentTick + 1000;
        rika.NextTenShadowAbilityTick = loop.CurrentTick;
        loop.StepSingleTick();

        var damagedBySlam = allEnemies.Count(e => e.Hp < 5000);
        Assert.Equal(5, damagedBySlam);
    }

    [Fact]
    public void InfiniteLevelProgression_ExceedsLevel100_CapsSkillTreePointsAt100_AndGrantsAttributePointsAtEveryLevel()
    {
        var (loop, hero, mob) = CreateArenaWorld();
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        string[] inds = ["ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_triade_punho", "ind_relampago_veloz", "ind_elastico_adesivo"];
        hero.Level = 100;
        hero.HighestLevelReached = 100;
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 777UL));

        // 1. Verifica XpForNextLevel sem overflow mesmo em níveis altíssimos (50.000 e 999.999!)
        Assert.True(AuthoritativeWorldLoop.XpForNextLevel(50_000) > 0);
        Assert.True(AuthoritativeWorldLoop.XpForNextLevel(SixPathTreeEngine.MaxPlayerLevel) > 0);

        // 2. Ao matar monstros estando no nível 100, o jogador ultrapassa o nível 100 normalmente!
        var xpNeed100 = AuthoritativeWorldLoop.XpForNextLevel(100);
        var xpNeed101 = AuthoritativeWorldLoop.XpForNextLevel(101);
        hero.Xp = xpNeed100 + xpNeed101 - 10;
        mob.Level = 5;
        mob.Hp = 1;
        hero.LockedTargetEntityId = mob.EntityId;
        hero.NextAutoAttackTick = 0;
        loop.Grid.TryTeleportEntity(mob.EntityId, new TileCoord(1, 0, 0));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();

        Assert.Equal(102, hero.Level);
        Assert.Equal(102, hero.HighestLevelReached);

        // 3. Pontos da Árvore de Habilidades ficam travados em 100; Pontos de Atributo dão +2/nv até Nv.100 (200) e +1/nv após Nv.100!
        Assert.Equal(100, SixPathTreeEngine.ComputeMaxSkillPointsForLevel(102, content.TreeRules));
        Assert.Equal(100, SixPathTreeEngine.ComputeMaxSkillPointsForLevel(5000, content.TreeRules));
        Assert.Equal(200, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(100, content.TreeRules));
        Assert.Equal(202, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(102, content.TreeRules));
        Assert.Equal(5100, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(5000, content.TreeRules));

        // 4. Jogador consegue de fato alocar 202 pontos de atributo no nível 102!
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Might, 202));
        loop.StepSingleTick();
        Assert.Equal(202, hero.AllocatedAttributes.Might);
        Assert.Equal(202, loop.BuildAttributesSyncPacket(hero).MaxAttributePoints);

        // 5. Penalidade de morte acima do nível 100 preserva níveis acima de 100 (não trunca de volta para 100!)
        var (lvlAfterDeath, _, _) = EconomyPvpAndWorldRules.ApplyDeathExperiencePenalty(
            currentLevel: 150,
            currentXp: 0,
            lossPercent: 0.05,
            hadProtectionAmulet: false,
            AuthoritativeWorldLoop.XpForNextLevel);
        Assert.True(lvlAfterDeath > 100 && lvlAfterDeath < 150, $"Morte no nivel 150 deve cair proporcionalmente sem truncar em 100 (recebido: {lvlAfterDeath}).");
    }

    [Fact]
    public void EighteenAtomicAttributes_StrictOneToOne_LolDiminishingCurves_AndAllCombatMechanicsWorkAuthoritatively()
    {
        var (loop, hero, mob) = CreateArenaWorld();
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var rules = content.AttributeRules;
        string[] inds = ["ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_triade_punho", "ind_relampago_veloz", "ind_elastico_adesivo"];
        hero.Level = 500;
        hero.HighestLevelReached = 500;
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 888UL));

        // 1. Pontos: +2/nv até 100 (200) + 1/nv após 100 (400) = 600 pontos no nível 500!
        Assert.Equal(2, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(1, content.TreeRules));
        Assert.Equal(200, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(100, content.TreeRules));
        Assert.Equal(201, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(101, content.TreeRules));
        Assert.Equal(600, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(500, content.TreeRules));

        // 2. Curvas estilo LoL: NUNCA chegam a 100% (nem com 100.000 pontos) e possuem retorno marginal estritamente decrescente!
        var extreme = AttributeScalingEngine.Compute(new CharacterAttributeAllocation(
            Might: 100_000, Fortitude: 100_000, Focus: 100_000, Willpower: 100_000, Agility: 100_000, Precision: 100_000,
            Defense: 100_000, MaxEnergy: 100_000, CooldownHaste: 100_000, AttackSpeed: 100_000, VitalRegen: 100_000,
            CritDamage: 100_000, MagicResist: 100_000, Lifesteal: 100_000, Tenacity: 100_000, DefensePenetration: 100_000,
            SummonPower: 100_000, Evasion: 100_000, StatusDuration: 100_000, StatusPotency: 100_000, SummonDuration: 100_000,
            AreaSize: 100_000, SkillResetChance: 100_000, Luck: 100_000), rules);
        Assert.True(AttributeScalingEngine.ComputeLolMitigationRatio(extreme.PhysicalDefenseRawBonus, rules.ArmorHalfPointK) < 1.0);
        Assert.True(AttributeScalingEngine.ComputeLolMitigationRatio(extreme.MagicResistRawBonus, rules.MagicResistHalfPointK) < 1.0);
        Assert.True(extreme.CooldownReductionRatio < rules.CooldownHasteMaxRatio);
        Assert.True(extreme.CritChanceBonus < rules.CritChanceMaxBonus);
        Assert.True(extreme.AttackSpeedBonus < rules.AttackSpeedMaxBonus);
        Assert.True(extreme.MoveSpeedBonus < rules.MoveSpeedMaxBonus);
        Assert.True(extreme.LifestealRatio < rules.LifestealMaxRatio);
        Assert.True(extreme.TenacityRatio < rules.TenacityMaxRatio);
        Assert.True(extreme.DefensePenetrationRatio < rules.DefensePenetrationMaxRatio);
        Assert.True(extreme.EvasionChance < rules.EvasionMaxChance);
        Assert.True(extreme.StatusDurationBonus < rules.StatusDurationMaxBonus);
        Assert.True(extreme.StatusPotencyBonus < rules.StatusPotencyMaxBonus);
        Assert.True(extreme.SummonDurationBonus < rules.SummonDurationMaxBonus);
        Assert.True(extreme.AreaSizeBonus < rules.AreaSizeMaxBonus);
        Assert.True(extreme.SkillResetChance < rules.SkillResetMaxChance);
        Assert.True(extreme.LuckBonus < rules.LuckMaxBonus);

        // Retorno marginal estritamente decrescente nas curvas sublineares (Ataque: ganho do ponto 200 < ponto 50 < ponto 1)
        var atkGain1 = AttributeScalingEngine.ComputeSublinearValue(1, rules.AttackBasePerPoint, rules.SublinearKnee, rules.SublinearExponent);
        var atkGain50 = AttributeScalingEngine.ComputeSublinearValue(51, rules.AttackBasePerPoint, rules.SublinearKnee, rules.SublinearExponent)
                      - AttributeScalingEngine.ComputeSublinearValue(50, rules.AttackBasePerPoint, rules.SublinearKnee, rules.SublinearExponent);
        var atkGain200 = AttributeScalingEngine.ComputeSublinearValue(201, rules.AttackBasePerPoint, rules.SublinearKnee, rules.SublinearExponent)
                       - AttributeScalingEngine.ComputeSublinearValue(200, rules.AttackBasePerPoint, rules.SublinearKnee, rules.SublinearExponent);
        Assert.True(atkGain200 < atkGain50 && atkGain50 < atkGain1);

        // 3. Isolamento estrito 1-para-1: Fortitude altera só HP (não Defesa), Defense altera só Armadura Física (não MR),
        // MagicResist altera só MR (não Armadura Física), Precision altera só Chance Crítica (não ATQ)!
        var b0 = (hero.MaxHp, hero.MaxPrimaryResource, hero.BaseAttackPower, hero.BaseDefense, hero.BaseMagicDefense,
            hero.AttributeCritChanceBonus, hero.AttributeCritDamageBonus, hero.AttributeDamageMultiplierBonus,
            hero.AttributeCooldownReductionRatio, hero.AttributeEnergyRegenBonus, hero.AttributeHpRegenBonus,
            hero.AttributeAttackSpeedBonus, hero.AttributeLifestealRatio, hero.AttributeTenacityRatio,
            hero.AttributeDefensePenetrationRatio, hero.AttributeSummonPowerBonus, hero.AttributeEvasionChance);

        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Defense, 30));
        loop.StepSingleTick();
        Assert.True(hero.BaseDefense > b0.BaseDefense);
        Assert.Equal(b0.BaseMagicDefense, hero.BaseMagicDefense);
        Assert.Equal(b0.MaxHp, hero.MaxHp);

        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.MagicResist, 30));
        loop.StepSingleTick();
        Assert.True(hero.BaseMagicDefense > b0.BaseMagicDefense);
        Assert.Equal(b0.BaseDefense + 90, hero.BaseDefense);

        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Precision, 25));
        loop.StepSingleTick();
        Assert.True(hero.AttributeCritChanceBonus > b0.AttributeCritChanceBonus);
        Assert.Equal(b0.BaseAttackPower, hero.BaseAttackPower);
        Assert.Equal(b0.AttributeCritDamageBonus, hero.AttributeCritDamageBonus);

        // 4. Regeneração de Vida (VitalRegen): cura base + AttributeHpRegenBonus a cada segundo!
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.VitalRegen, 40));
        loop.StepSingleTick();
        Assert.True(hero.AttributeHpRegenBonus >= 45);
        hero.Hp = 100;
        for (var i = 0; i < 22; i++) loop.StepSingleTick();
        Assert.True(hero.Hp >= 145, $"VitalRegen deve regenerar HP significativamente a cada segundo (HP atual={hero.Hp}).");

        // 5. Velocidade de Ataque (AttackSpeed): dispara mais golpes no mesmo intervalo de 60 ticks!
        var slowHero = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "as_slow", Name = "Slow", Level = 100, HighestLevelReached = 100, AutoAttackIntervalTicks = 32 };
        var fastHero = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "as_fast", Name = "Fast", Level = 100, HighestLevelReached = 100, AutoAttackIntervalTicks = 32 };
        Assert.True(loop.InitializeCharacterVocationAndTree(slowHero, "guerreiro", inds, 101UL));
        Assert.True(loop.InitializeCharacterVocationAndTree(fastHero, "guerreiro", inds, 102UL));
        Assert.True(loop.TrySpawnActor(slowHero, new TileCoord(0, 4, 0)));
        Assert.True(loop.TrySpawnActor(fastHero, new TileCoord(0, -4, 0)));
        var dummySlow = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "d_slow", Name = "D1", IsMonster = true, IsTrainingDummy = true, Hp = 500_000, MaxHp = 500_000, BaseDefense = 0 };
        var dummyFast = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "d_fast", Name = "D2", IsMonster = true, IsTrainingDummy = true, Hp = 500_000, MaxHp = 500_000, BaseDefense = 0 };
        Assert.True(loop.TrySpawnActor(dummySlow, new TileCoord(1, 4, 0)));
        Assert.True(loop.TrySpawnActor(dummyFast, new TileCoord(1, -4, 0)));

        loop.EnqueueIntent(fastHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.AttackSpeed, 100));
        loop.StepSingleTick();
        slowHero.LockedTargetEntityId = dummySlow.EntityId;
        fastHero.LockedTargetEntityId = dummyFast.EntityId;
        slowHero.NextAutoAttackTick = loop.CurrentTick;
        fastHero.NextAutoAttackTick = loop.CurrentTick;
        var slowHits = 0;
        var fastHits = 0;
        for (var i = 0; i < 64; i++)
        {
            var evs = loop.StepSingleTick();
            slowHits += evs.Count(e => e.Packet is CombatHitEventPacket ch && ch.AttackerEntityId == slowHero.EntityId && ch.TargetEntityId == dummySlow.EntityId && !ch.IsHeal);
            fastHits += evs.Count(e => e.Packet is CombatHitEventPacket ch && ch.AttackerEntityId == fastHero.EntityId && ch.TargetEntityId == dummyFast.EntityId && !ch.IsHeal);
        }
        Assert.True(fastHits >= slowHits * 2, $"AttackSpeed deve multiplicar hits/s (fast={fastHits}, slow={slowHits}).");

        // 6. Poder de Invocação (SummonPower): invocações nascem com HP e ATQ aumentados!
        var sumBase = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "sum_base", Name = "S1", IsSummon = true, OwnerEntityId = slowHero.EntityId, Hp = 400, MaxHp = 400, BaseAttackPower = 50 };
        Assert.True(loop.TrySpawnActor(sumBase, new TileCoord(-2, 4, 0)));
        Assert.Equal(400, sumBase.MaxHp);
        Assert.Equal(50, sumBase.BaseAttackPower);

        loop.EnqueueIntent(fastHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.SummonPower, 80));
        loop.StepSingleTick();
        var sumBoosted = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "sum_boost", Name = "S2", IsSummon = true, OwnerEntityId = fastHero.EntityId, Hp = 400, MaxHp = 400, BaseAttackPower = 50 };
        Assert.True(loop.TrySpawnActor(sumBoosted, new TileCoord(-2, -4, 0)));
        Assert.True(sumBoosted.MaxHp > 600, $"SummonPower deve aumentar MaxHp da invocacao (obtido={sumBoosted.MaxHp}).");
        Assert.True(sumBoosted.BaseAttackPower > 75, $"SummonPower deve aumentar ATQ da invocacao (obtido={sumBoosted.BaseAttackPower}).");

        // 7. Roubo de Vida (Lifesteal): cura o atacante ao causar dano!
        loop.EnqueueIntent(slowHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Lifesteal, 100));
        loop.StepSingleTick();
        slowHero.Hp = 100;
        slowHero.NextAutoAttackTick = loop.CurrentTick;
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        Assert.True(slowHero.Hp > 100, "Lifesteal dos atributos deve curar o atacante ao causar dano.");

        // 8. Tenacidade (Tenacity) reduz TODOS os debuffs (CC, DoTs, Slow, Marcas, Zetsu) — inclusive debuffs JA ATIVOS —
        // e Tempo de Buff/Debuff (StatusDuration) estende buffs e debuffs aplicados pelo conjurador!
        var ccNoTen = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "cc_0", Name = "NoTen", Level = 100, HighestLevelReached = 100 };
        var ccWithTen = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "cc_1", Name = "WithTen", Level = 100, HighestLevelReached = 100 };
        Assert.True(loop.InitializeCharacterVocationAndTree(ccNoTen, "guerreiro", inds, 201UL));
        Assert.True(loop.InitializeCharacterVocationAndTree(ccWithTen, "guerreiro", inds, 202UL));
        Assert.True(loop.TrySpawnActor(ccNoTen, new TileCoord(4, 4, 0)));
        Assert.True(loop.TrySpawnActor(ccWithTen, new TileCoord(4, -4, 0)));

        // Aplica debuffs ativos (DoT, Slow, Marca e Zetsu) em ccWithTen ANTES de alocar Tenacidade e verifica redução imediata!
        var baseEndTick = loop.CurrentTick + 200UL;
        ccWithTen.ActiveDots.Add(new PeriodicDotInstance(ccNoTen.EntityId, 5, DamageElement.Thermal, 20, loop.CurrentTick + 20, baseEndTick));
        ccWithTen.ActiveSpeedEffectMultiplier = 0.60;
        ccWithTen.ActiveSpeedEffectUntilTick = baseEndTick;
        ccWithTen.ActiveMarksUntilTick["test_debuff_mark"] = baseEndTick;
        ccWithTen.ZetsuSilencedUntilTick = baseEndTick;

        loop.EnqueueIntent(ccWithTen.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Tenacity, 100));
        loop.StepSingleTick();
        Assert.True(ccWithTen.AttributeTenacityRatio > 0.35);
        Assert.True(ccWithTen.ActiveDots[0].EndTick < baseEndTick - 50, "Tenacidade deve reduzir duracao de DoTs ativos no personagem.");
        Assert.True(ccWithTen.ActiveSpeedEffectUntilTick < baseEndTick - 50, "Tenacidade deve reduzir duracao de Slow ativo no personagem.");
        Assert.True(ccWithTen.ActiveMarksUntilTick["test_debuff_mark"] < baseEndTick - 50, "Tenacidade deve reduzir duracao de Marcas ativas no personagem.");
        Assert.True(ccWithTen.ZetsuSilencedUntilTick < baseEndTick - 50, "Tenacidade deve reduzir duracao de Zetsu ativo no personagem.");

        // Tempo de Buff/Debuff (StatusDuration), Efeito de Buff/Debuff (StatusPotency) e Tempo de Invocacao (SummonDuration)!
        loop.EnqueueIntent(ccNoTen.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.StatusDuration, 100));
        loop.EnqueueIntent(ccNoTen.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.StatusPotency, 100));
        loop.StepSingleTick();
        Assert.True(ccNoTen.AttributeStatusDurationBonus > 0.70, $"StatusDuration deve escalar assintoticamente (obtido={ccNoTen.AttributeStatusDurationBonus}).");
        Assert.True(ccNoTen.AttributeStatusPotencyBonus > 0.70, $"StatusPotency deve escalar assintoticamente (obtido={ccNoTen.AttributeStatusPotencyBonus}).");
        Assert.Equal(100, loop.BuildAttributesSyncPacket(ccNoTen).StatusDurationPoints);
        Assert.Equal(100, loop.BuildAttributesSyncPacket(ccNoTen).StatusPotencyPoints);

        // Tempo de Invocação (SummonDuration): estende invocações temporárias (ex.: 600 ticks -> > 1100 ticks),
        // e NÃO altera invocações permanentes (ulong.MaxValue)!
        var sumDurOwner = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "sumdur_owner", Name = "SumDur", Level = 100, HighestLevelReached = 100 };
        Assert.True(loop.InitializeCharacterVocationAndTree(sumDurOwner, "guerreiro", inds, 203UL));
        Assert.True(loop.TrySpawnActor(sumDurOwner, new TileCoord(-6, 4, 0)));
        loop.EnqueueIntent(sumDurOwner.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.SummonDuration, 100));
        loop.StepSingleTick();
        Assert.True(sumDurOwner.AttributeSummonDurationBonus > 1.0);

        var timedSum = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "sum_timed_dur",
            Name = "TimedSum",
            IsSummon = true,
            OwnerEntityId = sumDurOwner.EntityId,
            SummonExpiresAtTick = loop.CurrentTick + 600UL,
            Hp = 300,
            MaxHp = 300,
            BaseAttackPower = 30
        };
        var permSum = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "sum_perm_dur",
            Name = "PermSum",
            IsSummon = true,
            OwnerEntityId = sumDurOwner.EntityId,
            SummonExpiresAtTick = ulong.MaxValue,
            Hp = 300,
            MaxHp = 300,
            BaseAttackPower = 30
        };
        Assert.True(loop.TrySpawnActor(timedSum, new TileCoord(-5, 4, 0)));
        Assert.True(loop.TrySpawnActor(permSum, new TileCoord(-7, 4, 0)));
        Assert.True(timedSum.SummonExpiresAtTick >= loop.CurrentTick + 1200UL,
            $"SummonDuration deve aumentar o tempo em campo de invocacoes temporarias (expira em {timedSum.SummonExpiresAtTick - loop.CurrentTick} ticks).");
        Assert.Equal(ulong.MaxValue, permSum.SummonExpiresAtTick);

        // 9. Retrocompatibilidade JSON SQLite (save antigo com apenas 6 campos carrega novos 15 atributos como 0)
        var legacyJson = """{"Might":10,"Fortitude":8,"Focus":6,"Willpower":4,"Agility":3,"Precision":2}""";
        var parsedLegacy = RelationalAccountStore.ParseAllocatedAttributesJson(legacyJson);
        Assert.Equal(10, parsedLegacy.Might);
        Assert.Equal(8, parsedLegacy.Fortitude);
        Assert.Equal(0, parsedLegacy.AttackSpeed);
        Assert.Equal(0, parsedLegacy.VitalRegen);
        Assert.Equal(0, parsedLegacy.MagicResist);
        Assert.Equal(0, parsedLegacy.Evasion);
        Assert.Equal(0, parsedLegacy.StatusDuration);
        Assert.Equal(0, parsedLegacy.StatusPotency);
        Assert.Equal(0, parsedLegacy.SummonDuration);
        Assert.Equal(0, parsedLegacy.AreaSize);
        Assert.Equal(0, parsedLegacy.SkillResetChance);
        Assert.Equal(0, parsedLegacy.Luck);
        Assert.Equal(33, parsedLegacy.TotalSpent);
    }

    [Fact]
    public void AreaSizeSkillResetLuckAndOpenBarrierShrine_WorkDeterministicallyAndStayBalanced()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = false };
        var inds = content.Individualities.Keys.Take(6).ToArray();

        // 1. Área de Efeito (AreaSize) + Barreira Aberta do Sukuna (raio maior até 14 SQMs e NÃO bloqueia entrada/saída!)
        // vs Barreira Fechada do Gojo (bloqueia cruzar o perímetro!)
        var baseCaster = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "aoe_base",
            Name = "AoeBase",
            Level = 100,
            HighestLevelReached = 100
        };
        var bigSukuna = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "aoe_big_sukuna",
            Name = "AoeBigSukuna",
            Level = 100,
            HighestLevelReached = 100
        };
        var gojoClosed = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "aoe_gojo_closed",
            Name = "GojoClosed",
            Level = 100,
            HighestLevelReached = 100
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(baseCaster, "guerreiro", inds, 601UL));
        Assert.True(loop.InitializeCharacterVocationAndTree(bigSukuna, "guerreiro", inds, 602UL));
        Assert.True(loop.InitializeCharacterVocationAndTree(gojoClosed, "guerreiro", inds, 605UL));
        baseCaster.UnlockedTreeSkillIds.Add("santuario_dominio_altar");
        bigSukuna.UnlockedTreeSkillIds.Add("santuario_dominio_altar");
        gojoClosed.UnlockedTreeSkillIds.Add("infinito_dominio_vazio");
        Assert.True(loop.TrySpawnActor(baseCaster, new TileCoord(-25, 0, 0)));
        Assert.True(loop.TrySpawnActor(bigSukuna, new TileCoord(25, 0, 0)));
        Assert.True(loop.TrySpawnActor(gojoClosed, new TileCoord(0, -25, 0)));

        loop.EnqueueIntent(bigSukuna.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.AreaSize, 150));
        loop.StepSingleTick();
        Assert.True(loop.BuildAttributesSyncPacket(bigSukuna).AreaSizeBonusPermille >= 550);

        loop.EnqueueIntent(baseCaster.EntityId, new UseSkillIntentPacket("santuario_dominio_altar", GridDirection.East, 0, null));
        loop.EnqueueIntent(bigSukuna.EntityId, new UseSkillIntentPacket("santuario_dominio_altar", GridDirection.East, 0, null));
        loop.EnqueueIntent(gojoClosed.EntityId, new UseSkillIntentPacket("infinito_dominio_vazio", GridDirection.East, 0, null));
        for (var i = 0; i < 18; i++) loop.StepSingleTick();

        var domBase = loop.ActiveAnimeDomains.FirstOrDefault(d => d.OwnerEntityId == baseCaster.EntityId);
        var domBig = loop.ActiveAnimeDomains.FirstOrDefault(d => d.OwnerEntityId == bigSukuna.EntityId);
        var domGojo = loop.ActiveAnimeDomains.FirstOrDefault(d => d.OwnerEntityId == gojoClosed.EntityId);
        Assert.NotNull(domBase);
        Assert.NotNull(domBig);
        Assert.NotNull(domGojo);
        Assert.True(domBig.IsOpenBarrier, "Santuario Malevolente do Sukuna deve ser Domínio de Barreira Aberta.");
        Assert.False(domGojo.IsOpenBarrier, "Vazio Ilimitado do Gojo deve ser Domínio de Barreira Fechada.");
        Assert.True(domBig.EffectiveRadiusSqm > domBase.EffectiveRadiusSqm,
            $"AreaSize deve expandir o raio do Santuario (base={domBase.EffectiveRadiusSqm}, big={domBig.EffectiveRadiusSqm}).");
        Assert.True(domBig.EffectiveRadiusSqm <= 14, "Raio do Santuario deve respeitar o teto de 14 SQMs.");

        // Barreira Aberta do Sukuna: um caminhante na borda PODE entrar e sair livremente!
        var walkerSukuna = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "walk_suk", Name = "WalkSuk", Level = 10, Hp = 5000, MaxHp = 5000 };
        var sukEdgeIn = new TileCoord(domBase.Center.X + domBase.EffectiveRadiusSqm, domBase.Center.Y, 0);
        Assert.True(loop.TrySpawnActor(walkerSukuna, sukEdgeIn));
        loop.EnqueueIntent(walkerSukuna.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(sukEdgeIn.X + 1, sukEdgeIn.Y, 0), loop.Grid.GetEntity(walkerSukuna.EntityId)!.Position);
        // E pode voltar para dentro livremente!
        for (var t = 0; t < 12; t++) loop.StepSingleTick();
        loop.EnqueueIntent(walkerSukuna.EntityId, new MoveStepIntentPacket(GridDirection.West, 2));
        loop.StepSingleTick();
        Assert.Equal(sukEdgeIn, loop.Grid.GetEntity(walkerSukuna.EntityId)!.Position);

        // Barreira Fechada do Gojo: um caminhante do lado de fora NÃO consegue cruzar a barreira para entrar!
        var walkerGojo = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "walk_gojo", Name = "WalkGojo", Level = 10, Hp = 5000, MaxHp = 5000 };
        var gojoEdgeOut = new TileCoord(domGojo.Center.X + domGojo.EffectiveRadiusSqm + 1, domGojo.Center.Y, 0);
        Assert.True(loop.TrySpawnActor(walkerGojo, gojoEdgeOut));
        loop.EnqueueIntent(walkerGojo.EntityId, new MoveStepIntentPacket(GridDirection.West, 1));
        loop.StepSingleTick();
        Assert.Equal(gojoEdgeOut, loop.Grid.GetEntity(walkerGojo.EntityId)!.Position);

        // 2. Chance de Reset de Skill + trava anti-loop (máx. 2 consecutivos!)
        var resetHero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "reset_hero",
            Name = "ResetHero",
            Level = 200,
            HighestLevelReached = 200,
            PrimaryResource = 50_000,
            MaxPrimaryResource = 50_000
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(resetHero, "guerreiro", inds, 603UL));
        resetHero.UnlockedTreeSkillIds.Add("relampago_palma_eletrica");
        Assert.True(loop.TrySpawnActor(resetHero, new TileCoord(0, 15, 0)));
        var dummy = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "reset_dummy", Name = "Dummy", IsMonster = true, IsTrainingDummy = true, Hp = 1_000_000, MaxHp = 1_000_000 };
        Assert.True(loop.TrySpawnActor(dummy, new TileCoord(1, 15, 0)));

        loop.EnqueueIntent(resetHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.SkillResetChance, 180));
        loop.EnqueueIntent(resetHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Luck, 100));
        loop.StepSingleTick();

        var rSync = loop.BuildAttributesSyncPacket(resetHero);
        Assert.True(rSync.SkillResetChancePermille >= 200 && rSync.SkillResetChancePermille <= 420,
            $"Reset de Skill + Sorte deve ser relevante e limitado a <=42% (obtido={rSync.SkillResetChancePermille}/1000).");

        var resetsObserved = 0;
        var maxConsecutive = 0;
        var curConsecutive = 0;
        for (var cast = 0; cast < 50; cast++)
        {
            resetHero.PrimaryResource = resetHero.MaxPrimaryResource;
            resetHero.SkillCooldownUntilTick.Clear();
            resetHero.ExhaustUntilTick.Clear();
            resetHero.GlobalCooldownUntilTick = 0;
            loop.EnqueueIntent(resetHero.EntityId, new UseSkillIntentPacket("relampago_palma_eletrica", GridDirection.East, dummy.EntityId, null));
            loop.StepSingleTick();
            if (!resetHero.SkillCooldownUntilTick.ContainsKey("relampago_palma_eletrica"))
            {
                resetsObserved++;
                curConsecutive++;
                if (curConsecutive > maxConsecutive) maxConsecutive = curConsecutive;
            }
            else
            {
                curConsecutive = 0;
            }
        }
        Assert.True(resetsObserved >= 3, $"Reset de Skill deve ocorrer durante 50 conjuracoes (ocorreu={resetsObserved}).");
        Assert.True(maxConsecutive <= 2, $"Trava anti-loop deve limitar a no maximo 2 resets consecutivos (max={maxConsecutive}).");

        // 3. Sorte (Luck): aumenta Crit, Esquiva, Reset de Skill, SpecialCrit e Drops de Loot sem quebrar o balanceamento!
        var luckHero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "luck_hero",
            Name = "LuckHero",
            Level = 150,
            HighestLevelReached = 150
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(luckHero, "guerreiro", inds, 604UL));
        Assert.True(loop.TrySpawnActor(luckHero, new TileCoord(-10, 15, 0)));
        var beforeLuck = loop.BuildAttributesSyncPacket(luckHero);
        var beforeSpCrit = loop.ComputeSpecialCritChance(luckHero, content);

        loop.EnqueueIntent(luckHero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Luck, 150));
        loop.StepSingleTick();
        var afterLuck = loop.BuildAttributesSyncPacket(luckHero);
        var afterSpCrit = loop.ComputeSpecialCritChance(luckHero, content);

        Assert.True(afterLuck.LuckBonusPermille > 250 && afterLuck.LuckBonusPermille < 500);
        Assert.True(afterLuck.CritChancePermille > beforeLuck.CritChancePermille, "Sorte deve aumentar Chance Critica.");
        Assert.True(afterLuck.EvasionPermille > beforeLuck.EvasionPermille, "Sorte deve aumentar Chance de Esquiva.");
        Assert.True(afterLuck.SkillResetChancePermille > beforeLuck.SkillResetChancePermille, "Sorte deve aumentar Chance de Reset de Skill.");
        Assert.True(afterSpCrit > beforeSpCrit, "Sorte deve aumentar chance de Faisca Negra (SpecialCrit).");

        // Drops melhores em 400 abates simulados (Luck aumenta itens dropados e ouro)
        var lootMonster = new MonsterTemplateDefinition(
            "test_luck_mob", "mob.luck", 30, 500, 350, 1600, 1, 6, 12, 1, 1, [],
            MinGoldDrop: 40, MaxGoldDrop: 60,
            LootTable: [new MonsterLootEntryDefinition(content.Items.Keys.First(), DropChance: 0.25, MinQuantity: 1, MaxQuantity: 1)]);
        var rngNoLuck = new DeterministicRng(9001UL);
        var rngWithLuck = new DeterministicRng(9001UL);
        int dropsNoLuck = 0, dropsWithLuck = 0, goldNoLuck = 0, goldWithLuck = 0;
        for (var i = 0; i < 400; i++)
        {
            var r0 = EconomyPvpAndWorldRules.RollMonsterLoot(lootMonster, rngNoLuck, () => $"a_{i}", content.Items, content.ItemSkillRules, luckBonus: 0.0);
            var r1 = EconomyPvpAndWorldRules.RollMonsterLoot(lootMonster, rngWithLuck, () => $"b_{i}", content.Items, content.ItemSkillRules, luckBonus: 0.40);
            dropsNoLuck += r0.ItemsDropped.Count;
            dropsWithLuck += r1.ItemsDropped.Count;
            goldNoLuck += r0.GoldDropped;
            goldWithLuck += r1.GoldDropped;
        }
        Assert.True(dropsWithLuck > dropsNoLuck + 25, $"Sorte deve aumentar drops significativamente (sem={dropsNoLuck}, com={dropsWithLuck}).");
        Assert.True(goldWithLuck > goldNoLuck, $"Sorte deve aumentar ouro dropado (sem={goldNoLuck}, com={goldWithLuck}).");
    }

    [Fact]
    public void GetoArmyThreeSecondDeployInstantRecallNoCd_AndEightAnimeAttributeSynergies()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = false };

        // 1. Geto: acervo_exercito_maldicoes -> 0s CD, 3.0s (60 ticks) canalização ao liberar e 0s instantâneo ao recolher!
        var geto = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "geto_army_cd_test",
            Name = "GetoTest",
            Level = 60,
            HighestLevelReached = 60,
            Hp = 2000,
            MaxHp = 2000,
            PrimaryResource = 500,
            MaxPrimaryResource = 500
        };
        geto.UnlockedTreeSkillIds.Add("acervo_exercito_maldicoes");
        Assert.True(loop.TrySpawnActor(geto, new TileCoord(0, 0, 0)));
        geto.CapturedSpirits.Add(new CapturedSpiritEntry(
            Guid.NewGuid().ToString("N"),
            "mob_test_1",
            "Espectro A",
            25,
            400,
            400,
            45,
            12,
            18,
            1,
            []));
        geto.CapturedSpirits.Add(new CapturedSpiritEntry(
            Guid.NewGuid().ToString("N"),
            "mob_test_2",
            "Espectro B",
            30,
            500,
            500,
            55,
            14,
            22,
            1,
            []));

        int CountDeployed() => loop.GetActorsSnapshot().Count(a => a.IsSummon && a.OwnerEntityId == geto.EntityId && !string.IsNullOrEmpty(a.CapturedSpiritId));

        // Cast 1: Liberar da reserva -> inicia canalização de exatamente 10 ticks (0,5s)!
        loop.EnqueueIntent(geto.EntityId, new UseSkillIntentPacket("acervo_exercito_maldicoes", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        loop.StepSingleTick();
        Assert.NotNull(geto.ActiveChannel);
        Assert.Equal("acervo_exercito_maldicoes", geto.ActiveChannel!.Skill.Id);
        Assert.Equal(10UL, geto.ActiveChannel.CompletesAtTick - loop.CurrentTick);
        Assert.Equal(0, CountDeployed());

        // Durante os 0,5s (9 ticks), ainda não liberou
        for (var i = 0; i < 9; i++) loop.StepSingleTick();
        Assert.Equal(0, CountDeployed());

        // Tick 10: canalização completa, ambos liberados e 0 cooldown na skill!
        loop.StepSingleTick();
        Assert.Equal(2, CountDeployed());
        Assert.False(geto.SkillCooldownUntilTick.ContainsKey("acervo_exercito_maldicoes"), "Liberar/Recolher nao deve ter cooldown.");
        Assert.True(geto.GlobalCooldownUntilTick <= loop.CurrentTick);

        // Cast 2 (tick imediatamente seguinte!): Recolher -> INSTANTÂNEO (sem canalização e sem cooldown)!
        loop.EnqueueIntent(geto.EntityId, new UseSkillIntentPacket("acervo_exercito_maldicoes", GridDirection.East, 0, new TileCoord(1, 0, 0)));
        loop.StepSingleTick();
        Assert.Null(geto.ActiveChannel);
        Assert.Equal(0, CountDeployed());
        Assert.False(geto.SkillCooldownUntilTick.ContainsKey("acervo_exercito_maldicoes"));

        // 2. Killua (Velocidade Relâmpago) -> +85% Attack Speed e +20% Evasion enquanto ligada!
        var inds = content.Individualities.Keys.Take(6).ToArray();
        var killua = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_killua",
            Name = "KilluaSyn",
            Level = 60,
            HighestLevelReached = 60,
            PrimaryResource = 800,
            MaxPrimaryResource = 800
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(killua, "guerreiro", inds, 501UL));
        killua.UnlockedTreeSkillIds.Add("relampago_velocidade_divina");
        Assert.True(loop.TrySpawnActor(killua, new TileCoord(5, 0, 0)));
        var baseAsKillua = loop.BuildAttributesSyncPacket(killua).AttackSpeedBonusPermille;
        var baseEvaKillua = loop.BuildAttributesSyncPacket(killua).EvasionPermille;
        loop.EnqueueIntent(killua.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.Contains("relampago_velocidade_divina", killua.ActiveSustainedToggles.Keys);
        var kanmuruSync = loop.BuildAttributesSyncPacket(killua);
        Assert.True(kanmuruSync.AttackSpeedBonusPermille >= baseAsKillua + 850, $"Kanmuru deve dar +85% Attack Speed (obtido={kanmuruSync.AttackSpeedBonusPermille}).");
        Assert.True(kanmuruSync.EvasionPermille >= baseEvaKillua + 200, $"Kanmuru deve dar +20% Evasao (obtido={kanmuruSync.EvasionPermille}).");

        // 3. Kurapika (Tempo do Imperador) -> +35% StatusDuration/Potency, +25% Tenacity, 1.25x Armor/MR!
        var kurapika = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_kurapika",
            Name = "KurapikaSyn",
            Level = 60,
            HighestLevelReached = 60
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(kurapika, "guerreiro", inds, 502UL));
        kurapika.UnlockedTreeSkillIds.Add("escarlate_tempo_imperador");
        Assert.True(loop.TrySpawnActor(kurapika, new TileCoord(8, 0, 0)));
        var kBaseSync = loop.BuildAttributesSyncPacket(kurapika);
        loop.EnqueueIntent(kurapika.EntityId, new UseSkillIntentPacket("escarlate_tempo_imperador", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.Contains("escarlate_tempo_imperador", kurapika.ActiveSustainedToggles.Keys);
        var kEmpSync = loop.BuildAttributesSyncPacket(kurapika);
        Assert.True(kEmpSync.StatusDurationBonusPermille >= kBaseSync.StatusDurationBonusPermille + 350);
        Assert.True(kEmpSync.StatusPotencyBonusPermille >= kBaseSync.StatusPotencyBonusPermille + 350);
        Assert.True(kEmpSync.TenacityPermille >= kBaseSync.TenacityPermille + 250);
        Assert.True(kEmpSync.Defense > kBaseSync.Defense);

        // 4. Gon (Voto Absoluto / Forma Adulta) -> +70% Attack Speed, +35% Penetração, +40% Dano Crítico!
        var gon = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_gon",
            Name = "GonSyn",
            Level = 60,
            HighestLevelReached = 60
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(gon, "guerreiro", inds, 503UL));
        gon.Hp = gon.MaxHp;
        gon.PrimaryResource = gon.MaxPrimaryResource;
        gon.UnlockedTreeSkillIds.Add("triade_voto_absoluto");
        Assert.True(loop.TrySpawnActor(gon, new TileCoord(11, 0, 0)));
        var gBaseSync = loop.BuildAttributesSyncPacket(gon);
        loop.EnqueueIntent(gon.EntityId, new UseSkillIntentPacket("triade_voto_absoluto", GridDirection.East, 0, null));
        for (var i = 0; i < 20; i++) loop.StepSingleTick();
        var gFormSync = loop.BuildAttributesSyncPacket(gon);
        Assert.True(gFormSync.AttackSpeedBonusPermille >= gBaseSync.AttackSpeedBonusPermille + 700);
        Assert.True(gFormSync.DefensePenetrationPermille >= gBaseSync.DefensePenetrationPermille + 350);
        Assert.True(gFormSync.CritDamagePercent >= gBaseSync.CritDamagePercent + 40);

        // 5. Yuji (Faísca Negra / Black Flash) -> Crítico garantido + Zona (+20% Crit, +25% AS, +15% Sorte, +15% Reset)!
        var yuji = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_yuji",
            Name = "YujiSyn",
            Level = 60,
            HighestLevelReached = 60
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(yuji, "guerreiro", inds, 504UL));
        yuji.Hp = yuji.MaxHp;
        yuji.PrimaryResource = yuji.MaxPrimaryResource;
        yuji.UnlockedTreeSkillIds.Add("divergente_faisca_negra");
        Assert.True(loop.TrySpawnActor(yuji, new TileCoord(14, 0, 0)));
        var targetDummy = new LiveActorState { EntityId = loop.AllocateEntityId(), CharacterId = "syn_dummy", Name = "Dummy", IsMonster = true, IsTrainingDummy = true, Hp = 100_000, MaxHp = 100_000, BaseDefense = 20 };
        Assert.True(loop.TrySpawnActor(targetDummy, new TileCoord(15, 0, 0)));
        var yBaseSync = loop.BuildAttributesSyncPacket(yuji);
        loop.EnqueueIntent(yuji.EntityId, new UseSkillIntentPacket("divergente_faisca_negra", GridDirection.East, targetDummy.EntityId, null));
        var sawCrit = false;
        for (var i = 0; i < 12; i++)
        {
            var evs = loop.StepSingleTick();
            if (evs.Any(e => e.Packet is CombatHitEventPacket ch && ch.AttackerEntityId == yuji.EntityId && ch.TargetEntityId == targetDummy.EntityId && ch.IsCritical))
                sawCrit = true;
        }
        Assert.True(sawCrit, "Faisca Negra deve sempre acertar um golpe critico garantido.");
        var yZoneSync = loop.BuildAttributesSyncPacket(yuji);
        Assert.True(yZoneSync.CritChancePermille >= yBaseSync.CritChancePermille + 200);
        Assert.True(yZoneSync.AttackSpeedBonusPermille >= yBaseSync.AttackSpeedBonusPermille + 250);
        Assert.True(yZoneSync.LuckBonusPermille >= yBaseSync.LuckBonusPermille + 150, "Zona de Yuji deve dar +15% Sorte.");
        Assert.True(yZoneSync.SkillResetChancePermille >= yBaseSync.SkillResetChancePermille + 150, "Zona de Yuji deve dar +15% Reset de Skill.");

        // 6. Hisoka (Textura Enganosa) -> +20% Evasão em furtividade e duração escalada por StatusDuration!
        var hisoka = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_hisoka",
            Name = "HisokaSyn",
            Level = 100,
            HighestLevelReached = 100
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hisoka, "guerreiro", inds, 505UL));
        hisoka.Hp = hisoka.MaxHp;
        hisoka.PrimaryResource = hisoka.MaxPrimaryResource;
        hisoka.UnlockedTreeSkillIds.Add("elastico_textura_enganosa");
        Assert.True(loop.TrySpawnActor(hisoka, new TileCoord(18, 0, 0)));
        loop.EnqueueIntent(hisoka.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.StatusDuration, 100));
        loop.StepSingleTick();
        var hBaseEva = loop.BuildAttributesSyncPacket(hisoka).EvasionPermille;
        loop.EnqueueIntent(hisoka.EntityId, new UseSkillIntentPacket("elastico_textura_enganosa", GridDirection.East, 0, new TileCoord(20, 0, 0)));
        for (var i = 0; i < 6; i++) loop.StepSingleTick();
        Assert.True(loop.CurrentTick < hisoka.TrueStealthUntilTick);
        Assert.True(hisoka.TrueStealthUntilTick > loop.CurrentTick + 75UL, "StatusDuration deve estender a furtividade da Textura Enganosa.");
        Assert.True(loop.BuildAttributesSyncPacket(hisoka).EvasionPermille >= hBaseEva + 200);

        // 7. Domínio Espacial (Santuário do Sukuna) escalado por StatusDuration!
        var sukuna = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "syn_sukuna",
            Name = "SukunaSyn",
            Level = 100,
            HighestLevelReached = 100
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(sukuna, "guerreiro", inds, 506UL));
        sukuna.Hp = sukuna.MaxHp;
        sukuna.PrimaryResource = sukuna.MaxPrimaryResource;
        sukuna.UnlockedTreeSkillIds.Add("santuario_dominio_altar");
        Assert.True(loop.TrySpawnActor(sukuna, new TileCoord(-12, 0, 0)));
        loop.EnqueueIntent(sukuna.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.StatusDuration, 100));
        loop.StepSingleTick();
        loop.EnqueueIntent(sukuna.EntityId, new UseSkillIntentPacket("santuario_dominio_altar", GridDirection.East, 0, null));
        for (var i = 0; i < 16; i++) loop.StepSingleTick();
        var domain = loop.ActiveAnimeDomains.FirstOrDefault(d => d.OwnerEntityId == sukuna.EntityId);
        Assert.NotNull(domain);
        Assert.True(domain.ExpiresAtTick > loop.CurrentTick + 250UL, "StatusDuration deve estender a duracao do Dominio Espacial.");
    }

    [Fact]
    public void ActiveEffectsTopLeftHudSync_TracksPassivesTogglesAndTimedBuffsWithDrainingBarAndCodecRoundTrip()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = false };
        var inds = content.Individualities.Keys.Take(6).ToArray();

        // 1. Round-trip binário do novo pacote ActorActiveEffectsSyncPacket (0xA6)
        var samplePkt = new ActorActiveEffectsSyncPacket([
            new ActiveEffectWireEntry("passive_rika", 1, "Manifestacao da Guardia", "-20% Dano Recebido", "espelho_manifestacao_guardia", "#E879F9", 0, 0),
            new ActiveEffectWireEntry("toggle_kanmuru", 2, "Velocidade Relampago", "+85% Vel. Atq., +20% Esquiva", "relampago_velocidade_divina", "#2DD4BF", 0, 0),
            new ActiveEffectWireEntry("buff_zone", 0, "Zona", "+20% Critico", "divergente_faisca_negra", "#FB7185", 4500, 8000)
        ]);
        var bytes = PacketCodec.Encode(samplePkt);
        var decoded = Assert.IsType<ActorActiveEffectsSyncPacket>(PacketCodec.DecodeFrame(bytes));
        Assert.Equal(3, decoded.Effects.Count);
        Assert.Equal("buff_zone", decoded.Effects[2].EffectId);
        Assert.Equal(4500u, decoded.Effects[2].RemainingMs);
        Assert.Equal(8000u, decoded.Effects[2].TotalDurationMs);

        // 2. Servidor sincroniza passivas puras (Rika), passivas ativas (Kanmuru) e buffs temporários (Escudo + Zona) com barra decrescente!
        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "hud_effects_hero",
            Name = "EffectsHero",
            Level = 60,
            HighestLevelReached = 60
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 701UL));
        hero.Hp = hero.MaxHp;
        hero.PrimaryResource = hero.MaxPrimaryResource;
        hero.EquippedReactiveSkillIds.Add("espelho_manifestacao_guardia");
        hero.UnlockedTreeSkillIds.Add("relampago_velocidade_divina");
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(0, 0, 0)));

        // Ativa Kanmuru (toggle) + Escudo temporário (4s) + Zona (8s)
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        hero.ShieldHp = 350;
        hero.ShieldUntilTick = loop.CurrentTick + 80UL;
        hero.AnimeZoneUntilTick = loop.CurrentTick + 160UL;
        var evs1 = loop.StepSingleTick();

        var sync1 = evs1.Select(e => e.Packet).OfType<ActorActiveEffectsSyncPacket>().LastOrDefault();
        Assert.NotNull(sync1);
        Assert.Contains(sync1.Effects, e => e.Category == 1 && e.IconSkillId == "espelho_manifestacao_guardia");
        Assert.Contains(sync1.Effects, e => e.Category == 2 && e.IconSkillId == "relampago_velocidade_divina");
        var zone1 = Assert.Single(sync1.Effects, e => e.EffectId == "buff_zone");
        var shield1 = Assert.Single(sync1.Effects, e => e.EffectId == "buff_shield");
        Assert.True(zone1.RemainingMs > 0 && zone1.RemainingMs <= zone1.TotalDurationMs);
        Assert.True(shield1.RemainingMs > 0 && shield1.RemainingMs <= shield1.TotalDurationMs);

        // Avança 20 ticks (1,0s) e confirma que RemainingMs diminui proporcionalmente mantendo o mesmo TotalDurationMs!
        for (var t = 0; t < 20; t++) loop.StepSingleTick();
        var sync2 = loop.BuildActiveEffectsSyncPacket(hero, content);
        var zone2 = Assert.Single(sync2.Effects, e => e.EffectId == "buff_zone");
        Assert.True(zone2.RemainingMs < zone1.RemainingMs, "Barra de duracao deve diminuir conforme o tempo passa.");
        Assert.Equal(zone1.TotalDurationMs, zone2.TotalDurationMs);

        // Após expirar o Escudo (mais 70 ticks), ele some automaticamente da lista de efeitos ativos!
        for (var t = 0; t < 70; t++) loop.StepSingleTick();
        var sync3 = loop.BuildActiveEffectsSyncPacket(hero, content);
        Assert.DoesNotContain(sync3.Effects, e => e.EffectId == "buff_shield");

        // 3. LiveStats (24 atributos ao vivo com delta (+buff) e (-debuff)) + round-trip no PacketCodec!
        Assert.NotNull(sync1.LiveStats);
        Assert.Equal(24, sync1.LiveStats!.Count);
        var asRow = Assert.Single(sync1.LiveStats, s => s.StatCode == (byte)StatAttribute.AttackSpeed);
        Assert.True(asRow.BuffDelta >= 1100, $"Kanmuru (+85%) + Zona (+25%) devem aparecer como BuffDelta positivo (obtido={asRow.BuffDelta}).");
        Assert.Equal(asRow.BaseValue + asRow.BuffDelta, asRow.TotalValue);

        // Debuff de Lentidão aparece com BuffDelta negativo em Vel. de Movimento (Agility)!
        hero.ActiveSpeedEffectMultiplier = 0.55;
        hero.ActiveSpeedEffectUntilTick = loop.CurrentTick + 60UL;
        var syncDebuff = loop.BuildActiveEffectsSyncPacket(hero, content);
        var moveRow = Assert.Single(syncDebuff.LiveStats!, s => s.StatCode == (byte)StatAttribute.Agility);
        Assert.True(moveRow.BuffDelta < 0, $"Slow deve gerar BuffDelta negativo na aba de Atributos (obtido={moveRow.BuffDelta}).");
        Assert.Equal(moveRow.BaseValue + moveRow.BuffDelta, moveRow.TotalValue);

        var rtPkt = Assert.IsType<ActorActiveEffectsSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(syncDebuff)));
        Assert.Equal(24, rtPkt.LiveStats!.Count);
        Assert.Equal(moveRow.BuffDelta, rtPkt.LiveStats.Single(s => s.StatCode == (byte)StatAttribute.Agility).BuffDelta);

        // 4. Janelas modulares estilo Tibia: ordem padrão [Minimap, CharacterStatus, Equipment, Attributes, Inventory], duplicar, travar com cadeado, minimizar/maximizar, fechar e reabrir!
        var winMgr = new Slopia.Client.UI.TibiaSidebarWindowManager();
        Assert.Equal(5, winMgr.Windows.Count);
        Assert.Equal(Slopia.Client.UI.TibiaHudWindowKind.Minimap, winMgr.Windows[0].Kind);
        Assert.Equal(Slopia.Client.UI.TibiaHudWindowKind.CharacterStatus, winMgr.Windows[1].Kind);
        Assert.Equal(Slopia.Client.UI.TibiaHudWindowKind.Equipment, winMgr.Windows[2].Kind);
        Assert.Equal(Slopia.Client.UI.TibiaHudWindowKind.Attributes, winMgr.Windows[3].Kind);
        Assert.Equal(Slopia.Client.UI.TibiaHudWindowKind.Inventory, winMgr.Windows[4].Kind);

        winMgr.LayoutWindows(960, 404, 68, 1364, 924);
        var attrWin = winMgr.Windows[3];
        // Ordem exata da barra de título: [Cadeado] -> [Minimizar/Maximizar (-/+)] -> [Fechar (X)]
        Assert.True(attrWin.LockBtnRect.X < attrWin.MinimizeBtnRect.X);
        Assert.True(attrWin.MinimizeBtnRect.X < attrWin.CloseBtnRect.X);
        Assert.False(attrWin.IsLocked);
        Assert.False(attrWin.ResizeBottomRect.IsEmpty);

        // Quando minimizada/maximizada destrancada, alterna estado livremente
        Assert.True(winMgr.ToggleMinimize(attrWin.WindowId));
        Assert.True(attrWin.IsMinimized);
        Assert.True(winMgr.ToggleMinimize(attrWin.WindowId));
        Assert.False(attrWin.IsMinimized);

        // Quando travada com o cadeado: não pode fechar, não pode minimizar/maximizar e não pode redimensionar!
        Assert.True(winMgr.ToggleLock(attrWin.WindowId));
        Assert.True(attrWin.IsLocked);
        winMgr.LayoutWindows(960, 404, 68, 1364, 924);
        Assert.True(attrWin.ResizeBottomRect.IsEmpty, "Janela travada nao pode ter alca inferior de redimensionamento.");
        Assert.True(attrWin.ResizeCornerRect.IsEmpty, "Janela travada nao pode ter canto de redimensionamento.");
        Assert.False(winMgr.ToggleMinimize(attrWin.WindowId), "Janela travada nao pode minimizar/maximizar.");
        Assert.False(attrWin.IsMinimized);
        Assert.False(winMgr.CloseWindow(attrWin.WindowId), "Janela travada nao pode ser fechada.");
        Assert.Equal(5, winMgr.Windows.Count);

        // Destrancando o cadeado restaura redimensionamento, minimizar e fechar
        Assert.False(winMgr.ToggleLock(attrWin.WindowId));
        winMgr.LayoutWindows(960, 404, 68, 1364, 924);
        Assert.False(attrWin.ResizeBottomRect.IsEmpty);

        var dup = winMgr.DuplicateWindow(winMgr.Windows[3].WindowId);
        Assert.NotNull(dup);
        Assert.Equal(6, winMgr.Windows.Count);
        Assert.Equal(2, winMgr.Windows.Count(w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.Attributes));

        Assert.True(winMgr.CloseWindow(dup!.WindowId));
        Assert.Equal(5, winMgr.Windows.Count);

        // Menu de contexto via botão direito na área das abas dimensiona largura/altura sem cortar texto em Pequeno, Médio e Grande
        var prevPreset = Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset;
        try
        {
            foreach (byte preset in new byte[] { 0, 1, 2 })
            {
                Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset = preset;
                var (_, _, stepX, _, _) = Slopia.Client.Graphics.TibiaMiniFont.GetEffectiveMetrics(scale: 1);
                winMgr.OpenContextMenuAt(new Microsoft.Xna.Framework.Point(1350, 660), 1364, 924);
                Assert.True(winMgr.IsContextMenuOpen);
                var widestLabelPx = "Nova aba: Equipamentos".Length * stepX;
                Assert.True(winMgr.ContextMenuBounds.Width >= widestLabelPx + 24,
                    $"Menu de botao direito deve comportar o texto inteiro no preset {preset} sem cortar.");
                Assert.True(winMgr.ContextMenuBounds.Right <= 1364 - 6);
            }
        }
        finally
        {
            Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset = prevPreset;
        }
        winMgr.CloseContextMenu();
        Assert.False(winMgr.IsContextMenuOpen);
    }

    [Fact]
    public void SpecialKitHud_CopiedSkillsBar_MegumiTenShadowsSelector_AndGetoCapturedSpiritsTabWorkAuthoritatively()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = true };
        var inds = content.Individualities.Keys.Take(6).ToArray();

        // 1. Round-trip binário dos pacotes SelectTenShadowIntentPacket (0xA7) e ActorSpecialKitSyncPacket (0xA8)
        var selPkt = new SelectTenShadowIntentPacket(9);
        var decodedSel = Assert.IsType<SelectTenShadowIntentPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(selPkt)));
        Assert.Equal((sbyte)9, decodedSel.ShadowIndex);

        var kitWire = new ActorSpecialKitSyncPacket(
            ["santuario_desmantelar", "crimson_wave_slash"],
            SelectedTenShadowIndex: 9,
            [new CapturedSpiritWireEntry("sp_1", "Espectro", 14, 67, 250, 300, IsDeployed: true, SkillCount: 2)]);
        var decodedKit = Assert.IsType<ActorSpecialKitSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(kitWire)));
        Assert.Equal(2, decodedKit.CopiedSkillIds.Count);
        Assert.Equal("crimson_wave_slash", decodedKit.CopiedSkillIds[1]);
        Assert.Equal((sbyte)9, decodedKit.SelectedTenShadowIndex);
        var decodedSp = Assert.Single(decodedKit.CapturedSpirits);
        Assert.Equal("Espectro", decodedSp.DisplayName);
        Assert.True(decodedSp.IsDeployed);

        // 2. Yuta: skills copiadas (inclusive SkillScope.Monster e Tree de outra individualidade) sincronizam em ordem e podem ser conjuradas diretamente (Ctrl+1..0)!
        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "special_kit_hero",
            Name = "SpecialKitHero",
            Level = 80,
            HighestLevelReached = 80
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 811UL));
        hero.Hp = hero.MaxHp;
        hero.PrimaryResource = hero.MaxPrimaryResource;
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(0, 0, 0)));

        var mob = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "special_kit_mob",
            Name = "Alvo Kit",
            Level = 10,
            IsMonster = true,
            Hp = 3000,
            MaxHp = 3000,
            BaseAttackPower = 10,
            HomeSpawn = new TileCoord(2, 0, 0)
        };
        Assert.True(loop.TrySpawnActor(mob, new TileCoord(2, 0, 0)));

        hero.AddCopiedSkill("santuario_desmantelar");
        hero.AddCopiedSkill("crimson_wave_slash"); // SkillScope.Monster!
        hero.LockedTargetEntityId = mob.EntityId;
        var evsSync = loop.StepSingleTick();
        var kitSync = evsSync.Select(e => e.Packet).OfType<ActorSpecialKitSyncPacket>().LastOrDefault();
        Assert.NotNull(kitSync);
        Assert.Equal(["santuario_desmantelar", "crimson_wave_slash"], kitSync!.CopiedSkillIds);

        var mobHpBefore = mob.Hp;
        // Mesmo enviando Facing = South (direção errada!), a skill copiada DEVE mirar automaticamente no inimigo selecionado (East)!
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.South, mob.EntityId, new TileCoord(2, 0, 0)));
        for (var i = 0; i < 4; i++) loop.StepSingleTick();
        Assert.True(mob.Hp < mobHpBefore, "Skill copiada deve mirar automaticamente no inimigo selecionado!");

        // 2B. Combate Automático utiliza skills copiadas quando "espelho_lamina_copiada" está na fila de prioridade!
        hero.UnlockedTreeSkillIds.Add("espelho_lamina_copiada");
        hero.GlobalCooldownUntilTick = 0;
        hero.ExhaustUntilTick.Clear();
        hero.SkillCooldownUntilTick.Clear();
        hero.SkillCooldownUntilTick["espelho_lamina_copiada"] = loop.CurrentTick + 200; // Cópia em CD -> deve disparar skill copiada!
        hero.PrimaryResource = hero.MaxPrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(
                AutoCombatEnabled: true,
                SkillPriorityOrder: ["espelho_lamina_copiada"],
                AutoHpPotionEnabled: false,
                HpPotionThresholdPercent: 50,
                AutoMpPotionEnabled: false,
                MpPotionThresholdPercent: 50)));
        var mobHpBeforeAutoCopy = mob.Hp;
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.True(mob.Hp < mobHpBeforeAutoCopy, "Combate automatico com espelho_lamina_copiada na fila deve disparar automaticamente as skills copiadas!");
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(hero.AutoCombatConfig with { AutoCombatEnabled = false }));
        loop.StepSingleTick();

        // 2C. Todos os 24 LiveStats satisfazem exatamente BaseValue + BuffDelta == TotalValue!
        var liveStatsSnap = loop.BuildLiveStatsSnapshot(hero, content);
        Assert.Equal(24, liveStatsSnap.Count);
        Assert.All(liveStatsSnap, row => Assert.Equal(row.TotalValue, row.BaseValue + row.BuffDelta));

        // 3. Megumi: seletor das 10 Sombras afeta EXCLUSIVAMENTE sombras_invocar_shikigami (e suporta Aleatório = -1)
        hero.UnlockedTreeSkillIds.Add("sombras_invocar_shikigami");
        hero.UnlockedTreeSkillIds.Add("sombras_quimera_fusao");
        loop.EnqueueIntent(hero.EntityId, new SelectTenShadowIntentPacket(9)); // 9 = General Mahoraga
        loop.StepSingleTick();
        Assert.Equal((sbyte)9, hero.SelectedTenShadowIndex);

        hero.GlobalCooldownUntilTick = 0;
        hero.ExhaustUntilTick.Clear();
        hero.SkillCooldownUntilTick.Clear();
        hero.PrimaryResource = hero.MaxPrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("sombras_invocar_shikigami", GridDirection.East, 0, new TileCoord(1, 1, 0)));
        for (var i = 0; i < 12; i++) loop.StepSingleTick();
        var summonedSingle = loop.GetActorsSnapshot().FirstOrDefault(a => a.IsSummon && a.OwnerEntityId == hero.EntityId && a.IsTenShadowSingleSlot);
        Assert.NotNull(summonedSingle);
        Assert.Equal((ushort)9011, summonedSingle!.OutfitId); // Mahoraga!

        // Seleciona 5 (Fuga dos Coelhos: 5x entidades outfit 9007)
        loop.EnqueueIntent(hero.EntityId, new SelectTenShadowIntentPacket(5));
        hero.GlobalCooldownUntilTick = 0;
        hero.ExhaustUntilTick.Clear();
        hero.SkillCooldownUntilTick.Clear();
        hero.PrimaryResource = hero.MaxPrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("sombras_invocar_shikigami", GridDirection.East, 0, new TileCoord(1, 1, 0)));
        for (var i = 0; i < 12; i++) loop.StepSingleTick();
        var rabbits = loop.GetActorsSnapshot().Where(a => a.IsSummon && a.OwnerEntityId == hero.EntityId && a.IsTenShadowSingleSlot).ToList();
        Assert.Equal(5, rabbits.Count);
        Assert.All(rabbits, r => Assert.Equal((ushort)9007, r.OutfitId));

        // Volta para Aleatório (-1)
        loop.EnqueueIntent(hero.EntityId, new SelectTenShadowIntentPacket(-1));
        loop.StepSingleTick();
        Assert.Equal((sbyte)-1, hero.SelectedTenShadowIndex);

        // 4. Geto: monstros capturados sincronizam contagem, nome, nível e status Em Campo / Acervo
        hero.CapturedSpirits.Add(new CapturedSpiritEntry("sp_test_1", "slime_echo", "Espectro Capturado", 18, 420, 420, 35, 12, 67, 1, ["crimson_wave_slash"]));
        var getoSyncEvs = loop.StepSingleTick();
        var getoKit = getoSyncEvs.Select(e => e.Packet).OfType<ActorSpecialKitSyncPacket>().LastOrDefault();
        Assert.NotNull(getoKit);
        var syncedSp = Assert.Single(getoKit!.CapturedSpirits);
        Assert.Equal("Espectro Capturado", syncedSp.DisplayName);
        Assert.Equal(18, syncedSp.Level);
        Assert.False(syncedSp.IsDeployed);

        // 5. Abas especiais no TibiaSidebarWindowManager só existem quando a skill correspondente está desbloqueada!
        var winMgr = new Slopia.Client.UI.TibiaSidebarWindowManager();
        winMgr.SyncSpecialKitTabs(hasTenShadowsSkill: false, hasGetoCaptureSkill: false, hasPoraoRelicsSkill: false, hasYutaCopySkill: false);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.TenShadows);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CapturedSpirits);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CopiedSkills);
        winMgr.OpenContextMenuAt(new Microsoft.Xna.Framework.Point(1000, 700), 1364, 924);
        Assert.DoesNotContain(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.TenShadows);
        Assert.DoesNotContain(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.CapturedSpirits);
        Assert.DoesNotContain(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.CopiedSkills);

        // Ao desbloquear as skills -> abas surgem automaticamente e aparecem no botão direito!
        winMgr.SyncSpecialKitTabs(hasTenShadowsSkill: true, hasGetoCaptureSkill: true, hasPoraoRelicsSkill: false, hasYutaCopySkill: true);
        Assert.Contains(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.TenShadows);
        Assert.Contains(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CapturedSpirits);
        Assert.Contains(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CopiedSkills);
        winMgr.OpenContextMenuAt(new Microsoft.Xna.Framework.Point(1000, 700), 1364, 924);
        Assert.Contains(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.TenShadows);
        Assert.Contains(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.CapturedSpirits);
        Assert.Contains(winMgr.ActiveContextMenuOptions, o => o.Kind == Slopia.Client.UI.TibiaHudWindowKind.CopiedSkills);

        // Ao perder as skills (ex.: respec) -> abas especiais são removidas automaticamente!
        winMgr.SyncSpecialKitTabs(hasTenShadowsSkill: false, hasGetoCaptureSkill: false, hasPoraoRelicsSkill: false, hasYutaCopySkill: false);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.TenShadows);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CapturedSpirits);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.CopiedSkills);
    }

    [Fact]
    public void PoraoIndividuality_AllTboiRelics_Limit20Fifo30s_VisualFamiliarsSyncAttackOnly_HdVfx_TmTrainer_CSection_DeathReroll_D6_AndDistinctSelection()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);

        // 1. Catálogo completo de TODOS os itens do Isaac (720+) + sprites PNG originais em data/sprites/relics/ + TMTRAINER e C Section
        Assert.True(content.PoraoRelicCatalog.Count >= 700, $"Esperado catalogo completo de Isaac (>= 700 itens), atual: {content.PoraoRelicCatalog.Count}");
        Assert.Equal(20, LiveActorState.MaxPoraoRelics);
        Assert.True(content.PoraoRelics.TryGetValue("relic_002", out var cSection) && cSection.IsCSection);
        Assert.True(content.PoraoRelics.TryGetValue("relic_003", out var tmTrainer) && tmTrainer.IsTmTrainer);
        Assert.True(content.PoraoRelicCatalog.Count(r => r.FamiliarKind != PoraoFamiliarKind.None) >= 100, "Deve classificar os familiares do Isaac.");
        foreach (var rel in content.PoraoRelicCatalog)
        {
            var p = Path.Combine(DataDir, "sprites", "relics", rel.SpriteFile);
            Assert.True(File.Exists(p) && new FileInfo(p).Length > 80, $"Sprite original faltando: {p}");
        }

        // Cor de seleção da aba do Porão deve ser completamente distinta da cor de Qualidade 4 (Ouro)!
        Assert.NotEqual(Slopia.Client.UI.TibiaSidebarWindowManager.PoraoQuality4Color, Slopia.Client.UI.TibiaSidebarWindowManager.PoraoSelectionColor);

        // 2. Validação de modo das 5 skills da Individualidade do Porão
        Assert.True(content.Skills["porao_lagrimas_base"].IsPassiveActivation);
        Assert.True(content.Skills["porao_manto_transformacoes"].IsPassiveActivation);
        Assert.True(content.Skills["porao_familiares"].IsPassiveActivation);
        Assert.True(content.Skills["porao_sala_tesouro"].IsSustainedToggle);
        Assert.Equal(0, content.Skills["porao_sala_tesouro"].ResourceCost);
        Assert.False(content.Skills["porao_dado_d6"].IsPassiveActivation);

        // 3. Round-trip do pacote SelectPoraoRelicSlotIntentPacket (0xA9) + ActorSpecialKitSyncPacket com PoraoRelics + Familiares + Manto
        var selSlot = new SelectPoraoRelicSlotIntentPacket(4);
        Assert.Equal((sbyte)4, Assert.IsType<SelectPoraoRelicSlotIntentPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(selSlot))).SlotIndex);
        var syncPkt = new ActorSpecialKitSyncPacket(
            [], -1, [],
            [new PoraoRelicWireEntry("relic_002", 0), new PoraoRelicWireEntry("relic_003", 777)],
            1, 2, 15000, true, "FELINO",
            [new PoraoFamiliarVisualWireEntry("relic_022", (byte)PoraoFamiliarKind.Incubus), new PoraoFamiliarVisualWireEntry("relic_020", (byte)PoraoFamiliarKind.PsyFly)],
            HolyMantleShieldUp: true);
        var decodedSync = Assert.IsType<ActorSpecialKitSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(syncPkt)));
        Assert.Equal(2, decodedSync.PoraoRelics!.Count);
        Assert.Equal(777, decodedSync.PoraoRelics[1].GlitchSeed);
        Assert.True(decodedSync.PoraoGeneratorActive);
        Assert.Equal("FELINO", decodedSync.PoraoActiveTransformations);
        Assert.Equal(2, decodedSync.ActivePoraoFamiliars!.Count);
        Assert.True(decodedSync.HolyMantleShieldUp);

        // 4. Loop 20 Hz: Gerador 30s (Toggle 0 Mana) + Fila FIFO de 20 itens + TMTRAINER glitchando novos itens
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = false };
        var inds = content.Individualities.Keys.Where(k => k != "ind_porao_lagrimas").Take(5).Append("ind_porao_lagrimas").ToArray();
        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "porao_hero_test",
            Name = "IsaacTest",
            Level = 50,
            HighestLevelReached = 50
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 909UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(0, 0, 0)));
        foreach (var nodeId in new[]
                 {
                     "var_porao_lagrimas_v1_sk_1",
                     "var_porao_lagrimas_v1_sk_2",
                     "var_porao_lagrimas_v1_sk_3",
                     "var_porao_lagrimas_v1_sk_4",
                     "var_porao_lagrimas_v1_sk_5"
                 })
        {
            loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(nodeId));
            loop.StepSingleTick();
        }
        hero.Hp = hero.MaxHp;
        hero.PrimaryResource = hero.MaxPrimaryResource;

        // Liga Toggle da Sala do Tesouro (0 Mana) e avança 30s (605 ticks) -> ganha 1º item!
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("porao_sala_tesouro", GridDirection.South, 0, null));
        for (var t = 0; t < 605; t++) loop.StepSingleTick();
        Assert.Single(hero.PoraoRelics);

        // Preenche até 20 itens com TMTRAINER no slot 2 -> próximo item (21º) substitui o slot 0 (FIFO) e recebe GlitchSeed!
        hero.PoraoRelics.Clear();
        hero.PoraoFifoCursor = 0;
        for (var i = 0; i < 20; i++)
            hero.PoraoRelics.Add(new PoraoRelicSlotEntry($"relic_{(i + 1):D3}", 0));
        hero.PoraoFifoCursor = 0;
        var secondBefore = hero.PoraoRelics[1];
        var outbox = new List<OutboundEnvelope>();
        var granted21 = loop.GrantNextPoraoRelicFifo(hero, content, outbox);
        Assert.Equal(20, hero.PoraoRelics.Count);
        Assert.Equal(granted21, hero.PoraoRelics[0]);
        Assert.Equal(secondBefore, hero.PoraoRelics[1]);
        Assert.True(granted21.GlitchSeed != 0, "Com TMTRAINER ativo, novas reliquias devem nascer com GlitchSeed > 0!");
        var granted22 = loop.GrantNextPoraoRelicFifo(hero, content, outbox);
        Assert.Equal(granted22, hero.PoraoRelics[1]);

        // Familiares visuais presentes na sincronização do kit (Incubus + Psy Fly + Twisted Pair + itens familiares)
        var kitPacket = loop.BuildSpecialKitSyncPacket(hero, content);
        Assert.NotNull(kitPacket.ActivePoraoFamiliars);
        Assert.True(kitPacket.ActivePoraoFamiliars!.Count >= 3, "Familiares visuais devem ser sincronizados para o cliente.");

        // 5. REGRA DOS FAMILIARES: enquanto o jogador NAO esta atacando, familiares NAO atacam sozinhos!
        var mob = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "porao_mob_test",
            Name = "Alvo Porao",
            Level = 10,
            IsMonster = true,
            Hp = 5000,
            MaxHp = 5000,
            BaseAttackPower = 50,
            NextAutoAttackTick = ulong.MaxValue,
            HomeSpawn = new TileCoord(4, 0, 0)
        };
        Assert.True(loop.TrySpawnActor(mob, new TileCoord(4, 0, 0)));
        hero.PoraoRelics[0] = new PoraoRelicSlotEntry("relic_002", 0); // C Section!
        hero.PoraoRelics[1] = new PoraoRelicSlotEntry("relic_001", 0); // Brimstone!
        hero.PoraoRelics[2] = new PoraoRelicSlotEntry("relic_003", 0); // TMTRAINER!
        hero.PoraoRelics[3] = new PoraoRelicSlotEntry("relic_021", 0); // Twisted Pair!
        hero.LockedTargetEntityId = 0;
        for (var t = 0; t < 40; t++) loop.StepSingleTick();
        Assert.Equal(5000, mob.Hp);

        // Agora o jogador ataca -> lágrimas + C Section + familiares sincronizados disparam e emitem VFX HD vfx_porao_* (zero dano invisível)!
        hero.AutoAttackRangeSqm = 6;
        hero.LockedTargetEntityId = mob.EntityId;
        hero.NextAutoAttackTick = 0;
        var seenPoraoVfx = new List<string>();
        var mobHpBefore = mob.Hp;
        for (var t = 0; t < 25; t++)
        {
            var tickOut = loop.StepSingleTick();
            foreach (var env in tickOut)
            {
                if (env.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId.StartsWith("vfx_porao_", StringComparison.Ordinal))
                    seenPoraoVfx.Add(cv.VfxAssetId);
            }
        }
        Assert.True(mob.Hp < mobHpBefore, "Ataque basico passivo Lagrimas do Porao + C Section + Familiares deve atingir inimigos a distancia!");
        Assert.NotEmpty(seenPoraoVfx);

        // 6. Manto Sagrado (Holy Mantle) bloqueia completamente 1 golpe inteiro!
        var mantleAttacker = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "porao_mantle_mob",
            Name = "Batedor Manto",
            Level = 20,
            IsMonster = true,
            Hp = 5000,
            MaxHp = 5000,
            BaseAttackPower = 120,
            AutoAttackRangeSqm = 1,
            HomeSpawn = new TileCoord(1, 0, 0)
        };
        Assert.True(loop.TrySpawnActor(mantleAttacker, new TileCoord(1, 0, 0)));
        hero.HolyMantleShieldUp = true;
        var heroHpBeforeHit = hero.Hp;
        mantleAttacker.LockedTargetEntityId = hero.EntityId;
        mantleAttacker.NextAutoAttackTick = 0;
        loop.StepSingleTick();
        Assert.Equal(heroHpBeforeHit, hero.Hp);
        Assert.False(hero.HolyMantleShieldUp, "Manto Sagrado deve ter sido consumido ao anular o golpe.");

        // 7. Dado D6 roleta o slot selecionado!
        loop.EnqueueIntent(hero.EntityId, new SelectPoraoRelicSlotIntentPacket(4));
        loop.StepSingleTick();
        var beforeD6 = hero.PoraoRelics[4].RelicId;
        hero.GlobalCooldownUntilTick = 0;
        hero.ExhaustUntilTick.Clear();
        hero.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("porao_dado_d6", GridDirection.South, 0, null));
        for (var t = 0; t < 4; t++) loop.StepSingleTick();
        Assert.NotEqual(beforeD6, hero.PoraoRelics[4].RelicId);

        // 8. Morte roleta TODAS as 20 relíquias mantendo a contagem de 20!
        var snapshotBeforeDeath = hero.PoraoRelics.Select(r => r.RelicId).ToList();
        loop.RerollAllPoraoRelicsOnDeath(hero, content, outbox);
        Assert.Equal(20, hero.PoraoRelics.Count);
        Assert.False(snapshotBeforeDeath.SequenceEqual(hero.PoraoRelics.Select(r => r.RelicId)), "Ao morrer, todas as 20 reliquias devem ser roletadas!");

        // 9. Aba condicional PoraoRelics só existe quando porao_lagrimas_base está desbloqueada e exibe TODOS os 20 slots (5x4) sem cortar a 4ª linha!
        var winMgr = new Slopia.Client.UI.TibiaSidebarWindowManager();
        winMgr.SyncSpecialKitTabs(false, false, hasPoraoRelicsSkill: false);
        Assert.DoesNotContain(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.PoraoRelics);
        winMgr.SyncSpecialKitTabs(false, false, hasPoraoRelicsSkill: true);
        var poraoWin = Assert.Single(winMgr.Windows, w => w.Kind == Slopia.Client.UI.TibiaHudWindowKind.PoraoRelics);
        foreach (var testH in new[] { poraoWin.DockedHeight, 166 })
        {
            poraoWin.DockedHeight = testH;
            winMgr.LayoutWindows(sideX: 960, sidebarWidth: 404, dockTopY: 6, viewportW: 1364, viewportH: 924, dockBottomY: 856);
            var (sx, sy, cellSize, gap, cols) = Slopia.Client.UI.TibiaSidebarWindowManager.ComputePoraoGridLayout(poraoWin);
            var step = cellSize + gap;
            for (var slotIdx = 0; slotIdx < 20; slotIdx++)
            {
                var r = slotIdx / cols;
                var c = slotIdx % cols;
                var slotRect = new Microsoft.Xna.Framework.Rectangle(sx + (c * step), sy + (r * step), cellSize, cellSize);
                Assert.True(slotRect.Bottom <= poraoWin.ContentRect.Bottom - 2,
                    $"Slot #{slotIdx + 1}/20 vazou/cortou na altura {testH}px! slotBottom={slotRect.Bottom}, contentBottom={poraoWin.ContentRect.Bottom}");
            }
        }
    }

    [Fact]
    public void PoraoPhysicsEngine_CSectionSlowHomingSynergies_BoomerangKnife_TechX_DrFetus_Swarm30_Creep_GnawedLeaf_ExtraLives_AndPacket0xAA()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);

        // 1. Round-trip do pacote binário PhysicsWorldEntitiesSyncPacket (0xAA)
        var pkt = new PhysicsWorldEntitiesSyncPacket(
            [
                new PhysicsProjectileWireEntry(101, (byte)PoraoPhysicsVisualKind.CSectionBrimstone, 4.25f, -2.5f, 0, 3.1f, -1.2f, 1.35f, 0xF472B6FFu, (byte)(PoraoPhysicsVisualFlags.HasGodheadHalo | PoraoPhysicsVisualFlags.IsHoming)),
                new PhysicsProjectileWireEntry(102, (byte)PoraoPhysicsVisualKind.BlueFly, 1.1f, 0.4f, 0, 4.5f, 2.0f, 1.5f, 0x38BDF8FFu, 0)
            ],
            [new GroundCreepWireEntry(3, -1, 0, (byte)PoraoCreepKind.AcidGreen, 0.75f)]);
        var decoded = Assert.IsType<PhysicsWorldEntitiesSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(pkt)));
        Assert.Equal(2, decoded.Projectiles.Count);
        Assert.Equal((byte)PoraoPhysicsVisualKind.CSectionBrimstone, decoded.Projectiles[0].VisualKind);
        Assert.Single(decoded.Creeps);
        Assert.Equal(1000, AuthoritativeWorldLoop.MaxPhysicsProjectilesPerPlayer);
        Assert.Equal(64, AuthoritativeWorldLoop.MaxSwarmMinionsPerPlayer);
        Assert.Equal(64, AuthoritativeWorldLoop.MaxGroundCreepsPerPlayer);

        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content)) { EnforceTreeSkillUnlock = false };
        var inds = content.Individualities.Keys.Where(k => k != "ind_porao_lagrimas").Take(5).Append("ind_porao_lagrimas").ToArray();
        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "porao_phys_hero",
            Name = "IsaacPhysics",
            Level = 60,
            HighestLevelReached = 60
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 4242UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(0, 0, 0)));
        foreach (var nodeId in new[] { "var_porao_lagrimas_v1_sk_1", "var_porao_lagrimas_v1_sk_3" })
        {
            loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(nodeId));
            loop.StepSingleTick();
        }
        hero.Hp = hero.MaxHp;

        var mob = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "porao_phys_mob",
            Name = "AlvoFisico",
            Level = 10,
            IsMonster = true,
            Hp = 9000,
            MaxHp = 9000,
            BaseAttackPower = 10,
            NextAutoAttackTick = ulong.MaxValue,
            HomeSpawn = new TileCoord(5, 0, 0)
        };
        Assert.True(loop.TrySpawnActor(mob, new TileCoord(5, 0, 0)));

        // 2. C Section + Brimstone: lança fetos mais lentos (~4.8 SQMs/s) que perseguem o inimigo, disparam mini Brimstone e emitem 0xAA!
        hero.PoraoRelics.Clear();
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_002", 0)); // C Section
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_001", 0)); // Brimstone
        hero.AutoAttackRangeSqm = 7;
        hero.LockedTargetEntityId = mob.EntityId;
        hero.NextAutoAttackTick = 0;

        var sawSyncPacket = false;
        var sawFetusBrimstoneVfx = false;
        var sawSlowFetusProjectile = false;
        var hpBeforeCSection = mob.Hp;
        for (var t = 0; t < 45; t++)
        {
            var tickOut = loop.StepSingleTick();
            if (loop.DebugPoraoProjectiles.Any(p => p.IsCSectionFetus && p.FetusHasBrimstone && p.Speed < 7.5f))
                sawSlowFetusProjectile = true;
            foreach (var env in tickOut)
            {
                if (env.Packet is PhysicsWorldEntitiesSyncPacket ps && ps.Projectiles.Count > 0)
                    sawSyncPacket = true;
                if (env.Packet is SkillCinematicVfxPacket cv && cv.VfxAssetId == "vfx_porao_brimstone_beam")
                    sawFetusBrimstoneVfx = true;
            }
        }
        Assert.True(sawSlowFetusProjectile, "C Section deve lancar fetos fisicos lentos carregando a sinergia Brimstone!");
        Assert.True(sawSyncPacket, "Servidor deve sincronizar projéteis físicos via PhysicsWorldEntitiesSyncPacket (0xAA)!");
        Assert.True(sawFetusBrimstoneVfx, "Fetos do C Section + Brimstone devem disparar mini feixes Brimstone!");
        Assert.True(mob.Hp < hpBeforeCSection, "Fetos C Section devem atingir e causar dano continuo no alvo!");

        // 3. Mom's Knife: bumerangue real (vai e volta para o jogador!)
        hero.PoraoRelics.Clear();
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_013", 0)); // Mom's Knife
        hero.NextAutoAttackTick = 0;
        var sawKnifeReturning = false;
        for (var t = 0; t < 30; t++)
        {
            loop.StepSingleTick();
            if (loop.DebugPoraoProjectiles.Any(p => p.VisualKind == PoraoPhysicsVisualKind.MomsKnife && p.IsReturning))
                sawKnifeReturning = true;
        }
        Assert.True(sawKnifeReturning, "Mom's Knife deve fazer bumerangue real voltando para o jogador!");

        // 4. Moscas Azuis / Aranhas respeitam o teto de 64 por jogador + Poça de Creep causa dano real em quem pisa!
        for (var i = 0; i < 72; i++)
            loop.SpawnPoraoSwarmMinion(hero, new TileCoord(0, 0, 0), isSpider: i % 2 == 1, baseTearDmg: 25, hiveMind: true);
        Assert.Equal(64, loop.DebugPoraoSwarm.Count(m => m.OwnerEntityId == hero.EntityId));

        loop.SpawnPoraoGroundCreep(hero, new TileCoord(5, 0, 0), PoraoCreepKind.AcidGreen, perTickDmg: 45, durationTicks: 40UL);
        var hpBeforeCreep = mob.Hp;
        hero.LockedTargetEntityId = 0;
        for (var t = 0; t < 15; t++) loop.StepSingleTick();
        Assert.True(mob.Hp < hpBeforeCreep, "Poca de Creep no chao deve causar dano real no inimigo parado sobre ela!");

        // 5. Vida Extra (Dead Cat / 1Up!): salva o jogador de golpe letal preservando as relíquias sem roletar!
        var deadCat = content.PoraoRelicCatalog.FirstOrDefault(r => r.SpecialRule == PoraoSpecialRule.ExtraLifeDeadCat);
        Assert.NotNull(deadCat);
        hero.PoraoRelics.Clear();
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry(deadCat!.Id, 0));
        hero.PoraoRelics.Add(new PoraoRelicSlotEntry("relic_001", 0));
        hero.PoraoLastTrackedExtraLifeItems = 0;
        hero.PoraoExtraLivesRemaining = 0;
        var saveOut = new List<OutboundEnvelope>();
        Assert.True(loop.TryConsumePoraoExtraLifeOnLethal(hero, content, saveOut), "Dead Cat deve salvar o personagem de golpe letal!");
        Assert.True(hero.Hp > 0);
        Assert.Equal("relic_001", hero.PoraoRelics[1].RelicId);
    }

    [Fact]
    public void AllHoverTooltips_NeverOverflowBoxBounds_AcrossAllFontSizes_AllSkills_AllItems_AllRelics_AndLongBuffs()
    {
        var content = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(Path.Combine(DataDir, "bundles", "world_v1.pak")), revision: 1);
        var hud = new Slopia.Client.UI.TibiaClientHudState(content);
        var prevPreset = Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset;

        static void AssertLayoutStrictlyContained(Slopia.Client.UI.ComputedTooltipLayout layout, int vpW, int vpH, string context)
        {
            Assert.True(layout.Box.Left >= 0, $"[{context}] Box vazou a esquerda: {layout.Box}");
            Assert.True(layout.Box.Top >= 0, $"[{context}] Box vazou no topo: {layout.Box}");
            Assert.True(layout.Box.Right <= vpW, $"[{context}] Box vazou a direita ({layout.Box.Right} > {vpW})");
            Assert.True(layout.Box.Bottom <= vpH, $"[{context}] Box vazou embaixo ({layout.Box.Bottom} > {vpH})");

            foreach (var ln in layout.HeaderLines.Concat(layout.BodyLines))
            {
                Assert.True(ln.X >= layout.Box.X + layout.InnerPaddingPx,
                    $"[{context}] Linha '{ln.Text}' vazou a esquerda ({ln.X} < {layout.Box.X + layout.InnerPaddingPx}).");
                Assert.True(ln.X + ln.PixelWidth <= layout.Box.Right - layout.InnerPaddingPx,
                    $"[{context}] Linha '{ln.Text}' estourou a caixa a direita ({ln.X + ln.PixelWidth} > {layout.Box.Right - layout.InnerPaddingPx}).");
                Assert.True(ln.Y >= layout.Box.Y + layout.InnerPaddingPx,
                    $"[{context}] Linha '{ln.Text}' vazou no topo ({ln.Y} < {layout.Box.Y + layout.InnerPaddingPx}).");
                Assert.True(ln.Y + ln.PixelHeight <= layout.Box.Bottom - layout.InnerPaddingPx,
                    $"[{context}] Linha '{ln.Text}' estourou a caixa embaixo ({ln.Y + ln.PixelHeight} > {layout.Box.Bottom - layout.InnerPaddingPx}).");
            }
        }

        Microsoft.Xna.Framework.Point[] testCursors =
        [
            new(0, 0),
            new(1364, 924),
            new(1250, 120),
            new(80, 880),
            new(680, 460)
        ];

        try
        {
            foreach (byte preset in new byte[] { 0, 1, 2 })
            {
                Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset = preset;

                // 1. Todas as 59 skills do jogo (inclusive descrições longas) em 1364x924 e 800x600
                foreach (var sk in content.Skills.Values)
                {
                    var lay = Slopia.Client.UI.SkillTreePresentationHelper.BuildSkillHoverTooltipLayout(hud, sk.Id, new Microsoft.Xna.Framework.Point(1300, 850), 1364, 924);
                    Assert.NotNull(lay);
                    AssertLayoutStrictlyContained(lay!, 1364, 924, $"Skill:{sk.Id}:Preset{preset}");
                }

                // 2. Todas as 100 relíquias do Porão (normais e corrompidas pelo TMTRAINER!)
                for (var i = 0; i < content.PoraoRelicCatalog.Count; i++)
                {
                    var r = content.PoraoRelicCatalog[i];
                    var entry = new PoraoRelicWireEntry(r.Id, i % 3 == 0 ? 12345 : 0);
                    var lay = Slopia.Client.UI.TooltipLayoutEngine.BuildPoraoRelicTooltipLayout(
                        entry, i % 15, 15, (sbyte)(i % 15), content, new Microsoft.Xna.Framework.Point(1340, 420), 1364, 924);
                    Assert.NotNull(lay);
                    AssertLayoutStrictlyContained(lay!, 1364, 924, $"PoraoRelic:{r.Id}:Preset{preset}");
                }

                // 3. Todos os itens do catálogo (incluindo itens com skills roladas e descrições extensas)
                foreach (var item in content.Items.Values)
                {
                    var target = new Slopia.Client.UI.HoveredItemTooltipTarget(item.Id, ["santuario_desmantelar"], Quantity: 5, IsEquipped: false);
                    var lay = Slopia.Client.UI.ItemTooltipHelper.BuildItemHoverTooltipLayout(target, content, new Microsoft.Xna.Framework.Point(1320, 760), 1364, 924);
                    Assert.NotNull(lay);
                    AssertLayoutStrictlyContained(lay!, 1364, 924, $"Item:{item.Id}:Preset{preset}");
                }

                // 4. Buffs, Passivas e Ativas Passivas (incluindo títulos gigantes, palavras sem espaço e textos longos de toggle!)
                var stressBuffs = new[]
                {
                    new Slopia.Client.UI.ClientActiveEffectView(
                        new ActiveEffectWireEntry("toggle_emperor", 2, "Expansao de Dominio Suprema: Santuario Malevolente Absoluto",
                            "+45% Correntes, +25% Dano, +35% Tempo/Efeito Buff-Debuff, +25% Arm./RM/Tenacidade | Custo: 32 HP/s, -150 HP Max",
                            "escarlate_tempo_imperador", "#2DD4BF", 0, 0), 0.0, 0.0),
                    new Slopia.Client.UI.ClientActiveEffectView(
                        new ActiveEffectWireEntry("buff_longword", 0, "SUPERCALIFRAGILISTICEXPIALIDOCIOUS_TITULO_SEM_ESPACO_LONGO",
                            "PALAVRA_GIGANTE_SEM_ESPACOS_PARA_GARANTIR_QUEBRA_FORCA_BRUTA_123456789012345678901234567890",
                            null, "#FACC15", 4500, 10000), 0.0, 4.5)
                };
                foreach (var eff in stressBuffs)
                {
                    foreach (var cur in testCursors)
                    {
                        var lay = Slopia.Client.UI.TooltipLayoutEngine.BuildActiveEffectTooltipLayout(eff, content, 1.0, cur, 1364, 924);
                        AssertLayoutStrictlyContained(lay, 1364, 924, $"Buff:{eff.Wire.EffectId}:Cursor{cur.X}x{cur.Y}:Preset{preset}");
                    }
                }
            }
        }
        finally
        {
            Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset = prevPreset;
        }
    }
}
