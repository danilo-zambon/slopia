using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

internal sealed class PartySession
{
    public required string PartyId { get; init; }
    public required string LeaderId { get; set; }
    public List<string> MemberIds { get; } = [];
}

internal sealed class ActiveTradeSession
{
    public required string TradeId { get; init; }
    public required string PlayerAId { get; init; }
    public required string PlayerBId { get; init; }
    public List<string> OfferAItemIds { get; } = [];
    public int OfferAGold { get; set; }
    public bool LockedA { get; set; }
    public bool ConfirmedA { get; set; }

    public List<string> OfferBItemIds { get; } = [];
    public int OfferBGold { get; set; }
    public bool LockedB { get; set; }
    public bool ConfirmedB { get; set; }

    public TradeState State => (LockedA && LockedB) ? TradeState.BothLocked : TradeState.Open;

    public bool Involves(string playerId) => PlayerAId == playerId || PlayerBId == playerId;
    public string GetPartnerId(string playerId) => PlayerAId == playerId ? PlayerBId : PlayerAId;

    public void ResetLocksAndConfirms()
    {
        LockedA = false;
        LockedB = false;
        ConfirmedA = false;
        ConfirmedB = false;
    }
}

public sealed partial class WorldSimulation
{
    private const int MaxPartySize = 5;
    private const int LocalChatManhattanRadius = 18;
    private const int MaxTradeDistance = 6;

    private readonly Dictionary<string, PartySession> _parties = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string PartyId, string FromPlayerId)> _pendingPartyInvites = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveTradeSession> _trades = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _pendingTradeRequests = new(StringComparer.Ordinal); // targetId -> requesterId

    private int _partySeq;
    private int _tradeSeq;

    private void HandleChatLocked(ConnectedPlayer player, ChatSendIntent intent, List<OutboundMessage> outbox)
    {
        var raw = intent.Text.Trim();
        if (string.IsNullOrEmpty(raw))
            return;

        if (raw.Length > 160)
            raw = raw[..160];

        // Atalhos slash ergonômicos no chat ASCII
        if (raw.StartsWith('/'))
        {
            if (TryHandleSlashCommandLocked(player, raw, outbox))
                return;
        }

        switch (intent.Channel)
        {
            case ChatChannel.Local:
                SendLocalChatLocked(player, raw, outbox);
                break;

            case ChatChannel.Party:
                SendPartyChatLocked(player, raw, outbox);
                break;

            case ChatChannel.Whisper:
                SendWhisperChatLocked(player, intent.TargetPlayerName ?? string.Empty, raw, outbox);
                break;

            default:
            {
                var gPrefix = !string.IsNullOrWhiteSpace(player.Record.GuildTag) ? $"[{player.Record.GuildTag}] " : "";
                BroadcastLogLocked(outbox, "global", $"[Global] {gPrefix}{player.Record.Name}: {raw}");
                BroadcastSpeechBubbleLocked(player.Record.Id, $"{gPrefix}{player.Record.Name}", raw, player.Record.X, player.Record.Y, player.Record.Z, ChatChannel.Global, isNpc: false, outbox);
                break;
            }
        }
    }

    private bool TryHandleSlashCommandLocked(ConnectedPlayer player, string raw, List<OutboundMessage> outbox)
    {
        var parts = raw.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        var cmd = parts[0].ToLowerInvariant();

        switch (cmd)
        {
            case "/g" or "/global":
                if (parts.Length >= 2)
                {
                    var text = raw[(parts[0].Length)..].Trim();
                    var gPrefix = !string.IsNullOrWhiteSpace(player.Record.GuildTag) ? $"[{player.Record.GuildTag}] " : "";
                    BroadcastLogLocked(outbox, "global", $"[Global] {gPrefix}{player.Record.Name}: {text}");
                    BroadcastSpeechBubbleLocked(player.Record.Id, $"{gPrefix}{player.Record.Name}", text, player.Record.X, player.Record.Y, player.Record.Z, ChatChannel.Global, isNpc: false, outbox);
                }
                return true;

            case "/guild" or "/guilda":
                if (string.IsNullOrWhiteSpace(player.Record.GuildId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Voce nao pertence a uma Guilda. Crie ou aceite convite em [P] Social -> Guilda.")));
                }
                else if (parts.Length >= 2)
                {
                    var text = raw[(parts[0].Length)..].Trim();
                    BroadcastGuildMessageLocked(player.Record.GuildId, $"[GUILD] [{player.Record.GuildTag}] {player.Record.Name}: {text}", outbox);
                }
                return true;

            case "/ranking" or "/rank":
                HandleRequestRankingLocked(player, outbox);
                return true;

            case "/l" or "/local":
                if (parts.Length >= 2)
                {
                    var text = raw[(parts[0].Length)..].Trim();
                    SendLocalChatLocked(player, text, outbox);
                }
                return true;

            case "/p" or "/party":
                if (parts.Length >= 2)
                {
                    var sub = parts[1].ToLowerInvariant();
                    if (sub is "invite" or "convidar" && parts.Length >= 3)
                    {
                        var target = FindPlayerByNameLocked(parts[2]);
                        if (target is null)
                            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Jogador '{parts[2]}' não encontrado.")));
                        else
                            HandlePartyLocked(player, new PartyIntent("invite", target.Record.Id), outbox);
                        return true;
                    }
                    if (sub is "accept" or "aceitar")
                    {
                        HandlePartyLocked(player, new PartyIntent("accept"), outbox);
                        return true;
                    }
                    if (sub is "leave" or "sair")
                    {
                        HandlePartyLocked(player, new PartyIntent("leave"), outbox);
                        return true;
                    }

                    var text = raw[(parts[0].Length)..].Trim();
                    SendPartyChatLocked(player, text, outbox);
                }
                return true;

            case "/w" or "/whisper" or "/sussurro":
                if (parts.Length >= 3)
                {
                    SendWhisperChatLocked(player, parts[1], parts[2], outbox);
                }
                else
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Uso: /w <Jogador> <mensagem>")));
                }
                return true;

            case "/duel" or "/duelo":
                if (parts.Length >= 2)
                {
                    var target = FindPlayerByNameLocked(parts[1]);
                    if (target is null)
                        outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Jogador '{parts[1]}' não encontrado.")));
                    else
                        HandleDuelRequestLocked(player, new DuelRequestIntent("challenge", target.Record.Id), outbox);
                }
                return true;

            case "/trade" or "/troca":
                if (parts.Length >= 2)
                {
                    var target = FindPlayerByNameLocked(parts[1]);
                    if (target is null)
                        outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Jogador '{parts[1]}' não encontrado.")));
                    else
                        HandleTradeLocked(player, new TradeIntent("request", target.Record.Id), outbox);
                }
                return true;

            case "/pvp":
                if (parts.Length >= 2)
                {
                    var target = FindPlayerByNameLocked(parts[1]);
                    if (target is null)
                        outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Jogador '{parts[1]}' não encontrado.")));
                    else
                        HandlePvpAttackLocked(player, target.Record.Id, outbox);
                }
                return true;

            case "/evento":
                var type = parts.Length >= 2 ? parts[1].ToLowerInvariant() switch
                {
                    "invasao" => WorldEventType.TownInvasion,
                    "meteoro" => WorldEventType.MeteorFall,
                    "npc" or "caravana" => WorldEventType.NpcInDistress,
                    _ => WorldEventType.TownInvasion
                } : RollNextEventType();
                TriggerWorldEventLocked(type, outbox);
                return true;

            case "/masmorra" or "/dungeon":
                var bracket = parts.Length >= 2 && int.TryParse(parts[1], out var lvl) ? lvl : player.Record.Level;
                HandleEnterDungeonLocked(player, new EnterDungeonIntent(bracket, AsParty: true), outbox);
                return true;

            case "/raid":
                var raidId = parts.Length >= 2 ? parts[1] : EndgameCatalog.Raids[0].Id;
                HandleEnterRaidLocked(player, new EnterRaidIntent(raidId), outbox);
                return true;

            case "/sair" or "/leave":
                HandleLeaveInstanceLocked(player, outbox);
                return true;

            default:
                return false;
        }
    }

    private void SendLocalChatLocked(ConnectedPlayer sender, string text, List<OutboundMessage> outbox)
    {
        var senderPos = new GridPos(sender.Record.X, sender.Record.Y);
        var msg = new LogMessage("local", $"[Local] {sender.Record.Name}: {text}");
        foreach (var p in _players.Values)
        {
            if (p.IsDisconnected) continue;
            if (p.Record.Z == sender.Record.Z && senderPos.ManhattanDistance(new GridPos(p.Record.X, p.Record.Y)) <= LocalChatManhattanRadius)
            {
                outbox.Add(new OutboundMessage(p.Record.Id, msg));
            }
        }
        BroadcastSpeechBubbleLocked(sender.Record.Id, sender.Record.Name, text, sender.Record.X, sender.Record.Y, sender.Record.Z, ChatChannel.Local, isNpc: false, outbox);
    }

    private void SendPartyChatLocked(ConnectedPlayer sender, string text, List<OutboundMessage> outbox)
    {
        if (sender.PartyId is null || !_parties.TryGetValue(sender.PartyId, out var party))
        {
            outbox.Add(new OutboundMessage(sender.Record.Id, new ErrorMessage("Você não está em um grupo (Party).")));
            return;
        }

        var msg = new LogMessage("party", $"[Grupo] {sender.Record.Name}: {text}");
        var bubble = new SpeechBubbleMessage(sender.Record.Id, sender.Record.Name, text, sender.Record.X, sender.Record.Y, sender.Record.Z, ChatChannel.Party, IsNpc: false);
        foreach (var memberId in party.MemberIds)
        {
            if (_players.TryGetValue(memberId, out var m) && !m.IsDisconnected)
            {
                outbox.Add(new OutboundMessage(memberId, msg));
                if (m.Record.Z == sender.Record.Z)
                    outbox.Add(new OutboundMessage(memberId, bubble));
            }
        }
    }

    private void BroadcastSpeechBubbleLocked(
        string speakerId,
        string speakerName,
        string text,
        int x,
        int y,
        int z,
        ChatChannel channel,
        bool isNpc,
        List<OutboundMessage> outbox)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        var trimmed = text.Trim();
        if (trimmed.Length > 120)
            trimmed = trimmed[..120];

        var bubble = new SpeechBubbleMessage(speakerId, speakerName, trimmed, x, y, z, channel, isNpc);
        var origin = new GridPos(x, y);
        foreach (var viewer in _players.Values)
        {
            if (viewer.IsDisconnected || viewer.InstanceId is not null)
                continue;
            if (viewer.Record.Z != z)
                continue;
            if (origin.ManhattanDistance(new GridPos(viewer.Record.X, viewer.Record.Y)) <= 36)
            {
                outbox.Add(new OutboundMessage(viewer.Record.Id, bubble));
            }
        }
    }

    private void SendWhisperChatLocked(ConnectedPlayer sender, string targetName, string text, List<OutboundMessage> outbox)
    {
        var target = FindPlayerByNameLocked(targetName);
        if (target is null || target.IsDisconnected)
        {
            outbox.Add(new OutboundMessage(sender.Record.Id, new ErrorMessage($"Jogador '{targetName}' está offline ou não existe.")));
            return;
        }

        if (target.Record.Id == sender.Record.Id)
        {
            outbox.Add(new OutboundMessage(sender.Record.Id, new ErrorMessage("Você não pode sussurrar para si mesmo.")));
            return;
        }

        outbox.Add(new OutboundMessage(sender.Record.Id, new LogMessage("whisper", $"[Sussurro -> {target.Record.Name}]: {text}")));
        outbox.Add(new OutboundMessage(target.Record.Id, new LogMessage("whisper", $"[Sussurro de {sender.Record.Name}]: {text}")));
    }

    private ConnectedPlayer? FindPlayerByNameLocked(string name) =>
        _players.Values.FirstOrDefault(p => p.Record.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    // ===================== PARTY SYSTEM =====================

    private void HandlePartyLocked(ConnectedPlayer player, PartyIntent intent, List<OutboundMessage> outbox)
    {
        var action = intent.Action.Trim().ToLowerInvariant();
        switch (action)
        {
            case "invite":
            {
                if (string.IsNullOrWhiteSpace(intent.TargetPlayerId) || !_players.TryGetValue(intent.TargetPlayerId, out var target))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Jogador alvo não encontrado para convite de grupo.")));
                    return;
                }

                if (target.Record.Id == player.Record.Id)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não pode convidar a si mesmo.")));
                    return;
                }

                if (target.PartyId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{target.Record.Name} já está em um grupo.")));
                    return;
                }

                PartySession party;
                if (player.PartyId is null)
                {
                    var id = $"pty_{++_partySeq}";
                    party = new PartySession { PartyId = id, LeaderId = player.Record.Id };
                    party.MemberIds.Add(player.Record.Id);
                    _parties[id] = party;
                    player.PartyId = id;
                    BroadcastPartyUpdateLocked(party, outbox);
                }
                else
                {
                    party = _parties[player.PartyId];
                    if (party.LeaderId != player.Record.Id)
                    {
                        outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Apenas o líder do grupo pode convidar novos membros.")));
                        return;
                    }
                    if (party.MemberIds.Count >= MaxPartySize)
                    {
                        outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"O grupo já atingiu o limite de {MaxPartySize} membros.")));
                        return;
                    }
                }

                _pendingPartyInvites[target.Record.Id] = (party.PartyId, player.Record.Id);
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("party", $"Convite de grupo enviado para {target.Record.Name}.")));
                outbox.Add(new OutboundMessage(target.Record.Id, new PartyUpdateMessage(null, new PartyInviteDto(party.PartyId, player.Record.Id, player.Record.Name))));
                outbox.Add(new OutboundMessage(target.Record.Id, new LogMessage("party", $"{player.Record.Name} convidou você para o grupo! Abra [P] ou digite /p aceitar.")));
                break;
            }

            case "accept":
            {
                if (!_pendingPartyInvites.Remove(player.Record.Id, out var invite))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não possui convite de grupo pendente.")));
                    return;
                }

                if (player.PartyId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você já pertence a um grupo.")));
                    return;
                }

                if (!_parties.TryGetValue(invite.PartyId, out var party) || party.MemberIds.Count >= MaxPartySize)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("O grupo não está mais disponível ou está cheio.")));
                    return;
                }

                party.MemberIds.Add(player.Record.Id);
                player.PartyId = party.PartyId;

                BroadcastPartyLogLocked(party, $"{player.Record.Name} entrou no grupo!", outbox);
                BroadcastPartyUpdateLocked(party, outbox);
                break;
            }

            case "decline":
            {
                if (_pendingPartyInvites.Remove(player.Record.Id, out var invite))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new PartyUpdateMessage(null, null)));
                    outbox.Add(new OutboundMessage(invite.FromPlayerId, new LogMessage("party", $"{player.Record.Name} recusou o convite de grupo.")));
                }
                break;
            }

            case "leave":
                RemovePlayerFromPartyLocked(player, outbox, reason: "saiu do grupo");
                break;

            case "kick":
            {
                if (player.PartyId is null || !_parties.TryGetValue(player.PartyId, out var party) || party.LeaderId != player.Record.Id)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Apenas o líder do grupo pode remover membros.")));
                    return;
                }
                if (string.IsNullOrWhiteSpace(intent.TargetPlayerId) || intent.TargetPlayerId == player.Record.Id)
                    return;
                if (_players.TryGetValue(intent.TargetPlayerId, out var kicked) && kicked.PartyId == party.PartyId)
                {
                    RemovePlayerFromPartyLocked(kicked, outbox, reason: "foi removido do grupo");
                }
                break;
            }
        }
    }

    private void RemovePlayerFromPartyLocked(ConnectedPlayer player, List<OutboundMessage> outbox, string reason)
    {
        if (player.PartyId is null)
            return;

        var partyId = player.PartyId;
        player.PartyId = null;
        outbox.Add(new OutboundMessage(player.Record.Id, new PartyUpdateMessage(null, null)));

        if (!_parties.TryGetValue(partyId, out var party))
            return;

        party.MemberIds.Remove(player.Record.Id);
        BroadcastPartyLogLocked(party, $"{player.Record.Name} {reason}.", outbox);

        if (party.MemberIds.Count <= 1)
        {
            foreach (var remainingId in party.MemberIds.ToList())
            {
                if (_players.TryGetValue(remainingId, out var rem))
                {
                    rem.PartyId = null;
                    outbox.Add(new OutboundMessage(remainingId, new PartyUpdateMessage(null, null)));
                    outbox.Add(new OutboundMessage(remainingId, new LogMessage("party", "O grupo foi dissolvido.")));
                }
            }
            _parties.Remove(partyId);
            return;
        }

        if (party.LeaderId == player.Record.Id)
        {
            party.LeaderId = party.MemberIds[0];
            if (_players.TryGetValue(party.LeaderId, out var newLeader))
            {
                BroadcastPartyLogLocked(party, $"{newLeader.Record.Name} agora é o líder do grupo.", outbox);
            }
        }

        BroadcastPartyUpdateLocked(party, outbox);
    }

    private void BroadcastPartyLogLocked(PartySession party, string text, List<OutboundMessage> outbox)
    {
        var msg = new LogMessage("party", $"[Grupo] {text}");
        foreach (var memberId in party.MemberIds)
        {
            if (_players.ContainsKey(memberId))
                outbox.Add(new OutboundMessage(memberId, msg));
        }
    }

    private void BroadcastPartyUpdateLocked(PartySession party, List<OutboundMessage> outbox)
    {
        var members = new List<PartyMemberDto>();
        foreach (var id in party.MemberIds)
        {
            if (_players.TryGetValue(id, out var p))
            {
                members.Add(new PartyMemberDto(
                    p.Record.Id,
                    p.Record.Name,
                    p.Record.Level,
                    p.Record.Hp,
                    p.Derived.MaxHp,
                    p.Record.Mp,
                    p.Derived.MaxMp,
                    p.InBattleId,
                    Map.GetZoneType(p.Record.X, p.Record.Y)));
            }
        }

        var dto = new PartyStateDto(party.PartyId, party.LeaderId, members);
        foreach (var id in party.MemberIds)
        {
            if (_players.ContainsKey(id))
            {
                outbox.Add(new OutboundMessage(id, new PartyUpdateMessage(dto, null)));
            }
        }
    }

    private bool AreInSamePartyLocked(string playerAId, string playerBId)
    {
        if (!_players.TryGetValue(playerAId, out var a) || !_players.TryGetValue(playerBId, out var b))
            return false;
        return a.PartyId is not null && a.PartyId == b.PartyId;
    }

    // ===================== 2-STEP SAFE TRADE (ATOMIC SQLITE) =====================

    private void HandleTradeLocked(ConnectedPlayer player, TradeIntent intent, List<OutboundMessage> outbox)
    {
        var action = intent.Action.Trim().ToLowerInvariant();
        switch (action)
        {
            case "request":
            {
                if (player.InBattleId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível iniciar troca durante batalha.")));
                    return;
                }
                if (FindActiveTradeForPlayerLocked(player.Record.Id) is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você já está em uma troca ativa.")));
                    return;
                }
                if (string.IsNullOrWhiteSpace(intent.TargetPlayerId) || !_players.TryGetValue(intent.TargetPlayerId, out var target) || target.IsDisconnected)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Jogador alvo indisponível para troca.")));
                    return;
                }
                if (target.Record.Id == player.Record.Id)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não pode trocar consigo mesmo.")));
                    return;
                }
                if (target.InBattleId is not null || FindActiveTradeForPlayerLocked(target.Record.Id) is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{target.Record.Name} está ocupado no momento.")));
                    return;
                }

                var dist = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(target.Record.X, target.Record.Y));
                if (dist > MaxTradeDistance)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aproxime-se mais de {target.Record.Name} para trocar (distância máx: {MaxTradeDistance}).")));
                    return;
                }

                _pendingTradeRequests[target.Record.Id] = player.Record.Id;
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("trade", $"Pedido de troca enviado para {target.Record.Name}.")));
                outbox.Add(new OutboundMessage(target.Record.Id, new TradeUpdateMessage(null, player.Record.Id, player.Record.Name)));
                outbox.Add(new OutboundMessage(target.Record.Id, new LogMessage("trade", $"{player.Record.Name} quer fazer uma troca segura com você! Pressione [T] ou [P] para aceitar.")));
                break;
            }

            case "accept":
            {
                if (!_pendingTradeRequests.Remove(player.Record.Id, out var requesterId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nenhum pedido de troca pendente.")));
                    return;
                }
                if (!_players.TryGetValue(requesterId, out var requester) || requester.IsDisconnected || requester.InBattleId is not null || player.InBattleId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("O solicitante não está mais disponível para troca.")));
                    return;
                }
                if (FindActiveTradeForPlayerLocked(requesterId) is not null || FindActiveTradeForPlayerLocked(player.Record.Id) is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Um dos jogadores já está em outra troca.")));
                    return;
                }

                var trade = new ActiveTradeSession
                {
                    TradeId = $"trd_{++_tradeSeq}",
                    PlayerAId = requester.Record.Id,
                    PlayerBId = player.Record.Id
                };
                _trades[trade.TradeId] = trade;

                outbox.Add(new OutboundMessage(requester.Record.Id, new LogMessage("trade", $"Troca iniciada com {player.Record.Name}. Etapa 1: Trave [L], Etapa 2: Confirme [F].")));
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("trade", $"Troca iniciada com {requester.Record.Name}. Etapa 1: Trave [L], Etapa 2: Confirme [F].")));
                BroadcastTradeStateLocked(trade, outbox);
                break;
            }

            case "decline":
            {
                if (_pendingTradeRequests.Remove(player.Record.Id, out var requesterId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new TradeUpdateMessage(null)));
                    outbox.Add(new OutboundMessage(requesterId, new LogMessage("trade", $"{player.Record.Name} recusou o pedido de troca.")));
                }
                break;
            }

            case "add_item":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null || string.IsNullOrWhiteSpace(intent.ItemId)) return;

                var item = player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(intent.ItemId, StringComparison.OrdinalIgnoreCase));
                if (item is null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item não encontrado na sua mochila.")));
                    return;
                }

                var list = trade.PlayerAId == player.Record.Id ? trade.OfferAItemIds : trade.OfferBItemIds;
                if (!list.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
                {
                    list.Add(item.Id);
                    trade.ResetLocksAndConfirms();
                    BroadcastTradeStateLocked(trade, outbox);
                }
                break;
            }

            case "remove_item":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null || string.IsNullOrWhiteSpace(intent.ItemId)) return;

                var list = trade.PlayerAId == player.Record.Id ? trade.OfferAItemIds : trade.OfferBItemIds;
                if (list.RemoveAll(id => id.Equals(intent.ItemId, StringComparison.OrdinalIgnoreCase)) > 0)
                {
                    trade.ResetLocksAndConfirms();
                    BroadcastTradeStateLocked(trade, outbox);
                }
                break;
            }

            case "set_gold":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null) return;

                var clampedGold = Math.Clamp(intent.Gold, 0, player.Record.Gold);
                if (trade.PlayerAId == player.Record.Id)
                    trade.OfferAGold = clampedGold;
                else
                    trade.OfferBGold = clampedGold;

                trade.ResetLocksAndConfirms();
                BroadcastTradeStateLocked(trade, outbox);
                break;
            }

            case "lock":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null) return;

                if (trade.PlayerAId == player.Record.Id)
                    trade.LockedA = true;
                else
                    trade.LockedB = true;

                BroadcastTradeStateLocked(trade, outbox);
                break;
            }

            case "unlock":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null) return;

                trade.ResetLocksAndConfirms();
                BroadcastTradeStateLocked(trade, outbox);
                break;
            }

            case "confirm":
            {
                var trade = FindActiveTradeForPlayerLocked(player.Record.Id);
                if (trade is null) return;

                if (!trade.LockedA || !trade.LockedB)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Etapa 1 obrigatória: ambos os jogadores precisam travar (Lock) antes de confirmar!")));
                    return;
                }

                if (trade.PlayerAId == player.Record.Id)
                    trade.ConfirmedA = true;
                else
                    trade.ConfirmedB = true;

                if (trade.ConfirmedA && trade.ConfirmedB)
                {
                    FinalizeAtomicTradeLocked(trade, outbox);
                }
                else
                {
                    BroadcastTradeStateLocked(trade, outbox);
                }
                break;
            }

            case "cancel":
                CancelActiveTradeForPlayerLocked(player.Record.Id, outbox, $"{player.Record.Name} cancelou a troca.");
                break;
        }
    }

    private void FinalizeAtomicTradeLocked(ActiveTradeSession trade, List<OutboundMessage> outbox)
    {
        _trades.Remove(trade.TradeId);

        if (!_players.TryGetValue(trade.PlayerAId, out var pA) || !_players.TryGetValue(trade.PlayerBId, out var pB))
            return;

        // Revalidação autoritativa estrita antes do commit atômico
        if (trade.OfferAGold < 0 || trade.OfferAGold > pA.Record.Gold ||
            trade.OfferBGold < 0 || trade.OfferBGold > pB.Record.Gold)
        {
            NotifyTradeFailureLocked(pA, pB, "Ouro insuficiente na verificação final. Troca abortada.", outbox);
            return;
        }

        var itemsFromA = new List<ItemInstance>();
        foreach (var id in trade.OfferAItemIds)
        {
            var found = pA.Record.Inventory.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                NotifyTradeFailureLocked(pA, pB, "Um dos itens ofertados não está mais disponível. Troca abortada.", outbox);
                return;
            }
            itemsFromA.Add(found);
        }

        var itemsFromB = new List<ItemInstance>();
        foreach (var id in trade.OfferBItemIds)
        {
            var found = pB.Record.Inventory.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                NotifyTradeFailureLocked(pA, pB, "Um dos itens ofertados não está mais disponível. Troca abortada.", outbox);
                return;
            }
            itemsFromB.Add(found);
        }

        // Executa troca em memória e grava ambos jogadores em transação SQLite ACID única!
        foreach (var it in itemsFromA) pA.Record.Inventory.Remove(it);
        foreach (var it in itemsFromB) pB.Record.Inventory.Remove(it);

        pA.Record.Inventory.AddRange(itemsFromB);
        pB.Record.Inventory.AddRange(itemsFromA);

        pA.Record.Gold = pA.Record.Gold - trade.OfferAGold + trade.OfferBGold;
        pB.Record.Gold = pB.Record.Gold - trade.OfferBGold + trade.OfferAGold;

        _database.ExecuteAtomicTrade(pA.Record, pB.Record);

        var summary = $"Troca concluída com segurança! ({pA.Record.Name}: {itemsFromA.Count} item(ns), {trade.OfferAGold}g <-> {pB.Record.Name}: {itemsFromB.Count} item(ns), {trade.OfferBGold}g)";
        outbox.Add(new OutboundMessage(pA.Record.Id, new TradeUpdateMessage(null)));
        outbox.Add(new OutboundMessage(pB.Record.Id, new TradeUpdateMessage(null)));
        outbox.Add(new OutboundMessage(pA.Record.Id, new LogMessage("trade", summary)));
        outbox.Add(new OutboundMessage(pB.Record.Id, new LogMessage("trade", summary)));
        outbox.Add(new OutboundMessage(pA.Record.Id, BuildCharacterSheetLocked(pA)));
        outbox.Add(new OutboundMessage(pB.Record.Id, BuildCharacterSheetLocked(pB)));
    }

    private static void NotifyTradeFailureLocked(ConnectedPlayer pA, ConnectedPlayer pB, string reason, List<OutboundMessage> outbox)
    {
        outbox.Add(new OutboundMessage(pA.Record.Id, new TradeUpdateMessage(null)));
        outbox.Add(new OutboundMessage(pB.Record.Id, new TradeUpdateMessage(null)));
        outbox.Add(new OutboundMessage(pA.Record.Id, new ErrorMessage(reason)));
        outbox.Add(new OutboundMessage(pB.Record.Id, new ErrorMessage(reason)));
    }

    private ActiveTradeSession? FindActiveTradeForPlayerLocked(string playerId) =>
        _trades.Values.FirstOrDefault(t => t.Involves(playerId));

    private void CancelActiveTradeForPlayerLocked(string playerId, List<OutboundMessage> outbox, string reason)
    {
        var trade = FindActiveTradeForPlayerLocked(playerId);
        if (trade is null) return;

        _trades.Remove(trade.TradeId);
        if (_players.ContainsKey(trade.PlayerAId))
        {
            outbox.Add(new OutboundMessage(trade.PlayerAId, new TradeUpdateMessage(null)));
            outbox.Add(new OutboundMessage(trade.PlayerAId, new LogMessage("trade", reason)));
        }
        if (_players.ContainsKey(trade.PlayerBId))
        {
            outbox.Add(new OutboundMessage(trade.PlayerBId, new TradeUpdateMessage(null)));
            outbox.Add(new OutboundMessage(trade.PlayerBId, new LogMessage("trade", reason)));
        }
    }

    private void BroadcastTradeStateLocked(ActiveTradeSession trade, List<OutboundMessage> outbox)
    {
        if (!_players.TryGetValue(trade.PlayerAId, out var pA) || !_players.TryGetValue(trade.PlayerBId, out var pB))
            return;

        var itemsA = trade.OfferAItemIds
            .Select(id => pA.Record.Inventory.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            .Where(i => i is not null)
            .Cast<ItemInstance>()
            .ToList();

        var itemsB = trade.OfferBItemIds
            .Select(id => pB.Record.Inventory.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            .Where(i => i is not null)
            .Cast<ItemInstance>()
            .ToList();

        outbox.Add(new OutboundMessage(pA.Record.Id, new TradeUpdateMessage(new TradeSessionDto(
            trade.TradeId, pB.Record.Id, pB.Record.Name,
            itemsA, trade.OfferAGold, trade.LockedA, trade.ConfirmedA,
            itemsB, trade.OfferBGold, trade.LockedB, trade.ConfirmedB,
            trade.State))));

        outbox.Add(new OutboundMessage(pB.Record.Id, new TradeUpdateMessage(new TradeSessionDto(
            trade.TradeId, pA.Record.Id, pA.Record.Name,
            itemsB, trade.OfferBGold, trade.LockedB, trade.ConfirmedB,
            itemsA, trade.OfferAGold, trade.LockedA, trade.ConfirmedA,
            trade.State))));
    }
}
