using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.UI;

public sealed record HoveredItemTooltipTarget(
    string TemplateId,
    IReadOnlyList<string>? RolledSkillIds = null,
    int Quantity = 1,
    bool IsEquipped = false,
    bool IsShopOffer = false)
{
    public string HoverKey =>
        $"{TemplateId}|{(IsEquipped ? 1 : 0)}|{(IsShopOffer ? 1 : 0)}|{Quantity}|{string.Join(",", RolledSkillIds ?? [])}";
}

public sealed record ItemTooltipSummary(
    string DisplayName,
    string RarityLabel,
    Color RarityColor,
    string HeaderMetaLine,
    string RequirementsLine,
    IReadOnlyList<string> AttributeLines,
    string SkillsHeader,
    IReadOnlyList<(string SkillName, string Summary)> SkillEntries,
    string Description);

/// <summary>
/// Centraliza formatação e renderização de tooltips detalhados de itens (Mochila, Equipamentos/Paperdoll,
/// Loja de NPC, Hotbar e Itens no Chão), exibindo raridade, grau, atributos aumentados e skills exclusivas do item.
/// </summary>
public static class ItemTooltipHelper
{
    public static Color GetRarityColor(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Uncommon => new Color(115, 232, 145),
        ItemRarity.Rare => new Color(92, 175, 255),
        ItemRarity.Epic => new Color(205, 118, 252),
        ItemRarity.Legendary => new Color(255, 186, 66),
        _ => new Color(214, 222, 234)
    };

    public static string TranslateRarity(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Common => "Comum",
        ItemRarity.Uncommon => "Incomum",
        ItemRarity.Rare => "Raro",
        ItemRarity.Epic => "Epico",
        ItemRarity.Legendary => "Lendario",
        _ => rarity.ToString()
    };

    public static string TranslateGrade(PowerGrade grade) => grade switch
    {
        PowerGrade.Grade4 => "Grau 4",
        PowerGrade.Grade3 => "Grau 3",
        PowerGrade.Grade2 => "Grau 2",
        PowerGrade.Grade1 => "Grau 1",
        PowerGrade.SemiSpecial => "Semi-Especial",
        PowerGrade.SpecialGrade => "Grau Especial",
        PowerGrade.Anomaly => "Anomalia",
        _ => grade.ToString()
    };

    public static string TranslateSlot(EquipmentSlotKind slot, bool isTwoHanded) => slot switch
    {
        EquipmentSlotKind.Helmet => "Elmo",
        EquipmentSlotKind.Amulet => "Amuleto",
        EquipmentSlotKind.Armor => "Armadura",
        EquipmentSlotKind.MainHand => isTwoHanded ? "Arma (2 Maos)" : "Arma Principal",
        EquipmentSlotKind.OffHand => "Escudo / Secundaria",
        EquipmentSlotKind.Pants => "Calcas",
        EquipmentSlotKind.Boots => "Botas",
        EquipmentSlotKind.Ring1 or EquipmentSlotKind.Ring2 => "Anel",
        EquipmentSlotKind.Consumable => "Consumivel",
        _ => slot.ToString()
    };

    public static ItemTooltipSummary? BuildSummary(HoveredItemTooltipTarget target, ImmutableWorldContent content)
    {
        if (!content.Items.TryGetValue(target.TemplateId, out var tmpl))
            return null;

        var rawName = content.Glossary.Resolve(tmpl.NameKey);
        var displayName = target.Quantity > 1 ? $"{rawName} (x{target.Quantity})" : rawName;
        var rarityLabel = TranslateRarity(tmpl.Rarity);
        var rarityColor = GetRarityColor(tmpl.Rarity);

        var headerParts = new List<string>
        {
            $"[{rarityLabel}]",
            TranslateGrade(tmpl.Grade),
            TranslateSlot(tmpl.Slot, tmpl.IsTwoHanded)
        };
        if (target.IsEquipped)
            headerParts.Add("EQUIPADO");
        if (tmpl.BossExclusive)
            headerParts.Add("RELIQUIA DE BOSS");

        var reqLine = $"Nv. Min: {tmpl.RequiredLevel} | Peso: {tmpl.WeightOz}oz | Valor: {tmpl.BaseGoldValue}g";

        var attrLines = new List<string>();
        if (tmpl.BonusAttack > 0) attrLines.Add($"+{tmpl.BonusAttack} Ataque");
        if (tmpl.BonusDefense > 0) attrLines.Add($"+{tmpl.BonusDefense} Defesa");
        if (tmpl.BonusMaxHp > 0) attrLines.Add($"+{tmpl.BonusMaxHp} Vida Maxima");
        if (tmpl.BonusAgility > 0) attrLines.Add($"+{tmpl.BonusAgility} Agilidade");
        if (tmpl.RestoreHpAmount > 0) attrLines.Add($"Restaura +{tmpl.RestoreHpAmount} Vida");
        if (tmpl.RestoreResourceAmount > 0) attrLines.Add($"Restaura +{tmpl.RestoreResourceAmount} Mana/Fluxo");
        if (tmpl.ProtectsDropsOnDeath) attrLines.Add("Protege contra perda de itens ao morrer");

        // Skills do item (instância rolada + skill fixa concedida; ou pool possível se for oferta de loja)
        var skillIds = new List<string>();
        var seenSkills = new HashSet<string>(StringComparer.Ordinal);
        if (target.RolledSkillIds is not null)
        {
            foreach (var sid in target.RolledSkillIds)
                if (!string.IsNullOrWhiteSpace(sid) && seenSkills.Add(sid))
                    skillIds.Add(sid);
        }
        if (!string.IsNullOrWhiteSpace(tmpl.GrantedSkillId) && seenSkills.Add(tmpl.GrantedSkillId))
            skillIds.Add(tmpl.GrantedSkillId);

        var skillsHeader = string.Empty;
        var skillEntries = new List<(string SkillName, string Summary)>();

        if (skillIds.Count > 0)
        {
            skillsHeader = target.IsEquipped
                ? "SKILLS ATIVAS DESTE ITEM:"
                : "SKILLS DESTE ITEM (Ativas ao equipar):";
            foreach (var sid in skillIds)
            {
                if (content.Skills.TryGetValue(sid, out var sk))
                {
                    var sName = content.Glossary.Resolve(sk.NameKey);
                    var sStat = SkillTreePresentationHelper.BuildSkillTacticalStatsLine(sk);
                    skillEntries.Add((sName, sStat));
                }
                else
                {
                    skillEntries.Add((sid, "Skill exclusiva de item"));
                }
            }
        }
        else if (tmpl.ItemSkillPoolIds is { Count: > 0 } && tmpl.Rarity >= ItemRarity.Rare)
        {
            var rRule = content.ItemSkillRules.RarityRules?.FirstOrDefault(r => r.Rarity == tmpl.Rarity);
            var rangeTxt = rRule is not null ? $"{rRule.MinRolledSkills}..{rRule.MaxRolledSkills}" : "1+";
            skillsHeader = target.IsShopOffer
                ? $"SKILLS POSSIVEIS AO OBTER ({rangeTxt}):"
                : $"POOL DE SKILLS DO ITEM ({rangeTxt}):";
            foreach (var sid in tmpl.ItemSkillPoolIds.Take(4))
            {
                if (content.Skills.TryGetValue(sid, out var sk))
                {
                    var sName = content.Glossary.Resolve(sk.NameKey);
                    var sStat = SkillTreePresentationHelper.BuildSkillTacticalStatsLine(sk);
                    skillEntries.Add((sName, sStat));
                }
            }
        }

        var desc = content.Glossary.Resolve(tmpl.DescriptionKey);
        if (string.Equals(desc, tmpl.DescriptionKey, StringComparison.Ordinal))
            desc = string.Empty;

        return new ItemTooltipSummary(
            displayName,
            rarityLabel,
            rarityColor,
            string.Join(" | ", headerParts),
            reqLine,
            attrLines,
            skillsHeader,
            skillEntries,
            desc);
    }

    public static ComputedTooltipLayout? BuildItemHoverTooltipLayout(
        HoveredItemTooltipTarget target,
        ImmutableWorldContent content,
        Point mousePos,
        int viewportW,
        int viewportH)
    {
        var summary = BuildSummary(target, content);
        if (summary is null)
            return null;

        var header = new List<TooltipTextSpan>
        {
            new(summary.DisplayName, summary.RarityColor),
            new(summary.HeaderMetaLine, new Color(210, 220, 238))
        };

        var body = new List<TooltipTextSpan>
        {
            new(summary.RequirementsLine, new Color(255, 224, 140))
        };
        if (summary.AttributeLines.Count > 0)
        {
            body.Add(new("ATRIBUTOS & EFEITOS:", new Color(130, 245, 165), GapBeforePx: 5));
            foreach (var a in summary.AttributeLines)
                body.Add(new($"* {a}", new Color(185, 250, 200)));
        }
        if (summary.SkillEntries.Count > 0)
        {
            body.Add(new(summary.SkillsHeader, new Color(130, 220, 255), GapBeforePx: 5));
            foreach (var (sName, sStat) in summary.SkillEntries)
            {
                body.Add(new($"+ {sName}", new Color(255, 224, 130)));
                body.Add(new($"  {sStat}", new Color(195, 210, 232)));
            }
        }
        if (!string.IsNullOrWhiteSpace(summary.Description))
            body.Add(new(summary.Description, new Color(185, 198, 220), GapBeforePx: 5));

        return TooltipLayoutEngine.ComputeLayout(
            header,
            body,
            mousePos,
            viewportW,
            viewportH,
            preferredWidth: Math.Clamp(viewportW - 24, 340, 470),
            minWidth: 320,
            maxWidth: 470,
            hasLeftIcon: true,
            preferLeftOfCursor: false,
            preferAboveCursor: true);
    }

    public static void DrawItemHoverTooltip(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        HoveredItemTooltipTarget target,
        Point mousePos,
        int viewportW,
        int viewportH)
    {
        var summary = BuildSummary(target, hud.Content);
        if (summary is null || !hud.Content.Items.TryGetValue(target.TemplateId, out var tmpl))
            return;

        var layout = BuildItemHoverTooltipLayout(target, hud.Content, mousePos, viewportW, viewportH);
        if (layout is null)
            return;

        TooltipLayoutEngine.DrawLayout(sb, font, sprites, layout, summary.RarityColor, iconRect =>
        {
            sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(iconRect.X + 3, iconRect.Y + 3, iconRect.Width - 6, iconRect.Height - 6), Color.White);
        });
    }

    private static void DrawBox(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color fill, Color border)
    {
        TibiaUiTheme.DrawTooltipBox(sb, sprites, rect, border);
    }
}
