using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record OwnedItemStack(
    string InstanceId,
    string TemplateId,
    int Quantity,
    EquipmentSlotKind? EquippedSlot);

public sealed record WorldCorpseContainer(
    string CorpseId,
    string VictimCharacterId,
    string? KillerCharacterId,
    TileCoord Position,
    int DroppedGold,
    IReadOnlyList<OwnedItemStack> DroppedItems,
    ulong PriorityLootUntilTick,
    ulong ExpiresAtTick,
    ushort SpriteItemId = 2886,
    string OwnerNameOrKey = "",
    string? KillerPartyId = null);

public sealed record PvpDeathDropResult(
    bool AmuletConsumedAndProtectedAll,
    string? ConsumedAmuletInstanceId,
    int DroppedGold,
    IReadOnlyList<OwnedItemStack> DroppedItems,
    IReadOnlyList<OwnedItemStack> SurvivingItems);

/// <summary>
/// Motor determinístico de Economia Anti-Arbitragem, Morte PvP Estilo Tibia (Combat Lock 30s + Amuleto + Corpse Container)
/// e Validador BFS 3D de Acessibilidade Multi-Andar (Z = -3..+2).
/// </summary>
public static class EconomyPvpAndWorldRules
{
    public const ushort PvpCombatLockTicks = 600; // 30 segundos a 20 Hz
    public const ushort KillerLootPriorityTicks = 200; // 10 segundos de prioridade
    public const ushort CorpseExpirationTicks = 6000; // 5 minutos

    public static (int BuyPrice, int SellPrice) QuoteNpcItemPrices(
        int baseGoldValue,
        int currentStock,
        int targetStock,
        int playerReputation)
    {
        var safeBase = Math.Max(2, baseGoldValue);
        var safeTarget = Math.Max(1, targetStock);

        // Escassez encarece até +45%; excesso barateia até -25%
        var scarcityRatio = Math.Clamp((double)(safeTarget - currentStock) / safeTarget, -0.50, 0.90);
        var supplyDemandFactor = 1.0 + (scarcityRatio * 0.50);

        // Reputação (-100..+100) ajusta compra em até ±12%
        var repClamped = Math.Clamp(playerReputation, -100, 100);
        var buyRepFactor = 1.0 - (repClamped * 0.0012);
        var sellRepFactor = 1.0 + (repClamped * 0.0008);

        var buyPrice = Math.Max(2, (int)Math.Ceiling(safeBase * supplyDemandFactor * buyRepFactor));
        var rawSell = (int)Math.Floor(safeBase * 0.45 * supplyDemandFactor * sellRepFactor);

        // Invariante anti-arbitragem: venda ao NPC JAMAIS pode igualar ou superar o preço de compra!
        var sellPrice = Math.Clamp(rawSell, 1, Math.Max(1, buyPrice - 1));
        return (buyPrice, sellPrice);
    }

    public static PvpDeathDropResult ComputeTibiaStylePvpDrops(
        IReadOnlyList<OwnedItemStack> currentItems,
        int currentGold,
        IReadOnlyDictionary<string, ItemTemplateDefinition> itemCatalog,
        DeterministicRng rng) =>
        ComputeTibiaStyleDeathDrops(currentItems, currentGold, itemCatalog, rng, backpackDropChance: 0.50, equippedDropChance: 0.10, goldLossRatio: 0.25);

    /// <summary>
    /// Penalidade agravada para Assassino Recorrente (SerialAggressor / Caveira Vermelha):
    /// perde 100% do ouro, mochila e equipamentos equipados, ignorando Amuleto de Proteção!
    /// </summary>
    public static PvpDeathDropResult ComputeSerialAggressorFullDrops(
        IReadOnlyList<OwnedItemStack> currentItems,
        int currentGold)
    {
        var allDropped = currentItems.Select(i => i with { EquippedSlot = null }).ToList();
        return new PvpDeathDropResult(
            AmuletConsumedAndProtectedAll: false,
            ConsumedAmuletInstanceId: null,
            DroppedGold: Math.Max(0, currentGold),
            DroppedItems: allDropped,
            SurvivingItems: []);
    }

    public static PvpDeathDropResult ComputeTibiaStyleDeathDrops(
        IReadOnlyList<OwnedItemStack> currentItems,
        int currentGold,
        IReadOnlyDictionary<string, ItemTemplateDefinition> itemCatalog,
        DeterministicRng rng,
        double backpackDropChance,
        double equippedDropChance,
        double goldLossRatio)
    {
        // 1. Verifica Amuleto de Proteção equipado no slot Amulet (estilo Amulet of Loss)
        var protectionAmulet = currentItems.FirstOrDefault(i =>
            i.EquippedSlot == EquipmentSlotKind.Amulet &&
            itemCatalog.TryGetValue(i.TemplateId, out var tmpl) &&
            tmpl.ProtectsDropsOnDeath);

        if (protectionAmulet is not null)
        {
            var surviving = currentItems.Where(i => i.InstanceId != protectionAmulet.InstanceId).ToList();
            return new PvpDeathDropResult(
                AmuletConsumedAndProtectedAll: true,
                ConsumedAmuletInstanceId: protectionAmulet.InstanceId,
                DroppedGold: 0,
                DroppedItems: [],
                SurvivingItems: surviving);
        }

        // 2. Sem Amuleto: perde fração do ouro carregado + chance configurável na mochila e nos slots equipados
        var droppedGold = currentGold > 0 ? (int)Math.Floor(currentGold * Math.Clamp(goldLossRatio, 0.0, 1.0)) : 0;
        var dropped = new List<OwnedItemStack>();
        var kept = new List<OwnedItemStack>();

        foreach (var item in currentItems)
        {
            var dropChance = item.EquippedSlot.HasValue ? equippedDropChance : backpackDropChance;
            if (rng.NextDouble01() < dropChance)
                dropped.Add(item with { EquippedSlot = null });
            else
                kept.Add(item);
        }

        return new PvpDeathDropResult(
            AmuletConsumedAndProtectedAll: false,
            ConsumedAmuletInstanceId: null,
            DroppedGold: droppedGold,
            DroppedItems: dropped,
            SurvivingItems: kept);
    }

    public static int CalculateMaxCapacityOz(int level, int might, CombatRulesDefinition rules) =>
        Math.Max(50, rules.BaseCapacityOz + (Math.Max(0, level - 1) * rules.CapacityPerLevelOz) + (Math.Max(0, might) * rules.CapacityPerMightOz));

    public static int CalculateCarriedWeightOz(
        IReadOnlyList<OwnedItemStack> items,
        IReadOnlyDictionary<string, ItemTemplateDefinition> itemCatalog)
    {
        var total = 0;
        foreach (var stack in items)
        {
            var unitOz = itemCatalog.TryGetValue(stack.TemplateId, out var tmpl) ? Math.Max(1, tmpl.WeightOz) : 10;
            total += unitOz * Math.Max(1, stack.Quantity);
        }
        return total;
    }

    public static (int GoldDropped, List<OwnedItemStack> ItemsDropped) RollMonsterLoot(
        MonsterTemplateDefinition monster,
        DeterministicRng rng,
        Func<string> allocateInstanceId)
    {
        var gold = monster.MaxGoldDrop > 0
            ? rng.NextInt(Math.Max(0, monster.MinGoldDrop), monster.MaxGoldDrop + 1)
            : 0;

        var items = new List<OwnedItemStack>();
        if (monster.LootTable is not null)
        {
            foreach (var entry in monster.LootTable)
            {
                if (rng.NextDouble01() <= entry.DropChance)
                {
                    var qty = entry.MaxQuantity > entry.MinQuantity
                        ? rng.NextInt(entry.MinQuantity, entry.MaxQuantity + 1)
                        : Math.Max(1, entry.MinQuantity);
                    items.Add(new OwnedItemStack(allocateInstanceId(), entry.ItemTemplateId, qty, null));
                }
            }
        }

        return (gold, items);
    }

    public static (int NewLevel, long NewXp, long XpLost) ApplyDeathExperiencePenalty(
        int currentLevel,
        long currentXp,
        double lossPercent,
        bool hadProtectionAmulet,
        Func<int, long> xpForNextLevel)
    {
        var safeLevel = Math.Max(1, currentLevel);
        var safeXp = Math.Max(0L, currentXp);

        // Soma XP acumulada total desde o Nível 1
        long cumulativeXp = safeXp;
        for (var lvl = 1; lvl < safeLevel; lvl++)
            cumulativeXp += xpForNextLevel(lvl);

        if (cumulativeXp <= 0 || lossPercent <= 0)
            return (safeLevel, safeXp, 0L);

        var effectiveLossPct = hadProtectionAmulet ? lossPercent * 0.50 : lossPercent;
        var lost = Math.Max(1L, (long)Math.Round(cumulativeXp * Math.Clamp(effectiveLossPct, 0.0, 0.50)));
        var remaining = Math.Max(0L, cumulativeXp - lost);

        var rebuiltLevel = 1;
        while (rebuiltLevel < 100 && remaining >= xpForNextLevel(rebuiltLevel))
        {
            remaining -= xpForNextLevel(rebuiltLevel);
            rebuiltLevel++;
        }

        return (rebuiltLevel, remaining, cumulativeXp - ( cumulativeXp - lost ));
    }

    /// <summary>
    /// Valida por busca em largura 3D (BFS com transições StairsDown/StairsUp) que todos os destinos
    /// de caça/masmorra nos 6 andares (Z = -3..+2) são alcançáveis a pé a partir da origem.
    /// </summary>
    public static bool AreAllTargetsReachable3D(
        WorldGrid3D grid,
        TileCoord origin,
        IReadOnlyList<TileCoord> targets,
        int searchBoundRadius = 64)
    {
        if (targets.Count == 0)
            return true;

        var remaining = targets.ToHashSet();
        remaining.Remove(origin);
        if (remaining.Count == 0)
            return true;

        var visited = new HashSet<TileCoord> { origin };
        var queue = new Queue<TileCoord>();
        queue.Enqueue(origin);

        (int Dx, int Dy)[] dirs = [(0, -1), (1, 0), (0, 1), (-1, 0), (1, -1), (1, 1), (-1, 1), (-1, -1)];

        while (queue.Count > 0 && remaining.Count > 0)
        {
            var cur = queue.Dequeue();

            foreach (var (dx, dy) in dirs)
            {
                var next = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
                if (Math.Abs(next.X - origin.X) > searchBoundRadius || Math.Abs(next.Y - origin.Y) > searchBoundRadius)
                    continue;

                if (!grid.IsWalkableTerrain(next) || !visited.Add(next))
                    continue;

                remaining.Remove(next);
                queue.Enqueue(next);

                var terrain = grid.GetTerrain(next);
                if (terrain == TerrainTileKind.StairsDown && next.Z > WorldGrid3D.MinZ)
                {
                    var landing = new TileCoord(next.X, next.Y + 1, (sbyte)(next.Z - 1));
                    if (grid.IsWalkableTerrain(landing) && visited.Add(landing))
                    {
                        remaining.Remove(landing);
                        queue.Enqueue(landing);
                    }
                }
                else if (terrain == TerrainTileKind.StairsUp && next.Z < WorldGrid3D.MaxZ)
                {
                    var landing = new TileCoord(next.X, next.Y + 1, (sbyte)(next.Z + 1));
                    if (grid.IsWalkableTerrain(landing) && visited.Add(landing))
                    {
                        remaining.Remove(landing);
                        queue.Enqueue(landing);
                    }
                }
            }
        }

        return remaining.Count == 0;
    }
}
