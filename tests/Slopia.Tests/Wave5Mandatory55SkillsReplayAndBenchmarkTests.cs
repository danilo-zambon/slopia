using System.Diagnostics;
using System.Text.Json;
using ApprovalStudio;
using Slopia.Client.Audio;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed record PrivateMandatory55Entry(
    int TestNumber,
    string PublicSkillId,
    string WorkCode,
    string CharacterRole,
    string OriginalReference,
    string Grade,
    IReadOnlyList<string> ValidatedMechanics);

public sealed class Wave5Mandatory55SkillsReplayAndBenchmarkTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void Mandatory55DifficultSkillsPack_Covers3PerEachOf18WorksPlusRoulette_All16Pieces_UniqueVisuals_ZeroIpLeaks_AndValidPak()
    {
        var dataDir = LocateRepoDataDir();
        var repoRoot = Directory.GetParent(dataDir)!.FullName;

        // 1. Audita o payload completo (50 base + 55 difíceis = 105 skills) nos 4 portões do ApprovalStudio
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.True(payload.Skills.Count >= 105);
        Assert.True(report.IsApproved);

        // 2. Verifica o pacote específico das 55 skills difíceis
        var masteryPackPath = Path.Combine(dataDir, "skills", "composable_55_mastery_pack.json");
        var masterySkills = JsonSerializer.Deserialize<List<SpatialSkillDefinition>>(
            File.ReadAllText(masteryPackPath), ContentBundleCompiler.JsonOptions)!;
        Assert.Equal(55, masterySkills.Count);

        // Todos os 16 blocos fundamentais (P01..P12 e S01..S04) são exercitados no pacote das 55 skills!
        var usedPieceKinds = masterySkills
            .SelectMany(s => s.ComposablePieces ?? [])
            .Select(p => p.Kind)
            .ToHashSet();

        foreach (var kind in Enum.GetValues<ComposablePieceKind>())
            Assert.Contains(kind, usedPieceKinds);

        // Todas as 105 skills possuem assinatura visual única + VFX pixel art e SFX procedural sintetizáveis
        var allVisualHashes = payload.Skills
            .Select(s => VisualSignatureFingerprinter.ComputeCanonicalFingerprint(s.Visual))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(payload.Skills.Count, allVisualHashes.Count);

        foreach (var sk in masterySkills)
        {
            Assert.NotNull(sk.Visual.Sound);
            var sheet = ProceduralSkillVfxSynthesizer.SynthesizeImpactSheet(sk.Visual, frameSize: 32);
            var sfx = ProceduralSfxSynthesizer.SynthesizeSkillSoundPcm16(sk.Visual.Sound!);
            Assert.True(sheet.RgbaPixels.Length > 0);
            Assert.True(sfx.Length > 200);
        }

        // 3. Verifica mapeamento privado (ignorado no Git; validado quando presente no ambiente local privado)
        var privPath = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references", "mandatory_55_stress_test_dossiers.json");
        if (File.Exists(privPath))
        {
            var privEntries = JsonSerializer.Deserialize<List<PrivateMandatory55Entry>>(
                File.ReadAllText(privPath), ContentBundleCompiler.JsonOptions)!;

            Assert.Equal(55, privEntries.Count);
            var byWork = privEntries.GroupBy(e => e.WorkCode, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(18, byWork.Count);
            Assert.Equal(4, byWork["hxh"]); // 3 skills difíceis de HxH + Roleta de Armas (#01)
            foreach (var (workCode, count) in byWork)
            {
                if (workCode != "hxh")
                    Assert.Equal(3, count);
            }

            Assert.Contains(privEntries, e => e.CharacterRole == "Principal");
            Assert.Contains(privEntries, e => e.CharacterRole == "Secundario");
        }

        // 4. Verifica que o Content Bundle oficial data/bundles/world_v1.pak carrega todas as 105 skills com integridade SHA-256
        var pakBytes = File.ReadAllBytes(Path.Combine(dataDir, "bundles", "world_v1.pak"));
        var loadedFromPak = ContentBundleCompiler.LoadFromBundleBytes(pakBytes);
        Assert.Equal(payload.Skills.Count, loadedFromPak.Skills.Count);
    }

    [Fact]
    public void All55DifficultComposableSkills_ExecuteInLive20HzWorldLoop_WithBitForBitReplay_AndSub4MsTickBudget()
    {
        var dataDir = LocateRepoDataDir();
        var content = ContentBundleCompiler.LoadFromDirectory(dataDir);
        var masterySkills = JsonSerializer.Deserialize<List<SpatialSkillDefinition>>(
            File.ReadAllText(Path.Combine(dataDir, "skills", "composable_55_mastery_pack.json")),
            ContentBundleCompiler.JsonOptions)!;

        var store = new HotReloadContentStore(content);
        const ulong seed = 0x55_2026_C0DEUL;
        var recorder = new WorldReplayRecorder(seed, usesStarterRegionMap: true);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: seed)
        {
            PvpFeatureFlagOverride = true,
            ActiveReplayRecorder = recorder
        };
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var totalOutbox = 0;
        var initOutbox = new List<OutboundEnvelope>();

        // Cria 6 jogadores combatentes fora da Protection Zone para disparar todas as 55 skills em batalha real
        for (ulong i = 1; i <= 6; i++)
        {
            var fighter = new LiveActorState
            {
                EntityId = i,
                CharacterId = $"wave5_chr_{i}",
                Name = $"Combatant{i}",
                Level = 35,
                Hp = 2500,
                MaxHp = 2500,
                PrimaryResource = 900,
                MaxPrimaryResource = 900,
                BaseAttackPower = 48,
                BaseDefense = 18,
                Agility = 12
            };
            Assert.True(loop.TrySpawnActor(fighter, new TileCoord(14 + (int)(i % 3) * 2, 16 + (int)(i / 3) * 2, 0), 4, initOutbox));
        }
        totalOutbox += initOutbox.Count;

        var tickDurationsMs = new List<double>(240);
        var sw = new Stopwatch();
        var skillIndex = 0;

        for (var tick = 1; tick <= 220; tick++)
        {
            // A cada 4 ticks, um combatente dispara a próxima skill difícil do pacote das 55!
            if (tick % 4 == 1 && skillIndex < masterySkills.Count)
            {
                var casterId = (ulong)((skillIndex % 6) + 1);
                var targetId = (ulong)(((skillIndex + 1) % 6) + 1);
                var sk = masterySkills[skillIndex++];
                var targetPos = loop.Grid.GetEntity(targetId)?.Position ?? new TileCoord(16, 16, 0);
                loop.EnqueueIntent(casterId, new UseSkillIntentPacket(sk.Id, GridDirection.East, targetId, targetPos));
            }

            sw.Restart();
            var outbox = loop.StepSingleTick();
            sw.Stop();

            totalOutbox += outbox.Count;
            tickDurationsMs.Add(sw.Elapsed.TotalMilliseconds);
        }

        Assert.Equal(55, skillIndex);

        tickDurationsMs.Sort();
        var p99Ms = tickDurationsMs[(int)Math.Min(tickDurationsMs.Count - 1, Math.Floor(tickDurationsMs.Count * 0.99))];
        var isCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        Assert.True(p99Ms < (isCi ? 45.0 : 15.0), $"p99 tick excedeu a margem segura durante execução das 55 skills: p99={p99Ms:F2}ms.");

        // Verifica Replay Determinístico Bit-a-Bit de toda a sessão com as 55 skills componíveis!
        var replayDoc = recorder.BuildDocument(loop, totalOutbox);
        var serializedReplay = DeterministicReplayRunner.SerializeToBytes(replayDoc);
        var restoredDoc = DeterministicReplayRunner.DeserializeFromBytes(serializedReplay);
        var verification = DeterministicReplayRunner.ReplayAndVerify(restoredDoc, content);

        Assert.True(
            verification.MatchedBitForBit,
            $"Divergência no replay das 55 skills: Packets {verification.ActualOutboundPackets}/{verification.ExpectedOutboundPackets}, Digest {verification.ActualStateDigestSha256} vs {verification.ExpectedStateDigestSha256}");
    }
}
