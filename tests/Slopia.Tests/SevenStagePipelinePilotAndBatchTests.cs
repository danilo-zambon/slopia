using System.Text.Json;
using ApprovalStudio;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Storage;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace Slopia.Tests;

public sealed class SevenStagePipelinePilotAndBatchTests(ITestOutputHelper output)
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data")) &&
                Directory.Exists(Path.Combine(dir.FullName, "tools", "ApprovalStudio")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }

    private sealed class DelegateDraftProvider(
        Func<CharacterDossierSheet, PackedBundlePayload, int, IReadOnlyList<string>, IndividualityDraftBundle> fn)
        : IIndividualityDraftProvider
    {
        public Task<IndividualityDraftBundle> GenerateOrRewriteAsync(
            CharacterDossierSheet dossier,
            PackedBundlePayload basePayload,
            int attemptNumber,
            IReadOnlyList<string> previousRejections,
            CancellationToken ct = default) =>
            Task.FromResult(fn(dossier, basePayload, attemptNumber, previousRejections));
    }

    private static List<CharacterDossierSheet> LoadPrivateDossiers(string repoRoot)
    {
        var path = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references", "all_18_character_dossiers.json");
        if (File.Exists(path))
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<List<CharacterDossierSheet>>(json, ContentBundleCompiler.JsonOptions)!;
        }

        // Em CI (checkout limpo sem private-references/ ignorado pelo .gitignore), gera dossiês sintéticos determinísticos para validar as 7 etapas.
        string[] works =
        [
            "jjk", "hxh", "bleach", "black_clover", "jjk_modulo", "one_piece", "frieren", "demon_slayer", "naruto",
            "jojo", "chainsaw_man", "mha", "mashle", "berserk", "akashic", "tog", "slime", "solo_leveling"
        ];
        var list = new List<CharacterDossierSheet>
        {
            new(
                DossierId: "dossier_pilot_jjk_ratio",
                WorkCode: "jjk",
                OriginalWorkTitle: "SyntheticPilot",
                CharacterName: "PilotSubject",
                CharacterRole: "Secundario",
                PowerSystemFantasy: "Corte preciso por proporcao geometrica com marca e ruptura.",
                CorePowers: ["Marca de proporcao", "Ruptura no ponto critico", "Colapso estrutural"],
                ActivationRulesAndCosts: ["Exige leitura de alvo e janela de recarga"],
                HardLimitsAndWeaknesses: ["Alcance curto e custo de energia"],
                EvolutionEarlyMidLate: "Inicial: marcacao -> Medio: ruptura -> Final: veredito",
                VisualIdentityNotes: "Fio geometrico brilhante com impacto medido.",
                ExpectedMechanicTags: ["marcado", "lamina", "voto"],
                Sources: ["ci-synthetic-fixture"],
                Uncertainties: [])
        };
        foreach (var w in works)
        {
            list.Add(new CharacterDossierSheet(
                DossierId: $"dossier_ci_{w}",
                WorkCode: w,
                OriginalWorkTitle: $"Synthetic_{w}",
                CharacterName: $"Subject_{w}",
                CharacterRole: "Principal",
                PowerSystemFantasy: $"Fantasia sintetica de validacao para {w}.",
                CorePowers: ["Tecnica base", "Evolucao tatica", "Tecnica suprema"],
                ActivationRulesAndCosts: ["Custo de energia e recarga em segundos"],
                HardLimitsAndWeaknesses: ["Janela de recarga e posicionamento"],
                EvolutionEarlyMidLate: "Early -> Mid -> Late",
                VisualIdentityNotes: "VFX procedural unico em pixel art.",
                ExpectedMechanicTags: [],
                Sources: ["ci-synthetic-fixture"],
                Uncertainties: []));
        }
        return list;
    }

    [Fact]
    public async Task SevenStagePipeline_RewriteLoop_MustRejectBoringPercentOnlyDraftAndApproveAfterRewrite()
    {
        var root = FindRepoRoot();
        var dataDir = Path.Combine(root, "data");
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var dossiers = LoadPrivateDossiers(root);
        var pilotDossier = dossiers.Single(d => d.DossierId == "dossier_pilot_jjk_ratio");

        var pilotInd = basePayload.Individualities!.Single(i => i.Id == "ind_proporcao_corte");
        var pilotVariants = basePayload.TreeVariants!.Where(v => v.IndividualityId == "ind_proporcao_corte").ToList();
        var pilotSkills = basePayload.Skills.Where(s => s.Id is
            "ratio_mark_incision" or "ratio_seven_three_rupture" or "structural_collapse_tremor" or
            "measured_guard_counter" or "overtime_vow_release" or "collapse_faultline_verdict").ToList();

        // Tentativa 1: remove hooks/tags/cdr dos modificadores e keystones (só bônus de %) -> deve falhar na Etapa 4 (Diversão)!
        // Tentativa 2: reescreve restaurando os hooks reais -> deve passar Etapas 1..6 e entrar na Etapa 7!
        var provider = new DelegateDraftProvider((_, _, attempt, prevRejections) =>
        {
            if (attempt == 1)
            {
                var boringVariants = pilotVariants.Select(v => v with
                {
                    Nodes = v.Nodes.Select(n => n.Kind is SkillTreeNodeKind.Modifier or SkillTreeNodeKind.Keystone
                        ? n with { TargetModifierTag = null, GrantedSkillId = null, ProducedMarkers = [], ConsumedMarkers = [], CooldownReductionMs = 0 }
                        : n).ToList()
                }).ToList();

                return new IndividualityDraftBundle(pilotInd, boringVariants, pilotSkills, [], "Rascunho genérico de teste");
            }

            Assert.Contains(prevRejections, r => r.Contains("Anti-Bônus Genérico"));
            return new IndividualityDraftBundle(pilotInd, pilotVariants, pilotSkills, [], "Rascunho reescrito com mecânicas reais");
        });

        var outcome = await SevenStageGenerationPipeline.RunAsync(pilotDossier, provider, basePayload, maxRewriteAttempts: 3);

        Assert.True(outcome.EnqueuedForHumanApproval);
        Assert.Equal("PendingReview", outcome.QueueStatus);
        Assert.Equal(2, outcome.AttemptsUsed);
        Assert.Equal("Stage4_FunReview", outcome.AttemptHistory[0].FailedStage);
        Assert.True(outcome.AttemptHistory[1].PassedAllGates);
        Assert.True(outcome.Fun!.Passed && outcome.Fun.FunScore >= 75);
        Assert.True(outcome.Fidelity!.Passed && outcome.Fidelity.FidelityScore >= 75);
    }

    [Fact]
    public async Task PilotJjkRatioIndividuality_MustPassAll7Stages_EnterPrivateQueue_AndBePlayableIn20HzWorldLoop()
    {
        var root = FindRepoRoot();
        var dataDir = Path.Combine(root, "data");
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var dossiers = LoadPrivateDossiers(root);
        var pilotDossier = dossiers.Single(d => d.DossierId == "dossier_pilot_jjk_ratio");

        var pilotInd = basePayload.Individualities!.Single(i => i.Id == "ind_proporcao_corte");
        var pilotVariants = basePayload.TreeVariants!.Where(v => v.IndividualityId == "ind_proporcao_corte").ToList();
        var pilotSkills = basePayload.Skills.Where(s => s.Id is
            "ratio_mark_incision" or "ratio_seven_three_rupture" or "structural_collapse_tremor" or
            "measured_guard_counter" or "overtime_vow_release" or "collapse_faultline_verdict").ToList();

        var provider = new DelegateDraftProvider((_, _, _, _) =>
            new IndividualityDraftBundle(pilotInd, pilotVariants, pilotSkills, [], "Piloto JJK — Corte da Proporção"));

        var outcome = await SevenStageGenerationPipeline.RunAsync(pilotDossier, provider, basePayload);
        Assert.True(outcome.EnqueuedForHumanApproval, string.Join(" | ", outcome.AttemptHistory.SelectMany(h => h.RejectionReasons)));
        Assert.Equal("PendingReview", outcome.QueueStatus);
        Assert.True(outcome.Technical!.Passed);
        Assert.True(outcome.Fun!.Passed);
        Assert.True(outcome.Fidelity!.Passed);
        Assert.True(outcome.Simulation!.Passed);

        // Etapa 7: entra na fila privada do ApprovalStudio.Web como PendingReview e só após aprovação humana vai para o jogo
        var tempStudioDb = Path.Combine(Path.GetTempPath(), $"studio_pilot_{Guid.NewGuid():N}.db");
        try
        {
            var store = new StudioStateStore(tempStudioDb);
            var queued = store.EnqueueIndividualityFromPipeline(outcome);
            Assert.Equal(ReviewStatus.PendingReview, queued.Status);
            Assert.Equal("ind_proporcao_corte", queued.IndividualityId);
            Assert.True(store.ReviewIndividualityQueueItem(queued.QueueId, ReviewStatus.Approved, "danilo", "Piloto aprovado"));

            var approvedItems = store.ListIndividualityQueue(ReviewStatus.Approved);
            Assert.Single(approvedItems);

            // Valida que o piloto é 100% jogável no servidor autoritativo 20 Hz
            var content = ContentBundleCompiler.LoadFromDirectory(dataDir);
            var world = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
            var player = new LiveActorState
            {
                EntityId = world.AllocateEntityId(),
                CharacterId = "pilot_hero",
                Name = "MedidorPiloto",
                Level = 50,
                Hp = 300,
                MaxHp = 300,
                PrimaryResource = 200,
                MaxPrimaryResource = 200
            };

            var inds = new[] { "ind_proporcao_corte", "ind_veia_infinita", "ind_trama_voto" };
            var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed("pilot_hero", "espadachim_espiritual", inds);
            world.EnforceTreeSkillUnlock = false;
            Assert.True(world.InitializeCharacterVocationAndTree(player, "espadachim_espiritual", inds, seed));
            Assert.True(world.TrySpawnActor(player, new TileCoord(5, 5, 0), 4));

            var targetMonId = world.AllocateEntityId();
            var monster = new LiveActorState
            {
                EntityId = targetMonId,
                CharacterId = "dummy_mon",
                Name = "BonecoPiloto",
                IsMonster = true,
                Hp = 1000,
                MaxHp = 1000
            };
            Assert.True(world.TrySpawnActor(monster, new TileCoord(5, 4, 0), 8));

            // Conjura Incisão da Proporção Medida (aplica marca 7:3) e depois Ruptura no Ponto Exato (consome marca)
            world.EnqueueIntent(player.EntityId, new UseSkillIntentPacket("ratio_mark_incision", GridDirection.North, targetMonId, null));
            _ = world.StepSingleTick();
            Assert.True(monster.Hp < 1000, "Skill piloto ratio_mark_incision deve causar dano real em 20 Hz.");
            Assert.True(monster.ActiveMarksUntilTick.ContainsKey("proporcao_sete_tres"), "Skill piloto deve aplicar marca de proporção.");

            // Avança exaustão de ataque (2s = 40 ticks) e executa a Ruptura consumindo a marca
            var hpAfterMark = monster.Hp;
            for (var t = 0; t < 42; t++) _ = world.StepSingleTick();
            world.EnqueueIntent(player.EntityId, new UseSkillIntentPacket("ratio_seven_three_rupture", GridDirection.North, targetMonId, null));
            _ = world.StepSingleTick();
            Assert.True(monster.Hp < hpAfterMark, "Skill piloto ratio_seven_three_rupture deve executar dano consumindo a marca.");

            output.WriteLine($"Piloto JJK aprovado nas 7 etapas e jogável em 20 Hz | Fun={outcome.Fun.FunScore} | Fidelity={outcome.Fidelity.FidelityScore} | HP Monstro: 1000 -> {hpAfterMark} -> {monster.Hp}");
        }
        finally
        {
            if (File.Exists(tempStudioDb)) try { File.Delete(tempStudioDb); } catch { }
        }
    }

    [Fact]
    public async Task BatchAll18Works_MustPassAll7StagesAndEnqueueForHumanApproval()
    {
        var root = FindRepoRoot();
        var dataDir = Path.Combine(root, "data");
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var dossiers = LoadPrivateDossiers(root).Where(d => !d.DossierId.StartsWith("dossier_pilot")).ToList();
        Assert.Equal(18, dossiers.Count);

        var indByWork = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["jjk"] = "ind_veia_infinita",
            ["hxh"] = "ind_trama_voto",
            ["bleach"] = "ind_lamina_espirito",
            ["black_clover"] = "ind_grimorio_nulo",
            ["jjk_modulo"] = "ind_circuito_modulo",
            ["one_piece"] = "ind_vontade_mares",
            ["frieren"] = "ind_lexico_milenar",
            ["demon_slayer"] = "ind_cadencia_solar",
            ["naruto"] = "ind_selos_espiral",
            ["jojo"] = "ind_relogio_astral",
            ["chainsaw_man"] = "ind_pacto_serra",
            ["mha"] = "ind_legado_cinetico",
            ["mashle"] = "ind_forca_absoluta",
            ["berserk"] = "ind_armadura_cicatriz",
            ["akashic"] = "ind_verso_alterado",
            ["tog"] = "ind_torre_corrente",
            ["slime"] = "ind_nucleo_voraz",
            ["solo_leveling"] = "ind_legiao_monarca"
        };

        var tempStudioDb = Path.Combine(Path.GetTempPath(), $"studio_batch18_{Guid.NewGuid():N}.db");
        try
        {
            var store = new StudioStateStore(tempStudioDb);
            foreach (var dossier in dossiers)
            {
                var indId = indByWork[dossier.WorkCode];
                var ind = basePayload.Individualities!.Single(i => i.Id == indId);
                var variants = basePayload.TreeVariants!.Where(v => v.IndividualityId == indId).ToList();

                var provider = new DelegateDraftProvider((_, _, _, _) =>
                    new IndividualityDraftBundle(ind, variants, [], [], $"Lote 18 obras: {dossier.WorkCode}"));

                var outcome = await SevenStageGenerationPipeline.RunAsync(dossier, provider, basePayload);
                Assert.True(outcome.EnqueuedForHumanApproval, $"Obra '{dossier.WorkCode}' falhou: {string.Join(" | ", outcome.AttemptHistory.SelectMany(h => h.RejectionReasons))}");
                store.EnqueueIndividualityFromPipeline(outcome);
            }

            var queued = store.ListIndividualityQueue(ReviewStatus.PendingReview);
            Assert.Equal(18, queued.Count);
            output.WriteLine($"Lote de 18 obras (1 por obra) aprovado nas 7 etapas e enfileirado como PendingReview (18/18).");
        }
        finally
        {
            if (File.Exists(tempStudioDb)) try { File.Delete(tempStudioDb); } catch { }
        }
    }
}
