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
    public void Wave1_CleanCatalog_Has22AnimeSkills_ZeroLegacyPlayerSkills_ZeroIpLeaks_AndAllHdVfxPngsPresent()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.True(report.IsApproved, $"Approval failed: Schema={report.SchemaErrors.Count}, IP={report.IpLeaks.Count}");
        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);

        var playerSkills = payload.Skills.Where(s => s.Scope == SkillScope.Tree).ToList();
        var monsterSkills = payload.Skills.Where(s => s.Scope == SkillScope.Monster).ToList();

        Assert.Equal(22, playerSkills.Count);
        Assert.Equal(6, monsterSkills.Count);
        Assert.Equal(6, payload.Individualities!.Count);
        Assert.Equal(6, payload.TreeVariants!.Count);

        var manifestPath = Path.Combine(DataDir, "sprites", "vfx", "vfx_manifest.json");
        Assert.True(File.Exists(manifestPath));
        var manifest = JsonSerializer.Deserialize<VfxManifestDocument>(
            File.ReadAllText(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(26, manifest.Assets.Count);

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
        Assert.Contains(godEvents, e => e.Packet is ActorAuraAndChannelSyncPacket aa && aa.HasAfterimageTrail);
    }
}
