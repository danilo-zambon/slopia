using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    private readonly Dictionary<string, (string GuildId, string GuildName)> _pendingGuildInvites = new(StringComparer.Ordinal);

    private void SyncPlayerGuildMembershipLocked(ConnectedPlayer player)
    {
        var mem = _database.GetPlayerGuildMembership(player.Record.Id);
        if (mem.HasValue)
        {
            player.Record.GuildId = mem.Value.GuildId;
            player.Record.GuildTag = mem.Value.Tag;
        }
        else
        {
            player.Record.GuildId = null;
            player.Record.GuildTag = null;
        }
    }

    private void HandleGuildIntentLocked(ConnectedPlayer player, GuildIntent intent, List<OutboundMessage> outbox)
    {
        SyncPlayerGuildMembershipLocked(player);
        var action = (intent.Action ?? "open").Trim().ToLowerInvariant();
        string? note = null;

        switch (action)
        {
            case "open":
                break;

            case "create":
            {
                var (ok, msg, _) = _database.CreateGuildAtomic(player.Record, intent.Arg1 ?? string.Empty, intent.Arg2 ?? string.Empty);
                note = msg;
                outbox.Add(new OutboundMessage(player.Record.Id, ok ? new LogMessage("system", $"[Guilda] {msg}") : new ErrorMessage(msg)));
                if (ok) outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                break;
            }

            case "invite":
            {
                var mem = _database.GetPlayerGuildMembership(player.Record.Id);
                if (!mem.HasValue || mem.Value.Role < GuildRole.Officer)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Apenas Lider ou Oficial pode convidar para a Guilda.")));
                    return;
                }
                var target = _players.Values.FirstOrDefault(p =>
                    p.Record.Id.Equals(intent.Arg1, StringComparison.OrdinalIgnoreCase) ||
                    p.Record.Name.Equals(intent.Arg1, StringComparison.OrdinalIgnoreCase));
                if (target is null || target.Record.Id == player.Record.Id)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Jogador alvo nao encontrado online.")));
                    return;
                }
                _pendingGuildInvites[target.Record.Id] = (mem.Value.GuildId, mem.Value.Name);
                note = $"Convite de Guilda enviado para {target.Record.Name}.";
                outbox.Add(new OutboundMessage(target.Record.Id, new LogMessage("system", $"[Guilda] {player.Record.Name} convidou voce para [{mem.Value.Tag}] {mem.Value.Name}! Abra [P] -> Guilda para aceitar.")));
                outbox.Add(new OutboundMessage(target.Record.Id, BuildGuildStateMessageLocked(target, $"Convite de [{mem.Value.Tag}] {mem.Value.Name}!")));
                break;
            }

            case "accept":
            {
                if (!_pendingGuildInvites.Remove(player.Record.Id, out var inv))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nenhum convite de Guilda pendente.")));
                    return;
                }
                if (_database.AddGuildMember(inv.GuildId, player.Record.Id, GuildRole.Member))
                {
                    SyncPlayerGuildMembershipLocked(player);
                    note = $"Voce entrou na Guilda {inv.GuildName}!";
                    BroadcastGuildMessageLocked(inv.GuildId, $"[Guilda] {player.Record.Name} entrou para a Guilda!", outbox);
                }
                break;
            }

            case "leave":
            {
                if (string.IsNullOrWhiteSpace(player.Record.GuildId)) return;
                var oldGid = player.Record.GuildId;
                _database.RemoveGuildMember(player.Record.Id);
                SyncPlayerGuildMembershipLocked(player);
                note = "Voce saiu da Guilda.";
                BroadcastGuildMessageLocked(oldGid, $"[Guilda] {player.Record.Name} deixou a Guilda.", outbox);
                break;
            }

            case "promote":
            case "demote":
            {
                var mem = _database.GetPlayerGuildMembership(player.Record.Id);
                if (!mem.HasValue || mem.Value.Role != GuildRole.Leader)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Apenas o Lider pode alterar cargos da Guilda.")));
                    return;
                }
                if (string.IsNullOrWhiteSpace(intent.Arg1) || intent.Arg1 == player.Record.Id) return;
                var newRole = action == "promote" ? GuildRole.Officer : GuildRole.Member;
                if (_database.SetGuildMemberRole(mem.Value.GuildId, intent.Arg1, newRole))
                    note = $"Cargo atualizado para {newRole}.";
                break;
            }

            case "deposit_gold":
            case "withdraw_gold":
            {
                if (string.IsNullOrWhiteSpace(player.Record.GuildId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Voce nao pertence a uma Guilda.")));
                    return;
                }
                var delta = action == "deposit_gold" ? Math.Abs(intent.GoldAmount) : -Math.Abs(intent.GoldAmount);
                var (ok, msg) = _database.TransferGuildGoldAtomic(player.Record, player.Record.GuildId, delta);
                note = msg;
                outbox.Add(new OutboundMessage(player.Record.Id, ok ? new LogMessage("system", $"[Cofre Guilda] {msg}") : new ErrorMessage(msg)));
                if (ok) outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                break;
            }

            case "deposit_item":
            case "withdraw_item":
            {
                if (string.IsNullOrWhiteSpace(player.Record.GuildId) || string.IsNullOrWhiteSpace(intent.Arg1))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Selecione um item valido.")));
                    return;
                }
                var (ok, msg) = _database.TransferGuildItemAtomic(player.Record, player.Record.GuildId, intent.Arg1, toVault: action == "deposit_item");
                note = msg;
                outbox.Add(new OutboundMessage(player.Record.Id, ok ? new LogMessage("system", $"[Cofre Guilda] {msg}") : new ErrorMessage(msg)));
                if (ok) outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                break;
            }
        }

        outbox.Add(new OutboundMessage(player.Record.Id, BuildGuildStateMessageLocked(player, note)));
    }

    private GuildStateMessage BuildGuildStateMessageLocked(ConnectedPlayer player, string? note = null)
    {
        var onlineIds = new HashSet<string>(_players.Keys, StringComparer.Ordinal);
        GuildStateDto? dto = !string.IsNullOrWhiteSpace(player.Record.GuildId)
            ? _database.LoadGuildState(player.Record.GuildId, onlineIds)
            : null;
        _pendingGuildInvites.TryGetValue(player.Record.Id, out var pending);
        return new GuildStateMessage(dto, pending.GuildId, pending.GuildName, note);
    }

    private void BroadcastGuildMessageLocked(string guildId, string text, List<OutboundMessage> outbox)
    {
        foreach (var member in _players.Values)
        {
            if (string.Equals(member.Record.GuildId, guildId, StringComparison.Ordinal))
            {
                outbox.Add(new OutboundMessage(member.Record.Id, new LogMessage("party", text)));
            }
        }
    }

    private void HandleRequestRankingLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        var ranking = _database.QueryLeaderboard();
        outbox.Add(new OutboundMessage(player.Record.Id, ranking));
        if (ranking.TopLevel.Count > 0)
        {
            var top = ranking.TopLevel[0];
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Ranking] #1 Nivel: {top.PlayerName} ({top.DetailLabel}) | Raides registradas: {ranking.BestRaidTimes.Count} | Cacadores: {ranking.TopHunters.Count}")));
        }
    }
}
