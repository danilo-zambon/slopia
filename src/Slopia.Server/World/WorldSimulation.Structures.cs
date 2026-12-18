using System.Text.Json;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

internal sealed class EnemyVillageRuntimeState
{
    public const int MaxStage = 5;
    public required EnemyVillageTemplate Template { get; init; }
    public int Stage { get; set; } = 1;
    public long NextExpansionTick { get; set; }
    public int DefendersSlainThisStage { get; set; }
}

internal sealed class PersistedVillageStage
{
    public string Id { get; set; } = string.Empty;
    public int Stage { get; set; } = 1;
}

public sealed partial class WorldSimulation
{
    private const int OpenWorldChestRespawnTicks = 3600; // 3 min
    private const int OpenWorldBossRespawnTicks = 2400;  // 2 min
    private const int RemoteWaystoneTeleportCost = 25;

    private readonly Dictionary<string, EnemyVillageRuntimeState> _enemyVillages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<GridPos3D, long> _openedWorldChests = new();
    private readonly Dictionary<GridPos3D, long> _triggeredWorldTraps = new();
    private readonly Dictionary<string, long> _deadBossRespawnTicks = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _enemyVillageExpansionIntervalTicks;

    public IReadOnlyList<EnemyVillageSummaryDto> GetEnemyVillagesSummary()
    {
        lock (_simLock)
        {
            return _enemyVillages.Values.Select(v => new EnemyVillageSummaryDto(
                v.Template.Id,
                v.Template.Name,
                v.Template.CenterX,
                v.Template.CenterY,
                v.Stage,
                EnemyVillageRuntimeState.MaxStage,
                _monsters.Values.Count(m => m.InstanceId is null && m.Hp > 0 && m.EnemyVillageId == v.Template.Id),
                _monsters.Values.Any(m => m.InstanceId is null && m.Hp > 0 && m.EnemyVillageId == v.Template.Id && m.IsVillageChieftain))).ToList();
        }
    }

    private void InitializeOpenWorldStructuresLocked()
    {
        // 1. Spawna todos os Chefes de Masmorras (10) e Chefes de Raides (4) fisicamente no mapa!
        foreach (var bossSpawn in Map.Structures.BossSpawns)
        {
            SpawnPhysicalWorldBossLocked(bossSpawn);
        }

        // 2. Spawna os Guardiões de Baús das Masmorras, Ruínas e Estruturas físicas!
        foreach (var chest in Map.Structures.ChestSpawns)
        {
            if (chest.RequiresGuards && chest.GuardCount > 0)
            {
                SpawnPhysicalChestGuardsLocked(chest);
            }
        }

        // 3. Spawna monstros de patrulha nos corredores das 10 Masmorras físicas (Z = -1)
        foreach (var s in Map.Structures.Structures.Where(s => s.Kind == StructureKind.Dungeon))
        {
            var lvl = Math.Clamp(s.RecommendedLevel + 2, 1, 98);
            (int Dx, int Dy)[] hallSpots = [(-6, 0), (6, 0), (0, -5), (-11, 2), (11, -2)];
            foreach (var (dx, dy) in hallSpots)
            {
                var mx = s.CenterX + dx;
                var my = s.CenterY + dy;
                if (Map.IsWalkable(mx, my, -1))
                {
                    SpawnThemedStructureMonsterLocked(mx, my, -1, s.ThemeBiome, lvl);
                }
            }
        }

        // 4. Inicializa Aldeias de Inimigos dinâmicas (carrega estágio salvo do SQLite se houver!)
        var savedStages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var savedJson = _database.LoadWorldState("enemy_villages");
        if (!string.IsNullOrWhiteSpace(savedJson))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<List<PersistedVillageStage>>(savedJson, ProtocolSerializer.Options);
                if (loaded is not null)
                {
                    foreach (var row in loaded)
                        savedStages[row.Id] = Math.Clamp(row.Stage, 1, EnemyVillageRuntimeState.MaxStage);
                }
            }
            catch
            {
                // Ignora estado legado malformado
            }
        }

        var idx = 0;
        foreach (var tpl in Map.Structures.EnemyVillages)
        {
            var initialStage = savedStages.TryGetValue(tpl.Id, out var st) ? st : 1;
            var state = new EnemyVillageRuntimeState
            {
                Template = tpl,
                Stage = initialStage,
                NextExpansionTick = _enemyVillageExpansionIntervalTicks + (idx * 600)
            };
            _enemyVillages[tpl.Id] = state;
            StampEnemyVillageTilesLocked(state);
            EnsureEnemyVillageGarrisonLocked(state);
            idx++;
        }
    }

    // ===================== ALDEIAS DE INIMIGOS QUE SE EXPANDEM =====================

    private void StepEnemyVillagesAndRespawnsLocked(List<OutboundMessage> outbox)
    {
        // 1. Expansão orgânica das Aldeias de Inimigos ao longo do tempo!
        var anyVillageChanged = false;
        foreach (var v in _enemyVillages.Values)
        {
            if (_enemyVillageExpansionIntervalTicks <= 0)
                continue;

            if (CurrentTick >= v.NextExpansionTick)
            {
                v.NextExpansionTick = CurrentTick + _enemyVillageExpansionIntervalTicks;
                if (v.Stage < EnemyVillageRuntimeState.MaxStage)
                {
                    v.Stage++;
                    v.DefendersSlainThisStage = 0;
                    StampEnemyVillageTilesLocked(v);
                    EnsureEnemyVillageGarrisonLocked(v);
                    anyVillageChanged = true;

                    if (v.Stage >= 3)
                    {
                        BroadcastLogLocked(
                            outbox,
                            "event",
                            $"[EXPANSAO INIMIGA] {v.Template.Name} ({v.Template.CenterX},{v.Template.CenterY}) expandiu-se para o Estagio {v.Stage}/{EnemyVillageRuntimeState.MaxStage}! Derrote seus guerreiros para conter o avanco!");
                    }
                }
                else
                {
                    // Estágio máximo: reforça a guarnição se houver baixas
                    EnsureEnemyVillageGarrisonLocked(v);
                }
            }
        }

        if (anyVillageChanged)
        {
            PersistEnemyVillagesStateLocked();
        }

        // 2. Respawn de Baús de Tesouro e Armadilhas no Mundo Aberto
        if (_openedWorldChests.Count > 0)
        {
            foreach (var (pos, respawnTick) in _openedWorldChests.ToList())
            {
                if (CurrentTick >= respawnTick)
                {
                    _openedWorldChests.Remove(pos);
                    Map.ClearDynamicTile(pos.X, pos.Y, pos.Z);
                    var matchingChest = Map.Structures.ChestSpawns.FirstOrDefault(c => c.X == pos.X && c.Y == pos.Y && c.Z == pos.Z);
                    if (matchingChest is { RequiresGuards: true, GuardCount: > 0 })
                    {
                        SpawnPhysicalChestGuardsLocked(matchingChest);
                    }
                }
            }
        }

        if (_triggeredWorldTraps.Count > 0)
        {
            foreach (var (pos, respawnTick) in _triggeredWorldTraps.ToList())
            {
                if (CurrentTick >= respawnTick)
                {
                    _triggeredWorldTraps.Remove(pos);
                    Map.ClearDynamicTile(pos.X, pos.Y, pos.Z);
                }
            }
        }

        // 3. Respawn de Chefes de Masmorra e Chefes de Raide físicos no mapa!
        if (_deadBossRespawnTicks.Count > 0)
        {
            foreach (var (bossKey, respawnTick) in _deadBossRespawnTicks.ToList())
            {
                if (CurrentTick >= respawnTick)
                {
                    _deadBossRespawnTicks.Remove(bossKey);
                    var spawn = Map.Structures.BossSpawns.FirstOrDefault(b => b.BossKey.Equals(bossKey, StringComparison.OrdinalIgnoreCase));
                    if (spawn is not null)
                    {
                        SpawnPhysicalWorldBossLocked(spawn);
                        if (spawn.IsRaidBoss)
                        {
                            BroadcastLogLocked(outbox, "event", $"[RAIDE DISPONIVEL] {spawn.Name} despertou novamente em {spawn.StructureName} ({spawn.X},{spawn.Y})!");
                        }
                    }
                }
            }
        }
    }

    private void StampEnemyVillageTilesLocked(EnemyVillageRuntimeState village)
    {
        var cx = village.Template.CenterX;
        var cy = village.Template.CenterY;
        var stage = village.Stage;

        // Limpa área máxima (11×11) ao retroceder estágio, mantendo terreno base limpo
        for (var dy = -10; dy <= 10; dy++)
        {
            for (var dx = -10; dx <= 10; dx++)
            {
                Map.ClearDynamicTile(cx + dx, cy + dy, 0);
                Map.ClearDynamicTile(cx + dx, cy + dy, 1);
            }
        }

        // Estágio 1+: Acampamento central com fogueira, 2 cabanas e estandartes inimigos
        for (var dy = -3; dy <= 3; dy++)
            for (var dx = -3; dx <= 3; dx++)
                Map.SetDynamicTile(cx + dx, cy + dy, 0, TileType.Road);

        Map.SetDynamicTile(cx, cy, 0, TileType.Campfire);
        Map.SetDynamicTile(cx - 2, cy - 2, 0, TileType.EnemyBanner);
        Map.SetDynamicTile(cx + 2, cy - 2, 0, TileType.EnemyBanner);

        // Cabana Oeste
        StampSmallHut(cx - 5, cy - 1, 0);
        // Cabana Leste
        StampSmallHut(cx + 3, cy - 1, 0);

        if (stage >= 2)
        {
            // Estágio 2: Mais cabanas (Norte e Sul) + início das paliçadas!
            StampSmallHut(cx - 1, cy - 6, 0);
            StampSmallHut(cx - 1, cy + 4, 0);
            for (var dx = -6; dx <= 6; dx++)
            {
                if (Math.Abs(dx) >= 2)
                {
                    Map.SetDynamicTile(cx + dx, cy - 7, 0, TileType.Palisade);
                    Map.SetDynamicTile(cx + dx, cy + 7, 0, TileType.Palisade);
                }
            }
        }

        if (stage >= 3)
        {
            // Estágio 3: Paliçada completa com portões + Torre de Vigia (Z=+1!)
            for (var dy = -7; dy <= 7; dy++)
            {
                if (Math.Abs(dy) >= 2)
                {
                    Map.SetDynamicTile(cx - 7, cy + dy, 0, TileType.Palisade);
                    Map.SetDynamicTile(cx + 7, cy + dy, 0, TileType.Palisade);
                }
            }

            // Torre de vigia no canto NW da aldeia (sobe para Z = +1!)
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                    Map.SetDynamicTile(cx - 5 + dx, cy - 5 + dy, 1, TileType.HouseFloor);
            Map.SetDynamicStairLink(cx - 5, cy - 5, 0, 1, landingDx: 1, landingDy: 0);
            Map.SetDynamicTile(cx - 6, cy - 6, 1, TileType.EnemyBanner);
        }

        if (stage >= 4)
        {
            // Estágio 4: Postos avançados externos + Cofre de Saque da Aldeia!
            Map.SetDynamicTile(cx - 9, cy, 0, TileType.EnemyBanner);
            Map.SetDynamicTile(cx + 9, cy, 0, TileType.EnemyBanner);
            Map.SetDynamicTile(cx, cy - 9, 0, TileType.EnemyBanner);
            Map.SetDynamicTile(cx, cy + 9, 0, TileType.EnemyBanner);
            Map.SetDynamicTile(cx, cy - 3, 0, TileType.TreasureChest);
        }

        if (stage >= 5)
        {
            // Estágio 5: Fortaleza de Guerra completa com paliçadas externas e fogueiras de cerco!
            for (var d = -9; d <= 9; d++)
            {
                if (Math.Abs(d) >= 3)
                {
                    Map.SetDynamicTile(cx + d, cy - 9, 0, TileType.Palisade);
                    Map.SetDynamicTile(cx + d, cy + 9, 0, TileType.Palisade);
                    Map.SetDynamicTile(cx - 9, cy + d, 0, TileType.Palisade);
                    Map.SetDynamicTile(cx + 9, cy + d, 0, TileType.Palisade);
                }
            }
            Map.SetDynamicTile(cx - 8, cy - 2, 0, TileType.Campfire);
            Map.SetDynamicTile(cx + 8, cy + 2, 0, TileType.Campfire);
        }
    }

    private void StampSmallHut(int x, int y, int z)
    {
        for (var dy = 0; dy < 3; dy++)
        {
            for (var dx = 0; dx < 3; dx++)
            {
                var border = dx == 0 || dx == 2 || dy == 0 || dy == 2;
                Map.SetDynamicTile(x + dx, y + dy, z, border ? TileType.WoodWall : TileType.HouseFloor);
            }
        }
        Map.SetDynamicTile(x + 1, y + 2, z, TileType.Door);
    }

    private void EnsureEnemyVillageGarrisonLocked(EnemyVillageRuntimeState village)
    {
        var tpl = village.Template;
        var desiredDefenders = 2 + village.Stage; // Stage 1 = 3, Stage 5 = 7!
        var currentDefenders = _monsters.Values.Count(m =>
            m.InstanceId is null && m.Hp > 0 && m.EnemyVillageId == tpl.Id && !m.IsVillageChieftain);

        for (var i = currentDefenders; i < desiredDefenders; i++)
        {
            var angle = (i * 1.35) + (village.Stage * 0.5);
            var radius = 2 + (i % (2 + village.Stage));
            var mx = tpl.CenterX + (int)Math.Round(Math.Cos(angle) * radius);
            var my = tpl.CenterY + (int)Math.Round(Math.Sin(angle) * radius);
            if (!Map.IsWalkable(mx, my, 0))
            {
                mx = tpl.CenterX + (i % 2 == 0 ? 1 : -1);
                my = tpl.CenterY + 1;
            }

            var lvl = Math.Clamp(tpl.BaseLevel + village.Stage - 1, 2, 96);
            SpawnVillageMonsterLocked(tpl, mx, my, 0, lvl, isChieftain: false);
        }

        // A partir do Estágio 3, o Chefe da Aldeia comanda a expansão!
        if (village.Stage >= 3)
        {
            var hasChieftain = _monsters.Values.Any(m =>
                m.InstanceId is null && m.Hp > 0 && m.EnemyVillageId == tpl.Id && m.IsVillageChieftain);
            if (!hasChieftain)
            {
                var chiefLvl = Math.Clamp(tpl.BaseLevel + village.Stage + 3, 5, 99);
                SpawnVillageMonsterLocked(tpl, tpl.CenterX + 1, tpl.CenterY - 1, 0, chiefLvl, isChieftain: true);
            }
        }
    }

    private void SpawnVillageMonsterLocked(EnemyVillageTemplate tpl, int x, int y, int z, int level, bool isChieftain)
    {
        var baseStat = Math.Clamp(5 + (int)Math.Round(level * 0.72), 5, 84);
        var stats = new PrimaryStats(
            isChieftain ? (int)(baseStat * 1.2) : baseStat,
            isChieftain ? (int)(baseStat * 1.2) : (int)(baseStat * 0.95),
            (int)(baseStat * 0.8),
            (int)(baseStat * 0.85),
            Math.Clamp(6 + (level / 3), 6, 46),
            Math.Clamp(5 + (level / 4), 5, 32));

        var derived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: 3 + (int)(level * 0.9), armorDef: 2 + (int)(level * 0.55));
        if (isChieftain)
            derived = derived with { MaxHp = (int)Math.Round(derived.MaxHp * 1.65) };

        var sk = new SkillDefinition
        {
            Id = $"vil_sk_{tpl.Id}_{(isChieftain ? "chief" : "raider")}",
            Name = isChieftain ? "Grito de Expansao" : "Investida Saqueadora",
            Description = isChieftain ? "Ataque brutal do Chefe da Aldeia que quebra armadura." : "Golpe coordenado de invasor de aldeia.",
            Kind = SkillKind.Active,
            Target = isChieftain ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy,
            Element = ElementType.Physical,
            MpCost = 10,
            Effects =
            [
                new EffectOperation
                {
                    Op = isChieftain ? EffectOp.ArmorBreak : EffectOp.Damage,
                    ScalingStat = StatKind.Str,
                    Multiplier = isChieftain ? 1.32 : 1.18,
                    Percent = isChieftain ? 0.25 : 0.0,
                    DurationTurns = isChieftain ? 2 : 0,
                    DamageType = DamageType.Physical,
                    Element = ElementType.Physical
                }
            ]
        };

        var m = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = isChieftain ? tpl.ChieftainName : tpl.RaiderName,
            Glyph = isChieftain ? tpl.ChieftainGlyph : tpl.RaiderGlyph,
            ColorHex = isChieftain ? "#FF3344" : tpl.RaiderColor,
            Level = level,
            Stats = stats,
            Derived = derived,
            Skills = [sk],
            Hp = derived.MaxHp,
            Mp = derived.MaxMp,
            X = x,
            Y = y,
            Z = z,
            HomeX = tpl.CenterX,
            HomeY = tpl.CenterY,
            IsAggressive = true,
            AggroRadius = isChieftain ? 5 : 4,
            EnemyVillageId = tpl.Id,
            IsVillageChieftain = isChieftain,
            GuaranteedRarePlusDrop = isChieftain,
            TileFootprint = isChieftain ? 2 : 1,
            TileFootprintW = isChieftain ? 2 : 1,
            TileFootprintH = isChieftain ? 2 : 1
        };
        EnsureMonsterSpriteLocked(m, Map.GetBiome(x, y, z));
        _monsters[m.Id] = m;
    }

    private void NotifyEnemyVillageMonstersDefeatedLocked(
        List<WorldMonster> defeatedMonsters,
        List<ConnectedPlayer> victoriousPlayers,
        List<OutboundMessage> outbox)
    {
        var changed = false;
        foreach (var grp in defeatedMonsters.Where(m => !string.IsNullOrWhiteSpace(m.EnemyVillageId)).GroupBy(m => m.EnemyVillageId!))
        {
            if (!_enemyVillages.TryGetValue(grp.Key, out var village))
                continue;

            var chieftainKilled = grp.Any(m => m.IsVillageChieftain);
            village.DefendersSlainThisStage += grp.Count();

            if ((chieftainKilled || village.DefendersSlainThisStage >= 4) && village.Stage > 1)
            {
                village.Stage = Math.Max(1, village.Stage - 1);
                village.DefendersSlainThisStage = 0;
                village.NextExpansionTick = CurrentTick + _enemyVillageExpansionIntervalTicks;
                StampEnemyVillageTilesLocked(village);
                changed = true;

                var bonusGold = 45 + (village.Template.BaseLevel * 5);
                var bonusXp = 40 + (village.Template.BaseLevel * 8);
                foreach (var p in victoriousPlayers)
                {
                    p.Record.Gold += bonusGold;
                    GrantXpLocked(p, bonusXp);
                    _database.SavePlayer(p.Record);
                    outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("event", $"[ALDEIA CONTIDA!] Voce empurrou {village.Template.Name} de volta para o Estagio {village.Stage}! (+{bonusGold}g, +{bonusXp} XP)")));
                    outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
                }
            }
        }

        if (changed)
            PersistEnemyVillagesStateLocked();
    }

    private void PersistEnemyVillagesStateLocked()
    {
        var payload = _enemyVillages.Values
            .Select(v => new PersistedVillageStage { Id = v.Template.Id, Stage = v.Stage })
            .ToList();
        _database.SaveWorldState("enemy_villages", JsonSerializer.Serialize(payload, ProtocolSerializer.Options));
    }

    // ===================== CHEFES, BAÚS & ARMADILHAS FÍSICOS NO MAPA =====================

    private void SpawnPhysicalWorldBossLocked(WorldBossSpawn spawn)
    {
        if (spawn.IsRaidBoss && !string.IsNullOrWhiteSpace(spawn.RaidId))
        {
            var raid = EndgameCatalog.GetRaidRequired(spawn.RaidId);
            var lvl = raid.RecommendedLevel;
            var baseStat = Math.Clamp(8 + (int)Math.Round(lvl * 0.85), 14, 100);
            var stats = new PrimaryStats((int)(baseStat * 1.10), (int)(baseStat * 0.95), (int)(baseStat * 1.10), (int)(baseStat * 0.90), Math.Clamp(8 + (lvl / 3), 10, 48), 14);
            var baseDerived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 6 + (int)(lvl * 1.05), armorDef: 4 + (int)(lvl * 0.60));
            var scaledDerived = baseDerived with { MaxHp = Math.Max(550, (int)Math.Round(baseDerived.MaxHp * 2.8)) };
            var boss = new WorldMonster
            {
                Id = $"wboss_{++_monsterSeq}",
                Name = raid.BossName,
                Glyph = raid.BossGlyph,
                ColorHex = "#FF0055",
                Level = lvl,
                Stats = stats,
                Derived = scaledDerived,
                Skills = raid.Phases.Take(1).Select(p => p.PhaseSignatureSkill).ToList(),
                Hp = scaledDerived.MaxHp,
                Mp = scaledDerived.MaxMp,
                X = spawn.X,
                Y = spawn.Y,
                Z = spawn.Z,
                HomeX = spawn.X,
                HomeY = spawn.Y,
                IsAggressive = false, // Jogadores se posicionam na Arena da Raide antes de puxar!
                AggroRadius = 0,
                IsDungeonBoss = true,
                IsRaidBoss = true,
                RaidId = raid.Id,
                WorldBossKey = spawn.BossKey,
                BossPhaseScripts = [.. raid.Phases],
                GuaranteedRarePlusDrop = true,
                TileFootprint = 3, // Chefes de Raide Colossais ocupam até 3×3 tiles na Arena!
                TileFootprintW = 3,
                TileFootprintH = 3
            };
            EnsureMonsterSpriteLocked(boss, spawn.ThemeBiome);
            _monsters[boss.Id] = boss;
        }
        else
        {
            var tier = EndgameCatalog.DungeonTiers.FirstOrDefault(t => t.Id == spawn.DungeonTierId)
                       ?? EndgameCatalog.GetDungeonTierForLevel(spawn.Level);
            var lvl = Math.Clamp(spawn.Level, 5, 100);
            var baseStat = Math.Clamp(5 + (int)Math.Round(lvl * 0.72), 5, 84);
            var stats = new PrimaryStats((int)(baseStat * 1.15), (int)(baseStat * 1.12), (int)(baseStat * 1.15), (int)(baseStat * 1.05), Math.Clamp(6 + (lvl / 3), 6, 48), Math.Clamp(4 + (lvl / 4), 4, 35));
            var baseDerived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 3 + (int)(lvl * 0.92), armorDef: 2 + (int)(lvl * 0.58));
            var scaledDerived = baseDerived with { MaxHp = Math.Max(80, (int)Math.Round(baseDerived.MaxHp * 1.85)) };
            var elem = spawn.ThemeBiome switch
            {
                BiomeType.Swamp => ElementType.Poison,
                BiomeType.Desert or BiomeType.Volcano or BiomeType.Ashlands => ElementType.Fire,
                BiomeType.Tundra or BiomeType.FrozenPeaks => ElementType.Ice,
                BiomeType.Forest => ElementType.Physical,
                _ => ElementType.Arcane
            };
            var sigSkill = new SkillDefinition
            {
                Id = $"wb_sk_{spawn.BossKey}",
                Name = $"Furia de {spawn.Name}",
                Description = "Tecnica devastadora do Chefe da Masmorra.",
                Kind = SkillKind.Active,
                Target = SkillTarget.AllEnemies,
                Element = elem,
                MpCost = 10 + (lvl / 4),
                Effects =
                [
                    new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.25, DamageType = elem == ElementType.Physical ? DamageType.Physical : DamageType.Magical, Element = elem },
                    new EffectOperation { Op = EffectOp.AtbShift, Delta = -130 }
                ]
            };

            var boss = new WorldMonster
            {
                Id = $"wboss_{++_monsterSeq}",
                Name = spawn.Name,
                Glyph = spawn.Glyph,
                ColorHex = spawn.ColorHex,
                Level = lvl,
                Stats = stats,
                Derived = scaledDerived,
                Skills = [sigSkill],
                Hp = scaledDerived.MaxHp,
                Mp = scaledDerived.MaxMp,
                X = spawn.X,
                Y = spawn.Y,
                Z = spawn.Z,
                HomeX = spawn.X,
                HomeY = spawn.Y,
                IsAggressive = true,
                AggroRadius = 5,
                IsDungeonBoss = true,
                IsRaidBoss = true,
                WorldBossKey = spawn.BossKey,
                BossPhaseScripts =
                [
                    new(1, 1.00, "Guardiao da Camara", $"{spawn.Name} protege {tier.Name}!", "Onda Sismica", elem, 1.9, true, sigSkill),
                    new(2, 0.50, "Desespero do Chefe", $"FASE 2! {spawn.Name} libera poder total!", "Explosao da Masmorra", elem, 2.2, true, sigSkill)
                ],
                GuaranteedRarePlusDrop = true,
                TileFootprint = 2, // Chefes de Masmorra ocupam 2×2 tiles!
                TileFootprintW = 2,
                TileFootprintH = 2
            };
            EnsureMonsterSpriteLocked(boss, spawn.ThemeBiome);
            _monsters[boss.Id] = boss;
        }
    }

    private void SpawnPhysicalChestGuardsLocked(WorldChestSpawn chest)
    {
        (int Dx, int Dy)[] offsets = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        var chestPos = new GridPos(chest.X, chest.Y);
        for (var i = 0; i < chest.GuardCount; i++)
        {
            var (dx, dy) = offsets[i % offsets.Length];
            var gx = chest.X + dx;
            var gy = chest.Y + dy;
            if (!Map.IsWalkable(gx, gy, chest.Z))
            {
                gx = chest.X;
                gy = chest.Y;
            }

            var lvl = Math.Clamp(chest.RewardLevel - 2, 2, 99);
            var (name, glyph, color, _, stats, skills, _, _) = RollMonsterForBiome(chest.ThemeBiome, gx, gy);
            var derived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 3 + (int)(lvl * 0.95), armorDef: 2 + (int)(lvl * 0.58));
            derived = derived with { MaxHp = (int)Math.Round(derived.MaxHp * 1.18) };

            var guard = new WorldMonster
            {
                Id = $"mon_{++_monsterSeq}",
                Name = $"Guardiao {name}",
                Glyph = glyph,
                ColorHex = color,
                Level = lvl,
                Stats = stats,
                Derived = derived,
                Skills = skills,
                Hp = derived.MaxHp,
                Mp = derived.MaxMp,
                X = gx,
                Y = gy,
                Z = chest.Z,
                HomeX = gx,
                HomeY = gy,
                IsAggressive = true,
                AggroRadius = 4,
                GuardedChestPos = chestPos,
                GuaranteedRarePlusDrop = true
            };
            EnsureMonsterSpriteLocked(guard, chest.ThemeBiome);
            _monsters[guard.Id] = guard;
        }
    }

    private void SpawnThemedStructureMonsterLocked(int x, int y, int z, BiomeType biome, int fixedLevel)
    {
        var (name, glyph, color, _, stats, skills, isAgg, aggRad) = RollMonsterForBiome(biome, x, y);
        var lvl = Math.Clamp(fixedLevel, 1, 100);
        var derived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 3 + (int)(lvl * 0.90), armorDef: 1 + (int)(lvl * 0.55));
        var sFpRng = new Random(HashCode.Combine(x, y, z, _monsterSeq, name));
        var (sFpW, sFpH) = DetermineMonsterFootprint(name, glyph, lvl, false, false, false, sFpRng);
        var m = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = name,
            Glyph = glyph,
            ColorHex = color,
            Level = lvl,
            Stats = stats,
            Derived = derived,
            Skills = skills,
            Hp = derived.MaxHp,
            Mp = derived.MaxMp,
            X = x,
            Y = y,
            Z = z,
            HomeX = x,
            HomeY = y,
            IsAggressive = isAgg,
            AggroRadius = aggRad,
            TileFootprint = Math.Max(sFpW, sFpH),
            TileFootprintW = sFpW,
            TileFootprintH = sFpH
        };
        EnsureMonsterSpriteLocked(m, biome);
        _monsters[m.Id] = m;
    }

    private void HandleOpenWorldTileEffectsAfterMoveLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        var x = player.Record.X;
        var y = player.Record.Y;
        var z = player.Record.Z;
        var tile = Map.GetTile(x, y, z);

        // 1. Níveis de Elevação (Tipo Tibia!): pisar em Escada (< ou >) muda o andar Z automaticamente!
        if (tile is TileType.StairsUp or TileType.StairsDown)
        {
            if (Map.TryResolveStairDestination(x, y, z, out var dest))
            {
                var verb = dest.Z > z ? "Subiu" : "Desceu";
                player.Record.X = dest.X;
                player.Record.Y = dest.Y;
                player.Record.Z = dest.Z;
                player.LastBiome = Map.GetBiome(dest.X, dest.Y, dest.Z);
                player.LastZoneType = Map.GetZoneType(dest.X, dest.Y, dest.Z);
                _database.SavePlayer(player.Record);
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Elevacao] {verb} para {TileGlyphs.FormatFloorLabel(dest.Z)} — {Map.GetRegionNameAt(dest.X, dest.Y, dest.Z)}.")));
                DiscoverNearbyWaystonesLocked(player, outbox);
                return;
            }
        }

        // 2. Armadilha Física no Mapa (!)
        if (tile == TileType.TrapTile)
        {
            var pos3 = new GridPos3D(x, y, z);
            if (!_triggeredWorldTraps.ContainsKey(pos3))
            {
                _triggeredWorldTraps[pos3] = CurrentTick + 1200; // rearma em 60s
                Map.SetDynamicTile(x, y, z, TileType.DungeonFloor);

                var pWorldMods = GetPlayerWorldModifiersLocked(player);
                if (pWorldMods.TrapImmunity)
                {
                    if (pWorldMods.ExtraTrapYieldGold > 0)
                    {
                        player.Record.Gold += pWorldMods.ExtraTrapYieldGold;
                        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Oficina Portátil] Você desarmou a armadilha e colheu +{pWorldMods.ExtraTrapYieldGold}g em peças!")));
                    }
                    else
                    {
                        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "[Armadilha] Sua mecânica de classe neutralizou a armadilha sem sofrer dano!")));
                    }
                }
                else
                {
                    var dodgeChance = Math.Clamp(0.25 + (player.TotalStats.Dex * 0.01) + (player.TotalStats.Lck * 0.005), 0.25, 0.85);
                    if (_rng.NextDouble() <= dodgeChance)
                    {
                        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", "[Armadilha] Voce percebeu o mecanismo e desviou agilmente!")));
                    }
                    else
                    {
                        var dmg = Math.Max(8, (int)Math.Round(player.Derived.MaxHp * 0.12));
                        player.Record.Hp = Math.Max(1, player.Record.Hp - dmg);
                        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", $"[Armadilha] Dardos ocultos atingiram voce causando {dmg} de dano!")));
                    }
                }
            }
        }

        // 3. Descoberta automática de Waystones (estilo Minecraft Waystones!) ao se aproximar!
        DiscoverNearbyWaystonesLocked(player, outbox);
    }

    private bool TryHandleOpenWorldObjectInteractLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        var px = player.Record.X;
        var py = player.Record.Y;
        var pz = player.Record.Z;

        // 1. Interagir com Pedra de Teleporte (Waystone 'W') próxima -> descobre e abre o Menu de Teleporte!
        var nearbyWs = Map.Structures.FindNearestWaystone(px, py, pz, maxManhattanDist: 2);
        if (nearbyWs is not null)
        {
            DiscoverWaystoneLocked(player, nearbyWs, outbox);
            outbox.Add(new OutboundMessage(
                player.Record.Id,
                new WaystonesStateMessage(BuildDiscoveredWaystoneDtosLocked(player), NearWaystone: true, OpenOverlay: true)));
            return true;
        }

        // 2. Interagir com Escada (< ou >) adjacente
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > 1) continue;
                var tx = px + dx;
                var ty = py + dy;
                var t = Map.GetTile(tx, ty, pz);
                if (t is TileType.StairsUp or TileType.StairsDown && Map.TryResolveStairDestination(tx, ty, pz, out var dest))
                {
                    var verb = dest.Z > pz ? "Subiu" : "Desceu";
                    player.Record.X = dest.X;
                    player.Record.Y = dest.Y;
                    player.Record.Z = dest.Z;
                    player.LastBiome = Map.GetBiome(dest.X, dest.Y, dest.Z);
                    player.LastZoneType = Map.GetZoneType(dest.X, dest.Y, dest.Z);
                    _database.SavePlayer(player.Record);
                    outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Elevacao] {verb} para {TileGlyphs.FormatFloorLabel(dest.Z)} — {Map.GetRegionNameAt(dest.X, dest.Y, dest.Z)}.")));
                    return true;
                }
            }
        }

        // 3. Abrir Baú de Tesouro ($) físico no mapa (alcance ampliado por Telecinese / Avatar / Olho de Águia + Arrombamento do Ladino!)
        var interactMods = GetPlayerWorldModifiersLocked(player);
        var chestReach = 1 + interactMods.InteractRangeBonus;
        for (var dy = -chestReach; dy <= chestReach; dy++)
        {
            for (var dx = -chestReach; dx <= chestReach; dx++)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > chestReach) continue;
                var cx = px + dx;
                var cy = py + dy;
                if (Map.GetTile(cx, cy, pz) == TileType.TreasureChest)
                {
                    var cPos2 = new GridPos(cx, cy);
                    var cPos3 = new GridPos3D(cx, cy, pz);
                    var livingGuards = _monsters.Values
                        .Where(m => m.InstanceId is null && m.Z == pz && m.Hp > 0 && m.GuardedChestPos == cPos2)
                        .ToList();

                    if (livingGuards.Count > 0 && !interactMods.BypassChestGuards)
                    {
                        outbox.Add(new OutboundMessage(
                            player.Record.Id,
                            new ErrorMessage($"Este bau esta protegido por {livingGuards.Count} Guardiao(oes)! Derrote-os primeiro!")));
                        var freeGuard = livingGuards.FirstOrDefault(g => g.InBattleId is null);
                        if (freeGuard is not null)
                            StartMonsterBattleLocked(player, freeGuard, outbox);
                        return true;
                    }

                    if (_openedWorldChests.ContainsKey(cPos3))
                        return true;

                    _openedWorldChests[cPos3] = CurrentTick + OpenWorldChestRespawnTicks;
                    Map.SetDynamicTile(cx, cy, pz, pz < 0 ? TileType.DungeonFloor : TileType.RuinsFloor);

                    var spawnInfo = Map.Structures.ChestSpawns.FirstOrDefault(c => c.X == cx && c.Y == cy && c.Z == pz);
                    var rewardLv = spawnInfo?.RewardLevel ?? Math.Clamp(Map.GetRecommendedLevelRange(cx, cy, Map.GetBiome(cx, cy, pz), pz).MaxLevel, 5, 100);
                    var gold = (int)Math.Round((80 + (rewardLv * 20)) * (1.0 + interactMods.ExtraGoldPercent));
                    player.Record.Gold += gold;

                    var itemsWon = new List<ItemInstance>();
                    var rolls = rewardLv >= 30 ? 2 : 1;
                    for (var r = 0; r < rolls; r++)
                    {
                        var loot = AcquireDropItemLocked(rewardLv, forceMinRare: true);
                        if (player.Record.Inventory.Count < 40)
                        {
                            EnsureItemSpriteAndAuditLocked(loot, player.Record.Id);
                            player.Record.Inventory.Add(loot);
                            itemsWon.Add(loot);
                        }
                    }

                    if (player.Record.Inventory.Count < 40)
                    {
                        var heal = 70 + (rewardLv * 6);
                        var mp = 35 + (rewardLv * 3);
                        var elixir = new ItemInstance
                        {
                            Id = $"itm_{Guid.NewGuid():N}"[..14],
                            Name = $"Elixir do Explorador Nv.{rewardLv}",
                            Description = $"Restaura +{heal} Vida e +{mp} Mana.",
                            Slot = EquipmentSlot.Amulet,
                            Rarity = ItemRarity.Incomum,
                            RequiredLevel = 1,
                            IsIdentified = true,
                            IsConsumable = true,
                            RestoreHp = heal,
                            RestoreMp = mp,
                            BasePrice = 40 + (rewardLv * 3)
                        };
                        EnsureItemSpriteAndAuditLocked(elixir, player.Record.Id);
                        player.Record.Inventory.Add(elixir);
                    }

                    _database.SavePlayer(player.Record);
                    var labels = string.Join(", ", itemsWon.Select(i => $"[{i.Rarity}] {i.Name}"));
                    outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("combat", $"[Bau do Tesouro] Voce saqueou o cofre: +{gold}g, Elixir e {labels}!")));
                    outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                    return true;
                }
            }
        }

        // 4. Inspecionar Monumento / Fogueira / Fonte / Altar de estrutura ou homenagem!
        var nearbyPlaque = Map.Structures.FindNearbyPlaqueOrRest(px, py, pz, maxDist: 2);
        if (nearbyPlaque is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"[{nearbyPlaque.Name}] {nearbyPlaque.LorePlaque}")));
            if (nearbyPlaque.GrantsHealingRest)
            {
                player.Record.Hp = player.Derived.MaxHp;
                player.Record.Mp = player.Derived.MaxMp;
                _database.SavePlayer(player.Record);
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Voce descansou em {nearbyPlaque.Name}. Vida e Mana totalmente restauradas!")));
            }
            return true;
        }

        return false;
    }

    private void HandleOpenWorldBossVictoryLocked(
        List<WorldMonster> defeatedMonsters,
        List<ConnectedPlayer> victoriousPlayers,
        List<OutboundMessage> outbox)
    {
        foreach (var dead in defeatedMonsters)
        {
            if (string.IsNullOrWhiteSpace(dead.WorldBossKey))
                continue;

            _deadBossRespawnTicks[dead.WorldBossKey] = CurrentTick + OpenWorldBossRespawnTicks;

            if (dead.IsRaidBoss && !string.IsNullOrWhiteSpace(dead.RaidId))
            {
                var raid = EndgameCatalog.GetRaidRequired(dead.RaidId);
                var clearSeconds = Math.Max(10, 45);
                foreach (var p in victoriousPlayers)
                {
                    var mythic = ProceduralItemGenerator.CreateMythicRaidDrop(raid.RecommendedLevel, raid.MythicTheme, _rng);
                    var bonusGold = 400 + (raid.RecommendedLevel * 15);
                    var bonusXp = 300 + (raid.RecommendedLevel * 25);
                    p.Record.Gold += bonusGold;
                    if (p.Record.Inventory.Count < 40)
                        p.Record.Inventory.Add(mythic);
                    GrantXpLocked(p, bonusXp);
                    _database.RecordRaidClearAtomic(p.Record, raid.Id, clearSeconds);

                    outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("event", $"[RAIDE CONCLUIDA!] {raid.BossName} tombou! Loot Mitico: [{mythic.Rarity}] {mythic.Name} (+{bonusGold}g, +{bonusXp} XP)!")));
                    outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
                }

                var heroes = string.Join(", ", victoriousPlayers.Select(v => v.Record.Name));
                BroadcastLogLocked(outbox, "event", $"[GLORIA DE SLOPIA] {heroes} derrotaram {raid.BossName} em {raid.Name} no mundo aberto!");
            }
            else if (dead.IsDungeonBoss)
            {
                var bonusGold = 90 + (dead.Level * 10);
                foreach (var p in victoriousPlayers)
                {
                    p.Record.Gold += bonusGold;
                    var bossLoot = AcquireDropItemLocked(dead.Level, forceMinRare: true);
                    if (p.Record.Inventory.Count < 40)
                        p.Record.Inventory.Add(bossLoot);
                    _database.SavePlayer(p.Record);

                    outbox.Add(new OutboundMessage(p.Record.Id, new LogMessage("combat", $"[CHEFE DE MASMORRA DERROTADO!] {dead.Name} tombou! +{bonusGold}g e [{bossLoot.Rarity}] {bossLoot.Name}!")));
                    outbox.Add(new OutboundMessage(p.Record.Id, BuildCharacterSheetLocked(p)));
                }
            }
        }
    }

    // ===================== SISTEMA DE WAYSTONES (ESTILO MINECRAFT) =====================

    private void DiscoverNearbyWaystonesLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        if (player.InstanceId is not null)
            return;

        foreach (var ws in Map.Structures.Waystones)
        {
            if (ws.Z != player.Record.Z) continue;
            var dist = Math.Abs(ws.X - player.Record.X) + Math.Abs(ws.Y - player.Record.Y);
            if (dist <= 8)
            {
                DiscoverWaystoneLocked(player, ws, outbox);
            }
        }
    }

    private void DiscoverWaystoneLocked(ConnectedPlayer player, WorldWaystoneInfo ws, List<OutboundMessage> outbox)
    {
        if (player.Record.DiscoveredWaystoneIds.Contains(ws.Id, StringComparer.OrdinalIgnoreCase))
            return;

        player.Record.DiscoveredWaystoneIds.Add(ws.Id);
        _database.SavePlayer(player.Record);
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[WAYSTONE DESCOBERTA!] Voce sintonizou a Pedra de Teleporte: {ws.Name}! Use [M] ou qualquer Waystone para viajar.")));
        outbox.Add(new OutboundMessage(player.Record.Id, new WaystonesStateMessage(BuildDiscoveredWaystoneDtosLocked(player), NearWaystone: IsNearAnyWaystoneLocked(player), OpenOverlay: false)));
    }

    private bool IsNearAnyWaystoneLocked(ConnectedPlayer player) =>
        player.InstanceId is null &&
        Map.Structures.FindNearestWaystone(player.Record.X, player.Record.Y, player.Record.Z, maxManhattanDist: 4) is not null;

    private List<WaystoneDto> BuildDiscoveredWaystoneDtosLocked(ConnectedPlayer player)
    {
        var discoveredSet = new HashSet<string>(player.Record.DiscoveredWaystoneIds, StringComparer.OrdinalIgnoreCase);
        discoveredSet.Add("ws_vila_slopia");
        return Map.Structures.Waystones
            .Where(ws => discoveredSet.Contains(ws.Id))
            .Select(ws => ws.ToDto(discovered: true))
            .ToList();
    }

    private void HandleTeleportWaystoneLocked(ConnectedPlayer player, string waystoneId, List<OutboundMessage> outbox)
    {
        if (player.PendingDeath is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Voce precisa reviver primeiro antes de usar Waystones.")));
            return;
        }

        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nao e possivel teleportar por Waystone durante combate.")));
            return;
        }

        var lockRem = GetRemainingCombatLockSecondsLocked(player);
        if (lockRem > 0)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aguarde o fim do Combat Lock PvP ({lockRem}s) para usar Waystones.")));
            return;
        }

        if (player.InstanceId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Saia da instancia antes de teleportar por Waystone.")));
            return;
        }

        var targetWs = Map.Structures.GetWaystoneById(waystoneId);
        if (targetWs is null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Pedra de Teleporte (Waystone) nao encontrada.")));
            return;
        }

        var isDiscovered = targetWs.Id.Equals("ws_vila_slopia", StringComparison.OrdinalIgnoreCase) ||
                           player.Record.DiscoveredWaystoneIds.Contains(targetWs.Id, StringComparer.OrdinalIgnoreCase);
        if (!isDiscovered)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Voce ainda nao descobriu a Waystone [{targetWs.Name}] explorando o mapa!")));
            return;
        }

        var nearWaystone = IsNearAnyWaystoneLocked(player);
        var wsMods = GetPlayerWorldModifiersLocked(player);
        var cost = (nearWaystone || wsMods.RemoteWaystoneFree) ? 0 : RemoteWaystoneTeleportCost;
        // Garante que o jogador nunca fique preso sem ouro para voltar a Vila de Slopia!
        if (cost > 0 && targetWs.Id.Equals("ws_vila_slopia", StringComparison.OrdinalIgnoreCase) && player.Record.Gold < cost)
            cost = 0;

        if (player.Record.Gold < cost)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Teleporte remoto custa {cost}g (ou aproxime-se de uma Waystone para viajar gratuitamente!).")));
            return;
        }

        if (cost > 0)
            player.Record.Gold -= cost;

        var destPos = FindSafeLandingNearWaystone(targetWs);
        player.Record.X = destPos.X;
        player.Record.Y = destPos.Y;
        player.Record.Z = destPos.Z;
        player.LastZoneType = Map.GetZoneType(destPos.X, destPos.Y, destPos.Z);
        player.LastBiome = Map.GetBiome(destPos.X, destPos.Y, destPos.Z);
        _database.SavePlayer(player.Record);

        var costNote = cost == 0 ? "(Gratis via Waystone)" : $"(-{cost}g viagem rapida)";
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("event", $"[WAYSTONE] Teleportado para {targetWs.Name} {costNote}!")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldSnapshotLocked(player)));
    }

    private GridPos3D FindSafeLandingNearWaystone(WorldWaystoneInfo ws)
    {
        (int Dx, int Dy)[] offsets = [(0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1)];
        foreach (var (dx, dy) in offsets)
        {
            if (Map.IsWalkable(ws.X + dx, ws.Y + dy, ws.Z))
                return new GridPos3D(ws.X + dx, ws.Y + dy, ws.Z);
        }
        return new GridPos3D(Map.TownSpawn.X, Map.TownSpawn.Y, 0);
    }

    // ===================== TELA DE MORTE & RESSURREIÇÃO =====================

    private DeathStateDto BuildDeathStateLocked(
        ConnectedPlayer victim,
        string causeOfDeath,
        string killerName,
        bool isPvpDeath,
        int deathX,
        int deathY,
        int deathZ,
        int xpLost,
        int goldLost,
        int itemsDroppedCount,
        bool amuletSavedEquipment)
    {
        var cityOptions = BuildDiscoveredWaystoneDtosLocked(victim)
            .Where(w => w.Kind == WaystoneKind.City)
            .ToList();
        if (cityOptions.Count == 0 && Map.Structures.GetWaystoneById("ws_vila_slopia") is { } homeWs)
            cityOptions.Add(homeWs.ToDto(true));

        return new DeathStateDto(
            CauseOfDeath: causeOfDeath,
            KillerName: killerName,
            IsPvpDeath: isPvpDeath,
            DeathX: deathX,
            DeathY: deathY,
            DeathZ: deathZ,
            DeathRegionName: Map.GetRegionNameAt(deathX, deathY, deathZ),
            XpLost: xpLost,
            GoldLost: goldLost,
            ItemsDroppedCount: itemsDroppedCount,
            AmuletSavedEquipment: amuletSavedEquipment,
            RespawnDestinationName: cityOptions[0].Name,
            RespawnOptions: cityOptions);
    }

    private void HandleRespawnLocked(ConnectedPlayer player, string? waystoneId, List<OutboundMessage> outbox)
    {
        if (player.PendingDeath is null && player.Record.Hp > 0)
            return;

        GridPos3D dest = new(Map.TownSpawn.X, Map.TownSpawn.Y, 0);
        string destName = Map.Cities[0].Name;

        if (!string.IsNullOrWhiteSpace(waystoneId) &&
            Map.Structures.GetWaystoneById(waystoneId) is { Kind: WaystoneKind.City } chosenWs &&
            (chosenWs.Id.Equals("ws_vila_slopia", StringComparison.OrdinalIgnoreCase) ||
             player.Record.DiscoveredWaystoneIds.Contains(chosenWs.Id, StringComparer.OrdinalIgnoreCase)))
        {
            dest = FindSafeLandingNearWaystone(chosenWs);
            destName = chosenWs.Name;
        }

        player.PendingDeath = null;
        player.Record.X = dest.X;
        player.Record.Y = dest.Y;
        player.Record.Z = dest.Z;
        player.Record.Hp = Math.Max(1, player.Derived.MaxHp / 2);
        player.Record.Mp = Math.Max(1, player.Derived.MaxMp / 2);
        player.LastZoneType = Map.GetZoneType(dest.X, dest.Y, dest.Z);
        player.LastBiome = Map.GetBiome(dest.X, dest.Y, dest.Z);
        player.PostBattleSafeUntilTick = CurrentTick + 60;
        _database.SavePlayer(player.Record);

        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"Voce reviveu em {destName} com 50% de Vida e Mana.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldSnapshotLocked(player)));
    }
}
