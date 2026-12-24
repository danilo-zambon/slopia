using System.Security.Cryptography;
using System.Text;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

/// <summary>
/// Identidade única sintetizada deterministicamente a partir das 2 Fontes de Poder + fragmentos modulares de dados + semente pessoal.
/// </summary>
public sealed record SynthesizedCharacterInnate(
    string SignatureHash,
    string PrimarySourceId,
    string SecondarySourceId,
    string CoreFragmentId,
    string TriggerFragmentId,
    string PayoffFragmentId,
    PowerGrade HighestGrade,
    PhenomenonKind PrimaryPhenomenon,
    PhenomenonKind SecondaryPhenomenon,
    int MaxStacks,
    byte AwakeningStage, // 1, 30, 60 ou 90
    SkillVisualSpec PersonalizedAura);

public enum PvpRevealStage : byte
{
    Hidden = 0,          // Exibe "???" ao adversário
    PhenomenonKnown = 1, // Adversário viu o fenômeno elemental/conceitual
    TriggerKnown = 2,    // Adversário observou o gatilho/condição
    FullyRevealed = 3    // Nome, essência e payoff revelados
}

public sealed record AggregatedConstellationStats(
    int SpentPoints,
    int BonusMaxHp,
    int BonusMaxResource,
    int BonusAttackPower,
    IReadOnlyList<string> GrantedSkillIds);

/// <summary>
/// Motor determinístico puro de Personalização Extrema (Fase 4):
/// - Sintetiza Individualidades Únicas combinando Fontes Duplas + fragmentos declarativos ponderados por raridade;
/// - Governa evolução de Despertar (Nv. 1 / 30 / 60 / 90);
/// - Valida desbloqueio e Respec atômico da Constelação Radial carregada de dados;
/// - Controla revelação tática progressiva ("???") em PvP e busca de Ressonância Cooperativa no mapa.
/// </summary>
public static class CharacterCustomizationEngine
{
    public static byte ComputeAwakeningStageForLevel(int level) => level switch
    {
        >= 90 => 90,
        >= 60 => 60,
        >= 30 => 30,
        _ => 1
    };

    public static SynthesizedCharacterInnate SynthesizeInnate(
        string primarySourceId,
        string secondarySourceId,
        string characterSalt,
        int characterLevel,
        ImmutableWorldContent content)
    {
        if (string.Equals(primarySourceId, secondarySourceId, StringComparison.Ordinal))
            throw new ArgumentException("As duas Fontes de Poder devem ser distintas.");

        var seedBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{primarySourceId}|{secondarySourceId}|{characterSalt}"));
        var rngSeed = BitConverter.ToUInt64(seedBytes, 0);
        var visualSalt = BitConverter.ToInt32(seedBytes, 8);
        var sigHex = Convert.ToHexStringLower(seedBytes)[..16];
        var rng = new DeterministicRng(rngSeed);

        var cores = content.InnateFragments.Values.Where(f => f.Slot == InnateFragmentSlot.CoreEssence).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
        var triggers = content.InnateFragments.Values.Where(f => f.Slot == InnateFragmentSlot.TriggerRule).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
        var payoffs = content.InnateFragments.Values.Where(f => f.Slot == InnateFragmentSlot.PayoffMutation).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();

        if (cores.Count == 0 || triggers.Count == 0 || payoffs.Count == 0)
            throw new InvalidOperationException("Catálogo data/customization/innate_fragments.json deve conter fragmentos nos 3 slots.");

        var core = PickWeighted(cores, rng);
        var trigger = PickWeighted(triggers, rng);
        var payoff = PickWeighted(payoffs, rng);

        var highestGrade = (PowerGrade)Math.Max((byte)core.Grade, Math.Max((byte)trigger.Grade, (byte)payoff.Grade));
        var secondPhenom = payoff.Phenomenon != core.Phenomenon ? payoff.Phenomenon : trigger.Phenomenon;
        var maxStacks = Math.Clamp(core.BaseMaxStacks + (rng.NextInt(0, 3)), 3, 8);

        var aura = new SkillVisualSpec(
            core.AuraVisual.Archetype,
            core.AuraVisual.PrimaryColorHex,
            payoff.AuraVisual.SecondaryColorHex,
            trigger.AuraVisual.AccentColorHex,
            unchecked(core.AuraVisual.Seed ^ visualSalt),
            core.AuraVisual.FrameCount,
            core.AuraVisual.Scale);

        return new SynthesizedCharacterInnate(
            SignatureHash: sigHex,
            PrimarySourceId: primarySourceId,
            SecondarySourceId: secondarySourceId,
            CoreFragmentId: core.Id,
            TriggerFragmentId: trigger.Id,
            PayoffFragmentId: payoff.Id,
            HighestGrade: highestGrade,
            PrimaryPhenomenon: core.Phenomenon,
            SecondaryPhenomenon: secondPhenom,
            MaxStacks: maxStacks,
            AwakeningStage: ComputeAwakeningStageForLevel(characterLevel),
            PersonalizedAura: aura);
    }

    public static bool TryUnlockConstellationNode(
        string targetNodeId,
        int characterLevel,
        string primarySourceId,
        string secondarySourceId,
        int availableSkillPoints,
        ISet<string> unlockedNodeIds,
        ImmutableWorldContent content,
        out byte pointsSpent,
        out string? failureReason)
    {
        pointsSpent = 0;
        failureReason = null;

        if (!content.ConstellationNodes.TryGetValue(targetNodeId, out var node))
        {
            failureReason = "Nó inexistente na Constelação.";
            return false;
        }

        if (unlockedNodeIds.Contains(targetNodeId))
        {
            failureReason = "Nó já desbloqueado.";
            return false;
        }

        if (characterLevel < node.RequiredLevel)
        {
            failureReason = $"Requer nível {node.RequiredLevel}.";
            return false;
        }

        var awakening = ComputeAwakeningStageForLevel(characterLevel);
        if (awakening < node.RequiredAwakeningStage)
        {
            failureReason = $"Requer estágio de Despertar {node.RequiredAwakeningStage}.";
            return false;
        }

        // Nós vinculados a uma Fonte exigem que o personagem possua aquela Fonte como Primária ou Secundária
        if (node.PowerSourceId is not null &&
            !string.Equals(node.PowerSourceId, primarySourceId, StringComparison.Ordinal) &&
            !string.Equals(node.PowerSourceId, secondarySourceId, StringComparison.Ordinal))
        {
            failureReason = "Nó pertence a uma Fonte de Poder não despertada pelo personagem.";
            return false;
        }

        if (node.ParentNodeIds.Count > 0 && !node.ParentNodeIds.Any(unlockedNodeIds.Contains))
        {
            failureReason = "Exige ao menos um nó pai conectado desbloqueado.";
            return false;
        }

        if (availableSkillPoints < node.PointCost)
        {
            failureReason = $"Pontos insuficientes ({availableSkillPoints}/{node.PointCost}).";
            return false;
        }

        unlockedNodeIds.Add(targetNodeId);
        pointsSpent = node.PointCost;
        return true;
    }

    public static int RespecConstellation(ISet<string> unlockedNodeIds, ImmutableWorldContent content)
    {
        var refunded = 0;
        foreach (var id in unlockedNodeIds.ToList())
        {
            if (content.ConstellationNodes.TryGetValue(id, out var node))
            {
                if (node.Ring == 0 && node.PointCost == 0)
                    continue; // Mantém o centro gratuito Anel 0
                refunded += node.PointCost;
            }
            unlockedNodeIds.Remove(id);
        }
        return refunded;
    }

    public static AggregatedConstellationStats ComputeConstellationBonuses(
        IReadOnlyCollection<string> unlockedNodeIds,
        ImmutableWorldContent content)
    {
        var spent = 0;
        var hp = 0;
        var res = 0;
        var atk = 0;
        var skills = new List<string>();

        foreach (var id in unlockedNodeIds)
        {
            if (!content.ConstellationNodes.TryGetValue(id, out var node))
                continue;

            spent += node.PointCost;
            hp += node.BonusMaxHp;
            res += node.BonusMaxResource;
            atk += node.BonusAttackPower;
            if (!string.IsNullOrWhiteSpace(node.GrantedSkillId))
                skills.Add(node.GrantedSkillId);
        }

        return new AggregatedConstellationStats(spent, hp, res, atk, skills);
    }

    public static PhenomenonResonanceRuleDefinition? LookupResonance(
        PhenomenonKind first,
        PhenomenonKind second,
        ImmutableWorldContent content)
    {
        foreach (var rule in content.PhenomenonResonances)
        {
            if ((rule.FirstPhenomenon == first && rule.SecondPhenomenon == second) ||
                (rule.FirstPhenomenon == second && rule.SecondPhenomenon == first))
            {
                return rule;
            }
        }
        return null;
    }

    public static string FormatInnateForPvpObserver(
        SynthesizedCharacterInnate innate,
        PvpRevealStage revealStage,
        bool hasExposingBindingVow,
        GlossaryCatalog glossary)
    {
        var effectiveStage = hasExposingBindingVow ? PvpRevealStage.FullyRevealed : revealStage;
        return effectiveStage switch
        {
            PvpRevealStage.Hidden => "???",
            PvpRevealStage.PhenomenonKnown => $"??? [{innate.PrimaryPhenomenon}]",
            PvpRevealStage.TriggerKnown =>
                $"??? [{innate.PrimaryPhenomenon} | {glossary.Resolve($"innate.{innate.TriggerFragmentId}.name")}]",
            _ =>
                $"{glossary.Resolve($"innate.{innate.CoreFragmentId}.name")} — {glossary.Resolve($"innate.{innate.PayoffFragmentId}.name")}"
        };
    }

    private static InnateFragmentDefinition PickWeighted(IReadOnlyList<InnateFragmentDefinition> list, DeterministicRng rng)
    {
        var total = list.Sum(i => i.RarityWeight);
        var roll = rng.NextDouble01() * total;
        var acc = 0.0;
        foreach (var item in list)
        {
            acc += item.RarityWeight;
            if (roll <= acc)
                return item;
        }
        return list[^1];
    }
}
