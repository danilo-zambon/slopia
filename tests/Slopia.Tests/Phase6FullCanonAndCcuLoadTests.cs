using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ApprovalStudio;
using Slopia.Client.Audio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase6FullCanonAndCcuLoadTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void Full18WorksCanon_Has50AsymmetricSkillsAcross8PowerSources_ZeroIpLeaks_AndPrivateDossiersCoverAll18Sources()
    {
        var dataDir = LocateRepoDataDir();
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.Equal(8, payload.PowerSources.Count);
        Assert.True(payload.Skills.Count >= 105);
        Assert.All(report.PowerEvaluations, e =>
            Assert.True(e.IsApproved, $"{e.SkillId} [{e.Grade}] PowerIndex={e.EffectivePowerIndex:F2}: {string.Join(" | ", e.Violations)}"));
        Assert.All(report.SimulationResults, s =>
            Assert.True(s.Passed, $"{s.SkillId}: {s.FailureReason}"));
        Assert.True(report.IsApproved);

        // Todas as 8 Fontes de Poder possuem habilidades ativas distribuídas
        foreach (var src in payload.PowerSources)
            Assert.Contains(payload.Skills, sk => sk.PowerSourceId == src.Id);

        // Todas as 7 faixas de Grau (Grade4 até Anomaly) estão presentes com assimetria preservada
        foreach (var grade in Enum.GetValues<PowerGrade>())
            Assert.Contains(payload.Skills, sk => sk.Grade == grade);

        // Verifica que os dossiês privados do ApprovalStudio (quando presentes no ambiente local privado) cobrem exatamente as 18 obras canônicas
        var repoRoot = Directory.GetParent(dataDir)!.FullName;
        var privDir = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references");
        var top5Path = Path.Combine(privDir, "top5_priority_dossiers.json");
        var rem13Path = Path.Combine(privDir, "remaining13_dossiers.json");
        if (File.Exists(top5Path) && File.Exists(rem13Path))
        {
            var top5 = JsonSerializer.Deserialize<List<PrivateWorkReferenceDossier>>(
                File.ReadAllText(top5Path), ContentBundleCompiler.JsonOptions)!;
            var rem13 = JsonSerializer.Deserialize<List<PrivateWorkReferenceDossier>>(
                File.ReadAllText(rem13Path), ContentBundleCompiler.JsonOptions)!;

            var allDossiers = top5.Concat(rem13).OrderBy(d => d.PriorityOrder).ToList();
            Assert.Equal(18, allDossiers.Count);
            Assert.Equal(Enumerable.Range(1, 18), allDossiers.Select(d => d.PriorityOrder));
            Assert.All(allDossiers, d => Assert.True(d.Abilities.Count >= 2, $"Obra '{d.WorkCode}' deve ter múltiplas habilidades de principais/secundários."));
        }
    }

    [Fact]
    public void HighConcurrency20HzCcuBenchmark_Simulates250FightingActorsWithin50MsBudget_WithBitForBitDeterminism()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        var runA = Execute250ActorSimulation(content, seed: 0x2026_510B_CC01UL);
        var runB = Execute250ActorSimulation(content, seed: 0x2026_510B_CC01UL);

        // 1. Orçamento estrito de tempo real a 20 Hz (50 ms/tick): p99 deve ficar confortavelmente abaixo de 35 ms
        var isCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        Assert.True(runA.P99TickMs < (isCi ? 50.0 : 35.0), $"p99 do tick com 250 atores excedeu o orçamento de 20 Hz: p99={runA.P99TickMs:F2}ms, avg={runA.AverageTickMs:F2}ms.");
        Assert.True(runA.AverageTickMs < (isCi ? 35.0 : 20.0), $"Média do tick com 250 atores alta demais: avg={runA.AverageTickMs:F2}ms.");

        // 2. Determinismo bit-a-bit absoluto entre duas execuções independentes com a mesma semente
        Assert.Equal(runA.TotalOutboxPackets, runB.TotalOutboxPackets);
        Assert.Equal(runA.StateDigestHex, runB.StateDigestHex);
    }

    [Fact]
    public void LiveBundleReloadWatcher_SwapsCompiledPakAtomicallyAtTickBoundary_WithoutDroppingActiveActors_AndRejectsCorruptPak()
    {
        var dataDir = LocateRepoDataDir();
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var initialContent = ContentBundleCompiler.LoadFromDirectory(dataDir);
        var store = new HotReloadContentStore(initialContent);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 4242);

        var tempDir = Path.Combine(Path.GetTempPath(), $"slopia_liveops_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            using var watcher = new LiveBundleReloadWatcher(store, tempDir, enableFileSystemWatcher: false);

            var hero = new LiveActorState
            {
                EntityId = 10,
                CharacterId = "chr_live_1",
                Name = "Vanguard",
                Hp = 340,
                MaxHp = 400,
                PrimaryResource = 110,
                MaxPrimaryResource = 130,
                Gold = 750
            };
            hero.CarriedItems.Add(new OwnedItemStack("itm_1", "vital_elixir_flask", 3, null));
            Assert.True(loop.TrySpawnActor(hero, new TileCoord(12, 12, 0)));
            _ = loop.StepSingleTick();

            // 1. Tenta publicar um .pak corrompido -> Rejeitado fora do tick, mundo segue intacto na revisão 1!
            var badPakPath = Path.Combine(tempDir, "corrupt.pak");
            File.WriteAllBytes(badPakPath, "SLPK1_CORRUPTED_BYTES"u8.ToArray());
            Assert.False(watcher.TryStagePakFile(badPakPath, out _, out var err));
            Assert.NotNull(err);
            Assert.Equal(1, watcher.RejectedBundleCount);
            Assert.Equal(1, loop.CurrentContent.Revision);

            // 2. Compila um novo .pak aprovado via ApprovalPipeline com ajuste live de balanceamento (pure_arc_lance potency 2.05 -> 2.15)
            var updatedSkills = basePayload.Skills
                .Select(s => s.Id == "pure_arc_lance"
                    ? s with { Effects = [s.Effects[0] with { PotencyMultiplier = 2.15 }] }
                    : s)
                .ToList();
            var updatedPayload = basePayload with { Skills = updatedSkills };
            var (pakBytes, newSha, _) = ApprovalPipeline.ApproveAndCompile(updatedPayload);

            var v2PakPath = Path.Combine(tempDir, "world_v2.pak");
            File.WriteAllBytes(v2PakPath, pakBytes);

            Assert.True(watcher.TryStagePakFile(v2PakPath, out var staged, out var stageErr), stageErr);
            Assert.NotNull(staged);
            Assert.True(store.HasStagedUpdate);

            // Antes da fronteira do tick, a revisão ativa ainda é a 1
            Assert.Equal(initialContent.ContentHash, loop.CurrentContent.ContentHash);

            // Avança 1 tick -> Troca atômica O(1), emite ContentVersionChangedPacket e preserva 100% do estado vivo do jogador!
            var outbox = loop.StepSingleTick();
            Assert.Equal(newSha, loop.CurrentContent.ContentHash);
            Assert.True(loop.CurrentContent.Revision > 1);
            Assert.Equal(2.15, loop.CurrentContent.Skills["pure_arc_lance"].Effects[0].PotencyMultiplier);
            Assert.Contains(outbox, env => env.Packet is ContentVersionChangedPacket cv && cv.NewBundleHash == newSha);

            var heroAfter = loop.GetActor(hero.EntityId)!;
            Assert.Equal(340, heroAfter.Hp);
            Assert.Equal(750, heroAfter.Gold);
            Assert.Single(heroAfter.CarriedItems);
            Assert.Equal(new TileCoord(12, 12, 0), loop.Grid.GetEntity(hero.EntityId)!.Position);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ProceduralSfxSynthesizer_GeneratesDeterministicRiffWavePcm_AndComputes2DSpatialAttenuation()
    {
        foreach (var archetype in Enum.GetValues<ProceduralSfxArchetype>())
        {
            var pcmA = ProceduralSfxSynthesizer.SynthesizePcm16(archetype, seed: 2026);
            var pcmB = ProceduralSfxSynthesizer.SynthesizePcm16(archetype, seed: 2026);

            Assert.True(pcmA.Length > 1000);
            Assert.Equal(pcmA, pcmB);
            Assert.Contains(pcmA, sample => Math.Abs((int)sample) > 1500);

            var wav = ProceduralSfxSynthesizer.EncodeRiffWaveBytes(pcmA);
            Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
            Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
            Assert.Equal(44 + pcmA.Length * 2, wav.Length);
        }

        var listener = new TileCoord(10, 10, 0);
        var centerMix = ProceduralSfxSynthesizer.ComputeSpatialMix(listener, new TileCoord(10, 10, 0));
        var eastNear = ProceduralSfxSynthesizer.ComputeSpatialMix(listener, new TileCoord(14, 10, 0));
        var westFar = ProceduralSfxSynthesizer.ComputeSpatialMix(listener, new TileCoord(0, 10, 0));
        var beyondRange = ProceduralSfxSynthesizer.ComputeSpatialMix(listener, new TileCoord(30, 10, 0));
        var otherFloor = ProceduralSfxSynthesizer.ComputeSpatialMix(listener, new TileCoord(10, 10, -1));

        Assert.False(centerMix.IsMuted);
        Assert.Equal(1.0f, centerMix.Volume, 3);
        Assert.Equal(0.0f, centerMix.Pan, 3);

        Assert.True(eastNear.Pan > 0.2f);
        Assert.True(westFar.Pan < -0.5f);
        Assert.True(eastNear.Volume > westFar.Volume);

        Assert.True(beyondRange.IsMuted);
        Assert.True(otherFloor.IsMuted);
    }

    private sealed record CcuBenchmarkSummary(
        double AverageTickMs,
        double P99TickMs,
        int TotalOutboxPackets,
        string StateDigestHex);

    private static CcuBenchmarkSummary Execute250ActorSimulation(ImmutableWorldContent content, ulong seed)
    {
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: seed);

        const int playerCount = 150;
        const int monsterCount = 100;
        const int simulatedTicks = 100;

        string[] sampleSkills =
        [
            "crimson_wave_slash", "pure_arc_lance", "obsidian_temper_riposte",
            "quickdraw_glyph_pierce", "lunar_crescent_beam", "sovereign_will_pulse"
        ];
        var dirs = Enum.GetValues<GridDirection>();

        // Espalha 150 jogadores e 100 monstros em múltiplas células de AOI e andares Z (-2..+1) fora de PZ
        for (var i = 0; i < playerCount; i++)
        {
            var z = (sbyte)((i % 4) - 2);
            var pos = new TileCoord(30 + (i % 15) * 4, 30 + (i / 15) * 4, z);
            var actor = new LiveActorState
            {
                EntityId = (ulong)(100 + i),
                CharacterId = $"ccu_plr_{i}",
                Name = $"Hero{i}",
                Level = 25,
                Hp = 600,
                MaxHp = 600,
                PrimaryResource = 250,
                MaxPrimaryResource = 250
            };
            Assert.True(loop.TrySpawnActor(actor, pos));
        }

        for (var m = 0; m < monsterCount; m++)
        {
            var z = (sbyte)((m % 4) - 2);
            var pos = new TileCoord(31 + (m % 10) * 5, 31 + (m / 10) * 4, z);
            var mon = new LiveActorState
            {
                EntityId = (ulong)(5000 + m),
                CharacterId = $"ccu_mon_{m}",
                Name = $"Stalker{m}",
                IsMonster = true,
                MonsterTemplateId = "feral_stalker",
                HomeSpawn = pos,
                Level = 15,
                Hp = 450,
                MaxHp = 450,
                AutoAttackRangeSqm = 1,
                AutoAttackIntervalTicks = 20
            };
            Assert.True(loop.TrySpawnActor(mon, pos));
        }

        // Aquecimento de 2 ticks para JIT
        _ = loop.StepSingleTick();
        _ = loop.StepSingleTick();

        var tickDurationsMs = new double[simulatedTicks];
        var totalPackets = 0;
        var sw = new Stopwatch();

        for (var t = 0; t < simulatedTicks; t++)
        {
            // A cada tick, dezenas de jogadores caminham, travam alvo e conjuram skills espaciais concorrentemente
            for (var i = 0; i < playerCount; i++)
            {
                var actorId = (ulong)(100 + i);
                if ((i + t) % 4 == 0)
                {
                    var dir = dirs[(i * 7 + t) % dirs.Length];
                    loop.EnqueueIntent(actorId, new MoveStepIntentPacket(dir, (uint)(t + 1)));
                }
                else if ((i + t) % 6 == 0)
                {
                    var targetMonId = (ulong)(5000 + (i % monsterCount));
                    loop.EnqueueIntent(actorId, new SetTargetIntentPacket(targetMonId));
                    var sk = sampleSkills[(i + t) % sampleSkills.Length];
                    loop.EnqueueIntent(actorId, new UseSkillIntentPacket(sk, dirs[(i + t) % 4], targetMonId, null));
                }
            }

            sw.Restart();
            var outbox = loop.StepSingleTick();
            sw.Stop();

            tickDurationsMs[t] = sw.Elapsed.TotalMilliseconds;
            totalPackets += outbox.Count;
        }

        var sorted = tickDurationsMs.OrderBy(x => x).ToArray();
        var avgMs = sorted.Average();
        var p99Idx = Math.Clamp((int)Math.Ceiling(sorted.Length * 0.99) - 1, 0, sorted.Length - 1);
        var p99Ms = sorted[p99Idx];

        var sb = new StringBuilder();
        for (var i = 0; i < playerCount; i++)
        {
            var id = (ulong)(100 + i);
            var a = loop.GetActor(id);
            var b = loop.Grid.GetEntity(id);
            if (a is not null && b is not null)
                sb.Append($"{id}:{b.Position.X},{b.Position.Y},{b.Position.Z}:{a.Hp}:{a.PrimaryResource}|");
        }
        for (var m = 0; m < monsterCount; m++)
        {
            var id = (ulong)(5000 + m);
            var a = loop.GetActor(id);
            var b = loop.Grid.GetEntity(id);
            if (a is not null && b is not null)
                sb.Append($"{id}:{b.Position.X},{b.Position.Y},{b.Position.Z}:{a.Hp}|");
        }

        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        return new CcuBenchmarkSummary(avgMs, p99Ms, totalPackets, digest);
    }
}
