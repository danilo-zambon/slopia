using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private bool HandleNpcDialogKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        var dialog = state.ActiveNpcDialog;
        if (dialog is null)
        {
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.F))
        {
            _npcTalkInputActive = true;
            _chatInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Q) && dialog.Quest is not null)
        {
            var action = (dialog.Quest.IsAccepted && dialog.Quest.Progress >= dialog.Quest.Goal && !dialog.Quest.IsCompleted)
                ? "complete_quest"
                : "accept_quest";
            _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, action));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.H) && dialog.AllowedActions.Contains("join_party_assist"))
        {
            _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "request_assist"));
            return true;
        }

        if (dialog.ShopOffers.Count > 0)
        {
            _shopCursor = Math.Clamp(_shopCursor, 0, dialog.ShopOffers.Count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _shopCursor = (_shopCursor - 1 + dialog.ShopOffers.Count) % dialog.ShopOffers.Count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _shopCursor = (_shopCursor + 1) % dialog.ShopOffers.Count;
            else if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.B))
            {
                var offer = dialog.ShopOffers[_shopCursor];
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "buy", offer.TemplateId));
            }
            else if (keyboard.IsKeyPressed(Keys.V) && state.Sheet is { Inventory.Count: > 0 })
            {
                var firstItem = state.Sheet.Inventory[0];
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "sell", firstItem.Id));
            }
        }

        return true;
    }

    private bool HandleSocialOverlayKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        var world = state.World;
        if (world is null) return true;

        var others = world.Players.Where(p => p.Id != world.Self.Id).ToList();
        if (others.Count > 0)
        {
            _socialCursor = Math.Clamp(_socialCursor, 0, others.Count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _socialCursor = (_socialCursor - 1 + others.Count) % others.Count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _socialCursor = (_socialCursor + 1) % others.Count;
        }

        var selected = others.Count > 0 ? others[_socialCursor] : null;

        if (keyboard.IsKeyPressed(Keys.D1) && selected is not null)
        {
            _network.EnqueueSend(new PartyIntent("invite", selected.Id));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D2))
        {
            if (state.PendingPartyInvite is not null)
                _network.EnqueueSend(new PartyIntent("accept"));
            else if (state.Party is not null)
                _network.EnqueueSend(new PartyIntent("leave"));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D3) && selected is not null)
        {
            _network.EnqueueSend(new DuelRequestIntent("challenge", selected.Id));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D4) && state.PendingDuelInvite is not null)
        {
            _network.EnqueueSend(new DuelRequestIntent("accept", state.PendingDuelInvite.FromPlayerId));
            _network.ClearPendingDuelInvite();
            _overlay = ActiveOverlay.None;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D5))
        {
            if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId))
                _network.EnqueueSend(new TradeIntent("accept"));
            else if (selected is not null)
                _network.EnqueueSend(new TradeIntent("request", selected.Id));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D6) && selected is not null)
        {
            _network.EnqueueSend(new PvpAttackIntent(selected.Id));
            _overlay = ActiveOverlay.None;
            return true;
        }

        return true;
    }

    private bool HandleTradeOverlayKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        var trade = state.ActiveTrade;
        var sheet = state.Sheet;
        if (trade is null || sheet is null)
            return true;

        if (sheet.Inventory.Count > 0)
        {
            _tradeInvCursor = Math.Clamp(_tradeInvCursor, 0, sheet.Inventory.Count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _tradeInvCursor = (_tradeInvCursor - 1 + sheet.Inventory.Count) % sheet.Inventory.Count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _tradeInvCursor = (_tradeInvCursor + 1) % sheet.Inventory.Count;
            else if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var item = sheet.Inventory[_tradeInvCursor];
                var alreadyOffered = trade.SelfOfferItems.Any(i => i.Id == item.Id);
                _network.EnqueueSend(new TradeIntent(alreadyOffered ? "remove_item" : "add_item", ItemId: item.Id));
            }
        }

        if (keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.OemPlus) || keyboard.IsKeyPressed(Keys.Add))
        {
            var nextGold = Math.Min(sheet.Gold, trade.SelfOfferGold + 10);
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: nextGold));
        }
        else if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.OemMinus) || keyboard.IsKeyPressed(Keys.Subtract))
        {
            var nextGold = Math.Max(0, trade.SelfOfferGold - 10);
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: nextGold));
        }
        else if (keyboard.IsKeyPressed(Keys.L))
        {
            _network.EnqueueSend(new TradeIntent(trade.SelfLocked ? "unlock" : "lock"));
        }
        else if (keyboard.IsKeyPressed(Keys.F))
        {
            _network.EnqueueSend(new TradeIntent("confirm"));
        }

        return true;
    }

    private void RenderNpcDialogOverlay(NpcDialogStateDto dialog, CharacterSheetMessage? sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"NPC: {dialog.NpcName} ({dialog.RoleLabel})", QudTheme.BorderGold);

        var repColor = dialog.Reputation >= 20 ? QudTheme.AccentEmerald : (dialog.Reputation <= -20 ? QudTheme.AccentCrimson : QudTheme.AccentGold);
        var originTag = dialog.GeneratedByLlm ? "[IA Local]" : "[NPC]";
        this.Print(2, 2, $"Reputacao: {dialog.Reputation} ({dialog.ReputationLabel}) | Ouro: {sheet?.Gold ?? 0}g {originTag}", repColor, QudTheme.PanelBg);

        var safeReply = AsciiUiHelpers.ToSafeAscii(dialog.LastReply);
        var y = 4;
        for (var offset = 0; offset < safeReply.Length && y <= 6; offset += 60)
        {
            var len = Math.Min(60, safeReply.Length - offset);
            this.Print(2, y++, safeReply.Substring(offset, len), QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        this.Print(2, 8, AsciiUiHelpers.Truncate($"Economia: {dialog.PriceModifierSummary}", 62), QudTheme.AccentCyan, QudTheme.PanelBg);
        if (dialog.ServiceRefused)
            this.Print(2, 9, "[ATENDIMENTO RECUSADO POR REPUTACAO HOSTIL]", QudTheme.AccentCrimson, QudTheme.PanelBg);

        if (dialog.Quest is not null)
        {
            var q = dialog.Quest;
            var qStatus = q.IsCompleted
                ? "[CONCLUIDA]"
                : (q.IsAccepted
                    ? (q.Progress >= q.Goal ? "[PRONTA!]" : $"[{q.Progress}/{q.Goal}]")
                    : "[DISPONIVEL]");
            this.Print(2, 11, AsciiUiHelpers.Truncate($"MISSAO: {q.Title} {qStatus}", 62), QudTheme.AccentMagenta, QudTheme.PanelBg);
            this.Print(2, 12, AsciiUiHelpers.Truncate($"{q.Description} (+{q.RewardGold}g, +{q.RewardXp} XP)", 62), QudTheme.TextMuted, QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, 2, 14, 62);

        if (dialog.ShopOffers.Count > 0)
        {
            this.Print(2, 15, "LOJA DETERMINISTICA (clique no item para selecionar):", QudTheme.AccentGold, QudTheme.PanelBg);
            _shopCursor = Math.Clamp(_shopCursor, 0, dialog.ShopOffers.Count - 1);
            for (var i = 0; i < Math.Min(8, dialog.ShopOffers.Count); i++)
            {
                var idx = i;
                var o = dialog.ShopOffers[idx];
                var hovered = AddRowHotspot(2, 17 + idx, 62, () => _shopCursor = idx, o.Description);
                var sel = idx == _shopCursor;
                var marker = sel ? ">" : " ";
                var tag = o.IsProtectionAmulet ? " [PROT]" : (o.IsConsumable ? " [CONS]" : "");
                var line = $"{marker} {o.Name}{tag} - {o.BuyPrice}g (Est:{o.Stock}/{o.TargetStock})";
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(2, 17 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : GetRarityColor(o.Rarity), bg);
            }

            var selOffer = dialog.ShopOffers[_shopCursor];
            AsciiUiHelpers.DrawDivider(this, 2, 26, 62);
            this.Print(2, 27, AsciiUiHelpers.Truncate(selOffer.Description, 62), QudTheme.TextPrimary, QudTheme.PanelBg);

            AddButton(2, 29, "[B] Comprar", QudTheme.AccentEmerald, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "buy", selOffer.TemplateId)),
                tooltip: $"Comprar {selOffer.Name} por {selOffer.BuyPrice}g");

            if (sheet is { Inventory.Count: > 0 })
            {
                var firstItem = sheet.Inventory[0];
                AddButton(17, 29, "[V] Vender 1o Item", QudTheme.AccentGold, () =>
                    _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "sell", firstItem.Id)),
                    tooltip: $"Vender {firstItem.Name} para {dialog.NpcName}");
            }
        }
        else
        {
            this.Print(2, 16, "Este NPC oferece missoes dinamicas e auxilio tatico!", QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        // Botões interativos de ação com NPC
        AddButton(2, 32, "[F] Falar (IA)", QudTheme.AccentCyan, () =>
        {
            _npcTalkInputActive = true;
            _chatInputActive = false;
            _chatBuffer.Clear();
        }, tooltip: "Enviar mensagem livre para a IA local do NPC");

        if (dialog.Quest is not null && !dialog.Quest.IsCompleted)
        {
            var ready = dialog.Quest.IsAccepted && dialog.Quest.Progress >= dialog.Quest.Goal;
            AddButton(19, 32, ready ? "[Q] Entregar" : "[Q] Missao", QudTheme.AccentMagenta, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, ready ? "complete_quest" : "accept_quest")),
                tooltip: "Aceitar ou concluir a missao do NPC");
        }

        if (dialog.AllowedActions.Contains("join_party_assist"))
        {
            AddButton(35, 32, "[H] Auxilio", QudTheme.AccentEmerald, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "request_assist")),
                tooltip: "Pedir para a Capita Valeria lutar ao seu lado");
        }

        AddButton(52, 32, "[ESC] Sair", QudTheme.TextMuted, () =>
        {
            _network.ClearNpcDialog();
            _overlay = ActiveOverlay.None;
        });
    }

    private void RenderSocialOverlay(ClientStateSnapshot state)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "SOCIAL: PARTY, DUELOS, TROCA & PVP", QudTheme.BorderBright);

        var world = state.World!;
        var others = world.Players.Where(p => p.Id != world.Self.Id).ToList();

        this.Print(2, 2, $"JOGADORES ONLINE ({others.Count} outros — clique para selecionar):", QudTheme.AccentGold, QudTheme.PanelBg);
        if (others.Count == 0)
        {
            this.Print(4, 4, "Nenhum outro jogador conectado no momento.", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            _socialCursor = Math.Clamp(_socialCursor, 0, others.Count - 1);
            for (var i = 0; i < Math.Min(10, others.Count); i++)
            {
                var idx = i;
                var p = others[idx];
                var hovered = AddRowHotspot(2, 4 + idx, 62, () => _socialCursor = idx, $"Selecionar {p.Name}");
                var sel = idx == _socialCursor;
                var dist = new GridPos(world.Self.X, world.Self.Y).ManhattanDistance(new GridPos(p.X, p.Y));
                var lockTag = p.CombatLockSeconds > 0 ? $" [TRAVA:{p.CombatLockSeconds}s]" : "";
                var line = $"{(sel ? ">" : " ")} {p.Name} Nv.{p.Level} Vida:{p.Hp}/{p.MaxHp} Dist:{dist}{lockTag}";
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(2, 4 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextPrimary, bg);
            }
        }

        var selected = others.Count > 0 ? others[_socialCursor] : null;
        AsciiUiHelpers.DrawDivider(this, 2, 16, 62);

        if (state.Party is not null)
        {
            this.Print(2, 17, $"SEU GRUPO ({state.Party.Members.Count}/5):", QudTheme.AccentEmerald, QudTheme.PanelBg);
            var y = 18;
            foreach (var m in state.Party.Members.Take(5))
            {
                var crown = m.PlayerId == state.Party.LeaderId ? "[LIDER] " : "";
                this.Print(4, y++, AsciiUiHelpers.Truncate($"{crown}{m.Name} Nv.{m.Level} Vida:{m.Hp}/{m.MaxHp} Mana:{m.Mp}/{m.MaxMp}", 58), QudTheme.TextPrimary, QudTheme.PanelBg);
            }
        }
        else if (state.PendingPartyInvite is not null)
        {
            this.Print(2, 17, $"CONVITE DE GRUPO de {state.PendingPartyInvite.FromPlayerName}!", QudTheme.AccentGold, QudTheme.PanelBg);
        }
        else
        {
            this.Print(2, 17, "Voce nao esta em um grupo no momento.", QudTheme.TextDim, QudTheme.PanelBg);
        }

        if (state.PendingDuelInvite is not null)
            this.Print(2, 24, $"[DUELO] {state.PendingDuelInvite.FromPlayerName} desafiou voce!", QudTheme.AccentMagenta, QudTheme.PanelBg);
        if (!string.IsNullOrWhiteSpace(state.PendingTradeFromName))
            this.Print(2, 25, $"[TROCA] {state.PendingTradeFromName} quer trocar com voce!", QudTheme.AccentGold, QudTheme.PanelBg);

        // Botões clicáveis de Social / Party / PvP
        AddButton(2, 28, "[1] Conv. Grupo", QudTheme.AccentEmerald, () =>
        {
            if (selected is not null) _network.EnqueueSend(new PartyIntent("invite", selected.Id));
        }, fixedWidth: 19);

        var partyBtnLabel = state.PendingPartyInvite is not null ? "[2] Aceit. Grupo" : "[2] Sair Grupo";
        AddButton(22, 28, partyBtnLabel, QudTheme.AccentEmerald, () =>
        {
            if (state.PendingPartyInvite is not null) _network.EnqueueSend(new PartyIntent("accept"));
            else if (state.Party is not null) _network.EnqueueSend(new PartyIntent("leave"));
        }, fixedWidth: 20);

        AddButton(43, 28, "[3] Duelo Safe", QudTheme.AccentMagenta, () =>
        {
            if (selected is not null) _network.EnqueueSend(new DuelRequestIntent("challenge", selected.Id));
        }, fixedWidth: 20);

        AddButton(2, 30, "[4] Aceit. Duelo", QudTheme.AccentMagenta, () =>
        {
            if (state.PendingDuelInvite is not null)
            {
                _network.EnqueueSend(new DuelRequestIntent("accept", state.PendingDuelInvite.FromPlayerId));
                _network.ClearPendingDuelInvite();
                _overlay = ActiveOverlay.None;
            }
        }, fixedWidth: 19);

        AddButton(22, 30, !string.IsNullOrWhiteSpace(state.PendingTradeFromId) ? "[5] Aceit. Troca" : "[5] Pedir Troca", QudTheme.AccentGold, () =>
        {
            if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId)) _network.EnqueueSend(new TradeIntent("accept"));
            else if (selected is not null) _network.EnqueueSend(new TradeIntent("request", selected.Id));
        }, fixedWidth: 20);

        AddButton(43, 30, "[6] Atacar PvP!", QudTheme.AccentCrimson, () =>
        {
            if (selected is not null)
            {
                _network.EnqueueSend(new PvpAttackIntent(selected.Id));
                _overlay = ActiveOverlay.None;
            }
        }, fixedWidth: 20);

        AddButton(52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderTradeOverlay(TradeSessionDto trade, CharacterSheetMessage? sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"TROCA SEGURA 2 ETAPAS com {trade.PartnerName}", QudTheme.BorderGold);

        var selfStatus = trade.SelfConfirmed ? "[CONFIRMADO]" : (trade.SelfLocked ? "[TRAVADO]" : "[ABERTO]");
        var partnerStatus = trade.PartnerConfirmed ? "[CONFIRMADO]" : (trade.PartnerLocked ? "[TRAVADO]" : "[ABERTO]");

        this.Print(2, 2, $"SUA OFERTA {selfStatus}", trade.SelfLocked ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(34, 2, $"PARCEIRO {partnerStatus}", trade.PartnerLocked ? QudTheme.AccentEmerald : QudTheme.AccentCyan, QudTheme.PanelBg);

        this.Print(2, 3, $"Ouro: {trade.SelfOfferGold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        AddButton(15, 3, "-10g", QudTheme.AccentAmber, () =>
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: Math.Max(0, trade.SelfOfferGold - 10))));
        AddButton(22, 3, "+10g", QudTheme.AccentEmerald, () =>
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: Math.Min(sheet?.Gold ?? 0, trade.SelfOfferGold + 10))));

        this.Print(34, 3, $"Ouro parceiro: {trade.PartnerOfferGold}g", QudTheme.AccentGold, QudTheme.PanelBg);

        for (var i = 0; i < 6; i++)
        {
            if (i < trade.SelfOfferItems.Count)
                this.Print(2, 5 + i, AsciiUiHelpers.Truncate($"- {trade.SelfOfferItems[i].Name}", 30), GetRarityColor(trade.SelfOfferItems[i].Rarity), QudTheme.PanelBg);
            if (i < trade.PartnerOfferItems.Count)
                this.Print(34, 5 + i, AsciiUiHelpers.Truncate($"- {trade.PartnerOfferItems[i].Name}", 30), GetRarityColor(trade.PartnerOfferItems[i].Rarity), QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, 2, 13, 62);
        this.Print(2, 14, $"SUA MOCHILA (Ouro: {sheet?.Gold ?? 0}g — clique p/ ofertar/remover):", QudTheme.AccentCyan, QudTheme.PanelBg);

        if (sheet is not null && sheet.Inventory.Count > 0)
        {
            _tradeInvCursor = Math.Clamp(_tradeInvCursor, 0, sheet.Inventory.Count - 1);
            var start = Math.Max(0, _tradeInvCursor - 5);
            var visible = Math.Min(11, sheet.Inventory.Count - start);
            for (var i = 0; i < visible; i++)
            {
                var idx = start + i;
                var item = sheet.Inventory[idx];
                var offered = trade.SelfOfferItems.Any(o => o.Id == item.Id);
                var hovered = AddRowHotspot(2, 16 + i, 62, () =>
                {
                    _tradeInvCursor = idx;
                    _network.EnqueueSend(new TradeIntent(offered ? "remove_item" : "add_item", ItemId: item.Id));
                }, "Clique para adicionar ou remover da troca");

                var marker = idx == _tradeInvCursor ? ">" : " ";
                var line = $"{marker} {(offered ? "[OFERTADO] " : "")}[{item.Rarity}] {item.Name}";
                var bg = hovered ? QudTheme.HoverBg : (idx == _tradeInvCursor ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(2, 16 + i, AsciiUiHelpers.Truncate(line, 62).PadRight(62), idx == _tradeInvCursor ? QudTheme.AccentGold : (offered ? QudTheme.AccentEmerald : QudTheme.TextPrimary), bg);
            }
        }

        var stepBanner = trade.State == TradeState.BothLocked
            ? "ETAPA 2: AMBOS TRAVADOS! Clique em [CONFIRMAR] para concluir!"
            : "ETAPA 1: Ajuste itens/ouro e clique em [TRAVAR] sua oferta.";
        this.Print(2, 30, AsciiUiHelpers.Truncate(stepBanner, 62), trade.State == TradeState.BothLocked ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);

        AddButton(2, 33, trade.SelfLocked ? "[L] Destravar" : "[L] Travar (Etapa 1)", QudTheme.AccentGold, () =>
            _network.EnqueueSend(new TradeIntent(trade.SelfLocked ? "unlock" : "lock")), isActive: trade.SelfLocked);

        AddButton(26, 33, "[F] CONFIRMAR", trade.State == TradeState.BothLocked ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
            _network.EnqueueSend(new TradeIntent("confirm")));

        AddButton(46, 33, "[ESC] Cancelar", QudTheme.AccentCrimson, () =>
        {
            _network.EnqueueSend(new TradeIntent("cancel"));
            _overlay = ActiveOverlay.None;
        });
    }
}
