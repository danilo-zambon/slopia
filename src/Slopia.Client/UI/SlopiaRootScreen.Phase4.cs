using System.Text;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private readonly StringBuilder _npcInputBuffer = new();
    private readonly List<(string Speaker, string Text, bool IsPlayer)> _npcDialogHistory = [];
    private string? _npcHistoryOwnerId;
    private int _npcHistorySyncedVersion = -1;

    private void SyncNpcDialogHistory(NpcDialogStateDto dialog, int version)
    {
        if (!string.Equals(_npcHistoryOwnerId, dialog.NpcId, StringComparison.OrdinalIgnoreCase))
        {
            _npcDialogHistory.Clear();
            _npcHistoryOwnerId = dialog.NpcId;
            _npcHistorySyncedVersion = -1;
        }

        if (version != _npcHistorySyncedVersion && !string.IsNullOrWhiteSpace(dialog.LastReply))
        {
            _npcHistorySyncedVersion = version;
            _npcDialogHistory.Add((dialog.NpcName, dialog.LastReply, false));
            if (_npcDialogHistory.Count > 24)
                _npcDialogHistory.RemoveAt(0);
        }
    }

    private void SendNpcDialogMessage(string npcId, string rawText)
    {
        var text = rawText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        _npcDialogHistory.Add(("Voce", text, true));
        if (_npcDialogHistory.Count > 24)
            _npcDialogHistory.RemoveAt(0);

        _network.EnqueueSend(new NpcChatIntent(npcId, text));
    }

    private bool HandleNpcDialogKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        var dialog = state.ActiveNpcDialog;
        if (dialog is null)
        {
            _npcTalkInputActive = false;
            _overlay = ActiveOverlay.None;
            return true;
        }

        // Entrada de texto dedicada DENTRO da janela de diálogo do NPC (totalmente separada do chat!)
        if (_npcTalkInputActive)
        {
            if (keyboard.IsKeyPressed(Keys.Escape))
            {
                _npcTalkInputActive = false;
                _npcInputBuffer.Clear();
                return true;
            }

            if (TryHandleClipboard(keyboard, _npcInputBuffer, 90))
                return true;

            if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var msg = _npcInputBuffer.ToString().Trim();
                if (!string.IsNullOrEmpty(msg))
                {
                    SendNpcDialogMessage(dialog.NpcId, msg);
                }
                _npcInputBuffer.Clear();
                _npcTalkInputActive = false;
                return true;
            }

            if (keyboard.IsKeyPressed(Keys.Back) && _npcInputBuffer.Length > 0)
            {
                _npcInputBuffer.Length--;
                return true;
            }

            foreach (var key in keyboard.KeysPressed)
            {
                if (key.Character >= 32 && key.Character <= 126 && _npcInputBuffer.Length < 90)
                    _npcInputBuffer.Append(key.Character);
            }

            return true;
        }

        if (keyboard.IsKeyPressed(Keys.F))
        {
            _npcTalkInputActive = true;
            _chatInputActive = false;
            _npcInputBuffer.Clear();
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
            {
                _socialCursor = (_socialCursor - 1 + others.Count) % others.Count;
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
            {
                _socialCursor = (_socialCursor + 1) % others.Count;
                return true;
            }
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

        return false;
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

    private void RenderNpcDialogOverlay(NpcDialogStateDto dialog, CharacterSheetMessage? sheet, int dialogVersion)
    {
        SyncNpcDialogHistory(dialog, dialogVersion);

        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"DIALOGO COM NPC: {dialog.NpcName} ({dialog.RoleLabel})", QudTheme.BorderGold);

        var repColor = dialog.Reputation >= 20 ? QudTheme.AccentEmerald : (dialog.Reputation <= -20 ? QudTheme.AccentCrimson : QudTheme.AccentGold);
        var originTag = dialog.GeneratedByLlm ? "[IA Local]" : "[NPC]";
        this.Print(ox + 2, 2, $"Reputacao: {dialog.Reputation} ({dialog.ReputationLabel}) | Ouro: {sheet?.Gold ?? 0}g {originTag}", repColor, QudTheme.PanelBg);

        // ===== CAIXA DE CONVERSA DEDICADA DO NPC (FORA DO CHAT!) =====
        var convBg = new Color(16, 22, 34);
        AsciiUiHelpers.DrawBox(this, ox + 2, 3, 62, 11, "CONVERSA DIRETA", _npcTalkInputActive ? QudTheme.BorderGold : QudTheme.BorderTeal, convBg);

        var wrappedConv = new List<(string Text, Color Color)>();
        foreach (var entry in _npcDialogHistory.TakeLast(6))
        {
            var prefix = entry.IsPlayer ? "Voce: " : $"{AsciiUiHelpers.Truncate(entry.Speaker, 14)}: ";
            var col = entry.IsPlayer ? QudTheme.AccentCyan : QudTheme.AccentGold;
            var lines = AsciiUiHelpers.WrapText(prefix + entry.Text, 58, maxLines: 3);
            foreach (var ln in lines)
                wrappedConv.Add((ln, col));
        }

        var visibleConv = wrappedConv.TakeLast(6).ToList();
        for (var i = 0; i < visibleConv.Count; i++)
        {
            this.Print(ox + 4, 4 + i, visibleConv[i].Text.PadRight(58), visibleConv[i].Color, convBg);
        }

        // Campo de digitação embutido dentro da janela do NPC!
        if (_npcTalkInputActive)
        {
            var typed = $"Voce> {AsciiUiHelpers.ToSafeAscii(_npcInputBuffer.ToString())}_";
            if (typed.Length > 58) typed = typed[^58..];
            this.Print(ox + 4, 11, typed.PadRight(58), QudTheme.AccentGold, QudTheme.HeaderBg);
            this.Print(ox + 4, 12, "[ENTER] Enviar mensagem ao NPC | [ESC] Cancelar digitacao", QudTheme.TextDim, convBg);
        }
        else
        {
            var inputHover = AddRowHotspot(ox + 4, 11, 58, () =>
            {
                _npcTalkInputActive = true;
                _chatInputActive = false;
                _npcInputBuffer.Clear();
            }, "Clique ou aperte [F] para conversar diretamente com este NPC (fora do chat!)");
            this.Print(ox + 4, 11, "Clique aqui ou aperte [F] para responder ao NPC...".PadRight(58), inputHover ? QudTheme.AccentGold : QudTheme.TextMuted, inputHover ? QudTheme.HoverBg : QudTheme.HeaderBg);

            // Atalhos rápidos de diálogo
            AddButton(ox + 4, 12, "\"Ola!\"", QudTheme.AccentCyan, () => SendNpcDialogMessage(dialog.NpcId, "Ola! Quais sao as novidades?"), fixedWidth: 9);
            AddButton(ox + 14, 12, "\"Desconto?\"", QudTheme.AccentGold, () => SendNpcDialogMessage(dialog.NpcId, "Pode me fazer um desconto especial?"), fixedWidth: 13);
            AddButton(ox + 28, 12, "\"Alguma missao?\"", QudTheme.AccentMagenta, () => SendNpcDialogMessage(dialog.NpcId, "Voce tem alguma missao para mim?"), fixedWidth: 18);
            AddButton(ox + 47, 12, "\"Precos?\"", QudTheme.AccentEmerald, () => SendNpcDialogMessage(dialog.NpcId, "Como estao os precos hoje?"), fixedWidth: 12);
        }

        this.Print(ox + 2, 14, AsciiUiHelpers.Truncate($"Economia: {dialog.PriceModifierSummary}", 62), QudTheme.AccentCyan, QudTheme.PanelBg);
        var curState = _network.GetFullStateSnapshot();
        if (string.Equals(curState.NpcStreamingNpcId, dialog.NpcId, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(curState.NpcStreamingText))
        {
            this.Print(ox + 2, 15, AsciiUiHelpers.Truncate($"[AO VIVO] {curState.NpcStreamingText}", 62), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (dialog.ServiceRefused)
            this.Print(ox + 2, 15, "[ATENDIMENTO RECUSADO POR REPUTACAO HOSTIL]", QudTheme.AccentCrimson, QudTheme.PanelBg);

        if (dialog.Quest is not null)
        {
            var q = dialog.Quest;
            var qStatus = q.IsCompleted
                ? "[CONCLUIDA]"
                : (q.IsAccepted
                    ? (q.Progress >= q.Goal ? "[PRONTA!]" : $"[{q.Progress}/{q.Goal}]")
                    : "[DISPONIVEL]");
            var fullQuestTip = $"MISSAO: {q.Title} {qStatus} - {q.Description} (+{q.RewardGold}g, +{q.RewardXp} XP)";
            AddRowHotspot(ox + 2, 16, 62, () => { }, fullQuestTip);
            this.Print(ox + 2, 16, AsciiUiHelpers.Truncate($"MISSAO: {q.Title} {qStatus} (+{q.RewardGold}g +{q.RewardXp}XP)", 62), QudTheme.AccentMagenta, QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 17, 62);

        if (dialog.ShopOffers.Count > 0)
        {
            this.Print(ox + 2, 18, "LOJA DETERMINISTICA (clique no item para selecionar):", QudTheme.AccentGold, QudTheme.PanelBg);
            _shopCursor = Math.Clamp(_shopCursor, 0, dialog.ShopOffers.Count - 1);
            for (var i = 0; i < Math.Min(6, dialog.ShopOffers.Count); i++)
            {
                var idx = i;
                var o = dialog.ShopOffers[idx];
                var hovered = AddRowHotspot(ox + 2, 19 + idx, 62, () => _shopCursor = idx, $"[{o.Rarity}] {o.Name} ({o.BuyPrice}g | Estoque {o.Stock}/{o.TargetStock}): {o.Description}");
                var sel = idx == _shopCursor;
                var marker = sel ? ">" : " ";
                var tag = o.IsProtectionAmulet ? " [PROT]" : (o.IsConsumable ? " [CONS]" : "");
                var line = $"{marker} {o.Name}{tag} - {o.BuyPrice}g (Est:{o.Stock}/{o.TargetStock})";
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(ox + 2, 19 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : GetRarityColor(o.Rarity), bg);
            }

            var selOffer = dialog.ShopOffers[_shopCursor];
            AsciiUiHelpers.DrawDivider(this, ox + 2, 26, 62);
            AsciiUiHelpers.PrintWrapped(this, ox + 2, 27, 62, 2, $"{selOffer.Name}: {selOffer.Description}", QudTheme.TextPrimary, QudTheme.PanelBg);

            AddButton(ox + 2, 30, "[B] Comprar", QudTheme.AccentEmerald, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "buy", selOffer.TemplateId)),
                tooltip: $"Comprar {selOffer.Name} por {selOffer.BuyPrice}g");

            if (sheet is { Inventory.Count: > 0 })
            {
                var firstItem = sheet.Inventory[0];
                AddButton(ox + 17, 30, "[V] Vender 1o Item", QudTheme.AccentGold, () =>
                    _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "sell", firstItem.Id)),
                    tooltip: $"Vender {firstItem.Name} para {dialog.NpcName}");
            }
        }
        else
        {
            this.Print(ox + 2, 20, "Este NPC oferece conversa, missoes dinamicas e auxilio tatico!", QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        // Botões interativos de ação com NPC
        AddButton(ox + 2, 33, "[F] Falar", QudTheme.AccentCyan, () =>
        {
            _npcTalkInputActive = true;
            _chatInputActive = false;
            _npcInputBuffer.Clear();
        }, isActive: _npcTalkInputActive, tooltip: "Digitar mensagem diretamente nesta janela de dialogo");

        if (dialog.Quest is not null && !dialog.Quest.IsCompleted)
        {
            var ready = dialog.Quest.IsAccepted && dialog.Quest.Progress >= dialog.Quest.Goal;
            AddButton(ox + 15, 33, ready ? "[Q] Entregar" : "[Q] Missao", QudTheme.AccentMagenta, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, ready ? "complete_quest" : "accept_quest")),
                tooltip: "Aceitar ou concluir a missao do NPC");
        }

        if (dialog.AllowedActions.Contains("join_party_assist"))
        {
            AddButton(ox + 32, 33, "[H] Auxilio", QudTheme.AccentEmerald, () =>
                _network.EnqueueSend(new ShopTransactionIntent(dialog.NpcId, "request_assist")),
                tooltip: "Pedir para a Guarda lutar ao seu lado");
        }

        AddButton(ox + 51, 33, "[ESC] Fechar", QudTheme.TextMuted, () =>
        {
            _npcTalkInputActive = false;
            _network.ClearNpcDialog();
            _overlay = ActiveOverlay.None;
        });
    }

    private int _socialSubTab; // 0 = Grupo/PvP | 1 = Guilda & Cofre | 2 = Placar de Lideres (/ranking)

    private void RenderSocialOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "SOCIAL: GRUPO, GUILDA, RANKING & PVP", QudTheme.BorderBright);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.SocialParty);

        AddButton(ox + 2, 2, "Grupo/PvP", _socialSubTab == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, () => _socialSubTab = 0, isActive: _socialSubTab == 0, fixedWidth: 13);
        AddButton(ox + 16, 2, "Guilda & Cofre", _socialSubTab == 1 ? QudTheme.AccentEmerald : QudTheme.TextMuted, () =>
        {
            _socialSubTab = 1;
            _network.EnqueueSend(new GuildIntent("open"));
        }, isActive: _socialSubTab == 1, fixedWidth: 18);
        AddButton(ox + 35, 2, "Ranking / Raides", _socialSubTab == 2 ? QudTheme.AccentMagenta : QudTheme.TextMuted, () =>
        {
            _socialSubTab = 2;
            _network.EnqueueSend(new RequestRankingIntent());
        }, isActive: _socialSubTab == 2, fixedWidth: 20);

        if (_socialSubTab == 1)
        {
            RenderGuildSubTab(ox, state);
            return;
        }
        if (_socialSubTab == 2)
        {
            RenderRankingSubTab(ox, state);
            return;
        }

        var world = state.World!;
        var others = world.Players.Where(p => p.Id != world.Self.Id).ToList();

        this.Print(ox + 2, 3, $"JOGADORES ONLINE ({others.Count} outros - clique para selecionar):", QudTheme.AccentGold, QudTheme.PanelBg);
        if (others.Count == 0)
        {
            this.Print(ox + 4, 4, "Nenhum outro jogador conectado no momento.", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            _socialCursor = Math.Clamp(_socialCursor, 0, others.Count - 1);
            for (var i = 0; i < Math.Min(10, others.Count); i++)
            {
                var idx = i;
                var p = others[idx];
                var hovered = AddRowHotspot(ox + 2, 4 + idx, 62, () => _socialCursor = idx, $"Selecionar {p.Name}");
                var sel = idx == _socialCursor;
                var dist = new GridPos(world.Self.X, world.Self.Y).ManhattanDistance(new GridPos(p.X, p.Y));
                var lockTag = p.CombatLockSeconds > 0 ? $" [TRAVA:{p.CombatLockSeconds}s]" : "";
                var line = $"{(sel ? ">" : " ")} {p.Name} Nv.{p.Level} Vida:{p.Hp}/{p.MaxHp} Dist:{dist}{lockTag}";
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(ox + 2, 4 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextPrimary, bg);
            }
        }

        var selected = others.Count > 0 ? others[_socialCursor] : null;
        AsciiUiHelpers.DrawDivider(this, ox + 2, 16, 62);

        if (state.Party is not null)
        {
            this.Print(ox + 2, 17, $"SEU GRUPO ({state.Party.Members.Count}/5):", QudTheme.AccentEmerald, QudTheme.PanelBg);
            var y = 18;
            foreach (var m in state.Party.Members.Take(5))
            {
                var crown = m.PlayerId == state.Party.LeaderId ? "[LIDER] " : "";
                this.Print(ox + 4, y++, AsciiUiHelpers.Truncate($"{crown}{m.Name} Nv.{m.Level} Vida:{m.Hp}/{m.MaxHp} Mana:{m.Mp}/{m.MaxMp}", 58), QudTheme.TextPrimary, QudTheme.PanelBg);
            }
        }
        else if (state.PendingPartyInvite is not null)
        {
            this.Print(ox + 2, 17, $"CONVITE DE GRUPO de {state.PendingPartyInvite.FromPlayerName}!", QudTheme.AccentGold, QudTheme.PanelBg);
        }
        else
        {
            this.Print(ox + 2, 17, "Voce nao esta em um grupo no momento.", QudTheme.TextDim, QudTheme.PanelBg);
        }

        if (state.PendingDuelInvite is not null)
            this.Print(ox + 2, 24, $"[DUELO] {state.PendingDuelInvite.FromPlayerName} desafiou voce!", QudTheme.AccentMagenta, QudTheme.PanelBg);
        if (!string.IsNullOrWhiteSpace(state.PendingTradeFromName))
            this.Print(ox + 2, 25, $"[TROCA] {state.PendingTradeFromName} quer trocar com voce!", QudTheme.AccentGold, QudTheme.PanelBg);

        // Botões clicáveis de Social / Party / PvP
        AddButton(ox + 2, 28, "[1] Conv. Grupo", QudTheme.AccentEmerald, () =>
        {
            if (selected is not null) _network.EnqueueSend(new PartyIntent("invite", selected.Id));
        }, fixedWidth: 19);

        var partyBtnLabel = state.PendingPartyInvite is not null ? "[2] Aceit. Grupo" : "[2] Sair Grupo";
        AddButton(ox + 22, 28, partyBtnLabel, QudTheme.AccentEmerald, () =>
        {
            if (state.PendingPartyInvite is not null) _network.EnqueueSend(new PartyIntent("accept"));
            else if (state.Party is not null) _network.EnqueueSend(new PartyIntent("leave"));
        }, fixedWidth: 20);

        AddButton(ox + 43, 28, "[3] Duelo Safe", QudTheme.AccentMagenta, () =>
        {
            if (selected is not null) _network.EnqueueSend(new DuelRequestIntent("challenge", selected.Id));
        }, fixedWidth: 20);

        AddButton(ox + 2, 30, "[4] Aceit. Duelo", QudTheme.AccentMagenta, () =>
        {
            if (state.PendingDuelInvite is not null)
            {
                _network.EnqueueSend(new DuelRequestIntent("accept", state.PendingDuelInvite.FromPlayerId));
                _network.ClearPendingDuelInvite();
                _overlay = ActiveOverlay.None;
            }
        }, fixedWidth: 19);

        AddButton(ox + 22, 30, !string.IsNullOrWhiteSpace(state.PendingTradeFromId) ? "[5] Aceit. Troca" : "[5] Pedir Troca", QudTheme.AccentGold, () =>
        {
            if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId)) _network.EnqueueSend(new TradeIntent("accept"));
            else if (selected is not null) _network.EnqueueSend(new TradeIntent("request", selected.Id));
        }, fixedWidth: 20);

        AddButton(ox + 43, 30, "[6] Atacar PvP!", QudTheme.AccentCrimson, () =>
        {
            if (selected is not null)
            {
                _network.EnqueueSend(new PvpAttackIntent(selected.Id));
                _overlay = ActiveOverlay.None;
            }
        }, fixedWidth: 20);

        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderGuildSubTab(int ox, ClientStateSnapshot state)
    {
        var gState = state.GuildState;
        var g = gState?.Guild;
        AsciiUiHelpers.DrawDivider(this, ox + 2, 3, 62);

        if (g is null)
        {
            this.Print(ox + 3, 5, "Voce ainda nao pertence a nenhuma Guilda.", QudTheme.TextMuted, QudTheme.PanelBg);
            if (!string.IsNullOrWhiteSpace(gState?.PendingInviteGuildName))
            {
                this.Print(ox + 3, 7, $"CONVITE PENDENTE: {gState.PendingInviteGuildName}", QudTheme.AccentGold, QudTheme.PanelBg);
                AddButton(ox + 3, 9, "Aceitar Convite de Guilda", QudTheme.AccentEmerald, () => _network.EnqueueSend(new GuildIntent("accept")), isActive: true, fixedWidth: 28);
            }
            var selfName = state.World?.Self.Name ?? "Heroi";
            var autoTag = new string(selfName.ToUpperInvariant().Where(char.IsLetterOrDigit).Take(3).ToArray());
            if (autoTag.Length < 2) autoTag = "SLP";
            AddButton(ox + 3, 12, $"Fundar Guilda [{autoTag}] (200g)", QudTheme.AccentGold, () =>
                _network.EnqueueSend(new GuildIntent("create", $"Ordem de {selfName}", autoTag)), fixedWidth: 34, tooltip: "Cria sua Guilda com [TAG] exibida no mapa/chat e Cofre compartilhado (custa 200g)");
            this.Print(ox + 3, 15, "Canal da Guilda no chat: /guild <mensagem>", QudTheme.AccentCyan, QudTheme.PanelBg);
        }
        else
        {
            this.Print(ox + 3, 4, $"[{g.Tag}] {g.Name}  |  Cofre: {g.VaultGold}g  |  Itens: {g.VaultItems.Count}/36", QudTheme.AccentGold, QudTheme.PanelBg);
            AddButton(ox + 3, 6, "+50g Cofre", QudTheme.AccentEmerald, () => _network.EnqueueSend(new GuildIntent("deposit_gold", GoldAmount: 50)), fixedWidth: 13);
            AddButton(ox + 17, 6, "-50g Cofre", QudTheme.AccentAmber, () => _network.EnqueueSend(new GuildIntent("withdraw_gold", GoldAmount: 50)), fixedWidth: 13);
            AddButton(ox + 31, 6, "Sair Guilda", QudTheme.AccentCrimson, () => _network.EnqueueSend(new GuildIntent("leave")), fixedWidth: 14);

            this.Print(ox + 3, 8, $"MEMBROS ({g.Members.Count}):", QudTheme.AccentCyan, QudTheme.PanelBg);
            for (var i = 0; i < Math.Min(8, g.Members.Count); i++)
            {
                var m = g.Members[i];
                var st = m.IsOnline ? "ON " : "OFF";
                this.Print(ox + 4, 9 + i, AsciiUiHelpers.Truncate($"[{st}] [{m.Role}] {m.PlayerName} Nv.{m.Level}", 58), m.IsOnline ? QudTheme.AccentEmerald : QudTheme.TextDim, QudTheme.PanelBg);
            }

            AsciiUiHelpers.DrawDivider(this, ox + 2, 18, 62);
            this.Print(ox + 3, 19, "LOG AUDITAVEL DO COFRE DA GUILDA:", QudTheme.AccentGold, QudTheme.PanelBg);
            for (var l = 0; l < Math.Min(9, g.RecentLog.Count); l++)
            {
                var lg = g.RecentLog[l];
                this.Print(ox + 4, 20 + l, AsciiUiHelpers.Truncate($"{lg.ActorName}: {lg.ActionSummary}", 58), QudTheme.TextMuted, QudTheme.PanelBg);
            }
        }

        if (!string.IsNullOrWhiteSpace(gState?.StatusNote))
            this.Print(ox + 3, 30, AsciiUiHelpers.Truncate(gState.StatusNote, 60), QudTheme.AccentEmerald, QudTheme.PanelBg);
        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderRankingSubTab(int ox, ClientStateSnapshot state)
    {
        var r = state.RankingState;
        AsciiUiHelpers.DrawDivider(this, ox + 2, 3, 62);
        if (r is null)
        {
            this.Print(ox + 3, 6, "Carregando Placar de Lideres (/ranking)...", QudTheme.TextMuted, QudTheme.PanelBg);
            return;
        }

        this.Print(ox + 3, 4, "TOP NIVEL DO SERVIDOR:", QudTheme.AccentGold, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(6, r.TopLevel.Count); i++)
        {
            var e = r.TopLevel[i];
            this.Print(ox + 4, 5 + i, AsciiUiHelpers.Truncate($"#{e.Rank} {e.PlayerName} — {e.DetailLabel}", 58), i == 0 ? QudTheme.AccentGold : QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        this.Print(ox + 3, 12, "MELHORES TEMPOS EM RAIDES ENDGAME:", QudTheme.AccentCrimson, QudTheme.PanelBg);
        if (r.BestRaidTimes.Count == 0)
            this.Print(ox + 4, 13, "(Nenhuma Raid concluida ainda — enfrente Raides no mapa!)", QudTheme.TextDim, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(6, r.BestRaidTimes.Count); i++)
        {
            var e = r.BestRaidTimes[i];
            this.Print(ox + 4, 13 + i, AsciiUiHelpers.Truncate($"#{e.Rank} {e.PlayerName} — {e.DetailLabel}", 58), QudTheme.AccentMagenta, QudTheme.PanelBg);
        }

        this.Print(ox + 3, 20, "MAIORES CACADORES (BESTIARIO):", QudTheme.AccentEmerald, QudTheme.PanelBg);
        if (r.TopHunters.Count == 0)
            this.Print(ox + 4, 21, "(Nenhum abate registrado ainda)", QudTheme.TextDim, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(6, r.TopHunters.Count); i++)
        {
            var e = r.TopHunters[i];
            this.Print(ox + 4, 21 + i, AsciiUiHelpers.Truncate($"#{e.Rank} {e.PlayerName} — {e.DetailLabel}", 58), QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        AddButton(ox + 3, 33, "Atualizar (/ranking)", QudTheme.AccentCyan, () => _network.EnqueueSend(new RequestRankingIntent()), fixedWidth: 22);
        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderTradeOverlay(TradeSessionDto trade, CharacterSheetMessage? sheet)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"TROCA SEGURA 2 ETAPAS com {trade.PartnerName}", QudTheme.BorderGold);

        var selfStatus = trade.SelfConfirmed ? "[CONFIRMADO]" : (trade.SelfLocked ? "[TRAVADO]" : "[ABERTO]");
        var partnerStatus = trade.PartnerConfirmed ? "[CONFIRMADO]" : (trade.PartnerLocked ? "[TRAVADO]" : "[ABERTO]");

        this.Print(ox + 2, 2, $"SUA OFERTA {selfStatus}", trade.SelfLocked ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(ox + 34, 2, $"PARCEIRO {partnerStatus}", trade.PartnerLocked ? QudTheme.AccentEmerald : QudTheme.AccentCyan, QudTheme.PanelBg);

        this.Print(ox + 2, 3, $"Ouro: {trade.SelfOfferGold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        AddButton(ox + 15, 3, "-10g", QudTheme.AccentAmber, () =>
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: Math.Max(0, trade.SelfOfferGold - 10))));
        AddButton(ox + 22, 3, "+10g", QudTheme.AccentEmerald, () =>
            _network.EnqueueSend(new TradeIntent("set_gold", Gold: Math.Min(sheet?.Gold ?? 0, trade.SelfOfferGold + 10))));

        this.Print(ox + 34, 3, $"Ouro parceiro: {trade.PartnerOfferGold}g", QudTheme.AccentGold, QudTheme.PanelBg);

        for (var i = 0; i < 6; i++)
        {
            if (i < trade.SelfOfferItems.Count)
                this.Print(ox + 2, 5 + i, AsciiUiHelpers.Truncate($"- {trade.SelfOfferItems[i].Name}", 30), GetRarityColor(trade.SelfOfferItems[i].Rarity), QudTheme.PanelBg);
            if (i < trade.PartnerOfferItems.Count)
                this.Print(ox + 34, 5 + i, AsciiUiHelpers.Truncate($"- {trade.PartnerOfferItems[i].Name}", 30), GetRarityColor(trade.PartnerOfferItems[i].Rarity), QudTheme.PanelBg);
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 13, 62);
        this.Print(ox + 2, 14, $"SUA MOCHILA (Ouro: {sheet?.Gold ?? 0}g - clique p/ ofertar/remover):", QudTheme.AccentCyan, QudTheme.PanelBg);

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
                var hovered = AddRowHotspot(ox + 2, 16 + i, 62, () =>
                {
                    _tradeInvCursor = idx;
                    _network.EnqueueSend(new TradeIntent(offered ? "remove_item" : "add_item", ItemId: item.Id));
                }, $"[{item.Rarity}] {item.Name}: {item.Description}");

                var marker = idx == _tradeInvCursor ? ">" : " ";
                var line = $"{marker} {(offered ? "[OFERTADO] " : "")}[{item.Rarity}] {item.Name}";
                var bg = hovered ? QudTheme.HoverBg : (idx == _tradeInvCursor ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(ox + 2, 16 + i, AsciiUiHelpers.Truncate(line, 62).PadRight(62), idx == _tradeInvCursor ? QudTheme.AccentGold : (offered ? QudTheme.AccentEmerald : QudTheme.TextPrimary), bg);
            }
        }

        var stepBanner = trade.State == TradeState.BothLocked
            ? "ETAPA 2: AMBOS TRAVADOS! Clique em [CONFIRMAR] para concluir!"
            : "ETAPA 1: Ajuste itens/ouro e clique em [TRAVAR] sua oferta.";
        this.Print(ox + 2, 30, AsciiUiHelpers.Truncate(stepBanner, 62), trade.State == TradeState.BothLocked ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);

        AddButton(ox + 2, 33, trade.SelfLocked ? "[L] Destravar" : "[L] Travar (Etapa 1)", QudTheme.AccentGold, () =>
            _network.EnqueueSend(new TradeIntent(trade.SelfLocked ? "unlock" : "lock")), isActive: trade.SelfLocked);

        AddButton(ox + 26, 33, "[F] CONFIRMAR", trade.State == TradeState.BothLocked ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
            _network.EnqueueSend(new TradeIntent("confirm")));

        AddButton(ox + 46, 33, "[ESC] Cancelar", QudTheme.AccentCrimson, () =>
        {
            _network.EnqueueSend(new TradeIntent("cancel"));
            _overlay = ActiveOverlay.None;
        });
    }
}
