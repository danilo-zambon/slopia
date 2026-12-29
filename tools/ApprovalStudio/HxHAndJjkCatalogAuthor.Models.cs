using System.Text;
using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace ApprovalStudio;

public sealed record CharacterSkillBlueprint(
    string Id,
    string PtBrName,
    string PtBrDesc,
    PowerGrade Grade,
    SpatialTargetingMode Targeting,
    string ExhaustGroupId,
    string? TileMaskId,
    int RangeSqm,
    bool RequiresLineOfSight,
    int CooldownMs,
    int CastTimeMs,
    int ResourceCost,
    double HpPercentCost,
    int ImpactDelayMs,
    IReadOnlyList<ActivationConditionSpec> Conditions,
    BindingVowConstraintSpec? BindingVow,
    string? VowPtBrDesc,
    IReadOnlyList<RealtimeEffectOperation> Effects,
    ProceduralVfxArchetype VfxArchetype,
    string PrimaryHex,
    string SecondaryHex,
    string AccentHex,
    IReadOnlyList<ComposableSkillPiece>? ComposablePieces = null,
    IReadOnlyList<string>? RequestedMechanics = null);

public sealed record CharacterVariantBlueprint(
    string VariantId,
    string PtBrName,
    string PtBrPlaystyle,
    string PtBrEvolutionArc,
    string PlaystyleArchetype,
    IReadOnlyList<string> SignatureMarkers);

public sealed record CharacterIndividualityBlueprint(
    string WorkCode,
    string OriginalWorkTitle,
    string CharacterName,
    string CharacterRole,
    string IndividualityId,
    string PtBrName,
    string PtBrSummary,
    string PowerSourceId,
    PowerGrade Grade,
    bool IsPhysicalOnly,
    string PowerSystemFantasy,
    IReadOnlyList<string> CorePowers,
    IReadOnlyList<string> ActivationRulesAndCosts,
    IReadOnlyList<string> HardLimitsAndWeaknesses,
    string EvolutionEarlyMidLate,
    string VisualIdentityNotes,
    IReadOnlyList<string> ExpectedMechanicTags,
    IReadOnlyList<CharacterVariantBlueprint> Variants,
    IReadOnlyList<CharacterSkillBlueprint> Skills);

public static partial class HxHAndJjkCatalogAuthor
{
    private static readonly string[] UpgradeEffects =
    [
        "effect_lifesteal", "effect_energy_siphon", "effect_crit_focus", "effect_burn_dot",
        "effect_slow_chill", "effect_cast_shield", "effect_execute_low_hp", "effect_cooldown_haste",
        "effect_aoe_amplification", "effect_thorns_reflect", "effect_move_speed_surge", "effect_bridge_catalyst"
    ];

    private static readonly Dictionary<string, (string Title, string Desc)> UpgradeEffectText = new(StringComparer.Ordinal)
    {
        ["effect_lifesteal"] = ("Dreno Vital", "Converte parte do dano causado por esta tecnica em cura direta."),
        ["effect_energy_siphon"] = ("Sifao de Fluxo", "Recupera energia espiritual ao atingir inimigos com esta tecnica."),
        ["effect_crit_focus"] = ("Foco Critico", "Amplia a chance e o impacto de golpes criticos desta tecnica."),
        ["effect_burn_dot"] = ("Queimadura Residual", "Aplica dano periodico continuo nos alvos atingidos."),
        ["effect_slow_chill"] = ("Frenagem Tatica", "Reduz a velocidade de deslocamento do inimigo apos o impacto."),
        ["effect_cast_shield"] = ("Barreira de Conjuro", "Gera escudo protetor temporario ao executar a tecnica."),
        ["effect_execute_low_hp"] = ("Execucao Decisiva", "Aumenta fortemente o dano contra inimigos abaixo de 35% de vida."),
        ["effect_cooldown_haste"] = ("Cadencia Acelerada", "Reduz o tempo de recarga efetivo desta tecnica."),
        ["effect_aoe_amplification"] = ("Amplitude Espacial", "Potencializa a area e a pressao de impacto em multiplos alvos."),
        ["effect_thorns_reflect"] = ("Contrafluxo Reativo", "Devolve parte da pressao sofrida enquanto o efeito permanece ativo."),
        ["effect_move_speed_surge"] = ("Impulso de Passo", "Concede ganho breve de velocidade de passo apos conjurar."),
        ["effect_bridge_catalyst"] = ("Catalisador de Ponte", "Fortalece a ativacao de pontes semanticas e combos encadeados.")
    };

    private static readonly string[] GlobalBridgeRightMarkers =
        ["marcado", "queimando", "choque", "sombra", "lamina", "barreira", "selado", "crono", "impacto", "dominio", "voto", "sangramento"];

    public static IReadOnlyList<CharacterIndividualityBlueprint> GetAll60Blueprints()
    {
        var all = new List<CharacterIndividualityBlueprint>(60);
        all.AddRange(BuildHxHBlueprints());
        all.AddRange(BuildJjkBlueprints());
        return all;
    }

    public static int GenerateValidateAndSaveAll(string repoRoot)
    {
        var dataDir = Path.Combine(repoRoot, "data");
        var privateRefDir = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references");
        Directory.CreateDirectory(privateRefDir);

        var blueprints = GetAll60Blueprints();
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var bands = basePayload.GradeBands.ToDictionary(b => b.Grade);
        var masks = basePayload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var prettyOpts = new JsonSerializerOptions(ContentBundleCompiler.JsonOptions) { WriteIndented = true };

        // Remove versões antigas das 60 individualidades/skills caso esteja regenerando (idempotência total)
        var newIndIds = blueprints.Select(b => b.IndividualityId).ToHashSet(StringComparer.Ordinal);
        var newSkillIds = blueprints.SelectMany(b => b.Skills.Select(s => s.Id)).ToHashSet(StringComparer.Ordinal);
        var newVariantIds = blueprints.SelectMany(b => b.Variants.Select(v => v.VariantId)).ToHashSet(StringComparer.Ordinal);

        var existingSkillsKept = basePayload.Skills.Where(s => !newSkillIds.Contains(s.Id)).ToList();
        var existingVisualSigs = new HashSet<string>(
            existingSkillsKept.Select(s => VisualSignatureFingerprinter.ComputeCanonicalFingerprint(s.Visual)),
            StringComparer.Ordinal);

        var hxhSkills = new List<SpatialSkillDefinition>();
        var jjkSkills = new List<SpatialSkillDefinition>();
        var allNewSkills = new List<SpatialSkillDefinition>();
        var dossiers = new List<CharacterDossierSheet>();
        var newGlossary = new Dictionary<string, string>(basePayload.Glossary, StringComparer.Ordinal);
        newGlossary.Remove("vow.antena_berserk.desc");
        newGlossary.Remove("skill.celeste_sentidos_aguçados.name");
        newGlossary.Remove("skill.celeste_sentidos_aguçados.desc");

        var seedCounter = 810001;

        foreach (var bp in blueprints)
        {
            // Etapa 1 — Ficha Privada do Personagem
            dossiers.Add(new CharacterDossierSheet(
                DossierId: $"dossier_{bp.IndividualityId}",
                WorkCode: bp.WorkCode,
                OriginalWorkTitle: bp.OriginalWorkTitle,
                CharacterName: bp.CharacterName,
                CharacterRole: bp.CharacterRole,
                PowerSystemFantasy: bp.PowerSystemFantasy,
                CorePowers: bp.CorePowers,
                ActivationRulesAndCosts: bp.ActivationRulesAndCosts,
                HardLimitsAndWeaknesses: bp.HardLimitsAndWeaknesses,
                EvolutionEarlyMidLate: bp.EvolutionEarlyMidLate,
                VisualIdentityNotes: bp.VisualIdentityNotes,
                ExpectedMechanicTags: bp.ExpectedMechanicTags,
                Sources: [$"{bp.OriginalWorkTitle} — Obra Canonica (Anime/Manga)", "Analise de Combate Grid 20Hz Slopia"],
                Uncertainties: []));

            // Glossário da Individualidade
            newGlossary[$"ind.{bp.IndividualityId}.name"] = bp.PtBrName;
            newGlossary[$"ind.{bp.IndividualityId}.summary"] = bp.PtBrSummary;

            // Etapa 2 — 4 Skills Canônicas Calibradas por Personagem (garantindo >= 3 arquétipos VFX distintos)
            var usedVfxInChar = new HashSet<ProceduralVfxArchetype>();
            ProceduralVfxArchetype[] fallbackVfx =
            [
                ProceduralVfxArchetype.RunicSeal, ProceduralVfxArchetype.ExpandingWave,
                ProceduralVfxArchetype.EnergyBeam, ProceduralVfxArchetype.SlashArc,
                ProceduralVfxArchetype.DomainBarrier, ProceduralVfxArchetype.AuraPulse
            ];

            for (var sIdx = 0; sIdx < bp.Skills.Count; sIdx++)
            {
                var sb = bp.Skills[sIdx];
                var effVfx = sb.VfxArchetype;
                if (sIdx >= 2 && usedVfxInChar.Count < 3 && usedVfxInChar.Contains(effVfx))
                    effVfx = fallbackVfx.First(a => !usedVfxInChar.Contains(a));
                usedVfxInChar.Add(effVfx);
                if (effVfx != sb.VfxArchetype)
                    sb = sb with { VfxArchetype = effVfx };

                newGlossary[$"skill.{sb.Id}.name"] = sb.PtBrName;
                newGlossary[$"skill.{sb.Id}.desc"] = sb.PtBrDesc;
                if (sb.BindingVow is not null && !string.IsNullOrWhiteSpace(sb.VowPtBrDesc))
                    newGlossary[sb.BindingVow.DescriptionKey] = sb.VowPtBrDesc!;

                var reqMechs = sIdx == 0
                    ? bp.ExpectedMechanicTags.Where(MissingMechanicRegistry.IsSupported).Distinct(StringComparer.Ordinal).ToList()
                    : sb.RequestedMechanics;

                var visual = BuildUniqueVisual(sb, ref seedCounter, existingVisualSigs);
                var rawSkill = new SpatialSkillDefinition(
                    Id: sb.Id,
                    NameKey: $"skill.{sb.Id}.name",
                    DescriptionKey: $"skill.{sb.Id}.desc",
                    PowerSourceId: bp.PowerSourceId,
                    Grade: sb.Grade,
                    Targeting: sb.Targeting,
                    ExhaustGroupId: sb.ExhaustGroupId,
                    TileMaskId: sb.TileMaskId,
                    RangeSqm: sb.RangeSqm,
                    RequiresLineOfSight: sb.RequiresLineOfSight,
                    CooldownMs: sb.CooldownMs,
                    CastTimeMs: sb.CastTimeMs,
                    ResourceCost: sb.ResourceCost,
                    HpPercentCost: sb.HpPercentCost,
                    Conditions: sb.Conditions,
                    BindingVow: sb.BindingVow,
                    Effects: sb.Effects,
                    Visual: visual,
                    ImpactDelayMs: sb.ImpactDelayMs,
                    ComposablePieces: sb.ComposablePieces,
                    RequestedMechanics: reqMechs,
                    Scope: SkillScope.Tree);

                var calibrated = CalibrateSkillToGradeAndSim(rawSkill, bands[rawSkill.Grade], masks);
                allNewSkills.Add(calibrated);
                if (bp.WorkCode == "hxh") hxhSkills.Add(calibrated);
                else jjkSkills.Add(calibrated);
            }
        }

        // Pool completo de skills de árvore por PowerSource (para completar os 17 nós de skill de cada variante sem duplicatas!)
        var combinedTreeSkills = existingSkillsKept
            .Concat(allNewSkills)
            .Where(s => s.Scope == SkillScope.Tree)
            .ToList();
        var skillsById = combinedTreeSkills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var activePoolBySource = combinedTreeSkills
            .Where(s => !s.IsPassiveActivation)
            .GroupBy(s => s.PowerSourceId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList(), StringComparer.Ordinal);
        var passivePoolBySource = combinedTreeSkills
            .Where(s => s.IsPassiveActivation)
            .GroupBy(s => s.PowerSourceId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList(), StringComparer.Ordinal);
        var allActivePool = combinedTreeSkills.Where(s => !s.IsPassiveActivation).Select(s => s.Id).ToList();
        var allPassivePool = combinedTreeSkills.Where(s => s.IsPassiveActivation).Select(s => s.Id).ToList();

        var hxhVariants = new List<TreeVariantDefinition>();
        var jjkVariants = new List<TreeVariantDefinition>();
        var newIndividualities = new List<IndividualityDefinition>();

        for (var idx = 0; idx < blueprints.Count; idx++)
        {
            var bp = blueprints[idx];
            newIndividualities.Add(new IndividualityDefinition(
                Id: bp.IndividualityId,
                NameKey: $"ind.{bp.IndividualityId}.name",
                FantasySummaryKey: $"ind.{bp.IndividualityId}.summary",
                PowerSourceId: bp.PowerSourceId,
                Grade: bp.Grade,
                RollWeight: bp.Grade >= PowerGrade.SpecialGrade ? 1.15 : 1.0,
                PriorityTier: 1,
                VariantIds: bp.Variants.Select(v => v.VariantId).ToList(),
                IsPhysicalOnly: bp.IsPhysicalOnly));

            var ownActiveIds = bp.Skills.Where(s => !skillsById[s.Id].IsPassiveActivation).Select(s => s.Id).ToList();
            var ownPassiveIds = bp.Skills.Where(s => skillsById[s.Id].IsPassiveActivation).Select(s => s.Id).ToList();
            var srcActives = activePoolBySource.GetValueOrDefault(bp.PowerSourceId) ?? allActivePool;
            var srcPassives = passivePoolBySource.GetValueOrDefault(bp.PowerSourceId) ?? allPassivePool;

            for (var vIdx = 0; vIdx < bp.Variants.Count; vIdx++)
            {
                var vb = bp.Variants[vIdx];
                newGlossary[$"var.{vb.VariantId}.name"] = vb.PtBrName;
                newGlossary[$"var.{vb.VariantId}.playstyle"] = vb.PtBrPlaystyle;
                newGlossary[$"var.{vb.VariantId}.arc"] = vb.PtBrEvolutionArc;

                var variant = BuildVariant75NodesAndBridges(
                    bp, vb, vIdx, idx, ownActiveIds, ownPassiveIds, srcActives, srcPassives, allActivePool, allPassivePool, skillsById, newGlossary);

                if (bp.WorkCode == "hxh") hxhVariants.Add(variant);
                else jjkVariants.Add(variant);
            }
        }

        // Grava arquivos em disco
        File.WriteAllText(
            Path.Combine(privateRefDir, "hxh_jjk_60_character_dossiers.json"),
            JsonSerializer.Serialize(dossiers, prettyOpts),
            new UTF8Encoding(false));

        File.WriteAllText(
            Path.Combine(dataDir, "skills", "hxh_canonical_skills.json"),
            JsonSerializer.Serialize(hxhSkills, prettyOpts),
            new UTF8Encoding(false));

        File.WriteAllText(
            Path.Combine(dataDir, "skills", "jjk_canonical_skills.json"),
            JsonSerializer.Serialize(jjkSkills, prettyOpts),
            new UTF8Encoding(false));

        var variantsDir = Path.Combine(dataDir, "customization", "individualities", "variants");
        File.WriteAllText(
            Path.Combine(variantsDir, "variants_pack_hxh.json"),
            JsonSerializer.Serialize(hxhVariants, prettyOpts),
            new UTF8Encoding(false));

        File.WriteAllText(
            Path.Combine(variantsDir, "variants_pack_jjk.json"),
            JsonSerializer.Serialize(jjkVariants, prettyOpts),
            new UTF8Encoding(false));

        var catalogPath = Path.Combine(dataDir, "customization", "individualities", "catalog.json");
        var existingCatalog = (basePayload.Individualities ?? []).Where(i => !newIndIds.Contains(i.Id)).ToList();
        existingCatalog.AddRange(newIndividualities);
        File.WriteAllText(catalogPath, JsonSerializer.Serialize(existingCatalog, prettyOpts), new UTF8Encoding(false));

        var i18nPath = Path.Combine(dataDir, "i18n", "pt-BR.json");
        File.WriteAllText(i18nPath, JsonSerializer.Serialize(newGlossary, prettyOpts), new UTF8Encoding(false));

        // Auditoria completa final (Etapas 3..7)
        var finalPayload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var audit = ApprovalPipeline.AuditPayload(finalPayload);
        Console.WriteLine($"[HxH+JJK Author] Geradas {newIndividualities.Count} Individualidades | {hxhVariants.Count + jjkVariants.Count} Variantes | {allNewSkills.Count} Novas Skills ({hxhSkills.Count} HxH + {jjkSkills.Count} JJK) | {dossiers.Count} Fichas Privadas.");
        Console.WriteLine($"[ApprovalStudio] SchemaErrors={audit.SchemaErrors.Count} | IpLeaks={audit.IpLeaks.Count} | SkillsAudited={audit.PowerEvaluations.Count} | Simulated={audit.SimulationResults.Count(s => s.Passed)}/{audit.SimulationResults.Count} | Approved={audit.IsApproved}");

        foreach (var err in audit.SchemaErrors.Take(20))
            Console.WriteLine($"  [SCHEMA:{err.Category}] {err.ItemId}: {err.Message}");
        foreach (var leak in audit.IpLeaks.Take(20))
            Console.WriteLine($"  [IP_LEAK] {leak.Location}: '{leak.MatchedTerm}'");
        foreach (var eval in audit.PowerEvaluations.Where(e => !e.IsApproved).Take(20))
            Console.WriteLine($"  [POWER_FAIL] {eval.SkillId} [{eval.Grade}]: PI={eval.EffectivePowerIndex:F2} Constraints={eval.ActiveConstraintCount} | {string.Join("; ", eval.Violations)}");
        foreach (var sim in audit.SimulationResults.Where(s => !s.Passed).Take(20))
            Console.WriteLine($"  [SIM_FAIL] {sim.SkillId}: {sim.FailureReason}");

        // Roda Etapas 4 e 5 (Diversão e Fidelidade) em todos os 60 rascunhos
        var funFails = 0;
        var fidelityFails = 0;
        var variantLookup = hxhVariants.Concat(jjkVariants).ToDictionary(v => v.VariantId, StringComparer.Ordinal);
        var skillLookup = allNewSkills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var indLookup = newIndividualities.ToDictionary(i => i.Id, StringComparer.Ordinal);
        for (var i = 0; i < blueprints.Count; i++)
        {
            var bp = blueprints[i];
            var draft = new IndividualityDraftBundle(
                indLookup[bp.IndividualityId],
                bp.Variants.Select(v => variantLookup[v.VariantId]).ToList(),
                bp.Skills.Select(s => skillLookup[s.Id]).ToList(),
                new Dictionary<string, string>(),
                $"Geracao canonica fiel para {bp.CharacterName}");
            var fun = SevenStageGenerationPipeline.EvaluateStage4Fun(draft);
            var fid = SevenStageGenerationPipeline.EvaluateStage5Fidelity(dossiers[i], draft);
            if (!fun.Passed)
            {
                funFails++;
                Console.WriteLine($"  [FUN_FAIL] {bp.IndividualityId} (score={fun.FunScore}): {string.Join(" | ", fun.Findings)}");
            }
            if (!fid.Passed)
            {
                fidelityFails++;
                Console.WriteLine($"  [FIDELITY_FAIL] {bp.IndividualityId} (score={fid.FidelityScore}): {string.Join(" | ", fid.Findings)}");
            }
        }
        Console.WriteLine($"[7-Stage Check] FunFails={funFails}/60 | FidelityFails={fidelityFails}/60");

        return (audit.IsApproved && funFails == 0 && fidelityFails == 0) ? 0 : 1;
    }

    private static SkillVisualSpec BuildUniqueVisual(
        CharacterSkillBlueprint sb,
        ref int seedCounter,
        HashSet<string> usedVisualSigs)
    {
        byte[] frameCounts = [7, 8, 9, 10, 11, 12];
        float[] scales = [1.0f, 1.08f, 1.15f, 1.22f, 1.30f, 1.38f];
        for (var attempt = 0; attempt < 64; attempt++)
        {
            var seed = seedCounter++;
            var fc = frameCounts[(seed + attempt) % frameCounts.Length];
            var sc = scales[(seed / 3 + attempt) % scales.Length];
            var spec = new SkillVisualSpec(
                Archetype: sb.VfxArchetype,
                PrimaryColorHex: sb.PrimaryHex,
                SecondaryColorHex: sb.SecondaryHex,
                AccentColorHex: sb.AccentHex,
                Seed: seed,
                FrameCount: fc,
                Scale: sc,
                OutlineColorHex: "#14101C",
                FrameDurationMs: (ushort)(70 + ((seed % 3) * 10)));
            var fp = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(spec);
            if (usedVisualSigs.Add(fp))
                return spec;
        }
        throw new InvalidOperationException($"Nao foi possivel gerar assinatura visual unica para {sb.Id}.");
    }

    private static SpatialSkillDefinition CalibrateSkillToGradeAndSim(
        SpatialSkillDefinition skill,
        GradePowerBandDefinition band,
        IReadOnlyDictionary<string, TileMaskDefinition> masks)
    {
        var mask = skill.TileMaskId is not null && masks.TryGetValue(skill.TileMaskId, out var mk) ? mk : null;
        var initialEval = PowerIndexCalculator.Evaluate(skill, band, mask);
        if (initialEval.IsApproved && HeadlessCombatSimulator.SimulateSkill(skill, masks).Passed)
            return skill;

        // Garante restrições mínimas exigidas pelo Grau sem alterar a identidade da skill
        var working = skill;
        var conds = working.Conditions.ToList();
        var vow = working.BindingVow;
        var evalNow = PowerIndexCalculator.Evaluate(working, band, mask);
        if (evalNow.ActiveConstraintCount < band.MinRequiredConstraints)
        {
            if (vow is null && band.MinRequiredConstraints >= 2)
            {
                vow = new BindingVowConstraintSpec(
                    $"vow_{working.Id}",
                    $"skill.{working.Id}.desc",
                    SelfPenaltySeverity: 0.45,
                    ExposesPositionOrAura: true,
                    IncomingDamageMultiplier: 1.12);
                working = working with { BindingVow = vow };
                evalNow = PowerIndexCalculator.Evaluate(working, band, mask);
            }
            if (evalNow.ActiveConstraintCount < band.MinRequiredConstraints && !conds.Any(c => c.Kind == ActivationConditionKind.RequiresResourceAbovePercent))
            {
                conds.Add(new ActivationConditionSpec(ActivationConditionKind.RequiresResourceAbovePercent, 0.25));
                working = working with { Conditions = conds };
                evalNow = PowerIndexCalculator.Evaluate(working, band, mask);
            }
            if (evalNow.ActiveConstraintCount < band.MinRequiredConstraints && working.ImpactDelayMs < 500 && working.CastTimeMs < 750)
            {
                working = working with { ImpactDelayMs = 500 };
            }
        }

        // Ajusta CC se exceder duty cycle do Grau
        var fixedEffects = working.Effects.Select(e =>
        {
            if (e.Op == RealtimeEffectOpKind.MovementControl && working.CooldownMs > 0)
            {
                var maxAllowedMs = (int)Math.Floor(working.CooldownMs * band.MaxCrowdControlDutyCycle * 0.85);
                if (e.DurationMs > maxAllowedMs)
                    return e with { DurationMs = Math.Max(400, maxAllowedMs) };
            }
            return e;
        }).ToList();
        working = working with { Effects = fixedEffects };

        var targetMid = (band.MinPowerIndex + band.MaxPowerIndex) * 0.52;
        double[] potSteps = [0.4, 0.7, 1.0, 1.4, 1.9, 2.5, 3.3, 4.4, 5.8, 7.6, 10.0, 13.5, 18.0, 24.0, 32.0, 44.0, 60.0, 82.0, 110.0, 150.0];
        int[] cdSteps = [working.CooldownMs, 2400, 3800, 5500, 8000, 12000, 18000, 26000, 36000, 48000];

        // Identifica qual operação em Effects é escalável por PotencyMultiplier (evitando MovementControl/ApplyMark/Wall)
        static bool IsScalableOp(RealtimeEffectOpKind op) => op is
            RealtimeEffectOpKind.DirectDamage or RealtimeEffectOpKind.ShieldBarrier or
            RealtimeEffectOpKind.DirectHeal or RealtimeEffectOpKind.ConsumeMark or
            RealtimeEffectOpKind.ExpandSpatialDomain or RealtimeEffectOpKind.PeriodicDamage or
            RealtimeEffectOpKind.ResourceDelta or RealtimeEffectOpKind.ParryWindow;

        var scaleIdx = -1;
        for (var i = 0; i < working.Effects.Count; i++)
        {
            if (IsScalableOp(working.Effects[i].Op)) { scaleIdx = i; break; }
        }
        if (scaleIdx < 0)
        {
            var extraOps = working.Effects.ToList();
            var fallbackOp = working.Targeting == SpatialTargetingMode.Self
                ? new RealtimeEffectOperation(RealtimeEffectOpKind.ShieldBarrier, StatAttribute.Focus, 3.0, DamageElement.Astral, DurationMs: 4500)
                : new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Focus, 3.0, DamageElement.Astral);
            extraOps.Add(fallbackOp);
            scaleIdx = extraOps.Count - 1;
            working = working with { Effects = extraOps };
        }

        SpatialSkillDefinition? best = null;
        var bestDist = double.MaxValue;

        foreach (var cd in cdSteps.Distinct())
        {
            foreach (var pot in potSteps)
            {
                var ops = working.Effects.ToList();
                for (var i = 0; i < ops.Count; i++)
                {
                    if (ops[i].Op == RealtimeEffectOpKind.MovementControl)
                    {
                        var maxMs = (int)Math.Floor(cd * band.MaxCrowdControlDutyCycle * 0.85);
                        ops[i] = ops[i] with { DurationMs = Math.Clamp(ops[i].DurationMs, 400, Math.Max(400, maxMs)) };
                    }
                }
                ops[scaleIdx] = ops[scaleIdx] with { PotencyMultiplier = pot };

                var cand = working with { CooldownMs = cd, Effects = ops };
                var ev = PowerIndexCalculator.Evaluate(cand, band, mask);
                if (ev.IsApproved && HeadlessCombatSimulator.SimulateSkill(cand, masks).Passed)
                {
                    var dist = Math.Abs(ev.EffectivePowerIndex - targetMid);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        best = cand;
                    }
                }
            }
        }

        return best ?? working;
    }

    private static TreeVariantDefinition BuildVariant75NodesAndBridges(
        CharacterIndividualityBlueprint bp,
        CharacterVariantBlueprint vb,
        int vIdx,
        int charIdx,
        IReadOnlyList<string> ownActives,
        IReadOnlyList<string> ownPassives,
        IReadOnlyList<string> srcActives,
        IReadOnlyList<string> srcPassives,
        IReadOnlyList<string> allActives,
        IReadOnlyList<string> allPassives,
        IReadOnlyDictionary<string, SpatialSkillDefinition> skillsById,
        Dictionary<string, string> glossary)
    {
        // Monta exatamente 17 skills ÚNICAS: 15 Active + 2 Supreme (contendo as 4 skills do personagem + >= 4 passivas)
        var pickedSkills = new List<string>(17);
        var used = new HashSet<string>(StringComparer.Ordinal);

        void TryAdd(string id)
        {
            if (pickedSkills.Count < 17 && used.Add(id))
                pickedSkills.Add(id);
        }

        // 1) Sempre inclui todas as skills próprias do personagem (rotacionando ordem por variante para estilos únicos)
        for (var i = 0; i < ownActives.Count; i++)
            TryAdd(ownActives[(i + vIdx) % ownActives.Count]);
        foreach (var pid in ownPassives)
            TryAdd(pid);

        // 2) Garante pelo menos 4 skills passivas de ativação automática (incluindo ao menos 1 OnDamageTaken e 1 OnKill!)
        var passiveOffset = (charIdx * 3 + vIdx * 5) % Math.Max(1, srcPassives.Count);
        var passiveAdded = pickedSkills.Count(id => skillsById[id].IsPassiveActivation);
        void EnsureTriggerPassive(SkillTriggerKind neededTrigger)
        {
            if (pickedSkills.Any(id => skillsById[id].GetPrimaryTriggerKind() == neededTrigger))
                return;
            var cand = srcPassives.FirstOrDefault(id => !used.Contains(id) && skillsById[id].GetPrimaryTriggerKind() == neededTrigger)
                       ?? allPassives.FirstOrDefault(id => !used.Contains(id) && skillsById[id].GetPrimaryTriggerKind() == neededTrigger);
            if (cand is not null && used.Add(cand))
            {
                pickedSkills.Add(cand);
                passiveAdded++;
            }
        }
        EnsureTriggerPassive(SkillTriggerKind.OnDamageTaken);
        EnsureTriggerPassive(SkillTriggerKind.OnKill);
        for (var i = 0; i < srcPassives.Count && passiveAdded < 4; i++)
        {
            var cand = srcPassives[(passiveOffset + i) % srcPassives.Count];
            if (used.Add(cand))
            {
                pickedSkills.Add(cand);
                passiveAdded++;
            }
        }
        for (var i = 0; i < allPassives.Count && passiveAdded < 4; i++)
        {
            var cand = allPassives[(charIdx + vIdx + i) % allPassives.Count];
            if (used.Add(cand))
            {
                pickedSkills.Add(cand);
                passiveAdded++;
            }
        }

        // 3) Completa até 17 com skills ativas da mesma Fonte de Poder (rotacionadas por variante)
        var activeOffset = (charIdx * 7 + vIdx * 11) % Math.Max(1, srcActives.Count);
        for (var i = 0; i < srcActives.Count && pickedSkills.Count < 17; i++)
            TryAdd(srcActives[(activeOffset + i) % srcActives.Count]);
        for (var i = 0; i < allActives.Count && pickedSkills.Count < 17; i++)
            TryAdd(allActives[(charIdx * 5 + vIdx * 9 + i) % allActives.Count]);

        // Coloca as 2 skills mais fortes (maior Grade) como as 2 Supreme (slots 15 e 16)
        var sortedByGrade = pickedSkills
            .Select((id, pos) => (Id: id, Grade: skillsById[id].Grade, IsOwn: ownActives.Contains(id) || ownPassives.Contains(id), Pos: pos))
            .OrderByDescending(x => x.IsOwn && !skillsById[x.Id].IsPassiveActivation)
            .ThenByDescending(x => x.Grade)
            .ToList();
        var supreme1 = sortedByGrade[0].Id;
        var supreme2 = sortedByGrade[1].Id;
        var regular15 = pickedSkills.Where(id => id != supreme1 && id != supreme2).Take(15).ToList();
        var ordered17 = new List<string>(17);
        ordered17.AddRange(regular15);
        ordered17.Add(supreme1);
        ordered17.Add(supreme2);

        // Estrutura limpa de 75 nós (15 Active, 2 Supreme, 12 Modifier, 6 Keystone, 40 Passive):
        // - 17 nós de skill em espinha dorsal de 2 braços (n00 raiz -> braço A: 8 skills, braço B: 8 skills; últimos 2 = Supreme)
        // - 34 nós Tier-1 de melhoria (12 Modifier + 6 Keystone + 16 Passive), 2 por skill
        // - 24 nós Tier-2 de sub-melhoria (24 Passive), ligados a melhorias Tier-1
        // Total: 15 + 2 + 12 + 6 + (16 + 24) = 75 nós, 100% alcançáveis via BFS a partir de n00!
        var nodes = new List<VariantTreeNodeDefinition>(75);
        var vid = vb.VariantId;
        var m0 = vb.SignatureMarkers[0];
        var m1 = vb.SignatureMarkers.Count > 1 ? vb.SignatureMarkers[1] : m0;

        string NodeId(int n) => $"{vid}_n{n:D2}";
        var skillNodeIds = new string[17];
        var tier1NodeIds = new string[34];

        // 0..16: 17 nós de skill (15 Active + 2 Supreme)
        for (var i = 0; i < 17; i++)
        {
            var nid = NodeId(i);
            skillNodeIds[i] = nid;
            var skId = ordered17[i];
            var skName = glossary.GetValueOrDefault($"skill.{skId}.name", skId);
            var isSupreme = i >= 15;
            var stage = i < 5 ? TreeEvolutionStage.Early : (i < 12 ? TreeEvolutionStage.Mid : TreeEvolutionStage.Late);
            byte tier = (byte)(i < 5 ? 1 : (i < 12 ? 2 : 3));
            var reqLvl = i == 0 ? 1 : Math.Clamp(1 + (i * 4), 1, 80);
            string[] parents = i switch
            {
                0 => [],
                1 => [NodeId(0)],
                2 => [NodeId(0)],
                <= 14 => [NodeId(i - 2)],
                15 => [NodeId(13)],
                _ => [NodeId(14)]
            };

            glossary[$"vnode.{nid}.name"] = skName;
            glossary[$"vnode.{nid}.desc"] = glossary.GetValueOrDefault($"skill.{skId}.desc", $"Desbloqueia a tecnica {skName}.");

            nodes.Add(new VariantTreeNodeDefinition(
                NodeId: nid,
                NameKey: $"vnode.{nid}.name",
                DescriptionKey: $"vnode.{nid}.desc",
                Kind: isSupreme ? SkillTreeNodeKind.Supreme : SkillTreeNodeKind.Active,
                Stage: stage,
                Tier: tier,
                ParentNodeIds: parents,
                RequiredLevel: reqLvl,
                PointCost: (byte)(isSupreme ? 2 : 1),
                GrantedSkillId: skId,
                TargetModifierTag: null,
                BonusMaxHp: 0,
                BonusMaxResource: 0,
                BonusAttackPower: 0,
                BonusDefense: 0,
                DamageMultiplierBonus: isSupreme ? 0.03 : 0.015,
                CooldownReductionMs: 0,
                ProducedMarkers: i % 2 == 0 ? [m0] : [m1],
                ConsumedMarkers: []));
        }

        // 17..50: 34 melhorias Tier-1 (2 por skill): 12 Modifier (17..28), 6 Keystone (29..34), 16 Passive (35..50)
        for (var t = 0; t < 34; t++)
        {
            var nIdx = 17 + t;
            var nid = NodeId(nIdx);
            tier1NodeIds[t] = nid;
            var ownerIdx = t / 2;
            var ownerNodeId = skillNodeIds[ownerIdx];
            var ownerSkId = ordered17[ownerIdx];
            var ownerSkName = glossary.GetValueOrDefault($"skill.{ownerSkId}.name", ownerSkId);
            var effSlug = UpgradeEffects[(t + vIdx * 3 + charIdx) % UpgradeEffects.Length];
            var (effTitle, effDesc) = UpgradeEffectText[effSlug];

            var kind = t < 12 ? SkillTreeNodeKind.Modifier : (t < 18 ? SkillTreeNodeKind.Keystone : SkillTreeNodeKind.Passive);
            var stage = ownerIdx < 5 ? TreeEvolutionStage.Early : (ownerIdx < 12 ? TreeEvolutionStage.Mid : TreeEvolutionStage.Late);
            byte tier = (byte)(ownerIdx < 5 ? 1 : (ownerIdx < 12 ? 2 : 3));
            var reqLvl = Math.Clamp(3 + (ownerIdx * 4), 2, 85);

            glossary[$"vnode.{nid}.name"] = $"{effTitle} ({ownerSkName})";
            glossary[$"vnode.{nid}.desc"] = $"Aprimoramento exclusivo de {ownerSkName}: {effDesc}";

            nodes.Add(new VariantTreeNodeDefinition(
                NodeId: nid,
                NameKey: $"vnode.{nid}.name",
                DescriptionKey: $"vnode.{nid}.desc",
                Kind: kind,
                Stage: stage,
                Tier: tier,
                ParentNodeIds: [ownerNodeId],
                RequiredLevel: reqLvl,
                PointCost: (byte)(kind == SkillTreeNodeKind.Keystone ? 2 : 1),
                GrantedSkillId: null,
                TargetModifierTag: $"skill:{ownerSkId}|{effSlug}",
                BonusMaxHp: 0,
                BonusMaxResource: 0,
                BonusAttackPower: 0,
                BonusDefense: 0,
                DamageMultiplierBonus: kind == SkillTreeNodeKind.Keystone ? 0.025 : 0.015,
                CooldownReductionMs: effSlug == "effect_cooldown_haste" ? 180 : 0,
                ProducedMarkers: kind == SkillTreeNodeKind.Keystone ? [m0, m1] : [],
                ConsumedMarkers: kind == SkillTreeNodeKind.Modifier ? [t % 2 == 0 ? m0 : m1] : []));
        }

        // 51..74: 24 sub-melhorias Tier-2 (24 Passive), ligadas às 24 primeiras melhorias Tier-1
        for (var s = 0; s < 24; s++)
        {
            var nIdx = 51 + s;
            var nid = NodeId(nIdx);
            var parentTier1Id = tier1NodeIds[s];
            var ownerIdx = s / 2;
            var ownerSkId = ordered17[ownerIdx];
            var ownerSkName = glossary.GetValueOrDefault($"skill.{ownerSkId}.name", ownerSkId);
            var effSlug = UpgradeEffects[(s + 5 + vIdx * 2 + charIdx) % UpgradeEffects.Length];
            var (effTitle, effDesc) = UpgradeEffectText[effSlug];

            var stage = ownerIdx < 5 ? TreeEvolutionStage.Early : (ownerIdx < 12 ? TreeEvolutionStage.Mid : TreeEvolutionStage.Late);
            byte tier = (byte)(ownerIdx < 5 ? 2 : 3);
            var reqLvl = Math.Clamp(6 + (ownerIdx * 4), 4, 90);

            glossary[$"vnode.{nid}.name"] = $"Maestria: {effTitle} ({ownerSkName})";
            glossary[$"vnode.{nid}.desc"] = $"Sub-melhoria de {ownerSkName}: intensifica {effDesc.ToLowerInvariant()}";

            nodes.Add(new VariantTreeNodeDefinition(
                NodeId: nid,
                NameKey: $"vnode.{nid}.name",
                DescriptionKey: $"vnode.{nid}.desc",
                Kind: SkillTreeNodeKind.Passive,
                Stage: stage,
                Tier: tier,
                ParentNodeIds: [parentTier1Id],
                RequiredLevel: reqLvl,
                PointCost: 1,
                GrantedSkillId: null,
                TargetModifierTag: $"skill:{ownerSkId}|subupgrade:{parentTier1Id}|{effSlug}",
                BonusMaxHp: 0,
                BonusMaxResource: 0,
                BonusAttackPower: 0,
                BonusDefense: 0,
                DamageMultiplierBonus: 0.015,
                CooldownReductionMs: 0,
                ProducedMarkers: [],
                ConsumedMarkers: []));
        }

        // 6 Pontes Semânticas Acíclicas (Camada 0 -> Camada 1 eco_* -> Camada 2 climax_*)
        var bridges = new List<BridgeNodeDefinition>(6);
        for (var b = 0; b < 6; b++)
        {
            var bid = $"{vid}_br{b + 1:D2}";
            var anchor = skillNodeIds[Math.Min(16, 2 + (b * 2))];
            var leftM = b % 2 == 0 ? m0 : m1;
            var rightM = GlobalBridgeRightMarkers[(charIdx + vIdx * 3 + b * 2) % GlobalBridgeRightMarkers.Length];
            if (rightM == leftM)
                rightM = GlobalBridgeRightMarkers[(charIdx + vIdx * 3 + b * 2 + 1) % GlobalBridgeRightMarkers.Length];

            string emitted = b < 4 ? $"eco_{leftM}_{rightM}" : $"climax_{leftM}_{rightM}";
            var reqLeft = b < 4 ? leftM : $"eco_{leftM}_{rightM}";
            if (b >= 4)
            {
                // Camada 1 -> Camada 2 (estritamente acíclica!)
                reqLeft = $"eco_{m0}_{GlobalBridgeRightMarkers[(charIdx + vIdx * 3) % GlobalBridgeRightMarkers.Length]}";
                if (reqLeft == emitted) emitted = $"climax_{vid}_{b}";
            }

            glossary[$"bridge.{bid}.name"] = b < 4 ? $"Ressonancia {leftM} + {rightM}" : $"Climax {leftM} + {rightM}";
            glossary[$"bridge.{bid}.desc"] = $"Ponte semantica que dispara sinergia quando {reqLeft} e {rightM} coexistem no combate.";

            bridges.Add(new BridgeNodeDefinition(
                BridgeId: bid,
                NameKey: $"bridge.{bid}.name",
                DescriptionKey: $"bridge.{bid}.desc",
                AnchorNodeId: anchor,
                PointCost: 1,
                RequiredLevel: 12 + (b * 8),
                RequiredLeftMarkers: [reqLeft],
                RequiredRightMarkers: [rightM],
                EmittedMarkers: [emitted],
                ComboBonusMultiplier: b < 4 ? 1.18 : 1.28,
                InternalCooldownMs: 1200 + (b * 200),
                MaxChainDepth: b < 4 ? 2 : 3,
                TriggeredSkillId: null,
                AllowSameIndividuality: true));
        }

        return new TreeVariantDefinition(
            VariantId: vid,
            IndividualityId: bp.IndividualityId,
            NameKey: $"var.{vid}.name",
            PlaystyleSummaryKey: $"var.{vid}.playstyle",
            EvolutionArcKey: $"var.{vid}.arc",
            PlaystyleArchetype: vb.PlaystyleArchetype,
            IsApproved: true,
            SignatureMarkers: vb.SignatureMarkers,
            Nodes: nodes,
            Bridges: bridges);
    }

    // Helpers concisos para criar skills fiéis com peças componíveis P01..P12 / S01..S04
    private static CharacterSkillBlueprint ActiveSkill(
        string id, string name, string desc, PowerGrade grade, SpatialTargetingMode targeting,
        string exhaust, string? mask, int range, bool los, int cdMs, int castMs, int cost, double hpCost, int delayMs,
        IReadOnlyList<ActivationConditionSpec> conds, BindingVowConstraintSpec? vow, string? vowDesc,
        IReadOnlyList<RealtimeEffectOperation> effects, ProceduralVfxArchetype vfx, string c1, string c2, string c3,
        IReadOnlyList<ComposableSkillPiece>? pieces = null, IReadOnlyList<string>? reqMechs = null)
        => new(id, name, desc, grade, targeting, exhaust, mask, range, los, cdMs, castMs, cost, hpCost, delayMs,
            conds, vow, vowDesc, effects, vfx, c1, c2, c3, pieces, reqMechs);

    private static CharacterSkillBlueprint PassiveSkill(
        string id, string name, string desc, SkillTriggerKind trigger,
        RealtimeEffectOperation effect, ProceduralVfxArchetype vfx, string c1, string c2, string c3,
        IReadOnlyList<ComposableSkillPiece>? extraPieces = null, double vitalsRatio = 0.0,
        IReadOnlyList<WatchedTargetActionKind>? watchedActions = null)
    {
        var pieces = new List<ComposableSkillPiece>
        {
            new(ComposablePieceKind.P01_TriggerAndGate,
                TriggerGate: new TriggerGateSpec(
                    Trigger: trigger,
                    MaxRecursionDepth: 1,
                    WatchedTargetActions: watchedActions,
                    VitalsThresholdRatio: vitalsRatio))
        };
        if (extraPieces is not null) pieces.AddRange(extraPieces);
        return new(
            id, name, desc, PowerGrade.Grade3, SpatialTargetingMode.Self, "support", null,
            1, false, 4000, 0, 0, 0, 0, [], null, null, [effect], vfx, c1, c2, c3, pieces);
    }

    private static BindingVowConstraintSpec Vow(string id, double sev, bool forbidHeal = false, bool expose = true, double dmgMult = 1.15)
        => new($"vow_{id}", $"vow.{id}.desc", sev, forbidHeal, expose, dmgMult);

    private static CharacterVariantBlueprint[] ThreeVariants(
        string prefix,
        (string Suffix, string Name, string Play, string Arc, string Arch, string[] Markers) v1,
        (string Suffix, string Name, string Play, string Arc, string Arch, string[] Markers) v2,
        (string Suffix, string Name, string Play, string Arc, string Arch, string[] Markers) v3) =>
    [
        new($"{prefix}_{v1.Suffix}", v1.Name, v1.Play, v1.Arc, v1.Arch, v1.Markers),
        new($"{prefix}_{v2.Suffix}", v2.Name, v2.Play, v2.Arc, v2.Arch, v2.Markers),
        new($"{prefix}_{v3.Suffix}", v3.Name, v3.Play, v3.Arc, v3.Arch, v3.Markers)
    ];
}
