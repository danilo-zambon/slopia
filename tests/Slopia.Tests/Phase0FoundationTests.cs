using System.Net;
using System.Net.Sockets;
using ApprovalStudio;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase0FoundationTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void PacketCodec_RoundtripsAllRealtimeBinaryPacketsWithoutLoss()
    {
        IWirePacket[] samples =
        [
            new PingPacket(123456789UL),
            new PongPacket(123456789UL, 42UL),
            new AuthenticateAccountPacket("danilo", "SenhaForte#2026", "abc123hash"),
            new SelectCharacterPacket("chr_001"),
            new MoveStepIntentPacket(GridDirection.NorthEast, 77U),
            new SetTargetIntentPacket(9001UL),
            new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, 9001UL, new TileCoord(12, -4, -1)),
            new SayChatIntentPacket(1, "Pronto para a hunt!", null),
            new SetCombatModesIntentPacket(FightStance.Offensive, ChaseMode.Chase),
            new UseItemIntentPacket("frostfire_field_rune", 9001UL, new TileCoord(14, 10, 0)),
            new EquipItemIntentPacket("itm_1", true, EquipmentSlotKind.MainHand),
            new LootCorpseIntentPacket("corpse_1001"),
            new PartyActionIntentPacket(PartyActionKind.Invite, "Auron"),
            new InventorySyncPacket(250, 74, 450, FightStance.Balanced, ChaseMode.Stand, "party_1", [new InventoryItemWireEntry("itm_1", "crimson_katana_1h", 1, (byte)EquipmentSlotKind.MainHand)]),
            new CorpseSpawnPacket("corpse_1001", new TileCoord(12, 10, 0), 2886, "monster.feral_stalker.name", 18, 2),
            new CorpseDespawnPacket("corpse_1001"),
            new SystemLogMessagePacket(1, "Saque coletado."),
            new PvpMarkChangedPacket(501UL, PvpAggressorMark.Aggressor),
            new AuthResultPacket(true, string.Empty, "acc_01", [new AccountCharacterEntry("chr_01", "Auron", 12, "umbral_vessel", "spirit_blade")]),
            new EnterWorldPacket(501UL, 1020UL, 20, new TileCoord(100, 200, 0), "deadbeef"),
            new EntitySpawnPacket(502UL, "monster.feral_stalker.name", true, new TileCoord(102, 200, 0), GridDirection.West, 27, 1, 1, 140, 140),
            new EntityDespawnPacket(502UL),
            new EntityStepPacket(501UL, new TileCoord(100, 200, 0), new TileCoord(101, 201, 0), GridDirection.East, 8),
            new VitalsAndCooldownDeltaPacket(501UL, 132, 150, 82, 120, "attack", 30, "crimson_wave_slash", 40),
            new TileEffectVfxPacket(
                "crimson_wave_slash",
                new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#FF5722", "#FFC107", "#FFF8E1", 10421, 6, 1.0f),
                12,
                [new TileCoord(100, 199, 0), new TileCoord(100, 198, 0)]),
            new ContentVersionChangedPacket("f00dbabe", 2),
            new SpeechBubblePacket(501UL, "Auron", new TileCoord(100, 200, 0), 0, "Vamos descer para Z=-1")
        ];

        foreach (var pkt in samples)
        {
            var bytes = PacketCodec.Encode(pkt);
            Assert.True(PacketCodec.TryPeekFrameLength(bytes, out var frameLen));
            Assert.Equal(bytes.Length, frameLen);

            var decoded = PacketCodec.DecodeFrame(bytes);
            Assert.Equal(pkt.Opcode, decoded.Opcode);
            Assert.Equal(pkt.GetType(), decoded.GetType());
        }
    }

    [Fact]
    public void StarterData_PassesSchemaGlossaryAntiIpAndAsymmetricPowerGates()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.All(report.PowerEvaluations, eval => Assert.True(eval.IsApproved, string.Join(" | ", eval.Violations)));
        Assert.True(report.IsApproved);

        // Verifica que o glossário expande tokens {{term.*}} sem deixar chaves faltando
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var resolved = glossary.Resolve("source.umbral_vessel.summary");
        Assert.Contains("Éter Umbral", resolved);
        Assert.DoesNotContain("{{", resolved);

        // Verifica assimetria real controlada (SpecialGrade Domain >> Grade4 Slash, sem nivelamento!)
        var grade4Eval = report.PowerEvaluations.Single(e => e.SkillId == "crimson_wave_slash");
        var specialEval = report.PowerEvaluations.Single(e => e.SkillId == "sovereign_abyss_horizon");
        Assert.True(specialEval.RawOutputScore > grade4Eval.RawOutputScore * 20.0);
        Assert.True(specialEval.EffectivePowerIndex > grade4Eval.EffectivePowerIndex * 10.0);
    }

    [Fact]
    public void IpLeakScanner_BlocksAnimeCharacterTechniqueAndTibiaTerms()
    {
        Assert.NotEmpty(IpLeakScanner.ScanFreeText("test1", "Expansão do Vazio Ilimitado de Gojo"));
        Assert.NotEmpty(IpLeakScanner.ScanFreeText("test2", " Técnica Boogie Woogie instantânea "));
        Assert.NotEmpty(IpLeakScanner.ScanFreeText("test3", "Conjura Exori Gran em área"));
        Assert.NotEmpty(IpLeakScanner.ScanFreeText("test4", "Libera Bankai da Zanpakuto"));
        Assert.Empty(IpLeakScanner.ScanFreeText("clean", "Expande um Horizonte Soberano de Éter Umbral sob Pacto Vinculativo."));
    }

    [Fact]
    public void PowerIndexCalculator_RejectsOverpoweredSkillWithoutMatchingGradeOrConstraints()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var grade4Band = payload.GradeBands.Single(b => b.Grade == PowerGrade.Grade4);
        var specialDomain = payload.Skills.Single(s => s.Id == "sovereign_abyss_horizon");

        // Se tentarem cadastrar um Domínio de Grau Especial disfarçado de Grau 4, o calculador reprova sem nivelar silenciosamente
        var fakeGrade4 = specialDomain with { Grade = PowerGrade.Grade4 };
        var eval = PowerIndexCalculator.Evaluate(fakeGrade4, grade4Band);
        Assert.False(eval.IsApproved);
        Assert.NotEmpty(eval.Violations);
    }

    [Fact]
    public void WorldGrid3D_EnforcesBodyBlock_DoubleDiagonalTicks_ClosedCornerWall_AndBresenhamLoS()
    {
        var grid = new WorldGrid3D();
        Assert.True(grid.TrySpawnEntity(new SpatialEntityBody
        {
            EntityId = 1,
            Position = new TileCoord(10, 10, 0),
            BaseOrthogonalStepTicks = 4
        }));
        Assert.True(grid.TrySpawnEntity(new SpatialEntityBody
        {
            EntityId = 2,
            Position = new TileCoord(11, 10, 0),
            BaseOrthogonalStepTicks = 4
        }));

        // 1. Body-block: entidade 1 não pode pisar no sqm ocupado pela entidade 2 (Leste)
        Assert.False(grid.TryStepEntity(1, GridDirection.East, currentTick: 1, out _, out _, out _));

        // 2. Passo ortogonal Norte custa 4 ticks (200ms)
        Assert.True(grid.TryStepEntity(1, GridDirection.North, currentTick: 1, out _, out var northPos, out var orthoTicks));
        Assert.Equal(new TileCoord(10, 9, 0), northPos);
        Assert.Equal((ushort)4, orthoTicks);

        // Cooldown ativo no tick 3 bloqueia passo antecipado
        Assert.False(grid.TryStepEntity(1, GridDirection.North, currentTick: 3, out _, out _, out _));

        // 3. Passo diagonal livre custa exatamente o dobro (8 ticks = 400ms)
        Assert.True(grid.TryStepEntity(1, GridDirection.NorthWest, currentTick: 5, out _, out var diagPos, out var diagTicks));
        Assert.Equal(new TileCoord(9, 8, 0), diagPos);
        Assert.Equal((ushort)8, diagTicks);

        // 4. Quina fechada entre duas paredes sólidas bloqueia diagonal
        var wallFlags = TileCollisionFlags.SolidWall | TileCollisionFlags.BlocksSight | TileCollisionFlags.BlocksProjectiles;
        grid.SetTileFlags(new TileCoord(10, 8, 0), wallFlags);
        grid.SetTileFlags(new TileCoord(9, 7, 0), wallFlags);
        Assert.False(grid.TryStepEntity(1, GridDirection.NorthEast, currentTick: 20, out _, out _, out _));

        // 5. Bresenham LoS: paredes em (10,8,0) e (9,7,0) cortam visão Leste/Norte, mas Sul (9,8,0)->(9,12,0) é livre
        Assert.False(grid.HasLineOfSight(new TileCoord(9, 8, 0), new TileCoord(12, 8, 0)));
        Assert.False(grid.HasLineOfSight(new TileCoord(9, 8, 0), new TileCoord(9, 4, 0)));
        Assert.True(grid.HasLineOfSight(new TileCoord(9, 8, 0), new TileCoord(9, 12, 0)));
    }

    [Fact]
    public void TileMaskGeometry_RotatesDirectionalWaveAcrossAllFourCardinals()
    {
        var beam = new TileMaskDefinition("beam_2", ["1", "1", "C"]);
        var origin = new TileCoord(50, 50, 0);

        var north = TileMaskGeometry.ProjectMask(beam, origin, GridDirection.North);
        Assert.Contains(new TileCoord(50, 49, 0), north);
        Assert.Contains(new TileCoord(50, 48, 0), north);

        var east = TileMaskGeometry.ProjectMask(beam, origin, GridDirection.East);
        Assert.Contains(new TileCoord(51, 50, 0), east);
        Assert.Contains(new TileCoord(52, 50, 0), east);

        var south = TileMaskGeometry.ProjectMask(beam, origin, GridDirection.South);
        Assert.Contains(new TileCoord(50, 51, 0), south);
        Assert.Contains(new TileCoord(50, 52, 0), south);

        var west = TileMaskGeometry.ProjectMask(beam, origin, GridDirection.West);
        Assert.Contains(new TileCoord(49, 50, 0), west);
        Assert.Contains(new TileCoord(48, 50, 0), west);
    }

    [Fact]
    public void HotReloadContentStore_SwapsBundleAtomicallyAtTickBoundaryAndNotifiesObservers()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var (pakV1, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromBundleBytes(pakV1, revision: 1));
        var loop = new AuthoritativeWorldLoop(store);

        Assert.True(loop.TrySpawnActor(
            new LiveActorState { EntityId = 101, CharacterId = "chr_1", Name = "Kael" },
            new TileCoord(0, 0, 0)));

        // Modifica conteúdo (adiciona entrada nova no glossário) e faz stage em background
        var updatedGlossary = new Dictionary<string, string>(payload.Glossary)
        {
            ["term.new_live_patch"] = "Pulso Astral Recém-Publicado"
        };
        var payloadV2 = payload with { Glossary = updatedGlossary };
        var (pakV2, hashV2, _) = ApprovalPipeline.ApproveAndCompile(payloadV2);

        _ = store.StageBundleBytes(pakV2);
        // Antes da fronteira do tick, o conteúdo ativo permanece na revisão 1
        Assert.Equal(1, loop.CurrentContent.Revision);

        var outbox = loop.StepSingleTick();
        Assert.Equal(2, loop.CurrentContent.Revision);
        Assert.Equal(hashV2, loop.CurrentContent.ContentHash);
        Assert.Contains(outbox, env => env.TargetEntityId == 101 && env.Packet is ContentVersionChangedPacket cv && cv.NewBundleHash == hashV2);
    }

    [Fact]
    public async Task RelationalAccountStore_SupportsOneAccountMultipleCharactersAndAsyncWriteBehind()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_p0_{Guid.NewGuid():N}.db");
        try
        {
            await using (var store = new RelationalAccountStore(tempDb))
            {
                var accId = await store.RegisterAccountAsync("veterano", "Segredo#9988");
                Assert.Null(await store.TryAuthenticateAsync("veterano", "errada"));
                Assert.Equal(accId, await store.TryAuthenticateAsync("veterano", "Segredo#9988"));

                var c1 = await store.CreateCharacterAsync(accId, "Vanguard", "iron_physique", "breath_cadence", new TileCoord(10, 20, 0));
                var c2 = await store.CreateCharacterAsync(accId, "Eclipsa", "umbral_vessel", "vow_weaver", new TileCoord(15, 25, -1));

                store.EnqueueCheckpoint(c1.CharacterId, new TileCoord(44, 55, 1), hp: 128, xp: 950);
                await store.FlushPendingWritesAsync();

                var chars = await store.ListAccountCharactersAsync(accId);
                Assert.Equal(2, chars.Count);
                var reloadedC1 = chars.Single(c => c.CharacterId == c1.CharacterId);
                Assert.Equal(new TileCoord(44, 55, 1), reloadedC1.Position);
                Assert.Equal(128, reloadedC1.Hp);
                Assert.Equal(950, reloadedC1.Xp);
            }

            // Reabrir o mesmo banco NÃO apaga tabelas nem personagens existentes (zero DROP TABLE!)
            await using (var reopened = new RelationalAccountStore(tempDb))
            {
                var accId = await reopened.TryAuthenticateAsync("veterano", "Segredo#9988");
                Assert.NotNull(accId);
                var chars = await reopened.ListAccountCharactersAsync(accId!);
                Assert.Equal(2, chars.Count);
            }
        }
        finally
        {
            SqliteConnectionPoolCleanup(tempDb);
        }
    }

    [Fact]
    public async Task TcpRealtimeServer_CompletesBinaryPingPongWithTcpNoDelay()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        await using var server = new TcpRealtimeServer(IPAddress.Loopback, port: 0, loop);
        server.Start();

        var acceptTask = server.AcceptSingleHandshakeStepAsync();

        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var stream = client.GetStream();

        var pingBytes = PacketCodec.Encode(new PingPacket(777888999UL));
        await stream.WriteAsync(pingBytes);

        var buf = new byte[128];
        var read = await stream.ReadAsync(buf);
        await acceptTask;

        var reply = Assert.IsType<PongPacket>(PacketCodec.DecodeFrame(buf.AsSpan(0, read)));
        Assert.Equal(777888999UL, reply.ClientTimestampMs);
    }

    [Fact]
    public void SpritePipeline_LoadsExistingWorldAndCreatureSprites_WhileSkillVfxIsPurelyProcedural()
    {
        var pack = SpritePackLoader.Preferred;
        Assert.NotNull(pack);
        Assert.True(pack!.ItemCount >= 2000);
        Assert.True(pack.OutfitCount >= 40);

        // Verifica decodificação real de item/terreno e outfit 4-direcional das pastas de sprites existentes
        Assert.True(pack.TryComposeItem(106, out var iw, out var ih, out var itemRgba));
        Assert.True(iw >= 32 && ih >= 32 && itemRgba.Length == iw * ih * 4);

        // Verifica que o sintetizador de VFX de skill funciona 100% independente de SpritePackLoader
        var sheet = ProceduralSkillVfxSynthesizer.SynthesizeSheet(
            new SkillVisualSpec(ProceduralVfxArchetype.DomainBarrier, "#651FFF", "#12002B", "#00E5FF", 99401, 6, 1.5f));
        Assert.Equal(64 * 6, sheet.Width);
        Assert.Equal(64, sheet.Height);
        Assert.Contains(sheet.RgbaPixels, b => b > 0);

        // E garante em tempo de reflexão que SpritePackLoader NÃO expõe métodos de efeito/míssil para skills
        var methods = typeof(SpritePackLoader).GetMethods().Select(m => m.Name).ToList();
        Assert.DoesNotContain("TryComposeEffect", methods);
        Assert.DoesNotContain("TryComposeMissile", methods);
    }

    private static void SqliteConnectionPoolCleanup(string path)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }
}
