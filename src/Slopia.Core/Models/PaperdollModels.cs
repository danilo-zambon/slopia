namespace Slopia.Core.Models;

/// <summary>
/// Customização visual do personagem escolhida na criação e persistida no SQLite.
/// </summary>
public sealed record CharacterAppearanceDto(
    string CloakColorHex = "#3A6EA5",
    string HairColorHex = "#3B281E",
    string SkinToneHex = "#F1C29B");

/// <summary>
/// Assinatura visual completa do herói para composição Paperdoll 4-direcional GPU 64×64 com cache LRU.
/// </summary>
public sealed record HeroVisualSignatureDto(
    string ClassId,
    CharacterAppearanceDto Appearance,
    string MainHandArchetype,
    string OffHandArchetype,
    ItemRarity MaxEquippedRarity)
{
    public string CacheKey =>
        $"{ClassId}|{Appearance.CloakColorHex}|{Appearance.HairColorHex}|{Appearance.SkinToneHex}|{MainHandArchetype}|{OffHandArchetype}|{(int)MaxEquippedRarity}";
}

public static class PaperdollPalettes
{
    public static readonly (string Name, string Hex)[] Cloaks =
    [
        ("Azul Real", "#3A6EA5"),
        ("Carmesim", "#B8323A"),
        ("Esmeralda", "#2D8A57"),
        ("Ouro Solar", "#C89D32"),
        ("Violeta Arcano", "#7A45B5"),
        ("Obsidiana", "#2F3542"),
        ("Prata Lunar", "#9AA7B8"),
        ("Ciano Astral", "#2C9FB0")
    ];

    public static readonly (string Name, string Hex)[] Hairs =
    [
        ("Castanho", "#4A3222"),
        ("Negro", "#1E1F26"),
        ("Loiro", "#D8B356"),
        ("Ruivo", "#B5452A"),
        ("Prateado", "#C6D0DC"),
        ("Azul Celeste", "#4E9AE6"),
        ("Violeta", "#8C52C6"),
        ("Verde Musgo", "#3F8E5A")
    ];

    public static readonly (string Name, string Hex)[] Skins =
    [
        ("Claro", "#F5CFA8"),
        ("Dourado", "#E5B285"),
        ("Bronze", "#C68652"),
        ("Escuro", "#8C5736"),
        ("Palido", "#E8DFD5"),
        ("Ocre", "#B5784B")
    ];

    public static HeroVisualSignatureDto BuildSignature(
        string specializedClassId,
        CharacterAppearanceDto? appearance,
        Dictionary<EquipmentSlot, ItemInstance>? equipped)
    {
        var app = appearance ?? new CharacterAppearanceDto();
        ItemInstance? mainHand = null;
        ItemInstance? offHand = null;
        var maxRarity = ItemRarity.Comum;

        if (equipped is not null)
        {
            equipped.TryGetValue(EquipmentSlot.MainHand, out mainHand);
            equipped.TryGetValue(EquipmentSlot.OffHand, out offHand);
            foreach (var it in equipped.Values)
            {
                if (it.Rarity > maxRarity)
                    maxRarity = it.Rarity;
            }
        }

        return new HeroVisualSignatureDto(
            string.IsNullOrWhiteSpace(specializedClassId) ? "guerreiro" : specializedClassId,
            app,
            ResolveWeaponArchetype(mainHand, isOffHand: false),
            ResolveWeaponArchetype(offHand, isOffHand: true),
            maxRarity);
    }

    public static string ResolveWeaponArchetype(ItemInstance? item, bool isOffHand)
    {
        if (item is null)
            return "none";

        var n = item.Name.ToLowerInvariant();
        if (isOffHand)
        {
            if (n.Contains("escudo") || n.Contains("broquel") || n.Contains("egide") || item.HandRule == HandRule.OffHandOnly && item.BonusDef >= item.BonusMatk)
                return "shield";
            if (n.Contains("adaga") || n.Contains("lamina") || n.Contains("kunai"))
                return "dagger";
            return "orb";
        }

        if (n.Contains("arco")) return "bow";
        if (n.Contains("foice")) return "scythe";
        if (n.Contains("machado") || n.Contains("serra") || n.Contains("broca")) return "axe";
        if (n.Contains("cajado") || n.Contains("totem") || n.Contains("maca") || n.Contains("alaude")) return "staff";
        if (n.Contains("grimorio") || n.Contains("baralho") || n.Contains("orbe") || n.Contains("ampulheta") || n.Contains("foco") || n.Contains("sino") || n.Contains("luva") || n.Contains("manopla") || n.Contains("faixa")) return "grimoire";
        if (n.Contains("lanca")) return "spear";
        if (n.Contains("adaga") || n.Contains("kunai") || n.Contains("ferrao")) return "dagger";
        return "sword";
    }
}
