using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class UnifiedRadialTreeV6Tests
{
    [Fact]
    public void UnifiedRadialTree_Has145Nodes_All7Rarities_StrictMonotonicity_ZeroRouteDuplicates_AndWorldNodes()
    {
        var catalog = ClassCatalog.LoadDefault();
        (string Birth, string Spec)[] pairs =
        [
            ("guerreiro", "feiticeiro"),
            ("ladino", "cronomante"),
            ("duelista_arcanos", "engenheiro_arcano"),
            ("andarilho_vazio", "psionico_esper"),
            ("bruxo_runico", "mestre_almas")
        ];

        foreach (var (bId, sId) in pairs)
        {
            var birth = catalog.GetRequired(bId);
            var spec = catalog.GetRequired(sId);
            var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, $"salt_{bId}_{sId}");
            var tree = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innate, $"salt_{bId}_{sId}");

            Assert.Equal(145, tree.Count);
            var report = SkillDiversityAuditor.AuditUnifiedTree(tree);
            Assert.True(report.Passed, $"Falha na auditoria ({bId}+{sId}): {string.Join(" | ", report.Violations)}");
            Assert.Equal(145, report.UniqueNameCount);
            Assert.InRange(report.AnomalyCount, 1, 2);
            Assert.True(report.WorldGameplayNodesCount >= 18);
            Assert.Equal(12, report.BridgeNodesCount);

            // Verifica raridade desacoplada do nível (há Épica/Lendária/Anomalia também em anéis médios Nv. <= 50!)
            Assert.Contains(tree, n => n.Ring is >= 2 and <= 3 && n.RequiredLevel <= 50 && n.Rarity >= SkillRarity.Epica);
        }
    }

    [Fact]
    public void TwoCharactersWithSameClasses_GetDifferentIndividualitiesAndTrees()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.GetRequired("ninja");
        var spec = catalog.GetRequired("alquimista");

        var innateA = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "char_alpha_01");
        var innateB = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "char_beta_99");
        var treeA = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innateA, "char_alpha_01");
        var treeB = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innateB, "char_beta_99");

        Assert.NotEqual(innateA.Name, innateB.Name);
        var namesA = treeA.Select(n => n.Skill.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var namesB = treeB.Select(n => n.Skill.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var overlap = namesA.Intersect(namesB).Count();
        Assert.True(overlap < 100, $"Árvores de personagens com mesmas classes deveriam ser bem distintas (overlap={overlap}).");
    }

    [Fact]
    public void PointCost1And2_AdaptiveApex_BindingVows_AtomicRespec_AndGrimoireInspect()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_v6_respec_{Guid.NewGuid():N}.db");
        try
        {
            var db = new WorldDatabase(dbPath);
            var catalog = ClassCatalog.LoadDefault();
            var sim = new WorldSimulation(db, catalog, mapSeed: 2026, rngSeed: 19);

            var (player, initial) = sim.ConnectPlayer("Constelador", "feiticeiro");
            var sheet = initial.Select(m => m.Message).OfType<CharacterSheetMessage>().First();
            Assert.Equal(145, sheet.AvailableTreeNodes.Count);
            Assert.NotNull(sheet.Individuality);
            Assert.Contains("constellation_core", sheet.UnlockedNodeIds);

            // Eleva nível e ouro para testar desbloqueio até Ponte do Anel 3 + Voto + Respec
            player.Record.Level = 55;
            player.Record.UnspentSkillPoints = 30;
            player.Record.Gold = 1000;
            db.SavePlayer(player.Record);

            // Desbloqueia caminho real até a Ponte do Anel 3: r0_ring1_s1 -> r0_ring2_s3 -> bridge_r3_0_1
            var bridgeR3 = sheet.AvailableTreeNodes.First(n => n.NodeId == "bridge_r3_0_1");
            Assert.Equal(2, bridgeR3.PointCost);
            var r2ParentId = bridgeR3.GetEffectiveParentIds().First();
            var r2Node = sheet.AvailableTreeNodes.First(n => n.NodeId == r2ParentId);
            var r1ParentId = r2Node.GetEffectiveParentIds().First();

            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(r1ParentId));
            sim.StepTick();
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(r2ParentId));
            sim.StepTick();

            var ptsBeforeBridge = player.Record.UnspentSkillPoints;
            sim.EnqueueCommand(player.Record.Id, new UnlockSkillNodeIntent(bridgeR3.NodeId));
            var bridgeOut = sim.StepTick();
            Assert.Equal(ptsBeforeBridge - 2, player.Record.UnspentSkillPoints); // Ponte R3 custa 2 pts!
            Assert.Contains(bridgeOut, o => o.Message is LogMessage lm && lm.Text.Contains("ÁRVORE VIVA"));
            Assert.Contains("bridge_r3_0_1", player.Record.UnlockedAdaptiveBridges);

            // Ativa Voto das Cinco Lâminas (limita deck a 5)
            sim.EnqueueCommand(player.Record.Id, new ToggleBindingVowIntent(BuildBindingVowId.DeckFiveOverclock, true));
            sim.StepTick();
            Assert.Contains(BuildBindingVowId.DeckFiveOverclock, player.Record.ActiveBuildVows);

            // Inspeciona próprio Grimório na Cidade Segura
            sim.EnqueueCommand(player.Record.Id, new InspectGrimoireIntent(player.Record.Id));
            var grimOut = sim.StepTick();
            Assert.Contains(grimOut, o => o.Message is GrimoireInspectMessage gm && gm.Individuality.Name == player.Record.Individuality!.Name);

            // Executa Respec atômico em ouro na Cidade Segura -> devolve 100% dos pontos e limpa votos!
            var goldBefore = player.Record.Gold;
            sim.EnqueueCommand(player.Record.Id, new RespecSkillTreeIntent(""));
            var respecOut = sim.StepTick();
            Assert.Contains(respecOut, o => o.Message is LogMessage lm && lm.Text.Contains("RESPEC CONCLUÍDO"));
            Assert.Equal(30, player.Record.UnspentSkillPoints);
            Assert.Equal(goldBefore - 200, player.Record.Gold);
            Assert.Empty(player.Record.ActiveBuildVows);
            Assert.Single(player.Record.UnlockedNodeIds);
            Assert.Equal("constellation_core", player.Record.UnlockedNodeIds[0]);
            Assert.Equal(1, player.Record.RespecCount);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
