using Slopia.Core.Models;

namespace Slopia.Core.Economy;

public sealed record PriceBreakdown(
    int BasePrice,
    double SupplyDemandFactor,
    double RegionalEventFactor,
    double ReputationFactor,
    double HaggleFactor,
    int FinalBuyPrice,
    int FinalSellPrice,
    string Summary);

/// <summary>
/// Motor econômico 100% determinístico do Slopia.
/// Fórmula obrigatória: Preço = PreçoBase * FatorOfertaDemanda * FatorEventoRegional * FatorReputacao * FatorPechinchaLimitada.
/// A IA local NUNCA define preços arbitrários: o máximo que uma ação whitelisted ("small_discount")
/// concede é -10% controlado matematicamente pelo servidor.
/// </summary>
public static class EconomyEngine
{
    public const int RefuseServiceReputationThreshold = -50;
    public const double MaxHaggleDiscountFraction = 0.10; // ±10% máximo (regra de 03-game-design.md)

    public static bool IsServiceRefused(int reputation) => reputation <= RefuseServiceReputationThreshold;

    public static double CalculateSupplyDemandFactor(int currentStock, int targetStock)
    {
        var safeTarget = Math.Max(1, targetStock);
        var safeStock = Math.Max(0, currentStock);
        var deficitRatio = (safeTarget - safeStock) / (double)safeTarget;
        // Estoque baixo -> preço sobe até +55%; excesso de estoque -> cai até -25%
        return Math.Clamp(1.0 + (deficitRatio * 0.45), 0.75, 1.55);
    }

    public static double CalculateRegionalEventFactor(
        WorldEventType activeEvent,
        bool isCombatSupplyOrWeapon,
        bool playerHasDefenderBonus)
    {
        var factor = 1.0;

        if (activeEvent == WorldEventType.TownInvasion)
        {
            // Durante Invasão de Cidade: poções/armas sobem +35% (+20% demais itens)
            factor *= isCombatSupplyOrWeapon ? 1.35 : 1.20;
        }
        else if (activeEvent == WorldEventType.MeteorFall)
        {
            // Expedições ao Meteoro aumentam demanda em +15%
            factor *= 1.15;
        }
        else if (activeEvent == WorldEventType.NpcInDistress)
        {
            // Rota comercial ameaçada eleva preços em +10%
            factor *= 1.10;
        }

        // Defensores da vila / heróis que salvaram o NPC recebem -20% nos preços locais!
        if (playerHasDefenderBonus)
        {
            factor *= 0.80;
        }

        return Math.Clamp(factor, 0.70, 1.60);
    }

    public static double CalculateReputationFactor(int reputation)
    {
        var clamped = Math.Clamp(reputation, -100, 100);
        // Rep +100 => 0.85 (-15% desconto); Rep 0 => 1.00; Rep -100 => 1.25 (+25% sobrecarga)
        var factor = clamped >= 0
            ? 1.0 - (clamped * 0.0015)
            : 1.0 + (Math.Abs(clamped) * 0.0025);
        return Math.Clamp(factor, 0.85, 1.25);
    }

    public static PriceBreakdown CalculatePrice(
        int basePrice,
        int currentStock,
        int targetStock,
        WorldEventType activeEvent,
        bool isCombatSupplyOrWeapon,
        int reputation,
        bool playerHasDefenderBonus,
        bool hasSmallHaggleDiscount)
    {
        var safeBase = Math.Max(5, basePrice);
        var supplyFactor = CalculateSupplyDemandFactor(currentStock, targetStock);
        var eventFactor = CalculateRegionalEventFactor(activeEvent, isCombatSupplyOrWeapon, playerHasDefenderBonus);
        var repFactor = CalculateReputationFactor(reputation);
        var haggleFactor = hasSmallHaggleDiscount ? (1.0 - MaxHaggleDiscountFraction) : 1.0;

        var rawBuy = safeBase * supplyFactor * eventFactor * repFactor * haggleFactor;
        var finalBuy = Math.Max(2, (int)Math.Round(rawBuy));

        // Preço de venda ao NPC é sempre estritamente menor que o de compra (zero exploit de arbitragem!)
        var repSellMult = Math.Clamp(1.0 + (Math.Clamp(reputation, -100, 100) * 0.001), 0.85, 1.10);
        var rawSell = safeBase * 0.45 * repSellMult;
        var finalSell = Math.Clamp((int)Math.Round(rawSell), 1, Math.Max(1, finalBuy - 1));

        var parts = new List<string>
        {
            $"Oferta:{supplyFactor:F2}x",
            $"Evento:{eventFactor:F2}x",
            $"Rep:{repFactor:F2}x"
        };
        if (hasSmallHaggleDiscount)
            parts.Add("Pechincha:-10%");
        if (playerHasDefenderBonus)
            parts.Add("Defensor:-20%");

        return new PriceBreakdown(
            safeBase,
            supplyFactor,
            eventFactor,
            repFactor,
            haggleFactor,
            finalBuy,
            finalSell,
            string.Join(" | ", parts));
    }

    public static int EstimateItemBasePrice(ItemInstance item)
    {
        if (item.BasePrice > 0)
            return item.BasePrice;

        if (item.ProtectsEquipmentOnPvpDeath)
            return 500;

        var rarityMult = item.Rarity switch
        {
            ItemRarity.Comum => 1.0,
            ItemRarity.Incomum => 2.0,
            ItemRarity.Raro => 4.0,
            ItemRarity.Epico => 8.0,
            ItemRarity.Lendario => 16.0,
            ItemRarity.Mitico => 30.0,
            _ => 1.0
        };

        var statWeight = item.BonusAtk + item.BonusDef + item.BonusMatk + item.BonusMdef +
                         (item.BonusHp / 5) + (item.BonusMp / 4) +
                         (item.BonusStats.Str + item.BonusStats.Vit + item.BonusStats.Mag +
                          item.BonusStats.Spr + item.BonusStats.Dex + item.BonusStats.Lck) * 2;

        return Math.Max(12, (int)Math.Round((20 + item.RequiredLevel * 8 + statWeight * 2) * rarityMult));
    }

    public static string GetReputationLabelPtBr(int reputation) => reputation switch
    {
        >= 60 => "Venerado",
        >= 25 => "Aliado",
        >= 5 => "Amigavel",
        > -15 => "Neutro",
        > -50 => "Desconfiado",
        _ => "Hostil"
    };
}
