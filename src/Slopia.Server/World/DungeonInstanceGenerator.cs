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
    public List<GridPos> ChestPositions { get; init; } = [];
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
/// Gerador procedural de Masmorras Temáticas escaláveis por faixa de nível (maiores em níveis altos,
/// com múltiplos cofres de tesouro protegidos por Guardiões dedicados, elites, armadilhas e Chefes multi-fase)
/// e Santuários de Raide Endgame (Lv 40, 60, 80, 100).
/// </summary>
public static class DungeonInstanceGenerator
{
    public const int RaidArenaWidth = 54;
    public const int RaidArenaHeight = 30;

    public static (WorldInstance Instance, List<WorldMonster> Monsters) GenerateDungeon(
        string instanceId,
        DungeonTierDefinition tier,
        int partySize,
        long currentTick,
        Random rng,
        Func<int> nextMonsterSeq)
    {
        // Masmorras ficam progressivamente MAIORES e mais ricas em faixas de nível mais altas!
        var (width, height, wingPairs, guardsPerChest) = tier.BracketMin switch
        {
            <= 10 => (56, 34, 1, 1), // 2 cofres protegidos
            <= 30 => (68, 40, 2, 1), // 3 cofres protegidos
            <= 60 => (80, 46, 2, 2), // 4 cofres protegidos com duplas de guardas
            _ => (94, 54, 3, 2)      // 5 cofres protegidos — complexo massivo endgame!
        };

        var tiles = CreateSolidStoneGrid(width, height);
        var scale = 1.0 + (Math.Max(0, partySize - 1) * 0.45);
        var midY = height / 2;

        // 1. Sala de Entrada (Oeste)
        CarveRoom(tiles, 2, midY - 4, 9, 9, TileType.DungeonFloor);
        var exitPos = new GridPos(3, midY);
        var spawnPos = new GridPos(5, midY);
        tiles[exitPos.X, exitPos.Y] = TileType.DungeonPortal;

        var monsters = new List<WorldMonster>();
        var chests = new List<GridPos>();
        var trashLvl = Math.Clamp(tier.BracketMin + 2, 1, 98);
        var guardLvl = Math.Clamp(tier.BracketMin + 5, 2, 99);
        var eliteLvl = Math.Clamp(tier.BracketMin + 7, 3, 99);
        var bossLvl = Math.Clamp(tier.BracketMax, 5, 100);

        // 2. Corredor Principal Oeste -> Leste com múltiplas câmaras de combate e alas laterais de Tesouro!
        var bossRoomX = width - 17;
        var prevRoomRightX = 10;
        var hallSpan = bossRoomX - 14;
        var stepX = Math.Max(14, hallSpan / Math.Max(1, wingPairs + 1));

        for (var w = 0; w < wingPairs; w++)
        {
            var hallX = 13 + (w * stepX);
            var hallW = Math.Min(11, bossRoomX - hallX - 3);
            if (hallW < 7) break;

            // Câmara central do setor
            CarveRoom(tiles, hallX, midY - 5, hallW, 11, TileType.DungeonFloor);
            CarveHorizontalCorridor(tiles, prevRoomRightX, hallX + 1, midY);
            if (w > 0)
                tiles[Math.Max(11, hallX - 2), midY] = TileType.TrapTile;

            var hallCenterX = hallX + (hallW / 2);
            var (sentName, sentGlyph, sentColor, scoutName, scoutGlyph, scoutColor) = PickDungeonHallTheme(tier.ThemeBiome, w);
            monsters.Add(CreateDungeonMonster(
                instanceId, $"mon_{nextMonsterSeq()}", sentName, sentGlyph, sentColor,
                trashLvl + w, hallCenterX - 1, midY - 2, scale, isBoss: false, tier));
            monsters.Add(CreateDungeonMonster(
                instanceId, $"mon_{nextMonsterSeq()}", scoutName, scoutGlyph, scoutColor,
                trashLvl + w + 1, hallCenterX + 1, midY + 2, scale, isBoss: false, tier));

            // Ala Norte: Cofre de Tesouro protegido por Guardião(ões)!
            var northY = 3;
            var northH = Math.Min(7, Math.Max(5, midY - 10));
            CarveRoom(tiles, hallX, northY, hallW, northH, TileType.DungeonFloor);
            CarveVerticalCorridor(tiles, northY + northH - 1, midY - 4, hallCenterX);
            tiles[hallCenterX, Math.Max(northY + northH, midY - 7)] = TileType.TrapTile;

            var northChest = new GridPos(hallCenterX, northY + 2);
            tiles[northChest.X, northChest.Y] = TileType.TreasureChest;
            chests.Add(northChest);
            SpawnChestGuards(instanceId, northChest, guardsPerChest, guardLvl + w, scale, tier, monsters, nextMonsterSeq);

            // Ala Sul: Sala de Elite + Cofre de Tesouro protegido!
            var southY = height - northH - 3;
            CarveRoom(tiles, hallX, southY, hallW, northH, TileType.DungeonFloor);
            CarveVerticalCorridor(tiles, midY + 5, southY + 1, hallCenterX);

            var southChest = new GridPos(hallCenterX, southY + northH - 3);
            tiles[southChest.X, southChest.Y] = TileType.TreasureChest;
            chests.Add(southChest);
            SpawnChestGuards(instanceId, southChest, guardsPerChest, eliteLvl + w, scale, tier, monsters, nextMonsterSeq);

            prevRoomRightX = hallX + hallW - 1;
        }

        // Em masmorras de nível médio/alto (>= 31), adiciona um Cofre do Tesouro Real extra antes da Câmara do Boss!
        if (tier.BracketMin >= 31 && prevRoomRightX + 4 < bossRoomX)
        {
            var vaultX = Math.Clamp(prevRoomRightX + 2, 16, bossRoomX - 9);
            CarveRoom(tiles, vaultX, midY - 4, 7, 9, TileType.DungeonFloor);
            CarveHorizontalCorridor(tiles, prevRoomRightX, vaultX + 1, midY);
            var royalChest = new GridPos(vaultX + 3, midY - 2);
            tiles[royalChest.X, royalChest.Y] = TileType.TreasureChest;
            chests.Add(royalChest);
            SpawnChestGuards(instanceId, royalChest, guardsPerChest, eliteLvl + 2, scale, tier, monsters, nextMonsterSeq);
            prevRoomRightX = vaultX + 6;
        }

        // 3. Câmara do Boss Final (Leste)
        var bossRoomH = Math.Min(18, height - 10);
        var bossRoomTop = Math.Max(4, midY - (bossRoomH / 2));
        CarveRoom(tiles, bossRoomX, bossRoomTop, 15, bossRoomH, TileType.DungeonFloor);
        CarveHorizontalCorridor(tiles, prevRoomRightX, bossRoomX + 1, midY);
        tiles[Math.Max(prevRoomRightX + 1, bossRoomX - 2), midY] = TileType.TrapTile;

        var bossCenter = new GridPos(bossRoomX + 8, midY);

        // Boss Final da Masmorra (2 fases + Telegraph!)
        monsters.Add(CreateDungeonMonster(
            instanceId, $"mon_{nextMonsterSeq()}", tier.BossName, tier.BossGlyph, "#FF2244",
            bossLvl, bossCenter.X, bossCenter.Y, scale, isBoss: true, tier));

        var instance = new WorldInstance
        {
            InstanceId = instanceId,
            Kind = InstanceKind.Dungeon,
            Name = $"{tier.Name} (Nv.{tier.BracketMin}-{tier.BracketMax})",
            RecommendedLevelMin = tier.BracketMin,
            RecommendedLevelMax = tier.BracketMax,
            ThemeBiome = tier.ThemeBiome,
            Width = width,
            Height = height,
            Tiles = tiles,
            EntranceSpawn = spawnPos,
            ExitPortalPos = exitPos,
            BossRoomCenter = bossCenter,
            ChestPositions = chests,
            DifficultyScale = scale,
            CreatedAtTick = currentTick,
            LastActiveTick = currentTick
        };

        return (instance, monsters);
    }

    private static void SpawnChestGuards(
        string instanceId,
        GridPos chestPos,
        int count,
        int level,
        double scale,
        DungeonTierDefinition tier,
        List<WorldMonster> monsters,
        Func<int> nextMonsterSeq)
    {
        (int Dx, int Dy)[] offsets = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        for (var i = 0; i < count; i++)
        {
            var (dx, dy) = offsets[i % offsets.Length];
            var gx = chestPos.X + dx;
            var gy = chestPos.Y + dy;
            var (guardName, guardGlyph, guardColor) = PickChestGuardTheme(tier.ThemeBiome, i);
            var guard = CreateDungeonMonster(
                instanceId,
                $"mon_{nextMonsterSeq()}",
                guardName,
                guardGlyph,
                guardColor,
                Math.Clamp(level, 2, 100),
                gx,
                gy,
                scale * 1.12,
                isBoss: false,
                tier,
                guardedChestPos: chestPos);
            monsters.Add(guard);
        }
    }

    public static (WorldInstance Instance, WorldMonster RaidBoss) GenerateRaid(
        string instanceId,
        RaidDefinition raid,
        int initialPlayerCount,
        long currentTick,
        Func<int> nextMonsterSeq)
    {
        var tiles = CreateSolidStoneGrid(RaidArenaWidth, RaidArenaHeight);
        var scale = 1.0 + (Math.Max(0, initialPlayerCount - 1) * 0.35);
        var midY = RaidArenaHeight / 2;

        // Ante-sala de preparação da Raide (Oeste)
        CarveRoom(tiles, 2, midY - 5, 8, 10, TileType.TownFloor);
        var exitPos = new GridPos(3, midY);
        var spawnPos = new GridPos(6, midY);
        tiles[exitPos.X, exitPos.Y] = TileType.DungeonPortal;

        // Corredor cerimonial
        CarveHorizontalCorridor(tiles, 9, 16, midY - 1);
        CarveHorizontalCorridor(tiles, 9, 16, midY);
        CarveHorizontalCorridor(tiles, 9, 16, midY + 1);

        // Grande Arena da Raide (Centro-Leste) com pilares decorativos
        CarveRoom(tiles, 16, 3, 34, RaidArenaHeight - 6, TileType.DungeonFloor);
        tiles[24, 8] = TileType.StoneWall;
        tiles[24, RaidArenaHeight - 9] = TileType.StoneWall;
        tiles[40, 8] = TileType.StoneWall;
        tiles[40, RaidArenaHeight - 9] = TileType.StoneWall;

        var bossCenter = new GridPos(34, midY);
        var instance = new WorldInstance
        {
            InstanceId = instanceId,
            Kind = InstanceKind.Raid,
            Name = $"[RAIDE Nv.{raid.RecommendedLevel}] {raid.Name}",
            RecommendedLevelMin = raid.RecommendedLevel,
            RecommendedLevelMax = Math.Min(100, raid.RecommendedLevel + 10),
            ThemeBiome = BiomeType.PvpFrontier,
            RaidId = raid.Id,
            RaidDef = raid,
            Width = RaidArenaWidth,
            Height = RaidArenaHeight,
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
        DungeonTierDefinition tier,
        GridPos? guardedChestPos = null)
    {
        var baseStat = Math.Clamp(5 + (int)Math.Round(level * 0.72), 5, 82);
        var isGuard = guardedChestPos.HasValue;
        var stats = new PrimaryStats(
            Str: isBoss ? (int)(baseStat * 1.15) : (isGuard ? (int)(baseStat * 1.08) : baseStat),
            Vit: isBoss ? (int)(baseStat * 1.12) : (isGuard ? (int)(baseStat * 1.10) : (int)(baseStat * 0.90)),
            Mag: isBoss ? (int)(baseStat * 1.15) : (int)(baseStat * 0.88),
            Spr: isBoss ? (int)(baseStat * 1.05) : (int)(baseStat * 0.85),
            Dex: Math.Clamp(6 + (level / 3), 6, 48),
            Lck: Math.Clamp(4 + (level / 4), 4, 35));

        var baseDerived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: 3 + (int)(level * 0.92), armorDef: 2 + (int)(level * 0.58));
        var hpMult = (isBoss ? 1.90 : (isGuard ? 1.18 : 0.92)) * partyScale;
        var scaledDerived = baseDerived with { MaxHp = Math.Max(45, (int)Math.Round(baseDerived.MaxHp * hpMult)) };

        var elem = tier.ThemeBiome switch
        {
            BiomeType.Swamp => ElementType.Poison,
            BiomeType.Desert or BiomeType.Volcano => ElementType.Fire,
            BiomeType.Tundra => ElementType.Ice,
            BiomeType.Forest => ElementType.Physical,
            _ => ElementType.Arcane
        };

        var sigEffects = new List<EffectOperation>
        {
            new()
            {
                Op = isGuard ? EffectOp.ArmorBreak : EffectOp.Damage,
                ScalingStat = isBoss ? StatKind.Mag : StatKind.Str,
                Multiplier = isBoss ? 1.25 : (isGuard ? 1.22 : 1.12),
                Percent = isGuard ? 0.25 : 0.0,
                DurationTurns = isGuard ? 2 : 0,
                DamageType = elem == ElementType.Physical ? DamageType.Physical : DamageType.Magical,
                Element = elem
            }
        };
        if (isBoss)
        {
            sigEffects.Add(new EffectOperation
            {
                Op = tier.ThemeBiome switch
                {
                    BiomeType.ArcaneRuins => EffectOp.ManaBurn,
                    BiomeType.CorruptedAbyss => EffectOp.GravityCrush,
                    _ => EffectOp.AtbShift
                },
                Amount = 20,
                Percent = 0.14,
                Delta = -140,
                Element = elem
            });
        }

        var sigSkill = new SkillDefinition
        {
            Id = $"dg_sk_{id}",
            Name = isBoss ? $"Furia de {name}" : (isGuard ? "Sentenca do Guardiao" : "Golpe da Masmorra"),
            Description = "Habilidade tematica de criatura de masmorra.",
            Kind = SkillKind.Active,
            Target = isBoss ? SkillTarget.AllEnemies : SkillTarget.SingleEnemy,
            Element = elem,
            MpCost = 10 + (level / 4),
            Effects = sigEffects
        };

        var phases = isBoss
            ? new List<BossPhaseScript>
            {
                new(1, 1.00, "Guardiao da Camara", $"{name} bloqueia a passagem!", "Onda Sismica", elem, 1.9, true, sigSkill),
                new(2, 0.50, "Desespero do Chefe", $"FASE 2! {name} enfurece-se na camara!", "Explosao da Masmorra", elem, 2.2, true, sigSkill)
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
            Mp = scaledDerived.MaxMp,
            X = x,
            Y = y,
            HomeX = x,
            HomeY = y,
            IsAggressive = true,
            AggroRadius = isBoss ? 5 : (isGuard ? 4 : 4),
            GuardedChestPos = guardedChestPos,
            InstanceId = instanceId,
            IsDungeonBoss = isBoss,
            IsRaidBoss = isBoss,
            BossPhaseScripts = phases,
            GuaranteedRarePlusDrop = isBoss || isGuard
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
            Mp = scaledDerived.MaxMp,
            X = x,
            Y = y,
            HomeX = x,
            HomeY = y,
            IsAggressive = false, // Jogadores se posicionam antes de puxar o Chefe de Raide!
            AggroRadius = 0,
            InstanceId = instanceId,
            IsDungeonBoss = true,
            IsRaidBoss = true,
            RaidId = raid.Id,
            BossPhaseScripts = [.. raid.Phases],
            GuaranteedRarePlusDrop = true
        };
    }

    private static (string SentName, char SentGlyph, string SentColor, string ScoutName, char ScoutGlyph, string ScoutColor)
        PickDungeonHallTheme(BiomeType biome, int wingIndex) => biome switch
    {
        BiomeType.Plains or BiomeType.Forest => wingIndex % 2 == 0
            ? ("Arqueiro Goblin", 'g', "#FF7755", "Aranha das Cavernas", 'a', "#BB77FF")
            : ("Morcego da Gruta", 'b', "#AA77CC", "Lobo das Sombras", 'w', "#CCCCCC"),
        BiomeType.Swamp => wingIndex % 2 == 0
            ? ("Esqueleto do Lodo", 'k', "#C8D8D8", "Serpente Toxica", 'n', "#44DD66")
            : ("Espectro Submerso", 'S', "#AA77FF", "Sapo da Cripta", 'f', "#55EE66"),
        BiomeType.Desert => wingIndex % 2 == 0
            ? ("Mumia da Piramide", 'k', "#EEDDAA", "Escorpiao de Ouro", 'e', "#FFAA44")
            : ("Basilisco da Camara", 'n', "#DDAA33", "Serpe Solar", 'Q', "#FFCC44"),
        BiomeType.Tundra => wingIndex % 2 == 0
            ? ("Elemental da Geada", 'L', "#66EEFF", "Lobo Glacial", 'w', "#CCE8FF")
            : ("Yeti da Caverna", 'Y', "#AADDFF", "Valquiria Gelida", 'V', "#88CCFF"),
        BiomeType.Volcano => wingIndex % 2 == 0
            ? ("Demonio de Magma", 'M', "#EE3344", "Salamandra da Forja", 'F', "#FF5533")
            : ("Gargula Ignea", 'y', "#AA5544", "Dragao Jovem da Lava", 'Q', "#FF4411"),
        BiomeType.ArcaneRuins => wingIndex % 2 == 0
            ? ("Automato Runico", 'L', "#77CCFF", "Lich da Camara", 'k', "#9955FF")
            : ("Gargula Arcana", 'y', "#BB88EE", "Mago das Ruinas", 'W', "#AA66FF"),
        _ => wingIndex % 2 == 0
            ? ("Cavaleiro do Eclipse", 'D', "#FF2266", "Aranha do Vazio", 'a', "#BB22EE")
            : ("Lorde Demonio Menor", 'M', "#FF1144", "Dragao do Abismo", 'Q', "#CC1155")
    };

    private static (string Name, char Glyph, string Color) PickChestGuardTheme(BiomeType biome, int idx) => biome switch
    {
        BiomeType.Plains or BiomeType.Forest => idx == 0 ? ("Guardiao de Musgo", 'G', "#55CC55") : ("Sentinela da Gruta", 'E', "#CC66FF"),
        BiomeType.Swamp => idx == 0 ? ("Guardiao Necrotico", 'k', "#88EE88") : ("Colosso do Lodo", 'H', "#66DD77"),
        BiomeType.Desert => idx == 0 ? ("Colosso das Dunas", 'G', "#EEBB66") : ("Guardiao do Farao", 'k', "#FFCC66"),
        BiomeType.Tundra => idx == 0 ? ("Guardiao Glacial", 'Y', "#88CCFF") : ("Sentinela de Gelo", 'L', "#66EEFF"),
        BiomeType.Volcano => idx == 0 ? ("Guardiao de Obsidiana", 'O', "#FF5533") : ("Demonio do Cofre", 'M', "#EE3344"),
        BiomeType.ArcaneRuins => idx == 0 ? ("Sentinela Arcana", 'R', "#CC88FF") : ("Gargula do Tesouro", 'y', "#AA66FF"),
        _ => idx == 0 ? ("Guardiao Abissal", 'D', "#FF2266") : ("Devorador do Cofre", 'Z', "#DD33FF")
    };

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
