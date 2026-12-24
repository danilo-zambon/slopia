using System.Text.Json;
using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase3ApprovalStudioAndPriorityPackTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void PriorityTop5Pack_CoversAllSevenPowerGrades_AndPassesAllFourGates()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.True(payload.Skills.Count >= 24, $"Esperadas ao menos 24 skills curadas, encontradas {payload.Skills.Count}.");
        Assert.All(report.PowerEvaluations, e => Assert.True(e.IsApproved, $"{e.SkillId} [{e.Grade}] PowerIndex={e.EffectivePowerIndex:F2}: {string.Join(" | ", e.Violations)}"));
        Assert.All(report.SimulationResults, s => Assert.True(s.Passed, $"{s.SkillId}: {s.FailureReason}"));
        Assert.True(report.IsApproved);

        // Confirma presença de todas as 7 faixas assimétricas de Grau (Grade4 até Anomaly!)
        foreach (var grade in Enum.GetValues<PowerGrade>())
            Assert.Contains(payload.Skills, s => s.Grade == grade);
    }

    [Fact]
    public async Task TwoPassStudioCurator_CatchesLeakedAnimeNameOnRound1_RepairsViaCriticOnRound2_AndHotReloadsBundle()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());

        var badSkillWithLeak = new SpatialSkillDefinition(
            Id: "amber_flash_counter",
            NameKey: "skill.amber_flash_counter.name",
            DescriptionKey: "skill.amber_flash_counter.desc",
            PowerSourceId: "breath_cadence",
            Grade: PowerGrade.Grade4,
            Targeting: SpatialTargetingMode.TargetLock,
            ExhaustGroupId: "attack",
            TileMaskId: null,
            RangeSqm: 1,
            RequiresLineOfSight: true,
            CooldownMs: 2200,
            CastTimeMs: 0,
            ResourceCost: 18,
            HpPercentCost: 0,
            Conditions: [],
            BindingVow: null,
            Effects: [new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Agility, 1.30, DamageElement.Voltaic)],
            Visual: new SkillVisualSpec(ProceduralVfxArchetype.LightningChain, "#FFEE58", "#F9A825", "#FFFFFF", 50101));

        // Rodada 1: modelo simulado vaza "Tanjiro" e "Jujutsu" no texto i18n -> IpLeakScanner DEVE bloquear!
        var round1Envelope = new StudioSkillDraftEnvelope(
            badSkillWithLeak,
            new Dictionary<string, string>
            {
                ["skill.amber_flash_counter.name"] = "Corte Relampago de Tanjiro",
                ["skill.amber_flash_counter.desc"] = "Golpe inspirado em Jujutsu que eletrocuta o alvo."
            },
            "Rascunho inicial com vazamento.");

        // Rodada 2: crítico recebe o erro Anti-IP e reescreve com glossário limpo do universo -> 4 portões aprovam!
        var round2Envelope = new StudioSkillDraftEnvelope(
            badSkillWithLeak,
            new Dictionary<string, string>
            {
                ["skill.amber_flash_counter.name"] = "Centelha do Passo Solar",
                ["skill.amber_flash_counter.desc"] = "Canaliza {{term.vital_flux}} em estocada voltaica instantanea."
            },
            "Corrigido pelo critico usando glossario original.");

        var fakeLlm = new ScriptedSequenceLlmClient(
            JsonSerializer.Serialize(round1Envelope, ContentBundleCompiler.JsonOptions),
            JsonSerializer.Serialize(round2Envelope, ContentBundleCompiler.JsonOptions));

        var dossier = new PrivateWorkReferenceDossier(
            "ds",
            6,
            "Demon Slayer",
            "Respiracao concentrada.",
            [new CharacterAbilityReference("Secundario", "Zenitsu — Primeiro Estilo", "Arranco relampago instantaneo.", "Grade4")]);

        var curator = new TwoPassStudioCurator(fakeLlm, maxRounds: 3);
        var outcome = await curator.DraftAndVerifySkillAsync(dossier, dossier.Abilities[0], PowerGrade.Grade4, basePayload);

        Assert.True(outcome.Approved);
        Assert.Equal(2, outcome.RoundsExecuted);
        Assert.Contains(outcome.RejectionHistory, r => r.Contains("Anti-IP", StringComparison.Ordinal));

        // Compila novo bundle .pak com a skill aprovada e aplica Hot-Reload sem restart no AuthoritativeWorldLoop!
        var mergedGlossary = new Dictionary<string, string>(basePayload.Glossary, StringComparer.Ordinal);
        foreach (var (k, v) in outcome.ApprovedGlossaryEntries!)
            mergedGlossary[k] = v;

        var livePayload = basePayload with
        {
            Glossary = mergedGlossary,
            Skills = [.. basePayload.Skills, outcome.ApprovedSkill!]
        };

        var (pakBytes, newHash, _) = ApprovalPipeline.ApproveAndCompile(livePayload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir()));
        var loop = new AuthoritativeWorldLoop(store);

        _ = store.StageBundleBytes(pakBytes);
        _ = loop.StepSingleTick();

        Assert.Equal(newHash, loop.CurrentContent.ContentHash);
        Assert.True(loop.CurrentContent.Skills.ContainsKey("amber_flash_counter"));
    }

    private sealed class ScriptedSequenceLlmClient(params string[] responses) : IStudioJsonLlmClient
    {
        private int _index;

        public Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, double temperature, CancellationToken ct = default)
        {
            var resp = _index < responses.Length ? responses[_index++] : string.Empty;
            return Task.FromResult(resp);
        }
    }
}
