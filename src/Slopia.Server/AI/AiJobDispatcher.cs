using System.Collections.Concurrent;
using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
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

public abstract record AiJobCompletedEvent;

public sealed record ItemIdentifiedEvent(
    string PlayerId,
    string ItemId,
    string NewName,
    string NewDescription,
    SkillDefinition GrantedSkill,
    bool GeneratedByLlm) : AiJobCompletedEvent;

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

public sealed record NpcDialogueGeneratedEvent(
    string PlayerId,
    string NpcId,
    string Reply,
    string Action,
    int ReputationDelta,
    string MemorySummary,
    bool GeneratedByLlm) : AiJobCompletedEvent;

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
            switch (job)
            {
                case IdentifyItemJob identify:
                    dedupeKey = $"id:{identify.PlayerId}:{identify.ItemId}";
                    var birth = classes.GetRequired(identify.BirthClassId);
                    var spec = classes.GetRequired(identify.SpecializedClassId);
                    var ident = await ai.GenerateItemIdentityAsync(
                        identify.Slot, identify.Rarity, identify.ItemLevel, birth, spec, ct);

                    PublishCompleted(new ItemIdentifiedEvent(
                        identify.PlayerId,
                        identify.ItemId,
                        ident.Name,
                        ident.Description,
                        ident.GrantedSkill,
                        ident.GeneratedByLlm));
                    break;

                case GenerateSkillTreeTierJob treeJob:
                    dedupeKey = $"tree:{treeJob.PlayerId}:{treeJob.TargetClassId}:t{treeJob.Tier}";
                    var tCls = classes.GetRequired(treeJob.TargetClassId);
                    var bCls = classes.GetRequired(treeJob.BirthClassId);
                    var sCls = classes.GetRequired(treeJob.SpecializedClassId);
                    var generatedTier = await ai.GenerateSkillTreeTierAsync(
                        tCls, bCls, sCls, treeJob.Tier, treeJob.ParentNodeId, ct);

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

                    PublishCompleted(new NpcDialogueGeneratedEvent(
                        npcJob.PlayerId,
                        npcJob.NpcId,
                        reply.Reply,
                        reply.Action,
                        reply.ReputationDelta,
                        reply.MemorySummary,
                        reply.GeneratedByLlm));
                    break;
            }
        }
        finally
        {
            MarkKeyFinished(dedupeKey);
        }
    }
}
