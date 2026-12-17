using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class AiTwoStepPipelineV6Tests
{
    private sealed class CapturingTwoStepMockLlm : ILocalLlmClient
    {
        public List<(AiGenerationProfile Profile, string UserPrompt)> Calls { get; } = [];
        private int _callIndex;
        private readonly Func<int, string?> _responder;

        public CapturingTwoStepMockLlm(Func<int, string?> responder) => _responder = responder;

        public Task<(bool Available, string Detail)> CheckHealthAsync(CancellationToken ct = default) =>
            Task.FromResult((true, "Mock LLM OK"));

        public Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default) =>
            CompleteJsonAsync(systemPrompt, userPrompt, AiGenerationProfile.ForGenerator(new AiOptions(), 1), ct);

        public Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, AiGenerationProfile profile, CancellationToken ct = default)
        {
            Calls.Add((profile, userPrompt));
            return Task.FromResult(_responder(_callIndex++));
        }
    }

    [Fact]
    public async Task TwoStepPipeline_SendsMultiParameterProfiles_AndCriticRewritesGenericSkills()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.GetRequired("guerreiro");
        var spec = catalog.GetRequired("feiticeiro");
        var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "ai_test_char");
        var fullTree = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innate, "ai_test_char");
        var route0 = fullTree.Where(n => n.RouteId == "route_0").Take(4).ToList();

        var firstNodeId = route0[0].NodeId;
        var secondNodeId = route0[1].NodeId;

        var mockLlm = new CapturingTwoStepMockLlm(idx => idx switch
        {
            // Passo 1 (Agente Gerador): devolve 1 skill genérica clichê ("Golpe Forte") + 1 skill boa
            0 => $$"""
            {
              "routeId": "route_0",
              "nodes": [
                {
                  "nodeId": "{{firstNodeId}}",
                  "name": "Golpe Forte",
                  "description": "Um golpe genérico simples.",
                  "kind": "Active",
                  "target": "SingleEnemy",
                  "element": "Fire",
                  "mpCost": 10,
                  "effects": [ { "op": "Damage", "scalingStat": "Str", "multiplier": 1.2, "element": "Fire" } ]
                },
                {
                  "nodeId": "{{secondNodeId}}",
                  "name": "Corte da Fenda Carmesim",
                  "description": "Abre brecha dimensional aplicando fenômeno.",
                  "kind": "Active",
                  "target": "SingleEnemy",
                  "element": "Fire",
                  "mpCost": 12,
                  "effects": [
                    { "op": "MultiHit", "hitCount": 2, "scalingStat": "Str", "multiplier": 0.65, "element": "Fire" },
                    { "op": "ComboTagApply", "comboTag": "brecha_nasc_a", "durationTurns": 3 }
                  ]
                }
              ]
            }
            """,
            // Passo 2 (Agente Crítico): detecta "Golpe Forte" e reescreve com identidade única + ComboTag!
            _ => $$"""
            {
              "approved": true,
              "critiqueSummary": "Substituído 'Golpe Forte' por técnica única de Respiração + Fenômeno.",
              "rewrittenNodes": [
                {
                  "nodeId": "{{firstNodeId}}",
                  "reason": "Nome clichê e efeito genérico.",
                  "name": "Quarta Respiração: Brasas da Ruptura",
                  "description": "Corte em arco que aplica brecha_nasc_a e pulsa a Individualidade.",
                  "kind": "Active",
                  "target": "SingleEnemy",
                  "element": "Fire",
                  "mpCost": 11,
                  "effects": [
                    { "op": "ComboTagApply", "comboTag": "brecha_nasc_a", "durationTurns": 3, "element": "Fire" },
                    { "op": "InnatePulse", "amount": 2, "phenomenon": "Chama", "element": "Fire" }
                  ]
                }
              ]
            }
            """
        });

        var options = new AiOptions { Enabled = true, MaxCritiqueRounds = 2, CreativityDial = 0.92, NumCtx = 16384 };
        var orchestrator = new TwoStepSkillAiOrchestrator(mockLlm, options);
        var packet = new SkillAiContextPacket(
            birth, spec, innate, "route_0", route0[0].BranchName, "brecha_nasc_a",
            route0, ["Nome Global Já Usado"], [], "salt_poetico_unico", 0.92, 2);

        var result = await orchestrator.RefineRouteTwoStepAsync(packet);

        Assert.True(result.GeneratedByLlm);
        Assert.Equal(1, result.CritiqueRoundsExecuted);
        Assert.Equal(1, result.RewrittenByCriticCount);
        Assert.Equal(2, mockLlm.Calls.Count);

        // Verifica perfis avançados distintos (Gerador criativo vs Crítico cirúrgico + parâmetros ricos!)
        var genProf = mockLlm.Calls[0].Profile;
        var critProf = mockLlm.Calls[1].Profile;
        Assert.True(genProf.Temperature > critProf.Temperature);
        Assert.Equal(16384, genProf.NumCtx);
        Assert.True(genProf.RepeatPenalty >= 1.15);
        Assert.True(genProf.TopK >= 50);
        Assert.Contains("DOSSIÊ DE 12 PARÂMETROS", mockLlm.Calls[0].UserPrompt);
        Assert.Contains("Nome Global Já Usado", mockLlm.Calls[0].UserPrompt);

        // Verifica que o Crítico eliminou o clichê "Golpe Forte" e manteve a skill única
        var refinedFirst = result.RefinedNodes.First(n => n.NodeId == firstNodeId);
        Assert.Equal("Quarta Respiração: Brasas da Ruptura", refinedFirst.Skill.Name);
        Assert.True(refinedFirst.IsRefinedByAi);
        Assert.Contains(refinedFirst.Skill.Effects, e => e.Op == EffectOp.InnatePulse || (e.TriggeredEffects?.Any(t => t.Op == EffectOp.InnatePulse) == true));
    }

    [Fact]
    public async Task TwoStepPipeline_OfflineFallback_Works100PercentWithoutOllama()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.GetRequired("alquimista");
        var spec = catalog.GetRequired("cronomante");

        var offlineLlm = new CapturingTwoStepMockLlm(_ => null);
        var options = new AiOptions { Enabled = false };
        var orchestrator = new TwoStepSkillAiOrchestrator(offlineLlm, options);

        var innateRes = await orchestrator.GenerateInnateAndCoreTwoStepAsync(birth, spec, "offline_salt", []);
        Assert.False(innateRes.GeneratedByLlm);
        Assert.False(string.IsNullOrWhiteSpace(innateRes.Individuality.Name));

        var tree = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innateRes.Individuality, "offline_salt");
        var routeNodes = tree.Where(n => n.RouteId == "route_0").ToList();
        var routeRes = await orchestrator.RefineRouteTwoStepAsync(new SkillAiContextPacket(
            birth, spec, innateRes.Individuality, "route_0", routeNodes[0].BranchName, "brecha_nasc_a",
            routeNodes, [], [], "offline_salt", 0.85, 2));

        Assert.False(routeRes.GeneratedByLlm);
        Assert.Equal(routeNodes.Count, routeRes.RefinedNodes.Count);
        Assert.Empty(offlineLlm.Calls); // Zero chamadas HTTP quando desabilitado!

        var ms30 = await orchestrator.GenerateAwakeningMilestoneTwoStepAsync(innateRes.Individuality, 30, "route_0+route_2", StatKind.Mag);
        Assert.Equal(30, ms30.UnlockLevel);
        Assert.False(string.IsNullOrWhiteSpace(ms30.Name));
    }
}
