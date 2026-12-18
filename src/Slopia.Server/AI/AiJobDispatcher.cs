using System.Collections.Concurrent;
using System.Text.Json;
using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Sprites;
using Slopia.Server.Persistence;

namespace Slopia.Server.AI;

public enum AiJobPriority : int
{
    High = 0,   // Identificar Item, Diálogo NPC
    Medium = 1, // Skill Tree Tier, Bestiário
    Low = 2     // Reabastecimento de pool de itens Raros/Épicos
}

public abstract record AiJob(AiJobPriority Priority);

public sealed record IdentifyItemJob(
    string PlayerId,
    string ItemId,
    EquipmentSlot Slot,
    ItemRarity Rarity,
    int ItemLevel,
    string BirthClassId,
    string SpecializedClassId) : AiJob(AiJobPriority.High);

public sealed record GenerateSkillTreeTierJob(
    string PlayerId,
    string TargetClassId,
    string BirthClassId,
    string SpecializedClassId,
    int Tier,
    string? ParentNodeId) : AiJob(AiJobPriority.Medium);

public sealed record EnrichBestiaryJob(
    string TemplateKey,
    string MonsterName,
    BiomeType Biome,
    int LevelBracket) : AiJob(AiJobPriority.Medium);

public sealed record RefillItemPoolJob(
    int LevelBracket,
    ItemRarity Rarity) : AiJob(AiJobPriority.Low);

public sealed record NpcDialogueJob(
    string PlayerId,
    string NpcId,
    string NpcName,
    string NpcRole,
    string NpcPersonality,
    int Reputation,
    string WorldContext,
    string CalculatedPricesSummary,
    IReadOnlyList<string> AllowedActions,
    string RawPlayerUtterance) : AiJob(AiJobPriority.High);

/// <summary>
/// Job assíncrono disparado SEMPRE que uma nova sprite (Item, NPC, Inimigo ou Elemento do Mundo) é gerada,
/// para que a IA verifique coerência e regenere + reanalise automaticamente quando necessário.
/// </summary>
public sealed record AuditSpriteCoherenceJob(
    SpriteAuditSubject Subject,
    GameSpriteBlueprint InitialBlueprint,
    string? OwnerPlayerId = null,
    string? TargetEntityId = null,
    BiomeType Biome = BiomeType.Plains,
    ItemInstance? SourceItem = null,
    NpcRole? SourceNpcRole = null,
    string? SourceNpcRoleLabel = null,
    bool SourceNpcHostile = false,
    char SourceEnemyGlyph = 'g',
    int SourceEnemyLevel = 1,
    int SourceEnemyFootprint = 1,
    bool SourceEnemyDungeonBoss = false,
    bool SourceEnemyRaidBoss = false,
    ElementType? SourceEnemyElement = null,
    TileType? SourceWorldTile = null,
    string? SourceHeroClassId = null) : AiJob(AiJobPriority.Low);

/// <summary>
/// Job assíncrono disparado SEMPRE que uma nova sprite de habilidade (SkillVisualBlueprint) é gerada.
/// </summary>
public sealed record AuditSkillSpriteJob(
    string? OwnerPlayerId,
    string? NodeId,
    SkillDefinition Skill,
    SkillVisualBlueprint InitialVisual,
    SkillRarity Rarity = SkillRarity.Comum,
    bool IsSignature = false,
    bool IsAnomaly = false,
    int ExtraSeed = 0) : AiJob(AiJobPriority.Low);

/// <summary>
/// Pipeline assíncrono em 4 etapas da criação do personagem (v6.0):
/// Individualidade (Gerador->Crítico) -> Rotas Híbridas -> Rotas de Classe -> Auditoria Global.
/// Roda 100% no AiWorkerHostedService sem jamais bloquear o tick loop de 20 Hz!
/// </summary>
public sealed record GenerateFullCreationAwakeningJob(
    string PlayerId,
    string BirthClassId,
    string SpecializedClassId,
    CharacterInnateMechanic InitialInnate,
    List<SkillTreeNode> InitialTree) : AiJob(AiJobPriority.High);

public sealed record GenerateAwakeningMilestoneJob(
    string PlayerId,
    CharacterInnateMechanic Innate,
    int MilestoneLevel,
    string ChosenRouteSignature,
    StatKind PrimaryStat) : AiJob(AiJobPriority.High);

public sealed record RefineAdaptiveApexJob(
    string PlayerId,
    string BridgeNodeId,
    BaseClassDefinition BirthClass,
    BaseClassDefinition SpecializedClass,
    CharacterInnateMechanic Innate,
    List<SkillTreeNode> TunedApexNodes) : AiJob(AiJobPriority.Medium);

public abstract record AiJobCompletedEvent;

public sealed record ItemIdentifiedEvent(
    string PlayerId,
    string ItemId,
    string NewName,
    string NewDescription,
    SkillDefinition GrantedSkill,
    bool GeneratedByLlm,
    GameSpriteBlueprint? VerifiedSprite = null) : AiJobCompletedEvent;

public sealed record SkillTreeTierGeneratedEvent(
    string PlayerId,
    string TargetClassId,
    int Tier,
    List<SkillTreeNode> Nodes,
    bool GeneratedByLlm) : AiJobCompletedEvent;

public sealed record BestiaryEnrichedEvent(
    string TemplateKey,
    string MonsterName,
    SkillDefinition Skill,
    bool GeneratedByLlm) : AiJobCompletedEvent;

public sealed record NpcDialogueStreamChunkEvent(
    string PlayerId,
    string NpcId,
    string NpcName,
    string DeltaText,
    bool IsComplete) : AiJobCompletedEvent;

public sealed record NpcDialogueGeneratedEvent(
    string PlayerId,
    string NpcId,
    string Reply,
    string Action,
    int ReputationDelta,
    string MemorySummary,
    bool GeneratedByLlm) : AiJobCompletedEvent;

public sealed record SpriteCoherenceAuditedEvent(
    SpriteAuditSubject Subject,
    GameSpriteBlueprint VerifiedBlueprint,
    bool WasRegenerated,
    int RegenerationCount,
    int TotalAnalysesPerformed,
    bool EvaluatedByLlm,
    string? OwnerPlayerId,
    string? TargetEntityId) : AiJobCompletedEvent;

public sealed record SkillSpriteAuditedEvent(
    string? OwnerPlayerId,
    string? NodeId,
    string SkillId,
    string SkillName,
    SkillVisualBlueprint VerifiedVisual,
    bool WasRegenerated,
    int RegenerationCount,
    int TotalAnalysesPerformed,
    bool EvaluatedByLlm) : AiJobCompletedEvent;

public sealed record AwakeningProgressAiEvent(
    string PlayerId,
    string Stage,
    int Percent,
    string Message,
    bool Completed,
    CharacterInnateMechanic? UpdatedInnate = null,
    List<SkillTreeNode>? RefinedNodes = null) : AiJobCompletedEvent;

public sealed record AwakeningMilestonePreGeneratedEvent(
    string PlayerId,
    int MilestoneLevel,
    InnateAwakeningMilestone Milestone) : AiJobCompletedEvent;

/// <summary>
/// Fila priorizada assíncrona entre o tick loop de 20 Hz e os workers da IA local.
/// Garante latência zero no tick loop e deduplicação de jobs repetidos em andamento.
/// </summary>
public sealed class AiJobDispatcher
{
    private readonly PriorityQueue<AiJob, int> _queue = new();
    private readonly HashSet<string> _inFlightKeys = new(StringComparer.Ordinal);
    private readonly object _lock = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly ConcurrentQueue<AiJobCompletedEvent> _completed = new();

    public int PendingCount
    {
        get { lock (_lock) return _queue.Count; }
    }

    public bool TryEnqueue(AiJob job, string? dedupeKey = null)
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(dedupeKey) && !_inFlightKeys.Add(dedupeKey))
                return false;

            _queue.Enqueue(job, (int)job.Priority);
        }

        _signal.Release();
        return true;
    }

    public async Task<AiJob> DequeueAsync(CancellationToken ct)
    {
        await _signal.WaitAsync(ct);
        lock (_lock)
        {
            return _queue.Dequeue();
        }
    }

    public void MarkKeyFinished(string? dedupeKey)
    {
        if (string.IsNullOrWhiteSpace(dedupeKey))
            return;
        lock (_lock)
        {
            _inFlightKeys.Remove(dedupeKey);
        }
    }

    public void PublishCompleted(AiJobCompletedEvent evt) => _completed.Enqueue(evt);

    public List<AiJobCompletedEvent> DrainCompleted()
    {
        var list = new List<AiJobCompletedEvent>();
        while (_completed.TryDequeue(out var evt))
            list.Add(evt);
        return list;
    }

    public async Task ProcessJobAsync(
        AiJob job,
        IAiContentService ai,
        ClassCatalog classes,
        WorldDatabase database,
        Random rng,
        CancellationToken ct)
    {
        string? dedupeKey = null;
        try
        {
            var spriteEvaluator = new AiSpriteCoherenceEvaluator(ai);

            switch (job)
            {
                case IdentifyItemJob identify:
                    dedupeKey = $"id:{identify.PlayerId}:{identify.ItemId}";
                    var birth = classes.GetRequired(identify.BirthClassId);
                    var spec = classes.GetRequired(identify.SpecializedClassId);
                    var ident = await ai.GenerateItemIdentityAsync(
                        identify.Slot, identify.Rarity, identify.ItemLevel, birth, spec, ct);

                    // Toda habilidade ativa ou sprite de item recém-identificado passa imediatamente pela IA de coerência!
                    if (ident.GrantedSkill.Kind == SkillKind.Active)
                    {
                        var skillVis = ident.GrantedSkill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(ident.GrantedSkill, identify.ItemLevel);
                        var skAudit = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(
                            ident.GrantedSkill, skillVis, spriteEvaluator, SkillRarity.Rara, ct: ct);
                        ident.GrantedSkill.Visual = skAudit.FinalBlueprint;
                        database.SaveSpriteAudit($"skill:{ident.GrantedSkill.Id}", SpriteDomain.Skill, ident.GrantedSkill.Name,
                            JsonSerializer.Serialize(skAudit.FinalBlueprint), true, skAudit.FinalVerdict.EvaluatedByLlm,
                            skAudit.RegenerationCount, skAudit.TotalAnalysesPerformed, skAudit.FinalVerdict.Score, skAudit.FinalVerdict.Reasoning);
                    }

                    var identifiedProbe = new ItemInstance
                    {
                        Id = identify.ItemId,
                        Name = ident.Name,
                        Description = ident.Description,
                        Slot = identify.Slot,
                        Rarity = identify.Rarity,
                        RequiredLevel = identify.ItemLevel,
                        GrantedSkill = ident.GrantedSkill,
                        IsIdentified = true
                    };
                    var identSubject = GameSpriteGenerator.BuildItemSubject(identifiedProbe);
                    var identInitialBp = GameSpriteGenerator.BuildItemBlueprint(identifiedProbe);
                    var identSpriteAudit = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
                        identSubject,
                        identInitialBp,
                        (attempt, verdict) => GameSpriteGenerator.BuildItemBlueprint(identifiedProbe, attempt, verdict),
                        spriteEvaluator,
                        ct: ct);
                    database.SaveSpriteAudit(identSubject.SubjectKey, SpriteDomain.Item, ident.Name,
                        JsonSerializer.Serialize(identSpriteAudit.FinalBlueprint), identSpriteAudit.FinalBlueprint.VerifiedByAi,
                        identSpriteAudit.FinalVerdict.EvaluatedByLlm, identSpriteAudit.RegenerationCount,
                        identSpriteAudit.TotalAnalysesPerformed, identSpriteAudit.FinalVerdict.Score, identSpriteAudit.FinalVerdict.Reasoning);

                    PublishCompleted(new ItemIdentifiedEvent(
                        identify.PlayerId,
                        identify.ItemId,
                        ident.Name,
                        ident.Description,
                        ident.GrantedSkill,
                        ident.GeneratedByLlm,
                        identSpriteAudit.FinalBlueprint));
                    break;

                case GenerateSkillTreeTierJob treeJob:
                    dedupeKey = $"tree:{treeJob.PlayerId}:{treeJob.TargetClassId}:t{treeJob.Tier}";
                    var tCls = classes.GetRequired(treeJob.TargetClassId);
                    var bCls = classes.GetRequired(treeJob.BirthClassId);
                    var sCls = classes.GetRequired(treeJob.SpecializedClassId);
                    var generatedTier = await ai.GenerateSkillTreeTierAsync(
                        tCls, bCls, sCls, treeJob.Tier, treeJob.ParentNodeId, ct);

                    // Toda nova skill ativa de Tier gerada passa pela IA de coerência de sprites!
                    foreach (var node in generatedTier.Nodes)
                    {
                        if (node.Skill.Kind == SkillKind.Active)
                        {
                            var rawVis = node.Skill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(node.Skill, treeJob.Tier, node.Rarity, node.IsSignatureSkill, node.IsRareAnomaly);
                            var visAudit = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(
                                node.Skill, rawVis, spriteEvaluator, node.Rarity, node.IsSignatureSkill, node.IsRareAnomaly, treeJob.Tier, ct: ct);
                            node.Skill.Visual = visAudit.FinalBlueprint;
                            database.SaveSpriteAudit($"skill:{node.Skill.Id}", SpriteDomain.Skill, node.Skill.Name,
                                JsonSerializer.Serialize(visAudit.FinalBlueprint), true, visAudit.FinalVerdict.EvaluatedByLlm,
                                visAudit.RegenerationCount, visAudit.TotalAnalysesPerformed, visAudit.FinalVerdict.Score, visAudit.FinalVerdict.Reasoning);
                        }
                    }

                    database.SavePlayerCustomTreeNodes(treeJob.PlayerId, generatedTier.Nodes);
                    PublishCompleted(new SkillTreeTierGeneratedEvent(
                        treeJob.PlayerId,
                        treeJob.TargetClassId,
                        treeJob.Tier,
                        generatedTier.Nodes,
                        generatedTier.GeneratedByLlm));
                    break;

                case EnrichBestiaryJob bestiary:
                    dedupeKey = $"bestiary:{bestiary.TemplateKey}";
                    var monsterSkill = await ai.GenerateMonsterSkillAsync(
                        bestiary.MonsterName, bestiary.Biome, bestiary.LevelBracket, ct);

                    if (monsterSkill.Skill.Kind == SkillKind.Active)
                    {
                        var monVis = monsterSkill.Skill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(monsterSkill.Skill, bestiary.LevelBracket);
                        var monVisAudit = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(
                            monsterSkill.Skill, monVis, spriteEvaluator, extraSeed: bestiary.LevelBracket, ct: ct);
                        monsterSkill.Skill.Visual = monVisAudit.FinalBlueprint;
                        database.SaveSpriteAudit($"skill:{monsterSkill.Skill.Id}", SpriteDomain.Skill, monsterSkill.Skill.Name,
                            JsonSerializer.Serialize(monVisAudit.FinalBlueprint), true, monVisAudit.FinalVerdict.EvaluatedByLlm,
                            monVisAudit.RegenerationCount, monVisAudit.TotalAnalysesPerformed, monVisAudit.FinalVerdict.Score, monVisAudit.FinalVerdict.Reasoning);
                    }

                    database.SaveBestiarySkills(
                        bestiary.TemplateKey,
                        bestiary.MonsterName,
                        bestiary.Biome,
                        bestiary.LevelBracket,
                        [monsterSkill.Skill],
                        monsterSkill.GeneratedByLlm);

                    PublishCompleted(new BestiaryEnrichedEvent(
                        bestiary.TemplateKey,
                        bestiary.MonsterName,
                        monsterSkill.Skill,
                        monsterSkill.GeneratedByLlm));
                    break;

                case RefillItemPoolJob refill:
                    dedupeKey = $"pool:{refill.LevelBracket}:{refill.Rarity}";
                    var baseLoot = ProceduralItemGenerator.RollLootDrop(refill.LevelBracket, rng);
                    var aiIdentity = await ai.GenerateItemIdentityAsync(
                        baseLoot.Slot, refill.Rarity, refill.LevelBracket, null, null, ct);

                    if (aiIdentity.GrantedSkill.Kind == SkillKind.Active)
                    {
                        var poolSkillVis = aiIdentity.GrantedSkill.Visual ?? SkillVisualBlueprintGenerator.GenerateForSkill(aiIdentity.GrantedSkill, refill.LevelBracket);
                        var poolSkillAudit = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(
                            aiIdentity.GrantedSkill, poolSkillVis, spriteEvaluator, extraSeed: refill.LevelBracket, ct: ct);
                        aiIdentity.GrantedSkill.Visual = poolSkillAudit.FinalBlueprint;
                    }

                    var enriched = new ItemInstance
                    {
                        Id = $"itm_{Guid.NewGuid():N}"[..14],
                        Name = aiIdentity.Name,
                        Description = aiIdentity.Description,
                        Slot = baseLoot.Slot,
                        HandRule = baseLoot.HandRule,
                        Rarity = refill.Rarity,
                        RequiredLevel = Math.Max(1, refill.LevelBracket),
                        BonusAtk = baseLoot.BonusAtk,
                        BonusDef = baseLoot.BonusDef,
                        BonusMatk = baseLoot.BonusMatk,
                        BonusMdef = baseLoot.BonusMdef,
                        BonusHp = baseLoot.BonusHp,
                        BonusMp = baseLoot.BonusMp,
                        BonusStats = baseLoot.BonusStats,
                        GrantedSkill = aiIdentity.GrantedSkill,
                        IsIdentified = true
                    };
                    var poolSubject = GameSpriteGenerator.BuildItemSubject(enriched);
                    var poolSpriteAudit = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
                        poolSubject,
                        GameSpriteGenerator.BuildItemBlueprint(enriched),
                        (attempt, verdict) => GameSpriteGenerator.BuildItemBlueprint(enriched, attempt, verdict),
                        spriteEvaluator,
                        ct: ct);
                    enriched.Sprite = poolSpriteAudit.FinalBlueprint;
                    database.SaveSpriteAudit(poolSubject.SubjectKey, SpriteDomain.Item, enriched.Name,
                        JsonSerializer.Serialize(poolSpriteAudit.FinalBlueprint), poolSpriteAudit.FinalBlueprint.VerifiedByAi,
                        poolSpriteAudit.FinalVerdict.EvaluatedByLlm, poolSpriteAudit.RegenerationCount,
                        poolSpriteAudit.TotalAnalysesPerformed, poolSpriteAudit.FinalVerdict.Score, poolSpriteAudit.FinalVerdict.Reasoning);
                    database.PushPooledItem(refill.LevelBracket, enriched);
                    break;

                case NpcDialogueJob npcJob:
                    dedupeKey = $"npc:{npcJob.NpcId}:{npcJob.PlayerId}";
                    var reply = await ai.GenerateNpcReplyAsync(
                        npcJob.NpcName,
                        npcJob.NpcRole,
                        npcJob.NpcPersonality,
                        npcJob.Reputation,
                        npcJob.WorldContext,
                        npcJob.CalculatedPricesSummary,
                        npcJob.AllowedActions,
                        npcJob.RawPlayerUtterance,
                        ct);

                    // Streaming progressivo token-a-token para a janela de diálogo do NPC (com fallback instantâneo offline!)
                    var words = (reply.Reply ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    for (var w = 0; w < words.Length; w++)
                    {
                        var chunk = (w == 0 ? "" : " ") + words[w];
                        PublishCompleted(new NpcDialogueStreamChunkEvent(npcJob.PlayerId, npcJob.NpcId, npcJob.NpcName, chunk, IsComplete: false));
                    }
                    PublishCompleted(new NpcDialogueStreamChunkEvent(npcJob.PlayerId, npcJob.NpcId, npcJob.NpcName, string.Empty, IsComplete: true));

                    PublishCompleted(new NpcDialogueGeneratedEvent(
                        npcJob.PlayerId,
                        npcJob.NpcId,
                        reply.Reply ?? string.Empty,
                        reply.Action,
                        reply.ReputationDelta,
                        reply.MemorySummary,
                        reply.GeneratedByLlm));
                    break;

                case AuditSpriteCoherenceJob spriteJob:
                    dedupeKey = $"sprite:{spriteJob.Subject.SubjectKey}";
                    var spriteAuditResult = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
                        spriteJob.Subject,
                        spriteJob.InitialBlueprint,
                        (attempt, verdict) => RegenerateForAuditJob(spriteJob, attempt, verdict),
                        spriteEvaluator,
                        ct: ct);

                    database.SaveSpriteAudit(
                        spriteJob.Subject.SubjectKey,
                        spriteJob.Subject.Domain,
                        spriteJob.Subject.Name,
                        JsonSerializer.Serialize(spriteAuditResult.FinalBlueprint),
                        spriteAuditResult.FinalBlueprint.VerifiedByAi,
                        spriteAuditResult.FinalVerdict.EvaluatedByLlm,
                        spriteAuditResult.RegenerationCount,
                        spriteAuditResult.TotalAnalysesPerformed,
                        spriteAuditResult.FinalVerdict.Score,
                        spriteAuditResult.FinalVerdict.Reasoning);

                    PublishCompleted(new SpriteCoherenceAuditedEvent(
                        spriteJob.Subject,
                        spriteAuditResult.FinalBlueprint,
                        spriteAuditResult.WasRegenerated,
                        spriteAuditResult.RegenerationCount,
                        spriteAuditResult.TotalAnalysesPerformed,
                        spriteAuditResult.FinalVerdict.EvaluatedByLlm,
                        spriteJob.OwnerPlayerId,
                        spriteJob.TargetEntityId));
                    break;

                case AuditSkillSpriteJob skillSpriteJob:
                    dedupeKey = $"skill_sprite:{skillSpriteJob.OwnerPlayerId}:{skillSpriteJob.Skill.Id}";
                    var skillAuditResult = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(
                        skillSpriteJob.Skill,
                        skillSpriteJob.InitialVisual,
                        spriteEvaluator,
                        skillSpriteJob.Rarity,
                        skillSpriteJob.IsSignature,
                        skillSpriteJob.IsAnomaly,
                        skillSpriteJob.ExtraSeed,
                        ct: ct);

                    database.SaveSpriteAudit(
                        $"skill:{skillSpriteJob.Skill.Id}",
                        SpriteDomain.Skill,
                        skillSpriteJob.Skill.Name,
                        JsonSerializer.Serialize(skillAuditResult.FinalBlueprint),
                        verifiedByAi: true,
                        evaluatedByLlm: skillAuditResult.FinalVerdict.EvaluatedByLlm,
                        regenerationCount: skillAuditResult.RegenerationCount,
                        totalAnalyses: skillAuditResult.TotalAnalysesPerformed,
                        coherenceScore: skillAuditResult.FinalVerdict.Score,
                        auditSummary: skillAuditResult.FinalVerdict.Reasoning);

                    PublishCompleted(new SkillSpriteAuditedEvent(
                        skillSpriteJob.OwnerPlayerId,
                        skillSpriteJob.NodeId,
                        skillSpriteJob.Skill.Id,
                        skillSpriteJob.Skill.Name,
                        skillAuditResult.FinalBlueprint,
                        skillAuditResult.WasRegenerated,
                        skillAuditResult.RegenerationCount,
                        skillAuditResult.TotalAnalysesPerformed,
                        skillAuditResult.FinalVerdict.EvaluatedByLlm));
                    break;

                case GenerateFullCreationAwakeningJob createJob:
                    dedupeKey = $"awaken_create:{createJob.PlayerId}";
                    await ProcessFullCreationAwakeningAsync(createJob, ai, classes, database, ct);
                    break;

                case GenerateAwakeningMilestoneJob msJob:
                    dedupeKey = $"awaken_ms:{msJob.PlayerId}:{msJob.MilestoneLevel}";
                    await ProcessAwakeningMilestoneAsync(msJob, ai, ct);
                    break;

                case RefineAdaptiveApexJob apexJob:
                    dedupeKey = $"apex:{apexJob.PlayerId}:{apexJob.BridgeNodeId}";
                    await ProcessAdaptiveApexRefineAsync(apexJob, ai, database, ct);
                    break;
            }
        }
        finally
        {
            MarkKeyFinished(dedupeKey);
        }
    }

    private async Task ProcessFullCreationAwakeningAsync(
        GenerateFullCreationAwakeningJob job,
        IAiContentService ai,
        ClassCatalog classes,
        WorldDatabase database,
        CancellationToken ct)
    {
        var birth = classes.GetRequired(job.BirthClassId);
        var spec = classes.GetRequired(job.SpecializedClassId);
        var orchestrator = ai is LocalAiContentService local ? local.CreateTwoStepOrchestrator() : null;
        if (orchestrator is null)
        {
            PublishCompleted(new AwakeningProgressAiEvent(job.PlayerId, "Despertar Concluído", 100, "Individualidade despertada via síntese determinística.", true));
            return;
        }

        PublishCompleted(new AwakeningProgressAiEvent(job.PlayerId, "Etapa 1/4", 15, "Forjando Individualidade Única & Técnica Central (Gerador -> Crítico)...", false));
        var forbiddenNames = database.LoadRecentGlobalSkillNames(250);
        var forbiddenFps = database.LoadGlobalSkillFingerprints(400);

        var innateRes = await orchestrator.GenerateInnateAndCoreTwoStepAsync(birth, spec, job.PlayerId, forbiddenNames, ct);
        var innate = innateRes.Individuality;

        var refinedAll = new List<SkillTreeNode>();
        var routeGroups = job.InitialTree.Where(n => n.RouteIndex >= 0).GroupBy(n => n.RouteId).ToList();
        var doneRoutes = 0;

        foreach (var grp in routeGroups)
        {
            doneRoutes++;
            var pct = 20 + (int)Math.Round(doneRoutes * 65.0 / Math.Max(1, routeGroups.Count));
            var stageLabel = doneRoutes <= 2 ? "Etapa 2/4" : "Etapa 3/4";
            PublishCompleted(new AwakeningProgressAiEvent(job.PlayerId, stageLabel, pct, $"Refinando {grp.Key} com Gerador -> Crítico ({doneRoutes}/{routeGroups.Count})...", false));

            var routeNodes = grp.ToList();
            var packet = new SkillAiContextPacket(
                birth,
                spec,
                innate,
                grp.Key,
                routeNodes[0].BranchName,
                routeNodes[0].ComboTagsProduced?.FirstOrDefault() ?? "brecha_combo",
                routeNodes,
                forbiddenNames,
                forbiddenFps,
                job.PlayerId,
                0.88,
                2);

            var routeRes = await orchestrator.RefineRouteTwoStepAsync(packet, ct);
            if (routeRes.GeneratedByLlm)
            {
                refinedAll.AddRange(routeRes.RefinedNodes);
                foreach (var rn in routeRes.RefinedNodes)
                    forbiddenNames.Add(rn.Skill.Name);
            }
        }

        PublishCompleted(new AwakeningProgressAiEvent(job.PlayerId, "Etapa 4/4", 95, "Auditando Unicidade Global & Persistindo Constelação...", false));
        if (refinedAll.Count > 0)
        {
            database.SavePlayerCustomTreeNodes(job.PlayerId, refinedAll);
            database.RegisterGlobalSkillFingerprints(refinedAll, $"{birth.Id}+{spec.Id}");
        }

        PublishCompleted(new AwakeningProgressAiEvent(
            job.PlayerId,
            "Despertar Concluído",
            100,
            $"Individualidade [{innate.Name}] desperta!",
            true,
            innate,
            refinedAll.Count > 0 ? refinedAll : null));
    }

    private async Task ProcessAwakeningMilestoneAsync(GenerateAwakeningMilestoneJob job, IAiContentService ai, CancellationToken ct)
    {
        var orchestrator = ai is LocalAiContentService local ? local.CreateTwoStepOrchestrator() : null;
        var milestone = orchestrator is not null
            ? await orchestrator.GenerateAwakeningMilestoneTwoStepAsync(job.Innate, job.MilestoneLevel, job.ChosenRouteSignature, job.PrimaryStat, ct)
            : CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(job.Innate, job.MilestoneLevel, job.ChosenRouteSignature, job.PrimaryStat);

        PublishCompleted(new AwakeningMilestonePreGeneratedEvent(job.PlayerId, job.MilestoneLevel, milestone));
    }

    private async Task ProcessAdaptiveApexRefineAsync(RefineAdaptiveApexJob job, IAiContentService ai, WorldDatabase database, CancellationToken ct)
    {
        var orchestrator = ai is LocalAiContentService local ? local.CreateTwoStepOrchestrator() : null;
        if (orchestrator is null || job.TunedApexNodes.Count == 0)
            return;

        var packet = new SkillAiContextPacket(
            job.BirthClass,
            job.SpecializedClass,
            job.Innate,
            $"apex_{job.BridgeNodeId}",
            $"Ápice Vivo ({job.BridgeNodeId})",
            job.TunedApexNodes[0].ComboTagsConsumed?.FirstOrDefault() ?? "brecha_combo",
            job.TunedApexNodes,
            database.LoadRecentGlobalSkillNames(200),
            database.LoadGlobalSkillFingerprints(300),
            $"{job.PlayerId}_{job.BridgeNodeId}",
            0.90,
            2);

        var res = await orchestrator.RefineRouteTwoStepAsync(packet, ct);
        if (res.GeneratedByLlm && res.RefinedNodes.Count > 0)
        {
            database.SavePlayerCustomTreeNodes(job.PlayerId, res.RefinedNodes);
            database.RegisterGlobalSkillFingerprints(res.RefinedNodes, $"{job.BirthClass.Id}+{job.SpecializedClass.Id}");
            PublishCompleted(new AwakeningProgressAiEvent(job.PlayerId, "Árvore Viva", 100, "Ápices dos Anéis 5–6 refinados pela IA!", true, null, res.RefinedNodes));
        }
    }

    private static GameSpriteBlueprint RegenerateForAuditJob(
        AuditSpriteCoherenceJob job,
        int attempt,
        SpriteCoherenceVerdict verdict) => job.Subject.Domain switch
    {
        SpriteDomain.Item when job.SourceItem is not null =>
            GameSpriteGenerator.BuildItemBlueprint(job.SourceItem, attempt, verdict),
        SpriteDomain.Npc =>
            GameSpriteGenerator.BuildNpcBlueprint(
                job.TargetEntityId ?? job.Subject.SubjectKey,
                job.Subject.Name,
                job.SourceNpcRole ?? NpcRole.Merchant,
                job.SourceNpcRoleLabel ?? string.Empty,
                job.SourceNpcHostile,
                attempt,
                verdict),
        SpriteDomain.Enemy =>
            GameSpriteGenerator.BuildEnemyBlueprint(
                job.Subject.Name,
                job.SourceEnemyGlyph,
                job.Biome,
                job.SourceEnemyLevel,
                job.SourceEnemyFootprint,
                job.SourceEnemyDungeonBoss,
                job.SourceEnemyRaidBoss,
                job.SourceEnemyElement,
                attempt,
                verdict),
        SpriteDomain.WorldElement =>
            GameSpriteGenerator.BuildWorldElementBlueprint(
                job.Subject.SubjectKey,
                job.SourceWorldTile,
                job.Biome,
                job.SourceHeroClassId,
                attempt,
                verdict),
        _ => job.InitialBlueprint with
        {
            VisualSeed = GameSpriteGenerator.ComputeSeed(job.Subject.Domain, job.Subject.SubjectKey, attempt),
            Archetype = !string.IsNullOrWhiteSpace(verdict.SuggestedArchetype) ? verdict.SuggestedArchetype : job.InitialBlueprint.Archetype,
            PrimaryColorHex = verdict.SuggestedPrimaryColorHex ?? job.InitialBlueprint.PrimaryColorHex,
            SecondaryColorHex = verdict.SuggestedSecondaryColorHex ?? job.InitialBlueprint.SecondaryColorHex,
            AccentColorHex = verdict.SuggestedAccentColorHex ?? job.InitialBlueprint.AccentColorHex,
            GenerationAttempt = attempt
        }
    };
}
