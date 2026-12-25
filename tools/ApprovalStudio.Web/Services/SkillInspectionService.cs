using System.Text.Json;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Storage;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace ApprovalStudio.Web.Services;

public sealed record SkillOriginInfo(
    string Kind, // "Personagem" | "Item"
    string? ItemId,
    string? ItemName,
    PowerGrade? ItemRarity,
    string? PowerSourceId,
    string? PowerSourceName,
    IReadOnlyList<string> LinkedIndividualities,
    ItemRarity? ItemRarityTier = null,
    string? ItemRarityLabel = null,
    bool ItemBossExclusive = false);

public sealed record SimilarSkillComparison(
    string SkillId,
    string Name,
    PowerGrade Grade,
    string PowerSourceId,
    SpatialTargetingMode Targeting,
    double PowerIndex,
    double DeltaPercent,
    ReviewStatus Status);

public sealed record AutoReviewAlert(string Severity, string Category, string Message);

public sealed record AutoReviewVerdict(
    bool PassedAllGates,
    int FunScore,
    string FunSummary,
    int FidelityScore,
    string FidelitySummary,
    IReadOnlyList<AutoReviewAlert> Alerts,
    PowerIndexEvaluation? PowerEvaluation,
    SkillSimulationResult Simulation);

public sealed record RelatedBridgeInfo(string NodeId, string Name, byte Ring, string? GrantedSkillId);
public sealed record RelatedResonanceInfo(string Id, string Name, PhenomenonKind First, PhenomenonKind Second, double BonusDamageMultiplier);
public sealed record RelatedMarkSynergyInfo(string SkillId, string Name, string SharedTag, string Relation);

public sealed record RelatedCombosAndBridges(
    IReadOnlyList<RelatedBridgeInfo> BridgeNodes,
    IReadOnlyList<RelatedResonanceInfo> Resonances,
    IReadOnlyList<RelatedMarkSynergyInfo> MarkSynergies,
    IReadOnlyList<string> ComboFusionSkillIds);

public sealed record SkillInspectionDto(
    long VersionId,
    string SkillId,
    int VersionNumber,
    ReviewStatus Status,
    ApprovalCategory ApprovalCategory,
    bool RequiresIndividualApproval,
    bool IsPublished,
    string Name,
    string Description,
    SpatialSkillDefinition Skill,
    Dictionary<string, string> GlossaryEntries,
    TileMaskDefinition? TileMask,
    TreePositionBand TreePosition,
    string TreePositionLabel,
    byte? ConstellationRing,
    string? ConstellationNodeId,
    double BandMinPowerIndex,
    double BandMaxPowerIndex,
    SkillOriginInfo Origin,
    PrivateSkillReference? PrivateReference,
    AutoReviewVerdict AutoReview,
    IReadOnlyList<SimilarSkillComparison> SimilarSkills,
    RelatedCombosAndBridges CombosAndBridges,
    string? SuggestionText,
    long? ParentVersionId,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes,
    int TotalVersions);

public sealed record SkillListItemDto(
    long VersionId,
    string SkillId,
    int VersionNumber,
    string Name,
    string PowerSourceId,
    string PowerSourceName,
    PowerGrade Grade,
    double PowerIndex,
    bool IsWithinBand,
    ReviewStatus Status,
    ApprovalCategory ApprovalCategory,
    bool RequiresIndividualApproval,
    bool IsPublished,
    string OriginKind,
    PowerGrade? ItemRarity,
    TreePositionBand TreePosition,
    string? WorkCode,
    string? AnimeTitle,
    string? CharacterName,
    IReadOnlyList<string> Individualities,
    int AlertCount,
    ItemRarity? ItemRarityTier = null,
    string? ItemRarityLabel = null,
    bool ItemBossExclusive = false);

public sealed record SkillFilterQuery(
    string? Anime = null,
    string? Character = null,
    string? Individuality = null,
    string? Tree = null,
    PowerGrade? Rarity = null,
    ReviewStatus? Status = null,
    string? Origin = null,
    string? Search = null,
    ItemRarity? ItemRarityTier = null);

public sealed class SkillInspectionService
{
    private readonly StudioStateStore _store;
    private readonly PackedBundlePayload _basePayload;

    public SkillInspectionService(StudioStateStore store, PackedBundlePayload basePayload)
    {
        _store = store;
        _basePayload = basePayload;
    }

    public static bool RequiresOneByOneApproval(ApprovalCategory category) =>
        category is ApprovalCategory.ActiveSkill
            or ApprovalCategory.Keystone
            or ApprovalCategory.Ultimate
            or ApprovalCategory.Bridge
            or ApprovalCategory.ItemSkill;

    public IReadOnlyList<SkillListItemDto> ListSkills(SkillFilterQuery filter)
    {
        var latest = _store.GetLatestSkillVersions();
        var refs = _store.GetAllPrivateReferences();
        var mergedGlossary = BuildMergedGlossary(latest);
        var glossary = new GlossaryCatalog(_basePayload.Locale, mergedGlossary);
        var itemsBySkill = BuildItemsBySkill();
        var nodesBySkill = BuildNodesBySkill();
        var sourcesById = _basePayload.PowerSources.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var visualCounts = latest.GroupBy(v => v.VisualSignature, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var results = new List<SkillListItemDto>(latest.Count);
        foreach (var v in latest)
        {
            var skill = DeserializeSkill(v.SkillJson);
            var name = glossary.Resolve(skill.NameKey);
            var desc = glossary.Resolve(skill.DescriptionKey);
            var sourceName = sourcesById.TryGetValue(skill.PowerSourceId, out var ps) ? glossary.Resolve(ps.NameKey) : skill.PowerSourceId;
            var hasItem = itemsBySkill.TryGetValue(skill.Id, out var item);
            var isItemOrigin = hasItem || skill.Scope == SkillScope.Item;
            var originKind = isItemOrigin ? "Item" : "Personagem";
            var itemGrade = hasItem ? item!.Grade : (PowerGrade?)null;
            var itemRarityTier = hasItem ? item!.Rarity : skill.TargetItemRarity;
            var itemRarityLabel = itemRarityTier.HasValue ? FormatItemRarity(itemRarityTier.Value) : null;
            var itemBossExclusive = hasItem && item!.BossExclusive;
            var treePos = ResolveTreePosition(skill.Id, nodesBySkill, out _, out _);
            refs.TryGetValue(skill.Id, out var privRef);
            var individualities = ResolveLinkedIndividualities(skill);

            if (!string.IsNullOrWhiteSpace(filter.Anime) &&
                !string.Equals(privRef?.WorkCode, filter.Anime, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(filter.Character) &&
                (privRef is null || !privRef.CharacterName.Contains(filter.Character, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (!string.IsNullOrWhiteSpace(filter.Individuality) &&
                !individualities.Any(ind => ind.Equals(filter.Individuality, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (!string.IsNullOrWhiteSpace(filter.Tree) &&
                !skill.PowerSourceId.Equals(filter.Tree, StringComparison.OrdinalIgnoreCase))
                continue;

            if (filter.Rarity.HasValue && skill.Grade != filter.Rarity.Value && itemGrade != filter.Rarity.Value)
                continue;

            if (filter.ItemRarityTier.HasValue && itemRarityTier != filter.ItemRarityTier.Value)
                continue;

            if (filter.Status.HasValue && v.Status != filter.Status.Value)
                continue;

            if (!string.IsNullOrWhiteSpace(filter.Origin) &&
                !originKind.Equals(filter.Origin, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var q = filter.Search.Trim();
                var matches = skill.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || desc.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || (privRef?.CharacterName.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (privRef?.AnimeTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (privRef?.TechniqueName.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
                if (!matches)
                    continue;
            }

            var alertCount = (v.IsWithinBand ? 0 : 1) + (visualCounts.GetValueOrDefault(v.VisualSignature, 0) > 1 ? 1 : 0);
            results.Add(new SkillListItemDto(
                v.VersionId,
                v.SkillId,
                v.VersionNumber,
                name,
                skill.PowerSourceId,
                sourceName,
                skill.Grade,
                Math.Round(v.PowerIndex, 2),
                v.IsWithinBand,
                v.Status,
                v.ApprovalCategory,
                RequiresOneByOneApproval(v.ApprovalCategory),
                v.IsPublished,
                originKind,
                itemGrade,
                treePos,
                privRef?.WorkCode,
                privRef?.AnimeTitle,
                privRef?.CharacterName,
                individualities,
                alertCount,
                itemRarityTier,
                itemRarityLabel,
                itemBossExclusive));
        }

        return results;
    }

    public SkillInspectionDto? InspectSkill(string skillId, long? specificVersionId = null)
    {
        var history = _store.GetSkillVersionHistory(skillId);
        if (history.Count == 0)
            return null;

        var targetVersion = specificVersionId.HasValue
            ? history.FirstOrDefault(h => h.VersionId == specificVersionId.Value) ?? history[0]
            : history[0];

        var latestAll = _store.GetLatestSkillVersions();
        var refs = _store.GetAllPrivateReferences();
        var mergedGlossary = BuildMergedGlossary(latestAll, targetVersion);
        var glossary = new GlossaryCatalog(_basePayload.Locale, mergedGlossary);
        var skill = DeserializeSkill(targetVersion.SkillJson);
        var skillGlossary = DeserializeGlossary(targetVersion.GlossaryJson);
        var bandsByGrade = _basePayload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = _basePayload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var sourcesById = _basePayload.PowerSources.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var itemsBySkill = BuildItemsBySkill();
        var nodesBySkill = BuildNodesBySkill();

        var mask = skill.TileMaskId is not null && masksById.TryGetValue(skill.TileMaskId, out var m) ? m : null;
        var band = bandsByGrade.GetValueOrDefault(skill.Grade);
        var treePos = ResolveTreePosition(skill.Id, nodesBySkill, out var ring, out var nodeId);

        var hasItem = itemsBySkill.TryGetValue(skill.Id, out var item);
        var isItemOrigin = hasItem || skill.Scope == SkillScope.Item;
        var itemRarityTier = hasItem ? item!.Rarity : skill.TargetItemRarity;
        var sourceName = sourcesById.TryGetValue(skill.PowerSourceId, out var ps) ? glossary.Resolve(ps.NameKey) : skill.PowerSourceId;
        var origin = new SkillOriginInfo(
            Kind: isItemOrigin ? "Item" : "Personagem",
            ItemId: hasItem ? item!.Id : null,
            ItemName: hasItem ? glossary.Resolve(item!.NameKey) : null,
            ItemRarity: hasItem ? item!.Grade : null,
            PowerSourceId: skill.PowerSourceId,
            PowerSourceName: sourceName,
            LinkedIndividualities: ResolveLinkedIndividualities(skill),
            ItemRarityTier: itemRarityTier,
            ItemRarityLabel: itemRarityTier.HasValue ? FormatItemRarity(itemRarityTier.Value) : null,
            ItemBossExclusive: hasItem && item!.BossExclusive);

        refs.TryGetValue(skill.Id, out var privRef);

        var verdict = EvaluateAutoReview(skill, skillGlossary, privRef, latestAll, mergedGlossary);
        var similar = FindSimilarSkills(skill, targetVersion.PowerIndex, latestAll, glossary);
        var combos = FindCombosAndBridges(skill, latestAll, glossary);

        return new SkillInspectionDto(
            VersionId: targetVersion.VersionId,
            SkillId: targetVersion.SkillId,
            VersionNumber: targetVersion.VersionNumber,
            Status: targetVersion.Status,
            ApprovalCategory: targetVersion.ApprovalCategory,
            RequiresIndividualApproval: RequiresOneByOneApproval(targetVersion.ApprovalCategory),
            IsPublished: targetVersion.IsPublished,
            Name: glossary.Resolve(skill.NameKey),
            Description: glossary.Resolve(skill.DescriptionKey),
            Skill: skill,
            GlossaryEntries: skillGlossary,
            TileMask: mask,
            TreePosition: treePos,
            TreePositionLabel: FormatTreePosition(treePos),
            ConstellationRing: ring,
            ConstellationNodeId: nodeId,
            BandMinPowerIndex: band?.MinPowerIndex ?? 0,
            BandMaxPowerIndex: band?.MaxPowerIndex ?? 0,
            Origin: origin,
            PrivateReference: privRef,
            AutoReview: verdict,
            SimilarSkills: similar,
            CombosAndBridges: combos,
            SuggestionText: targetVersion.SuggestionText,
            ParentVersionId: targetVersion.ParentVersionId,
            CreatedBy: targetVersion.CreatedBy,
            CreatedAtUtc: targetVersion.CreatedAtUtc,
            ReviewedBy: targetVersion.ReviewedBy,
            ReviewedAtUtc: targetVersion.ReviewedAtUtc,
            ReviewNotes: targetVersion.ReviewNotes,
            TotalVersions: history.Count);
    }

    public AutoReviewVerdict EvaluateDraft(
        SpatialSkillDefinition skill,
        Dictionary<string, string> draftGlossary,
        PrivateSkillReference? privRef = null)
    {
        var latestAll = _store.GetLatestSkillVersions();
        var merged = BuildMergedGlossary(latestAll);
        foreach (var (k, v) in draftGlossary)
            merged[k] = v;

        return EvaluateAutoReview(skill, draftGlossary, privRef, latestAll, merged);
    }

    public object GetCatalogMetadata()
    {
        var refs = _store.GetAllPrivateReferences().Values.ToList();
        var glossary = new GlossaryCatalog(_basePayload.Locale, _basePayload.Glossary);

        return new
        {
            animes = refs
                .GroupBy(r => r.WorkCode, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { workCode = g.Key, title = g.First().AnimeTitle, count = g.Count() })
                .OrderBy(a => a.title, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            characters = refs
                .Select(r => r.CharacterName)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            trees = _basePayload.PowerSources.Select(ps => new
            {
                id = ps.Id,
                name = glossary.Resolve(ps.NameKey),
                primaryStat = ps.PrimaryStat.ToString(),
                secondaryStat = ps.SecondaryStat.ToString(),
                preferredElements = ps.PreferredElements.Select(e => e.ToString()).ToList()
            }).ToList(),
            individualities = (_basePayload.InnateFragments ?? []).Select(f => new
            {
                id = f.Id,
                name = glossary.Resolve(f.NameKey),
                slot = f.Slot.ToString(),
                phenomenon = f.Phenomenon.ToString(),
                grade = f.Grade.ToString()
            }).ToList(),
            phenomena = Enum.GetNames<PhenomenonKind>(),
            rarities = _basePayload.GradeBands.Select(b => new
            {
                grade = b.Grade.ToString(),
                name = glossary.Resolve(b.NameKey),
                minPowerIndex = b.MinPowerIndex,
                maxPowerIndex = b.MaxPowerIndex,
                minRequiredConstraints = b.MinRequiredConstraints,
                maxCrowdControlDutyCycle = b.MaxCrowdControlDutyCycle
            }).ToList(),
            statuses = Enum.GetNames<ReviewStatus>(),
            exhaustGroups = _basePayload.ExhaustGroups.Select(e => new { id = e.Id, name = glossary.Resolve(e.NameKey), defaultCooldownMs = e.DefaultCooldownMs }).ToList(),
            tileMasks = _basePayload.TileMasks.Select(m => new { id = m.Id, rows = m.Rows }).ToList(),
            targetingModes = Enum.GetNames<SpatialTargetingMode>(),
            effectOps = Enum.GetNames<RealtimeEffectOpKind>(),
            statAttributes = Enum.GetNames<StatAttribute>(),
            damageElements = Enum.GetNames<DamageElement>(),
            conditionKinds = Enum.GetNames<ActivationConditionKind>(),
            composablePieceKinds = Enum.GetNames<ComposablePieceKind>(),
            vfxArchetypes = Enum.GetNames<ProceduralVfxArchetype>()
        };
    }

    private AutoReviewVerdict EvaluateAutoReview(
        SpatialSkillDefinition skill,
        Dictionary<string, string> skillGlossary,
        PrivateSkillReference? privRef,
        IReadOnlyList<SkillVersionRecord> allLatest,
        Dictionary<string, string> mergedGlossary)
    {
        var alerts = new List<AutoReviewAlert>();

        var candidateSkills = allLatest
            .Where(v => !v.SkillId.Equals(skill.Id, StringComparison.Ordinal))
            .Select(v => DeserializeSkill(v.SkillJson))
            .Append(skill)
            .ToList();

        var candidatePayload = _basePayload with
        {
            Glossary = mergedGlossary,
            Skills = candidateSkills
        };

        var glossary = new GlossaryCatalog(candidatePayload.Locale, candidatePayload.Glossary);
        var schemaErrors = ContentSchemaValidator.ValidateAll(
            glossary,
            candidatePayload.GradeBands,
            candidatePayload.ExhaustGroups,
            candidatePayload.TileMasks,
            candidatePayload.PowerSources,
            candidatePayload.Skills,
            candidatePayload.Monsters,
            candidatePayload.InnateFragments,
            candidatePayload.ConstellationNodes,
            candidatePayload.PhenomenonResonances,
            candidatePayload.Items,
            candidatePayload.HuntZones,
            candidatePayload.TerrainMovementRules,
            candidatePayload.CombatRules,
            candidatePayload.PvpRules,
            candidatePayload.ResolutionPriorities,
            candidatePayload.SafetyLimits,
            candidatePayload.ContextPolicies,
            candidatePayload.TerrainReactions)
            .Where(e => e.ItemId.Equals(skill.Id, StringComparison.Ordinal) || e.Category.Equals("duplicate_visual", StringComparison.Ordinal))
            .ToList();

        foreach (var se in schemaErrors)
            alerts.Add(new AutoReviewAlert("Error", se.Category, se.Message));

        var singleSkillPayload = _basePayload with
        {
            Glossary = skillGlossary.Count > 0 ? skillGlossary : mergedGlossary,
            Skills = [skill]
        };
        var ipLeaks = IpLeakScanner.ScanPayload(singleSkillPayload)
            .Where(l => l.Location.Contains(skill.Id, StringComparison.OrdinalIgnoreCase)
                || l.Location.Contains(skill.NameKey, StringComparison.OrdinalIgnoreCase)
                || l.Location.Contains(skill.DescriptionKey, StringComparison.OrdinalIgnoreCase)
                || (skill.BindingVow is not null && l.Location.Contains(skill.BindingVow.DescriptionKey, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        foreach (var leak in ipLeaks)
            alerts.Add(new AutoReviewAlert("Error", "Anti-IP", $"Termo proibido detectado em {leak.Location}: '{leak.MatchedTerm}'"));

        var bandsByGrade = _basePayload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = _basePayload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var band = bandsByGrade.GetValueOrDefault(skill.Grade);
        var mask = skill.TileMaskId is not null && masksById.TryGetValue(skill.TileMaskId, out var m) ? m : null;
        var powerEval = band is not null ? PowerIndexCalculator.Evaluate(skill, band, mask) : null;

        if (powerEval is not null && !powerEval.IsApproved)
        {
            foreach (var v in powerEval.Violations)
                alerts.Add(new AutoReviewAlert("Error", "PowerIndex", v));
        }

        var sim = HeadlessCombatSimulator.SimulateSkill(skill, masksById);
        if (!sim.Passed)
            alerts.Add(new AutoReviewAlert("Error", "Simulator", sim.FailureReason ?? "Falha na simulação 20 Hz."));

        // Métricas determinísticas de Diversão
        var funScore = 62;
        var funReasons = new List<string>();
        if (skill.TileMaskId is not null || skill.Targeting is SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CrosshairTileMask or SpatialTargetingMode.SpatialDomain)
        {
            funScore += 10;
            funReasons.Add("leitura espacial em grid sqm");
        }
        if (skill.ImpactDelayMs > 0 || skill.CastTimeMs > 0)
        {
            funScore += 8;
            funReasons.Add("janela de esquiva/contra-jogo");
        }
        if (skill.Conditions.Count > 0 || skill.BindingVow is not null || skill.HpPercentCost > 0)
        {
            funScore += 10;
            funReasons.Add("risco-recompensa tático");
        }
        if ((skill.ComposablePieces?.Count ?? 0) > 0 || skill.Effects.Count >= 2)
        {
            funScore += 10;
            funReasons.Add("interação mecânica composta");
        }
        if (sim.TargetControlLockRatio > 0.65)
        {
            funScore -= 18;
            alerts.Add(new AutoReviewAlert("Warning", "Diversão", $"Alta taxa de controle ({sim.TargetControlLockRatio:P0}): verificar contra-jogo em PvP."));
        }
        funScore = Math.Clamp(funScore, 10, 100);
        var funSummary = funReasons.Count > 0
            ? $"Pontos fortes: {string.Join(", ", funReasons)}."
            : "Habilidade direta; considere adicionar condição, marca ou leitura espacial para maior profundidade.";

        // Métricas determinísticas de Fidelidade
        var fidelityScore = privRef is not null ? 78 : 70;
        var fidelityNotes = new List<string>();
        if (privRef is not null)
        {
            fidelityNotes.Add($"Inspirada em {privRef.AnimeTitle} ({privRef.CharacterName} — {privRef.TechniqueName})");
            if (skill.BindingVow is not null || skill.Conditions.Count > 0)
            {
                fidelityScore += 10;
                fidelityNotes.Add("preserva condições/votos do sistema original");
            }
            if ((skill.ComposablePieces?.Count ?? 0) > 0)
            {
                fidelityScore += 8;
                fidelityNotes.Add("traduzida via peças componíveis sem código específico");
            }
            if (powerEval?.IsApproved == true)
                fidelityScore += 4;
        }
        else
        {
            fidelityNotes.Add("Sem referência privada vinculada ainda (vincule obra/personagem no dossiê privado para auditoria completa de fidelidade).");
            alerts.Add(new AutoReviewAlert("Info", "Referência", "Skill sem vínculo explícito a uma referência privada de anime/personagem."));
        }
        fidelityScore = Math.Clamp(fidelityScore, 10, 100);

        var passedAll = alerts.All(a => !a.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));
        return new AutoReviewVerdict(
            PassedAllGates: passedAll,
            FunScore: funScore,
            FunSummary: funSummary,
            FidelityScore: fidelityScore,
            FidelitySummary: string.Join("; ", fidelityNotes),
            Alerts: alerts,
            PowerEvaluation: powerEval,
            Simulation: sim);
    }

    private IReadOnlyList<SimilarSkillComparison> FindSimilarSkills(
        SpatialSkillDefinition target,
        double targetPi,
        IReadOnlyList<SkillVersionRecord> allLatest,
        GlossaryCatalog glossary)
    {
        var candidates = new List<(SimilarSkillComparison Item, double Score)>();
        foreach (var v in allLatest)
        {
            if (v.SkillId.Equals(target.Id, StringComparison.Ordinal))
                continue;

            var other = DeserializeSkill(v.SkillJson);
            var affinity = 0.0;
            if (other.Grade == target.Grade) affinity += 3.0;
            if (other.PowerSourceId.Equals(target.PowerSourceId, StringComparison.Ordinal)) affinity += 2.0;
            if (other.Targeting == target.Targeting) affinity += 1.5;
            if (affinity <= 0)
                continue;

            var piDist = Math.Abs(v.PowerIndex - targetPi) / Math.Max(1.0, targetPi);
            var deltaPct = targetPi > 0.001 ? ((v.PowerIndex - targetPi) / targetPi) * 100.0 : 0.0;
            candidates.Add((new SimilarSkillComparison(
                v.SkillId,
                glossary.Resolve(other.NameKey),
                other.Grade,
                other.PowerSourceId,
                other.Targeting,
                Math.Round(v.PowerIndex, 2),
                Math.Round(deltaPct, 1),
                v.Status), affinity - piDist));
        }

        return candidates
            .OrderByDescending(c => c.Score)
            .Take(6)
            .Select(c => c.Item)
            .ToList();
    }

    private RelatedCombosAndBridges FindCombosAndBridges(
        SpatialSkillDefinition target,
        IReadOnlyList<SkillVersionRecord> allLatest,
        GlossaryCatalog glossary)
    {
        var bridges = (_basePayload.ConstellationNodes ?? [])
            .Where(n => n.IsBridgeNode && (
                string.Equals(n.PowerSourceId, target.PowerSourceId, StringComparison.Ordinal) ||
                string.Equals(n.GrantedSkillId, target.Id, StringComparison.Ordinal)))
            .Select(n => new RelatedBridgeInfo(n.NodeId, glossary.Resolve(n.NameKey), n.Ring, n.GrantedSkillId))
            .ToList();

        var skillPhenomena = InferSkillPhenomena(target);
        var resonances = (_basePayload.PhenomenonResonances ?? [])
            .Where(r => skillPhenomena.Contains(r.FirstPhenomenon) || skillPhenomena.Contains(r.SecondPhenomenon))
            .Select(r => new RelatedResonanceInfo(r.Id, glossary.Resolve(r.NameKey), r.FirstPhenomenon, r.SecondPhenomenon, r.BonusDamageMultiplier))
            .Take(6)
            .ToList();

        var myTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in target.Effects)
        {
            if (!string.IsNullOrWhiteSpace(op.StatusOrMarkTag))
                myTags.Add(op.StatusOrMarkTag);
        }
        foreach (var cond in target.Conditions)
        {
            if (!string.IsNullOrWhiteSpace(cond.RequiredTag))
                myTags.Add(cond.RequiredTag);
        }

        var markSynergies = new List<RelatedMarkSynergyInfo>();
        var comboPeers = new List<string>();
        var targetHasP09 = target.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion) ?? false;

        foreach (var v in allLatest)
        {
            if (v.SkillId.Equals(target.Id, StringComparison.Ordinal))
                continue;

            var other = DeserializeSkill(v.SkillJson);
            if (myTags.Count > 0)
            {
                foreach (var op in other.Effects)
                {
                    if (!string.IsNullOrWhiteSpace(op.StatusOrMarkTag) && myTags.Contains(op.StatusOrMarkTag))
                    {
                        var rel = op.Op == RealtimeEffectOpKind.ApplyMark ? "Aplica marca" :
                            op.Op == RealtimeEffectOpKind.ConsumeMark ? "Consome marca" : "Compartilha tag";
                        markSynergies.Add(new RelatedMarkSynergyInfo(other.Id, glossary.Resolve(other.NameKey), op.StatusOrMarkTag, rel));
                        break;
                    }
                }
            }

            if (targetHasP09 && (other.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion) ?? false))
                comboPeers.Add(other.Id);
        }

        return new RelatedCombosAndBridges(
            bridges,
            resonances,
            markSynergies.Take(8).ToList(),
            comboPeers.Take(6).ToList());
    }

    private IReadOnlyList<string> ResolveLinkedIndividualities(SpatialSkillDefinition skill)
    {
        var phenomena = InferSkillPhenomena(skill);
        return (_basePayload.InnateFragments ?? [])
            .Where(f => phenomena.Contains(f.Phenomenon))
            .Select(f => f.Phenomenon.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static HashSet<PhenomenonKind> InferSkillPhenomena(SpatialSkillDefinition skill)
    {
        var set = new HashSet<PhenomenonKind>();
        foreach (var op in skill.Effects)
        {
            switch (op.Element)
            {
                case DamageElement.Thermal: set.Add(PhenomenonKind.Flame); break;
                case DamageElement.Cryo: set.Add(PhenomenonKind.Crystal); break;
                case DamageElement.Voltaic: set.Add(PhenomenonKind.Volt); break;
                case DamageElement.Astral: set.Add(PhenomenonKind.Gravity); set.Add(PhenomenonKind.Void); break;
                case DamageElement.Radiant: set.Add(PhenomenonKind.Mirror); break;
                case DamageElement.Umbral: set.Add(PhenomenonKind.Shadow); break;
                case DamageElement.Corrosive: set.Add(PhenomenonKind.Venom); set.Add(PhenomenonKind.Blood); break;
                case DamageElement.Physical: set.Add(PhenomenonKind.Sever); break;
            }
        }
        if (skill.ComposablePieces?.Any(p => p.Kind == ComposablePieceKind.S01_TemporalClockAndRewind) == true)
            set.Add(PhenomenonKind.Chrono);
        return set;
    }

    private Dictionary<string, string> BuildMergedGlossary(
        IReadOnlyList<SkillVersionRecord> allLatest,
        SkillVersionRecord? priorityVersion = null)
    {
        var merged = new Dictionary<string, string>(_basePayload.Glossary, StringComparer.Ordinal);
        foreach (var v in allLatest)
        {
            foreach (var (k, val) in DeserializeGlossary(v.GlossaryJson))
                merged[k] = val;
        }
        if (priorityVersion is not null)
        {
            foreach (var (k, val) in DeserializeGlossary(priorityVersion.GlossaryJson))
                merged[k] = val;
        }
        return merged;
    }

    private Dictionary<string, ItemTemplateDefinition> BuildItemsBySkill()
    {
        var map = new Dictionary<string, ItemTemplateDefinition>(StringComparer.Ordinal);
        foreach (var item in _basePayload.Items ?? [])
        {
            if (!string.IsNullOrWhiteSpace(item.GrantedSkillId))
                map.TryAdd(item.GrantedSkillId!, item);
            if (item.ItemSkillPoolIds is not null)
            {
                foreach (var sid in item.ItemSkillPoolIds)
                    map.TryAdd(sid, item);
            }
        }
        return map;
    }

    private static string FormatItemRarity(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Common => "Comum",
        ItemRarity.Uncommon => "Incomum",
        ItemRarity.Rare => "Raro",
        ItemRarity.Epic => "Épico",
        ItemRarity.Legendary => "Lendário",
        _ => rarity.ToString()
    };

    private Dictionary<string, ConstellationNodeDefinition> BuildNodesBySkill() =>
        (_basePayload.ConstellationNodes ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
            .GroupBy(n => n.GrantedSkillId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public static TreePositionBand ResolveTreePosition(
        string skillId,
        IReadOnlyDictionary<string, ConstellationNodeDefinition> nodesBySkill,
        out byte? ring,
        out string? nodeId)
    {
        if (!nodesBySkill.TryGetValue(skillId, out var node))
        {
            ring = null;
            nodeId = null;
            return TreePositionBand.Standalone;
        }

        ring = node.Ring;
        nodeId = node.NodeId;
        return node.Ring switch
        {
            <= 2 => TreePositionBand.Beginning,
            <= 4 => TreePositionBand.Middle,
            _ => TreePositionBand.End
        };
    }

    private static string FormatTreePosition(TreePositionBand band) => band switch
    {
        TreePositionBand.Beginning => "Começo",
        TreePositionBand.Middle => "Meio",
        TreePositionBand.End => "Fim",
        _ => "Avulsa / Item"
    };

    public static SpatialSkillDefinition DeserializeSkill(string json) =>
        JsonSerializer.Deserialize<SpatialSkillDefinition>(json, ContentBundleCompiler.JsonOptions)
        ?? throw new InvalidOperationException("Falha ao desserializar SpatialSkillDefinition.");

    public static Dictionary<string, string> DeserializeGlossary(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(json, ContentBundleCompiler.JsonOptions)
        ?? new Dictionary<string, string>(StringComparer.Ordinal);
}
