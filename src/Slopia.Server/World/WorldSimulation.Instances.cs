using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    private const int InstanceCleanupIntervalTicks = 200; // 10s
    private const int EmptyInstanceTimeoutTicks = 600;    // 30s

    private readonly Dictionary<string, WorldInstance> _instances = new(StringComparer.Ordinal);
    private int _instanceSeq;

    public int ActiveInstanceCount
    {
        get { lock (_simLock) return _instances.Count; }
    }

    private void HandleEnterDungeonLocked(ConnectedPlayer player, EnterDungeonIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível entrar em masmorra durante um combate.")));
            return;
        }

        if (GetRemainingCombatLockSecondsLocked(player) > 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você está sob Combat Lock PvP e não pode entrar em masmorras.")));
            return;
        }

        if (player.InstanceId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Saia da instância atual antes de entrar em outra masmorra.")));
            return;
        }

        var tier = EndgameCatalog.GetDungeonTierForLevel(intent.LevelBracket);

        // Coleta grupo elegível (solo ou Party no Overworld)
        var entrants = CollectEligibleEntrantsLocked(player, includeParty: intent.AsParty);

        // Se algum membro do grupo já estiver numa masmorra desta faixa, junta-se a ela!
        WorldInstance? existingPartyDungeon = null;
        if (intent.AsParty && player.PartyId is not null && _parties.TryGetValue(player.PartyId, out var party))
        {
            foreach (var memberId in party.MemberIds)
            {
                if (_players.TryGetValue(memberId, out var member) &&
                    member.InstanceId is not null &&
                    _instances.TryGetValue(member.InstanceId, out var inst) &&
                    inst.Kind == InstanceKind.Dungeon &&
                    inst.RecommendedLevelMin == tier.BracketMin &&
                    !inst.BossDefeated)
                {
                    existingPartyDungeon = inst;
                    break;
                }
            }
        }

        WorldInstance targetInstance;
        if (existingPartyDungeon is not null)
        {
            targetInstance = existingPartyDungeon;
        }
        else
        {
            var instId = $"dng_{++_instanceSeq}";
            var (inst, spawnedMonsters) = DungeonInstanceGenerator.GenerateDungeon(
                instId,
                tier,
                entrants.Count,
                CurrentTick,
                _rng,
                () => ++_monsterSeq);

            _instances[instId] = inst;
            foreach (var m in spawnedMonsters)
            {
                _monsters[m.Id] = m;
            }
            targetInstance = inst;
        }

        MovePlayersIntoInstanceLocked(entrants, targetInstance, outbox);
    }

    private void HandleEnterRaidLocked(ConnectedPlayer player, EnterRaidIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível entrar em Raid durante combate.")));
            return;
        }

        if (GetRemainingCombatLockSecondsLocked(player) > 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você está sob Combat Lock PvP e não pode entrar em Raid.")));
            return;
        }

        if (player.InstanceId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Saia da instância atual antes de entrar em uma Raid.")));
            return;
        }

        var raid = EndgameCatalog.GetRaidRequired(intent.RaidId);
        var entrants = CollectEligibleEntrantsLocked(player, includeParty: true);

        // Reutiliza instância de Raid ativa (não concluída) para permitir 4–8+ jogadores juntos!
        var existingRaid = _instances.Values.FirstOrDefault(i =>
            i.Kind == InstanceKind.Raid &&
            i.RaidId == raid.Id &&
            !i.BossDefeated);

        WorldInstance targetInstance;
        if (existingRaid is not null)
        {
            targetInstance = existingRaid;
        }
        else
        {
            var instId = $"raid_{++_instanceSeq}";
            var (inst, raidBoss) = DungeonInstanceGenerator.GenerateRaid(
                instId,
                raid,
                entrants.Count,
                CurrentTick,
                () => ++_monsterSeq);

            _instances[instId] = inst;
            _monsters[raidBoss.Id] = raidBoss;
            targetInstance = inst;

            BroadcastLogLocked(
                outbox,
                "event",
                $"[RAID ABERTA] {player.Record.Name} abriu a Raid [{raid.Name}] (Lv.{raid.RecommendedLevel}, {raid.MinPlayersRecommended}-{raid.MaxPlayersRecommended} jogadores)! Pressione [M] para participar!");
        }

        MovePlayersIntoInstanceLocked(entrants, targetInstance, outbox);
    }

    private void HandleLeaveInstanceLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        if (player.InstanceId is null)
            return;

        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Termine ou fuja da batalha antes de sair da instância.")));
            return;
        }

        var oldInstName = _instances.TryGetValue(player.InstanceId, out var inst) ? inst.Name : "instância";
        if (inst is not null)
            inst.LastActiveTick = CurrentTick;

        player.InstanceId = null;
        var ret = player.ReturnOverworldPos;
        if (!Map.IsWalkable(ret.X, ret.Y))
            ret = Map.TownSpawn;

        player.Record.X = ret.X;
        player.Record.Y = ret.Y;
        player.LastZoneType = Map.GetZoneType(ret.X, ret.Y);
        player.LastBiome = Map.GetBiome(ret.X, ret.Y);
        _database.SavePlayer(player.Record);

        var progress = _database.LoadPlayerRaidProgress(player.Record.Id);
        outbox.Add(new OutboundMessage(player.Record.Id, new InstanceStateMessage(null, Map.Width, Map.Height, null, progress)));
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Você retornou ao Continente de Slopia saindo de {oldInstName}.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldSnapshotLocked(player)));
    }

    private List<ConnectedPlayer> CollectEligibleEntrantsLocked(ConnectedPlayer leader, bool includeParty)
    {
        var list = new List<ConnectedPlayer> { leader };
        if (!includeParty || leader.PartyId is null || !_parties.TryGetValue(leader.PartyId, out var party))
            return list;

        foreach (var memberId in party.MemberIds)
        {
            if (memberId == leader.Record.Id) continue;
            if (_players.TryGetValue(memberId, out var m) &&
                !m.IsDisconnected &&
                m.InstanceId is null &&
                m.InBattleId is null &&
                GetRemainingCombatLockSecondsLocked(m) == 0)
            {
                list.Add(m);
            }
        }
        return list;
    }

    private void MovePlayersIntoInstanceLocked(List<ConnectedPlayer> entrants, WorldInstance instance, List<OutboundMessage> outbox)
    {
        instance.LastActiveTick = CurrentTick;
        var tileRows = instance.ToTileRows();

        foreach (var p in entrants)
        {
            CancelActiveTradeForPlayerLocked(p.Record.Id, outbox, "Troca cancelada ao entrar em instância.");
            p.ReturnOverworldPos = new GridPos(p.Record.X, p.Record.Y);
            p.InstanceId = instance.InstanceId;
            p.Record.X = instance.EntranceSpawn.X;
            p.Record.Y = instance.EntranceSpawn.Y;

            var summary = BuildInstanceSummaryLocked(instance);
            var progress = _database.LoadPlayerRaidProgress(p.Record.Id);
            outbox.Add(new OutboundMessage(p.Record.Id, new InstanceStateMessage(summary, instance.Width, instance.Height, tileRows, progress)));
            outbox.Add(new OutboundMessage(
                p.Record.Id,
                new LogMessage(
                    instance.Kind == InstanceKind.Raid ? "event" : "system",
                    $"Entrou em {instance.Name} (Escala {instance.DifficultyScale:F2}x). Procure o Boss, baús ($) e use [O] ou [M] para sair!")));
            outbox.Add(new OutboundMessage(p.Record.Id, BuildWorldSnapshotLocked(p)));
        }
    }

    private void HandleInstanceTileEffectsAfterMoveLocked(ConnectedPlayer player, WorldInstance instance, List<OutboundMessage> outbox)
    {
        instance.LastActiveTick = CurrentTick;
        var pos = new GridPos(player.Record.X, player.Record.Y);
        if (instance.GetTile(pos.X, pos.Y) == TileType.TrapTile && instance.TriggeredTraps.Add(pos))
        {
            instance.Tiles[pos.X, pos.Y] = TileType.DungeonFloor;
            var dodgeChance = Math.Clamp(0.25 + (player.TotalStats.Dex * 0.01) + (player.TotalStats.Lck * 0.005), 0.25, 0.85);
            if (_rng.NextDouble() <= dodgeChance)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "[Armadilha] Você percebeu o mecanismo e desviou agilmente!")));
            }
            else
            {
                var dmg = Math.Max(8, (int)Math.Round(player.Derived.MaxHp * 0.12));
                player.Record.Hp = Math.Max(1, player.Record.Hp - dmg);
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", $"[Armadilha] Dardos ocultos atingiram você causando {dmg} de dano!")));
            }

            BroadcastInstanceTileRefreshLocked(instance, outbox);
        }
    }

    private bool TryHandleInstanceInteractLocked(ConnectedPlayer player, WorldInstance instance, List<OutboundMessage> outbox)
    {
        var playerPos = new GridPos(player.Record.X, player.Record.Y);

        // 1. Portal de saída [O]
        if (playerPos.ManhattanDistance(instance.ExitPortalPos) <= 1)
        {
            HandleLeaveInstanceLocked(player, outbox);
            return true;
        }

        // 2. Baú de Tesouro [$] na Masmorra (EXIGE derrotar os Guardiões do Baú antes de saquear!)
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > 1) continue;
                var cx = player.Record.X + dx;
                var cy = player.Record.Y + dy;
                var cPos = new GridPos(cx, cy);
                if (instance.GetTile(cx, cy) == TileType.TreasureChest)
                {
                    var livingGuards = _monsters.Values
                        .Where(m => m.InstanceId == instance.InstanceId && m.Hp > 0 && m.GuardedChestPos == cPos)
                        .ToList();

                    if (livingGuards.Count > 0)
                    {
                        outbox.Add(new OutboundMessage(
                            player.Record.Id,
                            new ErrorMessage($"Este baú está protegido por {livingGuards.Count} Guardião(ões)! Derrote-os primeiro!")));

                        var freeGuard = livingGuards.FirstOrDefault(g => g.InBattleId is null);
                        if (freeGuard is not null)
                        {
                            StartMonsterBattleLocked(player, freeGuard, outbox);
                        }
                        return true;
                    }

                    if (instance.OpenedChests.Add(cPos))
                    {
                        instance.Tiles[cx, cy] = TileType.DungeonFloor;
                        var gold = 90 + (instance.RecommendedLevelMax * 22);
                        player.Record.Gold += gold;

                        var itemsWon = new List<ItemInstance>();
                        var itemRolls = instance.RecommendedLevelMax >= 30 ? 2 : 1;
                        for (var r = 0; r < itemRolls; r++)
                        {
                            var loot = AcquireDropItemLocked(instance.RecommendedLevelMax, forceMinRare: true);
                            if (player.Record.Inventory.Count < 40)
                            {
                                EnsureItemSpriteAndAuditLocked(loot, player.Record.Id);
                                player.Record.Inventory.Add(loot);
                                itemsWon.Add(loot);
                            }
                        }

                        // Bônus de poção de suprimento para sustentar a exploração da masmorra!
                        if (player.Record.Inventory.Count < 40)
                        {
                            var potionHeal = 70 + (instance.RecommendedLevelMax * 6);
                            var potionMp = 35 + (instance.RecommendedLevelMax * 3);
                            var dungeonElixir = new ItemInstance
                            {
                                Id = $"itm_{Guid.NewGuid():N}"[..14],
                                Name = $"Elixir de Masmorra Nv.{instance.RecommendedLevelMax}",
                                Description = $"Restaura +{potionHeal} Vida e +{potionMp} Mana.",
                                Slot = EquipmentSlot.Amulet,
                                Rarity = ItemRarity.Incomum,
                                RequiredLevel = 1,
                                IsIdentified = true,
                                IsConsumable = true,
                                RestoreHp = potionHeal,
                                RestoreMp = potionMp,
                                BasePrice = 40 + instance.RecommendedLevelMax * 3
                            };
                            EnsureItemSpriteAndAuditLocked(dungeonElixir, player.Record.Id);
                            player.Record.Inventory.Add(dungeonElixir);
                        }

                        _database.SavePlayer(player.Record);
                        var lootLabels = string.Join(", ", itemsWon.Select(i => $"[{i.Rarity}] {i.Name}"));
                        outbox.Add(new OutboundMessage(
                            player.Record.Id,
                            new LogMessage("combat", $"[Baú do Tesouro] Você abriu o cofre: +{gold}g, Elixir e {lootLabels}!")));
                        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                        BroadcastInstanceTileRefreshLocked(instance, outbox);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private bool TryEnterOverworldPortalLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        var pos = new GridPos(player.Record.X, player.Record.Y);
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > 1) continue;
                var tx = pos.X + dx;
                var ty = pos.Y + dy;
                if (Map.GetTile(tx, ty) == TileType.DungeonPortal)
                {
                    var bracket = Map.GetDungeonBracketForPortal(tx, ty);
                    HandleEnterDungeonLocked(player, new EnterDungeonIntent(bracket, AsParty: true), outbox);
                    return true;
                }
            }
        }
        return false;
    }

    private void HandleBossOrRaidVictoryLocked(
        BattleState battle,
        List<WorldMonster> defeatedMonsters,
        List<ConnectedPlayer> victoriousPlayers,
        List<OutboundMessage> outbox)
    {
        if (battle.InstanceId is null || !_instances.TryGetValue(battle.InstanceId, out var instance))
            return;

        var defeatedBoss = defeatedMonsters.FirstOrDefault(m => m.IsDungeonBoss || m.IsRaidBoss);
        if (defeatedBoss is null)
            return;

        instance.BossDefeated = true;
        instance.LastActiveTick = CurrentTick;

        if (instance.Kind == InstanceKind.Raid && instance.RaidDef is not null)
        {
            var raid = instance.RaidDef;
            var clearSeconds = Math.Max(1, (int)((CurrentTick - instance.CreatedAtTick) / StatsCalculator.BaseTickRateHz));

            foreach (var p in victoriousPlayers)
            {
                var mythic = ProceduralItemGenerator.CreateMythicRaidDrop(raid.RecommendedLevel, raid.MythicTheme, _rng);
                var bonusGold = 400 + (raid.RecommendedLevel * 15);
                var bonusXp = 300 + (raid.RecommendedLevel * 25);

                p.Record.Gold += bonusGold;
                if (p.Record.Inventory.Count < 40)
                    p.Record.Inventory.Add(mythic);
                GrantXpLocked(p, bonusXp);

                // Transação atômica SQLite: salva jogador + loot Mítico + raid_progress!
                _database.RecordRaidClearAtomic(p.Record, raid.Id, clearSeconds);

                var progress = _database.LoadPlayerRaidProgress(p.Record.Id);
                outbox.Add(new OutboundMessage(
                    p.Record.Id,
                    new LogMessage("event", $"[RAID CONCLUÍDA!] {raid.BossName} tombou em {clearSeconds}s! Loot Mítico: [{mythic.Rarity}] {mythic.Name} (+{bonusGold}g, +{bonusXp} XP)!")));
                outbox.Add(new OutboundMessage(p.Record.Id, new InstanceStateMessage(BuildInstanceSummaryLocked(instance), instance.Width, instance.Height, instance.ToTileRows(), progress)));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }

            var heroes = string.Join(", ", victoriousPlayers.Select(v => v.Record.Name));
            BroadcastLogLocked(
                outbox,
                "event",
                $"[GLÓRIA DE SLOPIA] {heroes} derrotaram {raid.BossName} na Raid [{raid.Name}] em {clearSeconds}s!");
        }
        else
        {
            // Boss de Masmorra Temática concluído!
            var bonusGold = 80 + (instance.RecommendedLevelMax * 10);
            foreach (var p in victoriousPlayers)
            {
                p.Record.Gold += bonusGold;
                var bossLoot = AcquireDropItemLocked(instance.RecommendedLevelMax, forceMinRare: true);
                if (p.Record.Inventory.Count < 40)
                    p.Record.Inventory.Add(bossLoot);
                _database.SavePlayer(p.Record);

                outbox.Add(new OutboundMessage(
                    p.Record.Id,
                    new LogMessage("combat", $"[MASMORRA CONCLUÍDA!] Boss {defeatedBoss.Name} derrotado! +{bonusGold}g e [{bossLoot.Rarity}] {bossLoot.Name}! Volte ao portal [O] ou [M] para sair.")));
                outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
            }
        }
    }

    private void CleanupInactiveInstancesLocked()
    {
        foreach (var inst in _instances.Values.ToList())
        {
            var hasPlayers = _players.Values.Any(p => p.InstanceId == inst.InstanceId);
            if (hasPlayers)
            {
                inst.LastActiveTick = CurrentTick;
                continue;
            }

            if (CurrentTick - inst.LastActiveTick >= EmptyInstanceTimeoutTicks)
            {
                _instances.Remove(inst.InstanceId);
                foreach (var mId in _monsters.Values.Where(m => m.InstanceId == inst.InstanceId).Select(m => m.Id).ToList())
                {
                    _monsters.Remove(mId);
                }
            }
        }
    }

    private void BroadcastInstanceTileRefreshLocked(WorldInstance instance, List<OutboundMessage> outbox)
    {
        var rows = instance.ToTileRows();
        var summary = BuildInstanceSummaryLocked(instance);
        foreach (var p in _players.Values.Where(p => p.InstanceId == instance.InstanceId && !p.IsDisconnected))
        {
            outbox.Add(new OutboundMessage(p.Record.Id, new InstanceStateMessage(summary, instance.Width, instance.Height, rows)));
        }
    }

    private InstanceSummaryDto BuildInstanceSummaryLocked(WorldInstance inst) => new(
        inst.InstanceId,
        inst.Kind,
        inst.Name,
        inst.RecommendedLevelMin,
        inst.RecommendedLevelMax,
        _monsters.Values.Count(m => m.InstanceId == inst.InstanceId && m.Hp > 0),
        inst.BossDefeated,
        _players.Values.Count(p => p.InstanceId == inst.InstanceId),
        inst.DifficultyScale,
        inst.RaidId);
}
