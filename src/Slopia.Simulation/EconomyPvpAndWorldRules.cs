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
    ulong ExpiresAtTick);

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
        DeterministicRng rng)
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

        // 2. Sem Amuleto: 25% do ouro carregado + 50% dos itens na mochila + 10% de chance por slot equipado
        var droppedGold = currentGold > 0 ? (int)Math.Floor(currentGold * 0.25) : 0;
        var dropped = new List<OwnedItemStack>();
        var kept = new List<OwnedItemStack>();

        foreach (var item in currentItems)
        {
            var dropChance = item.EquippedSlot.HasValue ? 0.10 : 0.50;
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
