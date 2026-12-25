using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Xunit;

namespace Slopia.Tests;

public sealed class VocationsAndTreeSchemaTests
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
    public void VocationsCatalog_MustHave26ValidClasses_AndZeroIpLeaks()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(FindDataDir());

        Assert.NotNull(payload.Vocations);
        Assert.Equal(26, payload.Vocations!.Count);
        Assert.NotNull(payload.TreeRules);
        Assert.Equal(100, payload.TreeRules!.MaxLevelSkillPoints);
        Assert.Equal(100, payload.TreeRules.MaxLevelAttributePoints);
        Assert.Equal(6, payload.TreeRules.TotalPaths);
        Assert.Equal(75, payload.TreeRules.ExpectedNodesPerVariant);

        var content = ContentBundleCompiler.LoadFromDirectory(FindDataDir());
        Assert.Equal(26, content.Vocations.Count);
        Assert.All(content.TreeVariants.Values.SelectMany(v => v.Nodes), n =>
        {
            Assert.Equal(0, n.BonusMaxHp);
            Assert.Equal(0, n.BonusMaxResource);
            Assert.Equal(0, n.BonusAttackPower);
            Assert.Equal(0, n.BonusDefense);
            Assert.True(!string.IsNullOrWhiteSpace(n.GrantedSkillId) || !string.IsNullOrWhiteSpace(n.TargetModifierTag),
                $"Nó '{n.NodeId}' não possui skill nem efeito mecânico.");
        });
        Assert.All(content.Vocations.Values, v =>
        {
            Assert.True(v.BaseMaxHp > 0);
            Assert.True(v.BaseMaxEnergy > 0);
            Assert.NotEmpty(v.PreferredWeaponCategories);
            Assert.NotEmpty(v.PreferredElements);
        });

        var leaks = IpLeakScanner.ScanPayload(payload);
        Assert.Empty(leaks);
    }

    [Fact]
    public void ContentSchemaValidator_MustRejectInvalidVariantCompositionAndSelfLoopBridges()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(FindDataDir());
        var glossary = new GlossaryCatalog(payload.Locale, new Dictionary<string, string>(payload.Glossary)
        {
            ["ind.test.name"] = "Teste",
            ["ind.test.summary"] = "Resumo teste",
            ["var.test.name"] = "Variante Teste",
            ["var.test.play"] = "Estilo Teste",
            ["var.test.arc"] = "Arco Teste",
            ["node.test.name"] = "Nó Teste",
            ["node.test.desc"] = "Desc Teste",
            ["br.test.name"] = "Ponte Teste",
            ["br.test.desc"] = "Desc Ponte"
        });

        var badNode = new VariantTreeNodeDefinition(
            "bad_node_1", "node.test.name", "node.test.desc",
            SkillTreeNodeKind.Active, TreeEvolutionStage.Early, 1,
            [], 1, 1, null, null, 10, 5, 2, 1, 0.0, 0, ["queimando"], []);

        var selfLoopBridge = new BridgeNodeDefinition(
            "bad_bridge_1", "br.test.name", "br.test.desc",
            "bad_node_1", 1, 10,
            ["queimando"], ["marcado"], ["queimando"], // auto-loop!
            1.2, 1000, 2);

        var badVariant = new TreeVariantDefinition(
            "bad_var_1", "bad_ind", "var.test.name", "var.test.play", "var.test.arc",
            "burst", true, ["queimando"], [badNode], [selfLoopBridge]);

        var badInd = new IndividualityDefinition(
            "bad_ind", "ind.test.name", "ind.test.summary",
            "umbral_vessel", PowerGrade.Grade2, 1.0, 1, ["bad_var_1"]);

        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters,
            vocations: payload.Vocations,
            individualities: [badInd],
            treeVariants: [badVariant],
            treeRules: payload.TreeRules);

        Assert.Contains(errors, e => e.Category == "tree_variants" && e.Message.Contains("esperado 75"));
        Assert.Contains(errors, e => e.Category == "tree_variants" && e.Message.Contains("Composição inválida"));
        Assert.Contains(errors, e => e.Category == "tree_variants" && e.Message.Contains("pontes"));
        Assert.Contains(errors, e => e.Category == "bridge_nodes" && e.Message.Contains("auto-loop"));
    }
}
