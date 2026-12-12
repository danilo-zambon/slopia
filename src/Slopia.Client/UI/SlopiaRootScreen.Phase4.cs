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
            {
                _network.EnqueueSend(new TradeIntent("accept"));
            }
            else if (selected is not null)
            {
                _network.EnqueueSend(new TradeIntent("request", selected.Id));
            }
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
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"NPC: {dialog.NpcName} ({dialog.RoleLabel}) [ESC fecha]", Color.Gold);

        var repColor = dialog.Reputation >= 20 ? Color.LimeGreen : (dialog.Reputation <= -20 ? Color.Red : Color.Yellow);
        var originTag = dialog.GeneratedByLlm ? "[IA Local]" : "[NPC]";
        this.Print(2, 2, $"Reputacao: {dialog.Reputation} ({dialog.ReputationLabel})  |  Ouro: {sheet?.Gold ?? 0}g  {originTag}", repColor);

        // Quebra a fala do NPC em até 3 linhas limpas
        var safeReply = AsciiUiHelpers.ToSafeAscii(dialog.LastReply);
        var y = 4;
        for (var offset = 0; offset < safeReply.Length && y <= 6; offset += 60)
        {
            var len = Math.Min(60, safeReply.Length - offset);
            this.Print(2, y++, safeReply.Substring(offset, len), Color.White);
        }

        this.Print(2, 8, AsciiUiHelpers.Truncate($"Economia: {dialog.PriceModifierSummary}", 62), Color.Cyan);
        if (dialog.ServiceRefused)
        {
            this.Print(2, 9, "[ATENDIMENTO RECUSADO POR REPUTACAO HOSTIL]", Color.Red);
        }

        // Missão Dinâmica
        if (dialog.Quest is not null)
        {
            var q = dialog.Quest;
            var qStatus = q.IsCompleted
                ? "[CONCLUIDA]"
                : (q.IsAccepted
                    ? (q.Progress >= q.Goal ? "[PRONTA! Pressione Q]" : $"[EM ANDAMENTO {q.Progress}/{q.Goal}]")
                    : "[DISPONIVEL! Pressione Q]");
            this.Print(2, 11, AsciiUiHelpers.Truncate($"MISSAO: {q.Title} {qStatus}", 62), Color.MediumOrchid);
            this.Print(2, 12, AsciiUiHelpers.Truncate($"{q.Description} (+{q.RewardGold}g, +{q.RewardXp} XP)", 62), Color.LightGray);
        }

        this.Print(2, 14, new string('-', 62), Color.DarkGray);

        if (dialog.ShopOffers.Count > 0)
        {
            this.Print(2, 15, "LOJA DETERMINISTICA ([ENTER/B] Comprar | [V] Vender 1o item):", Color.Gold);
            _shopCursor = Math.Clamp(_shopCursor, 0, dialog.ShopOffers.Count - 1);
            for (var i = 0; i < Math.Min(8, dialog.ShopOffers.Count); i++)
            {
                var o = dialog.ShopOffers[i];
                var sel = i == _shopCursor;
                var marker = sel ? ">" : " ";
                var tag = o.IsProtectionAmulet ? " [AOL]" : (o.IsConsumable ? " [CONS]" : "");
                var line = $"{marker} {o.Name}{tag} - {o.BuyPrice}g (Base:{o.BasePrice}g | Est:{o.Stock}/{o.TargetStock})";
                this.Print(2, 17 + i, AsciiUiHelpers.Truncate(line, 62), sel ? Color.Yellow : GetRarityColor(o.Rarity));
            }

            var selOffer = dialog.ShopOffers[_shopCursor];
            this.Print(2, 26, new string('-', 62), Color.DarkGray);
            this.Print(2, 27, AsciiUiHelpers.Truncate(selOffer.Description, 62), Color.White);
            if (sheet is { Inventory.Count: > 0 })
            {
                this.Print(2, 29, AsciiUiHelpers.Truncate($"[V] Vender da mochila: {sheet.Inventory[0].Name}", 62), Color.LightGreen);
            }
        }
        else
        {
            this.Print(2, 16, "Este NPC nao vende itens, mas oferece missoes e auxilio!", Color.LightSteelBlue);
            if (dialog.AllowedActions.Contains("join_party_assist"))
            {
                this.Print(2, 18, "[H] Pedir auxilio em combate (entra como aliado BTA!)", Color.LimeGreen);
            }
        }

        this.Print(2, 33, "[F] Falar livremente (IA)  [Q] Missao  [H] Auxilio Guarda", Color.Cyan);
        this.Print(2, 34, "[ENTER/B] Comprar  [V] Vender  [ESC] Fechar", Color.Gray);
    }

    private void RenderSocialOverlay(ClientStateSnapshot state)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "SOCIAL: PARTY, DUELOS, TROCA & PVP [ESC fecha]", Color.Cyan);

        var world = state.World!;
        var others = world.Players.Where(p => p.Id != world.Self.Id).ToList();

        this.Print(2, 2, $"JOGADORES ONLINE ({others.Count} outros | Setas selecionam):", Color.Yellow);
        if (others.Count == 0)
        {
            this.Print(4, 4, "Nenhum outro jogador conectado no momento.", Color.DarkGray);
        }
        else
        {
            _socialCursor = Math.Clamp(_socialCursor, 0, others.Count - 1);
            for (var i = 0; i < Math.Min(10, others.Count); i++)
            {
                var p = others[i];
                var sel = i == _socialCursor;
                var dist = new GridPos(world.Self.X, world.Self.Y).ManhattanDistance(new GridPos(p.X, p.Y));
                var lockTag = p.CombatLockSeconds > 0 ? $" [LOCK:{p.CombatLockSeconds}s]" : "";
                var line = $"{(sel ? ">" : " ")} {p.Name} Lv.{p.Level} HP:{p.Hp}/{p.MaxHp} Dist:{dist}{lockTag}";
                this.Print(2, 4 + i, AsciiUiHelpers.Truncate(line, 62), sel ? Color.Yellow : Color.White);
            }
        }

        this.Print(2, 16, new string('-', 62), Color.DarkGray);
        if (state.Party is not null)
        {
            this.Print(2, 17, $"SEU GRUPO ({state.Party.Members.Count}/5) — [2] Sair do Grupo:", Color.LimeGreen);
            var y = 18;
            foreach (var m in state.Party.Members.Take(5))
            {
                var crown = m.PlayerId == state.Party.LeaderId ? "[LIDER] " : "";
                this.Print(4, y++, AsciiUiHelpers.Truncate($"{crown}{m.Name} Lv.{m.Level} HP:{m.Hp}/{m.MaxHp} MP:{m.Mp}/{m.MaxMp}", 58), Color.LightGreen);
            }
        }
        else if (state.PendingPartyInvite is not null)
        {
            this.Print(2, 17, $"CONVITE DE GRUPO de {state.PendingPartyInvite.FromPlayerName}! Pressione [2] para Aceitar.", Color.Yellow);
        }
        else
        {
            this.Print(2, 17, "Voce nao esta em um grupo (Party).", Color.DarkGray);
        }

        if (state.PendingDuelInvite is not null)
        {
            this.Print(2, 24, $"[DUELO] {state.PendingDuelInvite.FromPlayerName} desafiou voce! [4] Aceitar Duelo.", Color.Magenta);
        }
        if (!string.IsNullOrWhiteSpace(state.PendingTradeFromName))
        {
            this.Print(2, 25, $"[TROCA] {state.PendingTradeFromName} quer trocar! [5] ou [T] Aceitar.", Color.Gold);
        }

        this.Print(2, 28, "ACOES RAPIDAS (para o jogador selecionado):", Color.LightSteelBlue);
        this.Print(2, 29, "[1] Convidar p/ Grupo    [2] Aceitar / Sair do Grupo", Color.LimeGreen);
        this.Print(2, 30, "[3] Desafiar Duelo Safe  [4] Aceitar Duelo Pendente", Color.Magenta);
        this.Print(2, 31, "[5] Pedir/Aceitar Troca  [6] Atacar PvP Aberto (Zona PvP!)", Color.Red);
        this.Print(2, 34, "Chat: /g Global | /l Local | /p Grupo | /w Nome msg  [ESC] Voltar", Color.Gray);
    }

    private void RenderTradeOverlay(TradeSessionDto trade, CharacterSheetMessage? sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"TROCA SEGURA 2 ETAPAS com {trade.PartnerName} [ESC cancela]", Color.Gold);

        var selfStatus = trade.SelfConfirmed ? "[CONFIRMADO]" : (trade.SelfLocked ? "[TRAVADO]" : "[ABERTO]");
        var partnerStatus = trade.PartnerConfirmed ? "[CONFIRMADO]" : (trade.PartnerLocked ? "[TRAVADO]" : "[ABERTO]");

        this.Print(2, 2, $"SUA OFERTA {selfStatus}", trade.SelfLocked ? Color.LimeGreen : Color.Yellow);
        this.Print(34, 2, $"PARCEIRO {partnerStatus}", trade.PartnerLocked ? Color.LimeGreen : Color.Cyan);

        this.Print(2, 3, $"Ouro ofertado: {trade.SelfOfferGold}g", Color.Gold);
        this.Print(34, 3, $"Ouro parceiro: {trade.PartnerOfferGold}g", Color.Gold);

        for (var i = 0; i < 6; i++)
        {
            if (i < trade.SelfOfferItems.Count)
                this.Print(2, 5 + i, AsciiUiHelpers.Truncate($"- {trade.SelfOfferItems[i].Name}", 30), GetRarityColor(trade.SelfOfferItems[i].Rarity));
            if (i < trade.PartnerOfferItems.Count)
                this.Print(34, 5 + i, AsciiUiHelpers.Truncate($"- {trade.PartnerOfferItems[i].Name}", 30), GetRarityColor(trade.PartnerOfferItems[i].Rarity));
        }

        this.Print(2, 13, new string('-', 62), Color.DarkGray);
        this.Print(2, 14, $"SUA MOCHILA (Ouro total: {sheet?.Gold ?? 0}g | [ENTER] add/rem):", Color.LightSteelBlue);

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
                var marker = idx == _tradeInvCursor ? ">" : " ";
                var line = $"{marker} {(offered ? "[OFERTADO] " : "")}[{item.Rarity}] {item.Name}";
                this.Print(2, 16 + i, AsciiUiHelpers.Truncate(line, 62), idx == _tradeInvCursor ? Color.Yellow : (offered ? Color.LimeGreen : Color.White));
            }
        }

        var stepBanner = trade.State == TradeState.BothLocked
            ? "ETAPA 2: AMBOS TRAVADOS! Pressione [F] para CONFIRMAR (SQLite ACID)!"
            : "ETAPA 1: Ajuste itens/ouro e pressione [L] para TRAVAR sua oferta.";
        this.Print(2, 31, AsciiUiHelpers.Truncate(stepBanner, 62), trade.State == TradeState.BothLocked ? Color.LimeGreen : Color.Yellow);
        this.Print(2, 33, "[ENTER] Add/Rem Item  [ESQ/DIR] Ouro +/-10g", Color.Cyan);
        this.Print(2, 34, "[L] Travar/Destravar  [F] Confirmar Final  [ESC] Cancelar", Color.Gray);
    }
}
