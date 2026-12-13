using Slopia.Core.Combat;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    private readonly Dictionary<string, string> _pendingDuelInvites = new(StringComparer.Ordinal); // targetId -> challengerId
    private readonly Dictionary<string, CorpseRecord> _corpses = new(StringComparer.Ordinal);
    private int _corpseSeq;

    // ===================== DUELOS CONSENSUAIS (SEM PERDA DE ITENS) =====================

    private void HandleDuelRequestLocked(ConnectedPlayer player, DuelRequestIntent intent, List<OutboundMessage> outbox)
    {
        var action = intent.Action.Trim().ToLowerInvariant();
        switch (action)
        {
            case "challenge":
            {
                if (player.InBattleId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você já está em combate.")));
                    return;
                }
                if (!_players.TryGetValue(intent.TargetPlayerId, out var target) || target.IsDisconnected)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Adversário não encontrado ou offline.")));
                    return;
                }
                if (target.Record.Id == player.Record.Id)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não pode duelar consigo mesmo.")));
                    return;
                }
                if (target.InBattleId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{target.Record.Name} já está em batalha.")));
                    return;
                }

                var dist = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(target.Record.X, target.Record.Y));
                if (dist > 10)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aproxime-se mais de {target.Record.Name} para desafiar em duelo.")));
                    return;
                }

                _pendingDuelInvites[target.Record.Id] = player.Record.Id;
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("pvp", $"Desafio de duelo enviado para {target.Record.Name} (sem perda de itens).")));
                outbox.Add(new OutboundMessage(target.Record.Id, new DuelInviteMessage(player.Record.Id, player.Record.Name)));
                outbox.Add(new OutboundMessage(target.Record.Id, new LogMessage("pvp", $"{player.Record.Name} desafiou você para um DUELO CONSENSUAL (sem perda de itens)! Abra [P] para aceitar.")));
                break;
            }

            case "accept":
            {
                if (!_pendingDuelInvites.Remove(player.Record.Id, out var challengerId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não possui desafio de duelo pendente.")));
                    return;
                }

                if (!_players.TryGetValue(challengerId, out var challenger) || challenger.IsDisconnected || challenger.InBattleId is not null || player.InBattleId is not null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("O desafiante não está mais disponível para o duelo.")));
                    return;
                }

                StartPvpBattleLocked(challenger, player, PvpMode.ConsensualDuel, outbox);
                break;
            }

            case "decline":
            {
                if (_pendingDuelInvites.Remove(player.Record.Id, out var challengerId))
                {
                    outbox.Add(new OutboundMessage(challengerId, new LogMessage("pvp", $"{player.Record.Name} recusou o desafio de duelo.")));
                }
                break;
            }
        }
    }

    // ===================== PVP ABERTO ESTILO TIBIA =====================

    private void HandlePvpAttackLocked(ConnectedPlayer attacker, string targetPlayerId, List<OutboundMessage> outbox)
    {
        if (attacker.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage("Você já está em combate.")));
            return;
        }

        if (!_players.TryGetValue(targetPlayerId, out var target))
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage("Alvo PvP não encontrado.")));
            return;
        }

        if (target.Record.Id == attacker.Record.Id)
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage("Você não pode atacar a si mesmo.")));
            return;
        }

        if (AreInSamePartyLocked(attacker.Record.Id, target.Record.Id))
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage("Você não pode atacar membros do seu próprio grupo (Party).")));
            return;
        }

        var attackerZone = Map.GetZoneType(attacker.Record.X, attacker.Record.Y);
        var targetZone = Map.GetZoneType(target.Record.X, target.Record.Y);
        if (attackerZone != ZoneType.OpenPvp || targetZone != ZoneType.OpenPvp)
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage("PvP aberto só é permitido na Fronteira PvP! Use Duelo consensual fora da zona de risco.")));
            return;
        }

        var dist = new GridPos(attacker.Record.X, attacker.Record.Y).ManhattanDistance(new GridPos(target.Record.X, target.Record.Y));
        if (dist > 6)
        {
            outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage($"Aproxime-se mais de {target.Record.Name} para atacar (distância máx: 6).")));
            return;
        }

        // Se o alvo já estiver em uma batalha OpenPvp, entra do lado oposto!
        if (target.InBattleId is not null && _battles.TryGetValue(target.InBattleId, out var existing) && existing.Outcome == BattleOutcome.Ongoing)
        {
            if (existing.PvpMode != PvpMode.OpenWorldPvp)
            {
                outbox.Add(new OutboundMessage(attacker.Record.Id, new ErrorMessage($"{target.Record.Name} está em uma batalha protegida.")));
                return;
            }

            var targetCombatant = existing.Combatants.FirstOrDefault(c => c.Id == target.Record.Id);
            var joinSide = targetCombatant?.Side == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;
            var joiner = CreatePlayerCombatant(attacker, initialAtb: 250, side: joinSide);
            if (existing.Combatants.All(c => c.Id != joiner.Id))
            {
                existing.Combatants.Add(joiner);
                attacker.InBattleId = existing.BattleId;
                RefreshCombatLockLocked(attacker);
                RefreshCombatLockLocked(target);
                existing.AddLog($"[PvP] {attacker.Record.Name} invadiu o combate contra {target.Record.Name}!");
                var snap = existing.ToSnapshot();
                foreach (var pId in existing.Combatants.Where(c => c.IsPlayer).Select(c => c.Id))
                {
                    if (_players.ContainsKey(pId))
                        outbox.Add(new OutboundMessage(pId, new BattleStateMessage(snap)));
                }
            }
            return;
        }

        StartPvpBattleLocked(attacker, target, PvpMode.OpenWorldPvp, outbox);
    }

    private void StartPvpBattleLocked(ConnectedPlayer sideA, ConnectedPlayer sideB, PvpMode mode, List<OutboundMessage> outbox)
    {
        CancelActiveTradeForPlayerLocked(sideA.Record.Id, outbox, "Troca cancelada devido ao início de combate PvP.");
        CancelActiveTradeForPlayerLocked(sideB.Record.Id, outbox, "Troca cancelada devido ao início de combate PvP.");

        var battleId = $"pvp_{++_battleSeq}";
        var battle = new BattleState
        {
            BattleId = battleId,
            OriginX = sideB.Record.X,
            OriginY = sideB.Record.Y,
            OriginZ = sideB.Record.Z,
            IsPvp = true,
            PvpMode = mode,
            InitiatorId = sideA.Record.Id
        };

        battle.Combatants.Add(CreatePlayerCombatant(sideA, initialAtb: 300, side: CombatantSide.Allies));
        battle.Combatants.Add(CreatePlayerCombatant(sideB, initialAtb: 300, side: CombatantSide.Enemies));
        sideA.InBattleId = battleId;
        sideB.InBattleId = battleId;

        if (mode == PvpMode.OpenWorldPvp)
        {
            RefreshCombatLockLocked(sideA);
            RefreshCombatLockLocked(sideB);
            battle.AddLog($"[PVP ABERTO] {sideA.Record.Name} atacou {sideB.Record.Name}! Combat Lock ({_pvpConfig.CombatLockSeconds}s) ativado!");
            BroadcastLogLocked(outbox, "pvp", $"[⚔ PVP ABERTO] {sideA.Record.Name} iniciou combate contra {sideB.Record.Name} na Fronteira PvP!");
        }
        else
        {
            battle.AddLog($"[DUELO] {sideA.Record.Name} vs {sideB.Record.Name} iniciado (sem perda de itens)!");
            BroadcastLogLocked(outbox, "pvp", $"[DUELO] {sideA.Record.Name} e {sideB.Record.Name} iniciaram um duelo consensual!");
        }

        _battles[battleId] = battle;
        var snap = battle.ToSnapshot();
        outbox.Add(new OutboundMessage(sideA.Record.Id, new BattleStateMessage(snap)));
        outbox.Add(new OutboundMessage(sideB.Record.Id, new BattleStateMessage(snap)));
    }

    private void RefreshCombatLockLocked(ConnectedPlayer player)
    {
        var lockUntil = CurrentTick + _pvpConfig.CombatLockTicks;
        if (lockUntil > player.CombatLockUntilTick)
            player.CombatLockUntilTick = lockUntil;
    }

    private int GetRemainingCombatLockSecondsLocked(ConnectedPlayer player)
    {
        var remTicks = player.CombatLockUntilTick - CurrentTick;
        if (remTicks <= 0) return 0;
        return (int)Math.Ceiling(remTicks / (double)StatsCalculator.BaseTickRateHz);
    }

    private void ResolveEndedPvpBattleLocked(BattleState battle, List<OutboundMessage> outbox)
    {
        var participants = battle.Combatants
            .Where(c => c.IsPlayer && _players.ContainsKey(c.Id))
            .Select(c => (Combatant: c, Player: _players[c.Id]))
            .ToList();

        if (battle.PvpMode == PvpMode.ConsensualDuel)
        {
            var winningSide = battle.Outcome == BattleOutcome.AlliesWon ? CombatantSide.Allies : CombatantSide.Enemies;
            var winnerNames = string.Join(", ", participants.Where(p => p.Combatant.Side == winningSide).Select(p => p.Player.Record.Name));

            foreach (var (c, p) in participants)
            {
                p.InBattleId = null;
                p.Record.Hp = Math.Max(p.Record.Hp, Math.Max(1, p.Derived.MaxHp / 2));
                p.Record.Mp = Math.Max(p.Record.Mp, Math.Max(1, p.Derived.MaxMp / 2));
                _database.SavePlayer(p.Record);

                var won = battle.Outcome != BattleOutcome.Fled && c.Side == winningSide;
                var summary = battle.Outcome == BattleOutcome.Fled
                    ? "Duelo encerrado por fuga (sem perda de itens)."
                    : (won
                        ? $"Vitória no Duelo! Você venceu {string.Join(", ", participants.Where(x => x.Combatant.Side != winningSide).Select(x => x.Player.Record.Name))} (sem perda de itens)."
                        : $"Derrota no Duelo! {winnerNames} venceu a disputa (nenhum item foi perdido).");

                outbox.Add(new OutboundMessage(p.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, summary)));
                outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("pvp", summary)));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }
            return;
        }

        // OpenWorldPvp — Regras estilo Tibia (Drop Parcial + Amuleto de Proteção + Corpse Container atômico)
        foreach (var (c, p) in participants)
        {
            p.InBattleId = null;
            var died = !c.IsAlive;

            if (died)
            {
                var killer = participants
                    .Where(x => x.Combatant.Side != c.Side)
                    .OrderByDescending(x => x.Combatant.IsAlive)
                    .Select(x => x.Player)
                    .FirstOrDefault();

                var deathSummary = ApplyOpenPvpDeathLocked(p, killer, battle.OriginX, battle.OriginY, outbox);
                outbox.Add(new OutboundMessage(p.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, deathSummary)));
                outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("pvp", deathSummary)));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }
            else
            {
                RefreshCombatLockLocked(p);
                _database.SavePlayer(p.Record);
                var winSummary = battle.Outcome == BattleOutcome.Fled
                    ? "Combate PvP encerrado por fuga."
                    : $"Vitória em Zona PvP Aberta! Procure o Corpse Container (%) no tile ({battle.OriginX},{battle.OriginY}) para saquear o espólio!";

                outbox.Add(new OutboundMessage(p.Record.Id, new BattleEndedMessage(battle.BattleId, battle.Outcome, winSummary)));
                outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("pvp", winSummary)));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }
        }
    }

    /// <summary>
    /// Executa a morte em Zona PvP Aberta estilo Tibia:
    /// - Verifica Amuleto de Proteção (se equipado, consome-o e protege 100% dos 9 slots equipados);
    /// - Sem Amuleto: cada slot equipado tem chance independente (ex: 10%) de dropar;
    /// - Inventário: fração configurável (ex: 50%) dos itens soltos dropa no Corpse Container;
    /// - Ouro: fração configurável (ex: 30%) do ouro carregado dropa no Corpse Container;
    /// - Persiste vítima + criação do Corpse Container em transação SQLite atômica!
    /// </summary>
    private string ApplyOpenPvpDeathLocked(
        ConnectedPlayer victim,
        ConnectedPlayer? killer,
        int deathX,
        int deathY,
        List<OutboundMessage> outbox)
    {
        var droppedItems = new List<ItemInstance>();
        var amuletSavedEquipment = false;

        // 1. Verifica Amuleto de Proteção (estilo Amulet of Loss)
        if (victim.Record.Equipment.Equipped.TryGetValue(EquipmentSlot.Amulet, out var amulet) &&
            amulet.ProtectsEquipmentOnPvpDeath)
        {
            victim.Record.Equipment.Equipped.Remove(EquipmentSlot.Amulet);
            amuletSavedEquipment = true;
        }
        else
        {
            // Cada slot equipado tem chance independente (ex: 10%) de dropar
            foreach (var slot in victim.Record.Equipment.Equipped.Keys.ToList())
            {
                if (_rng.NextDouble() < _pvpConfig.EquippedSlotDropChance)
                {
                    if (victim.Record.Equipment.Equipped.Remove(slot, out var droppedEq))
                    {
                        droppedItems.Add(droppedEq);
                    }
                }
            }
        }

        // 2. Drop parcial do inventário / mochila (ex: 50%)
        if (victim.Record.Inventory.Count > 0 && _pvpConfig.InventoryDropFraction > 0)
        {
            var dropCount = Math.Max(1, (int)Math.Round(victim.Record.Inventory.Count * _pvpConfig.InventoryDropFraction, MidpointRounding.AwayFromZero));
            dropCount = Math.Min(dropCount, victim.Record.Inventory.Count);
            for (var i = 0; i < dropCount; i++)
            {
                var idx = _rng.Next(victim.Record.Inventory.Count);
                droppedItems.Add(victim.Record.Inventory[idx]);
                victim.Record.Inventory.RemoveAt(idx);
            }
        }

        // 3. Drop parcial de ouro (ex: 30%)
        var droppedGold = victim.Record.Gold > 0
            ? (int)Math.Floor(victim.Record.Gold * _pvpConfig.GoldDropFraction)
            : 0;
        victim.Record.Gold = Math.Max(0, victim.Record.Gold - droppedGold);

        // 4. Respawn seguro na Vila de Slopia + recalcula stats pós-drop
        var deathZ = victim.Record.Z;
        victim.Record.X = Map.TownSpawn.X;
        victim.Record.Y = Map.TownSpawn.Y;
        victim.Record.Z = 0;
        victim.LastZoneType = ZoneType.SafeTown;
        victim.LastBiome = BiomeType.Town;
        victim.CombatLockUntilTick = 0;
        RecalculatePlayerStats(victim, clampVitals: false);

        var killerName = killer?.Record.Name ?? "um rival";
        var deathState = BuildDeathStateLocked(
            victim,
            causeOfDeath: $"Abatido em Zona PvP Aberta por {killerName}",
            killerName: killerName,
            isPvpDeath: true,
            deathX: deathX,
            deathY: deathY,
            deathZ: deathZ,
            xpLost: 0,
            goldLost: droppedGold,
            itemsDroppedCount: droppedItems.Count,
            amuletSavedEquipment: amuletSavedEquipment);

        if (victim.IsDisconnected)
        {
            victim.Record.Hp = Math.Max(1, victim.Derived.MaxHp / 2);
            victim.Record.Mp = Math.Max(1, victim.Derived.MaxMp / 2);
        }
        else
        {
            victim.PendingDeath = deathState;
            victim.Record.Hp = 0;
            victim.Record.Mp = Math.Max(1, victim.Derived.MaxMp / 2);
            outbox.Add(new OutboundMessage(victim.Record.Id, new PlayerDiedMessage(deathState)));
        }

        // 5. Cria Corpse Container saqueável em transação atômica SQLite
        var nowUtc = DateTimeOffset.UtcNow;
        var corpse = new CorpseRecord
        {
            CorpseId = $"crp_{++_corpseSeq}_{Guid.NewGuid():N}"[..16],
            OwnerPlayerId = victim.Record.Id,
            OwnerName = victim.Record.Name,
            X = deathX,
            Y = deathY,
            Z = deathZ,
            Gold = droppedGold,
            Items = droppedItems,
            PriorityKillerId = killer?.Record.Id,
            PriorityUntilUtc = killer is not null ? nowUtc.AddSeconds(_pvpConfig.KillerLootPrioritySeconds) : null,
            ExpiresAtUtc = nowUtc.AddSeconds(_pvpConfig.CorpseLifetimeSeconds)
        };

        _database.ExecuteAtomicPvpDeathCorpse(victim.Record, corpse);
        _corpses[corpse.CorpseId] = corpse;

        var amuletNote = amuletSavedEquipment
            ? " Seu Amuleto de Protecao se estilhacou e salvou TODOS os seus equipamentos!"
            : string.Empty;

        BroadcastLogLocked(
            outbox,
            "pvp",
            $"[☠ PVP] {victim.Record.Name} tombou para {killerName} em ({deathX},{deathY})! Espolio (%) deixado: {droppedItems.Count} item(ns) e {droppedGold}g.");

        return $"Voce morreu em Zona PvP para {killerName}! Perdeu {droppedItems.Count} item(ns) e {droppedGold}g no Corpse Container.{amuletNote}";
    }

    private void HandleLootCorpseLocked(ConnectedPlayer looter, string corpseId, List<OutboundMessage> outbox)
    {
        if (looter.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage("Não é possível saquear corpos durante combate.")));
            return;
        }

        if (!_corpses.TryGetValue(corpseId, out var corpse))
        {
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage("Este espólio já foi saqueado ou expirou.")));
            return;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        if (corpse.ExpiresAtUtc <= nowUtc)
        {
            _corpses.Remove(corpseId);
            _database.DeleteCorpse(corpseId);
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage("Este espólio expirou.")));
            return;
        }

        var dist = new GridPos(looter.Record.X, looter.Record.Y).ManhattanDistance(new GridPos(corpse.X, corpse.Y));
        if (dist > 2)
        {
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage("Aproxime-se do Corpse Container (%) para saquear.")));
            return;
        }

        if (!string.IsNullOrWhiteSpace(corpse.PriorityKillerId) &&
            corpse.PriorityUntilUtc.HasValue &&
            nowUtc < corpse.PriorityUntilUtc.Value &&
            looter.Record.Id != corpse.PriorityKillerId)
        {
            var secs = (int)Math.Ceiling((corpse.PriorityUntilUtc.Value - nowUtc).TotalSeconds);
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage($"Espólio protegido ao vencedor por mais {secs}s.")));
            return;
        }

        looter.Record.Gold += corpse.Gold;
        looter.Record.Inventory.AddRange(corpse.Items);

        if (!_database.ExecuteAtomicLootCorpse(looter.Record, corpseId))
        {
            // Rollback em memória caso outro processo já tivesse removido
            looter.Record.Gold -= corpse.Gold;
            foreach (var it in corpse.Items)
                looter.Record.Inventory.Remove(it);
            _corpses.Remove(corpseId);
            outbox.Add(new OutboundMessage(looter.Record.Id, new ErrorMessage("Este espólio já foi saqueado.")));
            return;
        }

        _corpses.Remove(corpseId);
        outbox.Add(new OutboundMessage(looter.Record.Id, new LogMessage("pvp", $"Você saqueou o corpo de {corpse.OwnerName}: +{corpse.Gold}g e {corpse.Items.Count} item(ns)!")));
        outbox.Add(new OutboundMessage(looter.Record.Id, BuildCharacterSheetLocked(looter)));
    }

    private void CleanupExpiredCorpsesLocked()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        foreach (var id in _corpses.Values.Where(c => c.ExpiresAtUtc <= nowUtc).Select(c => c.CorpseId).ToList())
        {
            _corpses.Remove(id);
            _database.DeleteCorpse(id);
        }
    }

    private void ProcessDisconnectedCombatLockedPlayersLocked(List<OutboundMessage> outbox)
    {
        foreach (var player in _players.Values.Where(p => p.IsDisconnected).ToList())
        {
            if (player.InBattleId is null && CurrentTick >= player.CombatLockUntilTick)
            {
                _players.Remove(player.Record.Id);
                RemovePlayerFromPartyLocked(player, outbox, reason: "desconectou-se");
                _database.SavePlayer(player.Record);
                BroadcastLogLocked(outbox, "system", $"{player.Record.Name} saiu do servidor após o fim do Combat Lock.");
            }
        }
    }
}
