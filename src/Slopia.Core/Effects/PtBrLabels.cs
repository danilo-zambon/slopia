using Slopia.Core.Items;
using Slopia.Core.Models;

namespace Slopia.Core.Effects;

/// <summary>
/// Traduções padronizadas em Português (PT-BR) para todos os enums e termos técnicos de combate,
/// habilidades, atributos, equipamentos e mundo — garante zero termos em inglês visíveis ao jogador.
/// </summary>
public static class PtBrLabels
{
    public static string FormatStat(StatKind stat) => stat switch
    {
        StatKind.Str => "FOR",
        StatKind.Vit => "VIT",
        StatKind.Mag => "MAG",
        StatKind.Spr => "ESP",
        StatKind.Dex => "DES",
        StatKind.Lck => "SOR",
        _ => "FOR"
    };

    public static string FormatStatFull(StatKind stat) => stat switch
    {
        StatKind.Str => "Força",
        StatKind.Vit => "Vitalidade",
        StatKind.Mag => "Magia",
        StatKind.Spr => "Espírito",
        StatKind.Dex => "Destreza",
        StatKind.Lck => "Sorte",
        _ => "Força"
    };

    public static string FormatElement(ElementType element) => element switch
    {
        ElementType.Physical => "Físico",
        ElementType.Fire => "Fogo",
        ElementType.Ice => "Gelo",
        ElementType.Lightning => "Raio",
        ElementType.Arcane => "Arcano",
        ElementType.Holy => "Luz",
        ElementType.Shadow => "Sombra",
        ElementType.Poison => "Veneno",
        _ => "Físico"
    };

    public static string FormatDamageType(DamageType type) => type switch
    {
        DamageType.Physical => "Físico",
        DamageType.Magical => "Mágico",
        _ => "Físico"
    };

    public static string FormatSkillRarity(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Comum => "Comum",
        SkillRarity.Incomum => "Incomum",
        SkillRarity.Rara => "Rara",
        SkillRarity.Epica => "Épica",
        SkillRarity.Lendaria => "Lendária",
        SkillRarity.Mitica => "Mítica",
        SkillRarity.Anomalia => "ANOMALIA",
        _ => "Comum"
    };

    public static string FormatSkillKind(SkillKind kind) => kind switch
    {
        SkillKind.Active => "Ativa",
        SkillKind.Passive => "Passiva",
        _ => "Ativa"
    };

    public static string FormatTarget(SkillTarget target) => target switch
    {
        SkillTarget.SingleEnemy => "1 Inimigo",
        SkillTarget.AllEnemies => "Todos Inimigos",
        SkillTarget.Self => "Próprio",
        SkillTarget.SingleAlly => "1 Aliado",
        SkillTarget.AllAllies => "Todos Aliados",
        _ => "1 Inimigo"
    };

    public static string FormatStatus(StatusEffectKind status) => status switch
    {
        StatusEffectKind.Haste => "Aceleração",
        StatusEffectKind.Slow => "Lentidão",
        StatusEffectKind.Stop => "Paralisia Temporal",
        StatusEffectKind.Poison => "Veneno",
        StatusEffectKind.Burn => "Queimadura",
        StatusEffectKind.Regen => "Regeneração",
        StatusEffectKind.Barrier => "Barreira Física",
        StatusEffectKind.MBarrier => "Barreira Mágica",
        StatusEffectKind.Silence => "Silêncio",
        StatusEffectKind.Blind => "Cegueira",
        StatusEffectKind.Stun => "Atordoamento",
        _ => "Efeito"
    };

    public static string FormatStatusShort(StatusEffectKind status) => status switch
    {
        StatusEffectKind.Haste => "ACEL",
        StatusEffectKind.Slow => "LENTO",
        StatusEffectKind.Stop => "PARAR",
        StatusEffectKind.Poison => "VEN",
        StatusEffectKind.Burn => "QUEIM",
        StatusEffectKind.Regen => "REGEN",
        StatusEffectKind.Barrier => "BARR",
        StatusEffectKind.MBarrier => "BMAG",
        StatusEffectKind.Silence => "SIL",
        StatusEffectKind.Blind => "CEG",
        StatusEffectKind.Stun => "ATORD",
        _ => "EFEITO"
    };

    public static string FormatTrigger(PassiveTriggerEvent trigger) => trigger switch
    {
        PassiveTriggerEvent.OnHit => "Ao Acertar",
        PassiveTriggerEvent.OnCrit => "Ao Crítico",
        PassiveTriggerEvent.OnDamaged => "Ao Sofrer Dano",
        PassiveTriggerEvent.OnKill => "Ao Abater",
        PassiveTriggerEvent.OnTurnStart => "Início do Turno",
        _ => "Passiva"
    };

    public static string FormatDispelKind(string? kind) =>
        string.Equals(kind, "buff", StringComparison.OrdinalIgnoreCase) ? "bônus" : "penalidades";

    public static string FormatSlot(EquipmentSlot slot) => EquipmentLoadout.GetSlotLabelPtBr(slot);

    public static string FormatChatChannel(ChatChannel channel) => channel switch
    {
        ChatChannel.Global => "Global",
        ChatChannel.Local => "Local",
        ChatChannel.Party => "Grupo",
        ChatChannel.Whisper => "Sussurro",
        _ => "Global"
    };

    public static string FormatBiomeShort(BiomeType biome) => biome switch
    {
        BiomeType.Town => "Cidade Segura",
        BiomeType.Plains => "Planícies",
        BiomeType.Forest => "Floresta",
        BiomeType.Swamp => "Pântano",
        BiomeType.Desert => "Deserto",
        BiomeType.Tundra => "Tundra Glacial",
        BiomeType.Volcano => "Vulcão",
        BiomeType.ArcaneRuins => "Ruínas Arcanas",
        BiomeType.CorruptedAbyss => "Abismo Corrompido",
        BiomeType.PvpFrontier => "Fronteira PvP",
        _ => "Slopia"
    };
}
