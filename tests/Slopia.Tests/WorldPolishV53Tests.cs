using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPolishV53Tests
{
    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-v53-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "v53.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void PerTileBiomeViewport_MatchesExactWorldBiomePerTileAndNeverBleedsAcrossBorders()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);
            var (hero, init) = sim.ConnectPlayer("ExploradorBioma", "arqueiro");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            Assert.NotNull(snap.ViewportTileRows);
            Assert.NotNull(snap.ViewportBiomeRows);
            Assert.Equal(snap.ViewportTileRows!.Length, snap.ViewportBiomeRows!.Length);

            var distinctBiomesSeen = new HashSet<BiomeType>();
            for (var ry = 0; ry < snap.ViewportBiomeRows.Length; ry++)
            {
                var row = snap.ViewportBiomeRows[ry];
                Assert.Equal(snap.ViewportTileRows[ry].Length, row.Length);
                for (var rx = 0; rx < row.Length; rx++)
                {
                    var decoded = (BiomeType)(row[rx] - 'a');
                    var actual = sim.Map.GetBiome(snap.ViewportOriginX + rx, snap.ViewportOriginY + ry, snap.CurrentZ);
                    Assert.Equal(actual, decoded);
                    distinctBiomesSeen.Add(decoded);
                }
            }

            // No viewport ao redor da Vila de Slopia já existem múltiplos biomas distintos (Town + Plains/Forest/Cherry)
            Assert.True(distinctBiomesSeen.Count >= 2, $"Esperado >= 2 biomas distintos no viewport, obtido {distinctBiomesSeen.Count}.");
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void CityRoads_ConnectDirectlyAndSeamlesslyAtAll12CityGatesWithZeroGap()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        static bool IsRoadOrBridge(TileType t) => t is TileType.Road or TileType.Bridge;

        foreach (var city in map.Cities)
        {
            var cx = city.Spawn.X;
            var cy = city.Spawn.Y;

            // Todos os 4 portões (3 tiles de largura cada) devem estar diretamente alinhados e ligados do lado de dentro e de fora!
            for (var d = -1; d <= 1; d++)
            {
                // Portão Leste
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX, cy + d, 0)), $"{city.Name}: portão leste interno ({city.MaxX},{cy + d}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX + 1, cy + d, 0)), $"{city.Name}: estrada externa leste ({city.MaxX + 1},{cy + d}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX + 2, cy + d, 0)), $"{city.Name}: continuação leste ({city.MaxX + 2},{cy + d}) desconectada!");

                // Portão Oeste
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX, cy + d, 0)), $"{city.Name}: portão oeste interno ({city.MinX},{cy + d}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX - 1, cy + d, 0)), $"{city.Name}: estrada externa oeste ({city.MinX - 1},{cy + d}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX - 2, cy + d, 0)), $"{city.Name}: continuação oeste ({city.MinX - 2},{cy + d}) desconectada!");

                // Portão Norte
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY, 0)), $"{city.Name}: portão norte interno ({cx + d},{city.MinY}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY - 1, 0)), $"{city.Name}: estrada externa norte ({cx + d},{city.MinY - 1}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY - 2, 0)), $"{city.Name}: continuação norte ({cx + d},{city.MinY - 2}) desconectada!");

                // Portão Sul
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY, 0)), $"{city.Name}: portão sul interno ({cx + d},{city.MaxY}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY + 1, 0)), $"{city.Name}: estrada externa sul ({cx + d},{city.MaxY + 1}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY + 2, 0)), $"{city.Name}: continuação sul ({cx + d},{city.MaxY + 2}) desconectada!");
            }
        }
    }

    [Fact]
    public void Npcs_ExistOutsideCitiesAndWanderNaturallyWithinRadius()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 99);
            var (hero, init) = sim.ConnectPlayer("ObservadorNpc", "bardo");
            var initialSnap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            var npcs = initialSnap.Npcs ?? [];
            Assert.NotEmpty(npcs);

            // Existem poucos NPCs fora das cidades (entre 3 e 10) em tiles caminháveis e com sprites verificadas!
            var wildernessNpcs = npcs.Where(n => sim.Map.GetBiome(n.X, n.Y, n.Z) != BiomeType.Town).ToList();
            Assert.True(wildernessNpcs.Count is >= 3 and <= 10, $"Esperado poucos NPCs fora das cidades (3..10), obtido {wildernessNpcs.Count}.");
            Assert.All(wildernessNpcs, n =>
            {
                Assert.True(sim.Map.IsWalkable(n.X, n.Y, n.Z), $"NPC selvagem '{n.Name}' nasceu em tile não caminhável!");
                Assert.NotNull(n.Sprite);
                Assert.True(n.Sprite!.VerifiedByAi);
            });

            var startPositions = npcs.ToDictionary(n => n.Id, n => (n.X, n.Y));

            // Avança 300 ticks (~15 segundos simulados) e verifica que os NPCs realmente caminham!
            WorldSnapshotMessage? latestSnap = null;
            for (var t = 0; t < 300; t++)
            {
                var outbox = sim.StepTick();
                var s = outbox.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().LastOrDefault();
                if (s is not null) latestSnap = s;
            }

            Assert.NotNull(latestSnap?.Npcs);
            var movedCount = latestSnap!.Npcs!.Count(n => startPositions.TryGetValue(n.Id, out var sp) && (sp.X != n.X || sp.Y != n.Y));
            Assert.True(movedCount >= 3, $"Esperado que vários NPCs caminhassem ao longo do tempo, mas apenas {movedCount} se moveram.");

            // Todos os NPCs permaneceram em tiles caminháveis e dentro de uma distância razoável do seu ponto inicial
            foreach (var n in latestSnap.Npcs!)
            {
                Assert.True(sim.Map.IsWalkable(n.X, n.Y, n.Z), $"NPC '{n.Name}' entrou em tile não caminhável ({n.X},{n.Y})!");
                var sp = startPositions[n.Id];
                Assert.True(Math.Abs(n.X - sp.X) + Math.Abs(n.Y - sp.Y) <= 8, $"NPC '{n.Name}' afastou-se demais do ponto inicial.");
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void WorldStructures_AreNaturallySpreadOutAndRemain100PercentAccessible()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        Assert.True(map.AccessibilityReport.AllStructuresAccessible);

        // Cidades bem espaçadas no continente (>= 95 tiles entre centros)
        var c0 = map.Cities[0].Spawn;
        var c1 = map.Cities[1].Spawn;
        var c2 = map.Cities[2].Spawn;
        Assert.True(c0.ManhattanDistance(c1) >= 100);
        Assert.True(c1.ManhattanDistance(c2) >= 100);

        // Nenhuma estrutura externa aglomerada colada nos portões imediatos da Vila de Slopia!
        var externalStructures = map.Structures.Structures.Where(s => s.Kind != StructureKind.City).ToList();
        Assert.All(externalStructures, s =>
        {
            var dist = Math.Abs(s.CenterX - c0.X) + Math.Abs(s.CenterY - c0.Y);
            Assert.True(dist >= 40, $"Estrutura '{s.Name}' está muito próxima da Vila de Slopia (dist={dist}).");
        });
    }

    [Fact]
    public void SkillMechanicsDescriber_ExplainsClassResourceAndAllEffectOps()
    {
        // Exemplo direto: habilidade que gera +1 Fôlego Total deve explicar o que o Fôlego Total faz!
        var skill = new SkillDefinition
        {
            Id = "corte_respiracao",
            Name = "Corte de Respiração",
            Description = "Corte disciplinado de respiração que parte a guarda e gera +1 Fôlego Total.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Physical,
            MpCost = 10,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.35, DamageType = DamageType.Physical, Element = ElementType.Physical },
                new EffectOperation { Op = EffectOp.GainCharge, Amount = 1, Element = ElementType.Physical }
            ]
        };

        var tooltip = SkillMechanicsDescriber.BuildFullSkillTooltip(skill, "Fôlego Total", SkillRarity.Rara, rank: 1, maxRank: 5, requiredLevel: 3);
        Assert.Contains("EFEITOS:", tooltip);
        Assert.Contains("Gera +1 Fôlego Total", tooltip);
        Assert.Contains("MECANICAS:", tooltip);
        Assert.Contains("acumula ate 5 cargas", tooltip);
        Assert.Contains("+32%", tooltip);

        // Passiva com TriggeredEffects deve exibir o sub-efeito e explicar a mecânica ativada!
        var passive = new SkillDefinition
        {
            Id = "passiva_folego",
            Name = "Respiração Contínua",
            Description = "No início do turno acumula fôlego e aplica Aceleração.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Physical,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnTurnStart,
                    Chance = 0.60,
                    TriggeredEffects =
                    [
                        new EffectOperation { Op = EffectOp.GainCharge, Amount = 1 },
                        new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Haste, Chance = 1.0, DurationTurns = 2 }
                    ]
                }
            ]
        };
        var passiveTip = SkillMechanicsDescriber.BuildFullSkillTooltip(passive, "Fôlego Total");
        Assert.Contains("Gera +1 Fôlego Total", passiveTip);
        Assert.Contains("Aceleração", passiveTip);
        Assert.Contains("+50% mais rapido", passiveTip);

        // Todas as 43 operações da Effect DSL têm descrição específica (nenhuma cai em "Efeito Especial")
        foreach (var op in Enum.GetValues<EffectOp>())
        {
            var line = SkillMechanicsDescriber.FormatEffectLine(new EffectOperation { Op = op, Multiplier = 1.25, Amount = 1, Percent = 0.25, Chance = 0.80, DurationTurns = 2, Delta = 200 }, "Fôlego Total");
            Assert.False(string.IsNullOrWhiteSpace(line));
            Assert.NotEqual("Efeito Especial", line);
        }

        // Todos os 11 status possuem explicação clara
        foreach (var st in Enum.GetValues<StatusEffectKind>())
        {
            var exp = SkillMechanicsDescriber.ExplainStatus(st);
            Assert.False(string.IsNullOrWhiteSpace(exp));
            Assert.NotEqual("Efeito de status temporario em combate.", exp);
        }
    }

    [Fact]
    public void BattleSnapshot_IncludesDetailedTooltipWithMechanicsForActiveSkills()
    {
        var baseStats = PrimaryStats.CreateDefaultLevel1();
        var hero = new CombatantState
        {
            Id = "p1",
            Name = "Espadachim",
            IsPlayer = true,
            Side = CombatantSide.Allies,
            Level = 5,
            Stats = baseStats,
            Derived = StatsCalculator.CalculateDerived(5, baseStats),
            Hp = 100,
            MaxHp = 100,
            Mp = 50,
            MaxMp = 50,
            ResourceName = "Fôlego Total"
        };
        hero.Skills.Add(new SkillDefinition
        {
            Id = "s1",
            Name = "Forma I",
            Description = "Gera fôlego e marca o alvo.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            MpCost = 8,
            Effects =
            [
                new EffectOperation { Op = EffectOp.GainCharge, Amount = 1 },
                new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.30, DurationTurns = 3 }
            ]
        });

        var battle = new BattleState
        {
            BattleId = "b1",
            OriginX = 0,
            OriginY = 0
        };
        battle.Combatants.Add(hero);

        var snap = battle.ToSnapshot();
        var summary = Assert.Single(snap.Combatants[0].ActiveSkills);
        Assert.False(string.IsNullOrWhiteSpace(summary.DetailedTooltip));
        Assert.Contains("Fôlego Total", summary.DetailedTooltip);
        Assert.Contains("Marca:", summary.DetailedTooltip);
    }

    [Fact]
    public void CitiesAreLargerAndArchitecturallyCoherent_NoStrayLavaOrIndoorPlants()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        var vila = map.Cities[0];
        var bastilha = map.Cities[1];
        var cidadela = map.Cities[2];

        // Cidades maiores (Vila 43×35, Bastilha e Cidadela 39×31)
        Assert.True((vila.MaxX - vila.MinX + 1) >= 43);
        Assert.True((vila.MaxY - vila.MinY + 1) >= 35);
        Assert.True((bastilha.MaxX - bastilha.MinX + 1) >= 39);
        Assert.True((cidadela.MaxX - cidadela.MinX + 1) >= 39);

        foreach (var city in map.Cities)
        {
            var forgeCount = 0;
            for (var z = 0; z <= 2; z++)
            {
                for (var y = city.MinY + 1; y < city.MaxY; y++)
                {
                    for (var x = city.MinX + 1; x < city.MaxX; x++)
                    {
                        var tile = map.GetTile(x, y, z);
                        Assert.NotEqual(TileType.Lava, tile);

                        if (tile == TileType.Forge)
                            forgeCount++;

                        if (tile is TileType.FlowerBed or TileType.Tree)
                        {
                            var n = map.GetTile(x, y - 1, z);
                            var s = map.GetTile(x, y + 1, z);
                            var w = map.GetTile(x - 1, y, z);
                            var e = map.GetTile(x + 1, y, z);

                            Assert.False(n == TileType.HouseFloor || s == TileType.HouseFloor || w == TileType.HouseFloor || e == TileType.HouseFloor,
                                $"{city.Name} ({x},{y},Z:{z}): planta/árvore não pode ficar sobre/colada em piso interno HouseFloor!");
                            Assert.True(
                                n is TileType.Grass or TileType.FlowerBed or TileType.Tree ||
                                s is TileType.Grass or TileType.FlowerBed or TileType.Tree ||
                                w is TileType.Grass or TileType.FlowerBed or TileType.Tree ||
                                e is TileType.Grass or TileType.FlowerBed or TileType.Tree,
                                $"{city.Name} ({x},{y},Z:{z}): planta/árvore solta sem canteiro/grama adjacente!");
                        }
                    }
                }
            }
            Assert.True(forgeCount >= 2, $"{city.Name} deve possuir fornalhas reais (TileType.Forge).");
        }
    }

    [Fact]
    public void SixVerticalLevels_GenerateProceduralDeepDungeonsAndWatchTowersOnDemand()
    {
        Assert.Equal(-3, ProceduralMapGenerator.MinZ);
        Assert.Equal(2, ProceduralMapGenerator.MaxZ);

        var map = new ProceduralMapGenerator(seed: 1337);
        var foundDeepDungeon = false;
        var foundWatchTower = false;

        for (var my = -6; my <= 6 && (!foundDeepDungeon || !foundWatchTower); my++)
        {
            for (var mx = -6; mx <= 6 && (!foundDeepDungeon || !foundWatchTower); mx++)
            {
                var (kind, ax, ay) = WorldHuntRegistry.EvaluateMacroPoi(mx, my, map.Seed);
                if (kind == MacroPoiKind.DeepDungeon && !foundDeepDungeon)
                {
                    // Verifica os 4 níveis da masmorra procedural (Z=0 -> -1 -> -2 -> -3)
                    if (map.GetTile(ax, ay - 1, 0) == TileType.StairsDown)
                    {
                        Assert.Equal(TileType.StairsUp, map.GetTile(ax, ay - 1, -1));
                        Assert.Equal(TileType.StairsDown, map.GetTile(ax, ay + 5, -1));
                        Assert.Equal(TileType.StairsUp, map.GetTile(ax, ay + 5, -2));
                        Assert.Equal(TileType.StairsDown, map.GetTile(ax, ay - 6, -2));
                        Assert.Equal(TileType.StairsUp, map.GetTile(ax, ay - 6, -3));
                        Assert.Equal(TileType.TreasureChest, map.GetTile(ax, ay + 4, -3));
                        foundDeepDungeon = true;
                    }
                }
                else if (kind == MacroPoiKind.WatchTower && !foundWatchTower)
                {
                    if (map.GetTile(ax + 3, ay - 3, 0) == TileType.StairsUp)
                    {
                        Assert.Equal(TileType.StairsDown, map.GetTile(ax + 3, ay - 3, 1));
                        Assert.Equal(TileType.StairsUp, map.GetTile(ax - 3, ay + 3, 1));
                        Assert.Equal(TileType.StairsDown, map.GetTile(ax - 3, ay + 3, 2));
                        Assert.Equal(TileType.TreasureChest, map.GetTile(ax, ay - 2, 2));
                        foundWatchTower = true;
                    }
                }
            }
        }

        Assert.True(foundDeepDungeon, "Deve gerar grandes dungeons procedurais multi-andar (Z=0..-3) ao explorar.");
        Assert.True(foundWatchTower, "Deve gerar torres procedurais multi-andar (Z=0..+2) ao explorar.");
    }

    [Fact]
    public void HuntZones_UseOneToThreeSpecificSpeciesPerAreaAndVerticalFloor()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);
            var wildBiomes = Enum.GetValues<BiomeType>().Where(b => b != BiomeType.Town).ToList();

            foreach (var biome in wildBiomes)
            {
                for (var z = ProceduralMapGenerator.MinZ; z <= ProceduralMapGenerator.MaxZ; z++)
                {
                    var hunt = WorldHuntRegistry.ResolveHuntAt(120, 80, z, biome, sim.Map.Seed);
                    Assert.False(string.IsNullOrWhiteSpace(hunt.Name));
                    Assert.InRange(hunt.SpeciesNames.Count, 1, 3);
                }
            }

            // Verifica que os monstros spawnados dinamicamente em uma célula de Hunt pertencem às espécies daquela Hunt!
            var (hero, _) = sim.ConnectPlayer("CacadorHunt", "guerreiro");
            var huntSpot = sim.Map.FindRandomWalkableNear(sim.Map.TownSpawn.X + 75, sim.Map.TownSpawn.Y + 40, minDist: 0, maxDist: 10, new Random(7), 0);
            Assert.True(huntSpot.HasValue);
            hero.Record.X = huntSpot.Value.X;
            hero.Record.Y = huntSpot.Value.Y;
            hero.Record.Z = 0;

            // Avança ticks suficientes para o spawn dinâmico popular a área ao redor do jogador
            for (var t = 0; t < 130; t++)
                sim.StepTick();

            var snap = sim.StepTick()
                .Where(m => m.PlayerId == hero.Record.Id)
                .Select(m => m.Message)
                .OfType<WorldSnapshotMessage>()
                .FirstOrDefault();

            // Se ainda não veio snapshot neste tick, avança mais alguns
            for (var t = 0; t < 6 && snap is null; t++)
                snap = sim.StepTick().Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault();

            Assert.NotNull(snap);
            Assert.NotEmpty(snap.Monsters);
            foreach (var m in snap.Monsters)
            {
                var cellHunt = sim.Map.GetHuntZoneAt(m.X, m.Y, m.Z);
                if (cellHunt is not null && !m.IsChestGuard && sim.Map.Structures.FindStructureAt(m.X, m.Y, m.Z) is null)
                {
                    Assert.Contains(m.Name, cellHunt.SpeciesNames);
                }
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void AllDoorsAcrossCitiesStructuresAndProceduralChunks_NeverOpenIntoWallsOrSea()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        var doorsChecked = 0;

        // Verifica todas as portas das 3 cidades, estruturas catalogadas e uma ampla amostra de chunks procedurais
        for (var y = -128; y <= 192; y++)
        {
            for (var x = -128; x <= 288; x++)
            {
                if (map.GetTile(x, y, 0) != TileType.Door)
                    continue;

                doorsChecked++;
                var n = map.GetTile(x, y - 1, 0);
                var s = map.GetTile(x, y + 1, 0);
                var w = map.GetTile(x - 1, y, 0);
                var e = map.GetTile(x + 1, y, 0);

                var nsPassable = TileGlyphs.IsWalkable(n) && TileGlyphs.IsWalkable(s);
                var ewPassable = TileGlyphs.IsWalkable(w) && TileGlyphs.IsWalkable(e);
                Assert.True(nsPassable || ewPassable,
                    $"Porta em ({x},{y}) bloqueada! Vizinhos: N={n}, S={s}, W={w}, E={e}");
            }
        }

        Assert.True(doorsChecked >= 25, $"Esperava checar dezenas de portas, mas encontrou apenas {doorsChecked}.");
    }

    [Fact]
    public void SurfaceTerrain_HasNoIsolatedWaterSpecksAndTavernHasConsistentWoodenFloor()
    {
        var map = new ProceduralMapGenerator(seed: 1337);

        // 1. Na Taverna da Vila de Slopia, a fogueira interna é cercada apenas por piso de madeira (HouseFloor)!
        var vila = map.Cities[0];
        var tavernFireX = vila.MinX + 5;
        var tavernFireY = vila.MaxY - 5;
        Assert.Equal(TileType.Campfire, map.GetTile(tavernFireX, tavernFireY, 0));
        Assert.Equal(TileType.HouseFloor, map.GetTile(tavernFireX - 1, tavernFireY, 0));
        Assert.Equal(TileType.HouseFloor, map.GetTile(tavernFireX + 1, tavernFireY, 0));
        Assert.Equal(TileType.HouseFloor, map.GetTile(tavernFireX, tavernFireY - 1, 0));
        Assert.Equal(TileType.HouseFloor, map.GetTile(tavernFireX, tavernFireY + 1, 0));

        // 2. No terreno aberto fora de estruturas, ZERO tiles isolados de água (1×1 perdido em terra firme)!
        for (var y = -120; y <= 180; y++)
        {
            for (var x = -120; x <= 260; x++)
            {
                if (map.Structures.FindStructureAt(x, y, 0) is not null)
                    continue;
                var t = map.GetTile(x, y, 0);
                if (t is TileType.Water or TileType.DeepWater)
                {
                    var waterAdj = 0;
                    if (map.GetTile(x - 1, y, 0) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterAdj++;
                    if (map.GetTile(x + 1, y, 0) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterAdj++;
                    if (map.GetTile(x, y - 1, 0) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterAdj++;
                    if (map.GetTile(x, y + 1, 0) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterAdj++;
                    Assert.True(waterAdj >= 1, $"Tile de água isolado sem vizinho aquático em ({x},{y})!");
                }
            }
        }
    }

    [Fact]
    public void SurfaceLevelZero_HasNoArtificialStoneFloorOutsideCitiesAndStructures()
    {
        var map = new ProceduralMapGenerator(seed: 1337);

        // No terreno aberto da superfície Z=0 (fora de cidades e estruturas reais), nunca deve existir chão artificial de pedra/caverna!
        for (var y = -120; y <= 180; y += 2)
        {
            for (var x = -120; x <= 280; x += 2)
            {
                if (map.Structures.FindStructureAt(x, y, 0) is not null)
                    continue;
                if (map.Cities.Any(c => x >= c.MinX && x <= c.MaxX && y >= c.MinY && y <= c.MaxY))
                    continue;

                // Ignora pequenas ruínas/dungeons procedurais legítimas
                var (macKind, macX, macY) = WorldHuntRegistry.EvaluateMacroPoi(
                    (int)Math.Floor(x / (double)WorldHuntRegistry.MacroCellSize),
                    (int)Math.Floor(y / (double)WorldHuntRegistry.MacroCellSize),
                    map.Seed);
                if (macKind != MacroPoiKind.None && Math.Abs(x - macX) <= 10 && Math.Abs(y - macY) <= 10)
                    continue;

                var (micKind, micX, micY) = WorldHuntRegistry.EvaluateMicroPoi(
                    (int)Math.Floor(x / (double)WorldHuntRegistry.HuntCellSize),
                    (int)Math.Floor(y / (double)WorldHuntRegistry.HuntCellSize),
                    map.Seed);
                if (micKind == MicroPoiKind.AncientRuin && Math.Abs(x - micX) <= 5 && Math.Abs(y - micY) <= 5)
                    continue;

                var t = map.GetTile(x, y, 0);
                Assert.NotEqual(TileType.TownFloor, t);
                Assert.NotEqual(TileType.RuinsFloor, t);
                Assert.NotEqual(TileType.CaveFloor, t);
                Assert.NotEqual(TileType.DungeonFloor, t);
                Assert.NotEqual(BiomeType.CrystalCavern, map.GetBiome(x, y, 0));
            }
        }
    }
}
