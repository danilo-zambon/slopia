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

        var boxW = Math.Clamp(viewportW - 24, 340, 470);
        var textMaxW = boxW - 24;
        var headerTextW = Math.Max(120, boxW - 72);
        var lineH = font.LineHeight(1) + 3;

        var nameLines = SkillTreePresentationHelper.WrapLines(font, summary.DisplayName, headerTextW, scale: 1);
        var metaLines = SkillTreePresentationHelper.WrapLines(font, summary.HeaderMetaLine, headerTextW, scale: 1);
        var reqLines = SkillTreePresentationHelper.WrapLines(font, summary.RequirementsLine, textMaxW, scale: 1);
        var descLines = string.IsNullOrWhiteSpace(summary.Description)
            ? []
            : SkillTreePresentationHelper.WrapLines(font, summary.Description, textMaxW, scale: 1);

        var attrWrapped = new List<string>();
        foreach (var a in summary.AttributeLines)
            attrWrapped.AddRange(SkillTreePresentationHelper.WrapLines(font, $"* {a}", textMaxW, scale: 1));

        var skillWrapped = new List<(string Text, bool IsTitle)>();
        foreach (var (sName, sStat) in summary.SkillEntries)
        {
            foreach (var l in SkillTreePresentationHelper.WrapLines(font, $"+ {sName}", textMaxW, scale: 1))
                skillWrapped.Add((l, true));
            foreach (var l in SkillTreePresentationHelper.WrapLines(font, $"  {sStat}", textMaxW, scale: 1))
                skillWrapped.Add((l, false));
        }

        var headerH = Math.Max(46, ((nameLines.Count + metaLines.Count) * lineH) + 2);
        var bodyH = (reqLines.Count * lineH) + 6;
        if (attrWrapped.Count > 0)
            bodyH += lineH + (attrWrapped.Count * lineH) + 8;
        if (skillWrapped.Count > 0)
            bodyH += lineH + (skillWrapped.Count * lineH) + 8;
        if (descLines.Count > 0)
            bodyH += (descLines.Count * lineH) + 6;

        var boxH = Math.Min(viewportH - 20, 22 + headerH + 8 + bodyH + 10);

        var bx = mousePos.X + 16;
        var by = mousePos.Y - boxH - 12;
        if (bx + boxW > viewportW - 10) bx = mousePos.X - boxW - 14;
        if (bx < 10) bx = 10;
        if (by < 10) by = Math.Min(viewportH - boxH - 10, mousePos.Y + 20);
        if (by < 10) by = 10;

        var maxDrawY = by + boxH - 8;
        DrawBox(sb, sprites, new Rectangle(bx, by, boxW, boxH), new Color(15, 18, 26, 246), summary.RarityColor);

        // Ícone + Nome + Raridade/Grau/Slot
        DrawBox(sb, sprites, new Rectangle(bx + 10, by + 10, 42, 42), new Color(26, 30, 42), summary.RarityColor);
        sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(bx + 13, by + 13, 36, 36), Color.White);

        var hy = by + 10;
        foreach (var nl in nameLines)
        {
            if (hy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, nl, bx + 60, hy, summary.RarityColor, scale: 1);
            hy += lineH;
        }
        foreach (var ml in metaLines)
        {
            if (hy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, ml, bx + 60, hy, new Color(210, 220, 238), scale: 1);
            hy += lineH;
        }

        var cy = Math.Max(by + 58, hy + 6);
        foreach (var rl in reqLines)
        {
            if (cy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, rl, bx + 12, cy, new Color(255, 224, 140), scale: 1);
            cy += lineH;
        }
        cy += 4;

        if (attrWrapped.Count > 0 && cy + (lineH * 2) <= maxDrawY)
        {
            font.DrawOutlined(sb, "ATRIBUTOS & EFEITOS:", bx + 12, cy, new Color(130, 245, 165), scale: 1);
            cy += lineH;
            foreach (var al in attrWrapped)
            {
                if (cy + lineH > maxDrawY) break;
                font.DrawOutlined(sb, al, bx + 12, cy, new Color(185, 250, 200), scale: 1);
                cy += lineH;
            }
            cy += 4;
        }

        if (skillWrapped.Count > 0 && cy + (lineH * 2) <= maxDrawY)
        {
            font.DrawOutlined(sb, summary.SkillsHeader, bx + 12, cy, new Color(130, 220, 255), scale: 1);
            cy += lineH;
            foreach (var (sTxt, isTitle) in skillWrapped)
            {
                if (cy + lineH > maxDrawY) break;
                font.DrawOutlined(sb, sTxt, bx + 12, cy, isTitle ? new Color(255, 224, 130) : new Color(195, 210, 232), scale: 1);
                cy += lineH;
            }
            cy += 4;
        }

        foreach (var dl in descLines)
        {
            if (cy + lineH > maxDrawY) break;
            font.DrawOutlined(sb, dl, bx + 12, cy, new Color(185, 198, 220), scale: 1);
            cy += lineH;
        }
    }

    private static void DrawBox(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color fill, Color border)
    {
        TibiaUiTheme.DrawTooltipBox(sb, sprites, rect, border);
    }
}
