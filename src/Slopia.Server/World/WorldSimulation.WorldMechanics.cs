using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.World.ClassWorldMechanics;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    private readonly Dictionary<string, (int X, int Y, int Z)> _playerWorldAnchors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int X, int Y, int Z, long ExpiresTick)> _playerOverworldTraps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int X, int Y, int Z, long ExpiresTick)> _playerSupportTurrets = new(StringComparer.Ordinal);

    public WorldPassiveModifiers GetPlayerWorldModifiersLocked(ConnectedPlayer player)
    {
        var biome = Map.GetBiome(player.Record.X, player.Record.Y, player.Record.Z);
        var isTown = Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) == ZoneType.SafeTown;
        var ctx = new WorldMechanicContext(
            player.Record.Level,
            player.Record.X,
            player.Record.Y,
            player.Record.Z,
            biome,
            isTown,
            player.PartyId is not null,
            player.Record.CapturedCompanions.Count);

        var birthMech = WorldClassMechanicRegistry.GetOrNull(player.Record.BirthClassId);
        var specMech = WorldClassMechanicRegistry.GetOrNull(player.Record.SpecializedClassId);

        var a = birthMech?.ComputePassiveModifiers(ctx) ?? new WorldPassiveModifiers();
        var b = specMech is not null && !string.Equals(player.Record.BirthClassId, player.Record.SpecializedClassId, StringComparison.OrdinalIgnoreCase)
            ? specMech.ComputePassiveModifiers(ctx)
            : new WorldPassiveModifiers();

        // Coleta OverworldSkillMod de nós já desbloqueados na árvore do jogador!
        var treeMods = CollectUnlockedOverworldSkillModsLocked(player);
        return WorldPassiveModifiers.Combine(a, b, treeMods);
    }

    private Dictionary<WorldSkillModKind, double> CollectUnlockedOverworldSkillModsLocked(ConnectedPlayer player)
    {
        if (player.CachedTreeWorldMods is not null)
            return player.CachedTreeWorldMods;

        var result = new Dictionary<WorldSkillModKind, double>();
        if (player.Record.UnlockedNodeIds.Count > 0)
        {
            var unlockedSet = new HashSet<string>(player.Record.UnlockedNodeIds, StringComparer.OrdinalIgnoreCase);
            var nodes = GetPlayerAllTreeNodesLocked(player);
            foreach (var node in nodes)
            {
                if (!unlockedSet.Contains(node.NodeId))
                    continue;
                foreach (var op in node.Skill.Effects)
                {
                    if (op.Op == EffectOp.OverworldSkillMod && op.WorldModKind != WorldSkillModKind.None)
                        result[op.WorldModKind] = result.GetValueOrDefault(op.WorldModKind) + op.WorldModValue;
                }
            }
        }

        player.CachedTreeWorldMods = result;
        return result;
    }

    private List<SkillTreeNode> GetPlayerAllTreeNodesLocked(ConnectedPlayer player) =>
        GetPlayerClassTreeNodes(player);

    private void HandleUseClassFieldSkillLocked(ConnectedPlayer player, UseClassFieldSkillIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null || player.PendingDeath is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Ação de campo só pode ser usada fora de combate.")));
            return;
        }

        var slot = intent.SlotIndex == 1 ? 1 : 0;
        var classId = slot == 0 ? player.Record.BirthClassId : player.Record.SpecializedClassId;
        var mech = WorldClassMechanicRegistry.GetOrNull(classId);
        if (mech is null)
            return;

        var cdUntil = slot == 0 ? player.FieldSlot0CooldownUntilTick : player.FieldSlot1CooldownUntilTick;
        if (CurrentTick < cdUntil)
        {
            var remSec = Math.Max(1, (int)Math.Ceiling((cdUntil - CurrentTick) / 20.0));
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"[{mech.FieldAbilityName}] em recarga ({remSec}s).")));
            return;
        }

        var hasAnchor = _playerWorldAnchors.TryGetValue(player.Record.Id, out var anchor);
        var dirX = intent.DirX != 0 || intent.DirY != 0 ? Math.Clamp(intent.DirX, -1, 1) : player.LastFacingDx;
        var dirY = intent.DirX != 0 || intent.DirY != 0 ? Math.Clamp(intent.DirY, -1, 1) : player.LastFacingDy;
        if (dirX == 0 && dirY == 0) dirY = 1;

        var ctx = new WorldFieldActionContext(
            player.Record.Id,
            player.Record.Level,
            player.Record.X,
            player.Record.Y,
            player.Record.Z,
            dirX,
            dirY,
            Map.GetBiome(player.Record.X, player.Record.Y, player.Record.Z),
            Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) == ZoneType.SafeTown,
            hasAnchor,
            anchor.X,
            anchor.Y,
            anchor.Z,
            (int)(CurrentTick ^ player.Record.Id.GetHashCode()));

        var res = mech.ExecuteFieldAbility(ctx);
        if (!res.Success)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage(res.Message)));
            return;
        }

        // Aplica redução de cooldown de nós OverworldSkillMod da árvore
        var treeMods = CollectUnlockedOverworldSkillModsLocked(player);
        var cdReduction = Math.Clamp(treeMods.GetValueOrDefault(WorldSkillModKind.FieldCooldownReduction), 0.0, 0.40);
        var effectiveCdTicks = Math.Max(40, (int)Math.Round(mech.FieldCooldownTicks * (1.0 - cdReduction)));
        if (slot == 0) player.FieldSlot0CooldownUntilTick = CurrentTick + effectiveCdTicks;
        else player.FieldSlot1CooldownUntilTick = CurrentTick + effectiveCdTicks;

        // 1. Teleporte até aliado da Party (Transmissão Instantânea)
        var teleportedToParty = false;
        if (res.TeleportToPartyMate && player.PartyId is not null)
        {
            var mate = _players.Values.FirstOrDefault(p =>
                p.PartyId == player.PartyId && p.Record.Id != player.Record.Id &&
                !p.IsDisconnected && p.InstanceId == player.InstanceId && p.Record.Z == player.Record.Z);
            if (mate is not null)
            {
                player.Record.X = mate.Record.X;
                player.Record.Y = mate.Record.Y;
                player.MovedThisTick = true;
                player.IsDirty = true;
                teleportedToParty = true;
            }
        }

        // 2. Dash / Blink / Gancho / Salto Dracônico
        if (!teleportedToParty && res.DashDistance > 0 && player.InstanceId is null)
        {
            var finalX = player.Record.X;
            var finalY = player.Record.Y;
            for (var step = 1; step <= res.DashDistance; step++)
            {
                var nx = player.Record.X + (dirX * step);
                var ny = player.Record.Y + (dirY * step);
                if (Map.IsWalkable(nx, ny, player.Record.Z))
                {
                    finalX = nx;
                    finalY = ny;
                }
                else if (!res.IgnoreObstaclesDuringDash)
                {
                    break;
                }
            }
            if (finalX != player.Record.X || finalY != player.Record.Y)
            {
                player.Record.X = finalX;
                player.Record.Y = finalY;
                player.MovedThisTick = true;
                player.IsDirty = true;
            }
        }

        // 3. Âncora Espacial / Temporal / Kunai / Fogueira
        if (res.SaveOrToggleAnchor && player.InstanceId is null)
        {
            if (hasAnchor && !res.PlaceAshBonfire &&
                anchor.Z == player.Record.Z &&
                Math.Abs(anchor.X - player.Record.X) + Math.Abs(anchor.Y - player.Record.Y) <= 24)
            {
                player.Record.X = anchor.X;
                player.Record.Y = anchor.Y;
                player.Record.Z = anchor.Z;
                player.MovedThisTick = true;
                player.IsDirty = true;
                _playerWorldAnchors.Remove(player.Record.Id);
            }
            else
            {
                _playerWorldAnchors[player.Record.Id] = (player.Record.X, player.Record.Y, player.Record.Z);
            }
        }

        // 4. Furtividade & Velocidade
        if (res.StealthTicks > 0)
            player.StealthUntilTick = Math.Max(player.StealthUntilTick, CurrentTick + res.StealthTicks);
        if (res.SpeedBuffTicks > 0)
            player.SpeedBuffUntilTick = Math.Max(player.SpeedBuffUntilTick, CurrentTick + res.SpeedBuffTicks);

        // 5. Buffs pré-batalha
        if (res.PreBattleShield > 0)
            player.PendingPreBattleShield = Math.Max(player.PendingPreBattleShield, res.PreBattleShield);
        if (res.PreBattleAtbBonus > 0)
            player.PendingPreBattleAtbBonus = Math.Max(player.PendingPreBattleAtbBonus, res.PreBattleAtbBonus);

        // 6. Cura & Restauração (própria ou Party)
        if (res.HealHpPercent > 0 || res.RestoreMpPercent > 0)
        {
            IEnumerable<ConnectedPlayer> targets = res.HealParty && player.PartyId is not null
                ? _players.Values.Where(p => p.PartyId == player.PartyId && p.Record.Z == player.Record.Z && p.InBattleId is null)
                : [player];
            foreach (var t in targets)
            {
                if (res.HealHpPercent > 0)
                    t.Record.Hp = Math.Min(t.Derived.MaxHp, t.Record.Hp + Math.Max(10, (int)Math.Round(t.Derived.MaxHp * (res.HealHpPercent / 100.0))));
                if (res.RestoreMpPercent > 0)
                    t.Record.Mp = Math.Min(t.Derived.MaxMp, t.Record.Mp + Math.Max(6, (int)Math.Round(t.Derived.MaxMp * (res.RestoreMpPercent / 100.0))));
                t.IsDirty = true;
            }
        }

        // 7. Dispersar Aggro / Empurrar / Nocautear monstros fracos próximos
        if (res.DropAggroInRadius || res.PushMonstersDistance > 0 || res.StunWeakMonstersInRadius)
        {
            var radius = Math.Max(5, res.AggroRadiusEffect);
            foreach (var m in _monsters.Values.Where(m => m.InstanceId == player.InstanceId && m.Z == player.Record.Z && m.InBattleId is null && m.Hp > 0))
            {
                var dist = Math.Abs(m.X - player.Record.X) + Math.Abs(m.Y - player.Record.Y);
                if (dist > radius) continue;

                if (res.DropAggroInRadius)
                    m.AggroCooldownUntilTick = Math.Max(m.AggroCooldownUntilTick, CurrentTick + 160);

                if (res.StunWeakMonstersInRadius && m.Level <= player.Record.Level - 3 && !m.IsRaidBoss && !m.IsDungeonBoss)
                    m.AggroCooldownUntilTick = Math.Max(m.AggroCooldownUntilTick, CurrentTick + 300);

                if (res.PushMonstersDistance > 0 && !m.IsRaidBoss)
                {
                    var pdx = Math.Sign(m.X - player.Record.X);
                    var pdy = Math.Sign(m.Y - player.Record.Y);
                    if (pdx == 0 && pdy == 0) pdx = 1;
                    for (var s = 0; s < res.PushMonstersDistance; s++)
                    {
                        var nx = m.X + pdx;
                        var ny = m.Y + pdy;
                        if (Map.IsWalkable(nx, ny, m.Z)) { m.X = nx; m.Y = ny; } else break;
                    }
                }
            }
        }

        // 8. Armadilha de Campo / Torreta Hextec
        if (res.PlantOverworldTrap)
            _playerOverworldTraps[player.Record.Id] = (player.Record.X, player.Record.Y, player.Record.Z, CurrentTick + 1200);
        if (res.DeploySupportTurret)
            _playerSupportTurrets[player.Record.Id] = (player.Record.X, player.Record.Y, player.Record.Z, CurrentTick + 1200);

        // 9. Transmutação Alquímica de Campo
        if (res.TransmuteCommonItem)
        {
            var common = player.Record.Inventory.FirstOrDefault(i => i.Rarity == ItemRarity.Comum && !i.IsConsumable);
            if (common is not null)
            {
                player.Record.Inventory.Remove(common);
                player.Record.Gold += 45 + (player.Record.Level * 4);
                player.IsDirty = true;
            }
        }

        // 10. Limpar Armadilhas de Piso próximas
        if (res.ClearFieldHazards && player.InstanceId is null)
        {
            for (var oy = -4; oy <= 4; oy++)
            {
                for (var ox = -4; ox <= 4; ox++)
                {
                    var tx = player.Record.X + ox;
                    var ty = player.Record.Y + oy;
                    if (Map.GetTile(tx, ty, player.Record.Z) == TileType.TrapTile)
                    {
                        _triggeredWorldTraps[new GridPos3D(tx, ty, player.Record.Z)] = CurrentTick + 1200;
                        Map.SetDynamicTile(tx, ty, player.Record.Z, TileType.DungeonFloor);
                    }
                }
            }
        }

        // 11. Radar pings (se acionado)
        List<RadarPingDto>? pings = null;
        if (res.RadarRevealRadius > 0 && res.RadarRevealFlags != WorldRadarFlags.None)
        {
            pings = BuildRadarPingsLocked(player, res.RadarRevealRadius, res.RadarRevealFlags);
            player.TemporaryRadarUntilTick = CurrentTick + 200;
            player.TemporaryRadarFlags = res.RadarRevealFlags;
            player.TemporaryRadarRadius = res.RadarRevealRadius;
        }

        var cdSec = Math.Max(1, (int)Math.Ceiling(effectiveCdTicks / 20.0));
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[{mech.FieldAbilityName}] {res.Message}")));
        outbox.Add(new OutboundMessage(player.Record.Id, new FieldEffectEventMessage(
            player.Record.Id,
            classId,
            mech.FieldAbilityName,
            res.EffectKind,
            player.Record.X,
            player.Record.Y,
            player.Record.Z,
            res.Message,
            cdSec,
            pings)));
    }

    public List<RadarPingDto> BuildRadarPingsLocked(ConnectedPlayer viewer, int radius, WorldRadarFlags flags)
    {
        var pings = new List<RadarPingDto>();
        if (radius <= 0 || flags == WorldRadarFlags.None || viewer.InstanceId is not null)
            return pings;

        var px = viewer.Record.X;
        var py = viewer.Record.Y;
        var pz = viewer.Record.Z;

        if (flags.HasFlag(WorldRadarFlags.Bosses) || flags.HasFlag(WorldRadarFlags.RareMobs))
        {
            foreach (var m in _monsters.Values)
            {
                if (m.InstanceId is not null || m.Hp <= 0) continue;
                var zOk = m.Z == pz || (flags.HasFlag(WorldRadarFlags.AdjacentZ) && Math.Abs(m.Z - pz) == 1);
                if (!zOk) continue;
                var dist = Math.Abs(m.X - px) + Math.Abs(m.Y - py);
                if (dist > radius) continue;

                if (flags.HasFlag(WorldRadarFlags.Bosses) && (m.IsRaidBoss || m.IsDungeonBoss || m.TileFootprint > 1))
                    pings.Add(new RadarPingDto(m.X, m.Y, m.Z, "boss", $"{m.Name} Nv.{m.Level}"));
                else if (flags.HasFlag(WorldRadarFlags.RareMobs) && m.Level >= viewer.Record.Level)
                    pings.Add(new RadarPingDto(m.X, m.Y, m.Z, "mob", $"{m.Name} Nv.{m.Level}"));

                if (pings.Count >= 18) break;
            }
        }

        if (flags.HasFlag(WorldRadarFlags.Chests))
        {
            foreach (var c in Map.Structures.ChestSpawns)
            {
                if (c.Z != pz) continue;
                if (Math.Abs(c.X - px) + Math.Abs(c.Y - py) <= radius && !_openedWorldChests.ContainsKey(new GridPos3D(c.X, c.Y, c.Z)))
                    pings.Add(new RadarPingDto(c.X, c.Y, c.Z, "chest", "Baú de Tesouro"));
                if (pings.Count >= 24) break;
            }
        }

        if (flags.HasFlag(WorldRadarFlags.PartyMembers) && viewer.PartyId is not null)
        {
            foreach (var p in _players.Values)
            {
                if (p.PartyId == viewer.PartyId && p.Record.Id != viewer.Record.Id && p.Record.Z == pz)
                    pings.Add(new RadarPingDto(p.Record.X, p.Record.Y, p.Record.Z, "party", p.Record.Name));
            }
        }

        return pings;
    }

    private void ApplyPreBattleWorldMechanicBonusesLocked(ConnectedPlayer starter, BattleState battle, CombatantState playerCombatant, List<CombatantState> enemyCombatants)
    {
        if (starter.PendingPreBattleShield > 0)
        {
            playerCombatant.ShieldHp += starter.PendingPreBattleShield;
            battle.AddLog($"[Preparação de Campo] {starter.Record.Name} iniciou com +{starter.PendingPreBattleShield} de Escudo!");
            starter.PendingPreBattleShield = 0;
        }

        if (starter.PendingPreBattleAtbBonus > 0)
        {
            playerCombatant.Atb = Math.Min(StatsCalculator.AtbMax, playerCombatant.Atb + starter.PendingPreBattleAtbBonus);
            starter.PendingPreBattleAtbBonus = 0;
        }

        // Armadilha de Campo do Caçador armada perto do combate!
        if (_playerOverworldTraps.TryGetValue(starter.Record.Id, out var trap) &&
            trap.ExpiresTick >= CurrentTick &&
            trap.Z == starter.Record.Z &&
            Math.Abs(trap.X - battle.OriginX) + Math.Abs(trap.Y - battle.OriginY) <= 8)
        {
            _playerOverworldTraps.Remove(starter.Record.Id);
            var primary = enemyCombatants.FirstOrDefault();
            if (primary is not null)
            {
                primary.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Stun, RemainingTurns = 1, Potency = 1.0 });
                primary.MarkedRemainingTurns = 3;
                primary.MarkedBonusDamage = 0.25;
                battle.AddLog($"[ARMADILHA DE CAMPO!] {primary.Name} pisou na armadilha de {starter.Record.Name} (Atordoado + Marcado)!");
            }
        }

        // Torreta Hextec implantada pelo Artífice perto do combate entra lutando automaticamente!
        if (_playerSupportTurrets.TryGetValue(starter.Record.Id, out var turret) &&
            turret.ExpiresTick >= CurrentTick &&
            turret.Z == starter.Record.Z &&
            Math.Abs(turret.X - battle.OriginX) + Math.Abs(turret.Y - battle.OriginY) <= 10)
        {
            _playerSupportTurrets.Remove(starter.Record.Id);
            var tStats = new PrimaryStats(starter.TotalStats.Str, starter.TotalStats.Vit, starter.TotalStats.Mag, starter.TotalStats.Spr, starter.TotalStats.Dex, 10);
            var tDerived = StatsCalculator.CalculateDerived(starter.Record.Level, tStats);
            var tHp = Math.Max(60, starter.Derived.MaxHp / 3);
            battle.Combatants.Add(new CombatantState
            {
                Id = $"turret_{starter.Record.Id}_{CurrentTick}",
                Name = "Torreta Hextec de Campo",
                Glyph = 'T',
                IsSummon = true,
                OwnerId = starter.Record.Id,
                SummonRemainingTurns = 5,
                Side = CombatantSide.Allies,
                Level = starter.Record.Level,
                Stats = tStats,
                Derived = tDerived,
                Hp = tHp,
                MaxHp = tHp,
                Mp = 40,
                MaxMp = 40,
                Atb = 650
            });
            battle.AddLog($"[TORRETA HEXTEC!] A torreta posicionada por {starter.Record.Name} entrou em combate!");
        }
    }
}
