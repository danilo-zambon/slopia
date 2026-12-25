using ApprovalStudio;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Storage;
using Slopia.Content;

namespace ApprovalStudio.Web.Services;

public sealed record TreePublishReadiness(
    string TreeId,
    bool IsReady,
    int TotalNodes,
    int ApprovedNodes,
    IReadOnlyList<string> BlockingNodeIds,
    IReadOnlyList<string> BlockingReasons);

public sealed record PublishReadinessReport(
    bool CanPublish,
    int ReadySkillCount,
    int PendingOrBlockedSkillCount,
    IReadOnlyList<TreePublishReadiness> Trees,
    IReadOnlyList<string> BlockingErrors);

public sealed record PublishExecutionResult(
    bool Success,
    string? Error,
    StudioReleaseRecord? Release,
    PublishReadinessReport? Readiness);

/// <summary>
/// Serviço de publicação atômica, versionada, com integridade de árvore e reversão:
/// - Uma árvore só é publicada quando 100% dos seus nós (e skills concedidas) estão aprovados;
/// - Compila o bundle .pak via ApprovalPipeline.ApproveAndCompile (4 portões + zero referências privadas);
/// - Grava snapshot imutável em ReleasesDirectory e substitui atomicamente BundleOutputPath
///   para que o LiveBundleReloadWatcher do Slopia.Server carregue sem código, build ou reinício.
/// </summary>
public sealed class StudioPublishingService
{
    private readonly StudioStateStore _store;
    private readonly PackedBundlePayload _basePayload;
    private readonly StudioWebOptions _options;

    public StudioPublishingService(
        StudioStateStore store,
        PackedBundlePayload basePayload,
        StudioWebOptions options)
    {
        _store = store;
        _basePayload = basePayload;
        _options = options;
    }

    public PublishReadinessReport EvaluateReadiness()
    {
        var allLatestSkills = _store.GetLatestSkillVersions();
        var nodeReviews = _store.GetAllNodeReviews();
        var latestBySkill = allLatestSkills.ToDictionary(v => v.SkillId, StringComparer.Ordinal);

        // Para cada skill, escolhe a versão aprovada/publicada mais recente (versões pendentes NÃO vão para o jogo)
        var readySkills = new Dictionary<string, SkillVersionRecord>(StringComparer.Ordinal);
        var pendingCount = 0;

        foreach (var v in allLatestSkills)
        {
            if (v.Status is ReviewStatus.Approved or ReviewStatus.Published)
            {
                readySkills[v.SkillId] = v;
            }
            else
            {
                pendingCount++;
                var publishedFallback = _store.GetPublishedSkillVersion(v.SkillId);
                if (publishedFallback is not null)
                    readySkills[v.SkillId] = publishedFallback;
            }
        }

        // Verifica integridade por árvore (PowerSourceId + núcleo "core")
        var trees = new List<TreePublishReadiness>();
        var blockingErrors = new List<string>();

        foreach (var group in nodeReviews.GroupBy(n => n.PowerSourceId ?? "core", StringComparer.Ordinal))
        {
            var blockingNodes = new List<string>();
            var reasons = new List<string>();
            var approvedNodes = 0;

            foreach (var node in group)
            {
                var nodeOk = node.Status is ReviewStatus.Approved or ReviewStatus.Published;
                var skillOk = true;
                if (!string.IsNullOrWhiteSpace(node.GrantedSkillId))
                {
                    if (!readySkills.ContainsKey(node.GrantedSkillId))
                    {
                        skillOk = false;
                        reasons.Add($"Nó '{node.NodeId}' concede skill '{node.GrantedSkillId}' ainda não aprovada.");
                    }
                    else if (latestBySkill.TryGetValue(node.GrantedSkillId, out var latestSkill) &&
                             latestSkill.Status is ReviewStatus.Rejected)
                    {
                        skillOk = false;
                        reasons.Add($"Nó '{node.NodeId}' concede skill '{node.GrantedSkillId}' rejeitada.");
                    }
                }

                if (nodeOk && skillOk)
                {
                    approvedNodes++;
                }
                else
                {
                    blockingNodes.Add(node.NodeId);
                    if (!nodeOk)
                        reasons.Add($"Nó '{node.NodeId}' está em situação '{node.Status}' (precisa estar Approved).");
                }
            }

            var isReady = blockingNodes.Count == 0;
            trees.Add(new TreePublishReadiness(group.Key, isReady, group.Count(), approvedNodes, blockingNodes, reasons));
            if (!isReady)
                blockingErrors.Add($"Árvore '{group.Key}' bloqueada: {blockingNodes.Count} nó(s) pendente(s) ({string.Join(", ", blockingNodes)}).");
        }

        // Verifica também integridade das variantes de 75 nós das Individualidades (skills concedidas devem estar aprovadas)
        if (_basePayload.TreeVariants is { Count: > 0 })
        {
            foreach (var variant in _basePayload.TreeVariants.Where(v => v.IsApproved))
            {
                var blockingNodes = new List<string>();
                var reasons = new List<string>();
                var approvedNodes = 0;

                foreach (var node in variant.Nodes)
                {
                    var skillOk = true;
                    if (!string.IsNullOrWhiteSpace(node.GrantedSkillId))
                    {
                        if (!readySkills.ContainsKey(node.GrantedSkillId))
                        {
                            skillOk = false;
                            reasons.Add($"Nó '{node.NodeId}' concede skill '{node.GrantedSkillId}' ainda não aprovada.");
                        }
                        else if (latestBySkill.TryGetValue(node.GrantedSkillId, out var ls) && ls.Status is ReviewStatus.Rejected)
                        {
                            skillOk = false;
                            reasons.Add($"Nó '{node.NodeId}' concede skill '{node.GrantedSkillId}' rejeitada.");
                        }
                    }

                    if (skillOk)
                        approvedNodes++;
                    else
                        blockingNodes.Add(node.NodeId);
                }

                var isReady = blockingNodes.Count == 0;
                trees.Add(new TreePublishReadiness(variant.VariantId, isReady, variant.Nodes.Count, approvedNodes, blockingNodes, reasons));
                if (!isReady)
                    blockingErrors.Add($"Variante '{variant.VariantId}' bloqueada: {blockingNodes.Count} nó(s) com skill pendente/rejeitada.");
            }
        }

        // Verifica também integridade dos Itens com Skills Exclusivas de Item
        if (_basePayload.Items is { Count: > 0 })
        {
            foreach (var item in _basePayload.Items)
            {
                var itemSkills = new List<string>();
                if (!string.IsNullOrWhiteSpace(item.GrantedSkillId))
                    itemSkills.Add(item.GrantedSkillId!);
                if (item.ItemSkillPoolIds is not null)
                    itemSkills.AddRange(item.ItemSkillPoolIds);

                foreach (var sid in itemSkills.Distinct(StringComparer.Ordinal))
                {
                    if (!readySkills.ContainsKey(sid))
                        blockingErrors.Add($"Item '{item.Id}' ({item.Rarity}) referencia skill de item '{sid}' ainda não aprovada.");
                    else if (latestBySkill.TryGetValue(sid, out var ls) && ls.Status is ReviewStatus.Rejected)
                        blockingErrors.Add($"Item '{item.Id}' ({item.Rarity}) referencia skill de item '{sid}' rejeitada.");
                }
            }
        }

        var canPublish = blockingErrors.Count == 0 && readySkills.Count > 0;
        return new PublishReadinessReport(canPublish, readySkills.Count, pendingCount, trees, blockingErrors);
    }

    public PublishExecutionResult PublishAtomic(string publishedBy, string? summary = null)
    {
        var readiness = EvaluateReadiness();
        if (!readiness.CanPublish)
        {
            return new PublishExecutionResult(
                Success: false,
                Error: "Publicação bloqueada por integridade de árvore: " + string.Join(" | ", readiness.BlockingErrors),
                Release: null,
                Readiness: readiness);
        }

        var allLatest = _store.GetLatestSkillVersions();
        var selectedVersions = new List<SkillVersionRecord>(allLatest.Count);
        var skillsForPak = new List<SpatialSkillDefinition>(allLatest.Count);
        var glossaryForPak = new Dictionary<string, string>(_basePayload.Glossary, StringComparer.Ordinal);

        foreach (var v in allLatest)
        {
            var chosen = v.Status is ReviewStatus.Approved or ReviewStatus.Published
                ? v
                : _store.GetPublishedSkillVersion(v.SkillId);

            if (chosen is null)
                continue;

            selectedVersions.Add(chosen);
            skillsForPak.Add(SkillInspectionService.DeserializeSkill(chosen.SkillJson));
            foreach (var (k, val) in SkillInspectionService.DeserializeGlossary(chosen.GlossaryJson))
                glossaryForPak[k] = val;
        }

        // Monta payload estritamente público (ZERO referências privadas!)
        var publicPayload = _basePayload with
        {
            Glossary = glossaryForPak,
            Skills = skillsForPak
        };

        byte[] pakBytes;
        string sha256;
        try
        {
            var compiled = ApprovalPipeline.ApproveAndCompile(publicPayload);
            pakBytes = compiled.PakBytes;
            sha256 = compiled.Sha256Hex;
        }
        catch (Exception ex)
        {
            return new PublishExecutionResult(false, $"Falha nos 4 portões determinísticos ao compilar .pak: {ex.Message}", null, readiness);
        }

        Directory.CreateDirectory(_options.ReleasesDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_options.BundleOutputPath))!);

        var nextReleaseNum = (_store.GetReleases().FirstOrDefault()?.ReleaseNumber ?? 0) + 1;
        var pakFileName = $"v{nextReleaseNum}_{sha256[..12]}.pak";
        var releaseSnapshotPath = Path.Combine(_options.ReleasesDirectory, pakFileName);

        WriteFileAtomically(releaseSnapshotPath, pakBytes);
        WriteFileAtomically(_options.BundleOutputPath, pakBytes);

        var nodeIds = _store.GetAllNodeReviews().Select(n => n.NodeId).ToList();
        _store.MarkPublishedVersionsAndRecordRelease(
            publishedSkillVersionIds: selectedVersions.Select(v => v.VersionId).ToList(),
            publishedNodeIds: nodeIds,
            contentHash: sha256,
            pakFileName: pakFileName,
            publishedBy: publishedBy,
            summary: string.IsNullOrWhiteSpace(summary) ? $"Publicação v{nextReleaseNum} ({selectedVersions.Count} skills, {nodeIds.Count} nós)" : summary);

        var latestRelease = _store.GetReleases().First();
        return new PublishExecutionResult(true, null, latestRelease, readiness);
    }

    public PublishExecutionResult RollbackToRelease(int targetReleaseNumber, string performedBy)
    {
        var releases = _store.GetReleases();
        var target = releases.FirstOrDefault(r => r.ReleaseNumber == targetReleaseNumber);
        if (target is null)
            return new PublishExecutionResult(false, $"Release v{targetReleaseNumber} não encontrada no histórico.", null, null);

        var snapshotPath = Path.Combine(_options.ReleasesDirectory, target.PakFileName);
        if (!File.Exists(snapshotPath))
            return new PublishExecutionResult(false, $"Arquivo de snapshot '{target.PakFileName}' não encontrado para reversão.", null, null);

        var pakBytes = File.ReadAllBytes(snapshotPath);
        // Valida integridade SHA-256 do snapshot antes de restaurar
        var loaded = ContentBundleCompiler.LoadFromBundleBytes(pakBytes);
        if (!loaded.ContentHash.Equals(target.ContentHash, StringComparison.OrdinalIgnoreCase))
            return new PublishExecutionResult(false, "Hash SHA-256 do snapshot divergente; reversão abortada.", null, null);

        WriteFileAtomically(_options.BundleOutputPath, pakBytes);

        _store.MarkPublishedVersionsAndRecordRelease(
            publishedSkillVersionIds: [],
            publishedNodeIds: [],
            contentHash: target.ContentHash,
            pakFileName: target.PakFileName,
            publishedBy: performedBy,
            summary: $"Reversão atômica para v{target.ReleaseNumber} ({target.ContentHash[..12]})",
            isRollback: true,
            rolledBackFromRelease: target.ReleaseNumber);

        var newRelease = _store.GetReleases().First();
        return new PublishExecutionResult(true, null, newRelease, null);
    }

    private static void WriteFileAtomically(string destinationPath, byte[] bytes)
    {
        var fullDest = Path.GetFullPath(destinationPath);
        var dir = Path.GetDirectoryName(fullDest)!;
        Directory.CreateDirectory(dir);
        var tempPath = Path.Combine(dir, $".{Path.GetFileName(fullDest)}.{Guid.NewGuid():N}.tmp");
        File.WriteAllBytes(tempPath, bytes);
        File.Move(tempPath, fullDest, overwrite: true);
    }
}
