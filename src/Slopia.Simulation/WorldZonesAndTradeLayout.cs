using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record WorldTeleportLink(
    TileCoord Source,
    TileCoord Destination,
    string ShortLabel,
    string DestinationAnnouncement,
    string AccentHex);

public sealed record MerchantStallLayout(
    string NpcId,
    string DisplayName,
    string CategorySign,
    string CategoryColorHex,
    ushort OutfitId,
    TileCoord NpcPosition,
    IReadOnlyList<TileCoord> CounterTiles,
    IReadOnlyList<ushort> CounterShowcaseSpriteIds,
    IReadOnlyList<EquipmentSlotKind> AcceptedSlots);

/// <summary>
/// Definições compartilhadas entre Servidor e Cliente para:
/// - Portais de teleporte no Templo (Respawn) -> Arena de Treino e Área de Comércio (+ retorno ao Templo);
/// - Bonecos de Treino na Arena de Treino;
/// - Bancadas de Comércio separadas por categoria (Poções/Runas, Armas, Armaduras, Escudos, Joias/Amuletos)
///   com itens de vitrine visíveis sobre as bancadas e placas coloridas fáceis de identificar sem falar com o NPC.
/// </summary>
public static class WorldZonesAndTradeLayout
{
    public static readonly TileCoord TempleToTrainingPortal = new(-3, -2, 0);
    public static readonly TileCoord TempleToTradePortal = new(3, -2, 0);

    public static readonly TileCoord TrainingArrivalTile = new(60, 3, 0);
    public static readonly TileCoord TrainingReturnPortal = new(60, 5, 0);
    public static readonly TileCoord TrainingDummyPrimaryTile = new(60, -1, 0);
    public static readonly TileCoord TrainingDummySecondaryTile = new(62, -1, 0);

    public static readonly TileCoord TradeArrivalTile = new(-59, 4, 0);
    public static readonly TileCoord TradeReturnPortal = new(-59, 6, 0);
    public static readonly TileCoord TempleReturnArrivalTile = new(0, 1, 0);

    public static readonly IReadOnlyList<WorldTeleportLink> Teleports =
    [
        new(
            TempleToTrainingPortal,
            TrainingArrivalTile,
            "TREINO",
            "Teletransportado para a Arena de Treino (Bonecos de Treino).",
            "#4DD0E1"),
        new(
            TempleToTradePortal,
            TradeArrivalTile,
            "COMERCIO",
            "Teletransportado para a Area de Comercio (Lojas por Categoria).",
            "#FFD54F"),
        new(
            TrainingReturnPortal,
            TempleReturnArrivalTile,
            "TEMPLO",
            "Retornou ao Templo (Respawn Seguro).",
            "#81C784"),
        new(
            TradeReturnPortal,
            TempleReturnArrivalTile,
            "TEMPLO",
            "Retornou ao Templo (Respawn Seguro).",
            "#81C784")
    ];

    public static readonly IReadOnlyList<MerchantStallLayout> MerchantStalls =
    [
        new(
            NpcId: "npc_shop_potions",
            DisplayName: "Alquimista Lira",
            CategorySign: "POCOES & RUNAS",
            CategoryColorHex: "#4CE08A",
            OutfitId: 130,
            NpcPosition: new TileCoord(-69, -5, 0),
            CounterTiles: [new TileCoord(-70, -4, 0), new TileCoord(-69, -4, 0), new TileCoord(-68, -4, 0)],
            CounterShowcaseSpriteIds: [239, 238, 7643], // Poção Vida Grande, Mana Grande, Vida Extra Grande
            AcceptedSlots: [EquipmentSlotKind.Consumable]),
        new(
            NpcId: "npc_shop_weapons",
            DisplayName: "Ferreiro Kael",
            CategorySign: "ARMAS",
            CategoryColorHex: "#F05454",
            OutfitId: 131,
            NpcPosition: new TileCoord(-64, -5, 0),
            CounterTiles: [new TileCoord(-65, -4, 0), new TileCoord(-64, -4, 0), new TileCoord(-63, -4, 0)],
            CounterShowcaseSpriteIds: [3264, 3281, 3067], // Katana, Espada 2M, Cajado
            AcceptedSlots: [EquipmentSlotKind.MainHand]),
        new(
            NpcId: "npc_shop_armors",
            DisplayName: "Armoreira Freya",
            CategorySign: "ARMADURAS",
            CategoryColorHex: "#4DA6FF",
            OutfitId: 134,
            NpcPosition: new TileCoord(-59, -5, 0),
            CounterTiles: [new TileCoord(-60, -4, 0), new TileCoord(-59, -4, 0), new TileCoord(-58, -4, 0)],
            CounterShowcaseSpriteIds: [3351, 3360, 3557], // Elmo, Armadura, Calça
            AcceptedSlots: [EquipmentSlotKind.Helmet, EquipmentSlotKind.Armor, EquipmentSlotKind.Pants, EquipmentSlotKind.Boots]),
        new(
            NpcId: "npc_shop_shields",
            DisplayName: "Guardiao Torin",
            CategorySign: "ESCUDOS",
            CategoryColorHex: "#FFA94D",
            OutfitId: 132,
            NpcPosition: new TileCoord(-54, -5, 0),
            CounterTiles: [new TileCoord(-55, -4, 0), new TileCoord(-54, -4, 0), new TileCoord(-53, -4, 0)],
            CounterShowcaseSpriteIds: [3415, 3275, 3059], // Escudo, Kunai, Códice
            AcceptedSlots: [EquipmentSlotKind.OffHand]),
        new(
            NpcId: "npc_shop_accessories",
            DisplayName: "Joalheira Nyx",
            CategorySign: "JOIAS & AMULETOS",
            CategoryColorHex: "#E07BFF",
            OutfitId: 133,
            NpcPosition: new TileCoord(-49, -5, 0),
            CounterTiles: [new TileCoord(-50, -4, 0), new TileCoord(-49, -4, 0), new TileCoord(-48, -4, 0)],
            CounterShowcaseSpriteIds: [3004, 3057, 3005], // Anel, Amuleto, Anel
            AcceptedSlots: [EquipmentSlotKind.Ring1, EquipmentSlotKind.Ring2, EquipmentSlotKind.Amulet])
    ];

    public static bool TryGetTeleportAt(TileCoord tile, out WorldTeleportLink link)
    {
        for (var i = 0; i < Teleports.Count; i++)
        {
            if (Teleports[i].Source == tile)
            {
                link = Teleports[i];
                return true;
            }
        }
        link = null!;
        return false;
    }

    public static MerchantStallLayout? FindStallByNpcId(string npcId)
    {
        for (var i = 0; i < MerchantStalls.Count; i++)
        {
            if (string.Equals(MerchantStalls[i].NpcId, npcId, StringComparison.Ordinal))
                return MerchantStalls[i];
        }
        return null;
    }

    public static MerchantStallLayout? FindStallAtTile(TileCoord tile)
    {
        for (var i = 0; i < MerchantStalls.Count; i++)
        {
            var s = MerchantStalls[i];
            if (s.NpcPosition == tile ||
                (tile.Z == s.NpcPosition.Z && tile.X == s.NpcPosition.X && tile.Y == s.NpcPosition.Y - 1))
                return s;
            for (var c = 0; c < s.CounterTiles.Count; c++)
            {
                if (s.CounterTiles[c] == tile)
                    return s;
            }
        }
        return null;
    }

    public static bool TryGetCounterShowcaseSprite(TileCoord tile, out ushort spriteItemId, out MerchantStallLayout stall)
    {
        for (var i = 0; i < MerchantStalls.Count; i++)
        {
            var s = MerchantStalls[i];
            for (var c = 0; c < s.CounterTiles.Count; c++)
            {
                if (s.CounterTiles[c] == tile)
                {
                    spriteItemId = c < s.CounterShowcaseSpriteIds.Count ? s.CounterShowcaseSpriteIds[c] : (ushort)0;
                    stall = s;
                    return spriteItemId > 0;
                }
            }
        }
        spriteItemId = 0;
        stall = null!;
        return false;
    }

    public static List<ItemTemplateDefinition> GetStallItems(MerchantStallLayout stall, ImmutableWorldContent content)
    {
        return content.Items.Values
            .Where(it => !it.BossExclusive && stall.AcceptedSlots.Contains(it.Slot))
            .OrderBy(it => it.BaseGoldValue)
            .ThenBy(it => it.Id, StringComparer.Ordinal)
            .ToList();
    }
}
