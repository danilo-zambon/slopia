using System.Text.Json.Serialization;
using Slopia.Core.Effects;
using Slopia.Core.Sprites;

namespace Slopia.Core.Models;

/// <summary>
/// Os 9 slots exatos de equipamento do jogador:
/// 2 mãos + capacete + armadura + calça + bota + 2 anéis + 1 amuleto.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentSlot : byte
{
    MainHand = 0,
    OffHand = 1,
    Helmet = 2,
    Armor = 3,
    Pants = 4,
    Boots = 5,
    Ring1 = 6,
    Ring2 = 7,
    Amulet = 8
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HandRule : byte
{
    None = 0,
    OneHanded = 1,
    TwoHanded = 2,
    OffHandOnly = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemRarity : byte
{
    Comum = 0,
    Incomum = 1,
    Raro = 2,
    Epico = 3,
    Lendario = 4,
    Mitico = 5
}

public sealed class ItemInstance
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = string.Empty;
    public EquipmentSlot Slot { get; init; }
    public HandRule HandRule { get; init; } = HandRule.None;
    public ItemRarity Rarity { get; init; } = ItemRarity.Comum;
    public int RequiredLevel { get; init; } = 1;

    public int BonusAtk { get; init; }
    public int BonusDef { get; init; }
    public int BonusMatk { get; init; }
    public int BonusMdef { get; init; }
    public int BonusHp { get; init; }
    public int BonusMp { get; init; }

    public PrimaryStats BonusStats { get; init; } = new(0, 0, 0, 0, 0, 0);

    /// <summary>
    /// Efeito/skill (ativa ou passiva) na Effect DSL v1 associado ao item (Raro+).
    /// </summary>
    public SkillDefinition? GrantedSkill { get; init; }

    public bool IsIdentified { get; set; } = true;
    public bool IsConsumable { get; init; }
    public int RestoreHp { get; init; }
    public int RestoreMp { get; init; }
    public bool CleanseDebuffs { get; init; }
    public int BombDamage { get; init; }
    public ElementType BombElement { get; init; } = ElementType.Fire;
    public bool IsMaterial { get; init; }
    public int UpgradeLevel { get; set; }
    public string? EnchantmentName { get; set; }

    /// <summary>
    /// Amuleto de Proteção (estilo Amulet of Loss do Tibia): consumido ao morrer em Zona PvP Aberta
    /// para impedir que qualquer item equipado nos 9 slots seja dropado no Corpse Container.
    /// </summary>
    public bool ProtectsEquipmentOnPvpDeath { get; init; }

    public int BasePrice { get; init; }

    /// <summary>
    /// Planta de sprite do item, analisada automaticamente pela IA de Coerência de Sprites ao ser gerada.
    /// </summary>
    public GameSpriteBlueprint? Sprite { get; set; }
}

public sealed class EquipmentLoadout
{
    public Dictionary<EquipmentSlot, ItemInstance> Equipped { get; init; } = [];

    public (int Atk, int Def, int Matk, int Mdef, int Hp, int Mp, PrimaryStats Stats, List<SkillDefinition> Skills) AggregateBonuses()
    {
        int atk = 0, def = 0, matk = 0, mdef = 0, hp = 0, mp = 0;
        int str = 0, vit = 0, mag = 0, spr = 0, dex = 0, lck = 0;
        var skills = new List<SkillDefinition>();

        foreach (var item in Equipped.Values)
        {
            var upgMult = 1.0 + (Math.Clamp(item.UpgradeLevel, 0, 10) * 0.12);
            atk += (int)Math.Round(item.BonusAtk * upgMult) + (item.Slot == EquipmentSlot.MainHand ? item.UpgradeLevel : 0);
            def += (int)Math.Round(item.BonusDef * upgMult) + (item.Slot is EquipmentSlot.Armor or EquipmentSlot.OffHand ? item.UpgradeLevel : 0);
            matk += (int)Math.Round(item.BonusMatk * upgMult) + (item.Slot == EquipmentSlot.MainHand && item.BonusMatk > 0 ? item.UpgradeLevel : 0);
            mdef += (int)Math.Round(item.BonusMdef * upgMult);
            hp += (int)Math.Round(item.BonusHp * upgMult);
            mp += (int)Math.Round(item.BonusMp * upgMult);
            str += item.BonusStats.Str;
            vit += item.BonusStats.Vit;
            mag += item.BonusStats.Mag;
            spr += item.BonusStats.Spr;
            dex += item.BonusStats.Dex;
            lck += item.BonusStats.Lck;

            if (item.IsIdentified && item.GrantedSkill is not null)
            {
                skills.Add(item.GrantedSkill);
            }
        }

        // Bônus leve de Dual-Wield quando ambas as mãos têm armas 1H
        if (Equipped.TryGetValue(EquipmentSlot.MainHand, out var mh) &&
            Equipped.TryGetValue(EquipmentSlot.OffHand, out var oh) &&
            mh.HandRule == HandRule.OneHanded &&
            oh.HandRule == HandRule.OneHanded)
        {
            dex += 2;
        }

        return (atk, def, matk, mdef, hp, mp, new PrimaryStats(str, vit, mag, spr, dex, lck), skills);
    }

    /// <summary>
    /// Equipa um item respeitando as regras das 2 mãos (1H/2H/Escudo/Dual-Wield) e dos 2 anéis.
    /// Retorna os itens que foram desequipados (e devem voltar à mochila).
    /// </summary>
    public (bool Success, string? Error, List<ItemInstance> Unequipped) TryEquip(ItemInstance item, int playerLevel, EquipmentSlot? preferredSlot = null)
    {
        var unequipped = new List<ItemInstance>();

        if (item.IsConsumable)
            return (false, "Itens consumíveis devem ser usados, não equipados.", unequipped);

        if (!item.IsIdentified)
            return (false, "Este item ainda precisa ser identificado antes de ser equipado.", unequipped);

        if (playerLevel < item.RequiredLevel)
            return (false, $"Nível insuficiente! Requer nível {item.RequiredLevel}.", unequipped);

        var targetSlot = ResolveTargetSlot(item, preferredSlot);
        if (targetSlot is null)
            return (false, "Slot incompatível com este item.", unequipped);

        var slot = targetSlot.Value;

        if (slot == EquipmentSlot.MainHand)
        {
            if (Equipped.Remove(EquipmentSlot.MainHand, out var oldMain))
                unequipped.Add(oldMain);

            // Arma 2H ocupa ambas as mãos -> remove OffHand
            if (item.HandRule == HandRule.TwoHanded && Equipped.Remove(EquipmentSlot.OffHand, out var oldOff))
                unequipped.Add(oldOff);

            Equipped[EquipmentSlot.MainHand] = item;
            return (true, null, unequipped);
        }

        if (slot == EquipmentSlot.OffHand)
        {
            // Se está usando arma 2H na mão principal, desequipa a arma 2H
            if (Equipped.TryGetValue(EquipmentSlot.MainHand, out var main) && main.HandRule == HandRule.TwoHanded)
            {
                Equipped.Remove(EquipmentSlot.MainHand);
                unequipped.Add(main);
            }

            if (Equipped.Remove(EquipmentSlot.OffHand, out var oldOff))
                unequipped.Add(oldOff);

            Equipped[EquipmentSlot.OffHand] = item;
            return (true, null, unequipped);
        }

        if (Equipped.Remove(slot, out var previous))
            unequipped.Add(previous);

        Equipped[slot] = item;
        return (true, null, unequipped);
    }

    private EquipmentSlot? ResolveTargetSlot(ItemInstance item, EquipmentSlot? preferredSlot)
    {
        if (item.Slot is EquipmentSlot.Ring1 or EquipmentSlot.Ring2)
        {
            if (preferredSlot is EquipmentSlot.Ring1 or EquipmentSlot.Ring2)
                return preferredSlot.Value;
            return !Equipped.ContainsKey(EquipmentSlot.Ring1) ? EquipmentSlot.Ring1 : EquipmentSlot.Ring2;
        }

        if (item.HandRule == HandRule.OneHanded)
        {
            if (preferredSlot is EquipmentSlot.MainHand or EquipmentSlot.OffHand)
                return preferredSlot.Value;
            return !Equipped.ContainsKey(EquipmentSlot.MainHand) ? EquipmentSlot.MainHand : EquipmentSlot.OffHand;
        }

        if (item.HandRule == HandRule.TwoHanded)
            return preferredSlot is null or EquipmentSlot.MainHand ? EquipmentSlot.MainHand : null;

        if (item.HandRule == HandRule.OffHandOnly)
            return preferredSlot is null or EquipmentSlot.OffHand ? EquipmentSlot.OffHand : null;

        if (preferredSlot is not null && preferredSlot != item.Slot)
            return null;

        return item.Slot;
    }

    public static string GetSlotLabelPtBr(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.MainHand => "Mao Principal",
        EquipmentSlot.OffHand => "Mao Secundaria",
        EquipmentSlot.Helmet => "Capacete",
        EquipmentSlot.Armor => "Armadura",
        EquipmentSlot.Pants => "Calca",
        EquipmentSlot.Boots => "Bota",
        EquipmentSlot.Ring1 => "Anel 1",
        EquipmentSlot.Ring2 => "Anel 2",
        EquipmentSlot.Amulet => "Amuleto",
        _ => slot.ToString()
    };
}
