using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed partial class AuthoritativeWorldLoop
{
    /// <summary>
    /// Inicializa Vocação (26 classes), monta deterministicamente a Árvore Completa de 6 Caminhos
    /// a partir da semente salva e aplica os atributos base + bônus dos nós/pontes alocados ao ator.
    /// </summary>
    public bool InitializeCharacterVocationAndTree(
        LiveActorState actor,
        string vocationId,
        IReadOnlyList<string> individualityIds,
        ulong treeSeed,
        IEnumerable<string>? allocatedNodes = null,
        int respecCount = 0)
    {
        var content = _contentStore.Current;
        if (!content.Vocations.TryGetValue(vocationId, out var voc))
            return false;

        var tree = SixPathTreeEngine.AssembleCharacterTree(vocationId, individualityIds, treeSeed, content);
        if (!tree.IsValid)
            return false;

        actor.VocationId = voc.Id;
        actor.EnergyBehavior = voc.EnergyBehavior;
        actor.EnergyGainOnHit = voc.EnergyGainOnHit;
        actor.AssembledTree = tree;
        actor.RespecCount = Math.Max(0, respecCount);
        actor.AllocatedTreeNodes.Clear();

        if (allocatedNodes is not null)
        {
            foreach (var id in allocatedNodes)
            {
                if (tree.NodesById.ContainsKey(id) || tree.VisibleBridgesById.ContainsKey(id))
                    actor.AllocatedTreeNodes.Add(id);
            }
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
        return true;
    }

    private void ApplyAggregatedVocationAndTreeStats(LiveActorState actor, ImmutableWorldContent content)
    {
        if (actor.AssembledTree is null || !content.Vocations.ContainsKey(actor.VocationId))
            return;

        var stats = SixPathTreeEngine.AggregateCharacterStats(
            actor.AssembledTree,
            actor.Level,
            actor.AllocatedTreeNodes,
            content);

        actor.MaxHp = stats.MaxHp + actor.EquippedBonusMaxHp;
        actor.Hp = Math.Clamp(actor.Hp, 1, actor.MaxHp);
        actor.MaxPrimaryResource = stats.MaxEnergy;
        actor.PrimaryResource = Math.Clamp(actor.PrimaryResource, 0, actor.MaxPrimaryResource);
        actor.BaseAttackPower = stats.AttackPower + actor.EquippedBonusAttack;
        actor.BaseDefense = stats.Defense + actor.EquippedBonusDefense;
        actor.EnergyBehavior = stats.EnergyBehavior;
        actor.EnergyGainOnHit = stats.EnergyGainOnHit;
    }

    private void HandleAllocateTreeNodeIntent(
        LiveActorState actor,
        AllocateTreeNodeIntentPacket intent,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.AssembledTree is null)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Árvore de individualidades não inicializada.")));
            return;
        }

        if (!SixPathTreeEngine.TryAllocateNodeOrBridge(
                actor.AssembledTree,
                intent.TargetNodeOrBridgeId,
                actor.Level,
                actor.AllocatedTreeNodes,
                content.TreeRules,
                out _,
                out var failureReason))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, failureReason ?? "Não foi possível alocar o nó.")));
            return;
        }

        ApplyAggregatedVocationAndTreeStats(actor, content);
        EmitCharacterTreeSync(actor, content, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private void HandleRespecTreeIntent(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        if (actor.AssembledTree is null)
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, "Árvore de individualidades não inicializada.")));
            return;
        }

        var gold = actor.Gold;
        var respecs = actor.RespecCount;
        if (!SixPathTreeEngine.TryPaidRespec(
                actor.AllocatedTreeNodes,
                ref gold,
                ref respecs,
                content.TreeRules,
                out var goldPaid,
                out var failureReason))
        {
            outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(1, failureReason ?? "Não foi possível redistribuir pontos.")));
            return;
        }

        actor.Gold = gold;
        actor.RespecCount = respecs;
        ApplyAggregatedVocationAndTreeStats(actor, content);
        outbox.Add(new OutboundEnvelope(actor.EntityId, new SystemLogMessagePacket(0, $"Pontos redistribuídos por {goldPaid} ouro.")));
        EmitCharacterTreeSync(actor, content, outbox);
        SendInventorySync(actor, outbox);
        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new VitalsAndCooldownDeltaPacket(actor.EntityId, actor.Hp, actor.MaxHp, actor.PrimaryResource, actor.MaxPrimaryResource, null, 0, null, 0)));
    }

    private static void EmitCharacterTreeSync(
        LiveActorState actor,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var tree = actor.AssembledTree;
        if (tree is null)
            return;

        var spent = SixPathTreeEngine.ComputeSpentPoints(tree, actor.AllocatedTreeNodes);
        var maxPts = SixPathTreeEngine.ComputeMaxSkillPointsForLevel(actor.Level, content.TreeRules);
        var nextCost = SixPathTreeEngine.ComputeRespecGoldCost(actor.AllocatedTreeNodes.Count, actor.RespecCount, content.TreeRules);

        outbox.Add(new OutboundEnvelope(
            actor.EntityId,
            new CharacterTreeSyncPacket(
                actor.VocationId,
                tree.TreeSeed,
                spent,
                maxPts,
                actor.RespecCount,
                nextCost,
                tree.Paths.Select(p => p.VariantId).ToList(),
                actor.AllocatedTreeNodes.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                tree.VisibleBridgesById.Keys.OrderBy(id => id, StringComparer.Ordinal).ToList())));
    }
}
