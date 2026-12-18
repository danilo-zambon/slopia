using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private int _depotBagCursor;
    private int _depotChestCursor;
    private int _forgeItemCursor;
    private int _forgeRecipeCursor;

    private bool HandleDepotKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape)) { _overlay = ActiveOverlay.None; return true; }
        var bag = state.Sheet?.Inventory ?? [];
        var chest = state.DepotState?.StoredItems ?? [];

        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
            _depotBagCursor = bag.Count > 0 ? (_depotBagCursor - 1 + bag.Count) % bag.Count : 0;
        else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
            _depotBagCursor = bag.Count > 0 ? (_depotBagCursor + 1) % bag.Count : 0;
        else if (keyboard.IsKeyPressed(Keys.Enter) && bag.Count > 0)
        {
            _depotBagCursor = Math.Clamp(_depotBagCursor, 0, bag.Count - 1);
            _network.EnqueueSend(new DepotActionIntent("deposit_item", bag[_depotBagCursor].Id));
        }
        else if (keyboard.IsKeyPressed(Keys.X) && chest.Count > 0)
        {
            _depotChestCursor = Math.Clamp(_depotChestCursor, 0, chest.Count - 1);
            _network.EnqueueSend(new DepotActionIntent("withdraw_item", chest[_depotChestCursor].Id));
        }
        return true;
    }

    private bool HandleForgeKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape)) { _overlay = ActiveOverlay.None; return true; }
        var equippables = CollectForgeableItems(state.Sheet);
        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
            _forgeItemCursor = equippables.Count > 0 ? (_forgeItemCursor - 1 + equippables.Count) % equippables.Count : 0;
        else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
            _forgeItemCursor = equippables.Count > 0 ? (_forgeItemCursor + 1) % equippables.Count : 0;
        else if (keyboard.IsKeyPressed(Keys.Enter) && equippables.Count > 0)
        {
            _forgeItemCursor = Math.Clamp(_forgeItemCursor, 0, equippables.Count - 1);
            _network.EnqueueSend(new ForgeActionIntent("upgrade", equippables[_forgeItemCursor].Item.Id));
        }
        return true;
    }

    private void RenderDepotOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        _itemPreviewSurface.Position = new Point(FontSize.X * (ox + pw - 7), FontSize.Y * 27);
        var sheet = state.Sheet;
        var depot = state.DepotState;
        var storedGold = depot?.StoredGold ?? 0;
        var storedItems = depot?.StoredItems ?? [];
        var maxSlots = depot?.MaxSlots ?? 48;

        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"DEPOT / BANCO SEGURO (OURO: {storedGold}g | BAU: {storedItems.Count}/{maxSlots})", QudTheme.BorderGold);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Depot);

        // Controles de Ouro ACID
        var bagGold = sheet?.Gold ?? 0;
        this.Print(ox + 2, 3, $"Mochila: {bagGold}g  |  Depot Seguro: {storedGold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        AddButton(ox + 2, 4, "+50g", QudTheme.AccentEmerald, () => _network.EnqueueSend(new DepotActionIntent("deposit_gold", GoldAmount: 50)), fixedWidth: 7);
        AddButton(ox + 10, 4, "+200g", QudTheme.AccentEmerald, () => _network.EnqueueSend(new DepotActionIntent("deposit_gold", GoldAmount: 200)), fixedWidth: 8);
        AddButton(ox + 19, 4, "Dep.Tudo", QudTheme.AccentGold, () => { if (bagGold > 0) _network.EnqueueSend(new DepotActionIntent("deposit_gold", GoldAmount: bagGold)); }, fixedWidth: 11);
        AddButton(ox + 32, 4, "-50g", QudTheme.AccentAmber, () => _network.EnqueueSend(new DepotActionIntent("withdraw_gold", GoldAmount: 50)), fixedWidth: 7);
        AddButton(ox + 40, 4, "-200g", QudTheme.AccentAmber, () => _network.EnqueueSend(new DepotActionIntent("withdraw_gold", GoldAmount: 200)), fixedWidth: 8);
        AddButton(ox + 49, 4, "Sac.Tudo", QudTheme.AccentCyan, () => { if (storedGold > 0) _network.EnqueueSend(new DepotActionIntent("withdraw_gold", GoldAmount: storedGold)); }, fixedWidth: 11);

        AsciiUiHelpers.DrawDivider(this, ox + 2, 6, 62);

        // Coluna Esquerda: Mochila (clique para guardar no Depot)
        this.Print(ox + 2, 7, "MOCHILA (Clique -> Guardar):", QudTheme.AccentCyan, QudTheme.PanelBg);
        var bag = sheet?.Inventory ?? [];
        for (var i = 0; i < Math.Min(18, bag.Count); i++)
        {
            var it = bag[i];
            var idx = i;
            var sel = idx == _depotBagCursor;
            var upg = it.UpgradeLevel > 0 ? $" +{it.UpgradeLevel}" : "";
            var lbl = $"{(sel ? ">" : " ")}{AsciiUiHelpers.Truncate(it.Name + upg, 27)}";
            var hov = AddRowHotspot(ox + 2, 8 + i, 29, () =>
            {
                _depotBagCursor = idx;
                _network.EnqueueSend(new DepotActionIntent("deposit_item", it.Id));
            }, $"Clique para GUARDAR [{it.Name}] no Depot Seguro.\n{it.Description}");
            if (hov) _previewItemSprite = it.Sprite;
            this.Print(ox + 2, 8 + i, lbl.PadRight(29)[..29], GetRarityColor(it.Rarity), hov ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg));
        }

        // Coluna Direita: Baú do Depot (clique para retirar)
        this.Print(ox + 34, 7, $"BAU DEPOT ({storedItems.Count}/{maxSlots} | Clique->Retirar):", QudTheme.AccentGold, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(18, storedItems.Count); i++)
        {
            var it = storedItems[i];
            var idx = i;
            var sel = idx == _depotChestCursor;
            var upg = it.UpgradeLevel > 0 ? $" +{it.UpgradeLevel}" : "";
            var lbl = $"{(sel ? ">" : " ")}{AsciiUiHelpers.Truncate(it.Name + upg, 27)}";
            var hov = AddRowHotspot(ox + 34, 8 + i, 29, () =>
            {
                _depotChestCursor = idx;
                _network.EnqueueSend(new DepotActionIntent("withdraw_item", it.Id));
            }, $"Clique para RETIRAR [{it.Name}] para a mochila.\n{it.Description}");
            if (hov) _previewItemSprite = it.Sprite;
            this.Print(ox + 34, 8 + i, lbl.PadRight(29)[..29], GetRarityColor(it.Rarity), hov ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg));
        }

        if (_previewItemSprite is not null)
            _itemPreviewSurface.IsVisible = true;

        var note = depot?.StatusNote ?? "Seus itens e ouro no Depot ficam 100% protegidos em mortes PvE e PvP!";
        this.Print(ox + 2, 31, AsciiUiHelpers.Truncate(note, 54), QudTheme.AccentEmerald, QudTheme.PanelBg);
        AddButton(ox + 2, 33, "[ESC] Voltar", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 16);
    }

    private void RenderForgeOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        _itemPreviewSurface.Position = new Point(FontSize.X * (ox + pw - 7), FontSize.Y * 27);
        var sheet = state.Sheet;
        var forge = state.ForgeState;
        var essences = forge?.EssenceCount ?? (sheet?.Inventory.Count(i => i.IsMaterial && (i.Name.Contains("Essencia") || i.Name.Contains("Fragmento"))) ?? 0);
        var ores = forge?.OreCount ?? (sheet?.Inventory.Count(i => i.IsMaterial && !i.Name.Contains("Essencia") && !i.Name.Contains("Fragmento")) ?? 0);

        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"FORJA ARCANA (+1..+10 | Essencias:{essences} | Minerios:{ores})", QudTheme.BorderGold);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Forge);

        var items = CollectForgeableItems(sheet);
        if (items.Count > 0)
            _forgeItemCursor = Math.Clamp(_forgeItemCursor, 0, items.Count - 1);

        // Lista de equipamentos (Esquerda, x = ox+2..ox+31)
        this.Print(ox + 2, 3, "EQUIPAMENTOS (Equipados + Mochila):", QudTheme.AccentCyan, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(13, items.Count); i++)
        {
            var (it, isEq) = items[i];
            var idx = i;
            var sel = idx == _forgeItemCursor;
            var eqTag = isEq ? "[EQ]" : "    ";
            var upg = it.UpgradeLevel > 0 ? $"+{it.UpgradeLevel}" : "";
            var lbl = $"{(sel ? ">" : " ")}{eqTag}{AsciiUiHelpers.Truncate(it.Name, 19)} {upg}";
            var hov = AddRowHotspot(ox + 2, 4 + i, 30, () => _forgeItemCursor = idx, $"{it.Name} (+{it.UpgradeLevel})\n{it.Description}");
            this.Print(ox + 2, 4 + i, AsciiUiHelpers.Truncate(lbl, 30).PadRight(30), GetRarityColor(it.Rarity), hov ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg));
        }

        // Painel de Prévia Antes/Depois (Direita, x = ox+34..ox+63)
        if (items.Count > 0)
        {
            var (selItem, isEq) = items[_forgeItemCursor];
            _previewItemSprite = selItem.Sprite;
            _itemPreviewSurface.IsVisible = true;

            var nextLv = Math.Min(10, selItem.UpgradeLevel + 1);
            var curMult = 1.0 + selItem.UpgradeLevel * 0.12;
            var nxtMult = 1.0 + nextLv * 0.12;
            var goldCost = 40 * nextLv;
            var oreCost = nextLv >= 6 ? 2 : 1;
            var essCost = nextLv >= 4 ? 1 : 0;
            var chancePct = nextLv <= 4 ? 100 : (nextLv <= 6 ? 85 : (nextLv <= 8 ? 70 : 55));

            this.Print(ox + 34, 3, AsciiUiHelpers.Truncate($"{selItem.Name} (+{selItem.UpgradeLevel})", 29), GetRarityColor(selItem.Rarity), QudTheme.PanelBg);
            if (!string.IsNullOrWhiteSpace(selItem.EnchantmentName))
                this.Print(ox + 34, 4, AsciiUiHelpers.Truncate($"Encant: {selItem.EnchantmentName}", 29), QudTheme.AccentMagenta, QudTheme.PanelBg);

            this.Print(ox + 34, 6, $"ATK:  {(int)Math.Round(selItem.BonusAtk * curMult),3} -> {(int)Math.Round(selItem.BonusAtk * nxtMult),3}", QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(ox + 34, 7, $"MATK: {(int)Math.Round(selItem.BonusMatk * curMult),3} -> {(int)Math.Round(selItem.BonusMatk * nxtMult),3}", QudTheme.AccentCyan, QudTheme.PanelBg);
            this.Print(ox + 34, 8, $"DEF:  {(int)Math.Round(selItem.BonusDef * curMult),3} -> {(int)Math.Round(selItem.BonusDef * nxtMult),3}", QudTheme.AccentEmerald, QudTheme.PanelBg);
            this.Print(ox + 34, 9, $"HP:   {(int)Math.Round(selItem.BonusHp * curMult),3} -> {(int)Math.Round(selItem.BonusHp * nxtMult),3}", QudTheme.TextPrimary, QudTheme.PanelBg);

            this.Print(ox + 34, 11, $"Custo +{nextLv}: {goldCost}g | {oreCost}Min {essCost}Ess", QudTheme.AccentAmber, QudTheme.PanelBg);
            this.Print(ox + 34, 12, $"Chance Sucesso: {chancePct}% (nunca quebra)", chancePct >= 85 ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);

            AddButton(ox + 34, 14, selItem.UpgradeLevel >= 10 ? "NIVEL MAX (+10)" : $"[ENTER] APRIMORAR -> +{nextLv}",
                selItem.UpgradeLevel < 10 ? QudTheme.AccentEmerald : QudTheme.TextDim,
                () => _network.EnqueueSend(new ForgeActionIntent("upgrade", selItem.Id)),
                isActive: selItem.UpgradeLevel < 10, fixedWidth: 28);

            if (!isEq)
            {
                AddButton(ox + 34, 16, $"Desencantar (+{1 + (int)selItem.Rarity} Ess)", QudTheme.AccentCrimson,
                    () => _network.EnqueueSend(new ForgeActionIntent("disenchant", selItem.Id)),
                    fixedWidth: 28, tooltip: "Converte este equipamento da mochila em Essencias Arcanas");
            }
        }

        // Receitas de Forja & Encantamentos (Metade Inferior, y = 19..29)
        AsciiUiHelpers.DrawDivider(this, ox + 2, 18, 62);
        this.Print(ox + 2, 19, "RECEITAS DE CRAFTING & ENCANTAMENTOS (Clique para executar):", QudTheme.AccentGold, QudTheme.PanelBg);

        var recipes = forge?.Recipes ?? [];
        var selectedItemId = items.Count > 0 ? items[_forgeItemCursor].Item.Id : null;
        for (var r = 0; r < Math.Min(8, recipes.Count); r++)
        {
            var rec = recipes[r];
            var idx = r;
            var isEnch = rec.RecipeId.StartsWith("ench_", StringComparison.Ordinal);
            var lbl = $"{(idx == _forgeRecipeCursor ? ">" : " ")}{AsciiUiHelpers.Truncate(rec.Name, 26),-26} ({rec.GoldCost}g/{rec.EssenceCost}E/{rec.OreCost}M)";
            var hov = AddRowHotspot(ox + 2, 20 + r, 54, () =>
            {
                _forgeRecipeCursor = idx;
                _network.EnqueueSend(new ForgeActionIntent(isEnch ? "enchant" : "craft", selectedItemId, rec.RecipeId));
            }, $"{rec.Name}\n{rec.Description}\nCusto: {rec.GoldCost}g, {rec.EssenceCost} Essencia(s), {rec.OreCost} Minerio(s)");
            this.Print(ox + 2, 20 + r, AsciiUiHelpers.Truncate(lbl, 54).PadRight(54), isEnch ? QudTheme.AccentMagenta : QudTheme.AccentCyan, hov ? QudTheme.HoverBg : QudTheme.PanelBg);
        }

        var note = forge?.StatusNote ?? $"Seu Ouro: {sheet?.Gold ?? 0}g | Essencias: {essences} | Minerios: {ores}";
        this.Print(ox + 2, 31, AsciiUiHelpers.Truncate(note, 54), QudTheme.AccentGold, QudTheme.PanelBg);
        AddButton(ox + 2, 33, "[ESC] Voltar", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 16);
    }

    private static List<(ItemInstance Item, bool IsEquipped)> CollectForgeableItems(CharacterSheetMessage? sheet)
    {
        var list = new List<(ItemInstance, bool)>();
        if (sheet is null) return list;
        foreach (var eq in sheet.Equipped.Values)
            list.Add((eq, true));
        foreach (var inv in sheet.Inventory)
            if (!inv.IsMaterial && !inv.IsConsumable)
                list.Add((inv, false));
        return list;
    }
}
