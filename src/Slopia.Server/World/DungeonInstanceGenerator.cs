using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Server.World;

public sealed class WorldInstance
{
    public required string InstanceId { get; init; }
    public required InstanceKind Kind { get; init; }
    public required string Name { get; init; }
    public int RecommendedLevelMin { get; init; }
    public int RecommendedLevelMax { get; init; }
    public BiomeType ThemeBiome { get; init; }
    public string? RaidId { get; init; }
    public RaidDefinition? RaidDef { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public required TileType[,] Tiles { get; init; }
    public GridPos EntranceSpawn { get; init; }
    public GridPos ExitPortalPos { get; init; }
    public GridPos BossRoomCenter { get; init; }
    public double DifficultyScale { get; set; } = 1.0;
    public bool BossDefeated { get; set; }
    public long CreatedAtTick { get; init; }
    public long LastActiveTick { get; set; }

    public HashSet<GridPos> OpenedChests { get; } = [];
    public HashSet<GridPos> TriggeredTraps { get; } = [];

    public TileType GetTile(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return TileType.StoneWall;
        return Tiles[x, y];
    }

    public bool IsWalkable(int x, int y) => TileGlyphs.IsWalkable(GetTile(x, y));

    public string[] ToTileRows()
    {
        var rows = new string[Height];
        for (var y = 0; y < Height; y++)
        {
            var chars = new char[Width];
            for (var x = 0; x < Width; x++)
            {
                chars[x] = TileGlyphs.ToChar(Tiles[x, y]);
            }
            rows[y] = new string(chars);
        }
        return rows;
    }
}

/// <summary>
/// Gerador procedural de Masmorras Temáticas por faixa de 10 níveis (1-10 .. 91-100)
/// e Santuários de Raid Endgame (Lv 40, 60, 80, 100) com salas, corredores, tesouros, armadilhas e Bosses multi-fase.
/// </summary>
public static class DungeonInstanceGenerator
{
    public const int InstanceWidth = 48;
    public const int InstanceHeight = 28;

    public static (WorldInstance Instance, List<WorldMonster> Monsters) GenerateDungeon(
        string instanceId,
        DungeonTierDefinition tier,
        int partySize,
        long currentTick,
        Random rng,
        Func<int> nextMonsterSeq)
    {
        var tiles = CreateSolidStoneGrid(InstanceWidth, InstanceHeight);
        var scale = 1.0 + (Math.Max(0, partySize - 1) * 0.45);

        // 1. Sala de Entrada (Oeste)
        CarveRoom(tiles, 2, 10, 9, 8, TileType.DungeonFloor);
        var exitPos = new GridPos(3, 14);
        var spawnPos = new GridPos(5, 14);
        tiles[exitPos.X, exitPos.Y] = TileType.DungeonPortal;

        // 2. Sala de Combate 1 (Centro-Oeste)
        CarveRoom(tiles, 14, 9, 10, 10, TileType.DungeonFloor);
        CarveHorizontalCorridor(tiles, 10, 15, 14);

        // 3. Sala do Tesouro (Norte) + Armadilha no acesso
        CarveRoom(tiles, 16, 2, 8, 5, TileType.DungeonFloor);
        CarveVerticalCorridor(tiles, 6, 10, 19);
        tiles[19, 7] = TileType.TrapTile;
        tiles[20, 4] = TileType.TreasureChest;

        // 4. Sala de Combate 2 (Sul)
        CarveRoom(tiles, 16, 21, 9, 5, TileType.DungeonFloor);
        CarveVerticalCorridor(tiles, 18, 22, 19);

        // 5. Câmara do Boss Final (Leste)
        CarveRoom(tiles, 30, 6, 15, 16, TileType.DungeonFloor);
        CarveHorizontalCorridor(tiles, 23, 31, 14);
        tiles[27, 14] = TileType.TrapTile;

        var bossCenter = new GridPos(39, 14);
        var instance = new WorldInstance
        {
            InstanceId = instanceId,
            Kind = InstanceKind.Dungeon,
            Name = $"{tier.Name} (Lv.{tier.BracketMin}-{tier.BracketMax})",
            RecommendedLevelMin = tier.BracketMin,
            RecommendedLevelMax = tier.BracketMax,
            ThemeBiome = tier.ThemeBiome,
            Width = InstanceWidth,
            Height = InstanceHeight,
            Tiles = tiles,
            EntranceSpawn = spawnPos,
            ExitPortalPos = exitPos,
            BossRoomCenter = bossCenter,
            DifficultyScale = scale,
            CreatedAtTick = currentTick,
            LastActiveTick = currentTick
        };

        var monsters = new List<WorldMonster>();
        var trashLvl = Math.Clamp(tier.BracketMin + 2, 1, 98);
        var eliteLvl = Math.Clamp(tier.BracketMin + 5, 2, 99);
        var bossLvl = Math.Clamp(tier.BracketMax, 5, 100);

        // Monstros da Sala 1
        monsters.Add(CreateDungeonMonster(instanceId, $"mon_{nextMonsterSeq()}", $"Sentinela de {tier.ThemeBiome}", 'd', "#FF7755", trashLvl, 18, 12, scale, isBoss: false, tier));
        monsters.Add(CreateDungeonMonster(instanceId, $"mon_{nextMonsterSeq()}", $"Guardiao Menor", 'g', "#FF9944", trashLvl + 1, 20, 15, scale, isBoss: false, tier));

        // Elite da Sala 2 (Sul)
        monsters.Add(CreateDungeonMonster(instanceId, $"mon_{nextMonsterSeq()}", $"Elite da Masmorra", 'E', "#CC66FF", eliteLvl, 20, 23, scale, isBoss: false, tier));

        // Boss Final da Masmorra (com 2 fases e Telegraph!)
        monsters.Add(CreateDungeonMonster(instanceId, $"mon_{nextMonsterSeq()}", tier.BossName, tier.BossGlyph, "#FF2244", bossLvl, bossCenter.X, bossCenter.Y, scale, isBoss: true, tier));

        return (instance, monsters);
    }

    public static (WorldInstance Instance, WorldMonster RaidBoss) GenerateRaid(
        string instanceId,
        RaidDefinition raid,
        int initialPlayerCount,
        long currentTick,
        Func<int> nextMonsterSeq)
    {
        var tiles = CreateSolidStoneGrid(InstanceWidth, InstanceHeight);
        var scale = 1.0 + (Math.Max(0, initialPlayerCount - 1) * 0.35);

        // Ante-sala de preparação da Raid (Oeste)
        CarveRoom(tiles, 2, 9, 8, 10, TileType.TownFloor);
        var exitPos = new GridPos(3, 14);
        var spawnPos = new GridPos(6, 14);
        tiles[exitPos.X, exitPos.Y] = TileType.DungeonPortal;

        // Corredor cerimonial
        CarveHorizontalCorridor(tiles, 9, 15, 13);
        CarveHorizontalCorridor(tiles, 9, 15, 14);
        CarveHorizontalCorridor(tiles, 9, 15, 15);

        // Grande Arena da Raid (Centro-Leste) com pilares decorativos
        CarveRoom(tiles, 15, 3, 30, 22, TileType.DungeonFloor);
        tiles[22, 8] = TileType.StoneWall;
        tiles[22, 19] = TileType.StoneWall;
        tiles[36, 8] = TileType.StoneWall;
        tiles[36, 19] = TileType.StoneWall;

        var bossCenter = new GridPos(31, 14);
        var instance = new WorldInstance
        {
            InstanceId = instanceId,
            Kind = InstanceKind.Raid,
            Name = $"[RAID Lv.{raid.RecommendedLevel}] {raid.Name}",
            RecommendedLevelMin = raid.RecommendedLevel,
            RecommendedLevelMax = Math.Min(100, raid.RecommendedLevel + 10),
            ThemeBiome = BiomeType.PvpFrontier,
            RaidId = raid.Id,
            RaidDef = raid,
            Width = InstanceWidth,
            Height = InstanceHeight,
            Tiles = tiles,
            EntranceSpawn = spawnPos,
            ExitPortalPos = exitPos,
            BossRoomCenter = bossCenter,
            DifficultyScale = scale,
            CreatedAtTick = currentTick,
            LastActiveTick = currentTick
        };

        var boss = CreateRaidBossMonster(instanceId, $"raidboss_{nextMonsterSeq()}", raid, bossCenter.X, bossCenter.Y, scale);
        return (instance, boss);
    }

    private static WorldMonster CreateDungeonMonster(
        string instanceId,
        string id,
        string name,
        char glyph,
        string color,
        int level,
        int x,
        int y,
        double partyScale,
        bool isBoss,
        DungeonTierDefinition tier)
    {
        var baseStat = Math.Clamp(5 + (int)Math.Round(level * 0.70), 5, 80);
        var stats = new PrimaryStats(
            Str: isBoss ? (int)(baseStat * 1.15) : baseStat,
            Vit: isBoss ? (int)(baseStat * 1.10) : (int)(baseStat * 0.90),
            Mag: isBoss ? (int)(baseStat * 1.15) : (int)(baseStat * 0.85),
            Spr: isBoss ? (int)(baseStat * 1.05) : (int)(baseStat * 0.80),
            Dex: Math.Clamp(6 + (level / 3), 6, 48),
            Lck: Math.Clamp(4 + (level / 4), 4, 35));

        var baseDerived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: 3 + (int)(level * 0.90), armorDef: 2 + (int)(level * 0.55));
        var hpMult = (isBoss ? 1.85 : 0.95) * partyScale;
        var scaledDerived = baseDerived with { MaxHp = Math.Max(40, (int)Math.Round(baseDerived.MaxHp * hpMult)) };

        var elem = tier.ThemeBiome switch
        {
            BiomeType.Swamp => ElementType.Poison,
            BiomeType.Desert => ElementType.Fire,
            BiomeType.Forest => ElementType.Physical,
            _ => ElementType.Arcane
        };

        var sigSkill = new SkillDefinition
        {
            Id = $"dg_sk_{id}",
            Name = isBoss ? $"Furia de {name}" : "Golpe da Masmorra",
            Description = "Habilidade tematica de criatura de masmorra.",
            Kind = SkillKind.Active,
            Target = isBoss ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy,
            Element = elem,
            MpCost = 10 + (level / 4),
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = isBoss ? StatKind.Mag : StatKind.Str,
                    Multiplier = isBoss ? 1.25 : 1.15,
                    DamageType = elem == ElementType.Physical ? DamageType.Physical : DamageType.Magical,
                    Element = elem
                }
            ]
        };

        var phases = isBoss
            ? new List<BossPhaseScript>
            {
                new(1, 1.00, "Guardiao da Camara", $"{name} bloqueia a passagem!", "Onda Sismica", elem, 1.9, true, sigSkill),
                new(2, 0.50, "Desespero do Boss", $"FASE 2! {name} enfurece-se na camara!", "Explosao da Masmorra", elem, 2.2, true, sigSkill)
            }
            : [];

        return new WorldMonster
        {
            Id = id,
            Name = name,
            Glyph = glyph,
            ColorHex = color,
            Level = level,
            Stats = stats,
            Derived = scaledDerived,
            Skills = [sigSkill],
            Hp = scaledDerived.MaxHp,
            X = x,
            Y = y,
            InstanceId = instanceId,
            IsDungeonBoss = isBoss,
            IsRaidBoss = isBoss,
            BossPhaseScripts = phases,
            GuaranteedRarePlusDrop = isBoss
        };
    }

    private static WorldMonster CreateRaidBossMonster(
        string instanceId,
        string id,
        RaidDefinition raid,
        int x,
        int y,
        double scale)
    {
        var lvl = raid.RecommendedLevel;
        var baseStat = Math.Clamp(8 + (int)Math.Round(lvl * 0.85), 14, 100);
        var stats = new PrimaryStats(
            Str: (int)(baseStat * 1.10),
            Vit: (int)(baseStat * 0.95),
            Mag: (int)(baseStat * 1.10),
            Spr: (int)(baseStat * 0.90),
            Dex: Math.Clamp(8 + (lvl / 3), 10, 48),
            Lck: 14);

        var baseDerived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 6 + (int)(lvl * 1.05), armorDef: 4 + (int)(lvl * 0.60));
        // HP de Raid pensado para 4–8+ jogadores coordenados atravessarem 3 fases e Telegraphs
        var scaledDerived = baseDerived with { MaxHp = Math.Max(550, (int)Math.Round(baseDerived.MaxHp * 2.8 * scale)) };

        var initialSkills = raid.Phases.Take(1).Select(p => p.PhaseSignatureSkill).ToList();

        return new WorldMonster
        {
            Id = id,
            Name = raid.BossName,
            Glyph = raid.BossGlyph,
            ColorHex = "#FF0055",
            Level = lvl,
            Stats = stats,
            Derived = scaledDerived,
            Skills = initialSkills,
            Hp = scaledDerived.MaxHp,
            X = x,
            Y = y,
            InstanceId = instanceId,
            IsDungeonBoss = true,
            IsRaidBoss = true,
            RaidId = raid.Id,
            BossPhaseScripts = [.. raid.Phases],
            GuaranteedRarePlusDrop = true
        };
    }

    private static TileType[,] CreateSolidStoneGrid(int w, int h)
    {
        var grid = new TileType[w, h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                grid[x, y] = TileType.StoneWall;
        return grid;
    }

    private static void CarveRoom(TileType[,] grid, int rx, int ry, int rw, int rh, TileType floor)
    {
        for (var y = ry; y < ry + rh; y++)
            for (var x = rx; x < rx + rw; x++)
                if (x > 0 && y > 0 && x < grid.GetLength(0) - 1 && y < grid.GetLength(1) - 1)
                    grid[x, y] = floor;
    }

    private static void CarveHorizontalCorridor(TileType[,] grid, int x1, int x2, int y)
    {
        var start = Math.Min(x1, x2);
        var end = Math.Max(x1, x2);
        for (var x = start; x <= end; x++)
            if (x > 0 && y > 0 && x < grid.GetLength(0) - 1 && y < grid.GetLength(1) - 1)
                grid[x, y] = TileType.DungeonFloor;
    }

    private static void CarveVerticalCorridor(TileType[,] grid, int y1, int y2, int x)
    {
        var start = Math.Min(y1, y2);
        var end = Math.Max(y1, y2);
        for (var y = start; y <= end; y++)
            if (x > 0 && y > 0 && x < grid.GetLength(0) - 1 && y < grid.GetLength(1) - 1)
                grid[x, y] = TileType.DungeonFloor;
    }
}
