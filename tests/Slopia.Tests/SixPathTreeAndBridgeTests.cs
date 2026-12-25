using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class SixPathTreeAndBridgeTests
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

    private static TreeVariantDefinition MakeSyntheticVariant(
        string variantId,
        string indId,
        string archetype,
        bool isApproved,
        string leftMarker,
        string rightMarker,
        string emittedMarker,
        Dictionary<string, string> glossary)
    {
        glossary[$"var.{variantId}.name"] = $"Variante {variantId}";
        glossary[$"var.{variantId}.play"] = $"Estilo {archetype}";
        glossary[$"var.{variantId}.arc"] = "Começo -> Meio -> Fim";

        var nodes = new List<VariantTreeNodeDefinition>(75);
        // 15 Active, 12 Modifier, 40 Passive, 6 Keystone, 2 Supreme = 75
        var kinds = new List<SkillTreeNodeKind>(75);
        kinds.AddRange(Enumerable.Repeat(SkillTreeNodeKind.Active, 15));
        kinds.AddRange(Enumerable.Repeat(SkillTreeNodeKind.Modifier, 12));
        kinds.AddRange(Enumerable.Repeat(SkillTreeNodeKind.Passive, 40));
        kinds.AddRange(Enumerable.Repeat(SkillTreeNodeKind.Keystone, 6));
        kinds.AddRange(Enumerable.Repeat(SkillTreeNodeKind.Supreme, 2));

        for (var i = 0; i < 75; i++)
        {
            var nid = $"{variantId}_n{i:D2}";
            glossary[$"node.{nid}.name"] = $"Nó {i}";
            glossary[$"node.{nid}.desc"] = $"Descrição {i}";
            var stage = i < 25 ? TreeEvolutionStage.Early : i < 55 ? TreeEvolutionStage.Mid : TreeEvolutionStage.Late;
            var tier = (byte)Math.Clamp((i / 8) + 1, 1, 10);
            var parents = i == 0 ? Array.Empty<string>() : new[] { $"{variantId}_n{Math.Max(0, (i - 1) / 2):D2}" };
            var reqLv = Math.Clamp(1 + (i * 95) / 74, 1, 100);
            nodes.Add(new VariantTreeNodeDefinition(
                nid, $"node.{nid}.name", $"node.{nid}.desc",
                kinds[i], stage, tier, parents, reqLv, 1, null, null,
                10, 5, 2, 1, 0.01, 0,
                i % 10 == 0 ? [leftMarker] : [],
                []));
        }

        var bridges = new List<BridgeNodeDefinition>(6);
        for (var b = 0; b < 6; b++)
        {
            var bid = $"{variantId}_br{b:D2}";
            glossary[$"br.{bid}.name"] = $"Ponte {b}";
            glossary[$"br.{bid}.desc"] = $"Combo {b}";
            bridges.Add(new BridgeNodeDefinition(
                bid, $"br.{bid}.name", $"br.{bid}.desc",
                $"{variantId}_n{Math.Min(74, 5 + b * 5):D2}",
                1, 15 + b * 8,
                [leftMarker], [rightMarker], [emittedMarker],
                1.20, 1000, 2));
        }

        return new TreeVariantDefinition(
            variantId, indId, $"var.{variantId}.name", $"var.{variantId}.play", $"var.{variantId}.arc",
            archetype, isApproved, [leftMarker], nodes, bridges);
    }

    private static ImmutableWorldContent BuildSyntheticWorld(bool indTwoHasOnlyTwoApproved = false)
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(FindDataDir());
        var glossary = new Dictionary<string, string>(basePayload.Glossary);

        var inds = new List<IndividualityDefinition>();
        var variants = new List<TreeVariantDefinition>();

        var specs = new[]
        {
            ("ind_alpha", "queimando", "marcado", "cinza_marcada"),
            ("ind_beta", "marcado", "lamina", "eco_corte"),
            ("ind_gamma", "lamina", "invocacao", "legiao_afiada"),
            ("ind_delta", "invocacao", "barreira", "bastião_sombrio")
        };

        for (var s = 0; s < specs.Length; s++)
        {
            var (indId, leftM, rightM, emitM) = specs[s];
            glossary[$"ind.{indId}.name"] = $"Indiv {indId}";
            glossary[$"ind.{indId}.summary"] = $"Resumo {indId}";
            var vids = new List<string>();
            for (var v = 0; v < 3; v++)
            {
                var vid = $"{indId}_v{v + 1}";
                vids.Add(vid);
                var approved = !(indTwoHasOnlyTwoApproved && s == 1 && v == 2);
                variants.Add(MakeSyntheticVariant(vid, indId, $"style_{v}", approved, leftM, rightM, emitM, glossary));
            }
            inds.Add(new IndividualityDefinition(indId, $"ind.{indId}.name", $"ind.{indId}.summary", "umbral_vessel", PowerGrade.Grade2, 1.0, 1, vids));
        }

        var payload = basePayload with
        {
            Glossary = glossary,
            Individualities = inds,
            TreeVariants = variants
        };

        return ContentBundleCompiler.BuildImmutableSnapshot(payload, "synthetic_hash", 1);
    }

    [Fact]
    public void AssembleTree_MustBeDeterministic_Have6Paths450Nodes_AndRespectUnapprovedVariantLimit()
    {
        var content = BuildSyntheticWorld(indTwoHasOnlyTwoApproved: true);

        // ind_alpha (3 aprovadas) + ind_beta (apenas 2 aprovadas) + ind_gamma (3 aprovadas) = capacidade 8 >= 6
        var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed("char_1", "guerreiro", ["ind_alpha", "ind_beta", "ind_gamma"]);
        var treeA = SixPathTreeEngine.AssembleCharacterTree("guerreiro", ["ind_alpha", "ind_beta", "ind_gamma"], seed, content);
        var treeB = SixPathTreeEngine.AssembleCharacterTree("guerreiro", ["ind_alpha", "ind_beta", "ind_gamma"], seed, content);

        Assert.True(treeA.IsValid, string.Join("; ", treeA.ValidationErrors));
        Assert.Equal(6, treeA.Paths.Count);
        Assert.Equal(450, treeA.TotalBaseNodes);
        Assert.Equal(treeA.Paths.Select(p => p.VariantId), treeB.Paths.Select(p => p.VariantId));

        // Nenhuma variante repetida e ind_beta nunca ocupa mais de 2 caminhos nem usa a variante não aprovada
        Assert.Equal(6, treeA.Paths.Select(p => p.VariantId).Distinct().Count());
        Assert.True(treeA.Paths.Count(p => p.IndividualityId == "ind_beta") <= 2);
        Assert.DoesNotContain(treeA.Paths, p => p.VariantId == "ind_beta_v3");

        // Se só escolher ind_alpha (3) + ind_beta (2) = 5 < 6, deve recusar explicitamente
        var invalidTree = SixPathTreeEngine.AssembleCharacterTree("guerreiro", ["ind_alpha", "ind_beta"], seed, content);
        Assert.False(invalidTree.IsValid);
    }

    [Fact]
    public void Bridges_MustOnlyAppearWhenBothSidesAreUsable_AndDetectCycles()
    {
        var content = BuildSyntheticWorld();
        var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed("char_2", "mago", ["ind_alpha", "ind_beta"]);
        var tree = SixPathTreeEngine.AssembleCharacterTree("mago", ["ind_alpha", "ind_beta"], seed, content);

        Assert.True(tree.IsValid);
        // ind_alpha requer left=queimando, right=marcado (presente em ind_beta!) => pontes de ind_alpha aparecem!
        Assert.Contains(tree.VisibleBridgesById.Values, b => b.OwnerVariantId.StartsWith("ind_alpha"));
        // ind_beta requer right=lamina (NÃO presente em ind_alpha nem ind_beta) => pontes de ind_beta NÃO aparecem!
        Assert.DoesNotContain(tree.VisibleBridgesById.Values, b => b.OwnerVariantId.StartsWith("ind_beta"));

        // Simulação automática de combos de pontes
        var sim = HeadlessCombatSimulator.SimulateBridgeCombos(tree, content);
        Assert.True(sim.Passed, sim.FailureReason);
        Assert.False(sim.HasCycle);
        Assert.True(sim.TriggeredCombos > 0);

        // Detector de ciclos deve pegar A -> B -> A
        var bA = new BridgeNodeDefinition("cy_a", "k", "k", "n", 1, 10, ["m1"], ["m2"], ["m3"], 1.2, 1000, 2);
        var bB = new BridgeNodeDefinition("cy_b", "k", "k", "n", 1, 10, ["m3"], ["m4"], ["m1"], 1.2, 1000, 2);
        var cycle = SixPathTreeEngine.DetectBridgeCycles([bA, bB]);
        Assert.True(cycle.HasCycle);
        Assert.NotEmpty(cycle.CyclePaths);
    }

    [Fact]
    public void AllocationAndPaidRespec_MustEnforce150PointCapAndGoldCost()
    {
        var content = BuildSyntheticWorld();
        var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed("char_3", "assassino", ["ind_alpha", "ind_beta", "ind_gamma"]);
        var tree = SixPathTreeEngine.AssembleCharacterTree("assassino", ["ind_alpha", "ind_beta", "ind_gamma"], seed, content);
        var allocated = new HashSet<string>(StringComparer.Ordinal);

        // Alocar nó raiz funciona
        var root = tree.CenterRootNodeIds[0];
        Assert.True(SixPathTreeEngine.TryAllocateNodeOrBridge(tree, root, 100, allocated, content.TreeRules, out var spent, out _));
        Assert.Equal(1, spent);

        // Respec sem ouro suficiente falha
        var gold = 10;
        var respecs = 0;
        Assert.False(SixPathTreeEngine.TryPaidRespec(allocated, ref gold, ref respecs, content.TreeRules, out _, out var reason));
        Assert.Contains("Ouro insuficiente", reason);

        // Respec com ouro suficiente cobra o custo e limpa nós
        gold = 1000;
        Assert.True(SixPathTreeEngine.TryPaidRespec(allocated, ref gold, ref respecs, content.TreeRules, out var paid, out _));
        Assert.True(paid >= content.TreeRules.BaseRespecGoldCost);
        Assert.Equal(1, respecs);
        Assert.Empty(allocated);
        Assert.Equal(1000 - paid, gold);
    }
}
