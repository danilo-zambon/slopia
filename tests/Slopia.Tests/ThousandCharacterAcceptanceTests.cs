using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace Slopia.Tests;

public sealed class ThousandCharacterAcceptanceTests(ITestOutputHelper output)
{
    private static string FindDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "i18n", "pt-BR.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Diretório data/ não encontrado.");
    }

    [Fact]
    public void Acceptance_1000SimulatedCharacters_MustHaveZeroInvalidTreesZeroUnreachableNodes_AndHighDiversityReport()
    {
        var dataDir = FindDataDir();
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var audit = ApprovalPipeline.AuditPayload(payload);
        Assert.True(audit.IsApproved, $"ApprovalPipeline reprovou o catálogo: Schema={audit.SchemaErrors.Count}, IP={audit.IpLeaks.Count}");

        var content = ContentBundleCompiler.LoadFromDirectory(dataDir);
        Assert.Equal(26, content.Vocations.Count);
        Assert.True(content.Individualities.Count >= 18);
        Assert.True(content.TreeVariants.Count >= 54);

        var report = SixPathTreeEngine.SimulatePopulationAndMeasureSimilarity(1000, content, masterSeed: 0x510F1A2026UL);

        output.WriteLine("=== RELATÓRIO DE SIMULAÇÃO DE 1.000 PERSONAGENS ===");
        output.WriteLine($"Personagens simulados: {report.SimulatedCharacters}");
        output.WriteLine($"Árvores inválidas: {report.InvalidTrees}");
        output.WriteLine($"Personagens com nós inalcançáveis: {report.CharactersWithUnreachableNodes}");
        output.WriteLine($"Personagens com ciclos em pontes: {report.CharactersWithBridgeCycles}");
        output.WriteLine($"Pares comparados: {report.TotalPairsCompared:N0} | Pares idênticos: {report.IdenticalBuildPairs}");
        output.WriteLine($"Jaccard Individualidades (média): {report.MeanIndividualityJaccard:P2}");
        output.WriteLine($"Jaccard Variantes/6 Caminhos (média): {report.MeanVariantJaccard:P2}");
        output.WriteLine($"Jaccard Nós Alocados 150 pts — Média: {report.MeanAllocatedNodeJaccard:P2} | P50: {report.P50AllocatedNodeJaccard:P2} | P95: {report.P95AllocatedNodeJaccard:P2} | Máx: {report.MaxAllocatedNodeJaccard:P2}");
        output.WriteLine($"Cobertura: {report.DistinctVocationsUsed}/26 vocações | {report.DistinctIndividualitiesUsed}/18 individualidades | {report.DistinctVariantsUsed}/54 variantes");

        Assert.Equal(1000, report.SimulatedCharacters);
        Assert.Equal(0, report.InvalidTrees);
        Assert.Equal(0, report.CharactersWithUnreachableNodes);
        Assert.Equal(0, report.CharactersWithBridgeCycles);
        Assert.Equal(0, report.IdenticalBuildPairs);
        Assert.Equal(26, report.DistinctVocationsUsed);
        Assert.Equal(content.Individualities.Count, report.DistinctIndividualitiesUsed);
        Assert.Equal(content.TreeVariants.Count, report.DistinctVariantsUsed);
        Assert.True(report.MeanAllocatedNodeJaccard < 0.15, $"Similaridade média muito alta: {report.MeanAllocatedNodeJaccard:P2}");
    }

    [Fact]
    public void AutomaticBridgeComboSimulation_MustPassAcross100RealCatalogTrees()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(FindDataDir());
        var rng = new DeterministicRng(0xB71D6E99UL);
        var inds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var vocs = content.Vocations.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

        var totalBridgesTested = 0;
        for (var i = 0; i < 100; i++)
        {
            var voc = vocs[rng.NextInt(0, vocs.Count)];
            var count = rng.NextInt(2, 7);
            var pool = new List<string>(inds);
            var chosen = new List<string>(count);
            for (var k = 0; k < count; k++)
            {
                var idx = rng.NextInt(0, pool.Count);
                chosen.Add(pool[idx]);
                pool.RemoveAt(idx);
            }

            var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed($"br_sim_{i}", voc, chosen);
            var tree = SixPathTreeEngine.AssembleCharacterTree(voc, chosen, seed, content);
            Assert.True(tree.IsValid);

            var sim = HeadlessCombatSimulator.SimulateBridgeCombos(tree, content);
            Assert.True(sim.Passed, $"Falha na árvore {i}: {sim.FailureReason}");
            Assert.False(sim.HasCycle);
            totalBridgesTested += sim.TestedBridgeCount;
        }

        Assert.True(totalBridgesTested > 0, "Nenhuma ponte foi testada nas 100 árvores.");
        output.WriteLine($"Combos de pontes testados automaticamente em 100 árvores: {totalBridgesTested} pontes, 0 ciclos, 100% aprovadas.");
    }

    [Fact]
    public async Task ServerLoopPersistenceAndWireProtocol_MustPersistSeedAndExecuteAuthoritativeAllocateAndPaidRespec()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(FindDataDir());
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_v3_test_{Guid.NewGuid():N}.db");

        try
        {
            await using var store = new RelationalAccountStore(tempDb);
            var accId = await store.RegisterAccountAsync("test_v3_user", "secret123");
            var inds = new[] { "ind_veia_infinita", "ind_trama_voto", "ind_lamina_espirito" };
            var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed("seed_test", "espadachim_espiritual", inds);

            var created = await store.CreateCharacterAsync(
                accId, "KenshinTest", "spirit_blade", "umbral_vessel",
                new TileCoord(5, 5, 0), initialGold: 1500,
                vocationId: "espadachim_espiritual", treeSeed: seed, individualityIds: inds);

            var world = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
            var actor = new LiveActorState
            {
                EntityId = world.AllocateEntityId(),
                CharacterId = created.CharacterId,
                Name = created.Name,
                Level = 50,
                Gold = created.Gold,
                Hp = 200,
                MaxHp = 200
            };

            Assert.True(world.InitializeCharacterVocationAndTree(actor, created.VocationId, inds, seed));
            Assert.NotNull(actor.AssembledTree);
            Assert.Equal(6, actor.AssembledTree!.Paths.Count);
            Assert.Equal(450, actor.AssembledTree.TotalBaseNodes);
            Assert.True(world.TrySpawnActor(actor, new TileCoord(5, 5, 0), 4));

            // Alocar nó raiz autoritativamente via pacote de intent
            var rootNode = actor.AssembledTree.CenterRootNodeIds[0];
            var allocEncoded = PacketCodec.Encode(new AllocateTreeNodeIntentPacket(rootNode));
            var allocDecoded = (AllocateTreeNodeIntentPacket)PacketCodec.DecodeFrame(allocEncoded);
            world.EnqueueIntent(actor.EntityId, allocDecoded);
            var outbox1 = world.StepSingleTick();

            var sync1 = outbox1.Select(e => e.Packet).OfType<CharacterTreeSyncPacket>().Single();
            var syncRoundTrip = (CharacterTreeSyncPacket)PacketCodec.DecodeFrame(PacketCodec.Encode(sync1));
            Assert.Equal("espadachim_espiritual", syncRoundTrip.VocationId);
            Assert.Equal(seed, syncRoundTrip.TreeSeed);
            Assert.Contains(rootNode, syncRoundTrip.AllocatedNodeOrBridgeIds);
            Assert.Equal(6, syncRoundTrip.AssignedVariantIds.Count);

            // Persistir estado da árvore no SQLite v3 e reler
            await store.SaveCharacterTreeStateAsync(
                created.CharacterId, actor.VocationId, seed, inds,
                actor.AllocatedTreeNodes, actor.RespecCount, actor.Gold);

            var reloaded = (await store.ListAccountCharactersAsync(accId)).Single();
            Assert.Equal("espadachim_espiritual", reloaded.VocationId);
            Assert.Equal(seed, reloaded.TreeSeed);
            Assert.Equal(3, reloaded.IndividualityIds!.Count);
            Assert.Contains(rootNode, reloaded.AllocatedNodeIds!);

            // Executar Respec pago autoritativo via pacote de intent
            var goldBefore = actor.Gold;
            world.EnqueueIntent(actor.EntityId, new RespecTreeIntentPacket());
            var outbox2 = world.StepSingleTick();
            var sync2 = outbox2.Select(e => e.Packet).OfType<CharacterTreeSyncPacket>().Single();

            Assert.Empty(sync2.AllocatedNodeOrBridgeIds);
            Assert.Equal(1, sync2.RespecCount);
            Assert.True(actor.Gold < goldBefore);
        }
        finally
        {
            if (File.Exists(tempDb))
                try { File.Delete(tempDb); } catch { }
        }
    }
}
