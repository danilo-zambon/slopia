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

        Assert.Equal(46, playerSkills.Count);
        Assert.Equal(6, monsterSkills.Count);
        Assert.Equal(12, payload.Individualities!.Count);
        Assert.Equal(12, payload.TreeVariants!.Count);

        var manifestPath = Path.Combine(DataDir, "sprites", "vfx", "vfx_manifest.json");
        Assert.True(File.Exists(manifestPath));
        var manifest = JsonSerializer.Deserialize<VfxManifestDocument>(
            File.ReadAllText(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(50, manifest.Assets.Count);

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
    public void Wave2_GetoStockpileAndUzumaki_MegumiMahoragaAdaptationAndShadowGarden_WorkAuthoritatively()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(3, 0, 0));

        // 1. Geto: Esfera de Absorção acumula cargas + Enxame invoca 2 centopeias -> Uzumaki consome TUDO escalando dano!
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_esfera_absorcao", GridDirection.East, target.EntityId, null));
        loop.StepSingleTick();
        Assert.True(caster.CurseStockpileStacks >= 1);

        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("acervo_enxame_centopeias", GridDirection.East, target.EntityId, new TileCoord(2, 0, 0)));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        var summonsBeforeUzumaki = loop.GetActorsSnapshot().Count(a => a.IsSummon && a.OwnerEntityId == caster.EntityId);
        Assert.True(summonsBeforeUzumaki >= 2, $"Esperado >=2 centopeias invocadas, encontrado {summonsBeforeUzumaki}.");

        // Uzumaki consome cargas + todas as invocações e dispara feixe espiral!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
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
        Assert.Equal(0, caster.CurseStockpileStacks);
        Assert.Equal(0, loop.GetActorsSnapshot().Count(a => a.IsSummon && a.OwnerEntityId == caster.EntityId));
        Assert.True(target.Hp < hpBeforeUzumaki);

        // 2. Megumi: General da Roda Dourada invoca guardião adaptativo que reduz dano a cada golpe recebido + Jardim de Sombras!
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_general_roda", GridDirection.East, 0, null));
        for (var i = 0; i < 22; i++) loop.StepSingleTick();
        var guardian = loop.GetActorsSnapshot().FirstOrDefault(a => a.IsSummon && a.IsAdaptiveGuardianSummon && a.OwnerEntityId == caster.EntityId);
        Assert.NotNull(guardian);
        Assert.Equal(0, guardian!.GuardianAdaptationStacks);

        // Inimigo ataca o guardião -> roda gira e acumula adaptação!
        var gPos = loop.Grid.GetEntity(guardian.EntityId)!.Position;
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(gPos.X + 1, gPos.Y, 0));
        target.LockedTargetEntityId = guardian.EntityId;
        target.NextAutoAttackTick = 0;
        for (var i = 0; i < 30; i++) loop.StepSingleTick();
        Assert.True(guardian.GuardianAdaptationStacks >= 1, "Roda Dourada deve acumular adaptacao ao receber golpes.");

        // Jardim de Sombras expande domínio ChimeraShadowGarden
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sombras_jardim_quimera", GridDirection.East, 0, null));
        for (var i = 0; i < 18; i++) loop.StepSingleTick();
        Assert.Contains(loop.ActiveAnimeDomains, d => d.Spec.DomainThemeId == "ChimeraShadowGarden");
    }

    [Fact]
    public void Wave2_YutaRikaToggleAndCursedSpeech_KurapikaEmperorTimeReserveHpDrainAndChainJail_WorkAuthoritatively()
    {
        var (loop, caster, target) = CreateArenaWorld();
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(2, 0, 0));

        // 1. Yuta: Manifestação da Guardiã (Toggle) + Decreto Vocal (freeze cone) + Raio Puro!
        caster.PrimaryResource = 500;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_manifestacao_guardia", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(caster.ActiveSustainedToggles.ContainsKey("espelho_manifestacao_guardia"));
        Assert.True(caster.AnimeOutputDamageMultiplier >= 1.30);

        caster.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_decreto_vocal", GridDirection.East, target.EntityId, new TileCoord(2, 0, 0)));
        for (var i = 0; i < 8; i++) loop.StepSingleTick();
        Assert.True(target.MovementLockedUntilTick > loop.CurrentTick, "Decreto Vocal deve paralisar inimigos no cone.");

        // Desliga Manifestação
        caster.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("espelho_manifestacao_guardia", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.False(caster.ActiveSustainedToggles.ContainsKey("espelho_manifestacao_guardia"));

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

        // Corrente Prisão: fixa corrente dourada (golden_chain) no 1º uso e puxa no 2º!
        loop.Grid.TryTeleportEntity(target.EntityId, new TileCoord(5, 0, 0));
        caster.GlobalCooldownUntilTick = 0;
        caster.ExhaustUntilTick.Clear();
        caster.SkillCooldownUntilTick.Clear();
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("escarlate_corrente_prisao", GridDirection.East, target.EntityId, null));
        var chainEvs = loop.StepSingleTick();
        Assert.Contains(chainEvs, e => e.Packet is ActiveTetherSyncPacket ts && ts.Tethers.Any(t => t.StyleKind == "golden_chain"));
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
}
