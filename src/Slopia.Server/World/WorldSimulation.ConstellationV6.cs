using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.AI;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    public static int ComputeRespecGoldCost(int respecCount) =>
        200 + (Math.Max(0, respecCount) * 150);

    private void HandleToggleBindingVowLocked(ConnectedPlayer player, ToggleBindingVowIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível alterar Votos Vinculativos durante uma batalha.")));
            return;
        }

        var def = BuildBindingVowCatalog.GetRequired(intent.VowId);
        if (intent.Enable)
        {
            if (player.Record.ActiveBuildVows.Contains(intent.VowId))
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"O contrato [{def.Name}] já está ativo.")));
                return;
            }
            if (player.Record.ActiveBuildVows.Count >= BuildBindingVowCatalog.MaxActiveVowsPerPlayer)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Limite máximo de {BuildBindingVowCatalog.MaxActiveVowsPerPlayer} Votos Vinculativos ativos. Faça Respec em um NPC para trocar.")));
                return;
            }

            player.Record.ActiveBuildVows.Add(intent.VowId);
            var maxDeck = BuildBindingVowCatalog.ComputeMaxEquippedActiveSkills(player.Record.ActiveBuildVows);
            while (player.Record.EquippedActiveSkillIds.Count > maxDeck)
                player.Record.EquippedActiveSkillIds.RemoveAt(player.Record.EquippedActiveSkillIds.Count - 1);

            _database.SavePlayer(player.Record);
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[VOTO VINCULATIVO] [{def.Name}] selado! {def.RewardSummary}")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        }
        else
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Votos Vinculativos selados só podem ser removidos ou trocados via Respec em um NPC da cidade.")));
        }
    }

    private void HandleRespecSkillTreeLocked(ConnectedPlayer player, string npcId, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null || player.PendingDeath is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível fazer Respec durante combate ou morte.")));
            return;
        }

        var isTown = Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) == ZoneType.SafeTown;
        var nearNpc = _npcs.Values.Any(n =>
            (string.IsNullOrWhiteSpace(npcId) || n.Id.Equals(npcId, StringComparison.OrdinalIgnoreCase)) &&
            n.Z == player.Record.Z &&
            Math.Abs(n.X - player.Record.X) + Math.Abs(n.Y - player.Record.Y) <= 5);

        if (!isTown && !nearNpc)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Visite um NPC em uma Cidade Segura para realizar o Respec da Constelação.")));
            return;
        }

        var cost = ComputeRespecGoldCost(player.Record.RespecCount);
        if (player.Record.Gold < cost)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Respec custa {cost}g (você tem {player.Record.Gold}g).")));
            return;
        }

        var tree = GetPlayerClassTreeNodes(player);
        var byId = tree.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
        var refunded = 0;
        foreach (var nodeId in player.Record.UnlockedNodeIds)
        {
            if (nodeId.Equals("constellation_core", StringComparison.OrdinalIgnoreCase))
                continue;
            var rank = Math.Max(1, player.Record.SkillNodeRanks.GetValueOrDefault(nodeId, 1));
            var baseCost = byId.TryGetValue(nodeId, out var n) ? Math.Max(1, n.PointCost) : 1;
            refunded += baseCost + (rank - 1);
        }

        if (!_database.ExecuteAtomicRespec(player.Record, cost, refunded))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Falha ao concluir Respec atômico.")));
            return;
        }

        player.CachedUnifiedTreeNodes = null;
        player.CachedTreeWorldMods = null;

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[RESPEC CONCLUÍDO!] -{cost}g. +{refunded} ponto(s) devolvido(s), Votos Vinculativos limpos e Constelação reiniciada!")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private void HandleInspectGrimoireLocked(ConnectedPlayer viewer, string targetPlayerId, List<OutboundMessage> outbox)
    {
        if (!_players.TryGetValue(targetPlayerId, out var target))
        {
            outbox.Add(new OutboundMessage(viewer.Record.Id, new ErrorMessage("Jogador não encontrado para inspeção de Grimório.")));
            return;
        }

        var sameParty = viewer.PartyId is not null && viewer.PartyId == target.PartyId;
        var inSafeTown = Map.GetZoneType(viewer.Record.X, viewer.Record.Y, viewer.Record.Z) == ZoneType.SafeTown &&
                         Map.GetZoneType(target.Record.X, target.Record.Y, target.Record.Z) == ZoneType.SafeTown;
        var isSelf = viewer.Record.Id == target.Record.Id;

        if (!isSelf && !sameParty && !inSafeTown)
        {
            outbox.Add(new OutboundMessage(viewer.Record.Id, new ErrorMessage("Grimórios de outros jogadores só podem ser inspecionados em Cidades Seguras ou dentro do mesmo Grupo!")));
            return;
        }

        if (target.Record.Individuality is null)
            return;

        var birthName = _classes.GetRequired(target.Record.BirthClassId).Name;
        var specName = _classes.GetRequired(target.Record.SpecializedClassId).Name;
        outbox.Add(new OutboundMessage(viewer.Record.Id, new GrimoireInspectMessage(
            target.Record.Id,
            target.Record.Name,
            birthName,
            specName,
            target.Record.Individuality,
            [.. target.Record.ActiveBuildVows])));
    }

    private void CheckAndApplyAwakeningMilestonesLocked(ConnectedPlayer player, List<OutboundMessage>? outbox)
    {
        var innate = player.Record.Individuality;
        if (innate is null) return;

        var birth = _classes.GetRequired(player.Record.BirthClassId);
        var primaryStat = birth.PrimaryStats.FirstOrDefault();
        var chosenRoutes = string.Join("+", player.Record.UnlockedNodeIds
            .Where(id => id.StartsWith("r", StringComparison.OrdinalIgnoreCase))
            .Select(id => id.Split('_')[0])
            .Distinct()
            .Take(2));
        if (string.IsNullOrWhiteSpace(chosenRoutes)) chosenRoutes = "rota_0";

        // Pré-aquecimento nos níveis 27, 57 e 87 (0ms de lag ao atingir 30, 60 e 90!)
        int[] preGenPairs = [27, 57, 87];
        foreach (var preLv in preGenPairs)
        {
            var targetStage = preLv + 3;
            if (player.Record.Level >= preLv && !innate.PreGeneratedMilestones.ContainsKey(targetStage))
            {
                innate.PreGeneratedMilestones[targetStage] =
                    CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, targetStage, chosenRoutes, primaryStat);
                _aiDispatcher?.TryEnqueue(
                    new GenerateAwakeningMilestoneJob(player.Record.Id, innate, targetStage, chosenRoutes, primaryStat),
                    $"awaken_ms:{player.Record.Id}:{targetStage}");
            }
        }

        // Ativação instantânea nos marcos Nv. 30 / 60 / 90!
        int[] milestones = [30, 60, 90];
        foreach (var stage in milestones)
        {
            if (player.Record.Level >= stage && innate.AwakeningStage < stage)
            {
                var ms = innate.PreGeneratedMilestones.TryGetValue(stage, out var pre)
                    ? pre
                    : CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, stage, chosenRoutes, primaryStat);

                innate.AwakeningStage = stage;
                if (stage == 30) innate.DerivedTechnique = ms;
                else if (stage == 60) innate.AwakenedForm = ms;
                else if (stage == 90) innate.PersonalDomain = ms;

                _database.SavePlayer(player.Record);
                outbox?.Add(new OutboundMessage(player.Record.Id, new AwakeningProgressMessage($"Despertar Nv.{stage}", 100, $"[{ms.Name}] desperto! {ms.Description}", Completed: true)));
                outbox?.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[DESPERTAR Nv.{stage}!] {ms.Name}: {ms.Description}")));
            }
        }
    }

    private void TriggerAdaptiveApexOnRing3BridgeLocked(ConnectedPlayer player, SkillTreeNode unlockedBridge, List<OutboundMessage> outbox)
    {
        if (!unlockedBridge.IsBridgeNode || unlockedBridge.Ring != 3 || player.Record.Individuality is null)
            return;

        if (player.Record.UnlockedAdaptiveBridges.Contains(unlockedBridge.NodeId, StringComparer.OrdinalIgnoreCase))
            return;

        player.Record.UnlockedAdaptiveBridges.Add(unlockedBridge.NodeId);
        var currentTree = GetPlayerClassTreeNodes(player);
        var unlockedSet = new HashSet<string>(player.Record.UnlockedNodeIds, StringComparer.OrdinalIgnoreCase);
        var tuned = UnifiedRadialTreeBuilder.TuneAdaptiveApexForBridge(
            currentTree,
            unlockedBridge.NodeId,
            unlockedSet,
            player.Record.Individuality,
            _classes.GetRequired(player.Record.BirthClassId),
            _classes.GetRequired(player.Record.SpecializedClassId));

        if (tuned.Count > 0)
        {
            foreach (var node in tuned)
            {
                var idx = player.CustomTreeNodes.FindIndex(n => n.NodeId.Equals(node.NodeId, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) player.CustomTreeNodes[idx] = node;
                else player.CustomTreeNodes.Add(node);
            }
            _database.SavePlayerCustomTreeNodes(player.Record.Id, tuned);
            player.CachedUnifiedTreeNodes = null;
            player.CachedTreeWorldMods = null;
            _aiDispatcher?.TryEnqueue(
                new RefineAdaptiveApexJob(
                    player.Record.Id,
                    unlockedBridge.NodeId,
                    _classes.GetRequired(player.Record.BirthClassId),
                    _classes.GetRequired(player.Record.SpecializedClassId),
                    player.Record.Individuality,
                    tuned),
                $"apex:{player.Record.Id}:{unlockedBridge.NodeId}");
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[ÁRVORE VIVA!] Ao cruzar [{unlockedBridge.Skill.Name}], {tuned.Count} Ápice(s) dos Anéis 5–6 foram sintonizados sob medida!")));
        }
    }
}
